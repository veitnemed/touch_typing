"""A compositor-confirmed layout change is an original shortcut, with scoped proof."""
from contextlib import closing
import os
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine


class ShortcutNativeLayout(unittest.TestCase):
    def test_native_fallback_only_scores_matching_current_step_once(self):
        with TemporaryDirectory() as root, patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root), closing(Engine(verify=True)) as engine:
            state = engine.call("shortcut-start", ids=["window-layout"], seed=2)
            proof = dict(stepToken=state["stepToken"], key="LSuper", before="EN", after="RU")
            self.assertFalse(state["canVerifyNativeLayout"])
            self.assertEqual(engine.call("shortcut-native-layout", **proof)["solved"], 0)
            state = engine.call("shortcut-input-mode", mode="substitute", stepToken=state["stepToken"])
            self.assertTrue(state["canVerifyNativeLayout"])
            for wrong in ({"stepToken": proof["stepToken"] - 1}, {"key": "LAlt"}, {"after": "EN"}, {"before": "DE"}):
                self.assertEqual(engine.call("shortcut-native-layout", **(proof | wrong))["score"]["count"], 0)
            engine.call("shortcut-pause")
            self.assertEqual(engine.call("shortcut-native-layout", **proof)["solved"], 0)
            engine.call("shortcut-resume")
            state = engine.call("shortcut-native-layout", **proof)
            self.assertEqual((state["solved"], state["score"]["correct"], state["score"]["substituteCount"]), (1, 1, 0))
            self.assertNotEqual(proof["stepToken"], state["stepToken"])
            self.assertEqual(engine.call("shortcut-native-layout", **proof)["score"]["count"], 1)

    def test_native_proof_does_not_replace_physical_win_or_other_chords(self):
        with TemporaryDirectory() as root, patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root), closing(Engine(verify=True)) as engine:
            state = engine.call("shortcut-start", ids=["window-left"])
            state = engine.call("shortcut-input-mode", mode="substitute", stepToken=state["stepToken"])
            self.assertFalse(state["canVerifyNativeLayout"])
            self.assertEqual(engine.call("shortcut-native-layout", stepToken=state["stepToken"],
                                         key="LSuper", before="EN", after="RU")["solved"], 0)
            state = engine.call("shortcut-start", ids=["window-layout"], examMode=True)
            engine.call("shortcut-input-mode", mode="exact", stepToken=state["stepToken"])
            engine.call("shortcut-key", key="RSuper", pressed=True)
            state = engine.call("shortcut-key", key="Space", pressed=True)
            self.assertEqual((state["solved"], state["score"]["correct"], state["score"]["substituteCount"]), (1, 1, 0))


if __name__ == "__main__":
    unittest.main()
