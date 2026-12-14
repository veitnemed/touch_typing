"""The same paced Live series used by GTK and WPF. No direct state injection."""
import unittest
from xml.etree import ElementTree

from platform_linux import EngineError
from test_editor_workshop import gestures
from test_selection_live import EditorCase


class PracticeFlow(EditorCase):
    def begin(self, lesson="diagnostics", *, duration=600, seed=13, desktop="ubuntu"):
        return self.engine.call("selection-start", id=lesson, desktopProfile=desktop,
                                practiceSeconds=duration, seed=seed, verifyClock=True)

    def complete_round(self, state, *, desktop="ubuntu", delay=100, per_task=False):
        name = state["session"]
        for answer in range(state["solved"], 20):
            self.assertEqual(name, state["session"])
            route = list(gestures(state, desktop))
            for i, chord in enumerate(route):
                # Stability compares whole trials. A panel route needs more
                # keystrokes than a direct jump to the same diagnostic.
                if per_task:
                    part, extra = divmod(delay, len(route))
                    self.advance(part + (i < extra))
                else:
                    self.advance(delay)
                state = self.tap(*chord.split("+"))
            self.assertEqual((answer + 1) % 20, state["solved"])
            self.assertFalse(state["finished"] or state["stageComplete"])
            if answer % 4 == 3 and answer != 19:
                self.assertEqual(2 + answer // 4, state["scriptNumber"])
                self.assertTrue(state["completedProject"]["output"])
                self.assertNotIn("Enter", state["hint"])
        self.assertNotEqual(name, state["session"])
        return state

    def test_clock_excludes_pause_demo_and_wait_for_first_useful_action(self):
        for lesson, action in (("diagnostics", ("F8",)), ("night-express", ("LCtrl", "Enter")),
                               ("field-code-02", ("LAlt", "2")), ("field-chrome-01", ("LCtrl", "2")),
                               ("field-basics-01", ("P",)), ("field-ubuntu-01", ("LAlt", "2"))):
            with self.subTest(lesson=lesson):
                state = self.begin(lesson)
                for key in ("F1", "F1", "LCtrl", "RShift", "CapsLock"):
                    self.tap(key)
                self.assertEqual(600, self.advance(700000)["practice"]["remaining"])
                self.assertFalse(state["practice"]["running"])
                self.assertTrue(self.tap(*action)["practice"]["running"])
                self.assertEqual(599, self.advance(1500)["practice"]["remaining"])
                self.assertTrue(self.engine.call("selection-pause")["paused"])
                self.assertEqual(599, self.advance(700000)["practice"]["remaining"])
                self.assertTrue(self.engine.call("selection-resume")["practice"]["running"])
                self.assertTrue(self.engine.call("selection-demo")["steps"])
                self.assertEqual(599, self.advance(700000)["practice"]["remaining"])
                self.engine.call("selection-demo-end", session=state["session"])
                self.assertEqual(1, self.advance(598499)["practice"]["remaining"])
                final = self.advance(1)
                self.assertTrue(final["finished"] and final["practice"]["done"])
                self.assertFalse(final["paused"] or final["practice"]["running"])
                self.assertEqual((600, 0), (final["practice"]["seconds"], final["practice"]["remaining"]))
                self.assertEqual(final, self.tap("Enter"))
                self.assertEqual(final, self.engine.call("selection-finish"))
                self.assertFalse(self.engine.call("selection-demo"))
                self.assertEqual(0, final["practice"]["completed"])
                if self.path.is_file():
                    profile = ElementTree.parse(self.path)
                    self.assertIsNone(profile.find("AssemblyBest"))
                    self.assertIsNone(profile.find("EditorLessonBests"))
                    self.assertTrue(profile.findall("./LiveSkills/LiveSkillRecord"))

    def test_each_drill_changes_documents_without_between_project_enter(self):
        for lesson in ("definitions", "comments", "diagnostics", "run-cells", "quick-open"):
            for desktop in ("ubuntu", "windows"):
                with self.subTest(lesson=lesson, desktop=desktop):
                    start = self.begin(lesson, desktop=desktop)
                    second = self.complete_round(start, desktop=desktop)
                    self.assertEqual(lesson, second["lessonId"])
                    self.assertNotEqual(start["scriptTitle"], second["scriptTitle"])
                    self.assertEqual((1, 20, 0, 0), tuple(second["practice"][k] for k in
                                                          ("completed", "solved", "independent", "checked")))
                    self.assertTrue(second["practice"]["lastResult"])
                    self.assertEqual(second, self.key("Enter", repeat=True))
                    self.assertEqual(second, self.key("Enter", False))
                    self.assertTrue(self.path.is_file())
                    third = self.complete_round(second, desktop=desktop)
                    self.assertEqual((1, 1, 40), tuple(third["practice"][k] for k in
                                                      ("independent", "checked", "solved")))
                    self.assertEqual(100, third["practice"]["accuracy"])
                    self.assertNotEqual(second["files"], third["files"])
                    self.assertLess(third["practice"]["remaining"], second["practice"]["remaining"])

    def test_aided_work_and_errors_are_distinct_from_unassisted_transfer(self):
        state = self.begin()
        for turn, assistance in enumerate(("demo", "hint", "mistake", "demo", None, None), 1):
            if assistance == "demo":
                self.assertTrue(self.engine.call("selection-demo")["steps"])
                self.engine.call("selection-demo-end", session=state["session"])
            elif assistance == "hint":
                self.assertTrue(self.tap("F1")["hint"])
                self.tap("F1")
            elif assistance == "mistake":
                self.assertEqual(1, self.tap(",")["errors"])
            state = self.complete_round(state)
            p = state["practice"]
            self.assertEqual((turn, turn - 1, max(turn - 4, 0)), (p["completed"], p["checked"], p["independent"]))
        self.engine.call("selection-pause")
        done = self.engine.call("selection-finish")
        self.assertEqual(1, done["practice"]["errors"])
        self.assertAlmostEqual(12000 / 121, done["practice"]["accuracy"])
        self.assertTrue(done["finished"] and done["practice"]["done"])
        self.assertEqual(done, self.engine.call("selection-resume"))
        self.assertEqual(600, self.begin()["practice"]["remaining"])

    def test_real_clock_restarts_on_leave_but_not_between_deals(self):
        first = self.begin()
        state = self.complete_round(first)
        self.assertEqual(1, state["practice"]["completed"])
        self.assertFalse(state["practice"]["done"])
        remaining = state["practice"]["remaining"]
        self.assertLess(remaining, 600)
        self.assertEqual(1, self.advance((remaining - 1) * 1000)["practice"]["remaining"])
        self.assertTrue(self.advance(1000)["practice"]["done"])
        self.assertTrue(self.engine.call("selection-leave"))
        with self.assertRaises(EngineError):
            self.engine.call("selection-state")
        self.assertFalse(self.begin()["practice"]["completed"])
        single = self.begin(duration=0)
        self.assertIsNone(single["practice"])
        with self.assertRaises(EngineError):
            self.engine.call("selection-finish")
        for invalid in [-1, 1, 599, 601, 2000000000]:
            with self.assertRaises(EngineError):
                self.begin(duration=invalid)
            self.assertEqual(single["session"], self.engine.call("selection-state")["session"])

    def test_successful_retry_can_resume_even_when_current_round_has_no_record(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                s = self.begin("field-basics-01", desktop=desktop)
                for key in ("P", "W", "D", "Enter"):
                    self.tap(key)
                self.path.parent.mkdir(exist_ok=True)
                backup = self.path.with_suffix(".before")
                if self.path.is_file():
                    self.path.rename(backup)
                self.path.mkdir()
                try:
                    interrupted = self.engine.call("selection-finish")
                    self.assertTrue(interrupted["practice"]["saveError"])
                    self.assertFalse(interrupted["practice"]["canExtend"])
                finally:
                    self.path.rmdir()
                    if backup.exists():
                        backup.rename(self.path)
                saved = self.engine.call("selection-result")
                self.assertEqual(s["session"], saved["session"])
                self.assertTrue(saved["finished"] and saved["practice"]["done"])
                self.assertFalse(saved["saved"])  # unfinished round has no personal record
                self.assertFalse(saved["practice"]["saveError"])
                self.assertTrue(saved["practice"]["canExtend"])
                self.assertEqual(0, saved["practice"]["completed"])
                self.assertEqual(1, saved["practice"]["solved"])
                self.assertEqual(saved, self.engine.call("selection-result"))
                resumed = self.engine.call("selection-extend", session=s["session"])
                self.assertEqual((False, 1, saved["task"]), (resumed["finished"], resumed["solved"], resumed["task"]))
                self.engine.call("selection-leave")

    def test_write_failure_stops_clock_and_retry_does_not_duplicate_a_round(self):
        state = self.begin()
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        for _ in range(20):
            for chord in gestures(state, "ubuntu"):
                self.advance(100)
                state = self.tap(*chord.split("+"))
        self.assertTrue(state["finished"])
        self.assertTrue(state["report"]["saveError"])
        self.assertFalse(state["practice"]["done"])
        self.assertEqual(state["practice"], self.advance(700000)["practice"])
        self.path.rmdir()
        fresh = self.engine.call("selection-result")
        self.assertFalse(fresh["finished"])
        self.assertEqual(1, fresh["practice"]["completed"])
        self.assertEqual(20, fresh["practice"]["solved"])
        self.assertTrue(fresh["practice"]["running"])
        with self.assertRaises(EngineError):
            self.engine.call("selection-result")
        saved = ElementTree.parse(self.path).findall("./EditorLessonBests/EditorLessonRecord")
        self.assertEqual(1, len(saved))
        self.assertEqual("diagnostics-problems", saved[0].findtext("Lesson"))

    def test_pause_before_any_work_never_creates_false_record(self):
        self.begin("field-chrome-01")
        self.engine.call("selection-pause")
        state = self.engine.call("selection-finish")
        self.assertEqual((0, 0, 0, 0), tuple(state["practice"][k] for k in
                                              ("solved", "seconds", "accuracy", "errors")))
        self.assertFalse(self.path.exists())


if __name__ == "__main__":
    unittest.main()
