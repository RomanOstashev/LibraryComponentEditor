"""Refresh and query the local code graph."""

import hashlib
import json
from pathlib import Path
import sys

from graph_runtime import graphify, require_installed
from graph_workspace import (GraphError, MANIFEST, OUTPUT, atomic_write,
                             is_current, isolated_workspace, output_dir, read_graph,
                             safe_path, snapshot, validate_graph)

LOOKUPS = {"def": 1, "callers": 1, "callees": 1, "outline": 1, "tests": 1, "importers": 1,
           "path": 2, "chain": 2, "affected": 1, "god-nodes": 0, "cycles": 0, "query": 1, "explain": 1}


def ensure(root, force=False):
    files, identity = snapshot(root)
    if not force and is_current(root, identity):
        print("Граф актуален.")
        return output_dir(root) / "graph.json"
    require_installed(root)
    with isolated_workspace("lce-graphify-", files) as (_, home, tree):
        result = graphify(root, ["extract", ".", "--code-only", "--no-gitignore", "--max-workers", "4"], tree, home)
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


def lookup(root, kind, arguments):
    if len(arguments) != LOOKUPS[kind] or any(value.startswith("-") for value in arguments):
        raise GraphError(f"{kind}: ожидается аргументов {LOOKUPS[kind]}.")
    ensure(root)
    require_installed(root)
    options = {"query": ["--budget", "600", "--depth", "1"], "callers": ["--depth", "1"],
               "affected": ["--depth", "1"], "god-nodes": ["--top", "10"], "cycles": ["--top", "10"]}
    files, identity, data = current_graph(root)
    with isolated_workspace("lce-graphify-lookup-", files) as (_, home, tree):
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


def current_graph(root):
    files, identity = snapshot(root)
    data = read_graph(root, identity)
    if data is None:
        raise GraphError("Граф устарел перед запросом. Повтори команду.")
    validate_graph(data, files)
    return files, identity, data
