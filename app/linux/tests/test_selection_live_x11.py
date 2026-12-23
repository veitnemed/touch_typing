"""Use XTest, not a mock view or pre-filled result, to complete the Live editor."""
import subprocess
from catalog_expectations import CODE_CARDS
from types import SimpleNamespace

from test_desktop_289_x11 import DesktopWindow
from test_preview2_native import QA, codes, ptr, x, xt
from test_selection_live import source_gestures
from test_typing_mixed_native import out
from gi.repository import GdkX11, Graphene, Gtk
from selection_live import EditorStatus, SelectionLive


class EditorWindow(DesktopWindow):
    def physical(self, key, down):
        code = codes[key]
        count = self.received.get((code, down), 0)
        xt.XTestFakeKeyEvent(ptr, code, int(down), 0)
        x.XFlush(ptr)
        yield from self.until(lambda: self.received.get((code, down), 0) > count)

    def tab_to_card(self, card):
        for _ in range(36):
            if card.has_focus():
                yield from QA.chord(self, "Enter")
                return
            yield from QA.chord(self, "Tab")
        raise AssertionError("card cannot be reached with Tab")

    def choose_one_assignment(self):
        choice = self.live_duration_controls["one"]
        if not choice.get_active():
            yield from self.tab_to_card(choice)
        assert choice.get_active() and self.live_practice_seconds == 0

    def lose_switcher_focus(self, view, modifier):
        previous = view.state
        popup = Gtk.Window(title="QA focus")
        popup.present()
        try:
            yield from self.until(lambda: popup.get_mapped())
            x.XSetInputFocus(ptr, GdkX11.X11Surface.get_xid(popup.get_surface()), 1, 0)
            x.XFlush(ptr)
            yield from self.until(lambda: view.state["paused"])
            assert not view.state["switcher"]
            for field in ("active", "solved", "files", "task"):
                assert view.state[field] == previous[field]
        finally:
            xt.XTestFakeKeyEvent(ptr, codes[modifier], 0, 0)
            x.XFlush(ptr)
            popup.destroy()
            self.focus_window()
        yield from self.until(self.window.is_active)
        yield from self.chord("Enter")
        yield from self.until(lambda: not view.state["paused"])

    def proof(self, name, scale):
        for _ in range(5):
            yield
        self.capture_widget_png(out / f"{name}-{scale}.png")

    def check_editor_status(self, bar, document, task, pause, scale):
        assert isinstance(bar, EditorStatus) and bar.get_mapped() and bar.get_visible()
        assert pause.is_ancestor(bar) and task.is_ancestor(bar) and bar.position.is_ancestor(bar)
        assert task.get_mapped() and task.get_text() and pause.get_mapped() and bar.position.get_text()
        assert not task.get_layout().is_ellipsized() and task.get_layout().get_pixel_size()[1] <= task.get_height() + 1
        assert bar.get_height() < 82, (task.get_text(), bar.get_height())
        ok, status = bar.compute_bounds(self.window)
        visible, file = document.compute_bounds(self.window)
        assert ok and visible and file.get_y() + file.get_height() <= status.get_y() + 2
        for widget in (bar, task, bar.position, pause):
            ok, bounds = widget.compute_bounds(self.window)
            assert ok and widget.get_mapped()
            assert bounds.get_x() >= -2 and bounds.get_y() >= -2
            assert bounds.get_y() + bounds.get_height() <= self.window.get_height() + 2
            assert bounds.get_x() + bounds.get_width() <= self.window.get_width() + 2
        print("PASS editor status", self.selection.state["lessonId"], scale, "height", bar.get_height(),
              "document", document.get_width(), document.get_height(), flush=True)

    def check_completed_walkthrough(self, view, trigger):
        # The completed mission still owns the keyboard. F7 must have neither
        # a visible/focusable affordance nor any effect on the saved result.
        assert view.state["finished"] and not view.demo_active
        assert not trigger.get_mapped(), (view.state["lessonId"], "replay on result")
        before = (view.state["session"], view.state["solved"], view.state["errors"])
        yield from self.chord("F7")
        assert view.state["finished"] and not view.demo_active
        assert before == (view.state["session"], view.state["solved"], view.state["errors"])

    def keypad_tab(self, view, key, scale):
        keyboard = self.window.get_display().get_default_seat().get_keyboard()
        digit = "NumPad9" if key == "PageUp" else "NumPad3"
        before = view.state
        original_hint = view.hint.get_label()
        if not keyboard.get_num_lock_state():
            yield from self.chord("NumLock")
        yield from self.chord("LCtrl+" + digit)
        assert self.last_event["keysym"] == "KP_" + digit[-1]
        assert view.hint.get_visible() and "Выключите Num Lock" in view.hint.get_label()
        for field in ("solved", "task", "active", "files", "errors", "taskErrors"):
            assert view.state[field] == before[field], field
        yield from self.proof(key + "-numlock", scale)
        yield from self.chord("NumLock")
        assert not keyboard.get_num_lock_state()
        assert view.state["hint"] == before["hint"] and view.hint.get_label() == original_hint
        assert view.hint.get_visible() == bool(original_hint)
        yield from self.physical("LCtrl", True)
        yield from self.physical(digit, True)
        assert self.last_event["keysym"] in (("KP_Prior", "KP_Page_Up") if key == "PageUp"
                                             else ("KP_Next", "KP_Page_Down"))
        assert view.state["active"] == 1 - before["active"]
        # A layout/lock transition before key-up must not leave the old key held.
        yield from self.physical("LCtrl", False)
        yield from self.chord("NumLock")
        yield from self.physical(digit, False)
        assert key not in view.pressed and digit not in view.pressed
        yield from self.chord("NumLock")
        assert view.state["solved"] == before["solved"] and not view.state["hint"]

    @staticmethod
    def check_assembly_buffers(view):
        # The display replaces the engine's textured blanks with a quieter
        # five-character slot without shifting selections or publishing text.
        active = view.state["active"]
        for index, buffer in ((active, view.buffer), (1 - active, view.preview_buffer)):
            file = view.state["files"][index]
            actual = buffer.get_text(*buffer.get_bounds(), True)
            assert actual == file["text"].replace("░░░░░", "[···]")
            assert buffer.get_char_count() == len(file["text"])
            assert not buffer.get_has_selection()
            if index == 1 and not view.state["stageComplete"]:
                left, right = file["focusStart"], file["focusEnd"]
                assert actual[left:right] == "[···]"
                if index == active and (file["anchor"], file["caret"]) == (left, right):
                    assert buffer.get_iter_at_offset(left).has_tag(buffer.get_tag_table().lookup("exercise-selection"))

    def check_compact_editor(self):
        # The outer viewport also contains line numbers. Scrolling only the
        # inner TextView used to hide a target on line 9 in short windows.
        source = "def quiet_sign():\n    text = 'Тихий час'\n    icon = '☾'\nvolume = 4\nquiet = hour >= 20\n" \
                 "hallway = 'восточный'\nprint(f'{icon} {text}')\nmorning = 8\nhour = 21\n"
        source = "".join(f"line_{n} = {n}\n" for n in range(12)) + source
        start = source.index("hour = 21")
        state = dict(active=0, task="Скопируйте строку 21 из source.py в пропуск main.py", files=[
            dict(name="source.py", text=source, anchor=start, caret=start, focusStart=start, focusEnd=len(source)-1),
            dict(name="main.py", text="░░░░░", anchor=0, caret=5, focusStart=0, focusEnd=5)])
        window = Gtk.Window(default_width=1120, default_height=410)
        window.add_css_class("arcade-window")
        requests = []

        def compact_session(operation, **payload):
            requests.append(operation)
            if operation == "selection-demo":
                assert isinstance(payload["windowFallback"], bool)
                return {"steps": []}
            assert operation in ("selection-start", "selection-demo-end")
            return state

        view = SelectionLive(SimpleNamespace(window=window, call=compact_session,
                                            guard_mouse_button=self.guard_mouse_button))
        assert requests == ["selection-start"]
        assert not view.demo_active
        window.set_child(view)

        def visible(editor, offset):
            rect = editor.get_iter_location(editor.get_buffer().get_iter_at_offset(offset))
            x, y = editor.buffer_to_window_coords(Gtk.TextWindowType.WIDGET, rect.x, rect.y)
            ok, point = editor.compute_point(view, Graphene.Point().init(x, y))
            found, bounds = editor.get_ancestor(Gtk.ScrolledWindow).compute_bounds(view)
            return (ok and found and rect.height > 0 and bounds.get_y() <= point.y
                    and point.y + rect.height <= bounds.get_y() + bounds.get_height() + 1)

        try:
            window.present()
            yield from self.until(lambda: visible(view.editor, start))
            assert view.scroller.get_vadjustment().get_value() > 0
            assert not view.preview.get_visible()
            view.render(dict(state, active=1))
            yield from self.until(lambda: visible(view.editor, 0))
            view.render(dict(state, files=[dict(state["files"][0], anchor=0, caret=0), state["files"][1]]))
            yield from self.until(lambda: visible(view.editor, 0))
            # Let the editor scroll settle before destroying its frame clock.
            for _ in range(20):
                yield
            assert visible(view.editor, 0)
        finally:
            window.set_child(None)
            window.destroy()
            self.focus_window()

    def exercise(self):
        self.focus_window()
        for scale, layout in ((100, "EN"), (125, "RU")):
            yield from self.os_layout(layout)
            self.ui_scale.set_percent(scale)
            yield from QA.chord(self, "Alt+2")
            yield from QA.chord(self, "Alt+1")
            assert self.mode == "home"
            yield from self.until(lambda: self.home_cards["code"].get_mapped())
            assert [k for k, card in self.home_cards.items() if card.is_sensitive()] == [
                self.lab_desktop_profile(), "chrome", "code", "terminal", "workday", "circle"]
            assert self.circle_card is self.home_cards["circle"] and self.circle_card.is_sensitive()
            yield from self.proof("live", scale)
            if scale == 100:
                self.engine.process.kill()
                self.engine.process.wait(timeout=5)
            yield from self.tab_to_card(self.home_cards["code"])
            assert self.mode == "selection-catalog"
            yield from self.choose_one_assignment()
            cards = self.selection_training_cards
            assert self.express_card.is_sensitive()
            assert [k for k, card in cards.items() if card.is_sensitive()] == CODE_CARDS
            yield from self.proof("catalog", scale)
            if scale == 125:
                self.engine.process.kill()
                self.engine.process.wait(timeout=5)
            yield from self.tab_to_card(cards["selection-tabs"])
            assert self.mode == "selection-live"
            view = self.selection
            assert view.state["waitingForInput"] and not view.state["hint"] and not view.state["errors"]
            yield from self.proof("editor", scale)
            self.check_assembly_buffers(view)
            tags = view.buffer.get_tag_table()
            target, selection = tags.lookup("exercise-focus"), tags.lookup("exercise-selection")
            assert target.get_property("underline-set") and not selection.get_property("underline-set")
            assert target.get_priority() < selection.get_priority()
            ok, bounds = view.workspace.compute_bounds(self.window)
            assert ok and bounds.get_x() >= 0 and bounds.get_x() + bounds.get_width() <= self.window.get_width() + 1
            assert bounds.get_y() >= 0 and bounds.get_y() + bounds.get_height() <= self.window.get_height() + 1
            # Escape cancels the topmost key switcher. Releasing Ctrl
            # afterwards must neither switch files nor start the timer.
            yield from self.physical("LCtrl", True)
            yield from self.chord("Tab")
            assert view.state["switcher"]
            yield from self.chord("Esc")
            yield from self.physical("LCtrl", False)
            assert not view.state["paused"] and not view.state["switcher"]
            assert view.state["active"] == 0 and view.state["waitingForInput"]
            # A real held Escape must not immediately pop the new pause screen.
            initial = self.received.get((codes["Esc"], True), 0)
            yield from self.physical("Esc", True)
            yield from self.until(lambda: self.received[(codes["Esc"], True)] >= initial + 2)
            yield from self.physical("Esc", False)
            assert view.state["paused"] and self.mode == "selection-live"
            yield from self.chord("Enter")
            assert not view.state["paused"]
            yield from self.chord("W")
            assert not view.state["errors"] and view.state["waitingForInput"]
            yield from self.chord("F1")
            assert view.hint.get_visible() and "Ctrl + L" in view.hint.get_label()
            yield from self.proof("editor-hint", scale)
            assert view.hint.is_ancestor(view.info_overlay) and view.hint.get_mapped()
            self.check_editor_status(view.info_overlay, view.editor_row, view.task, view.pause_button, scale)
            yield from self.chord("F1")
            assert not view.hint.get_visible()
            editor_height = view.editor_row.get_height()
            yield from self.chord("LCtrl+C")
            assert view.state["feedback"] == "Сначала выделите подсвеченный текст"
            assert not view.state["wrong"] and not view.state["errors"] and view.state["waitingForInput"]
            yield from self.proof("copy-notice", scale)
            assert not view.feedback.get_mapped() and view.editor_notice.get_mapped()
            assert view.editor_notice.get_label() == view.state["feedback"] == view.editor_notice.get_tooltip_text()
            assert view.editor_row.get_height() == editor_height and not view.editor_notice.get_layout().is_ellipsized()
            self.inside(view.editor_notice)
            self.check_editor_status(view.info_overlay, view.editor_row, view.task, view.pause_button, scale)
            print("PASS editor notice without a penalty or resizing the document", scale, flush=True)
            for board in (self.window.get_clipboard(), self.window.get_primary_clipboard()):
                board.set("QA clipboard " + layout)
            yield from self.keypad_tab(view, "PageUp", scale)
            yield from self.keypad_tab(view, "PageDown", scale)
            yield from self.chord("LCtrl+Home")
            yield from self.physical("LShift", True)
            initial = self.received.get((codes["Right"], True), 0)
            yield from self.physical("Right", True)
            yield from self.until(lambda: self.received[(codes["Right"], True)] >= initial + 2)
            yield from self.physical("Right", False)
            yield from self.physical("LShift", False)
            assert view.state["files"][0]["caret"] >= 2
            yield from self.chord("LCtrl+Home")
            yield from self.chord("End")
            yield from self.chord("RShift+Right")
            yield from self.chord("LCtrl+C")
            assert view.state["clipboard"] == "\n" and "перенос строки ↵" in view.editor_notice.get_label()
            assert not view.state["wrong"] and not view.state["solved"] and not view.state["errors"]
            yield from self.proof("copy-newline", scale)
            assert view.editor_notice.get_mapped() and not view.editor_notice.get_layout().is_ellipsized()
            self.inside(view.editor_notice)
            self.check_editor_status(view.info_overlay, view.editor_row, view.task, view.pause_button, scale)
            yield from self.chord("LCtrl+Home")
            yield from self.chord("RShift+Right")
            yield from self.chord("LCtrl+C")
            assert not view.state["clipboardReady"]
            assert view.editor_notice.get_label() == view.state["feedback"] and not view.feedback.get_mapped()
            yield from self.physical("RCtrl", True)
            yield from self.physical("Tab", True)
            yield from self.physical("Tab", False)
            assert view.state["switcher"] and view.switcher.get_visible()
            yield from self.proof("switch", scale)
            if scale == 100:
                yield from self.lose_switcher_focus(view, "RCtrl")
                yield from self.chord("RCtrl+Tab")
            else:
                yield from self.physical("RCtrl", False)
            assert view.state["active"] == 1
            assert not view.editor_notice.get_label() and not view.editor_notice.get_tooltip_text()
            original = view.state["files"][1]["text"]
            yield from self.chord("RCtrl+V")
            assert view.state["errors"] == 1 and not view.hint.get_visible()
            yield from self.chord("RCtrl+V")
            assert view.state["errors"] == 2 and view.hint.get_visible()
            assert view.state["files"][1]["text"] == original
            yield from self.proof("hint", scale)
            for solved in range(20):
                if view.state["active"]:
                    yield from self.chord("RCtrl+Tab")
                before = view.state
                card = before["artifact"]
                assert card["step"] == solved % 4 and card["title"] == before["scriptTitle"]
                assert not view.artifact_art.get_mapped() and not view.side_panel.get_visible()
                if card["step"] > 0 and card["detail"]:
                    assert view.terminal.get_visible()
                    assert view.terminal_output.get_label() == card["detail"]
                else:
                    assert not view.terminal.get_visible()
                file = before["files"][0]
                offset = file["focusStart"]
                assert view.buffer.get_iter_at_offset(offset).has_tag(
                    view.buffer.get_tag_table().lookup("exercise-focus"))
                if solved in (4, 9, 13, 17):
                    yield from self.proof("part" + str(solved + 1), scale)
                for gesture in source_gestures(before):
                    yield from self.chord(gesture)
                assert view.state["clipboardReady"], (solved, view.state["clipboard"])
                assert not view.buffer.get_has_selection()
                if solved == 0:
                    yield from self.proof("line", scale)
                yield from self.chord("LCtrl+Tab")
                assert view.state["active"] == 1
                self.check_assembly_buffers(view)
                if solved == 2:
                    yield from self.proof("destination", scale)
                yield from self.chord("RCtrl+V")
                assert view.state["errors"] == 2 and view.state["solved"] == solved + 1
                if (solved + 1) % 4 == 0 and solved < 19:
                    receipt = view.state["completedProject"]
                    assert receipt["title"] == before["scriptTitle"] and receipt["output"]
                    assert receipt["files"][0]["text"] == file["text"]
                    assert receipt["artifact"]["step"] == 4 and view.state["artifact"]["step"] == 0
                    assert view.state["scriptNumber"] == before["scriptNumber"] + 1
                    assert not view.state["stageComplete"] and view.state["waitingForInput"]
                    yield from self.proof("project" + str((solved + 1) // 4), scale)
                else:
                    assert view.state["files"][0]["text"] == file["text"]
                    assert view.state["artifact"]["step"] == solved % 4 + 1
                if solved < 3:
                    yield from self.proof("project1-stage" + str(solved + 1), scale)
            assert view.state["finished"]
            report = view.state["report"]
            assert report["saved"] and report["bestStreak"] == 19
            labels = {row["label"] for row in report["byShortcut"]}
            assert {"Ctrl + C", "Ctrl + V", "Ctrl + L", "Ctrl + Tab", "Ctrl + PageDown", "Ctrl + PageUp"} <= labels
            for board in (self.window.get_clipboard(), self.window.get_primary_clipboard()):
                text = []
                board.read_text_async(None, lambda board, reply: text.append(board.read_text_finish(reply)))
                yield from self.until(lambda: bool(text))
                assert text == ["QA clipboard " + layout], text
            yield from self.proof("result", scale)
            assert view.panel_scroll.get_vadjustment().get_value() == 0
            assert view.state["solved"] == view.state["total"] == 20
            assert not view.info_overlay.get_mapped() and view.report_project_buttons[-1].get_mapped()
            assert len(view.report_project_buttons) == len(report["projects"]) == 5
            assert [p["errors"] for p in report["projects"]] == [2, 0, 0, 0, 0]
            # Enter acts on the focused control, including projects and replay.
            yield from self.activate(view.report_project_buttons[0])
            yield from self.until(lambda: view.report_project_buttons[0].has_css_class("active"))
            assert view.state["session"] == before["session"]
            assert view.report_project_buttons[0].has_css_class("has-errors")
            assert all(not b.has_css_class("has-errors") for b in view.report_project_buttons[1:])
            assert report["projects"][0]["title"] == view.report_preview.get_first_child().get_label()
            project_status = view.report_preview.get_first_child().get_next_sibling().get_label()
            assert "Ошибок 2" in project_status and project_status.endswith(" с")
            def visible_accuracy(widget):
                if not widget.get_mapped():
                    return False
                if isinstance(widget, Gtk.Label):
                    return widget.has_css_class("live-practice-accuracy") and widget.get_label() == "90,9%"
                return any(visible_accuracy(child) for child in widget)
            assert visible_accuracy(view.panel)
            details = view.report_preview.get_last_child()
            assert isinstance(details, Gtk.Expander) and not details.get_expanded()
            yield from self.activate(details)
            yield from self.until(lambda: details.get_expanded() and details.get_child().get_mapped())
            assert details.get_child().get_last_child().get_label() == report["projects"][0]["code"]
            yield from self.proof("result-code", scale)
            yield from self.activate(details)
            yield from self.until(lambda: not details.get_expanded())
            replay = next(b for group in view.panel if isinstance(group, Gtk.Box) for b in group
                          if isinstance(b, Gtk.Button) and b.get_label() == "Повторить")
            yield from self.activate(replay)
            yield from self.until(lambda: view.state["session"] != before["session"])
            assert view.state["solved"] == 0
            yield from self.chord("Esc")
            yield from QA.chord(self, "Esc")
            assert self.mode == "selection-catalog"
            assert self.call("lab-catalog")["selection"]["best"]
            yield from QA.chord(self, "Esc")
            assert self.mode == "home"
        self.ui_scale.set_percent(100)
        yield from self.check_compact_editor()
        print("PASS GTK: all 20 insertions at 100% and 125%, RU and EN, results, locks, hints and restart.", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = EditorWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
