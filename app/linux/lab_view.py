"""Native snapshots of simulated Ubuntu and Windows desktops and application windows."""
import base64
from datetime import datetime

import gi
gi.require_version("Gsk", "4.0")
from gi.repository import Gdk, Gio, GLib, Graphene, Gsk, Gtk, Pango
from lab_notebook import NB_A11Y, NotebookSurface
from studio_widgets import ViewSignals
from lab_browser import BrowserSurface
from lab_code_editor import CodeEditorSurface, editor_readout
from lab_desktop_shell import DesktopShellSurface
from lab_file_manager import FileManagerSurface
from lab_nautilus import file_readout
from lab_terminal_view import TerminalSurface
from lab_render import (CODE_FOCUS, CODE_SELECTION, CODE_SYNTAX, LIGHT_CODE_SYNTAX,
                        LIGHT_FOREGROUND, LIGHT_SURFACES, chrome_badge, ink, win_shell_glyph)
from lab_explorer import ExplorerSurface
from lab_editor_lists import EDITOR_CLOSE_CHOICES, EditorListsSurface

_GNOME_DARK_SURFACES = {
    '#ffffff':'#1c1c1e', '#ebebeb':'#353536', '#ededed':'#303032',
    '#ececec':'#303032', '#d8d8d8':'#444446', '#d4d4d4':'#4a4a4b',
    '#d9d9d9':'#4a4a4b', '#dedede':'#545456', '#e4e4e4':'#38383a',
    '#e7e7e7':'#454547', '#333336':'#eeeeef',
    '#68686a':'#909092', '#a1a1a1':'#89898b', '#fafafa':'#39393b', '#e9e9e9':'#505052',
    '#dbdbdb':'#515153', '#e5e5e5':'#515153', '#efefef':'#424244',
    '#bebec0':'#939395', '#e88d73':'#a8563b', '#ea8d74':'#a8563b',
    '#e5b6a9':'#94503a', '#e79c84':'#973f21', '#c8c8c8':'#68686a',
    '#88898b':'#707072', '#36363a':'#eeeeef', '#444548':'#eeeeef',
    '#4d4d4f':'#e7e7e8', '#303137':'#eeeeef', '#646568':'#aaa9aa',
    '#bfc0c1':'#69696b', '#d1d1d1':'#5c5c5e', '#8b8b8b':'#a3a3a5',
    '#777779':'#adadaf', '#252525':'#eeeeef',
}
_GNOME_DARK_FOREGROUND = {
    '#303137':'#eeeeef', '#4a4b4d':'#eeeeef', '#4e4f51':'#eeeeef',
    '#414246':'#eeeeef', '#414144':'#eeeeef', '#424244':'#eeeeef',
    '#343437':'#eeeeef', '#333336':'#eeeeef',
    '#4f5053':'#e0e0e1', '#252525':'#eeeeef', '#444548':'#eeeeef',
    '#545456':'#d3d3d5', '#8b8b8b':'#a4a4a6', '#8d8e90':'#a1a1a3', '#a0a1a2':'#828284',
    '#99999b':'#a8a8aa', '#a4a4a5':'#777779', '#aaaaaa':'#88888a',
}

