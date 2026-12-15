"""A held key must not type in another notebook, cell or editor session."""
import test_cell_notebook_workflow as notebook
import test_field_assignments as field
from test_selection_live import EditorCase


class NotebookNavigation(EditorCase):
    begin = notebook.NotebookWorkflow.begin
    click = notebook.NotebookWorkflow.click
    open_target = notebook.NotebookWorkflow.open_target
    gesture = field.FieldAssignments.gesture
    keys = field.FieldAssignments.keys

    def prepare(self, lesson):
        if lesson == "run-cells":
            state = self.open_target(self.begin())
        else:
            state = self.engine.call("selection-start", id=lesson, seed=13, verifyClock=True,
                                     desktopProfile="ubuntu")
            for _ in range(30):
                if state.get("notebook"):
                    break
                state = self.keys(*field.guided(state))
        self.assertTrue(state.get("notebook"))
        if not state["notebook"]["editing"]:
            state = self.tap("Enter")
        self.assertTrue(state["notebook"]["editing"])
        return state

    def check_new_owner(self, state):
        self.assertTrue(state["notebook"]["editing"])
        stale = self.key("A", repeat=True)
        self.assertEqual(state["notebook"], stale["notebook"])
        self.assertEqual((state["solved"], state["errors"]), (stale["solved"], stale["errors"]))
        self.key("A", False)
        fresh = self.key("A")
        continued = self.key("A", repeat=True)
        self.key("A", False)
        self.assertNotEqual(state["notebook"]["cells"], fresh["notebook"]["cells"])
        self.assertEqual(fresh["notebook"]["caret"] + 1, continued["notebook"]["caret"])

    def test_clicking_an_open_tab_is_as_safe_as_keyboard_navigation(self):
        for route in ("tab", "keyboard"):
            with self.subTest(route=route):
                first = self.prepare("run-cells")
                other = self.tap("LCtrl", "PageDown")["active"]
                self.tap("Enter")
                self.tap("LCtrl", "PageUp")
                held = self.key("A")
                if route == "tab":
                    target = self.click(held, "tab", other, first["files"][other]["name"])
                else:
                    target = self.tap("LCtrl", "PageDown")
                self.assertEqual(other, target["active"])
                self.check_new_owner(target)
                self.assertEqual(held["notebook"], self.tap("LCtrl", "PageUp")["notebook"])

    def test_holding_a_letter_while_changing_cell_or_leaving_edit_mode(self):
        for lesson in ("run-cells", "night-express", "field-code-02"):
            for mode in ("other-cell", "leave-enter"):
                with self.subTest(lesson=lesson, route=mode):
                    self.prepare(lesson)
                    held = self.key("A")
                    book = held["notebook"]
                    if mode == "other-cell":
                        index = (book["selected"] + 1) % len(book["cells"])
                        after = self.click(held, "edit", index, book["cells"][index]["id"], offset=3)
                        self.assertNotEqual(book["selected"], after["notebook"]["selected"])
                    else:
                        self.assertFalse(self.tap("Esc")["notebook"]["editing"])
                        after = self.tap("Enter")
                    self.check_new_owner(after)

    def test_rejected_click_does_not_interrupt_typing(self):
        self.prepare("run-cells")
        held = self.key("A")
        self.assertEqual(held, self.click(held, "edit", 1, "stale-cell", offset=3))
        self.assertEqual(held["notebook"]["caret"] + 1, self.key("A", repeat=True)["notebook"]["caret"])
        self.key("A", False)

    def test_command_navigation_repeats_but_a_held_delete_stops_at_the_boundary(self):
        self.prepare("night-express")
        self.tap("Esc")
        self.assertEqual(1, self.key("Down")["notebook"]["selected"])
        self.assertEqual(2, self.key("Down", repeat=True)["notebook"]["selected"])
        self.key("Down", False)
        self.tap("Enter")
        self.tap("End")
        held = self.key("Backspace")
        first = held["notebook"]["cells"][0]
        clicked = self.click(held, "edit", 0, first["id"], offset=4)
        self.assertEqual(4, clicked["notebook"]["caret"])
        self.assertEqual(clicked["notebook"], self.key("Backspace", repeat=True)["notebook"])
        self.key("Backspace", False)
        self.assertEqual(3, self.tap("Backspace")["notebook"]["caret"])
