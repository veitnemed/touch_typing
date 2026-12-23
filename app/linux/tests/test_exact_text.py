"""Replay the complete frozen material via the ordinary desktop engine protocol."""
from contextlib import closing
import os
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


class ExactText(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root))
        self.eng = self.enterContext(closing(Engine(verify=True)))
        self.call = self.eng.call
        self.call("configure", platform="linux", layout="EN")

    def finish(self, state, resume=False):
        chars = []
        while not state["finished"]:
            chars.append(state["after"][0])
            state = self.call("typing-key", text=chars[-1], layout=state["wantedLayout"])
            if resume and len(chars) == 35:
                self.call("typing-suspend")
                state = self.call("typing-continue", id=state["id"])
                self.assertTrue(state["exactReplay"])
        self.call("typing-stop")
        return "".join(chars), self.call("typing-result")["state"]

    def test_complete_material(self):
        for mode in ("WordsEN", "WordsRU", "English", "Russian"):
            with self.subTest(mode=mode):
                opts = dict(mode=mode, level=1, cycles=2)
                s = self.call("typing-start", seed=1, **opts)
                self.assertFalse(s["canRepeatText"])
                original, result = self.finish(s)
                self.assertTrue(result["canRepeatText"])
                token = result["attemptId"]
                for extra in (dict(repeatSource="stale"), dict(examMode=True), dict(level=2)):
                    with self.assertRaises(EngineError):
                        self.call("typing-start", **(dict(opts, repeatSource=token) | extra))
                s = self.call("typing-start", repeatSource=token, seed=2, **opts)
                self.assertNotEqual(s["id"], token)
                self.assertEqual((s["progressDone"], s["seconds"], s["errors"]), (0, 0, 0))
                repeated, result = self.finish(s, resume=True)
                self.assertEqual(original, repeated)
                self.assertTrue(result["exactReplay"])
                new, result = self.finish(self.call("typing-start", seed=3, **opts))
                self.assertFalse(result["exactReplay"])
                self.assertNotEqual(original, new)

    def test_replay_does_not_create_legacy_record(self):
        opts = dict(mode="WordsEN", level=1)
        _, result = self.finish(self.call("typing-start", **opts))
        card = self.call("typing-records", level=1)["WordsEN"]
        self.assertNotIn("WordsEN", self.call("typing-records", level=0))
        self.finish(self.call("typing-start", repeatSource=result["attemptId"], **opts))
        self.assertEqual(card, self.call("typing-records", level=1)["WordsEN"])
        self.assertNotIn("WordsEN", self.call("typing-records", level=0))

    def test_review_stays_separate(self):
        state = self.call("typing-start", mode="WordsEN", seed=3)
        for i in range(21):
            if i:
                wrong = "x" if state["after"][0] != "x" else "q"
                state = self.call("typing-key", text=wrong)
            state = self.call("typing-key", text=state["after"][0])
        _, result = self.finish(state)
        self.assertEqual(result["errors"], 20)
        self.assertTrue(result["reviewAvailable"])
        source = result["attemptId"]
        for stage in (1, 2, 3):
            state = self.call("typing-review-start", sourceId=source, layout="EN")
            self.assertEqual(state["reviewStage"], stage)
            while not state["finished"]:
                state = self.call("typing-key", text=state["after"][0], layout=state["wantedLayout"])
            result = self.call("typing-result")["state"]
            self.assertEqual(result["sourceMode"], "WordsEN")
            self.assertFalse(result.get("canRepeatText"))
            source = result.get("nextReviewId")
        self.assertFalse(source)
