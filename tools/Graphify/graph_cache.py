"""Read and publish the verified local cache without partial updates."""

from contextlib import contextmanager
import hashlib
import json
import os
from pathlib import Path
import tempfile

from graph_workspace import GraphError, MANIFEST, OUTPUT, safe_path, snapshot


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



@contextmanager
def publication_lock(root):
    """Serialize local writes; readers validate content against the manifest."""
    out = output_dir(root)
    out.mkdir(parents=True, exist_ok=True)
    lock = safe_path(root, Path(OUTPUT) / ".lce-write.lock")
    try:
        handle = lock.open("x", encoding="utf-8")
    except FileExistsError as error:
        raise GraphError("Кеш занят другим процессом Graphify. Повтори команду.") from error
    try:
        with handle:
            handle.write(str(os.getpid()))
        yield
    finally:
        lock.unlink(missing_ok=True)



def publication_paths(root):
    paths = [safe_path(root, Path(OUTPUT) / name) for name in ("graph.json", MANIFEST, "graph.html")]
    for path in paths:
        if path.exists() and not path.is_file():
            raise GraphError(f"Ожидался обычный файл: {path.name}")
    return paths



def publish_graph(root, data, identity, nodes, links, unresolved):
    """Validate all paths, then publish graph and manifest as one cache change."""
    with publication_lock(root):
        graph, manifest, html = publication_paths(root)
        if snapshot(root)[1] != identity:
            raise GraphError("Исходники изменились во время построения. Повтори команду.")
        metadata = dict(identity, graph_sha256=hashlib.sha256(data).hexdigest(), nodes=nodes,
                        links=links, unresolved_paths=unresolved)
        updates = ((graph, data), (manifest, json.dumps(metadata, indent=2).encode("utf-8")))
        previous = {path: path.read_bytes() if path.is_file() else None for path, _ in updates}
        written = []
        try:
            for path, content in updates:
                atomic_write(path, content)
                written.append(path)
            # Keep the old HTML until both new files exist. The lock prevents a
            # simultaneous HTML export from being overwritten or deleted here.
            html.unlink(missing_ok=True)
        except OSError as error:
            try:
                for path in reversed(written):
                    checked = safe_path(root, path.relative_to(root))
                    content = previous[path]
                    if content is None:
                        checked.unlink(missing_ok=True)
                    else:
                        atomic_write(checked, content)
            except (OSError, GraphError) as rollback_error:
                raise GraphError("Не удалось восстановить кеш. Перестрой граф.") from rollback_error
            raise GraphError("Не удалось опубликовать граф. Предыдущий кеш сохранён.") from error
        return graph
