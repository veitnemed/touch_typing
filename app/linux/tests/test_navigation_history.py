"""Navigation-only scores survive restarts and only refer to older attempts."""
from contextlib import closing
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET

from platform_linux import Engine
from test_registered_keyboard import transitions


class NavigationHistory(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root))
        self.xml = Path(root) / "TouchTypingStudio-QA" / "progress.xml"
        self.engine = self.open()

    def open(self):
        engine = self.enterContext(closing(Engine(verify=True)))
        engine.call("configure", platform="windows", layout="EN", freshAttempts=True)
        return engine

    def start(self, layout="EN"):
        return self.engine.call("typing-start", mode="NavigationFlow", layout=layout, seed=13)

    def exercise(self, run, mistakes=0, finish_with_typo=False):
        letters = {"Home": "U", "Left": "J", "End": "O", "Right": "L", "Up": "I", "Down": "K"}

        def send(operation, **args):
            return self.engine.call(operation, layout=run["wantedLayout"], **args)

        # Miss at distinct positions, so a held key or repeated error cannot inflate the score.
        for _ in range(run["progressTotal"]):
            expected = run["expected"]
            if run["expectedKind"] == "command":
                if mistakes and run["progressDone"] and expected in letters:
                    transitions("typing-physical", "Shift+" + letters[expected], send)
                    mistakes -= 1
                run = transitions("typing-physical", expected, send)
                if expected in letters and not mistakes and not finish_with_typo:
                    return run
            else:
                if finish_with_typo and not run["errors"]:
                    send("typing-key", text="~")
                run = send("typing-key", text={"·": " ", "↵": "\n", "⇥": "\t"}.get(expected, expected))
        if finish_with_typo:
            self.assertTrue(run["finished"])
            return run
        self.fail("No movement in NavigationFlow")

    def stop(self):
        self.engine.call("typing-stop")
        self.engine.call("typing-stop")  # a repeated close must not duplicate a measurement
        return self.engine.call("typing-result")["state"]

    def test_previous_and_adaptation_use_only_this_layout_and_measured_attempts(self):
        initial = self.start()
        self.assertIsNone(initial["navigationStats"]["accuracy"])
        self.assertIsNone(initial["navigationStats"]["previousAccuracy"])
        self.exercise(initial, mistakes=2)
        result = self.stop()
        stats = result["navigationStats"]
        self.assertEqual(stats["trend"], [])
        self.assertGreaterEqual(stats["mixups"], 2)
        correct = sum(row["correct"] for row in stats["directions"])
        errors = sum(row["errors"] for row in stats["directions"])
        self.assertGreater(correct, 0)
        self.assertEqual(errors, 2)
        self.assertAlmostEqual(stats["accuracy"], 100 * correct / (correct + errors))

        self.engine.close()
        self.engine = self.open()
        ru = self.start("RU")
        self.assertEqual(ru["navigationStats"]["trend"], [])
        self.assertFalse(ru["navigationStats"]["adaptive"])
        self.exercise(ru)
        self.assertEqual(self.stop()["navigationStats"]["accuracy"], 100)

        en = self.start()
        self.assertTrue(en["navigationStats"]["adaptive"])
        self.assertEqual(en["navigationStats"]["trend"], [stats["accuracy"]])
        self.assertEqual(en["navigationStats"]["previousAccuracy"], stats["accuracy"])
        self.exercise(en)
        self.engine.call("typing-discard")
        self.start()
        self.stop()  # no physical actions yet
        self.assertEqual(self.start()["navigationStats"]["trend"], [stats["accuracy"]])
        self.engine.call("typing-discard")
        self.assertEqual(self.start("RU")["navigationStats"]["trend"], [100])

    def test_last_ten_in_order_and_reopened_history_never_includes_a_future_run(self):
        scores = []
        for index in range(12):
            run = self.start()
            self.assertEqual(run["navigationStats"]["trend"], scores[-10:])
            self.exercise(run, mistakes=index % 2)
            result = self.stop()
            self.assertEqual(result["navigationStats"]["trend"], scores[-10:])
            scores.append(result["navigationStats"]["accuracy"])
            if index == 7:
                older = result["attemptId"]
        self.engine.close()
        self.engine = self.open()
        archived = self.engine.call("typing-history-result", sourceId=older)["state"]["navigationStats"]
        self.assertEqual(archived["accuracy"], scores[7])
        self.assertEqual(archived["previousAccuracy"], scores[6])
        self.assertEqual(archived["trend"], scores[1:7])
        latest = self.engine.call("typing-history-result", sourceId=result["attemptId"])["state"]
        self.assertEqual(latest["navigationStats"], result["navigationStats"])
        self.assertEqual(self.start()["navigationStats"]["trend"], scores[-10:])
        raw = ET.parse(self.xml).findtext("NavigationFlowHistory")
        self.assertNotIn('"trend"', raw)
        self.assertEqual(len(json.loads(raw)["en"]), 11)

    def test_malformed_optional_history_cannot_block_practice(self):
        self.xml.parent.mkdir(exist_ok=True)
        self.xml.write_text("<StudioProfile><NavigationFlowHistory>{broken</NavigationFlowHistory></StudioProfile>",
                            encoding="utf-8")
        run = self.start()
        self.assertEqual(run["navigationStats"]["trend"], [])
        self.exercise(run)
        self.stop()
        self.assertEqual(self.start()["navigationStats"]["trend"], [100])

    def test_a_finished_run_keeps_switch_measurements_and_separates_text_errors(self):
        state = self.exercise(self.start("RU"), finish_with_typo=True)
        self.assertEqual(state["errors"], 1)
        self.assertLess(state["accuracy"], 100)
        stats = state["navigationStats"]
        self.assertEqual(stats["accuracy"], 100)
        self.assertGreater(stats["toMotionCount"], 0)
        self.assertGreater(stats["toTextCount"], 0)
        self.assertTrue(all(row["correct"] > 0 for row in stats["directions"]))
        self.engine.close()
        self.engine = self.open()
        saved = self.engine.call("typing-history-result", sourceId=state["id"])["state"]
        self.assertEqual(saved["navigationStats"], stats)
        self.assertEqual(self.start("RU")["navigationStats"]["trend"], [100])
