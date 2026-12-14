"""Check the key action and real editor result through the ordinary Live controller."""

import ast
import json
import re

import test_field_assignments as boards
from test_selection_live import EditorCase


def current_window(state):
    return next(window for window in state["scene"]["windows"] if window["active"])


def current_document(state):
    window = current_window(state)
    return window["tabs"][window["activeTab"]]


class FieldEditorNavigationEvidence(EditorCase):
    gesture = boards.FieldAssignments.gesture
    keys = boards.FieldAssignments.keys

    def begin(self, lesson, desktop="ubuntu", seed=13, *, practice=False):
        return self.engine.call(
            "selection-start",
            id=lesson,
            desktopProfile=desktop,
            seed=seed,
            verifyClock=True,
            recall=practice,
            practiceSeconds=600 if practice else 0,
        )

    def type(self, value):
        for char in value:
            self.engine.call("selection-key", key=char.upper(), character=char, pressed=True, repeat=False)
            self.key(char.upper(), False)

    def pick(self, title):
        self.keys("LCtrl+P")
        self.type(title)
        state = self.keys("Enter")
        self.assertEqual(title, state["heading"])
        return state

    def goto(self, row):
        return self.keys("LCtrl+G", *boards.labels(str(row)), "Enter")

    def skills(self):
        return {row["id"]: row for row in self.advance(600000)["practice"]["skills"]}

    def test_file_result_accepts_alternatives_but_only_named_filter_is_search(self):
        for desktop in ("ubuntu", "windows"):
            for method in ("empty-picker", "extension-only", "explorer", "name"):
                with self.subTest(desktop=desktop, method=method):
                    state = self.begin("field-code-09", desktop, practice=True)
                    source, destination, target = re.search(
                        r"из (\S+) в (\S+) строку «([^»]+)»", state["task"]
                    ).groups()
                    if method == "explorer":
                        window = current_window(state)
                        entry = next(item for item in window["explorerEntries"] if item["title"] == source)
                        opened = self.engine.call(
                            "selection-pointer",
                            source="explorer",
                            action="open",
                            owner=window["id"],
                            session=state["session"],
                            path=entry["path"],
                        )
                    elif method == "name":
                        opened = self.pick(source)
                    else:
                        picker = self.keys("LCtrl+P")
                        if method == "extension-only":
                            self.type(".md")
                            picker = self.engine.call("selection-state")
                        results = current_window(picker)["entries"]
                        index = next(i for i, item in enumerate(results) if item["title"] == source)
                        opened = self.keys(*(["Down"] * index), "Enter")
                    self.assertEqual(source, opened["heading"])
                    row = current_window(opened)["body"].splitlines().index(target)
                    self.keys("LCtrl+Home", *(["Down"] * row), "LCtrl+L", "LCtrl+C")
                    self.pick(destination)
                    done = self.keys("LCtrl+End", "LCtrl+V")
                    self.assertEqual((1, 0), (done["solved"], done["errors"]))
                    self.assertIn(target, current_window(done)["body"].splitlines())
                    skills = self.skills()
                    self.assertEqual(1, skills["transfer"]["solved"])
                    if method == "name":
                        self.assertEqual(1, skills["quick"]["independent"])
                    else:
                        self.assertNotIn("quick", skills)

    def test_only_confirmed_goto_on_the_required_row_earns_navigation(self):
        for desktop in ("ubuntu", "windows"):
            for method in ("goto", "arrows", "wrong-file", "wrong-row", "already-there"):
                with self.subTest(desktop=desktop, method=method):
                    start = self.begin("field-code-10", desktop, practice=True)
                    name, verb, number = re.search(r"В (\S+) (\S+) строку (\d+)", start["task"]).groups()
                    row = int(number)
                    if method == "wrong-file":
                        other = next(
                            tab["title"]
                            for tab in start["tabs"]
                            if tab["title"].endswith(".py") and tab["title"] != name
                        )
                        self.pick(other)
                        self.goto(row)
                    target = self.pick(name)
                    original = current_window(target)["body"].splitlines()
                    if method == "goto":
                        self.goto(row)
                    elif method == "wrong-row":
                        self.goto(row - 1)
                        self.keys("Down")
                    else:
                        self.keys("LCtrl+Home", *(["Down"] * (row - 1)))
                        if method == "already-there":
                            self.goto(row)
                    done = self.keys("LCtrl+/")
                    self.assertEqual((1, 0), (done["solved"], done["errors"]))
                    expected = original.copy()
                    expected[row - 1] = (
                        original[row - 1].removeprefix("# ")
                        if verb == "раскомментируйте"
                        else "# " + original[row - 1]
                    )
                    self.assertEqual(expected, current_window(done)["body"].splitlines())
                    evidence = self.skills()
                    self.assertEqual(1, evidence["comment"]["solved"])
                    if method == "goto":
                        self.assertEqual(1, evidence["goto-line"]["independent"])
                    else:
                        self.assertNotIn("goto-line", evidence)

    def test_issue_marks_follow_live_text_and_all_files_after_undo(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                state = self.begin("field-code-07", desktop)
                self.assertEqual(4, state["scene"]["diagnosticProblemCount"])
                self.assertEqual([], current_window(state)["fieldPage"]["diagnostics"])
                first = self.keys("F8")
                a, b = current_window(first)["fieldPage"]["diagnostics"]
                self.assertEqual(a, current_window(first)["bodyCursor"])
                wrong = self.keys(",")
                self.assertTrue(wrong["failed"])
                self.assertNotEqual(wrong["task"], wrong["feedback"])
                self.assertEqual([a, b], current_window(wrong)["fieldPage"]["diagnostics"])
                fixed = self.keys("LShift+;")
                self.assertEqual(3, fixed["scene"]["diagnosticProblemCount"])
                self.assertEqual([b + 1], current_window(fixed)["fieldPage"]["diagnostics"])
                undone = self.keys("LCtrl+Z")
                self.assertEqual(4, undone["scene"]["diagnosticProblemCount"])
                self.assertEqual([a, b], current_window(undone)["fieldPage"]["diagnostics"])
                self.assertEqual([], current_window(self.begin("field-code-09", desktop))["fieldPage"]["diagnostics"])

    def test_field_variants_have_different_edits_and_replay_working_f7(self):
        for desktop in ("ubuntu", "windows"):
            material_signs = set()
            for seed in (12, 13, 14):
                with self.subTest(desktop=desktop, seed=seed):
                    state = self.begin("field-code-07", desktop, seed)
                    keys_used = set()
                    for _ in range(40):
                        if state["finished"]:
                            break
                        if state["solved"] in (0, 1, 2):
                            before = state
                            preview = self.engine.call("selection-demo", session=state["session"])
                            self.assertTrue(preview["steps"])
                            self.assertNotEqual(state["session"], preview["steps"][0]["state"]["session"])
                            self.assertGreater(preview["steps"][-1]["state"]["solved"], state["solved"])
                            self.assertEqual(
                                before, self.engine.call("selection-demo-end", session=state["session"])
                            )
                        keys = boards.guided(state)
                        self.assertFalse(state["errors"], (state["task"], keys, state["feedback"]))
                        keys_used.update(key for key in keys if key in (",", "LShift+;", "LShift+0"))
                        state = self.keys(*keys)
                    self.assertTrue(state["finished"], state["task"])
                    self.assertEqual((10, 0), (state["solved"], state["errors"]))
                    for tab in current_window(state)["tabs"]:
                        if tab["title"].endswith(".py"):
                            self.assertEqual(tab["body"], tab["savedBody"])
                            ast.parse(tab["savedBody"])
                    material_signs.add(frozenset(keys_used))
            self.assertEqual(
                {frozenset({","}), frozenset({",", "LShift+;", "LShift+0"}), frozenset({",", "LShift+0"})},
                material_signs,
            )

    def test_field_variants_change_file_positions_and_which_lines_need_enabling(self):
        indices = set()
        edits = set()
        for seed in (12, 13, 14):
            start = self.begin("field-code-09", seed=seed)
            target = start["cue"]["focus"]
            picker = self.keys("LCtrl+P")
            entries = current_window(picker)["entries"]
            indices.add(next(i for i, item in enumerate(entries) if item["title"] == target))
            state = self.begin("field-code-10", seed=seed)
            operations = []
            for _ in range(35):
                if state["finished"]:
                    break
                before = state
                state = self.keys(*boards.guided(state))
                if state["solved"] > before["solved"] and "строку" in before["task"]:
                    operations.append("раскомментируйте" in before["task"])
            self.assertTrue(state["saved"], state["task"])
            self.assertEqual(len(operations), 4)
            edits.add(tuple(operations))
        self.assertGreater(len(indices), 1)
        self.assertEqual(len(edits), 3)

    def test_workshop_both_directions_cross_files_and_show_the_current_problem(self):
        initial = self.begin("diagnostics", seed=13)
        backward = self.keys("LShift+F8")
        self.assertNotEqual(backward["active"], initial["active"])
        self.assertEqual(0, backward["solved"])
        returned = self.keys("LShift+F8")
        self.assertEqual((1, initial["active"]), (returned["solved"], returned["active"]))
        self.assertEqual(returned["files"][returned["active"]]["focusEnd"],
                         returned["files"][returned["active"]]["caret"])
        backward_fixed = self.keys("LCtrl+Home", "F8", ",")
        self.assertEqual(2, backward_fixed["solved"])
        preview = self.engine.call("selection-demo", session=backward_fixed["session"])
        self.assertEqual(backward_fixed["files"], preview["steps"][0]["state"]["files"])
        self.assertEqual(backward_fixed["problems"], preview["steps"][0]["state"]["problems"])
        self.assertNotEqual(backward_fixed["session"], preview["steps"][0]["state"]["session"])
        self.engine.call("selection-demo-end", session=backward_fixed["session"])
        backward_receipt = self.keys("F8", "LCtrl+Home", "F8", ",")["completedProject"]
        self.begin("diagnostics", seed=13)
        forward_receipt = self.keys("F8", ",", "F8", "LCtrl+Home", "F8", ",")["completedProject"]
        self.assertEqual(backward_receipt["code"], forward_receipt["code"])
        self.assertEqual(2, len(json.loads(forward_receipt["code"])))
