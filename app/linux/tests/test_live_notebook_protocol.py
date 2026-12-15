"""Verify Live Notebook focus, text operations, cell operations and the teaching kernel through the public protocol."""

import test_field_assignments as assignments
from test_field_assignments import guided
from test_selection_live import EditorCase


class LiveNotebookProtocol(EditorCase):
    def start(self, lesson="night-express", seed=417):
        return self.engine.call("selection-start", id=lesson, seed=seed, verifyClock=True)

    def state(self):
        return self.engine.call("selection-state")

    def command(self, action, cell=-1, offset=-1, anchor=-1, **fields):
        state = self.state()
        return self.engine.call("selection-pointer", session=state["session"], source="notebook",
                                action=action, cell=cell, offset=offset, anchor=anchor, **fields)

    gesture = assignments.FieldAssignments.gesture
    keys = assignments.FieldAssignments.keys

    def type(self, value):
        for char in value:
            key = char.upper()
            self.engine.call("selection-key", key=key, pressed=True, repeat=False, character=char)
            self.key(key, False)
        return self.state()

    def input_fragment(self, value):
        self.engine.call("selection-key", key="A", pressed=True, repeat=False, character=value)
        return self.key("A", False)

    def set_text_range(self, start, end):
        book = self.state()["notebook"]
        return self.command("edit", book["selected"], end, start, cellId=book["cells"][book["selected"]]["id"])

    def test_file_text_paste_respects_actual_focus_and_selection(self):
        self.start()
        self.keys("LCtrl+Enter", "LAlt+2", "LCtrl+F")
        self.type("417")
        copied = self.keys("Esc", "LCtrl+L", "LCtrl+C", "LAlt+1")
        clipboard = copied["clipboard"]
        self.assertEqual("417,Чикаго,12,B-14\n", clipboard)
        self.assertEqual(0, copied["notebook"]["selected"])
        rejected_as_cell = self.tap("LCtrl", "V")
        self.assertEqual(copied["notebook"], rejected_as_cell["notebook"])
        entered = self.keys("Down", "Enter", "Down")
        book = entered["notebook"]
        self.assertEqual("editor", book["focus"])
        initial = book["cells"][1]["source"]
        offset = book["caret"]
        pasted = self.tap("LCtrl", "V")["notebook"]
        self.assertEqual(initial[:offset] + clipboard + initial[offset:], pasted["cells"][1]["source"])
        self.assertEqual((offset + len(clipboard),) * 2, (pasted["anchor"], pasted["caret"]))
        undo = self.tap("LCtrl", "Z")["notebook"]
        self.assertEqual(initial, undo["cells"][1]["source"])
        self.assertEqual((offset, offset), (undo["anchor"], undo["caret"]))
        self.assertEqual(pasted["cells"][1]["source"], self.tap("LCtrl", "LShift", "Z")["notebook"]["cells"][1]["source"])
        finished = self.tap("LCtrl", "Enter")
        self.assertEqual((2, 1, False), (finished["solved"], finished["notebook"]["selected"], finished["notebook"]["editing"]))
        self.assertEqual(2, finished["notebook"]["kernel"]["counter"])

    def test_text_selection_replacement_grouped_undo_and_two_stage_escape(self):
        initial = self.start()["notebook"]
        source = initial["cells"][0]["source"]
        start = source.index("railway")
        self.set_text_range(start, start + len("railway"))
        typed = self.type("engine")["notebook"]
        self.assertEqual(source.replace("railway", "engine"), typed["cells"][0]["source"])
        self.assertEqual(start + len("engine"), typed["caret"])
        undone = self.tap("LCtrl", "Z")["notebook"]
        self.assertEqual(source, undone["cells"][0]["source"])
        self.assertEqual((start, start + len("railway")), (undone["anchor"], undone["caret"]))
        self.assertTrue(undone["editing"])
        state = self.tap("Esc")
        self.assertTrue(state["consumesEscape"] and state["notebook"]["editing"])
        self.assertEqual(state["notebook"]["anchor"], state["notebook"]["caret"])
        state = self.tap("Esc")
        self.assertFalse(state["consumesEscape"] or state["notebook"]["editing"])
        self.tap("Down")
        restored = self.keys("Up", "Enter")["notebook"]
        self.assertEqual((start + len("railway"),) * 2, (restored["anchor"], restored["caret"]))

    def test_copy_with_empty_selection_pastes_a_line_before_the_current_line(self):
        start = self.start()["notebook"]
        source = start["cells"][0]["source"]
        first_end = source.index("\n")
        self.set_text_range(3, 3)
        state = self.tap("LCtrl", "C")
        self.assertEqual(source[:first_end + 1], state["clipboard"])
        self.assertEqual((3, 3), (state["notebook"]["anchor"], state["notebook"]["caret"]))
        caret = first_end + 4
        self.set_text_range(caret, caret)
        pasted = self.tap("LCtrl", "V")["notebook"]
        self.assertEqual(source[:first_end + 1] * 2 + source[first_end + 1:], pasted["cells"][0]["source"])
        self.assertEqual(caret + first_end + 1, pasted["caret"])
        undone = self.tap("LCtrl", "Z")["notebook"]
        self.assertEqual((source, caret), (undone["cells"][0]["source"], undone["caret"]))

    def test_tab_with_partial_line_selection_replaces_only_the_selection(self):
        source = self.start()["notebook"]["cells"][0]["source"]
        start = source.index("railway")
        self.set_text_range(start, start + len("railway"))
        state = self.tap("Tab")["notebook"]
        self.assertEqual(source.replace("railway", "   "), state["cells"][0]["source"])
        self.assertEqual((start + 3,) * 2, (state["anchor"], state["caret"]))

    def test_tab_switch_restores_control_and_find_copy_stays_in_find(self):
        source = self.start()["notebook"]["cells"][0]["source"]
        start = source.index("railway")
        selected = self.set_text_range(start, start + len("railway"))
        self.tap("LCtrl", "C")
        searching = self.keys("LAlt+2", "LCtrl+F")
        self.assertEqual("find", searching["editorFocus"])
        self.type("417")
        self.assertEqual("railway", self.tap("LCtrl", "C")["clipboard"])
        self.assertEqual("417", self.keys("LCtrl+A", "LCtrl+C")["clipboard"])
        restored = self.keys("LCtrl+Tab")
        self.assertEqual((0, "notebook-editor"), (restored["active"], restored["editorFocus"]))
        self.assertEqual(selected["notebook"], restored["notebook"])
        back = self.keys("LCtrl+Tab")
        self.assertEqual((1, "editor", "417"), (back["active"], back["editorFocus"], back["find"]["query"]))
        self.assertFalse(back["find"]["focused"])
        self.assertEqual((0, 3), (back["find"]["anchor"], back["find"]["caret"]))

    def test_copy_and_paste_whole_cells_keep_output_but_do_not_execute(self):
        self.start()
        executed = self.tap("LCtrl", "Enter")["notebook"]
        original = executed["cells"][0]
        copied = self.keys("LCtrl+C")
        self.assertEqual(original["source"], copied["clipboard"])
        self.assertTrue(copied["notebook"]["canPasteCell"])
        pasted = self.tap("LCtrl", "V")["notebook"]
        new = pasted["cells"][1]
        self.assertEqual(executed["count"] + 1, pasted["count"])
        self.assertEqual((1, "container"), (pasted["selected"], pasted["focus"]))
        self.assertNotEqual(original["id"], new["id"])
        self.assertEqual(original["source"], new["source"])
        self.assertEqual(original["output"], new["output"])
        self.assertEqual("Вывод", original["outputLabel"])
        self.assertEqual("Скопированный вывод", new["outputLabel"])
        self.assertEqual(0, new["runs"])
        self.assertEqual(1, pasted["kernel"]["counter"])
        undone = self.tap("Z")["notebook"]
        self.assertEqual(executed["cells"], undone["cells"])
        self.assertEqual(pasted, self.tap("LCtrl", "Y")["notebook"])
        cut = self.tap("X")["notebook"]
        self.assertEqual(executed["cells"], cut["cells"])
        self.assertEqual(1, cut["kernel"]["counter"])

    def test_extend_cell_selection_and_insert_text_from_cell_clip(self):
        started = self.start()["notebook"]
        copied = self.keys("LShift+Down", "C")
        combined = '\n'.join(cell["source"] for cell in started["cells"][:2])
        self.assertEqual(combined, copied["clipboard"])
        self.assertEqual((0, 1), (copied["notebook"]["selectionStart"], copied["notebook"]["selectionEnd"]))
        text = self.keys("Enter", "LCtrl+A", "LCtrl+V")["notebook"]
        self.assertEqual(started["count"], text["count"])
        self.assertEqual(combined, text["cells"][1]["source"])
        cells = self.keys("Esc", "LCtrl+LShift+V")["notebook"]
        self.assertEqual(started["count"] + 2, cells["count"])
        self.assertEqual([cell["source"] for cell in started["cells"][:2]],
                         [cell["source"] for cell in cells["cells"][1:3]])

    def test_run_next_uses_existing_container_and_creates_editor_only_at_end(self):
        started = self.start()["notebook"]
        moved = self.keys("Enter", "LShift+Enter")["notebook"]
        self.assertEqual((started["count"], 1, "container"), (moved["count"], moved["selected"], moved["focus"]))
        self.assertEqual(1, moved["cells"][0]["runs"])
        for _ in range(moved["count"] - 2):
            self.tap("Down")
        appended = self.tap("LShift", "Enter")["notebook"]
        self.assertEqual((started["count"] + 1, started["count"], "editor"),
                         (appended["count"], appended["selected"], appended["focus"]))
        self.assertEqual("", appended["cells"][-1]["source"])
        self.assertEqual(0, appended["cells"][-1]["runs"])
        self.assertTrue(appended["cells"][-2]["failed"])

    def test_restart_explicitly_invalidates_previous_kernel_without_undoing_progress(self):
        self.start()
        finished = self.tap("LCtrl", "Enter")
        restarted = self.command("restart")
        old, fresh = finished["notebook"], restarted["notebook"]
        self.assertEqual(old["kernel"]["generation"] + 1, fresh["kernel"]["generation"])
        self.assertEqual(0, fresh["kernel"]["counter"])
        self.assertEqual(old["cells"][0]["output"], fresh["cells"][0]["output"])
        self.assertTrue(fresh["cells"][0]["stale"])
        self.assertEqual("Предыдущий вывод", fresh["cells"][0]["outputLabel"])
        self.assertEqual(finished["solved"], restarted["solved"])
        next_run = self.keys("Down", "LCtrl+Enter")
        self.assertEqual("Сначала запустите предыдущую ячейку", next_run["notebook"]["cells"][1]["output"].removeprefix("✕ "))
        self.assertEqual((0, 1), (next_run["errors"], next_run["solved"]))
        ready = self.keys("Up", "LCtrl+Enter")
        self.assertFalse(ready["notebook"]["cells"][0]["stale"])
        self.assertEqual("Вывод", ready["notebook"]["cells"][0]["outputLabel"])
        self.assertEqual(1, ready["solved"])

    def test_scratch_cells_share_bounded_kernel_until_restart_without_scoring(self):
        self.start()
        self.keys("B", "Enter")
        self.type("value = 7")
        defined = self.tap("LCtrl", "Enter")
        self.assertEqual((0, 0), (defined["solved"], defined["errors"]))
        self.assertEqual(1, defined["notebook"]["kernel"]["counter"])
        self.keys("B", "Enter")
        self.type("value + 1")
        execution = self.tap("LCtrl", "Enter")["notebook"]
        self.assertEqual("8", execution["cells"][2]["output"])
        self.assertEqual(2, execution["cells"][2]["runs"])
        self.command("restart")
        lost = self.tap("LCtrl", "Enter")
        self.assertIn("NameError", lost["notebook"]["cells"][2]["output"])
        self.assertEqual((0, 0), (lost["solved"], lost["errors"]))

    def test_python_indentation_is_an_edit_and_field_scene_shares_notebook_state(self):
        state = self.start("field-code-04", seed=13)
        for _ in range(35):
            if state.get("notebook") and state["clipboard"].startswith("    minutes") and state["notebook"]["editing"]:
                break
            shortcuts = guided(state)
            state = self.keys(*shortcuts)
        else:
            self.fail(state["task"])
        before = state["notebook"]
        pasted = self.tap("LCtrl", "V")
        self.assertEqual(pasted["clipboard"], pasted["notebook"]["cells"][0]["source"])
        self.assertTrue(pasted["notebook"]["cells"][0]["source"].startswith("    minutes"))
        self.assertEqual(before["kernel"], pasted["notebook"]["kernel"])
        undone = self.tap("LCtrl", "Z")
        self.assertEqual("", undone["notebook"]["cells"][0]["source"])
        self.keys("LCtrl+Y", "LCtrl+Home")
        unindented = self.tap("LShift", "Tab")
        self.assertEqual(pasted["clipboard"].lstrip(), unindented["notebook"]["cells"][0]["source"])
        scene = next(window for window in unindented["scene"]["windows"] if window["active"])
        self.assertEqual(scene["notebook"], unindented["notebook"])
        after = self.tap("LCtrl", "Enter")
        self.assertEqual(2, after["solved"])
        self.assertEqual((0, "container"), (after["notebook"]["selected"], after["notebook"]["focus"]))

    def test_newline_and_outdent_follow_the_cell_text_and_are_undoable(self):
        self.start()
        self.tap("B")
        self.keys("Enter")
        self.type("if x:")
        entered = self.tap("Enter")["notebook"]
        self.assertEqual("if x:\n    ", entered["cells"][1]["source"])
        self.assertEqual(10, entered["caret"])
        self.type("pass")
        unindented = self.tap("LShift", "Tab")["notebook"]
        self.assertEqual("if x:\npass", unindented["cells"][1]["source"])
        self.assertEqual("if x:\n    pass", self.tap("LCtrl", "Z")["notebook"]["cells"][1]["source"])
        self.assertEqual("if x:\n    ", self.tap("LCtrl", "Z")["notebook"]["cells"][1]["source"])

    def test_kernel_reports_large_numbers_and_strings_and_restores_after_failure(self):
        self.start()
        self.keys("B", "Enter")
        self.input_fragment("9" * 400)
        huge_literal = self.tap("LCtrl", "Enter")["notebook"]["cells"][1]
        self.assertIn("SyntaxError", huge_literal["output"])
        self.keys("Enter", "LCtrl+A")
        self.input_fragment("10 ** 400")
        overflow = self.tap("LCtrl", "Enter")["notebook"]["cells"][1]
        self.assertIn("OverflowError", overflow["output"])
        self.keys("Enter", "LCtrl+A")
        assignment = "value = '" + "Ж" * 3900 + "'"
        self.input_fragment(assignment)
        oversized = self.tap("LCtrl", "Enter")["notebook"]["cells"][1]
        self.assertIn("2048", oversized["output"])
        self.keys("Enter", "LCtrl+A")
        self.input_fragment("value = '" + "Ж" * 1900 + "'")
        self.tap("Enter")
        self.input_fragment("value = value + value")
        defined = self.tap("LCtrl", "Enter")["notebook"]["cells"][1]
        self.assertFalse(defined["failed"])
        self.keys("B", "Enter")
        self.input_fragment("value + value")
        failure = self.tap("LCtrl", "Enter")["notebook"]["cells"][2]
        self.assertTrue(failure["failed"])
        self.assertIn("Слишком длинная строка", failure["output"])
        self.keys("Enter", "LCtrl+A")
        self.input_fragment("len(value)")
        self.assertEqual("3800", self.tap("LCtrl", "Enter")["notebook"]["cells"][2]["output"])
        before = self.keys("Enter", "LCtrl+A")["notebook"]
        rejected = self.input_fragment("Д" * 4097)["notebook"]
        self.assertEqual(before["cells"], rejected["cells"])
        self.assertEqual((before["anchor"], before["caret"]), (rejected["anchor"], rejected["caret"]))
        self.assertIn("4096", rejected["problem"])
        undo = self.tap("LCtrl", "Z")["notebook"]
        self.assertEqual("value + value", undo["cells"][2]["source"])

    def test_multi_cell_paste_capacity_is_atomic_and_key_repeat_does_not_duplicate_content(self):
        self.start()
        clips = ("Ж" * 3900, "Д" * 3900)
        for value in clips:
            self.keys("B", "M", "Enter")
            self.input_fragment(value)
            self.tap("Esc")
        baseline = self.keys("LShift+Up", "LCtrl+C")["notebook"]
        self.key("LCtrl")
        first = self.key("V")["notebook"]
        self.assertEqual(baseline["count"] + 2, first["count"])
        for _ in range(24):
            self.assertEqual(first, self.key("V", repeat=True)["notebook"])
        self.key("V", False)
        self.key("LCtrl", False)
        self.assertEqual(list(clips), [cell["source"] for cell in first["cells"][2:4]])
        last = first
        for _ in range(20):
            state = self.tap("LCtrl", "V")["notebook"]
            if state["count"] == last["count"]:
                self.assertEqual(last["cells"], state["cells"])
                self.assertIn("предела размера", state["problem"])
                break
            self.assertEqual(last["count"] + 2, state["count"])
            last = state
        else:
            self.fail("The packed document limit was never reached")
        self.assertGreater(last["count"], 20)
        self.assertEqual(len({cell["id"] for cell in last["cells"]}), last["count"])
        undo = self.tap("Z")["notebook"]
        self.assertEqual(last["count"] - 2, undo["count"])
        redo = self.tap("LCtrl", "Y")["notebook"]
        self.assertEqual(last, redo)

    def test_dozen_consecutive_undo_redo_and_repeated_physical_keys(self):
        self.start()
        self.keys("B", "Enter")
        for index in range(52):
            self.tap("LCtrl", "A")
            self.input_fragment(str(index))
        self.key("LCtrl")
        undone = self.key("Z")["notebook"]
        self.assertEqual("50", undone["cells"][1]["source"])
        for _ in range(20):
            self.assertEqual(undone, self.key("Z", repeat=True)["notebook"])
        self.key("Z", False)
        self.key("LCtrl", False)
        for index in range(49, 4, -1):
            self.assertEqual(str(index), self.tap("LCtrl", "Z")["notebook"]["cells"][1]["source"])
        for index in range(6, 52):
            self.assertEqual(str(index), self.tap("LCtrl", "Y")["notebook"]["cells"][1]["source"])
        self.key("LCtrl")
        ran = self.key("Enter")["notebook"]
        self.assertEqual(1, ran["kernel"]["counter"])
        for _ in range(20):
            self.assertEqual(ran, self.key("Enter", repeat=True)["notebook"])
        self.key("Enter", False)
        self.key("LCtrl", False)

    def test_field_hint_follows_overwritten_clipboard_and_does_not_submit_scratch_text(self):
        state = self.start("field-code-02", seed=13)
        for _ in range(30):
            if state.get("notebook") and state["notebook"]["editing"]:
                break
            state = self.keys(*guided(state))
        else:
            self.fail(state["task"])
        self.assertIn("Ctrl+V", state["hint"])
        self.input_fragment("another_source")
        emptied = self.keys("LCtrl+A", "LCtrl+C", "Backspace")
        self.assertEqual("another_source", emptied["clipboard"])
        self.assertIn("panels.py", emptied["hint"])
        self.keys("LCtrl+V")
        rejected = self.tap("LCtrl", "Enter")
        self.assertEqual((0, 1), (rejected["solved"], rejected["errors"]))

    def test_foreign_or_cloned_source_never_scores_a_field_slot(self):
        state = self.start("field-code-02", seed=13)
        for _ in range(30):
            if state.get("notebook") and state["notebook"]["editing"]:
                break
            state = self.keys(*guided(state))
        else:
            self.fail(state["task"])
        source = state["clipboard"]
        self.assertTrue(source.startswith("panel_"))
        self.tap("LCtrl", "V")
        self.keys("LCtrl+End")
        state = self.input_fragment("print('extra')")
        self.assertEqual(source + "print('extra')", state["notebook"]["cells"][0]["source"])
        rejected = self.tap("LCtrl", "Enter")
        self.assertEqual((0, 1), (rejected["solved"], rejected["errors"]))
        self.assertTrue(rejected["notebook"]["cells"][0]["failed"])
        self.keys("Z", "C", "V")
        cloned = self.tap("LCtrl", "Enter")
        self.assertEqual((0, 1), (cloned["solved"], cloned["errors"]))
        self.assertFalse(cloned["notebook"]["cells"][1]["failed"])
        self.assertEqual(source, cloned["notebook"]["cells"][1]["source"])
        self.assertNotEqual(cloned["notebook"]["cells"][0]["id"], cloned["notebook"]["cells"][1]["id"])
        real = self.keys("Up", "LCtrl+Enter")
        self.assertEqual((1, 1), (real["solved"], real["errors"]))

    def test_output_rejected_at_packed_limit_leaves_kernel_and_source_consistent(self):
        self.start()
        self.keys("B", "Enter")
        self.input_fragment("wide = '" + "Ж" * 2000 + "'")
        self.tap("LCtrl", "Enter")
        self.keys("B", "M", "Enter")
        self.input_fragment("Д" * 4000)
        self.keys("Esc", "B")
        target = self.state()["notebook"]["cells"][3]["id"]
        after = self.keys("Up", "C")["notebook"]
        for _ in range(25):
            previous_count = after["count"]
            after = self.tap("V")["notebook"]
            if after["count"] == previous_count:
                self.assertIn("предела размера", after["problem"])
                break
        else:
            self.fail("The packed document limit was never reached")
        index = [cell["id"] for cell in after["cells"]].index(target)
        self.command("edit", index, 0, cellId=target)
        lines = ["candidate = 42"] + ["print(wide)"] * 4
        for number, line in enumerate(lines):
            if number:
                self.tap("Enter")
            self.input_fragment(line)
        before = self.state()["notebook"]
        self.assertEqual("\n".join(lines), before["cells"][index]["source"])
        rejected = self.tap("LCtrl", "Enter")["notebook"]
        self.assertIn("предела размера", rejected["problem"])
        self.assertEqual(before["cells"], rejected["cells"])
        self.assertEqual(before["kernel"], rejected["kernel"])
        self.keys("Enter", "LCtrl+A")
        self.input_fragment("candidate")
        proof = self.tap("LCtrl", "Enter")["notebook"]
        self.assertIn("NameError", proof["cells"][index]["output"])
        self.assertEqual(before["kernel"]["counter"] + 1, proof["kernel"]["counter"])

    def test_group_execution_preserves_order_then_collapses_focus_like_vscode(self):
        started = self.start()["notebook"]
        self.keys("B", "Enter")
        self.input_fragment("value = 7")
        self.keys("Esc", "B", "Enter")
        self.input_fragment("value + 1")
        for keys, expected_index, run in ((("Esc", "LShift+Up", "LCtrl+Enter"), 1, 2),
                                           (("LShift+Down", "LShift+Enter"), 3, 4)):
            with self.subTest(keys=keys):
                book = self.keys(*keys)["notebook"]
                self.assertEqual((expected_index,) * 3, tuple(book[k] for k in ("selectionStart", "selectionEnd", "selected")))
                self.assertEqual((run - 1, run, "8"), (book["cells"][1]["runs"], book["cells"][2]["runs"], book["cells"][2]["output"]))
                self.assertFalse(book["editing"])
        self.assertEqual(0, self.state()["solved"])
        self.assertEqual(started["count"] + 2, self.state()["notebook"]["count"])
        # Shift+Enter advances relative to the focused cell, including upward selections.
        up = self.keys("Up", "LShift+Up", "LShift+Enter")["notebook"]
        self.assertEqual((2, 6), (up["selected"], up["kernel"]["counter"]))
        inserted = self.keys("Up", "LShift+Down", "LAlt+Enter")["notebook"]
        self.assertEqual((3, "", 8), (inserted["selected"], inserted["cells"][3]["source"],
                                      inserted["kernel"]["counter"]))

    def test_container_edges_and_select_all_keep_insert_relative_to_focused_cell(self):
        book = self.start()["notebook"]
        self.assertEqual(book["count"] - 1, self.tap("End")["notebook"]["selected"])
        self.assertEqual(0, self.tap("LCtrl", "Home")["notebook"]["selected"])
        group = self.keys("Down", "LCtrl+A")["notebook"]
        self.assertEqual((0, book["count"] - 1, 1),
                         tuple(group[k] for k in ("selectionStart", "selectionEnd", "selected")))
        copied = self.keys("LCtrl+C", "LCtrl+V")["notebook"]
        self.assertEqual(2 * book["count"], copied["count"])
        self.assertEqual((2, 1 + book["count"]), (copied["selectionStart"], copied["selectionEnd"]))
        self.assertEqual([x["source"] for x in book["cells"]],
                         [x["source"] for x in copied["cells"][2:2 + book["count"]]])
        restored = self.tap("LCtrl", "Z")["notebook"]
        self.assertEqual(group | {"canPasteCell": True, "canRedo": True}, restored)
        self.assertEqual(1, self.tap("Enter")["notebook"]["selected"])

    def test_cut_on_final_empty_line_joins_it_to_previous_and_is_undoable(self):
        self.start()
        self.keys("B", "Enter")
        self.input_fragment("number = 18")
        original = self.tap("Enter")["notebook"]
        self.assertEqual("number = 18\n", original["cells"][1]["source"])
        cut = self.tap("LCtrl", "X")
        self.assertEqual("\n", cut["clipboard"])
        self.assertEqual(("number = 18", 11), (cut["notebook"]["cells"][1]["source"], cut["notebook"]["caret"]))
        restored = self.tap("LCtrl", "Z")["notebook"]
        self.assertEqual(original["cells"], restored["cells"])
        self.assertEqual(original["caret"], restored["caret"])

    def test_replacing_by_an_unrelated_paste_and_undo_restores_the_original_transfer(self):
        for lesson in ("field-code-02", "field-code-04"):
            with self.subTest(lesson=lesson):
                state = self.start(lesson, seed=13)
                for _ in range(32):
                    if state.get("notebook") and state["notebook"]["editing"]:
                        break
                    state = self.keys(*guided(state))
                else:
                    self.fail(state["task"])
                pasted = self.tap("LCtrl", "V")
                original = pasted["notebook"]["cells"][0]["source"]
                self.assertIn("=", original)
                changed = self.keys("LCtrl+Home", "LShift+Right", "LCtrl+C", "LCtrl+A", "LCtrl+V")
                self.assertEqual(original[:1], changed["notebook"]["cells"][0]["source"])
                restored = self.keys("LCtrl+Z", "LCtrl+Y", "LCtrl+Z")
                self.assertEqual(original, restored["notebook"]["cells"][0]["source"])
                if original.startswith("    "):
                    self.keys("LCtrl+A", "LShift+Tab")
                result = self.tap("LCtrl", "Enter")
                self.assertEqual((state["solved"] + 1, 0), (result["solved"], result["errors"]))

    def test_express_retyping_the_answer_is_not_a_file_transfer(self):
        self.start()
        self.keys("LCtrl+Enter", "Down", "Enter", "Down")
        self.input_fragment("417,Чикаго,12,B-14")
        forged = self.tap("LCtrl", "Enter")
        self.assertEqual((1, 1), (forged["solved"], forged["errors"]))
        self.assertIn("Скопируйте", forged["notebook"]["cells"][1]["output"])
        self.keys("LAlt+2", "LCtrl+F")
        self.type("417")
        self.keys("Esc", "LCtrl+L", "LCtrl+C", "LAlt+1", "Enter", "Home", "LShift+End", "LCtrl+V")
        verified = self.tap("LCtrl", "Enter")
        self.assertEqual((2, 1), (verified["solved"], verified["errors"]))

    def test_real_kernel_value_blocks_precomputed_answer_and_can_be_repaired(self):
        state = self.start("field-code-02", seed=13)
        for _ in range(50):
            if state["solved"] == 2:
                break
            state = self.keys(*guided(state))
        else:
            self.fail(state["task"])
        book = state["notebook"]
        self.assertEqual("boxes = 9", book["cells"][1]["source"].strip())
        self.assertEqual("", book["cells"][1]["output"])
        self.assertEqual("step-2", self.keys("Down")["notebook"]["cells"][2]["id"])
        self.keys("B", "Enter")
        self.input_fragment("boxes = 0")
        replaced = self.tap("LCtrl", "Enter")["notebook"]
        self.assertTrue(replaced["cells"][1]["stale"])
        bad = self.keys("Up", "LCtrl+Enter")
        self.assertEqual((2, 1, "0"), (bad["solved"], bad["errors"], bad["notebook"]["cells"][2]["output"]))
        self.assertIn("2", bad["feedback"])
        self.assertIn("↑", bad["hint"])
        self.keys("Down", "B", "Enter")
        self.input_fragment("total")
        self.assertEqual("0", self.tap("LCtrl", "Enter")["notebook"]["cells"][4]["output"])
        restored = self.keys("Home", "Down", "LCtrl+Enter")
        self.assertEqual(2, restored["solved"])
        self.assertTrue(restored["notebook"]["cells"][2]["stale"])
        accepted = self.keys("Down", "LCtrl+Enter")
        self.assertEqual((3, 1, "207"),
                         (accepted["solved"], accepted["errors"], accepted["notebook"]["cells"][2]["output"]))

    def test_missing_quotes_offer_recovery_and_both_selection_and_transfer_survive(self):
        self.start()
        self.keys("LCtrl+Enter", "LAlt+2", "LCtrl+F")
        self.type("417")
        selected = self.keys("Esc", "LCtrl+L", "LCtrl+C", "LAlt+1", "Down", "Enter", "LCtrl+A")
        failed = self.keys("LCtrl+V", "LCtrl+Enter", "F1")
        self.assertEqual((1, 1), (failed["solved"], failed["errors"]))
        self.assertIn("Ctrl+Z", failed["hint"])
        undone = self.keys("Enter", "LCtrl+Z")
        for key in ("caret", "anchor", "editing"):
            self.assertEqual(selected["notebook"][key], undone["notebook"][key])
        accepted = self.keys("LCtrl+Home", "Down", "LCtrl+V", "LCtrl+Enter")
        self.assertEqual((2, 1), (accepted["solved"], accepted["errors"]))

    def test_markdown_recovery_respects_text_focus_and_retains_csv_proof(self):
        self.start()
        self.keys("LCtrl+Enter", "LAlt+2", "LCtrl+F")
        self.type("417")
        self.keys("Esc", "LCtrl+L", "LCtrl+C", "LAlt+1", "Down", "M", "Enter", "Down", "LCtrl+V")
        editing = self.keys("F1")
        self.assertIn("Esc", editing["hint"])
        closed = self.keys("LCtrl+Enter")
        self.assertEqual(1, closed["solved"])
        self.assertTrue(closed["hint"].startswith("Y"), closed["hint"])
        code = self.keys("Y")
        self.assertIn("Ctrl+Enter", code["hint"])
        self.assertEqual(2, self.keys("LCtrl+Enter")["solved"])

    def test_markdown_recovery_keeps_python_clipboard_and_target(self):
        state = self.start("field-code-02", seed=13)
        for _ in range(30):
            if state.get("notebook") and state["notebook"]["editing"]:
                break
            state = self.keys(*guided(state))
        else:
            self.fail(state["task"])
        markdown = self.keys("Esc", "M", "F1")
        self.assertTrue(markdown["hint"].startswith("Y"), markdown["hint"])
        self.assertEqual(0, self.keys("LCtrl+Enter")["solved"])
        self.assertIn("Enter", self.keys("Y", "F1")["hint"])
        self.assertIn("Ctrl+V", self.keys("Enter", "F1")["hint"])
        self.assertEqual(1, self.keys("LCtrl+V", "LCtrl+Enter")["solved"])

    def test_stale_notebook_pointer_never_marks_a_real_keyboard_attempt_as_assisted(self):
        self.engine.call("selection-start", id="night-express", seed=417, practiceSeconds=600, verifyClock=True)
        self.command("run", 0, cellId="some-expired-id")
        self.tap("LCtrl", "Enter")
        skill = self.engine.call("selection-finish")["practice"]["skills"][0]
        self.assertEqual(("run", 1, 0), (skill["id"], skill["independent"], skill["assisted"]))
