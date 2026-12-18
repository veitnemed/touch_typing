#!/usr/bin/python3
import argparse
import ctypes
import math
import re

import cairo
from dataclasses import dataclass
from datetime import datetime
import os
from pathlib import Path
import stat
import sys
from uuid import uuid4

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
    active_keyboard_layout, chord_label, key_label, keyboard_layout_for_event,
)
from lab_view import DesktopView
from visuals import (arcade_phase, ArcadeFeedback, ArcadeMeter, CatalogKeyTitle, CodePracticeView, HandView, PracticeLine,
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


def box(direction=Gtk.Orientation.VERTICAL, gap=8, *styles):
    widget = Gtk.Box(orientation=direction, spacing=gap)
    for style in styles:
        widget.add_css_class(style)
    return widget


def row(gap=8, *styles):
    return box(Gtk.Orientation.HORIZONTAL, gap, *styles)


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
PYTHON_PRACTICE_MODES = ("Project", "CodeAssist", "CodeMixed")
PYTHON_LEVELS = ("Базовый", "Средний", "Сложный")
PYTHON_LEVEL_GUIDE = "Базовый — слова, : и ()   ·   Средний — [] и {}   ·   Сложный — декораторы и спецсимволы"
SHORTCUT_PRESET_GLYPHS = {
    "editing": "book", "vscode": "brackets", "browser": "browser-tab", "desktop": "desktop-window",
    "terminal": "terminal-window", "taskbar": "briefcase", "navigation": "route", "digits": "count",
}
SHORTCUT_GROUP_ORDER = ("Редактирование", "VS Code", "Вкладки", "Окна и система", "Панель задач", "Терминал",
                        "Проблемы с ⊞", "Модификаторы", "Отдельные клавиши", "Цифровой ряд", "Спецсимволы")
SHORTCUT_FREQUENCIES = ("Редко", "Часто", "Очень часто")


def shortcut_group_order(groups):
    groups = dict.fromkeys(groups)
    preferred = [group for group in SHORTCUT_GROUP_ORDER if group in groups]
    return preferred + [group for group in groups if group not in SHORTCUT_GROUP_ORDER]


def text(value="", *styles, wrap=False):
    widget = Gtk.Label(label=value, xalign=0)
    widget.set_wrap(wrap)
    widget.set_wrap_mode(Pango.WrapMode.WORD_CHAR)
    for style in styles:
        widget.add_css_class(style)
    return widget


def count_label(quantity, forms):
    last = quantity % 10
    index = 2 if 11 <= quantity % 100 <= 14 else 0 if last == 1 else 1 if 2 <= last <= 4 else 2
    return f"{quantity} {forms[index]}"


def button(name, callback, *styles):
    widget = Gtk.Button(label=name)
    for style in styles:
        widget.add_css_class(style)
    widget.connect("clicked", lambda *_: callback())
    return widget


def add(parent, *children):
    for child in children:
        parent.append(child)
    return parent


def expand(widget, vertical=False):
    widget.set_vexpand(True) if vertical else widget.set_hexpand(True)
    return widget


def clear(parent):
    while child := parent.get_first_child():
        parent.remove(child)


def dropdown(names, change=None):
    widget = Gtk.DropDown.new_from_strings(names)
    widget.set_enable_search(len(names) > 8)
    if change:
        widget.connect("notify::selected", lambda *_: change())
    return widget


def scroll(widget, height=0):
    scroller = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER)
    scroller.set_min_content_height(height)
    scroller.set_child(widget)
    return scroller


def pause_panel(resume, destination, *secondary, notice="", extra=(), status=None, footer=None,
                heading="Пауза", hint_text=None):
    panel = box(gap=13)
    panel.add_css_class("practice-pause-panel")
    panel.set_size_request(360, -1)
    panel.set_halign(Gtk.Align.CENTER)
    panel.set_valign(Gtk.Align.CENTER)
    panel.set_vexpand(True)
    title = text(heading, "pause-title")
    hint = text(hint_text if hint_text is not None else f"Пробел — продолжить  ·  Esc — {destination}", "pause-hint")
    for label in (title, hint):
        label.set_xalign(.5)
    panel.append(add(box(gap=4), title, hint))
    if notice:
        detail = text(notice, "pause-notice", wrap=True)
        detail.set_max_width_chars(39)
        panel.append(detail)
    if status is not None:
        panel.append(status)
    panel.append(resume)
    for action in extra:
        panel.append(action)
    if secondary:
        actions = add(row(5, "pause-actions"), *secondary)
        actions.set_halign(Gtk.Align.CENTER)
        panel.append(actions)
    if footer is not None:
        panel.append(footer)
    return panel


class TypingRecoveryView(Gtk.Box):
    def __init__(self, resume):
        super().__init__(orientation=Gtk.Orientation.VERTICAL)
        self.add_css_class("practice-pause-layer")
        self.set_hexpand(True)
        self.set_vexpand(True)
        self.set_focusable(True)
        self.status = text("", "pause-notice", "pause-countdown")
        self.status.set_xalign(.5)
        self.resume = button("Продолжить", resume, "reference-primary")
        self.resume.set_sensitive(False)
        self.panel = pause_panel(self.resume, "меню паузы", status=self.status,
                                 heading="Пауза после ошибки", hint_text="Esc — меню паузы")
        self.append(self.panel)
        self.until = self.timer = 0
        self.set_visible(False)

    def sync(self, snapshot):
        if snapshot is None:
            if self.timer:
                GLib.source_remove(self.timer)
                self.timer = 0
            self.set_visible(False)
            self.resume.set_sensitive(False)
            return
        reported = GLib.get_monotonic_time() + snapshot["remainingMs"] * 1000
        # A later poll may reach the UI a few milliseconds slower than the
        # first one. Keep the display moving forward during this countdown.
        self.until = min(self.until, reported) if self.get_visible() else reported
        self.set_visible(True)
        if self.refresh_countdown() and not self.timer:
            self.timer = GLib.timeout_add(100, self.tick)

    def refresh_countdown(self):
        remaining = max(0, (self.until - GLib.get_monotonic_time()) / 1000)
        seconds = math.ceil(remaining / 1000)
        status = f"Осталось {seconds} с" if seconds else "Нажмите пробел, чтобы продолжить"
        if self.status.get_label() != status:
            self.status.set_label(status)
            bind_name(self, f"Пауза после ошибки. {status}. Esc — меню паузы.")
            if not seconds and hasattr(self, "announce"):
                self.announce(status, Gtk.AccessibleAnnouncementPriority.MEDIUM)
        ready = seconds == 0
        if self.resume.get_sensitive() != ready:
            self.resume.set_sensitive(ready)
            if ready and self.has_focus():
                self.resume.grab_focus()
        return remaining > 0

    def tick(self):
        if self.get_root() and self.refresh_countdown():
            return GLib.SOURCE_CONTINUE
        self.timer = 0
        return GLib.SOURCE_REMOVE


def expander_content(expander, child):
    # A collapsed GtkExpander unroots its child. GTK 4.22 can still visit
    # that child during Tab navigation if it remains assigned to the expander.
    expander.connect("notify::expanded", lambda widget, _: widget.set_child(
        child if widget.get_expanded() else None))


def card(*styles, gap=9):
    return box(Gtk.Orientation.VERTICAL, gap, "card", *styles)


def catalog_heading(title, *controls, back=None):
    heading = box(Gtk.Orientation.VERTICAL, 8)
    label = text("> " + title + "_", "terminal-heading", wrap=True)
    label.set_xalign(.5)
    label.set_justify(Gtk.Justification.CENTER)
    bind_name(label, title)
    if back:
        title_bar = Gtk.CenterBox()
        title_bar.add_css_class("utility-heading")
        back.set_valign(Gtk.Align.CENTER)
        title_bar.set_start_widget(back)
        title_bar.set_center_widget(label)
        heading.append(title_bar)
    else:
        heading.append(label)
    if controls:
        actions = add(row(8), *controls)
        actions.set_halign(Gtk.Align.CENTER)
        heading.append(actions)
    return heading


def metric(parent, title, value="—"):
    widget = expand(card(gap=4))
    number = text(value, "metric-value")
    add(widget, text(title, "muted"), number)
    parent.append(widget)
    return number


def result_stat(name, value, tone, icon="", detail=""):
    tile = box(Gtk.Orientation.VERTICAL, 3, "reference-stat", "tone-" + tone)
    header = row(4)
    header.set_halign(Gtk.Align.CENTER)
    glyph = text(icon) if tone == "accuracy" else ReferenceGlyph(tone, 16)
    glyph.add_css_class("reference-stat-" + tone)
    add(header, glyph, text(name, "reference-stat-label"))
    number = text(str(value), "reference-stat-value")
    number.set_xalign(.5)
    number.set_ellipsize(Pango.EllipsizeMode.END)
    number.set_tooltip_text(str(value))
    add(tile, number, header)
    if detail:
        subvalue = text(detail, "reference-stat-label")
        subvalue.set_xalign(.5)
        if tone == "speed":
            subvalue.set_tooltip_text("Одно условное слово — пять знаков.")
        tile.append(subvalue)
    return tile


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


def needs_fn(key, profile):
    return (profile.get("keyboardProfile") == "matebook-d16" and
            profile.get("fnMode") == "hotkeys" and key.startswith("F") and key[1:].isdigit() and
            1 <= int(key[1:]) <= 12)


def physical_key_hint(key, profile):
    return ("Fn + " if needs_fn(key, profile) else "") + key_label(key)


def display_chord(chord, profile):
    parts = []
    for part in chord.split(" → "):
        keys = part.split("+") if part else []
        labels = [key_label(key) for key in keys]
        if any(needs_fn(key, profile) for key in keys):
            labels.insert(0, "Fn")
        parts.append(" + ".join(labels))
    return " → ".join(parts)


def bind_name(widget, name):
    widget.update_property([Gtk.AccessibleProperty.LABEL], [name])
    return widget


def set_pressed(widget, selected):
    # PyGObject marshals the pressed tristate as a plain integer.
    widget.update_state([Gtk.AccessibleState.PRESSED], [int(selected)])


def inside_widget(widget, ancestor):
    while widget:
        if widget is ancestor:
            return True
        widget = widget.get_parent()
    return False


def read_review_dictionary(path, max_bytes):
    with open(path, "rb", opener=lambda name, flags: os.open(name, flags | os.O_NONBLOCK)) as stream:
        if not stat.S_ISREG(os.fstat(stream.fileno()).st_mode):
            raise ValueError("Выберите обычный текстовый файл на компьютере.")
        content = stream.read(max_bytes + 1)
    if len(content) > max_bytes:
        raise ValueError(f"Словарь должен быть не больше {max_bytes // 1024} КБ.")
    return content.decode("utf-8-sig")


class ControlPopover(Gtk.Popover):
    """Keep local menu controls separate from the practice input stream."""

    def __init__(self, host):
        # A modal popover takes a Wayland seat grab and invalidates the
        # practice shortcuts inhibitor.
        super().__init__(autohide=False)
        self.host = host
        self.controls = ()
        keys = Gtk.EventControllerKey(propagation_phase=Gtk.PropagationPhase.CAPTURE)
        keys.connect("key-pressed", self.key_pressed)
        keys.connect("key-released", self.key_released)
        self.add_controller(keys)
        self.connect("map", self.focus_first)

    def focus_first(self, *_):
        self.host.pending_super = None
        if self.controls:
            self.controls[0].grab_focus()

    def key_pressed(self, _controller, keyval, keycode, modifiers):
        if keycode in self.host.control_keycodes:
            return True
        self.host.control_keycodes.add(keycode)
        if keyval == Gdk.KEY_Escape:
            self.popdown()
            return True
        if keyval not in (Gdk.KEY_Tab, Gdk.KEY_ISO_Left_Tab):
            return False
        if self.controls and not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK |
                                              Gdk.ModifierType.SUPER_MASK):
            focus = self.host.window.get_focus()
            backwards = keyval == Gdk.KEY_ISO_Left_Tab or bool(modifiers & Gdk.ModifierType.SHIFT_MASK)
            step = -1 if backwards else 1
            start = self.controls.index(focus) + step if focus in self.controls else (-1 if backwards else 0)
            self.host.window.set_focus_visible(True)
            self.controls[start % len(self.controls)].grab_focus()
        return True

    def key_released(self, controller, keyval, keycode, modifiers):
        if keycode in self.host.physical_keyboard.down:
            self.host.key_released(controller, keyval, keycode, modifiers)
        else:
            self.host.control_keycodes.discard(keycode)


class EditorLibrary(Gtk.Box):
    """Searchable navigation shared by the two document editors."""
    def __init__(self, heading, new_title, records, on_select):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=10)
        self.add_css_class("editor-library")
        self.on_select = on_select
        self.index = 0
        self.set_hexpand(False)
        self.set_size_request(255, -1)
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
        view = scroll(self.list, 160)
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


class KeyboardView(Gtk.Box):
    def __init__(self, rows, function_row=True, matebook_deck=(), *, monochrome=False):
        super().__init__(orientation=Gtk.Orientation.HORIZONTAL, spacing=5)
        self.add_css_class("keyboard")
        self.cells, self.aux_caps, self.aux_groups = {}, {}, {}
        self.function_row = function_row
        self.monochrome = monochrome
        self.matebook = bool(matebook_deck)
        if self.matebook:
            self.add_css_class("matebook-deck")
            grid = Gtk.Grid(column_homogeneous=True, row_homogeneous=True)
            grid.set_hexpand(True)
            self.append(grid)
            main_caps = {cap["key"]: cap for line in rows for cap in line}
            for position in matebook_deck:
                key, label = position["key"], position["label"]
                cap = main_caps.get(key, {"en": label, "ru": label})
                cell = text("", "cap")
                if len(key) > 1:
                    cell.add_css_class("special")
                if position["row"] == 0 or position.get("alias") or position["height"] == 2:
                    cell.add_css_class("small-legend")
                if position["height"] == 2:
                    cell.add_css_class("half-height")
                if cap.get("anchor"):
                    cell.add_css_class("anchor")
                cell.set_xalign(.5)
                cell.set_justify(Gtk.Justification.CENTER)
                cell.set_ellipsize(Pango.EllipsizeMode.END)
                grid.attach(cell, position["column"], position["row"], position["width"], position["height"])
                self.cells[key] = cell, cap
                if position["group"] == "pad":
                    self.aux_caps[key] = position
            return
        main = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=1)
        main.set_hexpand(True)
        self.append(main)
        functions = [{"key": k, "units": 1, "en": k, "ru": k} for k in
                     ("Esc", *[f"F{i}" for i in range(1, 13)], "Print")]
        def extra(key, label):
            return {"key": key, "units": 1.25, "en": label, "ru": label}
        for items in ([functions] if function_row else []) + list(rows):
            caps = []
            for cap in items:
                if not function_row and cap["key"] in ("Up", "Down", "Left", "Right"):
                    continue
                caps.append(cap)
                if cap["key"] == "RAlt":
                    if not function_row:
                        caps.append(extra("Menu", "Menu"))
            line = Gtk.Grid(column_homogeneous=True)
            units = sum(item["units"] for item in caps)
            start, used = 0, 0
            for item in caps:
                key = item["key"]
                special = len(key) > 1
                cell = text("", "cap")
                if special:
                    cell.add_css_class("special")
                if key in ("LSuper", "RSuper"):
                    cell.add_css_class("windows-key")
                if item.get("anchor"):
                    cell.add_css_class("anchor")
                cell.set_xalign(.5)
                cell.set_ellipsize(Pango.EllipsizeMode.END)
                used += item["units"]
                end = round(60 * used / units)
                line.attach(cell, start, 0, end - start, 1)
                start = end
                self.cells[key] = (cell, item)
            main.append(line)

    def prepare_auxiliary(self, caps):
        if self.matebook or not self.function_row or self.aux_caps:
            return
        for cap in caps:
            group = cap["group"]
            if group not in self.aux_groups:
                grid = Gtk.Grid(column_homogeneous=True, row_homogeneous=True, column_spacing=1, row_spacing=1)
                self.aux_groups[group] = grid
                self.append(grid)
            cell = text("", "cap", "special", "aux-cap")
            cell.set_xalign(.5)
            cell.set_size_request(30, -1)
            cell.set_ellipsize(Pango.EllipsizeMode.END)
            self.aux_groups[group].attach(cell, cap["column"], cap["row"], cap["width"], cap["height"])
            self.aux_caps[cap["key"]] = cap
            self.cells[cap["key"]] = (cell, {"en": cap["label"], "ru": cap["label"]})

    def paint(self, layout, keys=(), held=(), miss=None, finger_map=None, profile=None):
        finger_map = finger_map or {}
        profile = profile or {}
        matebook = profile.get("keyboardProfile") == "matebook-d16"
        if self.monochrome or profile.get("monochromeKeyboard"):
            self.add_css_class("monochrome")
        else:
            self.remove_css_class("monochrome")
        self.prepare_auxiliary(profile.get("keyboardAux", ()))
        held, targets = set(held), set(keys)
        activity = held | {miss}
        # On the MateBook the printed alternative for Home etc. is in the
        # number block. If a dedicated Home actually arrives it remains visible.
        nav = {"Home", "End", "PageUp", "PageDown", "Insert"}
        pad_aliases = {cap["key"]: cap.get("alias") for cap in self.aux_caps.values() if cap["group"] == "pad"}
        aliases = {pad: alias for pad, alias in pad_aliases.items() if matebook and alias in nav and alias in targets}
        visible = (targets - set(aliases.values())) | set(aliases) | activity
        for group, grid in self.aux_groups.items():
            grid.set_visible(any(k in self.aux_caps and self.aux_caps[k]["group"] == group for k in visible))
        for key, (cell, cap) in self.cells.items():
            if key == "Print":
                cell.set_visible(not matebook)
            same_key = ("F11", "Print") if key == "F11" and matebook else (key,)
            finger = next((finger_map[item] for item in (*same_key, aliases.get(key)) if item in finger_map),
                          cap.get("finger", ""))
            color_class = f"finger-{finger}" if isinstance(finger, int) and 0 <= finger <= 9 else "finger-unassigned"
            for style in cell.get_css_classes():
                if style.startswith("finger-") and style != color_class:
                    cell.remove_css_class(style)
            cell.add_css_class(color_class)
            language = "ru" if layout == "RU" else "en"
            caption = cap[language]
            if "LShift" in held or "RShift" in held:
                caption = cap.get(language + "Shift") or caption
            label = {"LSuper": "⊞", "RSuper": "⊞", "Space": "Пробел", "Print": "PrtSc",
                     "CapsLock": "Caps Lock"}.get(key, caption)
            if self.matebook and key in ("F11", "F12"):
                secondary = "PrtSc" if key == "F11" else "Ins"
                label = f"{key}\n{secondary}" if profile.get("fnMode") == "functions" else f"{secondary}\n{key}"
            alias = pad_aliases.get(key)
            if self.matebook and alias:
                short = {"PageUp": "PgUp", "PageDown": "PgDn", "Insert": "Ins", "Delete": "Del",
                         "Up": "↑", "Down": "↓", "Left": "←", "Right": "→"}.get(alias, alias)
                label += "\n" + short
            cell.set_label(label)
            if key in aliases:
                cell.set_tooltip_text(f"{key_label(key)} · {aliases[key]} на цифровом блоке")
            elif needs_fn(key, profile):
                cell.set_tooltip_text(physical_key_hint(key, profile) +
                                      (" · полноэкранный режим" if key == "F11" else ""))
            elif key == "Print" and profile.get("keyboardProfile") == "matebook-d16" and profile.get("fnMode") == "hotkeys":
                cell.set_tooltip_text("PrtSc · снимок экрана без Fn")
            else:
                cell.set_tooltip_text(key_label(key))
            for name, enabled in (("target", key in aliases or any(item in targets for item in same_key)),
                                  ("held", any(item in held for item in same_key)),
                                  ("miss", miss in same_key)):
                if enabled:
                    cell.add_css_class(name)
                else:
                    cell.remove_css_class(name)


class LessonGuide(Gtk.Box):
    def __init__(self, rows, function_row=True, *, monochrome=False):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=4)
        self.add_css_class("lesson-guide")
        self.rows, self.function_row = rows, function_row
        self.monochrome = monochrome
        self.board = KeyboardView(rows, function_row, monochrome=monochrome)
        self.board.add_css_class("key-deck")
        self.board.set_hexpand(False)
        self.board.set_valign(Gtk.Align.CENTER)
        self.hands = {side: HandView(side) for side in ("left", "right")}
        self.panel = row(24)
        self.panel.set_halign(Gtk.Align.CENTER)
        add(self.panel, self.hands["left"], self.board, self.hands["right"])
        self.label = text("", "dim", "finger-caption")
        self.label.set_ellipsize(Pango.EllipsizeMode.END)
        self.label.set_xalign(.5)
        self.append(self.panel)
        self.append(self.label)
        self.guide_width = 0
        self.compact = False
        self.show_keys = self.show_hands = True
        self.matebook_deck = ()
        self.reflow(1140)

    def set_paint_outline(self, enabled):
        if enabled:
            self.add_css_class("paint-outline")
        else:
            self.remove_css_class("paint-outline")
        for hand in self.hands.values():
            hand.queue_draw()

    def set_functions(self, show):
        if show == self.function_row and self.board.matebook == bool(self.matebook_deck):
            return
        self.function_row = show
        self.panel.remove(self.board)
        self.board = KeyboardView(self.rows, show, self.matebook_deck, monochrome=self.monochrome)
        self.board.add_css_class("key-deck")
        self.board.set_hexpand(False)
        self.board.set_valign(Gtk.Align.CENTER)
        self.panel.insert_child_after(self.board, self.hands["left"])
        width, self.guide_width = self.guide_width, 0
        self.reflow(width, self.compact)

    def reflow(self, width, compact=False):
        width = max(400 if compact else 606, width)
        if width == self.guide_width and compact == self.compact:
            return
        self.guide_width, self.compact = width, compact
        hand_width = (max(64, min(94, round(width * .123))) if compact
                      else max(88, min(158, round(width * .115))))
        gap = 8 if compact else 12 if width < 1040 else 22
        # Reserve space only for visible fingers; both aids may be enabled
        # independently and the keyboard keeps its familiar color mapping.
        side_room = 2 * (hand_width + gap) if self.show_hands else 0
        board_width = width - side_room - (12 if compact else 66)
        self.board.set_size_request(max(300 if compact else 390, min(790, board_width)), -1)
        self.panel.set_spacing(gap)
        for picture in self.hands.values():
            picture.set_size_request(hand_width, round(hand_width * 1.09))

    def paint(self, profile, layout, targets=(), held=(), miss=None, notes="", chosen=()):
        self.matebook_deck = profile.get("matebookDeck", ()) if profile.get("keyboardProfile") == "matebook-d16" else ()
        self.set_functions(self.function_row)
        if (self.show_keys, self.show_hands) != (profile["showKeys"], profile["showHands"]):
            self.show_keys, self.show_hands = profile["showKeys"], profile["showHands"]
            width, self.guide_width = self.guide_width, 0
            self.reflow(width, self.compact)
        self.board.paint(layout, targets, held, miss, targets if isinstance(targets, dict) else None, profile)
        self.board.set_visible(self.show_keys)
        for picture in self.hands.values():
            picture.set_visible(profile["showHands"])
            picture.highlight(chosen)
        self.label.set_label(notes)
        self.label.set_tooltip_text(notes or None)
        self.label.set_visible(bool(notes) and profile["showHands"])

        self.set_visible(profile["showKeys"] or profile["showHands"])


