"""GTK presentation for the selection and editor-tab lesson."""

import io
import keyword
import re
import tokenize

from gi.repository import Gdk, GLib, Gtk, Pango

from studio_widgets import add, box, button, clear, expand, row, text


def display_shortcut(value):
    arrows = {"Left": "←", "Right": "→", "Up": "↑", "Down": "↓"}
    return re.sub(r"\b(?:Left|Right|Up|Down)\b", lambda match: arrows[match.group()], value or "")


class SelectionLive(Gtk.Box):
    def __init__(self, host):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=8)
        self.host = host
        self.state = None
        self.pressed = set()
        self.leave_on_release = False
        self.editor_signature = None
        self.tab_signature = None
        self.switcher_signature = None
        self.panel_signature = None
        self.add_css_class("selection-live")
        self.header = add(row(12), expand(text("VS CODE  /  ПРАКТИКА", "selection-eyebrow")),
                          button("Пауза  Esc", self.pause, "reference-quiet"))
        self.append(self.header)
        self.task = text("", "selection-task", wrap=True)
        self.append(self.task)
        self.progress = text("", "selection-progress")
        self.append(self.progress)
        self.hint = text("", "selection-hint", wrap=True)
        self.workspace = box(Gtk.Orientation.VERTICAL, 0, "selection-workspace")
        self.tabs = row(0, "selection-tabs")
        self.workspace.append(self.tabs)
        self.path = text("  PYTHON PROJECT  ›  main.py", "selection-path")
        self.workspace.append(self.path)
        self.editor = Gtk.TextView()
        self.editor.set_editable(False)
        self.editor.set_can_target(False)
        self.editor.set_cursor_visible(True)
        self.editor.set_monospace(True)
        self.editor.set_wrap_mode(Gtk.WrapMode.NONE)
        self.editor.set_left_margin(12)
        self.editor.set_right_margin(24)
        self.editor.set_top_margin(8)
        self.editor.set_bottom_margin(12)
        self.editor.add_css_class("selection-code")
        self.buffer = self.editor.get_buffer()
        for name, color in (("keyword", "#c586c0"), ("string", "#ce9178"),
                            ("comment", "#6a9955"), ("number", "#b5cea8")):
            self.buffer.create_tag(name, foreground=color)
        self.buffer.create_tag("exercise-selection", background="#264f78", foreground="#ffffff")
        self.lines = text("", "selection-lines")
        self.lines.set_xalign(1)
        self.lines.set_valign(Gtk.Align.START)
        code_row = add(row(0), self.lines, expand(self.editor))
        self.scroller = Gtk.ScrolledWindow()
        self.scroller.set_policy(Gtk.PolicyType.AUTOMATIC, Gtk.PolicyType.AUTOMATIC)
        self.scroller.set_child(code_row)
        self.scroller.set_vexpand(True)
        editor_overlay = Gtk.Overlay(child=self.scroller)
        editor_overlay.set_vexpand(True)
        self.switcher = box(Gtk.Orientation.VERTICAL, 0, "selection-switcher")
        self.switcher.set_halign(Gtk.Align.CENTER)
        self.switcher.set_valign(Gtk.Align.CENTER)
        self.switcher.set_can_target(False)
        editor_overlay.add_overlay(self.switcher)
        self.hint.set_halign(Gtk.Align.CENTER)
        self.hint.set_valign(Gtk.Align.END)
        self.hint.set_margin_start(16)
        self.hint.set_margin_end(16)
        self.hint.set_margin_bottom(14)
        self.hint.set_can_target(False)
        editor_overlay.add_overlay(self.hint)
        self.workspace.append(editor_overlay)
        self.status = text("Python    UTF-8", "selection-status")
        self.workspace.append(self.status)
        self.append(expand(self.workspace, True))
        self.panel = box(Gtk.Orientation.VERTICAL, 10, "selection-panel")
        self.panel.set_valign(Gtk.Align.START)
        self.panel_scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER)
        self.panel_scroll.set_child(self.panel)
        self.panel_scroll.set_vexpand(True)
        self.append(self.panel_scroll)
        self.connect("map", self.on_map)
        self.render(host.call("selection-start"))

    def on_map(self, *_):
        GLib.idle_add(self.focus_editor)

    def focus_editor(self):
        if self.get_mapped() and self.state and not self.state.get("paused") and not self.state.get("finished"):
            self.editor.grab_focus()
            self.scroll_to_caret()
        return GLib.SOURCE_REMOVE

    def send(self, operation, **payload):
        state = self.host.call(operation, **payload)
        if state:
            self.render(state)
        elif self.host.engine.disconnected:
            # Never replay a key or a save after a transport failure.
            self.host.navigate("selection-catalog", manual=False)
        return state

    def leave(self):
        self.pressed.clear()
        self.host.call("selection-leave")

    def focus(self, active):
        if not active:
            # Releases may go to another application. Forget them at the focus
            # boundary so the next deliberate press cannot remain stuck.
            self.pressed.clear()
            self.leave_on_release = False
            if self.state and not self.state.get("paused") and not self.state.get("finished"):
                self.send("selection-pause")

    def pause(self):
        if self.state and not self.state.get("finished") and not self.state.get("paused"):
            self.send("selection-pause")

    def resume(self):
        self.send("selection-resume")
        self.editor.grab_focus()

    def restart(self):
        self.send("selection-start")
        self.editor.grab_focus()

    def key_down(self, key, character, modifiers, keycode):
        if not self.state:
            return True
        if self.state.get("paused") or self.state.get("finished"):
            repeat = key in self.pressed
            if key:
                self.pressed.add(key)
            if key == "Esc":
                if not repeat:
                    self.leave_on_release = True
                return True
            return False
        repeat = key in self.pressed
        if key == "Esc":
            self.pressed.add(key)
            if not repeat:
                self.pause()
            return True
        if key:
            self.pressed.add(key)
            self.send("selection-key", key=key, pressed=True, repeat=repeat)
        return True

    def key_up(self, key):
        if key in self.pressed:
            self.pressed.discard(key)
            # Changing focus on key-down can lose the release and make the
            # next deliberate Escape look like an auto-repeat in the catalog.
            if key == "Esc" and self.leave_on_release:
                self.leave_on_release = False
                self.host.navigate("selection-catalog")
                return
            if self.state and not self.state.get("paused") and not self.state.get("finished"):
                self.send("selection-key", key=key, pressed=False, repeat=False)

    def highlight(self, source):
        lines = source.splitlines(keepends=True)
        offsets = [0]
        for line in lines:
            offsets.append(offsets[-1] + len(line))
        try:
            tokens = tokenize.generate_tokens(io.StringIO(source).readline)
            for token in tokens:
                kind = ("keyword" if token.type == tokenize.NAME and keyword.iskeyword(token.string) else
                        "string" if token.type == tokenize.STRING else
                        "comment" if token.type == tokenize.COMMENT else
                        "number" if token.type == tokenize.NUMBER else None)
                if kind and token.start[0] <= len(offsets) and token.end[0] <= len(offsets):
                    start = offsets[token.start[0]-1] + token.start[1]
                    end = offsets[token.end[0]-1] + token.end[1]
                    self.buffer.apply_tag_by_name(kind, self.buffer.get_iter_at_offset(start), self.buffer.get_iter_at_offset(end))
        except (tokenize.TokenError, IndentationError):
            pass

    def render(self, state):
        if not state:
            return
        self.state = state
        finished, paused = state.get("finished"), state.get("paused")
        self.task.set_label(state.get("task", ""))
        if state.get("wrong"):
            self.task.add_css_class("selection-wrong")
        else:
            self.task.remove_css_class("selection-wrong")
        self.progress.set_label(f"Задание {min(state.get('solved', 0) + 1, state.get('total', 20))} из {state.get('total', 20)}   ·   Ошибок: {state.get('errors', 0)}")
        hint = display_shortcut(state.get("hint", ""))
        self.hint.set_label(hint)
        self.hint.set_visible(bool(hint) and not finished and not paused)
        self.workspace.set_visible(not paused and not finished)
        self.task.set_visible(not paused and not finished)
        self.progress.set_visible(not paused and not finished)
        self.header.set_visible(not paused and not finished)
        self.panel_scroll.set_visible(bool(paused or finished))
        panel_signature = ("paused" if paused else "finished" if finished else "active", repr(state.get("report")))
        if panel_signature != self.panel_signature:
            self.panel_signature = panel_signature
            clear(self.panel)
            if paused:
                resume = button("Продолжить", self.resume, "reference-primary")
                add(self.panel, text("Пауза", "selection-panel-title"), text("Продолжите тренировку, когда будете готовы.", "selection-muted"),
                    add(row(8), resume, button("Начать сначала", self.restart),
                        button("В каталог", lambda: self.host.navigate("selection-catalog"))))
                GLib.idle_add(lambda: (resume.grab_focus(), GLib.SOURCE_REMOVE)[1])
            elif finished:
                self.render_report(state.get("report") or {})
        if paused or finished:
            return
        files = state.get("files") or []
        active = state.get("active", 0)
        if not (0 <= active < len(files)):
            return
        names = tuple(item.get("name", "") for item in files)
        tab_signature = (names, active)
        if tab_signature != self.tab_signature:
            self.tab_signature = tab_signature
            clear(self.tabs)
            for index, name in enumerate(names):
                tab = text("  ◈  " + name + "   ", "selection-tab")
                if index == active:
                    tab.add_css_class("active")
                self.tabs.append(tab)
        switcher = state.get("switcher")
        switcher_signature = (names, repr(switcher))
        if switcher_signature != self.switcher_signature:
            self.switcher_signature = switcher_signature
            clear(self.switcher)
            self.switcher.set_visible(bool(switcher))
            if switcher:
                self.switcher.append(text("ОТКРЫТЫЕ РЕДАКТОРЫ", "selection-switcher-title"))
                for index in switcher.get("order", []):
                    if 0 <= index < len(files):
                        entry = text("◈   " + names[index], "selection-switcher-row")
                        if index == switcher.get("selected"):
                            entry.add_css_class("active")
                        self.switcher.append(entry)
        file = files[active]
        source = file.get("text", "")
        self.path.set_label("  PYTHON PROJECT  ›  " + file.get("name", ""))
        end = len(source)
        caret = max(0, min(end, file.get("caret", 0)))
        anchor = max(0, min(end, file.get("anchor", caret)))
        editor_signature = (active, source, caret, anchor)
        if editor_signature == self.editor_signature:
            return
        previous = self.editor_signature
        self.editor_signature = editor_signature
        if previous is None or previous[:2] != editor_signature[:2]:
            self.buffer.set_text(source)
            self.highlight(source)
        else:
            self.buffer.remove_tag_by_name("exercise-selection", self.buffer.get_start_iter(), self.buffer.get_end_iter())
        # Paint the engine selection ourselves: GtkTextBuffer's selection would
        # publish it to the desktop primary clipboard on some platforms.
        self.buffer.place_cursor(self.buffer.get_iter_at_offset(caret))
        if anchor != caret:
            self.buffer.apply_tag_by_name("exercise-selection", self.buffer.get_iter_at_offset(min(anchor, caret)),
                                          self.buffer.get_iter_at_offset(max(anchor, caret)))
        line = source.count("\n", 0, caret) + 1
        col = caret - source.rfind("\n", 0, caret)
        self.lines.set_markup("\n".join(f'<span foreground="#e6e6e6">{i}</span>' if i == line else str(i)
                                        for i in range(1, source.count("\n") + 2)))
        self.status.set_label(f"  Python    UTF-8                                      Ln {line}, Col {col}  ")
        GLib.idle_add(self.scroll_to_caret)
        if self.host.window.is_active():
            self.editor.grab_focus()

    def scroll_to_caret(self):
        if self.get_root() and self.state and not self.state.get("paused") and not self.state.get("finished"):
            self.editor.scroll_mark_onscreen(self.buffer.get_insert())
        return GLib.SOURCE_REMOVE

    def render_report(self, report):
        add(self.panel, text("Тренировка завершена", "selection-panel-title"),
            text(f"Точность {report.get('accuracy', 0):.0f}%   ·   Ошибок {report.get('errors', 0)}   ·   {report.get('seconds', 0):.0f} сек   ·   {report.get('averageSeconds', 0):.1f} сек / задание", "selection-report-summary"))
        best = report.get("best")
        if best:
            record = "✦  Новый рекорд" if report.get("saved") and report.get("newRecord") else "Рекорд"
            self.panel.append(text(f"{record}: {best.get('accuracy', 0):.0f}% · Ошибок: {best.get('errors', 0)} · {best.get('seconds', 0):.0f} сек", "selection-record"))
        elif not report.get("saved"):
            self.panel.append(text("Рекорд пока не сохранён", "selection-muted"))
        grid = Gtk.Grid(column_spacing=16, row_spacing=3)
        grid.add_css_class("selection-report-table")
        for column, heading in enumerate(("Сочетание", "Действие", "Задания", "Ошибки", "Точность", "Время")):
            grid.attach(text(heading, "selection-report-head"), column, 0, 1, 1)
        for index, item in enumerate(report.get("byShortcut", []), 1):
            values = (display_shortcut(item.get("label", "")), item.get("title", ""), str(item.get("tasks", 0)),
                      str(item.get("errors", 0)), f"{item.get('accuracy', 0):.0f}%", f"{item.get('averageSeconds', 0):.1f} с")
            for column, value in enumerate(values):
                cell = text(value, "selection-report-row")
                if column == 1:
                    cell.set_hexpand(True)
                grid.attach(cell, column, index, 1, 1)
        self.panel.append(grid)
        if report.get("weakest"):
            self.panel.append(text("Стоит повторить: " + ", ".join(display_shortcut(item) for item in report["weakest"]), "selection-hint", wrap=True))
        if report.get("saveError"):
            self.panel.append(text(report["saveError"], "selection-hint", wrap=True))
            self.panel.append(button("Повторить сохранение", lambda: self.send("selection-result")))
        retry = button("Повторить", self.restart, "reference-primary")
        self.panel.append(add(row(8), retry, button("В каталог", lambda: self.host.navigate("selection-catalog"))))
        GLib.idle_add(lambda: (retry.grab_focus(), GLib.SOURCE_REMOVE)[1])
