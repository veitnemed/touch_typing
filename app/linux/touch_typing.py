#!/usr/bin/python3
import argparse
import ctypes
import math
import re

from dataclasses import dataclass
from datetime import datetime
import os
from pathlib import Path
import stat
import sys

sys.dont_write_bytecode = True

import gi
gi.require_version("Gtk", "4.0")
gi.require_version("Gdk", "4.0")
gi.require_version("Gsk", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("PangoCairo", "1.0")
from gi.repository import Gdk, Gio, GLib, Graphene, Gsk, Gtk, Pango, PangoCairo

import app_update
from paint import command_paint_action, typing_paint_action

from platform_linux import (
    APP_ID, ROOT, Engine, EngineError, FINGERS, FocusedX11Keyboard, InputSources, MODIFIERS, PhysicalKeyboard,
    active_keyboard_layout, chord_label, key_label, keyboard_layout_for_event, refresh_library,
    practice_label,
)
from lab_page import LabPage
from exam_art import ExamArt
from selection_live import MissionMark, SelectionLive, course_progress, make_catalog
from express_view import ExpressView
from practice_input import PracticeInput
from practice_widgets import (ControlPopover, ReferenceCanvas, ReferenceGlyph, SECTION_SHORTCUTS,
                              display_chord, dropdown, inside_widget, pause_panel, result_stat, reveal_setting, section_destination)
from shortcut_preset_editor import ShortcutPresetEditor, shortcut_group_order, category_glyph
from python_editor import PythonEditor
from studio_widgets import add, bind_name, box, button, catalog_heading, clear, expand, expander_content, row, scroll, text
from typing_keyboard import KeyboardView, LessonGuide, TypingProgressView, needs_fn, physical_key_hint, typing_area_width
from typing_session import TypedKey, TypingSession
from ui_scale import PERCENTAGES, UiScale, scale_status
from visuals import (arcade_phase, ArcadeMeter, CatalogKeyTitle, CodePracticeView, NavigationFlowView, PracticeLine,
                     arcade_icon, arcade_stage, series_chart, shortcut_cap)


_reference_fonts_loaded = False


def load_reference_fonts():
    """Register shipped UI faces for this process only; don't install system fonts."""
    global _reference_fonts_loaded
    if _reference_fonts_loaded:
        return
    _reference_fonts_loaded = True
    candidates = (ROOT / "fonts", ROOT.parent / "assets" / "fonts")
    directory = next((path for path in candidates if path.is_dir()), None)
    files = [directory / f"Roboto-{weight}.ttf" for weight in ("Regular", "Medium", "Bold")] if directory else []
    if directory and (directory / "DejaVuSansMono.ttf").is_file():
        files.append(directory / "DejaVuSansMono.ttf")
    if directory and (directory / "PixelifySans.ttf").is_file():
        files.append(directory / "PixelifySans.ttf")
    if not files:
        return
    try:
        # Ubuntu 24.04 Pango 1.52 has no add_font_file. Its Cairo font map
        # consumes the current process's Fontconfig application set.
        if Pango.version() < 15600:
            fontconfig = ctypes.CDLL("libfontconfig.so.1")
            add = fontconfig.FcConfigAppFontAddFile
            add.argtypes = (ctypes.c_void_p, ctypes.c_char_p)
            add.restype = ctypes.c_int
            for path in files:
                if not add(None, os.fsencode(path)):
                    print(f"Не удалось загрузить шрифт {path.name}.", file=sys.stderr)
        else:
            fontmap = PangoCairo.FontMap.get_default()
            for path in files:
                if not fontmap.add_font_file(str(path)):
                    print(f"Не удалось загрузить шрифт {path.name}.", file=sys.stderr)
    except (OSError, AttributeError, GLib.Error) as exc:
        print(f"Не удалось загрузить шрифты оформления: {exc}", file=sys.stderr)


def catalog_grid(columns_gap=12, row_gap=12):
    grid = Gtk.Grid(column_homogeneous=True, column_spacing=columns_gap, row_spacing=row_gap)
    grid.add_css_class("catalog-grid")
    return grid


READING_PREVIEWS = {
    ("ru", "words"): "у старой пристани",
    ("ru", "sentences"): "Пока двор был пуст, Лида ждала.",
    ("ru", "marks"): 'Запись: «Рейс № 7 — в 10:30».',
    ("ru", "longwords"): "непредсказуемое",
    ("en", "words"): "over the door of the village shop",
    ("en", "sentences"): "Mara took the train, as usual.",
    ("en", "marks"): '“Last ferry, 6:15!”',
    ("en", "longwords"): "interconnected",
}
MOUSE_RESTRICTIONS = (
    ("restrictMouseMinimize", "Свернуть окно"),
    ("restrictMouseMaximize", "Развернуть или восстановить окно"),
    ("restrictMouseClose", "Закрыть окно"),
    ("restrictMouseHome", "Перейти на главную по логотипу"),
)
MOUSE_RESET_CHORD = "Ctrl+Shift+F11"
PYTHON_PRACTICE_MODES = ("Project", "CodeAssist", "CodeMixed")
NAVIGATION_TYPING_HELP = {
    "ShortsArrows": "Печатайте слова и нажимайте стрелки, Home и End.",
    "NavigationFlow": "Ctrl + J K I L U O  ·  Shift для выделения  ·  Набор",
    "NavigationSelection": "Удерживайте Shift и выделяйте подчёркнутый текст стрелками, Home и End.",
}
NAVIGATION_TYPING_MODES = frozenset(NAVIGATION_TYPING_HELP)
NAVIGATION_COURSES = {
    "navigation-text": ("Навигация и редактирование текста", "a│bc", "navigationBest", "20 задач на курсор, выделение и редактирование. Итоговый экзамен."),
    "navigation-switch": ("Переключение: правки и навигация", "Aa ↔", "navigationSwitchBest", "Готовый связный текст: 14 осмысленных замен, навигация, выделение и короткие дополнения. 20 задач."),
}
PYTHON_LEVELS = ("Базовый", "Средний", "Сложный")
PYTHON_LEVEL_GUIDE = "Базовый — слова, : и (); в примерах кода — cfg.fs и fs: int   ·   Средний — [] и {}   ·   Сложный — декораторы и спецсимволы"
SHORTCUT_PRESET_GLYPHS = {
    "editing": "book", "vscode": "brackets", "browser": "browser-tab", "desktop": "desktop-window",
    "terminal": "terminal-window", "taskbar": "briefcase", "navigation": "route", "digits": "count",
}


def count_label(quantity, forms):
    last = quantity % 10
    index = 2 if 11 <= quantity % 100 <= 14 else 0 if last == 1 else 1 if 2 <= last <= 4 else 2
    return f"{quantity} {forms[index]}"


class RecoveryRing(ReferenceCanvas):
    def __init__(self):
        self.fraction = 1.0
        super().__init__(self.draw_ring, 92)

    def draw_ring(self, _widget, cr, width, height):
        size = min(width, height)
        cr.translate(width / 2, height / 2)
        cr.set_line_width(6)
        cr.set_line_cap(1)
        if self.fraction > 0:
            cr.set_source_rgb(.73, .55, .91)
            cr.arc(0, 0, size / 2 - 7, -math.pi / 2, -math.pi / 2 + math.tau * self.fraction)
            cr.stroke()

    def update(self, fraction):
        self.fraction = max(0.0, min(1.0, fraction))
        self.cached_key = None
        self.queue_draw()


class TypingRecoveryView(Gtk.Box):
    def __init__(self):
        super().__init__(orientation=Gtk.Orientation.VERTICAL)
        self.add_css_class("practice-pause-layer")
        self.set_hexpand(True)
        self.set_vexpand(True)
        self.set_focusable(True)
        self.status = text("", "pause-countdown-number")
        self.status.set_xalign(.5)
        ring = Gtk.Overlay()
        ring.set_halign(Gtk.Align.CENTER)
        self.ring = RecoveryRing()
        ring.set_child(self.ring)
        ring.add_overlay(self.status)
        self.status.set_valign(Gtk.Align.CENTER)
        self.status.set_halign(Gtk.Align.CENTER)
        self.panel = box(Gtk.Orientation.VERTICAL, 14, "practice-pause-panel", "recovery-panel")
        self.panel.set_size_request(320, -1)
        self.panel.set_halign(Gtk.Align.CENTER)
        self.panel.set_valign(Gtk.Align.CENTER)
        self.panel.set_vexpand(True)
        self.title = text("Пауза после ошибки", "pause-title")
        self.title.set_xalign(.5)
        self.hint = text("Затем введите правильный символ", "pause-hint")
        self.hint.set_xalign(.5)
        add(self.panel, self.title, ring, self.hint)
        self.append(self.panel)
        self.until = self.timer = self.duration = 0
        self.set_visible(False)

    def sync(self, snapshot, editor=None):
        if snapshot is None:
            if self.timer:
                GLib.source_remove(self.timer)
                self.timer = 0
            self.set_visible(False)
            return
        reported = GLib.get_monotonic_time() + snapshot["remainingMs"] * 1000
        # A later poll may reach the UI a few milliseconds slower than the
        # first one. Keep the display moving forward during this countdown.
        if self.get_visible():
            self.until = min(self.until, reported)
        else:
            self.until = reported
            self.duration = max(1, snapshot.get("durationMs", snapshot["remainingMs"]))
            self.status.set_label("")
            self.hint.set_visible(editor is None)
            if editor and editor.mixup and editor.selecting and editor.show_hints:
                self.title.set_markup(f'Нужен <span foreground="{NavigationFlowView.SHIFT}">Shift</span>')
            elif editor and editor.mixup and not editor.selecting:
                self.title.set_markup(f'<span foreground="{NavigationFlowView.SHIFT}">Shift</span>  ↔  '
                                      f'<span foreground="{NavigationFlowView.PURPLE}">Ctrl</span>')
            elif editor:
                self.title.set_markup(f'<span foreground="{NavigationFlowView.MISS}">×</span>')
            else:
                self.title.set_text("Пауза после ошибки")
        self.set_visible(True)
        if self.refresh_countdown() and not self.timer:
            self.timer = GLib.timeout_add(100, self.tick)

    def refresh_countdown(self):
        remaining = max(0, (self.until - GLib.get_monotonic_time()) / 1000)
        seconds = math.ceil(remaining / 1000)
        self.ring.update(remaining / self.duration)
        status = str(seconds)
        if self.status.get_label() != status:
            self.status.set_label(status)
            prompt = " " + self.hint.get_text() + "." if self.hint.get_visible() else ""
            bind_name(self, f"{self.title.get_text()}. Осталось {seconds} с.{prompt}")
        return remaining > 0

    def tick(self):
        if self.get_root() and self.refresh_countdown():
            return GLib.SOURCE_CONTINUE
        self.timer = 0
        return GLib.SOURCE_REMOVE


def card(*styles, gap=9):
    return box(Gtk.Orientation.VERTICAL, gap, "card", *styles)


def metric(parent, title, value="—"):
    widget = expand(card(gap=4))
    number = text(value, "metric-value")
    add(widget, text(title, "muted"), number)
    parent.append(widget)
    return number


def result_error_bars(bars, total):
    panel = box(Gtk.Orientation.VERTICAL, 6, "result-error-bars")
    heading = text(f"Ошибки · {total}", "result-error-heading")
    heading.set_xalign(0)
    panel.append(heading)
    plot = Gtk.Grid(column_spacing=10, row_spacing=5)
    for index, bar in enumerate(bars[:3]):
        symbol = text(bar["symbol"])
        symbol.set_xalign(0)
        symbol.set_ellipsize(Pango.EllipsizeMode.END)
        symbol.set_max_width_chars(14)
        meter = ResultErrorTrack(min(1., bar["count"] / total))
        detail = f'{bar["symbol"]} · {bar["count"]} из {total}'
        meter.set_tooltip_text(detail)
        bind_name(meter, detail)
        count = text(str(bar["count"]), "result-error-heading")
        count.set_xalign(1)
        plot.attach(symbol, 0, index, 1, 1)
        plot.attach(meter, 1, index, 1, 1)
        plot.attach(count, 2, index, 1, 1)
    if bars:
        panel.append(plot)
    return panel


def shortcut_mistake_rows(items, title="Чаще всего ошибались"):
    panel = box(gap=5)
    panel.append(add(row(8), expand(text(title, "result-error-heading")), text("Промахи / попытки", "muted")))
    for item in items:
        caption = chord_label(item["keys"]) or item["title"]
        if item.get("sideHint"):
            caption += "  ·  " + item["sideHint"]
        label = text(caption, "muted", wrap=True)
        label.set_tooltip_text(item["title"])
        count = text(f'{item["errors"]}/{item["attempts"]}', "result-error-heading")
        bind_name(count, f'{item["errors"]} ошибок из {item["attempts"]} попыток')
        panel.append(add(row(8), expand(label), count))
    return panel


class ResultErrorTrack(Gtk.Widget):
    def __init__(self, fraction):
        super().__init__(hexpand=True, valign=Gtk.Align.CENTER, height_request=6)
        self.fraction = fraction

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        found, ink = self.get_style_context().lookup_color("graph_accent")
        if not found or width <= 0 or height <= 0:
            return
        for end, alpha in ((width, .16), (width * self.fraction, 1)):
            rect = Graphene.Rect().init(0, 0, end, height)
            clip = Gsk.RoundedRect()
            clip.init_from_rect(rect, height / 2)
            snapshot.push_rounded_clip(clip)
            tint = ink.copy()
            tint.alpha *= alpha
            snapshot.append_color(tint, rect)
            snapshot.pop()


def typing_timing_symbol(token):
    token = str(token or "")
    return ("Пробел" if token in (" ", "·") else token.replace(" ", "␣").replace("\n", "↵").replace("\t", "⇥")) or "—"


def typing_timing_brief(item, field="key"):
    median = item.get("medianMs")
    duration = f"{round(median)} мс" if isinstance(median, (int, float)) and median > 0 else "нет замера"
    return f'{typing_timing_symbol(item.get(field))} {duration}'


def typing_timing_text(item, field="key"):
    symbol = typing_timing_symbol(item.get(field))
    median = item.get("medianMs")
    duration = f"{round(median)} мс" if isinstance(median, (int, float)) and median > 0 else "нет замера"
    return f'{symbol} · {duration} · замеров: {item.get("count", 0)} · ошибок: {item.get("errors", 0)}'


def navigation_report(stats, *, selecting=False):
    report = box(gap=6)
    current, previous = stats.get("accuracy"), stats.get("previousAccuracy")
    heading = "Точность выделения" if selecting else "Точность навигации"
    title = heading + "  ·  " + (f"{current:.1f}%".replace(".", ",") if current is not None else "—")
    if selecting:
        title = "По направлениям"
        if stats["mixups"]:
            title += f'  ·  Без Shift: {stats["mixups"]}'
    if current is not None and previous is not None:
        change = f"{current - previous:+.1f}".replace(".", ",") + " п. п."
        title += ("  ·  Точность " + change) if selecting else ("  (" + change + ")")
    if not selecting and stats["adaptive"]:
        title += "  ·  Адаптивный цикл"
    report.append(text(title, "result-error-heading"))

    def timing(prefix):
        return f'{stats[prefix + "Ms"]} мс' if stats[prefix + "Count"] else "—"

    if not selecting:
        metrics = Gtk.Grid(column_homogeneous=True, column_spacing=7)
        metrics.add_css_class("stamina-metrics")
        for i, (name, value, tone) in enumerate((
                ("Текст → курсор", timing("toMotion"), "time"),
                ("Курсор → текст", timing("toText"), "time"),
                ("Ошибка Shift", stats["mixups"], "count"))):
            metrics.attach(result_stat(name, value, tone), i, 0, 1, 1)
        report.append(metrics)
    directions = Gtk.Grid(column_homogeneous=True, column_spacing=5)
    for i, item in enumerate(stats["directions"]):
        key, correct = item["key"], item["correct"]
        total = correct + item["errors"]
        label = NavigationFlowView.MOTIONS[key][1]
        score = text(label + "  " + (f"{correct}/{total}" if total else "—"),
                     "result-error-heading" if key == stats.get("weakest") else "muted")
        score.set_xalign(.5)
        directions.attach(score, i, 0, 1, 1)
    legend = "Верно / всего"
    if stats.get("weakest"):
        legend += "  ·  Слабое направление  " + NavigationFlowView.MOTIONS[stats["weakest"]][1]
    add(report, text(legend, "muted"), directions)
    values = list(stats.get("trend", []))
    if current is not None:
        values.append(current)
    if len(values) > 1:
        report.append(series_chart([(i, value, False) for i, value in enumerate(values, 1)],
                                   heading + ", %", lambda n: f"Попыток: {n}",
                                   "Динамика точности перемещений для выбранной раскладки"))
    return report


def stamina_modal(title, subtitle, metrics):
    """Result surface shared by lessons."""
    panel = box(Gtk.Orientation.VERTICAL, 10, "reference-modal-panel", "amber-result")
    panel.set_size_request(530, -1)
    panel.set_halign(Gtk.Align.CENTER)
    panel.set_valign(Gtk.Align.CENTER)
    heading = text(title, "reference-modal-title")
    description = text(subtitle, "reference-modal-subtitle", wrap=True)
    add(panel, heading, description)
    if metrics:
        strip = Gtk.Grid(column_homogeneous=True, column_spacing=7)
        strip.add_css_class("stamina-metrics")
        for index, (icon, name, value, tone, *detail) in enumerate(metrics):
            strip.attach(result_stat(name, value, tone.removeprefix("tone-"), icon, *detail), index, 0, 1, 1)
        panel.append(strip)
    return panel


def set_pressed(widget, selected):
    # PyGObject marshals the pressed tristate as a plain integer.
    widget.update_state([Gtk.AccessibleState.PRESSED], [int(selected)])


def read_review_dictionary(path, max_bytes):
    with open(path, "rb", opener=lambda name, flags: os.open(name, flags | os.O_NONBLOCK)) as stream:
        if not stat.S_ISREG(os.fstat(stream.fileno()).st_mode):
            raise ValueError("Выберите обычный текстовый файл на компьютере.")
        content = stream.read(max_bytes + 1)
    if len(content) > max_bytes:
        raise ValueError(f"Словарь должен быть не больше {max_bytes // 1024} КБ.")
    return content.decode("utf-8-sig")


class EditorDeskLayout(Gtk.LayoutManager):
    """Centre the editor without making its previous width a new minimum."""

    def do_get_request_mode(self, widget):
        return Gtk.SizeRequestMode.HEIGHT_FOR_WIDTH

    def do_measure(self, widget, orientation, for_size):
        child = widget.get_first_child()
        if orientation == Gtk.Orientation.HORIZONTAL:
            minimum, natural, _, _ = child.measure(orientation, -1)
            return minimum, max(minimum, min(natural, 1120)), -1, -1
        return child.measure(orientation, min(for_size, 1120) if for_size >= 0 else 1120)

    def do_allocate(self, widget, width, height, baseline):
        column = min(width, 1120)
        offset = Graphene.Point().init((width - column) // 2, 0)
        widget.get_first_child().allocate(column, height, -1, Gsk.Transform.new().translate(offset))


class EditorLibrary(Gtk.Box):
    """Searchable navigation shared by the two document editors."""
    def __init__(self, heading, new_title, records, on_select, *, compact=False):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=10)
        self.add_css_class("editor-library")
        self.on_select = on_select
        self.index = 0
        self.set_hexpand(False)
        self.set_size_request(215 if compact else 255, -1)
        self.query = Gtk.SearchEntry()
        self.query.set_property("placeholder-text", "Найти в библиотеке")
        bind_name(self.query, "Найти в библиотеке")
        self.list = Gtk.ListBox(selection_mode=Gtk.SelectionMode.SINGLE)
        self.list.add_css_class("editor-list")
        self.list.set_activate_on_single_click(True)
        self.items = []
        for name, detail in records:
            line = Gtk.ListBoxRow()
            label = text(name, "editor-item-name", wrap=True)
            label.set_max_width_chars(30)
            labels = box(gap=3)
            labels.append(label)
            if detail:
                hint = text(detail, "journey-caption")
                hint.set_ellipsize(Pango.EllipsizeMode.END)
                hint.set_max_width_chars(30)
                labels.append(hint)
            line.set_child(labels)
            line.search_text = (name + " " + detail).casefold()
            self.list.append(line)
            self.items.append(line)
        self.empty = text("Совпадений нет" if records else "Личные наборы появятся здесь после сохранения.",
                          "journey-description", wrap=True)
        self.empty.set_visible(not records)
        self.add_new = button(new_title, lambda: self.set_selected(0, force=True), "editor-new")
        header = add(row(6), expand(text(heading, "journey-name")), text(str(len(records)), "editor-count"))
        view = scroll(self.list, 110 if compact else 160)
        view.set_vexpand(True)
        add(self, header, self.add_new, self.query, self.empty, view)
        self.query.connect("search-changed", self.filter)
        self.list.connect("row-selected", self.select_row)
        self.add_new.add_css_class("chosen")

    def get_selected(self):
        return self.index

    def set_selected(self, index, force=False):
        if not 0 <= index <= len(self.items):
            return
        changed = index != self.index
        self.index = index
        if index:
            self.add_new.remove_css_class("chosen")
            self.list.select_row(self.items[index - 1])
        else:
            self.add_new.add_css_class("chosen")
            self.list.unselect_all()
        if changed or force:
            self.on_select()

    def select_row(self, _list, selected):
        if selected:
            self.set_selected(selected.get_index() + 1)

    def filter(self, *_):
        query = self.query.get_text().strip().casefold()
        self.list.set_filter_func(lambda item: query in item.search_text)
        self.empty.set_visible(not any(query in item.search_text for item in self.items))

    def focus_selection(self):
        target = self.items[self.index - 1] if self.index else self.add_new
        target.grab_focus()


@dataclass(frozen=True)
class PracticeFocusLoss:
    layout: str
    saw_switch_chord: bool


class UpdateCard(Gtk.Box):
    def __init__(self, client, restart):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=8)
        self.add_css_class("studio-settings-card")
        self.add_css_class("studio-update-card")
        self.client = client
        self.restart = restart
        self.title = text("", "journey-name", wrap=True)
        self.details = Gtk.Label(xalign=0, wrap=True, accessible_role=Gtk.AccessibleRole.STATUS)
        self.details.add_css_class("journey-caption")
        self.action = button("", self.activate, "reference-primary")
        self.action.set_valign(Gtk.Align.CENTER)
        self.recheck = button("Проверить версию", lambda: self.client.start("check"), "reference-quiet")
        self.recheck.set_valign(Gtk.Align.CENTER)
        icon = Gtk.Image.new_from_icon_name("folder-download-symbolic")
        icon.add_css_class("settings-icon")
        icon.add_css_class("settings-purple")
        icon.set_pixel_size(18)
        heading = add(row(12), icon, expand(add(box(gap=3), self.title, self.details)), self.recheck, self.action)
        self.bar = bind_name(Gtk.ProgressBar(), "Загрузка обновления")
        self.bar.add_css_class("studio-update-progress")
        self.ticker = 0
        self.append(heading)
        self.append(self.bar)
        self.connect("unmap", self.stop_ticks)
        self.connect("map", lambda *_: self.refresh())
        self.refresh()

    def activate(self):
        phase = self.client.state["state"]
        if phase == "ready":
            self.restart()
        elif phase == "available" or phase == "error" and self.client.target:
            self.client.start("download")
        elif phase in ("idle", "current", "error"):
            self.client.start("check")

    def stop_ticks(self, *_):
        if self.ticker:
            self.remove_tick_callback(self.ticker)
            self.ticker = 0

    def refresh(self):
        event = self.client.state
        state = event["state"]
        target = self.client.target
        title, detail, action = {
            "idle": ("Обновления", f"Установлена версия {self.client.version}", "Проверить"),
            "checking": ("Проверяем обновления…", f"Установлена версия {self.client.version}", ""),
            "current": ("Установлена актуальная версия", f"Nabirashka {self.client.version}", "Проверить"),
            "available": (f"Доступна версия {target}", f"Установлена версия {self.client.version}", "Обновить"),
            "downloading": (f"Загружаем версию {target}", "Подключаемся…", ""),
            "verifying": ("Проверяем загруженный файл…", f"Версия {target}", ""),
            "installing": ("Подготавливаем новую версию…", f"Версия {target}", ""),
            "ready": (f"Версия {target} готова", "Обновление вступит в силу после перезапуска.", "Перезапустить"),
            "error": ("Обновление не завершено", event.get("message") or "Попробуйте ещё раз.", "Повторить"),
        }[state]
        received, total = event.get("received", 0), event.get("total", 0)
        determinate = state == "downloading" and total > 0
        self.fraction = min(1., received / total) if determinate else None
        if determinate:
            detail = f"{int(100 * self.fraction)}%  ·  {received / 1e6:.1f} из {total / 1e6:.1f} МБ".replace(".", ",")
        elif state == "downloading" and received:
            detail = f"{received / 1e6:.1f} МБ".replace(".", ",")
        self.title.set_label(title)
        self.details.set_label(detail)
        # Give an active request a focus target before hiding its button.
        # A background check or an intervening Tab must not move focus back.
        busy = state in ("checking", "downloading", "verifying", "installing")
        if busy:
            bind_name(self.bar, title)
            self.bar.set_visible(True)
            if self.action.has_focus() or self.recheck.has_focus():
                self.bar.set_focusable(True)
                self.bar.grab_focus()
        self.action.set_visible(bool(action))
        self.recheck.set_visible(state == "error" and bool(target))
        if action:
            self.action.set_label(action)
        if not busy:
            if action and self.bar.has_focus():
                self.action.grab_focus()
            self.bar.set_focusable(False)
            self.bar.set_visible(False)
        moving = self.get_settings().get_property("gtk-enable-animations")
        if not busy or not moving:
            self.stop_ticks()
            self.bar.set_fraction(self.fraction or 0)
        elif self.get_mapped() and not self.ticker:
            self.last_pulse = 0
            self.ticker = self.add_tick_callback(self.animate)

    def animate(self, _widget, clock):
        if not self.get_settings().get_property("gtk-enable-animations"):
            self.bar.set_fraction(self.fraction or 0)
            self.ticker = 0
            return False
        if self.fraction is None:
            if clock.get_frame_time() - self.last_pulse >= 120_000:
                self.bar.pulse()
                self.last_pulse = clock.get_frame_time()
        else:
            gap = self.fraction - self.bar.get_fraction()
            self.bar.set_fraction(self.fraction if abs(gap) < .003 else self.bar.get_fraction() + .25 * gap)
            if abs(gap) < .003:
                self.ticker = 0
                return False
        return True


class ThemeCrossfade(Gtk.Overlay):
    """Fade the last painted client area over the immediately usable new theme."""

    DURATION_US = 210_000

    def __init__(self, content):
        super().__init__()
        self.set_child(content)
        self.previous = Gtk.Picture()
        self.previous.set_accessible_role(Gtk.AccessibleRole.PRESENTATION)
        self.previous.set_can_shrink(True)
        if hasattr(self.previous, "set_content_fit"):
            self.previous.set_content_fit(Gtk.ContentFit.FILL)
        else:  # GTK 4.6 uses the previous form of this property.
            self.previous.set_keep_aspect_ratio(False)
        self.previous.set_can_target(False)
        self.previous.set_focusable(False)
        self.previous.set_visible(False)
        self.add_overlay(self.previous)
        self.set_measure_overlay(self.previous, False)
        self.set_clip_overlay(self.previous, True)
        # Observe the content rather than the overlay to avoid retaining
        # previous transitions as nested snapshots during rapid reversals.
        self.live = Gtk.WidgetPaintable.new(content)
        self.tick_id = 0
        self.connect("unmap", lambda *_: self.finish())

    def motion_allowed(self):
        if not self.get_mapped() or not self.get_settings().get_property("gtk-enable-animations"):
            return False
        surface = self.get_native().get_surface()
        return not isinstance(surface, Gdk.Toplevel) or not surface.get_state() & Gdk.ToplevelState.MINIMIZED

    def begin(self):
        if not self.motion_allowed():
            self.finish()
            return
        # A reversal swaps the themes. Preserve the visible color mix by
        # using the complement of the old picture's remaining opacity.
        opacity = 1.0 - self.previous.get_opacity() if self.tick_id else 1.0
        self.finish()
        image = self.live.get_current_image()
        width, height = image.get_intrinsic_width(), image.get_intrinsic_height()
        if not opacity or width < 1 or height < 1:
            return
        self.original_size = (width, height)
        self.start_opacity = opacity
        self.started_at = self.get_frame_clock().get_frame_time()
        self.previous.set_paintable(image)
        self.previous.set_opacity(opacity)
        self.previous.set_visible(True)
        self.tick_id = self.add_tick_callback(self.animate)

    def place_over(self, layer):
        # The palette belongs to the backdrop. A newly focused result must
        # never be painted underneath a snapshot of the previous exercise.
        current = self.previous.get_parent()
        if current is layer:
            return
        if current is not None:
            current.remove_overlay(self.previous)
        layer.add_overlay(self.previous)
        layer.set_measure_overlay(self.previous, False)
        layer.set_clip_overlay(self.previous, True)

    def finish(self):
        if self.tick_id:
            self.remove_tick_callback(self.tick_id)
            self.tick_id = 0
        self.previous.set_visible(False)
        self.previous.set_paintable(None)
        self.place_over(self)

    def animate(self, _widget, clock):
        progress = (clock.get_frame_time() - self.started_at) / self.DURATION_US
        if (progress >= 1 or not self.motion_allowed()
                or self.original_size != (self.get_width(), self.get_height())):
            self.tick_id = 0
            self.finish()
            return GLib.SOURCE_REMOVE
        progress = max(0.0, progress)
        self.previous.set_opacity(self.start_opacity * (1 - progress * progress * (3 - 2 * progress)))
        return GLib.SOURCE_CONTINUE


class Studio(Gtk.Application):
    def __init__(self, smoke=None, smoke_size=None, smoke_live=False, *, updates=False):
        load_reference_fonts()
        isolated = smoke or os.environ.get("NABIRASHKA_DEV_PROFILE")
        flags = Gio.ApplicationFlags.NON_UNIQUE if isolated else Gio.ApplicationFlags.DEFAULT_FLAGS
        super().__init__(application_id=APP_ID, flags=flags)
        self.smoke = smoke
        self.window_size = smoke_size or ((1508, 850) if smoke else (1140, 710))
        self.smoke_live = smoke_live
        self.smoke_failure = False
        self.engine = None
        self.typing_session = TypingSession(lambda: self.engine, GLib.idle_add, self.typing_request_failed, self.message)
        self.practice_input = PracticeInput(lambda: self.engine, GLib.idle_add, self.practice_input_failed, self.message)
        self.typing_close_after = None
        self.typing_save_attempt = None
        self.typing_save_panel = None
        self.effect_audio = {}
        self.previous_blip_us = 0
        self.lab = self.selection = None
        self.check_process = None
        self.check_message = ""
        self.check_widgets = None
        self.window = None
        self.mouse_restrictions_bypassed = os.environ.get("NABIRASHKA_MOUSE_UNRESTRICTED") == "1"
        self.mouse_reset_pending = False
        self.mouse_reset_keycode = None
        self.workout = None
        self.result_kind = None
        self.state = None
        self.mode = "shortcuts"
        self.utility_return = "dashboard"
        self.dashboard_choice = "typing"
        self.shortcut_preset = ""
        self.preset_capture = None
        self.group = "Терминал" if smoke else "Все группы"
        self.skill_id = "terminal-paste" if smoke else "edit-copy"
        self.recording = False
        self.pressed = set()
        self.control_keycodes = set()
        self.practice_pause_armed = None
        self.typing_recovery_keys = set()
        self.pending_super = None
        self.layout_chord_source = None
        self.shortcut_layout_prefix = None
        self.focus_loss = None
        self.capture_keys = []
        self.capture_surface = None
        self.shortcut_x11_grab = None
        self.typing_x11_grab = None
        self.capture_handler = None
        self.capture_requested = False
        self.capture_granted = False
        self.system_typing_capture = None
        self.system_typing_pending = None
        self.system_typing_handler = 0
        self.system_typing_timeout = 0
        self.capture_timeout = 0
        self.capture_dialog_seen = False
        self.request_exact = False
        self.capture_note = ""
        self.allow_close = False
        self.close_dialog = None
        self.live_save_dialog = None
        self.dictionary_chooser = None
        self.guide = None
        self.paused = False
        self.typing_choice = None
        self.typing_section = None
        self.course_language = None
        self.progress_language = None
        self.progress_layer = "base"
        self.progress_choices = {}
        self.progress_words_only = True
        self.typing_exam_light = False
        self.theme_crossfade = None
        self.typing_origin = None
        self.restoring_mode_options = False
        self.updater = app_update.UpdateClient(app_update.package_version(), GLib.idle_add, self.refresh_update) if updates else None
        self.update_card = None
        self.restart_entry = None
        self.course_view = None
        self.course_styles_installed = False

    def do_activate(self):
        if self.window:
            self.window.present()
            return
        try:
            self.engine = Engine(bool(self.smoke))
            self.engine.require_typing_protocol()
        except (OSError, EngineError) as error:
            self.smoke_failure = True
            self.window = Gtk.ApplicationWindow(application=self, title="Nabirashka")
            self.window.set_default_size(520, 200)
            message = text(str(error), wrap=True)
            message.set_margin_start(24)
            message.set_margin_end(24)
            self.window.set_child(message)
            self.window.present()
            if self.smoke:
                print(error, file=sys.stderr)
                self.quit()
            return
        self.sources = InputSources(Gio)
        self.physical_keyboard = PhysicalKeyboard(Gdk, Gdk.Display.get_default())
        self.layout = self.sources.guess()
        self.bilingual_input_layout = None
        forward, backward = self.sources.bindings()
        self.library = self.engine.call("configure", layout=self.layout, forward=forward, backward=backward,
                                        dock=self.sources.dock(), desktopBindings=self.sources.desktop_bindings(),
                                        rightAltMode=self.physical_keyboard.right_alt_mode(), freshAttempts=True)
        provider = Gtk.CssProvider()
        provider.load_from_path(str(ROOT / "style.css"))
        Gtk.StyleContext.add_provider_for_display(Gdk.Display.get_default(), provider, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        self.code_meter_style = Gtk.CssProvider()
        self.code_meter_accent = None
        Gtk.StyleContext.add_provider_for_display(Gdk.Display.get_default(), self.code_meter_style,
                                                  Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION + 1)
        self.window = Gtk.ApplicationWindow(application=self, title="Nabirashka")
        self.window.set_default_size(*self.window_size)
        self.window.add_css_class("reference-window")
        self.window.add_css_class("arcade-window")
        self.window.set_size_request(360, 260)
        self.build_header()
        dismiss_menu = Gtk.GestureClick(button=0, propagation_phase=Gtk.PropagationPhase.CAPTURE)
        dismiss_menu.connect("pressed", self.dismiss_control_popup)
        self.window.add_controller(dismiss_menu)
        self.window.connect("close-request", self.close_request)
        self.physical_keyboard.watch_x11()
        self.window.connect("notify::is-active", self.focus_changed)
        keyboard = self.window.get_display().get_default_seat().get_keyboard()
        if keyboard and keyboard.find_property("active-layout-index"):
            keyboard.connect("notify::active-layout-index", self.keyboard_layout_changed)
        elif self.sources.gnome_session and self.window.get_display().__gtype__.name == "GdkWaylandDisplay":
            if source_settings := self.sources.settings.get(self.sources.languages):
                source_settings.connect("changed::mru-sources", self.keyboard_layout_changed)
        controller = Gtk.EventControllerKey()
        controller.set_propagation_phase(Gtk.PropagationPhase.CAPTURE)
        controller.connect("key-pressed", self.key_pressed)
        controller.connect("key-released", self.key_released)
        self.window.add_controller(controller)

        main = box(gap=0)
        self.banner = text("", "status-banner", wrap=True)
        self.banner.set_margin_top(6)
        self.banner.set_margin_start(24)
        self.banner.set_margin_end(24)
        self.banner.set_visible(False)
        self.body = expand(box(gap=0), True)
        add(main, self.banner, self.body)
        main.add_css_class("shell")
        self.theme_crossfade = ThemeCrossfade(main)
        self.ui_scale = UiScale(self.theme_crossfade, persistent=not bool(self.smoke))
        self.window.set_child(self.ui_scale)
        header = self.window.get_titlebar()
        if header is not None:
            self.window.set_titlebar(None)
            scaled_header = self.ui_scale.mirror(header)
            scaled_header.add_css_class("scaled-titlebar")
            self.window.set_titlebar(scaled_header)
        self.navigate("shortcuts" if self.smoke else "dashboard")
        if not self.smoke:
            self.window.maximize()
        self.window.present()
        if self.updater:
            GLib.idle_add(self.updater.start, "check")
        if self.smoke:
            self.start_button.grab_focus()
        GLib.timeout_add(200, self.tick)
        if self.smoke:
            GLib.timeout_add(450, self.smoke_test)

    # Shortcut numbers are stable across navigation layouts.
    NAV_SHORTCUTS = SECTION_SHORTCUTS
    RETIRED_TYPING_MODES = {"Hotkeys", "SystemHotkeys", "WordsDigitsHotkeys", "ShortsNavigation"}
    def build_header(self):
        handle = Gtk.WindowHandle()
        bar = row(4, "reference-header")
        handle.set_child(bar)
        brand = self.home_button = button("", lambda: self.navigate("dashboard"), "reference-brand")
        brand.set_child(add(row(5), text("›", "reference-prompt"),
                            text("NABIRASHKA_", "reference-wordmark")))
        bind_name(brand, "Nabirashka · Главная")
        brand.set_tooltip_text("На главный экран · Alt+0")
        self.guard_mouse_button(bar, brand, "restrictMouseHome")
        brand.set_valign(Gtk.Align.CENTER)
        bar.append(brand)
        quick_menu = Gtk.MenuButton()
        quick_menu.add_css_class("reference-brand")
        quick_menu.set_child(text("▾", "reference-disclosure"))
        bind_name(quick_menu, "Разделы")
        quick_menu.set_tooltip_text("Быстрое меню разделов")
        bar.append(quick_menu)
        version = self.header_version = text("v" + app_update.package_version(), "reference-version")
        version.set_valign(Gtk.Align.CENTER)
        bind_name(version, "Версия " + app_update.package_version())
        bar.append(version)
        self.navigation_menu = quick_menu
        popup = ControlPopover(self, sections=True)
        popup.add_css_class("studio-utility-popover")
        items = box(gap=3)
        shortcuts = {dest: "Alt+" + key for key, dest in self.NAV_SHORTCUTS.items()}

        def menu_item(title, glyph, dest, *styles):
            def open_page():
                popup.popdown()
                self.navigate(dest)
            item = button("", open_page, "studio-utility-item", *styles)
            content = add(row(9), ReferenceGlyph(glyph, 17), expand(text(title)))
            shortcut = shortcuts.get(dest)
            if shortcut:
                content.append(text(shortcut, "section-key"))
                item.set_tooltip_text(shortcut)
                item.update_property([Gtk.AccessibleProperty.KEY_SHORTCUTS], [shortcut])
            bind_name(item, title)
            item.set_child(content)
            items.append(item)
            return item

        self.navigation = {}
        for page, glyph, title in (("home", "practice", "Live"), ("typing", "book", "Печать"),
                                   ("shortcuts", "count", "Горячие клавиши"), ("progress", "route", "Прогресс")):
            target = "shortcut-presets" if page == "shortcuts" else page
            self.navigation[page] = menu_item(title, glyph, target, "reference-nav")
        items.append(Gtk.Separator(orientation=Gtk.Orientation.HORIZONTAL))
        self.navigation["plan"] = menu_item("Мой план", "route", "plan")
        self.utility_actions = {
            "settings": menu_item("Настройки", "gear", "settings"),
            "editor": menu_item("Редактор упражнений", "edit", "editor"),
        }
        items.append(Gtk.Separator(orientation=Gtk.Orientation.HORIZONTAL))
        menu_update = button("", lambda: self.open_menu_updates(popup), "studio-utility-item")
        menu_update.set_child(add(row(9), ReferenceGlyph("refresh", 17), expand(text("Обновления"))))
        bind_name(menu_update, "Обновления")
        items.append(menu_update)
        self.utility_actions["updates"] = menu_update
        # The course is a learning destination, not another system utility.
        items.append(Gtk.Separator(orientation=Gtk.Orientation.HORIZONTAL))
        self.course_menu_item = menu_item("Обучение Python", "book", "dataclasses-course")
        self.menu_version = text(f"Версия {app_update.package_version()}", "studio-menu-version")
        revision = os.environ.get("NABIRASHKA_BUILD_SHA")
        if not revision:
            stamp = ROOT / "BUILD_SHA"
            if stamp.is_file():
                revision = stamp.read_text(encoding="utf-8").strip()
        if revision:
            self.menu_version.set_tooltip_text(revision)
        self.menu_home_key = text("Главная · " + shortcuts["dashboard"], "studio-menu-version")
        add(items, add(row(12), expand(self.menu_version), self.menu_home_key))
        self.refresh_menu_update()
        popup.set_child(items)
        popup.controls = (*self.navigation.values(), *self.utility_actions.values(), self.course_menu_item)
        popup.connect("closed", self.restore_workout_focus)
        quick_menu.set_popover(popup)
        bar.append(expand(box()))
        self.layout_tag = row(4, "reference-layouts")
        self.layout_chips = {lang: text(lang, "reference-layout") for lang in ("EN", "RU")}
        add(self.layout_tag, *self.layout_chips.values())
        self.show_layout()
        self.layout_tag.set_valign(Gtk.Align.CENTER)
        self.layout_tag.set_tooltip_text("Активная раскладка клавиатуры. Переключите её системным сочетанием.")
        bar.append(self.layout_tag)
        self.update_indicator = button("", self.open_updates, "reference-quiet", "studio-update-indicator")
        self.update_indicator.set_valign(Gtk.Align.CENTER)
        self.update_indicator.set_visible(False)
        bar.append(self.update_indicator)
        self.apply_reference_theme()
        controls = row(1, "reference-window-controls")
        controls.set_valign(Gtk.Align.CENTER)
        maximize = lambda: self.window.unmaximize() if self.window.is_maximized() else self.window.maximize()
        self.window_action_controls = {}
        for caption, name, action, field in (("−", "Свернуть", self.window.minimize, "restrictMouseMinimize"),
                                             ("□", "Развернуть", maximize, "restrictMouseMaximize"),
                                             ("×", "Закрыть", self.window.close, "restrictMouseClose")):
            control = self.window_action_controls[field] = button(caption, action)
            self.guard_mouse_button(controls, control, field)
            bind_name(control, name)
            control.set_tooltip_text(name)
            controls.append(control)
        bar.append(controls)
        self.reference_title_handle = handle
        self.reference_home_header = bar
        self.window.set_titlebar(handle)

    def set_lesson_header(self, active=False):
        self.window.set_size_request(360, 260)
        self.reference_title_handle.set_visible(not active)
        titlebar = self.window.get_titlebar()
        if titlebar is not None:
            titlebar.set_visible(not active)

    def update_can_navigate(self):
        return not (self.workout or self.recording or self.lab and self.lab.active)

    def open_updates(self):
        if self.update_can_navigate():
            self.navigate("updates")
            if self.update_card:
                self.update_card.action.grab_focus()

    def open_menu_updates(self, popup):
        popup.popdown()
        self.open_updates()
        if self.mode == "updates" and self.update_card and self.update_can_navigate():
            if self.updater.state["state"] in ("idle", "current", "available", "ready"):
                self.update_card.activate()

    def refresh_menu_update(self):
        caption = ""
        if self.updater:
            phase = self.updater.state["state"]
            target = self.updater.target
            caption = {
                "idle": "Проверить", "current": "Проверить",
                "available": f"Обновить до {target}", "ready": "Перезапустить",
                "checking": "Проверяем…", "downloading": "Загружаем…",
                "verifying": "Проверяем архив…", "installing": "Устанавливаем…",
                "error": "Подробнее",
            }.get(phase, "")
        menu_update = self.utility_actions["updates"]
        status = "Обновления" + (f" · {caption}" if caption else "")
        bind_name(menu_update, status)
        menu_update.set_tooltip_text(status)

    def refresh_update(self):
        state = self.updater.state["state"]
        available = state in ("available", "ready")
        self.update_indicator.set_visible(available)
        if available:
            self.update_indicator.set_label("Перезапуск" if state == "ready" else "Обновление")
            label = f"Версия {self.updater.target} готова к запуску" if state == "ready" else f"Доступна версия {self.updater.target}"
            bind_name(self.update_indicator, label)
            self.update_indicator.set_tooltip_text(label)
        if self.update_card:
            self.update_card.refresh()
        self.refresh_menu_update()
        self.refresh_dashboard_update()

    def restart_updated(self):
        if self.mode not in ("settings", "updates") or not self.update_can_navigate() or self.updater.state["state"] != "ready":
            return
        self.restart_entry = self.updater.state["entry"]
        self.window.close()

    def show_layout(self):
        for name, chip in self.layout_chips.items():
            if name == self.layout:
                chip.add_css_class("active")
            else:
                chip.remove_css_class("active")

    def apply_reference_theme(self):
        light = self.workout == "typing" and self.typing_exam_light
        if light != self.window.has_css_class("reference-light"):
            if self.theme_crossfade:
                self.theme_crossfade.begin()
            if light:
                self.window.add_css_class("reference-light")
            else:
                self.window.remove_css_class("reference-light")
        stage = getattr(self, "typing_arcade", None)
        if stage and stage.light != light:
            stage.light = light
            stage.queue_draw()
        if self.lab:
            self.lab.desktop.queue_draw()

    def active_control_popup(self):
        menus = [self.navigation_menu]
        if self.lab:
            menus.append(self.lab.settings_menu)
        for menu in menus:
            popup = menu.get_popover()
            if popup.get_mapped():
                return popup
        return None

    def dismiss_control_popup(self, gesture, _presses, x, y):
        popup = self.active_control_popup()
        if not popup or gesture.get_current_event().get_surface() != self.window.get_surface():
            return
        if inside_widget(self.window.pick(x, y, Gtk.PickFlags.DEFAULT), popup.get_parent()):
            return
        # Dismiss without invoking any action under the menu.
        gesture.set_state(Gtk.EventSequenceState.CLAIMED)
        popup.popdown()

    def restore_workout_focus(self, *_):
        if getattr(self.selection, "navigation_practice", False) and self.window.is_active():
            self.selection.focus_editor()
        elif self.workout and not self.paused and self.window.is_active():
            (self.typing_hero if self.workout == "typing" else self.hero).grab_focus()

    def lab_desktop_profile(self):
        return "windows" if self.library.get("desktopProfile") == "windows" else "ubuntu"

    def return_live_catalog(self, module=None):
        self.navigate("circle" if self.lab and self.lab.route_kind == "circle" else "home")

    def legacy_live_enabled(self):
        return bool((self.call("lab-catalog", menuOnly=True) or {}).get("legacyTraining", False))

    def open_reference_module(self, module, launch=None):
        if self.workout or self.lab and self.lab.active or not self.ensure_menu_engine():
            return
        catalog = self.call("lab-catalog", desktopProfile=self.lab_desktop_profile(), menuOnly=True)
        if catalog is None:
            return
        if not catalog.get("legacyTraining", False):
            allowed = any(course.get("id") == module and course.get("available", False)
                          for course in catalog.get("classes", ()))
            if allowed and launch is None:
                self.selection_module = module
                self.navigate("selection-catalog")
            return
        circle = bool((launch or {}).get("circle"))
        environment = "windows" if circle else self.lab_desktop_profile()
        if launch is None:
            options = self.call("mode-options", scope="live", mode=environment + "/" + module)
            if options is None:
                return
            if options["configured"]:
                launch = {"level": options["level"], "guidance": options["variant"],
                          "actions": options["length"], "time": options["timer"], "mission": options["mission"]}
        self.navigate("lab", circle=circle, lab_profile=environment)
        if self.lab is None:
            return
        lab = self.lab
        lab.direct_module = module
        lab.default_course_budget = launch is None
        lab.adaptive_guide = launch is None or launch.get("guidance") == 2
        lab.exam_requested = bool((launch or {}).get("exam_mode"))
        lab.route_kind = (launch or {}).get("route_kind") or (
            "exam" if (launch or {}).get("exam") else "circle" if circle
            else "mission" if (launch or {}).get("mission") else "course")
        index = next((i for i, item in enumerate(lab.classes) if item["id"] == module), None)
        if index is None:
            self.return_live_catalog(module)
            self.message("Этот учебный режим сейчас недоступен.")
            return
        lab.picker.set_selected(index)
        defaults = launch or {}
        for name, picker in (("level", lab.level), ("guidance", lab.mode),
                             ("actions", lab.limit), ("time", lab.time_limit)):
            picker.set_selected(0 if name == "guidance" and lab.adaptive_guide else defaults.get(name, 0))
        target = defaults.get("mission", "")
        selected = next((i for i, (k, _) in enumerate(lab.choices) if k == target), None)
        if selected is None:
            self.return_live_catalog(module)
            self.message("Поручение недоступно.")
            return
        if selected is not None:
            lab.mission_picker.set_selected(selected)
        lab.prep.set_visible(False)
        # Let a physical Enter release settle before shortcut capture takes over.
        def begin():
            if self.lab is lab:
                lab.start()
                if not lab.active:
                    message = self.banner.get_label()
                    self.return_live_catalog(module)
                    if message:
                        self.message(message)
            return GLib.SOURCE_REMOVE
        if environment == lab.desktop_profile:
            GLib.idle_add(begin)
        else:
            self.return_live_catalog(module)

    def live_environment_selector(self):
        active = self.lab_desktop_profile()
        choices = row(0, "typing-languages", "live-os-choices")
        choices.set_accessible_role(Gtk.AccessibleRole.GROUP)
        bind_name(choices, "Система для тренировки")
        choices.set_valign(Gtk.Align.CENTER)
        controls = {}
        self.live_os_choices = controls

        def choose(chosen):
            if chosen == active:
                controls[active].set_active(True)
                return
            updated = self.call("settings", desktopProfile=chosen)
            if updated and updated.get("desktopProfile") == chosen:
                self.library = updated
                self.navigate("home", manual=False)
                self.live_os_choices[chosen].grab_focus()
            else:
                controls[active].set_active(True)

        for key, title in (("ubuntu", "Ubuntu"), ("windows", "Windows")):
            control = Gtk.ToggleButton(label=title)
            control.add_css_class("typing-language-choice")
            control.connect("clicked", lambda _, profile=key: choose(profile))
            if controls:
                control.set_group(controls["ubuntu"])
            bind_name(control, title)
            if key == active:
                control.add_css_class("selected")
                control.set_active(True)
            choices.append(control)
            controls[key] = control
        return choices

    def build_updates(self):
        self.page.add_css_class("studio-settings")
        back = button("‹ Назад", lambda: self.navigate(self.utility_return), "reference-quiet")
        self.page.append(catalog_heading("Обновления", back=back))
        if self.updater:
            self.update_card = UpdateCard(self.updater, self.restart_updated)
            self.page.append(self.update_card)
        else:
            version = app_update.package_version()
            message = ("Предварительные версии устанавливаются вручную со страницы выпуска."
                       if app_update.is_beta(version) else "Проверка обновлений отключена.")
            self.page.append(add(box(Gtk.Orientation.VERTICAL, 5, "studio-settings-card"),
                                 text(f"Nabirashka {version}", "journey-name"),
                                 text(message, "journey-caption", wrap=True)))

    def build_components(self):
        self.page.add_css_class("studio-settings")
        back = button("‹ Настройки", lambda: self.navigate("settings"), "reference-quiet")
        self.page.append(catalog_heading("Словари", back=back))
        self.page.append(text("Встроенные словари RU и EN готовы к работе. Добавьте свои слова для разбора ошибок.",
                              "journey-caption", wrap=True))
        status = self.call("typing-dictionaries")
        if not status or self.engine.storage_error:
            def retry():
                if self.ensure_menu_engine():
                    self.navigate("components")
            self.page.append(button("Повторить загрузку", retry, "reference-quiet"))
            return
        bounds = text(
            f"Файл .txt в UTF-8, до {status['maxBytes'] // 1024} КБ. "
            f"От {status['minWords']} до {status['maxWords']} разных слов по "
            f"{status.get('minWordLength', 2)}–{status.get('maxWordLength', 24)} буквы. "
            "Разделяйте слова пробелами или переносами строк.", "journey-caption", wrap=True)
        self.page.append(bounds)
        self.dictionary_controls = {}
        cards = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True,
                            min_children_per_line=1, max_children_per_line=2,
                            column_spacing=12, row_spacing=12)
        cards.add_css_class("settings-columns")
        for entry in status["dictionaries"]:
            layout = entry["layout"]
            count = entry["customWords"]
            title = {"RU": "Русский словарь", "EN": "Английский словарь"}[layout]
            description = f"Добавлено слов: {count}" if count else "Встроенный словарь"
            badge = text(layout, "settings-icon", "settings-blue", "settings-layout")
            name = add(row(9), badge, text(title, "journey-name"))
            detail = Gtk.Label(label=description, xalign=0, accessible_role=Gtk.AccessibleRole.STATUS)
            detail.add_css_class("journey-caption")
            choose = button("Заменить файл" if count else "Установить из файла",
                            lambda lang=layout: self.choose_dictionary_file(lang, status["maxBytes"]), "reference-primary")
            remove = button("Удалить дополнение", lambda lang=layout: self.change_dictionary(lang), "reference-quiet")
            remove.set_visible(bool(count))
            for control, action in ((choose, "Выбрать файл"), (remove, "Удалить дополнение")):
                bind_name(control, f"{title} · {action}")
            self.dictionary_controls[layout] = (choose, remove)
            controls = add(row(8), choose, remove)
            card = box(Gtk.Orientation.VERTICAL, 8, "studio-settings-card")
            add(card, name, detail, controls)
            slot = Gtk.FlowBoxChild()
            slot.set_focusable(False)
            slot.set_child(card)
            cards.append(slot)
        self.page.append(cards)

    def choose_dictionary_file(self, layout, max_bytes):
        if self.dictionary_chooser or self.mode != "components" or not self.update_can_navigate():
            return
        dialog = Gtk.FileChooserNative.new(f"Выберите словарь {layout}", self.window, Gtk.FileChooserAction.OPEN,
                                           "Установить", "Отмена")
        plain_text = Gtk.FileFilter()
        plain_text.set_name("Текстовые файлы (.txt)")
        plain_text.add_pattern("*.[tT][xX][tT]")
        dialog.add_filter(plain_text)
        dialog.set_modal(True)
        self.dictionary_chooser = dialog

        def selected(chooser, response):
            self.dictionary_chooser = None
            try:
                if response != Gtk.ResponseType.ACCEPT or self.mode != "components" or not self.update_can_navigate():
                    return
                file = chooser.get_file()
                path = file.get_path() if file else None
                if not path or Path(path).suffix.lower() != ".txt":
                    self.message("Выберите текстовый файл .txt на компьютере.")
                    return
                try:
                    content = read_review_dictionary(path, max_bytes)
                except UnicodeDecodeError:
                    self.message("Сохраните словарь как текст UTF-8 и попробуйте снова.")
                    return
                except OSError:
                    self.message("Не удалось прочитать файл словаря.")
                    return
                except ValueError as error:
                    self.message(str(error))
                    return
                self.change_dictionary(layout, content)
            finally:
                chooser.destroy()

        dialog.connect("response", selected)
        dialog.show()

    def change_dictionary(self, layout, content=None):
        if self.mode != "components" or not self.update_can_navigate() or not self.ensure_menu_engine():
            return
        operation = "typing-dictionary-remove" if content is None else "typing-dictionary-install"
        fields = {"layout": layout} if content is None else {"layout": layout, "content": content}
        result = self.call(operation, **fields)
        if result and not self.engine.storage_error:
            self.navigate("components")
            if layout in self.dictionary_controls:
                self.dictionary_controls[layout][0].grab_focus()

    def build_settings(self):
        self.page.add_css_class("studio-settings")
        content = box(Gtk.Orientation.VERTICAL, 14)
        content.set_halign(Gtk.Align.CENTER)
        content.set_hexpand(True)
        self.fit_page_width(self.page, content)
        self.page.append(content)
        back = button("‹ Назад", lambda: self.navigate(self.utility_return), "reference-quiet")
        content.append(catalog_heading("Настройки", back=back))
        if self.updater:
            self.update_card = UpdateCard(self.updater, self.restart_updated)
            content.append(self.update_card)
        def section(title, glyph, tone):
            group = box(Gtk.Orientation.VERTICAL, 8, "studio-settings-card")
            badge = ReferenceGlyph(glyph, 18)
            badge.add_css_class("settings-icon")
            badge.add_css_class(tone)
            group.append(add(row(9), badge, text(title, "journey-name")))
            return group

        def columns(left, right):
            layout = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True,
                                 min_children_per_line=1, max_children_per_line=2,
                                 column_spacing=12, row_spacing=12)
            layout.add_css_class("settings-columns")
            for child in (left, right):
                slot = Gtk.FlowBoxChild()
                slot.set_focusable(False)
                slot.set_child(child)
                layout.append(slot)
            return layout

        aids = section("Подсказки в занятии", "hand", "settings-blue")
        table = Gtk.Grid(column_spacing=12, row_spacing=8)
        table.add_css_class("panel-inset")
        table.attach(text("Печать и клавиши", "journey-caption"), 1, 0, 1, 1)
        live_header = text("Live", "journey-caption")
        live_header.set_xalign(.5)
        table.attach(live_header, 2, 0, 1, 1)
        self.aid_controls = {}
        for index, (label, basic, live) in enumerate((
                ("Клавиатура", ("keys", "showKeys"), ("liveKeys", "liveShowKeys")),
                ("Руки", ("hands", "showHands"), ("liveHands", "liveShowHands"))), 1):
            table.attach(expand(text(label, "studio-field")), 0, index, 1, 1)
            for column, (key, prop) in enumerate((basic, live), 1):
                table.attach(self.aid_setting(label + (" в Live" if column == 2 else " в печати и сочетаниях"), key, prop),
                             column, index, 1, 1)
        aids.append(table)
        mistake = self.aid_setting("Подсвечивать неверную клавишу", "mistakeKeys", "showMistakeKey")
        aids.append(add(row(10), expand(text("Подсвечивать неверную клавишу", "studio-field")), mistake))
        pause_seconds = bind_name(dropdown(["Выключена", *[f"{i} с" for i in range(1, self.typing_error_pause_max() + 1)]]),
                                  "Усложнение после ошибки")
        pause_seconds.set_selected(self.typing_error_pause_seconds())
        def update_pause(widget, _):
            seconds = widget.get_selected()
            if seconds <= self.typing_error_pause_max() and seconds != self.typing_error_pause_seconds():
                self.save_typing_error_pause(seconds)
                widget.set_selected(self.typing_error_pause_seconds())
        pause_seconds.connect("notify::selected", update_pause)
        aids.append(add(box(gap=3), text("Усложнение после ошибки", "journey-caption"), pause_seconds))

        hardware = section("Клавиатура", "count", "settings-purple")
        hardware_pickers = {}
        for key, label, labels, values in (
                ("keyboardProfile", "Модель экранной клавиатуры", tuple(item["title"] for item in self.library["keyboardProfiles"]), tuple(item["id"] for item in self.library["keyboardProfiles"])),
                ("fnMode", "Верхний ряд F1–F12", ("Мультимедиа без Fn", "F1–F12 без Fn"), ("hotkeys", "functions")),
                ("monochromeKeyboard", "Цвет клавиатуры", ("Цветные зоны", "Только нужные клавиши"), (False, True))):
            picker = bind_name(dropdown(labels), label)
            if key == "keyboardProfile":
                self.keyboard_profile_picker = picker
            hardware_pickers[key] = picker
            picker.set_selected(values.index(self.library.get(key)) if self.library.get(key) in values else 0)
            def update(widget, _, name=key, variants=values):
                selected = widget.get_selected()
                if selected < len(variants) and variants[selected] != self.library.get(name):
                    changed = self.call("settings", **{name: variants[selected]})
                    if changed and not self.engine.storage_error:
                        self.library = changed
                    else:
                        current = self.library.get(name)
                        widget.set_selected(variants.index(current) if current in variants else 0)
                    hardware_pickers["fnMode"].set_sensitive(self.library.get("keyboardProfile") == "matebook-d16")
            picker.connect("notify::selected", update)
            hardware.append(add(box(gap=4), text(label, "journey-caption"), picker))
        hardware_pickers["fnMode"].set_sensitive(self.library.get("keyboardProfile") == "matebook-d16")
        content.append(columns(hardware, aids))
        mouse = section("Управление мышью", "hand", "settings-blue")
        mouse.append(text("Не выполнять эти действия по клику в основном окне Набирашки. Клавиатура работает как раньше. "
                          "Док, панель задач, системные меню и другие окна не меняются.", "journey-caption", wrap=True))
        self.mouse_restriction_controls = {}
        for field, caption in MOUSE_RESTRICTIONS:
            control = Gtk.CheckButton(label=caption)
            control.set_active(self.mouse_restricted(field))
            control.set_sensitive(not self.mouse_restrictions_bypassed)
            control.connect("toggled", lambda widget, key=field: self.change_mouse_restriction(key, widget.get_active()))
            control.connect("notify::has-focus", lambda widget, _: reveal_setting(widget) if widget.has_focus() else None)
            self.mouse_restriction_controls[field] = control
            mouse.append(control)
        reset = button("Снять все ограничения · " + MOUSE_RESET_CHORD, self.reset_mouse_restrictions, "reference-quiet")
        reset.set_halign(Gtk.Align.START)
        mouse.append(reset)
        if self.mouse_restrictions_bypassed:
            mouse.append(text("Приложение запущено без ограничений мыши.", "journey-caption", wrap=True))
        content.append(mouse)
        self.shortcut_length_picker = None
        presets = self.call("shortcut-presets") if self.ensure_menu_engine() else None
        if presets and "sessionLength" in presets:
            hotkeys = section("Горячие клавиши", "count", "settings-rose")
            lengths = list(range(presets["minimumLength"], presets["maximumLength"] + 1, presets["lengthStep"]))
            length_label = "Заданий в серии набора"
            picker = bind_name(dropdown([str(length) for length in lengths]), length_label)
            self.shortcut_length_picker = picker
            saved_length = presets["sessionLength"]
            picker.set_selected(lengths.index(saved_length))

            def save_shortcut_length(control, _):
                nonlocal saved_length
                selection = control.get_selected()
                if selection >= len(lengths) or lengths[selection] == saved_length:
                    return
                result = self.call("shortcut-preset-settings", sessionLength=lengths[selection])
                if result and not self.engine.storage_error:
                    saved_length = result["sessionLength"]
                control.set_selected(lengths.index(saved_length))

            picker.connect("notify::selected", save_shortcut_length)
            hotkeys.append(add(row(10), expand(text(length_label, "studio-field", wrap=True)), picker))
            content.append(hotkeys)
        effects = section("Оформление и эффекты", "moon", "settings-rose")
        options = box(gap=8)
        scale_picker = bind_name(dropdown(["Автоматически" if value == 0 else f"{value}%" for value in PERCENTAGES]),
                                 "Масштаб интерфейса")
        self.scale_picker = scale_picker
        scale_picker.set_selected(PERCENTAGES.index(self.ui_scale.percent))
        self.scale_status_label = text("", "journey-caption", wrap=True)
        self.retry_scale = button("Повторить сохранение", self.retry_scale_setting, "reference-quiet")
        self.retry_scale.set_halign(Gtk.Align.START)
        self.retry_scale.connect("notify::has-focus", lambda action, _:
                                 reveal_setting(action.get_parent()) if action.has_focus() else None)
        def change_scale(picker, _):
            index = picker.get_selected()
            if index < len(PERCENTAGES):
                self.ui_scale.set_percent(PERCENTAGES[index])
                self.update_scale_status()
                reveal_setting(picker.get_parent())
        scale_picker.connect("notify::selected", change_scale)
        options.append(add(box(gap=4), text("Масштаб интерфейса", "journey-caption"), scale_picker,
                           self.scale_status_label, self.retry_scale))
        self.update_scale_status()
        for label, key, fallback in (("Эффекты в занятиях", "typingVisualEffects", True),
                                     ("Анимация по краям", "typingSideAnimation", True),
                                     ("Краска", "typingPaint", False), ("Звук", "typingSounds", False)):
            options.append(add(row(10), expand(text(label, "studio-field")), self.aid_setting(label, key, key, fallback)))
        status = text("Предпросмотр", "journey-caption")
        status.set_xalign(.5)
        stage, preview = arcade_stage(status, bezel=True)
        stage.add_css_class("panel-inset")
        stage.set_size_request(-1, 72)
        controls = row(8)
        def sample(label, sound, steps):
            status.set_label(label)
            preview.observe(0, 0)
            preview.observe(steps, int(steps == 0), int(steps == 12),
                            enabled=self.library.get("typingVisualEffects", True),
                            light=self.window.has_css_class("reference-light"))
            self.play_effect(sound)
        for label, sound, steps in (("Нажатие", "blip", 1), ("Ошибка", "boom", 0), ("Завершение", "fireworks", 12)):
            controls.append(button(label, lambda l=label, s=sound, n=steps: sample(l, s, n), "reference-quiet"))
        effects.append(columns(options, add(box(gap=6), stage, controls)))
        content.append(effects)
        self.dictionary_settings = button("Словари", lambda: self.navigate("components"), "reference-quiet")
        bind_name(self.dictionary_settings, "Словари для работы над ошибками")
        content.append(add(box(gap=0), self.dictionary_settings))
        diagnostics = Gtk.Expander(label="Диагностика")
        check_status = text("", "reference-config-caption", wrap=True)
        check_status.set_wrap_mode(Pango.WrapMode.WORD_CHAR)
        check_status.set_selectable(True)
        check = button("Запустить автопроверку", self.run_checks, "reference-quiet")
        check.set_halign(Gtk.Align.START)
        expander_content(diagnostics, add(box(gap=6), check, check_status))
        diagnostics.connect("notify::expanded", lambda group, _: reveal_setting(group) if group.get_expanded() else None)
        self.check_widgets = (diagnostics, check, check_status)
        self.refresh_checks()
        diagnostics.add_css_class("settings-diagnostics")
        content.append(add(box(Gtk.Orientation.VERTICAL, 0, "studio-settings-card"), diagnostics))
        back.grab_focus()

    def mouse_restricted(self, field):
        return (not self.mouse_restrictions_bypassed and not self.mouse_reset_pending
                and self.library.get(field) is True)

    def guard_mouse_button(self, scope, widget, field):
        # Claim the sequence on an ancestor, before the Gtk.Button's own
        # capture controller. A controller on the button is already too late.
        guard = Gtk.GestureClick(button=0, propagation_phase=Gtk.PropagationPhase.CAPTURE)

        def pressed(gesture, _count, x, y):
            if (self.mouse_restricted(field) and gesture.get_current_sequence() is None
                    and inside_widget(scope.pick(x, y, Gtk.PickFlags.DEFAULT), widget)):
                gesture.set_state(Gtk.EventSequenceState.CLAIMED)

        guard.connect("pressed", pressed)
        scope.add_controller(guard)

    def sync_mouse_restriction_controls(self):
        if self.mode == "settings":
            for field, widget in self.mouse_restriction_controls.items():
                widget.set_active(self.mouse_restricted(field))

    def change_mouse_restriction(self, field, enabled):
        if self.mouse_restricted(field) == enabled:
            return
        payload = ({key: False for key, _ in MOUSE_RESTRICTIONS} if self.mouse_reset_pending else {})
        payload[field] = enabled
        updated = self.call("settings", **payload)
        if updated and not self.engine.storage_error:
            self.library = updated
            self.mouse_reset_pending = False
        self.sync_mouse_restriction_controls()

    def reset_mouse_restrictions(self):
        # If profile storage is unavailable, mouse access is still restored now.
        self.mouse_reset_pending = True
        updated = self.call("settings", **{field: False for field, _ in MOUSE_RESTRICTIONS})
        if updated and not self.engine.storage_error:
            self.library = updated
            self.mouse_reset_pending = False
            self.message("Ограничения мыши сняты.")
        else:
            self.message("Ограничения сняты до выхода, но сброс не сохранён. Повторите сброс в настройках.")
        self.sync_mouse_restriction_controls()

    def handle_mouse_reset_key(self, keyval, keycode, modifiers):
        if keycode == self.mouse_reset_keycode:
            return True
        mask = Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK
        if (keyval == Gdk.KEY_F11 and modifiers & Gtk.accelerator_get_default_mod_mask() == mask
                and (self.mouse_reset_pending or any(self.library.get(key) is True for key, _ in MOUSE_RESTRICTIONS))):
            self.mouse_reset_keycode = keycode
            self.reset_mouse_restrictions()
            return True
        return False

    def update_scale_status(self):
        scale = self.ui_scale
        self._last_scale_factor = scale.factor
        message = scale_status(scale.percent, scale.factor, scale.save_error)
        if self.scale_status_label.get_label() != message:
            self.scale_status_label.set_label(message)
            bind_name(self.scale_picker, "Масштаб интерфейса. " + message)
        self.retry_scale.set_visible(scale.save_error)

    def retry_scale_setting(self):
        self.ui_scale.set_percent(self.ui_scale.percent)
        self.update_scale_status()
        if not self.ui_scale.save_error:
            self.scale_picker.grab_focus()

    def aid_setting(self, label, key, prop, default=False):
        control = bind_name(Gtk.Switch(active=bool(self.library.get(prop, default))), label)
        control.set_halign(Gtk.Align.CENTER)
        def changed(widget, _):
            requested = widget.get_active()
            if requested == bool(self.library.get(prop, default)):
                return
            updated = self.call("settings", **{key: requested})
            if updated and not self.engine.storage_error:
                self.library = updated
                if key == "typingSounds" and not requested:
                    self.silence_effects()
            else:
                widget.set_active(not requested)
        control.connect("notify::active", changed)
        self.aid_controls[key] = control
        return control

    def play_effect(self, sound):
        if not self.library.get("typingSounds", False):
            return
        if sound == "blip":
            now = GLib.get_monotonic_time()
            if self.previous_blip_us and now - self.previous_blip_us < 160000:
                sound = "blip-bright"
            self.previous_blip_us = now
        else:
            self.previous_blip_us = 0
        if sound not in self.effect_audio:
            asset = next((p for p in (ROOT / "sound" / (sound + ".wav"), ROOT.parent / "assets" / "sound" / (sound + ".wav"))
                          if p.is_file()), None)
            if asset is None:
                return
            count = 2 if sound == "fireworks" else 4
            self.effect_audio[sound] = [Gtk.MediaFile.new_for_filename(str(asset)) for _ in range(count)]
        pool = self.effect_audio[sound]
        voice = pool.pop(0)
        pool.append(voice)
        voice.set_volume(.46 if sound == "boom" else .62)
        if voice.is_seekable():
            voice.seek(0)
        voice.play()

    def silence_effects(self):
        for pool in self.effect_audio.values():
            for voice in pool:
                voice.pause()

    def practice_effect(self, stage, done, errors, fraction, level, *, active, command, true_type=False, pending=False):
        previous = stage.sample
        previous_pending = stage.pending_error
        stage.observe(done, errors, fraction, level, enabled=active and self.library.get("typingVisualEffects", True),
                      light=self.window.has_css_class("reference-light"), command=command, true_type=true_type, pending=pending)
        if active and previous:
            if errors > previous[1] and (not true_type or pending and not previous_pending):
                self.play_effect("boom")
            elif done > previous[0]:
                self.play_effect("blip")

    def side_animation_enabled(self):
        return self.library.get("typingVisualEffects", True) and self.library.get("typingSideAnimation", True)

    def workout_feedback_action(self, stage, action):
        if action:
            if self.side_animation_enabled():
                stage.mark_activity()
            stage.paint_stroke(action)

    def paint_control(self, stage, restore_focus, outline=None):
        control = Gtk.ToggleButton(label="Краска")
        control.add_css_class("reference-quiet")
        control.set_active(self.library.get("typingPaint", False))
        bind_name(control, "Краска во время занятия")
        control.set_tooltip_text("Верный ввод оставляет краску, ошибка — красный след, пробел очищает участок")

        def toggle(widget):
            requested = widget.get_active()
            if requested != self.library.get("typingPaint", False):
                updated = self.call("settings", typingPaint=requested)
                if updated and not self.engine.storage_error:
                    self.library = updated
                else:
                    widget.set_active(self.library.get("typingPaint", False))
            stage.set_paint(self.library.get("typingPaint", False))
            if outline:
                outline(stage.paint_enabled)
            restore_focus()

        control.connect("toggled", toggle)
        return control

    def configure_live_card(self, module, title, missions, exams, recorded):
        if not self.ensure_menu_engine():
            return
        key = self.lab_desktop_profile() + "/" + module
        editing = False
        def show_configuration():
            nonlocal editing
            settings = self.call("mode-options", scope="live", mode=key)
            if settings is None:
                return
            editing = False
            level.set_selected(settings["level"])
            populate(settings["mission"])
            mode.set_selected(settings["variant"])
            actions.set_selected(settings["length"])
            timer.set_selected(settings["timer"])
            editing = True
            self.reference_catalog_board.set_visible(False)
            self.reference_catalog.set_measure_overlay(layer, True)
            layer.set_visible(True)
            mission.grab_focus()

        menu = button("", show_configuration, "reference-quiet")
        menu.set_child(ReferenceGlyph("gear", 17))
        menu.set_tooltip_text(f"Настроить занятие · {title}")
        bind_name(menu, f"Настроить занятие: {title}")
        page = box(gap=12)
        layer = scroll(page)
        layer.set_visible(False)
        layer.set_hexpand(True)
        layer.set_vexpand(True)
        layer.add_css_class("reference-settings-page")
        self.reference_catalog.add_overlay(layer)

        def close_configuration():
            nonlocal editing
            editing = False
            self.reference_catalog.set_measure_overlay(layer, False)
            layer.set_visible(False)
            self.reference_catalog_board.set_visible(True)
            menu.grab_focus()

        page.add_css_class("reference-settings-inner")
        back = button("‹  К списку Live", close_configuration, "reference-quiet")
        page.append(catalog_heading(title, back=back))
        panel = box(gap=14)
        panel.add_css_class("reference-settings-panel")
        page.append(panel)

        def control(heading, choices):
            widget = bind_name(dropdown(choices), heading)
            widget.add_css_class("reference-config-dropdown")
            widget.set_hexpand(True)
            return widget

        def field(heading, widget):
            return add(box(gap=5), text(heading, "reference-config-caption"), widget)

        mission = control("Упражнение", ())
        level = control("Сложность", ("Основы", "Рабочие приёмы", "Сложный"))
        mode = control("Режим", ("По шагам", "Самостоятельно", "Разбор и закрепление"))
        actions = control("Лимит действий", ("Без лимита", "20 действий", "40 действий", "60 действий", "100 действий"))
        timer = control("Таймер", ("Без таймера", "3 минуты", "10 минут"))
        left = box(Gtk.Orientation.VERTICAL, 12, "panel-inset")
        right = box(Gtk.Orientation.VERTICAL, 12, "panel-inset")
        add(left, text("Задание", "reference-settings-section"),
            field("Поручение", mission), field("Сложность", level))
        duration = Gtk.Grid(column_homogeneous=True, column_spacing=12)
        duration.attach(field("Действия", actions), 0, 0, 1, 1)
        duration.attach(field("Таймер", timer), 1, 0, 1, 1)
        add(right, text("Тренировка", "reference-settings-section"), field("Подсказки", mode), duration)
        columns = Gtk.Grid(column_spacing=12, column_homogeneous=True)
        columns.attach(left, 0, 0, 1, 1)
        columns.attach(right, 1, 0, 1, 1)
        panel.append(columns)
        choices = []

        def launch(exam=False):
            selected = mission.get_selected()
            if selected >= len(choices):
                return
            mission_id = choices[selected]["id"]
            self.open_reference_module(module, launch={"level": level.get_selected(),
                "guidance": 1 if exam else mode.get_selected(),
                "actions": 0 if exam else actions.get_selected(), "time": 0 if exam else timer.get_selected(),
                "mission": mission_id, "exam_mode": exam,
                "route_kind": "recorded-loop" if mission_id in recorded else None})

        start = button("Начать", launch, "reference-primary")
        exam_start = button("Экзамен по маршруту", lambda: launch(True), "reference-quiet")
        exam_start.set_tooltip_text("Выбранный маршрут без ответов. Третья подсказка завершает экзамен.")
        def start_knowledge_exam():
            if level.get_selected() in exams:
                self.open_reference_module(module, {"exam": True, "level": level.get_selected(), "guidance": 1})
        knowledge = button("Проверка сочетаний", start_knowledge_exam, "reference-quiet")
        knowledge.set_visible(bool(exams))
        def show_knowledge_status():
            info = exams.get(level.get_selected())
            knowledge.set_sensitive(bool(info))
            if info:
                tip = f'Экзамен без симуляции · {info["total"]} заданий, для зачёта {info["required"]}.'
                if info.get("bestCorrect") is not None:
                    tip += f' Лучший результат: {info["bestCorrect"]} из {info["total"]}.'
                knowledge.set_tooltip_text(tip)
        launch_actions = add(row(8), knowledge, exam_start, start)
        launch_actions.set_halign(Gtk.Align.END)
        def populate(chosen=""):
            matching = [m for m in missions if m["app"] == module and m["level"] == level.get_selected()]
            choices[:] = [{"id": "", "title": "Последовательная практика"}] + matching
            mission.set_model(Gtk.StringList.new([recorded.get(m["id"], m["title"]) for m in choices]))
            mission.set_selected(next((i for i, m in enumerate(choices) if m["id"] == chosen), 0))
            show_knowledge_status()

        def persist(*_):
            selected = mission.get_selected()
            if editing and selected < len(choices):
                self.call("mode-options", scope="live", mode=key, level=level.get_selected(),
                          length=actions.get_selected(), timer=timer.get_selected(),
                          variant=mode.get_selected(), mission=choices[selected]["id"])

        def change_level(*_):
            nonlocal editing
            was_editing, editing = editing, False
            try:
                populate()
            finally:
                editing = was_editing
            persist()

        level.connect("notify::selected", change_level)
        for picker in (mission, mode, actions, timer):
            picker.connect("notify::selected", persist)
        populate()
        panel.append(launch_actions)
        self.home_configure_exam[module] = exam_start
        self.home_configure_knowledge[module] = knowledge

        # Let a native dropdown consume Escape before the outer settings page
        # handles it. The second Escape, in the page itself, returns to the card.
        escape = Gtk.EventControllerKey()
        def handle_escape(_controller, keyval, _keycode, _state):
            if keyval == Gdk.KEY_Escape:
                close_configuration()
                return True
            return False
        escape.connect("key-pressed", handle_escape)
        layer.add_controller(escape)
        self.home_configure[module] = (menu, mission, level, mode, actions, timer, start)
        return menu

    @staticmethod
    def module_progress(course, skills):
        module = course["id"]
        shortcuts = {task["id"] for task in course["shortcuts"]}
        prefix = f"lab/{module}/"
        confirmed = {item["key"][len(prefix):] for item in skills if item.get("confirmed") and item["key"].startswith(prefix)}
        confirmed.update(course.get("learnedShortcutIds", ()))
        return (len(shortcuts & confirmed), len(shortcuts))

    def fit_page_width(self, parent, content, maximum=1120, *, dashboard=False):
        # A non-painting GTK resize observer keeps the centered column fluid.
        observer = Gtk.DrawingArea()
        observer.set_content_height(1)
        observer.set_can_target(False)
        observer.set_hexpand(True)
        def resize(_area, width, _height):
            target = min(maximum, max(1, width))
            if content.get_size_request().width != target:
                content.set_size_request(target, -1)
            if dashboard:
                available_height = self.window.get_height() / max(.35, self.ui_scale.factor)
                top_space = round(max(0, min(80, (available_height - 720) * .30)))
                if observer.get_margin_bottom() != top_space:
                    def apply_margin():
                        if observer.get_parent() is not None:
                            observer.set_margin_bottom(top_space)
                        return GLib.SOURCE_REMOVE
                    GLib.idle_add(apply_margin)
        observer.connect("resize", resize)
        parent.append(observer)

    def dashboard_art(self, kind):
        # Original, generic keyboard and editor illustrations in each card's accent.
        def draw(_widget, cr, width, height):
            cr.save()
            cr.translate((width - 140) / 2, (height - 82) / 2)
            colors = {"typing": (.99, .75, .40), "shortcuts": (.83, .61, .94), "live": (.48, .85, .72)}
            color = colors[kind]
            def rect(x, y, w, h, rgba, radius=4):
                cr.new_sub_path(); cr.arc(x+w-radius, y+radius, radius, -math.pi/2, 0)
                cr.arc(x+w-radius, y+h-radius, radius, 0, math.pi/2)
                cr.arc(x+radius, y+h-radius, radius, math.pi/2, math.pi)
                cr.arc(x+radius, y+radius, radius, math.pi, 3*math.pi/2); cr.close_path()
                cr.set_source_rgba(*rgba); cr.fill()
            if kind == "typing":
                rect(4, 10, 132, 64, (*color, .20), 8)
                for row_index in range(3):
                    for col in range(7):
                        x, y = 12 + col * 17, 18 + row_index * 14
                        rect(x, y+2, 13, 10, (*color, .20))
                        rect(x, y, 13, 10, (*color, .93 if (row_index, col) in ((1, 2), (1, 4)) else .47))
                rect(43, 61, 54, 6, (*color, .72), 3)
            elif kind == "shortcuts":
                for x, w, label in ((8, 63, "Ctrl"), (88, 42, "C")):
                    rect(x, 20, w, 49, (*color, .35), 7)
                    rect(x, 15, w, 49, (*color, .90), 7)
                    cr.set_source_rgba(.15, .09, .20, 1); cr.select_font_face("Roboto")
                    cr.set_font_size(19 if label == "Ctrl" else 22)
                    ext = cr.text_extents(label); cr.move_to(x+(w-ext.width)/2-ext.x_bearing, 45-ext.y_bearing/2)
                    cr.show_text(label)
                cr.set_source_rgba(*color, .95); cr.set_line_width(2.5)
                cr.move_to(76, 39); cr.line_to(83, 39); cr.move_to(79.5, 35.5); cr.line_to(79.5, 42.5); cr.stroke()
            else:
                rect(9, 8, 122, 67, (*color, .23), 7)
                rect(9, 8, 122, 15, (*color, .72), 7)
                for x in (18, 26, 34):
                    cr.set_source_rgba(.10, .20, .17, .8); cr.arc(x, 15, 2, 0, 2*math.pi); cr.fill()
                for y, x, w, alpha in ((31, 20, 38, .85), (41, 28, 62, .55), (51, 28, 43, .85), (61, 20, 73, .45)):
                    rect(x, y, w, 4, (*color, alpha), 2)
                rect(100, 30, 20, 30, (*color, .22), 3)
            cr.restore()
        art = ReferenceCanvas(draw, 140)
        art.set_size_request(140, 82)
        art.set_halign(Gtk.Align.END)
        return art

    def refresh_dashboard_update(self):
        label = getattr(self, "dashboard_update_status", None)
        if label is None or self.mode != "dashboard":
            return
        state = self.updater.state["state"] if self.updater else "idle"
        target = self.updater.target if self.updater else ""
        caption = {"available": f"Доступна версия {target}", "ready": "Готово к перезапуску",
                   "checking": "Проверяем…", "downloading": "Загружаем…", "verifying": "Проверяем архив…",
                   "installing": "Устанавливаем…", "error": "Подробнее", "current": "Проверить версию" if os.environ.get("NABIRASHKA_UPDATE_OFFLINE") == "1" else "Установлена последняя версия"}.get(state, "Проверить версию")
        label.set_label(caption)

    def build_dashboard(self):
        self.dashboard_cards = {}
        scene = box(Gtk.Orientation.VERTICAL, 0, "dashboard-page")
        content = box(Gtk.Orientation.VERTICAL, 0, "dashboard-content")
        content.set_halign(Gtk.Align.CENTER)
        content.set_valign(Gtk.Align.START)
        content.set_hexpand(True)
        self.fit_page_width(scene, content, dashboard=True)
        content.append(text("Что будем тренировать?", "dashboard-title", wrap=True))
        main = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True, min_children_per_line=1,
                           max_children_per_line=3, column_spacing=14, row_spacing=14)
        main.add_css_class("dashboard-grid")
        main.set_valign(Gtk.Align.START)
        description_heights = Gtk.SizeGroup(mode=Gtk.SizeGroupMode.VERTICAL)
        shortcuts = {page: "Alt+" + key for key, page in self.NAV_SHORTCUTS.items()}
        for kind, title, detail, target in (
            ("typing", "Печать", "Слова, тексты и код на двух раскладках", "typing"),
            ("shortcuts", "Горячие клавиши", "Команды для редактора, браузера и системы", "shortcut-presets"),
            ("live", "Live", "Файлы, браузер, редактор и терминал", "home"),
        ):
            card = button("", lambda dest=target: self.navigate(dest), "dashboard-main-card", "dashboard-" + kind)
            card.set_size_request(220, 0)
            face = box(Gtk.Orientation.VERTICAL, 0)
            artrow = row(0)
            badge = text(shortcuts[target], "dashboard-card-kicker")
            badge.set_halign(Gtk.Align.START)
            badge.set_valign(Gtk.Align.START)
            add(artrow, expand(badge), self.dashboard_art(kind))
            card_title = text(title, "dashboard-card-title", wrap=True)
            card_title.set_max_width_chars(20)
            card_detail = text(detail, "dashboard-card-detail", wrap=True)
            card_detail.set_max_width_chars(25)
            description_heights.add_widget(card_detail)
            card_detail.set_valign(Gtk.Align.START)
            card_detail.set_yalign(0)
            add(face, artrow, card_title, card_detail, text("Открыть  →", "dashboard-card-action"))
            card.set_child(face)
            bind_name(card, f"{title}. {detail}. {shortcuts[target]}")
            self.dashboard_cards[target] = card
            main.append(card)
            card.get_parent().set_focusable(False)
        content.append(main)
        content.append(text("ЕЩЁ В NABIRASHKA", "dashboard-section"))
        utility = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True, min_children_per_line=1,
                              max_children_per_line=4, column_spacing=10, row_spacing=10)
        utility.add_css_class("dashboard-utilities")
        for title, detail, glyph, target in (("Прогресс", "Ваши результаты", "route", "progress"),
                                              ("Настройки", "Под себя", "gear", "settings"),
                                              ("Редактор упражнений", "Свои задания", "edit", "editor"),
                                              ("Обновления", "Проверить версию", "refresh", "updates")):
            card = button("", lambda dest=target: self.navigate(dest), "dashboard-utility")
            card.set_size_request(160, 0)
            labels = box(Gtk.Orientation.VERTICAL, 3)
            subtitle = text(detail, "dashboard-utility-detail", wrap=True)
            heading = text(title, "dashboard-utility-title", wrap=True)
            heading.set_max_width_chars(16)
            subtitle.set_max_width_chars(18)
            add(labels, heading, subtitle)
            icon = ReferenceGlyph(glyph, 23)
            card.set_child(add(row(10), icon, expand(labels), text("↗", "dashboard-utility-arrow")))
            bind_name(card, title)
            if target == "updates":
                self.dashboard_update_status = subtitle
            self.dashboard_cards[target] = card
            utility.append(card)
            card.get_parent().set_focusable(False)
        content.append(utility)
        self.refresh_dashboard_update()
        scene.append(content)
        self.body.append(expand(scroll(scene), True))
        current = self.dashboard_cards.get(self.dashboard_choice, self.dashboard_cards["typing"])
        current.grab_focus()

    def build_home(self, source_module=None):
        scene = Gtk.Overlay()
        scene.add_css_class("reference-home")
        self.reference_catalog = scene
        compact = 0 < self.window.get_height() <= 800
        if compact:
            scene.add_css_class("compact-catalog")
        scene.set_vexpand(True)
        board = box(Gtk.Orientation.VERTICAL, 16, "reference-board")
        board.set_valign(Gtk.Align.START)
        self.reference_catalog_board = board
        catalog = self.call("lab-catalog", desktopProfile=self.lab_desktop_profile(), menuOnly=True) or {}
        legacy = bool(catalog.get("legacyTraining", False))
        if not legacy:
            scene.add_css_class("live-public-home")
            board.set_valign(Gtk.Align.CENTER)
            inset = max(0, (self.window.get_width() - 1250) // 2)
            board.set_margin_start(inset)
            board.set_margin_end(inset)
        classes = catalog.get("classes", ())
        recorded = {item["id"]: item["title"] for item in catalog.get("recordedMissions", ())}
        commands = Gtk.CenterBox()
        if legacy:
            commands.set_center_widget(catalog_heading("Практика без мыши"))
        else:
            intro = box(Gtk.Orientation.VERTICAL, 4, "live-home-intro")
            heading = text("Клавиатура в действии", "live-home-heading")
            subtitle = text("Выберите среду. Счётчики показывают, сколько заданий пройдено целиком.", "live-home-subtitle", wrap=True)
            subtitle.set_lines(2)
            subtitle.set_ellipsize(Pango.EllipsizeMode.END)
            add(intro, heading, subtitle)
            commands.set_start_widget(intro)
        commands.set_end_widget(self.live_environment_selector())
        commands.add_css_class("reference-catalog-head")
        board.append(commands)
        modules = catalog_grid(14, 14)
        modules.add_css_class("reference-modules")
        skills = self.library.get("liveSkills", ())
        self.home_cards = {}
        self.home_configure = {}
        self.home_configure_exam = {}
        self.home_configure_knowledge = {}
        environment = self.lab_desktop_profile()
        available_missions = [m for m in catalog.get("missions", ())
                              if (m.get("desktopProfile") or environment) == environment]
        for index, course in enumerate(classes):
            module, title = course["id"], course["title"]
            exams = {exam["level"]: exam for exam in catalog.get("exams", ()) if exam["app"] == module}
            tile = button("", lambda dest=module: self.open_reference_module(dest), "reference-card", "training-card")
            tile.add_css_class("live-module-card")
            locked = not course.get("available", legacy)
            if locked:
                tile.set_sensitive(False)
                tile.add_css_class("selection-locked")
            tile.set_tooltip_text("Скоро появится" if locked else f'{course["description"]}. Открыть практику')
            if legacy:
                tally, total = self.module_progress(course, skills)
                bind_name(tile, f"{title}. Освоено сочетаний {tally} из {total}. Открыть практику.")
            else:
                caption = course_progress(course, catalog.get("selection") or {})
                bind_name(tile, f"{title}. Скоро появится, недоступно." if locked else
                          f"{title}. {caption}. Открыть практику.")
            detail = text(course["description"], wrap=True)
            detail.set_lines(2)
            detail.set_ellipsize(Pango.EllipsizeMode.END)
            if legacy:
                meter = ArcadeMeter()
                meter.set_valign(Gtk.Align.CENTER)
                meter.update(tally / total if total else 0, index % 3)
                status = row(8)
                add(status, expand(meter), text(f"{tally} из {total}" if tally else "Освоить сочетания", "training-card-label"))
            else:
                status = text("🔒  Скоро появится" if locked else caption, "selection-card-status")
            if not legacy and course.get("icon"):
                glyph = Gtk.CenterBox(orientation=Gtk.Orientation.VERTICAL)
                glyph.set_center_widget(MissionMark(course["icon"], 32))
                glyph.add_css_class("training-card-glyph")
                glyph.set_size_request(48, 48)
                glyph.set_valign(Gtk.Align.CENTER)
            else:
                glyph = self.card_glyph("infinity" if module == "circle" else module, large=True)
            tile.set_child(self.card_face(title, detail, glyph, status, action=not locked))
            self.home_cards[module] = tile
            card_group = Gtk.Overlay(child=tile)
            if legacy:
                settings = self.configure_live_card(module, title, available_missions, exams, recorded)
                settings.add_css_class("live-card-settings")
                settings.set_halign(Gtk.Align.END)
                settings.set_valign(Gtk.Align.START)
                card_group.add_overlay(settings)
            column, line = index % 3, index // 3
            modules.attach(card_group, column, line, 1, 1)
        self.circle_card = self.home_cards.get("circle")
        if classes and legacy:
            circle = button("Мой круг", lambda: self.navigate("circle"), "reference-card", "training-card")
            bind_name(circle, "Мой круг")
            circle.set_child(self.card_face("Мой круг", text("Чередуйте задания из выбранных сред.", wrap=True),
                                            self.card_glyph("infinity", large=True)))
            self.circle_card = circle
            modules.attach(circle, len(classes) % 3, len(classes) // 3, 1, 1)
        modules.set_vexpand(False)
        board.append(modules)
        if not legacy:
            entries = row(12)
            if isinstance(catalog.get("serial"), dict):
                self.broadcast_button = button("", lambda: self.navigate("broadcast"),
                                               "broadcast-entry")
                face = box(Gtk.Orientation.VERTICAL, 2)
                serial = catalog["serial"]
                entry = serial.get("entry") or {}
                name = entry.get("title") or serial["title"]
                detail = entry.get("detail") or "Чикаго, 1984 · Вымышленная история"
                add(face, text(name + "  →", "broadcast-entry-title"),
                    text(detail, "broadcast-entry-detail", wrap=True))
                self.broadcast_button.set_child(face)
                bind_name(self.broadcast_button, name + ". " + detail)
                entries.append(self.broadcast_button)
            self.aircheck_button = button("", self.open_aircheck, "aircheck-entry")
            entry = box(Gtk.Orientation.VERTICAL, 2)
            add(entry, text("Архив 1987  ↗", "aircheck-entry-title"),
                text("Запись WGN · Найдите три кадра", "aircheck-entry-detail"))
            self.aircheck_button.set_child(entry)
            bind_name(self.aircheck_button, "Архив 1987. Хроника и запись WGN. Найдите три кадра")
            self.aircheck_button.set_halign(Gtk.Align.START)
            self.aircheck_button.set_tooltip_text("Хроника двух перерывов в эфире и покадровый просмотр записи WGN")
            entries.append(self.aircheck_button)
            board.append(entries)
        scene.set_child(board)
        self.body.append(expand(scroll(scene), True))
        if not legacy:
            target = self.home_cards.get(source_module)
            if target is None or not target.get_sensitive():
                target = next((card for card in self.home_cards.values() if card.get_sensitive()), None)
            if target is not None:
                target.grab_focus()

    def leave_broadcast(self):
        self.navigate("home")
        def restore():
            target = getattr(self, "broadcast_button", None)
            if self.mode == "home" and target and target.get_mapped(): target.grab_focus()
            return GLib.SOURCE_REMOVE
        GLib.idle_add(restore)

    def open_aircheck(self, focus_target=None):
        """Open the archive without leaving or resuming the current Live pause."""
        from aircheck import AircheckWindow
        focus = focus_target or self.window.get_focus()
        selection = getattr(self, "selection", None)
        lab = getattr(self, "lab", None)
        archive = self.aircheck_window = AircheckWindow(self.window)

        def restore_focus(*_):
            def restore():
                same_view = (getattr(self, "selection", None) is selection and
                             getattr(self, "lab", None) is lab)
                if same_view and focus is not None and focus.get_mapped():
                    focus.grab_focus()
                return GLib.SOURCE_REMOVE
            GLib.idle_add(restore)
            return False

        archive.connect("close-request", restore_focus)
        archive.present()

    def build_selection_catalog(self):
        make_catalog(self, self.selection_catalog)

    def refresh_checks(self):
        if self.check_widgets is None:
            return
        group, control, status = self.check_widgets
        status.set_label(self.check_message)
        status.set_visible(bool(self.check_message))
        if self.check_process and control.has_focus():
            status.grab_focus()
            status.select_region(0, 0)
        control.set_sensitive(self.check_process is None)
        # An unrelated setting may have focus when the subprocess finishes.
        if group.get_expanded():
            reveal_setting(group)

    def run_checks(self):
        # The process belongs to this application. Reopening Settings builds new
        # widgets, so the completion callback must never retain the old page.
        if self.check_process:
            self.refresh_checks()
            return
        data = Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local/share")
        output = data / "TouchTypingStudio/checks" / datetime.now().strftime("%Y%m%d-%H%M%S-%f")
        runner = ROOT / "check.sh"
        try:
            self.check_process = Gio.Subprocess.new([str(runner), "--timed", "--output", str(output)],
                                                   Gio.SubprocessFlags.STDOUT_SILENCE | Gio.SubprocessFlags.STDERR_SILENCE)
        except GLib.Error as error:
            self.check_message = "Не удалось запустить проверку. " + str(error)
            self.refresh_checks()
            return
        self.check_message = ("Автопроверка выполняется в отдельном сеансе GNOME. "
                              "Можно продолжать занятия. Результат появится здесь через несколько минут.")
        self.refresh_checks()

        def completed(process, response):
            from qa_runner import diagnostic_result
            try:
                success = process.wait_check_finish(response)
            except GLib.Error:
                success = False
            self.check_process = None
            self.check_message = diagnostic_result(output / "report.json", success)
            self.refresh_checks()

        self.check_process.wait_check_async(None, completed)

    def message(self, value=""):
        self.banner.set_label(value or "")
        self.banner.set_visible(bool(value))

    def bind_mode_options(self, scope, mode_id, fields):
        """Keep manual choices with the exercise that owns the controls."""
        loading = False
        current = None

        def load(*_):
            nonlocal loading, current
            mode = mode_id()
            if not mode or mode == current:
                return
            settings = self.call("mode-options", scope=scope, mode=mode)
            if settings is None:
                return
            loading = True
            try:
                for field, picker in fields.items():
                    picker.set_selected(settings[field])
                current = mode
            finally:
                loading = False

        def save(picker, _, field):
            if loading or self.workout or self.restoring_mode_options:
                return
            if current and current == mode_id() and picker.get_selected() != Gtk.INVALID_LIST_POSITION:
                self.call("mode-options", scope=scope, mode=current, **{field: picker.get_selected()})

        for field, picker in fields.items():
            picker.connect("notify::selected", save, field)
        return load

    def ensure_menu_engine(self):
        # Recover only on a new launch, never replay an in-flight write.
        if not self.engine.disconnected and self.engine.process.poll() is None:
            return True
        try:
            old = self.engine
            old.close()
            self.engine = Engine(bool(self.smoke))
            self.engine.require_typing_protocol()
            forward, backward = self.sources.bindings()
            self.library = self.engine.call(
                "configure", layout=self.layout, forward=forward, backward=backward,
                dock=self.sources.dock(), desktopBindings=self.sources.desktop_bindings(),
                rightAltMode=self.physical_keyboard.right_alt_mode(), freshAttempts=True)
            if self.engine.storage_error:
                self.message(self.engine.storage_error)
                return False
            self.message()
            return True
        except (OSError, EngineError) as exc:
            if self.engine:
                self.engine.close()
            self.message(f"Не удалось запустить учебный движок: {exc}")
            return False

    def engine_options(self, operation, payload):
        if operation in ("typing-start", "typing-continue", "typing-review-start", "typing-key-review-start"):
            payload["pauseOnError"] = True
        if operation in ("inspect", "shortcut-start", "shortcut-review-start", "lab-start", "typing-start", "typing-continue", "typing-review-start", "typing-key-review-start"):
            payload["physicalHands"] = True
        if operation in ("shortcut-start", "shortcut-review-start"):
            merged = self.physical_keyboard.merged_modifiers()
            payload.update(mergedCtrl="Ctrl" in merged, mergedShift="Shift" in merged)
        if operation in ("configure", "inspect", "shortcut-start", "shortcut-review-start", "lab-start", "typing-start",
                         "typing-continue", "typing-review-start", "typing-key-review-start") or operation in ("lab-key", "typing-physical") and payload.get("key") == "RAlt":
            payload["rightAltMode"] = self.physical_keyboard.right_alt_mode()
        return payload

    def call(self, operation, **payload):
        if operation.startswith(("lab-", "shortcut-")) or operation == "practice-hold":
            self.practice_input.reset()
        try:
            result = self.engine.call(operation, **self.engine_options(operation, payload))
            visible_save_error = (isinstance(result, dict) and operation.startswith("selection-") and
                                  (result.get("saveError") or (result.get("practice") or {}).get("saveError")
                                   or (result.get("report") or {}).get("saveError")))
            if self.engine.storage_error and not visible_save_error:
                self.message(self.engine.storage_error)
            return result
        except EngineError as exc:
            self.message(str(exc))
            return None

    def refresh(self):
        forward, backward = self.sources.bindings()
        result = refresh_library(self.call, self.library, layout=self.layout, forward=forward, backward=backward,
                                 dock=self.sources.dock(), desktopBindings=self.sources.desktop_bindings(),
                                 freshAttempts=True)
        if result:
            self.library = result
        return result is not None

    def pin_exercise(self, kind, mode, title, **options):
        if kind == "typing":
            # These generators start on the active keyboard, regardless of the reading filter.
            layout = self.practice_layout()
            if mode in ("Bilingual", "BilingualDigits", "BilingualSymbols", "Digits", "TopRow", "WordsDigits"):
                layout = self.native_layout() or self.sources.guess(self.layout)
            options.update(layout=layout, exam=mode not in NAVIGATION_TYPING_MODES and self.typing_exam_toggle.get_active())
        elif kind == "navigation":
            options.setdefault("layout", self.practice_layout())
        result = self.call("training-plan", action="pin", kind=kind, mode=mode, title=title, **options)
        if result is not None:
            self.message(f"В плане · {title}   —   Меню → Мой план")

    def pin_command(self):
        skill = next((e["skill"] for e in self.entries if e["skill"]["id"] == self.skill_id), None)
        if skill:
            self.pin_exercise("command", self.skill_id, skill["title"], level=self.tier_picker.get_selected(),
                              count=[10, 20, 30][self.limit_picker.get_selected()])

    def plan_practice(self):
        self.typing_choice = None
        self.typing_section = "free"
        self.navigate("typing")
        self.show_typing_section("free")

    def build_plan(self):
        self.page.append(catalog_heading("Мой план"))
        self.page.append(add(row(10), button("Практика печати", self.plan_practice, "reference-quiet"),
                             button("Горячие клавиши", lambda: self.navigate("shortcut-presets"), "reference-quiet")))
        result = self.call("training-plan")
        if result is None:
            return
        pins = result["pins"]
        self.plan_actions = []
        if not pins:
            self.page.append(text("План пока пуст. Нажмите + на карточке тренировки.", "journey-section-title", wrap=True))
            return
        presets = self.call("shortcut-presets") if any(p["kind"] == "preset" for p in pins) else None
        available = {p["id"]: p for p in (presets or {}).get("presets", []) if p["count"]}
        skills = {e["skill"]["id"]: e["skill"] for e in self.visible_skills()}
        grid = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True,
                           min_children_per_line=1, max_children_per_line=3, column_spacing=8, row_spacing=8)
        grid.set_valign(Gtk.Align.START)
        self.plan_grid = grid
        self.page.append(grid)
        for i, pin in enumerate(pins):
            kind, mode = pin["kind"], pin["mode"]
            source = (available if kind == "preset" else skills).get(mode)
            title = pin["title"] if kind in ("typing", "navigation") else (source or {}).get("title")
            label = title or pin["title"]
            coding = mode in (*PYTHON_PRACTICE_MODES, "GitBasics", "GitAdvanced")
            category = "КОД" if coding else "НАВИГАЦИЯ" if kind == "navigation" else "ПЕЧАТЬ" if kind == "typing" else "КЛАВИШИ"
            badge = text(f"{i+1:02}  {category}", "plan-kicker")
            head = add(row(5), expand(badge))
            if kind not in ("preset", "navigation"):
                choices = PYTHON_LEVELS if kind == "typing" else ("Авто", *PYTHON_LEVELS)
                level = bind_name(dropdown(choices), "Сложность · " + label)
                level.set_selected(pin["level"])
                level.connect("notify::selected", lambda w, _, k=pin["key"]: self.change_plan_level(k, w.get_selected()))
                head.append(level)
            else:
                head.append(text("Курс" if kind == "navigation" else "Набор", "plan-kicker"))
            actions = {}
            self.plan_actions.append(actions)
            foot = row(5)
            for action, caption, name, enabled in (("remove", "−", "Убрать", True), ("up", "↑", "Выше", i > 0),
                                                   ("down", "↓", "Ниже", i+1 < len(pins))):
                control = button(caption, lambda a=action, k=pin["key"]: self.edit_plan(a, k), "plan-mini")
                bind_name(control, name + " · " + label)
                control.set_tooltip_text(name)
                control.set_sensitive(enabled)
                actions[action] = control
                (head if action == "remove" else foot).append(control)
            def launch(key, caption, callback):
                b = button(caption, callback, "plan-launch" if key == "start" else "plan-alt")
                bind_name(b, caption + " · " + label)
                b.set_sensitive(bool(title))
                actions[key] = b
                foot.prepend(expand(b))
            if kind == "typing" and mode != "CodeAssist" and mode not in NAVIGATION_TYPING_MODES:
                launch("true", "True Type", lambda p=pin: self.launch_pin(dict(p, trueType=True, exam=False)))
            if kind == "preset" or (source or {}).get("canRecall"):
                launch("names", "Названия команд", lambda p=pin: self.launch_pin(p, names_only=True))
            launch("start", "Начать", lambda p=pin: self.launch_pin(p))
            name = text(label, "plan-name")
            name.set_ellipsize(Pango.EllipsizeMode.END)
            name.set_tooltip_text(label)
            volume = pin["volume"]
            if kind == "typing":
                parts = [("RU / EN" if mode.startswith("Bilingual") or mode == "CodeMixed" else pin["layout"]),
                         "без лимита" if volume == 5 else f"{volume+1} цикл.", pin["codeLibrary"],
                         "Экзамен" if pin["exam"] else "", f'{pin["seconds"]} с' if pin["seconds"] else ""]
            else:
                parts = ([pin.get("layout") or self.practice_layout()] if kind == "navigation" else []) + [f"{volume} заданий"]
            detail = text(" · ".join(filter(None, parts)) if title else "Недоступно в каталоге", "plan-info")
            detail.set_ellipsize(Pango.EllipsizeMode.END)
            detail.set_tooltip_text(detail.get_label())
            if kind == "navigation":
                graphic = add(box(Gtk.Orientation.VERTICAL, 5, "plan-editor"), text("01  →  20", "plan-kicker"), text("value│ + result", "plan-code"))
            elif coding:
                sample = "git status" if mode.startswith("Git") else "cfg.fs = 8800"
                graphic = add(box(Gtk.Orientation.VERTICAL, 5, "plan-editor"), text("●  ●  ●", "plan-kicker"),
                              text("01   " + sample, "plan-code"))
            elif kind == "typing":
                sample = "у старой пристани" if pin["layout"] == "RU" else "by the old pier"
                if mode.startswith("lesson:reading-"):
                    lang, tier = mode[15:].split("-", 1)
                    sample = READING_PREVIEWS.get((lang, tier), sample)
                paper = text(sample, "plan-paper")
                paper.set_ellipsize(Pango.EllipsizeMode.END)
                graphic = add(box(Gtk.Orientation.VERTICAL, 0, "plan-sheets"), paper)
            else:
                items = (source or {}).get("items", [source or {}])
                chord = next((x["keys"] for x in items if x.get("keys") and x.get("available", True)), "—")
                graphic = row(5, "plan-keys")
                for cap in chord.split(" → ")[0].split("+")[:4]:
                    if graphic.get_first_child():
                        graphic.append(text("+", "plan-kicker"))
                    keycap = text(cap, "plan-key")
                    keycap.set_xalign(.5)
                    keycap.set_ellipsize(Pango.EllipsizeMode.END)
                    graphic.append(expand(keycap))
            graphic.set_size_request(-1, 68)
            card = add(box(Gtk.Orientation.VERTICAL, 7, "plan-collage"), head, name, detail, expand(graphic, True), foot)
            card.set_size_request(284, 219)
            grid.insert(card, -1)
            card.get_parent().set_focusable(False)

    def change_plan_level(self, key, level):
        if level == Gtk.INVALID_LIST_POSITION:
            return
        result = self.call("training-plan", action="level", key=key, level=level)
        error = self.banner.get_label() if result is None else ""
        self.navigate("plan")
        if error:
            self.message(error)

    def edit_plan(self, action, key):
        if self.call("training-plan", action=action, key=key) is not None:
            self.navigate("plan")

    def launch_pin(self, pin, *, names_only=False):
        mode = pin["mode"]
        if pin["kind"] == "navigation":
            self.open_navigation_text(mode, layout=pin.get("layout"))
            self.plan_pin = pin
            return
        if pin["kind"] == "typing":
            self.typing_choice = mode
            self.navigate("typing")
            if mode not in self.typing_indexes:
                self.navigate("plan")
                self.message("Упражнение больше недоступно.")
                return
            self.typing_origin = ("plan", mode, 0)
            self.plan_pin = pin
            volume = pin["volume"]
            options = dict(mode=mode, level=pin["level"], layout=pin["layout"], trueType=pin["trueType"],
                           examMode=pin["exam"], seconds=pin["seconds"], infinite=volume == 5,
                           cycles=0 if volume == 5 else volume + 1)
            if pin["codeLibrary"]:
                options["codeLibrary"] = pin["codeLibrary"]
            self.start_typing(replay=options, true_type=pin["trueType"], exam_mode=pin["exam"])
        else:
            if names_only and pin["kind"] == "preset" and not self.prepare_named_preset(mode):
                return
            self.navigate("shortcuts")
            self.plan_pin = pin
            level = pin["level"]
            options = (dict(preset=mode, fixedLength=True) if pin["kind"] == "preset"
                       else dict(ids=[mode], level=max(0, level-1), auto=level == 0, studied=False))
            if not self.begin_shortcut_run(limit=pin["volume"], namesOnly=names_only, **options):
                error = self.banner.get_label()
                self.navigate("plan")
                self.message(error)

    def practice_page(self, kind):
        if getattr(self, "plan_pin", None):
            return "plan"
        if kind == "shortcuts" and self.shortcut_preset:
            return "shortcut-presets"
        return kind

    def live_save_blocked(self):
        view = self.selection
        if not view or getattr(view, "_live_discarded", False):
            return False
        state = view.state or {}
        return bool(state.get("saveError") or (state.get("practice") or {}).get("saveError")
                    or (state.get("report") or {}).get("saveError"))

    def confirm_live_discard(self, after):
        """Never discard a failed Live write without a separate deliberate action."""
        view = self.selection
        if not self.live_save_blocked() or not view:
            return
        if self.live_save_dialog:
            self.live_save_dialog.present()
            return
        dialog = Gtk.MessageDialog(transient_for=self.window, modal=True,
                                   message_type=Gtk.MessageType.WARNING,
                                   text="Результат не сохранён")
        dialog.add_css_class("studio-dialog")
        dialog.add_css_class("save-dialog")
        if self.window.has_css_class("reference-light"):
            dialog.add_css_class("light-dialog")
        dialog.set_property("secondary-text", "При выходе результат этого занятия не будет записан.")
        stay = dialog.add_button("Остаться", Gtk.ResponseType.CANCEL)
        retry = dialog.add_button("Повторить сохранение", Gtk.ResponseType.APPLY)
        dialog.add_button("Выйти без сохранения", Gtk.ResponseType.ACCEPT).add_css_class("destructive-action")
        actions = stay.get_parent()
        if isinstance(actions, Gtk.Box):
            actions.set_homogeneous(False)
            actions.set_spacing(8)
        dialog.set_default_response(Gtk.ResponseType.CANCEL)
        def answer(widget, response):
            widget.destroy()
            self.live_save_dialog = None
            if self.selection is not view:
                return
            if response == Gtk.ResponseType.APPLY:
                view.send("selection-result")
            elif response == Gtk.ResponseType.ACCEPT:
                session = (view.state or {}).get("session")
                if session and self.call("selection-leave", session=session, discardUnsaved=True) is True:
                    view._live_discarded = True
                    after()
        dialog.connect("response", answer)
        self.live_save_dialog = dialog
        dialog.present()
        stay.grab_focus()
        return

    def navigate(self, page, manual=True, *, selection_id="selection-tabs", keep_typing_capture=False, circle=False, lab_profile=None,
                 command_editor=None, preset_edit="", editor_section="shortcut", preset_draft=None):
        if self.live_save_blocked():
            self.confirm_live_discard(lambda: self.navigate(
                page, manual, selection_id=selection_id, keep_typing_capture=keep_typing_capture,
                circle=circle, lab_profile=lab_profile, command_editor=command_editor,
                preset_edit=preset_edit, editor_section=editor_section, preset_draft=preset_draft))
            return
        if page in ("lab", "circle") and not self.legacy_live_enabled():
            page = "home"
        if page == "broadcast" and not self.ensure_menu_engine(): return
        if page in ("selection-catalog", "selection-live"):
            if not self.ensure_menu_engine():
                return
            module = getattr(self, "selection_module", "code")
            catalog = self.call("lab-catalog", desktopProfile=self.lab_desktop_profile(), menuOnly=True,
                                skillsFor=module if page == "selection-catalog" else "")
            if catalog is None:
                return
            course = next((item for item in catalog.get("classes", ()) if item.get("id") == module), {})
            code_available = bool(course.get("available", False))
            info = catalog.get("selection") or {}
            allowed = any(lesson.get("id") == selection_id and lesson.get("available")
                          for lesson in info.get("lessons", (info,)))
            if selection_id in ("navigation-text", "navigation-switch"):
                allowed = True
                code_available = True
            elif selection_id == "night-express":
                allowed = bool((info.get("mission") or {}).get("available"))
            elif selection_id.startswith("field-night-"):
                allowed = any(item.get("id") == selection_id and item.get("available")
                              for item in ((catalog.get("serial") or {}).get("chapters") or ()))
                code_available = True
            elif selection_id.startswith("field-"):
                allowed = any(item.get("id") == selection_id and item.get("available")
                              for item in (*(course.get("assignments") or ()),
                                           *(course.get("terminalLessons") or ())))
                if page == "selection-live" and module == "terminal":
                    self.terminal_course_tab = "basics" if selection_id.startswith("field-basics-") else "practice"
            self.selection_catalog = catalog
            if not code_available or page == "selection-live" and not allowed:
                page = "home"
        selection = self.selection
        if selection:
            if not selection.leave():
                return
            self.selection = None
        if page == "broadcast":
            # Read after leaving the old session so saved chapter facts are current.
            self.broadcast_catalog = self.call("lab-catalog", desktopProfile=self.lab_desktop_profile(), menuOnly=True) or {}
            if not isinstance(self.broadcast_catalog.get("serial"), dict): page = "home"
        if self.workout == "typing" or self.typing_session.phase in ("starting", "closing"):
            self.stop(show_result=False, after=lambda: self.navigate(
                page, manual, selection_id=selection_id, keep_typing_capture=keep_typing_capture, circle=circle, lab_profile=lab_profile,
                command_editor=command_editor, preset_edit=preset_edit, editor_section=editor_section, preset_draft=preset_draft))
            return
        self.typing_session.reset()
        self.end_preset_capture()
        if not self.workout and self.theme_crossfade:
            self.theme_crossfade.finish()
        if page in ("dashboard", "home", "typing", "shortcuts", "shortcut-presets", "circle", "progress"):
            self.utility_return = page
        self.focus_loss = self.pending_super = self.layout_chord_source = self.shortcut_layout_prefix = None
        if not keep_typing_capture:
            self.release_system_typing_capture()
        if self.lab:
            if self.lab.active:
                self.lab.leave()
            self.lab.desktop.view_signals.close()
            self.lab.desktop.clear_commands()
            self.lab = None
        if self.workout:
            self.stop(show_result=False)
        self.shortcut_preset = ""
        navigation_practice = page == "selection-live" and selection_id in NAVIGATION_COURSES
        self.set_lesson_header(page == "selection-live" and not navigation_practice)
        self.recording = False
        self.result_kind = None
        if self.mode == "dashboard":
            # Remember the destination only. A rebuilt page owns fresh controls.
            if page in self.dashboard_cards:
                self.dashboard_choice = page
            elif page == "dashboard":
                focus = self.window.get_focus()
                self.dashboard_choice = next((key for key, card in self.dashboard_cards.items()
                                              if card is focus), self.dashboard_choice)
            self.dashboard_cards = {}
            self.dashboard_update_status = None
        # Carry only the source identity into the newly built page.
        source_module = getattr(self, "selection_module", None) if self.mode == "selection-catalog" else None
        source_lesson = (selection.state or {}).get("lessonId") if selection else None
        if getattr(self, "catalog_search", None):
            self.catalog_search.close()
            self.catalog_search = None
        self.check_widgets = None
        self.plan_pin = None
        self.mode = page
        self._layout_signature = None
        self.typing_exam_light = False
        if page == "typing" and self.course_language is None:
            self.course_language = "RU" if self.layout == "RU" else "EN"
        self.update_card = None
        self.command_editor = command_editor
        self.editor_section = editor_section
        self.preset_edit = preset_edit
        self.preset_draft = preset_draft
        self.guide = None
        if manual:
            self.message()
        # These pages read independent state. Rebuilding the complete library
        # on a logo click also used to block the return trip on a busy engine.
        if page not in ("dashboard", "selection-catalog", "selection-live", "updates", "dataclasses-course"):
            self.refresh()
        elif self.engine.storage_error:
            self.message(self.engine.storage_error)
        active_nav = ("shortcuts" if command_editor is not None or page.startswith("shortcut-preset")
                      else "typing" if navigation_practice else "home" if page in ("lab", "circle", "selection-catalog", "selection-live", "broadcast") else page)
        for name, nav in self.navigation.items():
            if name == active_nav:
                nav.add_css_class("active")
            else:
                nav.remove_css_class("active")
        # Unmap first so the view can release its surface, timers and capture.
        # A failed save or a temporary overlay must leave its handlers intact.
        clear(self.body)
        self.course_view = None
        if selection is not None:
            selection.release_view()
        if getattr(self, "typing_progress_view", None) is not None:
            self.typing_progress_view.view_signals.close()
            self.typing_progress_view = None
        if page != "typing":
            self.apply_reference_theme()
        if page == "dataclasses-course":
            from course_view import DataclassesCourse, install_course_styles
            if not self.course_styles_installed:
                install_course_styles()
                self.course_styles_installed = True
            self.course_view = DataclassesCourse(lambda: self.navigate(self.utility_return),
                                                 title_slot=self.header_version)
            self.body.append(expand(self.course_view, True))
            return
        if page == "selection-live":
            self.selection = ExpressView(self, selection_id) if selection_id == "night-express" or selection_id.startswith("field-") else SelectionLive(self, selection_id)
            if not self.selection.state:
                self.set_lesson_header()
                error = self.banner.get_label()
                self.selection.release_view()
                self.selection = None
                fallback = box(Gtk.Orientation.VERTICAL, 12, "page")
                add(fallback, text("Не удалось запустить тренировку", "journey-section-title"),
                    button("В каталог", lambda: self.navigate("selection-catalog"), "reference-primary"),
                    button("На главную", lambda: self.navigate("dashboard")))
                self.body.append(fallback)
                self.navigate("typing" if navigation_practice else "selection-catalog", manual=False)
                if error:
                    self.message(error)
                return
            self.body.append(expand(self.selection, True))
            return
        if page == "lab":
            self.lab = LabPage(self, circle=circle, desktop_profile=lab_profile)
            self.body.append(expand(self.lab, True))
            return
        if page == "dashboard":
            self.build_dashboard()
            return
        if page == "home":
            self.build_home(source_module)
            return
        if page == "broadcast":
            from broadcast import BroadcastPage
            self.broadcast_page = BroadcastPage(self, self.broadcast_catalog["serial"])
            self.body.append(expand(self.broadcast_page, True))
            return
        practice = page in ("shortcuts", "typing")
        self.page = box(Gtk.Orientation.VERTICAL, 9 if practice else 14, "lesson-page" if practice else "page")
        if page == "circle":
            self.page.add_css_class("activity-page")
        if page in ("shortcuts", "shortcut-presets", "shortcut-preset-editor"):
            self.page.add_css_class("hotkey-theme")
        layout = scroll(self.page)
        if page == "typing":
            self.typing_origin_scroller = layout
        if practice:
            self.practice_content = layout
            self.practice_content.add_css_class("practice-content")
            layout, effects = arcade_stage(self.practice_content, desk=page == "typing", paint=True)
            if page == "typing":
                self.typing_arcade = effects
            else:
                self.shortcut_arcade = effects
            self.practice_pause_layer = box(Gtk.Orientation.VERTICAL, 0, "practice-pause-layer")
            if page == "shortcuts":
                self.practice_pause_layer.add_css_class("hotkey-theme")
            resume = self.toggle_typing_pause if page == "typing" else self.pause_live
            self.practice_resume = button("Продолжить", resume, "reference-primary")
            self.practice_restart = button("Начать сначала", self.restart_practice)
            self.practice_finish = button("Завершить", self.finish_typing if page == "typing" else self.stop)
            self.practice_pause_layer.append(pause_panel(self.practice_resume, "в каталог",
                                                         self.practice_restart, self.practice_finish,
                                                         hint_text="Стрелки — выбор  ·  Enter или пробел — нажать\nEsc — в каталог"))
            self.practice_pause_layer.set_visible(False)
            self.typing_recovery_view = TypingRecoveryView() if page == "typing" else None
            if self.typing_recovery_view is not None:
                layout.add_overlay(self.typing_recovery_view)
            layout.add_overlay(self.practice_pause_layer)
            if page == "typing":
                self.typing_duration_layer = box(Gtk.Orientation.VERTICAL, 0, "practice-pause-layer")
                self.typing_duration_layer.set_visible(False)
                layout.add_overlay(self.typing_duration_layer)
        self.body.append(expand(layout, True))
        getattr(self, "build_" + page.replace("-", "_"))()
        if page == "selection-catalog":
            target = self.selection_training_cards.get(source_lesson)
            if target is not None and target.get_sensitive() and target.get_visible():
                self.focus_catalog_card(target, target)
            else:
                self.live_duration_controls["ten" if self.live_practice_seconds else "one"].grab_focus()
        elif page == "shortcuts":
            self.start_button.grab_focus()
        elif page == "typing":
            if source_lesson in NAVIGATION_COURSES:
                self.show_typing_section("free")
                focused = self.navigation_text_card if source_lesson == "navigation-text" else self.navigation_switch_card
            else:
                focused = self.typing_continue or self.typing_rows.get(self.typing_choice)
            if focused is not None and focused.get_mapped():
                focused.grab_focus()
            else:
                self.typing_catalog_tabs["course"].grab_focus()

    def title(self, line, subtitle=None):
        heading = catalog_heading(line)
        if subtitle:
            note = text(subtitle, "muted", wrap=True)
            note.set_xalign(.5)
            note.set_justify(Gtk.Justification.CENTER)
            heading.append(note)
        self.page.append(heading)
        return heading

    @staticmethod
    def card_glyph(name="", specimen="", icon=None, *, large=False):
        texture = arcade_icon(icon) if icon else None
        if texture:
            mark = Gtk.Image.new_from_paintable(texture)
            mark.set_pixel_size(29)
        elif specimen:
            mark = text(specimen, "training-card-specimen")
            mark.set_xalign(.5)
        else:
            mark = ReferenceGlyph(name, 32 if large else 25)
        mark.set_halign(Gtk.Align.CENTER)
        mark.set_valign(Gtk.Align.CENTER)
        badge = Gtk.CenterBox(orientation=Gtk.Orientation.VERTICAL)
        badge.set_center_widget(mark)
        badge.add_css_class("training-card-glyph")
        badge.set_size_request(48 if large else 45, 48 if large else 45)
        badge.set_valign(Gtk.Align.CENTER)
        return badge

    @staticmethod
    def catalog_shortcut_example(keys, description):
        example = row(4, "live-example", "catalog-inset")
        first, extra = keys.split(" → ", 1)[0], " → " in keys
        chord = first.split("+")
        for index, key in enumerate(filter(None, chord[:3])):
            if index:
                example.append(text("+", "training-card-label"))
            cap = text(chord_label(key), "live-example-key")
            cap.set_ellipsize(Pango.EllipsizeMode.END)
            example.append(cap)
        if extra or len(chord) > 3:
            example.append(text("…", "training-card-label"))
        example.set_tooltip_text(f"{description} · {chord_label(keys)}" if description else chord_label(keys))
        return example

    @staticmethod
    def card_face(name, detail, glyph, footer=None, *, action=True, preview=None):
        title = text(name, "training-card-title", wrap=True)
        title.set_lines(2)
        title.set_ellipsize(Pango.EllipsizeMode.END)
        detail.add_css_class("training-card-detail")
        copy = add(box(gap=4), title, detail)
        copy.set_valign(Gtk.Align.CENTER)
        heading = add(row(11, "training-card-heading"), glyph, expand(copy))
        heading.set_vexpand(True)
        body = add(box(gap=12), heading)
        body.set_vexpand(False)
        if preview is not None:
            body.append(preview)
        if footer is not None or action:
            actions = row(9, "training-card-footer")
            if footer is not None:
                actions.append(expand(footer))
            else:
                actions.append(expand(box()))
            if action:
                actions.append(text("→", "training-card-action"))
            body.append(actions)
        return body

    def build_circle(self):
        settings = self.call("circle-settings")
        if settings is None:
            return
        self.title("Мой круг", "Чередуйте задания по окнам, браузеру и редактору. Следующее появится сразу после предыдущего.")
        side = row(10, "circle-actions")
        content = box(gap=12)
        add(self.page, side, content)
        self.circle_start = button("Начать круг   →", self.launch_circle, "reference-primary")
        self.circle_start.set_halign(Gtk.Align.START)
        self.circle_exam = button("Экзамен", lambda: self.launch_circle(exam=True), "reference-quiet")
        self.circle_exam.set_halign(Gtk.Align.START)
        bind_name(self.circle_exam, "Экзамен · Мой круг")
        add(side, self.circle_start, self.circle_exam, text("Без таймера", "journey-caption"))
        content.append(text("Что тренируем", "journey-section-title"))
        grid = catalog_grid()
        content.append(grid)
        tracks = (("windows", "windows", "Окна Windows", "Запускайте приложения через Пуск, переключайте, разворачивайте и закрывайте окна. Возвращайтесь на рабочий стол."),
                  ("chrome", "chrome", "Google Chrome", "Открывайте вкладки, вводите адрес или запрос и переходите между вкладками."),
                  ("code", "code", "VS Code", "Открывайте папку проекта, управляйте проводником, создавайте файлы и запускайте код. Тренируйте вкладки, выделение и переименование."))
        self.circle_levels = {}
        def change(key):
            control = self.circle_levels[key]
            level = control.get_selected() - 1
            if settings[key+"Level"] == level:
                return
            def restore():
                control.set_selected(settings[key+"Level"] + 1)
            if level < 0 and all(settings[k+"Level"] < 0 for k, *_ in tracks if k != key):
                restore()
                self.message("Оставьте хотя бы один раздел для круга.")
                return
            result = self.call("circle-settings", **{key+"Level": level})
            if result is None:
                restore()
                return
            settings.update(result)
            if not self.engine.storage_error:
                self.message()
        for index, (key, glyph, name, detail) in enumerate(tracks):
            level = bind_name(dropdown(["Выключен", "Базовый", "Средний", "Продвинутый"]), name + ", сложность")
            level.set_valign(Gtk.Align.CENTER)
            level.set_selected(settings[key+"Level"] + 1)
            self.circle_levels[key] = level
            level.connect("notify::selected", lambda _obj, _pspec, track=key: change(track))
            completed = settings.get(key + "Completed", 0)
            footer = add(box(gap=7), level, text(f"Пройдено эпизодов: {completed}", "training-card-label"))
            card_box = self.card_face(name, text(detail, wrap=True), self.card_glyph(glyph), footer, action=False)
            card_box.add_css_class("circle-track")
            card_box.add_css_class("training-card")
            grid.attach(card_box, index, 0, 1, 1)
        self.circle_start.grab_focus()

    def launch_circle(self, exam=False):
        self.open_reference_module("workday", {"circle": True, "exam_mode": exam})

    def visible_skills(self):
        return [item for item in self.library["skills"] if not item["skill"]["hidden"]]

    @staticmethod
    def exam_toggle():
        option = Gtk.CheckButton(label="Экзамен ≥ 90%")
        option.set_tooltip_text("Для зачёта нужна точность от 90%. Считаются ошибочные позиции: несколько промахов подряд на одном знаке дают одну ошибку. После трёх промахов появится подсказка. Третья подсказка завершает экзамен.")
        return option

    @staticmethod
    def exam_progress(state):
        hints = f'Подсказки: {state.get("examHintsUsed", 0)}/{state.get("examHintLimit", 3)}'
        if state.get("examHint"):
            return hints + " · Подсказка открыта"
        return hints + f' · Ошибки на шаге: {state.get("examStepErrors", 0)}/{state.get("examAttemptsPerHint", 3)}'

    def build_shortcut_presets(self):
        self.page.add_css_class("preset-page")
        self.preset_cards = {}
        new_preset = button("+ Новый набор", lambda: self.navigate("shortcut-preset-editor"), "reference-quiet")
        controls = add(row(10), self.command_section_tabs("shortcut-presets"), new_preset)
        controls.set_halign(Gtk.Align.CENTER)
        self.page.append(catalog_heading("Горячие клавиши", controls))
        catalog = self.call("shortcut-presets") if self.ensure_menu_engine() else None
        if catalog is None:
            self.page.append(button("Загрузить наборы", lambda: self.navigate("shortcut-presets"), "reference-quiet"))
            return
        grid = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True,
                           min_children_per_line=1, max_children_per_line=3,
                           column_spacing=12, row_spacing=12)
        grid.add_css_class("preset-grid")
        for index, preset in enumerate(catalog["presets"]):
            count = preset["count"]
            keys = [item["keys"] for item in preset["items"] if item["available"] and item["keys"]]
            preview = row(5, "preset-keycaps")
            preview.set_halign(Gtk.Align.CENTER)
            preview.set_valign(Gtk.Align.CENTER)
            if keys:
                first = keys[0].split(" → ", 1)[0].split("+")
                if len(first) >= 4:
                    preview.add_css_class("many-modifiers")
                    preview.set_spacing(3)
                for position, key in enumerate(first):
                    if position:
                        preview.append(text("+", "training-card-label"))
                    preview.append(shortcut_cap(key))
                if " → " in keys[0]:
                    preview.append(text("→ …", "training-card-label"))
                preview.set_tooltip_text("  ·  ".join(map(chord_label, keys)))
            else:
                preview.append(text("Нет доступных команд", "training-card-detail"))
            start = button("Начать", lambda p=preset["id"]: self.start_shortcut_preset(p), "reference-primary")
            start.set_sensitive(bool(count))
            bind_name(start, f'Начать тренировку «{preset["title"]}»')
            edit = button("⚙", lambda p=preset["id"]: self.navigate("shortcut-preset-editor", preset_edit=p),
                          "reference-quiet", "preset-settings-button")
            edit.set_tooltip_text("Настроить набор")
            edit.set_valign(Gtk.Align.START)
            bind_name(edit, "Настроить набор «" + preset["title"] + "»")
            title = text(preset["title"], "training-card-title", wrap=True)
            title.set_lines(2)
            title.set_max_width_chars(16)
            title.set_wrap_mode(Pango.WrapMode.WORD_CHAR)
            title.set_ellipsize(Pango.EllipsizeMode.END)
            title.set_tooltip_text(preset["title"])
            icon = SHORTCUT_PRESET_GLYPHS.get(preset["id"])
            initials = "".join(word[0].upper() for word in preset["title"].split()[:2])
            glyph = self.card_glyph(icon or "practice", specimen="" if icon else initials)
            heading = add(row(9), glyph, expand(title), edit)
            record = preset.get("record") or {}
            if record:
                accuracy = f'{record["accuracy"]:.1f}'.rstrip("0").rstrip(".").replace(".", ",") + "%"
                elapsed = self.clock_text(record["seconds"])
                accuracy_label, elapsed_label = text(accuracy, "typing-record-value"), text(elapsed, "typing-record-time")
                bind_name(accuracy_label, "Точность " + accuracy)
                bind_name(elapsed_label, "Время " + elapsed)
                metrics = add(row(5, "course-best"), ReferenceGlyph("practice", 14), accuracy_label,
                              Gtk.Separator(orientation=Gtk.Orientation.VERTICAL), ReferenceGlyph("time", 14), elapsed_label)
                metrics.set_tooltip_text("Точность и время лучшей завершённой тренировки")
            else:
                metrics = text("Рекорда пока нет", "preset-empty-record")
            metrics.set_halign(Gtk.Align.CENTER)
            pin = button("+", lambda p=preset: self.pin_exercise("preset", p["id"], p["title"]), "reference-quiet")
            bind_name(pin, "В план · " + preset["title"])
            pin.set_tooltip_text("Добавить в «Мой план» · " + preset["title"])
            pin.set_sensitive(start.get_sensitive())
            names = button("Названия команд", lambda m=preset["id"]: self.start_shortcut_preset(m, names_only=True), "card-names")
            names.set_sensitive(start.get_sensitive())
            if not preset["canRecall"]:
                names.set_tooltip_text("Укажите названия действий в настройке набора")
            body = add(box(gap=6), heading, preview, metrics, add(row(4), expand(start), names, pin))
            body.set_size_request(230, -1)
            description = preset.get("description")
            if description:
                body.set_tooltip_text(description)
            body.add_css_class("preset-card")
            body.add_css_class("training-card")
            body.add_css_class("shortcut-set-card")
            grid.append(body)
            body.get_parent().set_focusable(False)
            self.preset_cards[preset["id"]] = (start, edit)
        self.page.append(grid)
        if self.preset_edit in self.preset_cards:
            start, edit = self.preset_cards[self.preset_edit]
            self.focus_catalog_card(start if start.get_sensitive() else edit, start.get_parent().get_parent())
        else:
            first_start = next((start for start, _ in self.preset_cards.values() if start.get_sensitive()), None)
            if first_start:
                first_start.grab_focus()

    def focus_catalog_card(self, target, card):
        # A new FlowBox has no row positions until the first allocation.
        # Asking for focus alone can leave the viewport on the first row.
        page = self.page
        scroller = page.get_ancestor(Gtk.ScrolledWindow)
        viewport = scroller.get_child()
        viewport.set_scroll_to_focus(True)
        target.grab_focus()

        def reveal(_widget, _clock):
            if self.page is not page or self.window.get_focus() is not target:
                return GLib.SOURCE_REMOVE
            adjustment = scroller.get_vadjustment()
            height = adjustment.get_page_size()
            # CSS padding alone produces a non-empty bounding box even before
            # allocation. Measure the content and its actual viewport as well.
            if target.get_height() <= 0 or card.get_height() <= 0 or height <= 0:
                return GLib.SOURCE_CONTINUE
            placed, bounds = card.compute_bounds(viewport)
            if placed:
                top = bounds.get_y() - 6
                bottom = bounds.get_y() + bounds.get_height() + 6
                delta = min(0, top) if top < 0 else max(0, bottom - height)
                if delta:
                    adjustment.set_value(adjustment.get_value() + delta)
            return GLib.SOURCE_REMOVE

        target.add_tick_callback(reveal)

    def build_shortcut_preset_editor(self):
        self.preset_editor = ShortcutPresetEditor(self)
        self.preset_editor.build()

    def start_shortcut_preset(self, preset, *, length=None, names_only=False):
        if names_only and not self.prepare_named_preset(preset):
            return
        self.navigate("shortcuts")
        options = {"preset": preset, "fixedLength": True, "namesOnly": names_only}
        if length is not None:
            options["limit"] = length
        if not self.begin_shortcut_run(**options):
            message = self.banner.get_label()
            self.navigate("shortcut-presets", manual=False)
            self.message(message)

    def prepare_named_preset(self, preset):
        catalog = self.call("shortcut-presets")
        if catalog is None:
            return False
        chosen = next((item for item in catalog["presets"] if item["id"] == preset), None)
        if chosen and not chosen["canRecall"]:
            self.navigate("shortcut-preset-editor", preset_edit=preset)
            self.message("Укажите различимые названия действий для всех команд набора и сохраните его.")
            return False
        return bool(chosen)

    def build_shortcuts(self):
        self.groups = ["Все группы", *shortcut_group_order(
            (item["skill"]["group"] for item in self.visible_skills()), self.library["shortcutPresetRules"]["groupOrder"])]
        if self.group not in self.groups:
            self.group = self.groups[0] if self.groups else ""
        self.group_picker = bind_name(dropdown(self.groups), "Группа сочетаний")
        if self.group:
            self.group_picker.set_selected(self.groups.index(self.group))
        self.run_picker = bind_name(dropdown(["Выбранная команда", "Серия из списка", "Изученные команды"],
                                             self.update_preview), "Формат тренировки")
        self.tier_picker = bind_name(dropdown(["Авто", "Базовый", "Средний", "Сложный"]), "Сложность")
        self.limit_picker = bind_name(dropdown(["10 заданий", "20 заданий", "30 заданий"]), "Размер серии")
        self.technique = bind_name(dropdown(["Ctrl и Shift справа", "Ctrl справа, Shift слева"]), "Постановка для Ctrl и Shift")
        self.technique.set_selected(0 if self.library["rightHandChord"] else 1)
        self.technique.set_tooltip_text("Выберите вариант, при котором кисть остаётся расслабленной.")
        self.technique.connect("notify::selected", lambda *_: self.change_technique())
        self.pin_command_button = bind_name(button("+", self.pin_command, "card-pin"), "В план")
        self.start_button = button("Начать · F5", self.toggle_shortcut, "primary")
        self.names_command_button = button("Названия команд", lambda: self.toggle_shortcut(names_only=True), "card-names")
        self.preparation = box(Gtk.Orientation.VERTICAL, 14, "hotkey-catalog")
        self.preparation.append(catalog_heading("Горячие клавиши", self.command_section_tabs("shortcuts"),
                                button("+ Добавить команду", lambda: self.navigate("editor", command_editor=""), "reference-quiet")))
        self.command_search = Gtk.SearchEntry()
        self.command_search.set_property("placeholder-text", "Найти действие или сочетание")
        bind_name(self.command_search, "Поиск команд в выбранной группе")
        self.command_list = Gtk.ListBox(selection_mode=Gtk.SelectionMode.SINGLE)
        self.command_list.add_css_class("command-list")
        self.command_list.set_activate_on_single_click(False)
        self.command_count = text("", "journey-caption")
        self.command_empty = text("Совпадений нет. Измените запрос или выберите другую группу.", "journey-description", wrap=True)
        self.command_scroll = scroll(self.command_list, 226)
        self.command_scroll.set_vexpand(True)
        self.command_scroll.set_overlay_scrolling(False)
        library = add(box(Gtk.Orientation.VERTICAL, 8, "command-library"),
                      add(row(8), expand(text("Библиотека команд", "journey-name")), self.command_count),
                      add(row(8), expand(self.command_search), self.group_picker),
                      self.command_empty, self.command_scroll)
        self.command_context = text("", "command-context")
        self.command_title = text("", "command-title", wrap=True)
        self.command_title.set_max_width_chars(30)
        self.command_keys = text("", "command-key-preview", wrap=True)
        self.command_keys.set_max_width_chars(32)
        self.command_keys.set_halign(Gtk.Align.START)
        self.command_edit = button("Изменить в редакторе", lambda: self.navigate("editor", command_editor=self.skill_id), "journey-inline")
        self.command_details = Gtk.Expander(label="Постановка Ctrl и Shift")
        expander_content(self.command_details, self.technique)
        config = add(box(Gtk.Orientation.VERTICAL, 7, "command-session"), self.command_context, self.command_title,
                     self.command_keys, Gtk.Separator(), self.run_picker,
                     add(row(8), expand(add(box(gap=2), text("Сложность", "journey-caption"), self.tier_picker)),
                         add(box(gap=2), text("Объём", "journey-caption"), self.limit_picker)),
                     self.command_details, add(row(6), expand(self.start_button), self.names_command_button, self.pin_command_button), self.command_edit)
        config.set_valign(Gtk.Align.START)
        config.set_size_request(310, -1)
        self.preparation.append(add(row(14), expand(library), config))
        self.page.append(self.preparation)
        self.hero = box(gap=3)
        self.page.set_vexpand(True)
        self.hero.add_css_class("command-practice")
        self.hero.set_focusable(True)
        self.shortcut_review_stage = text("", "shortcut-review-stage")
        self.shortcut_review_stage.set_xalign(.5)
        self.prompt = text("", "lesson-title")
        self.prompt.set_ellipsize(Pango.EllipsizeMode.END)
        self.tiles = row(9)
        self.tiles.set_halign(Gtk.Align.CENTER)
        self.tiles.set_valign(Gtk.Align.CENTER)
        self.command_strip = Gtk.CenterBox()
        self.command_strip.add_css_class("command-strip")
        self.command_strip.set_center_widget(self.tiles)
        self.start_on_click(self.command_strip, self.toggle_shortcut)
        self.detail = text("", "muted", wrap=True)
        self.detail.set_xalign(.5)
        self.substitute = text("", "warning", wrap=True)
        self.substitute.set_xalign(.5)
        self.scene_box = box(gap=3)
        self.scene_box.add_css_class("scene")
        self.feedback = text("", "muted", wrap=True)
        self.exit_hint = text("", "key-hint")
        self.live_timer = text("00:00", "lesson-timer")
        self.live_status = self.live_timer
        self.shortcut_review_stage.set_visible(False)
        self.live_controls = self.lesson_controls(self.pause_live, self.stop, self.prompt)
        mistake_control = self.hint_buttons["mistakes"]
        mistake_control.set_tooltip_text("Красная подсветка промаха в сочетаниях из двух клавиш")
        self.live_controls.append(self.exit_hint)
        self.live_controls.prepend(self.live_timer)
        self.live_progress = self.lesson_progress()
        self.prompt.remove_css_class("lesson-title")
        self.prompt.add_css_class("crumb")
        self.live_timer.set_halign(Gtk.Align.CENTER)
        self.substitute_button = button("Учебная замена  ·  F6", self.switch_capture, "capture-button")
        self.live_controls.append(self.substitute_button)
        self.shortcut_paint_toggle = self.paint_control(self.shortcut_arcade, lambda: self.hero.grab_focus())
        self.live_controls.append(self.shortcut_paint_toggle)
        self.command_instruction = text("", "practice-instruction", wrap=True)
        self.command_instruction.set_xalign(.5)
        add(self.hero, self.live_controls, self.shortcut_review_stage, self.command_instruction, self.command_strip, self.live_progress,
            self.detail, self.substitute, self.scene_box, self.feedback)
        self.guide = LessonGuide(self.library["keyboard"], monochrome=True)
        self.guide.add_css_class("shortcut-guide")
        self.guide.reflow(self.window.get_width() or self.window_size[0])
        add(self.page, self.hero, self.guide)
        self.load_shortcut_options = self.bind_mode_options("shortcuts", lambda: self.group, {
            "level": self.tier_picker, "length": self.limit_picker, "variant": self.run_picker})
        self.group_picker.connect("notify::selected", lambda *_: self.change_group())
        self.command_list.connect("row-selected", self.select_command_row)
        self.command_list.connect("row-activated", lambda *_: self.toggle_shortcut() if self.skill_id else None)
        self.command_search.connect("changed", lambda *_: self.filter_commands())
        self.change_group()

    def command_section_tabs(self, page):
        tabs = row(3, "studio-segments")
        tabs.set_halign(Gtk.Align.START)
        for title, dest in (("Наборы", "shortcut-presets"), ("Команды", "shortcuts")):
            tab = button(title, lambda page=dest: self.navigate(page), "segment")
            active = page == dest
            if active:
                tab.add_css_class("selected")
            set_pressed(tab, active)
            tabs.append(tab)
            if dest == "shortcuts":
                self.command_library_tab = tab
        return tabs

    def change_group(self):
        if self.workout:
            return
        selected = self.group_picker.get_selected()
        self.group = self.groups[selected] if selected < len(self.groups) else ""
        self.filter_commands()
        self.load_shortcut_options()

    @staticmethod
    def normalize_shortcut_query(value):
        return "".join(value.casefold().replace("windows", "super").replace("win", "super")
                       .replace("⊞", "super").split())

    def filter_commands(self):
        if self.workout or self.mode != "shortcuts":
            return
        normalized = self.normalize_shortcut_query
        query = normalized(self.command_search.get_text())
        self.entries = []
        self.updating_skill = True
        try:
            clear(self.command_list)
            active = None
            for entry in self.visible_skills():
                skill = entry["skill"]
                if self.group != "Все группы" and skill["group"] != self.group:
                    continue
                keys = chord_label(skill["keys"])
                if query not in normalized(" ".join((skill["title"], skill["group"], skill["keys"], keys))):
                    continue
                self.entries.append(entry)
                line = Gtk.ListBoxRow()
                line.skill_id = skill["id"]
                title = text(skill["title"], "command-name")
                title.set_ellipsize(Pango.EllipsizeMode.END)
                title.set_width_chars(12)
                title.set_max_width_chars(52)
                binding = text(keys or "Текст", "command-binding")
                binding.set_ellipsize(Pango.EllipsizeMode.END)
                binding.set_max_width_chars(23)
                line.set_tooltip_text(skill["title"] + "  ·  " + (keys or "Текст"))
                line.set_child(add(row(10), category_glyph(skill.get("category", skill["group"])),
                                   expand(add(box(gap=2), title, text(skill["group"], "command-group"))),
                                   binding))
                bind_name(line, skill["title"] + ", " + keys)
                self.command_list.append(line)
                if skill["id"] == self.skill_id:
                    active = line
            active = active or self.command_list.get_row_at_index(0)
            self.command_list.select_row(active)
            self.skill_id = active.skill_id if active else ""
        finally:
            self.updating_skill = False
        self.command_count.set_label(f"Найдено {len(self.entries)}" if query else f"Всего {len(self.entries)}")
        self.command_empty.set_visible(not self.entries)
        self.update_preview()

    def select_command_row(self, _list, line):
        if self.updating_skill or self.workout or not line:
            return
        self.skill_id = line.skill_id
        self.run_picker.set_selected(0)
        self.update_preview()

    def set_group(self, key):
        found = next((item["skill"]["group"] for item in self.visible_skills() if item["skill"]["id"] == key), None)
        if found and found in self.groups:
            self.command_search.set_text("")
            self.skill_id = key
            self.group_picker.set_selected(self.groups.index(found))
            self.filter_commands()
            self.run_picker.set_selected(0)

    def update_preview(self):
        if self.workout or not hasattr(self, "entries"):
            return
        chosen = next((item for item in self.entries if item["skill"]["id"] == self.skill_id), None)
        series = self.run_picker.get_selected()
        studied = sum(item["score"]["correct"] > 0 for item in self.visible_skills())
        self.start_button.set_sensitive(studied >= 2 if series == 2 else chosen is not None)
        self.start_button.set_tooltip_text("Сначала выполните две разные команды." if series == 2 and studied < 2 else "Начать · F5")
        candidates = ([chosen] if chosen else []) if series == 0 else (
            self.entries if series == 1 else [e for e in self.visible_skills() if e["score"]["correct"] > 0])
        self.names_command_button.set_visible(bool(candidates) and all(e["skill"]["canRecall"] for e in candidates))
        self.names_command_button.set_sensitive(self.start_button.get_sensitive())
        self.pin_command_button.set_visible(bool(chosen) and series == 0)
        self.command_edit.set_visible(bool(chosen) and series == 0)
        self.hero.set_visible(False)
        self.guide.set_visible(False)
        self.preparation.set_visible(True)
        self.command_context.set_label(chosen["skill"]["group"] if chosen and series == 0 else "Тренировка")
        self.command_keys.set_visible(bool(chosen) and series == 0)
        self.command_title.set_label(("Команды из списка" if series == 1 else "Изученные команды") if series else
                                     chosen["skill"]["title"] if chosen else "Выберите команду")
        if chosen is None:
            self.prompt.set_label("Выберите упражнение")
            return
        skill = chosen["skill"]
        self.command_keys.set_label(chord_label(skill["keys"]) or skill["title"])
        prompt = skill["title"] if not series else ("Случайная серия" if series == 1 else "Изученные сочетания")
        self.prompt.set_label(f'Горячие клавиши  ›  {skill["group"]}  ›  {prompt}')
        self.live_progress.set_visible(False)
        self.exit_hint.set_visible(False)
        self.preparation.set_visible(True)
        self.live_status.set_visible(False)
        self.live_controls.set_visible(True)
        self.pause_button.set_visible(False)
        self.finish_button.set_visible(False)
        self.hint_titles("F4", "F7")
        for widget in (self.feedback, self.scene_box, self.substitute, self.substitute_button):
            widget.set_visible(False)

    def render_skill(self, skill, guide, step, held=(), miss=None, blind=False, waiting=False):
        self.prompt.set_label("Горячие клавиши  ›  " + (self.state.get("presetTitle") or skill["group"]))
        self.command_instruction.set_label(skill["title"])
        self.detail.set_label(skill["note"] or "")
        self.detail.set_visible(bool(skill["note"]))
        clear(self.tiles)
        actions = guide["steps"][min(step, len(guide["steps"]) - 1)] if guide and guide["steps"] else []

        def append_chord(parts):
            keys = [item["key"] if item["key"] in MODIFIERS else item["token"] for item in parts]
            if any(needs_fn(item["token"], self.library) for item in parts):
                keys.insert(0, "Fn")
            for index, key in enumerate(keys):
                if index:
                    self.tiles.append(text("+", "plus"))
                self.tiles.append(shortcut_cap(key))

        if waiting:
            self.tiles.append(text("Ожидание разрешения…", "ready-line"))
        elif self.state.get("examMode") and not self.state.get("examHint"):
            self.tiles.append(text("Нажмите по памяти", "ready-line"))
        elif skill["action"] in ("layout", "layout-back") and self.state["activity"] != "layout-after":
            self.tiles.append(shortcut_cap("A"))
            actions = [{"token": "A", "key": "A", "finger": 0}]
        elif skill["action"] in ("layout", "layout-back") and not actions:
            self.tiles.append(text("Системная раскладка", "ready-line"))
        elif skill["action"] == "reboot":
            self.tiles.append(shortcut_cap("reboot"))
            self.tiles.append(text("→", "plus"))
            self.tiles.append(shortcut_cap("Enter"))
        elif blind:
            self.tiles.append(text("Нажмите по памяти", "ready-line"))
        elif skill["character"]:
            self.tiles.append(shortcut_cap(skill["character"]))
        else:
            append_chord(actions)
            if guide and step + 1 < len(guide["steps"]):
                self.tiles.append(text("→", "plus"))
                append_chord(guide["steps"][step + 1])
        targets = {} if blind or waiting else {item["key"]: item["finger"] for item in actions}
        hints = "   ·   ".join(f'{practice_label(item["key"])} — {FINGERS[item["finger"]]}' for item in actions
                             if item["key"] in targets and 0 <= item["finger"] < len(FINGERS))
        if guide and not blind and not waiting and guide.get("note"):
            self.detail.set_label(" ".join(filter(None, [skill["note"], guide["note"]])))
            self.detail.set_visible(True)
        self.guide.paint(self.library, self.layout, targets, held, miss, hints, targets.values())

    def change_technique(self):
        updated = self.call("settings", paired=self.technique.get_selected() == 0)
        if updated:
            self.library = updated
            self.update_preview()

    def toggle_shortcut(self, *, names_only=False):
        if self.workout:
            self.stop()
            return
        if not self.start_button.get_sensitive():
            return
        choice = self.run_picker.get_selected()
        ids = ([item["skill"]["id"] for item in self.visible_skills()] if choice == 2 else
               [item["skill"]["id"] for item in self.entries] if choice == 1 else [self.skill_id])
        tier = self.tier_picker.get_selected()
        limit = [10, 20, 30][self.limit_picker.get_selected()]
        self.begin_shortcut_run(ids=ids, level=max(tier - 1, 0), auto=tier == 0,
                                studied=choice == 2, limit=limit, namesOnly=names_only)

    def begin_shortcut_run(self, *, review=False, **options):
        if not self.ensure_menu_engine() or not self.refresh():
            return False
        state = self.call("shortcut-review-start") if review else self.call("shortcut-start", **options)
        if state is None:
            return False
        self.accept_shortcut_run(state, {**options, "review": review})
        return True

    def start_shortcut_review(self, session=""):
        if not self.ensure_menu_engine():
            return
        state = self.call("shortcut-review-start", session=session)
        if state is not None:
            preset = self.shortcut_preset
            pin = getattr(self, "plan_pin", None)
            self.navigate("shortcuts")
            self.plan_pin = pin
            self.accept_shortcut_run(state, {"preset": preset, "review": True})

    def accept_shortcut_run(self, state, options):
        self.shortcut_preset = options.get("preset", "")
        self.shortcut_start_options = dict(options)
        if self.shortcut_preset and not options.get("review"):
            self.shortcut_start_options["limit"] = state["limit"]
        self.message()
        self.workout = "shortcuts"
        self.capture_note = ""
        self.request_exact = bool(options.get("examMode") or options.get("namesOnly")) or not self.smoke
        self.shortcut_arcade.reset()
        self.shortcut_arcade.set_scene("exams", preview=self.side_animation_enabled())
        self.shortcut_paint_toggle.set_active(self.library.get("typingPaint", False))
        self.shortcut_arcade.set_paint(self.shortcut_paint_toggle.get_active())
        self.shortcut_arcade.paint_guards = (self.live_controls, self.shortcut_review_stage, self.command_instruction, self.command_strip,
                                            self.live_progress, self.detail, self.substitute, self.scene_box,
                                            self.feedback)
        self.shortcut_arcade.paint_avoid = (self.guide.board, *self.guide.hands.values())
        self.pressed.clear()
        self.paused = False
        self.preparation.set_visible(False)
        self.hero.set_visible(True)
        self.page.add_css_class("engaged")
        self.hero.grab_focus()
        self.render_shortcut_state(state)

    def render_scene(self, scene, subtitle=""):
        clear(self.scene_box)
        action = scene["action"]
        show = action not in ("keys", "digit", "digits", "symbol", "layout", "layout-back")
        self.scene_box.set_visible(show)
        if not show:
            return
        description = row(8)
        self.scene_box.append(description)
        if scene["tabs"]:
            tabs = row(5)
            for index, item in enumerate(scene["tabs"]):
                styles = ("tag", "tab-active") if index == scene["active"] else ("tag",)
                tabs.append(text(item, *styles))
            description.append(expand(tabs))
        elif action == "reboot":
            prompt = "$ " + scene["entry"] + " ▌" if not scene["rebooted"] else "$ reboot   ✓"
            description.append(expand(text(prompt, "mono", "good")))
        elif action.startswith("window"):
            view = ("Учебное окно закрыто" if not scene["window"] else
                    "Учебное окно · полный экран" if scene["fullscreen"] else
                    "Учебное окно · развёрнуто" if scene["maximized"] else "Учебное окно · отчёт")
            description.append(expand(text(view, "tag")))
        elif action.startswith("screenshot"):
            description.append(expand(text("▣  Отчёт · 17 проверок  ✓" if scene["captured"] else
                                       "□  Учебная область для снимка", "mono", "lavender")))
        elif action == "terminal-open":
            description.append(expand(text("$ учебный терминал" if scene["terminal"] else "Учебный рабочий стол", "mono")))
        else:
            description.append(expand(text(f'$ {scene["body"] or "▌"}', "mono", "good")))
        if scene["clipboard"]:
            clip = text("Учебный буфер  ·  " + scene["clipboard"], "muted")
            clip.set_ellipsize(Pango.EllipsizeMode.END)
            description.append(clip)
        if subtitle:
            self.scene_box.append(text(subtitle, "muted", wrap=True))

    def render_shortcut_state(self, state):
        self.state = state
        # The completed lesson is still visible behind its result.
        self.exit_hint.set_label(f'{state["solved"]}/{state["limit"]}')
        self.live_timer.set_label(self.clock_text(state["seconds"]))
        fraction = state["solved"] / max(1, state["limit"])
        self.live_progress.update(fraction, state["tier"])
        if state["finished"]:
            self.feedback.set_visible(False)
            self.shortcut_review_stage.set_visible(False)
            self.stop(completed=True)
            return
        exam = state.get("examMode", False)
        review = state.get("shortcutReview")
        if state["inputMode"] == "waiting" and not self.request_exact and not exam:
            self.set_input_mode("substitute")
            return
        mode = state["inputMode"]
        waiting = mode == "waiting"
        self.update_capture(state["needsSystem"] and mode != "substitute" and not self.paused)
        blind = not state.get("examHint", False) if exam else (
            not review and not self.shortcut_preset
            and state["tier"] == 2 and mode == "exact")
        text_step = state["skill"]["action"] in ("layout", "layout-back", "reboot")
        held = self.pressed if text_step else state["held"]
        names_only = state.get("namesOnly", False)
        self.command_strip.set_visible(True)
        if names_only:
            self.prompt.set_label("Горячие клавиши")
            hint = state["recallHint"]
            category = state["skill"].get("category", state["skill"]["group"])
            self.command_instruction.set_label(state["skill"]["title"] if hint else f"Названия команд · {category}")
            clear(self.tiles)
            if hint:
                for i, part in enumerate(hint.split(" → ")):
                    if i:
                        self.tiles.append(text("→", "plus"))
                    for j, key in enumerate(part.split("+")):
                        if j:
                            self.tiles.append(text("+", "plus"))
                        self.tiles.append(shortcut_cap(key))
            else:
                caption = Gtk.Label(label=state["skill"]["title"], xalign=.5, yalign=.5)
                caption.set_wrap(True)
                caption.set_wrap_mode(Pango.WrapMode.WORD_CHAR)
                caption.set_justify(Gtk.Justification.CENTER)
                caption.set_max_width_chars(40)
                badge = Gtk.CenterBox()
                badge.add_css_class("keytile")
                badge.add_css_class("recall-category")
                badge.set_valign(Gtk.Align.CENTER)
                badge.set_halign(Gtk.Align.CENTER)
                badge.set_center_widget(category_glyph(category, 30))
                badge.set_tooltip_text(category)
                caption.add_css_class("keytile")
                caption.add_css_class("recall-title")
                self.tiles.append(badge)
                self.tiles.append(caption)
            self.guide.set_visible(False)
            self.detail.set_visible(False)
        else:
            self.render_skill(state["skill"], state["guide"], state["step"],
                          held=() if self.paused else held,
                          miss=(state.get("highlightMistakeKey") if not self.paused and not exam
                                and self.library.get("showMistakeKey", True) else None),
                          blind=blind and not self.paused, waiting=waiting)
        self.shortcut_review_stage.set_visible(bool(review))
        if review:
            self.prompt.set_label("Горячие клавиши  ›  Работа над ошибками")
            self.shortcut_review_stage.set_label(f'Этап {review["stage"]} из {review["stages"]}  ·  '
                                                 f'{review["stageSolved"]}/{review["stageLimit"]}')
        if exam:
            self.detail.set_label(self.exam_progress(state))
            self.detail.set_visible(True)
            self.guide.set_visible(False)
        elif state["activity"] == "layout-after":
            self.detail.set_visible(True)
            self.detail.set_label("Переключите системную раскладку, затем снова нажмите физическую A.")
        elif state["activity"] in ("layout", "layout-back"):
            self.detail.set_visible(True)
            self.detail.set_label("Нажмите физическую A (Ф), затем переключите раскладку.")
        label = ""
        if waiting and not self.capture_note:
            label = "В диалоге GNOME выберите «Разрешить». Затем вернитесь к упражнению."
        elif waiting:
            label = self.capture_note
        elif mode == "substitute":
            label = ("Win + Пробел сменит раскладку и засчитается. Можно выполнить и учебную замену."
                     if self.verify_native_shortcut() else self.capture_note or
                     f'Учебная замена для {chord_label(state["targetKeys"])}')
        self.substitute.set_label(label)
        self.substitute.set_visible(bool(label))
        if mode in ("substitute", "waiting"):
            self.detail.set_visible(False)
        self.substitute_button.set_visible(state["needsSystem"] and bool(state["substituteKeys"]))
        self.substitute_button.set_label(("Исходные клавиши" if mode == "substitute" else "Учебная замена") + " · " + state["previewKey"])
        if names_only:
            # Text commands use a simulated editable line; unlike hotkeys,
            # they require visible echo. The answer remains hidden until three errors.
            if state["skill"]["action"] == "reboot":
                self.render_scene(state["scene"])
            else:
                self.scene_box.set_visible(False)
            self.detail.set_visible(state["activity"] in ("layout", "layout-back", "layout-after"))
            self.substitute_button.set_visible(False)
        else:
            self.render_scene(state.get("verifiedScene") or state["scene"])
        self.hero.set_vexpand(not self.guide.get_visible())
        self.hero.set_valign(Gtk.Align.START if self.guide.get_visible() else Gtk.Align.CENTER)
        self.live_status.set_visible(True)
        self.live_controls.set_visible(True)
        self.pause_button.set_visible(True)
        self.finish_button.set_visible(True)
        feedback = "" if self.paused else state["status"]
        if not feedback and not self.paused and not waiting and state.get("waitingForInput"):
            feedback = "Отсчёт начнётся с первого верного действия"
        self.feedback.set_label(feedback.replace("LSuper", "⊞").replace("RSuper", "⊞").replace("Super", "⊞"))
        self.feedback.set_visible(bool(feedback))
        self.feedback.remove_css_class("bad")
        self.feedback.remove_css_class("good")
        if not self.paused and state["feedback"] in ("error", "good"):
            self.feedback.add_css_class("bad" if state["feedback"] == "error" else "good")
        key_hint, hands_hint, pause_hint = self.shortcut_control_keys()
        self.hint_titles(key_hint, hands_hint)
        self.pause_button.set_label("Продолжить" if self.paused else "Пауза")
        self.pause_button.set_tooltip_text("Продолжить · Пробел" if self.paused else
                                           "Пауза · " + (physical_key_hint(pause_hint, self.library) if state["exitKey"] != "Esc" else "Esc"))
        self.finish_button.set_tooltip_text("Завершить · " + self.shortcut_finish_key())
        if exam:
            self.finish_button.set_tooltip_text("Завершить экзамен")
        for toggle in self.hint_buttons.values():
            toggle.set_visible(not exam and not names_only)
        self.exit_hint.set_visible(True)
        self.live_progress.set_visible(True)
        score = state["score"]
        self.practice_effect(self.shortcut_arcade, state["solved"], score["count"] - score["correct"], fraction,
                             state["tier"], active=not self.paused and not waiting, command=True)
        if names_only:
            self.feedback.set_label((state.get("recallSideFeedback") or "Попробуйте ещё раз")
                                    if state["feedback"] == "error" else "")
            self.feedback.set_visible(state["feedback"] == "error" and not self.paused)
        elif state["held"] and not self.paused:
            self.feedback.set_visible(True)
            self.feedback.set_label("Нажато: " + " + ".join(practice_label(k) for k in state["held"]))
        self.show_practice_pause(self.paused)

    def switch_capture(self):
        if self.state["inputMode"] == "substitute":
            self.capture_note = ""
            self.request_exact = True
            self.set_input_mode("waiting")
        else:
            self.choose_substitute()

    def update_capture(self, enabled):
        if not enabled:
            if self.shortcut_x11_grab:
                self.shortcut_x11_grab.release()
                self.shortcut_x11_grab = None
            if self.capture_timeout:
                GLib.source_remove(self.capture_timeout)
                self.capture_timeout = 0
            surface, handler = self.capture_surface, self.capture_handler
            self.capture_surface = self.capture_handler = None
            self.capture_requested = False
            self.capture_granted = False
            self.capture_dialog_seen = False
            if surface is not None:
                surface.disconnect(handler)
                surface.restore_system_shortcuts()
            return

        if self.physical_keyboard.x11:
            if not self.capture_requested:
                self.capture_requested = True
                self.shortcut_x11_grab = FocusedX11Keyboard.acquire(self.window)
            if self.state["inputMode"] == "waiting":
                GLib.idle_add(self.resolve_capture)
            return
        if self.capture_requested:
            if self.state["inputMode"] == "waiting":
                if not self.capture_timeout:
                    self.capture_timeout = GLib.timeout_add_seconds(30, self.capture_expired)
                GLib.idle_add(self.resolve_capture)
            return
        surface = self.window.get_surface()
        if not isinstance(surface, Gdk.Toplevel):
            GLib.idle_add(self.choose_substitute)
            return
        self.capture_surface = surface
        self.capture_requested = True
        self.capture_handler = surface.connect("notify::shortcuts-inhibited", self.capture_changed)
        surface.inhibit_system_shortcuts(None)
        self.capture_timeout = GLib.timeout_add_seconds(4, self.capture_expired)
        GLib.idle_add(self.resolve_capture)

    def capture_changed(self, *_):
        GLib.idle_add(self.resolve_capture)

    def resolve_capture(self):
        if self.focus_loss or self.workout != "shortcuts" or self.paused:
            return GLib.SOURCE_REMOVE
        if self.physical_keyboard.x11:
            if self.state["inputMode"] == "waiting" and self.window.is_active():
                if self.shortcut_x11_grab:
                    self.set_input_mode("exact")
                else:
                    self.capture_unavailable()
            return GLib.SOURCE_REMOVE
        if not self.capture_surface:
            return GLib.SOURCE_REMOVE
        if self.capture_surface.get_property("shortcuts-inhibited"):
            self.capture_granted = True
            if not self.window.is_active():
                return GLib.SOURCE_REMOVE
            if self.capture_timeout:
                GLib.source_remove(self.capture_timeout)
                self.capture_timeout = 0
            if self.state["inputMode"] == "waiting":
                self.set_input_mode("exact")
        elif self.capture_granted or self.state["inputMode"] == "exact":
            # The next engine step can already be waiting even though this
            # surface previously held the compositor's permission.
            self.choose_substitute()
        return GLib.SOURCE_REMOVE

    def capture_after_dialog(self, token):
        if (self.workout == "shortcuts" and self.state["stepToken"] == token and
                self.state["inputMode"] == "waiting" and self.window.is_active()):
            self.resolve_capture()
            if self.state["inputMode"] == "waiting":
                self.capture_unavailable()
        return GLib.SOURCE_REMOVE

    def capture_expired(self):
        self.capture_timeout = 0
        if self.workout == "shortcuts" and self.state["inputMode"] == "waiting" and not self.paused:
            if self.capture_dialog_seen and not self.window.is_active():
                return GLib.SOURCE_REMOVE
            self.capture_unavailable()
        return GLib.SOURCE_REMOVE

    def capture_unavailable(self):
        if self.state.get("namesOnly"):
            self.capture_note = "Для этого действия нужен доступ к системным клавишам."
            self.pause_live()
            return
        if self.state.get("examMode"):
            self.capture_note = "Для экзамена разрешите системные клавиши. Пауза и продолжение запросят доступ снова."
            self.pause_live()
            return
        self.capture_note = "Система оставила сочетание за собой. Выполните учебную замену в строке."
        self.choose_substitute()

    def set_input_mode(self, mode):
        if self.state["inputMode"] != mode:
            self.pressed.clear()
        state = self.call("shortcut-input-mode", mode=mode, stepToken=self.state["stepToken"])
        if state:
            self.render_shortcut_state(state)

    def choose_substitute(self):
        if self.workout == "shortcuts" and (self.state.get("examMode") or self.state.get("namesOnly")):
            if not self.paused:
                self.set_input_mode("waiting")
                self.capture_unavailable()
            return GLib.SOURCE_REMOVE
        self.request_exact = False
        if self.workout == "shortcuts" and self.state["needsSystem"] and self.state["substituteKeys"]:
            self.set_input_mode("substitute")
            if self.window.is_active() and not self.paused:
                self.hero.grab_focus()
        return GLib.SOURCE_REMOVE

    def close_request(self, *_):
        self.release_system_typing_capture()
        if self.allow_close:
            return False
        if self.live_save_blocked():
            self.confirm_live_discard(self.close_typing_window)
            return True
        if self.typing_save_panel:
            _, _, retry, _ = self.typing_save_panel
            retry.grab_focus()
            return True
        if self.typing_session.phase in ("starting", "closing"):
            self.stop(show_result=False, after=self.close_typing_window)
            return True
        active = bool(self.lab and self.lab.active) or bool(self.workout) or self.recording
        if not active:
            return False
        if self.lab and self.lab.active:
            self.lab.leave()
            return False
        elif self.workout == "typing" and self.state.get("isExam"):
            self.stop(show_result=False, after=self.close_typing_window)
            return True
        elif self.workout == "shortcuts":
            if not self.paused:
                self.pause_live()
            self.update_capture(False)
        elif self.workout == "typing" and not self.paused:
            self.typing_pause()
        if self.close_dialog is not None:
            self.close_dialog.present()
            return True
        dialog = Gtk.MessageDialog(transient_for=self.window, modal=True,
                                   message_type=Gtk.MessageType.QUESTION, text="Закрыть тренажёр?")
        dialog.add_css_class("studio-dialog")
        dialog.add_css_class("save-dialog")
        dialog.get_message_area().add_css_class("message-area")
        if self.window.has_css_class("reference-light"):
            dialog.add_css_class("light-dialog")
        draft = None
        if self.workout == "typing" and self.state.get("canSaveForLater"):
            previous = self.library["typing"].get("savedClassic")
            replace = previous if previous and previous["id"] != self.state["id"] else None
            other = self.library["typing"].get("otherDraftRevision")
            draft = dict(saveForLater=True, replaceRevision=replace["revision"] if replace else other or "")
            detail = "При следующем запуске откройте «Печать» и выберите «Продолжить»."
            if replace:
                detail = (f'«Сохранить и закрыть» заменит занятие «{replace["title"]}» '
                          f'({replace["done"]}/{replace["total"]}).\n'
                          '«Закрыть без сохранения» оставит прежнюю позицию.')
            elif previous:
                detail = ('Без сохранения останется прежняя позиция '
                          f'({previous["done"]}/{previous["total"]}).\n' + detail)
            elif other:
                detail = ("«Сохранить и закрыть» заменит прежнее занятие, которое не удалось открыть.\n"
                          "«Закрыть без сохранения» оставит его в профиле.")
            dialog.set_property("secondary-text", detail)
            dialog.add_button("Остаться", Gtk.ResponseType.CANCEL)
            dialog.add_button("Закрыть без сохранения", Gtk.ResponseType.REJECT)
            dialog.add_button("Сохранить и закрыть", Gtk.ResponseType.ACCEPT).add_css_class("suggested-action")
        else:
            dialog.set_property("secondary-text", "Следующий запуск начнётся с первого задания.")
            dialog.add_button("Остаться", Gtk.ResponseType.CANCEL)
            dialog.add_button("Закрыть", Gtk.ResponseType.ACCEPT).add_css_class("destructive-action")
        dialog.set_default_response(Gtk.ResponseType.CANCEL)
        def answer(widget, response):
            widget.destroy()
            self.close_dialog = None
            if response == Gtk.ResponseType.ACCEPT or draft and response == Gtk.ResponseType.REJECT:
                if self.workout == "typing":
                    self.stop_typing_session(False, False, False, draft if response == Gtk.ResponseType.ACCEPT else None,
                                             after=self.close_typing_window)
                else:
                    self.close_typing_window()
        dialog.connect("response", answer)
        self.close_dialog = dialog
        dialog.present()
        return True

    def close_typing_window(self):
        self.workout = None
        self.allow_close = True
        self.window.close()

    def running_practice(self):
        if self.lab:
            return bool(self.lab.active and not self.lab.state["paused"])
        return bool(self.workout and not self.paused and self.typing_session.phase != "closing")

    def focus_changed(self, *_):
        selection = self.selection
        if selection:
            selection.focus(self.window.is_active())
        if self.window.is_active():
            self.physical_keyboard.refresh()
            self.check_picker_return()
            self.credit_native_shortcut()
            if self.focus_loss:
                # Wayland can deliver the new keyboard group just after focus-in.
                GLib.timeout_add(180, self.settle_focus_loss, self.focus_loss)
            if self.lab:
                self.lab.focus(True)
            elif self.system_typing_pending:
                GLib.idle_add(self.resolve_system_typing_capture)
            elif self.workout == "shortcuts" and self.state["inputMode"] == "waiting":
                GLib.idle_add(self.resolve_capture)
                if self.capture_dialog_seen:
                    GLib.timeout_add(250, self.capture_after_dialog, self.state["stepToken"])
            return

        self.end_preset_capture()
        if popup := self.active_control_popup():
            popup.popdown()
        # A picker or the window manager can swallow Space and all releases.
        if self.shortcut_x11_grab:
            self.update_capture(False)
        if self.typing_x11_grab:
            self.release_system_typing_capture()
        # Remember which layout was active before Super went down.
        picker_prefix = self.pending_super
        switch_source = self.layout_chord_source
        held = set(self.physical_keyboard.down.values())
        win_prefix = bool(held & {"LSuper", "RSuper"}) and held <= {"LSuper", "RSuper", "LShift", "RShift"}
        self.pending_super = self.layout_chord_source = None
        self.physical_keyboard.clear()
        self.control_keycodes.clear()
        self.mouse_reset_keycode = None
        self.practice_pause_armed = None
        if self.recording:
            self.capture_keys = []
        if self.workout == "shortcuts" and self.state["inputMode"] == "waiting":
            self.capture_dialog_seen = True
            return
        if self.workout == "shortcuts" and self.state["activity"] in ("layout", "layout-back", "layout-after"):
            self.pressed.clear()
            return
        if not self.running_practice():
            if self.lab:
                self.lab.focus(False)
            return
        if self.focus_loss:
            return
        before = switch_source or (picker_prefix[-1] if picker_prefix else self.native_layout() or self.layout)
        loss = self.focus_loss = PracticeFocusLoss(before, switch_source is not None)
        if self.workout == "typing":
            self.typing_session.request("practice-hold", lambda _: None, snapshot=False, scope="typing")
        else:
            self.call("practice-hold", scope="live" if self.lab else self.workout)
        self.pressed.clear()
        if self.lab:
            self.lab.forget_physical_keys()
            self.lab.pressed.clear()
        # GNOME may consume both keys for the entire time its picker is
        # visible. Keep the clock held and classify the focus loss on return.
        gnome_wayland = (self.sources.gnome_session and
                         self.window.get_display().__gtype__.name == "GdkWaylandDisplay")
        if not win_prefix and not switch_source and not gnome_wayland:
            GLib.timeout_add(300, self.settle_focus_loss, loss)

    def native_layout(self):
        return active_keyboard_layout(Gdk, self.window.get_display(), self.physical_keyboard.layout_probe,
                                      gnome_source=self.sources.recent_layout)

    def keyboard_layout_changed(self, *_):
        selection = self.selection
        if getattr(selection, "navigation_practice", False):
            selection.refresh_navigation_layout(self.native_layout())
            return
        if self.focus_loss:
            self.check_picker_return()
        elif self.window.is_active() and (self.workout or self.lab and self.lab.active):
            self.update_layout(None, "")
            self.credit_native_shortcut()

    def verify_native_shortcut(self):
        return (self.workout == "shortcuts" and not self.paused and self.state.get("canVerifyNativeLayout", False)
                and "Super+Space" in self.sources.bindings())

    def credit_native_shortcut(self):
        prefix = self.shortcut_layout_prefix
        if prefix is None or not self.window.is_active() or self.focus_loss:
            return
        token, modifier, keycode, before, deadline = prefix
        if (GLib.get_monotonic_time() >= deadline or not self.verify_native_shortcut() or
                self.state["stepToken"] != token):
            self.shortcut_layout_prefix = None
            return
        after = self.native_layout()
        if after not in ("EN", "RU") or after == before:
            return
        self.shortcut_layout_prefix = self.pending_super = None
        self.physical_keyboard.down.pop(keycode, None)  # GNOME may own the release.
        self.pressed.discard(modifier)
        self.layout = after
        self.show_layout()
        state = self.call("shortcut-native-layout", stepToken=token, key=modifier, before=before, after=after)
        if state:
            self.shortcut_feedback_action(state)
            self.render_shortcut_state(state)

    def check_picker_return(self):
        if not self.focus_loss or not self.window.is_active():
            return
        current = self.native_layout()
        if not current or (current == self.focus_loss.layout and not self.focus_loss.saw_switch_chord):
            return
        self.focus_loss = None
        self.layout = current
        self.show_layout()
        if self.lab and self.lab.active:
            if self.lab.window_only_keys or (self.lab.surface and self.lab.surface.get_property("shortcuts-inhibited")):
                self.lab.resume_with_capture()
            else:
                self.lab.pause_run("Захват клавиш прерван. Разрешите его, чтобы продолжить.")
        elif self.workout == "typing":
            self.bilingual_input_layout = current
            if self.state.get("requiresSystemCapture") and not self.system_typing_available():
                self.typing_pause()
            else:
                self.typing_session.request("typing-resume", self.receive_typing_state,
                                            layout=current, systemCapture=self.system_typing_available())
        elif self.workout == "shortcuts":
            state = self.call("shortcut-resume")
            if state:
                self.render_shortcut_state(state)
                self.capture_was_revoked()
                self.credit_native_shortcut()

    def settle_focus_loss(self, loss):
        if self.focus_loss is not loss:
            return GLib.SOURCE_REMOVE
        self.check_picker_return()
        if self.focus_loss is loss:
            self.focus_loss = None
            if self.lab:
                self.lab.focus(False)
            elif self.workout == "shortcuts":
                self.pause_live()
            elif self.workout == "typing":
                self.typing_pause()
        return GLib.SOURCE_REMOVE

    def show_practice_pause(self, paused):
        if self.workout == "typing" and self.typing_duration_layer.get_visible():
            return
        recovery = self.state.get("errorPause") if self.workout == "typing" and not paused else None
        if recovery and recovery.get("awaitingCorrect"):
            recovery = None
        view = self.typing_recovery_view
        was_recovering = view is not None and view.get_visible()
        was_paused = self.practice_pause_layer.get_visible()
        if self.workout == "typing" and view is not None:
            if recovery or was_recovering:
                view.sync(recovery, self.navigation_editor if self.state.get("navigationStats") else None)
        self.practice_content.set_sensitive(not paused and recovery is None)
        if self.workout == "typing":
            self.typing_arcade.pause_paint(paused)
            self.typing_pause_menu.set_sensitive(not paused and not self.state.get("isReview", False))
        elif self.workout == "shortcuts":
            self.shortcut_arcade.pause_paint(paused)
        self.practice_pause_layer.set_visible(paused)
        if not paused:
            self.practice_pause_armed = None
        if paused and not was_paused:
            self.window.set_focus_visible(True)
            self.practice_resume.grab_focus()
        elif recovery and not was_recovering:
            self.typing_recovery_keys.update(self.physical_keyboard.down)
            self.pressed.clear()
            view.grab_focus()
        elif was_recovering and not paused and self.workout == "typing":
            self.typing_hero.grab_focus()

    def restart_practice(self):
        if not self.paused:
            return
        if self.workout == "shortcuts":
            if self.begin_shortcut_run(**self.shortcut_start_options):
                self.hero.grab_focus()
        elif self.workout == "typing":
            review = self.state.get("isReview")
            system = bool(self.state.get("requiresSystemCapture"))

            if self.typing_session.phase:
                return

            def restart():
                if self.workout != "typing" or not self.paused:
                    self.release_system_typing_capture()
                    return
                payload = dict(layout=self.layout, systemCapture=system)
                if review:
                    self.open_typing_session("typing-review-start", self.accept_typing_run,
                                             sourceId=self.typing_review_source, **payload)
                else:
                    self.open_typing_session("typing-start", self.accept_typing_run,
                                             **(self.typing_start_options | payload))

            if system:
                self.request_system_typing_capture(restart)
            else:
                restart()

    def pause_live(self):
        self.focus_loss = self.shortcut_layout_prefix = None
        if self.paused:
            state = self.call("shortcut-resume")
            if state:
                self.paused = False
                self.render_shortcut_state(state)
                self.hero.grab_focus()
        else:
            self.paused = True
            self.pressed.clear()
            self.show_practice_pause(True)
            if self.state["needsSystem"] and self.state["inputMode"] == "exact":
                self.call("shortcut-pause")
                self.set_input_mode("waiting")
            else:
                state = self.call("shortcut-pause")
                self.render_shortcut_state(state or self.state)

    @staticmethod
    def clock_text(seconds):
        minutes, seconds = divmod(int(seconds), 60)
        return f"{minutes:02}:{seconds:02}"

    def stop(self, completed=False, show_result=True, *, save_typing=False, after=None):
        if self.workout == "typing" or self.typing_session.phase in ("starting", "closing"):
            self.stop_typing_session(completed, show_result, save_typing, after=after)
            return
        self.focus_loss = self.pending_super = self.layout_chord_source = self.shortcut_layout_prefix = None
        previous = self.workout
        if completed and show_result and previous == "shortcuts":
            self.play_effect("fireworks")
        if previous == "shortcuts":
            self.shortcut_arcade.set_paint(False)
            self.shortcut_arcade.reset()
            self.shortcut_arcade.set_scene(None)
        self.workout = None
        self.paused = False
        if previous:
            self.show_practice_pause(False)
        self.update_capture(False)
        self.release_system_typing_capture()
        self.pressed.clear()
        if previous == "shortcuts":
            result = self.call("shortcut-result")
            settings = (self.run_picker.get_selected(), self.tier_picker.get_selected(), self.limit_picker.get_selected())
            if show_result and result:
                self.build_result(previous, result, settings, completed)
            else:
                self.change_group()

    def stop_typing_session(self, completed, show_result, save, draft=None, *, after):
        if self.typing_save_panel:
            return
        if after is not None:
            self.typing_close_after = after
        if self.typing_session.phase == "closing":
            return
        self.focus_loss = self.pending_super = self.layout_chord_source = self.shortcut_layout_prefix = None
        self.release_system_typing_capture()
        self.pressed.clear()
        if self.workout == "typing":
            self.practice_content.set_sensitive(False)
            self.practice_pause_layer.set_sensitive(False)
            self.typing_save_attempt = (completed, show_result, save, draft)
        settings = (self.typing_level.get_selected(), self.typing_time.get_selected(), self.typing_cycles.get_selected())

        def finished(result=None):
            next_page, self.typing_close_after = self.typing_close_after, None
            self.clear_typing_session()
            if next_page:
                next_page()
            elif result:
                if completed:
                    self.play_effect("fireworks")
                self.build_result("typing", result, settings, completed)

        operation = "typing-stop" if show_result or save else "typing-suspend"
        self.typing_session.finish(operation, self.layout, lambda: show_result and not self.typing_close_after,
                                   finished, **(draft or {}))

    def clear_typing_session(self):
        self.typing_session.reset()
        self.focus_loss = None
        self.release_system_typing_capture()
        self.pressed.clear()
        if self.workout != "typing":
            return
        self.restore_typing_pause_panel()
        self.typing_save_attempt = None
        self.practice_pause_layer.set_sensitive(True)
        self.workout = None
        self.paused = False
        self.typing_arcade.set_paint(False)
        self.typing_arcade.reset()
        self.typing_duration_layer.set_visible(False)
        self.typing_arcade.set_scene(None)
        self.typing_recovery_view.sync(None)
        self.show_practice_pause(False)
        self.typing_exam_light = False
        self.apply_reference_theme()
        self.update_typing_catalog_scene()
        self.typing_prep.set_visible(True)
        self.typing_hero.set_visible(False)
        self.typing_controls.set_visible(False)

    def typing_request_failed(self, error, disconnected):
        if not disconnected and self.typing_session.phase == "closing" and self.workout == "typing":
            self.typing_session.phase = None
            self.paused = True
            self.typing_duration_layer.set_visible(False)
            self.show_practice_pause(True)
            self.show_typing_save_failure(str(error))
            return
        after, self.typing_close_after = self.typing_close_after, None
        if disconnected or self.typing_session.phase == "closing":
            self.clear_typing_session()
        elif self.typing_session.phase:
            self.typing_session.phase = None
            self.release_system_typing_capture()
        if after:
            after()
        self.message(str(error))

    def show_typing_save_failure(self, detail):
        self.restore_typing_pause_panel()
        self.message()
        retry = button("Повторить сохранение", self.retry_typing_save, "reference-primary")
        discard = button("Выйти без сохранения", self.discard_typing_save)
        panel = pause_panel(retry, "", discard, heading="Не удалось сохранить занятие",
                            hint_text="", notice=detail)
        previous = self.practice_pause_layer.get_first_child()
        self.practice_pause_layer.remove(previous)
        self.practice_pause_layer.append(panel)
        self.practice_pause_layer.set_sensitive(True)
        self.typing_save_panel = panel, previous, retry, discard
        retry.grab_focus()

    def restore_typing_pause_panel(self):
        if self.typing_save_panel:
            panel, previous, _, _ = self.typing_save_panel
            self.practice_pause_layer.remove(panel)
            self.practice_pause_layer.append(previous)
            self.typing_save_panel = None

    def retry_typing_save(self):
        if self.typing_session.phase or not self.typing_save_attempt:
            return
        self.restore_typing_pause_panel()
        self.stop_typing_session(*self.typing_save_attempt, after=None)

    def discard_typing_save(self):
        if self.typing_session.phase:
            return
        self.practice_pause_layer.set_sensitive(False)

        def discarded(_):
            after, self.typing_close_after = self.typing_close_after, None
            self.clear_typing_session()
            (after or self.return_from_typing)()

        self.typing_session.finish("typing-discard", self.layout, lambda: False, discarded)

    def start_on_click(self, surface, start):
        gesture = Gtk.GestureClick()
        gesture.connect("released", lambda *_: start() if not self.workout else None)
        surface.add_controller(gesture)

    def lesson_progress(self):
        bar = ArcadeMeter()
        bar.add_css_class("lesson-progress")
        return bar

    def lesson_controls(self, pause, finish, crumb=None):
        self.pause_button = button("Пауза", pause, "mini")
        self.pause_button.set_tooltip_text("Пауза · Esc")
        self.finish_button = button("Завершить", finish, "stop")
        self.finish_button.set_tooltip_text("Завершить · F10")
        controls = row(5, "workout-controls")
        if crumb is not None:
            controls.append(expand(crumb))
        self.hint_buttons = {}
        for key, icon, label in (("keys", "count", "Клавиатура"), ("hands", "hand", "Руки"),
                                 ("mistakes", "mistake", "Ошибки")):
            toggle = Gtk.ToggleButton()
            glyph = ReferenceGlyph(icon, 19)
            toggle.set_child(add(row(5), glyph, text(label)) if crumb is None else glyph)
            toggle.add_css_class("hint-toggle")
            if key == "mistakes":
                toggle.add_css_class("mistake-toggle")
            setting = {"keys": "showKeys", "hands": "showHands", "mistakes": "showMistakeKey"}[key]
            toggle.set_active(self.library.get(setting, True))
            toggle.connect("toggled", lambda widget, key=key: self.apply_hint(key, widget.get_active()))
            self.hint_buttons[key] = toggle
            controls.append(toggle)
        self.hint_titles("F4", "F7")
        bind_name(self.hint_buttons["mistakes"], "Подсветка ошибочной клавиши")
        self.hint_buttons["mistakes"].set_tooltip_text("Подсветка ошибочной клавиши")
        if crumb is not None:
            return add(controls, self.pause_button, self.finish_button)
        controls.set_halign(Gtk.Align.CENTER)
        self.typing_hints = controls
        self.typing_actions = add(row(6, "workout-controls"), self.pause_button, self.finish_button)
        self.typing_actions.set_valign(Gtk.Align.CENTER)
        self.typing_actions.add_css_class("typing-actions")
        return controls

    def hint_titles(self, keys, hands):
        for key, label, binding in (("keys", "Клавиатура", keys), ("hands", "Руки", hands)):
            hint = label + " · " + physical_key_hint(binding, self.library)
            self.hint_buttons[key].set_tooltip_text(hint)
            bind_name(self.hint_buttons[key], hint)

    def apply_hint(self, key, enabled):
        updated = self.call("settings", **{("mistakeKeys" if key == "mistakes" else key): enabled})
        if not updated:
            return
        self.library = updated
        if self.mode == "shortcuts":
            if self.workout:
                self.render_shortcut_state(self.state)
            else:
                self.update_preview()
        elif self.workout == "typing":
            self.render_typing_state(self.state)
        elif self.mode == "typing":
            self.guide.set_visible(False)

    def hint_key(self, key):
        if self.workout == "shortcuts" and self.state.get("namesOnly"):
            return
        if self.workout == "typing" and self.state.get("isExam"):
            return
        toggle = self.hint_buttons[key]
        if toggle.get_sensitive():
            toggle.set_active(not toggle.get_active())

    def typing_error_pause_seconds(self):
        return self.library.get("typingErrorPauseSeconds", 3)

    def typing_error_pause_max(self):
        return self.library.get("maxTypingErrorPauseSeconds", 10)

    def save_typing_error_pause(self, seconds):
        updated = self.call("settings", typingErrorPauseSeconds=seconds)
        if updated and not self.engine.storage_error:
            self.library = updated
            return True
        return False

    def build_typing_pause_menu(self):
        menu = Gtk.Button()
        menu.add_css_class("mini")
        readout = text("")
        menu.set_child(add(row(6), ReferenceGlyph("dumbbell", 19), readout))
        layer = self.typing_duration_layer
        panel = box(Gtk.Orientation.VERTICAL, 10, "practice-pause-panel")
        panel.set_halign(Gtk.Align.CENTER)
        panel.set_valign(Gtk.Align.CENTER)
        panel.set_vexpand(True)
        layer.append(panel)
        panel.append(text("Пауза после ошибки", "pause-title"))
        choices = Gtk.Grid(column_spacing=5, row_spacing=5, column_homogeneous=True)
        panel.append(choices)
        self.typing_duration_options = []

        def show_current():
            review = bool(self.state and self.state.get("isReview"))
            seconds = self.typing_error_pause_seconds()
            duration = self.library["typingReviewErrorPauseSeconds"] if review else seconds
            label = f"{duration} с" if duration else "выкл."
            minimum = self.library["minTypingReviewErrorPauseSeconds"]
            readout.set_label(label)
            menu.set_tooltip_text((f"Обязательная пауза в работе над ошибками · минимум {minimum} с · сейчас " + label)
                                  if review else "Пауза после ошибки · " + label)
            bind_name(menu, menu.get_tooltip_text())
            menu.set_sensitive(not review and not self.paused)
            for value, item in enumerate(self.typing_duration_options):
                if value == seconds and not review:
                    item.add_css_class("selected")
                else:
                    item.remove_css_class("selected")
        self.refresh_typing_pause_control = show_current

        def select(seconds):
            if not self.save_typing_error_pause(seconds):
                return
            show_current()
            self.close_typing_duration()

        for value in range(self.typing_error_pause_max() + 1):
            choice = button(f"{value} с" if value else "Выключить", lambda seconds=value: select(seconds), "reference-quiet")
            self.typing_duration_options.append(choice)
            if value:
                choices.attach(choice, (value-1) % 5, 1 + (value-1) // 5, 1, 1)
            else:
                choices.attach(choice, 0, 0, 5, 1)
        self.typing_duration_cancel = button("Отмена", self.close_typing_duration, "reference-quiet")
        panel.append(self.typing_duration_cancel)

        def open_duration(*_):
            if self.workout != "typing" or self.paused or self.typing_session.phase:
                return
            self.typing_session.request("practice-hold", lambda _: None, snapshot=False, scope="typing")
            self.paused = True
            self.typing_arcade.pause_paint(True)
            self.pressed.clear()
            self.release_system_typing_capture()
            self.practice_content.set_sensitive(False)
            self.typing_duration_layer.set_visible(True)
            self.typing_duration_options[self.typing_error_pause_seconds()].grab_focus()

        menu.connect("clicked", open_duration)
        show_current()
        return menu

    def close_typing_duration(self):
        self.typing_duration_layer.set_visible(False)
        if self.workout == "typing":
            if self.window.is_active():
                self.typing_resume()
            else:
                self.typing_pause()

    def shortcut_control_keys(self):
        state = self.state
        step = state["step"]
        guide = state["guide"]
        tokens = {item["token"] for item in guide["steps"][step]} if guide and step < len(guide["steps"]) else set()
        tokens.update(state.get("reservedControls") or ())
        return ("F9" if "F4" in tokens else "F4", "F10" if "F7" in tokens else "F7", "F11" if "F8" in tokens else "F8")

    def shortcut_finish_key(self):
        reserved = set(self.shortcut_control_keys())
        reserved.update(self.state.get("reservedControls") or ())
        reserved.update(self.state["skill"].get("keys", "").replace(" → ", "+").split("+"))
        for key in ("F10", "F12", "F11", "F9"):
            if key not in reserved:
                return key
        return ""

    def update_layout(self, controller, character):
        bilingual = self.workout == "typing" and self.state.get("bilingual")
        # A composed or remapped character does not prove a layout switch.
        candidate = keyboard_layout_for_event(
            Gdk, self.window.get_display(), "" if bilingual else character,
            controller.get_group() if controller is not None else None, self.physical_keyboard.layout_probe,
            gnome_source=self.sources.recent_layout)
        if bilingual:
            self.bilingual_input_layout = candidate
        if candidate and candidate != self.layout:
            self.layout = candidate
            self.show_layout()
            if not self.workout and not self.recording and not self.result_kind and self.mode == "shortcuts":
                self.refresh()
                self.change_group()
            elif not self.workout and not self.result_kind and self.mode == "typing":
                self.refresh_typing_records()

    def key_pressed(self, controller, keyval, keycode, modifiers):
        if self.handle_mouse_reset_key(keyval, keycode, modifiers):
            return True
        if popup := self.active_control_popup():
            # A native popover is its own GTK event target on X11. Its own
            # controller handles focused menu keys on both backends.
            if inside_widget(self.window.get_focus(), popup):
                return False
            return popup.key_pressed(None, keyval, keycode, modifiers)
        selection = self.selection
        if selection:
            if getattr(selection, "navigation_practice", False):
                character = chr(value) if (value := Gdk.keyval_to_unicode(keyval)) else ""
                candidate = keyboard_layout_for_event(Gdk, self.window.get_display(), character,
                    controller.get_group() if controller is not None else None, self.physical_keyboard.layout_probe,
                    gnome_source=self.sources.recent_layout)
                selection.refresh_navigation_layout(candidate)
            key = self.physical_keyboard.press(keyval, keycode, editor_navigation=True)
            if not key:
                name = Gdk.keyval_name(keyval) or ""
                key = {"Return": "Enter", "Escape": "Esc", "space": "Space", "BackSpace": "Backspace", "Control_L": "LCtrl", "Control_R": "RCtrl", "Shift_L": "LShift", "Shift_R": "RShift", "Alt_L": "LAlt", "Alt_R": "RAlt"}.get(name, name.upper() if len(name) == 1 else name)
            if not hasattr(selection, "fallback_keycodes"):
                selection.fallback_keycodes = {}
            selection.fallback_keycodes[keycode] = key
            return selection.key_down(key, keyval)
        if keycode in self.control_keycodes:
            return True
        if self.preset_capture:
            held, keys, _, _ = self.preset_capture
            key = self.physical_keyboard.press(keyval, keycode)
            if key == "Esc" and not held:
                self.end_preset_capture()
                self.control_keycodes.add(keycode)
            elif keycode not in held:
                held.add(keycode)
                if (key or None) not in keys:
                    keys.append(key or None)
            return True
        if (self.running_practice() and not self.active_control_popup()
                and not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK |
                                     Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK)):
            focus = self.window.get_focus()
            control = None
            activation = keyval in (Gdk.KEY_space, Gdk.KEY_Return, Gdk.KEY_KP_Enter)
            if self.workout == "typing":
                if self.state.get("code") and keyval == Gdk.KEY_F6:
                    control = self.code_splash_toggle
                elif activation and focus in (self.typing_paint_toggle, self.code_splash_toggle):
                    control = focus
            elif activation and ((self.workout == "shortcuts" and focus is self.shortcut_paint_toggle)
                                 or (self.lab and focus is self.lab.paint_toggle)):
                control = focus
            if control is not None:
                self.control_keycodes.add(keycode)
                control.set_active(not control.get_active())
                return True
        if (self.lab and self.lab.active and keyval in (Gdk.KEY_space, Gdk.KEY_Return, Gdk.KEY_KP_Enter)
                and not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK |
                                     Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK)
                and inside_widget(self.window.get_focus(), self.lab.settings_menu)):
            self.control_keycodes.add(keycode)
            self.lab.settings_menu.popup()
            return True
        repeat = keycode in self.physical_keyboard.down
        key = self.physical_keyboard.press(keyval, keycode, editor_navigation=(
            self.workout == "typing" and self.state.get("logicalNavigation", False)))
        if self.shortcut_layout_prefix and key not in (self.shortcut_layout_prefix[1], "Space"):
            self.shortcut_layout_prefix = None
        if self.workout == "typing" and self.typing_duration_layer.get_visible():
            self.control_keycodes.add(keycode)
            if key == "Esc":
                self.close_typing_duration()
                return True
            if key == "Tab":
                controls = [*self.typing_duration_options, self.typing_duration_cancel]
                current = self.window.get_focus()
                index = controls.index(current) if current in controls else -1
                delta = -1 if modifiers & Gdk.ModifierType.SHIFT_MASK else 1
                controls[(index + delta) % len(controls)].grab_focus()
                return True
            return False
        if (repeat and self.update_card and keyval in (Gdk.KEY_Return, Gdk.KEY_KP_Enter, Gdk.KEY_space)
                and inside_widget(self.window.get_focus(), self.update_card)):
            # Checking, downloading and restarting each need a fresh key.
            return True
        if repeat and self.workout == "shortcuts":
            return True
        if self.workout == "typing" and repeat and (keycode in self.typing_recovery_keys or self.paused and key == "Space"):
            return True
        if (self.workout == "typing" and repeat and not self.paused and
                key in ("Tab", "Right") and (self.state.get("code") or {}).get("assisted")):
            return True
        if repeat and key == "Esc" and (self.workout or self.lab and self.lab.active):
            return True
        character = chr(value) if (value := Gdk.keyval_to_unicode(keyval)) else ""
        self.update_layout(controller, character)
        if self.focus_loss and self.window.is_active():
            self.settle_focus_loss(self.focus_loss)
        if (self.workout or self.lab and self.lab.active) and not self.recording:
            if key in ("LSuper", "RSuper") and not repeat and not self.pending_super:
                # The compositor may consume Space and deliver only Super-up.
                # Delay a standalone Win action until its use is known.
                self.pending_super = (key, character, modifiers, keycode, self.layout)
                other_modifiers = Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SHIFT_MASK
                if not modifiers & other_modifiers and self.verify_native_shortcut():
                    if before := self.native_layout():
                        self.shortcut_layout_prefix = (self.state["stepToken"], key, keycode, before,
                                                       GLib.get_monotonic_time() + 2_000_000)
                return True
            super_down = bool(modifiers & Gdk.ModifierType.SUPER_MASK or self.pending_super or
                              any(k in ("LSuper", "RSuper") for k in self.physical_keyboard.down.values()))
            if key == "Space" and super_down and not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK):
                if not self.expects_layout_space():
                    self.layout_chord_source = self.pending_super[-1] if self.pending_super else self.layout
                    self.pending_super = None
                    return True
            self.layout_chord_source = None
            if self.pending_super:
                if repeat and key == self.pending_super[0]:
                    return True
                self.flush_super()
        return self.dispatch_key(key, character, modifiers, keycode)

    def expects_layout_space(self):
        if not self.running_practice():
            return False
        if self.lab:
            if self.lab.exam_mode:
                return self.lab.state.get("acceptsNativeLayoutChord", False)
            task_keys = self.lab.state.get("task", {}).get("keys", "")
            # An inhibited Wayland session uses the trainer's virtual layout.
            if not self.lab.window_only_keys and self.lab.route_kind != "exam":
                return True
        elif self.workout == "typing":
            task_keys = "+".join(self.state.get("expectedKeys", ())) if self.state.get("expectedKind") == "command" else ""
        else:
            if self.state.get("examMode") or self.state.get("namesOnly"):
                return self.state.get("acceptsNativeLayoutChord", False)
            if self.state["activity"] in ("layout", "layout-back", "layout-after"):
                return True
            task_keys = self.state["inputKeys"]
        tokens = task_keys.replace(" → ", "+").split("+")
        return "Space" in tokens and any(key in tokens for key in ("Super", "LSuper", "RSuper"))

    def flush_super(self):
        key, char, modifiers, code, _layout = self.pending_super
        self.pending_super = None
        self.dispatch_key(key, char, modifiers, code)

    def open_section_key(self, key, modifiers):
        destination = section_destination(key, modifiers)
        if not destination:
            return False
        # Changing pages can release a keyboard grab before the digit comes
        # up. Make repeats harmless without waiting for that missing event.
        if self.mode != destination or self.result_kind or self.workout:
            self.navigate(destination)
        return True

    def dispatch_key(self, key, character, modifiers, keycode):
        if self.lab:
            handled = self.lab.key_down(key, character, modifiers, keycode)
            if not handled and self.lab and not self.lab.active:
                return self.open_section_key(key, modifiers)
            return handled
        if self.recording:
            return self.capture_press(key)
        bare = not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK |
                                Gdk.ModifierType.SUPER_MASK | Gdk.ModifierType.SHIFT_MASK)
        if self.mode == "selection-catalog" and getattr(self, "catalog_search", None):
            search = self.catalog_search
            ctrl = modifiers & Gdk.ModifierType.CONTROL_MASK and not modifiers & (
                Gdk.ModifierType.SHIFT_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK)
            if key == "F" and ctrl and not inside_widget(self.window.get_focus(), self.navigation_menu):
                self.control_keycodes.add(keycode)
                search.select()
                return True
            if bare and key == "Esc" and search.entry.get_text():
                self.control_keycodes.add(keycode)
                search.entry.set_text("")
                search.select()
                return True
            if bare and key in ("Enter", "NumEnter", "Down") and inside_widget(self.window.get_focus(), search.entry):
                self.control_keycodes.add(keycode)
                if search.first is not None:
                    search.first.grab_focus()
                return True
        # A recording owns Ctrl+S before the editor handles this command.
        if (self.mode in ("editor", "shortcut-preset-editor") and key == "S"
                and modifiers & Gdk.ModifierType.CONTROL_MASK
                and not modifiers & (Gdk.ModifierType.SHIFT_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK)
                and inside_widget(self.window.get_focus(), self.page)):
            if self.mode == "editor":
                if self.editor_kind != "text" or not inside_widget(self.window.get_focus(), self.text_form):
                    return False
                save = self.set_save
            else:
                save = getattr(self.preset_editor, "preset_save", None)
            if save is not None and save.get_sensitive():
                self.control_keycodes.add(keycode)
                save.emit("clicked")
            return True
        if inside_widget(self.window.get_focus(), self.navigation_menu) and key in ("Space", "Enter") and bare:
            return False
        if self.typing_session.phase in ("starting", "closing"):
            if key == "Esc" and bare:
                self.stop(show_result=False, after=self.return_from_typing)
            return True
        if self.typing_save_panel:
            _, _, retry, discard = self.typing_save_panel
            focused = self.window.get_focus()
            if key == "Tab" and not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK |
                                                Gdk.ModifierType.SUPER_MASK):
                (discard if focused is retry else retry).grab_focus()
            elif bare and key in ("Enter", "NumEnter", "Space") and focused in (retry, discard):
                self.control_keycodes.add(keycode)
                self.practice_pause_armed = keycode, focused
            return True
        if self.workout and self.paused:
            if key == "Esc" and bare:
                if self.workout == "typing":
                    self.return_from_typing()
                else:
                    self.navigate(self.practice_page(self.workout))
                return True
            if ((key == "Tab" and not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK |
                                                  Gdk.ModifierType.SUPER_MASK)) or
                    (bare and key in ("Left", "Right", "Up", "Down"))):
                actions = (self.practice_resume, self.practice_restart, self.practice_finish)
                focused = self.window.get_focus()
                backwards = key in ("Left", "Up") or bool(modifiers & Gdk.ModifierType.SHIFT_MASK)
                target = (actions[(actions.index(focused) + (-1 if backwards else 1)) % len(actions)]
                          if focused in actions else actions[-1 if backwards else 0])
                self.window.set_focus_visible(True)
                target.grab_focus()
                return True
            if key in ("Enter", "NumEnter", "Space"):
                focused = self.window.get_focus()
                if bare and (focused in (self.practice_restart, self.practice_finish) or
                             (focused is self.practice_resume and key != "Space")):
                    self.control_keycodes.add(keycode)
                    self.practice_pause_armed = (keycode, focused)
                    return True
                if key != "Space":
                    return True
        if self.workout == "shortcuts":
            exam = self.state.get("examMode", False)
            if key == "Esc" and self.state["exitKey"] == "Esc" and bare:
                self.pause_live()
                return True
            if not exam and key and key == self.shortcut_finish_key() and bare:
                self.stop()
                return True
            key_hint, hands_hint, pause_hint = self.shortcut_control_keys()
            if not exam and not self.state.get("namesOnly") and not self.paused and key in (key_hint, hands_hint) and not (self.pressed & MODIFIERS):
                self.hint_key("keys" if key == key_hint else "hands")
                return True
            if (not exam and key == pause_hint and not (self.pressed & MODIFIERS)) or (self.paused and bare and key == "Space"):
                self.pause_live()
                return True
            if (not exam and not self.state.get("namesOnly") and not self.paused and key == self.state["previewKey"] and not (self.pressed & MODIFIERS)
                    and self.state["needsSystem"]):
                self.switch_capture()
                return True
            if self.paused or key in self.pressed or self.state["inputMode"] == "waiting":
                return True
            if self.capture_was_revoked():
                return True
            if self.state["skill"]["action"] == "symbol" and self.state["skill"]["id"].split("-")[1] != self.layout:
                self.feedback.set_label("Вернитесь в раскладку этого упражнения. Можно завершить и выбрать текущую.")
                return True
            self.pressed.add(key)
            if (self.state["activity"] in ("reboot", "layout", "layout-back", "layout-after")
                    and modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK)):
                character = ""
            self.send_shortcut_key(key or "Неизвестная клавиша", True, character,
                                   space=key == "Space" and bare and not self.pressed & MODIFIERS)
            return True
        if self.workout == "typing":
            exam = self.state.get("isExam", False)
            code = self.state.get("code") or {}
            if not self.paused and self.state.get("errorPause") and not self.state["errorPause"].get("awaitingCorrect"):
                if key == "Esc" and bare:
                    self.typing_pause()
                    return True
                elif key == "F10" and bare and not exam:
                    self.stop()
                    return True
                self.typing_recovery_keys.add(keycode)
                return True
            if self.state.get("requiresSystemCapture") and not self.paused and not self.system_typing_available():
                self.typing_pause()
                self.message("Захват системных клавиш прерван. Продолжите занятие, чтобы запросить его снова.")
                return True
            physical = self.state.get("typedActions", False)
            command_target = self.state.get("expectedKind") == "command" and key in self.state.get("expectedKeys", ())
            modified = modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK |
                                    Gdk.ModifierType.SUPER_MASK | Gdk.ModifierType.SHIFT_MASK)
            # Reserved standalone trainer controls never break an authored chord that uses the same key.
            control = not modified and (not command_target or self.paused)
            if key == "Enter" and control and self.window.get_focus() is self.finish_button:
                self.finish_typing()
            elif key == "Esc" and control:
                self.typing_pause()
            elif not exam and key == "F10" and control:
                self.stop()
            elif not exam and not self.paused and key in ("F4", "F7") and control:
                self.hint_key("keys" if key == "F4" else "hands")
            elif (not exam and key == "F8" and control) or (self.paused and key == "Space" and not modified):
                self.typing_pause() if not self.paused else self.typing_resume()
            elif not self.paused:
                if physical and key:
                    self.pressed.add(key)
                    event = TypedKey(key, " " if key == "Space" and bare else "", self.layout, bare)
                    # Physical input and its text share the FIFO. MixedTypingRun
                    # ignores text from a consumed chord or a finished attempt.
                    self.typing_physical(event, pressed=True)
                if not (modified & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK |
                                    Gdk.ModifierType.SUPER_MASK)):
                    edit = ("Dedent" if key == "Tab" and modified & Gdk.ModifierType.SHIFT_MASK else
                            key if key in ("Right", "Backspace", "Up", "Down") and not modified else None)
                    if code.get("assisted") and edit:
                        event = TypedKey(key, "\b" if key == "Backspace" else "", self.layout, bare)
                        self.typing_session.input(event, lambda state: self.receive_typing_input(state, event), edit)
                        return True
                    typed = {"Enter": "\n", "NumEnter": "\n", "Backspace": "\b", "Tab": "\t"}.get(key, character)
                    if (self.state.get("bilingual") and not self.bilingual_input_layout
                            and not (self.state.get("trueType") and typed == "\b")):
                        return True
                    if typed and (typed in ("\n", "\t", "\b") or typed.isprintable()):
                        event = TypedKey(key, typed, self.layout, bare)
                        self.typing_session.input(event, lambda state: self.receive_typing_input(state, event))
            return True
        if key == "F5" and not self.result_kind and self.mode in ("shortcuts", "typing"):
            self.toggle_shortcut() if self.mode == "shortcuts" else self.start_typing()
            return True
        if key == "Esc" and bare and self.mode in ("shortcut-preset-editor", "settings", "updates", "components", "selection-catalog", "broadcast"):
            destination = {"components": "settings", "shortcut-preset-editor": "shortcut-presets",
                           "selection-catalog": "home", "broadcast": "home"}
            if self.mode == "broadcast":
                if self.broadcast_page.stack.get_visible_child_name() == "folder": self.broadcast_page.close_folder()
                else: self.leave_broadcast()
            else: self.navigate(destination.get(self.mode, self.utility_return))
            return True
        if self.result_kind and key == "Esc":
            if self.result_kind == "typing":
                self.return_from_typing()
            else:
                self.navigate(self.practice_page(self.result_kind))
            return True
        if self.result_kind and key == "Space" and not (modifiers & (Gdk.ModifierType.ALT_MASK |
                                                                       Gdk.ModifierType.CONTROL_MASK |
                                                                       Gdk.ModifierType.SHIFT_MASK |
                                                                       Gdk.ModifierType.SUPER_MASK)):
            if inside_widget(self.window.get_focus(), self.page):
                return False
            self.result_default.activate()
            return True
        if (not self.result_kind and self.mode in ("shortcuts", "typing") and key in ("F4", "F7")
                and not (modifiers & (Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SUPER_MASK))):
            self.hint_key("keys" if key == "F4" else "hands")
            return True
        if self.open_section_key(key, modifiers):
            return True
        if (not self.result_kind and self.mode in ("shortcuts", "typing") and key == "Space"
                and not (modifiers & (Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SUPER_MASK))):
            focus = self.window.get_focus()
            if focus is None or not any(focus.get_ancestor(t) or isinstance(focus, t)
                                        for t in (Gtk.DropDown, Gtk.Button, Gtk.CheckButton, Gtk.Popover,
                                                  Gtk.Expander, Gtk.Editable, Gtk.ListBox)):
                self.toggle_shortcut() if self.mode == "shortcuts" else self.start_typing()
                return True
        return False

    def key_released(self, _controller, keyval, keycode, modifiers):
        if keycode == self.mouse_reset_keycode:
            self.mouse_reset_keycode = None
            return
        selection = self.selection
        if selection:
            key = self.physical_keyboard.release(keyval, keycode)
            key = getattr(selection, "fallback_keycodes", {}).pop(keycode, key)
            if key not in self.physical_keyboard.down.values():
                selection.key_up(key)
            return
        key = self.physical_keyboard.release(keyval, keycode)
        self.control_keycodes.discard(keycode)
        self.typing_recovery_keys.discard(keycode)
        if self.preset_capture:
            held, keys, record, _ = self.preset_capture
            if keycode in held:
                held.remove(keycode)
                if not held and keys:
                    chord = keys.copy()
                    keys.clear()
                    record(chord)
            return
        if self.practice_pause_armed and self.practice_pause_armed[0] == keycode:
            _, action = self.practice_pause_armed
            self.practice_pause_armed = None
            if self.paused and action is self.window.get_focus() and not modifiers & (
                    Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK |
                    Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK):
                action.emit("clicked")
            return
        if key in ("LSuper", "RSuper"):
            self.layout_chord_source = None
            self.keyboard_layout_changed()
        if self.pending_super and self.pending_super[0] == key:
            current = self.native_layout()
            if current and current != self.pending_super[-1]:
                self.pending_super = None
            else:
                self.flush_super()
        if self.lab:
            self.lab.key_up(key)
            return
        if self.recording:
            self.capture_release(key)
        elif self.workout == "typing" and self.state.get("typedActions") and key in self.pressed:
            self.pressed.discard(key)
            if not self.paused and not self.typing_session.phase:
                self.typing_physical(TypedKey(key, "", self.layout), pressed=False)
        elif self.workout == "shortcuts" and key in self.pressed:
            self.pressed.remove(key)
            if not self.paused and not self.capture_was_revoked():
                self.send_shortcut_key(key or "Неизвестная клавиша", False, "")

    def capture_was_revoked(self):
        if self.state["needsSystem"] and self.state["inputMode"] == "exact" and not (
                self.shortcut_x11_grab or self.capture_surface and self.capture_surface.get_property("shortcuts-inhibited")):
            self.choose_substitute()
            return True
        return False

    def send_shortcut_key(self, key, pressed, character, *, space=False):
        def display(state):
            if state and self.workout == "shortcuts":
                # Only a bare key-down can use the spacebar's paint effect.
                self.shortcut_feedback_action(state, space=space)
                self.render_shortcut_state(state)

        self.practice_input.request("shortcut-key", display, key=key, pressed=pressed, text=character)

    def practice_input_failed(self, error, disconnected):
        if disconnected:
            self.practice_input.reset()
            if self.lab and self.lab.active:
                self.lab.release_capture()
                self.lab.state = dict(self.lab.state, paused=True)
                self.lab.pause_notice = str(error)
                self.lab.show_pause_modal()
            elif self.workout == "shortcuts" and not self.paused:
                self.paused = True
                self.pressed.clear()
                self.update_capture(False)
                self.show_practice_pause(True)
        self.message(str(error))

    def shortcut_feedback_action(self, state, *, space=False):
        score, before = state["score"], self.state["score"]
        def mistakes(values):
            return values["count"] - values["correct"] + values["substituteCount"] - values["substituteCorrect"]

        solved = (state["solved"], state["step"])
        previous = (self.state["solved"], self.state["step"])
        action = command_paint_action(solved, mistakes(score), previous, mistakes(before), space=space)
        self.workout_feedback_action(self.shortcut_arcade, action)

    def tick(self):
        if self.focus_loss:
            return GLib.SOURCE_CONTINUE
        if self.lab:
            self.lab.tick()
            return GLib.SOURCE_CONTINUE
        # Animation and timers keep polling. A stationary page must not
        # renegotiate all margins and grid columns five times a second.
        width = self.body.get_width() or self.window.get_width()
        if self.workout == "typing":
            width = typing_area_width(width, self.window.get_width(), self.ui_scale.factor)
        geometry = (width, self.body.get_height() or self.window.get_height(), self.mode,
                    bool(self.workout), bool(self.result_kind), self.window.get_width() < 850)
        if (self.mode == "settings" and hasattr(self, "scale_status_label") and
                self._last_scale_factor != self.ui_scale.factor):
            self.update_scale_status()
        if geometry != self._layout_signature:
            self._layout_signature = geometry
            self.reflow_page(*geometry[:2])
        if self.workout == "shortcuts" and not self.paused and self.state["inputMode"] != "waiting":
            self.credit_native_shortcut()
            if self.workout == "shortcuts":
                self.practice_input.request("shortcut-state", self.update_shortcut_clock, poll=True)
        if self.workout == "typing" and not self.paused and not self.typing_session.phase:
            if self.state.get("bilingual"):
                active = self.native_layout()
                if active or self.window.get_display().__gtype__.name == "GdkX11Display":
                    self.bilingual_input_layout = active
                if active and active != self.layout:
                    self.layout = active
                    self.show_layout()
            self.typing_session.request("typing-state", self.receive_typing_state, layout=self.layout)
        return GLib.SOURCE_CONTINUE

    @staticmethod
    def catalog_inset(width):
        return max(12, round(width * .019), (width - 1184) // 2)

    @staticmethod
    def catalog_columns(width):
        return max(1, min(4, (max(0, width) + 12) // 282))

    def reflow_page(self, width, height):
        if self.mode in ("plan", "typing", "shortcuts"):
            narrow = 0 < self.window.get_width() < 850
            if narrow:
                self.body.add_css_class("small-training-window")
            else:
                self.body.remove_css_class("small-training-window")
        elif self.body.has_css_class("small-training-window"):
            self.body.remove_css_class("small-training-window")
        if self.mode in ("plan", "typing") and not self.workout and not self.result_kind:
            narrow_cards = 0 < self.window.get_width() < 850
            if narrow_cards:
                self.page.add_css_class("narrow-cards")
            else:
                self.page.remove_css_class("narrow-cards")
            if self.mode == "plan" and getattr(self, "plan_actions", None):
                self.plan_grid.set_max_children_per_line(2 if narrow_cards else 3)
        if self.mode in ("circle", "editor", "settings", "shortcut-presets", "shortcut-preset-editor"):
            inset = max(0, (width - 1450) // 2)
            if self.mode == "editor" and hasattr(self, "editor_host"):
                sidebar = self.editor_host.get_first_child()
                if sidebar:
                    sidebar.set_size_request(min(390, max(248, int(min(width, 1450) * .28))), -1)
            self.page.set_margin_start(inset)
            self.page.set_margin_end(inset)
        if self.mode == "home" and getattr(self, "reference_catalog", None):
            if self.reference_catalog.has_css_class("live-public-home"):
                inset = max(0, (width - 1250) // 2)
                self.reference_catalog_board.set_margin_start(inset)
                self.reference_catalog_board.set_margin_end(inset)
            if 0 < height <= 800:
                self.reference_catalog.add_css_class("compact-catalog")
            else:
                self.reference_catalog.remove_css_class("compact-catalog")
        if self.mode == "progress":
            if height <= 650:
                self.page.add_css_class("compact-height")
            else:
                self.page.remove_css_class("compact-height")
            self.typing_progress_view.guide.reflow(width)
        if self.guide:
            if height <= 665:
                self.page.add_css_class("compact-height")
            else:
                self.page.remove_css_class("compact-height")
            inset = max(12, round(width * .019))
            if self.workout == "typing":
                # Include the page's own margins before apportioning the
                # compact keyboard and its two hands. Guide padding is local.
                narrow = width < 1120
                self.guide.reflow(width - 2 * inset - 14 if narrow else width, compact=narrow)
                self.fit_typing_aids(height)
            else:
                self.guide.reflow(width)
            if self.mode in ("typing", "shortcuts") and not self.workout and not self.result_kind:
                inset = self.catalog_inset(width)
                if self.mode == "shortcuts":
                    scroll_height = max(226, min(632, height - 326))
                    self.command_scroll.set_min_content_height(scroll_height)
            self.page.set_margin_start(inset)
            self.page.set_margin_end(inset)
            progress = self.live_progress if self.mode == "shortcuts" else self.typing_progress
            progress.set_margin_start(round(width * .093))
            progress.set_margin_end(round(width * .093))
            if self.mode == "typing" and not self.workout and not self.result_kind:
                self.reflow_typing_cards(width - 2 * inset - 40)

    def update_shortcut_clock(self, state):
        if state and self.workout == "shortcuts":
            self.live_timer.set_label(self.clock_text(state["seconds"]))

    def fit_typing_aids(self, height):
        # The header has already taken its share. Work in the body allocation,
        # including when F4 changes the required space without a window resize.
        code = self.code_view.get_visible()
        guided = self.guide.get_visible() and height <= 810
        recover = bool(self.typing_error_pause_seconds())
        layout = (height if guided else 0, code, recover)
        if layout == self.typing_guide_fit:
            return
        self.typing_guide_fit = layout
        if guided:
            self.page.add_css_class("typing-aids")
        else:
            self.page.remove_css_class("typing-aids")
        self.code_heading.set_visible(code and not guided)
        self.code_view.set_guide_height(max(124, min(268, height - 405)) if code and guided else None)
        # Hold both the instruction and error line steady during a mistake.
        status = 53 if guided else 27 if code and not recover else 76
        self.typing_status_area.set_size_request(-1, status)

    def build_typing(self):
        self.typing_guide_fit = None
        catalog = self.library["typing"]
        self.typing_lessons = {item["id"]: item for item in catalog["lessons"] if item.get("group")}
        self.typing_exams = {item["id"]: item for item in (*catalog.get("exams", ()), *catalog.get("practicalExams", ())) if item["language"] in ("RU", "EN")}
        self.typing_languages = {item["id"]: item["language"] for item in catalog["lessons"] + list(self.typing_exams.values())}
        self.typing_languages.update(Russian="RU", WordsRU="RU", WeakRU="RU", English="EN", WordsEN="EN", WeakEN="EN")
        self.typing_options = [(item["id"], item["title"]) for item in catalog["modes"]
                               if item["id"] not in self.RETIRED_TYPING_MODES]
        self.typing_options += [(item["id"], item["title"]) for item in catalog["projects"] + catalog["sets"]]
        self.typing_options += [(item["id"], item["title"] + " · " + item["language"])
                                for item in catalog["lessons"]]
        self.typing_options += [(item["id"], f'Экзамен · {item["language"]} · {item["title"]} · {item["minimumCpm"]} зн/мин')
                                for item in self.typing_exams.values()]
        self.typing_indexes = {mode: index for index, (mode, _) in enumerate(self.typing_options)}
        self.typing_pick = bind_name(dropdown([item[1] for item in self.typing_options]), "Урок печати")
        self.typing_pick.set_selected(self.typing_indexes.get(self.typing_choice, 0))
        # GTK focuses the selected label on the drop-down's inner button.
        # Include its purpose in every choice, even when the options collapse.
        self.typing_level = dropdown([f"Сложность · {level}" for level in PYTHON_LEVELS])
        self.typing_time = dropdown([f"Таймер · {time}" for time in
                                     ("Без таймера", "1 минута", "3 минуты", "5 минут", "10 минут", "30 секунд")])
        self.typing_cycles = dropdown([f"Объём занятия · {size}" for size in
                                       ("1 цикл", "2 цикла", "3 цикла", "4 цикла", "5 циклов", "Без конца")])
        self.typing_exam_toggle = self.exam_toggle()
        self.typing_settings = Gtk.Expander(label="Параметры занятия")
        settings_row = row(12)
        for field in (self.typing_cycles, self.typing_level, self.typing_time):
            settings_row.append(expand(field))
        expander_content(self.typing_settings, add(box(Gtk.Orientation.VERTICAL, 6, "typing-options"),
                                                   self.typing_exam_toggle, settings_row))
        self.typing_summary = text("", "muted", wrap=True)
        def summarize(*_):
            index = self.typing_cycles.get_selected()
            mode, title = self.typing_options[self.typing_pick.get_selected()]
            if index == 5 and mode != "CodeAssist" and mode not in NAVIGATION_TYPING_MODES and self.typing_exam_toggle.get_active():
                index = 0
            caption = ["1 цикл", "2 цикла", "3 цикла", "4 цикла", "5 циклов", "Бесконечная печать"][index]
            timer = ["без таймера", "1 мин", "3 мин", "5 мин", "10 мин", "30 с"][self.typing_time.get_selected()]
            self.typing_exam_toggle.set_visible(mode != "CodeAssist" and mode not in self.typing_exams and mode not in NAVIGATION_TYPING_MODES)
            level = PYTHON_LEVELS[self.typing_level.get_selected()]
            self.typing_settings.set_label(f"Параметры занятия  ·  {level}  ·  {caption}")
            self.typing_settings.set_tooltip_text("Настройки упражнения «" + title + "»")
            if mode in self.typing_exams:
                exam = self.typing_exams[mode]
                self.typing_settings.set_label("Условия экзамена")
                self.typing_summary.set_label(self.typing_exam_requirements(exam))
                return
            standard = mode in self.typing_lessons or not mode.startswith("lesson:")
            size = ""
            if index < 5 and mode.startswith("lesson:reading-"):
                size = "  ·  от 600 знаков в тексте"
            elif index < 5 and (mode in ("Project", "CodeAssist", "CodeMixed") or mode.startswith("project:")):
                size = "  ·  целые фрагменты Python"
            elif index < 5 and mode in ("GitBasics", "GitAdvanced"):
                size = "  ·  команды Git целыми строками"
            elif index < 5 and standard:
                size = "  ·  350–550 знаков в цикле"
            if mode in ("Bilingual", "BilingualDigits"):
                lengths = ("короткие предложения", "предложения средней длины", "длинные предложения")
                size += "  ·  " + lengths[self.typing_level.get_selected()]
            start = "  ·  F5 — начать" if mode.startswith("set:") else ""
            self.typing_summary.set_label(f"{title}  ·  {caption}  ·  {timer}" + size + start)
        self.typing_pick.connect("notify::selected", summarize)
        self.typing_level.connect("notify::selected", summarize)
        self.typing_cycles.connect("notify::selected", summarize)
        self.typing_time.connect("notify::selected", summarize)
        self.typing_exam_toggle.connect("toggled", summarize)
        summarize()
        self.typing_prep = box(Gtk.Orientation.VERTICAL, 10, "typing-catalog")
        tabs = row(7, "typing-section-tabs")
        self.course_languages, course_choices = self.make_typing_language_switch("Раскладка курса")
        self.practice_languages, self.practice_language_buttons = self.make_typing_language_switch("Раскладка практики")
        self.practice_languages.add_css_class("practice-filter")
        self.navigation_language_buttons = {}
        self.navigation_badges = []
        heading = catalog_heading("Печать", tabs)
        self.typing_heading = heading.get_first_child()
        self.typing_prep.append(heading)
        self.typing_continue = None
        if catalog.get("savedClassic"):
            self.add_saved_classic(catalog["savedClassic"])
        self.typing_prep.append(self.course_languages)
        self.typing_prep.append(self.practice_languages)
        self.typing_prep.append(self.typing_settings)
        self.typing_summary.set_visible(False)
        self.typing_settings.connect("notify::expanded", lambda exp, _: self.typing_summary.set_visible(exp.get_expanded()))
        self.typing_prep.append(self.typing_summary)
        self.typing_rows, self.typing_record_labels, self.typing_card_stats = {}, {}, {}
        self.typing_card_grids = []
        self.true_type_buttons = {}
        self.pin_buttons = {}
        self.python_level_pickers = {}
        self.python_volume_options = {}
        self.syncing_python_level = False
        self.typing_catalog_tabs, self.typing_section_modes = dict(course_choices), {}
        self.typing_catalog_stack = Gtk.Stack(hhomogeneous=False, vhomogeneous=False)
        for section, label in (("course", "Курс"), ("free", "Практика"), ("exams", "Экзамены")):
            tab = button(label, lambda selected=section: self.show_typing_section(selected), "typing-section-tab")
            self.typing_catalog_tabs[section] = tab
            tabs.append(tab)
        self.typing_catalog_tabs["exams"].set_visible(bool(self.typing_exams))
        # Keep lookup/navigation independent from GTK. Construct only the
        # visible section and reuse it until the catalog itself is refreshed.
        self.course_groups = {}
        self.practice_readings = self.exam_levels = self.code_library_selector = None
        for lang, tab in course_choices.items():
            groups = self.course_groups[lang] = {}
            for lesson in self.typing_lessons.values():
                if lesson["language"] == lang and not lesson["id"].startswith("lesson:reading-"):
                    groups.setdefault(lesson["group"], []).append(lesson)
            self.typing_section_modes[lang] = [lesson["id"] for group in groups.values() for lesson in group]
            tab.set_visible(bool(groups))
        self.typing_section_modes["exams"] = list(self.typing_exams)
        self.typing_section_modes["free"] = [mode for mode, _ in self.typing_options
                                             if self.typing_section_for(mode) == "free"]
        initial_section = (self.typing_section_for(self.typing_choice) if self.typing_choice in self.typing_indexes
                           else self.typing_section or self.course_language)
        def selected_mode():
            index = self.typing_pick.get_selected()
            mode = self.typing_options[index][0] if index < len(self.typing_options) else None
            return None if mode in self.typing_exams else mode

        load_options = self.bind_mode_options("typing", selected_mode, {
            "level": self.typing_level, "length": self.typing_cycles, "timer": self.typing_time})
        self.typing_pick.connect("notify::selected", load_options)
        self.show_typing_section(initial_section, initializing=True)
        def show_selected_exercise(picker, _):
            mode = self.typing_options[picker.get_selected()][0]
            self.typing_choice = mode
            target_section = self.typing_section_for(mode)
            if target_section == "exams":
                self.ensure_typing_section("exams")
                self.exam_levels.set_visible_child_name(self.typing_exams[mode]["language"])
            if self.typing_section != target_section:
                self.show_typing_section(target_section)
        self.typing_pick.connect("notify::selected", show_selected_exercise)
        for selector in (self.typing_pick, self.typing_level, self.typing_cycles, self.typing_time):
            selector.connect("notify::selected", self.reflect_python_options)
        show_selected_exercise(self.typing_pick, None)
        load_options()
        self.reflect_python_options()
        for selector in (self.typing_level, self.typing_cycles, self.typing_time):
            selector.connect("notify::selected", self.refresh_typing_records)
        self.refresh_typing_records()
        self.typing_prep.append(self.typing_catalog_stack)
        self.page.append(self.typing_prep)
        self.typing_hero = box(Gtk.Orientation.VERTICAL, 3, "typing-session")
        self.typing_hero.set_vexpand(True)
        self.page.set_vexpand(True)
        self.typing_hero.set_focusable(True)
        self.code_heading = text("› Практика кода_", "terminal-heading", "code-heading")
        self.code_heading.set_halign(Gtk.Align.CENTER)
        bind_name(self.code_heading, "Практика кода")
        self.typing_tag = text("Печать", "crumb")
        self.typing_tag.set_ellipsize(Pango.EllipsizeMode.END)
        self.typing_timer = text("00:00", "lesson-timer")
        self.typing_counter = text("", "typing-counter")
        self.typing_counter.set_visible(False)
        clock_row = add(row(10, "typing-clock"), self.typing_timer, self.typing_counter)
        clock_row.set_halign(Gtk.Align.END)
        self.typing_text = PracticeLine()
        self.code_view = CodePracticeView()
        self.typing_layout_hint = text("", "typing-layout-hint")
        self.typing_layout_hint.set_xalign(0)
        self.typing_layout_hint.set_single_line_mode(True)
        self.typing_layout_hint.set_visible(False)
        self.start_on_click(self.typing_text, self.start_typing)
        self.typing_detail = text("", "muted", "typing-detail")
        self.typing_detail.set_xalign(.5)
        self.typing_detail.set_single_line_mode(True)
        self.typing_detail.set_ellipsize(Pango.EllipsizeMode.END)
        self.typing_timer.set_halign(Gtk.Align.CENTER)
        self.typing_text.placeholder = ""
        bind_name(self.typing_text, "Поле набора. Пробел или F5 — начать.")
        self.typing_controls = self.lesson_controls(self.toggle_typing_pause, self.finish_typing)
        self.typing_pause_menu = self.build_typing_pause_menu()
        self.typing_hints.append(self.typing_pause_menu)
        self.typing_paint_toggle = self.paint_control(self.typing_arcade, lambda: self.typing_hero.grab_focus(),
                                                    lambda enabled: self.guide.set_paint_outline(enabled))
        self.typing_hints.append(self.typing_paint_toggle)
        self.code_splash_toggle = Gtk.ToggleButton(label="Всплеск")
        self.code_splash_toggle.add_css_class("reference-quiet")
        self.code_splash_toggle.set_active(self.library.get("typingCodeSplash", True))
        self.code_splash_toggle.set_visible(False)
        bind_name(self.code_splash_toggle, "Всплеск краски после Enter")
        self.code_splash_toggle.set_tooltip_text("Всплеск краски после Enter · F6")
        self.code_splash_toggle.connect("toggled", self.toggle_code_splash)
        self.typing_hints.append(self.code_splash_toggle)
        self.typing_progress = self.lesson_progress()
        self.typing_progress.add_css_class("typing-meter")
        self.off_board_miss = text("", "off-board-miss")
        self.off_board_miss.set_halign(Gtk.Align.CENTER)
        self.off_board_miss.set_valign(Gtk.Align.START)
        self.off_board_miss.set_margin_top(27)
        self.off_board_miss.set_can_target(False)
        self.off_board_miss.set_visible(False)
        status_row = add(row(10, "typing-status"), expand(self.typing_detail))
        status_row.set_valign(Gtk.Align.START)
        self.typing_status_area = Gtk.Overlay(child=status_row)
        self.typing_status_area.set_size_request(-1, 76)
        self.typing_status_area.add_overlay(self.off_board_miss)
        self.typing_recovery_prompt = text("Введите выделенный символ", "typing-recovery-prompt")
        self.typing_recovery_prompt.set_halign(Gtk.Align.CENTER)
        self.typing_recovery_prompt.set_valign(Gtk.Align.START)
        self.typing_recovery_prompt.set_margin_top(27)
        self.typing_recovery_prompt.set_can_target(False)
        self.typing_recovery_prompt.set_visible(False)
        self.typing_status_area.add_overlay(self.typing_recovery_prompt)
        self.typing_tape_frame = add(box(Gtk.Orientation.VERTICAL, 0, "tape-frame"), self.typing_text)
        self.typing_tape_frame.set_overflow(Gtk.Overflow.HIDDEN)
        self.navigation_editor = NavigationFlowView()
        self.navigation_editor.set_visible(False)
        self.typing_progress.set_visible(False)
        self.guide = LessonGuide(self.library["keyboard"], function_row=False, fit_viewport=True)
        self.guide.reflow(self.window.get_width() or self.window_size[0])
        self.pause_button.set_visible(False)
        self.finish_button.set_visible(False)
        heading = add(row(10), expand(self.typing_tag), clock_row, self.typing_actions)
        self.typing_tag.set_xalign(0)
        add(self.typing_hero, self.code_heading, heading, self.typing_tape_frame, self.code_view, self.navigation_editor,
            self.typing_progress, self.typing_layout_hint, self.typing_status_area, self.guide, self.typing_controls)
        self.code_heading.set_visible(False)
        self.code_view.set_visible(False)
        self.page.append(self.typing_hero)
        # The first practice frame paints the guide with the actual exercise layout.
        self.typing_hero.set_visible(False)
        self.guide.set_visible(False)

    def typing_section_for(self, mode):
        if mode in self.typing_exams:
            return "exams"
        if mode in self.typing_lessons and not mode.startswith("lesson:reading-"):
            return self.typing_lessons[mode]["language"]
        return "free"

    def build_progress(self):
        self.page.add_css_class("progress-page")
        switch, self.progress_language_buttons = self.make_typing_language_switch(
            "Раскладка статистики", self.select_progress_language)
        layers = row(0, "typing-languages", "progress-layers")
        layers.set_halign(Gtk.Align.CENTER)
        bind_name(layers, "Карта статистики")
        self.progress_layer_buttons = {}
        for layer, label in (("base", "Основная"), ("symbols", "Символы и заглавные")):
            choice = Gtk.ToggleButton(label=label)
            choice.add_css_class("typing-language-choice")
            choice.connect("clicked", lambda _, current=layer: self.select_progress_layer(current))
            if self.progress_layer_buttons:
                choice.set_group(self.progress_layer_buttons["base"])
            self.progress_layer_buttons[layer] = choice
            layers.append(choice)
        self.typing_progress_view = TypingProgressView(self.library, self.window.get_width() or self.window_size[0],
                                                       self.start_key_review, self.progress_choices,
                                                       self.progress_words_only)
        progress = self.typing_progress_view
        progress.view_signals.connect(progress.threshold, "notify::selected", self.change_green_threshold)
        progress.view_signals.connect(progress.words_only, "toggled", self.remember_word_filter)
        controls = add(row(10), switch, layers)
        controls.set_halign(Gtk.Align.CENTER)
        add(self.page, catalog_heading("Прогресс", controls), self.typing_progress_view)
        self.select_progress_language(self.progress_language or self.course_language or self.layout)
        # Use the already allocated body for the first frame, as on resize.
        # Waiting for the 200 ms clock tick visibly shifted every key.
        self.reflow_page(self.body.get_width() or self.window.get_width(),
                         self.body.get_height() or self.window.get_height())

    def change_green_threshold(self, control, _):
        progress = self.typing_progress_view
        value = progress.green_min + control.get_selected()
        if value == progress.bands[-1]["minimum"]:
            return
        updated = self.call("settings", typingGreenThreshold=value)
        if updated:
            self.library = updated  # settings returns the last committed profile on a write failure
        progress.apply_bands(self.library["typing"]["accuracyBands"])

    def remember_word_filter(self, control):
        if self.progress_layer == "base":
            self.progress_words_only = control.get_active()

    def select_progress_layer(self, layer):
        self.progress_layer = layer
        self.select_progress_language(self.progress_language or "EN")

    def select_progress_language(self, language):
        self.progress_language = "RU" if language == "RU" else "EN"
        for key, choice in self.progress_language_buttons.items():
            selected = key == self.progress_language
            choice.set_active(selected)
            if selected:
                choice.add_css_class("selected")
            else:
                choice.remove_css_class("selected")
            set_pressed(choice, selected)
        for key, choice in self.progress_layer_buttons.items():
            selected = key == self.progress_layer
            choice.set_active(selected)
            if selected:
                choice.add_css_class("selected")
            else:
                choice.remove_css_class("selected")
            set_pressed(choice, selected)
        stats = self.call("typing-key-accuracy", layout=self.progress_language, layer=self.progress_layer,
                          includeHistory=True, byTarget=True, focus=True) if self.ensure_menu_engine() else None
        if stats is not None and not self.engine.storage_error:
            self.message()
        check = self.typing_progress_view.words_only
        check.set_sensitive(self.progress_layer == "base")
        check.set_active(self.progress_layer == "base" and self.progress_words_only)
        self.typing_progress_view.paint(self.progress_language, stats, self.progress_layer)

    def start_key_review(self, language, layer, keys, words_only):
        if self.workout or self.typing_session.phase or not keys or not self.ensure_menu_engine():
            return
        self.release_system_typing_capture()
        def started(state):
            self.typing_review_source = state.get("attemptId", "")
            self.key_review_options = dict(language=language, layer=layer, keys=keys, words_only=words_only)
            self.typing_origin = ("progress", "", 0)
            self.navigate("typing")
            self.accept_typing_run(state)
        self.open_typing_session("typing-key-review-start", started, layout=language, layer=layer,
                                 keys=keys, wordsOnly=words_only, systemCapture=False)

    def make_typing_language_switch(self, name, select=None):
        select = select or self.select_typing_language
        switch = row(0, "typing-languages")
        switch.set_accessible_role(Gtk.AccessibleRole.GROUP)
        bind_name(switch, name)
        switch.set_valign(Gtk.Align.CENTER)
        switch.set_halign(Gtk.Align.CENTER)
        buttons = {}
        for language, caption in (("RU", "Русская раскладка"), ("EN", "Английская раскладка")):
            choice = Gtk.ToggleButton(label=language)
            choice.add_css_class("typing-language-choice")
            choice.connect("clicked", lambda _, chosen=language: select(chosen))
            if buttons:
                choice.set_group(buttons["RU"])
            bind_name(choice, caption)
            choice.set_tooltip_text(caption)
            buttons[language] = choice
            switch.append(choice)
        keys = Gtk.EventControllerKey(propagation_phase=Gtk.PropagationPhase.CAPTURE)
        keys.connect("key-pressed", self.typing_language_key, buttons, select)
        switch.add_controller(keys)
        return switch, buttons

    def practice_layout(self):
        language = self.library.get("typingPracticeLayout")
        return language if language in ("RU", "EN") else "EN" if self.layout == "EN" else "RU"

    def build_typing_practice(self, content):
        options = dict(self.typing_options)
        options["Bilingual"] = "RU / EN"
        readings = Gtk.Stack(hhomogeneous=False, vhomogeneous=False)
        self.practice_readings = readings
        self.practice_reading_modes = {}
        for language in ("RU", "EN"):
            items = [(mode, lesson["title"]) for mode, lesson in self.typing_lessons.items()
                     if mode.startswith("lesson:reading-") and lesson["language"] == language]
            self.practice_reading_modes[language] = [mode for mode, _ in items]
            readings.add_named(self.typing_card_grid(items, 4, "reading"), language)
        content.append(add(box(Gtk.Orientation.VERTICAL, 7, "reading-course-section"),
                           text("Связный текст", "typing-section-title"), readings))
        for group in self.library["typing"]["practiceGroups"]:
            items = [(mode, options[mode]) for mode in group["modes"] if mode in options]
            if items:
                section = add(box(gap=7), text(group["title"], "typing-section-title"))
                if group["id"] == "code":
                    items.insert(2, ("CodeCustom", "Свой код"))
                    section.append(text(PYTHON_LEVEL_GUIDE, "python-level-guide", wrap=True))
                columns = len(items)
                if group["id"] == "navigation":
                    section.remove(section.get_first_child())
                    settings = self.navigation_settings_button = button("Настроить сочетания", self.navigation_settings_dialog, "reference-quiet")
                    section.append(add(row(8), expand(text(group["title"], "typing-section-title")), settings))
                    # Navigation follows the chosen document language, not the current OS input source.
                    # Mirror the practice selector beside the cards so choosing EN never requires scrolling back.
                    nav_languages, self.navigation_language_buttons = self.make_typing_language_switch("Язык текста навигации")
                    nav_languages.set_halign(Gtk.Align.START)
                    section.append(add(row(8), text("Язык текста", "muted"), nav_languages))
                    items += [(mode, data[0]) for mode, data in NAVIGATION_COURSES.items()]
                content.append(add(section, self.typing_card_grid(items, columns)))

    def open_python_editor(self):
        if self.workout or self.typing_session.phase or not self.ensure_menu_engine():
            return
        if not getattr(self, "python_editor", None):
            self.python_editor = PythonEditor(self)
        else:
            if self.window.has_css_class("reference-light"):
                self.python_editor.add_css_class("reference-light")
            else:
                self.python_editor.remove_css_class("reference-light")
            self.python_editor.check()
        self.python_editor.present()
        self.python_editor.editor.grab_focus()

    def start_python_snippet(self, code):
        if self.workout or self.typing_session.phase:
            return
        options = dict(mode="CodeCustom", level=0, layout=self.layout, cycles=1, codeText=code)
        self.release_system_typing_capture()

        def started(state):
            self.typing_choice = "CodeAssist"
            self.typing_origin = ("python-editor", "CodeCustom", 0)
            self.typing_start_options = options
            if getattr(self, "python_editor", None):
                self.python_editor.set_visible(False)
            self.accept_typing_run(state)
        self.open_typing_session("typing-start", started, **options)

    def open_navigation_text(self, lesson_id="navigation-text", *, layout=None):
        self.selection_module = "code"
        self.live_practice_seconds = 0
        self.navigation_practice_layout = layout if layout in ("EN", "RU") else self.practice_layout()
        self.typing_choice = "NavigationFlow"
        self.typing_section = "free"
        self.navigate("selection-live", selection_id=lesson_id)

    def navigation_settings_dialog(self):
        result = self.call("navigation-settings")
        if not result:
            return
        dialog = Gtk.Window(title="Навигационный слой", transient_for=self.window, modal=True)
        dialog.set_default_size(760, 550)
        body = box(gap=10)
        body.set_margin_top(16); body.set_margin_bottom(16)
        body.set_margin_start(16); body.set_margin_end(16)
        body.append(text("Названия и сочетания навигации", "journey-section-title"))
        body.append(text("Caps Lock обычно преобразуется ремаппером в логическое событие. Обозначение подсказки и фактическое событие задаются отдельно. Системные параметры не меняются.", "muted", wrap=True))
        grid = Gtk.Grid(column_spacing=8, row_spacing=6)
        caption_names = ("Название", "Подсказка", "Событие", "")
        for i, caption in enumerate(caption_names):
            grid.attach(text(caption, "muted"), i, 0, 1, 1)
        status = text("", "muted", wrap=True)
        for i, item in enumerate(result["bindings"], 1):
            fields = []
            for j, key in enumerate(("name", "label", "event")):
                entry = Gtk.Entry(text=item[key])
                entry.set_max_length(80 if j == 0 else 40)
                entry.set_hexpand(j == 0)
                entry.set_width_chars(12 if j else 24)
                bind_name(entry, caption_names[j] + " · " + item["name"])
                grid.attach(entry, j, i, 1, 1)
                fields.append(entry)
            def save(binding=item["id"], entries=fields):
                name, label, event = [field.get_text() for field in entries]
                updated = self.call("navigation-settings", action="save", id=binding, name=name, label=label, event=event)
                status.set_label("Сохранено" if updated else "Проверьте сочетание: " + self.banner.get_label())
            control = button("Сохранить", save, "reference-quiet")
            bind_name(control, "Сохранить · " + item["name"])
            grid.attach(control, 3, i, 1, 1)
        scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.AUTOMATIC)
        scroll.set_child(grid); scroll.set_vexpand(True)
        body.append(scroll); body.append(status)
        def reset():
            if self.call("navigation-settings", action="reset"):
                dialog.close()
                self.navigation_settings_dialog()
        body.append(add(row(8), button("Сбросить все сочетания", reset, "reference-quiet"), button("Закрыть", dialog.close, "reference-primary")))
        dialog.set_child(body)
        dialog.present()

    @staticmethod
    def typing_exam_requirements(exam, separator="  ·  "):
        if not exam.get("minimumCpm"):
            return f'Точность от {exam["requiredAccuracy"]}%'
        if exam.get("progressTotal"):
            length = f'{exam["progressDone"]} из {exam["progressTotal"]}'
        else:
            length = ("" if exam.get("exactLength") else "От ") + str(exam["minimumLength"])
        return separator.join((f'От {exam["minimumCpm"]} зн/мин', f'{length} знаков',
                               f'До {exam["errorLimit"]} ошибок'))

    @staticmethod
    def typing_exam_history(item):
        best = item.get("bestCpm")
        record = f"Рекорд · {best} зн/мин" if best is not None else ""
        if item.get("lastPassed") is None:
            return record, ""
        reason = item.get("lastReason")
        if not item.get("lastPassed") and reason == "time":
            last = "Не хватило времени"
        elif not item.get("lastPassed") and reason == "errors":
            last = f'Ошибки · {item.get("lastErrors", 0)} при лимите {item["errorLimit"]}'
        else:
            last = "Сдан" if item.get("lastPassed") else "Не сдан"
            if item.get("lastCpm") is not None:
                last += f' · {item["lastCpm"]} зн/мин'
        if item.get("lastDone") is not None and item.get("lastTotal"):
            last += f' · {item["lastDone"]}/{item["lastTotal"]}'
        return record, "Последняя · " + last

    def typing_exam_card(self, item, total):
        status = "Сдан" if item["passed"] else ("Повторить" if item["attempts"] else "Впереди")
        conditions = self.typing_exam_requirements(item)
        record, last = self.typing_exam_history(item)
        control = button("", lambda: self.start_typing_card(None, item["id"]), "exam-tile", "training-card")
        # GTK can queue the focus scroll before the grid has moved the card
        # into its new row. Recheck the allocated bounds on the next frames.
        control.connect("notify::has-focus", lambda card, _: reveal_setting(card) if card.has_focus() else None)
        number = text(f'{item["stage"]:02d} / {total:02d}', "exam-step")
        status_label = text(status, "exam-status")
        status_label.add_css_class("passed" if item["passed"] else "retry" if item["attempts"] else "upcoming")
        top = add(row(6), expand(number), status_label)
        title = text(item["title"], "exam-event-title", wrap=True)
        rule = text(self.typing_exam_requirements(item, "\n"), "exam-rule")
        content = add(row(8), expand(rule), ExamArt(item["artStage"]))
        control.set_child(add(box(gap=4), top, title, content))
        control.add_css_class("exam-passed" if item["passed"] else "exam-retry" if item["attempts"] else "exam-new")
        details = ". ".join(part for part in (item["title"] + ", " + item["language"], conditions,
                                             item["description"].rstrip("."), status, record, last) if part)
        control.set_tooltip_text(details)
        bind_name(control, details)
        self.typing_rows[item["id"]] = control
        return control

    def build_typing_exams(self):
        preferred = self.typing_exams.get(self.typing_choice, {}).get("language") or self.course_language
        stack = Gtk.Stack(hhomogeneous=False, vhomogeneous=False)
        stack.add_css_class("exam-catalog")
        width = self.body.get_width() or self.window.get_width() or self.window_size[0]
        columns = self.catalog_columns(width - 2 * self.catalog_inset(width) - 40)
        for language in ("RU", "EN"):
            entries = sorted((item for item in self.typing_exams.values() if item["language"] == language and not item.get("practical")),
                             key=lambda item: item["stage"])
            total = len(entries)
            if not total:
                continue
            passed = sum(bool(item.get("passed")) for item in entries)
            heading = ("РАССВЕТ  ·  Все экзамены сданы" if passed == total else
                       f"ЭКЗАМЕНЫ  ·  Сдано {passed} из {total}")
            cards = [self.typing_exam_card(item, total) for item in entries]
            grid = catalog_grid(row_gap=7)
            for i, card in enumerate(cards):
                grid.attach(card, i % columns, i // columns, 1, 1)
            self.typing_card_grids.append([grid, cards, 4, columns, Gtk.Box()])
            page = add(box(gap=7), text(heading, "exam-group-heading"), grid)
            extra = [item for item in self.typing_exams.values() if item["language"] == language and item.get("practical")]
            if extra:
                passed = sum(item["passed"] for item in extra)
                page.append(text(f"ПРАКТИЧЕСКИЕ ЭКЗАМЕНЫ  ·  Сдано {passed} из {len(extra)}", "exam-group-heading"))
                grid = catalog_grid(row_gap=7)
                cards = [self.typing_exam_card(item, len(extra)) for item in extra]
                for i, card in enumerate(cards):
                    grid.attach(card, i % columns, i // columns, 1, 1)
                self.typing_card_grids.append([grid, cards, 4, columns, Gtk.Box()])
                page.append(grid)
            stack.add_named(page, language)
        if stack.get_child_by_name(preferred):
            stack.set_visible_child_name(preferred)
        self.exam_levels = stack
        footer = Gtk.Box(height_request=65, can_target=False)
        return add(box(gap=0), stack, footer)

    def update_exam_progress(self, language, *, started=False):
        entries = [item for item in self.typing_exams.values() if item["language"] == language and not item.get("practical")]
        passed = sum(bool(item.get("passed")) for item in entries)
        self.typing_arcade.set_exam_progress(passed, len(entries), started=started)

    def update_typing_catalog_scene(self):
        if self.typing_section == "exams":
            self.page.add_css_class("exam-scene")
            self.update_exam_progress(self.exam_levels.get_visible_child_name())
            self.typing_arcade.set_scene("typing-exams", preview=self.side_animation_enabled())
        else:
            self.page.remove_css_class("exam-scene")
            self.typing_arcade.set_scene(None)

    def select_typing_language(self, language):
        if self.typing_section == "free":
            updated = self.call("settings", typingPracticeLayout=language)
            if updated and not self.engine.storage_error:
                self.library = updated
            self.show_typing_section("free")
            self.refresh_typing_records()
        elif self.typing_section == "exams" and self.exam_levels.get_child_by_name(language):
            self.exam_levels.set_visible_child_name(language)
            self.show_typing_section("exams")
        elif self.typing_section != "exams":
            self.show_typing_section(language)

    def typing_language_key(self, _controller, keyval, _keycode, modifiers, choices, select):
        if modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK):
            return False
        target = {Gdk.KEY_Left: "RU", Gdk.KEY_Home: "RU", Gdk.KEY_Right: "EN", Gdk.KEY_End: "EN"}.get(keyval)
        if target and choices[target].get_visible():
            select(target)
            choices[target].grab_focus()
            return True
        return False

    def ensure_typing_section(self, section):
        if self.typing_catalog_stack.get_child_by_name(section) is not None:
            return False
        if section == "exams":
            content = self.build_typing_exams()
        else:
            content = box(gap=18)
            if section == "free":
                self.build_typing_practice(content)
            else:
                for key, lessons in self.course_groups[section].items():
                    group = box(Gtk.Orientation.VERTICAL, 7, "typing-course-section")
                    group.append(text(lessons[0]["groupTitle"], "typing-section-title"))
                    items = [(lesson["id"], lesson["title"]) for lesson in lessons]
                    group.append(self.typing_card_grid(items, 4, key))
                    content.append(group)
        self.typing_catalog_stack.add_named(content, section)
        self._layout_signature = None
        return True

    def show_typing_section(self, section, *, initializing=False):
        if section == "course":
            section = self.course_language or self.layout
        if not self.typing_section_modes.get(section):
            section = "free"
        created = self.ensure_typing_section(section)
        selected = self.typing_options[self.typing_pick.get_selected()][0]
        focus = self.window.get_focus()
        if (section != self.typing_catalog_stack.get_visible_child_name()
                and focus is not None and focus.is_ancestor(self.typing_catalog_stack)):
            # Gtk.Stack would focus the first card on the new page. That card's
            # focus handler would overwrite a lesson just chosen in the picker.
            self.typing_catalog_tabs[section].grab_focus()
        self.typing_section = section
        if not self.workout:
            self.update_typing_catalog_scene()
        for style, applicable in (("practice-theme", section == "free"), ("exam-theme", section == "exams")):
            if applicable:
                self.typing_prep.add_css_class(style)
            else:
                self.typing_prep.remove_css_class(style)
        title = "Экзамены" if section == "exams" else "Печать"
        self.typing_heading.set_label("› ЭКЗАМЕНЫ_" if section == "exams" else "> Печать_")
        bind_name(self.typing_heading, title)
        course = section in ("RU", "EN")
        if course:
            self.course_language = section
        exam_catalog = section == "exams"
        practice = section == "free"
        practice_language = self.practice_layout()
        self.course_languages.set_visible(course or exam_catalog)
        self.practice_languages.set_visible(practice)
        if practice:
            self.practice_readings.set_visible_child_name(practice_language)
            for badge in self.navigation_badges:
                badge.set_label("20 задач · " + practice_language)
        language = self.exam_levels.get_visible_child_name() if exam_catalog else section if course else None
        bind_name(self.course_languages, "Раскладка экзамена" if exam_catalog else "Раскладка курса")
        self.typing_settings.set_visible(section != "exams")
        self.typing_summary.set_visible(section != "exams" and self.typing_settings.get_expanded())
        self.typing_catalog_stack.set_visible_child_name(section)
        for name, tab in self.typing_catalog_tabs.items():
            active_tab = name == section or name == language or name == "course" and course
            if name in ("RU", "EN"):
                tab.set_visible(bool(self.exam_levels.get_child_by_name(name)) if exam_catalog
                                else bool(self.typing_section_modes[name]))
            if active_tab:
                tab.add_css_class("selected")
            else:
                tab.remove_css_class("selected")
            if isinstance(tab, Gtk.ToggleButton):
                tab.set_active(active_tab)
            else:
                set_pressed(tab, active_tab)
        for name, tab in (*self.practice_language_buttons.items(), *self.navigation_language_buttons.items()):
            active = name == practice_language
            if active:
                tab.add_css_class("selected")
            else:
                tab.remove_css_class("selected")
            tab.set_active(active)
        visible = self.typing_section_modes[section]
        if exam_catalog:
            visible = [mode for mode in visible if self.typing_exams[mode]["language"] == language]
        practice_reading = self.practice_reading_modes[practice_language] if practice else ()
        if selected not in visible or practice and selected.startswith("lesson:reading-") and selected not in practice_reading:
            selected = (practice_reading or visible)[0] if practice else visible[0]
        self.typing_pick.set_selected(self.typing_indexes[selected])
        self.typing_choice = selected
        self.typing_exam_toggle.set_visible(section != "exams" and selected != "CodeAssist" and selected not in NAVIGATION_TYPING_MODES)
        if created and not initializing and not exam_catalog:
            self.refresh_typing_records()
        self.apply_reference_theme()

    def typing_card_grid(self, items, columns, group=None):
        # Lay out a newly opened tab at its final width immediately. Otherwise
        # the first frame flashes four columns until the next resize poll.
        maximum = columns
        width = self.body.get_width() or self.window.get_width() or self.window_size[0]
        columns = min(maximum, self.catalog_columns(width - 2 * self.catalog_inset(width) - 40))
        grid = catalog_grid()
        cards = []
        reading = group == "reading"
        specimens = {"Project": ".py", "CodeAssist": "( )", "CodeCustom": ">_", "CodeMixed": "AЯ",
                     "BilingualDigits": "123", "BilingualSymbols": "{ }", "ShortsArrows": "abc ↑",
                     "NavigationFlow": "a│→", "NavigationSelection": "⇧ →"}
        if group and items:
            language = self.typing_lessons[items[0][0]]["language"].lower()
            fingers = {cap[field]: cap["finger"] for keys in self.library["keyboard"] for cap in keys
                       for field in (language, language + "Shift") if len(cap.get(field, "")) == 1}
        for i, (mode, name) in enumerate(items):
            navigation_course = NAVIGATION_COURSES.get(mode)
            control = Gtk.Button()
            control.add_css_class("training-card")
            control.add_css_class("typing-course-card")
            if not group:
                control.add_css_class("typing-mode-row")
            if reading:
                control.add_css_class("reading-course-card")
            accuracy, seconds = text("—", "typing-record-value"), text("—", "typing-record-time")
            for label in (accuracy, seconds):
                label.set_ellipsize(Pango.EllipsizeMode.END)
            tile = Gtk.Overlay(child=control)
            tile.add_css_class("typing-action-card")
            if group:
                lesson = self.typing_lessons[mode]
                if lesson.get("keyGroups"):
                    python_symbols = mode.startswith("lesson:python-symbols-")
                    title = box(gap=8) if python_symbols else row(6, "course-keys")
                    title.set_valign(Gtk.Align.CENTER)
                    key_row = row(4, "course-keys") if python_symbols else title
                    if python_symbols:
                        title.append(text(name, "typing-practice-title"))
                        title.append(key_row)
                        control.set_tooltip_text("Клавиши: " + lesson["specimen"])
                    keys_shown = lesson["keyGroups"][-3:] if mode.endswith("python-symbols-3") else lesson["keyGroups"]
                    for keys in keys_shown:
                        group_row = row(2)
                        for symbol in keys:
                            cap = shortcut_cap(symbol)
                            if symbol in fingers:
                                cap.add_css_class("finger-" + str(fingers[symbol]))
                            group_row.append(cap)
                        key_row.append(group_row)
                else:
                    title = CatalogKeyTitle(name, (5, 4, 4) if reading else (i % 4, 4 if i < 3 else 1))
                if lesson.get("sourceLessonId"):
                    uri = f'https://stamina-online.com/ru/workout/lesson/{lesson["sourceLessonId"]}'
                    link = Gtk.LinkButton.new_with_label(uri, "↗")
                    link.add_css_class("typing-source-link")
                    link.set_halign(Gtk.Align.END)
                    link.set_valign(Gtk.Align.START)
                    link.set_tooltip_text("Открыть оригинал на Stamina в браузере")
                    bind_name(link, f'Оригинал на Stamina: {name} ({lesson["language"]})')
                    link.connect("activate-link", self.open_stamina_lesson)
                    tile.add_overlay(link)
            else:
                icon = "layout" if mode == "Bilingual" else None
                glyph = "terminal" if mode in ("GitBasics", "GitAdvanced") else "book"
                mark = navigation_course[1] if navigation_course else "Git+" if mode == "GitAdvanced" else specimens.get(mode, "")
                badge = self.card_glyph(glyph, mark, icon)
                name_label = text(name, "typing-practice-title", wrap=True)
                name_label.set_lines(3 if navigation_course or mode in NAVIGATION_TYPING_MODES else 2)
                name_label.set_ellipsize(Pango.EllipsizeMode.END)
                title = add(row(10, "typing-practice-heading"), badge, expand(name_label))
                title.set_valign(Gtk.Align.CENTER)
            title.set_vexpand(not reading)
            separator = Gtk.Separator(orientation=Gtk.Orientation.VERTICAL)
            seconds.connect("notify::visible", lambda label, _, line=separator: line.set_visible(label.get_visible()))
            stats = add(row(6, "course-best"), seconds, separator, accuracy)
            stats.set_visible(False)
            face = add(box(gap=6), title)
            if reading:
                lang, tier = mode.removeprefix("lesson:reading-").split("-", 1)
                snippet = READING_PREVIEWS.get((lang, tier), lesson["specimen"])
                preview = text(snippet, "reading-preview", "catalog-inset")
                preview.set_ellipsize(Pango.EllipsizeMode.END)
                preview.set_tooltip_text(snippet)
                face.append(preview)
            else:
                title.set_margin_top(6)
                title.set_margin_bottom(4)
            footer = add(row(0, "typing-card-footer"), stats)
            footer.set_valign(Gtk.Align.END)
            face.append(footer)
            control.set_child(face)
            if navigation_course:
                record = self.library.get(navigation_course[2]) or {}
                if record:
                    accuracy.set_label(f'{record["accuracy"]:.1f}%')
                    seconds.set_label(self.clock_text(record["seconds"]))
                    stats.set_visible(True)
                control.set_tooltip_text(navigation_course[3])
                if mode == "navigation-text":
                    self.navigation_text_card = control
                else:
                    self.navigation_switch_card = control
                bind_name(control, f"Начать «{name}»")
                control.connect("clicked", lambda _control, m=mode: self.open_navigation_text(m))
            elif mode == "CodeCustom":
                self.custom_python_card = control
                bind_name(control, "Свой код · вставить Python")
                footer.append(text("Вставить Python", "muted"))
                control.set_size_request(-1, 198)
                control.connect("clicked", lambda *_: self.open_python_editor())
                grid.attach(tile, i % columns, i // columns, 1, 1)
                cards.append(tile)
                continue
            elif mode == "CodeAssist":
                self.code_library_selector = self.make_code_library_selector()
                tile.add_overlay(self.code_library_selector)
                footer.set_margin_end(148)
            elif mode not in NAVIGATION_TYPING_MODES:
                chip = button("True Type", lambda m=mode: self.start_typing_card(None, m, true_type=True),
                              "true-type-choice")
                chip.set_halign(Gtk.Align.END)
                chip.set_valign(Gtk.Align.END)
                chip.set_tooltip_text("Свободный ввод. Ошибки отмечаются красным, Backspace исправляет их.")
                bind_name(chip, f"True Type · {name}")
                if reading:
                    chip.add_css_class("reading-true-type")
                    chip.set_halign(Gtk.Align.CENTER)
                    controls = row(10, "reading-card-controls")
                    controls.set_can_target(False)
                    controls.set_valign(Gtk.Align.END)
                    for index in range(2):
                        if index:
                            controls.append(box(Gtk.Orientation.VERTICAL, 0, "reading-card-control-gap"))
                        vent = box(Gtk.Orientation.VERTICAL, 3, "reading-card-vent")
                        vent.set_valign(Gtk.Align.CENTER)
                        for _ in range(3):
                            vent.append(box(Gtk.Orientation.VERTICAL, 0, "reading-card-slot"))
                        controls.append(expand(vent))
                    footer.add_css_class("reading-card-footer")
                    tile.add_overlay(controls)
                else:
                    # The chip is an independent overlay and does not contribute
                    # to the content's minimum width. The stats must stop before it.
                    footer.set_margin_end(78)
                tile.add_overlay(chip)
                self.true_type_buttons[mode] = chip
            if not navigation_course:
                self.typing_card_stats[mode] = stats
                self.typing_rows[mode], self.typing_record_labels[mode] = control, (accuracy, seconds)
                bind_name(control, f"Начать «{name}»")
                focus = Gtk.EventControllerFocus()
                focus.connect("enter", lambda _focus, key=mode: self.typing_pick.set_selected(self.typing_indexes[key]))
                control.add_controller(focus)
                control.connect("clicked", self.start_typing_card, mode)
            card = tile
            if not group or reading:
                control.set_size_request(-1, 198)
                face.set_margin_top(33)
                kind = "navigation" if navigation_course else "typing"
                pin = button("+", lambda m=mode, n=name, k=kind: self.pin_exercise(k, m, n), "card-pin")
                pin.set_tooltip_text("Добавить в «Мой план»")
                bind_name(pin, "В план · " + name)
                if navigation_course:
                    if mode == "navigation-text":
                        self.navigation_pin_button = pin
                    else:
                        self.navigation_switch_pin = pin
                    picker = text("20 задач · " + self.practice_layout(), "navigation-card-badge")
                    self.navigation_badges.append(picker)
                    picker.set_can_target(False)
                    picker.set_tooltip_text("Сложность постепенно повышается в ходе курса")
                else:
                    self.pin_buttons[mode] = pin
                    picker = self.make_python_level_picker(mode, name)
                    picker.set_tooltip_text(PYTHON_LEVEL_GUIDE if mode in PYTHON_PRACTICE_MODES else "Сложность · " + name)
                for item, align in ((pin, Gtk.Align.START), (picker, Gtk.Align.END)):
                    item.set_valign(Gtk.Align.START)
                    item.set_halign(align)
                    item.set_margin_top(7)
                    item.set_margin_start(9)
                    item.set_margin_end(9)
                    tile.add_overlay(item)
            grid.attach(card, i % columns, i // columns, 1, 1)
            cards.append(card)
        placeholder = Gtk.Box()
        if len(cards) < columns:
            grid.attach(placeholder, columns - 1, 0, 1, 1)
        self.typing_card_grids.append([grid, cards, maximum, columns, placeholder])
        return grid

    def reflow_typing_cards(self, width):
        available_columns = self.catalog_columns(width)
        for entry in self.typing_card_grids:
            grid, cards, maximum, previous, placeholder = entry
            columns = min(maximum, available_columns)
            if self.typing_section == "free" and self.page.has_css_class("narrow-cards"):
                columns = min(2, columns)
            if columns == previous:
                continue
            focus = self.window.get_focus()
            restore_focus = focus is not None and (focus is grid or focus.is_ancestor(grid))
            if placeholder.get_parent() is grid:
                grid.remove(placeholder)
            for card in cards:
                grid.remove(card)
            for index, card in enumerate(cards):
                grid.attach(card, index % columns, index // columns, 1, 1)
            if len(cards) < columns:
                grid.attach(placeholder, columns - 1, 0, 1, 1)
            entry[3] = columns
            if restore_focus:
                focus.grab_focus()
                if focus.has_css_class("exam-tile"):
                    reveal_setting(focus)

    def make_python_level_picker(self, mode, name):
        picker = bind_name(dropdown(PYTHON_LEVELS), "Сложность · " + name)
        picker.add_css_class("code-level-choice")
        picker.set_halign(Gtk.Align.END)
        picker.set_tooltip_text(PYTHON_LEVEL_GUIDE)
        saved = self.call("mode-options", scope="typing", mode=mode) or {}
        picker.set_selected(saved.get("level", 0))
        self.python_level_pickers[mode] = picker
        self.python_volume_options[mode] = (saved.get("length", 0), saved.get("timer", 0))

        def change(control, _param):
            selected = control.get_selected()
            if self.syncing_python_level or self.workout or selected == Gtk.INVALID_LIST_POSITION:
                return
            self.syncing_python_level = True
            try:
                self.typing_pick.set_selected(self.typing_indexes[mode])
                self.typing_level.set_selected(selected)
            finally:
                self.syncing_python_level = False

        picker.connect("notify::selected", change)
        return picker

    def reflect_python_options(self, *_):
        mode = self.typing_options[self.typing_pick.get_selected()][0]
        picker = self.python_level_pickers.get(mode)
        if picker is None:
            return
        self.python_volume_options[mode] = (self.typing_cycles.get_selected(), self.typing_time.get_selected())
        if self.syncing_python_level:
            return
        self.syncing_python_level = True
        try:
            picker.set_selected(self.typing_level.get_selected())
        finally:
            self.syncing_python_level = False

    def make_code_library_selector(self):
        banks = ("python", "numpy", "matplotlib")
        picker = bind_name(dropdown(["Python", "NumPy", "Matplotlib"]), "Библиотеки для подсказок кода")
        picker.add_css_class("code-library-choice")
        picker.set_halign(Gtk.Align.END)
        picker.set_valign(Gtk.Align.END)
        picker.set_tooltip_text("Выбрать библиотеку для следующего упражнения с автодополнением")

        def saved_index():
            saved = self.library.get("typingCodeLibrary", "python")
            return banks.index(saved) if saved in banks else 0

        def save(control, _param):
            selection = control.get_selected()
            if selection >= len(banks) or selection == saved_index():
                return
            updated = self.call("settings", typingCodeLibrary=banks[selection])
            if updated and not self.engine.storage_error:
                self.library = updated
            else:
                control.set_selected(saved_index())

        picker.set_selected(saved_index())
        picker.connect("notify::selected", save)
        return picker

    def open_stamina_lesson(self, link):
        def launched(_, result):
            try:
                Gio.AppInfo.launch_default_for_uri_finish(result)
                link.set_visited(True)
            except GLib.Error:
                self.message("Не удалось открыть браузер. Ссылка на урок: " + link.get_uri())

        context = self.window.get_display().get_app_launch_context()
        Gio.AppInfo.launch_default_for_uri_async(link.get_uri(), context, None, launched)
        return True

    def start_typing_card(self, _control, mode, *, true_type=False):
        self.typing_pick.set_selected(self.typing_indexes[mode])
        self.start_typing(true_type=true_type, exam_mode=False if true_type else None)

    def remember_typing_origin(self, kind, key):
        offset = self.typing_origin_scroller.get_vadjustment().get_value()
        self.typing_origin = (kind, key, offset)

    def return_from_typing(self):
        if self.workout == "typing":
            self.stop(show_result=False, after=self.return_from_typing)
            return
        origin = self.typing_origin
        self.typing_origin = None
        if origin and origin[0] in ("plan", "shortcut-presets", "shortcuts"):
            self.navigate(origin[0])
            return
        if origin and origin[0] == "python-editor":
            self.navigate("typing")
            self.open_python_editor()
            return
        if origin and origin[0] == "progress":
            self.navigate("progress")
            result = self.typing_progress_view
            (result.start_button if result.start_button.get_sensitive() else result.guide.board).grab_focus()
            return
        if origin and origin[0] in ("editor", "editor-true-type"):
            self.navigate("editor", editor_section="text")
            selected = next((i for i, item in enumerate(self.text_sets) if item and item["id"] == origin[1]), None)
            if selected is not None:
                self.text_choice.set_selected(selected)
                target = self.start_text_true_type_button if origin[0] == "editor-true-type" else self.start_text_button
                target.grab_focus()
            return
        self.navigate("typing")
        if not origin:
            return
        kind, key, offset = origin
        widget = (self.true_type_buttons if kind == "true-type" else self.typing_rows).get(key)
        scroller = self.typing_origin_scroller
        initial_focus = self.window.get_focus()
        def restore(_scroller, _clock):
            # A Tab or click between the navigation and the first frame wins.
            if self.window.get_focus() not in (initial_focus, widget) or self.workout or self.typing_session.phase:
                return GLib.SOURCE_REMOVE
            if scroller.get_root() and widget and widget.get_mapped():
                widget.grab_focus()
                adjustment = scroller.get_vadjustment()
                placed, bounds = widget.compute_bounds(self.page)
                if placed:
                    # Focus may have started a scroll animation just before the
                    # card opened. Keep that card inside the restored viewport.
                    bottom = bounds.get_y() + bounds.get_height()
                    offset_in_view = max(bottom + 8 - adjustment.get_page_size(), min(bounds.get_y() - 8, offset))
                    adjustment.set_value(offset_in_view)
            return GLib.SOURCE_REMOVE
        scroller.add_tick_callback(restore)

    def finish_typing(self):
        if self.workout != "typing":
            return
        self.stop(show_result=False, save_typing=True, after=self.return_from_typing)

    def refresh_typing_records(self, *_):
        def records_for(level, volume, timer, layout):
            return self.call("typing-records", level=level, cycles=volume + 1 if volume < 5 else 0,
                             infinite=volume == 5, seconds=[0, 60, 180, 300, 600, 30][timer],
                             layout=layout, courseOverview=True) or {}
        choices = (self.typing_level.get_selected(), self.typing_cycles.get_selected(),
                   self.typing_time.get_selected(), self.layout)
        records_by_options = {choices: records_for(*choices)}
        values = dict(records_by_options[choices])
        for mode, picker in self.python_level_pickers.items():
            level = picker.get_selected()
            if level == Gtk.INVALID_LIST_POSITION:
                continue
            layout = self.practice_layout() if mode in NAVIGATION_TYPING_MODES else self.layout
            options = (level, *self.python_volume_options[mode], layout)
            if options not in records_by_options:
                records_by_options[options] = records_for(*options)
            values[mode] = records_by_options[options].get(mode)
        for mode, name in self.typing_options:
            if mode in self.typing_exams or mode not in self.typing_rows:
                continue
            record = values.get(mode) or {}
            accuracy, seconds = record.get("accuracy"), record.get("seconds")
            control = self.typing_rows[mode]
            labels = self.typing_record_labels[mode]
            band = record.get("band", "gray")
            for style in ("gray", "red", "orange", "green"):
                cls = "typing-record-" + style
                if style == band:
                    control.add_css_class(cls)
                else:
                    control.remove_css_class(cls)
            # Truncate for display, never round a non-qualifying score UP to a boundary.
            acc = "—" if accuracy is None else record["accuracyLabel"]
            duration = "—" if seconds is None else self.clock_text(seconds)
            labels[0].set_label(acc)
            labels[1].set_label(duration)
            self.typing_card_stats[mode].set_visible(accuracy is not None)
            labels[1].set_visible(seconds is not None)

            note = (f"Лучшая точность: {acc}. Активное время этой попытки: {duration}." if accuracy is not None
                    else "Нет завершённых сопоставимых попыток.")
            if mode in self.typing_lessons:
                lesson = self.typing_lessons[mode]
                note = (f'{lesson["specimen"]}. Пройдено подходов: {lesson["completedRounds"]} '
                        f'из {lesson["roundCount"]}. {note}')
            elif mode in ("Bilingual", "BilingualDigits"):
                extra = " Набирайте также числа и запятые." if mode == "BilingualDigits" else ""
                note = f"После точки и пробела меняйте раскладку для следующего предложения.{extra} {note}"
            elif mode in NAVIGATION_TYPING_HELP:
                note = NAVIGATION_TYPING_HELP[mode] + " " + note
            if record.get("legacy"):
                note += " Из прежней версии, параметры не записаны."
            control.set_tooltip_text(name + ". " + note)
            bind_name(control, name + ". " + note)

    def system_typing_available(self):
        return bool(self.window.is_active() and (self.typing_x11_grab or self.system_typing_capture and
                    self.system_typing_capture.get_property("shortcuts-inhibited")))

    def release_system_typing_capture(self):
        if self.typing_x11_grab:
            self.typing_x11_grab.release()
            self.typing_x11_grab = None
        surface, handler, timer = self.system_typing_capture, self.system_typing_handler, self.system_typing_timeout
        self.system_typing_capture = self.system_typing_pending = None
        self.system_typing_handler = self.system_typing_timeout = 0
        if timer:
            GLib.source_remove(timer)
        if surface is not None:
            surface.disconnect(handler)
            surface.restore_system_shortcuts()

    def request_system_typing_capture(self, begin):
        if self.system_typing_pending:
            return
        surface = self.window.get_surface()
        if not self.window.is_active() or not isinstance(surface, Gdk.Toplevel):
            self.message("Захват системных клавиш недоступен. Можно выбрать обычные горячие клавиши.")
            return
        if self.physical_keyboard.x11:
            if not self.typing_x11_grab:
                self.typing_x11_grab = FocusedX11Keyboard.acquire(self.window)
            if self.typing_x11_grab:
                begin()
            else:
                self.message("Захват клавиш занят. Вернитесь в окно и запустите серию ещё раз.")
            return
        self.system_typing_capture, self.system_typing_pending = surface, begin
        self.system_typing_handler = surface.connect("notify::shortcuts-inhibited",
            lambda *_: GLib.idle_add(self.resolve_system_typing_capture))
        self.system_typing_timeout = GLib.timeout_add_seconds(12, self.system_typing_expired)
        self.message("Разрешите захват системных клавиш только для занятия Win/Super.")
        surface.inhibit_system_shortcuts(None)
        GLib.idle_add(self.resolve_system_typing_capture)

    def system_typing_expired(self):
        self.system_typing_timeout = 0
        self.release_system_typing_capture()
        self.message("Захват системных клавиш не подтверждён. Занятие Win/Super не запущено.")
        return GLib.SOURCE_REMOVE

    def resolve_system_typing_capture(self):
        if self.focus_loss or self.system_typing_capture is None:
            return GLib.SOURCE_REMOVE
        if self.system_typing_pending:
            if self.system_typing_available():
                begin, self.system_typing_pending = self.system_typing_pending, None
                GLib.source_remove(self.system_typing_timeout)
                self.system_typing_timeout = 0
                self.message()
                begin()
        elif not self.system_typing_available() and self.workout == "typing" and not self.paused:
            self.typing_pause()
            self.message("Захват системных клавиш прерван. Продолжите занятие, чтобы запросить его снова.")
        return GLib.SOURCE_REMOVE

    def add_saved_classic(self, item):
        title = item["title"]
        progress = f'{item["done"]}/{item["total"]}'
        summary = text(f'{title} · цикл {item["cycle"]}/{item["cycles"]}', "muted")
        summary.set_ellipsize(Pango.EllipsizeMode.MIDDLE)
        summary.set_max_width_chars(40)
        summary.set_tooltip_text(title)
        resume = button(f"Продолжить · {progress}", lambda: self.continue_classic(item), "reference-primary")
        resume.update_property([Gtk.AccessibleProperty.DESCRIPTION], [summary.get_text()])
        forget = button("Отказаться", lambda: self.forget_classic(item), "reference-quiet")
        bind_name(forget, "Отказаться от сохранённого занятия")
        strip = add(row(12), summary, resume, forget)
        strip.set_halign(Gtk.Align.CENTER)
        self.typing_prep.append(strip)
        self.typing_continue = resume

    def forget_classic(self, item):
        if self.workout or self.typing_session.phase or self.close_dialog is not None:
            return
        dialog = Gtk.MessageDialog(transient_for=self.window, modal=True,
                                   message_type=Gtk.MessageType.QUESTION, text="Отказаться от занятия?")
        dialog.add_css_class("studio-dialog")
        dialog.add_css_class("save-dialog")
        dialog.get_message_area().add_css_class("message-area")
        if self.window.has_css_class("reference-light"):
            dialog.add_css_class("light-dialog")
        dialog.set_property("secondary-text", f'Пройдено {item["done"]} из {item["total"]}. '
                            'Сохранённая позиция будет удалена. Результат в историю не попадёт.')
        dialog.add_button("Отмена", Gtk.ResponseType.CANCEL)
        dialog.add_button("Отказаться", Gtk.ResponseType.ACCEPT).add_css_class("destructive-action")
        dialog.set_default_response(Gtk.ResponseType.CANCEL)

        def answer(widget, response):
            widget.destroy()
            self.close_dialog = None
            if response == Gtk.ResponseType.ACCEPT and self.ensure_menu_engine():
                if self.call("typing-forget", id=item["id"], revision=item["revision"]) == "ok":
                    self.navigate("typing")
                    return
            self.typing_continue.grab_focus()

        dialog.connect("response", answer)
        self.close_dialog = dialog
        dialog.present()

    def continue_classic(self, item):
        if self.workout or self.typing_session.phase or not self.ensure_menu_engine():
            return
        self.release_system_typing_capture()
        self.bilingual_input_layout = self.native_layout()
        self.layout = self.bilingual_input_layout or self.sources.guess(self.layout)
        self.show_layout()

        def opened(state):
            mode = state["mode"]
            if mode in self.typing_indexes:
                self.typing_pick.set_selected(self.typing_indexes[mode])
            self.typing_choice = mode
            self.typing_origin = None
            self.typing_start_options = dict(mode=mode, layout=self.layout, level=state["level"],
                                             cycles=state["cycles"], seconds=state["timeLimit"],
                                             infinite=False, trueType=state.get("trueType", False), examMode=False)
            self.accept_typing_run(state)

        self.open_typing_session("typing-continue", opened, id=item["id"], revision=item["revision"], layout=self.layout)

    def start_typing(self, *, exam_mode=None, replay=None, true_type=False, editor_origin=None):
        if self.typing_session.phase:
            return
        if self.workout:
            self.stop()
            return
        if not self.ensure_menu_engine():
            return
        if replay:
            mode = replay["mode"]
            if mode not in self.typing_indexes:
                self.navigate("typing")
                self.message("Это занятие больше недоступно.")
                return
            self.typing_pick.set_selected(self.typing_indexes[mode])
            if not getattr(self, "plan_pin", None):
                self.typing_level.set_selected(replay.get("level", 0))
        self.typing_choice = self.typing_options[self.typing_pick.get_selected()][0]
        choice = self.typing_cycles.get_selected()
        # A pointer click or Space can start an exercise immediately after the
        # system layout changed. Neither input is evidence for the last letter's layout.
        active = self.native_layout()
        self.bilingual_input_layout = active
        active = active or self.sources.guess(self.layout)
        if active != self.layout:
            self.layout = active
            self.show_layout()
        mode = self.typing_choice
        if replay is None:
            if editor_origin is not None and editor_origin[1] == mode:
                self.typing_origin = editor_origin
            else:
                self.remember_typing_origin("true-type" if true_type else "card", mode)
        exam_mode = (self.typing_exam_toggle.get_active() if exam_mode is None else exam_mode) or mode in self.typing_exams
        options = dict(mode=mode, level=self.typing_level.get_selected(), cycles=choice + 1 if choice < 5 else 0,
                       infinite=choice == 5, seconds=[0, 60, 180, 300, 600, 30][self.typing_time.get_selected()],
                       layout=self.practice_layout() if mode in NAVIGATION_TYPING_MODES else self.layout,
                       examMode=exam_mode, trueType=true_type)
        options.update(replay or {})
        if mode in NAVIGATION_TYPING_MODES:
            options.update(examMode=False, trueType=False)
        if mode == "CodeAssist":
            options.setdefault("codeLibrary", self.library.get("typingCodeLibrary", "python"))
            options.update(examMode=False, trueType=False)
        self.release_system_typing_capture()

        def started(state):
            self.typing_start_options = options
            self.accept_typing_run(state)

        self.open_typing_session("typing-start", started, **options)

    def open_typing_session(self, operation, receive, **payload):
        def opened(state):
            if state:
                receive(state)
            else:
                self.release_system_typing_capture()

        self.typing_session.start(operation, opened, **self.engine_options(operation, payload))

    def start_mistake_review(self, source_id, system=False):
        if self.workout or self.typing_session.phase:
            return
        if not self.ensure_menu_engine():
            return
        self.release_system_typing_capture()
        def started(state):
            self.typing_review_source = source_id
            self.navigate("typing", keep_typing_capture=system)
            self.accept_typing_run(state)

        def begin():
            self.open_typing_session("typing-review-start", started,
                                     sourceId=source_id, layout=self.layout, systemCapture=system)
        if system:
            self.request_system_typing_capture(begin)
        else:
            begin()

    def toggle_code_splash(self, control):
        requested = control.get_active()
        if requested != self.library.get("typingCodeSplash", True):
            updated = self.call("settings", typingCodeSplash=requested)
            if updated and not self.engine.storage_error:
                self.library = updated
            else:
                control.set_active(self.library.get("typingCodeSplash", True))
        if not control.get_active():
            self.code_view.settle()
        if self.workout == "typing" and not self.paused:
            self.typing_hero.grab_focus()

    def accept_typing_run(self, state):
        self.typing_session.attach(state)
        self.message()
        self.workout = "typing"
        self.typing_exam_light = bool(state.get("isExam"))
        self.apply_reference_theme()
        self.paused = False
        snippet = state.get("code")
        code = snippet is not None
        terminal = code and snippet.get("syntax") == "shell"
        self.code_heading.set_label("› Практика Git_" if terminal else "› Практика кода_")
        bind_name(self.code_heading, "Практика Git" if terminal else "Практика кода")
        self.code_view.set_visible(code)
        flow = state["mode"] in ("NavigationFlow", "NavigationSelection")
        self.typing_tape_frame.set_visible(not code and not flow)
        self.navigation_editor.reset()
        self.navigation_editor.set_visible(flow)
        self.typing_status_area.set_visible(not flow)
        self.typing_paint_toggle.set_visible(True)
        self.code_splash_toggle.set_visible(code)
        self.code_view.reset()
        if code:
            self.typing_hero.add_css_class("code-practice")
            self.typing_progress.add_css_class("code-meter")
        else:
            self.typing_hero.remove_css_class("code-practice")
            self.typing_progress.remove_css_class("code-meter")
        if terminal:
            self.typing_hero.add_css_class("terminal-practice")
        else:
            self.typing_hero.remove_css_class("terminal-practice")
        self.typing_arcade.reset()
        self.page.remove_css_class("exam-scene")
        exam_review = state.get("isReview") and (state.get("sourceMode") or "").startswith("exam:")
        if self.typing_exam_light or exam_review:
            self.update_exam_progress(state.get("wantedLayout"), started=True)
        self.typing_arcade.set_scene("typing-exams" if exam_review else "typing-exam-active" if self.typing_exam_light else
                                    "git" if terminal else "code" if code else "text",
                                    preview=self.side_animation_enabled())
        self.typing_paint_toggle.set_active(self.library.get("typingPaint", False))
        self.typing_arcade.set_paint(self.typing_paint_toggle.get_active())
        self.guide.set_paint_outline(self.typing_arcade.paint_enabled)
        self.typing_arcade.paint_guards = (self.typing_text, self.code_view, self.code_heading, self.navigation_editor,
                                           self.typing_actions, self.typing_hints,
                                           self.typing_tag, self.typing_layout_hint, self.typing_detail,
                                           self.typing_progress, self.guide.label)
        self.typing_arcade.paint_avoid = (self.guide.board, *self.guide.hands.values())
        self.typing_miss_key = None
        self.typing_miss_until = 0
        self.typing_prep.set_visible(False)
        self.typing_hero.set_visible(True)
        self.typing_hero.remove_css_class("practice-theme")
        self.typing_hero.remove_css_class("exam-theme")
        if state.get("isExam"):
            self.typing_hero.add_css_class("exam-theme")
        elif self.typing_section == "free" and not state.get("isReview"):
            self.typing_hero.add_css_class("practice-theme")
        self.guide.set_visible(True)
        self.guide.set_functions(bool(state.get("typedActions")) and state["mode"] != "NavigationFlow")
        self.pressed.clear()
        self.typing_recovery_keys.clear()
        self.page.add_css_class("engaged")
        self.typing_controls.set_visible(True)
        for toggle in self.hint_buttons.values():
            toggle.set_visible(not state.get("isExam"))
        self.typing_pause_menu.set_visible(not (state.get("isExam") or state.get("trueType")))
        self.pause_button.set_visible(True)
        self.finish_button.set_visible(True)
        self.render_typing_state(state)
        if not state.get("errorPause"):
            self.typing_hero.grab_focus()

    def receive_typing_state(self, state):
        if self.workout == "typing" and state:
            self.render_typing_state(state)
            if state["finished"]:
                self.stop(completed=True)

    def receive_typing_input(self, state, event):
        if self.workout == "typing" and state:
            self.render_typing_input(state, event.physical, event.text, bare_space=event.bare_space)
            if state["finished"]:
                self.stop(completed=True)

    def typing_physical(self, event, *, pressed):
        operation = "typing-physical"
        payload = self.engine_options(operation, dict(key=event.physical, pressed=pressed, layout=event.layout))
        self.typing_session.request(operation, lambda state: self.receive_typing_input(state, event), **payload)

    def render_typing_input(self, state, key, typed="", *, bare_space=True):
        outcome = state.get("inputOutcome") or {}
        key = outcome.get("physicalKey") or key
        action = None if outcome.get("kind") == "skip" else typing_paint_action(self.state, state, typed)
        self.render_typing_state(state, pressed_key=key, line_enter=typed == "\n")
        self.workout_feedback_action(self.typing_arcade, "ink" if action == "erase" and not bare_space else action)

    def render_typing_state(self, state, pressed_key=None, *, line_enter=False):
        previous = self.state or {}
        previous_command = bool(self.state and self.state.get("expectedKind") == "command")
        self.state = state
        review_context = bool(state.get("isReview"))
        if getattr(self, "typing_pause_review", None) != review_context:
            self.typing_pause_review = review_context
            self.refresh_typing_pause_control()
        heading = state["title"]
        if state.get("trueType"):
            heading += "  ·  True Type"
        bilingual = state.get("bilingual", False)
        exam = state.get("isExam", False)
        code = state.get("code")
        if state.get("source") and not bilingual:
            heading += "  ·  " + state["source"]
        if state["rounds"]:
            heading += f'  ·  подход {state["round"]}/{state["rounds"]}'
        language = "Русская раскладка" if state["wantedLayout"] == "RU" else "Английская раскладка"
        if state["mode"] == "NavigationSelection":
            language = "Русский текст" if state["wantedLayout"] == "RU" else "Английский текст"
        review_stage = max(1, state.get("reviewStage", 1)) if state.get("isReview") else 0
        review_total = max(review_stage, state.get("reviewTotalStages", 3)) if review_stage else 0
        if review_stage:
            group = state.get("source", "")
            self.typing_tag.set_label(f"Разбор ошибок  /  Этап {review_stage}/{review_total}" +
                                      ("  /  " + group if group else ""))
            self.typing_tag.set_tooltip_text(state.get("title", "") + ("  /  " + group if group else ""))
        elif state.get("examTimed"):
            title = self.typing_exams.get(state["mode"], {}).get("title") or state["title"].removeprefix("Экзамен · ")
            self.typing_tag.set_label(f'Экзамен  /  {title} · {state["wantedLayout"]}')
            self.typing_tag.set_tooltip_text(self.typing_exam_requirements(state))
        elif code is not None:
            code_title = state["title"] + ("  ·  True Type" if state.get("trueType") else "")
            if state["mode"] in PYTHON_PRACTICE_MODES:
                code_title += "  ·  " + PYTHON_LEVELS[state.get("level", 0)]
            self.typing_tag.set_label(("Экзамен  /  " if exam else "") + code_title)
            bank = {"numpy": "NumPy", "matplotlib": "Matplotlib"}.get(code.get("library"))
            if bank:
                self.typing_tag.set_label(self.typing_tag.get_label() + "  ·  " + bank)
            self.typing_tag.set_tooltip_text("Подсказки по имени, автоматические отступы и парные символы"
                                            if code["assisted"] else heading)
        else:
            self.typing_tag.set_label(("Экзамен  /  " if exam else "Печать  /  ") +
                                      (heading if bilingual else language + "  /  " + heading))
            self.typing_tag.set_tooltip_text(heading)
        if state.get("cycles", 0) > 1 and not exam and not review_stage:
            self.typing_tag.set_label(f'Цикл {state["cycle"]}/{state["cycles"]}  ·  ' + self.typing_tag.get_label())
        self.typing_tag.set_max_width_chars(76)
        finite = state["progressVisible"]
        timed = state["timeLimit"] > 0
        self.typing_progress.set_visible(finite or timed)
        done = state["progressDone"]
        now = GLib.get_monotonic_time()
        flow = state["mode"] in ("NavigationFlow", "NavigationSelection")
        awaiting = bool((state.get("errorPause") or {}).get("awaitingCorrect"))
        self.typing_recovery_prompt.set_visible(not flow and not self.paused and awaiting)
        if (self.paused or state.get("errorPause") or not self.library.get("showMistakeKey", True)
                or not self.library["showKeys"] or exam):
            self.typing_miss_key = None
        elif state["errors"] > previous.get("errors", 0):
            self.typing_miss_key = pressed_key
            self.typing_miss_until = now + 380000
        elif done != previous.get("progressDone") or now >= self.typing_miss_until:
            self.typing_miss_key = None
        if finite:
            fraction = state["progressFraction"]
        elif timed:
            fraction = min(1, state["seconds"] / state["timeLimit"])
        else:
            fraction = (done % 40) / 40
        level = self.typing_level.get_selected()
        if state.get("trueType"):
            self.typing_progress.add_css_class("true-type-meter")
        else:
            self.typing_progress.remove_css_class("true-type-meter")
        if finite or timed:
            self.typing_progress.update(fraction, level)
        if code is None:
            self.practice_effect(self.typing_arcade, done, state["errors"], fraction, level,
                                 active=not self.paused, command=previous_command, true_type=state.get("trueType", False),
                                 pending=bool(state.get("trueTypeInput")))
        else:
            self.typing_arcade.light = self.window.has_css_class("reference-light")
        self.typing_counter.set_label(f'{done}/{state["progressTotal"]}' if finite else f"Набрано: {done}")
        self.typing_counter.set_visible(True)
        current_timing = None if exam or flow else next((item for item in state.get("keyTimings", ())
                                                   if item.get("key") == state.get("expected")), None)
        self.typing_counter.set_tooltip_text("Текущая клавиша · " + typing_timing_text(current_timing)
                                             if current_timing else None)
        command = state.get("expectedKind") == "command"
        token = state.get("expectedDisplay", "") if command else ""
        command_keys = [item["key"] for item in state.get("expectedTargets", ())] if token else ()
        typed_tail = state.get("trueTypeInput", "")
        target_tail = state.get("trueTypeTarget", "")
        if code is not None:
            accent = CodePracticeView.progress_color(fraction, code.get("syntax"))
            if self.code_meter_accent != accent:
                self.code_meter_accent = accent
                css = f"progressbar.code-meter progress {{background: {accent}; border-color: {accent};}}"
                if hasattr(self.code_meter_style, "load_from_string"):
                    self.code_meter_style.load_from_string(css)
                else:
                    self.code_meter_style.load_from_data(css.encode())
            self.code_view.update(code, accent=accent, correct=state["correct"] or bool(state.get("trueType")),
                                  typed_tail=typed_tail, target_tail=target_tail, transition=line_enter,
                                  moving=not self.paused and self.code_splash_toggle.get_active(),
                                  pair_motion=not self.paused and self.library.get("typingVisualEffects", True),
                                  active=not self.paused, blocked=state.get("trueTypeBlocked", False))
        elif flow:
            self.navigation_editor.update(
                state, animated=(self.side_animation_enabled() and not self.paused
                                 and (awaiting or not state.get("errorPause"))
                                 and self.navigation_editor.get_settings().get_property("gtk-enable-animations")),
                show_keys=self.library["showKeys"], layout=self.layout)
        else:
            phase = arcade_phase(fraction)
            if self.typing_text.phase != phase:
                self.typing_text.phase = phase
                self.typing_text.queue_draw()
            self.typing_text.update(state["before"], state["after"], state["correct"] or bool(state.get("trueType")),
                                    token, command_keys=command_keys, typed_tail=typed_tail, target_tail=target_tail,
                                    blocked=state.get("trueTypeBlocked", False), true_type=state.get("trueType", False),
                                    waiting_first=state.get("waitingForInput", False))
        exam_timed = state.get("examTimed", False)
        remaining = state.get("examRemainingSeconds", 0)
        timer = self.clock_text(remaining if exam_timed else state["seconds"])
        if state["timeLimit"] and not exam_timed:
            timer += " / " + self.clock_text(state["timeLimit"])
        self.typing_timer.set_label(timer)
        if exam_timed and remaining <= 10:
            self.typing_timer.add_css_class("exam-timer-low")
        else:
            self.typing_timer.remove_css_class("exam-timer-low")
        self.typing_timer.set_tooltip_text("Отсчёт начнётся с первого правильного символа" if state.get("waitingForInput")
                                           else "Время до конца экзамена" if exam_timed else "Активное время")
        wanted = state["wantedLayout"]
        show_layout_hint = not flow and (bilingual or state.get("isReview", False))
        self.typing_layout_hint.set_visible(show_layout_hint)
        if show_layout_hint:
            current = self.bilingual_input_layout if bilingual else self.layout
            switch = wanted != current
            if switch:
                self.typing_layout_hint.add_css_class("switch-needed")
            else:
                self.typing_layout_hint.remove_css_class("switch-needed")
            if not current:
                cue = "Выберите раскладку " + wanted
            elif switch:
                cue = f"{current}  →  {wanted}    Смените раскладку"
            else:
                cue = f"{wanted}   ·   {language}"
            self.typing_layout_hint.set_label(cue)
        show_keys = self.library["showKeys"]
        for key in ("hands", "mistakes"):
            self.hint_buttons[key].set_sensitive(show_keys)
        detail = state.get("handHint", "") if show_keys else ""
        switch = not detail and not bilingual and not command and wanted != self.layout and bool(state["key"] or exam)
        if switch:
            detail = "Смените раскладку на " + wanted
        if not detail and show_keys and state["weak"]:
            detail = "Повтор промаха: " + state["weak"]
        if not detail and command:
            detail = state.get("expectedNote", "")
        if exam_timed:
            detail = "  ·  ".join(filter(None, (
                "Смените раскладку на " + wanted if wanted != self.layout else "",
                ("" if state.get("waitingForInput") else f'Темп {state.get("paceDelta", 0):+d} зн.'),
                f'Цель {state["minimumCpm"]} зн/мин',
                f'Ошибок {state["errors"]} из {state["errorLimit"]} допустимых',
            )))
        elif exam:
            task = state.get("examAction", "")
            hint = ""
            if state.get("examHint"):
                keys = state.get("expectedKeys") or [item for item in (state.get("modifier"), state.get("key")) if item]
                hint = " + ".join(key_label(key) for key in keys)
            target_accuracy = state.get("requiredAccuracy")
            accuracy = f'Точность {state["accuracyLabel"]} · цель {target_accuracy}%' if target_accuracy else ""
            progress = self.exam_progress(state)
            detail = " · ".join(part for part in (task, hint or detail, accuracy, progress) if part)
        if code and code.get("wrongCompletion"):
            detail = "Исправьте вставленное слово клавишей Backspace"
        elif code and code.get("dedent") and not switch:
            detail = "Начните строку, чтобы принять отступ"
        elif code and code.get("rightExit", code["column"] in code.get("closing", ())) and not switch:
            detail = "Закрывающий символ уже вставлен · нажмите → или сам символ"
        elif code and not exam and not switch and state.get("key") == "Space" and state.get("after", "").startswith(" "):
            detail = "Пробел" + (" перед «" + state["after"][1] + "»" if state["after"][1:2].strip() else "")
        elif code and not exam and not switch and state.get("after", "").startswith("$") and not state.get("trueTypeInput"):
            detail = "$  ·  Shift + 4  ·  EN"
        elif code and code.get("help") and not switch and not exam:
            detail = code["help"]
        if state.get("trueTypeBlocked"):
            detail = "Исправьте ошибку клавишей Backspace, чтобы продолжить"
        if flow:
            detail = ""
        self.typing_detail.set_label(detail)
        self.typing_detail.set_tooltip_text(detail or None)
        if switch:
            self.typing_detail.add_css_class("switch-needed")
        else:
            self.typing_detail.remove_css_class("switch-needed")
        self.typing_detail.set_visible(not flow and (exam or bool(detail) or (not bilingual and not command)))
        self.pause_button.set_label("Продолжить" if self.paused else "Пауза")
        self.pause_button.set_tooltip_text("Продолжить · Пробел" if self.paused else
                                           "Пауза · " + ("F8" if command and "Esc" in state.get("expectedKeys", ()) else "Esc"))
        finish_tip = "Завершить и вернуться к месту запуска"
        if not exam and not (command and "F10" in state.get("expectedKeys", ())):
            finish_tip += ". F10 — посмотреть результат"
        self.finish_button.set_tooltip_text(finish_tip)
        hints = []
        targets = {}
        if state.get("expectedTargets"):
            targets.update((entry["key"], entry["finger"]) for entry in state["expectedTargets"])
        elif state["finger"] is not None:
            targets[state["key"]] = state["finger"]
        if state["modifier"]:
            targets[state["modifier"]] = 0 if state["modifier"] == "LShift" else 7
        if flow:
            if not self.navigation_editor.show_hints:
                targets.clear()
            elif self.navigation_editor.legacy_selection:
                if "RShift" in state.get("held", ()) and "LShift" in targets:
                    del targets["LShift"]
                    targets["RShift"] = 7
            elif command:
                letter, _, finger = NavigationFlowView.MOTIONS[self.navigation_editor.command]
                held = state.get("held", ())
                targets = {"RCtrl" if "RCtrl" in held else "LCtrl": 7 if "RCtrl" in held else 0, letter: finger}
                if self.navigation_editor.selecting:
                    targets["RShift" if "RShift" in held else "LShift"] = 7 if "RShift" in held else 0
        for key, finger in targets.items():
            if 0 <= finger < len(FINGERS):
                hints.append(f"{key_label(key)} — {FINGERS[finger]}")
        if exam:
            self.guide.set_visible(False)
        else:
            self.guide.paint({**self.library, "showHands": show_keys and self.library["showHands"]},
                             state["wantedLayout"], targets, state.get("held", ()), miss=self.typing_miss_key,
                             notes="" if flow else "  ·  ".join(hints), chosen=targets.values())
        self.fit_typing_aids(self.body.get_height() or self.window.get_height())
        # A compact deck omits the number pad and function row. Its fixed
        # status area can show the actual key without reflowing the keyboard.
        off_board = self.typing_miss_key and self.typing_miss_key not in self.guide.board.cells
        self.off_board_miss.set_visible(bool(off_board))
        if off_board:
            self.off_board_miss.set_label("×  " + key_label(self.typing_miss_key))
        self.typing_hero.set_vexpand(not self.guide.get_visible())
        self.typing_hero.set_valign(Gtk.Align.START if self.guide.get_visible() else Gtk.Align.CENTER)
        self.show_practice_pause(self.paused)

    def toggle_typing_pause(self):
        self.typing_resume() if self.paused else self.typing_pause()

    def typing_pause(self):
        if self.workout != "typing" or self.typing_session.phase in ("starting", "closing"):
            return
        self.focus_loss = None
        self.release_system_typing_capture()
        self.paused = True
        self.pressed.clear()
        self.show_practice_pause(True)
        self.typing_session.request("typing-pause", self.receive_typing_state, layout=self.layout)

    def typing_resume(self):
        if self.workout != "typing" or self.typing_session.phase:
            return
        system = self.state.get("requiresSystemCapture")

        def resumed(state):
            if not state:
                self.release_system_typing_capture()
                return
            self.paused = False
            self.receive_typing_state(state)
            if not self.window.is_active():
                self.typing_pause()
            elif self.workout == "typing" and (not state.get("errorPause") or state["errorPause"].get("awaitingCorrect")):
                self.typing_hero.grab_focus()

        def resume():
            self.typing_session.resume("typing-resume", resumed, layout=self.layout, systemCapture=system)
        if system:
            self.request_system_typing_capture(resume)
        else:
            resume()

    def build_editor(self):
        self.page.add_css_class("editor-page")
        self.editor_tabs = {}
        tabs = row(3, "studio-segments")
        for key, title, activate in (("shortcut", "Горячие клавиши", self.edit_shortcuts),
                                     ("text", "Тексты и символы", self.edit_texts)):
            control = button(title, activate, "segment")
            self.editor_tabs[key] = control
            tabs.append(control)
        tabs.set_valign(Gtk.Align.CENTER)
        if self.command_editor is not None:
            from_preset = self.preset_draft is not None
            back = button("← В набор" if from_preset else "← К командам", self.close_command_editor, "reference-quiet")
            self.page.append(catalog_heading("Новое сочетание" if from_preset else "Редактор команд", back=back))
        else:
            self.editor_back = button("← К командам", lambda: self.close_command_editor() if self.editor_kind == "shortcut"
                                      else self.navigate("typing"), "reference-quiet")
            self.page.append(catalog_heading("Редактор", tabs, back=self.editor_back))
        self.editor_host = expand(row(14, "editor-desk"), True)
        desk = box()
        desk.set_layout_manager(EditorDeskLayout())
        desk.append(self.editor_host)
        self.page.append(expand(desk, True))
        if self.editor_section == "text":
            self.edit_texts()
        else:
            self.edit_shortcuts(self.command_editor or "")

    def close_command_editor(self):
        if self.preset_draft is not None:
            self.navigate("shortcut-preset-editor", preset_edit=self.preset_edit, preset_draft=self.preset_draft)
            return
        skill = next((row["skill"] for row in self.visible_skills() if row["skill"]["id"] == self.edit_id), None)
        if skill:
            self.group, self.skill_id = skill["group"], skill["id"]
        self.navigate("shortcuts")

    def editor_workspace(self, kind, records, load):
        clear(self.editor_host)
        self.recording = False
        self.editor_kind = kind
        for name, control in self.editor_tabs.items():
            if name == kind:
                control.add_css_class("selected")
            else:
                control.remove_css_class("selected")
            set_pressed(control, name == kind)
        shortcut = kind == "shortcut"
        if shortcut:
            self.page.add_css_class("hotkey-theme")
        else:
            self.page.remove_css_class("hotkey-theme")
        if self.command_editor is None:
            self.editor_back.set_label("← К командам" if shortcut else "← К печати")
            for name, tab in self.navigation.items():
                if name == ("shortcuts" if shortcut else "typing"):
                    tab.add_css_class("active")
                else:
                    tab.remove_css_class("active")
        library = EditorLibrary("Сочетания" if shortcut else "Тексты и символы",
                                "+ Новое сочетание" if shortcut else "+ Новый набор", records, load, compact=not shortcut)
        library.set_visible(self.preset_draft is None)
        self.editor_host.append(library)
        form = expand(box(gap=13 if shortcut else 9))
        form.add_css_class("editor-form")
        form.set_valign(Gtk.Align.START)
        self.editor_host.append(form)
        self.editor_heading = text("", "editor-heading", wrap=True)
        form.append(self.editor_heading)
        return library, form

    def edit_shortcuts(self, selected_id=""):
        self.edit_data = [None, *self.library["skills"]] if self.preset_draft is None else [None]
        records = [(item["skill"]["title"], item["skill"]["group"] +
                    ("  ·  " + chord_label(item["skill"]["keys"]) if item["skill"]["keys"] else "") +
                    ("  ·  скрыто" if item["skill"]["hidden"] else "")) for item in self.edit_data[1:]]
        self.editor_choice, form = self.editor_workspace("shortcut", records, self.load_shortcut_form)
        self.edit_title = bind_name(Gtk.Entry(), "Название сочетания")
        self.edit_title.set_placeholder_text("Например, вставить в терминал")
        self.edit_title.set_max_length(80)
        self.edit_group = bind_name(Gtk.Entry(), "Группа сочетания")
        self.edit_group.set_placeholder_text("Своя категория")
        self.edit_group.set_max_length(50)
        category_choices = self.library["shortcutPresetRules"].get("categories", ["VS Code", "Chrome", "Windows"])
        self.edit_category = bind_name(dropdown(["Своя категория", *category_choices]), "Выберите категорию")
        def pick_category(widget, *_):
            index = widget.get_selected()
            if 0 < index <= len(category_choices):
                self.edit_group.set_text(category_choices[index - 1])
        self.edit_category.connect("notify::selected", pick_category)
        labels = row(10)
        add(labels, expand(add(box(gap=4), text("Название действия (обязательно)", "muted"), self.edit_title)),
            expand(add(box(gap=4), text("Категория", "muted"), self.edit_category, self.edit_group)))
        self.edit_keys = bind_name(Gtk.Entry(), "Клавиши сочетания")
        self.edit_keys.set_placeholder_text("RCtrl+Shift+V или Ctrl+T → Ctrl+W")
        self.capture_button = button("Записать нажатием", self.capture_start)
        self.finger_options = box(gap=5)
        self.finger_widgets = {}
        self.editor_notice = text("", "journey-description", wrap=True)
        self.editor_notice.connect("notify::label", lambda label, _: label.set_visible(bool(label.get_label())))
        self.editor_notice.set_visible(False)
        self.editor_actions = row(8)
        self.title_actions = row(8)
        add(form, labels, self.title_actions, add(box(gap=5), text("Сочетание или последовательность", "muted"), self.edit_keys),
            add(row(8), self.capture_button, button("Подсказки для пальцев", self.load_fingers)),
            self.finger_options, self.editor_notice, self.editor_actions)
        form.append(Gtk.Separator())
        self.editor_keyboard_choice = Gtk.Expander(label="Собрать сочетание на клавиатуре")
        form.append(self.editor_keyboard_choice)
        selected_profile = next((item for item in self.library.get("keyboardProfiles", ())
                                 if item["id"] == self.library["keyboardProfile"]), None)
        deck = selected_profile["deck"] if selected_profile else ()
        self.editor_board = KeyboardView(self.library["keyboard"], matebook_deck=deck,
                                         deck_is_matebook=self.library["keyboardProfile"] == "matebook-d16")
        self.editor_board.add_css_class("editor-board")
        self.board_note = text("", "journey-description", wrap=True)
        expander_content(self.editor_keyboard_choice, add(box(gap=8), self.editor_board, self.board_note))
        self.edit_keys.connect("changed", self.paint_editor_keys)
        for key, (cell, _cap) in self.editor_board.cells.items():
            if key in ("Fn", "Voice", "Calculator", "Search", "Desktop", "Camera"):
                continue
            gesture = Gtk.GestureClick()
            gesture.connect("released", lambda _g, _n, _x, _y, token=key: self.add_editor_key(token))
            cell.add_controller(gesture)
            cell.set_tooltip_text(key_label(key))
        if self.preset_draft is None and self.library["typing"]["oldShortcuts"]:
            for item in self.library["typing"]["oldShortcuts"]:
                form.append(button("Импортировать набор «" + item["title"] + "»",
                                               lambda id=item["id"]: self.apply_editor("shortcut-import", id=id)))
        if selected_id:
            found = next((index for index, item in enumerate(self.edit_data) if item and item["skill"]["id"] == selected_id), 0)
            self.editor_choice.set_selected(found)
        self.load_shortcut_form()

    def paint_editor_keys(self, *_):
        sequence = self.edit_keys.get_text().split("→")[-1]
        tokens = {key.strip().lower() for key in sequence.split("+")}
        keys = [key for key in self.editor_board.cells if key.lower() in tokens or
                key in MODIFIERS and key[1:].lower() in tokens]
        self.editor_board.paint(self.layout, keys=keys, profile=self.library)

    def add_editor_key(self, key):
        if not self.edit_keys.get_sensitive():
            return
        value = self.edit_keys.get_text().rstrip()
        last = re.split(r"[+→]", value)[-1].strip().lower()
        modifiers = {token.lower() for token in MODIFIERS} | {"ctrl", "shift", "alt", "super"}
        if not value or value.endswith("+"):
            separator = ""
        elif value.endswith("→"):
            separator = " "
        else:
            separator = "+" if last in modifiers else " → "
        self.edit_keys.set_text(value + separator + key)
        self.edit_keys.set_position(-1)

    def load_shortcut_form(self, copy=False):
        self.recording = False
        item = self.edit_data[self.editor_choice.get_selected()]
        skill = item["skill"] if item else {}
        self.edit_id = "" if copy else skill.get("id", "")
        self.editor_heading.set_label("Новое сочетание" if not skill else
                                      "Личная копия" if copy else skill["title"])
        self.edit_title.set_text(skill.get("title", ""))
        self.edit_group.set_text(skill.get("group", ""))
        self.edit_category.set_selected(0)
        self.edit_keys.set_text(skill.get("keys", ""))
        self.editor_notice.set_label("")
        self.load_fingers(skill.get("fingers") or "")
        editable = not skill or copy or item["editable"]
        for widget in (self.edit_title, self.edit_group, self.edit_category, self.edit_keys, self.capture_button):
            widget.set_sensitive(editable)
        self.finger_options.set_sensitive(editable)
        self.paint_editor_keys()
        self.editor_keyboard_choice.set_expanded(bool(self.edit_keys.get_text()))
        self.board_note.set_label("Нажимайте клавиши на схеме, чтобы собрать сочетание или последовательность."
                                  if editable else "На схеме выделены клавиши последнего шага.")
        clear(self.title_actions)
        self.title_actions.set_visible(not editable and skill.get("canRecall", False) and self.preset_draft is None)
        clear(self.editor_actions)
        if editable:
            label = "Создать и добавить" if self.preset_draft is not None else "Сохранить сочетание"
            self.editor_actions.append(button(label, self.save_shortcut, "reference-primary"))
        if self.edit_id:
            self.editor_actions.append(button("Показать" if skill["hidden"] else "Скрыть",
                lambda: self.apply_editor("shortcut-hide", id=self.edit_id, hide=not skill["hidden"])))
        if editable and self.edit_id:
            self.editor_actions.append(button("Удалить", lambda: self.confirm_delete("shortcut-delete", self.edit_id)))
        elif not editable:
            if skill["keys"]:
                self.editor_actions.append(button("Сделать личную копию", lambda: self.load_shortcut_form(copy=True)))
            if skill["canRecall"] and self.preset_draft is None:
                self.edit_title.set_sensitive(True)
                self.editor_notice.set_label("Измените название действия. Сочетание останется прежним.")
                self.save_action_title = button("Сохранить название", lambda: self.apply_editor(
                    "shortcut-title", id=self.edit_id, title=self.edit_title.get_text()), "reference-primary")
                self.title_actions.append(self.save_action_title)
                if skill["renamed"]:
                    self.reset_action_title = button("Вернуть исходное", lambda: self.apply_editor(
                        "shortcut-title", id=self.edit_id, reset=True))
                    self.title_actions.append(self.reset_action_title)
            else:
                self.editor_notice.set_label("Встроенные сочетания можно скрыть. Для своей техники создайте личную копию.")

    def load_fingers(self, source=None):
        keys = self.edit_keys.get_text().strip()
        if source is None:
            source = self.finger_values()
        clear(self.finger_options)
        self.finger_widgets = {}
        self.finger_options.set_visible(bool(keys))
        if not keys:
            return
        inspected = self.call("inspect", keys=keys, fingers=source)
        if not inspected:
            return
        self.message()
        self.finger_options.append(text("Пальцы", "h3"))
        options = row(8)
        for index, candidate in enumerate(inspected["choices"]):
            key = candidate["key"]
            widget = bind_name(dropdown(["Авто", *FINGERS]), f"Палец для {key_label(key)}")
            widget.set_selected(candidate["finger"] + 1 if candidate["custom"] else 0)
            self.finger_widgets[key] = widget
            if index % 2 == 0:
                options = row(8)
                self.finger_options.append(options)
            options.append(expand(add(box(gap=4), text(key_label(key), "key-hint"), widget)))

    def finger_values(self):
        return "\n".join(f"{key}={widget.get_selected() - 1}" for key, widget in self.finger_widgets.items()
                         if 0 < widget.get_selected() <= len(FINGERS))

    def save_shortcut(self):
        self.apply_editor("shortcut-save", id=self.edit_id, title=self.edit_title.get_text(),
                          group=self.edit_group.get_text(), keys=self.edit_keys.get_text(), fingers=self.finger_values())

    def capture_start(self):
        self.recording = True
        self.pressed.clear()
        self.capture_keys = []
        self.editor_notice.set_label("Нажмите сочетание и отпустите все клавиши. Esc — отменить. Для серии можно дописать « → » и следующий шаг.")

    def end_preset_capture(self):
        if self.preset_capture:
            _, _, _, stopped = self.preset_capture
            self.preset_capture = None
            self.physical_keyboard.clear()
            stopped()

    def capture_press(self, key):
        if key == "Esc" and not self.capture_keys:
            self.recording = False
            self.editor_notice.set_label("Запись отменена. Для Esc можно ввести название клавиши вручную.")
            return True
        if key and key not in self.pressed:
            self.pressed.add(key)
            self.capture_keys.append(key)
        return True

    def capture_release(self, key):
        if key not in self.pressed:
            return
        self.pressed.remove(key)
        if self.pressed or not self.capture_keys:
            return
        self.recording = False
        keys = "+".join(self.capture_keys)
        result = self.call("inspect", keys=keys, fingers="")
        if result:
            self.edit_keys.set_text(result["keys"])
            self.editor_notice.set_label("Сочетание записано.")
            self.load_fingers("")
        else:
            self.editor_notice.set_label("Запишите сочетание заново или введите клавиши текстом.")

    def edit_texts(self, selected_id=""):
        self.text_sets = [None, *self.library["typing"]["sets"]]
        records = [(item["title"], "Символы" if item.get("kind") == "Symbols" else "Текст и код")
                   for item in self.text_sets[1:]]
        self.text_choice, form = self.editor_workspace("text", records, self.load_text_form)
        self.text_form = form
        self.editor_heading.set_ellipsize(Pango.EllipsizeMode.END)
        self.editor_heading.set_single_line_mode(True)
        self.set_title = bind_name(Gtk.Entry(), "Название набора печати")
        self.set_kind = bind_name(dropdown(["Текст или код", "Символы"]), "Тип набора")
        self.set_body = Gtk.TextView(wrap_mode=Gtk.WrapMode.WORD_CHAR)
        bind_name(self.set_body, "Содержимое набора печати")
        keys = "Ctrl+S — сохранить. Ctrl+Tab — перейти к кнопкам."
        self.set_body.update_property([Gtk.AccessibleProperty.DESCRIPTION], [keys])
        self.set_body.add_css_class("mono")
        self.set_actions = row()
        self.set_actions.add_css_class("text-set-actions")
        content = expand(scroll(self.set_body, 112), True)
        form.set_valign(Gtk.Align.FILL)
        content.set_overlay_scrolling(False)
        add(form, add(row(), expand(self.set_title), self.set_kind),
            text("Разделяйте тексты пустой строкой, группы символов — переносом строки. " + keys, "muted", wrap=True),
            content, self.set_actions)
        self.set_title.set_placeholder_text("Название набора")
        if selected_id:
            found = next((index for index, item in enumerate(self.text_sets) if item and item["id"] == selected_id), 0)
            self.text_choice.set_selected(found)
        self.load_text_form()

    def load_text_form(self):
        item = self.text_sets[self.text_choice.get_selected()] or {}
        self.editor_heading.set_label(item.get("title") or "Новый набор")
        self.editor_heading.set_tooltip_text(item.get("title") or None)
        self.set_id = item.get("id", "").removeprefix("set:")
        self.set_title.set_text(item.get("title", ""))
        self.set_kind.set_selected(int(item.get("kind") == "Symbols"))
        self.set_body.get_buffer().set_text(item.get("content", ""))
        clear(self.set_actions)
        self.set_save = button("Сохранить набор", self.save_text, "reference-primary")
        self.set_actions.append(self.set_save)
        if self.set_id:
            self.start_text_button = button("Начать печать", self.open_text_set)
            self.set_actions.append(self.start_text_button)
            self.set_actions.append(button("Объём и таймер", lambda: self.open_text_set(options=True), "reference-quiet"))
            self.start_text_true_type_button = button("True Type", lambda: self.open_text_set(true_type=True),
                                                       "reference-quiet")
            self.start_text_true_type_button.set_tooltip_text("Начать свободный ввод своего текста")
            self.set_actions.append(self.start_text_true_type_button)
            self.set_actions.append(button("Удалить", lambda: self.confirm_delete("typing-delete-set", self.set_id)))

    def text_set_content(self):
        buffer = self.set_body.get_buffer()
        return buffer.get_text(*buffer.get_bounds(), False)

    def open_text_set(self, *, true_type=False, options=False):
        item = self.text_sets[self.text_choice.get_selected()]
        if not item or (self.set_title.get_text(), self.set_kind.get_selected(), self.text_set_content()) != (
                item["title"], int(item.get("kind") == "Symbols"), item["content"]):
            self.message("Набор изменён. Сохраните его сочетанием Ctrl+S.")
            self.set_save.grab_focus()
            # The warning shrinks the text view. The first GTK tick runs
            # before layout, so reveal the edit once on the following frame.
            save = self.set_save
            wait_for_layout = True

            def reveal_edit(view, _clock):
                nonlocal wait_for_layout
                if self.set_body is not view or self.window.get_focus() is not save:
                    return GLib.SOURCE_REMOVE
                if wait_for_layout:
                    wait_for_layout = False
                    return GLib.SOURCE_CONTINUE
                view.scroll_to_mark(view.get_buffer().get_insert(), .15, False, 0, 0)
                return GLib.SOURCE_REMOVE

            self.set_body.add_tick_callback(reveal_edit)
            return
        mode = item["id"]
        self.typing_choice = mode
        self.navigate("typing")
        if options:
            self.typing_settings.set_expanded(True)
            self.typing_cycles.grab_focus()
            return
        # Register the return path before the engine replies asynchronously.
        origin = ("editor-true-type" if true_type else "editor", mode, 0)
        self.start_typing(true_type=true_type, exam_mode=False, editor_origin=origin)

    def save_text(self):
        self.apply_editor("typing-save-set", id=self.set_id, title=self.set_title.get_text(),
                          symbols=self.set_kind.get_selected() == 1, content=self.text_set_content())

    def confirm_delete(self, operation, item_id):
        title = "Удалить личное сочетание?" if operation == "shortcut-delete" else "Удалить личный набор?"
        self.confirm_action(title, "Удалить", lambda: self.apply_editor(operation, id=item_id))

    def confirm_action(self, title, action, callback):
        dialog = Gtk.MessageDialog(transient_for=self.window, modal=True, text=title)
        dialog.add_css_class("studio-dialog")
        if self.window.has_css_class("reference-light"):
            dialog.add_css_class("light-dialog")
        dialog.add_button("Отмена", Gtk.ResponseType.CANCEL)
        dialog.add_button(action, Gtk.ResponseType.OK).add_css_class("destructive-action")
        dialog.set_default_response(Gtk.ResponseType.CANCEL)
        def response(_dialog, result):
            dialog.destroy()
            if result == Gtk.ResponseType.OK:
                callback()
        dialog.connect("response", response)
        dialog.present()

    def apply_editor(self, operation, **payload):
        old = self.library
        custom_title = payload.get("title", "").strip() if self.preset_draft is not None else ""
        result = self.call(operation, **payload)
        if not result:
            return
        self.library = result
        selection = payload.get("id", "") if not operation.endswith("-delete") and operation != "typing-delete-set" else ""
        if self.editor_kind == "shortcut":
            if operation == "shortcut-save":
                selection = result.get("selectedId") or selection
                if self.preset_draft is not None:
                    if selection and not self.engine.storage_error:
                        self.preset_draft[1][selection] = 1
                        if custom_title:
                            self.preset_draft[3][selection] = custom_title
                            self.preset_draft[4][selection] = payload["group"].strip()
                        self.close_command_editor()
                    return
            self.edit_shortcuts(selection)
        else:
            if operation == "typing-save-set":
                prior = {item["id"] for item in old["typing"]["sets"]}
                selection = "set:" + selection if selection else next(
                    (item["id"] for item in result["typing"]["sets"] if item["id"] not in prior), "")
            self.edit_texts(selection)
        if not self.engine.storage_error:
            self.message()
            if self.editor_kind == "shortcut":
                self.editor_notice.set_label("Изменения сохранены.")
            elif operation == "typing-save-set" and self.set_id:
                self.start_text_button.grab_focus()
                return
        (self.editor_choice if self.editor_kind == "shortcut" else self.text_choice).focus_selection()

    def build_result(self, kind, result, settings, completed):
        self.result_kind = kind
        self.apply_reference_theme()
        self.result_settings = settings
        self.guide = None
        backdrop = self.body.get_first_child()
        if backdrop:
            self.body.remove(backdrop)
            backdrop.set_sensitive(False)
        self.result_overlay = Gtk.Overlay()
        self.result_overlay.set_child(backdrop or box())
        if self.theme_crossfade.tick_id:
            self.theme_crossfade.place_over(self.result_overlay)
        self.page = box(Gtk.Orientation.VERTICAL, 0, "lab-modal-layer")
        self.page.set_halign(Gtk.Align.FILL)
        self.page.set_valign(Gtk.Align.FILL)
        self.page.set_hexpand(True)
        self.page.set_vexpand(True)
        self.result_overlay.add_overlay(self.page)
        self.body.append(expand(self.result_overlay, True))
        mistakes = result.get("topMistakes", [])
        speed_detail = ""
        count_label = "Действия"
        if kind == "shortcuts":
            score = result["score"]
            seconds = result["seconds"]
            errors = score["count"] - score["correct"]
            summary = f'{result["solved"]} из {result["limit"]} заданий'
            if result.get("shortcutReview"):
                summary = "Работа над ошибками  ·  " + summary
            elif self.shortcut_preset and result.get("presetTitle"):
                summary = result["presetTitle"] + "  ·  " + summary
            count = result["solved"]
            rate = result.get("actionsPerMinute")
            speed = f'{rate:.1f}'.replace(".", ",") if rate is not None else "—"
            if rate is None:
                speed_detail = "От 2 действий" if count < 2 else "Интервал < 1 с"
            speed_label = "Действий/мин"
            accuracy = f'{score["accuracy"]:g}%' if score["count"] else "—"
            points = [(index + 1, elapsed, elapsed is None) for index, elapsed in enumerate(result["series"])]
            unit = "Реакция, мс"
            footer = lambda count: f"{count} попыток"
            description = "Время реакции по попыткам. Розовые отметки показывают ошибки."
            if score["verifiedResults"]:
                summary += f' · проверено по результату: {score["verifiedResults"]}'
            if score.get("substituteCount"):
                substitute_summary = f'Учебные замены: {score["substituteCorrect"]}/{score["substituteCount"]} верно'
                if score["substituteVerifiedResults"]:
                    substitute_summary += f' · проверено сцен: {score["substituteVerifiedResults"]}'
                summary += " · " + substitute_summary
                substitute_mistakes = ", ".join(
                    f'{key_label(item["key"])} ×{item["count"]}' for item in result.get("substituteTopMistakes", []))
                if substitute_mistakes:
                    summary += " · Промахи в заменах: " + substitute_mistakes
                if not points and result.get("substituteSeries"):
                    points = [(index + 1, elapsed, elapsed is None)
                              for index, elapsed in enumerate(result["substituteSeries"])]
                    unit = "Реакция на замену, мс"
                    description = "Время реакции на учебные замены."
        else:
            state = result["state"]
            seconds = state["seconds"]
            summary = state["title"]
            count = state["count"]
            count_label = "Действия" if state.get("hasCommands") else "Знаки"
            if state.get("textWpm") is not None:
                speed = f'{state["textWpm"]:g}'
                speed_label = "Слов/мин"
                speed_detail = f'{state["textCpm"]:g} зн/мин'
            else:
                speed = f'{state["cpm"]:g}'
                speed_label = "Действий/мин"
            accuracy = state["accuracyLabel"]
            errors = state["errors"]
            points = []
            prior_errors = 0
            for point in result["series"]:
                points.append((point["seconds"], point["speed"], point["errors"] > prior_errors))
                prior_errors = point["errors"]
            unit = "Скорость, зн/мин"
            footer = lambda count: f"{count} с"
            description = "Скорость набора по времени. Розовые отметки показывают ошибки."
        exam_state = result if kind == "shortcuts" else state
        exam = exam_state.get("examMode") or exam_state.get("isExam")
        self.result_exam_mode = bool(exam)
        self.result_typing_mode = (state.get("sourceMode") if state.get("isReview") and
                                   (state.get("sourceMode") or "").startswith("exam:") else state.get("mode")) if kind == "typing" else None
        title = "Результат"
        accuracy_detail = ""
        if exam:
            title = ("Экзамен сдан" if exam_state["examPassed"] else
                     "Экзамен не сдан" if exam_state["finished"] else "Экзамен прерван")
            if exam_state.get("examTimed"):
                item = getattr(self, "typing_exams", {}).get(exam_state.get("mode"))
                if item and item["minimumCpm"] == exam_state["minimumCpm"]:
                    summary = f'{item["title"]} · {item["language"]}'
                summary += "  ·  " + self.typing_exam_requirements(exam_state)
            else:
                if kind == "typing" and state.get("progressTotal") is not None:
                    summary = f'{state["title"]}  ·  {state["progressDone"]} из {state["progressTotal"]} действий'
                    if state.get("requiredAccuracy"):
                        accuracy_detail = f'Порог {state["requiredAccuracy"]}%'
                summary += f'  ·  Подсказки: {exam_state.get("examHintsUsed", 0)}/3'
        panel = stamina_modal(title, summary, [
            ("◷", "Время", "< 1 с" if kind == "shortcuts" and count and not seconds else
             f'{seconds // 60:02}:{seconds % 60:02}', "tone-time"),
            ("⌨", count_label, count, "tone-count"),
            ("↗", speed_label, speed, "tone-speed", speed_detail),
            ("◎", "Точность", accuracy, "tone-accuracy", accuracy_detail),
        ])
        if exam:
            panel.add_css_class("result-passed" if exam_state["examPassed"] else
                                "result-failed" if exam_state["finished"] else "result-interrupted")
        completion = ("Время закончилось" if exam_state.get("examFailureReason") == "time" else
                      "Превышен лимит ошибок" if exam_state.get("examFailureReason") == "errors" else
                      "Лимит подсказок исчерпан" if exam_state.get("examHintsUsed") == 3 else
                      "Упражнение завершено" if completed and not exam else "")
        error_summary = ("Ни одной ошибки" if kind == "typing" and completed and count and not errors else
                         f"Ошибки · {errors}" if kind == "shortcuts" or exam_state.get("examTimed") else "")
        summary_message = "  ·  ".join(part for part in (error_summary, completion) if part)
        if summary_message:
            summary_line = text(summary_message, "stamina-summary")
            summary_line.set_xalign(.5)
            panel.append(summary_line)
        if kind == "typing" and state.get("examFeedback"):
            feedback = text(state["examFeedback"], "stamina-summary", wrap=True)
            feedback.set_xalign(.5)
            panel.append(feedback)
        if kind == "typing" and state.get("navigationStats"):
            panel.append(navigation_report(state["navigationStats"], selecting=state["mode"] == "NavigationSelection"))
        if kind == "typing" and errors:
            panel.append(result_error_bars(state.get("errorBars", []), errors))
            if state.get("focusSummary"):
                panel.append(text(state["focusSummary"], "stamina-summary", wrap=True))
        shortcut_mistakes = result.get("shortcutMistakes", []) if kind == "shortcuts" else []
        if shortcut_mistakes:
            panel.append(shortcut_mistake_rows(shortcut_mistakes[:3]))
        if kind == "typing":
            focus = [typing_timing_brief(item) for item in state.get("slowKeys", [])[:2]]
            focus += [typing_timing_brief(item, "pair") for item in state.get("slowPairs", [])[:1]]
            if focus:
                panel.append(text("Медленно: " + "  ·  ".join(focus), "muted", wrap=True))
        analysis = box(gap=8)
        if kind == "typing" and state.get("confusions"):
            analysis.append(text("Путаница клавиш · ожидалось → введено", "result-error-heading"))
            for item in state["confusions"]:
                expected = typing_timing_symbol(item["expected"])
                typed = typing_timing_symbol(item["typed"])
                analysis.append(text(f'{item["layout"]} · {expected} → {typed} · ×{item["count"]}', "muted"))
        if points:
            analysis.append(series_chart(points, unit, footer, description))
            legend = row(17, "stamina-legend")
            legend.set_halign(Gtk.Align.CENTER)
            add(legend, text("● " + unit, "stamina-legend-speed"),
                text("● Ошибки", "stamina-legend-error"))
            analysis.append(legend)
        if mistakes:
            analysis.append(text("  ·  ".join(f'{key_label(item["key"])} ×{item["count"]}' for item in mistakes),
                                 "muted", wrap=True))
        if len(shortcut_mistakes) > 3:
            analysis.append(shortcut_mistake_rows(shortcut_mistakes[3:], title="Другие сочетания"))
        if kind == "typing" and state.get("keyTimings"):
            analysis.append(text("Время по клавишам · медиана между принятыми нажатиями", "result-error-heading"))
            for item in state["keyTimings"]:
                analysis.append(text(typing_timing_text(item), "muted"))
        if kind == "typing" and state.get("slowPairs"):
            analysis.append(text("Медленные связки", "result-error-heading"))
            for item in state["slowPairs"]:
                analysis.append(text(typing_timing_text(item, "pair"), "muted"))
        if analysis.get_first_child() is not None:
            details = Gtk.Expander(label="Разбор попытки")
            details.add_css_class("reference-result-details")
            expander_content(details, analysis)
            panel.append(details)
        actions = row(8, "reference-modal-actions")
        actions.set_halign(Gtk.Align.CENTER)
        review = kind == "typing" and result["state"].get("isReview", False)
        read_only = review or (kind == "typing" and result["state"].get("isHistory", False))
        offer = (kind == "typing" and result["state"].get("reviewAvailable", False) and
                 not (exam_state.get("examTimed") and exam_state.get("examPassed")))
        self.correction_button = None
        next_round = result["state"].get("nextReviewId") if review else None
        if review:
            stage = max(1, state.get("reviewStage", 1))
            total_stages = max(stage, state.get("reviewTotalStages", 3))
            stage_label = text(f"Этап {stage} из {total_stages} · после ошибки пауза не менее 2 с", "muted")
            stage_label.set_xalign(.5)
            panel.append(stage_label)
        if next_round or offer:
            caption = (state["nextReviewCaption"] if next_round else
                       "Тренировать темп" if state.get("examTimed") and state.get("examFailureReason") == "time" and not errors else
                       "Разобрать ошибки" if state.get("examTimed") else "Работа над ошибками")
            capture = state.get("nextReviewRequiresCapture" if next_round else "reviewRequiresCapture", False)
            self.correction_button = button(caption,
                lambda: self.start_mistake_review(next_round or state["attemptId"], capture), "reference-primary")
            self.correction_button.set_tooltip_text(
                "Контрольный этап проверит сложные клавиши и связки."
                if next_round and (state.get("sourceMode") or "").startswith("exam:") else
                "Следующий этап того же объёма. Повторите трудные клавиши и связки."
                if next_round else "Два этапа тренировки по этой попытке" if state.get("examTimed") else
                "Три этапа по трудным клавишам и связкам этой попытки")
            panel.append(self.correction_button)
        if kind == "shortcuts" and result.get("reviewAvailable"):
            self.correction_button = button("Работа над ошибками · 40 заданий",
                                            lambda: self.start_shortcut_review(result["session"]), "reference-primary")
            self.correction_button.set_tooltip_text("Три этапа по сочетаниям с промахами в этой тренировке")
            panel.append(self.correction_button)
        staged_exam = kind == "typing" and (self.result_typing_mode or "").startswith("exam:")
        origin = self.typing_origin[0] if self.typing_origin else None
        if kind == "shortcuts":
            destination = "К наборам" if self.shortcut_preset else "К сочетаниям"
        elif staged_exam:
            destination = "К экзаменам"
        elif origin in ("shortcut-presets", "shortcuts"):
            destination = "К наборам" if origin == "shortcut-presets" else "К сочетаниям"
        elif origin == "plan":
            destination = "К плану"
        elif origin == "progress":
            destination = "К прогрессу"
        elif origin in ("editor", "editor-true-type", "python-editor"):
            destination = "В редактор"
        elif self.result_typing_mode in ("NavigationFlow", "NavigationSelection"):
            destination = "К практике"
        else:
            destination = "К урокам"
        if staged_exam and review:
            offset = self.typing_origin[2] if self.typing_origin and self.typing_origin[0] == "card" else 0
            self.typing_origin = ("card", self.result_typing_mode, offset)
            self.typing_choice = self.result_typing_mode
            self.typing_section = "exams"
        if getattr(self, "plan_pin", None):
            destination = "К плану"
        finish = button(destination,
                        self.return_from_typing if kind == "typing" else
                        lambda: self.navigate(self.practice_page(kind)),
                        "reference-quiet")
        actions.append(finish)
        again = None
        if not read_only or staged_exam and review:
            retry = self.start_shortcut_review if kind == "shortcuts" and result.get("shortcutReview") else (
                lambda: self.replay_result(kind, settings, self.result_typing_mode if staged_exam else None))
            same = kind == "typing" and state.get("canRepeatText")
            if same:
                actions.append(button("Тот же текст", lambda: self.repeat_text(state["attemptId"]), "reference-quiet"))
            again = button("Пересдать" if staged_exam else "Новый текст" if same else "Начать сначала", retry,
                           "reference-quiet")
            actions.append(again)
        self.result_again = again
        panel.append(actions)
        retry = kind == "shortcuts" or (staged_exam and (review or not exam_state.get("examPassed")))
        self.result_default = self.correction_button or (again if retry else finish) or finish
        if kind == "shortcuts" and exam and again:
            self.result_default = again
        for action in (self.correction_button, again, finish):
            if action is None:
                continue
            primary = action is self.result_default
            action.remove_css_class("reference-quiet" if primary else "reference-primary")
            action.add_css_class("reference-primary" if primary else "reference-quiet")
        scroller = scroll(panel)
        scroller.set_halign(Gtk.Align.CENTER)
        scroller.set_vexpand(True)
        scroller.set_overlay_scrolling(False)
        self.page.append(scroller)
        self.result_default.grab_focus()

    def repeat_text(self, attempt_id):
        if self.workout or self.typing_session.phase or not self.ensure_menu_engine():
            return
        pin, origin = self.plan_pin, self.typing_origin

        def started(state):
            self.navigate("typing")
            self.plan_pin, self.typing_origin = pin, origin
            self.accept_typing_run(state)

        self.open_typing_session("typing-start", started, repeatSource=attempt_id, **self.typing_start_options)

    def replay_result(self, kind, settings, exam_mode=None):
        if kind == "shortcuts" and self.shortcut_start_options.get("namesOnly"):
            options, pin = self.shortcut_start_options, self.plan_pin
            self.navigate("shortcuts")
            self.plan_pin = pin
            self.begin_shortcut_run(**options)
            return
        if getattr(self, "plan_pin", None) and exam_mode is None:
            self.launch_pin(self.plan_pin)
            return
        exam = self.result_exam_mode
        if (exam) and kind == "shortcuts":
            options = self.shortcut_start_options
            self.navigate("shortcuts")
            self.begin_shortcut_run(**options)
            return
        if kind == "typing":
            if exam_mode:
                options = dict(getattr(self, "typing_start_options", {}), mode=exam_mode, examMode=True, trueType=False)
                self.navigate("typing")
                self.start_typing(replay=options)
                return
            if self.typing_origin and self.typing_origin[0] == "progress" and getattr(self, "key_review_options", None):
                options = self.key_review_options
                self.navigate("progress")
                self.start_key_review(**options)
                return
            options = self.typing_start_options
            self.navigate("typing")
            if options.get("mode") == "CodeCustom":
                self.start_python_snippet(options["codeText"])
                return
            self.start_typing(replay=options)
            return
        if kind == "shortcuts" and self.shortcut_preset:
            self.start_shortcut_preset(self.shortcut_preset, length=self.shortcut_start_options.get("limit"))
            return
        self.navigate(self.practice_page(kind))
        for widget, value in zip((self.run_picker, self.tier_picker, self.limit_picker), settings):
            widget.set_selected(value)
        self.toggle_shortcut()

    def smoke_test(self):
        steps = self.smoke_steps()
        def advance():
            try:
                next(steps)
            except StopIteration:
                return GLib.SOURCE_REMOVE
            return GLib.SOURCE_CONTINUE
        GLib.timeout_add(16, advance)
        return GLib.SOURCE_REMOVE

    def smoke_steps(self):
        try:
            assert self.mode == "shortcuts" and "Вставить в терминал" in self.prompt.get_label()
            self.toggle_shortcut()
            keycaps = {}
            tile = self.tiles.get_first_child()
            while tile:
                label = tile.get_child() if isinstance(tile, Gtk.Overlay) else tile
                if label.has_css_class("keytile"):
                    keycaps[label.get_label()] = label
                tile = tile.get_next_sibling()
            assert set(keycaps) == {"Ctrl", "Shift", "V"}
            modifiers = [item["key"] for item in self.state["guide"]["steps"][0] if item["key"] in MODIFIERS]
            assert {key[1:] for key in modifiers} == {"Ctrl", "Shift"}
            for key in modifiers:
                side = "cap-left" if key.startswith("L") else "cap-right"
                assert keycaps[key[1:]].has_css_class(side), (key, keycaps[key[1:]].get_css_classes())
            assert keycaps["V"].has_css_class("cap-neutral")
            for key, pressed in (("RCtrl", True), ("LShift", True), ("V", True),
                                 ("V", False), ("LShift", False), ("RCtrl", False)):
                self.send_shortcut_key(key, pressed, "v" if key == "V" else "")
            assert self.state["solved"] == 1 and self.state["score"]["verifiedResults"] == 1
            for hint in ("keys", "hands"):
                self.hint_buttons[hint].set_active(True)
            self.hint_key("keys")
            assert not self.guide.board.get_visible() and all(h.get_visible() for h in self.guide.hands.values())
            self.hint_key("keys")
            self.hint_key("hands")
            assert self.guide.board.get_visible() and all(not h.get_visible() for h in self.guide.hands.values())
            self.hint_key("hands")
            self.stop()
            assert self.result_kind == "shortcuts"
            self.navigate("shortcuts")
            self.set_group("screenshot")
            self.toggle_shortcut()
            assert self.state["inputMode"] == "substitute"
            for key, pressed in (("LCtrl", True), ("RShift", True), ("P", True),
                                 ("P", False), ("RShift", False), ("LCtrl", False)):
                self.send_shortcut_key(key, pressed, "")
            assert self.state["solved"] == 1
            assert self.state["score"]["substituteCorrect"] == 1 and self.state["score"]["count"] == 0
            self.stop()
            self.navigate("editor")
            assert self.edit_title.get_sensitive()
            self.edit_keys.set_text("RCtrl+Shift+V")
            self.load_fingers("")
            assert "RCtrl" in self.finger_widgets
            self.navigate("typing")
            self.typing_pick.set_selected(self.typing_indexes["Project"])
            assert self.typing_choice == "Project" and self.typing_section == "free", (self.typing_choice, self.typing_section)
            self.start_typing()
            while self.typing_session.phase:
                yield
            assert self.state["title"] == "Python · примеры кода", self.state["title"]
            assert self.state["key"] == self.state["after"][0].upper()
            self.stop()
            while self.typing_session.phase:
                yield
            assert self.result_kind == "typing"
            if self.smoke_live:
                self.navigate("shortcuts")
                self.set_group("screenshot-copy")
                self.toggle_shortcut()
                self.choose_substitute()
            else:
                self.navigate("typing")
                self.show_typing_section("free")
                self.select_typing_language("EN")
                reading = "lesson:reading-en-words"
                self.typing_rows[reading].emit("clicked")
                while self.typing_session.phase:
                    yield
                assert self.workout == "typing" and self.state["mode"] == reading
            print("PASS: GTK Live, substitute capture, separate aids, results, editor and project typing", flush=True)
            if self.smoke != "-":
                GLib.timeout_add(350, self.save_preview)
            else:
                self.quit()
        except Exception:
            import traceback
            traceback.print_exc()
            self.smoke_failure = True
            self.quit()
        return GLib.SOURCE_REMOVE

    def save_preview(self):
        try:
            self.capture_preview()
        except Exception:
            import traceback
            traceback.print_exc()
            self.smoke_failure = True
        self.quit()
        return GLib.SOURCE_REMOVE

    def capture_preview(self):
        self.guide.reflow(self.window.get_width())
        paintable = Gtk.WidgetPaintable.new(self.window)
        snapshot = Gtk.Snapshot()
        width, height = paintable.get_intrinsic_width(), paintable.get_intrinsic_height()
        paintable.snapshot(snapshot, width, height)
        node = snapshot.to_node()
        texture = self.window.get_renderer().render_texture(node, None)
        texture.save_to_png(self.smoke)
        child = self.window.get_child()
        for widget in (self.guide.board, *self.guide.hands.values()):
            found, bounds = widget.compute_bounds(child)
            bottom = bounds.get_y() + bounds.get_height()
            assert found and 0 < bottom <= child.get_height(), f"Keyboard or hands below viewport ({bottom}/{child.get_height()})"
        print(f"PASS: guide in {self.window.get_width()} × {self.window.get_height()} logical pixels", flush=True)

    def do_shutdown(self):
        if self.updater:
            self.updater.close()
        self.silence_effects()
        if self.lab:
            self.lab.stop(show=False)
        if self.workout == "typing" and self.typing_session.phase != "closing":
            self.call("typing-suspend", layout=self.layout)
        self.typing_session.reset()
        if self.engine:
            self.engine.close()
        Gtk.Application.do_shutdown(self)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--app-update-probe", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--smoke", metavar="PNG", help=argparse.SUPPRESS)
    parser.add_argument("--smoke-small", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--smoke-live", action="store_true", help=argparse.SUPPRESS)
    options = parser.parse_args()
    if options.app_update_probe:
        if (ROOT / "VERSION").is_file():
            from course_data import load_course
            from course_runner import runtime_ready
            load_course()
            if not runtime_ready():
                sys.exit("Изолированный Python для обучения не вошёл в пакет.")
        print(app_update.package_version())
        sys.exit(0)
    ordinary = app_update.ordinary_launch(sys.argv[1:], os.environ)
    version = app_update.package_version()
    if ordinary:
        selected = app_update.managed_entry(ROOT, version, os.environ)
        if selected:
            redirected = app_update.run_new_copy(selected, sys.argv[1:])
            if redirected is not None:
                sys.exit(redirected)
    studio = Studio(options.smoke, (960, 600) if options.smoke_small else None, options.smoke_live,
                    updates=ordinary and not app_update.is_beta(version)
                    and os.environ.get("NABIRASHKA_UPDATE_OFFLINE") != "1")
    status = studio.run([sys.argv[0]])
    if studio.restart_entry:
        # Recheck the committed release on restart: it may have changed since
        # the download. The ordinary launcher already handles a failed handoff.
        os.environ.pop(app_update.HANDOFF, None)
        os.execv(sys.executable, [sys.executable, "-B", str(ROOT / "touch_typing.py"), *sys.argv[1:]])
    sys.exit(1 if studio.smoke_failure else status)
