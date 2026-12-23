"""Shared engine events used by the desktop typing session controllers."""
from contextlib import closing
import os
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine


class TypingInputOutcomeTests(unittest.TestCase):
    def setUp(self):
        profile = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=profile))
        self.engine = self.enterContext(closing(Engine(verify=True)))
        self.engine.call("configure", layout="EN", freshAttempts=True)

    def start(self, mode, **options):
        return self.engine.call("typing-start", mode=mode, seed=0, layout="EN", **options)

    def custom(self, passage, **options):
        catalog = self.engine.call("typing-save-set", title="Input events", content=passage)
        return self.start(catalog["typing"]["sets"][-1]["id"], **options)

    def key(self, text, physical=None):
        data = {"text": text, "layout": "EN"}
        if physical is not None:
            data["physicalKey"] = physical
        return self.engine.call("typing-key", **data)

    def test_negotiation_and_scored_outcome_once(self):
        self.assertEqual(self.engine.call("hello"), {
            "protocolVersion": 1, "capabilities": ["typing-input-outcome"],
        })
        self.assertEqual(self.engine.call("ping"), "ok")
        self.assertIsNone(self.custom("a" * 400)["inputOutcome"])
        self.assertEqual(self.key("v", "V")["inputOutcome"]["kind"], "skip")
        self.key("a", "A")
        missed = self.key("v", "V")
        self.assertEqual(missed["inputOutcome"], {
            "kind": "miss", "physicalKey": "V", "expectedKey": "A",
            "automaticUnits": 0, "errorPauseStarted": False,
        })
        self.assertEqual(missed["errors"], 1)
        self.assertIsNone(self.engine.call("typing-state")["inputOutcome"])
        accepted = self.key("a", "A")
        self.assertEqual(accepted["inputOutcome"]["kind"], "correct")
        self.assertEqual(accepted["progressDone"], 2)
        accuracy = self.engine.call("typing-key-accuracy", layout="EN")
        self.assertEqual(accuracy, {"A": {"correct": 2, "attempts": 3}})

    def test_penalty_applies_only_to_the_scored_miss(self):
        self.custom("a" * 400, pauseOnError=True)
        self.key("a", "A")
        missed = self.key("x", "X")
        self.assertTrue(missed["inputOutcome"]["errorPauseStarted"])
        self.assertIsNotNone(missed["errorPause"])
        would_match = self.key("a", "A")
        self.assertEqual(would_match["inputOutcome"]["kind"], "skip")
        self.assertFalse(would_match["inputOutcome"]["errorPauseStarted"])
        self.assertEqual((would_match["errors"], would_match["progressDone"]), (1, 1))

    def test_exam_outcomes_hide_the_target_and_ignore_duplicate_misses(self):
        start = self.start("exam:en-letters")
        self.assertEqual(self.key("!")["inputOutcome"]["kind"], "skip")
        self.assertEqual(self.key(start["after"][0])["inputOutcome"]["kind"], "correct")
        first_miss = self.key("!", "1")
        self.assertEqual(first_miss["inputOutcome"]["kind"], "miss")
        self.assertIsNone(first_miss["inputOutcome"]["expectedKey"])
        self.assertNotIn("scoreKey", first_miss["inputOutcome"])
        repeated = self.key("!", "1")
        self.assertEqual(repeated["inputOutcome"]["kind"], "skip")
        self.assertEqual(repeated["errors"], first_miss["errors"])

    def test_numpad_uses_one_text_event_without_counting_physical_transition(self):
        digit = self.start("Digits")["after"][0]
        physical = "NumPad" + digit
        event = self.engine.call("typing-physical", key=physical, pressed=True, layout="EN")
        self.assertFalse(event["consumePhysical"])
        self.assertEqual(event["inputOutcome"]["kind"], "skip")
        accepted = self.key(digit, physical)
        self.assertEqual(accepted["inputOutcome"]["kind"], "correct")
        self.assertEqual(accepted["inputOutcome"]["physicalKey"], physical)
        self.assertEqual(accepted["inputOutcome"]["expectedKey"], digit)
        self.assertEqual(self.engine.call("typing-key-accuracy", layout="EN"), {
            physical: {"attempts": 1, "correct": 1},
        })

    def test_true_type_backspace_is_an_edit_not_a_scored_hit(self):
        self.custom("abc " * 100, trueType=True)
        self.key("a", "A")
        missed = self.key("x", "X")
        self.assertEqual(missed["inputOutcome"]["kind"], "miss")
        self.assertEqual(missed["inputOutcome"]["expectedKey"], "B")
        self.assertEqual(self.key("\b", "Backspace")["inputOutcome"]["kind"], "skip")
        self.assertEqual(self.key("b", "B")["inputOutcome"]["kind"], "correct")

    def test_autocomplete_skip_reports_automatic_units_without_an_extra_hit(self):
        start = self.start("CodeAssist", level=0)
        first = start["code"]["rows"][0]
        for character in first[:first.rindex(")")]:
            state = self.key(character)
        self.assertTrue(state["code"]["rightExit"])
        before = self.engine.call("typing-key-accuracy", layout="EN")
        edited = self.engine.call("typing-code-edit", key="Right", layout="EN")
        self.assertEqual(edited["inputOutcome"]["kind"], "auto-insert")
        self.assertEqual(edited["inputOutcome"]["physicalKey"], "Right")
        self.assertEqual(edited["inputOutcome"]["automaticUnits"], 1)
        self.assertEqual(edited["progressDone"], state["progressDone"] + 1)
        self.assertEqual(self.engine.call("typing-key-accuracy", layout="EN"), before)


if __name__ == "__main__":
    unittest.main()
