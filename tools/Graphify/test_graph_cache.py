import json
from pathlib import Path
import subprocess
import tempfile
from unittest.mock import patch

import graph_cache as cache
import graph_workspace as workspace
from test_graph_fixture import GraphFixture


class GraphCacheTests(GraphFixture):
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


    def test_invalid_publication_paths_preserve_existing_cache(self):
        graph, _ = self.ensure()
        original_graph = graph.read_bytes()
        manifest = graph.parent / workspace.MANIFEST
        original_manifest = manifest.read_bytes()
        self.write("src/A.cs", "class A { int X; }")
        with tempfile.TemporaryDirectory() as external:
            target = Path(external) / "target"
            target.write_bytes(original_manifest)
            for path in (manifest, graph.parent / "graph.html"):
                with self.subTest(path=path.name):
                    if path.exists():
                        path.unlink()
                    try:
                        path.symlink_to(target)
                    except OSError:
                        self.skipTest("creating symlinks requires permission on this computer")
                    with self.assertRaises(workspace.GraphError):
                        self.ensure(force=True)
                    self.assertEqual(graph.read_bytes(), original_graph)
                    self.assertEqual(manifest.read_bytes(), original_manifest)
                    self.assertEqual(target.read_bytes(), original_manifest)
                    self.assertTrue(path.is_symlink())
                    path.unlink()
                    if path == manifest:
                        path.write_bytes(original_manifest)


    def test_manifest_write_failure_rolls_back_graph_and_keeps_html(self):
        graph, _ = self.ensure()
        manifest = graph.parent / workspace.MANIFEST
        html = graph.parent / "graph.html"
        html.write_text("previous view", encoding="utf-8")
        original_graph, original_manifest = graph.read_bytes(), manifest.read_bytes()
        self.write("src/A.cs", "class A { int X; }")
        original_write = cache.atomic_write
        def fail_manifest(path, content):
            if path == manifest:
                raise PermissionError("simulated manifest refusal")
            original_write(path, content)
        def changed_extract(*args):
            result = self.fake_extract(*args)
            target = args[2] / workspace.OUTPUT / "graph.json"
            target.write_text(json.dumps({"nodes": [{"id": "new", "source_file": "src/A.cs"}], "links": []}))
            return result
        with patch.object(cache, "atomic_write", side_effect=fail_manifest):
            with self.assertRaises(workspace.GraphError):
                self.ensure(effect=changed_extract)
        self.assertEqual(graph.read_bytes(), original_graph)
        self.assertEqual(manifest.read_bytes(), original_manifest)
        self.assertEqual(html.read_text(), "previous view")
        self.assertFalse((graph.parent / ".lce-write.lock").exists())


    def test_publication_lock_prevents_overlapping_writes(self):
        graph, _ = self.ensure()
        original = graph.read_bytes()
        with cache.publication_lock(self.root):
            with self.assertRaises(workspace.GraphError):
                self.ensure(force=True)
            self.assertEqual(graph.read_bytes(), original)
        self.assertEqual(self.ensure(force=True)[1], 1)
