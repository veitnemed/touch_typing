"""Exercise the actual run-cells route via the same key and pointer protocols as both windows."""
import ast
import unittest

from test_editor_workshop import gestures
from test_selection_live import EditorCase


class NotebookWorkflow(EditorCase):
    def begin(self, profile="ubuntu", seed=13, timed=False):
        self.profile = profile
        return self.engine.call("selection-start", id="run-cells", verifyClock=True,
                                desktopProfile=profile, seed=seed,
                                **({"practiceSeconds": 600, "recall": True} if timed else {}))

    def open_target(self, state):
        return self.tap(*next(gestures(state, self.profile)).split("+"))

    def click(self, state, action, index, item, **fields):
        return self.engine.call("selection-pointer", source="notebook", action=action,
                                cell=index, cellId=item, session=state["session"], **fields)

    def demo_end(self, state):
        frames = self.engine.call("selection-demo")["steps"]
        self.assertEqual(state["notebook"], frames[0]["state"]["notebook"])
        self.assertTrue(any(f["keys"] for f in frames))
        self.assertEqual(state, self.advance(19000))
        self.assertEqual(state, self.engine.call("selection-demo-end", session=state["session"]))
        return frames[-1]["state"]

    def test_edit_selection_cross_tab_clipboard_indentation_and_undo(self):
        for profile in ("ubuntu", "windows"):
            with self.subTest(profile=profile):
                first = self.open_target(self.begin(profile))
                cell = first["notebook"]["cells"][0]
                self.tap("Enter")
                self.tap("LCtrl", "End")
                self.tap("Enter")
                self.tap("Tab")
                typed = self.tap("A")["notebook"]["cells"][0]["source"]
                self.assertEqual(cell["source"] + "\n    a", typed)
                self.tap("LCtrl", "A")
                self.tap("LCtrl", "C")
                second = self.tap("LCtrl", "PageDown")
                self.assertNotEqual(first["active"], second["active"])
                self.assertFalse(second["notebook"]["editing"])
                self.tap("Enter")
                self.tap("LCtrl", "A")
                pasted = self.tap("LCtrl", "V")
                doc = pasted["notebook"]
                self.assertEqual((typed, len(typed), len(typed), 1),
                                 (doc["cells"][0]["source"], doc["caret"], doc["anchor"], pasted["solved"]))
                restored = self.tap("LCtrl", "Z")
                self.assertEqual(second["notebook"]["cells"][0]["source"],
                                 restored["notebook"]["cells"][0]["source"])
                returned = self.tap("LCtrl", "PageUp")
                self.assertEqual(first["active"], returned["active"])
                self.assertTrue(returned["notebook"]["editing"])
                self.assertEqual(typed, returned["notebook"]["cells"][0]["source"])
                self.assertEqual((0, len(typed)), (returned["notebook"]["anchor"], returned["notebook"]["caret"]))
                self.assertTrue(self.tap("Esc")["notebook"]["editing"])
                self.assertFalse(self.tap("Esc")["notebook"]["editing"])
                self.assertEqual(1, self.tap("LCtrl", "Enter")["solved"])

    def test_clipboard_cells_are_distinct_and_duplicate_cannot_score(self):
        state = self.open_target(self.begin())
        original = state["notebook"]["cells"][0]
        self.tap("LCtrl", "C")
        other = self.tap("LCtrl", "PageDown")
        pasted = self.tap("LCtrl", "V")
        self.assertEqual(3, pasted["notebook"]["count"])
        self.assertEqual(original["source"], pasted["notebook"]["cells"][1]["source"])
        self.assertNotEqual(original["id"], pasted["notebook"]["cells"][1]["id"])
        self.assertEqual(other["notebook"]["cells"], self.tap("LCtrl", "Z")["notebook"]["cells"])
        self.tap("LCtrl", "PageUp")
        self.tap("LCtrl", "V")
        duplicate = self.tap("LCtrl", "Enter")
        self.assertEqual((1, 1, []), (duplicate["solved"], duplicate["errors"], duplicate["chart"]))
        self.assertTrue(duplicate["notebook"]["cells"][1]["output"])
        self.tap("LCtrl", "Z")
        self.assertEqual(2, self.tap("LCtrl", "Enter")["solved"])

    def test_missing_source_and_wrong_kind_are_recoverable_in_preview_and_real_run(self):
        for route in (("D", "D"), ("M",), ("Down",), ("LCtrl+A",), ("Enter", "X"), ("Down", "Enter", "LCtrl+A")):
            with self.subTest(route=route):
                self.open_target(self.begin())
                for key in route:
                    state = self.tap(*key.split("+"))
                self.assertEqual((1, 0), (state["solved"], state["errors"]))
                shadow = self.demo_end(state)
                self.assertEqual(5, len(shadow["chart"]))
                self.assertEqual(1, self.tap("LCtrl", "Enter")["solved"])
                self.assertFalse(self.advance(0)["chart"])

    def test_separate_kernels_and_reexecuting_same_series_do_not_increment_progress(self):
        first = self.open_target(self.begin())
        self.tap("Down")
        premature = self.tap("LCtrl", "Enter")
        self.assertTrue(premature["notebook"]["cells"][1]["failed"])
        self.assertFalse(premature["chart"])
        self.tap("Up")
        one = self.tap("LShift", "Enter")
        self.assertEqual((2, 1), (one["solved"], one["notebook"]["selected"]))
        values = ast.literal_eval(one["notebook"]["cells"][0]["output"])
        self.assertEqual(one["chart"], values)
        peak = self.tap("LCtrl", "Enter")
        self.assertEqual(str(max(values)), peak["notebook"]["cells"][1]["output"].strip())
        self.assertEqual((2, values), (peak["solved"], peak["chart"]))
        self.tap("Up")
        self.assertEqual(2, self.tap("LCtrl", "Enter")["solved"])
        two = self.open_target(peak)
        self.assertNotEqual(first["active"], two["active"])
        self.assertEqual(0, two["notebook"]["kernel"]["counter"])
        previous = self.tap("LAlt", str(first["active"] + 1))
        self.assertEqual(4, previous["notebook"]["kernel"]["counter"])
        self.assertEqual(values, ast.literal_eval(previous["notebook"]["cells"][0]["output"]))
        self.open_target(previous)
        self.assertEqual(10, len(self.tap("LCtrl", "Enter")["completedProject"]["chart"]))

    def test_pointer_requires_active_file_and_cannot_pass_as_independent_keys(self):
        start = self.begin(timed=True)
        index = int(next(gestures(start, self.profile))[-1]) - 1
        name = start["files"][index]["name"]
        for where, which in ((index, ""), (index, "old.ipynb"), (4, name), (-1, name)):
            self.assertEqual(start, self.click(start, "tab", where, which))
        target = self.click(start, "tab", index, name)
        self.assertEqual((1, index), (target["solved"], target["active"]))
        self.assertEqual(target, self.click(target, "run", 0, start["notebook"]["cells"][0]["id"]))
        current = target["notebook"]["cells"][0]["id"]
        self.assertEqual(target, self.click(target, "run", 0, ""))
        paused = self.engine.call("selection-pause")
        self.assertEqual(paused, self.click(paused, "run", 0, current))
        self.engine.call("selection-resume")
        self.assertEqual(2, self.click(target, "run", 0, current)["solved"])
        report = self.engine.call("selection-finish")["practice"]
        self.assertEqual(0, report["independent"])
        self.assertEqual({"switch": (0, 1), "run": (0, 1)},
                         {s["id"]: (s["independent"], s["assisted"]) for s in report["skills"]})

    def test_real_navigation_twenty_actions_in_two_sessions_and_no_held_run_leak(self):
        for profile in ("ubuntu", "windows"):
            sessions = []
            for seed in (13, 1176):
                state = self.begin(profile, seed)
                visits = []
                for i in range(10):
                    wanted = next(f["name"] for f in state["files"] if f["name"] in state["task"])
                    for _ in range(3):
                        state = self.tap("LCtrl", "PageDown")
                        if state["files"][state["active"]]["name"] == wanted:
                            break
                    self.assertEqual(2*i+1, state["solved"])
                    visits.append((wanted, state["active"]))
                    self.advance(1000)
                    self.key("RCtrl")
                    run = self.key("Enter")
                    self.assertEqual(run, self.key("Enter", repeat=True))
                    self.key("Enter", False)
                    state = self.key("RCtrl", False)
                    self.assertEqual((2*i+2, 0), (state["solved"], state["errors"]))
                self.assertTrue(state["finished"] and state["report"]["saved"])
                self.assertEqual(5, len(state["report"]["projects"]))
                sessions.append(visits)
            self.assertNotEqual(*sessions)


if __name__ == "__main__":
    unittest.main()
