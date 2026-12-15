"""Successful terminal work, with and without reusing parts of a command."""
import unittest
from test_field_assignments import labels
from test_selection_live import EditorCase


class ShellReuse(EditorCase):
    def begin(self, desktop, *, seed=13):
        self.desktop = desktop
        self.win = desktop == "windows"
        self.strokes = 0
        self.completed_path = False
        self.state = self.engine.call("selection-start", id="field-basics-09", desktopProfile=desktop,
                                      seed=seed, verifyClock=True, practiceSeconds=600, recall=True)
        return self.state

    def send(self, *keys):
        for chord in keys:
            self.strokes += 1
            self.state = self.tap(*chord.split("+"))
        return self.state

    def line(self, n):
        path = r".\counter.log" if self.completed_path else "counter.log"
        return f"Get-Content {path} -Tail {n}" if self.win else f"tail -n {n} counter.log"

    def first(self, use_tab=False):
        self.completed_path = self.win and use_tab
        if use_tab:
            if self.win:
                self.send(*labels("Get-Content cou"), "Tab", *labels(" -Tail 3"))
            else:
                self.send(*labels("tail -n 3 cou"), "Tab")
        else:
            self.send(*labels(self.line(3)))
        self.assertEqual(self.line(3), self.state["input"].rstrip())
        self.assertEqual(self.send("Enter")["solved"], 1)

    def revise(self, end=True):
        if self.win:
            self.send("Backspace", "5")
        else:
            if not end:
                self.send("End")
            self.send("LAlt+B", "LAlt+B", "LAlt+B", "Delete", "5")
        self.assertEqual(self.line(5), self.state["input"].rstrip())
        self.assertEqual(self.send("Enter")["solved"], 2)

    def skills(self):
        report = self.engine.call("selection-finish")["practice"]
        return {row["id"]: row for row in report["skills"]}

    def test_same_result_with_fewer_chords_and_no_spurious_history_credit(self):
        for d in ("ubuntu", "windows"):
            with self.subTest(d=d):
                self.begin(d)
                self.first()
                full = self.send(*labels(self.line(5)), "Enter")
                self.assertEqual(2, full["solved"])
                strokes = self.strokes
                regular = self.skills()
                self.assertNotIn("shell-history", regular)
                self.assertNotIn("shell-complete", regular)
                self.begin(d)
                self.first(use_tab=True)
                self.send("Up")
                self.revise()
                self.assertEqual(full["history"][-5:], self.state["history"][-5:])
                self.assertLess(self.strokes, strokes)
                used = self.skills()
                for skill in ("shell-history", "shell-complete"):
                    self.assertEqual((1, 1), (used[skill]["solved"], used[skill]["independent"]))

    def test_failed_or_replaced_completion_and_empty_tab_are_not_credit(self):
        for d in ("ubuntu", "windows"):
            with self.subTest(d=d):
                self.begin(d)
                prefix = "Get-Content cou" if self.win else "tail -n 3 cou"
                self.send(*labels(prefix), "Tab")
                self.assertIn("counter.log", self.state["input"])
                self.send("LCtrl+C")
                self.assertEqual("", self.state["input"])
                self.send(*labels("nomatch"), "Tab", "Enter")
                self.assertEqual(1, self.state["errors"])
                self.first()
                self.send("Up")
                if self.win:
                    self.send("LCtrl+A", "Backspace")
                else:
                    self.send("LCtrl+U")
                self.assertEqual("", self.state["input"])
                self.send(*labels(self.line(5)), "Enter")
                self.assertEqual(2, self.state["solved"])
                credit = self.skills()
                self.assertNotIn("shell-history", credit)
                self.assertNotIn("shell-complete", credit)

    def test_return_to_draft_preserves_only_the_accepted_edit(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop)
                self.first()
                self.send(*labels("Get-Content cou" if self.win else "tail -n 5 cou"), "Tab")
                draft = self.state["input"]
                self.send("Up", "Down")
                self.assertEqual(draft, self.state["input"])
                self.send("LCtrl+R", *labels("missing" if self.win else "counter"), "Esc")
                self.assertEqual(draft, self.state["input"])
                if self.win:
                    self.send(*labels(" -Tail 5"))
                self.assertEqual(self.send("Enter")["solved"], 2)
                credit = self.skills()
                self.assertNotIn("shell-history", credit)
                self.assertEqual(1, credit["shell-complete"]["solved"])

    def test_reverse_search_must_supply_a_useful_fragment(self):
        for d in ("ubuntu", "windows"):
            with self.subTest(d=d):
                self.begin(d)
                self.first()
                self.send("LCtrl+R", *labels("zzz"), "Enter")
                self.assertEqual(1, self.state["solved"])
                self.send("Esc", "LCtrl+R", *labels("cou"), "Right")
                self.assertEqual(self.line(3), self.state["input"])
                if self.win:
                    self.assertEqual(self.line(3).index("cou") + 1, self.state["caret"])
                    self.send("End")
                self.revise()
                credit = self.skills()
                self.assertEqual(1, credit["shell-history"]["solved"])
                self.assertNotIn("shell-complete", credit)

    def test_hints_show_tab_and_recall_only_when_the_actual_history_supports_them(self):
        for d in ("ubuntu", "windows"):
            for number in (3, 9):
                with self.subTest(d=d, number=number):
                    self.state = self.engine.call("selection-start", id=f"field-basics-{number:02}",
                                                  desktopProfile=d, seed=14 if number == 3 else 13,
                                                  verifyClock=True)
                    self.strokes = 0
                    line = self.state["coach"]["command"]
                    self.send(*labels(line), "Enter")
                    saved = self.send("D", "C", "Left")
                    demo = self.engine.call("selection-demo")["steps"]
                    self.assertIn("↑" if number == 9 else "Tab", [f["keys"] for f in demo])
                    self.assertEqual(saved["history"], demo[0]["state"]["history"])
                    self.assertEqual(2, demo[-1]["state"]["solved"])
                    self.assertFalse(demo[-1]["state"]["failed"])
                    after = self.engine.call("selection-demo-end", session=saved["session"])
                    for name in ("input", "caret", "history", "solved", "errors"):
                        self.assertEqual(saved[name], after[name])
                    if number == 9:
                        self.send("LCtrl+C", *labels("history"), "Enter")
                        self.assertEqual(1, self.state["solved"])
                        demo = self.engine.call("selection-demo")["steps"]
                        self.assertNotIn("↑", [f["keys"] for f in demo])
                        self.assertEqual(2, demo[-1]["state"]["solved"])
                        self.engine.call("selection-demo-end", session=saved["session"])

    def test_only_spaces_completed_dont_show_a_skill(self):
        self.begin("ubuntu")
        self.send(*labels(self.line(3)), "Tab")
        self.assertEqual(self.line(3) + " ", self.state["input"])
        self.assertEqual(1, self.send("Enter")["solved"])
        self.assertNotIn("shell-complete", self.skills())

    def test_bash_readline_edges_and_inserted_suffix(self):
        self.begin("ubuntu")
        self.first()
        self.assertEqual(self.line(3), self.send("LCtrl+P")["input"])
        self.assertEqual("", self.send("LCtrl+N")["input"])
        self.send("Up", "Home")
        for caret in [4, 7, 9, 17]:
            self.assertEqual(caret, self.send("LAlt+F")["caret"])
        self.send("Home")
        self.assertEqual(4, self.send("LCtrl+Right")["caret"])
        self.send("End", "LCtrl+U", *labels("cat couXX"), "Left", "Left", "Tab")
        self.assertEqual(("cat counter.logXX", 15), (self.state["input"], self.state["caret"]))
        self.send("End", "LCtrl+U", *labels("cat cou"), "Tab")
        self.assertEqual(("cat counter.log ", 16), (self.state["input"], self.state["caret"]))
        self.send("LCtrl+U", *labels("cat 'cou"), "Tab")
        self.assertEqual(("cat 'counter.log' ", 18), (self.state["input"], self.state["caret"]))

    def test_powershell_credit_survives_accepted_prefix_undo_and_search_escape(self):
        for route in ("prefix", "search", "undo"):
            with self.subTest(route=route):
                self.begin("windows")
                self.first()
                if route == "search":
                    self.send("LCtrl+R", *labels("COU"), "Esc")
                    self.assertEqual(self.line(3).index("cou"), self.state["caret"])
                else:
                    self.send(*labels("Get-Con"), "F8")
                    self.assertEqual(7, self.state["caret"])
                if route == "undo":
                    self.send("LCtrl+A", "X", "LCtrl+Z")
                self.send("End")
                self.revise()
                credit = self.skills()
                self.assertEqual(1, credit["shell-history"]["independent"])
                self.assertNotIn("shell-complete", credit)

    def test_powershell_undo_and_redo_preserve_only_useful_completion(self):
        for redo in (False, True):
            with self.subTest(redo=redo):
                self.begin("windows")
                self.send(*labels("Get-Content cou"), "Tab", "LCtrl+Z")
                self.assertEqual("Get-Content cou", self.state["input"])
                if redo:
                    self.send("LCtrl+Y")
                else:
                    self.send(*labels("nter.log"))
                self.assertEqual(1, self.send(*labels(" -Tail 3"), "Enter")["solved"])
                self.assertEqual(redo, "shell-complete" in self.skills())

    def test_prefix_roundtrip_restores_the_original_draft_credit(self):
        self.begin("windows")
        self.first()
        self.send(*labels("Get-Con"), "Tab", "F8", "LShift+F8")
        self.assertEqual("Get-Content", self.state["input"])
        self.assertEqual(2, self.send(*labels(" counter.log -Tail 5"), "Enter")["solved"])
        use = self.skills()
        self.assertIn("shell-complete", use)
        self.assertNotIn("shell-history", use)

    def test_powershell_menu_needs_an_accepted_command_for_skill_credit(self):
        for action in ("cancel", "undo", "keep", "remove"):
            with self.subTest(action=action):
                self.begin("windows")
                self.send(*labels("Get-Co"), "LCtrl+Space", "Right")
                self.assertEqual("Get-Content", self.state["input"])
                history = self.state["history"]
                if action == "cancel":
                    self.send("Esc")
                elif action == "remove":
                    self.send("Delete")
                else:
                    self.send("Enter")
                    if action == "undo":
                        self.send("LCtrl+Z")
                self.assertEqual(history, self.state["history"])
                self.assertEqual(0, self.state["solved"])
                target = self.line(3)
                current = self.state["input"]
                self.assertEqual("Get-Content" if action == "keep" else "Get-Co", current)
                self.send(*labels(target[len(current):]), "Enter")
                self.assertEqual(1, self.state["solved"])
                self.assertEqual(action == "keep", "shell-complete" in self.skills())

    def test_show_choosing_the_second_path_on_current_files_without_running_the_live_draft(self):
        routes = set()
        for seed in (14, 1):
            self.strokes = 0
            self.state = self.engine.call("selection-start", id="field-basics-03", seed=seed,
                                          desktopProfile="windows", verifyClock=True, practiceSeconds=600)
            for _ in range(2):
                self.send(*labels(self.state["coach"]["command"]), "Enter")
            self.assertIn("Ctrl+Пробел", self.send("F1")["hint"])
            saved = self.send("F1", *labels("type Documents\\"), "LCtrl+Space", "Right")
            frames = self.engine.call("selection-demo")["steps"]
            preview = next(f["state"] for f in frames if f["keys"] == "Ctrl + Space")
            self.assertEqual(2, preview["solved"])
            self.assertEqual(2, len([f for f in frames if f["keys"] == "Enter"]))
            accepted = next(f["state"] for f in frames if f["keys"] == "Enter")
            self.assertIn("check time.txt", accepted["input"])
            self.assertEqual(2, accepted["solved"])
            self.assertEqual(3, frames[-1]["state"]["solved"])
            routes.add(any(f["keys"] == "→" for f in frames))
            restored = self.engine.call("selection-demo-end", session=saved["session"])
            for name in ("input", "inputAnchor", "caret", "history", "solved", "errors"):
                self.assertEqual(saved[name], restored[name])
            self.assertEqual("type Documents\\", self.send("Esc")["input"])
        self.assertEqual({False, True}, routes)

if __name__ == "__main__":
    unittest.main()
