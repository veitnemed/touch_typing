"""Exercise the shared result analysis and the three-stage hotkey review."""
import os
import tempfile
import time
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

    def test_side_miss_is_attributed_to_the_modifier_used_and_reviewed_by_command(self):
        for command, letter, wrong, right, advice in (
                ("edit-copy", "C", "LCtrl", "RCtrl", "правый Ctrl"),
                ("code-quick-open", "P", "RCtrl", "LCtrl", "левый Ctrl")):
            with self.subTest(command=command):
                self.engine.call("shortcut-start", ids=[command], limit=3, physicalHands=True)
                miss = self.chord([wrong, letter])
                self.assertEqual((miss["mistakeKey"], miss["highlightMistakeKey"]), (wrong, wrong))
                self.assertEqual(self.chord([right, letter])["solved"], 1)
                result = self.engine.call("shortcut-result")
                self.assertEqual(result["topMistakes"], [dict(key=wrong, count=1)])
                row, = result["shortcutMistakes"]
                self.assertEqual((row["attempts"], row["errors"], row["keys"]), (2, 1, "Ctrl+" + letter))
                self.assertIn(advice, row["sideHint"])
                review = self.engine.call("shortcut-review-start", session=result["session"], physicalHands=True)
                self.assertEqual((review["skill"]["id"], review["limit"]), (command, 40))
                self.chord(["J"])
                row, = self.engine.call("shortcut-result")["shortcutMistakes"]
                self.assertFalse(row.get("sideHint"), "the new run inherited the previous side correction")

    def test_review_uses_current_keyboard_and_preserves_the_opposite_hand_guide(self):
        self.engine.call("shortcut-start", ids=["edit-copy"], physicalHands=True)
        self.assertEqual(self.chord(["LCtrl", "C"])["solved"], 0)
        result = self.engine.call("shortcut-result")
        review = self.engine.call("shortcut-review-start", session=result["session"],
                                  physicalHands=True, mergedCtrl=True)
        self.assertEqual(review["guide"]["steps"][0][0]["key"], "RCtrl")
        self.assertEqual(self.chord(["LCtrl", "C"])["solved"], 1)
        self.assertEqual(self.chord(["LCtrl", "V"])["solved"], 1)
        row, = self.engine.call("shortcut-result")["shortcutMistakes"]
        self.assertFalse(row.get("sideHint"))

    def test_different_errors_do_not_invent_a_side_miss(self):
        for keys in (["LCtrl", "J"], ["C"], ["LAlt", "C"], ["LCtrl", "LShift", "C"]):
            with self.subTest(keys=keys):
                self.engine.call("shortcut-start", ids=["edit-copy"], limit=3, physicalHands=True)
                self.assertEqual(self.chord(keys)["solved"], 0)
                row, = self.engine.call("shortcut-result")["shortcutMistakes"]
                self.assertFalse(row.get("sideHint"))
        self.engine.call("shortcut-start", ids=["edit-copy"], limit=3, physicalHands=True, examMode=True)
        self.assertNotIn("правый", self.chord(["LCtrl", "C"])["status"])
        self.assertEqual(self.engine.call("shortcut-result")["shortcutMistakes"], [])

    def test_two_one_handed_modifiers_do_not_blame_the_letter(self):
        self.engine.call("shortcut-start", ids=["terminal-paste"], limit=3, physicalHands=True)
        self.assertEqual(self.chord(["LCtrl", "LShift", "V"])["solved"], 0)
        self.assertEqual(self.chord(["LCtrl", "RShift", "V"])["solved"], 1)
        result = self.engine.call("shortcut-result")
        self.assertEqual(result["topMistakes"], [], "either modifier could move to the other hand")
        row, = result["shortcutMistakes"]
        self.assertIn("правый", row["sideHint"])
        self.assertEqual((row["attempts"], row["errors"]), (2, 1))

    def test_tempo_measures_only_active_intervals_between_completed_commands(self):
        call = self.engine.call
        call("shortcut-start", ids=["edit-copy"], limit=4, physicalHands=True)
        self.assertIsNone(call("shortcut-result").get("actionsPerMinute"))
        self.assertEqual(self.chord(["LCtrl", "C"])["solved"], 0)
        first_start = time.monotonic()
        self.assertEqual(self.chord(["RCtrl", "C"])["solved"], 1)
        first_end = time.monotonic()
        self.assertIsNone(call("shortcut-result").get("actionsPerMinute"))
        pause_start = time.monotonic()
        call("shortcut-pause")
        pause_end = time.monotonic()
        time.sleep(.3)
        resume_start = time.monotonic()
        call("shortcut-resume")
        resume_end = time.monotonic()
        time.sleep(1.05)
        # A wrong letter consumes active time but earns no interval.
        self.assertEqual(self.chord(["RCtrl", "J"])["solved"], 1)

        def verify_intervals(n):
            before = time.monotonic()
            self.assertEqual(self.chord(["RCtrl", "C"])["solved"], n + 1)
            after = time.monotonic()
            rate = call("shortcut-result")["actionsPerMinute"]
            duration = 60 * n / rate
            self.assertGreaterEqual(duration, before - resume_end + pause_start - first_end - .01)
            self.assertLessEqual(duration, after - resume_start + pause_end - first_start + .01)
            return rate

        verify_intervals(1)
        rate = verify_intervals(2)
        time.sleep(.05)
        self.assertEqual(call("shortcut-result")["actionsPerMinute"], rate)
        call("shortcut-start", ids=["edit-copy"], limit=4, physicalHands=True)
        self.assertIsNone(call("shortcut-result").get("actionsPerMinute"))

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
