"""Verify the standalone launcher's staged installation and offline path."""
import hashlib
from io import BytesIO
import json
from pathlib import Path
import sys
import tarfile
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
import run


class LauncherTest(unittest.TestCase):
    def setUp(self):
        self.temp = self.enterContext(tempfile.TemporaryDirectory())
        self.base = Path(self.temp)
        self.packages = self.base / "packages"
        self.packages.mkdir()
        self.enterContext(patch.object(run, "PACKAGES", self.packages))
        self.package = "linux-x64.tar.gz"
        self.name = f"touch-typing-v{run.VERSION}-{self.package}"
        self.payload = self.packages / self.name
        self.cache = self.base / "cache"

    def prepare(self, member="touch-typing-linux-x64/touch_typing.py"):
        body = b"print('verified')\n"
        with tarfile.open(self.payload, "w:gz") as archive:
            script = tarfile.TarInfo(member)
            script.size = len(body)
            script.mode = 0o755
            archive.addfile(script, BytesIO(body))
        data = self.payload.read_bytes()
        manifest = {"repository": run.REPOSITORY, "version": run.VERSION, "assets": [
            {"name": self.name, "size": len(data), "sha256": hashlib.sha256(data).hexdigest()}]}
        path = self.packages / "update.json"
        path.write_text(json.dumps(manifest), encoding="utf-8")
        return manifest

    def test_extract_and_start_offline_after_archive_is_removed(self):
        self.prepare()
        with patch.object(run, "build_opener") as opener:
            opener.return_value.open.side_effect = AssertionError("requires no network")
            initial = run.unpack(self.package, self.cache)
            self.payload.unlink()
            (self.packages / "update.json").unlink()
            self.assertEqual(run.unpack(self.package, self.cache), initial)
        self.assertIn("verified", initial.read_text())
        self.assertTrue(initial.stat().st_mode & 0o100)

    def test_rejects_bad_hash_without_writing_cache_manifest(self):
        self.prepare()
        payload = self.payload.read_bytes()
        self.payload.write_bytes(bytes([payload[0] ^ 1]) + payload[1:])
        with self.assertRaisesRegex(ValueError, "Контрольная сумма"):
            run.unpack(self.package, self.cache)
        self.assertFalse((self.cache / "update.json").exists())

    def test_rejects_archive_paths_outside_the_stage(self):
        self.prepare("../outside.txt")
        with self.assertRaisesRegex(ValueError, "Некорректный путь"):
            run.unpack(self.package, self.cache)
        self.assertFalse((self.cache / "update.json").exists())

    def test_checks_release_identity_and_duplicate_asset(self):
        metadata = self.prepare()
        with self.assertRaisesRegex(ValueError, "запрошенному выпуску"):
            run.asset_metadata({**metadata, "version": "0.0.0"}, self.name)
        metadata["assets"].extend(metadata["assets"])
        with self.assertRaisesRegex(ValueError, "однозначной записи"):
            run.asset_metadata(metadata, self.name)


if __name__ == "__main__":
    unittest.main()
