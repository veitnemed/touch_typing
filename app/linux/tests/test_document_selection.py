"""Keep the editor selection, not just the target row, through move and undo."""
import test_field_assignments as routes
from test_field_assignments import labels
from test_selection_live import EditorCase
from test_precision_navigation import window


class DocumentSelection(EditorCase):
    begin = routes.FieldAssignments.begin
    gesture = routes.FieldAssignments.gesture
    keys = routes.FieldAssignments.keys

    @staticmethod
    def points(state):
        w = window(state)
        return w["body"], w["bodyAnchor"], w["bodyCursor"]

    def focus(self, state, title):
        number = window(state)["body"].splitlines().index(title) + 1
        return self.keys("LCtrl+G", *labels(str(number)), "Enter")

    def test_move_and_undo_preserve_both_endpoints_in_either_direction(self):
        for selection in (("Right", "LShift+Right", "LShift+Right"), ("End", "LShift+Left", "LShift+Left"),
                          ("LCtrl+L",), ("Right", "Right")):
            with self.subTest(selection=selection):
                self.begin("code-08")
                state = self.gesture("LAlt+2")
                for step, (line, command) in enumerate((("Договориться о встрече", "LAlt+Up"),
                                                         ("Передать папку", "LAlt+Down"))):
                    self.focus(state, line)
                    selected = self.keys(*selection)
                    source, anchor, caret = self.points(selected)
                    moved = self.gesture(command)
                    self.assertEqual(step + 1, moved["solved"])
                    target = window(moved)["body"]
                    shift = target.index(line) - source.index(line)
                    self.assertNotEqual(0, shift)
                    expected = (target, anchor + shift, caret + shift)
                    self.assertEqual(expected, self.points(moved))
                    self.assertEqual(expected, self.points(self.keys("LAlt+1", "LAlt+2")))
                    undo = self.gesture("LCtrl+Z")
                    self.assertEqual(step, undo["solved"])
                    self.assertEqual(self.points(selected), self.points(undo))
                    state = self.gesture(command)
                    self.assertEqual(expected, self.points(state))
                self.assertEqual(3, self.gesture("LCtrl+S")["solved"])

    def test_a_selection_spanning_two_rows_must_not_move_or_earn_a_point(self):
        self.begin("code-08")
        target = self.focus(self.gesture("LAlt+2"), "Договориться о встрече")
        selected = self.keys("LCtrl+L", "LCtrl+L")
        rejected = self.gesture("LAlt+Up")
        self.assertEqual((0, 1), (rejected["solved"], rejected["errors"]))
        self.assertEqual(self.points(selected), self.points(rejected))
        self.assertEqual(window(target)["body"], window(rejected)["body"])
