"""Timed exam -> focused practice -> control -> retake on the shared desktop protocol."""
from pathlib import Path
import xml.etree.ElementTree as ET

from platform_linux import Engine, EngineError
from test_typing_exams import ExamFixture


class ExamRecovery(ExamFixture):
    def open_engine(self):
        self.engine = Engine(verify=True)
        self.library = self.engine.call("configure", platform="linux", layout="EN", freshAttempts=True)

    def start(self, mode):
        return self.engine.call("typing-start", mode=mode, seed=59,
                                layout=mode[5:7].upper(), verifyExamClock=True)

    def failed_exam(self, mode, only=None):
        state = self.start(mode)
        original = state["after"]
        while not state["finished"]:
            state = self.type_next(state)
            if not state["finished"] and (only is None or state["after"][0] == only):
                state = self.engine.call("typing-key", text="2" if state["after"][0] == "1" else "1",
                                         layout=state["wantedLayout"])
        self.assertEqual(state["examFailureReason"], "errors")
        result = self.engine.call("typing-result")["state"]
        self.assertTrue(result["reviewAvailable"])
        return original, result

    def test_multiline_and_mixed_document_recovery(self):
        for mode, key in (("exam:ru-log", "\n"), ("exam:mixed-report", None)):
            with self.subTest(mode=mode):
                _, result = self.failed_exam(mode, key)
                for stage in (1, 2):
                    source = result.get("nextReviewId") or result["attemptId"]
                    state = self.engine.call("typing-review-start", sourceId=source, layout="RU")
                    self.assertEqual(state["reviewStage"], stage)
                    text = ""
                    languages = set()
                    while not state["finished"]:
                        c = state["after"][0]
                        text += c
                        if c.isalpha():
                            expected = "EN" if c.isascii() else "RU"
                            self.assertEqual(state["wantedLayout"], expected)
                            languages.add(expected)
                        state = self.type_next(state)
                    result = self.engine.call("typing-result")["state"]
                    if key:
                        self.assertIn(key, text)
                        self.assertIn("Enter", result["examFeedback"])
                    elif stage == 2:
                        self.assertEqual(languages, {"RU","EN"})
                    self.assertEqual(bool(result["nextReviewId"]), stage == 1)

    def test_practical_exams_recover_in_both_rounds(self):
        for row in self.library["typing"]["practicalExams"]:
            mode = row["id"]
            if mode == "exam:mixed-report":
                continue  # bilingual layout is asserted above
            with self.subTest(mode=mode):
                _, result = self.failed_exam(mode)
                _, check = self.review(result, 1, mode)
                _, end = self.review(check, 2, mode)
                self.assertIn("сейчас 0 из", end["examFeedback"])

    def review(self, report, stage, mode):
        language = "EN" if mode == "exam:python-file" else mode[5:7].upper()
        source = report.get("nextReviewId") or report["attemptId"]
        state = self.engine.call("typing-review-start", sourceId=source, layout=language)
        self.assertEqual((state["reviewStage"], state["reviewTotalStages"], state["sourceMode"]),
                         (stage, 2, mode))
        self.assertFalse(state.get("isExam"))
        self.assertTrue(75 <= state["progressTotal"] <= 200)
        text = ""
        for _ in range(state["progressTotal"]):
            self.assertEqual(state["wantedLayout"], language)
            text += state["after"][0]
            state = self.type_next(state)
        self.assertTrue(state["finished"])
        result = self.engine.call("typing-result")["state"]
        self.assertEqual(bool(result["nextReviewId"]), stage == 1)
        self.assertIn("→", result["examFeedback"])
        return text, result

    def test_all_exams_recovery_is_bounded_and_never_awards_credit(self):
        for mode in self.exams():
            with self.subTest(mode=mode):
                original, result = self.failed_exam(mode)
                self.assertIn("Промахи", result["examFeedback"])
                first, check = self.review(result, 1, mode)
                second, final = self.review(check, 2, mode)
                self.assertNotEqual(first, second)
                self.assertIn("сейчас 0 из", final["examFeedback"])
                row = self.exams()[mode]
                self.assertEqual((row["lastPassed"], row["passed"], row["attempts"], row["bestCpm"]),
                                 (False, False, 1, None))
                retake = self.start(mode)
                self.assertEqual(retake["progressDone"], 0)
                self.assertNotEqual(retake["after"], original)
                self.assertNotEqual(result["id"], retake["id"])

    def test_space_only_history_across_restart_and_double_finish(self):
        mode = "exam:ru-letters"
        _, result = self.failed_exam(mode, " ")
        self.assertIn("Пробел", result["examFeedback"])
        self.engine.call("typing-result")
        self.engine.close()
        self.open_engine()
        history = self.engine.call("typing-history-result", sourceId=result["id"])["state"]
        self.assertTrue(history["reviewAvailable"])
        text, check = self.review(result, 1, mode)
        self.assertIn(" ", text)
        self.engine.close()
        self.open_engine()
        self.review(check, 2, mode)
        self.assertEqual(self.exams()[mode]["attempts"], 1)
        self.assertFalse(self.engine.call("typing-history-result", sourceId=result["id"])["state"]["reviewAvailable"])
        with self.assertRaises(EngineError):
            self.engine.call("typing-review-start", sourceId=result["id"], layout="RU")

    def test_pace_stops_during_pause_and_offers_rehearsal_only_with_evidence(self):
        mode = "exam:en-numbers"
        for count in (11, 12):
            state = self.start(mode)
            self.change_clock(8)
            self.assertEqual(self.engine.call("typing-state")["paceDelta"], 0)
            for _ in range(count):
                state = self.type_next(state)
            self.assertEqual(state["paceDelta"], count)
            self.change_clock(20)
            self.assertEqual(self.engine.call("typing-pause")["paceDelta"], count - 18)
            self.change_clock(120)
            self.assertEqual(self.engine.call("typing-resume")["paceDelta"], count - 18)
            self.change_clock(120 + state["timeLimit"])
            result = self.engine.call("typing-result")["state"]
            self.assertEqual(result["examFailureReason"], "time")
            self.assertEqual(result["reviewAvailable"], count == 12)
        self.engine.close()
        self.open_engine()
        _, check = self.review(result, 1, mode)
        self.assertIn("Темп", check["examFeedback"])
        self.review(check, 2, mode)

    def test_legacy_record_survives_later_failure_without_overwriting_best(self):
        mode = "exam:en-letters"
        state = self.type_next(self.start(mode))
        self.change_clock(120)
        while not state["finished"]:
            state = self.type_next(state)
        self.assertTrue(state["examPassed"])
        self.assertFalse(self.engine.call("typing-result")["state"]["reviewAvailable"])
        best = self.exams()[mode]["bestCpm"]
        self.assertGreater(best, 100)
        self.engine.close()
        profile = Path(self.directory) / "TouchTypingStudio-QA" / "progress.xml"
        xml = ET.parse(profile)
        row = xml.find("./TypingExamResults/TypingExamProgress")
        for field in ("Last", "BestCpm", "RecentPhrases", "PreviousPhrases"):
            if row.find(field) is not None:
                row.remove(row.find(field))
        xml.write(profile, encoding="utf-8", xml_declaration=True)
        self.open_engine()
        self.assertEqual(self.exams()[mode]["lastCpm"], best)
        self.failed_exam(mode)
        self.engine.close()
        self.open_engine()
        row = self.exams()[mode]
        self.assertEqual((row["passed"], row["bestCpm"], row["lastPassed"], row["lastErrors"],
                          row["lastReason"], row["lastDone"], row["attempts"]),
                         (True, best, False, 6, "errors", 6, 2))
