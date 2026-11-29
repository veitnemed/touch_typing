"""The same cooldown, clock and Space acknowledgement used by both clients."""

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

    def key(self, key, pressed):
        return self.engine.call("typing-physical", key=key, pressed=pressed, layout="EN")

    def space(self, pressed, bare=True):
        return self.engine.call("typing-recovery-space", pressed=pressed, unmodified=bare, layout="EN")

    def wait_ready(self):
        state = self.engine.call("typing-state", layout="EN")
        remaining = state["errorPause"]["remainingMs"]
        if remaining:
            time.sleep((remaining + 35) / 1000)
        state = self.engine.call("typing-state", layout="EN")
        self.assertEqual(state["errorPause"]["remainingMs"], 0)
        return state

    def test_timed_text_pauses_at_a_space_and_needs_a_fresh_bare_press(self):
        state = self.start("WordsEN", seconds=1)
        while state["after"][0] != " ":
            state = self.char(state["after"][0])
        position = state["progressDone"]
        state = self.char("1")
        self.assertEqual((state["progressDone"], state["errors"], state["seconds"]), (position, 1, 0))
        self.assertEqual(state["errorPause"]["durationMs"], 3000)
        self.assertGreater(state["errorPause"]["remainingMs"], 0)
        self.assertFalse(state["running"])

        self.space(True)  # held from before the deadline
        self.char("1")
        self.char(" ")
        self.wait_ready()
        self.assertIsNotNone(self.space(True)["errorPause"])  # OS repeats cannot arm the gate
        self.assertIsNotNone(self.space(False)["errorPause"])
        self.space(True, bare=False)
        self.assertIsNotNone(self.space(False)["errorPause"])
        self.assertEqual(self.char(" ")["progressDone"], position)

        self.space(True)
        self.engine.call("practice-hold", scope="typing")
        self.assertIsNotNone(self.engine.call("typing-resume", layout="EN")["errorPause"])
        self.assertIsNotNone(self.space(False)["errorPause"])  # focus loss disarms the press
        self.space(True)
        state = self.space(False)
        self.assertIsNone(state["errorPause"])
        self.assertEqual((state["progressDone"], state["errors"], state["seconds"]), (position, 1, 0))
        self.assertEqual(self.char(" ")["progressDone"], position + 1)
        time.sleep(1.08)
        state = self.engine.call("typing-state", layout="EN")
        self.assertTrue(state["finished"])
        self.assertEqual((state["seconds"], state["errors"], state["errorPause"]), (1, 1, None))

    def test_real_drafts_keep_the_gate_without_counting_time_outside_the_lesson(self):
        for mode in ("Digits", "WordsEN"):
            with self.subTest(mode=mode):
                state = self.start(mode)
                expected = state["after"][0]
                if mode == "Digits":
                    self.key("LCtrl", True)
                    self.key("V", True)  # paste is one miss, its release isn't another one
                    self.key("V", False)
                    state = self.key("LCtrl", False)
                else:
                    state = self.char("1")
                self.assertEqual((state["progressDone"], state["errors"]), (0, 1))
                self.assertEqual(self.char(expected)["progressDone"], 0)
                self.engine.call("typing-suspend", layout="EN")
                self.reopen()
                restored = self.engine.call("typing-continue", id=state["id"], layout="EN", pauseOnError=True)
                self.assertEqual((restored["id"], restored["after"], restored["errors"], restored["seconds"]),
                                 (state["id"], state["after"], 1, 0))
                self.assertIsNotNone(restored["errorPause"])
                self.wait_ready()
                self.assertIsNotNone(self.space(False)["errorPause"])
                self.space(True)
                self.assertIsNone(self.space(False)["errorPause"])
                self.assertEqual(self.char(expected)["progressDone"], 1)
                self.engine.call("typing-stop", layout="EN")

    def test_correction_requires_confirmation_after_reopening_and_clears_it_durably(self):
        catalog = self.engine.call("typing-save-set", title="Фиксированный учебный текст", content="a" * 400)
        mode = catalog["typing"]["sets"][-1]["id"]
        state = self.engine.call("typing-start", mode=mode, layout="EN", seed=4)
        for _ in range(16):
            self.char("q")
        while not state["finished"]:
            state = self.char(state["after"][0])
        result = self.engine.call("typing-result", layout="EN")["state"]
        self.assertTrue(result["reviewAvailable"])
        options = dict(sourceId=result["attemptId"], layout="EN", pauseOnError=True)
        self.engine.call("typing-review-start", **options)
        self.assertIsNotNone(self.char("q")["errorPause"])
        self.reopen()
        restored = self.engine.call("typing-review-start", **options)
        self.assertEqual((restored["progressDone"], restored["errors"], restored["seconds"]), (0, 1, 0))
        self.assertIsNotNone(restored["errorPause"])
        self.wait_ready()
        self.space(True)
        self.assertIsNone(self.space(False)["errorPause"])
        self.reopen()
        self.assertIsNone(self.engine.call("typing-review-start", **options)["errorPause"])
        self.assertEqual(self.char("a")["progressDone"], 1)

    def test_shortcut_miss_does_not_trigger_the_typing_timer(self):
        state = self.start("Hotkeys")
        self.assertEqual(state["expectedKind"], "command")
        for pressed in (True, False):
            state = self.key("Q", pressed)
        self.assertEqual((state["progressDone"], state["errors"], state["errorPause"]), (0, 1, None))
        self.assertTrue(state["running"])


if __name__ == "__main__":
    unittest.main()