class TypingProgressView(Gtk.Box):
    BANDS = (("untested", "Нет данных"), ("low", "< 70%"), ("developing", "70–84%"),
             ("steady", "85–94%"), ("strong", "95–100%"))

    def __init__(self, profile, width):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=12)
        self.add_css_class("progress-card")
        self.set_halign(Gtk.Align.CENTER)
        self.profile = {**profile, "showKeys": True, "showHands": False}
        self.guide = LessonGuide(profile["keyboard"], function_row=False)
        self.guide.add_css_class("progress-guide")
        self.guide.paint(self.profile, "EN")
        self.guide.reflow(width)
        board = self.guide.board
        board.add_css_class("progress-keyboard")
        board.set_focusable(True)
        board.set_accessible_role(Gtk.AccessibleRole.GROUP)
        self.keys = board.cells
        self.details = text("", "progress-key-details", wrap=True)
        self.details.set_xalign(.5)
        self.details.set_justify(Gtk.Justification.CENTER)
        self.accuracy = {}
        self.selected = None
        for key, (cell, _) in self.keys.items():
            clicked = Gtk.GestureClick(button=1)
            clicked.connect("pressed", self.key_clicked, key)
            cell.add_controller(clicked)
        keyboard = Gtk.EventControllerKey()
        keyboard.connect("key-pressed", self.browse_keys)
        board.add_controller(keyboard)
        legend = row(15, "progress-legend")
        legend.set_halign(Gtk.Align.CENTER)
        for style, label in self.BANDS:
            marker = box(Gtk.Orientation.VERTICAL, 0, "progress-swatch", "accuracy-" + style)
            marker.set_valign(Gtk.Align.CENTER)
            legend.append(add(row(6), marker, text(label)))
        add(self, self.guide, self.details, legend)

    @classmethod
    def band(cls, percent):
        if percent is None:
            return cls.BANDS[0][0]
        return cls.BANDS[1 + sum(percent >= threshold for threshold in (70, 85, 95))][0]

    @staticmethod
    def percentage(record):
        attempts = record.get("attempts") or 0
        return record["correct"] * 100 // attempts if attempts else None

    def key_clicked(self, _gesture, _count, _x, _y, key):
        self.guide.board.grab_focus()
        self.select_key(key)

    def browse_keys(self, _controller, keyval, _keycode, modifiers):
        if modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK):
            return False
        if keyval not in (Gdk.KEY_Left, Gdk.KEY_Right, Gdk.KEY_Home, Gdk.KEY_End):
            return False
        names = [name for name, (cell, _) in self.keys.items() if cell.get_mapped()]
        if not names:
            return False
        if keyval == Gdk.KEY_Home:
            index = 0
        elif keyval == Gdk.KEY_End:
            index = len(names) - 1
        elif self.selected not in names:
            index = next((index for index, name in enumerate(names) if name in self.accuracy), 0)
        else:
            index = (names.index(self.selected) + (-1 if keyval == Gdk.KEY_Left else 1)) % len(names)
        self.select_key(names[index])
        return True

    def select_key(self, key):
        if self.selected in self.keys:
            self.keys[self.selected][0].remove_css_class("progress-key-selected")
        self.selected = key
        if key in self.keys:
            cell = self.keys[key][0]
            cell.add_css_class("progress-key-selected")
        if self.accuracy is None:
            self.details.set_label("Не удалось загрузить статистику. Выберите раскладку, чтобы повторить.")
        elif key in self.keys:
            self.details.set_label(self.keys[key][0].get_tooltip_text())
        else:
            self.details.set_label("Выберите клавишу, чтобы увидеть точность." if self.accuracy else
                                   "Точность появится после первых нажатий в разделе «Печать».")
        bind_name(self.guide.board, "Клавиатура · " + self.details.get_label())

    def paint(self, layout, accuracy):
        self.accuracy = accuracy
        self.guide.paint(self.profile, layout)
        for key, (cell, _) in self.keys.items():
            sample = accuracy.get(key, {}) if accuracy is not None else {}
            percent = self.percentage(sample)
            for name, _ in self.BANDS:
                cell.remove_css_class("accuracy-" + name)
            cell.add_css_class("accuracy-" + self.band(percent))
            detail = ("нет данных" if percent is None else
                      f"{percent}% · {sample['correct']} из {sample['attempts']} верно")
            caption = " ".join(cell.get_label().splitlines())
            label = f"{caption} · {detail}"
            cell.set_tooltip_text(label)
            bind_name(cell, label)
        self.select_key(self.selected)


class ReferenceCanvas(Gtk.Widget):
    """Snapshot authored Cairo vectors without a cairo GI callback dependency."""
    def __init__(self, draw, size):
        super().__init__()
        self.draw_vector, self.vector_size = draw, size
        self.cached_key = self.cached_texture = None
        self.set_can_target(False)

    def do_measure(self, _orientation, _constraint):
        return self.vector_size, self.vector_size, -1, -1

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        if not width or not height:
            return
        color = self.get_style_context().get_color().to_string()
        key = width, height, self.get_scale_factor(), color
        if key != self.cached_key:
            scale = key[2]
            surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, width * scale, height * scale)
            context = cairo.Context(surface)
            context.scale(scale, scale)
            self.draw_vector(self, context, width, height)
            surface.flush()
            fmt = (Gdk.MemoryFormat.B8G8R8A8_PREMULTIPLIED if sys.byteorder == "little"
                   else Gdk.MemoryFormat.A8R8G8B8_PREMULTIPLIED)
            self.cached_texture = Gdk.MemoryTexture.new(width * scale, height * scale, fmt,
                GLib.Bytes.new(bytes(surface.get_data())), surface.get_stride())
            self.cached_key = key
        snapshot.append_texture(self.cached_texture, Graphene.Rect().init(0, 0, width, height))


class ReferenceGlyph(ReferenceCanvas):
    """Small native vector glyph. Names and focus belong to the owning button."""
    def __init__(self, name, size):
        self.name = name
        super().__init__(self.draw, size)

    def draw(self, widget, cr, width, height):
        size = min(width, height)
        cr.translate((width - size) / 2, (height - size) / 2)
        cr.scale(size / 48, size / 48)
        cr.set_line_width(4.3)
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        cr.set_line_join(cairo.LINE_JOIN_ROUND)
        def rgb(red, green, blue):
            cr.set_source_rgb(red, green, blue)
        def polygon(*points):
            cr.move_to(*points[0])
            for point in points[1:]:
                cr.line_to(*point)
            cr.close_path()
            cr.fill()
        def line(*points):
            cr.move_to(*points[0])
            for point in points[1:]:
                cr.line_to(*point)
            cr.stroke()
        def circle(x, y, radius, solid=True):
            cr.arc(x, y, radius, 0, math.tau)
            cr.fill() if solid else cr.stroke()
        def rounded(x, y, w, h, r):
            cr.new_sub_path()
            for cx, cy, a in ((x+w-r, y+r, -90), (x+w-r, y+h-r, 0),
                              (x+r, y+h-r, 90), (x+r, y+r, 180)):
                cr.arc(cx, cy, r, math.radians(a), math.radians(a+90))
            cr.close_path()

        color = widget.get_style_context().get_color()
        cr.set_source_rgba(color.red, color.green, color.blue, color.alpha)
        name = self.name
        if name == "infinity":
            cr.move_to(24, 24)
            cr.curve_to(15, 9, 4, 11, 4, 24)
            cr.curve_to(4, 37, 15, 39, 24, 24)
            cr.curve_to(33, 9, 44, 11, 44, 24)
            cr.curve_to(44, 37, 33, 39, 24, 24)
            cr.stroke()
        elif name == "pause":
            for left in (13, 27):
                rounded(left, 9, 8, 30, 3)
                cr.fill()
        elif name == "windows":
            rgb(.44, .79, 1)
            for row in range(2):
                for col in range(2):
                    cr.rectangle(10 + col * 15, 10 + row * 15, 13, 13)
                    cr.fill()
        elif name == "ubuntu":
            rgb(1, .47, 0)
            cr.set_line_width(5)
            for angle in (23, 143, 263):
                cr.arc(24, 24, 12.4, math.radians(angle+12), math.radians(angle+106))
                cr.stroke()
                theta = math.radians(angle)
                circle(24+18*math.cos(theta), 24+18*math.sin(theta), 4)
        elif name == "chrome":
            for (r, g, b), begin, end in (((.93, .24, .14), 210, 335), ((.99, .75, .04), 335, 450),
                                          ((.01, .62, .27), 90, 210)):
                rgb(r,g,b)
                cr.move_to(24,24)
                cr.arc(24, 24, 24, math.radians(begin), math.radians(end))
                cr.close_path()
                cr.fill()
            rgb(.98,.99,1); circle(24,24,11.2)
            rgb(.15,.50,.94); circle(24,24,9.4)
        elif name == "code":
            rgb(0, .48, .83)
            polygon((3,13),(9,10),(34,29),(34,12),(42,6),(42,42),(34,39),(4,19))
            rgb(0, .65, .92)
            polygon((34,8),(43,4),(47,8),(47,39),(43,43),(34,39),(34,21),(9,36),(3,31))
            rgb(.15, .77, .97)
            polygon((43,4),(47,8),(47,39),(43,43))
        elif name == "terminal":
            rgb(.99,.97,1)
            line((7,11),(19,24),(7,37))
            line((24,36),(42,36))
        elif name == "browser-tab":
            rounded(5, 8, 38, 32, 4); cr.stroke()
            line((5, 19), (43, 19))
            line((12, 14), (22, 14))
        elif name == "desktop-window":
            rounded(5, 7, 38, 27, 4); cr.stroke()
            line((24, 34), (24, 41))
            line((14, 41), (34, 41))
        elif name == "terminal-window":
            rounded(5, 8, 38, 32, 4); cr.stroke()
            line((12, 17), (20, 24), (12, 31))
            line((26, 31), (35, 31))
        elif name == "workday":
            rgb(.42,1,.51)
            cr.set_line_width(4)
            rounded(6,16,36,25,4); cr.stroke()
            line((16,16),(16,11),(19,8),(29,8),(32,11),(32,16))
        elif name == "bars":
            for x, y in ((4,28),(19,17),(34,6)):
                cr.rectangle(x,y,9,42-y)
            cr.fill()
        elif name == "home":
            line((5,22),(24,6),(43,22),(38,22),(38,43),(29,43),(29,30),(19,30),(19,43),(10,43),(10,22),(5,22))
        elif name == "practice":
            circle(24,24,19,False); circle(24,24,11,False)
            line((24,24),(38,11),(41,5))
        elif name == "route":
            circle(10, 35, 4, False); circle(38, 10, 4, False)
            cr.move_to(14, 35); cr.line_to(29, 35); cr.curve_to(39, 35, 39, 23, 29, 23)
            cr.line_to(19, 23); cr.curve_to(9, 23, 9, 10, 19, 10); cr.line_to(33, 10); cr.stroke()
        elif name == "briefcase":
            rounded(5,15,38,26,5); cr.stroke()
            line((16,15),(16,9),(32,9),(32,15))
            line((6,24),(22,28),(26,28),(42,24))
        elif name == "brackets":
            line((15,14),(5,24),(15,34)); line((33,14),(43,24),(33,34)); line((28,8),(20,40))
        elif name == "book":
            cr.move_to(4,9); cr.curve_to(12,5,19,6,24,11); cr.curve_to(30,6,38,5,44,9)
            cr.line_to(44,40); cr.curve_to(36,36,29,36,24,41); cr.curve_to(19,36,11,36,4,40)
            cr.close_path(); cr.stroke()
            line((24,12),(24,40))
        elif name == "time":
            circle(24,27,14,False)
            line((24,26),(24,17))
            line((22,7),(26,7))
            line((24,8),(24,12))
        elif name == "dumbbell":
            line((3,24),(8,24))
            line((16,24),(32,24))
            line((40,24),(45,24))
            for left in (8, 32):
                rounded(left,13,8,22,2)
                cr.stroke()
        elif name == "count":
            rounded(4,10,40,28,4); cr.stroke()
            for y in (17,24,31):
                for x in (12,20,28,36):
                    circle(x,y,1.65)
        elif name == "hand":
            cr.set_line_width(3.4)
            cr.move_to(15,28); cr.line_to(15,13); cr.curve_to(15,8,21,8,21,13)
            cr.line_to(21,23); cr.line_to(21,8); cr.curve_to(21,3,27,3,27,8)
            cr.line_to(27,23); cr.line_to(27,10); cr.curve_to(27,5,33,5,33,10)
            cr.line_to(33,24); cr.line_to(33,15); cr.curve_to(33,10,39,10,39,15)
            cr.line_to(39,30); cr.curve_to(39,45,22,48,15,39); cr.line_to(7,29)
            cr.curve_to(3,23,8,20,12,24); cr.close_path(); cr.stroke()
        elif name == "mistake":
            circle(24,24,17,False)
            line((24,14),(24,25))
            circle(24,33,2)
        elif name == "speed":
            cr.arc(24,29,16,math.radians(146),math.radians(393)); cr.stroke()
            line((24,29),(33,21))
            for angle in (175,220,270,319):
                t=math.radians(angle)
                line((24+11*math.cos(t),29+11*math.sin(t)),(24+13*math.cos(t),29+13*math.sin(t)))
        elif name == "check":
            rgb(.36, 1., .46)
            line((8,25),(20,37),(41,14))
        elif name == "moon":
            cr.move_to(33,5); cr.curve_to(18,5,11,13,11,25); cr.curve_to(11,39,28,46,41,36)
            cr.curve_to(25,37,18,20,33,5); cr.close_path(); cr.fill()
        elif name == "sun":
            circle(24, 24, 8, False)
            for index in range(8):
                angle = math.tau * index / 8
                x, y = math.cos(angle), math.sin(angle)
                line((24 + 15 * x, 24 + 15 * y), (24 + 20 * x, 24 + 20 * y))


@dataclass(frozen=True)
class PracticeFocusLoss:
    layout: str
    saw_switch_chord: bool


