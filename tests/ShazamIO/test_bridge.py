"""Offline tests for bridge protocol. Does not require the actual ShazamIO package."""
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

BRIDGE = Path(__file__).resolve().parents[2] / "src" / "Passarinho.App" / "ShazamIO" / "recognize.py"


class BridgeTests(unittest.TestCase):
    def run_bridge(self, mode, args=None, stdin=None):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "shazamio.py").write_text('''
import os
class RateLimited(Exception): pass
class Shazam:
    async def __aenter__(self): return self
    async def __aexit__(self, *args): pass
    async def recognize(self, path):
        assert path.is_file()
        print("debug log")
        mode = os.environ["MOCK_MODE"]
        if mode == "rate": raise RateLimited("429")
        if mode == "error": raise OSError("offline")
        if mode == "invalid": return []
        if mode == "miss": return {"matches": []}
        return {"matches": [{"id": "1"}], "track": {"title": "Maré", "subtitle": "Artista"}}
''', encoding="utf-8")
            metadata = root / "shazamio-0.9.0.dist-info"
            metadata.mkdir()
            (metadata / "METADATA").write_text("Name: shazamio\nVersion: 0.9.0\n", encoding="utf-8")
            clip = root / "áudio com espaço.wav"
            clip.write_bytes(b"test")
            env = dict(os.environ, PYTHONPATH=folder, MOCK_MODE=mode, PYTHONIOENCODING="utf-8")
            if stdin is not None:
                stdin = stdin.replace("{clip}", str(clip))
            return subprocess.run([sys.executable, str(BRIDGE), *(args if args is not None else [str(clip)])], env=env, capture_output=True, text=True, encoding="utf-8", timeout=5, input=stdin)

    def test_match(self):
        p = self.run_bridge("match")
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertEqual(json.loads(p.stdout)["track"]["title"], "Maré")
        self.assertIn("debug log", p.stderr)

    def test_miss(self):
        p = self.run_bridge("miss")
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertEqual(json.loads(p.stdout), {"matches": []})

    def test_rate_limit(self):
        p = self.run_bridge("rate")
        self.assertEqual(p.returncode, 1)
        self.assertIn("RateLimited", p.stderr)
        self.assertEqual(p.stdout, "")

    def test_network_error(self):
        p = self.run_bridge("error")
        self.assertEqual(p.returncode, 1)
        self.assertIn("OSError", p.stderr)

    def test_invalid_response(self):
        p = self.run_bridge("invalid")
        self.assertEqual(p.returncode, 1)
        self.assertIn("ValueError", p.stderr)

    def test_setup_check(self):
        p = self.run_bridge("match", ["--check"])
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertEqual(json.loads(p.stdout), {"ready": True})

    def test_serve_keeps_running(self):
        p = self.run_bridge("match", ["--serve"], stdin="{clip}\n\n{clip}\n")
        self.assertEqual(p.returncode, 0, p.stderr)
        lines = [json.loads(l) for l in p.stdout.splitlines()]
        self.assertEqual(lines[0], {"ready": True})
        self.assertEqual(len(lines), 3)
        self.assertTrue(all(l["ok"] and l["result"]["track"]["title"] == "Maré" for l in lines[1:]))
        self.assertIn("debug log", p.stderr)

    def test_serve_error_does_not_stop(self):
        p = self.run_bridge("rate", ["--serve"], stdin="{clip}\n{clip}\n")
        self.assertEqual(p.returncode, 0, p.stderr)
        lines = [json.loads(l) for l in p.stdout.splitlines()]
        self.assertEqual(len(lines), 3)
        self.assertFalse(lines[1]["ok"])
        self.assertIn("RateLimited", lines[1]["error"])


if __name__ == "__main__":
    unittest.main(verbosity=2)
