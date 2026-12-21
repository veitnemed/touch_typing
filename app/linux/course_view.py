"""Native GTK screens for the experimental programming course."""
from concurrent.futures import ThreadPoolExecutor
import io
import keyword
from pathlib import Path
import random
import re
import token
import tokenize

from gi.repository import Gdk, GLib, Graphene, Gsk, Gtk, Pango

from course_data import CourseProgress, MAX_CODE, grade_answer, load_course, module_lessons
from course_runner import run_code, runtime_ready

WORKERS = ThreadPoolExecutor(max_workers=1, thread_name_prefix="course-runner")
STEP_NAMES = {
    "theory": "Теория", "single": "Один ответ", "multiple": "Несколько ответов",
    "match": "Соответствия", "output": "Вывод программы", "code": "Практика с кодом",
}


def css(widget, *classes):
    for name in classes:
        widget.add_css_class(name)
    return widget


def column(gap=0, *classes):
    return css(Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=gap), *classes)


def row(gap=0, *classes):
    return css(Gtk.Box(orientation=Gtk.Orientation.HORIZONTAL, spacing=gap), *classes)


def label(value, *classes, wrap=True, role=None):
    properties = {"accessible_role": role} if role is not None else {}
    result = css(Gtk.Label(label=value, xalign=0, wrap=wrap, **properties), *classes)
    result.set_wrap_mode(Pango.WrapMode.WORD_CHAR)
    return result


INLINE = re.compile(r"(`[^`\n]+`|\*\*[^*\n]+\*\*)")


def lesson_text(value, *classes, role=None, selectable=False):
    """Format the two authored inline styles; never pass through markup."""
    result = label("", *classes, role=role)
    parts = INLINE.split(value)
    for i, part in enumerate(parts):
        if not i % 2:
            parts[i] = GLib.markup_escape_text(part)
        elif part.startswith("**"):
            parts[i] = f"<b>{GLib.markup_escape_text(part[2:-2])}</b>"
        else:
            span = GLib.markup_escape_text(part[1:-1])
            background = '' if role == Gtk.AccessibleRole.HEADING else ' background="#2d2839"'
            parts[i] = f'<span font_family="DejaVu Sans Mono" foreground="#ebdef9"{background}>{span}</span>'
    markup = "".join(parts)
    result.set_markup(markup)
    if "#ebdef9" in markup:
        def recolor(widget):
            if on_paper(widget):
                widget.set_markup(markup.replace("#ebdef9", "#202124").replace("#2d2839", "#f1f2f4"))
        result.connect("map", recolor)
    styles = set(classes)
    height = (1.42 if styles & {"dc-body", "dc-list-text"} else
              1.33 if styles & {"dc-note", "dc-table-cell", "dc-result-detail"} else
              1.22 if role == Gtk.AccessibleRole.HEADING else None)
    if height is not None:
        attrs = Pango.AttrList()
        attrs.insert(Pango.attr_line_height_new(height))
        result.set_attributes(attrs)
    result.set_selectable(selectable)
    return result


def btn(value, action, *classes):
    result = css(Gtk.Button(label=value), "dc-button", *classes)
    result.connect("clicked", lambda *_: action())
    return result


def fill(widget):
    widget.set_hexpand(True)
    return widget


def append(parent, *children):
    for child in children:
        parent.append(child)
    return parent


def column_with(child):
    return append(column(), child)


def clear(parent):
    while child := parent.get_first_child():
        parent.remove(child)


