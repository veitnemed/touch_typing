"""When requested, both Windows jobs together cover all original UI checks."""
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from app import check


class WindowsCheckGroups(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        (self.root / "Nabirashka-1.0.0.exe").touch()
        self.output = self.root / "proof"
        self.output.mkdir()
        self.enterContext(patch.object(check.platform, "system", return_value="Windows"))
        self.enterContext(patch.dict(os.environ, GITHUB_ACTIONS="true"))
        self.enterContext(patch.object(check.shutil, "which", return_value="pwsh"))
        self.runner = self.enterContext(patch.object(check.subprocess, "run"))
        self.runner.return_value.returncode = 0

    def scripts(self, *args):
        self.runner.reset_mock()
        check.check_ui(self.root, self.output, *args)
        return [Path(call.args[0][4]).name for call in self.runner.call_args_list]

    def test_isolated_groups_cover_every_script_once(self):
        all_scripts = self.scripts()
        self.assertCountEqual(all_scripts, [
            "Test-SelectionTraining.ps1", "Test-OrdinaryWpfLaunch.ps1",
            "Test-TypingReview.ps1", "Test-MenuEngineTransport.ps1", "test_course_reader.py",
        ])
        editor = self.scripts("editor")
        self.assertEqual(editor, ["Test-SelectionTraining.ps1"])
        desktop = self.scripts("desktop")
        self.assertIn("test_course_reader.py", desktop)
        course = self.root / "course"
        self.runner.assert_any_call(
            [str(course / "python/python.exe"), "-IB", "-X", "utf8",
             str(check.ROOT / "app/windows/test_course_reader.py"), str(course)],
            check=True, timeout=480)
        self.assertCountEqual(editor + desktop, all_scripts)
        self.assertFalse(set(editor).intersection(desktop))

    def test_failing_group_reports_failure(self):
        self.runner.return_value.returncode = 1
        for group in ("desktop", "editor"):
            with self.subTest(group=group), self.assertRaises(RuntimeError):
                self.scripts(group)

    def test_editor_keeps_previous_evidence(self):
        existing = self.output / "selection"
        existing.mkdir()
        self.scripts("editor")
        destination = Path(self.runner.call_args.args[0][-1])
        self.assertNotEqual(existing, destination)
        self.assertEqual(destination.parent.parent, self.output)
        self.assertEqual(destination.name, "selection")

    def test_no_ui_runs_on_a_personal_windows_desktop(self):
        with patch.dict(os.environ, GITHUB_ACTIONS="false"), self.assertRaises(RuntimeError):
            self.scripts("editor")
        self.runner.assert_not_called()


class LinuxPartitions(unittest.TestCase):
    def test_ubuntu_partitions_cover_each_window_once(self):
        self.assertEqual(check.GTK_SUITES, check.gtk_partition("1/1"))
        for count in (2, 3, 5, len(check.GTK_SUITES)):
            groups = [check.gtk_partition(f"{i}/{count}") for i in range(1, count + 1)]
            together = [suite for group in groups for suite in group]
            self.assertCountEqual(check.GTK_SUITES, together)
            self.assertEqual(len(together), len(set(together)))
            self.assertTrue(all((check.TESTS / (suite + ".py")).is_file() for suite in together))

    def test_invalid_or_empty_partitions_are_not_a_success(self):
        for value in ("", "0/3", "1/0", "4/3", "2", "1/2/3", "1/1000"):
            with self.subTest(value=value), self.assertRaises(ValueError):
                check.gtk_partition(value)
