"""Exercise the cooldown and active clock shared by both clients."""

import os
from tempfile import TemporaryDirectory
import time
import unittest
from unittest.mock import patch

from platform_linux import Engine


class TypingErrorPauseTests(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root))
        self.engine = None
        self.addCleanup(lambda: self.engine.close())
        self.reopen()

    def reopen(self):
        if self.engine:
            self.engine.close()
        self.engine = Engine(verify=True)
        return self.engine.call("configure", layout="EN", platform="linux")

    def start(self, mode, **options):
        return self.engine.call("typing-start", mode=mode, layout="EN", seed=4, pauseOnError=True, **options)

    def char(self, character):
        return self.engine.call("typing-key", text=character, layout="EN")

    def resume(self):
        return self.engine.call("typing-recovery-resume", layout="EN")

    def key(self, key, pressed):
        return self.engine.call("typing-physical", key=key, pressed=pressed, layout="EN")

    def wait_ready(self):
        state = self.engine.call("typing-state", layout="EN")
        remaining = state["errorPause"]["remainingMs"]
        if remaining:
            time.sleep((remaining + 35) / 1000)
        state = self.engine.call("typing-state", layout="EN")
        self.assertEqual(state["errorPause"]["remainingMs"], 0)
        self.assertTrue(state["errorPause"]["awaitingCorrect"])
        return state

    def test_timed_text_stays_frozen_until_the_expected_space(self):
        state = self.start("WordsEN", seconds=1)
        while state["after"][0] != " ":
            state = self.char(state["after"][0])
        position = state["progressDone"]
        state = self.char("1")
        self.assertEqual((state["progressDone"], state["errors"], state["seconds"]), (position, 1, 0))
        self.assertEqual(state["errorPause"]["durationMs"], 3000)
        self.assertGreater(state["errorPause"]["remainingMs"], 0)
        self.assertFalse(state["running"])

        self.assertEqual(self.char(" ")["progressDone"], position)
        self.assertIsNotNone(self.resume()["errorPause"])
        self.wait_ready()
        time.sleep(1.05)
        waiting = self.char("1")
        self.assertIsNotNone(waiting["errorPause"])
        self.assertEqual((waiting["progressDone"], waiting["errors"], waiting["seconds"]), (position, 1, 0))
        self.engine.call("practice-hold", scope="typing")
        self.assertEqual(self.char(" ")["progressDone"], position)
        self.assertIsNotNone(self.resume()["errorPause"])
        self.assertIsNotNone(self.engine.call("typing-resume", layout="EN")["errorPause"])
        self.assertIsNotNone(self.resume()["errorPause"])
        state = self.char(" ")
        self.assertIsNone(state["errorPause"])
        self.assertEqual((state["progressDone"], state["errors"], state["seconds"]), (position + 1, 1, 0))
        time.sleep(1.08)
        state = self.engine.call("typing-state", layout="EN")
        self.assertTrue(state["finished"])
        self.assertEqual((state["seconds"], state["errors"], state["errorPause"]), (1, 1, None))

    def test_real_drafts_keep_the_gate_without_counting_time_outside_the_lesson(self):
        for mode in ("Digits", "WordsEN"):
            with self.subTest(mode=mode):
                settings = self.engine.call("settings", typingErrorPauseSeconds=1)
                self.assertEqual(settings["typingErrorPauseSeconds"], 1)
                state = self.start(mode)
                state = self.char(state["after"][0])
                expected = state["after"][0]
                if mode == "Digits":
                    self.key("LCtrl", True)
                    self.key("V", True)  # paste is one miss, its release isn't another one
                    self.key("V", False)
                    state = self.key("LCtrl", False)
                else:
                    state = self.char("1")
                self.assertEqual((state["progressDone"], state["errors"]), (1, 1))
                self.assertEqual(state["errorPause"]["durationMs"], 1000)
                self.assertEqual(self.char(expected)["progressDone"], 1)
                self.engine.call("typing-suspend", layout="EN")
                self.reopen()
                restored = self.engine.call("typing-continue", id=state["id"], layout="EN", pauseOnError=True)
                self.assertEqual((restored["id"], restored["after"], restored["errors"], restored["seconds"]),
                                 (state["id"], state["after"], 1, 0))
                self.assertIsNotNone(restored["errorPause"])
                self.wait_ready()
                self.assertIsNotNone(self.resume()["errorPause"])
                self.assertEqual(self.char(" ")["progressDone"], 1)
                correct = self.char(expected)
                self.assertIsNone(correct["errorPause"])
                self.assertEqual(correct["progressDone"], 2)
                self.engine.call("typing-stop", layout="EN")

    def test_correction_waits_for_the_target_after_reopening_and_clears_it_durably(self):
        catalog = self.engine.call("typing-save-set", title="Фиксированный учебный текст", content="a" * 400)
        mode = catalog["typing"]["sets"][-1]["id"]
        state = self.engine.call("typing-start", mode=mode, layout="EN", seed=4)
        self.char("a")
        for _ in range(16):
            self.char("q")
        while not state["finished"]:
            state = self.char(state["after"][0])
        result = self.engine.call("typing-result", layout="EN")["state"]
        self.assertTrue(result["reviewAvailable"])
        options = dict(sourceId=result["attemptId"], layout="EN", pauseOnError=True)
        review = self.engine.call("typing-review-start", **options)
        review = self.char(review["after"][0])
        expected = review["after"][0]
        self.assertIsNotNone(self.char("1")["errorPause"])
        self.reopen()
        restored = self.engine.call("typing-review-start", **options)
        self.assertEqual((restored["progressDone"], restored["errors"], restored["seconds"]), (1, 1, 0))
        self.assertIsNotNone(restored["errorPause"])
        self.wait_ready()
        self.assertIsNotNone(self.resume()["errorPause"])
        wrong = self.char("x" if expected != "x" else "z")
        self.assertEqual((wrong["progressDone"], wrong["errors"], wrong["seconds"]), (1, 1, 0))
        corrected = self.char(expected)
        self.assertEqual(corrected["progressDone"], 2)
        self.assertIsNone(corrected["errorPause"])
        self.reopen()
        restored = self.engine.call("typing-review-start", **options)
        self.assertIsNone(restored["errorPause"])
        self.assertEqual(restored["progressDone"], 2)

    def test_review_penalty_is_at_least_two_seconds_even_with_ordinary_cooldown_off(self):
        catalog = self.engine.call("typing-save-set", title="Штраф исправления", content="a" * 400)
        mode = catalog["typing"]["sets"][-1]["id"]
        state = self.engine.call("typing-start", mode=mode, layout="EN", seed=4)
        self.char("a")
        for _ in range(16):
            self.char("q")
        while not state["finished"]:
            state = self.char(state["after"][0])
        source = self.engine.call("typing-result", layout="EN")["state"]["attemptId"]
        self.engine.call("settings", typingErrorPauseSeconds=0)
        review = self.engine.call("typing-review-start", sourceId=source, layout="EN")
        review = self.char(review["after"][0])
        expected = review["after"][0]
        wrong = self.char("q" if expected != "q" else "z")
        self.assertEqual((wrong["progressDone"], wrong["errors"], wrong["errorPause"]["durationMs"]), (1, 1, 2000))
        self.assertEqual(self.char(expected)["progressDone"], 1)
        self.engine.call("settings", typingErrorPauseSeconds=0)
        self.assertIsNotNone(self.engine.call("typing-state", layout="EN")["errorPause"])
        self.wait_ready()
        self.assertEqual(self.resume()["progressDone"], 1)
        self.assertEqual(self.char(expected)["progressDone"], 2)

    def test_duration_changes_in_an_open_lesson_and_off_persists(self):
        state = self.char(self.start("WordsEN")["after"][0])
        settings = self.engine.call("settings", typingErrorPauseSeconds=0)
        self.assertEqual(settings["typingErrorPauseSeconds"], 0)
        wrong = self.char("1")
        self.assertIsNone(wrong["errorPause"])
        self.assertTrue(wrong["running"])
        self.assertEqual(self.char(state["after"][0])["progressDone"], 2)
        self.assertEqual(self.reopen()["typingErrorPauseSeconds"], 0)
        self.char(self.start("WordsEN")["after"][0])
        self.engine.call("settings", typingErrorPauseSeconds=2)
        self.assertEqual(self.char("1")["errorPause"]["durationMs"], 2000)

    def test_disable_while_waiting_keeps_cursor_and_releases_gate(self):
        for mode in ("WordsEN", "lesson:stamina-en-25"):
            with self.subTest(mode=mode):
                self.engine.call("settings", typingErrorPauseSeconds=10)
                target = self.char(self.start(mode)["after"][0])["after"][0]
                self.assertGreater(self.char("1")["errorPause"]["remainingMs"], 0)
                self.engine.call("practice-hold", scope="typing")
                self.engine.call("settings", typingErrorPauseSeconds=0)
                resumed = self.engine.call("typing-resume", layout="EN")
                self.assertIsNone(resumed["errorPause"])
                self.assertFalse(resumed["finished"])
                self.assertEqual((resumed["progressDone"], resumed["after"][0]), (1, target))
                self.assertEqual(self.char(target)["progressDone"], 2)
                self.engine.call("typing-stop", layout="EN")

    def test_shortcut_miss_does_not_trigger_the_typing_timer(self):
        state = self.start("Hotkeys")
        self.assertEqual(state["expectedKind"], "command")
        for pressed in (True, False):
            state = self.key("Q", pressed)
        self.assertEqual((state["progressDone"], state["errors"], state["errorPause"]), (0, 1, None))
        self.assertTrue(state["running"])


if __name__ == "__main__":
    unittest.main()
