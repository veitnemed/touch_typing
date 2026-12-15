"""A real repair in another file, without changing the ten-project deck."""
from xml.etree import ElementTree

from diagnostic_gestures import correction, diagnostic_gestures, diagnostic_target
from test_selection_live import EditorCase


class DiagnosticAdaptation(EditorCase):
    def begin(self, seed=13, seconds=600):
        return self.engine.call("selection-start", id="diagnostics", desktopProfile="ubuntu",
                                practiceSeconds=seconds, seed=seed, verifyClock=True)

    def advance_to(self, state, step):
        while state["practice"]["solved"] < step:
            before = state["practice"]["solved"]
            for chord in diagnostic_gestures(state):
                state = self.tap(*chord.split("+"))
            self.assertEqual(before + 1, state["practice"]["solved"], state["task"])
        return state

    def focus(self):
        if not self.path.exists():
            return []
        return [item.attrib for item in ElementTree.parse(self.path).findall("./LiveAdaptive/LiveAdaptiveFocus")
                if item.get("Key", "").startswith("ubuntu/diagnostics/")]

    def test_missed_comma_returns_on_a_panel_selection_after_restart_then_fades(self):
        ordinary = self.advance_to(self.begin(), 5)
        self.assertNotEqual(",", correction(ordinary["task"]))
        self.engine.call("selection-leave")
        self.assertFalse(self.focus())

        start = self.begin()
        repair = self.tap("F8")
        self.assertEqual(",", correction(repair["task"]))
        for count in (1, 2):
            after = self.tap("LShift", ";")
            self.assertEqual((1, count, repair["files"]), (after["solved"], after["errors"], after["files"]))
        self.engine.call("selection-leave")
        self.assertEqual([("ubuntu/diagnostics/repair-44", "editor", "2")],
                         [(row["Key"], row["Condition"], row["Priority"]) for row in self.focus()])
        self.engine = self.open()
        result = self.begin()
        self.assertEqual(start["files"], result["files"])
        self.assertEqual(0, result["practice"]["solved"])
        result = self.advance_to(result, 5)
        self.assertNotEqual(diagnostic_target(repair), diagnostic_target(result))
        self.assertEqual(",", correction(result["task"]))
        doc = result["files"][result["active"]]
        self.assertNotEqual(doc["anchor"], doc["caret"])
        result = self.advance_to(result, 6)
        self.engine.call("selection-finish")
        self.assertEqual([("panel", "1")], [(row["Condition"], row["Priority"]) for row in self.focus()])
        result = self.engine.call("selection-extend", session=result["session"])
        result = self.advance_to(result, 40)
        self.assertEqual((2, 0), (result["practice"]["completed"], result["practice"]["errors"]))
        self.assertFalse(self.focus())

    def test_no_adaptation_for_navigation_or_single_assignment(self):
        for seconds, actions in ((0, [("F8",), ("LShift", ";")]), (600, [("F1",), (",",)])):
            self.begin(seconds=seconds)
            for action in actions:
                self.tap(*action)
            self.engine.call("selection-leave")
            self.assertFalse(self.focus())

    def test_preview_on_the_reordered_deck_is_a_copy_not_a_second_deal(self):
        self.begin()
        self.tap("F8")
        self.assertTrue(self.tap("F1")["hint"])
        self.engine.call("selection-leave")
        state = self.advance_to(self.begin(), 5)
        self.assertEqual(",", correction(state["task"]))
        demo = self.engine.call("selection-demo", session=state["session"])
        self.assertEqual(state["files"], demo["steps"][0]["state"]["files"])
        self.assertEqual(6, demo["steps"][-1]["state"]["solved"])
        returned = self.engine.call("selection-demo-end", session=state["session"])
        self.assertEqual((5, state["files"]), (returned["solved"], returned["files"]))
        self.advance_to(returned, 6)
        self.engine.call("selection-finish")
        self.assertEqual([("panel", "4")], [(row["Condition"], row["Priority"]) for row in self.focus()])
