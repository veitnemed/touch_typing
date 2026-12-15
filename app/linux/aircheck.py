"""An interactive historical chronicle and optional WGN recording exercise."""
import bisect
import time
from pathlib import Path

import cairo
from air_source import AirArchive, archive_path, chronicle

from gi.repository import Gdk, GdkPixbuf, Gio, GLib, Graphene, Gsk, Gtk, Pango

from practice_widgets import ReferenceCanvas
from studio_widgets import add, bind_name, box, button, expand, row, text
from ui_scale import UiScale


def timecode(ms):
    ms = max(0, int(ms))
    return f"{ms // 60000:02d}:{(ms // 1000) % 60:02d}.{ms % 1000:03d}"


class ChronicleColumnLayout(Gtk.LayoutManager):
    """Keep the article readable while the viewport and sources resize."""
    def do_measure(self, widget, orientation, for_size):
        child = widget.get_first_child()
        if orientation == Gtk.Orientation.HORIZONTAL:
            minimum, natural, _, _ = child.measure(orientation, -1)
            return min(minimum, widget.max_width), min(max(minimum, natural), widget.max_width), -1, -1
        width = widget.max_width if for_size < 0 else min(widget.max_width, for_size)
        minimum, natural, _, _ = child.measure(orientation, width)
        return minimum, natural, -1, -1

    def do_allocate(self, widget, width, height, baseline):
        child = widget.get_first_child()
        column = min(widget.max_width, width)
        minimum, natural, _, _ = child.measure(Gtk.Orientation.VERTICAL, column)
        x = max(0, (width-column)/2) if widget.centered else 0
        transform = Gsk.Transform.new().translate(Graphene.Point().init(x, 0))
        child.allocate(column, max(minimum, natural), -1, transform)


class ChronicleColumn(Gtk.Widget):
    def __init__(self, child, max_width=1040, centered=True):
        super().__init__()
        self.max_width, self.centered = max_width, centered
        self.set_layout_manager(ChronicleColumnLayout())
        child.set_parent(self)

    def do_snapshot(self, snapshot):
        child = self.get_first_child()
        if child: self.snapshot_child(child, snapshot)


class ChronicleCoverLayout(Gtk.LayoutManager):
    def do_measure(self, widget, orientation, for_size):
        size = 320 if orientation == Gtk.Orientation.HORIZONTAL else 240
        return size, size, -1, -1

    def do_allocate(self, widget, width, height, baseline):
        widget.get_first_child().allocate(width, height, -1, None)


class ChronicleCover(Gtk.Widget):
    def __init__(self, picture):
        super().__init__()
        self.set_layout_manager(ChronicleCoverLayout())
        self.set_halign(Gtk.Align.START)
        picture.set_parent(self)

    def do_snapshot(self, snapshot):
        child = self.get_first_child()
        if child: self.snapshot_child(child, snapshot)


class ChronicleHeroLayout(Gtk.LayoutManager):
    def do_measure(self, widget, orientation, for_size):
        story = widget.get_first_child(); cover = story.get_next_sibling()
        if orientation == Gtk.Orientation.HORIZONTAL:
            return 320, 1040, -1, -1
        width = 1040 if for_size < 0 else for_size
        side = cover.get_visible() and width >= 880
        text_width = max(1, width - 352) if side else width
        minimum, natural, _, _ = story.measure(Gtk.Orientation.VERTICAL, text_width)
        picture_height = 240 if cover.get_visible() else 0
        height = max(natural, picture_height) if side else natural + (18 + picture_height if picture_height else 0)
        return height, height, -1, -1

    def do_allocate(self, widget, width, height, baseline):
        story = widget.get_first_child(); cover = story.get_next_sibling()
        side = cover.get_visible() and width >= 880
        text_width = max(1, width - 352) if side else width
        minimum, natural, _, _ = story.measure(Gtk.Orientation.VERTICAL, text_width)
        story.allocate(text_width, max(minimum, natural), -1, None)
        if cover.get_visible():
            x, y = (width-320, 0) if side else (0, max(minimum, natural)+18)
            transform = Gsk.Transform.new().translate(Graphene.Point().init(x, y))
            cover.allocate(min(320, width), 240, -1, transform)


