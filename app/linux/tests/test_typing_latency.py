"""Per-key timing survives a draft and creates a review for slow, accurate typing."""

import os
import time
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine


class TypingLatencyIntegration(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root))
        self.engine = Engine(verify=True)
        self.addCleanup(lambda: self.engine.close())
        self.engine.call("configure", platform="linux", layout="EN")
        catalog = self.engine.call("typing-save-set", title="Измерение связок", content="abcd " * 90)
        self.mode = catalog["typing"]["sets"][-1]["id"]

    def test_compact_state_keeps_the_current_key_and_all_results(self):
        self.engine.call("configure", platform="windows", layout="EN", compactTyping=True)
        self.engine.call("typing-start", mode=self.mode, layout="EN", seed=11)
        self.engine.call("typing-key", text="a", layout="EN")
        for expected in "bc":
            state = self.engine.call("typing-key", text="x", layout="EN")
            self.assertEqual([row["key"] for row in state["keyTimings"]], [expected])
            self.assertEqual(state["keyTimings"][0]["errors"], 1)
            self.assertEqual(self.engine.call("typing-state")["keyTimings"], state["keyTimings"])
            self.engine.call("typing-key", text=expected, layout="EN")
        paused = self.engine.call("typing-pause")
        self.assertTrue({"b", "c"} <= {row["key"] for row in paused["keyTimings"]})
        resumed = self.engine.call("typing-resume")
        self.assertEqual(resumed["keyTimings"], [])
        self.engine.call("configure", platform="windows", layout="EN", compactTyping=False)
        self.assertEqual(self.engine.call("typing-state")["keyTimings"], paused["keyTimings"])
        self.engine.call("configure", platform="windows", layout="EN", compactTyping=True)
        result = self.engine.call("typing-result", layout="EN")["state"]
        self.assertEqual(result["keyTimings"], paused["keyTimings"])
        while not resumed["finished"]:
            resumed = self.engine.call("typing-key", text=resumed["after"][0], layout="EN")
        self.assertEqual(resumed["keyTimings"], self.engine.call("typing-result")["state"]["keyTimings"])
        self.assertEqual(resumed["errors"], 2)

    def test_compact_long_lesson_limits_only_the_visible_tape(self):
        self.engine.call("configure", platform="windows", layout="EN", compactTyping=True)
        text = "the quick brown fox jumps " * 40
        catalog = self.engine.call("typing-save-set", title="Long tape", content=text)
        mode = catalog["typing"]["sets"][-1]["id"]
        live = self.engine.call("typing-start", mode=mode, layout="EN", seed=11)
        for _ in range(120):
            live = self.engine.call("typing-key", text=live["after"][0], layout="EN")
        self.assertEqual(live["progressDone"], 120)
        paused = self.engine.call("typing-pause")
        self.assertGreater(len(paused["after"]), 96)
        self.assertEqual(live["after"], paused["after"][:96])
        self.assertEqual(live["before"], paused["before"][-96:])
        resumed = self.engine.call("typing-resume")
        self.assertEqual(resumed["after"], live["after"])
        self.assertEqual(resumed["before"], live["before"])

    def test_compact_navigation_keeps_direction_statistics_and_a_full_checkpoint(self):
        self.engine.call("configure", platform="windows", layout="EN", compactTyping=True)
        state = self.engine.call("typing-start", mode="NavigationFlow", layout="EN", seed=13)

        def move(key):
            self.engine.call("typing-physical", key=key, pressed=True)
            return self.engine.call("typing-physical", key=key, pressed=False)

        state = move(state["expected"])
        self.assertEqual(state["expectedKind"], "command")
        state = move("End" if state["expected"] != "End" else "Home")
        self.assertEqual(state["errors"], 1)
        self.assertEqual([row["key"] for row in state["keyTimings"]], [state["expected"]])
        self.assertEqual(sum(row["errors"] for row in state["navigationStats"]["directions"]), 1)
        paused = self.engine.call("typing-pause")
        self.assertEqual(paused["keyTimings"][0]["key"], state["expected"])
        resumed = self.engine.call("typing-continue")
        self.assertEqual(resumed["keyTimings"], state["keyTimings"])
        self.assertEqual(resumed["navigation"], state["navigation"])
        self.assertEqual(resumed["navigationStats"], state["navigationStats"])
        while resumed["navigation"]["stage"] < 5 or resumed["expectedKind"] != "command":
            if resumed["expectedKind"] == "command":
                resumed = move(resumed["expected"])
            else:
                resumed = self.engine.call("typing-key", text=resumed["navigation"]["fragment"][0], layout="EN")
        hidden = move("End" if resumed["expected"] != "End" else "Home")
        self.assertEqual(hidden["keyTimings"], [])
        stopped = self.engine.call("typing-stop")
        self.assertEqual(sum(row["errors"] for row in stopped["keyTimings"]), 2)

    def test_slow_word_boundary_rehearsed_in_context(self):
        for layout, phrase, pair in (("EN", "red boat ", " b"), ("RU", "дом стоит ", " с")):
            with self.subTest(layout=layout):
                catalog = self.engine.call("typing-save-set", title="Слова " + layout, content=phrase * 42)
                state = self.engine.call("typing-start", mode=catalog["typing"]["sets"][-1]["id"], layout=layout)
                while not state["finished"]:
                    key = state["after"][0]
                    if state["progressDone"] < 4 * len(phrase):
                        time.sleep(0.65 if key == pair[1] else 0.045)
                    state = self.engine.call("typing-key", text=key, layout=layout)
                result = self.engine.call("typing-result", layout=layout)["state"]
                self.assertIn((pair, layout), [(e["pair"], e["layout"]) for e in result["slowPairs"]])
                review = self.engine.call("typing-review-start", sourceId=result["attemptId"], layout=layout)
                passage = ""
                while not review["finished"]:
                    key = review["after"][0]
                    passage += key
                    review = self.engine.call("typing-key", text=key, layout=layout)
                self.assertRegex(passage, r"\w+" + pair + r"\w+")
                self.assertNotIn("  ", passage)

    def test_slow_case_change_and_punctuation_keep_exact_transition(self):
        catalog = self.engine.call("typing-save-set", title="Переходы", content="abcd aB ): xyz " * 30)
        state = self.engine.call("typing-start", mode=catalog["typing"]["sets"][-1]["id"], layout="EN")
        while not state["finished"]:
            key = state["after"][0]
            if state["progressDone"] < 45:
                time.sleep(0.65 if key in "B:" else 0.05)
            state = self.engine.call("typing-key", text=key, layout="EN")
        result = self.engine.call("typing-result", layout="EN")["state"]
        self.assertTrue({"aB", "):"} <= {row["pair"] for row in result["slowPairs"]})
        review = self.engine.call("typing-review-start", sourceId=result["attemptId"], layout="EN")
        passage = ""
        while not review["finished"]:
            key = review["after"][0]
            passage += key
            review = self.engine.call("typing-key", text=key, layout="EN")
        self.assertIn("aB", passage)
        self.assertIn("):", passage)
        self.assertRegex(passage, r"(dataBuffer|areaBounds|extraBits)")
        self.assertRegex(passage, r"(if|while|def) [a-z]+\([a-z]*\):")

    def test_slow_key_and_pair_without_misses_produce_a_review(self):
        state = self.engine.call("typing-start", mode=self.mode, layout="EN", seed=11)
        for _ in range(3):
            for char in "abcd ":
                self.assertEqual(state["after"][0], char)
                time.sleep(0.60 if char == "d" else 0.075)
                state = self.engine.call("typing-key", text=char, layout="EN")
        by_key = {row["key"]: row for row in state["keyTimings"]}
        self.assertGreaterEqual(by_key["d"]["medianMs"], 450)
        self.assertEqual(by_key["d"]["count"], 3)
        self.assertTrue(any(row["pair"] == "cd" for row in state["slowPairs"]))

        self.engine.call("typing-suspend", layout="EN")
        self.engine.close()
        self.engine = Engine(verify=True)
        self.engine.call("configure", platform="linux", layout="EN")
        state = self.engine.call("typing-continue", layout="EN")
        self.assertEqual(next(row for row in state["keyTimings"] if row["key"] == "d")["count"], 3)
        while not state["finished"]:
            state = self.engine.call("typing-key", text=state["after"][0], layout="EN")
        result = self.engine.call("typing-result", layout="EN")["state"]
        self.assertEqual(result["errors"], 0)
        self.assertTrue(result["reviewAvailable"], "slow links merit practice despite perfect accuracy")
        history = self.engine.call("typing-history-result", sourceId=result["attemptId"], layout="EN")["state"]
        self.assertTrue(any(row["key"] == "d" for row in history["keyTimings"]))
        self.assertTrue(any(row["pair"] == "cd" for row in history["slowPairs"]))
        review = self.engine.call("typing-review-start", sourceId=result["attemptId"], layout="EN")
        self.assertEqual(review["reviewStage"], 1)
        self.assertEqual(review["reviewTotalStages"], 3)


if __name__ == "__main__":
    unittest.main()
