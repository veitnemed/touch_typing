"""The active clock only begins on a validated exercise input."""
from contextlib import closing
import os
from tempfile import TemporaryDirectory
import time
import unittest
from unittest.mock import patch

from platform_linux import Engine
from test_registered_keyboard import transitions


class FirstCorrectInput(unittest.TestCase):
    def setUp(self):
        profile = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=profile))
        self.engine = self.enterContext(closing(Engine(verify=True)))
        self.engine.call("configure", platform="linux", layout="EN", freshAttempts=False)

    def start(self, mode="English", **options):
        return self.engine.call("typing-start", mode=mode, seed=29, pauseOnError=False, **options)

    def key(self, char, layout="EN"):
        return self.engine.call("typing-key", text=char, layout=layout)

    def test_correct_first_target_is_required_before_true_type_lookahead(self):
        initial = self.start(trueType=True)
        text = initial["after"]
        for char in ("~", text[1], "?", "!", text[1]):
            if char == text[0]:
                continue
            state = self.key(char)
            self.assertTrue(state["waitingForInput"])
            self.assertEqual((state["progressDone"], state["seconds"]), (0, 0))
            self.assertEqual((state["trueTypeInput"], state["trueTypeTarget"], state["expected"]),
                             (char, text[0], text[0]))
            self.assertFalse(state["trueTypeBlocked"])
        mistakes = state["errors"]
        self.engine.call("typing-pause")
        time.sleep(1.05)
        self.engine.call("typing-resume")
        state = self.engine.call("typing-state")
        self.assertEqual((state["waitingForInput"], state["seconds"]), (True, 0))
        state = self.key(text[0])
        self.assertEqual((state["waitingForInput"], state["progressDone"], state["trueTypeInput"], state["errors"]),
                         (False, 1, "", mistakes))
        # Ordinary free editing becomes available after the opening key.
        self.key("~")
        state = self.key(text[2])
        self.assertEqual(state["trueTypeTarget"], text[1:3])
        self.assertEqual(state["trueTypeInput"], "~" + text[2])

    def test_unstarted_error_checkpoint_preserves_gate_and_feedback(self):
        initial = self.start(trueType=True)
        source = initial["after"]
        self.key("~")
        self.engine.call("typing-suspend")
        resumed = self.engine.call("typing-continue", id=initial["id"])
        self.assertEqual((resumed["waitingForInput"], resumed["seconds"], resumed["errors"], resumed["trueTypeTarget"]),
                         (True, 0, 1, source[0]))
        state = self.key(source[0])
        self.assertEqual((state["waitingForInput"], state["progressDone"], state["trueTypeInput"]), (False, 1, ""))

    def test_text_and_mixed_timers_ignore_initial_errors_then_expire_after_success(self):
        for mode, extra in (("English", {}), ("English", {"trueType": True}),
                            ("Digits", {}), ("WordsDigits", {}), ("Digits", {"trueType": True}),
                            ("exam:en-letters", {})):
            with self.subTest(mode=mode, options=extra):
                initial = self.start(mode, seconds=1, infinite=True, **extra)
                self.key("~")
                time.sleep(1.05)
                state = self.engine.call("typing-state")
                opening_errors = 0 if initial["isExam"] else 1
                self.assertEqual((state["waitingForInput"], state["seconds"], state["errors"], state["finished"]),
                                 (True, 0, opening_errors, False))
                first = initial["after"][0]
                state = self.key(first, initial.get("wantedLayout", "EN"))
                self.assertEqual((state["waitingForInput"], state["progressDone"]), (False, 1))
                time.sleep(1.05)
                state = self.engine.call("typing-state")
                self.assertGreaterEqual(state["seconds"], 1)
                self.assertEqual(state["finished"], not mode.startswith("exam:"))

    def test_physical_typing_chord_waits_for_a_valid_gesture(self):
        initial = self.start("Hotkeys", seconds=1, infinite=True)
        def submit(operation, **args):
            return self.engine.call(operation, **args)
        self.engine.call("typing-physical", key="F13", pressed=True)
        self.engine.call("typing-physical", key="F13", pressed=False)
        time.sleep(1.05)
        state = self.engine.call("typing-state")
        self.assertEqual((state["waitingForInput"], state["seconds"], state["errors"]), (True, 0, 1))
        state = transitions("typing-physical", initial["expected"], submit)
        self.assertEqual((state["waitingForInput"], state["progressDone"]), (False, 1))