class DesktopView(Gtk.Widget, DesktopShellSurface, BrowserSurface, CodeEditorSurface, TerminalSurface,
                  FileManagerSurface, NotebookSurface, ExplorerSurface, EditorListsSurface):
    __gtype_name__ = "TouchTypingLabDesktop"
    # Rendering helpers are also used by headless archived scenes that do not
    # construct a GTK widget.  Theme projection is opt-in for each instance.
    _field_gnome_dark = False
    _field_gnome_paint = False

    def __init__(self, signals=None):
        super().__init__()
        self.view_signals = signals if signals is not None else ViewSignals()
        self.scene = {}
        self.icons = {}
        self.field_scroll = {}
        self._field_files_scroll = {}
        self._field_files_view = None
        self._field_win_ribbon_pages = {}
        self._field_win_ribbon_view = None
        self.field_grid_columns = 1
        self._terminal_scroll = {}
        self._terminal_view = None
        self._terminal_wrap = ((), 0, [])
        self.presentation_app = "ubuntu"
        self.reference_chrome = False
        self.light_theme = False
        self._field_gnome_dark = False
        self._field_gnome_paint = False
        self._gnome_settings = {}
        source = Gio.SettingsSchemaSource.get_default()
        for name in ("org.gnome.desktop.interface", "org.gnome.shell.extensions.dash-to-dock"):
            schema = source.lookup(name, True) if source else None
            if schema:
                settings = Gio.Settings.new_full(schema, None, None)
                self.view_signals.connect(settings, "changed", lambda *_: self.queue_draw())
                self._gnome_settings[name] = (schema, settings)
        self.clear_commands()
        self.set_overflow(Gtk.Overflow.HIDDEN)
        self.set_size_request(400, 200)
        self.set_hexpand(True)
        self.set_vexpand(True)
        self.set_focusable(True)
        self.setup_notebook_surface()
        self.setup_explorer_surface()
        self.update_property([Gtk.AccessibleProperty.LABEL], ["Учебный рабочий стол Ubuntu"])

    def clear_commands(self):
        """Release references from this child widget to the lesson hosting it."""
        # Hit tests on the last frame may own bound text layout functions.
        self.start_notebook_frame()
        self.chrome_surface_command = self.editor_surface_command = None
        self.terminal_command = self.picker_command = self.confirmation_command = None
        self.browser_history_command = self.browser_tab_command = None
        self.notebook_command = self.explorer_command = self.field_page_command = None

    def reset_step_view(self):
        self._notebook_menu = ""
        self._explorer_menu = False
        self._notebook_views.clear()
        self._terminal_scroll.clear()
        self._field_files_scroll.clear()
        self._field_win_ribbon_pages.clear()
        self._field_win_ribbon_view = None
        self._field_files_view = None
        self.field_scroll.clear()
        self.queue_draw()

    def update(self, scene):
        if self.scene != scene:
            self.scene = scene
            self.queue_draw()
            active = next((w for w in scene.get("windows", []) if w.get("active")), {})
            # Gtk's generic custom widget is omitted from AT-SPI. Give the
            # focused terminal its native role so its live completion label is
            # actually discoverable by a screen reader.
            document = scene.get("_nativeEditorStatus") and active.get("app") == "code"
            files = scene.get("_nativeFileStatus") and active.get("app") == "files" and not scene.get("examMode")
            role = (Gtk.AccessibleRole.TERMINAL if active.get("app") == "terminal" else
                    Gtk.AccessibleRole.GROUP if document or files else Gtk.AccessibleRole.GENERIC)
            if self.get_accessible_role() != role:
                self.set_accessible_role(role)
            choices = (" " + "; ".join(e.get("title", "") for e in active.get("entries", ()))
                       if active.get("focus") in ("code-problems", "code-quick-fix") else "")
            detail = (self.explorer_description(active) if active.get("explorerActions") and
                      active.get("focus") in ("explorer","file-name") else active.get("notebookDescription") or active.get("body","")[:300])
            if (document and active.get("focus") in ("body", "find")
                    and not active.get("notebook") and not scene.get("examMode")):
                detail = editor_readout(active)
            if active.get("focus") in ("palette", "quick-open", "symbols"):
                rows = active.get("entries", ())
                index = active.get("optionIndex", 0)
                current = rows[index]["title"] if 0 <= index < len(rows) else "нет"
                prefix = "Открыть папку. " if active.get("pickerMode") == "open-folders" else ""
                detail = f"{prefix}Строк: {len(rows)}. Выбрано: {current}. ↑ и ↓ выбирают строку, Enter подтверждает."
            elif active.get("app") == "code" and active.get("url") == "welcome":
                detail = "Папка проекта не открыта. Ctrl+K, затем Ctrl+O — открыть папку. Ctrl+R — недавние проекты."
                recent = (scene.get("circleProject") or {}).get("recentProjects", ())
                if recent:
                    detail += " Недавние папки: " + ", ".join(row["title"] for row in recent) + "."
            elif active.get("terminalTabs") and active.get("panel"):
                detail = "Терминалы: " + ", ".join(t["title"] + (" (активен)" if t["active"] else "") for t in active["terminalTabs"])
            if completion := active.get("terminalCompletion"):
                items, selected = completion["options"], completion["index"]
                detail += " Варианты дополнения: " + ", ".join(items[:3]) + f". Всего: {len(items)}." if items else " Нет вариантов дополнения."
                if 0 <= selected < len(items):
                    detail += f" Выбрано: {items[selected]}."
            if dialog := active.get("editorClose"):
                detail = (f"Сохранить изменения в файле {dialog['title']}? "
                          f"Выбрано: {EDITOR_CLOSE_CHOICES[dialog['selected']]}. Enter подтверждает, Esc отменяет.")
            elif active.get("focus") in ("project-search", "project-results"):
                rows = active.get("searchResults", [])
                query = active.get("input") or active.get("projectSearchQuery", "")
                index = active.get("optionIndex", 0)
                selected = rows[index] if active.get("focus") == "project-results" and 0 <= index < len(rows) else ""
                detail = f"Поиск по проекту. Запрос: {query or 'пусто'}. Совпадений: {len(rows)}. " + selected
            if menu := active.get("chromeMenu"):
                rows, index = menu["rows"], menu["selected"]
                detail = "Меню браузера. Выбрано: " + rows[index]["title"] + ". Стрелки выбирают пункт, Enter выполняет."
            elif search := active.get("tabSearch"):
                rows, index = search["rows"], search["selected"]
                current = rows[index]["title"] if 0 <= index < len(rows) else ""
                detail = (f"Поиск открытых вкладок. Запрос: {active.get('input') or 'пусто'}. "
                          f"Совпадений: {len(rows)}. Выбрано: {current or 'нет'}.")
            elif review := active.get("sourceReview"):
                detail = ("Лист сверки. " + ("Сохранено: " + review["saved"] if review["saved"] else
                          "Трёхзначный код: " + (review["code"] or "пусто") +
                          ". Скопированный адрес: " + (review["copied"] or "нет")))
            elif isinstance((active.get("fieldPage") or {}).get("web"), dict):
                page = active["fieldPage"]
                web = page["web"]
                pieces = [str(web.get(key) or "") for key in ("brand", "title", "intro")]
                entries = web.get("items") or []
                cursor = page.get("cursor", -1)
                selected = next((item for item in entries if item.get("index") == cursor), None)
                if selected is None and page.get("detail") and entries:
                    selected = entries[0]
                if selected:
                    pieces.extend(str(selected.get(key) or "") for key in ("name", "value", "note", "text"))
                if active.get("focus") == "find":
                    pieces.append(f"Поиск: {web.get('current',0)} из {web.get('count',0)}")
                detail = ". ".join(piece for piece in pieces if piece)
            elif active.get("url") == "chrome://history":
                query = active.get("historySearch") or ""
                rows = active.get("entries", ())
                item = active.get("item", -1)
                selected = rows[item].get("title", "") if 0 <= item < len(rows) else ""
                detail = f"История Chrome. Поиск в истории: {query or 'пусто'}. Записей: {len(rows)}. "
                history_focus = active.get("historyFocus")
                if isinstance(history_focus, str):
                    names = {"search": "Поиск в истории", "clear": "Очистить поиск",
                             "side": "История Chrome", "date": "По дате", "check": "Флажок",
                             "link": "Ссылка", "menu": "Меню записи"}
                    target = names.get(history_focus, "")
                    detail += (f"Фокус: {target}" + (f" — {selected}" if selected else "") + ". ") if target else ""
                    if history_focus == "check" and 0 <= item < len(rows):
                        marked = rows[item].get("path", "") in (active.get("historyChecked") or ())
                        detail += "Отмечено. " if marked else "Не отмечено. "
                    if active.get("historyOptions"):
                        detail += "Меню: другие записи с этого сайта."
                else:
                    detail += (f"Выбрано: {selected}. Enter — открыть." if selected else "Введите запрос или нажмите Tab, чтобы выбрать запись.")
            if scene.get("desktopOverlay") == "start" and "startApps" in scene:
                apps = scene["startApps"]
                index = scene.get("desktopOverlaySelection", 0)
                selected = self.win10_caption(apps[index]) if 0 <= index < len(apps) else "ничего не найдено"
                detail = f"Поиск приложений. Запрос {scene.get('startQuery') or 'пуст'}. Выбор: {selected}."
            if scene.get("examMode"):
                detail = active.get("body", "")[:300]
                if active.get("explorerActions") and active.get("focus") in ("explorer", "file-name"):
                    detail = self.explorer_description(active, exam_mode=True)
                elif active.get("url") == "welcome":
                    detail = "Папка проекта не открыта."
                if active.get("focus") in ("palette", "quick-open", "symbols"):
                    options = active.get("entries", ())
                    index = active.get("optionIndex", 0)
                    detail = f"Строк: {len(options)}." + (f" Выбрано: {options[index]['title']}." if 0 <= index < len(options) else "")
            if files:
                detail = file_readout(active)
            description = ""
            if document or files:
                if scene.get("_nativeTaskResult"):
                    detail = scene["_nativeTaskResult"]
                    choices = ""
                description = scene.get("_nativeTaskDescription", "")
            self.update_property([Gtk.AccessibleProperty.DESCRIPTION], [description])
            self.update_property([Gtk.AccessibleProperty.LABEL], [
                ("Учебный рабочий стол Windows 10. " if scene.get("desktopStyle") == "win10" else "Учебная сцена. ")
                + {"start": "Пуск. ", "task-view": "Представление задач. ", "snap": "Выберите второе окно. "}
                  .get(scene.get("desktopOverlay"), "")
                 + active.get("title", "Рабочий стол") + ". " + detail + choices
                + (" " + NB_A11Y if not scene.get("examMode") and active.get("notebook") and active.get("focus") == "body" else "")])

    def _on_nb_scroll(self, controller, dx, dy):
        if self.web_wheel(dx, dy):
            return True
        return NotebookSurface._on_nb_scroll(self, controller, dx, dy)

    @staticmethod
    def rect(x, y, width, height):
        result = Graphene.Rect()
        result.init(x, y, max(0, width), max(0, height))
        return result

    def fill(self, value, x, y, width, height, radius=0):
        rect = self.rect(x, y, width, height)
        if radius:
            rounded = Gsk.RoundedRect()
            rounded.init_from_rect(rect, radius)
            self.snapshot.push_rounded_clip(rounded)
        tone = _GNOME_DARK_SURFACES.get(value.lower(), value) if self._field_gnome_paint and self._field_gnome_dark else (LIGHT_SURFACES.get(value, value) if self.light_theme else value)
        self.snapshot.append_color(ink(tone), rect)
        if radius:
            self.snapshot.pop()

    @property
    def chrome_font(self):
        # Chrome uses a consistent proportional UI font at all simulation sizes.
        return "Roboto,Noto Sans,sans-serif"

    def text_layout(self, value, size, *, mono=False, bold=False, family="Noto Sans"):
        layout = self.create_pango_layout(str(value))
        font = Pango.FontDescription.from_string("DejaVu Sans Mono" if mono else family)
        font.set_absolute_size(size * Pango.SCALE)
        if bold:
            font.set_weight(Pango.Weight.BOLD)
        layout.set_font_description(font)
        return layout

    def text_width(self, value, size):
        return self.text_layout(value, size).get_size()[0] / Pango.SCALE

    def foreground(self, value):
        if self._field_gnome_paint and self._field_gnome_dark:
            return _GNOME_DARK_FOREGROUND.get(value.lower(), value)
        return LIGHT_FOREGROUND.get(value.lower(), value) if self.light_theme else value

    def field_gnome_preferences(self):
        def read(schema_name, key, fallback):
            entry = self._gnome_settings.get(schema_name)
            if not entry or not entry[0].has_key(key):
                return fallback
            try:
                return entry[1].get_value(key).unpack()
            except (TypeError, ValueError, GLib.Error):
                return fallback
        interface = "org.gnome.desktop.interface"
        dock = "org.gnome.shell.extensions.dash-to-dock"
        scheme = read(interface, "color-scheme", "default")
        theme = read(interface, "gtk-theme", "")
        dark = scheme == "prefer-dark" or (scheme != "prefer-light" and "dark" in str(theme).lower())
        position = str(read(dock, "dock-position", "LEFT")).upper()
        if position not in ("LEFT", "RIGHT", "BOTTOM", "TOP"):
            position = "LEFT"
        size = read(dock, "dash-max-icon-size", 48)
        size = max(16, min(64, size)) if isinstance(size, int) else 48
        return dark, position, bool(read(dock, "extend-height", True)), size

    def label(self, value, x, y, size=13, color="#eeeeef", width=None, mono=False, bold=False,
              *, family="Noto Sans"):
        layout = self.text_layout(value, size, mono=mono, bold=bold, family=family)
        if width is not None:
            layout.set_width(max(1, int(width * Pango.SCALE)))
            layout.set_ellipsize(Pango.EllipsizeMode.END)
        point = Graphene.Point()
        point.init(x, y)
        self.snapshot.save()
        self.snapshot.translate(point)
        self.snapshot.append_layout(layout, ink(self.foreground(color)))
        self.snapshot.restore()

    @staticmethod
    def units(value):
        return len(value.encode("utf-16-le")) // 2

    def field(self, value, window, x, y, width, size, color, offset=0, focused=True,
              mono=True, scroll_key=None, *, family="Noto Sans", line_break=0,
              syntax=(), selection_color="#35629b", caret_color=None, manual_scroll=None,
              caret_style="line", caret_background="#291726"):
        """Draw one line using the same shaped layout for its text, selection and caret."""
        if width <= 0:
            return
        layout = self.text_layout(value, size, mono=mono, family=family)
        encoded = value.encode("utf-16-le")
        if syntax:
            attrs = Pango.AttrList()
            # Pango uses UTF-8 byte indices on the original layout; resolving
            # UTF-16 spans here doesn't split text into separate shaping runs.
            boundaries = {0: 0}
            units = count = 0
            for ch in value:
                units += 2 if ord(ch) > 0xFFFF else 1
                count += len(ch.encode())
                boundaries[units] = count
            palette = LIGHT_CODE_SYNTAX if self.light_theme else CODE_SYNTAX
            for token in syntax:
                first = max(0, token["start"] - offset)
                last = min(units, token["end"] - offset)
                tone = palette.get(token["kind"])
                if first < last and first in boundaries and last in boundaries and tone:
                    color16 = (int(tone[i:i + 2], 16) * 257 for i in (1, 3, 5))
                    attr = Pango.attr_foreground_new(*color16)
                    attr.start_index, attr.end_index = boundaries[first], boundaries[last]
                    attrs.insert(attr)
            layout.set_attributes(attrs)
        def edge(position):
            length = min(len(encoded), max(0, (position - offset) * 2))
            byte = len(encoded[:length].decode("utf-16-le", errors="ignore").encode())
            return layout.get_cursor_pos(byte)[0].x / Pango.SCALE
        caret = window.get("cursor", 0)
        anchor = window.get("anchor", caret)
        left, right = sorted((edge(caret), edge(anchor)))
        line_end = offset + len(encoded) // 2
        # The newline is represented by the gap after this line, not a
        # standalone glyph. Keep the caret at the same Pango boundary.
        selected_break = (line_break > 0 and min(anchor, caret) < line_end + line_break
                          and max(anchor, caret) > line_end)
        draw_caret = focused and offset <= caret <= line_end
        caret_x = edge(caret) if draw_caret else 0
        x_shift = max(0, caret_x - width + 3) if manual_scroll is None else manual_scroll
        if draw_caret and scroll_key is not None:
            # Keep enough of the command on screen to see a one-character edit;
            # scrolling back should not snap the caret to the right edge.
            prior = self.field_scroll.get(scroll_key, 0)
            x_shift = max(x_shift, min(prior, max(0, caret_x - 3)))
            if scroll_key not in self.field_scroll and len(self.field_scroll) >= 32:
                self.field_scroll.pop(next(iter(self.field_scroll)))
            self.field_scroll[scroll_key] = x_shift
        self.snapshot.push_clip(self.rect(x, y, width, size * 1.7))
        x -= x_shift
        if focused and offset >= 0:
            for match in window.get("matches", []):
                start, end = edge(match), edge(match + abs(anchor - caret))
                if end > start:
                    self.fill("#385677", x + start, y, end - start, size * 1.45)
        if focused and right > left:
            self.fill(selection_color, x + left, y, right - left, size * 1.45)
        if focused and selected_break:
            end = edge(line_end)
            space_width = self.text_layout(" ", size, mono=mono, family=family).get_size()[0] / Pango.SCALE
            self.fill(selection_color, x + end, y, space_width, size * 1.45)
        point = Graphene.Point()
        point.init(x, y)
        self.snapshot.save()
        self.snapshot.translate(point)
        self.snapshot.append_layout(layout, ink(self.foreground(color)))
        self.snapshot.restore()
        if draw_caret:
            if caret_style == "block":
                cell_width = self.text_width("M", size) if not mono else self.text_layout("M", size, mono=True).get_size()[0] / Pango.SCALE
                if not mono:
                    cell_width = self.text_layout("M", size, family=family).get_size()[0] / Pango.SCALE
                self.fill(self.foreground(caret_color or color), x + caret_x, y + 1, cell_width, size * 1.35)
                position = max(0, caret - offset) * 2
                glyph = encoded[position:position + 4].decode("utf-16-le", errors="ignore")[:1]
                if glyph:
                    self.label(glyph, x + caret_x, y, size, caret_background, mono=mono, family=family)
            else:
                self.fill(self.foreground(caret_color or color), x + caret_x, y + 1, 1.5, size * 1.35)
        self.snapshot.pop()

    def app_icon(self, app, x, y, size=30):
        if app == "chrome":
            self.snapshot.append_texture(chrome_badge(), self.rect(x,y,size,size))
            return
        if app not in self.icons:
            names = {"code": ["code", "com.microsoft.VSCode"],
                     "files": ["org.gnome.Nautilus", "system-file-manager"], "terminal": ["org.gnome.Ptyxis", "utilities-terminal"]}
            theme = Gtk.IconTheme.get_for_display(self.get_display())
            candidates = names.get(app, [app])
            try:
                desktop = Gio.DesktopAppInfo.new(app + ".desktop")
            except TypeError:
                desktop = None
            if desktop and desktop.get_icon():
                self.icons[app] = theme.lookup_by_gicon(desktop.get_icon(), 48, 1, Gtk.TextDirection.LTR, Gtk.IconLookupFlags(0))
            else:
                name = next((n for n in candidates if theme.has_icon(n)), None)
                self.icons[app] = theme.lookup_icon(name, None, 48, 1, Gtk.TextDirection.LTR, Gtk.IconLookupFlags(0)) if name else None
        paintable = self.icons[app]
        if paintable:
            point = Graphene.Point()
            point.init(x, y)
            self.snapshot.save()
            self.snapshot.translate(point)
            paintable.snapshot(self.snapshot, size, size)
            self.snapshot.restore()
            return
        if app == "code" and self.scene.get("fieldMission"):
            self.snapshot.append_texture(win_shell_glyph("code"), self.rect(x, y, size, size))
            return
        colors = {"code": "#007acc", "terminal": "#4a2347", "ubuntu": "#e95420"}
        self.fill(colors.get(app, "#555763"), x, y, size, size, 7)
        self.label({"code": "‹›", "terminal": ">_", "ubuntu": "●"}.get(app, "□"),
                   x + 4, y + size * .13, size * .55, "#ffffff", bold=True)

    def capture_png(self, active_only=False):
        if active_only:
            active = next((w for w in self.scene.get("windows", []) if w.get("active") and
                           w.get("app") == "terminal" and w.get("state") != "minimized"), None)
            if not active:
                return ""
            width, height = self.get_width(), self.get_height()
            windows = [w for w in self.scene.get("windows", []) if w.get("workspace", 0) == self.scene.get("workspace", 0)
                       and w.get("state") != "minimized"]
            # A normal active terminal is the topmost of at most two visible
            # windows. Render the actual terminal content only, at its size.
            win10 = self.scene.get("desktopStyle") == "win10"
            index = max(0, min(1, len(windows) - 1))
            _, _, w, h = (self.win10_window_bounds(active, index, width, height - min(36, height * .15))
                          if win10 else self.window_bounds(active, index, width, height))
            if w < 90 or h < 50:
                return ""
            scale = min(1, 500 / w)
            snap = Gtk.Snapshot()
            snap.scale(scale, scale)
            old, old_terminal_view = self.snapshot, self._terminal_view
            try:
                self.snapshot = snap
                self.sync_theme()
                self.draw_window(active, 0, 0, w, h, win10=win10)
            finally:
                self.snapshot, self._terminal_view = old, old_terminal_view
            node = snap.to_node()
            renderer = self.get_native().get_renderer()
            if node is None or renderer is None:
                return ""
            texture = renderer.render_texture(node, self.rect(0, 0, w * scale, h * scale))
            return base64.b64encode(texture.save_to_png_bytes().get_data()).decode("ascii")
        paintable = Gtk.WidgetPaintable.new(self)
        snap = Gtk.Snapshot()
        scale = min(1, 500 / max(1, self.get_width()))
        snap.scale(scale, scale)
        paintable.snapshot(snap, self.get_width(), self.get_height())
        node = snap.to_node()
        if node is None:
            return ""
        texture = self.get_native().get_renderer().render_texture(node, None)
        return base64.b64encode(texture.save_to_png_bytes().get_data()).decode("ascii")

    def gradient(self, x, y, w, h, start, end, palette):
        points = []
        for relative in (start, end):
            point = Graphene.Point()
            point.init(x + relative[0] * w, y + relative[1] * h)
            points.append(point)
        stops = []
        for offset, color in palette:
            stop = Gsk.ColorStop()
            stop.offset = offset
            stop.color = ink(LIGHT_SURFACES.get(color, color) if self.light_theme else color)
            stops.append(stop)
        self.snapshot.append_linear_gradient(self.rect(x, y, w, h), *points, stops)


    def sync_theme(self):
        root = self.get_root()
        self.light_theme = root is not None and root.has_css_class("reference-light")

    def system_shell_visible(self):
        """Mirror the desktop/immersive branches used by do_snapshot."""
        scene, app = self.scene, self.presentation_app
        windows = scene.get("windows", ())
        active = lambda name: any(w.get("active") and w.get("app") == name and w.get("state") != "minimized" for w in windows)
        overlays = any(scene.get(key) for key in ("overview", "switcher", "desktopOverlay", "showDesktop"))
        if app == "terminal" and not overlays and active("terminal"):
            return bool(scene.get("fieldMission") and not (scene.get("terminalWindow") or {}).get("maximized", True))
        if scene.get("desktopStyle") == "win10" and (app not in ("chrome", "code") or scene.get("desktopOverlay")
                or scene.get("switcher") or scene.get("showDesktop") or not active(app)):
            return True
        if app in ("chrome", "code") and not any(scene.get(k) for k in ("overview", "showDesktop", "switcher")) and active(app):
            return False
        return True

    def do_snapshot(self, snapshot):
        self.sync_theme()
        self.start_notebook_frame()
        self.start_explorer_frame()
        self._terminal_view = None
        self._field_files_view = None
        self._field_win_ribbon_view = None
        self.snapshot = snapshot
        width, height = self.get_width(), self.get_height()
        if self.presentation_app == "terminal" and not getattr(self, "_field_terminal_shell", False) and not any(self.scene.get(key) for key in
                ("overview", "switcher", "desktopOverlay", "showDesktop")):
            terminal = next((w for w in self.scene.get("windows", []) if w.get("active")
                             and w.get("app") == "terminal" and w.get("state") != "minimized"), None)
            if terminal:
                if self.scene.get("fieldMission"):
                    self.field_terminal_window(terminal, width, height)
                else:
                    self.terminal(terminal, 0, 0, width, height)
                self.draw_capture_feedback(width, height)
                self.snapshot = None
                return
        if self.scene.get("desktopStyle") == "win10" and (self.presentation_app not in ("chrome", "code")
                or self.scene.get("desktopOverlay") or self.scene.get("switcher") or self.scene.get("showDesktop")
                or not any(v.get("active") and v.get("app") == self.presentation_app for v in self.scene.get("windows", []))):
            self.draw_win10(width, height, omit_windows=getattr(self, "_field_terminal_shell", False))
            self.field_editor_switcher(width, height)
            self.draw_capture_feedback(width, height)
            self.snapshot = None
            return
        if self.presentation_app in ("chrome", "code") and not self.scene.get("overview") and not self.scene.get("showDesktop") and not self.scene.get("switcher") and any(v.get("active") and v.get("app") == self.presentation_app for v in self.scene.get("windows", [])):
            self.fill("#202124" if self.presentation_app == "chrome" else "#1f1f1f", 0, 0, width, height)
            windows = [window for window in self.scene.get("windows", [])
                       if window.get("app") == self.presentation_app and window.get("state") != "minimized"]
            current = next((window for window in windows if window.get("active")), windows[-1] if windows else None)
            if current:
                if self.reference_chrome and self.presentation_app == "chrome":
                    self.draw_window(current, 6, 4, width - 12, height - 8)
                else:
                    self.draw_window(current, 0, -27, width, height + 27)
            else:
                self.label("Окно закрыто. Откройте приложение сочетанием из задания.",
                           24, height * .48, 15, width=width - 48)
            self.draw_capture_feedback(width, height)
            self.field_editor_switcher(width, height)
            self.snapshot = None
            return
        self.ubuntu_wallpaper(width, height)
        field_gnome = bool(self.scene.get("fieldMission"))
        if field_gnome:
            self._field_gnome_dark, dock_position, dock_extended, dock_size = self.field_gnome_preferences()
        self.fill("#201e24" if self.scene.get("fieldMission") else "#261f2b", 0, 0, width, 25)
        workspace = self.scene.get("workspace", 0)
        if self.scene.get("fieldMission"):
            # Current GNOME uses a compact workspaces indicator and centred clock.
            self.fill("#eeeeef", 12, 9, 17, 7, 4)
            self.fill("#88858a", 32, 10, 5, 5, 3)
            self._nb_hit((2, 0, 43, 25), "explorer:gnome-overview", "Обзор приложений и окон")
            campaign = self.campaign_clock()
            if campaign is None:
                now = datetime.now().astimezone()
                month = ("Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec")[now.month - 1]
                clock = self.scene.get("clock") or f"{month} {now.day} {now.strftime('%H:%M')}"
            else:
                clock, day = campaign
                if day:
                    month = ("Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec")[day.month - 1]
                    clock = f"{month} {day.day} {clock}".strip()
            clock_w = self.text_width(clock, 11)
            self.label(clock, (width - clock_w) / 2, 4, 11, "#eeeeef", bold=True)
            if width >= 340:
                self.label(str(self.scene.get("layout", "EN")).lower(), width - 117, 5, 10, "#eeeeef")
                self.field_gnome_symbolic("wifi", width - 85, 6, 13, "#eeeeef")
                self.field_gnome_symbolic("audio", width - 65, 6, 13, "#eeeeef")
                self.field_gnome_symbolic("battery", width - 45, 6, 13, "#eeeeef")
                self.label("⌄", width - 23, 3, 12, "#eeeeef")
        else:
            self.label("Деятельность", 12, 4, 11, bold=True)
            self._nb_hit((0, 0, 108, 25), "explorer:gnome-overview", "Обзор приложений и окон")
            self.label("Рабочий стол " + str(workspace + 1), width / 2 - 55, 4, 11)
            self.label(self.scene.get("layout", "EN").lower() + "    ◉    ◖    ⏻", width - 125, 4, 11)
        dock = self.scene.get("dock", [])
        dock_targets = set(self.scene.get("gnomeDockTargets", ()))
        running_apps = {window.get("app") for window in self.scene.get("windows", [])}
        if not field_gnome:
            self.fill("#241e2c", 0, 25, 51, height - 25)
            spacing = min(43, (height - 40) / max(1, len(dock)))
            for index, app in enumerate(dock):
                top = 29 + index * spacing
                self.app_icon(app, 12, top + 3, min(30, spacing - 4))
                if app in running_apps:
                    self.fill("#f6ae78", 4, top + spacing / 2 - 3, 5, 5, 3)
                if app in dock_targets:
                    self._nb_hit((2, top, 45, spacing), "explorer:gnome-dock", "Файлы" if app == "files" else self.win10_caption(app), path=app)
        windows = [window for window in self.scene.get("windows", [])
                   if window.get("workspace", 0) == workspace and window.get("state") != "minimized"
                   and not self.scene.get("showDesktop")]
        windows.sort(key=lambda item: bool(item.get("active")))
        if windows and not self.scene.get("overview"):
            active = windows[-1]
            state = active.get("state")
            if state in ("maximized", "fullscreen") or (self.scene.get("fieldTabPreview") and
                                                           any(window.get("fieldPage") for window in windows)):
                windows = [active]
            elif self.scene.get("gnomeWindows"):
                windows = windows[-2:]
            elif state in ("left", "right"):
                other_side = "right" if state == "left" else "left"
                windows = [v for v in windows[:-1] if v.get("state") == other_side][-1:] + [active]
            else:
                windows = windows[-2:]
        if self.scene.get("overview"):
            windows = [] if self.scene.get("search") else [window for window in self.scene.get("windows", [])
                                                            if window.get("workspace", 0) == workspace][-6:]
        if getattr(self, "_field_terminal_shell", False):
            windows = []
        for index, window in enumerate(windows):
            if field_gnome:
                x, y, w, h = self.field_gnome_window_bounds(window, index, width, height, dock_position, dock_size)
            else:
                x, y, w, h = self.window_bounds(window, index, width, height, self.scene.get("gnomeWindows", False))
            if self.scene.get("overview"):
                rows = (len(windows) + 1) // 2
                w, h = (width - 115) / 2, (height - 83) / max(1, rows) - 10
                x = 65 + index % 2 * (w + 12)
                y = 66 + (index // 2) * (h + 9)
            if self.scene.get("overview"):
                if self.scene.get("fieldMission"):
                    self.fill("#33313b", x, y, w, h, 7)
                    self.field_window_preview(window, x + 3, y + 3, w - 6, max(1, h - 27))
                    caption = self.field_window_caption(window)
                    caption_w = self.text_width(caption, 11)
                    self.label(caption, x + max(8, (w - caption_w) / 2), y + h - 20,
                               11, "#f0eef1", width=w - 16)
                elif window.get("state") == "minimized":
                    self.fill("#30303b", x, y, w, h, 8)
                    self.app_icon(window["app"], x + (w - 30) / 2, y + max(3, h / 2 - 30), 30)
                    self.label(window.get("title", ""), x + 12, y + h / 2 + 5, 11, width=w - 24)
                else:
                    self.draw_window(window, x, y, w, h)
                self._nb_hit((x, y, w, h), "explorer:gnome-preview", window.get("title", "Открыть окно"), path=window["id"])
            else:
                self.draw_window(window, x, y, w, h, gnome_desktop=True)
        if field_gnome:
            self.field_gnome_dock(width, height, dock, dock_targets, running_apps, dock_position, dock_extended, dock_size)
        self.field_editor_switcher(width, height)
        if self.scene.get("overview"):
            self.fill("#24232e", width * .27, 30, width * .48, 27, 13)
            self.label("Поиск приложений  " + str(self.scene.get("search", "")), width * .29, 35, 11)
            if self.scene.get("search") and "overviewApps" in self.scene:
                apps = self.scene["overviewApps"]
                left, box_width = width * .27, width * .48
                row = min(43, max(29, (height - 78) / max(1, len(apps))))
                self.fill("#292932", left, 60, box_width, max(1, len(apps)) * row + 8, 9)
                if not apps:
                    self.label("Приложений не найдено", left + 12, 70, 12, "#c0bfca")
                for i, item in enumerate(apps):
                    top = 64 + i * row
                    if i == self.scene.get("overviewIndex", 0):
                        self.fill("#464851", left + 5, top, box_width - 10, row - 2, 6)
                    self.app_icon(item["path"], left + 12, top + 4, row - 10)
                    self.label(item["title"], left + row + 7, top + (row-17)/2, 12, "#eeeef1", width=box_width-row-19)
                    self._nb_hit((left + 5, top, box_width - 10, row - 2), "explorer:gnome-result", item["title"], path=item["path"])
            count = self.scene.get("workspaceCount", 3)
            for i in range(count):
                self.fill("#e1d1e0" if i == workspace else "#7c5b75", width - 24, 65 + i * 18, 12, 10, 3)
                self._nb_hit((width - 30, 61 + i * 18, 24, 18), "explorer:gnome-workspace", f"Рабочий стол {i + 1}", path=str(i))
        switcher = self.scene.get("switcher")
        if switcher:
            choices = [v for v in self.scene.get("windows", []) if v.get("workspace", 0) == workspace]
            ids = self.scene.get("switchChoices")
            if ids:
                by_id = {entry["id"]: entry for entry in choices}
                choices = [by_id[identity] for identity in ids if identity in by_id]
            if self.scene.get("fieldMission"):
                self.field_gnome_switcher(width, height, choices, self.scene.get("switchTarget"))
            else:
                self.fill("#292833", width * .25, height * .35, width * .5, 90, 12)
                self.label("Переключение окон", width * .28, height * .35 + 8, 12)
                same_app = bool(ids) and self.scene.get("gnomePractice") == "same-app"
                for i, candidate in enumerate(choices):
                    left = width / 2 + (i - len(choices) / 2) * 75 + 15
                    if candidate["id"] == self.scene.get("switchTarget"):
                        self.fill("#818498", left - 6, height * .35 + 29, 47, 47, 8)
                    self.app_icon(candidate["app"], left, height * .35 + 35, 35)
                    if same_app:
                        caption = candidate.get("url") or candidate.get("title", "")
                        self.label(caption.rsplit("/", 1)[-1], left - 12, height * .35 + 68, 10, width=74)
        self.draw_capture_feedback(width, height)
        self.snapshot = None

    def draw_capture_feedback(self, width, height):
        exam = self.scene.get("examMode")
        if self.scene.get("screenshot"):
            self.fill("rgba(12, 13, 20, .55)", 0, 25, width, height - 25)
            self.fill("#f1f1f1", width * .17, height * .17, width * .66, 2)
            self.fill("#f1f1f1", width * .17, height * .76, width * .66, 2)
            self.fill("#f1f1f1", width * .17, height * .17, 2, height * .59)
            self.fill("#f1f1f1", width * .83, height * .17, 2, height * .59)
            self.fill("#28282e", width * .25, height * .8, width * .5, 38, 12)
            caption = "Область  ·  Экран  ·  Окно"
            self.label(caption if exam else caption + "     Enter — снимок", width * .27, height * .8 + 11, 11)
        elif self.scene.get("screenshotReady"):
            self.fill("#32333d", width - min(320, width - 70), 31, min(310, width - 80), 30, 7)
            caption = "Снимок в учебном буфере" if self.scene.get("screenshotCopied") else (
                "Снимок сделан" if exam else "Снимок сделан  ·  Ctrl+C — скопировать")
            self.label(caption, width - min(310, width - 80), 40, 10)

    def field_terminal_desktop(self, width, height, powershell):
        """Paint the same desktop shell behind an unmaximized terminal."""
        snapshot = self.snapshot
        self._field_terminal_shell = True
        try:
            self.do_snapshot(snapshot)
        finally:
            self._field_terminal_shell = False
            self.snapshot = snapshot
        if powershell:
            return 0, 0, width, max(1, height - min(36, height * .15))
        _, position, _, size = self.field_gnome_preferences()
        return self.field_gnome_window_bounds({"state": "maximized"}, 0, width, height, position, size)

    def field_editor_switcher(self, width, height):
        picker = self.scene.get("fieldEditorSwitcher")
        if not self.scene.get("fieldMission") or not picker or getattr(self, "_field_terminal_shell", False):
            return
        rows = picker.get("rows") or []
        if not rows:
            return
        selected = picker.get("index", 0)
        selected = max(0, min(len(rows) - 1, selected if isinstance(selected, int) else 0))
        w = min(560, max(180, width - 32))
        x, y = (width - w) / 2, min(58, max(12, height * .08))
        visible = min(len(rows), max(1, int((height - y - 45) / 29)), 9)
        first = max(0, min(len(rows) - visible, selected - visible + 1))
        h = 40 + visible * 29
        self.fill("rgba(0,0,0,.4)", x + 3, y + 5, w, h, 5)
        self.fill("#303136", x, y, w, h, 5)
        self.fill("#45464d", x + 8, y + 7, w - 16, 25, 3)
        self.label("Открытые редакторы", x + 16, y + 12, 12, "#dddddf", width=w - 32)
        for i in range(first, first + visible):
            yy = y + 37 + (i - first) * 29
            item = rows[i]
            name = str(item.get("title") or item.get("path") or "") if isinstance(item, dict) else str(item)
            if i == selected:
                self.fill("#094771", x + 4, yy, w - 8, 27, 2)
            self.code_file_icon(name.replace("\\", "/").split("/")[-1], x + 12, yy + 5)
            self.label(name, x + 34, yy + 6, 12, "#ffffff" if i == selected else "#d8d8d8", width=w - 45)
        self._nb_hit((0, 0, width, height), "field-dialog:block", None)

    def field_confirmation(self, window, x, y, width, height, win10):
        if not self.scene.get("fieldMission") or not window.get("active") or getattr(self, "_preview_rendering", False):
            return
        page = window.get("fieldPage") or {}
        confirm = page.get("confirmation") or {}
        kind = confirm.get("kind")
        if kind not in ("delete", "bookmark"):
            return
        name, detail = str(confirm.get("name") or ""), str(confirm.get("detail") or "")
        cancelled = bool(confirm.get("cancel"))
        self._nb_hit((0, 0, self.get_width(), self.get_height()), "field-dialog:block", None)
        if kind == "bookmark":
            w, h = min(350, width - 16), min(190, height - 12)
            px, py = x + width - w - 8, y + 65
            py = min(py, y + height - h - 6)
            self.fill("rgba(0,0,0,.25)", px + 2, py + 4, w, h, 8)
            self.fill("#f5f6f7", px, py, w, h, 8)
            self.label("Новая закладка", px + 17, py + 15, 15, "#202124", bold=True, width=w - 34)
            self.label("Название", px + 17, py + 48, 11, "#5f6368")
            self.fill("#ffffff", px + 17, py + 67, w - 34, 30, 4)
            self.label(name, px + 25, py + 74, 12, "#202124", width=w - 50)
            self.label(detail, px + 17, py + 104, 11, "#5f6368", width=w - 34)
            self.field_confirmation_button(px + w - 190, py + h - 46, 80, 31, "Отмена", "cancel", cancelled, "chrome")
            self.field_confirmation_button(px + w - 101, py + h - 46, 84, 31, "Готово", "accept", not cancelled, "chrome")
            return
        w, h = min(450, width - 20), min(195, height - 20)
        px, py = x + (width - w) / 2, y + (height - h) / 2
        if win10:
            self.fill("rgba(0,0,0,.3)", px + 4, py + 4, w, h)
            self.fill("#ffffff", px, py, w, h)
            self.fill("#d5dde5", px, py, w, 1)
            self.label("Удаление файла", px + 12, py + 9, 12, "#202020", width=w - 30)
            self.fill("#e8f3fb", px + 20, py + 46, 32, 32, 16)
            self.label("?", px + 31, py + 49, 18, "#297db4", bold=True)
            self.label("Переместить этот объект в корзину?", px + 65, py + 45, 13, "#202020", width=w - 80)
            self.label(name, px + 65, py + 75, 12, "#202020", bold=True, width=w - 80)
            self.label(detail, px + 65, py + 96, 11, "#66717a", width=w - 80)
            self.fill("#f2f2f2", px, py + h - 49, w, 49)
            self.field_confirmation_button(px + w - 185, py + h - 40, 78, 28, "Да", "accept", not cancelled, "windows")
            self.field_confirmation_button(px + w - 98, py + h - 40, 78, 28, "Нет", "cancel", cancelled, "windows")
        else:
            dark = self.field_gnome_preferences()[0]
            self.fill("rgba(0,0,0,.28)", x, y, width, height)
            self.fill("#292929" if dark else "#fafafa", px, py, w, h, 14)
            fg, muted = ("#f1f1f1", "#b3b3b3") if dark else ("#303033", "#777779")
            self.label("Переместить в корзину?", px + 24, py + 25, 16, fg, bold=True, width=w - 48)
            self.label(name, px + 24, py + 63, 13, fg, width=w - 48)
            self.label(detail, px + 24, py + 87, 11, muted, width=w - 48)
            self.field_confirmation_button(px + 18, py + h - 54, (w - 46) / 2, 36, "Отмена", "cancel", cancelled, "gnome-dark" if dark else "gnome")
            self.field_confirmation_button(px + 28 + (w - 46) / 2, py + h - 54, (w - 46) / 2, 36, "В корзину", "accept", not cancelled, "gnome-dark" if dark else "gnome")

    def field_confirmation_button(self, x, y, width, height, caption, action, selected, style):
        if style == "windows":
            self.fill("#0078d7" if selected else "#a5a5a5", x, y, width, height)
            self.fill("#ffffff" if selected else "#e5e5e5", x + 1, y + 1, width - 2, height - 2)
            fg = "#202020"
        elif style == "chrome":
            self.fill("#1a73e8" if action == "accept" else "#e7e9ec", x, y, width, height, 5)
            if selected:
                self.fill("#86afe5", x + 2, y + 2, width - 4, 1)
            fg = "#ffffff" if action == "accept" else "#3c4043"
        else:
            dark = style == "gnome-dark"
            self.fill("#a5432c" if action == "accept" else "#505050" if dark else "#e7e7e7", x, y, width, height, 8)
            if selected:
                self.fill("#e3977c" if action == "accept" else "#999999", x + 4, y + 3, width - 8, 2)
            fg = "#ffffff" if action == "accept" or dark else "#303033"
        tw = self.text_width(caption, 12)
        self.label(caption, x + max(6, (width - tw) / 2), y + (height - 16) / 2, 12, fg, width=width - 12)
        if self.confirmation_command:
            self._nb_hit((x, y, width, height), "confirmation:" + action, caption)

    @staticmethod
    def field_gnome_window_bounds(window, index, width, height, position, size):
        margin = size + 12
        left, right = (margin if position == "LEFT" else 0), (margin if position == "RIGHT" else 0)
        top = 25 + (margin if position == "TOP" else 0)
        bottom = margin if position == "BOTTOM" else 0
        available_w, available_h = max(90, width - left - right), max(50, height - top - bottom)
        state = window.get("state", "normal")
        if state in ("maximized", "fullscreen"):
            return left, top, available_w, available_h
        if state in ("left", "right"):
            w = available_w / 2
            return left + (w if state == "right" else 0), top, w, available_h
        slot = max(0, min(1, window.get("normalSlot", index)))
        w, h = available_w * .72, available_h * .8
        return left + (available_w - w) * (.15 + .7 * slot), top + (available_h - h) * (.24 + .52 * slot), w, h

    def field_gnome_dock(self, width, height, dock, targets, running, position, extended, size):
        if not dock:
            return
        horizontal = position in ("BOTTOM", "TOP")
        span = width if horizontal else max(1, height - 25)
        step = min(size + 6, max(16, (span - 12) / len(dock)))
        icon = min(size, step - 6)
        length = min(span, step * len(dock) + 12)
        thickness = icon + 12
        if horizontal:
            dx, dy = ((width - length) / 2 if not extended else 0), (height - thickness if position == "BOTTOM" else 25)
            dw, dh = (length if not extended else width), thickness
        else:
            dx, dy = (0 if position == "LEFT" else width - thickness), (25 + (height - 25 - length) / 2 if not extended else 25)
            dw, dh = thickness, (length if not extended else height - 25)
        self.fill("rgba(34,30,39,.88)", dx, dy, dw, dh, 11 if not extended else 0)
        for i, app in enumerate(dock):
            ix = dx + 6 + i * step if horizontal else dx + (dw - icon) / 2
            iy = dy + (dh - icon) / 2 - 2 if horizontal else dy + 6 + i * step
            self.app_icon(app, ix, iy, icon)
            if app in running:
                self.fill("#e9a875", ix + icon / 2 - 2 if horizontal else dx + 2,
                          dy + dh - 5 if horizontal else iy + icon / 2 - 2, 4, 4, 2)
            if app in targets:
                self._nb_hit((ix - 3, iy - 3, icon + 6, icon + 6), "explorer:gnome-dock",
                             "Файлы" if app == "files" else self.win10_caption(app), path=app)

    @staticmethod
    def window_bounds(window, index, width, height, stable_normal=False):
        index = min(index, 3)
        state = window.get("state", "normal")
        if state in ("maximized", "fullscreen"):
            return 52, 27, width - 54, height - 29
        if state in ("left", "right"):
            w = (width - 54) / 2
            return 52 + (w if state == "right" else 0), 27, w, height - 29
        if stable_normal:
            slot = max(0, min(1, window.get("normalSlot", 0)))
            w, h = (width - 54) * .72, (height - 29) * .8
            return 52 + (width - 54 - w) * (.15 + .7 * slot), 27 + (height - 29 - h) * (.24 + .52 * slot), w, h
        return 67 + index * 18, 39 + index * 16, width - 105 - index * 18, height - 60 - index * 16

    def draw_window(self, window, x, y, w, h, *, win10=False, gnome_desktop=False):
        if h < 50 or w < 90:
            return
        radius = 0 if win10 else 7
        self.fill("#16151b", x + 3, y + 4, w, h, radius)
        self.fill("#569ace" if win10 and window.get("active") else "#303036", x, y, w, h, radius)
        self.snapshot.push_clip(self.rect(x + 1, y + 1, w - 2, h - 2))
        app = window.get("app", "terminal")
        if win10 or gnome_desktop:
            self._nb_hit((x,y,w,h), "explorer:desktop-focus" if win10 else "explorer:gnome-focus",
                         None if window.get("active") else "Перейти в «"+window.get("title",self.win10_caption(app))+"»",
                         path=window["id"])
        if app == "chrome":
            self.chrome(window, x, y, w, h)
            self.field_confirmation(window, x, y, w, h, win10)
            self.snapshot.pop()
            return
        if app == "files" and not win10 and window.get("fieldPage") is not None:
            old = self._field_gnome_paint
            self._field_gnome_paint = bool(self.scene.get("fieldMission"))
            try:
                self.field_gnome_files(window, x, y, w, h)
            finally:
                self._field_gnome_paint = old
            self.field_confirmation(window, x, y, w, h, win10)
            self.snapshot.pop()
            return
        if win10:
            self.fill("#f4f7fa", x + 1, y + 1, w - 2, 26)
            self.win10_app_icon(app, x + 8, y + 7, 13)
            title = self.files_caption(window, True) if app == "files" else window.get("title", self.win10_caption(app))
            self.label(title, x + 27, y + 6, 11,
                       "#1c2937", width=w - 111)
            for i, icon in enumerate(("min", "restore" if window.get("state")=="maximized" else "max", "close")):
                bx = x+w-78+i*26
                self.caption_mark(icon, bx+5, y+6, 16, "#263648")
                self.win10_caption_hit(window,i,(bx,y,26,27))
        elif app == "files":
            self.fill("#f6f4f2" if window.get("active") else "#eceae7", x, y, w, 27)
            title = self.files_caption(window, False)
            title_w = self.text_layout(title, 11, bold=True).get_pixel_size()[0]
            self.label(title, x + (w - min(title_w, w - 148)) / 2, y + 6, 11, "#252525",
                       bold=True, width=w - 148)
            self.label("−    □", x + w - 79, y + 5, 12, "#5d5c59")
            self.fill("#e3e0dd", x + w - 25, y + 5, 17, 17, 9)
            self.label("×", x + w - 21, y + 3, 15, "#454441")
        else:
            self.fill("#303036", x, y, w, 27)
            self.label(window.get("title", app), x + 10, y + 6, 11, width=w - 105, bold=True)
            self.label("−    □", x + w - 79, y + 5, 12)
            self.fill("#e95420" if window.get("active") else "#66616c", x + w - 25, y + 5, 17, 17, 9)
            self.label("×", x + w - 21, y + 3, 15)
        if gnome_desktop:
            for index, (action, title) in enumerate((("minimize", "Свернуть"),
                    ("maximize", "Восстановить размер" if window.get("state") == "maximized" else "Развернуть"),
                    ("close", "Закрыть"))):
                self._nb_hit((x + w - 83 + index * 27, y, 27, 27), "explorer:gnome-" + action, title, path=window["id"])
        if app == "files":
            self.files(window, x, y + 27, w, h - 27, win10=win10)
            self.field_confirmation(window, x, y, w, h, win10)
        elif app == "code":
            self.code(window, x, y + 27, w, h - 27)
            self.editor_close_prompt(window, x, y + 27, w, h - 27)
        else:
            self.terminal(window, x, y + 27, w, h - 27)
        self.snapshot.pop()

    def win10_caption_hit(self, window, index, bounds):
        command = ("minimize", "maximize", "close")[index]
        label = ("Свернуть", "Восстановить размер" if window.get("state")=="maximized" else "Развернуть", "Закрыть")[index]
        self._nb_hit(bounds, "explorer:desktop-"+command, label, path=window["id"])


    def caption_mark(self, kind, x, y, size, color):
        # Square joints, independent of glyph metrics and the caption background.
        # For Restore, draw only the visible edges of the rear window.
        color = self.foreground(color)
        s = size/16
        def bar(u,v,w,h): self.fill(color,x+u*s,y+v*s,w*s,h*s)
        if kind=="close":
            self.chrome_mark("close",x,y,size,color)
        elif kind=="min":
            bar(3,8,10,1)
        else:
            if kind=="restore":
                bar(5,2,9,1); bar(13,2,1,9); bar(11,10,2,1); bar(5,2,1,3)
                u,v,n=2,5,9
            else:
                u,v,n=3,3,10
            bar(u,v,n,1); bar(u,v+n-1,n,1); bar(u,v,1,n); bar(u+n-1,v,1,n)