class _ClampLayout(Gtk.LayoutManager):
    limit = 840

    def inner(self, width, child):
        # Keep the narrower margins if wider ones would squeeze the controls
        # below their minimum, including during GTK's measurement pass.
        minimum = child.measure(Gtk.Orientation.HORIZONTAL, -1)[0]
        padding = 14 if width < max(640, minimum + 56) else 28
        return min(self.limit, max(1, width - padding * 2))

    def do_get_request_mode(self, _widget):
        return Gtk.SizeRequestMode.HEIGHT_FOR_WIDTH

    def do_measure(self, widget, orientation, for_size):
        child = widget.get_first_child()
        if orientation == Gtk.Orientation.HORIZONTAL:
            minimum, natural, _, _ = child.measure(orientation, -1)
            return minimum + 28, max(minimum + 28, min(self.limit, natural) + 56), -1, -1
        return child.measure(orientation, self.inner(for_size, child) if for_size >= 0 else -1)

    def do_allocate(self, widget, width, height, baseline):
        available = self.inner(width, widget.get_first_child())
        shift = Graphene.Point()
        shift.init(float((width - available) // 2), 0.0)
        widget.get_first_child().allocate(available, height, baseline, Gsk.Transform.new().translate(shift))


def centered(child):
    surface = Gtk.Box()
    surface.append(child)
    surface.set_layout_manager(_ClampLayout())
    return surface


def on_paper(widget):
    while widget is not None:
        if widget.has_css_class("dc-paper"):
            return True
        widget = widget.get_parent()
    return False


def code_buffer(text_view, source):
    buffer = text_view.get_buffer()
    buffer.set_text(source)
    styles = {"keyword": ("#c5a6fa", Pango.Weight.BOLD),
              "builtin": ("#f0ca95", Pango.Weight.NORMAL),
              "number": ("#80c6e7", Pango.Weight.NORMAL),
              "string": ("#a6d9a8", Pango.Weight.NORMAL),
              "comment": ("#99a1ba", Pango.Weight.NORMAL)}
    tags = {name: buffer.create_tag(name, foreground=color, weight=weight)
            for name, (color, weight) in styles.items()}

    def recolor(widget):
        if on_paper(widget):
            colors = dict(keyword="#003b9c", builtin="#8d008d", number="#006970",
                          string="#087407", comment="#536576")
            for name, tag in tags.items():
                tag.set_property("foreground", colors[name])
    text_view.connect("map", recolor)

    def highlight():
        a, b = buffer.get_bounds()
        for tag in tags.values():
            buffer.remove_tag(tag, a, b)
        value = buffer.get_text(a, b, True)
        if len(value.encode("utf-8")) > MAX_CODE:
            return False
        # tokenize inspects source; it does not execute it.
        offsets = [0]
        for line in value.splitlines(keepends=True):
            offsets.append(offsets[-1] + len(line))
        try:
            for item in tokenize.generate_tokens(io.StringIO(value).readline):
                kind = {token.NUMBER: "number", token.STRING: "string", tokenize.COMMENT: "comment"}.get(item.type)
                if item.type == token.NAME:
                    if keyword.iskeyword(item.string):
                        kind = "keyword"
                    elif item.string in {"print", "range", "len", "isinstance", "type", "int", "float",
                                          "str", "bool", "dict", "list", "tuple", "set", "zip"}:
                        kind = "builtin"
                elif item.type == token.OP and item.string == "@":
                    kind = "keyword"
                if kind and 0 < item.start[0] <= len(offsets) and 0 < item.end[0] <= len(offsets):
                    start = offsets[item.start[0] - 1] + item.start[1]
                    end = offsets[item.end[0] - 1] + item.end[1]
                    buffer.apply_tag(tags[kind], buffer.get_iter_at_offset(start), buffer.get_iter_at_offset(end))
        except (tokenize.TokenError, IndentationError, UnicodeError):
            pass
        return False

    buffer.connect("changed", lambda *_: GLib.idle_add(highlight))
    highlight()
    return buffer


def reserve_text_height(view):
    # GTK can allocate only the margins to a read-only view above an expanding editor.
    line = view.create_pango_layout("М").get_pixel_size()[1]
    spacing = view.get_pixels_above_lines() + view.get_pixels_below_lines()
    margins = view.get_top_margin() + view.get_bottom_margin()
    # TextView's CSS box consumes the insets again before allocating the
    # scrolling page. Reserve that space before the first allocation.
    lines = view.get_buffer().get_line_count()
    height = 2 * margins + (line + spacing + 2) * lines + 6
    view.set_size_request(-1, height)


def readonly_code(source):
    view = css(Gtk.TextView(editable=False, cursor_visible=False, monospace=True,
                            wrap_mode=Gtk.WrapMode.NONE, left_margin=12, right_margin=12,
                            top_margin=10, bottom_margin=10, pixels_above_lines=1,
                            pixels_below_lines=1), "dc-code")
    view.set_accepts_tab(False)
    view.update_property([Gtk.AccessibleProperty.LABEL], ["Пример кода Python"])
    code_buffer(view, source.strip("\n"))
    scroll = css(Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.AUTOMATIC,
                                  vscrollbar_policy=Gtk.PolicyType.NEVER,
                                  propagate_natural_height=True), "dc-code-wrap")
    scroll.set_overlay_scrolling(False)
    scroll.set_child(view)
    reserve_text_height(view)
    view.connect("map", lambda widget: reserve_text_height(widget) if on_paper(widget) else None)
    return scroll


def readonly_output(source, caption=None):
    view = css(Gtk.TextView(editable=False, cursor_visible=False, monospace=True,
                            wrap_mode=Gtk.WrapMode.WORD_CHAR, left_margin=11, right_margin=11,
                            top_margin=6, bottom_margin=6), "dc-console")
    view.set_accepts_tab(False)
    view.update_property([Gtk.AccessibleProperty.LABEL], ["Вывод программы"])
    view.get_buffer().set_text(source.strip("\n"))
    scroll = css(Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER,
                                  vscrollbar_policy=Gtk.PolicyType.NEVER,
                                  propagate_natural_height=True), "dc-console-wrap")
    scroll.set_child(view)
    reserve_text_height(view)
    view.connect("map", lambda widget: reserve_text_height(widget) if on_paper(widget) else None)
    return append(column(4, "dc-example-output"), label(caption, "dc-example-caption"), scroll) if caption else scroll


def lesson_list(items, *, ordered=False):
    view = column(6, "dc-list")
    for number, item in enumerate(items, start=1):
        marker = label(f"{number}." if ordered else "•", "dc-list-marker", wrap=False,
                       role=Gtk.AccessibleRole.PRESENTATION)
        marker.set_valign(Gtk.Align.START)
        entry = fill(lesson_text(item, "dc-body", "dc-list-text"))
        view.append(append(row(8, "dc-list-item"), marker, entry))
    return view


def lesson_table(block, reveal_cell):
    table = css(Gtk.Grid(column_homogeneous=True), "dc-table")
    records = [block["headers"], *block["rows"]]
    for index, record in enumerate(records):
        for col, value in enumerate(record):
            flags = ["dc-table-cell", "dc-table-head" if not index else "dc-table-data"]
            if index % 2:
                flags.append("dc-table-alt")
            if col < len(record) - 1:
                flags.append("dc-table-col-rule")
            if index < len(records) - 1:
                flags.append("dc-table-row-rule")
            cell = lesson_text(value, *flags, selectable=True)
            cell.set_hexpand(True)
            cell.set_width_chars(1)
            cell.set_max_width_chars(36)
            cell.set_yalign(0)
            cell.connect("notify::has-focus", lambda label, _: reveal_cell(label) if label.has_focus() else None)
            table.attach(cell, col, index, 1, 1)
    if block.get("caption"):
        return append(column(6, "dc-table-section"),
                      lesson_text(block["caption"], "dc-example-caption"), table)
    return table


def lesson_callout(block):
    tone = block.get("tone", "note")
    panel = column(4, "dc-callout", "dc-callout-" + tone)
    if block.get("label"):
        panel.append(lesson_text(block["label"], "dc-callout-label"))
    panel.append(lesson_text(block["text"], "dc-body", "dc-callout-text"))
    return panel


