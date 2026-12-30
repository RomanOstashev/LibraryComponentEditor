import json
from pathlib import Path
import tempfile

import graph_workspace as workspace
from test_graph_fixture import GraphFixture


class GraphWorkspaceTests(GraphFixture):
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


    def test_cyclic_symlink_rejected_cleanly(self):
        path = self.root / "src/Loop.cs"
        try:
            path.symlink_to(path.name)
        except OSError:
            self.skipTest("creating symlinks requires permission on this computer")
        with self.assertRaises(workspace.GraphError):
            workspace.source_files(self.root)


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
