"""GTK presentation for the selection and editor-tab lesson."""

import io
import math

import cairo
import keyword
import re
import tokenize

from gi.repository import Gdk, GLib, Graphene, Gtk, Pango

from studio_widgets import add, bind_name, box, button, catalog_heading, clear, expand, row, text
from practice_widgets import ReferenceCanvas


def display_shortcut(value):
    arrows = {"Left": "←", "Right": "→", "Up": "↑", "Down": "↓"}
    return re.sub(r"\b(?:Left|Right|Up|Down)\b", lambda match: arrows[match.group()], value or "")


class SkillMark(ReferenceCanvas):
    """The catalog glyphs are drawn with Cairo, without image loaders."""
    def __init__(self, lesson_id):
        self.lesson_id = lesson_id
        super().__init__(self.draw_mark, 24)
        self.set_size_request(24, 24)
        self.add_css_class("workshop-skill-mark")

    def draw_mark(self, _widget, cr, width, height):
        size = min(width, height)
        cr.translate((width - size) / 2, (height - size) / 2)
        cr.scale(size / 24, size / 24)
        cr.set_source_rgb(155 / 255, 213 / 255, 187 / 255)
        cr.set_line_width(1.5)
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        cr.set_line_join(cairo.LINE_JOIN_ROUND)
        def line(*points):
            cr.move_to(*points[0])
            for point in points[1:]: cr.line_to(*point)
            cr.stroke()
        kind = self.lesson_id
        if kind == "selection-tabs":
            cr.rectangle(3, 4, 13, 12); cr.stroke()
            line((8, 8), (15, 8)); line((8, 11), (13, 11))
            line((11, 20), (19, 20), (21, 18), (21, 9))
        elif kind == "run-cells":
            cr.rectangle(3, 4, 18, 16); cr.stroke()
            line((3, 9), (21, 9)); line((9, 4), (9, 9))
            line((11, 12), (16, 15), (11, 18), (11, 12))
        elif kind == "definitions":
            cr.rectangle(4, 5, 7, 5); cr.rectangle(13, 14, 7, 5); cr.stroke()
            line((11, 7), (14, 7), (17, 10), (17, 14))
            line((7, 10), (7, 14), (10, 17), (13, 17))
        elif kind == "comments":
            for y, end in ((5, 19), (10, 15), (15, 19), (20, 15)):
                line((5, y), (end, y))
            line((3, 3), (1, 8)); line((3, 13), (1, 18))
        elif kind == "diagnostics":
            line((12, 3), (22, 20), (2, 20), (12, 3))
            line((12, 9), (12, 14)); line((12, 17), (12, 17.2))
        elif kind == "quick-open":
            cr.arc(10, 10, 6, 0, math.tau); cr.stroke()
            line((14.5, 14.5), (20, 20)); line((7, 10), (13, 10)); line((10, 7), (10, 13))


def skill_mark(lesson_id):
    return SkillMark(lesson_id)


class WorkshopChart(ReferenceCanvas):
    def __init__(self):
        self.samples = []
        super().__init__(self.draw_chart, 0)

    def do_measure(self, orientation, _constraint):
        size = 230 if orientation == Gtk.Orientation.HORIZONTAL else 78
        return size, size, -1, -1

    def set_samples(self, values):
        samples = [max(0, min(100, int(value))) for value in values]
        if samples != self.samples:
            self.samples = samples
            self.cached_key = None
            self.queue_draw()
        bind_name(self, "График: " + ", ".join(str(value) for value in samples))

    def draw_chart(self, _widget, cr, width, height):
        samples = self.samples
        if not samples: return
        cr.scale(width / 230, height / 78)
        cr.set_source_rgb(65 / 255, 107 / 255, 88 / 255)
        cr.set_line_width(1); cr.move_to(12, 66); cr.line_to(218, 66); cr.stroke()
        points = [(12 + i * 206 / max(1, len(samples) - 1), 66 - value * .48)
                  for i, value in enumerate(samples)]
        cr.set_source_rgb(154 / 255, 227 / 255, 191 / 255)
        cr.set_line_width(2.5)
        for i, point in enumerate(points):
            (cr.move_to if i == 0 else cr.line_to)(*point)
        cr.stroke()
        for x, y in points:
            cr.arc(x, y, 3, 0, math.tau); cr.fill()