class CourseEditor:
    def __init__(self, source, on_changed, on_submit, on_run):
        self.editor = css(Gtk.TextView(wrap_mode=Gtk.WrapMode.NONE, monospace=True,
                                      left_margin=10, right_margin=12, top_margin=10, bottom_margin=10), "dc-code")
        self.editor.update_property([Gtk.AccessibleProperty.LABEL], ["Код решения Python"])
        self.buffer = code_buffer(self.editor, source)
        self.scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.AUTOMATIC,
                                         vscrollbar_policy=Gtk.PolicyType.AUTOMATIC,
                                         min_content_height=max(184, min(316, 44 + 18 * self.buffer.get_line_count())),
                                         overlay_scrolling=False)
        self.scroll.set_child(self.editor)
        self.gutter = css(Gtk.TextView(editable=False, cursor_visible=False, monospace=True,
                                      wrap_mode=Gtk.WrapMode.NONE, justification=Gtk.Justification.RIGHT,
                                      top_margin=10, bottom_margin=10, right_margin=7,
                                      accessible_role=Gtk.AccessibleRole.PRESENTATION), "dc-code", "dc-gutter-text")
        self.gutter.set_focusable(False)
        self.gutter.set_can_target(False)
        numbers = css(Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER,
                                         vscrollbar_policy=Gtk.PolicyType.EXTERNAL,
                                         width_request=40), "dc-gutter")
        numbers.set_child(self.gutter)
        numbers.set_vadjustment(self.scroll.get_vadjustment())
        self.widget = css(Gtk.Box(orientation=Gtk.Orientation.HORIZONTAL), "dc-editor")
        append(self.widget, numbers, fill(self.scroll))
        self.range_hint = label("", "dc-muted", wrap=False)
        self.range_hint.set_visible(False)
        self.pending_range = 0
        adjustment = self.scroll.get_vadjustment()
        adjustment.connect("changed", self.show_range)
        adjustment.connect("value-changed", self.show_range)
        self.line_count = -1
        self.update_numbers()
        self.buffer.connect("changed", lambda *_: (self.update_numbers(), on_changed(self.value())))
        key = Gtk.EventControllerKey()
        key.connect("key-pressed", self.on_key)
        self.editor.add_controller(key)
        self.on_submit = on_submit
        self.on_run = on_run

    def value(self):
        return self.buffer.get_text(*self.buffer.get_bounds(), True)

    def set_value(self, value):
        self.buffer.set_text(value)

    def show_range(self, adjustment):
        # Adjustment signals can fire during allocation. Change siblings afterwards.
        if not self.pending_range:
            self.pending_range = GLib.idle_add(self.update_range, adjustment)

    def update_range(self, adjustment):
        self.pending_range = 0
        more = adjustment.get_upper() - adjustment.get_page_size()
        self.range_hint.set_visible(more > 1)
        if more > 1:
            pos = adjustment.get_value()
            direction = "↓" if pos < 1 else ("↑" if pos >= more - 1 else "↕")
            self.range_hint.set_label(f"{direction} Прокрутка внутри редактора · строк кода {self.buffer.get_line_count()}")

    def update_numbers(self):
        count = self.buffer.get_line_count()
        if count != self.line_count:
            self.line_count = count
            self.gutter.get_buffer().set_text("\n".join(map(str, range(1, count + 1))))

    def focus(self):
        self.editor.grab_focus()

    def on_key(self, _controller, key, _code, state):
        control = bool(state & Gdk.ModifierType.CONTROL_MASK)
        shift = bool(state & Gdk.ModifierType.SHIFT_MASK)
        alt = bool(state & Gdk.ModifierType.ALT_MASK)
        if key in (Gdk.KEY_Return, Gdk.KEY_KP_Enter) and control:
            (self.on_run if shift else self.on_submit)()
            return True
        if key == Gdk.KEY_Tab and not (control or alt or shift):
            self.buffer.insert_at_cursor("    ")
            return True
        if key in (Gdk.KEY_Return, Gdk.KEY_KP_Enter) and not (control or alt or shift):
            iterator = self.buffer.get_iter_at_mark(self.buffer.get_insert())
            line_start = iterator.copy()
            line_start.set_line_offset(0)
            prefix = self.buffer.get_text(line_start, iterator, True)
            indent = prefix[:len(prefix) - len(prefix.lstrip(" \t"))]
            if prefix.rstrip().endswith(":"):
                indent += "    "
            selected = self.buffer.get_selection_bounds()
            if selected:
                self.buffer.delete(*selected)
            self.buffer.insert_at_cursor("\n" + indent)
            return True
        return False


