"""GTK presentation for the selection and editor-tab lesson."""

import io
import keyword
import re
import tokenize

from gi.repository import Gdk, GLib, Graphene, Gtk, Pango

from studio_widgets import add, box, button, clear, expand, row, text


def display_shortcut(value):
    arrows = {"Left": "←", "Right": "→", "Up": "↑", "Down": "↓"}
    return re.sub(r"\b(?:Left|Right|Up|Down)\b", lambda match: arrows[match.group()], value or "")


class SelectionLive(Gtk.Box):
    def __init__(self, host):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=6)
        self.host = host
        self.state = None
        self.pressed = set()
        self.leave_on_release = False
        self.editor_signature = None
        self.tab_signature = None
        self.switcher_signature = None
        self.panel_signature = None
        self.last_solved = None
        self.flash_timer = None
        self.preview_signature = None
        self.layout_size = None
        self.layout_timer = None
        self.surface = None
        self.surface_handlers = []
        self.add_css_class("selection-live")
        self.script_title = text("", "selection-script-title")
        heading = add(box(Gtk.Orientation.VERTICAL, 2), text("VS CODE  /  СБОРКА СКРИПТОВ", "selection-eyebrow"), self.script_title)
        self.header = add(row(12), expand(heading), button("Пауза  Esc", self.pause, "reference-quiet"))
        self.append(self.header)
        self.task = text("", "selection-task", wrap=True)
        self.append(self.task)
        self.progress = text("", "selection-progress")
        self.segments = []
        self.segment_groups = row(9, "selection-segment-groups")
        for _ in range(5):
            group = row(3, "selection-segment-group")
            for _ in range(4):
                segment = box(Gtk.Orientation.HORIZONTAL, 0, "selection-segment")
                group.append(segment)
                self.segments.append(segment)
            self.segment_groups.append(group)
        self.progress_row = add(row(12), expand(self.progress), self.segment_groups)
        self.append(self.progress_row)
        self.meta = text("", "selection-meta", wrap=True)
        self.meta.set_lines(2)
        self.meta.set_ellipsize(Pango.EllipsizeMode.END)
        self.meta.set_size_request(-1, 30)
        self.indicators = text("", "selection-indicators")
        self.indicators.set_valign(Gtk.Align.START)
        self.meta_row = add(row(16), expand(self.meta), self.indicators)
        self.append(self.meta_row)
        self.feedback = text("", "selection-feedback", wrap=True)
        self.feedback.set_lines(2)
        self.feedback.set_ellipsize(Pango.EllipsizeMode.END)
        self.feedback.set_size_request(-1, 30)
        self.append(self.feedback)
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
        # The target is deliberately distinct from the user's blue selection.
        self.buffer.create_tag("exercise-focus", background="#51452d", foreground="#fff1cb")
        self.buffer.create_tag("exercise-selection", background="#264f78", foreground="#ffffff")
        self.lines = text("", "selection-lines")
        self.lines.set_xalign(1)
        self.lines.set_valign(Gtk.Align.START)
        self.code_row = add(row(0), self.lines, expand(self.editor))
        self.scroller = Gtk.ScrolledWindow()
        self.scroller.set_policy(Gtk.PolicyType.AUTOMATIC, Gtk.PolicyType.AUTOMATIC)
        self.scroller.set_child(self.code_row)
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
        self.preview = box(Gtk.Orientation.VERTICAL, 0, "selection-preview")
        self.preview.set_size_request(320, -1)
        self.preview_title = text("", "selection-preview-title")
        self.preview.append(self.preview_title)
        self.preview_editor = Gtk.TextView()
        self.preview_editor.set_editable(False)
        self.preview_editor.set_cursor_visible(False)
        self.preview_editor.set_can_target(False)
        self.preview_editor.set_monospace(True)
        self.preview_editor.set_wrap_mode(Gtk.WrapMode.NONE)
        self.preview_editor.set_left_margin(12)
        self.preview_editor.set_top_margin(10)
        self.preview_editor.add_css_class("selection-preview-code")
        self.preview_buffer = self.preview_editor.get_buffer()
        self.preview_buffer.create_tag("target", background="#403b2d", foreground="#d7cba8")
        self.preview_scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.AUTOMATIC,
                                                 vscrollbar_policy=Gtk.PolicyType.AUTOMATIC)
        self.preview_scroll.set_child(self.preview_editor)
        self.preview_scroll.set_vexpand(True)
        self.preview.append(self.preview_scroll)
        self.preview.set_visible(False)
        self.terminal = box(Gtk.Orientation.VERTICAL, 2, "selection-terminal")
        self.terminal.set_valign(Gtk.Align.END)
        self.terminal.set_halign(Gtk.Align.FILL)
        self.terminal.set_can_target(False)
        self.terminal_title = text("ВЫВОД  ·  PYTHON", "selection-terminal-title")
        self.terminal_output = text("", "selection-terminal-output", wrap=True)
        self.terminal_output.set_lines(2)
        self.terminal_output.set_ellipsize(Pango.EllipsizeMode.END)
        add(self.terminal, self.terminal_title, self.terminal_output)
        self.terminal.set_visible(False)
        editor_overlay.add_overlay(self.terminal)
        self.workspace.append(add(row(0), expand(editor_overlay), self.preview))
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
        self.connect("unmap", self.on_unmap)
        self.render(host.call("selection-start"))

    def schedule_responsive_layout(self, *_):
        if self.layout_timer:
            GLib.source_remove(self.layout_timer)
        self.layout_timer = GLib.timeout_add(40, self.apply_responsive_layout)

    def apply_responsive_layout(self):
        self.layout_timer = None
        width, height = self.get_width(), self.get_height()
        size = (width >= 1050, width >= 1000 and height >= 650)
        if size != self.layout_size:
            self.layout_size = size
            self.preview.set_visible(size[0])
            if size[1]:
                self.add_css_class("selection-roomy")
            else:
                self.remove_css_class("selection-roomy")
        GLib.idle_add(self.update_editor_width)
        GLib.idle_add(self.scroll_to_caret)
        GLib.timeout_add(50, self.scroll_preview_to_target)
        return GLib.SOURCE_REMOVE

    def on_map(self, *_):
        root = self.get_root()
        self.surface = root.get_surface() if root else None
        if self.surface:
            self.surface_handlers = [self.surface.connect("notify::width", self.schedule_responsive_layout),
                                     self.surface.connect("notify::height", self.schedule_responsive_layout)]
        self.schedule_responsive_layout()
        GLib.idle_add(self.focus_editor)

    def on_unmap(self, *_):
        if self.layout_timer:
            GLib.source_remove(self.layout_timer)
            self.layout_timer = None
        if self.surface:
            for handler in self.surface_handlers:
                self.surface.disconnect(handler)
        self.surface_handlers = []
        self.surface = None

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

    def key_down(self, key):
        if not self.state:
            return True
        if self.state.get("paused") or self.state.get("finished"):
            repeat = key in self.pressed
            if key:
                self.pressed.add(key)
            if key in ("Enter", "NumEnter") and self.state.get("finished"):
                focused = self.get_root().get_focus() if self.get_root() else None
                if isinstance(focused, Gtk.Button) and focused.is_ancestor(self.panel):
                    return False
                if not repeat:
                    self.restart()
                return True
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
        solved = state.get("solved", 0)
        if self.last_solved is not None and solved > self.last_solved:
            self.segment_groups.add_css_class("selection-flash")
            if self.flash_timer:
                GLib.source_remove(self.flash_timer)
            self.flash_timer = GLib.timeout_add(650, self.end_flash)
        self.last_solved = solved
        total = max(1, state.get("total", 20))
        number = state.get("scriptNumber", 1)
        count = state.get("scriptCount", 5)
        part = state.get("part", 1)
        parts = state.get("parts", 4)
        title = state.get("scriptTitle", "Python проект")
        self.script_title.set_label(title)
        self.progress.set_label(f"СКРИПТ {number} / {count}    ·    ВСТАВКА {part} / {parts}    ·    {solved} / {total}")
        for index, segment in enumerate(self.segments):
            if index < solved:
                segment.add_css_class("done")
            else:
                segment.remove_css_class("done")
            if index == solved and solved < total:
                segment.add_css_class("current")
            else:
                segment.remove_css_class("current")
        clip = state.get("clipboard", "") or ""
        # Preserve line breaks while keeping long copied fragments compact.
        clip_lines = clip.split("\n") if clip else []
        if clip.endswith("\n"):
            clip_lines.pop()  # The separator already represents the final line break.
        def preview_line(line):
            if not line:
                return "↵"
            if not line.strip():
                line = line.replace(" ", "·").replace("\t", "→")
            return line[:48] + ("…" if len(line) > 48 else "")
        preview = "\n".join(preview_line(line) for line in clip_lines[:2])
        if len(clip_lines) > 2:
            preview += "\n…"
        clip_text = ("Буфер готов: " + preview) if state.get("clipboardReady") else ("Буфер: " + preview if preview else "Буфер пуст")
        self.meta.set_label(clip_text)
        self.indicators.set_label(f"Серия {state.get('streak', 0)}  ·  Ошибки {state.get('errors', 0)}  ·  F1 подсказка")
        complete = state.get("stageComplete", False)
        feedback = state.get("feedback", "") or ""
        if complete:
            feedback = "Enter — следующий скрипт"
        self.terminal_output.set_label(str(state.get("output", "") or ""))
        self.terminal.set_visible(bool(complete) and not paused and not finished)
        self.feedback.set_label(feedback)
        self.feedback.set_visible(True)
        if state.get("wrong"):
            self.feedback.add_css_class("wrong")
        else:
            self.feedback.remove_css_class("wrong")
        if complete or ("Готово!" in feedback and not state.get("wrong")):
            self.feedback.add_css_class("success")
        else:
            self.feedback.remove_css_class("success")
        hint = display_shortcut(state.get("hint", ""))
        self.hint.set_label(hint)
        self.hint.set_visible(bool(hint) and not complete and not finished and not paused)
        self.workspace.set_visible(not paused and not finished)
        self.task.set_visible(not paused and not finished)
        self.progress_row.set_visible(not paused and not finished)
        self.meta_row.set_visible(not paused and not finished)
        if paused or finished:
            self.feedback.set_visible(False)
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
        if len(files) > 1:
            other = files[1 if active == 0 else 0]
            other_text = other.get("text", "")
            other_start, other_end = other.get("focusStart", -1), other.get("focusEnd", -1)
            preview_signature = (other.get("name", ""), other_text, other_start, other_end)
            if preview_signature != self.preview_signature:
                self.preview_signature = preview_signature
                self.preview_title.set_label("ОБЗОР  ·  " + other.get("name", ""))
                self.preview_buffer.set_text(other_text)
                if (isinstance(other_start, int) and isinstance(other_end, int)
                        and 0 <= other_start < other_end <= len(other_text)):
                    target_iter = self.preview_buffer.get_iter_at_offset(other_start)
                    self.preview_buffer.apply_tag_by_name("target", target_iter,
                                                          self.preview_buffer.get_iter_at_offset(other_end))
                    self.preview_buffer.place_cursor(target_iter)
                    GLib.timeout_add(50, self.scroll_preview_to_target)
        file = files[active]
        source = file.get("text", "")
        self.path.set_label("  PYTHON PROJECT  ›  " + file.get("name", ""))
        end = len(source)
        caret = max(0, min(end, file.get("caret", 0)))
        anchor = max(0, min(end, file.get("anchor", caret)))
        focus_start = file.get("focusStart", -1)
        focus_end = file.get("focusEnd", -1)
        editor_signature = (active, source, caret, anchor, focus_start, focus_end, complete)
        if editor_signature == self.editor_signature:
            return
        previous = self.editor_signature
        self.editor_signature = editor_signature
        if previous is None or previous[:2] != editor_signature[:2]:
            self.buffer.set_text(source)
            self.highlight(source)
            GLib.idle_add(self.update_editor_width)
        else:
            self.buffer.remove_tag_by_name("exercise-selection", self.buffer.get_start_iter(), self.buffer.get_end_iter())
            self.buffer.remove_tag_by_name("exercise-focus", self.buffer.get_start_iter(), self.buffer.get_end_iter())
        if isinstance(focus_start, int) and isinstance(focus_end, int) and 0 <= focus_start < focus_end <= end:
            self.buffer.apply_tag_by_name("exercise-focus", self.buffer.get_iter_at_offset(focus_start),
                                          self.buffer.get_iter_at_offset(focus_end))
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
        target = "Готово" if complete else "Фрагмент" if active == 0 else "Пропуск"
        self.status.set_label(f"  {target}  ·  Python    UTF-8                         Ln {line}, Col {col}  ")
        GLib.idle_add(self.scroll_to_caret)
        if self.host.window.is_active():
            self.editor.grab_focus()

    def end_flash(self):
        self.segment_groups.remove_css_class("selection-flash")
        self.flash_timer = None
        return GLib.SOURCE_REMOVE

    def update_editor_width(self):
        if not self.state or not self.state.get("files"):
            return GLib.SOURCE_REMOVE
        active = self.state.get("active", 0)
        files = self.state["files"]
        if not 0 <= active < len(files):
            return GLib.SOURCE_REMOVE
        layout = self.editor.create_pango_layout("")
        width = 0
        for line in files[active].get("text", "").split("\n"):
            layout.set_text(line, -1)
            width = max(width, layout.get_pixel_size()[0])
        requested = width + self.editor.get_left_margin() + self.editor.get_right_margin() + 8
        if self.editor.get_size_request()[0] != requested:
            self.editor.set_size_request(requested, -1)
            # The viewport adjustments are updated after the next allocation.
            GLib.timeout_add(50, self.scroll_to_caret)
        return GLib.SOURCE_REMOVE

    def scroll_preview_to_target(self):
        if self.preview.get_visible() and self.state and not self.state.get("paused") and not self.state.get("finished"):
            caret = self.preview_buffer.get_iter_at_mark(self.preview_buffer.get_insert())
            rect = self.preview_editor.get_iter_location(caret)
            x, y = self.preview_editor.buffer_to_window_coords(Gtk.TextWindowType.WIDGET, rect.x, rect.y)
            for adjustment, offset, extent in ((self.preview_scroll.get_hadjustment(), x, max(2, rect.width)),
                                               (self.preview_scroll.get_vadjustment(), y, rect.height)):
                page, value = adjustment.get_page_size(), adjustment.get_value()
                if page <= 0:
                    continue
                if offset < 0:
                    value += offset
                elif offset + extent > page:
                    value += offset + extent - page
                adjustment.set_value(max(adjustment.get_lower(), min(value, adjustment.get_upper() - page)))
        return GLib.SOURCE_REMOVE

    def scroll_to_caret(self):
        if self.get_root() and self.state and not self.state.get("paused") and not self.state.get("finished"):
            caret = self.buffer.get_iter_at_mark(self.buffer.get_insert())
            rect = self.editor.get_iter_location(caret)
            x, y = self.editor.buffer_to_window_coords(Gtk.TextWindowType.WIDGET, rect.x, rect.y)
            ok, point = self.editor.compute_point(self.code_row, Graphene.Point().init(x, y))
            if ok:
                for adjustment, start, extent, obscured in (
                    (self.scroller.get_hadjustment(), point.x, max(2, rect.width), 0),
                    (self.scroller.get_vadjustment(), point.y, rect.height,
                     self.terminal.get_height() if self.terminal.get_visible() else 0),
                ):
                    page = adjustment.get_page_size()
                    if page <= 0:
                        continue
                    visible = max(1, page - obscured)
                    margin = min(8, visible / 4)
                    value = adjustment.get_value()
                    if start < value + margin:
                        value = start - margin
                    elif start + extent > value + visible - margin:
                        value = start + extent + margin - visible
                    adjustment.set_value(max(adjustment.get_lower(),
                                             min(value, adjustment.get_upper() - page)))
        return GLib.SOURCE_REMOVE

    def render_report(self, report):
        add(self.panel, text("Тренировка завершена", "selection-panel-title"),
            text(f"Точность {report.get('accuracy', 0):.0f}%   ·   Ошибок {report.get('errors', 0)}   ·   {report.get('seconds', 0):.0f} сек   ·   {report.get('averageSeconds', 0):.1f} сек на вставку", "selection-report-summary"))
        for project in report.get("projects", []):
            seconds = f"{project.get('seconds', 0):.1f}".replace(".", ",")
            self.panel.append(text(f"✓  {project.get('title', '')}   ·   {project.get('output', '')}   ·   {seconds} с   ·   ошибок {project.get('errors', 0)}", "selection-project-result", wrap=True))
        self.panel.append(text(f"Собрано проектов: {report.get('scripts', 5)}   ·   Лучшая серия: {report.get('bestStreak', 0)}", "selection-progress"))
        best = report.get("best")
        if best:
            record = "✦  Новый рекорд" if report.get("saved") and report.get("newRecord") else "Рекорд"
            self.panel.append(text(f"{record}: {best.get('accuracy', 0):.0f}% · Ошибок: {best.get('errors', 0)} · {best.get('seconds', 0):.0f} сек", "selection-record"))
        elif not report.get("saved"):
            self.panel.append(text("Рекорд пока не сохранён", "selection-muted"))
        if report.get("advice"):
            self.panel.append(text(report["advice"], "selection-hint", wrap=True))
        grid = Gtk.Grid(column_spacing=16, row_spacing=3)
        grid.add_css_class("selection-report-table")
        for column, heading in enumerate(("Сочетание", "Действие", "Нажатия", "Ошибки", "Точность", "Время")):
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
        if report.get("saveError"):
            self.panel.append(text(report["saveError"], "selection-hint", wrap=True))
            self.panel.append(button("Повторить сохранение", lambda: self.send("selection-result")))
        retry = button("Повторить", self.restart, "reference-primary")
        self.panel.append(add(row(8), retry, button("В каталог", lambda: self.host.navigate("selection-catalog"))))
        # Do not focus the bottom button: GTK would scroll past the results.
        GLib.idle_add(lambda: (self.panel_scroll.get_vadjustment().set_value(0), GLib.SOURCE_REMOVE)[1])