def reveal_catalog_card(card, *_):
    if not card.has_focus():
        return
    def reveal():
        scroller = card.get_ancestor(Gtk.ScrolledWindow)
        if not scroller or not card.has_focus():
            return GLib.SOURCE_REMOVE
        found, bounds = card.compute_bounds(scroller)
        if found:
            adjustment = scroller.get_vadjustment()
            top, bottom = bounds.get_y(), bounds.get_y() + bounds.get_height()
            offset = top if top < 0 else max(0, bottom - scroller.get_height())
            if offset:
                adjustment.set_value(max(adjustment.get_lower(), min(adjustment.get_value() + offset,
                                      adjustment.get_upper() - adjustment.get_page_size())))
        return GLib.SOURCE_REMOVE
    GLib.idle_add(reveal)


def make_catalog(host, catalog):
    """Present one focused exercise per card, with records close to each lesson."""
    selected = catalog.get("selection") or {}
    lessons = selected.get("lessons") or [{
        "id": "selection-tabs", "title": "Сборка скриптов",
        "description": "Соберите 5 коротких скриптов из готовых фрагментов.",
        "shortcuts": "Выделение · копирование · вкладки", "available": selected.get("available", False),
        "best": selected.get("best"), "total": 20,
    }]
    host.selection_training_cards = {}
    content_root = box(Gtk.Orientation.VERTICAL, 16, "workshop-catalog")
    content_root.set_halign(Gtk.Align.CENTER)
    host.page.append(content_root)
    content_root.append(catalog_heading("VS Code", back=button("‹  Все среды", lambda: host.navigate("home"), "reference-quiet")))
    completed = sum(1 for lesson in lessons if lesson.get("best"))
    intro = add(row(12), expand(add(box(Gtk.Orientation.VERTICAL, 3),
        text("Тренировки", "journey-section-title"),
        text("Один навык за раз · 5 небольших проектов в каждом уроке", "workshop-intro", wrap=True))),
        text(f"ПРОЙДЕНО  {completed} / {len(lessons)}", "workshop-count"))
    content_root.append(intro)
    grid = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True,
                       min_children_per_line=1, max_children_per_line=3,
                       column_spacing=12, row_spacing=12)
    grid.set_valign(Gtk.Align.START)
    grid.set_vexpand(False)
    grid.set_halign(Gtk.Align.FILL)
    grid.set_hexpand(True)
    grid.add_css_class("workshop-grid")
    for number, lesson in enumerate(lessons, 1):
        lesson_id = lesson.get("id", "selection-tabs")
        allowed = lesson.get("available", False)
        card = button("", lambda ident=lesson_id: host.navigate("selection-live", selection_id=ident),
                      "reference-card", "training-card", "workshop-card")
        content = box(Gtk.Orientation.VERTICAL, 7)
        mark = skill_mark(lesson_id)
        card_header = add(row(8), mark, expand(text(f"УРОК  {number:02d}", "workshop-number")),
                          text("✓  ПРОЙДЕН" if lesson.get("best") else "20 ШАГОВ", "workshop-card-tag"))
        card_header.set_size_request(-1, 36)
        content.append(card_header)
        title = text(lesson.get("title", "Урок"), "workshop-card-title", wrap=True)
        title.set_max_width_chars(32)
        content.append(title)
        description = text(lesson.get("description", ""), "workshop-card-description", wrap=True)
        description.set_max_width_chars(46)
        description.set_vexpand(True)
        description.set_yalign(0)
        description.set_lines(2)
        description.set_ellipsize(Pango.EllipsizeMode.END)
        content.append(description)
        content.append(text(display_shortcut(lesson.get("shortcuts", "")), "workshop-card-keys", wrap=True))
        best = lesson.get("best")
        detail = (f"Рекорд  {best.get('accuracy', 0):.0f}% · ошибок {best.get('errors', 0)} · {best.get('seconds', 0):.0f} с"
                  if best else "")
        # Reserve one line in every card so records do not move the action.
        content.append(text(detail or " ", "workshop-card-detail", wrap=True))
        content.append(text("Начать урок  →" if allowed else "Скоро появится", "workshop-card-action"))
        card.set_child(content)
        card.connect("notify::has-focus", reveal_catalog_card)
        card.set_sensitive(allowed)
        bind_name(card, f"Урок {number}. {lesson.get('title', '')}. {detail}.")
        host.selection_training_cards[lesson_id] = card
        grid.insert(card, -1)
    content_root.append(grid)
    missions = [m for m in catalog.get("missions", ()) if m.get("app") == "code" and m.get("title")]
    if missions:
        archive = Gtk.Expander(label="Другие тренировки · скоро")
        archive.add_css_class("workshop-archive")
        archive_box = box(Gtk.Orientation.VERTICAL, 6)
        seen = set()
        for mission in missions:
            title = mission["title"]
            if title in seen:
                continue
            seen.add(title)
            locked = button(title + "  ·  скоро", lambda: None, "reference-card", "selection-locked")
            locked.set_sensitive(False)
            host.selection_training_cards[mission.get("id", title)] = locked
            archive_box.append(locked)
        archive.set_child(archive_box)
        content_root.append(archive)


