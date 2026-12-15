"""Verify the program launched by install.sh, in a disposable desktop profile."""
from pathlib import Path
import json
import os
import shlex
import shutil
import subprocess
import tempfile
import unittest


class InstalledContents(unittest.TestCase):
    def setUp(self):
        engine = os.environ.get("TOUCH_TYPING_ENGINE")
        if not engine or Path(engine).parent.name != "engine":
            self.skipTest("Requires a packaged Linux build")
        self.bundle = Path(engine).resolve().parents[1]
        self.assertTrue((self.bundle / "install.sh").is_file())
        sandbox = tempfile.TemporaryDirectory(prefix="тест набирашки ")
        self.addCleanup(sandbox.cleanup)
        self.home = Path(sandbox.name)
        helper = self.home / "xdg-user-dir"
        helper.write_text('#!/bin/sh\nprintf "%s\\n" "$HOME/Desktop"\n')
        helper.chmod(0o755)
        self.env = {
            "PATH": f"{self.home}:/usr/bin:/bin",
            "HOME": str(self.home),
            "XDG_DATA_HOME": str(self.home / "data"),
            "XDG_CONFIG_HOME": str(self.home / "config"),
            "XDG_CACHE_HOME": str(self.home / "cache"),
            "GSETTINGS_BACKEND": "memory",
            "NABIRASHKA_UPDATE_OFFLINE": "1",
            "LANG": "C.UTF-8",
        }
        self.links = [self.home / folder / "com.veitnemed.TouchTyping.desktop"
                      for folder in ("Desktop", "data/applications")]

    def install(self, root):
        return subprocess.run(["bash", root / "install.sh"], cwd=self.home, env=self.env,
                              timeout=45, capture_output=True, text=True)

    def test_quick_start_is_readable_inside_the_package(self):
        guide = (self.bundle / "README.md").read_text(encoding="utf-8")
        for name in ("install.sh", "touch_typing.py", "check.sh"):
            self.assertIn("./" + name, guide)
            self.assertTrue(os.access(self.bundle / name, os.X_OK), name)
        self.assertNotIn("../README.md", guide)
        self.assertIn("Выписка из двух журналов", guide)
        self.assertIn("Ctrl+F", guide)

    def test_editor_checks_import_from_the_extracted_archive_alone(self):
        # Do not let the checkout provide missing helpers for the packaged tests.
        probe = subprocess.run(["/usr/bin/python3", "-B", "-s", "-c",
                                "from test_selection_live import EditorCase; import platform_linux; "
                                "print(platform_linux.__file__)"],
                               env=self.env | {"PYTHONPATH": os.pathsep.join([str(self.bundle), str(self.bundle / "qa")])},
                               cwd=self.home, text=True, capture_output=True, timeout=15)
        self.assertEqual(probe.returncode, 0, probe.stderr)
        self.assertEqual(str(self.bundle / "platform_linux.py"), probe.stdout.strip())

    def test_current_course_and_capture_checks_run_without_the_checkout_or_saved_profile(self):
        path = self.home / "profile"
        path.mkdir()
        marker = path / "progress.xml"
        marker.write_text("student data")
        env = self.env | {"PYTHONPATH": str(self.bundle), "NABIRASHKA_DEV_PROFILE": str(path),
                          "TOUCH_TYPING_QA_LEGACY_LIVE": "1", "TOUCH_TYPING_QA_DATA_ROOT": str(path),
                          "XDG_DATA_HOME": str(path)}
        for script in ("check_current_course.py", "test_live_capture_generation.py"):
            with self.subTest(script=script):
                result = subprocess.run(["/usr/bin/python3", "-B", "-s", self.bundle / "qa" / script],
                                        env=env, cwd=self.home, text=True, capture_output=True, timeout=35)
                self.assertEqual(result.returncode, 0, result.stderr)
                if script == "check_current_course.py":
                    self.assertEqual(json.loads(result.stdout),
                                     dict(cards=77, desktop="ubuntu", tested=["start", "first-hint", "leave"]))
        self.assertEqual(list(path.rglob("*")), [marker])
        self.assertEqual(marker.read_text(), "student data")

    def test_shortcuts_use_the_installed_assets(self):
        result = self.install(self.bundle)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(self.links[0].read_bytes(), self.links[1].read_bytes())
        command = next(line[5:] for line in self.links[0].read_text().splitlines() if line.startswith("Exec="))
        launch = shlex.split(command)
        installed = Path(launch[1]).parent
        self.assertEqual(installed.parent, self.home / "data/touch-typing/releases")
        expected = ["web/lake.jpg", "web/cinema.jpg", "web/night.jpg", "broadcast.py", "aircheck/wgn09.air", "aircheck/chronicle.json"]
        for name in expected:
            self.assertTrue((installed / name).is_file(), name)
        for directory in ("web", "aircheck", "arcade", "fonts", "sound"):
            for source in (self.bundle / directory).rglob("*"):
                if source.is_file():
                    target = installed / source.relative_to(self.bundle)
                    self.assertEqual(target.read_bytes(), source.read_bytes(), source.name)
        probe = subprocess.check_output([*launch, "--app-update-probe"], env=self.env,
                                        cwd=self.home, text=True, timeout=30)
        self.assertEqual(probe.strip(), (self.bundle / "VERSION").read_text().strip())

    def test_mismatched_engine_leaves_the_working_installation_alone(self):
        first = self.install(self.bundle)
        self.assertEqual(first.returncode, 0, first.stderr)
        shortcuts = [link.read_bytes() for link in self.links]
        releases = self.home / "data/touch-typing/releases"
        original = set(releases.iterdir())
        partial = shutil.copytree(self.bundle, self.home / "mixed versions")
        (partial / "VERSION").write_text("0.0.1\n")
        result = self.install(partial)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("версии", result.stderr.lower())
        self.assertEqual(shortcuts, [link.read_bytes() for link in self.links])
        self.assertEqual(original, set(releases.iterdir()))

    def test_unwritable_second_shortcut_does_not_redirect_the_first(self):
        # A directory with the same name is an unreplaceable target even as
        # root. It is user data and must not be removed during rollback.
        desktop, applications = self.links
        desktop.mkdir(parents=True)
        (desktop / "keep").write_text("мой файл")
        applications.parent.mkdir(parents=True)
        applications.write_text("прежняя версия")
        result = self.install(self.bundle)
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual("прежняя версия", applications.read_text())
        self.assertEqual("мой файл", (desktop / "keep").read_text())
        self.assertEqual([applications], list(applications.parent.iterdir()))
        self.assertEqual([desktop], list(desktop.parent.iterdir()))
        self.assertFalse(list((self.home / "data/touch-typing/releases").glob("*")))

    def test_failed_runtime_copy_does_not_leave_a_partial_install(self):
        partial = shutil.copytree(self.bundle, self.home / "missing module")
        (partial / "platform_linux.py").unlink()
        result = self.install(partial)
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(any(link.exists() for link in self.links))
        self.assertFalse(list((self.home / "data/touch-typing/releases").glob("*")))

    def test_partial_web_pack_does_not_replace_working_shortcuts(self):
        for link in self.links:
            link.parent.mkdir(parents=True)
            link.write_text("original")
        partial = self.home / "unpacked"
        partial.mkdir()
        for source in self.bundle.iterdir():
            if source.name not in ("web", "install.sh"):
                (partial / source.name).symlink_to(source)
        shutil.copyfile(self.bundle / "install.sh", partial / "install.sh")
        (partial / "web").mkdir()
        (partial / "web/lake.jpg").touch()
        shutil.copyfile(self.bundle / "web/cinema.jpg", partial / "web/cinema.jpg")
        result = self.install(partial)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("web/lake.jpg", result.stderr)
        self.assertEqual([link.read_text() for link in self.links], ["original", "original"])
        self.assertFalse((self.home / "data/touch-typing/releases").exists())
