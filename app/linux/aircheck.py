"""An interactive historical chronicle and optional WGN recording exercise."""
import bisect
import time
from pathlib import Path

import cairo
from air_source import AirArchive, archive_path, chronicle

from gi.repository import Gdk, GLib, Gtk, Pango

from practice_widgets import ReferenceCanvas
from studio_widgets import add, box, button, expand, row, text
from ui_scale import UiScale


def timecode(ms):
    ms = max(0, int(ms))
    return f"{ms // 60000:02d}:{(ms // 1000) % 60:02d}.{ms % 1000:03d}"


class SignalGraph(ReferenceCanvas):
    def __init__(self, owner):
        super().__init__(self.draw_graph, 68)
        self.owner = owner
        self.plot_key = None
        self.plot = None
        self.set_size_request(-1, 68)
        self.set_can_target(True)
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
                                text("← → — кадр  ·  Space — воспроизвести", "aircheck-help", wrap=True))
        self.exercise.connect("notify::expanded", lambda *_: self.record_about.set_visible(not self.exercise.get_expanded()))
        side = add(box(Gtk.Orientation.VERTICAL, 11, "aircheck-side"), self.exercise, self.record_about,
                   text("Источник: Wikimedia Commons / FuzzyMemories.TV", "aircheck-help", wrap=True))
        side.set_size_request(265, -1)
        side.set_valign(Gtk.Align.FILL)
        self.note_when = text("", "chronicle-when")
        self.note_title = text("", "chronicle-title", wrap=True)
        self.note_body = text("", "chronicle-body", wrap=True)
        self.note_body.set_max_width_chars(48)
        self.note_source = text("", "chronicle-source", wrap=True)
        self.note_url = Gtk.Entry()
        self.note_url.set_editable(False)
        self.note_url.set_hexpand(True)
        self.note_url.add_css_class("chronicle-url")
        self.note_picture = Gtk.Picture()
        self.note_picture.set_content_fit(Gtk.ContentFit.CONTAIN)
        self.note_picture.set_can_shrink(True)
        self.note_picture.set_hexpand(True); self.note_picture.set_vexpand(True)
        self.note_picture.add_css_class("chronicle-picture")
        self.aside_label = text("", "chronicle-document-kicker", wrap=True)
        self.aside_headline = text("", "chronicle-document-year", wrap=True)
        self.aside_caption = text("", "chronicle-document-caption", wrap=True)
        self.aside_link = button("", self.open_related, "chronicle-related")
        self.aside_link.set_halign(Gtk.Align.START)
        self.document = add(box(Gtk.Orientation.VERTICAL, 12, "chronicle-document"),
                            self.aside_label, self.aside_headline, self.aside_caption, self.aside_link)
        self.document.set_valign(Gtk.Align.CENTER)
        self.preview = Gtk.Stack()
        self.preview.set_transition_type(Gtk.StackTransitionType.NONE)
        self.preview.add_named(self.note_picture, "frame")
        self.preview.add_named(self.document, "document")
        self.preview.set_hexpand(True); self.preview.set_vexpand(True)
        self.open_frame = button("Открыть кадр записи  →", self.open_note_frame, "chronicle-action")
        self.note_index = text("", "chronicle-index")
        self.previous_note = button("←", lambda: self.select_note(self.entry_index - 1), "chronicle-nav")
        self.next_note = button("→", lambda: self.select_note(self.entry_index + 1), "chronicle-nav")
        nav = add(row(10), self.previous_note, self.note_index, self.next_note)
        copy = add(box(Gtk.Orientation.VERTICAL, 12, "chronicle-copy"), self.note_when, self.note_title,
                   self.note_body, self.note_source, self.note_url, self.open_frame, expand(box(), True), nav)
        copy.set_hexpand(True); copy.set_vexpand(True)
        chronicle = add(row(20, "chronicle-body-layout"), copy, self.preview)
        chronicle.set_vexpand(True)
        record = add(row(18, "aircheck-body"), left, side)
        record.set_vexpand(True)
        self.pages = Gtk.Stack()
        self.pages.add_named(chronicle, "chronicle")
        self.pages.add_named(record, "record")
        self.pages.set_vexpand(True)
        self.chronicle_tab = button("Хроника", lambda: self.show_view("chronicle"), "chronicle-tab")
        self.record_tab = button("Запись WGN", lambda: self.show_view("record"), "chronicle-tab")
        close_button = button("Закрыть  ·  Esc", self.close, "aircheck-control")
        top = add(row(10, "aircheck-top"), text("Архив · 1987", "aircheck-window-title"),
                  self.chronicle_tab, self.record_tab, expand(box()), close_button)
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
            if self.archive:
                self.archive.close(); self.archive = None
            self.heading.set_label("Запись недоступна")
            self.task.set_label("Не удалось открыть архив WGN. Проверьте файлы приложения.")
            self.feedback.set_label(str(exc))
            self.progress.set_label("АРХИВ")
            for control in (self.play_button, self.back_button, self.next_button, self.confirm_button, self.reset_button):
                control.set_sensitive(False)
        self.load_chronicle()
        self.show_view("chronicle")

    def load_chronicle(self):
        self.entries = chronicle(self.archive_file.parent / "chronicle.json")
        self.select_note(0)

    def select_note(self, index):
        if not self.entries:
            self.note_when.set_label("АРХИВ · 1987")
            self.note_title.set_label("Хроника недоступна")
            self.note_body.set_label("Исторические заметки не найдены. Запись WGN можно открыть отдельно.")
            self.note_source.set_label(""); self.note_url.set_visible(False)
            self.open_frame.set_visible(False); self.note_index.set_label("")
            self.previous_note.set_sensitive(False); self.next_note.set_sensitive(False)
            self.preview.set_visible_child_name("document")
            return
        self.entry_index = max(0, min(len(self.entries) - 1, index))
        item = self.entries[self.entry_index]
        self.note_when.set_label("  ·  ".join(str(item.get(k) or "") for k in ("when", "place", "status") if item.get(k)))
        self.note_title.set_label(str(item.get("title") or ""))
        self.note_body.set_label(str(item.get("body") or ""))
        self.note_source.set_label("Источник: " + str(item.get("source") or ""))
        self.note_url.set_text(str(item.get("url") or "")); self.note_url.set_visible(bool(item.get("url")))
        self.note_index.set_label(f"{self.entry_index + 1} / {len(self.entries)}")
        self.previous_note.set_sensitive(self.entry_index > 0)
        self.next_note.set_sensitive(self.entry_index + 1 < len(self.entries))
        frame = item.get("frame")
        has_frame = isinstance(frame, int) and not isinstance(frame, bool) and self.archive and 0 <= frame < self.archive.count
        self.open_frame.set_visible(bool(has_frame))
        if has_frame:
            try:
                self.note_picture.set_paintable(Gdk.Texture.new_from_bytes(GLib.Bytes.new(self.archive.frame(frame))))
                self.preview.set_visible_child_name("frame")
                return
            except (OSError, KeyError, GLib.Error, ValueError):
                self.open_frame.set_visible(False)
        self.note_picture.set_paintable(None)
        aside = item.get("aside") if isinstance(item.get("aside"), dict) else {}
        self.aside_label.set_label(str(aside.get("label") or item.get("status") or "Материал"))
        self.aside_headline.set_label(str(aside.get("headline") or item.get("when") or ""))
        self.aside_caption.set_label(str(aside.get("caption") or item.get("source") or ""))
        related = next((entry for entry in self.entries if entry.get("id") == aside.get("related")), None)
        self.aside_link.set_visible(bool(related))
        if related:
            self.aside_link.set_label("К материалу: " + str(related.get("title") or "") + " →")
            child = self.aside_link.get_child()
            if isinstance(child, Gtk.Label):
                child.set_wrap(True)
                child.set_max_width_chars(28)
        self.preview.set_visible_child_name("document")

    def open_related(self):
        item = self.entries[self.entry_index] if self.entries else {}
        aside = item.get("aside") if isinstance(item.get("aside"), dict) else {}
        related = aside.get("related")
        target = next((i for i, entry in enumerate(self.entries) if entry.get("id") == related), None)
        if target is not None:
            self.select_note(target)
            if self.aside_link.get_visible() and self.preview.get_visible_child_name() == "document":
                self.aside_link.grab_focus()
            elif self.open_frame.get_visible():
                self.open_frame.grab_focus()
            elif self.next_note.get_sensitive():
                self.next_note.grab_focus()
            else:
                self.previous_note.grab_focus()

    def show_view(self, name):
        if name != "record":
            self.pause()
        self.view_name = name
        self.pages.set_visible_child_name(name)
        for control, selected in ((self.chronicle_tab, name == "chronicle"), (self.record_tab, name == "record")):
            if selected: control.add_css_class("active")
            else: control.remove_css_class("active")

    def open_note_frame(self):
        if self.entries:
            frame = self.entries[self.entry_index].get("frame")
            if isinstance(frame, int) and not isinstance(frame, bool) and self.archive and 0 <= frame < self.archive.count:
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
        if not self.archive or self.step >= len(self.archive.lessons):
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

    def key_pressed(self, _controller, keyval, _keycode, state):
        name = Gdk.keyval_name(keyval)
        if name == "Escape":
            self.close(); return True
        if self.view_name == "chronicle":
            focused = self.get_focus()
            if focused is self.note_url or (focused and focused.is_ancestor(self.note_url)):
                return False
            if name in ("Left", "Up", "Right", "Down"):
                self.select_note(self.entry_index + (-1 if name in ("Left", "Up") else 1))
                return True
            return False
        if name in ("space", "Left", "Right", "Home", "End", "Return", "KP_Enter") and self.archive:
            if name in ("Return", "KP_Enter"):
                focused = self.get_focus()
                if isinstance(focused, Gtk.Button) and focused not in (self.confirm_button,):
                    return False
                self.mark()
            elif name == "space":
                focused = self.get_focus()
                if isinstance(focused, Gtk.Button) and focused is not self.play_button:
                    return False
                self.toggle()
            elif name == "Home": self.seek(0)
            elif name == "End": self.seek(self.archive.count - 1)
            else:
                distance = 30 if state & Gdk.ModifierType.SHIFT_MASK else 1
                self.seek(self.frame + (-distance if name == "Left" else distance))
            return True
        return False

    def on_active(self, *_):
        if not self.get_property("is-active") and self.playing:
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
            self.note_picture.set_paintable(None)
            Gtk.StyleContext.remove_provider_for_display(self.get_display(), self.css_provider)
            self.graph.plot = None
            self.graph.plot_key = None
            self.graph.cached_texture = None
            self.graph.cached_key = None
        return False