class SelectionLive(Gtk.Box):
    def __init__(self, host, lesson_id="selection-tabs"):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=6)
        self.host = host
        self.lesson_id = lesson_id or "selection-tabs"
        self.desktop_profile = host.lab_desktop_profile() if hasattr(host, "lab_desktop_profile") else None
        self.state = None
        self.pressed = set()
        self.leave_on_release = False
        self.editor_signature = None
        self.tab_signature = None
        self.switcher_signature = None
        self.panel_signature = None
        self.report_gallery = None
        self.report_list = None
        self.report_preview = None
        self.report_project_buttons = []
        self.last_solved = None
        self.flash_timer = None
        self.preview_signature = None
        self.layout_size = None
        self.layout_timer = None
        self.surface = None
        self.surface_handlers = []
        self.add_css_class("selection-live")
        self.script_title = text("", "selection-script-title")
        self.eyebrow = text("VS CODE", "selection-eyebrow")
        heading = add(box(Gtk.Orientation.VERTICAL, 2), self.eyebrow, self.script_title)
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
        self.picker = box(Gtk.Orientation.VERTICAL, 0, "selection-switcher", "workshop-picker")
        self.picker.set_halign(Gtk.Align.CENTER)
        self.picker.set_valign(Gtk.Align.START)
        self.picker.set_margin_top(20)
        self.picker.set_can_target(False)
        editor_overlay.add_overlay(self.picker)
        self.chart = WorkshopChart()
        self.chart.set_size_request(240, 90)
        self.chart.add_css_class("workshop-chart")
        self.chart.set_halign(Gtk.Align.END)
        self.chart.set_valign(Gtk.Align.START)
        self.chart.set_margin_end(18)
        self.chart.set_margin_top(20)
        editor_overlay.add_overlay(self.chart)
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
        self.preview_editor.set_wrap_mode(Gtk.WrapMode.WORD_CHAR)
        self.preview_editor.set_left_margin(12)
        self.preview_editor.set_top_margin(10)
        self.preview_editor.add_css_class("selection-preview-code")
        self.preview_buffer = self.preview_editor.get_buffer()
        self.preview_buffer.create_tag("target", background="#403b2d", foreground="#d7cba8")
        self.preview_scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER,
                                                 vscrollbar_policy=Gtk.PolicyType.AUTOMATIC)
        self.preview_scroll.set_child(self.preview_editor)
        self.preview_scroll.set_vexpand(True)
        self.preview.append(self.preview_scroll)
        self.preview.set_visible(False)
        self.terminal = box(Gtk.Orientation.VERTICAL, 2, "selection-terminal")
        self.terminal.set_valign(Gtk.Align.END)
        self.terminal.set_halign(Gtk.Align.FILL)
        self.terminal.set_can_target(False)
        self.terminal_title = text("РЕЗУЛЬТАТ ПРОЕКТА", "selection-terminal-title")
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
        self.render(self.start())

    def start(self):
        if self.desktop_profile is None:  # Minimal presentation host used by native rendering checks.
            return self.host.call("selection-start")
        return self.host.call("selection-start", id=self.lesson_id, desktopProfile=self.desktop_profile)

    @staticmethod
    def update_chart(picture, values):
        picture.set_samples(values)

    def schedule_responsive_layout(self, *_):
        if self.layout_timer:
            GLib.source_remove(self.layout_timer)
        self.layout_timer = GLib.timeout_add(40, self.apply_responsive_layout)

    def apply_responsive_layout(self):
        self.layout_timer = None
        width, height = self.get_width(), self.get_height()
        size = (width >= 1050, width >= 1000 and height >= 650)
        if self.report_gallery:
            wide = width >= 1100
            orientation = Gtk.Orientation.HORIZONTAL if wide else Gtk.Orientation.VERTICAL
            if self.report_gallery.get_orientation() != orientation:
                self.report_gallery.set_orientation(orientation)
                self.report_list.set_orientation(Gtk.Orientation.VERTICAL if wide else Gtk.Orientation.HORIZONTAL)
        if size != self.layout_size:
            self.layout_size = size
            self.preview.set_visible(size[0] and self.lesson_id == "selection-tabs")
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
            # Release events and modifiers often change only the internal
            # keyboard state or clock. Neither needs a GTK reconstruction.
            if (operation == "selection-key" and self.state is not None
                    and self.state.keys() == state.keys()
                    and all(k == "seconds" or self.state[k] == v for k, v in state.items())):
                self.state = state
            else:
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
        state = self.start()
        if state:
            self.render(state)
        self.editor.grab_focus()

    def key_down(self, key):
        if not self.state:
            return True
        if self.state.get("paused") or self.state.get("finished"):
            repeat = key in self.pressed
            if key:
                self.pressed.add(key)
            if key in ("Enter", "NumEnter"):
                # Holding the last key in a project must not activate a newly
                # focused button. Respect tab navigation on both overlays.
                if repeat:
                    return True
                focused = self.get_root().get_focus() if self.get_root() else None
                if isinstance(focused, Gtk.Expander):
                    focused.set_expanded(not focused.get_expanded())
                    return True
                if isinstance(focused, Gtk.Button) or focused and focused.is_ancestor(self.panel):
                    return False
                # A focus-in event can arrive before GTK restores the default
                # button after switching back from another application.
                if self.state.get("paused"):
                    self.resume()
                else:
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
            if self.state.get("picker") is not None:
                self.send("selection-key", key=key, pressed=True, repeat=repeat)
            elif not repeat:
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
        self.eyebrow.set_label("VS CODE  /  " + state.get("lessonTitle", "Сборка скриптов").upper())
        self.script_title.set_label(title)
        label = state.get("progressLabel", "вставок")
        self.progress.set_label(f"ПРОЕКТ {number} / {count}    ·    ШАГ {part} / {parts}    ·    ГОТОВО {solved} / {total} {label}")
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
        objective = state.get("objective", "")
        milestone = state.get("milestone", "")
        details = [objective, milestone]
        if self.lesson_id == "selection-tabs" and clip:
            details.append(clip_text)
        self.meta.set_label("  ·  ".join(filter(None, details)) or clip_text)
        self.indicators.set_label(f"Серия {state.get('streak', 0)}  ·  Ошибки {state.get('errors', 0)}  ·  F1 подсказка")
        complete = state.get("stageComplete", False)
        feedback = state.get("feedback", "") or ""
        if complete:
            feedback = "Enter — следующий проект"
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
            self.report_gallery = self.report_list = self.report_preview = None
            self.report_project_buttons = []
            if paused:
                self.panel.remove_css_class("workshop-results")
                self.panel.set_halign(Gtk.Align.FILL)
                self.panel.set_size_request(-1, -1)
                resume = button("Продолжить", self.resume, "reference-primary")
                add(self.panel, text("Пауза", "selection-panel-title"), text("Продолжите тренировку, когда будете готовы.", "selection-muted"),
                    add(row(8), resume, button("Начать сначала", self.restart),
                        button("В каталог", lambda: self.host.navigate("selection-catalog"))))
                # Pick the default immediately, before the next physical key.
                # A late idle handler can steal focus from the user's Tab.
                resume.grab_focus()
            elif finished:
                self.panel.add_css_class("workshop-results")
                self.panel.set_halign(Gtk.Align.CENTER)
                self.panel.set_size_request(min(880, max(0, self.get_width() - 40)), -1)
                self.render_report(state.get("report") or {}, state)
        if paused or finished:
            return
        picker = state.get("picker")
        clear(self.picker)
        self.picker.set_visible(picker is not None)
        if picker is not None:
            self.picker.append(text("⌕  " + (picker.get("query") or "Поиск файла"), "workshop-picker-query"))
            items = picker.get("items") or []
            if not items:
                self.picker.append(text("Нет совпадений", "selection-switcher-row"))
            for index, item in enumerate(items):
                entry = text("◈   " + item, "selection-switcher-row")
                if index == picker.get("selected"):
                    entry.add_css_class("active")
                self.picker.append(entry)
        self.chart.set_visible(bool(state.get("chart")))
        if state.get("chart"):
            self.update_chart(self.chart, state["chart"])
        self.preview.set_visible(bool(self.layout_size and self.layout_size[0] and self.lesson_id == "selection-tabs"))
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
                prefix = f"{index + 1}  ·  " if self.lesson_id == "run-cells" else "◈  "
                tab = text("  " + prefix + name + "   ", "selection-tab")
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
        if self.lesson_id == "selection-tabs" and len(files) > 1:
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
        self.path.set_label("  ПРОЕКТ  ›  " + file.get("name", ""))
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
        target = "Готово" if complete else "Редактор"
        name = file.get("name", "")
        language = "Markdown" if name.endswith(".md") else "Jupyter" if name.endswith(".ipynb") else "Python"
        self.status.set_label(f"  {target}  ·  {language}    UTF-8                         Ln {line}, Col {col}  ")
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

    def show_project(self, projects, index):
        if not self.report_preview or not 0 <= index < len(projects):
            return
        for i, choice in enumerate(self.report_project_buttons):
            if i == index:
                choice.add_css_class("active")
            else:
                choice.remove_css_class("active")
        project = projects[index]
        clear(self.report_preview)
        add(self.report_preview, text(f"ПРОЕКТ {index + 1} / {len(projects)}", "workshop-section"),
            text(project.get("title", ""), "workshop-artifact-title", wrap=True))
        if project.get("output"):
            self.report_preview.append(text(str(project["output"]), "selection-project-result", wrap=True))
        if project.get("chart"):
            chart = WorkshopChart()
            chart.set_size_request(240, 90)
            chart.set_halign(Gtk.Align.START)
            chart.add_css_class("workshop-chart")
            self.update_chart(chart, project["chart"])
            self.report_preview.append(chart)
        if project.get("fileName"):
            self.report_preview.append(text(project["fileName"], "workshop-section"))
        if project.get("code"):
            code = text(str(project["code"]), "workshop-result-code", wrap=True)
            code.set_max_width_chars(65)
            code.set_selectable(True)
            self.report_preview.append(code)

    def render_report(self, report, state):
        add(self.panel, text("Тренировка завершена", "selection-panel-title"),
            text(f"Точность {report.get('accuracy', 0):.0f}%   ·   Ошибок {report.get('errors', 0)}   ·   {report.get('seconds', 0):.0f} сек   ·   {report.get('averageSeconds', 0):.1f} сек на шаг", "selection-report-summary"))
        projects = report.get("projects", [])
        self.panel.append(text(f"Завершено проектов: {len(projects)} из 5  ·  Лучшая серия: {report.get('bestStreak', 0)}", "selection-progress"))
        actions = row(8)
        next_lesson = state.get("nextLesson")
        if next_lesson:
            actions.append(button("Следующий урок  →  " + next_lesson.get("title", ""),
                                  lambda: self.host.navigate("selection-live", selection_id=next_lesson["id"]), "reference-primary"))
        actions.append(button("Повторить", self.restart, *( ("workshop-repeat",) if next_lesson else ("reference-primary",))))
        actions.append(button("В каталог", lambda: self.host.navigate("selection-catalog")))
        self.panel.append(actions)
        if projects:
            self.panel.append(text("ВАШИ ПРОЕКТЫ", "workshop-section"))
            self.report_gallery = box(Gtk.Orientation.HORIZONTAL if self.get_width() >= 1100 else Gtk.Orientation.VERTICAL,
                                      12, "workshop-gallery")
            wide = self.get_width() >= 1100
            self.report_list = box(Gtk.Orientation.VERTICAL if wide else Gtk.Orientation.HORIZONTAL, 5, "workshop-project-list")
            self.report_list.set_homogeneous(True)
            self.report_preview = expand(box(Gtk.Orientation.VERTICAL, 7, "workshop-artifact"))
            for index, project in enumerate(projects):
                project_button = button("", lambda i=index: self.show_project(projects, i), "workshop-project-choice")
                project_title = text(f"{index + 1:02d}   {project.get('title', '')}", "workshop-project-name")
                project_title.set_ellipsize(Pango.EllipsizeMode.END)
                project_title.set_max_width_chars(18)
                project_title.set_width_chars(8)
                project_button.set_child(add(box(Gtk.Orientation.VERTICAL, 2), project_title,
                    text(f"{project.get('seconds', 0):.1f} с  ·  ошибок {project.get('errors', 0)}".replace(".", ","),
                         "workshop-project-meta")))
                bind_name(project_button, f"Проект {index + 1}. {project.get('title', '')}. Показать результат.")
                self.report_project_buttons.append(project_button)
                self.report_list.append(project_button)
            add(self.report_gallery, self.report_list, self.report_preview)
            self.panel.append(self.report_gallery)
            self.show_project(projects, len(projects) - 1)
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
        if report.get("byShortcut"):
            statistics = Gtk.Expander(label="Статистика по действиям")
            statistics.add_css_class("workshop-project")
            statistics.set_child(grid)
            self.panel.append(statistics)
        if report.get("saveError"):
            self.panel.append(text(report["saveError"], "selection-hint", wrap=True))
            self.panel.append(button("Повторить сохранение", lambda: self.send("selection-result")))
        # Do not focus the bottom button: GTK would scroll past the results.
        GLib.idle_add(lambda: (self.panel_scroll.get_vadjustment().set_value(0), GLib.SOURCE_REMOVE)[1])
