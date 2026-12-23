"""Learning plans through the practice protocol shared by the two desktop clients."""
import os
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET

from platform_linux import Engine, EngineError


class LearningJourneyTest(unittest.TestCase):
    def setUp(self):
        root = tempfile.TemporaryDirectory()
        self.addCleanup(root.cleanup)
        self.file = Path(root.name) / "TouchTypingStudio-QA" / "progress.xml"
        env = patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": root.name})
        env.start()
        self.addCleanup(env.stop)
        self.engine = self.open_engine()

    def open_engine(self):
        engine = Engine(verify=True)
        self.addCleanup(engine.close)
        return engine

    def select(self, goal="fluency", layout="EN", desktop="ubuntu"):
        return self.engine.call("journey-select", goal=goal, layout=layout, desktopProfile=desktop)

    def state(self):
        return self.engine.call("journey-state")

    def tap(self, engine, mode, keys):
        for key in keys:
            engine.call(mode + "-key", key=key, pressed=True)
        for key in reversed(keys):
            state = engine.call(mode + "-key", key=key, pressed=False)
        return state

    def test_every_goal_layout_and_desktop_contains_launchable_targets(self):
        initial = self.state()
        self.assertEqual((initial["goal"], initial["steps"], initial["next"], initial["xp"]), (None, [], None, 0))
        self.assertFalse(self.file.exists())
        lessons = {r["id"] for r in self.engine.call("library")["typing"]["lessons"]}
        routes = set()
        for desktop in ("windows", "ubuntu"):
            missions = {m["id"]: m for m in self.engine.call("lab-catalog", desktopProfile=desktop)["missions"]}
            for layout in ("RU", "EN"):
                for goal in initial["goals"]:
                    plan = self.select(goal["id"], layout, desktop)
                    self.assertEqual((plan["goal"], plan["layout"], plan["done"], plan["total"], plan["xp"]),
                                     (goal["id"], layout, 0, 5, 0))
                    self.assertEqual(plan["next"], plan["steps"][0])
                    self.assertEqual(len({s["id"] for s in plan["steps"]}), 5)
                    routes.add(tuple(s["id"] for s in plan["steps"]))
                    kinds = {s["kind"] for s in plan["steps"]}
                    self.assertTrue({"typing", "live"} <= kinds)
                    for step in plan["steps"]:
                        if step["kind"] == "typing":
                            self.assertIn(step["target"], lessons)
                            self.assertIn("-" + layout.lower() + "-", step["target"])
                        elif step["kind"] == "live":
                            mission = missions[step["mission"]]
                            self.assertEqual((step["target"], step["title"], step["level"]),
                                             (mission["app"], mission["title"], mission["level"]))
        self.assertGreaterEqual(len(routes), 8)
        before = self.file.read_bytes()
        for goal, layout in [("unknown", "EN"), ("office", "QQ")]:
            with self.assertRaises(EngineError):
                self.select(goal, layout)
        self.assertEqual(self.file.read_bytes(), before)
        self.assertEqual(self.open_engine().call("journey-state")["goal"], "keyboard")

    def test_preview_matches_the_chosen_route_without_changing_an_existing_plan(self):
        saved = self.select("office", "RU", "windows")
        preview = self.engine.call("journey-state", layout="EN", desktopProfile="windows")
        self.assertEqual((preview["goal"], preview["layout"], preview["steps"]),
                         ("office", "RU", saved["steps"]))
        for goal in preview["goals"]:
            started = self.select(goal["id"], "EN", "windows")
            self.assertEqual(goal["steps"], [{"title": step["title"], "kind": step["kind"]}
                                            for step in started["steps"]])

    def test_typing_accuracy_retry_and_independent_review(self):
        mode = self.select()["next"]["target"]
        def start():
            return self.engine.call("typing-start", mode=mode, seed=1, cycles=1)
        partial = start()
        self.engine.call("typing-key", text=partial["after"][0])
        self.engine.call("typing-stop")
        self.assertEqual((self.state()["done"], self.state()["xp"]), (0, 0))

        state = start()
        state = self.engine.call("typing-key", text=state["after"][0])
        for _ in range(state["progressTotal"] // 10):
            self.engine.call("typing-key", text="?")
        while not state["finished"]:
            state = self.engine.call("typing-key", text=state["after"][0])
        saved = self.engine.call("typing-result")["state"]
        plan = self.state()
        self.assertEqual((plan["done"], plan["xp"], plan["next"]["target"]), (0, 20, mode))
        self.assertIn("Последняя точность", plan["next"]["description"])
        state = self.engine.call("typing-review-start", sourceId=saved["attemptId"])
        while not state["finished"]:
            state = self.engine.call("typing-key", text=state["after"][0])
        self.assertEqual((self.state()["done"], self.state()["xp"]), (0, 40))

        state = start()
        while not state["finished"]:
            state = self.engine.call("typing-key", text=state["after"][0])
        for _ in range(2):
            self.engine.call("typing-stop")
            self.engine.call("typing-result")
        plan = self.open_engine().call("journey-state")
        self.assertEqual((plan["done"], plan["xp"], plan["next"]["target"]), (1, 60, "lesson:stamina-en-50"))
        self.assertEqual(self.select("office")["done"], 0)
        self.assertEqual(self.select()["done"], 1)
        self.assertEqual(self.select(layout="RU")["done"], 0)

    def test_unlimited_practice_threshold_and_finite_interruption(self):
        self.select()
        for mode, infinite, count, xp in [("English", True, 59, 0), ("English", True, 60, 20),
                                          ("Digits", True, 60, 40), ("Digits", False, 60, 40)]:
            state = self.engine.call("typing-start", mode=mode, infinite=infinite, seed=4)
            for _ in range(count):
                glyph = state["expected"] if mode == "Digits" else state["after"][0]
                state = self.engine.call("typing-key", text=glyph)
            self.engine.call("typing-stop")
            self.assertEqual((self.state()["done"], self.state()["xp"]), (0, xp))

    def test_completed_live_not_counted_again_as_shortcut_and_racing_profiles(self):
        self.select("developer")
        # Only this isolated QA worker replays the archived code-guide.
        with patch.dict(os.environ, TOUCH_TYPING_QA_LEGACY_LIVE="1"):
            lab = self.open_engine()
        shortcuts = self.open_engine()
        state = lab.call("lab-start", app="code", mode="sandbox", level=0, seconds=0,
                         actionLimit=1, mission="code-guide", singleSession=True, seed=0)
        self.assertEqual(state["task"]["keys"], "Ctrl+P")
        lab.call("lab-resume")
        shortcuts.call("shortcut-start", ids=["tab-new"], limit=5)
        def do_live():
            state = self.tap(lab, "lab", ["RCtrl", "P"])
            self.assertTrue(state["finished"])
            for _ in range(2):
                lab.call("lab-result")
                lab.call("lab-stop")
        def do_shortcuts():
            for _ in range(5):
                state = self.tap(shortcuts, "shortcut", ["RCtrl", "T"])
            self.assertTrue(state["finished"])
        with ThreadPoolExecutor(max_workers=2) as pool:
            writes = [pool.submit(action) for action in (do_live, do_shortcuts)]
            for write in writes:
                write.result()
        plan = self.state()
        self.assertEqual((plan["xp"], plan["done"]), (30, 1))
        self.assertTrue(next(s for s in plan["steps"] if s["target"] == "code")["done"])
        keyboard = self.select("keyboard")
        self.assertEqual((keyboard["steps"][0]["done"], keyboard["done"], keyboard["xp"]), (True, 1, 30))

    def test_failed_goal_and_typing_writes_publish_only_after_a_successful_retry(self):
        plan = self.select()
        before = self.file.read_bytes()
        mode = plan["next"]["target"]
        independent = self.open_engine()
        state = self.engine.call("typing-start", mode=mode)
        while state["progressDone"] + 1 < state["progressTotal"]:
            state = self.engine.call("typing-key", text=state["after"][0])
        blocker = self.file.with_suffix(".xml.writing")
        blocker.mkdir()
        try:
            with self.assertRaises(EngineError):
                self.select("developer")
            self.engine.call("typing-key", text=state["after"][0])
            self.assertTrue(self.engine.storage_error)
            self.assertEqual(self.file.read_bytes(), before)
            self.assertEqual(independent.call("journey-state"), plan)
        finally:
            blocker.rmdir()
        self.engine.call("typing-stop")
        self.engine.call("typing-stop")
        saved = independent.call("journey-state")
        self.assertEqual((saved["goal"], saved["done"], saved["xp"]), ("fluency", 1, 20))
        self.assertEqual(self.select("developer")["xp"], 20)

    def test_shortcut_write_recovery_keeps_every_earned_action_once(self):
        self.select("keyboard")
        self.engine.call("shortcut-start", ids=["tab-new"], limit=5)
        independent = self.open_engine()
        blocker = self.file.with_suffix(".xml.writing")
        blocker.mkdir()
        try:
            for _ in range(2):
                self.tap(self.engine, "shortcut", ["RCtrl", "T"])
            self.assertTrue(self.engine.storage_error)
            self.assertEqual(independent.call("journey-state")["xp"], 0)
        finally:
            blocker.rmdir()
        self.tap(self.engine, "shortcut", ["RCtrl", "T"])
        self.assertEqual(independent.call("journey-state")["xp"], 6)
        blocker.mkdir()
        try:
            for _ in range(2):
                self.tap(self.engine, "shortcut", ["RCtrl", "T"])
            self.assertTrue(self.engine.call("shortcut-state")["finished"])
            self.assertEqual(independent.call("journey-state")["done"], 0)
        finally:
            blocker.rmdir()
        for _ in range(2):
            self.engine.call("shortcut-result")
        plan = independent.call("journey-state")
        self.assertEqual((plan["done"], plan["xp"]), (1, 10))
        self.assertEqual(len(ET.parse(self.file).findall("./ShortcutHistory/ShortcutAttempt")), 5)

    def test_old_profile_import_and_history_rotation(self):
        self.file.parent.mkdir()
        root = ET.Element("StudioProfile")
        def rows(name, item, records):
            container = ET.SubElement(root, name)
            for record in records:
                row = ET.SubElement(container, item)
                for key, value in record.items():
                    ET.SubElement(row, key).text = str(value)
        date = "2025-01-01T10:00:00"
        result = dict(Activity="TypingPractice", Task="English", Count=70, Completed="true", Date=date)
        rows("Results", "TypingResult", [result, result | {"Activity": "ContinuousEnglish"},
             result | {"Completed": "false"}, result | {"Activity": "Campaign"},
             result | {"Activity": "ContinuousRussian", "Date": "2025-01-02T10:00:00"},
             result | {"Activity": "ContinuousRussian", "Count": 12, "Date": "2025-01-03T10:00:00"}])
        live = dict(Session="old", App="terminal", Solved=5, Completed="true", DesktopEnvironment="windows")
        rows("LabSessions", "LabSessionRecord", [live, live | {"Session": "idle", "Solved": 0}])
        rows("LabRecords", "LabSessionRecord", [live, live | {"Session": "archived", "App": "code"}])
        key = dict(Session="keys", Skill="tab-new", Correct="true", InputMode="exact")
        rows("ShortcutHistory", "ShortcutAttempt", [key] * 5000 +
             [key | {"InputMode": "substitute"}, key | {"Mission": "chrome-report"}, key | {"Correct": "false"}])
        ET.ElementTree(root).write(self.file, encoding="utf-8", xml_declaration=True)
        before = self.file.read_bytes()
        self.assertEqual(self.state()["xp"], 10100)
        self.assertEqual(self.file.read_bytes(), before)
        plan = self.select("developer", desktop="windows")
        self.assertEqual((plan["level"], plan["levelXp"], plan["done"]), (102, 0, 2))
        linux = self.engine.call("journey-state", desktopProfile="ubuntu")
        self.assertEqual(linux["done"], 1)
        self.engine.call("shortcut-start", ids=["tab-new"], limit=5)
        self.tap(self.engine, "shortcut", ["RCtrl", "T"])
        self.assertEqual(len(ET.parse(self.file).findall("./ShortcutHistory/ShortcutAttempt")), 5000)
        self.assertEqual(self.open_engine().call("journey-state")["xp"], 10102)


if __name__ == "__main__":
    unittest.main()