class DataclassesCourse(Gtk.Box):
    def __init__(self, go_home, *, progress_path=None, runtime=None, title_slot=None):
        super().__init__(orientation=Gtk.Orientation.VERTICAL)
        self.add_css_class("dc-course")
        self.paper = True
        self.add_css_class("dc-paper")
        self.title_slot = title_slot
        self.spacer = title_slot.get_next_sibling() if title_slot is not None else None
        self.top = column(0, "dc-top")
        self.top.set_valign(Gtk.Align.CENTER)
        self.top.set_hexpand(True)
        self.narrow = None
        self.set_vexpand(True)
        self.go_home = go_home
        self.progress = CourseProgress(progress_path)
        self.runtime = runtime
        self.course = load_course()
        self.modules = self.course["modules"]
        self.lessons = [(m, j, lesson) for m, module in enumerate(self.modules)
                        for j, lesson in enumerate(module_lessons(module))]
        self.positions = {step["id"]: (i, j) for i, (_, _, lesson) in enumerate(self.lessons)
                          for j, step in enumerate(lesson["steps"])}
        self.total = len(self.positions)
        self.current = None
        self.editor = None
        self.output = None
        self.check_button = None
        self.run_button = None
        self.running = False
        self.task = None
        self.deferred_save = 0
        self.visible = True
        self.serial = 0
        self.header = column(0, "dc-header")
        self.content = column(12, "dc-content")
        self.footer = column(0, "dc-footer")
        self.scroll = css(Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER,
                                            vscrollbar_policy=Gtk.PolicyType.AUTOMATIC, vexpand=True),
                          "dc-reading-scroll")
        self.scroll.set_focusable(True)
        self.scroll.update_property([Gtk.AccessibleProperty.LABEL], ["Материал шага"])
        self.scroll.set_child(centered(self.content))
        reading_keys = Gtk.EventControllerKey(propagation_phase=Gtk.PropagationPhase.CAPTURE)
        reading_keys.connect("key-pressed", self.reading_key)
        self.add_controller(reading_keys)
        self.sidebar = self.build_sidebar()
        self.reader = column()
        append(self.reader, self.header, self.scroll, self.footer)
        self.append(append(row(), self.sidebar, fill(self.reader)))
        self.add_tick_callback(self.resize_reader)
        self.connect("unmap", self.on_unmap)
        self.show_index()

    def build_sidebar(self):
        contents = column(0, "dc-syllabus")
        contents.append(btn(self.course["title"], self.show_index, "dc-course-name"))
        self.lesson_links = []
        for i, (m, j, lesson) in enumerate(self.lessons):
            if not j:
                title = label(f"{m+1}  {self.modules[m]['title']}", "dc-group", wrap=False)
                title.set_ellipsize(Pango.EllipsizeMode.END)
                title.set_tooltip_text(self.modules[m]["title"])
                contents.append(title)
            link = btn("", lambda i=i: self.show_step(i, 0), "dc-link")
            caption = label(f"{m+1}.{j+1}  {lesson['title']}", wrap=False)
            caption.set_ellipsize(Pango.EllipsizeMode.END)
            link.set_child(caption)
            link.set_tooltip_text(lesson["title"])
            self.lesson_links.append(link)
            contents.append(link)
        panel = css(Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER,
                                      min_content_width=240), "dc-side")
        panel.set_size_request(236, -1)
        panel.set_child(contents)
        return panel

    def resize_reader(self, *_):
        narrow = self.get_root().get_width() < 990 if self.get_root() else True
        if self.narrow != narrow:
            self.narrow = narrow
            self.place_header()
        return True

    def place_header(self):
        active = self.paper and self.current is not None
        compact = bool(self.paper and self.narrow)
        (self.add_css_class if compact else self.remove_css_class)("dc-small")
        frame = self.content.get_parent()
        layout = frame.get_layout_manager()
        layout.limit = 1024 if compact else 840
        frame.queue_resize()
        self.sidebar.set_visible(active and not self.narrow)
        self.top.set_visible(active and not self.narrow)
        if active:
            self.compact.set_visible(bool(self.narrow))
            self.modules_button.set_visible(bool(self.narrow))
        if self.title_slot is not None:
            bar = self.title_slot.get_parent()
            if active:
                bar.add_css_class("dc-blackbar")
                if not self.top.get_parent():
                    bar.insert_child_after(self.top, self.title_slot)
            else:
                bar.remove_css_class("dc-blackbar")
                if self.top.get_parent():
                    bar.remove(self.top)
            self.title_slot.set_visible(not active)
            if self.spacer:
                self.spacer.set_hexpand(not active or bool(self.narrow))

    def switch_palette(self):
        self.paper = not self.paper
        (self.add_css_class if self.paper else self.remove_css_class)("dc-paper")
        self.show_index()

    def paper_heading(self, number, lesson, i, j):
        self.compact = row(12, "dc-compact")
        controls = row(16)
        controls.set_halign(Gtk.Align.CENTER)
        for glyph, target in [("‹", self.previous(i,j)), ("›", self.next(i,j))]:
            arrow = btn(glyph, lambda target=target: self.show_step(*target), "dc-arrow")
            arrow.set_sensitive(target is not None)
            arrow.set_tooltip_text("Назад" if glyph == "‹" else "Дальше")
            controls.append(arrow)
            if glyph == "‹":
                controls.append(label(f"Шаг {j+1} из {len(lesson['steps'])}"))
        self.compact.set_halign(Gtk.Align.FILL)
        controls.set_valign(Gtk.Align.CENTER)
        self.compact.append(fill(column_with(controls)))
        self.header.append(self.compact)
        self.modules_button = btn("☰", self.show_index, "dc-arrow")
        self.modules_button.set_tooltip_text("Модули")
        head = label(f"{number} {lesson['title']}", "dc-lesson", wrap=False)
        head.set_ellipsize(Pango.EllipsizeMode.END)
        head.set_tooltip_text(lesson["title"])
        self.progress_label = label(f"{self.count()} / {self.total}", "dc-count", wrap=False)
        self.progress_label.set_tooltip_text("Пройденные шаги всего курса")
        self.header.append(append(row(10, "dc-line"), self.modules_button, fill(head), self.progress_label))
        for pos, link in enumerate(self.lesson_links):
            (link.add_css_class if pos == i else link.remove_css_class)("dc-active")
        self.step_strip(self.top if self.title_slot is not None else self.header, lesson, j)
        self.place_header()

    def reading_key(self, _controller, key, _code, modifiers):
        mask = Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SHIFT_MASK
        if not self.current or self.step["kind"] != "theory" or modifiers & mask:
            return False
        if key not in (Gdk.KEY_Page_Up, Gdk.KEY_Page_Down):
            return False
        area = self.scroll.get_vadjustment()
        page = area.get_page_size()
        target = area.get_value() + page * (-.86 if key == Gdk.KEY_Page_Up else .86)
        area.set_value(max(area.get_lower(), min(target, area.get_upper() - page)))
        return True

    def reveal_cell(self, cell):
        generation = self.serial

        def reveal():
            if self.serial != generation or not cell.has_focus() or not cell.get_mapped():
                return False
            ok, bounds = cell.compute_bounds(self.content)
            if ok:
                area = self.scroll.get_vadjustment()
                page, value = area.get_page_size(), area.get_value()
                start = max(area.get_lower(), bounds.get_y() - 8)
                end = min(start + page, bounds.get_y() + bounds.get_height() + 8)
                if start < value:
                    area.set_value(start)
                elif end > value + page:
                    area.set_value(end - page)
            return False

        # The viewport first performs its own focus scroll at layout time.
        GLib.timeout_add(60, reveal)

    def on_unmap(self, *_):
        if self.title_slot is not None:
            bar = self.title_slot.get_parent()
            bar.remove_css_class("dc-blackbar")
            self.title_slot.set_visible(True)
            if self.spacer:
                self.spacer.set_hexpand(True)
            if self.top.get_parent():
                bar.remove(self.top)
        self.visible = False
        self.serial += 1
        if self.task is not None:
            self.task.cancel()
        self.flush_save()

    def flush_save(self, force=False):
        if self.deferred_save:
            GLib.source_remove(self.deferred_save)
            self.deferred_save = 0
            force = True
        if force:
            self.progress.save()

    def save_later(self):
        if self.deferred_save:
            GLib.source_remove(self.deferred_save)
        def save():
            self.deferred_save = 0
            self.progress.save()
            return False
        self.deferred_save = GLib.timeout_add(260, save)

    def new_screen(self):
        self.serial += 1
        if self.task is not None:
            self.task.cancel()
            self.task = None
        self.footer_status = None
        self.editor = self.output = None
        self.check_button = self.run_button = None
        self.running = False
        for widget in (self.top, self.header, self.content, self.footer):
            clear(widget)
        self.scroll.get_vadjustment().set_value(0)

    def package_ready(self):
        return runtime_ready(self.runtime) if self.runtime is not None else runtime_ready()

    def count(self):
        return len(set(self.positions) & self.progress.passed)

    def screen_header(self, section, back, back_text):
        wrapper = column(7, "dc-header-inner")
        line = row(10, "dc-header-line")
        append(line, btn(back_text, back, "dc-quiet"), fill(label(section, "dc-eyebrow")))
        self.progress_label = label(f"{self.count()} / {self.total}", "dc-count", wrap=False)
        self.progress_label.set_tooltip_text("Пройденные шаги всего курса")
        line.append(self.progress_label)
        wrapper.append(line)
        self.header.append(centered(wrapper))
        return wrapper

    def show_index(self):
        self.flush_save()
        self.current = None
        self.new_screen()
        self.place_header()
        wrapper = self.screen_header("УЧЕБНЫЙ РЕЖИМ", self.go_home, "На главную")
        wrapper.get_first_child().append(btn("Тёмная тема" if self.paper else "Светлая тема", self.switch_palette, "dc-quiet"))
        hours, minutes = divmod(sum(lesson["minutes"] for _, _, lesson in self.lessons), 60)
        duration = " ".join(part for part in (f"{hours} ч" if hours else "", f"{minutes} мин" if minutes else "") if part)
        append(self.content, label(self.course["title"], "dc-title"),
               label(self.course["subtitle"], "dc-subtitle"),
               label(f"Модулей: {len(self.modules)}   ·   Уроков: {len(self.lessons)}   ·   ≈ {duration}", "dc-muted"))
        if self.course.get("review_note"):
            self.content.append(label(self.course["review_note"], "dc-note"))
        if self.progress.error:
            self.content.append(label(self.progress.error, "dc-warning"))
        if not self.package_ready():
            self.content.append(label("Проверка кода недоступна в этой сборке. Теория и задания без кода работают.", "dc-warning"))
        row_start = row(8)
        target = self.positions.get(self.progress.current, (0, 0))
        self.start_button = btn("Продолжить" if self.progress.current in self.positions else "Начать курс",
                                lambda: self.show_step(*target), "dc-primary")
        row_start.append(self.start_button)
        self.content.append(row_start)
        self.lesson_entries = {}
        for i, (module_index, lesson_index, lesson) in enumerate(self.lessons):
            module = self.modules[module_index]
            grouped = "lessons" in module
            module_number = module.get("number", module_index + 1)
            if grouped and lesson_index == 0:
                self.content.append(label(f"Модуль {module_number} · {module['title']}", "dc-section-title"))
            steps = lesson["steps"]
            done = sum(s["id"] in self.progress.passed for s in steps)
            entry = btn("", lambda i=i: self.show_step(i, 0), "dc-module")
            number = f"{module_number}.{lesson.get('number', lesson_index + 1)}" if grouped else f"{module_number:02d}"
            entry.update_property([Gtk.AccessibleProperty.LABEL], [f"Урок {number}: {lesson['title']}"])
            card = row(13, "dc-module-inner")
            append(card, label(number, "dc-module-no", wrap=False),
                   fill(append(column(4), label(lesson["title"], "dc-module-title"),
                               label(f"{lesson['minutes']} мин  ·  {done} / {len(steps)} шагов", "dc-muted"))),
                   label("›", "dc-chevron", wrap=False))
            entry.set_child(card)
            self.content.append(entry)
            self.lesson_entries[lesson["id"]] = entry

    def step_strip(self, header, module, selected):
        track = row(2 if self.paper else 4, "dc-track")
        for j, other in enumerate(module["steps"]):
            flags = [name for name, applies in (
                ("dc-current", j == selected), ("dc-passed", other["id"] in self.progress.passed)
            ) if applies]
            suffix = " ✓" if other["id"] in self.progress.passed else ""
            chip = btn(f"{j+1:02d}{suffix}", lambda j=j: self.show_step(self.current[0], j), "dc-chip", *flags)
            if self.paper:
                chip.set_label({"theory": "", "code": "›_"}.get(other["kind"], "?"))
            plain_title = other["title"].replace("`", "").replace("**", "")
            detail = f"Шаг {j+1}. {STEP_NAMES[other['kind']]}. {plain_title}"
            chip.update_property([Gtk.AccessibleProperty.LABEL], [detail])
            chip.set_tooltip_text(detail)
            track.append(chip)
            if j == selected:
                self.focused_chip = chip
        scroller = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.AUTOMATIC,
                                     vscrollbar_policy=Gtk.PolicyType.NEVER, propagate_natural_height=True)
        scroller.set_child(track)
        header.append(scroller)
        def reveal():
            if self.current and self.current[1] == selected and self.focused_chip.get_parent() is track and self.focused_chip.get_mapped():
                ok, bounds = self.focused_chip.compute_bounds(track)
                if ok:
                    adjustment = scroller.get_hadjustment()
                    edge = bounds.get_x() + bounds.get_width()
                    if edge > adjustment.get_value() + adjustment.get_page_size():
                        adjustment.set_value(edge - adjustment.get_page_size() + 4)
            return False
        GLib.timeout_add(70, reveal)

    def show_step(self, lesson_index, step_index):
        self.flush_save()
        self.new_screen()
        module_index, lesson_in_module, lesson = self.lessons[lesson_index]
        step = lesson["steps"][step_index]
        self.current = (lesson_index, step_index)
        self.step = step
        self.progress.current = step["id"]
        self.flush_save(True)
        module = self.modules[module_index]
        number = f"{module.get('number', module_index + 1)}.{lesson.get('number', lesson_in_module + 1)}"
        section = (f"УРОК {number}" if "lessons" in module
                   else f"МОДУЛЬ {module_index + 1} ИЗ {len(self.modules)}")
        if self.paper:
            self.paper_heading(number, lesson, lesson_index, step_index)
        else:
            header = self.screen_header(section, self.show_index, "Модули")
            self.step_strip(header, lesson, step_index)
        heading = append(column(5, "dc-lesson-heading"),
                         label(f"Шаг {step_index + 1} из {len(lesson['steps'])}  ·  {STEP_NAMES[step['kind']]}", "dc-muted"),
                         lesson_text(step["title"], "dc-title", role=Gtk.AccessibleRole.HEADING))
        if self.paper:
            heading.get_first_child().set_visible(False)
            if step["kind"] != "theory":
                heading.get_last_child().add_css_class("dc-task-title")
        self.content.append(heading)
        if self.progress.error:
            self.content.append(label(self.progress.error, "dc-warning"))
        if step["kind"] == "theory":
            self.render_theory()
        else:
            append(self.content, lesson_text(step["prompt"], "dc-body"))
            if step.get("snippet"):
                self.content.append(readonly_code(step["snippet"]))
            if self.paper:
                self.answer_card = column(9, "dc-answer")
                self.content.append(self.answer_card)
            else:
                self.answer_card = self.content
            if step["kind"] in {"single", "multiple"}:
                self.render_choices()
            elif step["kind"] == "match":
                self.render_matching()
            elif step["kind"] == "output":
                self.render_output()
            elif step["kind"] == "code":
                self.render_code()

        self.feedback = column(8, "dc-feedback")
        self.feedback.set_focusable(True)
        self.feedback.set_visible(False)
        self.content.append(self.feedback)
        self.render_actions(lesson_index, step_index)
        if step["kind"] == "theory":
            self.scroll.grab_focus()

    def render_theory(self):
        document = column(14, "dc-document")
        code_example = None
        for block in self.step["blocks"]:
            kind = block["type"]
            if kind == "output":
                (code_example or document).append(readonly_output(block["text"], "Вывод"))
                code_example = None
                continue
            code_example = None
            if kind == "code":
                code_example = append(column(6, "dc-example"),
                                      label("Python", "dc-example-caption"),
                                      readonly_code(block["text"]))
                if block.get("fold"):
                    widget = css(Gtk.Expander(label=block["fold"]), "dc-hint")
                    widget.set_child(code_example)
                else:
                    widget = code_example
            elif kind == "h":
                widget = lesson_text(block["text"], "dc-theory-heading", role=Gtk.AccessibleRole.HEADING)
                if self.paper:
                    widget.set_xalign(.5)
                    widget.set_justify(Gtk.Justification.CENTER)
            elif kind in {"ol", "ul"}:
                widget = lesson_list(block["items"], ordered=kind == "ol")
            elif kind == "table":
                widget = lesson_table(block, self.reveal_cell)
            elif kind == "note":
                widget = lesson_callout(block)
            elif kind == "reveal":
                widget = css(Gtk.Expander(label=block.get("label", "Сверить с разбором")), "dc-hint")
                widget.set_child(lesson_text(block["text"], "dc-note"))
            else:
                widget = lesson_text(block["text"], "dc-body")
            document.append(widget)
        self.content.append(document)

    def render_choices(self):
        single = self.step["kind"] == "single"
        self.answer_card.append(label("Выберите один вариант" if single else "Выберите все подходящие варианты", "dc-muted"))
        self.choice_buttons = []
        group = None
        for choice in self.step["choices"]:
            choice_widget = css(Gtk.CheckButton(), "dc-choice")
            choice_widget.set_child(lesson_text(choice, "dc-choice-text"))
            choice_widget.connect("toggled", self.on_choice)
            if single and group is not None:
                choice_widget.set_group(group)
            group = group or choice_widget
            self.choice_buttons.append(choice_widget)
            self.answer_card.append(choice_widget)

    def on_choice(self, widget):
        if widget.get_active():
            widget.add_css_class("dc-choice-selected")
        else:
            widget.remove_css_class("dc-choice-selected")
        if self.check_button is not None:
            self.check_button.set_sensitive(any(w.get_active() for w in self.choice_buttons))
        for choice in self.choice_buttons:
            choice.remove_css_class("dc-choice-correct")
            choice.remove_css_class("dc-choice-wrong")
        self.clear_feedback()

    def render_matching(self):
        options = [answer for _, answer in self.step["pairs"]]
        random.Random(self.step["id"]).shuffle(options)
        self.match_options = ["Выберите ответ", *options]
        self.matching = []
        for term, _ in self.step["pairs"]:
            panel = column(7, "dc-match")
            append(panel, label(term, "dc-match-term"))
            dropdown = css(Gtk.DropDown.new_from_strings(self.match_options), "dc-dropdown")
            dropdown.update_property([Gtk.AccessibleProperty.LABEL], [term])
            dropdown.connect("notify::selected", self.on_match)
            dropdown.set_hexpand(True)
            panel.append(dropdown)
            self.matching.append(dropdown)
            self.answer_card.append(panel)

    def on_match(self, *_):
        if self.check_button is not None:
            self.check_button.set_sensitive(all(w.get_selected() > 0 for w in self.matching))
        self.clear_feedback()

    def render_output(self):
        self.output = css(Gtk.TextView(monospace=True, wrap_mode=Gtk.WrapMode.WORD_CHAR,
                                      top_margin=10, bottom_margin=10,
                                      left_margin=10, right_margin=10), "dc-code")
        self.output.set_accepts_tab(False)
        self.output.update_property([Gtk.AccessibleProperty.LABEL], ["Ожидаемый вывод"])
        buffer = self.output.get_buffer()
        buffer.connect("changed", self.on_output_change)
        scroller = css(Gtk.ScrolledWindow(min_content_height=90,
                                          hscrollbar_policy=Gtk.PolicyType.NEVER), "dc-editor")
        scroller.set_child(self.output)
        self.answer_card.append(scroller)

    def on_output_change(self, buffer):
        if self.check_button is not None:
            self.check_button.set_sensitive(bool(buffer.get_text(*buffer.get_bounds(), True)))
        self.clear_feedback()

    def render_code(self):
        append(self.answer_card, label(self.step["signature"], "dc-signature"),
               label("Пример", "dc-section-title"),
               readonly_code(self.step["sample"]))
        if "sample_output" in self.step:
            self.answer_card.append(readonly_output(self.step["sample_output"], "Вывод"))
        start = self.progress.drafts.get(self.step["id"], self.step["starter"])
        top = row(8, "dc-editor-top")
        append(top, fill(label("Редактор Python", "dc-section-title")),
               btn("Вернуть шаблон", self.reset_editor, "dc-quiet"))
        self.answer_card.append(top)
        self.answer_card.append(label("Tab — отступ · Ctrl+Tab — выйти к подсказке · Пробел — раскрыть её", "dc-muted"))
        self.editor = CourseEditor(start, self.edit_code, lambda: self.submit(True), lambda: self.submit(False))
        if self.paper and self.narrow:
            lines = self.editor.buffer.get_line_count()
            self.editor.scroll.set_min_content_height(max(210, min(406, 42 + 21 * lines)))
        self.answer_card.append(self.editor.range_hint)
        self.answer_card.append(self.editor.widget)
        hint = css(Gtk.Expander(label="Подсказка"), "dc-hint")
        hint.set_child(lesson_text(self.step["hint"], "dc-note"))
        append(self.answer_card, hint,
               label("Ctrl+Enter — проверить   ·   Ctrl+Shift+Enter — запустить", "dc-muted"))
        if not self.package_ready():
            self.answer_card.append(label("В этой сборке нет изолированного Python. Редактор сохраняет черновик, проверка отключена.", "dc-warning"))

    def edit_code(self, value):
        if self.current is None:
            return
        if len(value.encode("utf-8")) <= MAX_CODE:
            self.progress.drafts[self.step["id"]] = value
            self.save_later()
        self.clear_feedback()

    def reset_editor(self):
        if self.editor is None or self.editor.value() == self.step["starter"]:
            return
        editor, step = self.editor, self.step
        parent = self.get_root()
        dialog = Gtk.MessageDialog(transient_for=parent, modal=True,
                                   text="Вернуть исходный шаблон?",
                                   secondary_text="Текущий черновик этого шага будет заменён.",
                                   buttons=Gtk.ButtonsType.NONE)
        dialog.add_button("Оставить черновик", Gtk.ResponseType.CANCEL)
        dialog.add_button("Вернуть шаблон", Gtk.ResponseType.ACCEPT)
        dialog.set_default_response(Gtk.ResponseType.CANCEL)
        def on_response(_dialog, response):
            if response == Gtk.ResponseType.ACCEPT and self.editor is editor:
                editor.set_value(step["starter"])
                editor.focus()
            dialog.close()
        dialog.connect("response", on_response)
        dialog.present()

    def focus_code(self):
        self.editor.focus()
        editor = self.editor
        editor.editor.scroll_mark_onscreen(editor.buffer.get_insert())

        # GTK scrolls both viewports after moving focus. Keep the insertion
        # line clear of the footer, including the last line of a long draft.
        def reveal_editor():
            if editor is self.editor and editor.editor.has_focus():
                ok, bounds = editor.widget.compute_bounds(self.scroll)
                if ok:
                    area = self.scroll.get_vadjustment()
                    bottom = bounds.get_y() + bounds.get_height()
                    if bottom > area.get_page_size() - 12:
                        area.set_value(area.get_value() + bottom - area.get_page_size() + 12)
            return False

        GLib.timeout_add(100, reveal_editor)

    def render_actions(self, i, j):
        wrapper = column(7, "dc-footer-inner")
        strip = row(8, "dc-actions")
        pos = self.previous(i, j)
        back = btn("Назад", (lambda: self.show_step(*pos)) if pos else self.show_index, "dc-quiet")
        strip.append(back)
        self.footer_status = label("", "dc-footer-status")
        strip.append(fill(self.footer_status))
        if self.step["kind"] != "theory":
            if self.step["kind"] == "code":
                strip.append(btn("К коду", self.focus_code, "dc-quiet"))
                self.run_button = btn("Запустить", lambda: self.submit(False), "dc-quiet")
                self.run_button.set_sensitive(self.package_ready())
                strip.append(self.run_button)
            self.check_button = btn("Проверить", lambda: self.submit(True), "dc-primary")
            self.check_button.set_sensitive(self.step["kind"] == "code" and self.package_ready())
            if self.paper and self.step["kind"] != "code":
                self.check_button.set_halign(Gtk.Align.START)
                self.answer_card.append(self.check_button)
            else:
                strip.append(self.check_button)
        self.next_button = btn("Дальше" if self.next(i, j) else "К модулям",
                               lambda: self.advance(i, j),
                               "dc-primary" if self.step["kind"] == "theory" else "dc-quiet")
        strip.append(self.next_button)
        wrapper.append(strip)
        self.footer.append(centered(wrapper))

    def previous(self, i, j):
        if j:
            return (i, j - 1)
        if i:
            return (i - 1, len(self.lessons[i - 1][2]["steps"]) - 1)
        return None

    def next(self, i, j):
        if j + 1 < len(self.lessons[i][2]["steps"]):
            return (i, j + 1)
        if i + 1 < len(self.lessons):
            return (i + 1, 0)
        return None

    def advance(self, i, j):
        if self.step["kind"] == "theory":
            self.mark_pass()
        target = self.next(i, j)
        if target:
            self.show_step(*target)
        else:
            self.show_index()

    def mark_pass(self):
        self.progress.passed.add(self.step["id"])
        self.flush_save(True)
        self.progress_label.set_label(f"{self.count()} / {self.total}")
        if not self.paper:
            self.focused_chip.set_label(f"{self.current[1] + 1:02d} ✓")
        self.focused_chip.add_css_class("dc-passed")
        if self.check_button is not None:
            self.check_button.remove_css_class("dc-primary")
            self.check_button.add_css_class("dc-quiet")
            self.check_button.set_sensitive(False)
            self.next_button.remove_css_class("dc-quiet")
            self.next_button.add_css_class("dc-primary")

    def clear_feedback(self):
        if self.check_button is not None:
            self.check_button.add_css_class("dc-primary")
            self.check_button.remove_css_class("dc-quiet")
            self.next_button.add_css_class("dc-quiet")
            self.next_button.remove_css_class("dc-primary")
            if self.step["kind"] == "code" and not self.running:
                self.check_button.set_sensitive(self.package_ready())
        if hasattr(self, "feedback"):
            self.feedback.set_visible(False)
        if self.footer_status is not None:
            self.footer_status.set_label("")

    def show_feedback(self, title, detail="", status="neutral", *, output="", cases=(), summary=""):
        clear(self.feedback)
        for name in ("ok", "bad", "neutral"):
            self.feedback.remove_css_class("dc-result-" + name)
        self.feedback.add_css_class("dc-result-" + status)
        self.feedback.append(label(title, "dc-result-title"))
        if detail:
            self.feedback.append(lesson_text(detail, "dc-result-detail"))
        for case in cases:
            self.feedback.append(label(("Пройдено: " if case["passed"] else "Не пройдено: ") + case["label"],
                                       "dc-case-ok" if case["passed"] else "dc-case-fail"))
        if output:
            self.feedback.append(readonly_output(output))
        self.feedback.set_visible(True)
        if self.paper:
            # After replacing the previous answer the label may wrap onto more lines.
            # Reserve the actual Pango height at the allocated content width.
            serial = self.serial
            def fit_detail():
                if self.serial != serial or not self.feedback.get_visible():
                    return False
                current = self.feedback.get_first_child()
                while current:
                    if isinstance(current, Gtk.Label) and current.get_width():
                        height = current.get_layout().get_pixel_size()[1]
                        current.set_size_request(-1, height + 2)
                    current = current.get_next_sibling()
                return False
            GLib.timeout_add(65, fit_detail)
        if (self.paper or self.step["kind"] == "code") and self.footer_status is not None:
            for name in ("ok", "bad", "neutral"):
                self.footer_status.remove_css_class("dc-text-" + name)
            self.footer_status.add_css_class("dc-text-" + status)
            completed = f" · {sum(case['passed'] for case in cases)} из {len(cases)} проверок" if cases else ""
            if self.step["kind"] == "code" and self.narrow:
                self.footer_status.set_label(summary.partition(":")[0] if summary else title)
            else:
                self.footer_status.set_label((summary or title) + completed)
            if self.step["kind"] != "code":
                self.feedback.grab_focus()
            # Wait for the viewport to finish its own keyboard focus scroll.
            generation = self.serial
            def scroll_to_result():
                if generation == self.serial and self.feedback.get_visible():
                    bounds_ok, bounds = self.feedback.compute_bounds(self.scroll)
                    if bounds_ok:
                        adjustment = self.scroll.get_vadjustment()
                        at = adjustment.get_value() + bounds.get_y()
                        adjustment.set_value(min(at - 8, at + bounds.get_height() + 12 - adjustment.get_page_size()))
                return False
            GLib.timeout_add(170, scroll_to_result)
        else:
            self.feedback.grab_focus()

    def evaluate_answer(self):
        kind = self.step["kind"]
        if kind in {"single", "multiple"}:
            answer = [i for i, w in enumerate(self.choice_buttons) if w.get_active()]
            if not answer:
                return
        elif kind == "match":
            if any(w.get_selected() == 0 for w in self.matching):
                return
            answer = [self.match_options[w.get_selected()] for w in self.matching]
        else:
            buffer = self.output.get_buffer()
            answer = buffer.get_text(*buffer.get_bounds(), True)
            if not answer:
                return
        good = grade_answer(self.step, answer)
        if good:
            self.mark_pass()
        if kind in {"single", "multiple"}:
            for i, widget in enumerate(self.choice_buttons):
                if i in answer:
                    widget.add_css_class("dc-choice-correct" if i in self.step["correct"] else "dc-choice-wrong")
        detail = self.step["explanation"] if good else self.step.get(
            "retry_hint", "Сверьте ответ с условием. Можно изменить его и проверить снова.")
        if kind in {"single", "multiple"} and not good:
            explanations = self.step.get("choice_feedback", {})
            detail = "\n".join(explanations[str(i)] for i in answer if str(i) in explanations) or detail
        self.show_feedback("Верно" if good else "Не совпало", detail, "ok" if good else "bad")

    def submit(self, check):
        if self.step["kind"] != "code":
            self.evaluate_answer()
            return
        if not self.package_ready() or self.running:
            return
        source = self.editor.value()
        if not source.strip() or len(source.encode("utf-8")) > MAX_CODE:
            self.show_feedback("Код не отправлен", "Введите решение объёмом до 16 КиБ.", "bad")
            return
        token = self.serial
        self.flush_save(True)
        self.running = True
        self.run_button.set_sensitive(False)
        self.check_button.set_sensitive(False)
        self.show_feedback("Проверяем решение…" if check else "Запускаем код…")
        kwargs = {"runtime": self.runtime} if self.runtime is not None else {}
        future = self.task = WORKERS.submit(run_code, source, self.step["checks"] if check else None, **kwargs)
        def finish(task):
            try:
                result = task.result()
            except Exception:
                result = {"status": "unavailable", "detail": "Исполнитель не вернул результат."}
            GLib.idle_add(self.after_run, token, source, result)
        future.add_done_callback(finish)

    def after_run(self, token, source, result):
        if token != self.serial or self.editor is None:
            return False
        self.task = None
        self.running = False
        self.run_button.set_sensitive(True)
        self.check_button.set_sensitive(True)
        if self.editor.value() != source:
            self.show_feedback("Код изменился", "Запустите проверку повторно для текущего черновика.")
            return False
        status = result["status"]
        if status == "accepted":
            self.mark_pass()
            self.show_feedback("Решение принято", self.step["explanation"], "ok", cases=result["cases"])
        elif status == "failed":
            first = next(check for check, case in zip(self.step["checks"], result["cases"]) if not case["passed"])
            detail = "\n".join(part for part in (result["detail"], first.get("feedback")) if part)
            self.show_feedback("Решение пока не принято", detail, "bad",
                               cases=result["cases"], output=result["comparison"])
        elif status == "ran":
            self.show_feedback("Вывод программы", "" if result.get("output") else "Программа ничего не напечатала.",
                               output=result.get("output", ""))
        else:
            detail = result.get("detail", "")
            trace = detail if "\n" in detail else result.get("output", "")
            line = detail.strip().splitlines()[-1] if detail.strip() else ""
            short = line if len(line) <= 135 else line[:132] + "…"
            explanation = self.step.get("error_feedback", {}).get(line.partition(":")[0], "")
            message = "\n".join(part for part in (explanation, "" if trace == detail else detail) if part)
            self.show_feedback("Выполнение остановлено", message, "bad",
                               output=trace, summary=short)
        return False


def install_course_styles():
    provider = Gtk.CssProvider()
    provider.load_from_path(str(Path(__file__).with_name("dataclasses_course.css")))
    Gtk.StyleContext.add_provider_for_display(Gdk.Display.get_default(), provider, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION + 2)
