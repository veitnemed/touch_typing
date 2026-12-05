"""A new desktop attempt starts at the beginning, including on an old profile."""
from contextlib import closing
import os
import tempfile
import time
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError
from test_project_file_practice import chord


class FreshAttempts(unittest.TestCase):
    def setUp(self):
        profile = self.enterContext(tempfile.TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=profile))

    def open(self, fresh=True):
        engine = self.enterContext(closing(Engine(verify=True)))
        engine.call("configure", platform="linux", layout="EN", freshAttempts=fresh)
        return engine

    def test_text_and_mixed_typing_restart_after_leaving(self):
        old = self.open(fresh=False)
        state = old.call("typing-start", mode="English", layout="EN", seed=7)
        old.call("typing-key", text=state["after"][0], layout="EN")
        old.call("typing-suspend")
        self.assertIsNotNone(old.call("library")["typing"]["draft"])

        engine = self.open()
        self.assertIsNone(engine.call("library")["typing"]["draft"])
        with self.assertRaises(EngineError):
            engine.call("typing-continue")
        for mode in ("English", "Digits"):
            with self.subTest(mode=mode):
                state = engine.call("typing-start", mode=mode, layout="EN", seed=7)
                initial = state["after"]
                state = engine.call("typing-key", text=initial[0], layout="EN")
                self.assertEqual(state["progressDone"], 1)
                self.assertEqual(engine.call("typing-pause")["progressDone"], 1)
                self.assertEqual(engine.call("typing-resume")["progressDone"], 1)
                engine.call("typing-suspend")
                self.assertIsNone(engine.call("typing-state"))
                self.assertEqual(engine.call("library")["typingHistory"], [])
                state = engine.call("typing-start", mode=mode, layout="EN", seed=7)
                self.assertEqual((state["progressDone"], state["after"]), (0, initial))

        self.assertIsNotNone(self.open(fresh=False).call("library")["typing"]["draft"])

    def test_live_starts_at_first_goal_even_with_an_old_checkpoint(self):
        options = dict(app="code", mode="sandbox", level=0, guidance="guided", seconds=0,
                       seed=0, desktopProfile="ubuntu", mission="code-guide")
        legacy = self.open(fresh=False)
        initial = legacy.call("lab-start", **options)
        legacy.call("lab-resume")
        self.assertEqual(chord(legacy, initial["task"]["keys"])["solved"], 1)
        legacy.call("lab-pause")
        self.assertTrue(legacy.call("lab-catalog", desktopProfile="ubuntu")["drafts"])

        engine = self.open()
        self.assertEqual(engine.call("lab-catalog", desktopProfile="ubuntu")["drafts"], [])
        state = engine.call("lab-start", **options, **{"continue": True})
        self.assertEqual(state["solved"], 0)
        self.assertEqual(state["task"]["id"], initial["task"]["id"])
        engine.call("lab-resume")
        self.assertEqual(chord(engine, state["task"]["keys"])["solved"], 1)
        self.assertEqual(engine.call("lab-pause")["solved"], 1)
        self.assertEqual(engine.call("lab-resume")["solved"], 1)
        engine.call("lab-leave")
        self.assertEqual(engine.call("lab-start", **options)["solved"], 0)

    def test_review_ignores_old_position_and_records_a_new_completion_once(self):
        legacy = self.open(fresh=False)
        source = legacy.call("typing-save-set", title="Свой текст", content="a" * 400)
        state = legacy.call("typing-start", mode=source["typing"]["sets"][-1]["id"], layout="EN")
        for _ in range(12):
            legacy.call("typing-key", text="x", layout="EN")
        while not state["finished"]:
            state = legacy.call("typing-key", text="a", layout="EN")
        attempt = legacy.call("typing-result", layout="EN")["state"]
        self.assertTrue(attempt["reviewAvailable"])
        source_id = attempt["attemptId"]
        start_legacy = legacy.call("typing-review-start", sourceId=source_id, layout="EN")
        missed = legacy.call("typing-key", text="1", layout="EN")
        self.assertEqual(missed["errorPause"]["durationMs"], 2000)
        time.sleep((missed["errorPause"]["remainingMs"] + 40) / 1000)
        legacy.call("typing-key", text=start_legacy["after"][0], layout="EN")
        legacy.call("typing-pause")
        self.assertEqual(legacy.call("library")["typing"]["reviewDrafts"][0]["position"], 1)

        engine = self.open()
        other_window = self.open()
        self.assertEqual(engine.call("library")["typing"]["reviewDrafts"], [])
        start = engine.call("typing-review-start", sourceId=source_id, layout="EN")
        self.assertEqual((start["progressDone"], start["errors"]), (0, 0))
        engine.call("typing-key", text=start["after"][0], layout="EN")
        engine.call("typing-suspend")
        self.assertIsNone(engine.call("typing-state"))
        second = engine.call("typing-review-start", sourceId=source_id, layout="EN")
        engine.call("typing-suspend")
        state = engine.call("typing-review-start", sourceId=source_id, layout="EN")
        self.assertEqual(state["progressDone"], 0)
        self.assertEqual(len({start["progressTotal"], second["progressTotal"], state["progressTotal"]}), 3)
        parallel = other_window.call("typing-review-start", sourceId=source_id, layout="EN")
        for _ in range(state["progressTotal"]):
            state = engine.call("typing-key", text=state["after"][0], layout="EN")
        self.assertTrue(state["finished"])
        with self.assertRaises(EngineError):
            for _ in range(parallel["progressTotal"]):
                parallel = other_window.call("typing-key", text=parallel["after"][0], layout="EN")
        source = engine.call("typing-history-result", sourceId=source_id, layout="EN")["state"]
        result = engine.call("typing-history-result", sourceId="review/" + source_id, layout="EN")["state"]
        self.assertFalse(source["reviewAvailable"])
        self.assertEqual(result["errors"], 0)
        matches = [item for item in engine.call("library")["typingHistory"] if item["sourceId"] == "review/" + source_id]
        self.assertEqual(len(matches), 1)