class UpdateCard(Gtk.Box):
    def __init__(self, client, restart):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=8)
        self.add_css_class("studio-settings-card")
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
        self.action.set_visible(bool(action))
        self.recheck.set_visible(state == "error" and bool(target))
        if action:
            self.action.set_label(action)
        busy = state in ("checking", "downloading", "verifying", "installing")
        self.bar.set_visible(busy)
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

    def finish(self):
        if self.tick_id:
            self.remove_tick_callback(self.tick_id)
            self.tick_id = 0
        self.previous.set_visible(False)
        self.previous.set_paintable(None)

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
        app_id = APP_ID + ".DataclassesPreview" if os.environ.get("NABIRASHKA_COURSE_PREVIEW") == "1" else APP_ID
        super().__init__(application_id=app_id, flags=flags)
        self.smoke = smoke
        self.window_size = smoke_size or ((1508, 850) if smoke else (1140, 710))
        self.smoke_live = smoke_live
        self.smoke_failure = False
        self.engine = None
        self.effect_audio = {}
        self.previous_blip_us = 0
        self.lab = None
        self.check_process = None
        self.window = None
        self.workout = None
        self.result_kind = None
        self.state = None
        self.mode = "shortcuts"
        self.utility_return = "home"
        self.shortcut_preset = ""
        self.preset_capture = None
        self.group = "Терминал" if smoke else "Все группы"
        self.skill_id = "terminal-paste" if smoke else "edit-copy"
        self.recording = False
        self.pressed = set()
        self.control_keycodes = set()
        self.practice_pause_armed = None
        self.typing_recovery_keys = set()
        self.typing_recovery_armed = None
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
        self.dictionary_chooser = None
        self.guide = None
        self.paused = False
        self.typing_choice = None
        self.typing_section = None
        self.course_language = None
        self.progress_language = None
        self.typing_exam_light = False
        self.theme_crossfade = None
        self.typing_origin = None
        self.restoring_mode_options = False
        self.updater = app_update.UpdateClient(app_update.package_version(), GLib.idle_add, self.refresh_update) if updates else None
        self.update_card = None
        self.restart_entry = None
        self.course_view = None

    def do_activate(self):
        if self.window:
            self.window.present()
            return
        self.engine = Engine(bool(self.smoke))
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
        self.window.set_size_request(960, 600)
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
        self.window.set_child(self.theme_crossfade)
        self.navigate("shortcuts" if self.smoke else "home")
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
    NAV_SHORTCUTS = {"0": "home", "1": "home", "2": "typing", "3": "editor", "6": "shortcut-presets"}
    RETIRED_TYPING_MODES = {"Hotkeys", "SystemHotkeys", "WordsDigitsHotkeys"}
    def build_header(self):
        handle = Gtk.WindowHandle()
        bar = row(4, "reference-header")
        handle.set_child(bar)
        brand = Gtk.MenuButton()
        brand.add_css_class("reference-brand")
        brand.set_child(add(row(3), text("› NABIRASHKA_", "reference-wordmark"), text("▾")))
        bind_name(brand, "Nabirashka · Разделы")
        brand.set_tooltip_text("Открыть разделы Nabirashka")
        brand.set_valign(Gtk.Align.CENTER)
        bar.append(brand)
        self.navigation_menu = brand
        popup = ControlPopover(self)
        popup.add_css_class("studio-utility-popover")
        items = box(gap=3)
        self.navigation = {}
        for page, glyph, title, key in (
            ("home", "practice", "Live", "1"), ("typing", "book", "Печать", "2"),
            ("shortcuts", "count", "Горячие клавиши", "6"), ("progress", "route", "Прогресс", ""),
        ):
            def open_section(dest=self.NAV_SHORTCUTS.get(key, page)):
                popup.popdown()
                self.navigate(dest)
            nav = button("", open_section, "reference-nav", "studio-utility-item")
            nav.set_child(add(row(9), ReferenceGlyph(glyph, 17), expand(text(title))))
            bind_name(nav, title)
            if key:
                nav.set_tooltip_text("Alt+" + key)
            items.append(nav)
            self.navigation[page] = nav
        items.append(Gtk.Separator(orientation=Gtk.Orientation.HORIZONTAL))
        self.utility_actions = {}
        for title, target, shortcut in (("Настройки", "settings", ""),
                                        ("Редактор упражнений", "editor", "Alt+3"),
                                        ("Обучение Python", "dataclasses-course", "")):
            def open_page(page=target):
                popup.popdown()
                self.navigate(page)
            action = button("", open_page, "studio-utility-item")
            action.set_child(text(title))
            bind_name(action, title)
            if shortcut:
                action.set_tooltip_text(shortcut)
            items.append(action)
            self.utility_actions[target] = action
        items.append(Gtk.Separator(orientation=Gtk.Orientation.HORIZONTAL))
        menu_update = button("", lambda: self.open_menu_updates(popup), "studio-utility-item")
        update_icon = Gtk.Image.new_from_icon_name("view-refresh-symbolic")
        update_icon.set_pixel_size(17)
        menu_update.set_child(add(row(9), expand(text("Обновления")), update_icon))
        bind_name(menu_update, "Обновления")
        items.append(menu_update)
        self.utility_actions["updates"] = menu_update
        self.menu_version = text(f"Версия {app_update.package_version()}", "studio-menu-version")
        revision = os.environ.get("NABIRASHKA_BUILD_SHA")
        if not revision:
            stamp = ROOT / "BUILD_SHA"
            if stamp.is_file():
                revision = stamp.read_text(encoding="utf-8").strip()
        if revision:
            self.menu_version.set_tooltip_text(revision)
        items.append(self.menu_version)
        self.refresh_menu_update()
        popup.set_child(items)
        popup.controls = (*self.navigation.values(), *self.utility_actions.values())
        popup.connect("closed", self.restore_workout_focus)
        brand.set_popover(popup)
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
        for caption, name, action in (("−", "Свернуть", self.window.minimize), ("□", "Развернуть", maximize),
                                      ("×", "Закрыть", self.window.close)):
            control = button(caption, action)
            bind_name(control, name)
            control.set_tooltip_text(name)
            controls.append(control)
        bar.append(controls)
        self.reference_title_handle = handle
        self.reference_home_header = bar
        self.window.set_titlebar(handle)

    def set_lesson_header(self, active=False):
        self.window.set_size_request(*((606, 455) if active else (960, 600)))
        self.reference_title_handle.set_visible(not active)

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
        if self.workout and not self.paused and self.window.is_active():
            (self.typing_hero if self.workout == "typing" else self.hero).grab_focus()

    def lab_desktop_profile(self):
        return "windows" if self.library.get("desktopProfile") == "windows" else "ubuntu"

    def return_live_catalog(self, module=None):
        self.navigate("circle" if self.lab and self.lab.route_kind == "circle" else "home")

    def open_reference_module(self, module, launch=None):
        if self.workout or self.lab and self.lab.active or not self.ensure_menu_engine():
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
            self.page.append(add(box(Gtk.Orientation.VERTICAL, 5, "studio-settings-card"),
                                 text(f"Nabirashka {app_update.package_version()}", "journey-name"),
                                 text("Проверка обновлений отключена.", "journey-caption")))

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
        back = button("‹ Назад", lambda: self.navigate(self.utility_return), "reference-quiet")
        self.page.append(catalog_heading("Настройки", back=back))
        if self.updater:
            self.update_card = UpdateCard(self.updater, self.restart_updated)
            self.page.append(self.update_card)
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
                ("keyboardProfile", "Модель экранной клавиатуры", ("HUAWEI MateBook D 16", "Стандартная"), ("matebook-d16", "standard")),
                ("fnMode", "Верхний ряд F1–F12", ("Мультимедиа без Fn", "F1–F12 без Fn"), ("hotkeys", "functions")),
                ("monochromeKeyboard", "Цвет клавиатуры", ("Цветные зоны", "Только нужные клавиши"), (False, True))):
            picker = bind_name(dropdown(labels), label)
            hardware_pickers[key] = picker
            picker.set_selected(int(self.library.get(key) == values[1]))
            def update(widget, _, name=key, variants=values):
                selected = widget.get_selected()
                if selected < len(variants) and variants[selected] != self.library.get(name):
                    changed = self.call("settings", **{name: variants[selected]})
                    if changed and not self.engine.storage_error:
                        self.library = changed
                    else:
                        widget.set_selected(int(self.library.get(name) == variants[1]))
                    hardware_pickers["fnMode"].set_sensitive(self.library.get("keyboardProfile") == "matebook-d16")
            picker.connect("notify::selected", update)
            hardware.append(add(box(gap=4), text(label, "journey-caption"), picker))
        hardware_pickers["fnMode"].set_sensitive(self.library.get("keyboardProfile") == "matebook-d16")
        self.page.append(columns(hardware, aids))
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
            self.page.append(hotkeys)
        effects = section("Оформление и эффекты", "moon", "settings-rose")
        options = box(gap=8)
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
        self.page.append(effects)
        self.dictionary_settings = button("Словари", lambda: self.navigate("components"), "reference-quiet")
        bind_name(self.dictionary_settings, "Словари для работы над ошибками")
        self.page.append(add(box(gap=0), self.dictionary_settings))
        diagnostics = Gtk.Expander(label="Диагностика")
        check_status = text("", "reference-config-caption", wrap=True)
        check = button("Запустить автопроверку", lambda: self.run_checks(check, check_status), "reference-quiet")
        check.set_halign(Gtk.Align.START)
        expander_content(diagnostics, add(box(gap=6), check, check_status))
        diagnostics.add_css_class("settings-diagnostics")
        self.page.append(add(box(Gtk.Orientation.VERTICAL, 0, "studio-settings-card"), diagnostics))
        back.grab_focus()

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

    def pause_animation_control(self, stage):
        def update(widget):
            state = "включена" if self.library.get("typingSideAnimation", True) else "выключена"
            widget.set_label("Анимация по краям " + state)

        def toggle():
            updated = self.call("settings", typingSideAnimation=not self.library.get("typingSideAnimation", True))
            if updated and not self.engine.storage_error:
                self.library = updated
                if not self.side_animation_enabled():
                    stage.stop_scene_motion()
            update(control)

        control = button("Анимация по краям", toggle, "reference-quiet")
        control.connect("map", update)
        return control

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
        menu.set_icon_name("preferences-system-symbolic")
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

    def build_home(self):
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
        catalog = self.call("lab-catalog") or {}
        classes = catalog.get("classes", ())
        recorded = {item["id"]: item["title"] for item in catalog.get("recordedMissions", ())}
        commands = Gtk.CenterBox()
        commands.set_center_widget(catalog_heading("Практика без мыши"))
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
            tile.set_tooltip_text(f'{course["description"]}. Открыть практику')
            tally, total = self.module_progress(course, skills)
            fraction = tally / total if total else 0
            bind_name(tile, f"{title}. Освоено сочетаний {tally} из {total}. Открыть практику.")
            detail = text(course["description"], wrap=True)
            detail.set_lines(2)
            detail.set_ellipsize(Pango.EllipsizeMode.END)
            meter = ArcadeMeter()
            meter.set_valign(Gtk.Align.CENTER)
            meter.update(fraction, index % 3)
            status = row(8)
            add(status, expand(meter), text(f"{tally} из {total}" if tally else "Освоить сочетания", "training-card-label"))
            tile.set_child(self.card_face(title, detail, self.card_glyph(module, large=True), status))
            self.home_cards[module] = tile
            card_group = Gtk.Overlay(child=tile)
            settings = self.configure_live_card(module, title, available_missions, exams, recorded)
            settings.add_css_class("live-card-settings")
            settings.set_halign(Gtk.Align.END)
            settings.set_valign(Gtk.Align.START)
            card_group.add_overlay(settings)
            column, line = index % 3, index // 3
            modules.attach(card_group, column, line, 1, 1)
        if classes:
            circle = button("Мой круг", lambda: self.navigate("circle"), "reference-card", "training-card")
            circle.set_child(self.card_face("Мой круг", text("Чередуйте задания из выбранных сред.", wrap=True),
                                            self.card_glyph("infinity", large=True)))
            bind_name(circle, "Мой круг")
            self.circle_card = circle
            modules.attach(circle, len(classes) % 3, len(classes) // 3, 1, 1)
        modules.set_vexpand(False)
        board.append(modules)
        self.course_entry = button("Обучение Python · От словаря к dataclass",
                                   lambda: self.navigate("dataclasses-course"), "reference-quiet")
        self.course_entry.set_halign(Gtk.Align.CENTER)
        self.course_entry.set_tooltip_text("Экспериментальный курс: теория и задачи с проверкой Python")
        board.append(self.course_entry)
        scene.set_child(board)
        self.body.append(expand(scroll(scene), True))

    def run_checks(self, control, status):
        if self.check_process:
            status.set_label("Автопроверка уже выполняется.")
            return
        data = Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local/share")
        output = data / "TouchTypingStudio/checks" / datetime.now().strftime("%Y%m%d-%H%M%S")
        runner = ROOT / "check.sh"
        try:
            self.check_process = Gio.Subprocess.new([str(runner), "--timed", "--output", str(output)],
                                                   Gio.SubprocessFlags.STDOUT_SILENCE | Gio.SubprocessFlags.STDERR_SILENCE)
        except GLib.Error as error:
            status.set_label(str(error))
            return
        control.set_sensitive(False)
        status.set_label("Автопроверка выполняется в отдельном сеансе. Полный прогон занимает около четырёх минут.")
        def completed(process, response):
            try:
                success = process.wait_check_finish(response)
            except GLib.Error:
                success = False
            self.check_process = None
            control.set_sensitive(True)
            status.set_label(("Проверки пройдены. " if success else "Обнаружен сбой. ") + "Отчёт " + str(output / "report.json"))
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
            self.engine = Engine(bool(self.smoke))
            old.close()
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
            self.message(f"Не удалось запустить учебный движок: {exc}")
            return False

    def call(self, operation, **payload):
        try:
            if operation in ("typing-start", "typing-review-start"):
                payload["pauseOnError"] = True
            if operation in ("inspect", "shortcut-start", "shortcut-review-start", "lab-start", "typing-start", "typing-review-start"):
                payload["physicalHands"] = True
            if operation in ("configure", "inspect", "shortcut-start", "shortcut-review-start", "lab-start", "typing-start",
                             "typing-review-start") or operation in ("lab-key", "typing-physical") and payload.get("key") == "RAlt":
                payload["rightAltMode"] = self.physical_keyboard.right_alt_mode()
            result = self.engine.call(operation, **payload)
            if self.engine.storage_error:
                self.message(self.engine.storage_error)
            return result
        except EngineError as exc:
            self.message(str(exc))
            return None

    def refresh(self):
        forward, backward = self.sources.bindings()
        result = self.call("configure", layout=self.layout, forward=forward, backward=backward,
                           dock=self.sources.dock(), desktopBindings=self.sources.desktop_bindings(), freshAttempts=True)
        if result:
            self.library = result
        return result is not None

    def practice_page(self, kind):
        if kind == "shortcuts" and self.shortcut_preset:
            return "shortcut-presets"
        return kind

    def navigate(self, page, manual=True, *, keep_typing_capture=False, circle=False, lab_profile=None,
                 command_editor=None, preset_edit="", editor_section="shortcut", preset_draft=None):
        self.end_preset_capture()
        if not self.workout and self.theme_crossfade:
            self.theme_crossfade.finish()
        if page in ("home", "typing", "shortcuts", "shortcut-presets", "circle", "progress"):
            self.utility_return = page
        self.focus_loss = self.pending_super = self.layout_chord_source = self.shortcut_layout_prefix = None
        if not keep_typing_capture:
            self.release_system_typing_capture()
        if self.lab:
            if self.lab.active:
                self.lab.leave()
            self.lab = None
        if self.workout:
            self.stop(show_result=False)
        self.shortcut_preset = ""
        self.set_lesson_header()
        self.recording = False
        self.result_kind = None
        self.mode = page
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
        self.refresh()
        active_nav = ("shortcuts" if command_editor is not None or page.startswith("shortcut-preset")
                      else "home" if page in ("lab", "circle") else page)
        for name, nav in self.navigation.items():
            if name == active_nav:
                nav.add_css_class("active")
            else:
                nav.remove_css_class("active")
        if self.course_view is not None:
            self.course_view.flush_save()
            self.course_view = None
        clear(self.body)
        if page != "typing":
            self.apply_reference_theme()
        if page == "dataclasses-course":
            # Keep GTK and data for the experimental mode out of other paths.
            from course_view import DataclassesCourse, install_course_styles
            if not getattr(self, "course_styles_installed", False):
                install_course_styles()
                self.course_styles_installed = True
            self.window.set_size_request(640, 480)
            self.course_view = DataclassesCourse(lambda: self.navigate("home"))
            self.body.append(expand(self.course_view, True))
            return
        if page == "lab":
            self.lab = LabPage(self, circle=circle, desktop_profile=lab_profile)
            self.body.append(expand(self.lab, True))
            return
        if page == "home":
            self.build_home()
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
            self.practice_side_animation = self.pause_animation_control(effects)
            self.practice_pause_layer.append(pause_panel(self.practice_resume, "в каталог",
                                                         self.practice_restart, self.practice_finish,
                                                         footer=self.practice_side_animation))
            self.practice_pause_layer.set_visible(False)
            self.typing_recovery_view = TypingRecoveryView(self.resume_typing_recovery) if page == "typing" else None
            if self.typing_recovery_view is not None:
                layout.add_overlay(self.typing_recovery_view)
            layout.add_overlay(self.practice_pause_layer)
            if page == "typing":
                self.typing_duration_layer = box(Gtk.Orientation.VERTICAL, 0, "practice-pause-layer")
                self.typing_duration_layer.set_visible(False)
                layout.add_overlay(self.typing_duration_layer)
        self.body.append(expand(layout, True))
        getattr(self, "build_" + page.replace("-", "_"))()
        if page == "shortcuts":
            self.start_button.grab_focus()
        elif page == "typing":
            focused = self.typing_rows.get(self.typing_choice)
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
        option = Gtk.CheckButton(label="Экзамен")
        option.set_tooltip_text("Подсказка после трёх ошибок на шаге. Третья подсказка завершает экзамен.")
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
        heading = catalog_heading("Горячие клавиши", self.command_section_tabs("shortcut-presets"))
        self.page.append(heading)
        new_preset = button("＋ Новый набор", lambda: self.navigate("shortcut-preset-editor"), "reference-quiet")
        new_preset.set_halign(Gtk.Align.CENTER)
        self.page.append(new_preset)
        catalog = self.call("shortcut-presets") if self.ensure_menu_engine() else None
        if catalog is None:
            self.page.append(button("Загрузить наборы", lambda: self.navigate("shortcut-presets"), "reference-quiet"))
            return
        grid = catalog_grid()
        for index, preset in enumerate(catalog["presets"]):
            count = preset["count"]
            keys = [item["keys"] for item in preset["items"] if item["available"] and item["keys"]]
            preview = row(5, "preset-keycaps")
            preview.set_halign(Gtk.Align.CENTER)
            preview.set_valign(Gtk.Align.CENTER)
            preview.set_vexpand(True)
            if keys:
                first = keys[0].split(" → ", 1)[0].split("+")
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
            title.set_ellipsize(Pango.EllipsizeMode.END)
            icon = SHORTCUT_PRESET_GLYPHS.get(preset["id"])
            initials = "".join(word[0].upper() for word in preset["title"].split()[:2])
            glyph = self.card_glyph(icon or "practice", specimen="" if icon else initials)
            heading = add(row(9), glyph, expand(title), edit)
            record = preset.get("record") or {}
            accuracy = f'{record["accuracy"]:.1f}'.rstrip("0").rstrip(".").replace(".", ",") + "%" if record else "—"
            elapsed = self.clock_text(record["seconds"]) if record else "—"
            accuracy_label, elapsed_label = text(accuracy, "typing-record-value"), text(elapsed, "typing-record-time")
            bind_name(accuracy_label, "Точность " + accuracy)
            bind_name(elapsed_label, "Время " + elapsed)
            metrics = add(row(5, "course-best"), ReferenceGlyph("practice", 14), accuracy_label,
                          Gtk.Separator(orientation=Gtk.Orientation.VERTICAL), ReferenceGlyph("time", 14), elapsed_label)
            metrics.set_halign(Gtk.Align.CENTER)
            metrics.set_tooltip_text("Точность и время лучшей завершённой тренировки")
            body = add(box(gap=10), heading, preview, metrics, start)
            description = preset.get("description")
            if description:
                body.set_tooltip_text(description)
            body.add_css_class("preset-card")
            body.add_css_class("training-card")
            body.add_css_class("shortcut-set-card")
            grid.attach(body, index % 3, index // 3, 1, 1)
            self.preset_cards[preset["id"]] = (start, edit)
        self.page.append(grid)
        first_start = next((start for start, _ in self.preset_cards.values() if start.get_sensitive()), None)
        if first_start:
            first_start.grab_focus()

    def build_shortcut_preset_editor(self):
        self.page.add_css_class("preset-page")
        back = button("← К наборам", lambda: self.navigate("shortcut-presets"), "reference-quiet")
        self.page.append(catalog_heading("Настройка набора" if self.preset_edit else "Новый набор", back))
        catalog = self.call("shortcut-presets") if self.ensure_menu_engine() else None
        if catalog is None:
            return
        preset = next((entry for entry in catalog["presets"] if entry["id"] == self.preset_edit), None)
        if self.preset_edit and preset is None:
            self.page.append(text("Этот набор был удалён.", "muted"))
            return
        original = {item["id"]: item for item in preset["items"]} if preset else {}
        title, self.preset_items, recorded, custom_titles = self.preset_draft or (
            preset["title"] if preset else "", {item_id: item["weight"] for item_id, item in original.items()}, {},
            {item_id: item["customTitle"] for item_id, item in original.items() if item.get("customTitle")})
        skills = {entry["skill"]["id"]: entry["skill"] for entry in self.visible_skills()}
        skills.update((item_id, dict(item, title=chord_label(item["keys"]), group="Записанные сочетания"))
                      for item_id, item in recorded.items())
        self.preset_title = bind_name(Gtk.Entry(), "Название набора")
        self.preset_title.set_max_length(80)
        self.preset_title.set_placeholder_text("Например, Навигация по коду")
        self.preset_title.set_text(title)
        builtin = bool(preset and preset["builtin"])
        self.preset_title.set_editable(not builtin)
        actions = row(8)
        save = button("Сохранить набор", lambda: apply(
            "shortcut-preset-save", title=self.preset_title.get_text(), frequencyLevels=len(SHORTCUT_FREQUENCIES),
            items=[{"id": item_id, "weight": weight, "customTitle": custom_titles.get(item_id)}
                   for item_id, weight in self.preset_items.items()],
            recorded=[recorded[item_id] for item_id in self.preset_items if item_id in recorded]), "reference-primary")
        self.preset_save = save
        self.preset_title.connect("changed", lambda *_: save.set_sensitive(bool(self.preset_title.get_text().strip())))
        save.set_sensitive(bool(self.preset_title.get_text().strip()))
        footer = add(box(gap=6), save, actions)
        actions.set_halign(Gtk.Align.CENTER)
        save.set_halign(Gtk.Align.CENTER)
        self.page.append(add(row(12), text("Название", "journey-caption"), expand(self.preset_title)))

        def apply(operation, **payload):
            if not self.ensure_menu_engine():
                return
            response = self.call(operation, id=self.preset_edit, **payload)
            if response is not None and not self.engine.storage_error:
                selected_id = response.get("selectedId") or self.preset_edit
                self.navigate("shortcut-presets")
                if selected_id in self.preset_cards:
                    self.preset_cards[selected_id][0].grab_focus()

        if builtin and preset["modified"]:
            actions.append(button("Сбросить", lambda: self.confirm_action("Восстановить исходный состав и частоту?",
                           "Восстановить", lambda: apply("shortcut-preset-reset")), "reference-quiet"))
        elif preset and not builtin:
            actions.append(button("Удалить набор", lambda: self.confirm_action("Удалить этот набор?",
                           "Удалить", lambda: apply("shortcut-preset-delete")), "reference-quiet"))

        self.preset_search = bind_name(Gtk.SearchEntry(), "Поиск команды для добавления")
        self.preset_search.set_property("placeholder-text", "Название или сочетание")
        self.preset_members = box(gap=4)
        self.preset_choices = box(gap=4)
        for area in (self.preset_members, self.preset_choices):
            area.set_valign(Gtk.Align.START)
        member_scroll, choice_scroll = (expand(scroll(area, 205), True) for area in (self.preset_members, self.preset_choices))
        for scroller in (member_scroll, choice_scroll):
            scroller.set_overlay_scrolling(False)
        selected_heading = text("", "journey-name")
        create = button("Создать сочетание", lambda: self.navigate(
            "editor", command_editor="", preset_edit=self.preset_edit,
            preset_draft=(self.preset_title.get_text(), self.preset_items, recorded, custom_titles)), "reference-quiet")
        capture_note = text("", "journey-caption", wrap=True)
        capture_note.set_visible(False)

        action_name = bind_name(Gtk.Entry(), "Название действия в этом наборе")
        action_name.set_max_length(80)
        action_name.set_placeholder_text("Название действия (необязательно)")
        action_keys = text("", "journey-caption")
        action_field = add(box(gap=4), action_keys, action_name)
        member_labels = {}
        selected = next(iter(self.preset_items), None)
        loading_action = False

        def skill_for(item_id):
            return original.get(item_id) or skills.get(item_id) or {"title": item_id, "available": False}

        def action_title(skill):
            title, keys = skill["title"], skill.get("keys", "")
            return "" if title in (keys, chord_label(keys)) else title

        def member_title(item_id, skill):
            return custom_titles.get(item_id) or action_title(skill) or chord_label(skill.get("keys", ""))

        def select_action(item_id, focus=False):
            nonlocal selected, loading_action
            selected = item_id
            action_field.set_visible(item_id is not None)
            if item_id is None:
                return
            skill = skill_for(item_id)
            action_keys.set_label(chord_label(skill.get("keys", "")))
            loading_action = True
            action_name.set_text(custom_titles.get(item_id) or action_title(skill))
            loading_action = False
            if focus:
                action_name.grab_focus()

        def rename_action(entry):
            if loading_action or selected is None:
                return
            skill = skill_for(selected)
            value = entry.get_text().strip()
            if value and value != action_title(skill):
                custom_titles[selected] = value
            else:
                custom_titles.pop(selected, None)
            label, detail = member_labels[selected]
            caption = member_title(selected, skill)
            label.set_label(caption)
            label.set_tooltip_text(caption)
            detail.set_visible(detail.get_label() != caption)

        action_name.connect("changed", rename_action)

        def capture_stopped():
            capture.set_label("Записать с клавиатуры")
            capture.set_sensitive(len(self.preset_items) < 60)
            if capture_note.get_label().startswith("Нажимайте"):
                capture_note.set_visible(False)
            else:
                capture_note.set_label(capture_note.get_label().removesuffix(" Можно записать следующее."))

        def record_chord(keys):
            if not self.ensure_menu_engine():
                return
            if None in keys:
                capture_note.set_label("Клавиша не распознана. Попробуйте ещё раз или откройте редактор сочетаний.")
                return
            response = self.call("shortcut-preset-inspect", keys="+".join(keys), preset=self.preset_edit,
                                 title=self.preset_title.get_text())
            if not response:
                capture_note.set_label("Отпускайте все клавиши после каждого сочетания и попробуйте ещё раз.")
                return
            canonical = response["keys"]
            present = next((item_id for item_id in self.preset_items if skill_for(item_id).get("keys") == canonical), None)
            if present is not None:
                capture_note.set_label(chord_label(canonical) + " уже есть в наборе.")
                select_action(present)
                return
            item_id = response["id"]
            if not item_id:
                item_id = "recorded/" + uuid4().hex
                recorded[item_id] = {"id": item_id, "keys": canonical}
                skills[item_id] = dict(recorded[item_id], title=chord_label(canonical), group="Записанные сочетания")
                if response["title"]:
                    custom_titles[item_id] = response["title"]
            self.preset_items[item_id] = 1
            capture_note.set_label("Добавлено «" + chord_label(canonical) + "». Можно записать следующее.")
            fill_members()
            fill_choices()
            select_action(item_id)
            if len(self.preset_items) == 60:
                self.end_preset_capture()
                capture_note.set_label("В наборе уже 60 команд.")

        def toggle_capture():
            if self.preset_capture:
                self.end_preset_capture()
                return
            self.physical_keyboard.clear()
            self.preset_capture = (set(), [], record_chord, capture_stopped)
            capture.set_label("Готово")
            capture_note.set_label("Нажимайте сочетания по очереди, отпуская все клавиши. Esc — закончить.")
            capture_note.set_visible(True)
            capture.grab_focus()

        capture = button("Записать с клавиатуры", toggle_capture, "reference-primary")
        capture.connect("notify::has-focus", lambda widget, *_: None if widget.has_focus() else self.end_preset_capture())
        record_actions = add(row(7), expand(capture), expand(create))
        record_actions.set_homogeneous(True)
        sidebar = add(box(gap=8), text("Добавить команды", "journey-name"),
                      record_actions, capture_note, action_field, self.preset_search, choice_scroll, footer)
        frequency_heading = text("Частота", "journey-caption")
        frequency_heading.set_xalign(.5)
        frequency_heading.set_tooltip_text("  ·  ".join(f"{i} — {label}" for i, label in enumerate(SHORTCUT_FREQUENCIES, 1)))
        frequency_column = Gtk.SizeGroup(mode=Gtk.SizeGroupMode.HORIZONTAL)
        frequency_column.add_widget(frequency_heading)
        remove_spacer = Gtk.Box()
        remove_spacer.add_css_class("preset-remove-spacer")
        member_heading = add(row(8), expand(selected_heading), frequency_heading, remove_spacer)
        member_heading.set_margin_end(8)
        members = add(box(gap=8), member_heading, member_scroll)
        for panel in (members, sidebar):
            panel.add_css_class("preset-card")
            panel.set_size_request(300, -1)
        self.page.append(expand(add(row(12), expand(members), expand(sidebar)), True))
        self.page.set_vexpand(True)

        def fill_choices(*from_search):
            clear(self.preset_choices)
            query = self.normalize_shortcut_query(self.preset_search.get_text())
            create.set_sensitive(len(self.preset_items) < 60)
            capture.set_sensitive(bool(self.preset_capture) or len(self.preset_items) < 60)
            groups = {}
            for item_id, skill in skills.items():
                if query in self.normalize_shortcut_query(" ".join((skill["title"], skill["keys"], skill["group"]))):
                    groups.setdefault(skill["group"], []).append((item_id, skill))
            for group in shortcut_group_order(groups):
                heading = text(group, "preset-choice-heading")
                heading.set_ellipsize(Pango.EllipsizeMode.END)
                self.preset_choices.append(heading)
                for item_id, skill in groups[group]:
                    chosen = item_id in self.preset_items
                    action = button("✓" if chosen else "＋", lambda i=item_id: add_member(i), "reference-quiet")
                    action.set_sensitive(not chosen and len(self.preset_items) < 60)
                    bind_name(action, "Добавить «" + skill["title"] + "»")
                    self.preset_choices.append(item_line(skill, action))
            if not groups:
                self.preset_choices.append(text("Совпадений нет", "journey-caption"))
            if from_search:
                choice_scroll.get_vadjustment().set_value(0)

        def item_line(skill, *actions, member_id=None):
            caption = skill["title"] if member_id is None else member_title(member_id, skill)
            name = text(caption, "command-name")
            name.set_ellipsize(Pango.EllipsizeMode.END)
            name.set_tooltip_text(caption)
            binding = chord_label(skill.get("keys", "")) or "Ввод текста"
            if not skill.get("available", True):
                binding += "  ·  Сейчас недоступно"
            details = add(box(gap=2), name)
            subtitle = text(binding, "preset-keys")
            subtitle.set_ellipsize(Pango.EllipsizeMode.END)
            subtitle.set_visible(binding != caption)
            details.append(subtitle)
            if member_id is not None:
                member_labels[member_id] = (name, subtitle)
                edit = button("", lambda: select_action(member_id, focus=True), "reference-quiet")
                edit.set_child(Gtk.Image.new_from_icon_name("document-edit-symbolic"))
                edit.set_tooltip_text("Изменить название действия")
                bind_name(edit, "Изменить название «" + caption + "»")
                return add(row(8, "preset-command"), expand(details), edit, *actions)
            return add(row(8, "preset-command"), expand(details), *actions)

        def add_member(item_id):
            if len(self.preset_items) >= 60:
                return
            self.preset_items[item_id] = 1
            fill_members()
            fill_choices()
            select_action(item_id)
            self.preset_search.grab_focus()

        def remove_member(item_id):
            del self.preset_items[item_id]
            custom_titles.pop(item_id, None)
            fill_members()
            fill_choices()
            if selected == item_id:
                select_action(next(iter(self.preset_items), None))
            self.preset_search.grab_focus()

        def fill_members():
            clear(self.preset_members)
            member_labels.clear()
            selected_heading.set_label(f"Состав набора · {len(self.preset_items)}")
            frequency_heading.set_visible(bool(self.preset_items))
            for item_id, weight in self.preset_items.items():
                skill = skill_for(item_id)
                spin = Gtk.SpinButton.new_with_range(1, len(SHORTCUT_FREQUENCIES), 1)
                spin.set_numeric(True)
                spin.set_alignment(.5)
                spin.set_width_chars(2)
                spin.set_max_width_chars(2)
                spin.set_valign(Gtk.Align.CENTER)
                spin.add_css_class("preset-frequency")
                spin.set_value(weight)

                def set_frequency(control, i=item_id, title=skill["title"]):
                    value = control.get_value_as_int()
                    self.preset_items[i] = value
                    frequency = SHORTCUT_FREQUENCIES[value - 1]
                    control.set_tooltip_text(f"{value} · {frequency}")
                    bind_name(control, f"Частота для «{title}». {frequency}")

                set_frequency(spin)
                spin.connect("value-changed", set_frequency)
                frequency_column.add_widget(spin)
                remove = button("", lambda i=item_id: remove_member(i), "preset-member-remove")
                cross = Gtk.Image.new_from_icon_name("window-close-symbolic")
                cross.set_pixel_size(12)
                remove.set_child(cross)
                remove.set_halign(Gtk.Align.CENTER)
                remove.set_valign(Gtk.Align.CENTER)
                bind_name(remove, "Убрать «" + skill["title"] + "» из набора")
                self.preset_members.append(item_line(skill, spin, remove, member_id=item_id))

        self.preset_search.connect("changed", fill_choices)
        fill_members()
        fill_choices()
        select_action(selected)
        (self.preset_search if builtin else self.preset_title).grab_focus()

    def start_shortcut_preset(self, preset, *, length=None):
        self.navigate("shortcuts")
        options = {"preset": preset, "fixedLength": True}
        if length is not None:
            options["limit"] = length
        if not self.begin_shortcut_run(**options):
            message = self.banner.get_label()
            self.navigate("shortcut-presets", manual=False)
            self.message(message)

    def build_shortcuts(self):
        self.groups = ["Все группы", *shortcut_group_order(item["skill"]["group"] for item in self.visible_skills())]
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
        self.start_button = button("Начать · F5", self.toggle_shortcut, "primary")
        self.preparation = box(Gtk.Orientation.VERTICAL, 14, "hotkey-catalog")
        self.preparation.append(catalog_heading("Горячие клавиши", self.command_section_tabs("shortcuts"),
                                button("＋ Добавить команду", lambda: self.navigate("editor", command_editor=""), "reference-quiet")))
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
                     self.command_details, self.start_button, self.command_edit)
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
        self.shortcut_paint_toggle = self.paint_control(self.shortcut_arcade, self.hero.grab_focus)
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
                line.set_child(add(row(10), expand(add(box(gap=2), title, text(skill["group"], "command-group"))),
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
        hints = "   ·   ".join(f'{key_label(item["key"])} — {FINGERS[item["finger"]]}' for item in actions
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

    def toggle_shortcut(self):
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
                                studied=choice == 2, limit=limit)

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
            self.navigate("shortcuts")
            self.accept_shortcut_run(state, {"preset": preset, "review": True})

    def accept_shortcut_run(self, state, options):
        self.shortcut_preset = options.get("preset", "")
        self.shortcut_start_options = dict(options)
        if self.shortcut_preset and not options.get("review"):
            self.shortcut_start_options["limit"] = state["limit"]
        self.message()
        self.workout = "shortcuts"
        self.capture_note = ""
        self.request_exact = bool(options.get("examMode")) or not self.smoke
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
        if state["finished"]:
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
            not review and not self.shortcut_preset and self.tier_picker.get_selected() in (0, 3)
            and state["tier"] == 2 and mode == "exact")
        text_step = state["skill"]["action"] in ("layout", "layout-back", "reboot")
        held = self.pressed if text_step else state["held"]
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
        self.feedback.set_label(feedback.replace("LSuper", "⊞").replace("RSuper", "⊞ прав.").replace("Super", "⊞"))
        self.feedback.set_visible(bool(feedback))
        self.feedback.remove_css_class("bad")
        self.feedback.remove_css_class("good")
        if not self.paused and state["feedback"] in ("error", "good"):
            self.feedback.add_css_class("bad" if state["feedback"] == "error" else "good")
        self.exit_hint.set_label(f'{state["solved"]}/{state["limit"]}')
        self.live_timer.set_label(self.clock_text(state["seconds"]))
        key_hint, hands_hint, pause_hint = self.shortcut_control_keys()
        self.hint_titles(key_hint, hands_hint)
        self.pause_button.set_label("Продолжить" if self.paused else "Пауза")
        self.pause_button.set_tooltip_text("Продолжить · Пробел" if self.paused else
                                           "Пауза · " + (physical_key_hint(pause_hint, self.library) if state["exitKey"] != "Esc" else "Esc"))
        self.finish_button.set_tooltip_text("Завершить · " + self.shortcut_finish_key())
        if exam:
            self.finish_button.set_tooltip_text("Завершить экзамен")
        for toggle in self.hint_buttons.values():
            toggle.set_visible(not exam)
        self.exit_hint.set_visible(True)
        self.live_progress.set_visible(True)
        fraction = state["solved"] / max(1, state["limit"])
        self.live_progress.update(fraction, state["tier"])
        score = state["score"]
        self.practice_effect(self.shortcut_arcade, state["solved"], score["count"] - score["correct"], fraction,
                             state["tier"], active=not self.paused and not waiting, command=True)
        if state["held"] and not self.paused:
            self.feedback.set_visible(True)
            self.feedback.set_label("Нажато: " + " + ".join(key_label(k) for k in state["held"]))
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
        if self.capture_surface.get_property("shortcuts-inhibited") and self.window.is_active():
            if self.capture_timeout:
                GLib.source_remove(self.capture_timeout)
                self.capture_timeout = 0
            if self.state["inputMode"] == "waiting":
                self.set_input_mode("exact")
        elif self.state["inputMode"] == "exact":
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
        if self.workout == "shortcuts" and self.state.get("examMode"):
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
        if self.course_view is not None:
            self.course_view.flush_save()
        self.release_system_typing_capture()
        if self.allow_close:
            return False
        active = bool(self.lab and self.lab.active) or bool(self.workout) or self.recording
        if not active:
            return False
        if self.lab and self.lab.active:
            self.lab.leave()
            return False
        elif self.workout == "typing" and self.state.get("isExam"):
            self.stop(show_result=False)
            return False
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
        if self.window.has_css_class("reference-light"):
            dialog.add_css_class("light-dialog")
        dialog.set_property("secondary-text", "Следующий запуск начнётся с первого задания.")
        dialog.add_button("Остаться", Gtk.ResponseType.CANCEL)
        dialog.add_button("Закрыть", Gtk.ResponseType.ACCEPT).add_css_class("destructive-action")
        dialog.set_default_response(Gtk.ResponseType.CANCEL)
        def answer(widget, response):
            widget.destroy()
            self.close_dialog = None
            if response == Gtk.ResponseType.ACCEPT:
                if self.workout == "typing":
                    self.call("typing-suspend", layout=self.layout)
                self.workout = None
                self.allow_close = True
                self.window.close()
        dialog.connect("response", answer)
        self.close_dialog = dialog
        dialog.present()
        return True

    def running_practice(self):
        if self.lab:
            return bool(self.lab.active and not self.lab.state["paused"])
        return bool(self.workout and not self.paused)

    def focus_changed(self, *_):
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
        self.call("practice-hold", scope="live" if self.lab else self.workout)
        self.pressed.clear()
        if self.lab:
            self.lab.forget_physical_keys()
            self.lab.pressed.clear()
        if not win_prefix and not switch_source:
            # Some desktops consume both keys. Allow a quick layout change before
            # treating an unqualified focus loss as switching to another program.
            GLib.timeout_add(300, self.settle_focus_loss, loss)

    def native_layout(self):
        return active_keyboard_layout(Gdk, self.window.get_display(), self.physical_keyboard.layout_probe,
                                      gnome_source=self.sources.recent_layout)

    def keyboard_layout_changed(self, *_):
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
                state = self.call("typing-resume", layout=current, systemCapture=self.system_typing_available())
                if state:
                    self.render_typing_state(state)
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
        view = self.typing_recovery_view
        was_recovering = view is not None and view.get_visible()
        was_paused = self.practice_pause_layer.get_visible()
        if self.workout == "typing" and view is not None:
            if recovery or was_recovering:
                view.sync(recovery)
        self.practice_content.set_sensitive(not paused and recovery is None)
        if self.workout == "typing":
            self.typing_arcade.pause_paint(paused)
            self.typing_pause_menu.set_sensitive(not paused and not self.state.get("isReview", False))
        elif self.workout == "shortcuts":
            self.shortcut_arcade.pause_paint(paused)
        self.practice_pause_layer.set_visible(paused)
        if not paused:
            self.practice_pause_armed = None
        if recovery is None:
            self.typing_recovery_armed = None
        if paused and not was_paused:
            self.practice_resume.grab_focus()
        elif recovery and not was_recovering:
            self.typing_recovery_keys.update(self.physical_keyboard.down)
            self.pressed.clear()
            (view.resume if view.resume.get_sensitive() else view).grab_focus()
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

            def restart():
                if self.workout != "typing" or not self.paused:
                    self.release_system_typing_capture()
                    return
                if review:
                    state = self.call("typing-review-start", sourceId=self.typing_review_source,
                                      layout=self.layout, systemCapture=system)
                else:
                    state = self.call("typing-start", **(self.typing_start_options |
                                                        dict(layout=self.layout, systemCapture=system)))
                if state:
                    self.accept_typing_run(state)
                    self.typing_hero.grab_focus()
                else:
                    self.release_system_typing_capture()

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

    def stop(self, completed=False, show_result=True, *, save_typing=False):
        self.focus_loss = self.pending_super = self.layout_chord_source = self.shortcut_layout_prefix = None
        previous = self.workout
        if completed and show_result and previous in ("typing", "shortcuts"):
            self.play_effect("fireworks")
        if previous == "typing":
            self.typing_arcade.set_paint(False)
            self.typing_arcade.reset()
            self.typing_duration_layer.set_visible(False)
            self.typing_arcade.set_scene(None)
        elif previous == "shortcuts":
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
        elif previous == "typing":
            settings = (self.typing_level.get_selected(), self.typing_time.get_selected(), self.typing_cycles.get_selected())
            self.call("typing-stop" if show_result or save_typing else "typing-suspend", layout=self.layout)
            result = self.call("typing-result", layout=self.layout) if show_result else None
            if show_result and result:
                self.build_result(previous, result, settings, completed)
            else:
                self.typing_exam_light = False
                self.apply_reference_theme()
                self.update_typing_catalog_scene()
                self.typing_prep.set_visible(True)
                self.typing_hero.set_visible(False)
                self.typing_controls.set_visible(False)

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
            label = f"{max(2, seconds)} с" if review else f"{seconds} с" if seconds else "выкл."
            readout.set_label(label)
            menu.set_tooltip_text(("Обязательная пауза в работе над ошибками · минимум 2 с · сейчас " + label)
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
            if self.workout != "typing" or self.paused or not self.call("practice-hold", scope="typing"):
                return
            self.paused = True
            self.typing_arcade.pause_paint(True)
            self.pressed.clear()
            self.release_system_typing_capture()
            self.practice_content.set_sensitive(False)
            layer.set_visible(True)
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
        return ("F9" if "F4" in tokens else "F4", "F10" if "F7" in tokens else "F7", "F11" if "F8" in tokens else "F8")

    def shortcut_finish_key(self):
        reserved = set(self.shortcut_control_keys())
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
        if popup := self.active_control_popup():
            # A native popover is its own GTK event target on X11. Its own
            # controller handles focused menu keys on both backends.
            if inside_widget(self.window.get_focus(), popup):
                return False
            return popup.key_pressed(None, keyval, keycode, modifiers)
        if (self.lab and self.lab.active and keyval in (Gdk.KEY_space, Gdk.KEY_Return, Gdk.KEY_KP_Enter)
                and not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK |
                                     Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK)
                and inside_widget(self.window.get_focus(), self.lab.settings_menu)):
            self.control_keycodes.add(keycode)
            self.lab.settings_menu.popup()
            return True
        repeat = keycode in self.physical_keyboard.down
        key = self.physical_keyboard.press(keyval, keycode)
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
            if self.state.get("examMode"):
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

    def dispatch_key(self, key, character, modifiers, keycode):
        if self.lab:
            handled = self.lab.key_down(key, character, modifiers, keycode)
            if not handled and self.lab and not self.lab.active and modifiers & Gdk.ModifierType.ALT_MASK and key in self.NAV_SHORTCUTS:
                self.navigate(self.NAV_SHORTCUTS[key])
                return True
            return handled
        if self.recording:
            return self.capture_press(key)
        bare = not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK |
                                Gdk.ModifierType.SUPER_MASK | Gdk.ModifierType.SHIFT_MASK)
        if inside_widget(self.window.get_focus(), self.navigation_menu) and key in ("Space", "Enter") and bare:
            return False
        if self.workout and self.paused:
            if key == "Esc" and bare:
                if self.workout == "typing":
                    self.return_from_typing()
                else:
                    self.navigate(self.practice_page(self.workout))
                return True
            if key == "Tab" and not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK |
                                                Gdk.ModifierType.SUPER_MASK):
                actions = (self.practice_resume, self.practice_restart, self.practice_finish, self.practice_side_animation)
                focused = self.window.get_focus()
                backwards = bool(modifiers & Gdk.ModifierType.SHIFT_MASK)
                target = (actions[(actions.index(focused) + (-1 if backwards else 1)) % len(actions)]
                          if focused in actions else actions[-1 if backwards else 0])
                self.window.set_focus_visible(True)
                target.grab_focus()
                return True
            if key in ("Enter", "NumEnter", "Space"):
                focused = self.window.get_focus()
                if bare and focused in (self.practice_restart, self.practice_finish, self.practice_side_animation):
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
            if not exam and not self.paused and key in (key_hint, hands_hint) and not (self.pressed & MODIFIERS):
                self.hint_key("keys" if key == key_hint else "hands")
                return True
            if (not exam and key == pause_hint and not (self.pressed & MODIFIERS)) or (self.paused and bare and key == "Space"):
                self.pause_live()
                return True
            if (not exam and not self.paused and key == self.state["previewKey"] and not (self.pressed & MODIFIERS)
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
            if not self.paused and self.state.get("errorPause"):
                if key == "Esc" and bare:
                    self.typing_pause()
                    return True
                elif key == "F10" and bare and not exam:
                    self.stop()
                    return True
                if key == "Space" and bare and self.typing_recovery_view.until <= GLib.get_monotonic_time():
                    self.typing_recovery_armed = keycode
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
                    state = self.call("typing-physical", key=key, pressed=True, layout=self.layout)
                    if state is None:
                        return True
                    consumed = state["consumePhysical"]
                    self.render_typing_input(state, key, " " if key == "Space" and bare else "")
                    if state["finished"]:
                        self.stop(completed=True)
                        return True
                    if consumed:
                        return True
                if not (modified & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK |
                                    Gdk.ModifierType.SUPER_MASK)):
                    edit = ("Dedent" if key == "Tab" and modified & Gdk.ModifierType.SHIFT_MASK else
                            key if key in ("Right", "Backspace", "Up", "Down") and not modified else None)
                    if code.get("assisted") and edit:
                        state = self.call("typing-code-edit", key=edit, layout=self.layout)
                        if state is not None:
                            self.render_typing_input(state, key, "\b" if key == "Backspace" else "")
                            if state["finished"]:
                                self.stop(completed=True)
                        return True
                    typed = {"Enter": "\n", "NumEnter": "\n", "Backspace": "\b", "Tab": "\t"}.get(key, character)
                    if (self.state.get("bilingual") and not self.bilingual_input_layout
                            and not (self.state.get("trueType") and typed == "\b")):
                        return True
                    if typed and (typed in ("\n", "\t", "\b") or typed.isprintable()):
                        state = self.call("typing-key", text=typed, layout=self.layout, physicalKey=key)
                        if state:
                            self.render_typing_input(state, key, typed, bare_space=bare)
                            if state["finished"]:
                                self.stop(completed=True)
            return True
        if key == "F5" and not self.result_kind and self.mode in ("shortcuts", "typing"):
            self.toggle_shortcut() if self.mode == "shortcuts" else self.start_typing()
            return True
        if key == "Esc" and bare and self.mode in ("shortcut-preset-editor", "settings", "updates", "components"):
            destination = {"components": "settings", "shortcut-preset-editor": "shortcut-presets"}
            self.navigate(destination.get(self.mode, self.utility_return))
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
        if modifiers & Gdk.ModifierType.ALT_MASK and key in self.NAV_SHORTCUTS:
            self.navigate(self.NAV_SHORTCUTS[key])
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
        key = self.physical_keyboard.release(keyval, keycode)
        self.control_keycodes.discard(keycode)
        self.typing_recovery_keys.discard(keycode)
        if self.typing_recovery_armed == keycode:
            self.typing_recovery_armed = None
            if not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK |
                                Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK):
                self.resume_typing_recovery()
            return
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
            if not self.paused:
                state = self.call("typing-physical", key=key, pressed=False, layout=self.layout)
                if state:
                    self.render_typing_input(state, key)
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
        state = self.call("shortcut-key", key=key, pressed=pressed, text=character)
        if state:
            # The engine commits Space on key-down. A key release may report a
            # mistake but can never convert a modified Space into an eraser.
            self.shortcut_feedback_action(state, space=space)
            self.render_shortcut_state(state)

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
        if self.mode in ("circle", "editor", "settings", "shortcut-presets", "shortcut-preset-editor"):
            width = self.window.get_width()
            inset = max(0, (width - 1450) // 2)
            if self.mode == "editor" and hasattr(self, "editor_host"):
                sidebar = self.editor_host.get_first_child()
                if sidebar:
                    sidebar.set_size_request(min(390, max(248, int(min(width, 1450) * .28))), -1)
            self.page.set_margin_start(inset)
            self.page.set_margin_end(inset)
        if self.mode == "home" and getattr(self, "reference_catalog", None):
            if 0 < self.window.get_height() <= 800:
                self.reference_catalog.add_css_class("compact-catalog")
            else:
                self.reference_catalog.remove_css_class("compact-catalog")
        if self.mode == "progress":
            self.typing_progress_view.guide.reflow(self.window.get_width())
        if self.guide:
            if self.window.get_height() <= 665:
                self.page.add_css_class("compact-height")
            else:
                self.page.remove_css_class("compact-height")
            width = self.window.get_width()
            self.guide.reflow(width)
            inset = max(12, round(width * .019))
            if self.mode in ("typing", "shortcuts") and not self.workout and not self.result_kind:
                inset = max(inset, (width - 1184) // 2)
                if self.mode == "shortcuts":
                    height = max(226, min(632, self.window.get_height() - 326))
                    self.command_scroll.set_min_content_height(height)
            self.page.set_margin_start(inset)
            self.page.set_margin_end(inset)
            progress = self.live_progress if self.mode == "shortcuts" else self.typing_progress
            progress.set_margin_start(round(width * .093))
            progress.set_margin_end(round(width * .093))
        if self.workout == "shortcuts" and not self.paused and self.state["inputMode"] != "waiting":
            self.credit_native_shortcut()
            if self.workout == "shortcuts":
                state = self.call("shortcut-state")
                if state:
                    self.live_timer.set_label(self.clock_text(state["seconds"]))
        if self.workout == "typing" and not self.paused:
            if self.state.get("bilingual"):
                active = active_keyboard_layout(Gdk, self.window.get_display(), self.physical_keyboard.layout_probe)
                if active or self.window.get_display().__gtype__.name == "GdkX11Display":
                    self.bilingual_input_layout = active
                if active and active != self.layout:
                    self.layout = active
                    self.show_layout()
            state = self.call("typing-state", layout=self.layout)
            if state:
                self.render_typing_state(state)
                if state["finished"]:
                    self.stop(completed=True)
        return GLib.SOURCE_CONTINUE

    def build_typing(self):
        catalog = self.library["typing"]
        self.typing_lessons = {item["id"]: item for item in catalog["lessons"] if item.get("group")}
        self.typing_exams = {item["id"]: item for item in catalog.get("exams", ()) if item["language"] in ("RU", "EN")}
        self.typing_languages = {item["id"]: item["language"] for item in catalog["lessons"] + list(self.typing_exams.values())}
        self.typing_languages.update(Russian="RU", WordsRU="RU", WeakRU="RU", English="EN", WordsEN="EN", WeakEN="EN")
        self.typing_options = [(item["id"], item["title"]) for item in catalog["modes"]
                               if item["id"] not in self.RETIRED_TYPING_MODES]
        self.typing_options += [(item["id"], item["title"]) for item in catalog["projects"] + catalog["sets"]]
        self.typing_options += [(item["id"], item["title"] + " · " + item["language"])
                                for item in catalog["lessons"]]
        self.typing_options += [(item["id"], f'Экзамен · {item["language"]} · {item["title"]}')
                                for item in self.typing_exams.values()]
        self.typing_indexes = {mode: index for index, (mode, _) in enumerate(self.typing_options)}
        self.typing_pick = bind_name(dropdown([item[1] for item in self.typing_options]), "Урок печати")
        self.typing_pick.set_selected(self.typing_indexes.get(self.typing_choice, 0))
        self.typing_level = bind_name(dropdown(PYTHON_LEVELS), "Сложность")
        self.typing_time = bind_name(dropdown(["Без таймера", "1 минута", "3 минуты", "5 минут", "10 минут"]), "Длительность")
        self.typing_cycles = bind_name(dropdown(["1 цикл", "2 цикла", "3 цикла", "4 цикла", "5 циклов",
                                                      "Без конца"]), "Объём занятия")
        self.typing_exam_toggle = self.exam_toggle()
        self.typing_settings = Gtk.Expander(label="Параметры занятия")
        settings_row = row(12)
        for name, field in (("Объём", self.typing_cycles), ("Сложность", self.typing_level), ("Таймер", self.typing_time)):
            settings_row.append(expand(add(box(gap=3), text(name, "muted"), field)))
        expander_content(self.typing_settings, add(box(Gtk.Orientation.VERTICAL, 6, "typing-options"),
                                                   self.typing_exam_toggle, settings_row))
        self.typing_summary = text("", "muted", wrap=True)
        def summarize(*_):
            index = self.typing_cycles.get_selected()
            caption = ["1 цикл", "2 цикла", "3 цикла", "4 цикла", "5 циклов", "Бесконечная печать"][index]
            timer = ["без таймера", "1 мин", "3 мин", "5 мин", "10 мин"][self.typing_time.get_selected()]
            mode, title = self.typing_options[self.typing_pick.get_selected()]
            self.typing_exam_toggle.set_visible(mode != "CodeAssist" and mode not in self.typing_exams)
            level = self.typing_level.get_selected_item().get_string()
            self.typing_settings.set_label(f"Параметры занятия  ·  {level}  ·  {caption}")
            self.typing_settings.set_tooltip_text("Настройки упражнения «" + title + "»")
            if mode in self.typing_exams:
                exam = self.typing_exams[mode]
                self.typing_settings.set_label("Условия экзамена")
                self.typing_summary.set_label(self.typing_exam_requirements(exam))
                return
            standard = mode in self.typing_lessons or not mode.startswith("lesson:")
            size = ""
            if mode.startswith("lesson:reading-"):
                size = "  ·  от 600 знаков в тексте"
            elif index < 5 and (mode in ("Project", "CodeAssist", "CodeMixed") or mode.startswith("project:")):
                size = "  ·  целые фрагменты Python"
            elif index < 5 and mode in ("GitBasics", "GitAdvanced"):
                size = "  ·  команды Git целыми строками"
            elif index < 5 and standard:
                size = "  ·  350–550 знаков в цикле"
            self.typing_summary.set_label(f"{title}  ·  {caption}  ·  {timer}" + size)
        self.typing_pick.connect("notify::selected", summarize)
        self.typing_level.connect("notify::selected", summarize)
        self.typing_cycles.connect("notify::selected", summarize)
        self.typing_time.connect("notify::selected", summarize)
        summarize()
        self.typing_prep = box(Gtk.Orientation.VERTICAL, 10, "typing-catalog")
        tabs = row(7, "typing-section-tabs")
        self.course_languages, course_choices = self.make_typing_language_switch("Раскладка курса")
        self.practice_languages, self.practice_language_buttons = self.make_typing_language_switch("Раскладка практики")
        heading = catalog_heading("Печать", tabs)
        self.typing_heading = heading.get_first_child()
        self.typing_prep.append(heading)
        self.typing_prep.append(self.course_languages)
        self.typing_prep.append(self.practice_languages)
        self.typing_prep.append(self.typing_settings)
        self.typing_summary.set_visible(False)
        self.typing_settings.connect("notify::expanded", lambda exp, _: self.typing_summary.set_visible(exp.get_expanded()))
        self.typing_prep.append(self.typing_summary)
        self.typing_rows, self.typing_record_labels, self.typing_card_stats = {}, {}, {}
        self.true_type_buttons = {}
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
        for lang, tab in course_choices.items():
            groups = {}
            for lesson in self.typing_lessons.values():
                if lesson["language"] == lang and not lesson["id"].startswith("lesson:reading-"):
                    groups.setdefault(lesson["group"], []).append(lesson)
            self.typing_section_modes[lang] = [lesson["id"] for group in groups.values() for lesson in group]
            content = box(gap=18)
            for key, lessons in groups.items():
                section = box(Gtk.Orientation.VERTICAL, 7, "typing-course-section")
                section.append(text(lessons[0]["groupTitle"], "typing-section-title"))
                items = [(lesson["id"], lesson["title"]) for lesson in lessons]
                section.append(self.typing_card_grid(items, 4, key))
                content.append(section)
            self.typing_catalog_stack.add_named(content, lang)
            self.typing_catalog_tabs[lang].set_visible(bool(groups))
        if self.typing_exams:
            self.typing_section_modes["exams"] = list(self.typing_exams)
            self.typing_catalog_stack.add_named(self.build_typing_exams(), "exams")
        practice = box(gap=18)
        self.typing_section_modes["free"] = [mode for mode, _ in self.typing_options
                                             if self.typing_section_for(mode) == "free"]
        self.build_typing_practice(practice)
        self.typing_catalog_stack.add_named(practice, "free")
        initial_section = (self.typing_section_for(self.typing_choice) if self.typing_choice in self.typing_indexes
                           else self.typing_section or self.course_language)
        def selected_mode():
            index = self.typing_pick.get_selected()
            mode = self.typing_options[index][0] if index < len(self.typing_options) else None
            return None if mode in self.typing_exams else mode

        load_options = self.bind_mode_options("typing", selected_mode, {
            "level": self.typing_level, "length": self.typing_cycles, "timer": self.typing_time})
        self.typing_pick.connect("notify::selected", load_options)
        self.show_typing_section(initial_section)
        def show_selected_exercise(picker, _):
            mode = self.typing_options[picker.get_selected()][0]
            self.typing_choice = mode
            target_section = self.typing_section_for(mode)
            if target_section == "exams":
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
        self.typing_paint_toggle = self.paint_control(self.typing_arcade, self.typing_hero.grab_focus,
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
        self.typing_tape_frame = add(box(Gtk.Orientation.VERTICAL, 0, "tape-frame"), self.typing_text)
        self.typing_tape_frame.set_overflow(Gtk.Overflow.HIDDEN)
        self.typing_progress.set_visible(False)
        self.guide = LessonGuide(self.library["keyboard"], function_row=False)
        self.guide.reflow(self.window.get_width() or self.window_size[0])
        self.pause_button.set_visible(False)
        self.finish_button.set_visible(False)
        heading = add(row(10), expand(self.typing_tag), clock_row, self.typing_actions)
        self.typing_tag.set_xalign(0)
        add(self.typing_hero, self.code_heading, heading, self.typing_tape_frame, self.code_view,
            self.typing_progress, self.typing_layout_hint, self.typing_status_area, self.guide, self.typing_controls)
        self.code_heading.set_visible(False)
        self.code_view.set_visible(False)
        self.page.append(self.typing_hero)
        self.guide.paint(self.library, self.layout)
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
        self.typing_progress_view = TypingProgressView(self.library, self.window.get_width() or self.window_size[0])
        add(self.page, catalog_heading("Прогресс", switch), self.typing_progress_view)
        self.select_progress_language(self.progress_language or self.course_language or self.layout)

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
        stats = self.call("typing-key-accuracy", layout=self.progress_language) if self.ensure_menu_engine() else None
        if stats is not None and not self.engine.storage_error:
            self.message()
        self.typing_progress_view.paint(self.progress_language, stats)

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
        for heading, modes in (
                ("Код", PYTHON_PRACTICE_MODES),
                ("Терминал", ("GitBasics", "GitAdvanced")),
                ("Комбинирование", ("Bilingual", "BilingualDigits", "BilingualSymbols"))):
            items = [(mode, options[mode]) for mode in modes if mode in options]
            if items:
                section = add(box(gap=7), text(heading, "typing-section-title"))
                if modes == PYTHON_PRACTICE_MODES:
                    section.append(text(PYTHON_LEVEL_GUIDE, "python-level-guide", wrap=True))
                content.append(add(section, self.typing_card_grid(items, len(items))))

    @staticmethod
    def typing_exam_requirements(exam):
        if exam.get("minimumCpm"):
            return f'От {exam["minimumCpm"]} зн/мин  ·  до {exam["errorLimit"]} ошибок'
        return f'Точность от {exam["requiredAccuracy"]}%'

    def build_typing_exams(self):
        preferred = self.typing_exams.get(self.typing_choice, {}).get("language") or self.course_language
        stack = Gtk.Stack(hhomogeneous=False, vhomogeneous=False)
        stack.add_css_class("exam-catalog")
        for language in ("RU", "EN"):
            grid = catalog_grid(row_gap=10)
            entries = sorted((item for item in self.typing_exams.values() if item["language"] == language),
                             key=lambda item: item["stage"])
            for i, item in enumerate(entries):
                status = "Сдан" if item["passed"] else ("Повторить" if item["attempts"] else "Начать")
                control = button("", lambda mode=item["id"]: self.start_typing_card(None, mode), "exam-tile", "training-card")
                description = text(item["description"], "journey-description", wrap=True)
                description.set_lines(2)
                description.set_ellipsize(Pango.EllipsizeMode.END)
                conditions = self.typing_exam_requirements(item)
                metrics = add(row(8), expand(text(conditions, "training-card-label")),
                              text(status, "exam-status"))
                control.set_child(self.card_face(item["title"], description,
                                                 self.card_glyph("practice", str(item["stage"])), metrics))
                control.add_css_class("exam-passed" if item["passed"] else
                                      "exam-retry" if item["attempts"] else "exam-new")
                bind_name(control, f'{item["title"]}, {language}. {conditions}. {status}.')
                self.typing_rows[item["id"]] = control
                grid.attach(control, i % 2, i // 2, 1, 1)
            if entries:
                stack.add_named(grid, language)
        if stack.get_child_by_name(preferred):
            stack.set_visible_child_name(preferred)
        self.exam_levels = stack
        # Leave room to reveal the artwork in short windows where the cards
        # initially occupy the entire viewport.
        footer = Gtk.Box(height_request=140, can_target=False)
        return add(box(gap=0), stack, footer)

    def update_typing_catalog_scene(self):
        if self.typing_section == "exams":
            self.page.add_css_class("exam-scene")
            self.typing_arcade.set_scene("exams", preview=self.side_animation_enabled())
        else:
            self.page.remove_css_class("exam-scene")
            self.typing_arcade.set_scene(None)

    def select_typing_language(self, language):
        if self.typing_section == "free":
            updated = self.call("settings", typingPracticeLayout=language)
            if updated and not self.engine.storage_error:
                self.library = updated
            self.show_typing_section("free")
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

    def show_typing_section(self, section):
        if section == "course":
            section = self.course_language or self.layout
        if not self.typing_section_modes.get(section):
            section = "free"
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
        self.practice_readings.set_visible_child_name(practice_language)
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
        for name, tab in self.practice_language_buttons.items():
            active = name == practice_language
            if active:
                tab.add_css_class("selected")
            else:
                tab.remove_css_class("selected")
            tab.set_active(active)
        visible = self.typing_section_modes[section]
        if exam_catalog:
            visible = [mode for mode in visible if self.typing_exams[mode]["language"] == language]
        practice_reading = self.practice_reading_modes[practice_language]
        if selected not in visible or practice and selected.startswith("lesson:reading-") and selected not in practice_reading:
            selected = (practice_reading or visible)[0] if practice else visible[0]
        self.typing_pick.set_selected(self.typing_indexes[selected])
        self.typing_choice = selected
        self.typing_exam_toggle.set_visible(section != "exams" and selected != "CodeAssist")
        self.apply_reference_theme()

    def typing_card_grid(self, items, columns, group=None):
        grid = catalog_grid()
        if len(items) < columns:
            grid.attach(Gtk.Box(), columns - 1, 0, 1, 1)
        reading = group == "reading"
        specimens = {"Project": ".py", "CodeAssist": "( )", "CodeMixed": "AЯ",
                     "BilingualDigits": "123", "BilingualSymbols": "{ }"}
        if group and items:
            language = self.typing_lessons[items[0][0]]["language"].lower()
            fingers = {cap[field]: cap["finger"] for keys in self.library["keyboard"] for cap in keys
                       for field in (language, language + "Shift") if len(cap.get(field, "")) == 1}
        for i, (mode, name) in enumerate(items):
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
                    title = row(6, "course-keys")
                    title.set_valign(Gtk.Align.CENTER)
                    for keys in lesson["keyGroups"]:
                        group_row = row(2)
                        for symbol in keys:
                            cap = shortcut_cap(symbol)
                            if symbol in fingers:
                                cap.add_css_class("finger-" + str(fingers[symbol]))
                            group_row.append(cap)
                        title.append(group_row)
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
                mark = "Git+" if mode == "GitAdvanced" else specimens.get(mode, "")
                badge = self.card_glyph(glyph, mark, icon)
                name_label = text(name, "typing-practice-title", wrap=True)
                name_label.set_lines(2)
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
            if mode == "CodeAssist":
                self.code_library_selector = self.make_code_library_selector()
                tile.add_overlay(self.code_library_selector)
                footer.set_margin_end(148)
            else:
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
            self.typing_card_stats[mode] = stats
            self.typing_rows[mode], self.typing_record_labels[mode] = control, (accuracy, seconds)
            bind_name(control, f"Начать «{name}»")
            focus = Gtk.EventControllerFocus()
            focus.connect("enter", lambda _focus, key=mode: self.typing_pick.set_selected(self.typing_indexes[key]))
            control.add_controller(focus)
            control.connect("clicked", self.start_typing_card, mode)
            card = tile
            if mode in PYTHON_PRACTICE_MODES:
                card = add(box(gap=5), tile, self.make_python_level_picker(mode, name))
            grid.attach(card, i % columns, i // columns, 1, 1)
        return grid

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
        origin = self.typing_origin
        self.typing_origin = None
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
        def restore(_scroller, _clock):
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
        self.stop(show_result=False, save_typing=True)
        self.return_from_typing()

    def refresh_typing_records(self, *_):
        def records_for(level, volume, timer):
            return self.call("typing-records", level=level, cycles=volume + 1 if volume < 5 else 0,
                             infinite=volume == 5, seconds=[0, 60, 180, 300, 600][timer],
                             layout=self.layout, courseOverview=True) or {}
        choices = self.typing_level.get_selected(), self.typing_cycles.get_selected(), self.typing_time.get_selected()
        records_by_options = {choices: records_for(*choices)}
        values = dict(records_by_options[choices])
        for mode, picker in self.python_level_pickers.items():
            level = picker.get_selected()
            if level == Gtk.INVALID_LIST_POSITION:
                continue
            options = (level, *self.python_volume_options[mode])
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

    def start_typing(self, *, exam_mode=None, replay=None, true_type=False):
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
            self.typing_level.set_selected(replay.get("level", 0))
        self.typing_choice = self.typing_options[self.typing_pick.get_selected()][0]
        choice = self.typing_cycles.get_selected()
        # A pointer click or Space can start an exercise immediately after the
        # system layout changed. Neither input is evidence for the last letter's layout.
        active = active_keyboard_layout(Gdk, self.window.get_display(), self.physical_keyboard.layout_probe)
        self.bilingual_input_layout = active
        active = active or self.sources.guess(self.layout)
        if active != self.layout:
            self.layout = active
            self.show_layout()
        mode = self.typing_choice
        if replay is None:
            self.remember_typing_origin("true-type" if true_type else "card", mode)
        exam_mode = (self.typing_exam_toggle.get_active() if exam_mode is None else exam_mode) or mode in self.typing_exams
        options = dict(mode=mode, level=self.typing_level.get_selected(), cycles=choice + 1 if choice < 5 else 0,
                       infinite=choice == 5, seconds=[0, 60, 180, 300, 600][self.typing_time.get_selected()],
                       layout=self.layout, examMode=exam_mode, trueType=true_type)
        options.update(replay or {})
        if mode == "CodeAssist":
            options.setdefault("codeLibrary", self.library.get("typingCodeLibrary", "python"))
            options.update(examMode=False, trueType=False)
        self.release_system_typing_capture()
        state = self.call("typing-start", **options)
        if state is not None:
            self.typing_start_options = options
            self.accept_typing_run(state)


    def start_mistake_review(self, source_id, system=False):
        if self.workout:  # ignore the second activation of a button just replaced
            return
        if not self.ensure_menu_engine():
            return
        self.release_system_typing_capture()
        def begin():
            state = self.call("typing-review-start", sourceId=source_id, layout=self.layout, systemCapture=system)
            if state is None:
                self.release_system_typing_capture()
                return
            self.typing_review_source = source_id
            self.navigate("typing", keep_typing_capture=system)
            self.accept_typing_run(state)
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
        self.code_heading.set_visible(code)
        self.code_view.set_visible(code)
        self.typing_tape_frame.set_visible(not code)
        self.typing_paint_toggle.set_visible(True)
        self.code_splash_toggle.set_visible(code)
        self.typing_status_area.set_size_request(-1, 27 if code and not self.typing_error_pause_seconds() else 76)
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
        self.typing_arcade.set_scene("exam-active" if self.typing_exam_light else
                                    "git" if terminal else "code" if code else "text",
                                    preview=self.side_animation_enabled())
        self.typing_paint_toggle.set_active(self.library.get("typingPaint", False))
        self.typing_arcade.set_paint(self.typing_paint_toggle.get_active())
        self.guide.set_paint_outline(self.typing_arcade.paint_enabled)
        self.typing_arcade.paint_guards = (self.typing_text, self.code_view, self.code_heading,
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
        self.guide.set_functions(bool(state.get("typedActions")))
        self.pressed.clear()
        self.typing_recovery_keys.clear()
        self.page.add_css_class("engaged")
        self.typing_controls.set_visible(True)
        for toggle in self.hint_buttons.values():
            toggle.set_visible(not state.get("isExam"))
        self.typing_pause_menu.set_visible(not (state.get("isExam") or state.get("trueType")))
        self.pause_button.set_visible(True)
        self.finish_button.set_visible(True)
        self.typing_hero.grab_focus()
        self.render_typing_state(state)

    def render_typing_input(self, state, key, typed="", *, bare_space=True):
        action = typing_paint_action(self.state, state, typed)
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
        self.typing_tag.set_max_width_chars(76)
        finite = state["progressVisible"]
        timed = state["timeLimit"] > 0
        self.typing_progress.set_visible(finite or timed)
        done = state["progressDone"]
        now = GLib.get_monotonic_time()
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
        current_timing = None if exam else next((item for item in state.get("keyTimings", ())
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
                                  active=not self.paused)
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
        show_layout_hint = bilingual or state.get("isReview", False)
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
                f'От {state["minimumCpm"]} зн/мин',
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
        elif code and code.get("help") and not switch and not exam:
            detail = code["help"]
        if state.get("trueTypeBlocked"):
            detail = "Исправьте ошибку клавишей Backspace, чтобы продолжить"
        self.typing_detail.set_label(detail)
        self.typing_detail.set_tooltip_text(detail or None)
        if switch:
            self.typing_detail.add_css_class("switch-needed")
        else:
            self.typing_detail.remove_css_class("switch-needed")
        self.typing_detail.set_visible(exam or bool(detail) or (not bilingual and not command))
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
        for key, finger in targets.items():
            if 0 <= finger < len(FINGERS):
                hints.append(f"{key_label(key)} — {FINGERS[finger]}")
        if exam:
            self.guide.set_visible(False)
        else:
            self.guide.paint({**self.library, "showHands": show_keys and self.library["showHands"]},
                             state["wantedLayout"], targets, state.get("held", ()), miss=self.typing_miss_key,
                             notes="  ·  ".join(hints), chosen=targets.values())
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

    def resume_typing_recovery(self):
        if self.workout != "typing" or self.paused or not self.state.get("errorPause"):
            return
        state = self.call("typing-recovery-resume", layout=self.layout)
        if state:
            self.render_typing_state(state)

    def typing_pause(self):
        self.focus_loss = None
        self.release_system_typing_capture()
        self.paused = True
        self.pressed.clear()
        self.show_practice_pause(True)
        state = self.call("typing-pause", layout=self.layout)
        if state:
            self.render_typing_state(state)

    def typing_resume(self):
        system = self.state.get("requiresSystemCapture")
        def resume():
            state = self.call("typing-resume", layout=self.layout, systemCapture=system)
            if state:
                self.paused = False
                self.render_typing_state(state)
                if not state.get("errorPause"):
                    self.typing_hero.grab_focus()
            else:
                self.release_system_typing_capture()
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
        self.editor_host = expand(row(18, "editor-desk"), True)
        self.page.append(self.editor_host)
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
                                "＋ Новое сочетание" if shortcut else "＋ Новый набор", records, load)
        library.set_visible(self.preset_draft is None)
        self.editor_host.append(library)
        form = expand(box(gap=13))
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
        self.edit_group = bind_name(Gtk.Entry(), "Группа сочетания")
        self.edit_group.set_placeholder_text("Название группы")
        labels = row(10)
        title_label = "Название в наборе (необязательно)" if self.preset_draft is not None else "Название"
        add(labels, expand(add(box(gap=4), text(title_label, "muted"), self.edit_title)),
            expand(add(box(gap=4), text("Группа", "muted"), self.edit_group)))
        self.edit_keys = bind_name(Gtk.Entry(), "Клавиши сочетания")
        self.edit_keys.set_placeholder_text("RCtrl+Shift+V или Ctrl+T → Ctrl+W")
        self.capture_button = button("Записать нажатием", self.capture_start)
        self.finger_options = box(gap=5)
        self.finger_widgets = {}
        self.editor_notice = text("", "journey-description", wrap=True)
        self.editor_notice.connect("notify::label", lambda label, _: label.set_visible(bool(label.get_label())))
        self.editor_notice.set_visible(False)
        self.editor_actions = row(8)
        add(form, labels, add(box(gap=5), text("Сочетание или последовательность", "muted"), self.edit_keys),
            add(row(8), self.capture_button, button("Подсказки для пальцев", self.load_fingers)),
            self.finger_options, self.editor_notice, self.editor_actions)
        form.append(Gtk.Separator())
        self.editor_keyboard_choice = Gtk.Expander(label="Собрать сочетание на клавиатуре")
        form.append(self.editor_keyboard_choice)
        deck = self.library["matebookDeck"] if self.library["keyboardProfile"] == "matebook-d16" else ()
        self.editor_board = KeyboardView(self.library["keyboard"], matebook_deck=deck)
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
        self.edit_group.set_text("Мои сочетания" if copy or not skill else skill["group"])
        self.edit_keys.set_text(skill.get("keys", ""))
        self.editor_notice.set_label("")
        self.load_fingers(skill.get("fingers") or "")
        editable = not skill or copy or item["editable"]
        for widget in (self.edit_title, self.edit_group, self.edit_keys, self.capture_button):
            widget.set_sensitive(editable)
        self.finger_options.set_sensitive(editable)
        self.paint_editor_keys()
        self.editor_keyboard_choice.set_expanded(bool(self.edit_keys.get_text()))
        self.board_note.set_label("Нажимайте клавиши на схеме, чтобы собрать сочетание или последовательность."
                                  if editable else "На схеме выделены клавиши последнего шага.")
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
        self.set_title = bind_name(Gtk.Entry(), "Название набора печати")
        self.set_kind = bind_name(dropdown(["Текст или код", "Символы"]), "Тип набора")
        self.set_body = Gtk.TextView(wrap_mode=Gtk.WrapMode.WORD_CHAR)
        bind_name(self.set_body, "Содержимое набора печати")
        self.set_body.add_css_class("mono")
        self.set_actions = row()
        content = expand(scroll(self.set_body, 155), True)
        content.set_overlay_scrolling(False)
        add(form, add(row(), expand(self.set_title), self.set_kind),
            text("Пустая строка разделяет фрагменты текста. Для символов вводите одну группу на строку.", "muted", wrap=True),
            content, self.set_actions)
        self.set_title.set_placeholder_text("Название набора")
        if selected_id:
            found = next((index for index, item in enumerate(self.text_sets) if item and item["id"] == selected_id), 0)
            self.text_choice.set_selected(found)
        self.load_text_form()

    def load_text_form(self):
        item = self.text_sets[self.text_choice.get_selected()] or {}
        self.editor_heading.set_label(item.get("title") or "Новый набор")
        self.set_id = item.get("id", "").removeprefix("set:")
        self.set_title.set_text(item.get("title", ""))
        self.set_kind.set_selected(int(item.get("kind") == "Symbols"))
        self.set_body.get_buffer().set_text(item.get("content", ""))
        clear(self.set_actions)
        self.set_actions.append(button("Сохранить набор", self.save_text, "reference-primary"))
        if self.set_id:
            self.start_text_button = button("Начать печать", self.open_text_set)
            self.set_actions.append(self.start_text_button)
            self.start_text_true_type_button = button("True Type", lambda: self.open_text_set(true_type=True),
                                                       "reference-quiet")
            self.start_text_true_type_button.set_tooltip_text("Начать свободный ввод своего текста")
            self.set_actions.append(self.start_text_true_type_button)
            self.set_actions.append(button("Удалить", lambda: self.confirm_delete("typing-delete-set", self.set_id)))

    def open_text_set(self, *, true_type=False):
        mode = "set:" + self.set_id
        self.typing_choice = mode
        self.navigate("typing")
        self.start_typing(true_type=true_type, exam_mode=False)
        if self.workout == "typing":
            self.typing_origin = ("editor-true-type" if true_type else "editor", mode, 0)

    def save_text(self):
        buffer = self.set_body.get_buffer()
        self.apply_editor("typing-save-set", id=self.set_id, title=self.set_title.get_text(),
                          symbols=self.set_kind.get_selected() == 1, content=buffer.get_text(*buffer.get_bounds(), False))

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
        custom_title = ""
        if self.preset_draft is not None and operation == "shortcut-save":
            custom_title = payload["title"].strip()
            payload.update(title="", presetCommand=True)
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
            speed = f'{count * 60 / max(1, seconds):.1f}'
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
        self.result_typing_mode = state.get("mode") if kind == "typing" else None
        title = "Результат"
        accuracy_detail = ""
        if exam:
            title = ("Экзамен сдан" if exam_state["examPassed"] else
                     "Экзамен не сдан" if exam_state["finished"] else "Экзамен прерван")
            if kind == "typing" and state.get("progressTotal") is not None:
                summary = f'{state["title"]}  ·  {state["progressDone"]} из {state["progressTotal"]} действий'
                if state.get("requiredAccuracy"):
                    accuracy_detail = f'Порог {state["requiredAccuracy"]}%'
            if exam_state.get("examTimed"):
                summary += "  ·  " + self.typing_exam_requirements(exam_state)
            else:
                summary += f'  ·  Подсказки: {exam_state.get("examHintsUsed", 0)}/3'
        panel = stamina_modal(title, summary, [
            ("◷", "Время", f'{seconds // 60:02}:{seconds % 60:02}', "tone-time"),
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
        if kind == "typing" and errors:
            panel.append(result_error_bars(state.get("errorBars", []), errors))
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
            details.set_child(analysis)
            panel.append(details)
        actions = row(8, "reference-modal-actions")
        actions.set_halign(Gtk.Align.CENTER)
        review = kind == "typing" and result["state"].get("isReview", False)
        read_only = review or (kind == "typing" and result["state"].get("isHistory", False))
        offer = kind == "typing" and result["state"].get("reviewAvailable", False)
        self.correction_button = None
        next_round = result["state"].get("nextReviewId") if review else None
        if review:
            stage = max(1, state.get("reviewStage", 1))
            total_stages = max(stage, state.get("reviewTotalStages", 3))
            stage_label = text(f"Этап {stage} из {total_stages} · после ошибки пауза не менее 2 с", "muted")
            stage_label.set_xalign(.5)
            panel.append(stage_label)
        if next_round or offer:
            caption = state["nextReviewCaption"] if next_round else "Работа над ошибками"
            capture = state.get("nextReviewRequiresCapture" if next_round else "reviewRequiresCapture", False)
            self.correction_button = button(caption,
                lambda: self.start_mistake_review(next_round or state["attemptId"], capture), "reference-primary")
            self.correction_button.set_tooltip_text("Следующий этап того же объёма. Повторите трудные клавиши и связки."
                                                    if next_round else "Три этапа по трудным клавишам и связкам этой попытки")
            panel.append(self.correction_button)
        if kind == "shortcuts" and result.get("reviewAvailable"):
            self.correction_button = button("Работа над ошибками · 40 заданий",
                                            lambda: self.start_shortcut_review(result["session"]), "reference-primary")
            self.correction_button.set_tooltip_text("Три этапа по сочетаниям с промахами в этой тренировке")
            panel.append(self.correction_button)
        staged_exam = kind == "typing" and (self.result_typing_mode or "").startswith("exam:")
        destination = ("К экзаменам" if staged_exam else "К урокам" if review
                       else "К наборам" if kind == "shortcuts" and self.shortcut_preset else "Завершить")
        finish_primary = kind == "typing" and not exam_state.get("examFailed")
        finish = button(destination,
                        self.return_from_typing if kind == "typing" else
                        lambda: self.navigate(self.practice_page(kind)),
                        "reference-primary" if finish_primary else "reference-quiet")
        actions.append(finish)
        again = None
        if not read_only:
            retry = self.start_shortcut_review if kind == "shortcuts" and result.get("shortcutReview") else (
                lambda: self.replay_result(kind, settings))
            again = button("Начать сначала", retry,
                           "reference-quiet" if finish_primary or self.correction_button else "reference-primary")
            actions.append(again)
        self.result_again = again
        panel.append(actions)
        self.result_default = finish if finish_primary or next_round else again or finish
        if kind == "typing" and not (finish_primary or next_round) and self.correction_button:
            self.result_default = self.correction_button
        scroller = scroll(panel)
        scroller.set_halign(Gtk.Align.CENTER)
        scroller.set_vexpand(True)
        scroller.set_overlay_scrolling(False)
        self.page.append(scroller)
        self.result_default.grab_focus()

    def replay_result(self, kind, settings):
        exam = self.result_exam_mode
        if (exam) and kind == "shortcuts":
            options = self.shortcut_start_options
            self.navigate("shortcuts")
            self.begin_shortcut_run(**options)
            return
        if kind == "typing":
            options = self.typing_start_options
            self.navigate("typing")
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
            assert self.state["title"] == "Python · примеры кода", self.state["title"]
            assert self.state["key"] == self.state["after"][0].upper()
            self.stop()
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
        if self.workout == "typing":
            self.call("typing-suspend", layout=self.layout)
        if self.engine:
            self.engine.close()
        Gtk.Application.do_shutdown(self)


class LabPage(Gtk.Box):
    """Three-minute classes and a keyboard-operated simulated desktop."""

    arrow_names = {"Up": "Стрелка вверх", "Down": "Стрелка вниз",
                   "Left": "Стрелка влево", "Right": "Стрелка вправо"}
    def __init__(self, host, *, circle=False, desktop_profile=None):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=0)
        self.host = host
        self.active = False
        self.save_pending = False
        self.retry_save = None
        self.state = None
        self.pressed = set()
        # Actual GUI key state is separate from keys already sent to the
        # engine. Capture resets on pause, but a held F-key is not a new press.
        self.physical_down = set()
        self.surface = None
        self.window_only_keys = False
        self.handler = None
        self.capture_timeout = 0
        self.capture_denied_timer = 0
        self.capture_generation = 0
        self.waiting_capture = False
        self.limit_modal_signature = None
        self.limit_resume_wait = False
        self.limit_actions = ()
        self.pause_actions = ()
        self.pause_notice = ""
        self.pause_signature = None
        self.transition_visible = False
        self.window_switch_reason = ""
        self.result = False
        self.show_diagnostic = False
        self.last_physical = ("", None)
        self.add_css_class("lab-page")
        self.canvas = Gtk.Overlay()
        self.canvas.set_hexpand(True)
        self.canvas.set_vexpand(True)
        self.append(self.canvas)
        self.content = box(Gtk.Orientation.VERTICAL, 3, "lab-content")
        self.canvas.set_child(self.content)
        self.paint_stage = ArcadeFeedback(bezel=True, paint=True, paint_edges=True)
        self.canvas.add_overlay(self.paint_stage)
        self.modal_layer = box(Gtk.Orientation.VERTICAL, 0, "lab-modal-layer")
        self.modal_layer.set_halign(Gtk.Align.FILL)
        self.modal_layer.set_valign(Gtk.Align.FILL)
        self.modal_layer.set_hexpand(True)
        self.modal_layer.set_vexpand(True)
        self.modal_layer.set_visible(False)
        self.canvas.add_overlay(self.modal_layer)
        self.desktop_profile = "windows" if circle else desktop_profile or host.lab_desktop_profile()
        catalog = host.call("lab-catalog", desktopProfile=self.desktop_profile) or {"classes": []}
        self.all_classes = catalog["classes"]
        self.all_missions = catalog.get("missions", [])
        self.classes = []
        self.missions = []
        self.rebuilding_profile = False
        self.mission_picker = dropdown(["Подобрать поручение"])
        self.mission_picker.set_hexpand(True)
        self.picker = dropdown([])
        self.picker.set_visible(False)
        self.mode = dropdown(["По шагам", "Самостоятельно"])
        self.action_limits = (0, 20, 40, 60, 100)
        self.time_limits = (0, 180, 600)
        self.limit = bind_name(dropdown(["Без лимита действий", "20 действий", "40 действий",
                                         "60 действий", "100 действий"]), "Лимит действий")
        self.limit.set_tooltip_text("Действие — зачтённый шаг упражнения.")
        self.time_limit = bind_name(dropdown(["Без таймера", "3 минуты", "10 минут"]), "Таймер")
        self.time_limit.set_tooltip_text("Таймер считает только активное время занятия.")
        self.level_titles = ("Основы", "Рабочие приёмы", "Сложный")
        self.level = dropdown(self.level_titles)
        self.begin = button("Начать · Пробел", self.start, "primary")
        self.direct_module = None
        self.route_kind = ""
        self.exam_requested = False
        self.default_course_budget = False
        self.adaptive_guide = False
        self.prep = box(Gtk.Orientation.VERTICAL, 12, "lab-prep")
        self.prep.append(text("Практика без мыши", "h2"))
        self.os_selector = bind_name(dropdown(["Ubuntu", "Windows 10"]), "Учебная операционная система")
        self.os_selector.set_selected(self.desktop_profile == "windows")
        self.os_selector.set_tooltip_text("Меняет учебные сочетания, сценарии и рабочий стол, а не текущую систему.")
        self.os_selector.connect("notify::selected", self.change_desktop_profile)
        self.prep.append(add(row(8), text("Учебная операционная система", "muted"), self.os_selector))
        self.class_cards = row(10)
        self.class_buttons = []
        self.prep.append(self.class_cards)
        self.prep.append(self.mission_picker)
        self.prep.append(add(row(8), self.picker, self.mode, self.level, expand(box()), self.begin))
        self.prep.append(add(row(8), self.limit, self.time_limit))
        self.summary = text("", "muted", wrap=True)
        self.prep.append(self.summary)
        self.keyboard_profile = dropdown(["Huawei MateBook D16", "Обычная клавиатура"])
        self.keyboard_profile.set_selected(0 if host.library.get("keyboardProfile") == "matebook-d16" else 1)
        self.fn_mode = dropdown(["Fn + F1–F12", "F1–F12 без Fn"])
        self.fn_mode.set_selected(0 if host.library.get("fnMode") == "hotkeys" else 1)
        self.keyboard_profile.connect("notify::selected", lambda *_: self.hardware_setting())
        self.fn_mode.connect("notify::selected", lambda *_: self.hardware_setting())
        self.hardware = Gtk.Expander(label="Клавиатура и режим Fn")
        self.hardware.set_child(add(row(8), self.keyboard_profile, self.fn_mode,
                                    text("Фактически полученную клавишу видно во время занятия по кнопке «i».", "muted", wrap=True)))
        self.prep.append(self.hardware)
        self.check_status = text("", "muted", wrap=True)
        check_control = button("Автопроверка", lambda: host.run_checks(check_control, self.check_status))
        utilities = add(row(9), button("Клавиши", lambda: host.navigate("shortcut-presets")),
                        button("Редактор упражнений", lambda: host.navigate("editor")), check_control)
        self.prep.append(utilities)
        self.prep.append(self.check_status)
        for selector in (self.mode, self.picker, self.level):
            selector.connect("notify::selected", lambda *_: self.describe())
        self.content.append(self.prep)
        self.action_icon = ReferenceGlyph("practice", 30)
        self.action_icon.add_css_class("reference-practice-icon")
        self.task = text("", "reference-goal-title", "live-task-slot", wrap=True)
        self.task.set_max_width_chars(94)
        self.task.set_lines(2)
        self.task.set_ellipsize(Pango.EllipsizeMode.END)
        self.task.set_hexpand(True)
        self.task.set_valign(Gtk.Align.CENTER)
        self.task.set_justify(Gtk.Justification.CENTER)
        self.task.set_xalign(0.5)
        self.gesture = row(5, "reference-gesture")
        self.gesture.set_valign(Gtk.Align.CENTER)
        self.gesture.set_halign(Gtk.Align.CENTER)
        self.gesture_slot = add(box(), self.gesture)
        self.gesture_slot.set_halign(Gtk.Align.CENTER)
        self.gesture_slot.add_css_class("live-gesture-slot")
        self.timer = text("", "reference-step-heading")
        self.status = text("", "reference-live-feedback")
        self.status.set_ellipsize(Pango.EllipsizeMode.END)
        self.status.set_valign(Gtk.Align.CENTER)
        self.status.connect("notify::label", lambda label, _: label.set_tooltip_text(label.get_label() or None))
        self.pause = button("Ⅱ", self.toggle_pause, "reference-round-control")
        bind_name(self.pause, "Пауза")
        self.restart = button("↻", self.replay, "reference-round-control")
        bind_name(self.restart, "Начать сначала")
        self.restart.set_tooltip_text("Начать новую попытку с первого шага")
        self.finish = button("Завершить и посмотреть результат", lambda: (self.settings_menu.popdown(), self.stop()))
        self.capture = button("Разрешить клавиши", self.acquire)
        self.aids = {}
        aids_menu = box(Gtk.Orientation.VERTICAL, 7, "panel-inset")
        for name, title in (("keys", "Экранная клавиатура"), ("hands", "Подсказки по пальцам"),
                            ("mistakes", "Подсветка ошибки")):
            control = Gtk.CheckButton(label=title)
            setting = {"keys": "liveShowKeys", "hands": "liveShowHands", "mistakes": "showMistakeKey"}[name]
            control.set_active(host.library.get(setting, name == "mistakes"))
            control.connect("toggled", lambda widget, key=name: self.aid(key, widget.get_active()))
            self.aids[name] = control
            aids_menu.append(control)
        self.hint_button = button("Подсказка · F1", lambda: self.render(self.host.call("lab-hint")), "reference-hint")
        self.diagnostic_button = button("Показать коды клавиш", self.toggle_diagnostic)
        self.theory_choice = None
        self.theory_signature = None
        self.theory_button = button("Теория", self.toggle_terminal_theory, "reference-footer-settings")
        self.theory_button.set_tooltip_text("Теория терминала · " + physical_key_hint("F2", host.library))
        bind_name(self.theory_button, "Теория терминала")
        self.theory_button.set_visible(False)
        self.details = Gtk.Revealer()
        self.details.set_transition_type(Gtk.RevealerTransitionType.NONE)
        self.details_text = text("", "reference-long-help", wrap=True)
        details_scroll = scroll(self.details_text)
        details_scroll.set_propagate_natural_height(True)
        details_scroll.set_max_content_height(82)
        details_scroll.set_overlay_scrolling(False)
        self.details.set_child(details_scroll)
        options = ControlPopover(host)
        options.add_css_class("reference-config-popover")
        maximize = lambda: host.window.unmaximize() if host.window.is_maximized() else host.window.maximize()
        def window_action(action):
            options.popdown()
            action()

        options_actions = (
            button("Открыть описание задания", lambda: self.toggle_goal_details(options)),
            self.diagnostic_button, self.finish,
            button("Свернуть окно", lambda: window_action(host.window.minimize)),
            button("Развернуть / восстановить окно", lambda: window_action(maximize)),
        )
        options.controls = (*self.aids.values(), *options_actions)
        options_content = add(box(gap=8), aids_menu, *options_actions)
        options_content.add_css_class("reference-config-content")
        options.set_child(options_content)
        self.settings_menu = Gtk.MenuButton(label="Ещё")
        self.settings_menu.set_popover(options)
        options.connect("closed", self.restore_work_area_focus)
        bind_name(self.settings_menu, "Параметры занятия")
        self.settings_menu.set_tooltip_text("Подсказки и параметры занятия")
        self.hint_button.set_valign(Gtk.Align.CENTER)
        self.scene_context = text("", "live-scene-context")
        self.scene_context.set_xalign(.5)
        self.scene_context.set_ellipsize(Pango.EllipsizeMode.END)
        self.scene_context.set_max_width_chars(72)
        goal = add(box(gap=4), self.scene_context, self.task, self.gesture_slot)
        goal.set_hexpand(True)
        # Put equal side columns around the central task; the help button
        # should not pull the title or shortcut off the scene centre.
        self.toolbar = Gtk.CenterBox()
        self.toolbar.add_css_class("reference-goal")
        self.toolbar.set_center_widget(goal)
        self.toolbar.set_end_widget(self.hint_button)
        spacer = Gtk.Box()
        mirrored_width = Gtk.SizeGroup(mode=Gtk.SizeGroupMode.HORIZONTAL)
        mirrored_width.add_widget(spacer)
        mirrored_width.add_widget(self.hint_button)
        self.toolbar.set_start_widget(spacer)
        self.goal_side_width = mirrored_width
        self.transition_title = text("Эпизод завершён", "reference-config-title")
        self.transition_detail = text("", "muted", wrap=True)
        self.transition_detail.set_lines(2)
        self.transition_detail.set_ellipsize(Pango.EllipsizeMode.END)
        self.transition_next = button("Следующий эпизод", self.advance_scene, "reference-primary")
        self.transition_finish = button("Завершить занятие", self.stop, "reference-quiet")
        self.transition_bar = add(row(12, "reference-goal", "live-transition"),
                                  expand(add(box(gap=3), self.transition_title, self.transition_detail)),
                                  self.transition_finish, self.transition_next)
        self.transition_bar.set_visible(False)
        self.lesson_top = Gtk.Stack(vhomogeneous=True, hhomogeneous=False)
        self.arcade = ArcadeFeedback(bezel=True, edges_only=True)
        self.goal_frame = Gtk.Overlay(child=self.toolbar)
        self.goal_frame.add_overlay(self.arcade)
        self.lesson_top.add_named(self.goal_frame, "goal")
        self.lesson_top.add_named(self.transition_bar, "next")
        self.lesson_top.set_visible_child(self.goal_frame)
        self.content.append(self.lesson_top)
        self.desktop = DesktopView()
        self.desktop.notebook_command = self.apply_notebook_command
        self.desktop.terminal_command = lambda action, id: self.apply_editor_list_command("lab-terminal-action", action, id=id)
        self.desktop.picker_command = lambda action, index: self.apply_editor_list_command("lab-picker-action", action, index=index)
        self.desktop.editor_surface_command = lambda action, owner, slot: self.apply_editor_list_command(
            "lab-editor-surface-action", action, owner=owner, slot=slot)
        self.desktop.explorer_command = self.apply_explorer_command
        self.desktop.chrome_surface_command = self.apply_chrome_surface_command
        self.desktop.browser_history_command = self.apply_browser_history_command
        self.desktop.browser_tab_command = self.apply_browser_tab_command
        self.desktop.reference_chrome = True
        self.stage = Gtk.Overlay()
        self.stage.add_css_class("reference-workspace")
        self.stage.set_hexpand(True)
        self.stage.set_vexpand(True)
        self.stage.set_child(self.desktop)
        self.details.set_halign(Gtk.Align.FILL)
        self.details.set_valign(Gtk.Align.START)
        self.details.set_margin_start(8)
        self.details.set_margin_end(8)
        self.details.set_margin_top(8)
        self.stage.add_overlay(self.details)
        self.diagnostic = text("", "lab-diagnostic")
        self.diagnostic.set_halign(Gtk.Align.END)
        self.diagnostic.set_valign(Gtk.Align.START)
        self.stage.add_overlay(self.diagnostic)
        self.diagnostic.set_visible(False)
        # A sibling, never an overlay: the explanation must not cover the prompt.
        self.theory_shell = text("", "command-theory-kicker")
        self.theory_title = text("", "command-theory-title", wrap=True)
        self.theory_why = text("", "command-theory-body", wrap=True)
        self.theory_observe = text("", "command-theory-body", wrap=True)
        card = box(gap=7)
        card.add_css_class("command-theory-inner")
        for widget in (self.theory_shell, self.theory_title, self.theory_why,
                       text("Что проверить", "command-theory-caption"), self.theory_observe):
            card.append(widget)
        self.theory_rail = scroll(card)
        self.theory_rail.set_overlay_scrolling(False)
        self.theory_rail.add_css_class("command-theory-rail")
        self.theory_rail.set_visible(False)
        self.scene_row = add(row(8), self.stage, self.theory_rail)
        self.scene_row.set_vexpand(True)
        self.content.append(self.scene_row)
        self.exam_sheet = box(Gtk.Orientation.VERTICAL, 16, "live-exam-sheet")
        self.exam_sheet.set_valign(Gtk.Align.CENTER)
        self.exam_sheet.set_halign(Gtk.Align.CENTER)
        self.exam_sheet.set_vexpand(True)
        self.exam_sheet.set_focusable(True)
        self.exam_step = text("", "exam-kicker")
        self.exam_goal = text("", "exam-action", "live-exam-action-slot", wrap=True)
        self.exam_goal.set_max_width_chars(34)
        self.exam_goal.set_lines(2)
        self.exam_goal.set_ellipsize(Pango.EllipsizeMode.END)
        self.exam_goal.set_justify(Gtk.Justification.CENTER)
        self.exam_feedback = text("", "muted")
        for label in (self.exam_step, self.exam_goal, self.exam_feedback):
            label.set_xalign(.5)
            self.exam_sheet.append(label)
        self.exam_sheet.set_visible(False)
        self.content.append(self.exam_sheet)
        self.lesson_meter = ArcadeMeter()
        self.lesson_meter.add_css_class("reference-meter")
        self.lesson_meter.set_valign(Gtk.Align.CENTER)
        self.lesson_meter.set_hexpand(True)
        bind_name(self.lesson_meter, "Прогресс упражнения")
        progress = Gtk.Overlay()
        progress.set_hexpand(True)
        progress.set_child(self.lesson_meter)
        progress.add_overlay(self.status)
        back = button("‹ В каталог", host.return_live_catalog, "reference-footer-control")
        bind_name(back, "Вернуться к каталогу")
        back.set_tooltip_text("Вернуться к каталогу")
        self.settings_menu.add_css_class("reference-footer-settings")
        self.window_switch_demo = button("Учебное переключение", self.demonstrate_window_switch, "reference-hint")
        self.window_switch_demo.set_tooltip_text("Переключить только учебное окно. Сочетание не будет засчитано.")
        self.window_switch_demo.set_visible(False)
        self.circle_progress = text("", "journey-caption")
        self.circle_progress.set_visible(False)
        self.paint_toggle = host.paint_control(self.paint_stage, self.restore_work_area_focus)
        self.footer = add(row(8, "reference-lesson-footer"), back, self.circle_progress, progress,
                          self.window_switch_demo, self.timer, self.pause, self.restart,
                          self.theory_button, self.paint_toggle, self.settings_menu)
        self.content.append(self.footer)
        self.guide = LessonGuide(host.library["keyboard"])
        self.guide.add_css_class("lab-guide")
        self.guide_scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.AUTOMATIC,
                                               vscrollbar_policy=Gtk.PolicyType.NEVER)
        self.guide_scroll.set_propagate_natural_height(True)
        self.guide_scroll.set_child(self.guide)
        self.content.append(self.guide_scroll)
        self.paint_stage.paint_guards = (self.lesson_top, self.footer, self.guide, self.details,
                                         self.theory_rail, self.diagnostic)
        self.guide.paint(self.live_guide_profile(), "RU" if host.layout == "RU" else "EN")
        self.set_desktop_classes()
        for widget in (self.lesson_top, self.scene_row, self.footer, self.guide_scroll, self.details):
            widget.set_visible(False)
        # Size-dependent styles must be present in the first rendered frame,
        # before the slower engine poll can run. Surface layout notifications
        # also cover resizes without keeping an animation/frame clock alive.
        self.layout_surface = None
        self.layout_handler = 0
        self.connect("map", self.bind_window_layout)
        self.connect("unmap", self.unbind_window_layout)
        self.layout_guide()
        self.os_selector.grab_focus()

    def set_desktop_classes(self):
        selected = self.picker.get_selected()
        previous = self.classes[selected]["id"] if selected < len(self.classes) else None
        if previous in ("ubuntu", "windows"):
            previous = self.desktop_profile
        self.rebuilding_profile = True
        clear(self.class_cards)
        self.class_buttons = []
        self.classes = [item for item in self.all_classes
                        if item["id"] not in ("ubuntu", "windows") or item["id"] == self.desktop_profile]
        self.missions = [item for item in self.all_missions
                         if (item.get("desktopProfile") or self.desktop_profile) == self.desktop_profile]
        for i, item in enumerate(self.classes):
            control = button(item["title"], lambda i=i: self.picker.set_selected(i), "class-button")
            control.set_tooltip_text(item["description"])
            self.class_cards.append(expand(control))
            self.class_buttons.append(control)
        self.picker.set_model(Gtk.StringList.new([item["title"] for item in self.classes]))
        if self.classes:
            self.picker.set_selected(next((i for i, item in enumerate(self.classes) if item["id"] == previous), 0))
        self.rebuilding_profile = False
        self.begin.set_sensitive(bool(self.classes))
        self.describe()

    def change_desktop_profile(self, *_):
        chosen = "windows" if self.os_selector.get_selected() == 1 else "ubuntu"
        if chosen == self.desktop_profile or self.active:
            return
        catalog = self.host.call("lab-catalog", desktopProfile=chosen)
        updated = self.host.call("settings", desktopProfile=chosen) if catalog else None
        if not updated or updated.get("desktopProfile") != chosen:
            self.os_selector.set_selected(self.desktop_profile == "windows")
            return
        self.desktop_profile = chosen
        self.host.library = updated
        self.all_classes = catalog["classes"]
        self.all_missions = catalog.get("missions", [])
        self.set_desktop_classes()

    def toggle_goal_details(self, options):
        options.popdown()
        self.toggle_details()

    def restore_work_area_focus(self, *_):
        if (self.active and self.state and not self.state["paused"] and not self.transition_visible
                and not self.state.get("limitDecisionPending") and not self.save_pending
                and self.host.window.is_active()):
            (self.exam_sheet if self.exam_mode else self.desktop).grab_focus()

    def toggle_terminal_theory(self):
        if (self.active and self.state and self.state.get("commandTheory") and not self.state["paused"]
                and not self.save_pending and not self.state.get("limitDecisionPending")):
            self.theory_choice = not self.theory_rail.get_visible()
            self.update_terminal_theory(self.state)
            self.desktop.grab_focus()

    def update_terminal_theory(self, state):
        card = state.get("commandTheory")
        self.theory_button.set_visible(bool(card))
        self.theory_button.set_sensitive(not state.get("paused", False))
        expanded = self.theory_choice if self.theory_choice is not None else state.get("showGuide", True)
        self.theory_rail.set_visible(bool(card and expanded))
        if not card:
            self.theory_signature = None
            return
        width = max(180, min(268, self.host.window.get_width() // 4))
        if self.theory_rail.get_size_request()[0] != width:
            self.theory_rail.set_size_request(width, -1)
        signature = (card["shell"], card["title"], card["why"], card["observe"], expanded)
        if self.theory_signature == signature:
            return
        self.theory_signature = signature
        self.theory_shell.set_label("ТЕОРИЯ   /   " + card["shell"])
        self.theory_title.set_label(card["title"])
        self.theory_why.set_label(card["why"])
        self.theory_observe.set_label(card["observe"])
        self.theory_button.set_label("Скрыть теорию" if expanded else "Теория")
        self.theory_button.set_tooltip_text(self.theory_button.get_label() + " · " +
                                           physical_key_hint("F2", self.host.library))
        self.theory_rail.get_vadjustment().set_value(0)

    def toggle_details(self):
        opened = not self.details.get_reveal_child()
        self.details.set_reveal_child(opened)
        self.details.set_visible(opened)
        if opened and self.state:
            self.render(self.state)
        self.desktop.grab_focus()

    def live_guide_profile(self):
        library = self.host.library
        return dict(library, showKeys=library.get("liveShowKeys", False),
                    showHands=library.get("liveShowHands", False))

    def bind_window_layout(self, *_):
        self.unbind_window_layout()
        self.layout_surface = self.host.window.get_surface()
        if self.layout_surface:
            self.layout_handler = self.layout_surface.connect_after("layout", lambda *_: self.layout_guide())
        self.layout_guide()

    def unbind_window_layout(self, *_):
        if self.layout_surface and self.layout_handler:
            self.layout_surface.disconnect(self.layout_handler)
        self.layout_surface = None
        self.layout_handler = 0

    def layout_guide(self):
        window_width, window_height = self.host.window.get_width(), self.host.window.get_height()
        compact_height = window_height <= 680
        if compact_height != self.has_css_class("compact-height"):
            if compact_height:
                self.add_css_class("compact-height")
            else:
                self.remove_css_class("compact-height")
        visible = (self.active and not self.exam_mode and not self.transition_visible
                   and (self.guide.show_keys or self.guide.show_hands))
        self.guide_scroll.set_visible(visible)
        short_window = window_height <= 510
        if short_window != self.has_css_class("short-live-window"):
            self.task.set_lines(1 if short_window else 2)
            if short_window:
                self.add_css_class("short-live-window")
            else:
                self.remove_css_class("short-live-window")
        compact = visible and short_window
        if compact != self.guide.has_css_class("compact-guide"):
            self.desktop.set_size_request(380, 135 if compact else 180)
            self.guide_scroll.set_policy(
                Gtk.PolicyType.AUTOMATIC, Gtk.PolicyType.AUTOMATIC if compact else Gtk.PolicyType.NEVER)
            if compact:
                self.guide.add_css_class("compact-guide")
            else:
                self.guide.remove_css_class("compact-guide")
        width = self.guide_scroll.get_width() if compact else window_width
        self.guide.reflow(width or window_width, compact)

    def describe(self):
        index = self.picker.get_selected()
        if not self.rebuilding_profile and index < len(self.classes):
            selected = self.classes[index]
            for index, item in enumerate(self.class_buttons):
                item.remove_css_class("selected")
                if index == self.picker.get_selected():
                    item.add_css_class("selected")
            app = selected["id"]
            level = self.level.get_selected()
            guidance = "guided" if self.mode.get_selected() == 0 else "independent"
            catalog = self.host.call("lab-catalog") or {}
            description = selected["description"]
            advice = next((r for r in catalog.get("recommendations", []) if r.get("app") == app
                           and (r.get("desktopProfile") or self.desktop_profile) == self.desktop_profile), None)
            if advice and advice.get("reason", "").strip():
                suggested = advice.get("level")
                title = (f"Рекомендуемый уровень: {self.level_titles[suggested]}. "
                         if type(suggested) is int and 0 <= suggested < len(self.level_titles) else "")
                description += "\n" + title + advice["reason"]
            self.summary.set_label(description)
            self.choices = [("", "Подобрать поручение")]
            self.choices.extend((m["id"], m["title"]) for m in self.missions if m["app"] == app and m["level"] == level)
            self.mission_picker.set_model(Gtk.StringList.new([title for _, title in self.choices]))
            self.mission_picker.set_selected(0)

    def hardware_setting(self):
        profile = "matebook-d16" if self.keyboard_profile.get_selected() == 0 else "standard"
        mode = "hotkeys" if self.fn_mode.get_selected() == 0 else "functions"
        updated = self.host.call("settings", keyboardProfile=profile, fnMode=mode)
        if updated:
            self.host.library = updated
            if self.state:
                self.render(self.state)

    def toggle_diagnostic(self):
        self.show_diagnostic = not self.show_diagnostic
        self.diagnostic.set_visible(self.show_diagnostic and self.active)
        self.update_diagnostic()

    def update_diagnostic(self):
        key, code = self.last_physical
        self.diagnostic.set_label("Получено: " + key_label(key or "—") +
                                  (f" · код {code}" if code is not None else ""))

    def reference_lesson_panel(self, title, subtitle, result=None, completed=False):
        panel = box(gap=14)
        panel.add_css_class("reference-modal-panel")
        panel.set_valign(Gtk.Align.CENTER)
        panel.set_margin_top(11)
        panel.set_margin_bottom(11)
        panel.set_margin_start(14)
        panel.set_margin_end(14)
        headline = text(title, "reference-modal-title")
        summary = expand(add(box(gap=3), headline, text(subtitle, "reference-modal-subtitle", wrap=True)))
        if completed:
            icon = ReferenceGlyph("check", 34)
            icon.add_css_class("reference-result-check")
            panel.append(add(row(13), icon, summary))
        else:
            panel.append(summary)
        if result is not None:
            seconds = max(0, int(result.get("seconds", 0)))
            solved = result.get("solved", 0)
            rate = f"{solved * 60 / max(1, seconds):.0f} д/мин"
            metrics = Gtk.Grid(column_homogeneous=True, column_spacing=8)
            for i, (name, value, tone) in enumerate((("Время", f"{seconds//60:02}:{seconds%60:02}", "time"),
                     ("Действия", str(solved), "count"), ("Темп", rate, "speed"))):
                metrics.attach(result_stat(name, value, tone), i, 0, 1, 1)
            panel.append(metrics)
            if demonstrations := result.get("simulatedWindowSwitches", 0):
                panel.append(text(f"Учебные переключения без зачёта клавиш: {demonstrations}.",
                                  "reference-modal-subtitle", wrap=True))
        return panel

    def add_reference_modal(self, panel):
        scroller = scroll(panel)
        scroller.set_size_request(max(440, min(674, self.host.window.get_width() - 35)), -1)
        scroller.set_halign(Gtk.Align.CENTER)
        scroller.set_vexpand(True)
        scroller.set_overlay_scrolling(False)
        self.modal_layer.append(scroller)
        self.modal_layer.set_visible(True)

    @staticmethod
    def append_summary_chart(panel, result):
        duration = max(1, result.get("seconds", 0))
        stride = max(1, (duration + 599) // 600)
        per_bin = {}
        errors = set()
        for point in result.get("series", []):
            index = point["second"] // stride
            if point["correct"]:
                per_bin[index] = per_bin.get(index, 0) + 1
            else:
                errors.add(index)
        points = []
        for index in range(duration // stride + 1):
            start = max(0, index - 4 // stride)
            end = min(duration + 1, (index + 1) * stride)
            count = sum(per_bin.get(i, 0) for i in range(start, index + 1))
            points.append((end - 1, count * 60 / (end - start * stride), index in errors))
        panel.append(series_chart(points, "Действий/мин", lambda count: f"{count:g} с",
                                  "Темп и ошибки занятия"))
        legend = row(17, "stamina-legend")
        legend.set_halign(Gtk.Align.CENTER)
        add(legend, text("● Темп", "stamina-legend-speed"),
            text("● Ошибки", "stamina-legend-error"))
        panel.append(legend)

    def show_pause_modal(self):
        can_demo = bool((self.state or {}).get("canSimulateWindowSwitch"))
        can_retry = bool((self.state or {}).get("canRetryStep"))
        notice = self.pause_notice
        if can_demo:
            reason = notice or self.window_switch_reason or "Система может перехватить сочетание."
            notice = reason + " Учебное переключение не засчитывает сочетание."
        signature = (notice, can_retry, can_demo)
        if self.pause_actions and self.modal_layer.get_visible() and signature == self.pause_signature:
            if self.host.window.get_focus() not in self.pause_actions:
                self.pause_actions[0].grab_focus()
            return  # A normal state refresh must not reset the selected modal action.
        self.settings_menu.popdown()
        self.content.set_sensitive(False)
        self.modal_layer.add_css_class("practice-pause-layer")
        clear(self.modal_layer)
        destination = "в каталог"
        resume = button("Продолжить", self.acquire, "reference-primary")
        resume.set_tooltip_text("Продолжить · Пробел")
        back = button("В каталог", self.host.return_live_catalog)
        restart = button("Начать сначала", self.replay)
        finish = button("Завершить", self.stop)
        demo = button("Учебное переключение", self.demonstrate_window_switch, "reference-quiet") if can_demo else None
        retry = button("Повторить шаг", self.retry_step, "reference-quiet") if can_retry else None
        if retry:
            retry.set_tooltip_text("Восстановить начало текущего шага и сохранить пройденные шаги")
        self.pause_signature = signature
        self.pause_actions = tuple(action for action in (resume, retry, demo, back, restart, finish) if action)
        self.modal_layer.append(pause_panel(resume, destination, back, restart, finish, notice=notice,
                                            extra=tuple(action for action in (retry, demo) if action)))
        self.modal_layer.set_visible(True)
        self.host.window.set_focus_visible(True)
        resume.grab_focus()

    def retry_step(self):
        if (not self.active or self.save_pending or self.waiting_capture or self.limit_resume_wait
                or not self.state["paused"] or not self.state.get("canRetryStep")):
            return
        state = self.host.call("lab-retry-step")
        if not state:
            self.pause_notice = "Не удалось восстановить шаг. Попробуйте ещё раз."
            self.show_pause_modal()
            return
        self.pause_notice = state.get("saveError") or state.get("status", "")
        self.desktop.reset_step_view()
        self.render(state)
        if self.pause_actions:
            self.pause_actions[0].grab_focus()

    def leave_pause_modal(self):
        self.modal_layer.remove_css_class("practice-pause-layer")
        if self.pause_actions:
            self.pause_actions = ()
            self.pause_notice = ""
            self.content.set_sensitive(True)

    def step_pause_focus(self, backwards):
        focus = self.host.window.get_focus()
        actions = self.pause_actions
        if focus in actions:
            index = (actions.index(focus) + (-1 if backwards else 1)) % len(actions)
        else:
            index = 0
        self.host.window.set_focus_visible(True)
        actions[index].grab_focus()

    def show_limit_choice(self, error=""):
        reason = (self.state or {}).get("limitReached")
        signature = ("choice", reason, error)
        if self.limit_modal_signature == signature:
            return
        self.settings_menu.popdown()
        self.limit_modal_signature = signature
        self.waiting_capture = False
        self.release_capture()
        self.leave_pause_modal()
        self.content.set_sensitive(False)
        clear(self.modal_layer)
        explanation = "Можно остановиться здесь или закончить текущую миссию без дополнительного лимита."
        title = {"timer": "Время вышло", "actions": "Лимит действий достигнут"}.get(reason, "Лимит достигнут")
        panel = self.reference_lesson_panel(title, explanation)
        panel.set_focusable(True)
        if error:
            panel.append(text(error, "bad", wrap=True))
        panel.append(text("Tab — выбрать действие · Enter — подтвердить", "reference-modal-subtitle", wrap=True))
        actions = row(8, "reference-modal-actions")
        actions.set_halign(Gtk.Align.CENTER)
        finish = button("Завершить занятие", lambda: self.choose_limit("finish"))
        extend = button("Доработать миссию", lambda: self.choose_limit("continue"), "reference-primary")
        self.limit_actions = (finish, extend)
        panel.append(add(actions, finish, extend))
        self.add_reference_modal(panel)
        # Focus the panel, not a choice: a key already in flight when the
        # limit arrived must not accidentally confirm a default action.
        panel.grab_focus()

    def choose_limit(self, choice):
        if not self.active or self.save_pending or not self.state.get("limitDecisionPending"):
            return
        if choice == "finish":
            self.stop(finish_limit=True)
            return
        state = self.host.call("lab-limit-choice", choice="continue")
        if not state or state.get("limitDecisionPending") or not state.get("finishingMission"):
            if state:
                self.state = state
            self.show_limit_choice((state or {}).get("saveError") or "Не удалось сохранить выбор. Повторите действие.")
            return
        self.state = state
        self.limit_resume_wait = True
        self.limit_modal_signature = ("release", "")
        self.limit_actions = ()
        self.host.message()
        clear(self.modal_layer)
        panel = self.reference_lesson_panel(
            "Доработка миссии", "Отпустите клавиши. Работа продолжится с того же места.")
        self.add_reference_modal(panel)
        GLib.timeout_add(25, self.resume_limit_after_release)

    def resume_limit_after_release(self):
        if not self.active or self.host.lab is not self or not self.limit_resume_wait or self.save_pending:
            return GLib.SOURCE_REMOVE
        if self.physical_down or not self.host.window.is_active():
            return GLib.SOURCE_CONTINUE
        self.limit_resume_wait = False
        self.limit_modal_signature = None
        self.content.set_sensitive(True)
        self.acquire()
        return GLib.SOURCE_REMOVE

    def start(self):
        if self.active or not self.classes or not self.host.ensure_menu_engine():
            return
        self.result = False
        self.content.set_can_focus(True)
        if not self.host.refresh():
            return
        app = self.classes[self.picker.get_selected()]["id"]
        mission = self.choices[self.mission_picker.get_selected()][0]
        budget = ({} if self.default_course_budget else
                  {"seconds": self.time_limits[self.time_limit.get_selected()],
                   "actionLimit": self.action_limits[self.limit.get_selected()]})
        exam_sheet = self.route_kind == "exam"
        options = dict(app=app, mode="drill" if exam_sheet else "sandbox", level=self.level.get_selected(), mission=mission,
                       singleSession=True, routeKind=self.route_kind, examMode=self.exam_mode,
                       adaptiveGuide=self.adaptive_guide, learningCycle=(self.adaptive_guide or self.route_kind in ("circle", "recorded-loop")) and not self.exam_requested, softFinish=True, combinedLimits=True, nativeEnglishInput=True,
                       desktopProfile=self.desktop_profile, explicitTransitions=True,
                       guidance="guided" if self.mode.get_selected() == 0 else "independent", **budget)
        self.state = self.host.call("lab-start", **options)
        if not self.state:
            return
        self.active = True
        self.arcade.reset()
        self.paint_stage.reset()
        self.paint_toggle.set_active(self.host.library.get("typingPaint", False))
        self.paint_stage.set_paint(self.paint_toggle.get_active())
        self.host.set_lesson_header(True)
        self.add_css_class("reference-live")
        self.action_icon.name = app
        self.action_icon.cached_key = None
        self.action_icon.queue_draw()
        self.prep.set_visible(False)
        for widget in (self.lesson_top, self.scene_row, self.footer):
            widget.set_visible(True)
        self.desktop.set_size_request(380, 180)
        self.settings_menu.set_visible(not self.exam_mode)
        if exam_sheet:
            self.lesson_top.set_visible(False)
            self.scene_row.set_visible(False)
            self.exam_sheet.set_visible(True)
            self.exam_sheet.grab_focus()
        else:
            self.desktop.grab_focus()
        if self.state.get("startBlocked"):
            self.show_save_retry(show=False, on_saved=self.start)
            return
        self.render(self.state)
        if self.active and not self.state.get("limitDecisionPending"):
            self.acquire()

    def acquire(self):
        if (not self.active or self.waiting_capture or self.save_pending or self.limit_resume_wait
                or (self.state or {}).get("limitDecisionPending") or self.transition_visible):
            return
        keyboard = self.host.window.get_display().get_default_seat().get_keyboard()
        modifiers = keyboard.get_modifier_state() if keyboard else Gdk.ModifierType(0)
        if modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK |
                        Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK):
            self.pause_notice = "Отпустите Ctrl, Shift, Alt и ⊞ перед продолжением."
            self.show_pause_modal()
            return
        self.release_capture()
        surface = self.host.window.get_surface()
        if not isinstance(surface, Gdk.Toplevel):
            self.pause_notice = "Этот оконный сервер не передаёт системные клавиши."
            self.show_pause_modal()
            return
        if self.host.window.get_display().__gtype__.name == "GdkX11Display":
            # X11 has no shortcuts-inhibit consent. Accept keys delivered to
            # this focused window; never grab the whole keyboard. The window
            # manager can still keep its own global bindings.
            if self.host.window.is_active():
                self.window_only_keys = True
                self.resume_with_capture()
            return
        self.waiting_capture = True
        self.modal_layer.set_visible(False)
        self.surface = surface
        generation = self.capture_generation
        self.handler = surface.connect("notify::shortcuts-inhibited",
                                       lambda *_: GLib.idle_add(self.resolve_capture, generation))
        surface.inhibit_system_shortcuts(None)
        self.capture_timeout = GLib.timeout_add_seconds(15, self.capture_expired, generation)
        self.schedule_capture_denial(generation, 700)
        self.status.set_label("В диалоге GNOME разрешите перехват клавиш для учебного рабочего стола.")
        self.status.set_visible(True)
        GLib.idle_add(self.resolve_capture, generation)

    def resolve_capture(self, generation):
        if (self.host.focus_loss or generation != self.capture_generation or self.limit_resume_wait
                or (self.state or {}).get("limitDecisionPending")):
            return GLib.SOURCE_REMOVE
        if self.active and self.surface and self.surface.get_property("shortcuts-inhibited") and self.host.window.is_active():
            self.resume_with_capture()
        elif self.active and self.state and not self.state["paused"] and not self.waiting_capture:
            self.pause_run("Система вернула горячие клавиши. Разрешите их захват, чтобы продолжить.")
        return GLib.SOURCE_REMOVE

    def resume_with_capture(self):
        self.window_switch_reason = ""
        self.waiting_capture = False
        self.clear_capture_timers()
        state = self.host.call("lab-resume")
        if not state:
            self.release_capture()
            self.pause_notice = "Не удалось продолжить занятие. Попробуйте ещё раз."
            self.show_pause_modal()
            return
        self.render(state)
        if self.active and not state["paused"] and not state.get("limitDecisionPending"):
            (self.exam_sheet if self.state.get("routeKind") == "exam" else self.desktop).grab_focus()

    def schedule_capture_denial(self, generation, delay):
        if generation == self.capture_generation and not self.capture_denied_timer:
            self.capture_denied_timer = GLib.timeout_add(delay, self.check_denied, generation)

    def check_denied(self, generation):
        if generation != self.capture_generation:
            return GLib.SOURCE_REMOVE
        self.capture_denied_timer = 0
        if self.active and self.waiting_capture and self.host.window.is_active() and self.surface and not self.surface.get_property("shortcuts-inhibited"):
            self.waiting_capture = False
            self.release_capture()
            if (self.state or {}).get("canSimulateWindowSwitch"):
                self.window_switch_reason = "Передача системных клавиш не разрешена."
            self.pause_notice = "Захват клавиш отклонён. Нажмите «Продолжить», чтобы повторить."
            self.show_pause_modal()
        return GLib.SOURCE_REMOVE

    def capture_expired(self, generation):
        if generation != self.capture_generation:
            return GLib.SOURCE_REMOVE
        self.capture_timeout = 0
        if self.waiting_capture and self.host.window.is_active():
            self.waiting_capture = False
            self.release_capture()
            if (self.state or {}).get("canSimulateWindowSwitch"):
                self.window_switch_reason = "Передача системных клавиш не разрешена."
            self.pause_notice = "Захват клавиш не разрешён. Нажмите «Продолжить», чтобы повторить."
            self.show_pause_modal()
        return GLib.SOURCE_REMOVE

    def clear_capture_timers(self):
        for timer in ("capture_timeout", "capture_denied_timer"):
            source = getattr(self, timer)
            if source:
                GLib.source_remove(source)
                setattr(self, timer, 0)

    def release_capture(self):
        # GLib may already have dispatched a notification from the old
        # surface; it cannot resolve or deny the newer request.
        self.capture_generation += 1
        self.clear_capture_timers()
        if self.surface:
            self.surface.disconnect(self.handler)
            self.surface.restore_system_shortcuts()
        self.surface = self.handler = None
        self.window_only_keys = False
        self.pressed.clear()

    def pause_run(self, message=""):
        self.host.focus_loss = None
        if (not self.active or self.save_pending or self.limit_resume_wait
                or (self.state or {}).get("limitDecisionPending") or self.transition_visible):
            return
        self.settings_menu.popdown()
        if message or not self.state.get("paused"):
            self.pause_notice = message
        state = self.host.call("lab-pause")
        self.waiting_capture = False
        self.release_capture()
        if state:
            self.render(state)

    def forget_physical_keys(self):
        if (self.active and (self.state or {}).get("canSimulateWindowSwitch") and
                self.pressed & {"LAlt", "RAlt", "LSuper", "RSuper"}):
            self.window_switch_reason = "Тренажёр потерял фокус, не получив сочетание."
        self.physical_down.clear()

    def focus(self, active):
        if not active:
            self.forget_physical_keys()
            if self.active and self.limit_resume_wait:
                # We cannot observe releases while another window owns input.
                # Require an intentional normal-pause resume instead of
                # automatically treating the emptied local key set as safe.
                self.limit_resume_wait = False
                self.limit_modal_signature = None
                self.content.set_sensitive(True)
                self.render(self.state)
                return
        if not self.active:
            return
        if active:
            if self.waiting_capture:
                generation = self.capture_generation
                GLib.idle_add(self.resolve_capture, generation)
                self.schedule_capture_denial(generation, 300)
        elif not self.waiting_capture:
            self.pause_run()

    def toggle_pause(self):
        if self.state and self.state["paused"]:
            self.acquire()
        else:
            self.pause_run()

    def bindings(self):
        task = (self.state or {}).get("task") or {}
        tokens = task.get("keys", "").replace(" → ", "+").split("+")
        reserve_f8 = (self.state or {}).get("scene", {}).get("diagnosticWorkspace")
        return ("F6" if reserve_f8 or "F8" in tokens else "F8", "F9" if "F10" in tokens else "F10")

    def live_expects_escape(self):
        if self.state and "sceneUsesEscape" in self.state:
            return self.state["sceneUsesEscape"]
        task = (self.state or {}).get("task") or {}
        return "Esc" in (task.get("physicalKeys") or task.get("keys") or "").replace(" → ", "+").split("+")

    def demonstrate_window_switch(self):
        if (not self.active or not self.state.get("canSimulateWindowSwitch") or not self.host.window.is_active()
                or self.save_pending or self.waiting_capture or self.limit_resume_wait
                or self.state.get("limitDecisionPending")):
            return
        response = self.host.call("lab-switch-demonstration")
        if response:
            self.render(response)
        if self.active and not self.state["paused"]:
            self.desktop.grab_focus()

    def apply_notebook_command(self, action, cell, offset=-1):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call("lab-notebook-action", action=action, cell=cell, offset=offset)
        if response:
            self.render(response)

    def apply_editor_list_command(self, command, action, **target):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call(command, action=action, **target)
        if response:
            self.render(response)

    def apply_explorer_command(self, action, path):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call("lab-explorer-action", action=action, path=path)
        if response:
            self.render(response)

    def apply_chrome_surface_command(self, action, owner, slot):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call("lab-browser-surface-action", action=action, owner=owner, slot=slot)
        if response:
            self.render(response)

    def apply_browser_history_command(self, action, path):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call("lab-browser-history-focus", action=action, path=path)
        if response:
            self.render(response)

    def apply_browser_tab_command(self, action, index):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call("lab-browser-tab-search", action=action, index=index)
        if response:
            self.render(response)

    def key_down(self, key, character, modifiers=Gdk.ModifierType(0), keycode=None):
        if self.settings_menu.get_popover().get_mapped():
            return False  # Settings keyboard navigation is not lesson input.
        has_modifiers = bool(modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK |
                                         Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK))
        if self.transition_visible and not self.save_pending:
            if key in self.physical_down:
                return True
            if key == "Esc" and not has_modifiers:
                self.host.return_live_catalog()
                return True
            if key in ("Enter", "Space") and not has_modifiers:
                self.physical_down.add(key)
                return False
            return key != "Tab"
        repeat = bool(key) and key in self.physical_down
        if key:
            self.physical_down.add(key)
        editing_repeat = key in ("Left", "Right", "Up", "Down", "Home", "End", "PageUp", "PageDown", "Backspace", "Delete")
        printable_repeat = bool(character) and character.isprintable()
        exam = self.exam_mode
        if repeat and (not self.active or exam or self.state["paused"] or key not in self.pressed
                       or not (editing_repeat or printable_repeat)):
            return True
        if self.active and key:
            self.last_physical = (key, keycode)
            self.update_diagnostic()
        if not self.active:
            if self.result and exam and key == "Esc" and not has_modifiers:
                self.host.return_live_catalog()
                return True
            if self.result and key in ("Space", "F5") and not has_modifiers:
                if key == "Space" and inside_widget(self.host.window.get_focus(), self.modal_layer):
                    return False
                self.replay()
                return True
            if key in ("Space", "F5") and not self.result and not has_modifiers:
                if key == "Space" and isinstance(self.host.window.get_focus(), (Gtk.Button, Gtk.DropDown)):
                    return False
                self.start()
                return True
            return False
        pause_key, finish_key = self.bindings()
        if key == "Esc" and not has_modifiers and self.state["paused"]:
            self.host.return_live_catalog()
            return True
        if self.save_pending:
            if key == finish_key and not has_modifiers:
                self.retry_save()
                return True
            return key not in ("Enter", "Space", "Tab")
        if self.limit_resume_wait:
            return True
        if self.state.get("limitDecisionPending"):
            if key == "Tab":
                return False  # Let GTK navigate the two explicit choices.
            focused = self.host.window.get_focus()
            return not (key in ("Space", "Enter") and not has_modifiers
                        and self.physical_down <= {key} and focused in self.limit_actions)
        if not exam and not self.state["paused"] and self.desktop.workspace_menu_open():
            if not has_modifiers:
                if key == "Esc":
                    self.desktop.close_workspace_menus()
                elif key in ("Up", "Down", "Enter"):
                    self.desktop.notebook_viewport_key(key)
            return True
        if (not exam and key == "F2" and not has_modifiers and not self.state["paused"] and self.state.get("commandTheory")
                and "F2" not in self.state.get("task", {}).get("keys", "").split("+")):
            self.toggle_terminal_theory()
            return True
        if not exam and key == "F1" and not has_modifiers and not self.state.get("showGuide", True) and not self.state["paused"]:
            self.render(self.host.call("lab-hint"))
            return True
        if key == "Esc" and not has_modifiers:
            if (not exam and not self.state["paused"] and not self.state.get("editorClosePending")
                    and self.desktop.notebook_viewport_key("Esc")):
                return True
            if not self.live_expects_escape():
                self.pause_run()
                return True
        if not exam and key == pause_key and not has_modifiers:
            self.toggle_pause()
            return True
        if not exam and key == finish_key and not has_modifiers:
            self.stop()
            return True
        if self.state["paused"]:
            if self.pause_actions and self.modal_layer.get_visible() and key == "Tab":
                if not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK):
                    self.step_pause_focus(bool(modifiers & Gdk.ModifierType.SHIFT_MASK))
                return True
            if key == "Space" and not has_modifiers:
                if inside_widget(self.host.window.get_focus(), self.modal_layer):
                    return False
                self.acquire()
            if key == "Enter":
                # Enter is common in exercises. Only explicit secondary actions
                # use it on pause; Resume intentionally uses Space or the pause key.
                return self.host.window.get_focus() not in self.pause_actions[1:]
            return key in ("Space", pause_key, finish_key)
        if not self.window_only_keys and (not self.surface or not self.surface.get_property("shortcuts-inhibited")):
            self.pause_run("Захват клавиш прерван. Разрешите его, чтобы продолжить.")
            return True
        if key in ("Enter", "Space") and not has_modifiers and self.window_switch_demo.get_mapped() and (
                self.host.window.get_focus() == self.window_switch_demo):
            return False
        notebook_modifiers = Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK
        if not exam and not self.state.get("editorClosePending") and not (modifiers & notebook_modifiers) and self.desktop.notebook_viewport_key(
                key, shift=bool(modifiers & Gdk.ModifierType.SHIFT_MASK)):
            return True
        self.pressed.add(key)
        if key == "Print" and not exam:
            active_only = (self.state.get("scene", {}).get("debugDay") and
                           bool(self.pressed & {"LAlt", "RAlt"}))
            character = self.desktop.capture_png(active_only=active_only)
        state = self.host.call("lab-key", key=key, pressed=True, text=character,
                               nativeLayout=self.host.layout)
        if state:
            self.render_input(state, space=key == "Space" and not has_modifiers)
        return True

    def key_up(self, key):
        self.physical_down.discard(key)
        if self.active and key in self.pressed:
            self.pressed.remove(key)
            if not self.state["paused"]:
                state = self.host.call("lab-key", key=key, pressed=False, text="")
                if state:
                    self.render_input(state)

    def render_input(self, state, *, space=False):
        action = command_paint_action(state["solved"], state["errors"], self.state["solved"],
                                      self.state["errors"], space=space)
        self.host.workout_feedback_action(self.paint_stage, action)
        self.render(state)

    def aid(self, key, enabled):
        field = {"keys": "liveKeys", "hands": "liveHands", "mistakes": "mistakeKeys"}[key]
        result = self.host.call("settings", **{field: enabled})
        if result:
            self.host.library = result
            if self.state:
                self.render(self.state)

    @staticmethod
    def gesture_pieces(gesture):
        # Positions, not glyphs, distinguish the right-arrow key from a
        # sequence separator. Keep the canonical token for AT and matching.
        return tuple((part, bool(index % 2)) for index, part in
                     enumerate(re.split(r" (\+|→) ", gesture))) if gesture else ()

    @property
    def exam_mode(self):
        return self.route_kind == "exam" or self.exam_requested or bool((self.state or {}).get("examMode"))

    @staticmethod
    def exam_notice(state):
        used = state.get("examHintsUsed", 0)
        limit = state.get("examHintLimit", 3)
        errors = state.get("examStepErrors", 0)
        threshold = state.get("examAttemptsPerHint", 3)
        return f"Ошибки в задании: {errors} из {threshold}  ·  Подсказки: {used} из {limit}"

    def advance_scene(self):
        if not self.transition_visible or self.save_pending:
            return
        state = self.host.call("lab-advance-scene")
        if state:
            self.render(state)
            self.acquire()

    def render(self, state):
        self.state = state
        self.paint_stage.pause_paint(bool(state["paused"] or state.get("transitionPending")
                                         or state.get("limitDecisionPending") or self.save_pending
                                         or self.limit_resume_wait))
        if state["paused"] or state["finished"] or state.get("transitionPending") or state.get("limitDecisionPending"):
            self.desktop.close_workspace_menus()
        if self.save_pending or self.limit_resume_wait:
            return
        exam = self.exam_mode
        circle = state.get("routeKind") == "circle"
        recorded = state.get("routeKind") == "recorded-loop"
        self.circle_progress.set_visible(circle or recorded)
        if circle:
            prefix = "" if exam else "∞   "
            self.circle_progress.set_label(f'{prefix}Эпизодов: {state.get("circleCompleted", 0)}')
        elif recorded:
            self.circle_progress.set_label(f'Кругов: {state.get("recordedLaps", 0)}')
        bounded_course = state.get("routeKind") == "course" and state.get("actionLimit", 0) > 0
        total = state.get("actionLimit" if bounded_course else "scenarioLength", 0)
        complete = state.get("solved" if bounded_course else "scenarioCompletedGoals", 0)
        if state.get("routeKind") == "exam":
            complete = max(0, state["scenarioStep"] - 1)
        fraction = min(1.0, complete / max(1, total))
        level = self.level.get_selected()
        self.lesson_meter.update(fraction, level)
        self.host.practice_effect(self.arcade, state.get("solved", complete), state.get("errors", 0), fraction, level,
                                  active=not state["paused"], command=True)
        bind_name(self.lesson_meter, "Прогресс занятия" if bounded_course else "Прогресс упражнения")
        if state["finished"]:
            self.transition_visible = False
            self.transition_bar.set_visible(False)
            self.footer.set_sensitive(True)
            self.stop()
            return
        if state.get("transitionPending"):
            if not self.transition_visible:
                self.transition_visible = True
                self.settings_menu.popdown()
                self.waiting_capture = False
                self.release_capture()
                self.leave_pause_modal()
            self.details.set_visible(False)
            self.modal_layer.set_visible(False)
            self.transition_bar.set_visible(True)
            self.lesson_top.set_visible_child(self.transition_bar)
            self.footer.set_sensitive(False)
            save_error = state.get("saveError")
            detail = (f"Не удалось сохранить эпизод. {save_error} Повторите переход." if save_error
                      else state.get("scenario") or "Результат последнего действия виден в окне.")
            self.transition_detail.set_label(detail)
            self.transition_detail.set_tooltip_text(detail)
            next_title = state.get("transitionNextTitle")
            self.transition_next.set_tooltip_text(next_title or "Открыть следующую учебную сцену")
            self.desktop.update(state["scene"])
            self.layout_guide()
            if self.host.window.get_focus() not in (self.transition_next, self.transition_finish):
                self.transition_next.grab_focus()
            return
        if self.transition_visible:
            self.transition_visible = False
            self.lesson_top.set_visible_child(self.goal_frame)
            self.transition_bar.set_visible(False)
            self.footer.set_sensitive(True)
        task = state.get("task") or {}
        if state.get("routeKind") == "exam":
            title = state.get("scenario") or self.classes[self.picker.get_selected()]["title"]
            self.exam_step.set_label(f'{title}   /   Экзамен   ·   {state["scenarioStep"]} из {total}')
            self.exam_goal.set_label(task.get("title", ""))
            feedback = {"error": "Ответ не засчитан", "good": "Предыдущее действие выполнено"}
            initial = ("Отсчёт начнётся с первого верного действия" if state.get("waitingForInput")
                       else "Выполните действие")
            self.exam_feedback.set_label(feedback.get(state.get("feedback"), initial))
            hint = state.get("examHintKeys") or state.get("examHintText")
            self.status.set_label(("Подсказка: " + hint + "  ·  " if hint else "") + self.exam_notice(state))
            self.status.set_visible(not state["paused"])
            self.pause.set_tooltip_text("Пауза · Esc")
            self.pause.set_label("▶" if state["paused"] else "Ⅱ")
            if state["paused"] and not self.waiting_capture:
                self.show_pause_modal()
            else:
                self.leave_pause_modal()
                self.modal_layer.set_visible(False)
            return
        guided = not exam and state.get("showGuide", True)
        coach_prompt = state.get("coachPrompt") or ""
        self.task.set_label(task.get("title", "") if exam or guided else coach_prompt or state.get("phase", ""))
        context = state.get("phase") or state.get("scenario") or ""
        if state.get("learningCycle"):
            context = state["learningCaption"] + ("  ·  " + context if context else "")
        if exam:
            context = "Экзамен" + ("  /  " + context if context else "")
        self.scene_context.set_label(context if context != self.task.get_label() else "")
        hints = [task.get("hint", ""), (state.get("guide") or {}).get("note", "")] if guided else []
        authored_keys = task.get("keys", "")
        raw_keys = task.get("physicalKeys") or authored_keys
        gesture = raw_keys.replace("+", " + ") or task.get("text", "")
        if guided and not task.get("keys") and task.get("id", "").startswith("open-"):
            gesture = "⊞ → " + task["text"] + " → Enter"
        elif guided and task.get("id") == "command/delivery-read-match":
            gesture = ("Get-Content" if state.get("desktopProfile") == "windows" else "cat") + " [CSV]"
        elif guided and task.get("id") == "command/filter-incident":
            gesture = "grep [ID] app.log"
        elif guided and task.get("id") == "command/powershell-incident":
            gesture = "Select-String [ID] sync.log"
        scene = state.get("scene") or {}
        active = next((w for w in scene.get("windows", ()) if w.get("active")), {})
        folder_tip = "Выберите папку стрелками или введите часть её имени."
        picking_folder = False
        if guided and task.get("id") == "circle-folder-open" and active.get("pickerMode") == "open-folders":
            choices = active.get("entries", ())
            index = active.get("optionIndex", 0)
            picking_folder = (not 0 <= index < len(choices) or
                              choices[index]["title"].casefold() != task["text"].casefold())
            if picking_folder:
                gesture = "↑ / ↓"
                self.task.set_label("Выберите папку «" + task["text"] + "»")
                self.scene_context.set_label((state["learningCaption"] + "  ·  " if state.get("learningCycle") else "") + folder_tip)
                self.scene_context.set_visible(True)
        if guided and active.get("focus") == "palette" and task.get("text") and authored_keys == "Enter":
            choices = active.get("entries", ())
            index = active.get("optionIndex", 0)
            selected = choices[index]["title"] if 0 <= index < len(choices) else ""
            if task["text"].casefold() not in selected.casefold():
                gesture = ""
                self.task.set_label("Найдите команду «" + task["text"] + "»")
                tip = "Введите часть названия или выберите строку стрелками" if choices else "Совпадений нет. Измените запрос"
                self.scene_context.set_label((state["learningCaption"] + "  ·  " if state.get("learningCycle") else "") + tip)
                self.scene_context.set_visible(True)
        if not guided:
            gesture = ""
        if exam:
            gesture = (state.get("examHintKeys") or state.get("examHintText") or "").replace("+", " + ")
        coach_reason = state.get("coachReason") or ""
        notes = [coach_reason] if coach_prompt else [*state.get("objectives", []), *hints, coach_reason]
        details = "\n".join(filter(None, [state.get("scenario", ""), *notes]))
        self.task.set_tooltip_text(None if exam else details)
        self.update_terminal_theory({} if exam else state)
        self.details_text.set_label("" if exam else details)
        self.hint_button.set_visible(not guided and not exam)
        tokens = self.gesture_pieces(gesture)
        if tokens != getattr(self, "gesture_signature", ()):
            self.gesture_signature = tokens
            self.gesture_tokens = tuple(token for token, _ in tokens)
            clear(self.gesture)
            for token, connector in tokens:
                label = key_label(token) if token in self.arrow_names or token in MODIFIERS else token
                tile = text(label, "reference-key-join" if connector else "reference-keycap")
                tile.set_ellipsize(Pango.EllipsizeMode.END)
                tile.set_max_width_chars(25 if len(tokens) == 1 else 11)
                explanation = self.arrow_names.get(token)
                if explanation:
                    bind_name(tile, explanation)
                tile.set_tooltip_text(None if exam else folder_tip if picking_folder else explanation or
                                      (display_chord(raw_keys, self.host.library) if raw_keys else token))
                tile.set_xalign(.5)
                self.gesture.append(tile)
        self.gesture.set_visible(bool(tokens))
        remaining = max(0, state.get("remaining", 180))
        budget = []
        if state.get("finishingMission"):
            budget.append("Доработка")
        else:
            if state.get("timeLimit"):
                minutes, seconds = divmod(int(remaining), 60)
                budget.append(f"{minutes:02}:{seconds:02}")
        self.timer.set_visible(bool(budget))
        self.timer.set_label(" · ".join(budget))
        self.timer.set_tooltip_text(
            ("Отсчёт начнётся с первого верного действия" if state.get("waitingForInput") else "Оставшееся активное время")
            if state.get("timeLimit") and not state.get("finishingMission") else None)
        status = state.get("status", "") or (task.get("hint", "") if guided else "")
        if exam:
            status = self.exam_notice(state)
        elif state["held"]:
            status += "  ·  Нажато " + " + ".join(key_label(k) for k in state["held"])
        self.status.set_label(status.replace("LSuper", "⊞").replace("RSuper", "⊞ прав.").replace("Super", "⊞"))
        # A global shortcut not delivered by X11 must never earn key credit.
        # The explicit demonstration has its own control and no key record.
        demo_available = not exam and self.window_only_keys and state.get("canSimulateWindowSwitch") and not state["paused"]
        self.window_switch_demo.set_visible(bool(demo_available))
        x11_reserved = self.window_only_keys and guided and (
            "Super" in authored_keys or authored_keys in ("Alt+Tab", "Alt+Shift+Tab", "Alt+F4", "Print", "Alt+Print")
            or task.get("id", "").startswith("open-"))
        important = state["paused"] or state.get("waitingForCommandChord") or state.get("feedback") in ("error", "layout", "simulation", "recovery")
        if not important and (x11_reserved or demo_available):
            self.status.set_label("X11: сочетание может перехватить система.")
        self.status.set_visible(exam or important or x11_reserved or demo_available)
        self.status.remove_css_class("bad")
        self.status.remove_css_class("good")
        if state.get("feedback") in ("error", "good"):
            self.status.add_css_class("bad" if state["feedback"] == "error" else "good")
        pause_key, finish_key = self.bindings()
        self.pause.set_tooltip_text(("Продолжить · Пробел" if state["paused"] else
                                     "Пауза · " + (physical_key_hint(pause_key, self.host.library) if self.live_expects_escape() else "Esc")))
        self.finish.set_tooltip_text("Результат · " + physical_key_hint(finish_key, self.host.library))
        show_alt_pause = not state["paused"] and state["scene"].get("diagnosticWorkspace")
        self.pause.set_label("▶" if state["paused"] else "Ⅱ F6" if show_alt_pause else "Ⅱ")
        bind_name(self.pause, "Продолжить" if state["paused"] else "Пауза · F6" if show_alt_pause else "Пауза")
        track = state.get("circleTrack")
        if track and self.action_icon.name != track:
            self.action_icon.name = track
            self.action_icon.cached_key = None
            self.action_icon.queue_draw()
        self.desktop.presentation_app = state["app"]
        self.desktop.update(state["scene"])
        self.update_diagnostic()
        self.diagnostic.set_visible(self.show_diagnostic and self.active and not exam)
        guide = {} if exam else state.get("guide") or {}
        steps = guide.get("steps") or [[]]
        actions = steps[0]
        targets = {item["key"]: item["finger"] for item in actions}
        notes = "  ·  ".join(f'{key_label(k)} — {FINGERS[f]}' for k, f in targets.items() if 0 <= f < len(FINGERS))
        miss = (state.get("lastKey") if not exam and state.get("feedback") == "error" and
                self.host.library.get("showMistakeKey", True) else None)
        scene = state["scene"]
        exercise_layout = scene.get("layout", "EN") if scene.get("layoutIsVirtual") else self.host.layout
        self.guide.paint(self.live_guide_profile(), exercise_layout, targets,
                         () if exam else state["held"], miss=miss, notes=notes, chosen=targets.values())
        self.layout_guide()
        if state.get("limitDecisionPending"):
            self.show_limit_choice(state.get("saveError") or "")
        elif state["paused"] and not self.waiting_capture:
            self.show_pause_modal()
        elif self.active:
            if not state["paused"]:
                self.leave_pause_modal()
            self.modal_layer.set_visible(False)

    def tick(self):
        self.layout_guide()
        if self.active and not self.save_pending and self.state and not self.state["paused"]:
            state = self.host.call("lab-state")
            if state:
                self.render(state)

    def show_save_retry(self, show, on_saved, finish_limit=False):
        self.save_pending = True
        self.retry_save = lambda: self.stop(show=show, on_saved=on_saved, retry=True,
                                            finish_limit=finish_limit)
        self.status.set_label("Не удалось сохранить занятие. Повторите сохранение.")
        self.status.set_visible(True)
        self.leave_pause_modal()
        clear(self.modal_layer)
        details = "Занятие осталось на паузе. Закройте другое окно тренажёра или проверьте доступ к папке профиля."
        panel = self.reference_lesson_panel("Прогресс не сохранён", details)
        retry = button("Повторить сохранение", self.retry_save, "reference-primary")
        panel.append(add(row(8), button("В каталог", self.host.return_live_catalog), retry))
        self.add_reference_modal(panel)
        retry.grab_focus()

    def leave(self):
        self.settings_menu.popdown()
        self.waiting_capture = False
        self.release_capture()
        self.active = False
        self.save_pending = False
        self.host.call("lab-leave")

    def stop(self, show=True, on_saved=None, retry=False, finish_limit=None):
        if self.active and not show:
            self.leave()
            if on_saved:
                on_saved()
            return True
        if not self.active or self.save_pending and not retry:
            return False
        self.settings_menu.popdown()
        if finish_limit is None:
            # Explicit Stop atomically distinguishes early finish from a limit
            # crossed since the last client poll. Close/navigation never choose.
            finish_limit = bool(show and not self.exam_mode and self.route_kind != "recorded-loop" and not self.transition_visible and
                                not (self.state or {}).get("finished"))
        self.waiting_capture = False
        self.limit_resume_wait = False
        self.paint_stage.pause_paint(True)
        self.release_capture()
        # Closing or navigating (show=False) checkpoints; only an explicit
        # Finish commits a result when waiting at the limit or extending.
        state = (self.host.call("lab-limit-choice", choice="finish") if finish_limit
                 else self.host.call("lab-stop"))
        if not state or not state.get("saved", False) or (finish_limit and not state.get("finished")):
            if state:
                self.state = state
                self.desktop.update(state["scene"])
            self.show_save_retry(show, on_saved, finish_limit)
            return False
        self.state = state
        self.transition_visible = False
        self.transition_bar.set_visible(False)
        self.footer.set_sensitive(True)
        self.limit_modal_signature = None
        self.limit_actions = ()
        self.leave_pause_modal()
        self.content.set_sensitive(True)
        self.save_pending = False
        self.retry_save = None
        self.active = False
        self.paint_stage.set_paint(False)
        self.paint_stage.reset()
        self.theory_button.set_visible(False)
        self.details.set_reveal_child(False)
        self.details.set_visible(False)
        self.theory_rail.set_visible(False)
        self.host.message()
        if on_saved:
            on_saved()
        if not show:
            return True
        result = self.host.call("lab-result")
        if not result:
            return True
        self.result = True
        clear(self.modal_layer)
        exam = result.get("examMode") or self.exam_mode
        completed = result.get("completed", False)
        title, subtitle = "Результат", self.state.get("scenario", "Практикум")
        if exam:
            title = ("Экзамен сдан" if result["examPassed"] else
                     "Экзамен не сдан" if completed or result.get("examFailed") else "Экзамен прерван")
            subtitle = (f'Верно {result["examCorrect"]} из {result["examTotal"]}. '
                        f'Для зачёта нужно {result["examRequired"]}.')
            if result.get("examFailed"):
                subtitle += " Лимит подсказок исчерпан."
        panel = self.reference_lesson_panel(title, subtitle, result, completed=result["examPassed"] if exam else completed)
        panel.add_css_class("amber-result")
        if exam:
            panel.add_css_class("result-passed" if result["examPassed"] else
                                "result-failed" if completed or result.get("examFailed") else "result-interrupted")
        if result.get("routeKind") == "recorded-loop":
            panel.append(text(f'Кругов пройдено: {result.get("recordedLaps", 0)}', "reference-modal-subtitle"))
        if receipt := result.get("sourceReview"):
            panel.append(text("Код сверки: " + receipt["code"] + "\n" + receipt["url"],
                              "reference-modal-subtitle", wrap=True))
        if disk_verdict := result.get("diskCapacityConclusion"):
            panel.append(text(disk_verdict, "reference-modal-subtitle", wrap=True))
        note = f'Ошибки: {result["errors"]}'
        if exam:
            note += f'    ·    Подсказки: {result.get("examHintsUsed", 0)} из 3'
            panel.append(text(note, "reference-modal-subtitle", wrap=True))
        else:
            note += f'    ·    Рекорд: {result.get("record", 0)}'
            if result.get("newRecord"):
                note += "    ·    Новый рекорд"
            analysis = add(box(gap=5), text(note, "reference-modal-subtitle", wrap=True))
            weak = result.get("weak", [])[:4]
            if weak:
                analysis.append(text("  ·  ".join(f'{item["title"]} ×{item["errors"]}' for item in weak),
                                     "reference-modal-subtitle", wrap=True))
            self.append_summary_chart(analysis, result)
            details = Gtk.Expander(label="Работа над ошибками")
            details.add_css_class("reference-result-details")
            details.set_child(analysis)
            panel.append(details)
        actions = row(8, "reference-modal-actions")
        actions.set_halign(Gtk.Align.CENTER)
        restart = button("Начать сначала", self.replay)
        restart.set_tooltip_text("Начать сначала · Пробел")
        back = button("В каталог", self.host.return_live_catalog,
                      "reference-quiet")
        add(actions, back, restart)
        panel.append(actions)
        # The result is modal even though it is drawn in an overlay.
        # Exclude the covered lesson subtree from GTK's focus traversal.
        self.content.set_can_focus(False)
        self.add_reference_modal(panel)
        restart.grab_focus()
        self.host.refresh()
        return True

    def replay(self):
        if self.active:
            self.stop(show=False, on_saved=self.replay)
            return
        if (self.state or {}).get("routeKind") == "circle":
            self.host.launch_circle(exam=self.exam_mode)
            return
        direct_module = self.direct_module
        selected_class = self.classes[self.picker.get_selected()]["id"]
        route_kind = (self.state or {}).get("routeKind", "")
        desktop_profile = self.desktop_profile
        selected_mode = self.mode.get_selected()
        selected_level = self.level.get_selected()
        def selection(widget, options, key):
            value = (self.state or {}).get(key)
            return options.index(value) if value in options else widget.get_selected()
        limit = selection(self.limit, self.action_limits, "actionLimit")
        time_limit = selection(self.time_limit, self.time_limits, "timeLimit")
        self.host.navigate("lab")
        self.host.lab.direct_module = direct_module
        self.host.lab.route_kind = route_kind
        self.host.lab.exam_requested = self.exam_mode
        self.host.lab.adaptive_guide = (self.state or {}).get("adaptiveGuide", False)
        self.host.lab.os_selector.set_selected(desktop_profile == "windows")
        class_index = next((i for i, item in enumerate(self.host.lab.classes) if item["id"] == selected_class), None)
        if class_index is None:
            return
        self.host.lab.picker.set_selected(class_index)
        self.host.lab.mode.set_selected(selected_mode)
        self.host.lab.level.set_selected(selected_level)
        self.host.lab.limit.set_selected(limit)
        self.host.lab.time_limit.set_selected(time_limit)
        mission = "" if route_kind == "course" else self.state.get("mission")
        for index, (identifier, _) in enumerate(self.host.lab.choices):
            if identifier == mission:
                self.host.lab.mission_picker.set_selected(index)
                break
        self.host.lab.start()


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--app-update-probe", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--smoke", metavar="PNG", help=argparse.SUPPRESS)
    parser.add_argument("--smoke-small", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--smoke-live", action="store_true", help=argparse.SUPPRESS)
    options = parser.parse_args()
    if options.app_update_probe:
        print(app_update.package_version())
        sys.exit(0)
    ordinary = app_update.ordinary_launch(sys.argv[1:], os.environ)
    if ordinary:
        selected = app_update.managed_entry(ROOT, app_update.package_version(), os.environ)
        if selected:
            redirected = app_update.run_new_copy(selected, sys.argv[1:])
            if redirected is not None:
                sys.exit(redirected)
    studio = Studio(options.smoke, (960, 600) if options.smoke_small else None, options.smoke_live,
                    updates=ordinary and os.environ.get("NABIRASHKA_UPDATE_OFFLINE") != "1")
    status = studio.run([sys.argv[0]])
    if studio.restart_entry:
        # Recheck the committed release on restart: it may have changed since
        # the download. The ordinary launcher already handles a failed handoff.
        os.environ.pop(app_update.HANDOFF, None)
        os.execv(sys.executable, [sys.executable, "-B", str(ROOT / "touch_typing.py"), *sys.argv[1:]])
    sys.exit(1 if studio.smoke_failure else status)
