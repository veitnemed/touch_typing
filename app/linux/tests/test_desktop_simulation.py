"""Pointer navigation uses the same simulated windows and files as lesson shortcuts."""

import os
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine
from test_project_file_practice import active, chord


HOME = "/home/student"
PROJECT = HOME + "/project"
RECENT = "@recent-files"


def pointer(engine, action, path=""):
    return engine.call("lab-explorer-action", action=action, path=path)


def options(profile):
    return dict(app=profile, desktopProfile=profile, mode="sandbox", level=0, seconds=0, actionLimit=0,
                seed=0, routeKind="mission", guidance="guided", preserveDraft=True)


class DesktopSimulation(unittest.TestCase):
    def start(self, engine, profile):
        engine.call("configure", platform="linux" if profile == "ubuntu" else "windows", layout="EN")
        engine.call("lab-start", mission=profile + "-file-search-handoff", **options(profile))
        return engine.call("lab-resume")

    def test_file_manager_navigation_recent_and_draft_replay(self):
        for profile, dock in (("ubuntu", "gnome-dock"), ("windows", "desktop-taskbar")):
            with self.subTest(profile=profile), TemporaryDirectory() as root, \
                    patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": root}):
                engine = Engine(verify=True)
                try:
                    start = self.start(engine, profile)
                    home = pointer(engine, dock, "files")
                    file_window = active(home)["id"]
                    self.assertIn(PROJECT, [place["path"] for place in active(home)["fileManager"]["places"]])
                    project = pointer(engine, "manager-place", PROJECT)
                    self.assertEqual(active(project)["folder"], PROJECT)
                    self.assertEqual(active(pointer(engine, "manager-back"))["folder"], HOME)
                    self.assertEqual(active(pointer(engine, "manager-forward"))["folder"], PROJECT)
                    self.assertEqual(active(pointer(engine, "manager-up"))["folder"], HOME)
                    pointer(engine, "manager-back")
                    searching = pointer(engine, "manager-search")
                    self.assertEqual(active(searching)["focus"], "file-search")
                    for character in "notes":
                        engine.call("lab-key", key=character.upper(), pressed=True, text=character, nativeLayout="EN")
                        engine.call("lab-key", key=character.upper(), pressed=False)
                    selected = pointer(engine, "manager-select", PROJECT + "/notes.txt")
                    row = active(selected)
                    self.assertEqual((row["focus"], row["entries"][row["item"]]["path"]), ("file-results", PROJECT + "/notes.txt"))
                    opened = pointer(engine, "manager-open", PROJECT + "/notes.txt")
                    self.assertEqual((active(opened)["app"], active(opened)["url"]), ("code", PROJECT + "/notes.txt"))
                    self.assertEqual(active(pointer(engine, dock, "files"))["id"], file_window)
                    recent = pointer(engine, "manager-place", RECENT)
                    row = active(recent)
                    self.assertTrue(row["fileManager"]["recent"])
                    self.assertFalse(row["fileManager"]["canGoUp"])
                    expected = ["Рабочий стол", "Загрузки", "Документы", "Изображения"] if profile == "windows" else []
                    self.assertEqual([item["title"] for item in row["entries"]], expected + ["notes.txt"])
                    self.assertTrue(row["entries"][-1]["detail"])
                    self.assertEqual(recent["solved"], start["solved"])
                    self.assertTrue(engine.call("lab-stop")["saved"])
                finally:
                    engine.close()
                engine = Engine(verify=True)
                try:
                    restored = engine.call("lab-start", **(options(profile) | {"continue": True}))
                    restored_file = active(restored)
                    self.assertEqual((restored_file["id"], restored_file["folder"], restored_file["entries"]),
                                     (file_window, RECENT, row["entries"]))
                finally:
                    engine.close()

    def test_gnome_overview_reactivates_separate_window_with_no_shortcut_credit(self):
        with TemporaryDirectory() as root, patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": root}):
            engine = Engine(verify=True)
            try:
                start = self.start(engine, "ubuntu")
                files = active(pointer(engine, "gnome-dock", "files"))["id"]
                pointer(engine, "manager-place", PROJECT)
                code = active(pointer(engine, "gnome-dock", "code"))["id"]
                self.assertEqual(active(pointer(engine, "gnome-maximize", code))["state"], "maximized")
                minimized = pointer(engine, "gnome-minimize", code)
                self.assertEqual(active(minimized)["id"], files)
                self.assertTrue(pointer(engine, "gnome-overview")["scene"]["overview"])
                restored = pointer(engine, "gnome-preview", code)
                self.assertEqual((active(restored)["id"], active(restored)["state"], restored["scene"]["overview"]),
                                 (code, "maximized", False))
                pointer(engine, "gnome-overview")
                moved = pointer(engine, "gnome-workspace", "1")
                self.assertTrue(moved["scene"]["overview"])
                self.assertEqual(moved["scene"]["workspace"], 1)
                self.assertEqual(pointer(engine, "gnome-workspace", "0")["scene"]["workspace"], 0)
                restored = pointer(engine, "gnome-dock", "files")
                self.assertEqual((active(restored)["id"], active(restored)["folder"], restored["solved"]),
                                 (files, PROJECT, start["solved"]))
                pointer(engine, "manager-place", HOME)
                self.assertEqual(chord(engine, "Super+4")["solved"], start["solved"] + 1)
            finally:
                engine.close()


if __name__ == "__main__":
    unittest.main()
