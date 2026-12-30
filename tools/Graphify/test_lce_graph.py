import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from contextlib import redirect_stdout
from io import StringIO
from unittest.mock import patch

import graph_workspace as workspace
import graph_runtime as runtime
import graph_store as store
import graph_html as html_export


class LocalGraphTests(unittest.TestCase):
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
        return workspace.is_current(self.root, workspace.snapshot(self.root)[1])

    def test_only_source_inputs(self):
        self.write("src/New.cs", "class New {}")
        self.write("src/bin/Generated.cs", "blocked")
        self.write(".deps/Secret.dll", "blocked")
        self.write("docs/Example.lua", "blocked")
        self.write("tools/Graphify/script.py", "blocked")
        self.write("src/notes.txt", "blocked")
        self.assertEqual(set(workspace.source_files(self.root)), {"src/A.cs", "src/New.cs", "tools/Checks.ps1", ".graphifyignore"})

    def test_graphifyignore_filters_before_reading_and_honors_negation(self):
        self.write("src/Excluded.cs", "class Excluded {}")
        self.git("add", "src/Excluded.cs")
        self.write("src/ExcludedMore.cs", "class ExcludedMore {}")
        self.write("src/ExcludedKeep.cs", "class ExcludedKeep {}")
        self.write("src/with spaces/No.cs", "class No {}")
        self.write(".graphifyignore", "src/Excluded*.cs\n!src/ExcludedKeep.cs\nsrc/with spaces/\n")
        result = workspace.source_files(self.root)
        self.assertIn("src/ExcludedKeep.cs", result)
        self.assertNotIn("src/Excluded.cs", result)
        self.assertNotIn("src/ExcludedMore.cs", result)
        self.assertNotIn("src/with spaces/No.cs", result)
        self.ensure()
        self.write("src/Excluded.cs", "class Changed {}")
        self.assertTrue(self.current())

    def test_graphifyignore_uses_checkout_case_policy_once(self):
        self.write("src/Secret.cs", "class Secret {}")
        self.write(".graphifyignore", "secret.cs\n")
        self.git("config", "core.ignoreCase", "false")
        self.assertIn("src/Secret.cs", workspace.source_files(self.root))
        self.git("config", "core.ignoreCase", "true")
        files = workspace.source_files(self.root)
        self.assertNotIn("src/Secret.cs", files)
        self.assertIn(".graphifyignore", files)
        with workspace.isolated_workspace("lce-ignore-test-", files) as (_, _, tree):
            self.assertFalse((tree / ".graphifyignore").exists())
            self.assertFalse((tree / "src/Secret.cs").exists())

    def test_reuse_and_source_changes(self):
        first, calls = self.ensure()
        self.assertEqual(calls, 1)
        self.assertTrue(self.current())
        self.assertEqual(self.ensure()[1], 0)
        self.write("docs/a.md", "not part of graph")
        self.assertTrue(self.current())
        self.write("src/A.cs", "class A { int X; }")
        self.assertFalse(self.current())
        self.assertEqual(self.ensure()[1], 1)
        self.write("src/B.cs", "class B {}")
        self.assertFalse(self.current())
        self.ensure()
        (self.root / "src/B.cs").unlink()
        self.assertFalse(self.current())
        self.ensure()
        self.assertTrue(first.exists())
        self.assertEqual(self.ensure(force=True)[1], 1)

    def test_commit_and_ignore_change_invalidate(self):
        self.ensure()
        self.write(".graphifyignore", "docs/\nfoo/\n")
        self.assertFalse(self.current())
        self.ensure()
        self.git("add", ".graphifyignore")
        self.git("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "Config")
        self.assertFalse(self.current())

    def test_corrupt_graph_rebuilds(self):
        path, _ = self.ensure()
        path.write_bytes(b"corrupt")
        self.assertFalse(self.current())
        self.assertEqual(self.ensure()[1], 1)
        self.assertTrue(self.current())

    def test_failed_build_preserves_previous_graph(self):
        path, _ = self.ensure()
        original = path.read_bytes()
        self.write("src/A.cs", "class A { int X; }")
        with self.assertRaises(workspace.GraphError):
            self.ensure(effect=lambda *_: subprocess.CompletedProcess([], 1))
        self.assertEqual(path.read_bytes(), original)
        self.assertFalse(self.current())

    def test_concurrent_source_change_does_not_publish(self):
        path, _ = self.ensure()
        manifest = (path.parent / workspace.MANIFEST).read_bytes()
        def change(*args):
            result = self.fake_extract(*args)
            self.write("src/A.cs", "class A { int Changed; }")
            return result
        with self.assertRaises(workspace.GraphError):
            self.ensure(force=True, effect=change)
        self.assertEqual((path.parent / workspace.MANIFEST).read_bytes(), manifest)
        self.assertFalse(self.current())

    def test_graph_rejects_external_path(self):
        with self.assertRaises(workspace.GraphError):
            workspace.validate_graph(b'{"nodes":[{"source_file":"../secret.cs"}],"links":[]}', workspace.source_files(self.root))

    def test_graph_rejects_external_edge_and_child_occurrence(self):
        for link in ({"source_file": "C:\\outside.cs"}, {"also_seen": [{"source_file": "../../secret.ps1"}]}):
            data = json.dumps({"nodes": [{"source_file": "src/A.cs"}], "links": [link]}).encode()
            with self.assertRaises(workspace.GraphError):
                workspace.validate_graph(data, workspace.source_files(self.root))

    def test_graph_counts_unresolved_relative_import(self):
        data = b'{"nodes":[{"source_file":"src/A.cs"},{"source_file":"tools/$(Project)/Missing.csproj"}],"links":[]}'
        self.assertEqual(workspace.validate_graph(data, workspace.source_files(self.root)), (2, 0, 1))

    def test_symlink_does_not_read_external_source(self):
        with tempfile.TemporaryDirectory() as external:
            path = Path(external) / "Secret.cs"
            path.write_text("secret", encoding="utf-8")
            try:
                (self.root / "src/Alias.cs").symlink_to(path)
            except OSError:
                self.skipTest("creating symlinks requires permission on this computer")
            with self.assertRaises(workspace.GraphError):
                workspace.source_files(self.root)

    def test_lookup_reads_only_isolated_snapshot(self):
        self.ensure()
        self.write(".deps/Secret.dll", "not part of graph")
        self.write("src/Excluded.cs", "class Excluded {}")
        self.write(".graphifyignore", "docs/\nsrc/Excluded.cs\n")
        self.ensure()
        def query(root, args, cwd, home, capture):
            self.assertTrue(capture)
            self.assertEqual(args[:2], ["def", "A"])
            self.assertNotEqual(cwd, self.root)
            self.assertTrue((cwd / "src/A.cs").is_file())
            self.assertTrue((cwd / workspace.OUTPUT / "graph.json").is_file())
            self.assertFalse((cwd / ".deps").exists())
            self.assertFalse((cwd / ".git").exists())
            self.assertFalse((cwd / "src/Excluded.cs").exists())
            self.assertFalse((cwd / ".graphifyignore").exists())
            return subprocess.CompletedProcess(args, 0, stdout="A" * 9000, stderr="")
        with patch.object(store, "require_installed"), patch.object(store, "graphify", side_effect=query), redirect_stdout(StringIO()) as output:
            self.assertEqual(store.lookup(self.root, "def", ["A"]), 0)
        self.assertNotIn("A" * 8001, output.getvalue())
        self.assertIn("Выдача ограничена", output.getvalue())

    def test_private_provider_environment(self):
        with patch.dict("os.environ", {"OPENAI_API_KEY": "secret", "ANTHROPIC_API_KEY": "secret", "GRAPHIFY_BACKEND": "openai"}):
            env = runtime.local_env(self.root)
        self.assertNotIn("OPENAI_API_KEY", env)
        self.assertNotIn("ANTHROPIC_API_KEY", env)
        self.assertNotIn("GRAPHIFY_BACKEND", env)
        self.assertEqual(env["HOME"], str(self.root))
        self.assertEqual(env["GRAPHIFY_QUERY_LOG_DISABLE"], "1")

    def test_lookup_rejects_flag_injection(self):
        with self.assertRaises(workspace.GraphError):
            store.lookup(self.root, "query", ["--graph"])

    def test_install_reuses_existing_version(self):
        with patch.object(runtime, "installed", return_value=True), patch.object(runtime.venv.EnvBuilder, "create") as create, patch.object(subprocess, "run") as run, redirect_stdout(StringIO()):
            runtime.install(self.root)
        create.assert_not_called()
        run.assert_not_called()

    def test_html_requires_verified_javascript(self):
        with self.assertRaises(workspace.GraphError):
            html_export.offline_html("<html></html>", b"wrong hash")
        import base64
        import hashlib
        script = b"window.vis = {};"
        digest = base64.b64encode(hashlib.sha384(script).digest()).decode("ascii")
        html = f'<script src="{html_export.VIS_URL}" integrity="sha384-{digest}" crossorigin="anonymous"></script>'
        with patch.object(html_export, "VIS_SHA384", digest):
            result = html_export.offline_html(html, script)
            self.assertIn(script.decode(), result)
            self.assertNotIn("src=", result)
            with self.assertRaises(workspace.GraphError):
                html_export.offline_html(html + '<script src="https://example.invalid/x.js"></script>', script)


if __name__ == "__main__":
    unittest.main()
