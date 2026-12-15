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

    def prepare(self, member="touch-typing-linux-x64/touch_typing.py", complete=True):
        prefix = "touch-typing-linux-x64/"
        entries = {member: b"print('verified')\n"}
        if complete:
            entries.update({prefix + file: body for file, body in {
                "VERSION": run.VERSION.encode(),
                "runtime-files.txt": b"755 touch_typing.py\n644 typing_keyboard.py\n",
                "typing_keyboard.py": b"# helper\n",
                "engine/TouchTyping.Engine": b"native runner",
                "engine/TouchTyping.Engine.dll": b"native assembly",
                "engine/libcoreclr.so": b"runtime",
            }.items()})
        with tarfile.open(self.payload, "w:gz") as archive:
            for name, body in entries.items():
                item = tarfile.TarInfo(name)
                item.size = len(body)
                item.mode = 0o755
                archive.addfile(item, BytesIO(body))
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

    def test_repairs_a_cache_missing_a_packaged_module_and_reopens_offline(self):
        self.prepare()
        with patch.object(run, "build_opener") as opener:
            opener.return_value.open.side_effect = AssertionError("requires no network")
            initial = run.unpack(self.package, self.cache)
            (initial.parent / "typing_keyboard.py").unlink()
            repaired = run.unpack(self.package, self.cache)
            self.assertNotEqual(initial, repaired)
            self.assertTrue(initial.is_file(), "do not replace files under a running process")
            self.assertTrue((repaired.parent / "typing_keyboard.py").is_file())
            self.payload.unlink()
            self.assertEqual(run.unpack(self.package, self.cache), repaired)

    def test_rejects_an_incomplete_archive_with_a_valid_checksum(self):
        self.prepare(complete=False)
        with self.assertRaisesRegex(ValueError, "неполную установку"):
            run.unpack(self.package, self.cache)
        self.assertFalse((self.cache / "update.json").exists())

    def test_repairs_wrong_version_and_requires_windows_runtime(self):
        self.prepare()
        initial = run.unpack(self.package, self.cache)
        (initial.parent / "VERSION").write_text("0.0.0", encoding="utf-8")
        self.assertNotEqual(run.unpack(self.package, self.cache), initial)
        windows = self.base / "windows"
        (windows / "engine").mkdir(parents=True)
        entry = f"Nabirashka-{run.VERSION}.exe"
        paths = (entry, entry + ".config", "engine/TouchTyping.Engine.exe",
                 "engine/TouchTyping.Engine.dll", "engine/coreclr.dll")
        for file in paths:
            (windows / file).write_bytes(b"fixture")
        self.assertTrue(run.usable_installation(windows, entry, windows=True))
        (windows / paths[-1]).unlink()
        self.assertFalse(run.usable_installation(windows, entry, windows=True))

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
