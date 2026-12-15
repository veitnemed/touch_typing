"""Credit the selection which actually supplied a pasted editor line."""
import re

import test_field_editor_navigation_evidence as editor
from test_selection_live import EditorCase


class ClipboardCredit(EditorCase):
    begin = editor.FieldEditorNavigationEvidence.begin
    keys = editor.FieldEditorNavigationEvidence.keys
    gesture = editor.FieldEditorNavigationEvidence.gesture
    type = editor.FieldEditorNavigationEvidence.type
    pick = editor.FieldEditorNavigationEvidence.pick
    goto = editor.FieldEditorNavigationEvidence.goto

    def transfer(self, *copies):
        state = self.begin("field-code-09", practice=True)
        source, destination, line = re.search(r"из (\S+) в (\S+) строку «([^»]+)»", state["task"]).groups()
        opened = self.pick(source)
        original = editor.current_window(opened)["body"]
        n = original.splitlines().index(line) + 1
        for copy in copies:
            self.goto(n)
            if copy == "whole":
                self.keys("LCtrl+L")
            elif copy == "reverse":
                self.keys("End", "LShift+Home")
            elif copy == "partial":
                self.keys("LShift+Right")
            elif copy == "elsewhere":
                self.keys("LCtrl+Home", "LCtrl+L")
            else:
                self.assertEqual("bare", copy)
            copied = self.keys("LCtrl+C")
            self.assertEqual((0, 0), (copied["solved"], copied["errors"]))
            self.assertEqual(original, editor.current_window(copied)["body"])
        initial = editor.current_window(self.pick(destination))["body"]
        pasted = self.keys("LCtrl+End", "LCtrl+V")
        result = editor.current_window(pasted)["body"]
        if copies[-1] in ("partial", "elsewhere"):
            self.assertEqual((0, 1, initial), (pasted["solved"], pasted["errors"], result))
        else:
            self.assertEqual((1, 0, initial + line + "\n"), (pasted["solved"], pasted["errors"], result))
        return {row["id"]: row["solved"] for row in self.engine.call("selection-finish")["practice"]["skills"]}

    def test_replacing_the_clipboard_replaces_its_evidence(self):
        for sequence in [("whole", "bare"), ("reverse", "bare"), ("bare",), ("bare", "whole"),
                         ("bare", "reverse"), ("partial", "whole"), ("elsewhere", "bare")]:
            with self.subTest(sequence=sequence):
                skills = self.transfer(*sequence)
                self.assertEqual((1, 1), (skills["copy"], skills["transfer"]))
                self.assertEqual(int(sequence[-1] != "bare"), skills.get("select", 0))

    def test_discarded_full_copy_cannot_rescue_incomplete_or_foreign_input(self):
        for replaced in ("partial", "elsewhere"):
            with self.subTest(replaced=replaced):
                skills = self.transfer("whole", replaced)
                self.assertFalse(any(skills.values()), skills)
