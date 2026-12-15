"""Negative cases for release verification. Never launch the Windows entry point."""
import json
from pathlib import Path
import tempfile
import unittest
import zipfile

from app.verify_windows_archive import verify


class WindowsArchiveTests(unittest.TestCase):
    version = "3.0.0"
    sha = "a" * 40
    entry = "Nabirashka-3.0.0.exe"

    def setUp(self):
        self.path = Path(self.enterContext(tempfile.TemporaryDirectory())) / "bundle.zip"
        pe = b"MZ" + bytes(58) + (64).to_bytes(4, "little") + b"PE\0\0\x64\x86"
        runtime = ".NETCoreApp,Version=v10.0/win-x64"
        self.files = {name: b"test" for name in (
            self.entry + ".config", "engine/TouchTyping.Engine.runtimeconfig.json", "engine/coreclr.dll",
            "engine/LICENSE.TXT", "engine/THIRD-PARTY-NOTICES.TXT", "fonts/Roboto-Regular.ttf",
            "fonts/DejaVuSansMono.ttf", "aircheck/chronicle.json", "aircheck/wgn09.air", "web/lake.jpg",
            "web/night.jpg", "web/cinema.jpg",
        )}
        self.files.update({
            self.entry: pe + (self.version + "+" + self.sha + "\0").encode("utf-16le"),
            "BUILD_SHA": self.sha.encode(),
            "README.md": b"Open Start-Live.cmd",
            "START-RU.txt": f"Start-Live.cmd or {self.entry}".encode("utf-8-sig"),
            "engine/TouchTyping.Engine.exe": pe,
            "engine/TouchTyping.Engine.dll": pe,
            "engine/TouchTyping.Engine.deps.json": json.dumps({
                "runtimeTarget": {"name": runtime}, "targets": {runtime: {"TouchTyping.Engine/3.0.0": {}}}
            }).encode(),
            "Start-Live.cmd": f'"%~dp0{self.entry}" --live'.encode(),
            "Start-Workday.cmd": f'"%~dp0{self.entry}" --windows'.encode(),
        })

    def pack(self, **changes):
        with zipfile.ZipFile(self.path, "w") as archive:
            for name, data in (self.files | changes).items():
                archive.writestr(name, data)

    def test_exact_bundle_and_corrupted_bytes(self):
        self.pack()
        self.assertEqual(len(self.files), verify(self.path, self.version, self.sha))
        self.path.write_bytes(self.path.read_bytes().replace(b"test", b"oops", 1))
        with self.assertRaisesRegex(ValueError, "CRC"):
            verify(self.path, self.version, self.sha)

    def test_unusable_or_unintended_bundle(self):
        for name, value in (("BUILD_SHA", b"b" * 40), ("Start-Live.cmd", b"old"),
                            ("README.md", b"Start-Live.cmd ../README.md"),
                            ("START-RU.txt", b"Start-Live.cmd Nabirashka-2.9.39.exe"),
                            ("README.md", b""), ("START-RU.txt", b"missing launcher"),
                            (self.entry, b"wrong arch"), ("engine/TouchTyping.Engine.dll", b""),
                            ("BUILD_sha", b"collision"), ("progress.xml", b"private"),
                            ("other.exe", b"old"), ("engine/.env", b"local")):
            with self.subTest(name=name), self.assertRaises(ValueError):
                self.pack(**{name: value})
                verify(self.path, self.version, self.sha)
