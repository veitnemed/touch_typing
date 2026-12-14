"""Portable PSReadLine gestures measured in the Windows edit mode."""
import test_field_terminal as terminals
from test_selection_live import EditorCase


class PowerShellInput(EditorCase):
    begin = terminals.FieldTerminalTests.begin
    command = terminals.FieldTerminalTests.command
    press = terminals.FieldTerminalTests.press
    quote = terminals.FieldTerminalTests.quote
    type_line = terminals.FieldTerminalTests.type_line
    write = terminals.FieldTerminalTests.write

    def start_history(self):
        self.begin(2, True)
        self.write("alpha one", "notes-alpha.txt")
        self.write("beta one", "notes-beta.txt")
        self.command("Add-Content notes-beta.txt 'beta two'")
        self.command("Get-Content notes-alpha.txt -Tail 2")
        self.command("Get-Content notes-beta.txt -Tail 4")
        self.command("Get-Location")
        return self.current["history"]

    def test_undo_redo_restore_only_the_unsubmitted_line(self):
        self.begin(2, True)
        initial = "Get-Content dispatch.log -Tail 4"
        expected = self.command("Get-Content dispatch.log -Tail 2")
        before_history = self.current["history"]
        self.press("LCtrl", "Z")
        self.assertEqual("", self.current["input"])

        self.type_line(initial)
        self.press("LCtrl", "LShift", "Left")
        self.assertEqual((len(initial) - 1, len(initial)),
                         (self.current["caret"], self.current["inputAnchor"]))
        self.type_line("2")
        undone = self.press("LCtrl", "Z")
        self.assertEqual((initial, len(initial), len(initial)),
                         (undone["input"], undone["caret"], undone["inputAnchor"]))
        self.assertEqual(initial[:-1] + "2", self.press("LCtrl", "Y")["input"])
        self.press("LCtrl", "Z")
        self.type_line("3")
        self.assertEqual(initial + "3", self.press("LCtrl", "Y")["input"])
        self.press("Backspace")
        self.press("LCtrl", "Left")
        self.press("LShift", "End")
        self.type_line("2")
        self.assertEqual(before_history, self.current["history"])
        self.assertEqual((0, 0), (self.current["solved"], self.current["errors"]))

        accepted = self.press("Enter")
        self.assertEqual(expected, accepted["history"][-len(expected):])
        self.assertEqual(0, accepted["errors"])
        self.assertEqual("", self.press("LCtrl", "Z")["input"])

    def test_prefix_history_keeps_position_and_returns_the_draft(self):
        history = self.start_history()
        self.type_line("get-content unfinished")
        self.press("Home")
        for _ in range(11):
            self.press("Right")
        self.assertEqual("Get-Content notes-beta.txt -Tail 4", self.press("F8")["input"])
        self.assertEqual(11, self.current["caret"])
        self.assertEqual("Get-Content notes-alpha.txt -Tail 2", self.press("F8")["input"])
        self.assertEqual("Get-Content notes-beta.txt -Tail 4", self.press("LShift", "F8")["input"])
        draft = self.press("LShift", "F8")
        self.assertEqual(("get-content unfinished", 11), (draft["input"], draft["caret"]))
        self.assertEqual(history, draft["history"])

        self.press("LCtrl", "A")
        self.type_line("Get-Content absent")
        self.assertEqual("Get-Content absent", self.press("F8")["input"])
        self.assertEqual(history, self.current["history"])

    def test_substring_search_preserves_a_hit_for_editing_and_guards_no_match(self):
        history = self.start_history()
        self.type_line("previous draft")
        self.press("LCtrl", "R")
        self.type_line("BETA")
        hit = self.press("Esc")
        self.assertEqual(("Get-Content notes-beta.txt -Tail 4", 18), (hit["input"], hit["caret"]))
        self.assertEqual(history, hit["history"])
        self.assertEqual(hit["input"], self.press("LCtrl", "Z")["input"])

        self.press("Esc")
        self.type_line("saved draft")
        self.press("Home")
        self.press("Right")
        self.press("LCtrl", "R")
        self.type_line("found nowhere")
        waiting = self.press("Enter")
        self.assertEqual(history, waiting["history"])
        self.assertEqual(0, waiting["errors"])
        original = self.press("Esc")
        self.assertEqual(("saved draft", 1), (original["input"], original["caret"]))

    def test_word_selection_keeps_underscored_filename_as_one_word(self):
        self.begin(2, True)
        self.type_line("Get-Content release_notes.txt")
        self.press("Home")
        self.press("LCtrl", "Right")
        self.press("LCtrl", "Right")
        selection = self.press("LCtrl", "LShift", "Right")
        self.assertEqual((12, 26), (selection["inputAnchor"], selection["caret"]))
        self.press("LShift", "Left")
        self.type_line("x")
        self.assertEqual("Get-Content x.txt", self.current["input"])
        self.press("LCtrl", "Z")
        self.assertEqual("Get-Content release_notes.txt", self.current["input"])

    def test_tab_matches_the_whole_token_and_undo_keeps_the_argument(self):
        self.begin(2, True)
        self.type_line("Get-Conbroken")
        self.press("Home")
        for _ in range(7):
            self.press("Right")
        complete = self.press("Tab")
        self.assertEqual(("Get-Conbroken", 7), (complete["input"], complete["caret"]))

        self.press("Esc")
        self.type_line("Get-Con dispatch.log")
        self.press("Home")
        for _ in range(7):
            self.press("Right")
        self.assertEqual("Get-Content dispatch.log", self.press("Tab")["input"])
        restored = self.press("LCtrl", "Z")
        self.assertEqual(("Get-Con dispatch.log", 7), (restored["input"], restored["caret"]))
        self.assertEqual("Get-Content dispatch.log", self.press("LCtrl", "Y")["input"])

    def test_tab_cycles_commands_and_the_local_command_list_is_honest(self):
        self.begin(2, True)
        self.type_line('Get-Co')
        self.assertEqual('Get-Command', self.press('Tab')['input'])
        self.assertEqual('Get-Content', self.press('Tab')['input'])
        self.assertEqual('Get-Command', self.press('LCtrl', 'Z')['input'])
        self.assertEqual('Get-Content', self.press('LCtrl', 'Y')['input'])
        self.press('Esc')
        self.type_line('Get-Co')
        self.assertEqual('Get-Content', self.press('LShift', 'Tab')['input'])
        self.press('Esc')
        self.assertEqual(['Get-Command', 'Get-Content'], self.command('Get-Command Get-Co*'))
        self.assertEqual(['Get-Content'], self.command('gcm -Name get-content'))
        self.command('gcm Foo-NoCmdlet', succeeds=False)
        self.type_line('gcm Get-Con')
        self.assertEqual("gcm Get-Content", self.press("Tab")["input"])
        self.assertEqual(0, self.current["solved"])

    def test_windows_completion_uses_relative_path_and_preserves_a_double_quote(self):
        self.begin(2, True)
        self.write("notes", "notes with space.txt")
        self.type_line('Get-Content "notes w')
        completed = self.press("Tab")
        self.assertEqual(r'Get-Content ".\notes with space.txt"', completed['input'])
        self.assertEqual(len(completed['input']), completed['caret'])
        self.assertEqual('notes', self.press("Enter")['history'][-1])

    def test_history_draft_undo_prefix_and_interrupt_leave_no_phantom_edit(self):
        self.start_history()
        self.type_line("hello")
        self.press("Up")
        self.press("Down")
        self.assertEqual("hell", self.press("LCtrl", "Z")["input"])
        self.press("LCtrl", "R")
        self.type_line("Get-")
        self.assertEqual("", self.press("LCtrl", "C")["input"])
        self.assertEqual("", self.press("LCtrl", "Z")["input"])

    terminal_window = terminals.FieldTerminalTests.terminal_window

    def test_ctrl_space_previews_are_reversible_and_never_execute(self):
        before = self.begin(9, True)
        self.type_line("Get-Co dispatch.log")
        self.press("Home")
        for _ in range(6):
            self.press("Right")
        self.press("LCtrl", "Space")
        for keys, expected in ((("Right",), "Get-Content"), (("Up",), "Get-Command"),
                               (("LShift", "Tab"), "Get-Content"), (("Tab",), "Get-Command"),
                               (("N",), "Get-Content"), (("Backspace",), "Get-Command")):
            state = self.press(*keys)
            self.assertEqual(expected + " dispatch.log", state["input"])
            self.assertEqual((7 if keys == ("N",) else 6, len(expected)),
                             (state["caret"], state["inputAnchor"]))
            self.assertIsNotNone(self.terminal_window()["terminalCompletion"])
        restored = self.press("Esc")
        self.assertEqual(("Get-Co dispatch.log", 6), (restored["input"], restored["caret"]))
        self.press("LCtrl", "Space")
        self.press("Right")
        committed = self.press("Enter")
        self.assertIsNone(self.terminal_window()["terminalCompletion"])
        self.assertEqual(("Get-Content dispatch.log", 11), (committed["input"], committed["caret"]))
        for key in ("errors", "solved", "history"):
            self.assertEqual(before[key], committed[key])
        self.assertEqual(restored["input"], self.press("LCtrl", "Z")["input"])
        self.assertEqual(committed["input"], self.press("LCtrl", "Y")["input"])

    def test_menu_selection_handles_copy_remove_filter_and_cancel(self):
        for keys, text, caret in (
                (("LCtrl", "C"), "Get-Content", 6),
                (("Delete",), "Get-Co", 6),
                (("LCtrl", "G"), "Get-Co", 6),
                (("LCtrl", "Space"), "Get-Content", 11),
                (("Space",), "Get-Content ", 12),
                (("X",), "Get-Cox", 7)):
            with self.subTest(keys=keys):
                self.begin(2, True)
                self.type_line("Get-Co")
                self.press("LCtrl", "Space")
                self.press("Left")
                state = self.press(*keys)
                self.assertEqual((text, caret), (state["input"], state["caret"]))
                self.assertIsNone(self.terminal_window()["terminalCompletion"])
                if keys == ("LCtrl", "C"):
                    self.assertEqual("ntent", state["clipboard"])
                self.assertEqual(0, state["errors"])

    def test_menu_paths_do_not_lose_quotes_relative_prefix_or_the_caret(self):
        self.begin(2, True)
        for filename in ("notes with space.txt", "notes-alpha.txt", "notes-beta.txt"):
            self.write("data", filename)
        for quote in ("", '"'):
            draft = 'Get-Content ' + quote + 'notes'
            self.type_line(draft)
            first = self.press("LCtrl", "Space")
            self.assertEqual(len(draft) + (2 if quote else 3), first["caret"])
            self.assertIn("notes with space.txt", first["input"])
            self.type_line("-b")
            self.assertEqual([r".\notes-beta.txt"], self.terminal_window()["terminalCompletion"]["options"])
            self.assertEqual(draft, self.press("Esc")["input"])
            self.press("LCtrl", "Space")
            self.type_line("-b")
            selected = self.press("Enter")
            self.assertEqual("Get-Content " + quote + r".\notes-beta.txt" + quote, selected["input"])
            self.assertEqual(len(selected["input"]), selected["caret"])
            self.assertEqual("data", self.press("Enter")["history"][-1])

    def test_unmatched_and_oversized_suggestions_leave_the_original_line_intact(self):
        self.begin(2, True)
        for draft in ("Get-Unknown", "Get-Co " + "x" * 1017):
            self.type_line(draft)
            self.press("Home")
            for _ in range(6):
                self.press("Right")
            for keys in (("LCtrl", "Space"), ("Tab",)):
                state = self.press(*keys)
                self.assertEqual((draft, 6), (state["input"], state["caret"]))
                self.assertIsNone(self.terminal_window()["terminalCompletion"])
            self.press("Esc")
        self.type_line("Get-Con")
        self.assertEqual("Get-Content", self.press("LCtrl", "Space")["input"])
        self.assertIsNone(self.terminal_window()["terminalCompletion"])
        self.assertEqual("Get-Con", self.press("LCtrl", "Z")["input"])
