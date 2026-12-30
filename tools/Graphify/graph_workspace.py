"""Git source snapshots, graph identity, validation and local publication."""

from contextlib import contextmanager
import hashlib
import json
import os
from pathlib import Path, PurePosixPath, PureWindowsPath
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
PACKAGE = Path(__file__).with_name("requirements.txt")
VERSION = PACKAGE.read_text(encoding="utf-8").strip().split("==")[1]
OUTPUT = "graphify-out"
VENV = ".graphify-venv"
MANIFEST = "lce-manifest.json"
SUFFIXES = {".cs", ".cpp", ".c", ".h", ".hpp", ".xaml", ".lua", ".ps1", ".psm1",
            ".psd1", ".csproj", ".props", ".targets", ".json", ".yaml", ".yml", ".py", ".xshd", ".config"}
EXCLUDED = {"bin", "obj", ".vs", ".deps", "artifacts", "testresults", "__pycache__", VENV, OUTPUT}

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
    for module in sorted(Path(__file__).parent.glob("*.py")):
        if not module.name.startswith("test_"):
            digest.update(module.name.encode("utf-8") + b"\0")
            digest.update(hashlib.sha256(module.read_bytes()).digest())
    return digest.hexdigest()


def snapshot(root):
    files = source_files(root)
    head = git(root, "rev-parse", "HEAD").decode("ascii").strip()
    return files, {"version": VERSION, "head": head, "source_sha256": fingerprint(files)}


def output_dir(root):
    return safe_path(root, Path(OUTPUT))


def read_graph(root, identity):
    """Return the validated cache bytes only when the manifest matches them."""
    try:
        manifest = json.loads(safe_path(root, Path(OUTPUT) / MANIFEST).read_text(encoding="utf-8"))
        data = safe_path(root, Path(OUTPUT) / "graph.json").read_bytes()
        if all(manifest.get(key) == value for key, value in identity.items()) and manifest.get("graph_sha256") == hashlib.sha256(data).hexdigest():
            return data
    except (OSError, ValueError, TypeError, AttributeError):
        pass
    return None


def is_current(root, identity):
    return read_graph(root, identity) is not None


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


@contextmanager
def isolated_workspace(prefix, files=None):
    with tempfile.TemporaryDirectory(prefix=prefix) as directory:
        work = Path(directory)
        home = work / "home"
        home.mkdir()
        tree = work / "source"
        if files is not None:
            write_snapshot(tree, files)
        yield work, home, tree
