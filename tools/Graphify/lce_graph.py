"""Optional, local-only code graph for LCE. No build or CI dependency."""

import argparse
import base64
import hashlib
import json
import os
from pathlib import Path, PurePosixPath, PureWindowsPath
import re
import subprocess
import sys
import tempfile
import urllib.request
import venv

ROOT = Path(__file__).resolve().parents[2]
PACKAGE = Path(__file__).with_name("requirements.txt")
VERSION = PACKAGE.read_text(encoding="utf-8").strip().split("==")[1]
OUTPUT = "graphify-out"
VENV = ".graphify-venv"
MANIFEST = "lce-manifest.json"
SUFFIXES = {".cs", ".cpp", ".c", ".h", ".hpp", ".xaml", ".lua", ".ps1", ".psm1",
            ".psd1", ".csproj", ".props", ".targets", ".json", ".yaml", ".yml", ".py", ".xshd", ".config"}
EXCLUDED = {"bin", "obj", ".vs", ".deps", "artifacts", "testresults", "__pycache__", VENV, OUTPUT}
VIS_URL = "https://unpkg.com/vis-network@9.1.6/standalone/umd/vis-network.min.js"
VIS_SHA384 = "Ux6phic9PEHJ38YtrijhkzyJ8yQlH8i/+buBR8s3mAZOJrP1gwyvAcIYl3GWtpX1"


class GraphError(RuntimeError):
    pass


def git(root, *args):
    return subprocess.check_output(["git", *args], cwd=root)


def safe_path(root, relative):
    path = root / relative
    if path.resolve() != path or any(p.is_symlink() for p in (path, *path.parents) if p != root and root in p.parents):
        raise GraphError(f"Ссылка вне обычных файлов не поддерживается: {relative}")
    return path


def source_files(root):
    """Use current Git worktree inputs, not SDK, artifacts or unrelated files."""
    names = set(git(root, "ls-files", "-z", "--cached", "--others", "--exclude-standard").split(b"\0"))
    files = {}
    for raw in sorted(names):
        if not raw:
            continue
        name = os.fsdecode(raw)
        rel = Path(name)
        if (rel.is_absolute() or ".." in rel.parts or not rel.parts
                or any(part.lower() in EXCLUDED for part in rel.parts)):
            continue
        if name != "build.ps1" and not name.startswith(("src/", "tools/", ".github/workflows/")):
            continue
        if name.startswith("tools/Graphify/") or (rel.suffix.lower() not in SUFFIXES and rel.name != "CMakeLists.txt"):
            continue
        path = safe_path(root, rel)
        if path.is_file():
            files[name] = path.read_bytes()
    ignore = safe_path(root, Path(".graphifyignore"))
    if ignore.is_file():
        files[".graphifyignore"] = ignore.read_bytes()
    return files


def fingerprint(files):
    digest = hashlib.sha256()
    # Delimit names and contents unambiguously; include the tool and config version.
    for name, content in sorted(files.items()):
        digest.update(name.encode("utf-8", errors="surrogateescape") + b"\0")
        digest.update(hashlib.sha256(content).digest())
    digest.update(VERSION.encode("ascii"))
    digest.update(hashlib.sha256(Path(__file__).read_bytes()).digest())
    return digest.hexdigest()


def snapshot(root):
    files = source_files(root)
    head = git(root, "rev-parse", "HEAD").decode("ascii").strip()
    return files, {"version": VERSION, "head": head, "source_sha256": fingerprint(files)}


