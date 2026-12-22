"""Both desktop clients use this exam catalog, input path and durable report."""
import os
import re
import string
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch
import xml.etree.ElementTree as ET

from platform_linux import Engine
from test_registered_keyboard import SETUP


class ExamFixture(unittest.TestCase):
    def setUp(self):
        self.directory = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": self.directory}))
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
            state = self.type_next(state)
        return state

    def type_next(self, state):
        return self.engine.call("typing-key", text=state["after"][0], layout=state["wantedLayout"])

    def assert_input_ignored(self, state):
        result = self.type_next(state)
        self.assertEqual(result.pop("inputOutcome")["kind"], "skip")
        expected = state.copy()
        expected.pop("inputOutcome")
        self.assertEqual(result, expected)

    def change_clock(self, seconds):
        self.assertEqual(self.engine.call("typing-exam-test-clock", seconds=seconds), "ok")


class TypingExams(ExamFixture):
    def test_exam_sequence_on_each_layout(self):
        plan = [
            ("letters", 80, 300),
            ("caps-60", 60, 300),
            ("normal-100", 100, 350),
            ("caps-75", 75, 350),
            ("short-120", 120, 400),
            ("caps-90", 90, 400),
            ("punctuation", 80, 400),
            ("normal-140", 140, 450),
            ("caps-105", 105, 450),
            ("numbers", 90, 450),
            ("short-160", 160, 500),
            ("caps-120", 120, 500),
            ("symbols", 100, 500),
            ("normal-180", 180, 550),
            ("caps-135", 135, 550),
            ("short-200", 200, 600),
        ]
        catalog = self.library["typing"]["exams"]
        self.assertEqual(len(catalog), 2 * len(plan))
        for lang in ("EN", "RU"):
            rows = [row for row in catalog if row["language"] == lang]
            for stage, (row, (kind, cpm, length)) in enumerate(zip(rows, plan, strict=True), 1):
                with self.subTest(lang=lang, stage=stage):
                    self.assertEqual(row["id"], f"exam:{lang.lower()}-{kind}")
                    self.assertEqual((row["stage"], row["minimumCpm"], row["minimumLength"], row["errorLimit"]),
                                     (stage, cpm, length, 5))
                    self.assertEqual(row["exactLength"], kind not in ("punctuation", "numbers", "symbols"))
                    self.assertFalse(row["supplemental"])
                    self.assertIn(row["artStage"], range(1, 8))
                    if kind.startswith(("letters", "short-")):
                        self.assertIn("Shorts", row["title"])
                    elif kind.startswith("normal-"):
                        self.assertIn("Normal", row["title"])

    def test_independent_grading_on_each_layout(self):
        for exam in self.library["typing"]["exams"]:
            with self.subTest(exam=exam["id"]):
                state = self.start(exam["id"], cycles=5, infinite=True, level=2, seconds=1)
                self.assertTrue(state["isExam"] and state["examTimed"])
                self.assertEqual((state["cycles"], state["infinite"]), (1, False))
                self.assertEqual((state["key"], state["modifier"], state.get("finger")), ("", "", None))
                sample = state["after"]
                self.assertEqual(state["progressTotal"], len(sample))
                for field in ("minimumLength", "minimumCpm", "errorLimit"):
                    self.assertEqual(state[field], exam[field])
                self.assertGreaterEqual(len(sample), state["minimumLength"])
                self.assertEqual(state["examTimeLimitSeconds"], len(sample) * 60 / exam["minimumCpm"])
                self.assertEqual(state["examRemainingSeconds"], state["timeLimit"])
                self.assertEqual(state["examErrorsRemaining"], exam["errorLimit"])
                self.assertEqual((state["examHintLimit"], state["requiredAccuracy"]), (0, 0))
                lang = exam["language"].lower()
                supported = {" ", "\n"}
                for row in self.library["keyboard"]:
                    for cap in row:
                        supported.update(cap[k] for k in (lang, lang + "Shift") if len(cap[k]) == 1)
                self.assertLessEqual(set(sample), supported)
                end = self.type_rest(state)
                self.assertTrue(end["examPassed"])
                self.assertEqual((end["progressDone"], end["errors"]), (len(sample), 0))
        self.assertTrue(all(exam["attempts"] == 1 and exam["passed"] for exam in self.exams().values()))

    def test_new_attempts_change_word_selection_and_exam_situations(self):
        for exam in self.library["typing"]["exams"]:
            language = exam["language"]
            with self.subTest(exam=exam["id"]):
                samples = [self.engine.call("typing-start", mode=exam["id"], seed=seed, layout=language)["after"]
                           for seed in range(10)]
                vocabulary = {frozenset(re.findall(r"[^\W\d_]+", text.lower())) for text in samples}
                # Shuffling the same words, or changing the figures inside the same exercises, is insufficient.
                self.assertEqual(len(vocabulary), len(samples))
                if not exam["exactLength"]:
                    continue
                alphabet = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя" if language == "RU" else string.ascii_lowercase
                for text in samples:
                    self.assertEqual(len(text), exam["minimumLength"])
                    self.assertEqual(set(text.lower()), set(alphabet + " "))
                    words = text.split(" ")
                    self.assertTrue(all(word.isalpha() for word in words))
                    self.assertEqual(len(words), len(set(words)))
                    if "-caps-" in exam["id"]:
                        self.assertTrue(all(word.istitle() for word in words))
                    else:
                        low, high = (5, 10) if "-normal-" in exam["id"] else (2, 5)
                        self.assertTrue(all(low <= len(word) <= high and word.islower() for word in words))
                        if low == 5:
                            self.assertTrue(any(len(word) > 5 for word in words))

    def test_word_exams_allow_five_misses_and_observe_their_deadlines(self):
        for language in ("ru", "en"):
            for kind, cpm in (("normal", 100), ("short", 120), ("caps", 120)):
                mode = f"exam:{language}-{kind}-{cpm}"
                for failure in ("", "time", "errors"):
                    with self.subTest(mode=mode, failure=failure):
                        state = self.start(mode, verifyExamClock=True)
                        target = state["progressTotal"]
                        self.assertEqual(state["examTimeLimitSeconds"], target * 60 / cpm)
                        state = self.type_next(state)
                        for miss in range(1, 7 if failure == "errors" else 6):
                            for wrong in ("!", "1"):
                                state = self.engine.call("typing-key", text=wrong, layout=language.upper())
                                self.assertEqual(state["errors"], miss)
                                self.assertEqual(state["finished"], miss == 6)
                            if miss < 6:
                                state = self.type_next(state)
                        if failure != "errors":
                            while state["progressDone"] < target - 1:
                                state = self.type_next(state)
                            self.change_clock(state["examTimeLimitSeconds"] + (.001 if failure == "time" else -.001))
                            state = self.type_next(state)
                        self.assertTrue(state["finished"])
                        self.assertEqual(state["examFailureReason"], failure)
                        self.assertEqual(state["examPassed"], not failure)

    def test_error_allowance_next_error_locks_and_history_survive_restart(self):
        mode = "exam:en-letters"
        for should_pass in (True, False):
            state = self.start(mode)
            allowed = state["errorLimit"]
            for typo in ("/", "1", "/"):
                state = self.engine.call("typing-key", text=typo, layout="EN")
                self.assertEqual((state["progressDone"], state["errors"], state["seconds"]), (0, 0, 0))
                self.assertTrue(state["waitingForInput"])
            state = self.type_next(state)
            for i in range(allowed):
                for typo in ("/", "1", "/"):
                    state = self.engine.call("typing-key", text=typo, layout="EN")
                    self.assertEqual((state["progressDone"], state["examErrorsRemaining"], state["errors"]),
                                     (i + 1, allowed - i - 1, i + 1))
                    self.assertFalse(state["waitingForInput"] or state["finished"])
                    self.assertFalse(state["examHint"] or state["examHintsUsed"] or state["errorPause"])
                state = self.type_next(state)
            if should_pass:
                final = self.type_rest(state)
            else:
                final = self.engine.call("typing-key", text="/", layout="EN")
                self.assertEqual(final["examFailureReason"], "errors")
                self.assertEqual(final["progressDone"], allowed + 1)
                self.assert_input_ignored(final)
                self.assertEqual(dict(final, inputOutcome=None), self.engine.call("typing-resume", layout="EN"))
                self.assertIsNone(self.engine.call("library")["typing"]["draft"])
            self.assertTrue(final["finished"])
            self.assertEqual(final["examPassed"], should_pass)
            self.assertEqual(final["errors"], allowed + int(not should_pass))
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
            self.assertEqual(report["progressDone"], attempt["count"])
            self.assertEqual((report["progressTotal"], report["minimumLength"]), (300, 300))
            self.assertEqual((report["minimumCpm"], report["errorLimit"], report["examErrorsRemaining"]), (80, 5, 0))
            self.assertEqual(report["examFailureReason"], "" if success else "errors")
            self.assertEqual((report["errors"], report["accuracyLabel"]), (attempt["errors"], attempt["accuracyLabel"]))

    def test_countdown_starts_on_first_correct_key_and_freezes_when_paused(self):
        initial = self.start("exam:en-punctuation", verifyExamClock=True)
        full = initial["examTimeLimitSeconds"]
        self.change_clock(400)
        self.assertEqual(self.engine.call("typing-key", text="~")["errors"], 0)
        self.change_clock(800)
        waiting = self.engine.call("typing-state")
        self.assertEqual((waiting["seconds"], waiting["examRemainingSeconds"]), (0, initial["timeLimit"]))
        self.assertTrue(waiting["waitingForInput"])
        self.assertFalse(self.type_next(waiting)["waitingForInput"])
        self.change_clock(820)
        paused = self.engine.call("typing-pause")
        self.assertEqual((paused["seconds"], paused["examRemainingSeconds"]), (20, initial["timeLimit"] - 20))
        self.change_clock(1200)
        self.assertEqual(self.engine.call("typing-state"), paused)
        self.assert_input_ignored(paused)
        self.engine.call("typing-resume")
        self.change_clock(1200 + full - 20 + .001)
        expired = self.engine.call("typing-state")
        self.assertTrue(expired["finished"] and expired["examFailed"] and not expired["running"])
        self.assertEqual((expired["examRemainingSeconds"], expired["examFailureReason"], expired["progressDone"]), (0, "time", 1))
        self.assert_input_ignored(expired)
        result = self.engine.call("typing-result")["state"]
        self.assertEqual(result["examFailureReason"], "time")
        self.assertFalse(result["reviewAvailable"])
        history = self.engine.call("library")["typingHistory"]
        self.assertEqual(len(history), 1)
        self.assertAlmostEqual(history[0]["seconds"], full)
        report = self.engine.call("typing-history-result", sourceId=history[0]["sourceId"])["state"]
        self.assertEqual((report["examFailureReason"], report["progressTotal"], report["examRemainingSeconds"]),
                         ("time", initial["progressTotal"], 0))

    def test_last_key_has_to_arrive_before_exact_deadline(self):
        for offset in (-.001, .001):
            with self.subTest(offset=offset):
                state = self.start("exam:en-symbols", verifyExamClock=True)
                budget = state["examTimeLimitSeconds"]
                target = state["progressTotal"]
                for _ in range(target - 1):
                    state = self.type_next(state)
                self.assertEqual(state["progressDone"], target - 1)
                self.change_clock(budget + offset)
                end = self.type_next(state)
                self.assertTrue(end["finished"])
                self.assertEqual(end["examPassed"], offset < 0)
                self.assertEqual(end["progressDone"], target if offset < 0 else target - 1)
                self.assertEqual(end["examFailureReason"], "" if offset < 0 else "time")
                if offset < 0:
                    self.assertGreaterEqual(end["cpm"], end["minimumCpm"])

    def test_result_request_alone_saves_timeout_once(self):
        begun = self.type_next(self.start("exam:en-letters", verifyExamClock=True))
        self.change_clock(begun["examTimeLimitSeconds"] + 2)
        for _ in range(2):
            state = self.engine.call("typing-result")["state"]
            self.assertTrue(state["examFailed"] and state["finished"])
            self.assertEqual((state["examFailureReason"], state["examRemainingSeconds"]), ("time", 0))
        self.assertEqual([row["sourceId"] for row in self.engine.call("library")["typingHistory"]], [begun["id"]])

    def test_prior_timed_report_retains_original_length_and_limits_after_upgrade(self):
        # The second old exam differs only in length. Its speed alone must not qualify it.
        old = {"exam:en-letters": (75, 7), "exam:en-short-120": (120, 5)}
        attempts = {mode: self.type_rest(self.start(mode))["id"] for mode in old}
        self.engine.close()
        profile = Path(self.directory) / "TouchTypingStudio-QA" / "progress.xml"
        xml = ET.parse(profile)
        for record in xml.findall("./Results/TypingResult"):
            cpm, limit = old[record.findtext("Task")]
            record.find("Count").text = record.find("ExamTargetLength").text = "600"
            record.find("ExamMinimumCpm").text = str(cpm)
            record.find("ExamErrorLimit").text = str(limit)
        for key in xml.findall("./TypingExamResults/TypingExamProgress/Mode"):
            key.text = key.text.split("/")[0]
        xml.write(profile, encoding="utf-8", xml_declaration=True)
        self.open_engine()
        cards = self.exams()
        for mode, (cpm, limit) in old.items():
            with self.subTest(mode=mode):
                history = self.engine.call("typing-history-result", sourceId=attempts[mode])["state"]
                self.assertTrue(history["examPassed"])
                self.assertEqual((history["minimumLength"], history["progressTotal"]), (600, 600))
                self.assertEqual((history["minimumCpm"], history["errorLimit"]), (cpm, limit))
                self.assertEqual(history["examTimeLimitSeconds"], 600 * 60 / cpm)
                card = cards[mode]
                self.assertEqual((card["attempts"], card["passed"], card["bestCpm"], card["lastCpm"]),
                                 (0, False, None, None))

    def test_prior_same_id_report_retains_accuracy_rule_after_upgrade(self):
        state = self.type_rest(self.start("exam:en-letters"))
        self.engine.close()
        profile = Path(self.directory) / "TouchTypingStudio-QA" / "progress.xml"
        xml = ET.parse(profile)
        record = next(row for row in xml.findall("./Results/TypingResult") if row.findtext("PracticeAttemptId") == state["id"])
        for name in ("ExamMinimumCpm", "ExamErrorLimit", "ExamTargetLength", "ExamFailureReason"):
            record.remove(record.find(name))
        xml.find("./TypingExamResults/TypingExamProgress/Mode").text = state["mode"]
        xml.write(profile, encoding="utf-8", xml_declaration=True)
        self.open_engine()
        history = self.engine.call("typing-history-result", sourceId=state["id"])["state"]
        self.assertTrue(history["examPassed"] and not history["examTimed"])
        self.assertEqual(history["requiredAccuracy"], 90)
        self.assertEqual(self.exams()["exam:en-letters"]["attempts"], 0)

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
        self.assertNotIn(mode, self.exams())
        self.assertEqual(self.engine.call("library")["typing"]["draft"]["id"], ordinary["id"])


if __name__ == "__main__":
    unittest.main()
