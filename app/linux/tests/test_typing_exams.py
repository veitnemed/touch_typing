"""Both desktop clients use this exam catalog, input path and durable report."""
import os
import string
import unittest
from tempfile import TemporaryDirectory
from unittest.mock import patch

from platform_linux import Engine
from test_registered_keyboard import SETUP


class TypingExams(unittest.TestCase):
    def setUp(self):
        directory = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": directory}))
        self.open_engine()
        self.addCleanup(lambda: self.engine.close())

    def open_engine(self, platform="linux"):
        self.engine = Engine(verify=True)
        forward, backward = SETUP[platform]
        self.library = self.engine.call("configure", platform=platform, layout="EN",
                                        forward=forward, backward=backward)

    def start(self, mode, **kwargs):
        return self.engine.call("typing-start", mode=mode, seed=24, layout="EN", **kwargs)

    def exams(self):
        return {row["id"]: row for row in self.engine.call("library")["typing"]["exams"]}

    def type_rest(self, state):
        while not state["finished"]:
            state = self.engine.call("typing-key", text=state["after"][0], layout=state["wantedLayout"])
        return state

    def test_curriculum_on_each_layout_and_independent_grading(self):
        catalog = self.library["typing"]["exams"]
        self.assertEqual(len(catalog), len({row["id"] for row in catalog}))
        for lang in ("EN", "RU"):
            self.assertEqual([row["stage"] for row in catalog if row["language"] == lang], list(range(1, 7)))
        alphabets = {"RU": "абвгдеёжзийклмнопрстуфхцчшщъыьэюя", "EN": string.ascii_lowercase}
        for exam in catalog:
            with self.subTest(exam=exam["id"]):
                state = self.start(exam["id"], cycles=5, infinite=True, level=2, seconds=1)
                self.assertTrue(state["isExam"])
                self.assertEqual((state["timeLimit"], state["cycles"], state["infinite"]), (0, 1, False))
                self.assertEqual((state["key"], state["modifier"], state.get("finger")), ("", "", None))
                sample = state["after"]
                self.assertEqual(state["progressTotal"], len(sample))
                self.assertEqual(state["requiredAccuracy"], exam["requiredAccuracy"])
                if exam["language"] in alphabets:
                    lang = exam["language"].lower()
                    supported = {" ", "\n"}
                    for row in self.library["keyboard"]:
                        for cap in row:
                            supported.update(cap[k] for k in (lang, lang + "Shift") if len(cap[k]) == 1)
                    self.assertLessEqual(set(sample), supported)
                    if exam["stage"] == 1:
                        self.assertEqual(set(sample), set(alphabets[exam["language"]] + " "))
                    if exam["stage"] == 2:
                        self.assertTrue(any(c.isupper() for c in sample))
                        self.assertTrue(all(c.isalpha() or c == " " for c in sample))
                    if exam["stage"] >= 3:
                        self.assertTrue(any(c in string.punctuation for c in sample))
                    if exam["stage"] >= 4:
                        self.assertTrue(any(c.isdigit() for c in sample))
                    if exam["stage"] == 6:
                        self.assertIn("\n", sample)
                end = self.type_rest(state)
                self.assertTrue(end["examPassed"])
                self.assertEqual((end["progressDone"], end["errors"]), (len(sample), 0))
        self.assertTrue(all(exam["attempts"] == 1 and exam["passed"] for exam in self.exams().values()))

    def test_accuracy_boundary_retries_and_history_survive_restart(self):
        mode = "exam:en-letters"
        for should_pass in (True, False):
            initial = self.start(mode)
            count, target = initial["progressTotal"], initial["requiredAccuracy"]
            allowed_errors = count * (100 - target) // target
            errors = allowed_errors + int(not should_pass)
            for _ in range(errors):
                self.engine.call("typing-key", text="/", layout="EN")
            final = self.type_rest(initial)
            self.assertEqual(final["examPassed"], should_pass)
            self.assertEqual(final["errors"], errors)
            self.assertEqual(self.engine.call("typing-result")["state"]["examPassed"], should_pass)
            self.engine.call("typing-stop")
        self.engine.close()
        self.open_engine(platform="windows")
        self.assertEqual(self.exams()[mode]["attempts"], 2)
        self.assertTrue(self.exams()[mode]["passed"])
        for attempt, success in zip(self.library["typingHistory"], (False, True), strict=True):
            self.assertTrue(attempt["isExam"])
            report = self.engine.call("typing-history-result", sourceId=attempt["sourceId"])["state"]
            self.assertEqual((report["mode"], report["isExam"], report["examPassed"]), (mode, True, success))
            self.assertEqual((report["progressDone"], report["progressTotal"]), (attempt["count"], attempt["count"]))
            self.assertEqual((report["errors"], report["accuracyLabel"]), (attempt["errors"], attempt["accuracyLabel"]))

    def test_mixed_layout_pause_and_early_exit_preserve_ordinary_draft(self):
        ordinary = self.start("English")
        self.engine.call("typing-key", text=ordinary["after"][0], layout="EN")
        self.engine.call("typing-suspend")
        self.engine.close()
        self.open_engine()
        mode = "exam:mixed-note"
        initial = self.start(mode)
        self.assertTrue(initial["bilingual"] and initial["wrongLayout"])
        letter = initial["after"][0]
        blocked = self.engine.call("typing-key", text=letter, layout="EN")
        self.assertEqual(blocked["progressDone"], 0)
        self.engine.call("typing-pause")
        paused = self.engine.call("typing-key", text=letter, layout="RU")
        self.assertEqual((paused["running"], paused["progressDone"]), (False, 0))
        self.engine.call("typing-resume", layout="RU")
        accepted = self.engine.call("typing-key", text=letter, layout="RU")
        self.assertEqual(accepted["progressDone"], 1)
        self.engine.call("typing-stop")
        report = self.engine.call("typing-result")["state"]
        self.assertFalse(report["examPassed"] or report["finished"])
        self.assertEqual(self.exams()[mode]["attempts"], 0)
        self.assertEqual(self.engine.call("library")["typing"]["draft"]["id"], ordinary["id"])


if __name__ == "__main__":
    unittest.main()
