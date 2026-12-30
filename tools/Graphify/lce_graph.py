"""Optional, local-only code graph for LCE. No build or CI dependency."""

import argparse
import subprocess
import sys

from graph_html import export_html
from graph_runtime import install
from graph_store import LOOKUPS, ensure, lookup
from graph_cache import is_current
from graph_workspace import GraphError, ROOT, snapshot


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
