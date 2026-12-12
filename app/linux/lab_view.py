"""Native snapshots of simulated Ubuntu and Windows desktops and application windows."""
import base64

import gi
gi.require_version("Gsk", "4.0")
from gi.repository import Gdk, Gio, GLib, Graphene, Gsk, Gtk, Pango
from lab_notebook import NB_A11Y, NotebookSurface
from lab_browser import BrowserSurface
from lab_code_editor import CodeEditorSurface
from lab_desktop_shell import DesktopShellSurface
from lab_file_manager import FileManagerSurface
from lab_terminal_view import TerminalSurface
from lab_render import (CODE_FOCUS, CODE_SELECTION, CODE_SYNTAX, LIGHT_CODE_SYNTAX,
                        LIGHT_FOREGROUND, LIGHT_SURFACES, chrome_badge, ink, win_shell_glyph)
from lab_explorer import ExplorerSurface
from lab_editor_lists import EDITOR_CLOSE_CHOICES, EditorListsSurface

class DesktopView(Gtk.Widget, DesktopShellSurface, BrowserSurface, CodeEditorSurface, TerminalSurface,
                  FileManagerSurface, NotebookSurface, ExplorerSurface, EditorListsSurface):
    __gtype_name__ = "TouchTypingLabDesktop"

    def __init__(self):
        super().__init__()
        self.scene = {}
        self.icons = {}
        self.field_scroll = {}
        self._terminal_scroll = {}
        self._terminal_view = None
        self._terminal_wrap = ((), 0, [])
        self.presentation_app = "ubuntu"
        self.reference_chrome = False
        self.light_theme = False
        self.chrome_surface_command = None
        self.terminal_command = self.picker_command = None
        self.editor_surface_command = None
        self.browser_history_command = None
        self.browser_tab_command = None
        self.set_overflow(Gtk.Overflow.HIDDEN)
        self.set_size_request(400, 200)
        self.set_hexpand(True)
        self.set_vexpand(True)
        self.set_focusable(True)
        self.setup_notebook_surface()
        self.setup_explorer_surface()
        self.update_property([Gtk.AccessibleProperty.LABEL], ["Учебный рабочий стол Ubuntu"])

    def reset_step_view(self):
        self._notebook_menu = ""
        self._explorer_menu = False
        self._notebook_views.clear()
        self._terminal_scroll.clear()
        self.field_scroll.clear()
        self.queue_draw()

    def update(self, scene):
        if self.scene != scene:
            self.scene = scene
            self.queue_draw()
            active = next((w for w in scene.get("windows", []) if w.get("active")), {})
            choices = (" " + "; ".join(e.get("title", "") for e in active.get("entries", ()))
                       if active.get("focus") in ("code-problems", "code-quick-fix") else "")
            detail = (self.explorer_description(active) if active.get("explorerActions") and
                      active.get("focus") in ("explorer","file-name") else active.get("notebookDescription") or active.get("body","")[:300])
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
                detail += " Варианты дополнения: " + ", ".join(items[:3]) + "." if items else " Нет вариантов дополнения."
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
            elif active.get("url") == "chrome://history":
                query = active.get("historySearch") or ""
                rows = active.get("entries", ())
                item = active.get("item", -1)
                selected = rows[item].get("title", "") if 0 <= item < len(rows) else ""
                detail = f"История Chrome. Поиск в истории: {query or 'пусто'}. Записей: {len(rows)}. "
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
            self.update_property([Gtk.AccessibleProperty.LABEL], [
                ("Учебный рабочий стол Windows 10. " if scene.get("desktopStyle") == "win10" else "Учебная сцена. ")
                + {"start": "Пуск. ", "task-view": "Представление задач. ", "snap": "Выберите второе окно. "}
                  .get(scene.get("desktopOverlay"), "")
                 + active.get("title", "Рабочий стол") + ". " + detail + choices
                + (" " + NB_A11Y if not scene.get("examMode") and active.get("notebook") and active.get("focus") == "body" else "")])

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
        tone = LIGHT_SURFACES.get(value, value) if self.light_theme else value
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
        return LIGHT_FOREGROUND.get(value.lower(), value) if self.light_theme else value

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
              syntax=(), selection_color="#35629b", caret_color=None, manual_scroll=None):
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

    def do_snapshot(self, snapshot):
        self.sync_theme()
        self.start_notebook_frame()
        self.start_explorer_frame()
        self._terminal_view = None
        self.snapshot = snapshot
        width, height = self.get_width(), self.get_height()
        if self.presentation_app == "terminal" and not any(self.scene.get(key) for key in
                ("overview", "switcher", "desktopOverlay", "showDesktop")):
            terminal = next((w for w in self.scene.get("windows", []) if w.get("active")
                             and w.get("app") == "terminal" and w.get("state") != "minimized"), None)
            if terminal:
                self.terminal(terminal, 0, 0, width, height)
                self.draw_capture_feedback(width, height)
                self.snapshot = None
                return
        if self.scene.get("desktopStyle") == "win10" and (self.presentation_app not in ("chrome", "code")
                or self.scene.get("desktopOverlay") or self.scene.get("switcher") or self.scene.get("showDesktop")
                or not any(v.get("active") and v.get("app") == self.presentation_app for v in self.scene.get("windows", []))):
            self.draw_win10(width, height)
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
            self.snapshot = None
            return
        self.ubuntu_wallpaper(width, height)
        self.fill("#261f2b", 0, 0, width, 25)
        workspace = self.scene.get("workspace", 0)
        self.label("Деятельность", 12, 4, 11, bold=True)
        self._nb_hit((0, 0, 108, 25), "explorer:gnome-overview", "Обзор приложений и окон")
        self.label("Рабочий стол " + str(workspace + 1), width / 2 - 55, 4, 11)
        self.label(self.scene.get("layout", "EN").lower() + "    ◉    ◖    ⏻", width - 125, 4, 11)
        self.fill("#241e2c", 0, 25, 51, height - 25)
        dock = self.scene.get("dock", [])
        dock_targets = set(self.scene.get("gnomeDockTargets", ()))
        spacing = min(43, (height - 40) / max(1, len(dock)))
        running_apps = {window.get("app") for window in self.scene.get("windows", [])}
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
            if state in ("maximized", "fullscreen"):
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
        for index, window in enumerate(windows):
            x, y, w, h = self.window_bounds(window, index, width, height, self.scene.get("gnomeWindows", False))
            if self.scene.get("overview"):
                rows = (len(windows) + 1) // 2
                w, h = (width - 115) / 2, (height - 83) / max(1, rows) - 10
                x = 65 + index % 2 * (w + 12)
                y = 66 + (index // 2) * (h + 9)
            if self.scene.get("overview"):
                if window.get("state") == "minimized":
                    self.fill("#30303b", x, y, w, h, 8)
                    self.app_icon(window["app"], x + (w - 30) / 2, y + max(3, h / 2 - 30), 30)
                    self.label(window.get("title", ""), x + 12, y + h / 2 + 5, 11, width=w - 24)
                else:
                    self.draw_window(window, x, y, w, h)
                self._nb_hit((x, y, w, h), "explorer:gnome-preview", window.get("title", "Открыть окно"), path=window["id"])
            else:
                self.draw_window(window, x, y, w, h, gnome_desktop=True)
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
            self.fill("#292833", width * .25, height * .35, width * .5, 90, 12)
            self.label("Переключение окон", width * .28, height * .35 + 8, 12)
            choices = [v for v in self.scene.get("windows", []) if v.get("workspace") == workspace]
            ids = self.scene.get("switchChoices")
            if ids:
                by_id = {entry["id"]: entry for entry in choices}
                choices = [by_id[identity] for identity in ids if identity in by_id]
            same_app = bool(ids) and self.scene.get("gnomePractice") == "same-app"
            for i, candidate in enumerate(choices):
                left = width / 2 + (i - len(choices) / 2) * 75 + 15
                if candidate["id"] == self.scene.get("switchTarget"):
                    self.fill("#818498", left - 6, height * .35 + 29, 47, 47, 8)
                self.app_icon(candidate["app"], left, height * .35 + 35, 35)
                if same_app:
                    # Same icons are not sufficient to choose the intended window.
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
