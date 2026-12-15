"""Disposable input for the pre-archive inventory, no platform application is started."""
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from app import verify_desktop_stage as stage


class DesktopStage(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(TemporaryDirectory()))
        self.script = self.root / "launch.sh"
        self.script.write_text("echo ready\n")

    def test_only_declared_files(self):
        stage.match(*stage.inventory(self.root), {"launch.sh"})
        (self.root / "notes.txt").write_text("private")
        with self.assertRaisesRegex(ValueError, "Unexpected"):
            stage.match(*stage.inventory(self.root), {"launch.sh"})

    def test_missing_file(self):
        with self.assertRaisesRegex(ValueError, "Missing"):
            stage.match(*stage.inventory(self.root), {"launch.sh", "install.sh"})

    def test_empty_file(self):
        self.script.write_text("")
        with self.assertRaisesRegex(ValueError, "nonempty"):
            stage.inventory(self.root)

    def test_empty_directory(self):
        (self.root / "unused").mkdir()
        with self.assertRaisesRegex(ValueError, "directory"):
            stage.match(*stage.inventory(self.root), {"launch.sh"})

    def test_rejects_ambiguous_and_local_paths(self):
        for name in (".env", ".git/config", "qa/../a", "qa/.hidden", "/tmp/test", "d:/item", "dir\\name",
                     "old ", "bad.", "bad\nkey", "qa/PROGRESS.xml", "secret.pem", "user.PFX", "debug.pdb",
                     "cache.sqlite", "id_rsa", "config.key", "logs/run.log"):
            with self.subTest(name=name), self.assertRaises(ValueError):
                stage.check_name(name)

    def test_link_to_file(self):
        (self.root / "link").symlink_to(self.script)
        with self.assertRaisesRegex(ValueError, "regular"):
            stage.inventory(self.root)

    def test_second_link(self):
        (self.root / "other").hardlink_to(self.script)
        with self.assertRaisesRegex(ValueError, "regular"):
            stage.inventory(self.root)

    def test_case_collision(self):
        (self.root / "LAUNCH.SH").write_text("echo other")
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            stage.inventory(self.root)

    def test_credentials_in_an_expected_text_file_are_not_printed(self):
        for value in ("-----BEGIN PRIVATE KEY-----", "-----BEGIN OPENSSH PRIVATE KEY-----", "ghp_" + "a" * 40):
            self.script.write_text("key=" + value)
            with self.assertRaisesRegex(ValueError, "credential") as caught:
                stage.inventory(self.root)
            self.assertNotIn(value, str(caught.exception))

    def test_runtime_is_named_by_the_self_contained_package(self):
        runtime = ".NETCoreApp,Version=v10.0/linux-x64"
        target = {"TouchTyping.Engine/3.4.0": {"runtime": {"TouchTyping.Engine.dll": {}}},
                  "runtimepack/example": {"native": {"runtimes/linux-x64/native/libcoreclr.so": {}}}}
        deps = {"runtimeTarget": {"name": runtime}, "targets": {runtime: target}}
        files = stage.engine_files(deps, "ubuntu", "3.4.0")
        self.assertIn("engine/libcoreclr.so", files)
        self.assertIn("engine/TouchTyping.Engine.dll", files)
        with self.assertRaisesRegex(ValueError, "version"):
            stage.engine_files(deps, "ubuntu", "3.4.1")
        del target["runtimepack/example"]
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            stage.engine_files(deps, "ubuntu", "3.4.0")
