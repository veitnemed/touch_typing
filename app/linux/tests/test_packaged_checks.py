"""The packaged runtime must be the only provider of desktop modules."""
from io import StringIO
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

from app import check
import run_engine_suites


class LinuxBundle(unittest.TestCase):
    def setUp(self):
        sandbox = tempfile.TemporaryDirectory(prefix="проверка сборки ")
        self.addCleanup(sandbox.cleanup)
        self.root = Path(sandbox.name)
        self.bundle = self.root / "bundle"
        engine = self.bundle / "engine" / "TouchTyping.Engine"
        engine.parent.mkdir(parents=True)
        engine.touch(mode=0o755)
        manifest = self.bundle / "runtime-files.txt"
        shutil.copyfile(check.ROOT / "app/linux" / manifest.name, manifest)
        for row in manifest.read_text().splitlines():
            mode, name = row.split(maxsplit=1)
            (self.bundle / name).touch(mode=int(mode, 8))

    def test_source_and_current_directory_cannot_mask_a_missing_module(self):
        name = "studio_widgets.py"
        (self.root / name).touch()
        checkout = check.ROOT / "app/linux"
        with patch.dict(os.environ, PYTHONPATH=str(checkout)):
            env = check.test_environment(self.bundle)
        self.assertNotIn(str(checkout), env["PYTHONPATH"].split(os.pathsep))
        probe = [sys.executable, "-B", "-c",
                 "from importlib.util import find_spec; m=find_spec('studio_widgets'); print(m and m.origin)"]
        def find_module():
            return subprocess.check_output(probe, cwd=self.root, env=env, text=True, timeout=10).strip()
        self.assertEqual(find_module(), str(self.bundle / name))
        (self.bundle / name).unlink()
        self.assertEqual(find_module(), "None")
        with self.assertRaisesRegex(ValueError, name):
            check.test_environment(self.bundle)

    def test_partial_manifest_cannot_exempt_a_missing_file(self):
        m = self.bundle / "runtime-files.txt"
        m.write_text(m.read_text().replace("644 studio_widgets.py\n", ""))
        (self.bundle / "studio_widgets.py").unlink()
        with self.assertRaisesRegex(ValueError, m.name):
            check.test_environment(self.bundle)

    def test_link_to_checkout_is_not_a_packaged_module(self):
        module = self.bundle / "lab_view.py"
        module.unlink()
        module.symlink_to(check.ROOT / "app/linux" / module.name)
        with self.assertRaisesRegex(ValueError, module.name):
            check.test_environment(self.bundle)

    def test_non_executable_engine_and_launcher_are_not_a_ready_bundle(self):
        for name in ("engine/TouchTyping.Engine", "touch_typing.py", "check.sh"):
            with self.subTest(name=name):
                file = self.bundle / name
                file.chmod(0o644)
                with self.assertRaisesRegex(ValueError, name):
                    check.test_environment(self.bundle)
                file.chmod(0o755)


class DiagnosticStatus(unittest.TestCase):
    def setUp(self):
        from qa_runner import SETTINGS_CHECKS
        sandbox = tempfile.TemporaryDirectory()
        self.addCleanup(sandbox.cleanup)
        self.path = Path(sandbox.name) / "report.json"
        self.rows = {name: dict(name=name, status="passed") for name in SETTINGS_CHECKS}
        self.rows["live-course"]["summary"] = dict(desktop="ubuntu", cards=77,
                                                   tested=["start", "first-hint", "leave"])

    def message(self, status="passed", success=True, checks=None):
        from qa_runner import diagnostic_result
        data = dict(status=status, checks=list(self.rows.values()) if checks is None else checks)
        self.path.write_text(json.dumps(data))
        return diagnostic_result(self.path, success)

    def test_complete_timed_run_includes_the_current_course_count(self):
        self.assertIn("Открыто занятий Live в профиле Ubuntu — 77", self.message())
        self.assertIn(str(self.path), self.message())
        self.assertNotIn("Проверки пройдены", self.message(success=False))
        self.assertNotIn("Проверки пройдены", self.message("running"))

    def test_missing_repeated_or_failed_steps_do_not_pass(self):
        rows = list(self.rows.values())
        for checks in ([], [self.rows["live-course"]], rows + [rows[0]], rows + [None], [{"name": []}]):
            with self.subTest(checks=checks):
                self.assertNotIn("Проверки пройдены", self.message(checks=checks))
        for key in self.rows:
            self.rows[key]["status"] = "failed"
            self.assertNotIn("Проверки пройдены", self.message(), key)
            self.rows[key]["status"] = "passed"
        self.rows["native-180-seconds"]["status"] = "failed"
        self.assertIn("трёхминутное занятие", self.message("failed", False))
        self.rows["live-course"]["status"] = "failed"
        self.assertIn("подсказки", self.message("failed", False))

    def test_incomplete_course_summary_is_not_a_success(self):
        summary = self.rows["live-course"]["summary"]
        for changes in (dict(cards=0), dict(cards=True), dict(cards="77"), dict(desktop=""), dict(tested=[])):
            self.rows["live-course"]["summary"] = summary | changes
            self.assertNotIn("Проверки пройдены", self.message(), changes)

    def test_unreadable_and_blocked_reports_identify_the_next_step(self):
        from qa_runner import diagnostic_result
        self.assertIn(str(self.path.parent), diagnostic_result(self.path, False))
        for raw in ("[", "{}", "null", '{"status":"blocked","missing":88}'):
            self.path.write_text(raw)
            self.assertNotIn("Проверки пройдены", diagnostic_result(self.path, False))
        self.path.write_text(json.dumps(dict(status="blocked", missing=["gnome-shell", "gsettings"])))
        self.assertIn("gnome-shell, gsettings", diagnostic_result(self.path, False))


class TestReporting(unittest.TestCase):
    def test_skips_are_explained_and_fail_strict_acceptance(self):
        class MissingDependency(unittest.TestCase):
            def test_seek(self):
                self.skipTest("audio element missing")
        for strict in (True, False):
            stream = StringIO()
            self.assertEqual(run_engine_suites.run(MissingDependency("test_seek"), strict=strict,
                                                    stream=stream), not strict)
            self.assertIn(".test_seek — audio element missing", stream.getvalue())

    def test_an_empty_run_never_passes(self):
        self.assertFalse(run_engine_suites.run(unittest.TestSuite(), strict=False, stream=StringIO()))

    def test_failures_propagate_without_strict_mode(self):
        class Broken(unittest.TestCase):
            def test_content(self):
                self.fail("wrong file")
        self.assertFalse(run_engine_suites.run(Broken("test_content"), strict=False, stream=StringIO()))
