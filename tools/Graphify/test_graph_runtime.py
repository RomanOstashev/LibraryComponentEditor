import subprocess
from contextlib import redirect_stdout
from io import StringIO
from unittest.mock import patch

import graph_html as html_export
import graph_runtime as runtime
import graph_store as store
import graph_workspace as workspace
from test_graph_fixture import GraphFixture


class GraphRuntimeTests(GraphFixture):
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
