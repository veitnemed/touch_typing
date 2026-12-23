"""Ad hoc typing, mixed command lessons, and shortcut presets retain the hint budget."""

import os
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine, MODIFIERS


class PracticeExamTests(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root))
        self.engine = Engine(verify=True)
        self.addCleanup(self.engine.close)
        self.engine.call("configure", platform="linux", layout="EN")

    def test_practice_exam_counts_wrong_positions_and_checks_accuracy(self):
        for misses in (False, True):
            state = self.engine.call("typing-start", mode="English", examMode=True, seed=3, layout="EN")
            while not state["finished"]:
                expected = state["after"][0]
                if misses and state["progressDone"]:
                    for _ in range(2):
                        self.engine.call("typing-key", text="?" if expected != "?" else "!", layout="EN")
                state = self.engine.call("typing-key", text=expected, layout="EN")
            self.assertEqual(state["examHintsUsed"], 0)
            self.assertEqual(state["errors"], state["count"] - 1 if misses else 0)
            print("Practice exam:", state["count"], state["errors"], state["accuracyLabel"], state["examPassed"])
            self.assertEqual(state["examPassed"], not misses)
            self.assertEqual(state["requiredAccuracy"], 90)
            self.engine.call("typing-stop")

    def test_digit_exam_does_not_pass_on_completion_alone(self):
        for mode in ("Digits", "TopRow", "WordsDigits"):
            for mistakes in (True, False):
                with self.subTest(mode=mode, mistakes=mistakes):
                    s = self.engine.call("typing-start", mode=mode, examMode=True, layout="EN", seed=3)
                    while not s["finished"]:
                        expected = s["after"][0]
                        if mistakes and s["progressDone"]:
                            self.engine.call("typing-key", text="?" if expected != "?" else "!", layout="EN")
                        s = self.engine.call("typing-key", text=expected, layout="EN")
                    self.assertEqual(s["examHintsUsed"], 0)
                    self.assertEqual(s["examPassed"], not mistakes, s["accuracyLabel"])
                    self.engine.call("typing-stop")
                    r = self.engine.call("typing-result")["state"]
                    h = self.engine.call("typing-history-result", sourceId=r["attemptId"])["state"]
                    self.assertEqual(h["examPassed"], not mistakes)
                    self.assertEqual(h["requiredAccuracy"], 90)

    def test_history_preserves_free_exam_threshold(self):
        state = self.engine.call("typing-start", mode="English", examMode=True, seed=3, layout="EN")
        while not state["finished"]:
            state = self.engine.call("typing-key", text=state["after"][0], layout="EN")
        self.engine.call("typing-stop")
        result = self.engine.call("typing-result")["state"]
        history = self.engine.call("typing-history-result", sourceId=result["attemptId"])["state"]
        self.assertEqual(history["requiredAccuracy"], 90)

    def tap(self, command, key, text=""):
        self.engine.call(command, key=key, pressed=True, text=text, layout="EN")
        return self.engine.call(command, key=key, pressed=False, text="", layout="EN")

    def test_shortcut_exam_only_reveals_the_current_step_and_restarts_clean(self):
        options = dict(ids=["edit-copy"], examMode=True, limit=3)
        state = self.engine.call("shortcut-start", **options)
        self.assertTrue(state["examMode"])
        for hints_used in range(3):
            self.assertEqual((state["skill"]["keys"], state["inputKeys"], state["guide"]), ("", "", None))
            for miss in range(3):
                state = self.tap("shortcut-key", "Q", "q")
                self.assertEqual(state["examStepErrors"], miss + 1)
                self.assertEqual(state["examHintsUsed"], hints_used + int(miss == 2))
            if hints_used == 2:
                break
            self.assertTrue(state["examHint"])
            self.assertEqual(state["inputKeys"], "Ctrl+C")
            for _ in range(3):
                state = self.tap("shortcut-key", "Q", "q")
                self.assertEqual(state["examHintsUsed"], hints_used + 1)
            self.engine.call("shortcut-key", key="LCtrl", pressed=True, text="")
            self.tap("shortcut-key", "C", "c")
            state = self.engine.call("shortcut-key", key="LCtrl", pressed=False, text="")
            self.assertEqual((state["solved"], state["examStepErrors"]), (hints_used + 1, 0))
        self.assertTrue(state["finished"] and state["examFailed"])
        self.assertFalse(state["examHint"])
        self.assertTrue(self.engine.call("shortcut-resume")["finished"])
        self.assertEqual(self.tap("shortcut-key", "C", "c")["solved"], 2)
        self.assertFalse(self.engine.call("shortcut-result")["examPassed"])
        fresh = self.engine.call("shortcut-start", **options)
        self.assertEqual((fresh["examHintsUsed"], fresh["solved"], fresh["finished"]), (0, 0, False))

        preset = next(row["id"] for row in self.engine.call("shortcut-presets")["presets"] if row["count"] > 1)
        route = self.engine.call("shortcut-start", preset=preset, repetitions=4, examMode=True, seed=2)
        self.assertTrue(route["examMode"])
        self.assertEqual((route["targetKeys"], route["substituteKeys"], route["guide"]), ("", "", None))

    def test_typing_exam_counts_distinct_failed_units_and_never_leaves_a_draft(self):
        for mode, extra in (("exam:en-note", {}), ("English", {"examMode": True})):
            with self.subTest(mode=mode):
                options = dict(mode=mode, seed=3, layout="EN", **extra)
                state = self.engine.call("typing-start", **options)
                self.assertTrue(state["isExam"])
                wrong = "_" if state["after"][0] != "_" else "@"
                state = self.engine.call("typing-key", text=wrong, layout="EN")
                self.assertEqual((state["errors"], state["examStepErrors"], state["progressDone"]), (0, 0, 0))
                state = self.engine.call("typing-key", text=state["after"][0], layout="EN")
                for hints_used in range(3):
                    self.assertEqual((state["key"], state["modifier"], state["finger"]), ("", "", None))
                    for _ in range(3):
                        typo = "_" if state["after"][0] != "_" else "@"
                        state = self.engine.call("typing-key", text=typo, layout="EN")
                        self.assertEqual(state["errors"], hints_used + 1)
                    self.assertEqual(state["examHintsUsed"], hints_used + 1)
                    if hints_used == 2:
                        break
                    self.assertTrue(state["examHint"] and state["key"])
                    state = self.engine.call("typing-key", text=state["after"][0], layout="EN")
                self.assertTrue(state["finished"] and state["examFailed"])
                self.assertFalse(self.engine.call("typing-resume", layout="EN")["running"])
                self.assertEqual(self.engine.call("typing-key", text=state["after"][0], layout="EN")["progressDone"], 3)
                catalog = self.engine.call("library")
                self.assertIsNone(catalog["typing"]["draft"])
                history = catalog["typingHistory"][0]
                self.assertTrue(history["isExam"] and history["examFailed"])
                self.assertFalse(self.engine.call("typing-history-result", sourceId=history["sourceId"])["state"]["reviewAvailable"])
                fresh = self.engine.call("typing-start", **options)
                self.assertEqual((fresh["examHintsUsed"], fresh["progressDone"], fresh["running"]), (0, 0, True))

    def test_command_ribbon_hides_future_answers_and_uses_physical_input(self):
        state = self.engine.call("typing-start", mode="Hotkeys", examMode=True, seed=6, layout="EN")
        for hints_used in range(3):
            self.assertEqual(state["expectedKeys"], [])
            self.assertEqual(state["expectedDisplay"], "⟦Действие⟧")
            self.assertNotIn("+", state["after"])
            self.assertNotEqual(state["examAction"], "Выполните учебное действие")
            # Sending printed text cannot answer a physical command or count twice.
            self.assertEqual(self.engine.call("typing-key", text="q", layout="EN")["examStepErrors"], 0)
            for _ in range(3):
                state = self.tap("typing-physical", "Q")
            self.assertEqual(state["examHintsUsed"], hints_used + 1)
            if hints_used == 2:
                break
            self.assertTrue(state["examHint"])
            self.assertEqual(state["after"].count("+"), state["expectedDisplay"].count("+"))
            keys = [({"Ctrl": "LCtrl", "Alt": "LAlt", "Shift": "LShift", "Super": "LSuper"}.get(k, k))
                    for k in state["expectedKeys"]]
            self.assertTrue(keys)
            ordered = [key for key in keys if key in MODIFIERS] + [key for key in keys if key not in MODIFIERS]
            for key in ordered:
                self.engine.call("typing-physical", key=key, pressed=True, layout="EN")
            for key in reversed(ordered):
                state = self.engine.call("typing-physical", key=key, pressed=False, layout="EN")
            self.assertEqual(state["progressDone"], hints_used + 1)
        self.assertTrue(state["finished"] and state["examFailed"])
        self.assertEqual(state["expectedKeys"], [])


if __name__ == "__main__":
    unittest.main()
