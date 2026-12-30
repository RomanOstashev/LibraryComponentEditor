"""Export Graphify visualization with a verified embedded public renderer."""

import base64
import hashlib
from pathlib import Path
import re
import urllib.request

from graph_runtime import graphify, require_installed
from graph_store import current_graph, ensure
from graph_cache import atomic_write, publication_lock, publication_paths, read_graph
from graph_workspace import GraphError, OUTPUT, VENV, isolated_workspace, safe_path, snapshot

VIS_URL = "https://unpkg.com/vis-network@9.1.6/standalone/umd/vis-network.min.js"
VIS_SHA384 = "Ux6phic9PEHJ38YtrijhkzyJ8yQlH8i/+buBR8s3mAZOJrP1gwyvAcIYl3GWtpX1"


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
    ensure(root)
    require_installed(root)
    _, identity, data = current_graph(root)
    with isolated_workspace("lce-graphify-html-") as (work, home, _):
        out = work / OUTPUT
        out.mkdir()
        copy = out / "graph.json"
        copy.write_bytes(data)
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
        with publication_lock(root):
            if snapshot(root)[1] != identity or read_graph(root, identity) != data:
                raise GraphError("Граф устарел во время экспорта. Повтори команду.")
            _, _, html_path = publication_paths(root)
            atomic_write(html_path, html.encode("utf-8"))
    print(f"Готово: {OUTPUT}/graph.html. Интернет для просмотра не нужен.")
