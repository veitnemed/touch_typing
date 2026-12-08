"""Exercise the shared result analysis and the three-stage hotkey review."""
import os
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


class ShortcutReviewTest(unittest.TestCase):
    def setUp(self):
        directory = self.enterContext(tempfile.TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": directory}))
        self.engine = Engine(verify=True)
        self.addCleanup(self.engine.close)
        self.engine.call("configure", layout="EN", platform="linux")

    def chord(self, keys):
        for key in keys:
            state = self.engine.call("shortcut-key", key=key, pressed=True)
        for key in reversed(keys):
            state = self.engine.call("shortcut-key", key=key, pressed=False)
        return state

    def solve(self, state):
        return self.chord([key["key"] for key in state["guide"]["steps"][state["step"]]])

    def test_analysis_uses_combinations_and_review_retargets_each_stage(self):
        state = self.engine.call("shortcut-start", preset="editing", fixedLength=True, seed=8, physicalHands=True)
        mistakes = {}
        while len(mistakes) < 3:
            skill = state["skill"]
            if skill["keys"] not in mistakes:
                errors = len(mistakes) + 1
                for _ in range(errors):
                    state = self.chord(["Q"])
                    self.assertEqual(state["feedback"], "error")
                mistakes[skill["keys"]] = errors
            state = self.solve(state)
        source = self.engine.call("shortcut-result")
        self.assertTrue(source["reviewAvailable"])
        self.assertEqual([row["errors"] for row in source["shortcutMistakes"]], [3, 2, 1])
        self.assertEqual({row["keys"]: row["errors"] for row in source["shortcutMistakes"]}, mistakes)
        self.assertTrue(all(row["attempts"] > row["errors"] for row in source["shortcutMistakes"]))
        with self.assertRaises(EngineError):
            self.engine.call("shortcut-review-start", session="stale")

        state = self.engine.call("shortcut-review-start", session=source["session"], seed=4, physicalHands=True)
        harder = state["skill"]["keys"]
        self.assertEqual((state["limit"], state["solved"], state["waitingForInput"]), (40, 0, True))
        self.engine.call("shortcut-pause")
        self.assertEqual(self.chord(["Q"])["solved"], 0)
        self.engine.call("shortcut-resume")
        for _ in range(3):
            state = self.chord(["Q"])

        visited = []
        for stage, length in enumerate((14, 13, 13), 1):
            keys = []
            for index in range(length):
                self.assertEqual(state["shortcutReview"], dict(stage=stage, stages=3, stageSolved=index, stageLimit=length))
                keys.append(state["skill"]["keys"])
                state = self.solve(state)
            visited.append(keys)
        self.assertEqual(set(visited[0]), set(mistakes))
        self.assertGreaterEqual(visited[1].count(harder), max(visited[1].count(key) for key in mistakes))
        self.assertTrue(state["finished"])
        final = self.engine.call("shortcut-result")
        self.assertEqual((final["solved"], final["shortcutReview"]["stageSolved"]), (40, 13))
        self.assertFalse(final["reviewAvailable"])
        self.assertEqual(final["shortcutMistakes"][0]["keys"], harder)
        restarted = self.engine.call("shortcut-review-start", physicalHands=True)
        self.assertEqual((restarted["solved"], restarted["shortcutReview"]["stage"]), (0, 1))
        self.assertEqual(self.engine.call("shortcut-result")["score"]["count"], 0)

    def test_clean_workout_has_no_review_but_a_single_miss_is_enough(self):
        state = self.engine.call("shortcut-start", ids=["edit-copy"], physicalHands=True)
        state = self.solve(state)
        self.assertFalse(self.engine.call("shortcut-result")["reviewAvailable"])
        with self.assertRaises(EngineError):
            self.engine.call("shortcut-review-start")
        self.chord(["Q"])
        self.assertTrue(self.engine.call("shortcut-result")["reviewAvailable"])
        state = self.engine.call("shortcut-review-start", physicalHands=True)
        for _ in range(40):
            self.assertEqual(state["skill"]["id"], "edit-copy")
            state = self.solve(state)
        self.assertTrue(state["finished"])
        self.assertEqual(self.engine.call("shortcut-result")["shortcutMistakes"], [])