def digest_file(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def output_dir(root):
    return safe_path(root, Path(OUTPUT))


def is_current(root, identity):
    try:
        manifest = json.loads(safe_path(root, Path(OUTPUT) / MANIFEST).read_text(encoding="utf-8"))
        graph = safe_path(root, Path(OUTPUT) / "graph.json")
        return all(manifest.get(key) == value for key, value in identity.items()) and manifest.get("graph_sha256") == digest_file(graph)
    except (OSError, ValueError, TypeError, AttributeError):
        return False


def local_env(home):
    """Do not propagate model keys or user provider configuration to Graphify."""
    env = {key: os.environ[key] for key in ("PATH", "SystemRoot", "WINDIR", "COMSPEC", "PATHEXT", "LANG") if key in os.environ}
    env.update({key: str(home) for key in ("HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "XDG_CONFIG_HOME", "XDG_CACHE_HOME", "TMP", "TEMP", "TMPDIR")})
    env.update(PYTHONUTF8="1", PYTHONNOUSERSITE="1", GRAPHIFY_QUERY_LOG_DISABLE="1")
    return env


def executable(root, name):
    directory = safe_path(root, Path(VENV))
    return directory / ("Scripts" if os.name == "nt" else "bin") / (name + (".exe" if os.name == "nt" else ""))


def installed(root):
    python = executable(root, "python")
    if not python.is_file():
        return False
    try:
        with tempfile.TemporaryDirectory(prefix="lce-graphify-home-") as home:
            result = subprocess.run([str(python), "-I", "-c", "import importlib.metadata as m; print(m.version('graphifyy'))"],
                                    env=local_env(home), capture_output=True, text=True, check=True, timeout=30)
        return result.stdout.strip() == VERSION and executable(root, "graphify").is_file()
    except (OSError, subprocess.SubprocessError):
        return False


def install(root):
    if installed(root):
        print(f"Graphify {VERSION} уже установлен.")
        return
    if not (sys.version_info >= (3, 11, 5) and sys.version_info < (3, 15)):
        raise GraphError("Требуется Python 3.11.5–3.14.")
    directory = safe_path(root, Path(VENV))
    if not executable(root, "python").is_file():
        venv.EnvBuilder(with_pip=True).create(directory)
    subprocess.run([str(executable(root, "python")), "-m", "pip", "install", "--disable-pip-version-check", "-r", str(PACKAGE)],
                   cwd=root, check=True, timeout=600)
    if not installed(root):
        raise GraphError("Не удалось подтвердить закреплённую версию Graphify.")
    print(f"Graphify {VERSION} установлен локально.")


def graphify(root, args, cwd, home, capture=False):
    return subprocess.run([str(executable(root, "graphify")), *args], cwd=cwd,
                          env=local_env(home), timeout=300, capture_output=capture,
                          encoding="utf-8" if capture else None, errors="replace" if capture else None)


def atomic_write(path, content):
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as handle:
        temp = Path(handle.name)
        try:
            handle.write(content)
            handle.close()
            os.replace(temp, path)
        finally:
            temp.unlink(missing_ok=True)


def validate_graph(data, files):
    graph = json.loads(data)
    if not isinstance(graph, dict):
        raise GraphError("Неверный формат графа.")
    nodes, links = graph.get("nodes"), graph.get("links")
    if not isinstance(nodes, list) or not nodes or not isinstance(links, list):
        raise GraphError("Graphify не создал непустой граф ожидаемого формата.")
    unresolved = set()
    occurrences = []
    for link in links:
        if not isinstance(link, dict) or not isinstance(link.get("also_seen", []), list):
            raise GraphError("Неверная связь графа.")
        occurrences.extend(link.get("also_seen", []))
    for item in [*nodes, *links, *occurrences]:
        if not isinstance(item, dict):
            raise GraphError("Неверный узел или связь графа.")
        source = item.get("source_file")
        if not source:
            continue
        if not isinstance(source, str):
            raise GraphError("Неверный путь узла графа.")
        relative = PurePosixPath(source.replace("\\", "/"))
        if relative.is_absolute() or PureWindowsPath(source).drive or ".." in relative.parts:
            raise GraphError(f"Граф содержит путь вне снимка: {source}")
        # Graphify also emits guessed MSBuild paths that are not real files.
        if relative.as_posix() not in files:
            unresolved.add(relative.as_posix())
    return len(nodes), len(links), len(unresolved)


def write_snapshot(tree, files):
    tree.mkdir()
    for name, content in files.items():
        path = tree / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(content)


def ensure(root, force=False):
    files, identity = snapshot(root)
    if not force and is_current(root, identity):
        print("Граф актуален.")
        return output_dir(root) / "graph.json"
    if not installed(root):
        raise GraphError("Graphify отсутствует или версия не совпадает. Запусти lce_graph.py install.")
    with tempfile.TemporaryDirectory(prefix="lce-graphify-") as directory:
        staging = Path(directory)
        home = staging / "home"
        home.mkdir()
        tree = staging / "source"
        write_snapshot(tree, files)
        result = graphify(root, ["extract", ".", "--code-only", "--max-workers", "4"], tree, home)
        if result.returncode:
            raise GraphError("Graphify не построил граф. Предыдущий граф не изменён.")
        data = (tree / OUTPUT / "graph.json").read_bytes()
        nodes, links, unresolved = validate_graph(data, files)
        if snapshot(root)[1] != identity:
            raise GraphError("Исходники изменились во время построения. Повтори команду.")
        graph = safe_path(root, Path(OUTPUT) / "graph.json")
        atomic_write(graph, data)
        identity.update(graph_sha256=hashlib.sha256(data).hexdigest(), nodes=nodes, links=links, unresolved_paths=unresolved)
        # Publish manifest last. Mixed versions are treated as stale.
        atomic_write(safe_path(root, Path(OUTPUT) / MANIFEST), json.dumps(identity, indent=2).encode("utf-8"))
        safe_path(root, Path(OUTPUT) / "graph.html").unlink(missing_ok=True)
        print(f"Граф обновлён: {nodes} узлов, {links} связей; неразрешённых путей: {unresolved}.")
        return graph


LOOKUPS = {"def": 1, "callers": 1, "callees": 1, "outline": 1, "tests": 1, "importers": 1,
           "path": 2, "chain": 2, "affected": 1, "god-nodes": 0, "cycles": 0, "query": 1, "explain": 1}


def lookup(root, kind, arguments):
    if len(arguments) != LOOKUPS[kind] or any(value.startswith("-") for value in arguments):
        raise GraphError(f"{kind}: ожидается аргументов {LOOKUPS[kind]}.")
    graph = ensure(root)
    if not installed(root):
        raise GraphError("Требуется закреплённая версия Graphify. Запусти lce_graph.py install.")
    options = {"query": ["--budget", "600", "--depth", "1"], "callers": ["--depth", "1"],
               "affected": ["--depth", "1"], "god-nodes": ["--top", "10"], "cycles": ["--top", "10"]}
    files, identity = snapshot(root)
    if not is_current(root, identity):
        raise GraphError("Граф устарел перед запросом. Повтори команду.")
    data = graph.read_bytes()
    validate_graph(data, files)
    if not is_current(root, identity) or hashlib.sha256(data).hexdigest() != digest_file(graph):
        raise GraphError("Граф изменился перед запросом. Повтори команду.")
    with tempfile.TemporaryDirectory(prefix="lce-graphify-lookup-") as directory:
        work = Path(directory)
        home = work / "home"
        home.mkdir()
        tree = work / "source"
        write_snapshot(tree, files)
        copy = tree / OUTPUT / "graph.json"
        copy.parent.mkdir()
        copy.write_bytes(data)
        result = graphify(root, [kind, *arguments, *options.get(kind, []), "--graph", str(copy)], tree, home, capture=True)
    if snapshot(root)[1] != identity:
        raise GraphError("Исходники изменились во время запроса. Повтори команду.")
    for content, stream in ((result.stdout, sys.stdout), (result.stderr, sys.stderr)):
        if content:
            visible = content[:8000]
            print(visible, end="" if visible.endswith("\n") else "\n", file=stream)
            if len(content) > len(visible):
                print("[Выдача ограничена. Уточни запрос.]", file=stream)
    return result.returncode


def offline_html(html, javascript):
    digest = base64.b64encode(hashlib.sha384(javascript).digest()).decode("ascii")
    if digest != VIS_SHA384:
        raise GraphError("Неверная SHA-384 библиотеки vis-network.")
    pattern = r'<script\s+src="' + re.escape(VIS_URL) + r'"\s+integrity="sha384-' + re.escape(VIS_SHA384) + r'"\s+crossorigin="anonymous"></script>'
    inline = javascript.decode("utf-8").replace("</script", "<\\/script")
    result, count = re.subn(pattern, lambda _: "<script>\n" + inline + "\n</script>", html)
    if count != 1 or re.search(r'<script[^>]+\bsrc\s*=', result, re.IGNORECASE):
        raise GraphError("Не удалось создать HTML без внешних скриптов.")
    return result


def export_html(root):
    graph = ensure(root)
    if not installed(root):
        raise GraphError("Требуется закреплённая версия Graphify. Запусти lce_graph.py install.")
    graph_hash = digest_file(graph)
    with tempfile.TemporaryDirectory(prefix="lce-graphify-html-") as directory:
        work = Path(directory)
        home = work / "home"
        home.mkdir()
        out = work / OUTPUT
        out.mkdir()
        copy = out / "graph.json"
        copy.write_bytes(graph.read_bytes())
        result = graphify(root, ["export", "html", "--graph", str(copy)], work, home)
        if result.returncode:
            raise GraphError("Graphify не создал HTML.")
        library = safe_path(root, Path(VENV) / "vis-network-9.1.6.min.js")
        if library.is_file():
            javascript = library.read_bytes()
        else:
            # Download only the public renderer, never source code or the graph.
            with urllib.request.urlopen(VIS_URL, timeout=30) as response:
                javascript = response.read(3_000_000)
        html = offline_html((out / "graph.html").read_text(encoding="utf-8"), javascript)
        if not library.is_file():
            atomic_write(library, javascript)
        if digest_file(graph) != graph_hash or not is_current(root, snapshot(root)[1]):
            raise GraphError("Граф устарел во время экспорта. Повтори команду.")
        atomic_write(safe_path(root, Path(OUTPUT) / "graph.html"), html.encode("utf-8"))
    print(f"Готово: {OUTPUT}/graph.html. Интернет для просмотра не нужен.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    commands.add_parser("install")
    commands.add_parser("status")
    update = commands.add_parser("ensure")
    update.add_argument("--force", action="store_true")
    search = commands.add_parser("lookup")
    search.add_argument("kind", choices=LOOKUPS)
    search.add_argument("arguments", nargs="*")
    commands.add_parser("html")
    args = parser.parse_args()
    try:
        if args.action == "install":
            install(ROOT)
        elif args.action == "status":
            current = is_current(ROOT, snapshot(ROOT)[1])
            print("Граф актуален." if current else "Граф отсутствует или устарел.")
            return 0 if current else 1
        elif args.action == "ensure":
            ensure(ROOT, args.force)
        elif args.action == "lookup":
            return lookup(ROOT, args.kind, args.arguments)
        elif args.action == "html":
            export_html(ROOT)
        return 0
    except (GraphError, OSError, ValueError, subprocess.SubprocessError) as error:
        print(f"Graphify: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