class ChronicleHero(Gtk.Widget):
    def __init__(self, story, cover):
        super().__init__()
        self.set_layout_manager(ChronicleHeroLayout())
        story.set_parent(self); cover.set_parent(self)

    def do_snapshot(self, snapshot):
        child = self.get_first_child()
        while child:
            self.snapshot_child(child, snapshot)
            child = child.get_next_sibling()


class ChronicleSources(Gtk.Button):
    """A keyboard-accessible disclosure with a stable focus target."""
    def __init__(self, count, contents):
        super().__init__()
        self.count, self.contents, self.expanded = count, contents, False
        self.add_css_class("chronicle-sources-toggle")
        self.set_halign(Gtk.Align.START)
        contents.set_visible(False)
        self.set_expanded(False)
        self.connect("clicked", lambda *_: self.set_expanded(not self.expanded))

    def get_expanded(self):
        return self.expanded

    def set_expanded(self, expanded):
        self.expanded = bool(expanded)
        self.contents.set_visible(self.expanded)
        self.set_label(("▾" if self.expanded else "▸") + f" Источники · {self.count}")


class SignalGraph(ReferenceCanvas):
    def __init__(self, owner):
        super().__init__(self.draw_graph, 68)
        self.owner = owner
        self.plot_key = None
        self.plot = None
        self.set_size_request(-1, 68)
        self.set_can_target(True)
        self.set_focusable(True)
        self.add_css_class("aircheck-timeline")
        bind_name(self, "Шкала записи WGN. Стрелки меняют кадр, пробел включает воспроизведение")
        self.set_hexpand(True)
        click = Gtk.GestureClick.new()
        click.connect("pressed", self.seek)
        self.add_controller(click)
        self.set_tooltip_text("Нажмите на шкалу, чтобы перейти к кадру")

    def refresh(self):
        self.cached_key = None
        self.queue_draw()

    def seek(self, _gesture, _count, x, _y):
        width = self.get_width()
        if width > 1 and self.owner.archive:
            frame = round(max(0, min(1, x / (width - 1))) * (self.owner.archive.count - 1))
            self.grab_focus()
            self.owner.seek(frame)

    def draw_graph(self, _area, cr, width, height):
        data = self.owner.archive
        if not data or width < 2 or height < 2:
            return
        key = (width, height, id(data))
        if self.plot_key != key:
            surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, width, height)
            plot = cairo.Context(surface)
            plot.set_source_rgb(.055, .075, .105); plot.paint()
            plot.set_source_rgb(.19, .23, .29)
            plot.set_line_width(1)
            plot.move_to(0, height / 2); plot.line_to(width, height / 2); plot.stroke()
            # Max-pooled columns retain short peaks when a long recording is small.
            for values, color, center in ((data.luma, (.91, .68, .39), height * .27),
                                          (data.audio, (.42, .65, .84), height * .74)):
                plot.set_source_rgba(*color, .86)
                plot.set_line_width(1)
                columns = min(int(width), data.count)
                for x in range(columns):
                    start = x * data.count // columns
                    end = max(start + 1, (x + 1) * data.count // columns)
                    level = max(values[start:end]) / 255
                    px = x * (width - 1) / max(1, columns - 1)
                    amplitude = level * height * .20
                    plot.move_to(px, center - amplitude); plot.line_to(px, center + amplitude)
                plot.stroke()
            self.plot_key, self.plot = key, surface
        cr.set_source_surface(self.plot, 0, 0)
        cr.paint()
        for lesson in data.lessons[:self.owner.step]:
            x = lesson["frame"] * (width - 1) / max(1, data.count - 1)
            cr.set_source_rgba(.54, .82, .67, .8)
            cr.set_line_width(1); cr.move_to(x, 0); cr.line_to(x, height); cr.stroke()
        x = self.owner.frame * (width - 1) / max(1, data.count - 1)
        cr.set_source_rgb(.94, .94, .98)
        cr.set_line_width(2); cr.move_to(x, 0); cr.line_to(x, height); cr.stroke()


class AircheckWindow(Gtk.Window):
    def __init__(self, parent, path=None):
        super().__init__(title="Эфирная копия · WGN 09", transient_for=parent, modal=True)
        self.add_css_class("aircheck-window")
        self.set_default_size(1280, 800)
        self.archive = None
        self.sound = None
        self.frame = 0
        self.step = 0
        self.misses = 0
        self.timer = 0
        self.playing = False
        self.audio_warned = False
        self.started_at = 0
        self.started_ms = 0
        self.closed = False
        self.entries = []
        self.entry_index = 0
        self.view_name = "chronicle"
        self.return_target = None
        self.held_actions = set()
        self.archive_file = Path(path or archive_path())
        self.css_provider = Gtk.CssProvider()
        css_path = Path(__file__).with_name("aircheck.css")
        if css_path.is_file():
            self.css_provider.load_from_path(str(css_path))
            Gtk.StyleContext.add_provider_for_display(self.get_display(), self.css_provider,
                                                      Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION + 1)
        self.picture = Gtk.Picture()
        self.picture.set_content_fit(Gtk.ContentFit.CONTAIN)
        self.picture.set_can_shrink(True)
        self.picture.set_hexpand(True)
        self.picture.set_vexpand(True)
        self.picture.add_css_class("aircheck-picture")
        monitor = Gtk.AspectFrame.new(.5, .5, 4 / 3, False)
        monitor.set_child(self.picture)
        monitor.set_hexpand(True); monitor.set_vexpand(True)
        monitor.set_size_request(320, 240)
        self.clock = text("00:00.000", "aircheck-time")
        self.frame_label = text("КАДР  0 / 0", "aircheck-micro")
        self.graph = SignalGraph(self)
        legend = add(row(14), text("●  ЯРКОСТЬ", "aircheck-luma"), text("●  ЗВУК", "aircheck-audio"),
                     expand(text("Нажмите на шкалу для перехода", "aircheck-micro")))
        self.play_button = button("▶  Воспроизвести  ·  Space", self.toggle, "aircheck-primary")
        self.back_button = button("‹  Кадр", lambda: self.seek(self.frame - 1), "aircheck-control")
        self.next_button = button("Кадр  ›", lambda: self.seek(self.frame + 1), "aircheck-control")
        controls = add(row(7), self.play_button, self.back_button, self.next_button)
        self.audio_notice = text("", "aircheck-feedback", wrap=True)
        self.audio_notice.set_visible(False)
        left = add(box(Gtk.Orientation.VERTICAL, 7, "aircheck-left"),
                   expand(monitor, True), add(row(12), self.clock, expand(self.frame_label)), self.graph, legend, controls, self.audio_notice)
        left.set_hexpand(True); left.set_vexpand(True)

        self.progress = text("", "aircheck-kicker")
        self.heading = text("", "aircheck-title", wrap=True)
        self.task = text("", "aircheck-task", wrap=True)
        self.task.set_max_width_chars(32)
        self.feedback = text("", "aircheck-feedback", wrap=True)
        self.feedback.set_max_width_chars(32)
        self.feedback.set_selectable(False)
        self.confirm_button = button("Отметить кадр  ·  Enter", self.mark, "aircheck-primary")
        self.confirm_button.set_hexpand(True)
        self.reset_button = button("Повторить", self.reset, "aircheck-control")
        helptext = text("← →  кадр   ·   Shift + ← →  30 кадров\nHome / End  начало / конец\nSpace  воспроизвести / пауза", "aircheck-help", wrap=True)
        lesson_content = add(box(Gtk.Orientation.VERTICAL, 11), self.progress, self.heading, self.task,
                             self.feedback, self.confirm_button, self.reset_button, helptext)
        self.exercise = Gtk.Expander(label="Задание по записи · необязательно")
        self.exercise.set_child(lesson_content)
        self.record_about = add(box(Gtk.Orientation.VERTICAL, 9),
                                text("Чикаго · 22 ноября 1987", "aircheck-kicker", wrap=True),
                                text("Запись WGN-TV, канал 9", "aircheck-task", wrap=True),
                                text("Копия с VHS. Время на шкале отсчитывается от начала файла.", "aircheck-help", wrap=True),
                                text("← →  кадр  ·  Space  воспроизвести\nEnter  открыть задание", "aircheck-help", wrap=True))
        self.exercise.connect("notify::expanded", lambda *_: self.record_about.set_visible(not self.exercise.get_expanded()))
        side = add(box(Gtk.Orientation.VERTICAL, 11, "aircheck-side"), self.exercise, self.record_about,
                   text("Источник: Wikimedia Commons / FuzzyMemories.TV", "aircheck-help", wrap=True))
        side.set_size_request(265, -1)
        side.set_valign(Gtk.Align.FILL)
        self.note_picture = None
        self.chapters = []
        self.article = box(Gtk.Orientation.VERTICAL, 0, "chronicle-copy")
        self.article_scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER)
        self.article_scroll.set_child(ChronicleColumn(self.article))
        self.article_scroll.set_focusable(True)
        manual_scroll = Gtk.EventControllerScroll.new(Gtk.EventControllerScrollFlags.VERTICAL)
        manual_scroll.set_propagation_phase(Gtk.PropagationPhase.CAPTURE)
        manual_scroll.connect("scroll", self.on_article_scroll)
        self.article_scroll.add_controller(manual_scroll)
        self.article_scroll.set_vexpand(True)
        self.article_scroll.set_propagate_natural_height(False)
        chronicle = add(box(Gtk.Orientation.VERTICAL, 0, "chronicle-body-layout"), self.article_scroll)
        chronicle.set_vexpand(True)
        record = add(row(18, "aircheck-body"), left, side)
        record.set_vexpand(True)
        self.pages = Gtk.Stack()
        self.pages.add_named(chronicle, "chronicle")
        self.pages.add_named(record, "record")
        self.pages.set_vexpand(True)
        self.chronicle_tab = button("Хроника", lambda: self.show_view("chronicle"), "chronicle-tab")
        self.record_tab = button("Запись WGN", lambda: self.show_view("record"), "chronicle-tab")
        self.close_button = button("Закрыть  ·  Esc", self.close, "aircheck-control")
        top = add(row(10, "aircheck-top"), text("Архив · 1987", "aircheck-window-title"),
                  self.chronicle_tab, self.record_tab, expand(box()), self.close_button)
        root = add(box(Gtk.Orientation.VERTICAL, 0), top, self.pages)
        scaled = UiScale(root, persistent=False)
        application = parent.get_application() if parent else None
        if application is not None and hasattr(application, "ui_scale"):
            scaled.set_percent(application.ui_scale.percent)
        self.set_child(scaled)
        root.set_focusable(True)
        self.set_focus(root)
        keys = Gtk.EventControllerKey.new()
        keys.set_propagation_phase(Gtk.PropagationPhase.CAPTURE)
        keys.connect("key-pressed", self.key_pressed)
        keys.connect("key-released", self.key_released)
        self.add_controller(keys)
        self.connect("close-request", self.on_close)
        self.connect("destroy", self.on_close)
        self.connect("notify::is-active", self.on_active)
        try:
            self.archive = AirArchive(self.archive_file)
            from air_audio import AirAudio
            self.sound = AirAudio(self.archive.wave)
            self.archive.wave = b""
            if not self.update_frame():
                raise ValueError("Не удалось открыть первый кадр")
            self.update_lesson()
        except Exception as exc:
            if self.sound:
                self.sound.close(); self.sound = None
            if self.archive:
                self.archive.close(); self.archive = None
            self.heading.set_label("Запись недоступна")
            self.task.set_label("Не удалось открыть архив WGN. Проверьте файлы приложения.")
            self.feedback.set_label(str(exc))
            self.progress.set_label("АРХИВ")
            self.exercise.set_expanded(True)
            self.graph.set_focusable(False)
            for control in (self.play_button, self.back_button, self.next_button, self.confirm_button, self.reset_button):
                control.set_sensitive(False)
        self.load_chronicle()
        self.show_view("chronicle")

    def load_chronicle(self):
        self.entries = chronicle(self.archive_file.parent / "chronicle.json")
        self.chapters = []
        if not self.entries:
            heading = text("Хроника недоступна", "chronicle-title", wrap=True)
            self.empty_title = heading
            body = text("Исторические заметки не найдены. Запись WGN можно открыть отдельно.", "chronicle-body", wrap=True)
            self.article.append(ChronicleColumn(add(box(Gtk.Orientation.VERTICAL, 14), heading, body), 680, False))
            return
        for index, item in enumerate(self.entries):
            section = box(Gtk.Orientation.VERTICAL, 16, "chronicle-section")
            when = text("  ·  ".join(str(item.get(k) or "") for k in ("when", "place", "status") if item.get(k)), "chronicle-when", wrap=True)
            title = text(str(item.get("title") or ""), "chronicle-title", wrap=True)
            heading = add(box(Gtk.Orientation.VERTICAL, 0, "chronicle-heading-focus"), title)
            heading.set_focusable(True)
            self.watch_article_focus(heading)
            body = text(str(item.get("body") or ""), "chronicle-body", wrap=True)
            body.set_width_chars(1); body.set_max_width_chars(72)
            story = add(box(Gtk.Orientation.VERTICAL, 13), when, heading, body)
            frame = item.get("frame")
            has_frame = type(frame) is int and self.archive and 0 <= frame < self.archive.count
            cover = item.get("cover")
            picture = Gtk.Picture()
            picture.set_content_fit(Gtk.ContentFit.CONTAIN); picture.set_can_shrink(True)
            picture.add_css_class("chronicle-picture")
            picture.set_visible(False)
            cover_widget = ChronicleCover(picture)
            cover_widget.set_visible(False)
            if type(cover) is int and self.archive and 0 <= cover < self.archive.count:
                try:
                    stream = Gio.MemoryInputStream.new_from_bytes(GLib.Bytes.new(self.archive.frame(cover)))
                    preview = GdkPixbuf.Pixbuf.new_from_stream_at_scale(stream, 320, 240, True, None)
                    picture.set_paintable(Gdk.Texture.new_for_pixbuf(preview))
                    picture.set_visible(True); cover_widget.set_visible(True)
                except (OSError, KeyError, GLib.Error, ValueError):
                    pass
            if picture.get_visible():
                section.append(ChronicleHero(story, cover_widget))
                self.note_picture = picture
            else:
                section.append(ChronicleColumn(story, 680, False))
            controls = box(Gtk.Orientation.VERTICAL, 12)
            open_frame = None
            if has_frame:
                open_frame = button("Посмотреть в записи →", lambda value=frame: self.open_reference_frame(value), "chronicle-action")
                open_frame.set_halign(Gtk.Align.START)
                self.watch_article_focus(open_frame)
                controls.append(open_frame)
            source_list = box(Gtk.Orientation.VERTICAL, 16, "chronicle-sources")
            sources = ChronicleSources(len(item.get("references") or []), source_list)
            self.watch_article_focus(sources)
            references = self.build_references(item.get("references") or [], source_list)
            sources.set_visible(bool(references))
            controls.append(sources)
            controls.append(source_list)
            if picture.get_visible(): story.append(controls)
            else: section.append(ChronicleColumn(controls, 680, False))
            self.article.append(section)
            self.chapters.append({"item": item, "title": title, "focus": heading, "when": when, "body": body,
                                  "picture": picture, "cover": cover_widget, "open": open_frame,
                                  "sources": sources, "references": references, "section": section})

    def select_note(self, index):
        if not self.chapters: return
        self.entry_index = max(0, min(len(self.chapters)-1, index))
        heading = self.chapters[self.entry_index]["focus"]
        heading.grab_focus()
        def reveal():
            if self.get_focus() is not heading: return GLib.SOURCE_REMOVE
            ok, rect = heading.compute_bounds(self.article)
            if ok:
                adj = self.article_scroll.get_vadjustment()
                adj.set_value(max(adj.get_lower(), min(rect.get_y()-15, adj.get_upper()-adj.get_page_size())))
            return GLib.SOURCE_REMOVE
        GLib.idle_add(reveal)

    def current_chapter(self):
        focused = self.get_focus()
        for index, chapter in enumerate(self.chapters):
            if focused is chapter["focus"]: return index
        position = self.article_scroll.get_vadjustment().get_value() + 40
        selected = 0
        for index, chapter in enumerate(self.chapters):
            ok, rect = chapter["title"].compute_bounds(self.article)
            if ok and rect.get_y() <= position: selected = index
        return selected

    def build_references(self, references, source_list):
        result = []
        for ref in references:
            source = box(Gtk.Orientation.VERTICAL, 6, "chronicle-source-item")
            status = str(ref.get("status") or "")
            if status: source.append(text(status, "chronicle-source-status", wrap=True))
            source_name = text(str(ref.get("source") or ""), "chronicle-source-name", wrap=True)
            source_name.set_width_chars(1); source_name.set_max_width_chars(68)
            source.append(source_name)
            if ref.get("note"):
                note = text(str(ref["note"]), "chronicle-source-note", wrap=True)
                note.set_width_chars(1); note.set_max_width_chars(68)
                source.append(note)
            actions = row(10)
            copy_button = None
            confirmation = text("", "chronicle-source-note")
            confirmation.set_visible(False)
            if ref.get("url"):
                copy_button = button("Скопировать адрес", lambda _b=None, url=ref["url"], status=confirmation: self.copy_reference(url, status), "chronicle-reference-action")
                actions.append(copy_button)
            frame = ref.get("frame")
            frame_button = None
            if type(frame) is int and self.archive and 0 <= frame < self.archive.count:
                frame_button = button("К кадру записи →", lambda _b=None, value=frame: self.open_reference_frame(value), "chronicle-reference-action")
                actions.append(frame_button)
            if copy_button: actions.append(confirmation)
            for control in (copy_button, frame_button):
                if control: self.watch_article_focus(control)
            if copy_button or frame_button: source.append(actions)
            result.append({"copy": copy_button, "frame": frame_button, "data": ref, "confirmation": confirmation})
            source_list.append(source)
        return result

    def on_article_scroll(self, _controller, _dx, dy):
        if dy and self.view_name == "chronicle": self.article_scroll.grab_focus()
        return False

    def watch_article_focus(self, widget):
        focus = Gtk.EventControllerFocus.new()
        def entered(*_):
            GLib.idle_add(self.reveal_article_focus, widget)
            GLib.timeout_add(60, self.reveal_article_focus, widget)
        focus.connect("enter", entered)
        widget.add_controller(focus)

    def reveal_article_focus(self, widget):
        if self.view_name != "chronicle" or not widget.get_mapped() or self.get_focus() is not widget:
            return GLib.SOURCE_REMOVE
        ok, rect = widget.compute_bounds(self.article_scroll)
        if ok:
            adj = self.article_scroll.get_vadjustment()
            top, bottom = rect.get_y(), rect.get_y()+rect.get_height()
            value, height = adj.get_value(), self.article_scroll.get_height()
            if top < 12: value += top-12
            elif bottom > height-12: value += bottom-height+12
            adj.set_value(max(adj.get_lower(), min(value, adj.get_upper()-adj.get_page_size())))
        return GLib.SOURCE_REMOVE

    def copy_reference(self, url, confirmation):
        self.get_display().get_clipboard().set(url)
        confirmation.set_label("Адрес скопирован")
        confirmation.set_visible(True)

    def show_view(self, name):
        if name != "record": self.pause()
        previous = self.view_name
        self.view_name = name
        self.pages.set_visible_child_name(name)
        linked = name == "record" and self.return_target is not None
        self.chronicle_tab.set_label("← К заметке  ·  Esc" if linked else "Хроника")
        self.close_button.set_label("Закрыть" if linked else "Закрыть  ·  Esc")
        if name == "record" and self.archive:
            self.graph.grab_focus()
        for control, selected in ((self.chronicle_tab, name == "chronicle"), (self.record_tab, name == "record")):
            if selected: control.add_css_class("active")
            else: control.remove_css_class("active")
        if previous == "record" and name == "chronicle":
            target = self.return_target or self.chronicle_tab
            self.return_target = None
            GLib.idle_add(lambda: (target.grab_focus(), GLib.SOURCE_REMOVE)[1])

    def open_reference_frame(self, frame):
        self.return_target = self.get_focus()
        self.seek(frame)
        self.show_view("record")

    def update_frame(self):
        if not self.archive:
            return
        try:
            image = self.archive.frame(self.frame)
            self.picture.set_paintable(Gdk.Texture.new_from_bytes(GLib.Bytes.new(image)))
        except (OSError, KeyError, GLib.Error, ValueError):
            self.pause()
            self.feedback.set_label("Не удалось прочитать кадр записи.")
            self.frame = getattr(self, "last_frame", 0)
            return False
        self.last_frame = self.frame
        self.clock.set_label(timecode(self.archive.times[self.frame]))
        self.frame_label.set_label(f"КАДР  {self.frame:04d} / {self.archive.count - 1:04d}")
        self.graph.refresh()
        return True

    def update_lesson(self):
        if not self.archive:
            return
        finished = self.step >= len(self.archive.lessons)
        self.progress.set_label("ГОТОВО  ·  3 / 3" if finished else f"МЕТКА  {self.step + 1} / 3")
        self.heading.set_label("Эфирная копия готова" if finished else self.archive.lessons[self.step].get("title", "Найдите кадр"))
        if finished:
            self.task.set_label("IN  0287   →   OUT  0783\n496 кадров  ·  16,55 с")
            recap = self.archive.index.get("recap") or "Все три метки найдены. Можно пересмотреть запись."
            if "496" in recap and "16,55" in recap and ". " in recap:
                recap = recap.split(". ", 1)[1]
            self.feedback.set_label(recap)
        else:
            self.task.set_label(self.archive.lessons[self.step].get("task", "Найдите нужный кадр."))
            self.feedback.set_label("Запись начинается с чёрного кадра — это часть оригинала." if self.step == 0 else "")
        self.confirm_button.set_visible(not finished)
        self.reset_button.set_visible(finished)
        self.graph.refresh()

    def seek(self, frame):
        if not self.archive:
            return
        self.pause()
        frame = max(0, min(self.archive.count - 1, int(frame)))
        if frame != self.frame:
            self.frame = frame
            self.update_frame()

    def toggle(self):
        if not self.archive:
            return
        if self.playing:
            self.pause()
            return
        if self.frame >= self.archive.count - 1:
            self.frame = 0
            if not self.update_frame():
                return
        self.playing = True
        self.started_ms = self.archive.times[self.frame] if self.frame else 0
        self.started_at = time.monotonic()
        self.play_button.set_label("❚❚  Пауза  ·  Space")
        if not self.sound.play(self.started_ms):
            self.warn_audio()
        self.timer = GLib.timeout_add(16, self.tick)

    def warn_audio(self):
        if not self.audio_warned:
            self.audio_warned = True
            self.audio_notice.set_label("Звук недоступен. Уровни видны на шкале.")
            self.audio_notice.set_visible(True)

    def tick(self):
        if self.sound and self.sound.failed:
            self.warn_audio()
        if not self.playing or not self.archive:
            self.timer = 0
            return GLib.SOURCE_REMOVE
        elapsed = self.started_ms + int((time.monotonic() - self.started_at) * 1000)
        number = min(self.archive.count - 1, max(0, bisect.bisect_right(self.archive.times, elapsed) - 1))
        if number != self.frame:
            self.frame = number
            if not self.update_frame():
                return GLib.SOURCE_REMOVE
        duration = self.archive.index.get("durationMs", self.archive.times[-1])
        if elapsed >= duration:
            self.timer = 0
            self.pause()
            return GLib.SOURCE_REMOVE
        return GLib.SOURCE_CONTINUE

    def pause(self):
        self.playing = False
        if self.timer:
            GLib.source_remove(self.timer)
            self.timer = 0
        if self.sound:
            self.sound.stop()
        self.play_button.set_label("▶  Воспроизвести  ·  Space")

    def mark(self):
        if not self.archive or not self.exercise.get_expanded() or self.step >= len(self.archive.lessons):
            return
        self.pause()
        lesson = self.archive.lessons[self.step]
        target = lesson["frame"]
        if self.frame != target:
            self.misses += 1
            direction = "Этот кадр раньше. Попробуйте позже." if self.frame < target else "Этот кадр позже. Попробуйте раньше."
            if self.misses >= 2:
                direction += " Выберите место на графике и уточните стрелками."
            self.feedback.set_label(direction)
            return
        note = str(lesson.get("note") or "Кадр отмечен.")
        self.step += 1
        self.misses = 0
        self.update_lesson()
        if self.step < len(self.archive.lessons):
            self.feedback.set_label("✓  " + note)

    def reset(self):
        self.pause()
        self.step = self.misses = 0
        self.frame = 0
        self.update_frame()
        self.update_lesson()

    def key_released(self, _controller, _keyval, keycode, _state):
        self.held_actions.discard(keycode)

    def key_pressed(self, _controller, keyval, keycode, state):
        name = Gdk.keyval_name(keyval)
        if name in ("Return", "KP_Enter", "space", "Escape"):
            if keycode in self.held_actions:
                return True
            self.held_actions.add(keycode)
        if name == "Escape":
            if self.view_name == "record" and self.return_target is not None: self.show_view("chronicle")
            else: self.close()
            return True
        if self.view_name == "chronicle":
            if name in ("Left", "Right") and self.chapters:
                self.select_note(self.current_chapter() + (-1 if name == "Left" else 1))
                return True
            if name in ("Page_Down", "Page_Up", "Next", "Prior", "Up", "Down"):
                self.article_scroll.grab_focus()
                adj = self.article_scroll.get_vadjustment()
                direction = 1 if name in ("Page_Down", "Next", "Down") else -1
                distance = 48 if name in ("Up", "Down") else adj.get_page_size()*.8
                adj.set_value(max(adj.get_lower(), min(adj.get_value()+direction*distance, adj.get_upper()-adj.get_page_size())))
                return True
            return False
        if name in ("space", "Left", "Right", "Home", "End", "Return", "KP_Enter") and self.archive:
            focused = self.get_focus()
            if name in ("Return", "KP_Enter", "space"):
                # Tab must keep native button and expander activation intact.
                if isinstance(focused, (Gtk.Button, Gtk.Expander)) and focused is not self.confirm_button:
                    return False
                if name == "space":
                    self.toggle()
                elif not self.exercise.get_expanded():
                    self.exercise.set_expanded(True)
                else:
                    self.mark()
            else:
                self.graph.grab_focus()
                if name == "Home": self.seek(0)
                elif name == "End": self.seek(self.archive.count - 1)
                else:
                    distance = 30 if state & Gdk.ModifierType.SHIFT_MASK else 1
                    self.seek(self.frame + (-distance if name == "Left" else distance))
            return True
        return False

    def on_active(self, *_):
        if not self.get_property("is-active"):
            self.held_actions.clear()
            if self.playing:
                self.pause()

    def on_close(self, *_):
        if not self.closed:
            self.closed = True
            self.pause()
            if self.sound:
                self.sound.close(); self.sound = None
            if self.archive:
                self.archive.close(); self.archive = None
            self.picture.set_paintable(None)
            if self.note_picture: self.note_picture.set_paintable(None)
            Gtk.StyleContext.remove_provider_for_display(self.get_display(), self.css_provider)
            self.graph.plot = None
            self.graph.plot_key = None
            self.graph.cached_texture = None
            self.graph.cached_key = None
        return False
