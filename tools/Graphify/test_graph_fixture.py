"""Isolated Git fixture shared by Graphify tests."""

import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from contextlib import redirect_stdout
from io import StringIO
from unittest.mock import patch

import graph_workspace as workspace
import graph_cache as cache
import graph_store as store


class GraphFixture(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.git("init", "-q")
        self.write(".gitignore", "/graphify-out/\n/.graphify-venv/\n.deps/\n**/bin/\n")
        self.write(".graphifyignore", "docs/\n")
        self.write("src/A.cs", "class A {}\n")
        self.write("tools/Checks.ps1", "Write-Output 1\n")
        self.git("add", ".")
        self.git("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "Initial")


    def git(self, *args):
        return subprocess.check_output(["git", *args], cwd=self.root)


    def write(self, name, content):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(content, encoding="utf-8")
        return path


    def fake_extract(self, root, args, cwd, home):
        self.assertEqual(root, self.root)
        self.assertEqual(args, ["extract", ".", "--code-only", "--no-gitignore", "--max-workers", "4"])
        self.assertTrue((cwd / "src/A.cs").exists())
        self.assertFalse((cwd / ".git").exists())
        self.assertFalse((cwd / ".deps").exists())
        self.assertFalse((cwd / ".graphifyignore").exists())
        out = cwd / workspace.OUTPUT
        out.mkdir()
        payload = {"nodes": [{"id": "a", "source_file": "src/A.cs"}], "links": []}
        (out / "graph.json").write_text(json.dumps(payload), encoding="utf-8")
        return subprocess.CompletedProcess(args, 0)


    def ensure(self, force=False, effect=None):
        with patch.object(store, "require_installed"), patch.object(store, "graphify", side_effect=effect or self.fake_extract) as extractor, redirect_stdout(StringIO()):
            result = store.ensure(self.root, force)
            return result, extractor.call_count


    def current(self):
        return cache.is_current(self.root, workspace.snapshot(self.root)[1])
