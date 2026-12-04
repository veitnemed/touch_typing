"""Native snapshots of simulated Ubuntu and Windows desktops and application windows."""
import base64
from functools import lru_cache, partial
from math import atan2, ceil, degrees, hypot, sqrt
from urllib.parse import urlsplit

import gi
gi.require_version("Gsk", "4.0")
from gi.repository import Gdk, Gio, GLib, Graphene, Gsk, Gtk, Pango
from lab_notebook import NB_A11Y, NotebookSurface, fit_code_tabs
from lab_explorer import ExplorerSurface
from lab_editor_lists import EDITOR_CLOSE_CHOICES, EditorListsSurface

# GitHub Dark Default role mapping: primer/github-vscode-theme, src/theme.js.
CODE_BG = "#0d1117"
CODE_INSET = "#010409"
CODE_FG = "#e6edf3"
CODE_MUTED = "#7d8590"
CODE_LINE_NO = "#6e7681"
CODE_LIST_SELECTION = "#2d3239"
CODE_BORDER = "#30363d"
CODE_ROW = "#171b22"
CODE_FOCUS = "#2f81f7"
CODE_SELECTION = "#264f78"
CODE_SYNTAX = {"keyword": "#ff7b72", "operator": "#ff7b72", "string": "#a5d6ff",
               "comment": "#8b949e", "number": "#79c0ff", "function": "#d2a8ff", "variable": "#ffa657"}
LIGHT_CODE_SYNTAX = {"keyword": "#a3243d", "operator": "#a3243d", "string": "#165481",
                     "comment": "#586875", "number": "#245baa", "function": "#643981", "variable": "#8e4116"}

# Light variants follow the original semantic roles. Keep icon colors and
# already-light web pages intact; split surface tones from text and glyph ink.
LIGHT_SURFACES = {
    # Ubuntu shell and its instructional overlays.
    "#53525a": "#e8d9e8", "#33343d": "#d6dce8", "#202027": "#becbdc",
    "#261f2b": "#f4edf5", "#241e2c": "#e6dce9", "#24232e": "#f6f2f8",
    "#292833": "#f5f1f8", "#292932": "#fbf8fd", "#464851": "#dfd2e9",
    "#818498": "#cfbbdf", "#7c5b75": "#b4a3c1", "#e1d1e0": "#674881",
    "#28282e": "#edf1f8", "#32333d": "#edf1f8", "#16151b": "rgba(53,67,85,.19)",
    "#303036": "#d5dde8", "#66616c": "#b8becb", "#242427": "#eef2f7",
    # Windows shell and its instructional overlays.
    "#06264c": "#d9eafa", "#064b87": "#b9dcf8", "#087cba": "#96cdef",
    "#063e82": "#c1d8f0", "#43dcfb": "#ecfcff", "#1cb3e7": "#c8f7fe",
    "#1093c8": "#b3e8fa", "#167dbc": "#a6dbf3",
    "rgba(1,9,37,.40)": "rgba(87,142,194,.12)", "rgba(0,5,28,.38)": "rgba(40,89,137,.12)",
    "#101a29": "#e9f2f9", "#192b3f": "#ecf4fb", "#263f57": "#cce2f5",
    "#30425a": "#d1e3f6", "#19212b": "#e8f0f7", "#202832": "#f3f8fc",
    "#34485b": "#d6e7f7", "#10243b": "#e0eef9", "#152a42": "#f7fbff",
    "#20354b": "#e3edf7", "#24517b": "#ddebf8", "#286090": "#c7e2f6",
    "#1762a1": "#cfebfc", "#1d4c77": "#dae7f7", "#176197": "#d3eaf7", "#28405b": "#e0eaf4",
    "#4f6883": "#9cb5c9", "rgba(7,20,38,.91)": "rgba(217,233,246,.95)",
    "#e9f1ff": "#516f8b", "#d3e0ed": "#486782",
    # Chrome tabs, toolbar, browser popovers and history.
    "#202124": "#edf1f7", "#202020": "#cbd5e3", "#20211f": "#dee9f9",
    "#222326": "#d8e4f6", "#272727": "#dce5f2", "#282828": "#dce5f2",
    "#292b28": "#ffffff", "#32332f": "#f1f5fb", "#3d3d3d": "#f7faff",
    "#415c84": "#c8ddff", "#646464": "#cddcf0", "#686868": "#ccd9ed",
    "#16171a": "#adbacb", "#27282b": "#f9fbff", "#303134": "#edf3fb",
    "#41536d": "#d4e4fa", "#212225": "#c3cfdf", "#252629": "#f3f6fb",
    "#292929": "#ffffff", "#2d2e31": "#ffffff", "#384962": "#d7e7fa",
    "#3b3c40": "#e3ebf5", "#3c3d41": "#c8d4e3", "#515357": "#c1cddd",
    # VS Code editor, notebook, diffs, lists and terminal tabs.
    CODE_BG: "#fafcff", CODE_INSET: "#eff3f8", CODE_BORDER: "#d3deeb",
    CODE_ROW: "#f3f6fc", CODE_LIST_SELECTION: "#d9e8f8", CODE_SELECTION: "#c9e0ff",
    CODE_FG: "#254c76", CODE_FOCUS: "#246db4",
    "#1f1f1f": "#f3f6fa", "#161b22": "#f5f8fc", "#121419": "#e5ecf5",
    "#27323c": "#e8f1fa", "#455462": "#abc1d7", "#182821": "#e5f4ec",
    "#1f2937": "#eef3f9", "#142b22": "#e6f5eb", "#351b21": "#fae8ed",
    "#11161d": "#f4f7fb", "#25191d": "#faeef1", "#535b65": "#acbdcf",
    "#131519": "#c8d4e1", "#191e24": "#ffffff", "#252a31": "#f0f5fa",
    "#374d67": "#d7e8fa", "#404750": "#acbed2", "#556d89": "#8aa8c8",
    "#191b1f": "#ecf2f8", "#202328": "#f1f5fa", "#25282e": "#d3deea",
    "#344558": "#d3e5f7", "#353b43": "#c4d2e1", "#35629b": "#c7dffb",
    "#385677": "#c6dbf5",
    # Bash and PowerShell retain different surface tints in either theme.
    "#181818": "#fbfcfe", "#012456": "#edf5ff", "#291726": "#faf2f8",
    "#566272": "#c7d3df", "#a9bacb": "#60758a", "#303c47": "#dcebf7",
}

LIGHT_FOREGROUND = {
    CODE_FG: "#202e3d", CODE_MUTED: "#4d6276", CODE_LINE_NO: "#546a80", CODE_FOCUS: "#235f9f",
    "#eeeeef": "#26394b", "#c0bfca": "#47566c", "#eeeef1": "#26374b",
    "#e2eaf3": "#29445e", "#f2f5fa": "#2a4a68", "#74caff": "#286b9e",
    "#d2deea": "#3e5870", "#bfccd7": "#3d5771", "#f3f6f9": "#263c55",
    "#e9f0f8": "#2c4560", "#d1e1f3": "#405b75", "#e1ecf9": "#29455e",
    "#b7babc": "#4e6073", "#b8babc": "#4e6073", "#bcbcbc": "#475a70",
    "#bcbcbe": "#475a70", "#c4c7c5": "#3e536b", "#dededc": "#334b62",
    "#e1e1e1": "#30465d", "#e2e2e2": "#293e55", "#e4e4e4": "#293e55",
    "#e7e7e7": "#293f57", "#eeeeee": "#293e55", "#f2f2f2": "#273e56",
    "#f3f3f3": "#243d56", "#f5f5f5": "#25425e", "#757773": "#65768a",
    "#bdc1c6": "#495d72", "#c2c8d0": "#4b6075", "#d4e3fb": "#285d94",
    "#f3f4f6": "#273e55", "#a7c6fa": "#285b95",
    "#9da7b3": "#4e6276", "#a5acb5": "#4a5d72", "#e6e9ee": "#273c52",
    "#bfc7d1": "#415971", "#9ba6b2": "#52677e", "#b1bdcb": "#455c74",
    "#b4c1ce": "#445c74", "#bbc3cd": "#475e74", "#edf0f5": "#24394c",
    "#eef2f6": "#273d52", "#b4bfcd": "#465d74", "#c6ccd4": "#3d576f",
    "#d1dceb": "#344e66", "#e1e9ef": "#2d465b", "#eef1f8": "#2a4159",
    "#a5d6ff": "#244f7e", "#93d4b0": "#286348", "#accfae": "#295b3f",
    "#9dc9a8": "#2c6447", "#f3cc73": "#77520c", "#d3ae78": "#78521c",
    "#58a6ff": "#246bb2", "#b1bac4": "#516375", "#8b949e": "#526474",
    "#7ee787": "#25643d", "#ff7b72": "#a22c43", "#f78166": "#a74530",
    "#ff9b92": "#972e43", "#d29922": "#81560e",
    "#e7effb": "#183d66", "#dccfdc": "#4c3b55", "#f1c77c": "#794c10", "#e5efe4": "#2d5342",
    "#a9bacb": "#4a6076", "#c8d3de": "#425b71",
}


@lru_cache(maxsize=256)
def ink(value):
    result = Gdk.RGBA()
    result.parse(value)
    return result


@lru_cache(maxsize=1)
def chrome_badge():
    """Create the same three tangent color fields as the WPF vector.

    A small anti-aliased texture works on the minimum GTK version without
    a host browser icon, SVG loader or optional PyGObject Cairo converter.
    """
    size = 72
    root3 = sqrt(3)
    red, yellow, green = (234,67,53), (251,188,5), (52,168,83)
    blue, ring = (26,115,232), (232,240,254)
    rgba = bytearray()
    for row in range(size):
        for col in range(size):
            count, r, g, b = 0, 0, 0, 0
            for ox, oy in ((.25,.25),(.75,.25),(.25,.75),(.75,.75)):
                x, y = (col+ox)/size, (row+oy)/size
                radius = (x-.5)**2+(y-.5)**2
                if radius > .25:
                    continue
                if radius < .213**2:
                    color = blue
                elif radius < .26**2:
                    color = ring
                elif (y <= .25 if x >= .5 else y <= .25+root3*(x-(.5-root3/4))):
                    color = red
                elif x >= .5 and (y <= .625 or x > .5+(1-y)/root3):
                    color = yellow
                else:
                    color = green
                count += 1
                r += color[0]; g += color[1]; b += color[2]
            rgba.extend((r//count,g//count,b//count,round(255*count/4)) if count else (0,0,0,0))
    return Gdk.MemoryTexture.new(size,size,Gdk.MemoryFormat.R8G8B8A8,GLib.Bytes.new(bytes(rgba)),size*4)


@lru_cache(maxsize=4)
def win_shell_glyph(kind):
    """Original 24-unit silhouettes, rasterised once (GTK 4.8 does not have GskPath).
    Alpha coverage is generated from the edges; no symbol font or host icon dependency.
    The WPF paths in WindowsShellGlyph use the same coordinates."""
    marks = {
        "code": (("#2489ca", ((1,7),(4,5),(18,15),(18,23))),
                 ("#1679b8", ((1,17),(17,2),(20,1),(22,2),(18,10),(4,19))),
                 ("#36aaf2", ((17,2),(20,1),(23,3),(23,21),(19,23),(17,22)))),
        "files": (("#df9b30", ((1,5),(9,5),(12,8),(22,8),(22,20),(1,20))),
                  ("#fff0b1", ((3,8),(21,8),(21,18),(3,18))),
                  ("#f9cb58", ((1,10),(23,10),(22,21),(2,21))),
                  ("#2784c3", ((6,16),(18,16),(18,19),(6,19)))),
        "download": (("#279586", ((9,2),(15,2),(15,12),(21,12),(12,22),(3,12),(9,12))),),
        "desktop": (("#287cb6", ((1,3),(23,3),(23,17),(13,17),(13,19),(19,19),(19,21),(5,21),(5,19),(11,19),(11,17),(1,17))),
                    ("#86c7f2", ((3,5),(21,5),(21,14),(3,14)))),
    }
    size = 60
    colors = [tuple(bytes.fromhex(color[1:])) for color,_ in marks[kind]]
    # Sample at 2x the final texture size, scan-converting every polygon once per row.
    pixels = bytearray()
    for row in range(size):
        rows = []
        for oy in (.25,.75):
            y = (row+oy)*24/size
            line = [-1]*(size*2)
            for layer,(_,poly) in enumerate(marks[kind]):
                hits = sorted(x0+(y-y0)*(x1-x0)/(y1-y0) for (x0,y0),(x1,y1)
                              in zip(poly,poly[1:]+poly[:1]) if (y0>y)!=(y1>y))
                for a,b in zip(hits[::2],hits[1::2]):
                    lo=max(0,ceil(a*size/12-.5)); hi=min(size*2,ceil(b*size/12-.5))
                    line[lo:hi]=[layer]*(hi-lo)
            rows.append(line)
        for i in range(0,size*2,2):
            covered = [colors[j] for j in (rows[0][i],rows[0][i+1],rows[1][i],rows[1][i+1]) if j>=0]
            pixels.extend(tuple(round(sum(c)/len(covered)) for c in zip(*covered))+(round(255*len(covered)/4),)
                          if covered else (0,0,0,0))
    return Gdk.MemoryTexture.new(size,size,Gdk.MemoryFormat.R8G8B8A8,GLib.Bytes.new(bytes(pixels)),size*4)


class DesktopView(Gtk.Widget, NotebookSurface, ExplorerSurface, EditorListsSurface):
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

    def ubuntu_wallpaper(self, width, height):
        # Original charcoal facets inspired by the classic Ubuntu greyscale.
        self.gradient(0, 0, width, height, (0, 0), (1, 1),
                      ((0, "#53525a"), (.46, "#33343d"), (1, "#202027")))
        for i in range(4):
            self.gradient(0, i * height / 4, width, height / 4 + 1, (0, 0), (1, 1),
                          ((0, "rgba(255,255,255,.035)"), (.6, "rgba(0,0,0,0)"),
                           (1, "rgba(0,0,0,.07)")))

    def win10_mark(self, x, y, size, color="#ffffff"):
        gap = max(1, size * .075)
        pane = (size - gap) / 2
        for row in range(2):
            for col in range(2):
                self.fill(color, x + col * (pane + gap), y + row * (pane + gap), pane, pane)

    def win10_wallpaper(self, width, height):
        # Original four-pane light study; no system wallpaper or trademark asset imported.
        self.gradient(0, 0, width, height, (0, .2), (1, .64),
                      ((0, "#06264c"), (.47, "#064b87"), (.72, "#087cba"), (1, "#063e82")))
        self.gradient(0, 0, width, height, (.5, 0), (.5, 1),
                      ((0, "rgba(1,9,37,.40)"), (.49, "rgba(4,16,41,0)"), (1, "rgba(0,5,28,.38)")))
        size = min(width * .22, height * .65)
        cx, cy = width * .74, height * .48
        for i in range(5, 0, -1):
            inset = i * size * .036
            self.fill("rgba(55,221,255,.055)", cx - size / 2 - inset, cy - size / 2 - inset,
                      size + 2 * inset, size + 2 * inset, inset)
        pane = size * .478
        for row in range(2):
            for col in range(2):
                x = cx - size / 2 + col * size * .522
                y = cy - size / 2 + row * size * .522
                self.gradient(x, y, pane, pane, (0, 0), (1, 1),
                              ((0, "#43dcfb"), (.042, "#1cb3e7"), (.57, "#1093c8"), (1, "#167dbc")))
                self.fill("rgba(208,255,255,.42)", x, y, pane, 1)

    @staticmethod
    def win10_caption(app):
        return {"files": "Проводник", "chrome": "Chrome", "code": "VS Code",
                "terminal": "Терминал", "settings": "Параметры"}.get(app, app)

    def win10_app_icon(self, app, x, y, size):
        if app in ("files","code"):
            self.snapshot.append_texture(win_shell_glyph(app),self.rect(x,y,size,size))
        elif app == "terminal":
            self.fill("#0c1520", x, y + size * .12, size, size * .77, 2)
            self.label(">_", x + size * .14, y + size * .12, size * .58, "#dceafe", mono=True)
        else:
            self.app_icon(app, x, y, size)

    def win10_taskbar(self, width, top, height, windows, workspace, overlay):
        self.fill("#101a29", 0, top, width, height)
        mid = top + height / 2
        if overlay == "start":
            self.fill("#30425a", 0, top, 44, height)
        self.win10_mark(14, mid - 8, 16, self.foreground("#74caff" if overlay == "start" else "#f2f5fa"))
        # Search icon and a two-window Task View glyph, without depending on symbol fonts.
        self.fill("#e9f1ff", 56, mid - 6, 11, 11, 6)
        self.fill("#101a29", 58, mid - 4, 7, 7, 4)
        self.fill("#e9f1ff", 65, mid + 4, 5, 2)
        if overlay == "task-view":
            self.fill("#30425a", 76, top, 37, height)
        for x, y in ((89, mid - 5), (94, mid - 8)):
            self.fill("#d3e0ed", x, y, 12, 10)
            self.fill("#192b3f", x + 1, y + 1, 10, 8)
        for i, app in enumerate(("files", "chrome", "code", "terminal")):
            x = 116 + i * 37
            if x + 32 > width - 94:
                break
            opened = [v for v in windows if v.get("app") == app and v.get("workspace", 0) == workspace]
            if any(v.get("active") and v.get("state") != "minimized" for v in opened):
                self.fill("#263f57", x, top, 33, height)
            if opened:
                self.fill("#4cb9fa", x + 7, top + height - 2, 19, 2)
            self.win10_app_icon(app, x + 7, mid - 9, 19)
            self._nb_hit((x,top,33,height),"explorer:desktop-taskbar",self.win10_caption(app),path=app)
        self.label(self.scene.get("layout", "EN"), width - 80, mid - 8, 11, "#e2eaf3", width=25)
        self.label("10:00", width - 49, mid - 8, 11, "#e2eaf3", width=44)
        self.fill("#748395", width - 4, top, 1, height)

    def win10_start(self, width, top):
        wm = min(500, width - 2)
        hm = min(326, top - 2)
        y = top - hm
        self.fill("rgba(0,0,0,.25)", 5, y - 2, wm, hm + 2)
        self.fill("#202832", 0, y, wm, hm)
        self.fill("#19212b", 0, y, 45, hm)
        self.label("≡", 14, y + 8, 17)
        self.label("⊙", 14, top - 29, 16)
        self.label("Пуск", 57, y + 11, 14, "#f3f6f9", bold=True, width=wm - 65)
        apps = self.scene.get("startApps", self.scene.get("desktopStartApps", ("chrome", "code", "terminal", "files")))
        selection = self.scene.get("desktopOverlaySelection", 0)
        query = self.scene.get("startQuery", self.scene.get("search", ""))
        has_tiles = wm >= 355 and not query
        list_width = 169 if has_tiles else wm - 58
        show_query = hm >= 146
        row = max(18, min(34, (hm - 32 - (26 if show_query else 0)) / max(1, len(apps))))
        for i, app in enumerate(apps):
            ty = y + 31 + i * row
            if ty + row > top:
                break
            if i == selection:
                self.fill("#34485b", 50, ty, list_width, row - 1)
                self.fill("#63c3ff", 50, ty, 2, row - 1)
            size = min(19, row - 4)
            self.win10_app_icon(app, 59, ty + (row - size) / 2, size)
            self.label(self.win10_caption(app), 85, ty + (row - 15) / 2, 11,
                       "#e9f0f8", width=list_width - 40)
        if not apps:
            self.label("Ничего не найдено", 59, y + 40, 12, "#bfccd7", width=list_width - 16)
        if show_query:
            self.fill("#f3f5f7", 50, top - 26, list_width, 22)
            self.label(str(query or "Поиск приложения"), 57, top - 23, 11, "#253648", width=list_width - 12)
        if has_tiles:
            self.label("Закреплённые", 235, y + 12, 11, "#d2deea", width=wm - 242)
            unit = min(70, (wm - 243) / 2, (hm - 38) / 2)
            for i, app in enumerate(apps[:4]):
                x, ty = 237 + i % 2 * (unit + 4), y + 31 + i // 2 * (unit + 4)
                self.fill(("#1762a1", "#1d4c77", "#176197", "#28405b")[i], x, ty, unit, unit)
                size = min(22, unit * .36)
                self.win10_app_icon(app, x + (unit - size) / 2, ty + (unit - size) * .37, size)
                if unit >= 42:
                    self.label(self.win10_caption(app), x + 4, ty + unit - 15, 9, width=unit - 8)

    def win10_cards(self, width, top, windows, title, selection, workspaces=False, x=0):
        area = width - x
        self.fill("#10243b" if workspaces else "rgba(7,20,38,.91)", x, 0, area, top)
        self.label(title, x + 16, 10, 15 if area >= 250 else 12, bold=True, width=area - 32)
        start = 41
        if workspaces:
            count = self.scene.get("workspaceCount", 1)
            current = self.scene.get("workspace", 0)
            labels = [("Рабочий стол " + str(i + 1), i == current) for i in range(count)]
            sw = min(116, max(70, (area - 35) / max(1, len(labels)) - 7))
            for i, (label, active) in enumerate(labels):
                left = x + 16 + i * (sw + 7)
                if left + sw > width - 9:
                    break
                self.fill("#286090" if active else "#20354b", left, 36, sw, 25)
                self.label(label, left + 5, 41, 10, width=sw - 10)
            start = 73
        if not windows:
            self.label("На этом рабочем столе нет окон", x + 16, start + 5, 11, "#d1e1f3", width=area - 28)
            return
        columns = min(len(windows), 3 if area >= 615 else 2 if area >= 365 else 1)
        cw = (area - 32 - 8 * (columns - 1)) / columns
        rows = (len(windows) + columns - 1) // columns
        ch = min(114, max(31, (top - start - 9 - (rows - 1) * 6) / rows))
        for i, window in enumerate(windows):
            left, y = x + 16 + (i % columns) * (cw + 8), start + (i // columns) * (ch + 6)
            if y + ch > top:
                break
            selected = i == selection
            self.fill("#9cdaff" if selected else "#4f6883", left, y, cw, ch)
            self.fill("#152a42", left + 2, y + 2, cw - 4, ch - 4)
            self.win10_app_icon(window["app"], left + 9, y + 7, 15)
            self.label(window.get("title", self.win10_caption(window["app"])), left + 31, y + 7, 10,
                       "#e1ecf9", width=cw - 39)
            if ch >= 54:
                self.fill("#24517b", left + 8, y + 26, cw - 16, ch - 34)
                self.fill("#c2dbed", left + 8, y + 26, cw - 16, 5)
                self.fill("#5e819e", left + 13, y + 35, (cw - 28) * .65, 2)

    @staticmethod
    def win10_window_bounds(window, index, width, top):
        state = window.get("state")
        if state in ("maximized", "fullscreen"):
            return 0, 0, width, top
        if state in ("left", "right", "snapped-left", "snapped-right"):
            return (width / 2 if state in ("right", "snapped-right") else 0), 0, width / 2, top
        slot = max(0, min(1, window.get("normalSlot", index)))
        w, h = width * .74, top * .75
        return (width - w) * (.21 + .6 * slot), (top - h) * (.22 + .64 * slot), w, h

    def draw_win10(self, width, height):
        workspace = self.scene.get("workspace", 0)
        overlay = self.scene.get("desktopOverlay", "")
        state_windows = self.scene.get("windows", [])
        current = [v for v in state_windows if v.get("workspace", 0) == workspace]
        windows = [v for v in current if v.get("state") != "minimized" and not self.scene.get("showDesktop")]
        windows.sort(key=lambda item: bool(item.get("active")))
        bar = min(36, height * .15)
        top = height - bar
        self.win10_wallpaper(width, top)
        active = next((window for window in windows if window.get("active")), None)
        snapped = {"snapped-left", "snapped-right", "left", "right"}
        right = {"snapped-right", "right"}
        if active and active.get("state") in ("maximized", "fullscreen"):
            windows = [active]
        elif active and active.get("state") in snapped:
            other = [v for v in windows if v is not active and v.get("state") in snapped
                     and (v["state"] in right) != (active["state"] in right)]
            windows = other[-1:] + [active]
        else:
            windows = windows[-2:]
        for i, window in enumerate(windows):
            self.draw_window(window, *self.win10_window_bounds(window, i, width, top), win10=True)
        if overlay in ("task-view", "snap"):
            by_id = {v["id"]: v for v in current}
            ids = self.scene.get("desktopOverlayWindows")
            candidates = list(current) if ids is None else [by_id[i] for i in ids if i in by_id]
        if overlay == "start":
            self.win10_start(width, top)
        elif overlay == "task-view":
            self.win10_cards(width, top, candidates, "Представление задач",
                             self.scene.get("desktopOverlaySelection", -1), workspaces=True)
        elif overlay == "snap":
            x = width / 2 if active and active.get("state") not in right else 0
            limit = width if x else width / 2
            self.win10_cards(limit, top, candidates, "Выберите второе окно",
                             self.scene.get("desktopOverlaySelection", -1), x=x)
        elif self.scene.get("switcher"):
            candidates = current
            ids = self.scene.get("switchChoices")
            if ids:
                by_id = {v["id"]: v for v in candidates}
                candidates = [by_id[i] for i in ids if i in by_id]
            target = self.scene.get("switchTarget")
            self.win10_cards(width, top, candidates, "Переключение окон",
                             next((i for i, v in enumerate(candidates) if v["id"] == target), -1))
        self.win10_taskbar(width, top, bar, state_windows, workspace, overlay)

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

    @staticmethod
    def files_caption(window, win10):
        if window.get("focus") == "image-preview":
            return "Просмотр фотографий" if win10 else "Просмотр изображения"
        if (window.get("fileManager") or {}).get("recent"):
            return "Быстрый доступ" if win10 else "Недавние файлы"
        folder = window.get("folder", "/home/student")
        if folder == "/home/student":
            return "Student" if win10 else "Домашняя папка"
        if folder == "/home/student/.Trash":
            return "Корзина"
        return folder.rsplit("/", 1)[-1] or ("Учебный диск" if win10 else "Файловая система")

    def files(self, window, x, y, w, h, *, win10=False):
        if window.get("focus") == "image-preview" and window.get("imagePreview"):
            data = base64.b64decode(window["imagePreview"].split(",", 1)[1])
            texture = Gdk.Texture.new_from_bytes(GLib.Bytes.new(data))
            self.fill("#242427", x, y, w, h)
            scale = max(0, min((w - 20) / texture.get_width(), (h - 20) / texture.get_height()))
            iw, ih = texture.get_width() * scale, texture.get_height() * scale
            self.snapshot.append_texture(texture, self.rect(x + (w - iw) / 2, y + (h - ih) / 2, iw, ih))
            return
        home = "/home/student"
        folder = window.get("folder", home)
        leaf = self.files_caption(window, win10)
        focus = window.get("focus")
        manager = window.get("fileManager") or {}
        recent = manager.get("recent", False)
        interactive = self.explorer_command and window.get("active") and focus != "file-name"

        def hit(box, action, label, path="", clicks=1):
            if interactive:
                self._nb_hit(box, "explorer:manager-" + action, label, path=path, clicks=clicks)

        search = focus in ("file-search", "file-results")
        query = window.get("input" if focus == "file-search" else "query", "")
        inline_search = win10 and w > 595 and not recent
        fg = "#232323"
        muted = "#5b6470" if win10 else "#5d5c59"
        edge = "#dedfe2" if win10 else "#ddd9d5"
        selected_bg = "#cce8ff" if win10 else "#f4e0d4"
        # Keep the collapsed ribbon and the location bar full-width, even above the sidebar.
        ribbon = 21 if win10 else 0
        bar = y + ribbon
        search_top = bar + (30 if win10 else 34)
        list_top = search_top + (32 if search and not inline_search else 0)
        side = min(155, w * .29)
        status_h = 18
        status_y = y + h - status_h
        self.fill("#ffffff", x, y, w, h)
        self.fill("#fcfcfc" if win10 else "#f5f3f1", x, y, w, list_top - y)
        if win10:
            self.fill("#0067b8", x, y, 47, ribbon)
            self.label("Файл", x + 9, y + 3, 10, "#ffffff")
            for offset, caption in ((56, "Главная"), (118, "Поделиться"), (199, "Вид")):
                self.label(caption, x + offset, y + 3, 10, fg)
            self.fill(edge, x + 47, bar - 1, w - 47, 1)
        for offset, glyph, available, command, caption in (
            (8, "←", window.get("folderCanBack"), "back", "Назад"),
            (26, "→", window.get("folderCanForward"), "forward", "Вперёд"),
            (44, "↑" if win10 else "⌃", manager.get("canGoUp"), "up", "На уровень выше")
        ):
            self.label(glyph, x + offset, bar + 4, 14, fg if available else "#939393")
            if available:
                hit((x + offset - 2, bar + 3, 18, 23), command, caption)
        if recent:
            location = leaf
        elif win10:
            location = (window.get("windowsPath") or folder).replace("\\", "   ›   ")
        elif folder == home or folder.startswith(home + "/"):
            location = "Домашняя папка" + folder[len(home):].replace("/", "   ›   ")
        else:
            location = "Файловая система" + (("   ›   " + folder.strip("/").replace("/", "   ›   ")) if folder != "/" else "")
        address_x = x + 62
        address_right = x + w - (max(167, min(208, int(w * .27))) if inline_search else 37 if not recent else 9)
        self.fill(edge, address_x, bar + 3, address_right - address_x, 23, 0 if win10 else 4)
        self.fill("#ffffff", address_x + 1, bar + 4, address_right - address_x - 2, 21, 0 if win10 else 3)
        self.files_glyph("folder" if win10 else "home", address_x + 6, bar + 9, win10)
        self.label(location, address_x + 25, bar + 6, 11, fg, width=address_right - address_x - 31)
        if inline_search or search:
            fx = address_right + 7 if inline_search else x + 9
            fy = bar + 3 if inline_search else search_top + 1
            field_w = x + w - fx - 9
            self.fill(("#0067b8" if win10 else "#a34f23") if focus == "file-search" else edge,
                      fx, fy, field_w, 23 if inline_search else 25, 0 if win10 else 5)
            self.fill("#ffffff", fx + 1, fy + 1, field_w - 2, 21 if inline_search else 23, 0 if win10 else 4)
            if search:
                prefix = 56 if inline_search else 108
                self.label("Поиск" if inline_search else "Поиск по имени", fx + 8, fy + 4, 10, muted, width=prefix - 12)
                self.field(query, window, fx + prefix, fy + 3, field_w - prefix - 10, 12, fg,
                           focused=focus == "file-search", mono=False, selection_color="#9bc8fa", caret_color="#151515")
            else:
                self.label("Поиск: " + leaf, fx + 8, fy + 4, 10, muted, width=field_w - 16)
            if focus != "file-search":
                hit((fx, fy, field_w, 24), "search", "Поиск по имени")
        if not inline_search and not recent:
            sx = x + w - 33
            self.fill(edge, sx, bar + 3, 25, 23, 4)
            self.fill("#ffffff", sx+1, bar + 4, 23, 21, 3)
            self.chrome_mark("search", sx + 6, bar + 7, 13, muted, "#ffffff")
            hit((sx, bar + 3, 25, 23), "search", "Поиск по имени")

        self.fill("#fafafa" if win10 else "#f5f3f1", x, list_top, side, status_y - list_top)
        self.fill(edge, x + side, list_top, 1, status_y - list_top)
        self.fill(edge, x, list_top, w, 1)
        for i, place in enumerate(manager.get("places", ())):
            ty = list_top + 5 + i * 22 + (6 if win10 and i >= 5 else 0)
            if ty + 21 > status_y:
                break
            if win10 and i == 5:
                self.fill(edge, x + 8, ty - 3, side - 16, 1)
            path, name, icon = place["path"], place["title"], place["kind"]
            # A pinned parent is not the current folder. Highlighting project while
            # showing project/logs misleads the "Выберите project" exercise.
            current = path and (folder == path or (not win10 and path not in ("/", home) and folder.startswith(path + "/")))
            if current:
                self.fill("#e7e7e7" if win10 else selected_bg, x + 5, ty - 1, side - 10, 20, 0 if win10 else 4)
            self.files_glyph(icon, x + 11, ty + 3, win10)
            self.label(name, x + 30, ty + 1, 11, fg, width=side - 35)
            hit((x + 5, ty - 1, side - 10, 21), "place", "Открыть " + name, path)

        entries = window.get("entries", [])
        selected = window.get("item", -1)
        start = list_top + 25
        kind_x = x + side + (w - side) * (.59 if search or recent else .72)
        self.label("Имя", x + side + 11, list_top + 5, 10, muted, width=kind_x - x - side - 21)
        self.label("Папка" if search or recent else "Тип", kind_x + 7, list_top + 5, 10, muted, width=x + w - kind_x - 13)
        self.fill(edge, kind_x, list_top + 3, 1, 17)
        self.fill(edge, x + side + 1, start - 3, w - side - 1, 1)
        row = 22 if win10 else 25
        visible = max(0, int((status_y - start) / row))
        first = max(0, selected - visible + 1)
        for i, entry in enumerate(entries[first:first + visible], first):
            ty = start + (i - first) * row
            is_folder = entry.get("kind") == "folder"
            name = entry.get("title", "")
            extension = name.rsplit(".", 1)[-1].lower() if "." in name.strip(".") else ""
            if i == selected:
                row_focused = bool(window.get("active")) and focus not in ("file-search","file-name")
                if win10 and row_focused:
                    self.fill("#7db4da",x+side+4,ty,w-side-8,row-1)
                    self.fill(selected_bg,x+side+5,ty+1,w-side-10,row-3)
                else:
                    self.fill("#e7e7e7" if win10 else selected_bg,x+side+4,ty,w-side-8,row-1,0 if win10 else 4)
            elif not win10 and (i - first) % 2:
                self.fill("#faf9f8", x + side + 1, ty, w - side - 1, row - 1)
            self.files_glyph("folder" if is_folder else "picture" if extension == "png" else "file",
                             x + side + 11, ty + (row - 12) / 2, win10)
            if i == selected and window.get("focus") == "file-name":
                self.fill("#ffffff", x + side + 28, ty+1, kind_x - x - side - 35, row-3, 2)
                self.field(window.get("input", ""), window, x + side + 31, ty + (row - 15) / 2,
                           kind_x - x - side - 39, 11, fg, mono=False, selection_color="#9bc8fa",
                           caret_color="#151515")
            else:
                self.label(name, x + side + 31, ty + (row - 15) / 2, 11, fg, width=kind_x - x - side - 39)
            kind = ("Папка с файлами" if win10 else "Папка") if is_folder else {
                "py": "Файл Python", "txt": "Текстовый документ", "md": "Документ Markdown",
                "csv": "Таблица CSV", "json": "Файл JSON", "png": "Изображение PNG",
            }.get(extension, ("Файл " + extension.upper()) if extension else "Файл")
            if search:
                relative = entry.get("path", "").removeprefix(folder.rstrip("/") + "/")
                kind = relative.rpartition("/")[0] or "Здесь"
            elif recent:
                kind = entry.get("detail") or kind
            self.label(kind, kind_x + 7, ty + (row - 14) / 2, 10, muted, width=x + w - kind_x - 13)
            row_box = (x + side + 4, ty, w - side - 8, row - 1)
            hit(row_box, "select", "Выбрать " + name, entry["path"])
            hit(row_box, "open", "Открыть " + name + " · двойной щелчок", entry["path"], clicks=2)
        if not entries and status_y - start >= 23:
            empty = ("Открытые в этом занятии файлы появятся здесь" if recent else "Папка пуста" if not search
                     else "Нет совпадений" if query.strip() else "Введите часть имени файла")
            self.label(empty, x + side + 11, start + 7, 11, muted, width=w - side - 21)

        self.fill("#f8f8f8" if win10 else "#f7f5f3", x, status_y, w, status_h)
        self.fill(edge, x, status_y, w, 1)
        status = f"Найдено: {len(entries)}   |   В папке: {leaf}" if search else f"Объектов: {len(entries)}"
        if 0 <= selected < len(entries):
            status += "   |   Выбран: " + entries[selected].get("title", "")
        if focus == "file-name" or window.get("status", "").startswith(("Создана копия:", "К копированию:", "Перемещён:")):
            status = window.get("status") or status
        self.label(status, x + 10, status_y + 2, 10, muted, width=w - 20)

    def files_glyph(self, kind, x, y, win10):
        icon = "#337aae" if win10 else "#67645f"
        if win10 and kind in ("download","desktop"):
            self.snapshot.append_texture(win_shell_glyph(kind),self.rect(x-1,y-1,15,15))
        elif kind == "folder":
            self.fill("#dcae47" if win10 else "#967568", x + 1, y, 6, 4, 1.5)
            self.fill("#f3ca5e" if win10 else "#af8a79", x, y + 3, 14, 9, 1.5)
            self.fill("#ffe391" if win10 else "#ccaa9a", x + 1, y + 4, 12, 1)
        elif kind in ("file", "picture"):
            self.fill(icon, x + 2, y, 10, 12, 1.5)
            self.fill("#ffffff", x + 3, y + 1, 8, 10)
            if kind == "picture":
                self.fill("#7bb29b", x + 4, y + 5, 6, 5)
                self.fill("#cb933f", x + 8, y + 3, 2, 2, 1)
            else:
                self.fill(icon, x + 4, y + 4, 5, 1)
                self.fill(icon, x + 4, y + 7, 5, 1)
        elif kind == "download":
            self.chrome_mark("download", x, y-1, 14, icon)
        else:
            self.label({"home": "⌂", "desktop": "▣", "star": "★",
                        "clock": "◷", "bin": "▤"}[kind], x, y - 3, 13, icon)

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

    def chrome_mark(self, kind, x, y, size, color, background="#3d3d3d"):
        """Small vector browser marks; no missing-glyph squares on either theme."""
        color = self.foreground(color)
        s, pen = size / 16, size * 1.5 / 16
        paths = {
            "back": (((8, 3), (3, 8), (8, 13)), ((3, 8), (13, 8))),
            "forward": (((8, 3), (13, 8), (8, 13)), ((13, 8), (3, 8))),
            "down": (((4, 6), (8, 10), (12, 6)),),
            "home": (((2, 8), (8, 3), (14, 8)), ((4, 7), (4, 14), (12, 14), (12, 7)),
                     ((7, 14), (7, 10), (9, 10), (9, 14))),
            "min": (((3, 12), (13, 12)),),
            "max": (((3, 3), (13, 3), (13, 13), (3, 13), (3, 3)),),
            "restore": (((7,2),(14,2),(14,9),(11,9)), ((3,6),(11,6),(11,14),(3,14),(3,6))),
            "close": (((4, 4), (12, 12)), ((12, 4), (4, 12))),
            "plus": (((3, 8), (13, 8)), ((8, 3), (8, 13))),
            "download": (((8, 2), (8, 10)), ((4, 7), (8, 11), (12, 7)), ((3, 13), (13, 13))),
            "search": (((10.5, 10.5), (14, 14)),),
            "refresh": (((11, 2), (14, 5), (10, 5)),),
            "history": (((8, 4.5), (8, 8), (11, 9.5)), ((1, 3), (1, 7), (5, 7))),
            "sliders": (((2, 5), (14, 5)), ((2, 11), (14, 11))),
            "folder": (((2, 5), (2, 13), (14, 13), (14, 5), (8, 5), (6, 3), (2, 3), (2, 5)),),
            "star": (((8, 1.5), (10, 6), (15, 6), (11, 9), (12.5, 14), (8, 11.3),
                      (3.5, 14), (5, 9), (1, 6), (6, 6), (8, 1.5)),),
        }
        def disk(cx, cy, radius, ink_color):
            r = radius * s
            self.fill(ink_color, x+cx*s-r, y+cy*s-r, 2*r, 2*r, r)
        def ring(cx, cy, radius):
            disk(cx, cy, radius, color)
            disk(cx, cy, radius-1.5, background)
        if kind == "search":
            ring(6.5, 6.5, 5)
        elif kind in ("globe", "history", "refresh", "chrome"):
            ring(8, 8, 6.3)
            if kind == "refresh":
                self.fill(background, x+10.6*s, y+s, 5.4*s, 4.7*s)
            elif kind == "history":
                self.fill(background, x, y+s, 5*s, 6*s)
            elif kind == "chrome":
                ring(8, 8, 3.7)
                paths[kind] = (((4.5, 4.5), (10, 4.5)), ((10.5, 7.5), (8.4, 12)), ((6.5, 10.1), (3.5, 5.6)))
            else:
                paths["globe"] = (((2.5, 8), (13.5, 8)), ((8, 2), (6, 6), (6, 10), (8, 14)),
                                  ((8, 2), (10, 6), (10, 10), (8, 14)))
        elif kind == "more":
            for cy in (3.8, 8, 12.2):
                disk(8, cy, 1.15, color)
        elif kind == "apps":
            for ox in (2, 9):
                for oy in (2, 9):
                    self.fill(color, x+ox*s, y+oy*s, 5*s, 5*s, s)
                    self.fill(background, x+(ox+1.3)*s, y+(oy+1.3)*s, 2.4*s, 2.4*s, .35*s)
        for path in paths.get(kind, ()):
            for (x1, y1), (x2, y2) in zip(path, path[1:]):
                point = Graphene.Point().init(x+x1*s, y+y1*s)
                self.snapshot.save()
                self.snapshot.translate(point)
                self.snapshot.rotate(degrees(atan2(y2-y1, x2-x1)))
                self.fill(color, -pen/2, -pen/2, hypot(x2-x1, y2-y1)*s+pen, pen, pen/2)
                self.snapshot.restore()
        if kind == "sliders":
            for cx, cy in ((6, 5), (11, 11)):
                disk(cx, cy, 2.3, color)
                disk(cx, cy, 1, background)

    def chrome_site_mark(self, url, x, y, size, color, background):
        icon = {"chrome://history": "history", "chrome://bookmarks": "star",
                "chrome://downloads": "download"}.get(url, "globe")
        self.chrome_mark(icon, x, y, size, color, background)

    def chrome_density(self, width):
        # Match the larger Chrome reference without zooming compact lessons or
        # stacking another 25% on top of an already scaled host monitor.
        native = self.get_native()
        surface = native.get_surface() if native else None
        get_scale = getattr(surface, "get_scale", None)
        device = max(1, get_scale() if get_scale else self.get_scale_factor())
        reference = 1+.25*max(0,min(1,(width-1100)/740))
        return min(reference,max(1,1.25/device))

    def chrome_surface_hotspot(self, action, owner, slot):
        if not action.startswith("browser-surface:") or self.chrome_surface_command is None:
            return False
        self.chrome_surface_command(action.split(":", 1)[1], owner, slot)
        return True

    def chrome_surface_hit(self, window, box, action, label, slot=-1):
        if (self.chrome_surface_command and window.get("active") and window.get("id")
                and window.get("focus") != "tab-search"):
            self._nb_hit(box, "browser-surface:" + action, label, cell=slot, path=window["id"])

    def chrome_top(self, window, x, y, w):
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        unit = .81 if w < 710 else self.chrome_density(w)
        tabs_h, nav_h, books_h = 40*unit, 42*unit, 38*unit
        strap = "#3d3d3d"
        hit = partial(self.chrome_surface_hit, window)
        self.fill("#272727", x, y, w, tabs_h)
        if w >= 240:
            self.fill("#646464", x+6*unit, y+7*unit, 28*unit, 28*unit, 10*unit)
            self.chrome_mark("down", x+12*unit, y+13*unit, 16*unit, "#e2e2e2", "#646464")
            if window.get("active") and self.browser_tab_command:
                self._nb_hit((x+6*unit, y+7*unit, 28*unit, 28*unit), "browser-tabs:open",
                             "Поиск открытых вкладок · Ctrl+Shift+A")
        tabs = window.get("tabs", [])
        left, controls = (40*unit if w >= 240 else 4), 100*unit
        avail = max(42, w-left-controls-25*unit)
        count = min(len(tabs), max(1, int(avail/(52*unit))))
        active = max(0, min(len(tabs)-1, window.get("activeTab", 0)))
        start = min(max(0, active-count+1), max(0, len(tabs)-count))
        tw = min(235*unit, avail/max(1, count))
        for i in range(start, start+count):
            tab, current = tabs[i], i == active
            position = x+left+(i-start)*tw
            tone = strap if current else "#282828"
            # The separately drawn close glyph is not a tab selection target.
            hit((position+2*unit, y+6*unit, max(1,tw-27*unit), tabs_h-6*unit), "tab",
                "Открыть вкладку: " + (tab.get("title") or "Новая вкладка"), i)
            if current:
                self.fill(tone, position, y+6*unit, tw, tabs_h-6*unit, 11*unit)
                self.fill(tone, position, y+tabs_h-10*unit, tw, 10*unit)
            else:
                self.fill(tone, position, y+7*unit, tw-1, tabs_h-9*unit, 7*unit)
                if i+1 != active:
                    self.fill("#202020", position+tw-2, y+12*unit, 1, 15*unit)
            if tw >= 68*unit:
                self.chrome_site_mark(tab.get("url",""), position+9*unit, y+13*unit, 16*unit,
                                      "#b7babc", tone)
                label(tab.get("title","Новая вкладка"), position+31*unit, y+12*unit,
                      14*unit, "#f2f2f2" if current else "#bcbcbc", width=tw-55*unit)
            else:
                self.chrome_site_mark(tab.get("url",""), position+6*unit, y+13*unit, 15*unit,
                                      "#b7babc", tone)
            if len(tabs) > 1:
                hit((position+tw-24*unit, y+6*unit, 23*unit, tabs_h-7*unit), "close-tab",
                    "Закрыть вкладку: " + (tab.get("title") or "Новая вкладка"), i)
                self.chrome_mark("close", position+tw-19*unit, y+14*unit, 12*unit,
                                 "#e7e7e7" if current else "#bcbcbe", tone)
        plus = x+left+tw*count+4*unit
        if plus+28*unit <= x+w-controls+8*unit:
            self.fill("#646464", plus, y+7*unit, 28*unit, 28*unit, 14*unit)
            hit((plus,y+7*unit,28*unit,28*unit), "new-tab", "Новая вкладка · Ctrl+T")
            self.chrome_mark("plus", plus+6*unit, y+13*unit, 16*unit, "#e2e2e2", "#646464")
        win10 = self.scene.get("desktopStyle") == "win10"
        for i, icon in enumerate(("min","restore" if win10 and window.get("state")=="maximized" else "max","close")):
            cx = x+w-(90-32*i)*unit
            if win10:
                self.caption_mark(icon,cx,y+13*unit,16*unit,"#e1e1e1")
            else:
                self.chrome_mark(icon, cx, y+13*unit, 16*unit, "#e1e1e1", "#272727")
            if win10:
                self.win10_caption_hit(window,i,(cx-8*unit,y,32*unit,tabs_h))
        nav_y = y+tabs_h
        self.fill(strap, x, nav_y, w, nav_h)
        steps = ("back","forward","refresh","home") if w>=460 else ("back","forward","refresh") if w>=300 else ("back","refresh")
        nav_labels = {"back":"Назад · Alt+←", "forward":"Вперёд · Alt+→", "refresh":"Обновить · Ctrl+R","home":"Учебная начальная страница"}
        for i, icon in enumerate(steps):
            enabled = window.get("canGoBack",False) if icon=="back" else window.get("canGoForward",False) if icon=="forward" else True
            self.chrome_mark(icon, x+(16+i*35)*unit, nav_y+13*unit, 16*unit, "#c4c7c5" if enabled else "#757773", strap)
            if enabled and icon in nav_labels:
                hit((x+(7+i*35)*unit,nav_y+4*unit,33*unit,34*unit), icon, nav_labels[icon])
        roomy = w >= 840
        ox, right = x+(19+35*len(steps))*unit, (145 if roomy else 52)*unit
        ow = max(26, x+w-right-ox)
        # Do not intercept the separate site-info or bookmark icons.
        margin_l,margin_r = ((35*unit,32*unit) if ow >= 90*unit else (2*unit,2*unit))
        hit((ox+margin_l,nav_y+5*unit,max(0,ow-margin_l-margin_r),35*unit), "address", "Адрес страницы · Ctrl+L")
        editing = window.get("focus") == "url" and window.get("active", True)
        address = window.get("input","") if editing else window.get("url","")
        dark = "#292b28" if editing else "#32332f"
        if editing:
            self.fill("#a7c6fa", ox, nav_y+5*unit, ow, 35*unit, 18*unit)
        self.fill(dark, ox+(1.5*unit if editing else 0), nav_y+(6.5 if editing else 5)*unit,
                  ow-(3*unit if editing else 0), (32 if editing else 35)*unit, 17*unit)
        internal = window.get("url","").startswith("chrome://") and not editing and ow >= 230*unit
        if internal:
            self.fill("#20211f", ox+4*unit, nav_y+10*unit, 86*unit, 25*unit, 13*unit)
            self.chrome_mark("chrome", ox+9*unit, nav_y+13*unit, 18*unit, "#f5f5f5","#20211f")
            label("Chrome", ox+29*unit, nav_y+11*unit, 14*unit, "#f5f5f5", width=58*unit)
        elif ow>=90*unit:
            self.fill("#20211f", ox+5*unit, nav_y+10*unit, 25*unit, 25*unit, 13*unit)
            self.chrome_mark("sliders", ox+10*unit, nav_y+14*unit, 15*unit, "#dededc","#20211f")
        text_indent = (99 if internal else 38 if ow>=90*unit else 7)*unit
        address_width = max(1, ow-text_indent-(32 if ow>=90*unit else 6)*unit)
        visible = address[8:] if not editing and address.startswith("https://") else address
        if editing:
            field(visible, window, ox+text_indent, nav_y+13*unit, address_width, 14*unit, "#f3f3f3",
                  focused=True, scroll_key=("address",window.get("id")), selection_color="#415c84", caret_color="#e4e4e4")
        else:
            label(visible, ox+text_indent,nav_y+12*unit,14*unit,"#f3f3f3",width=address_width)
        if ow>=90*unit:
            hit((ox+ow-31*unit,nav_y+5*unit,29*unit,34*unit),"bookmark","Сохранить в закладки · Ctrl+D")
            saved = window.get("url") in window.get("savedBookmarks",[])
            if saved:
                label("★", ox+ow-24*unit, nav_y+9*unit, 17*unit, "#a7c6fa", width=19*unit)
            else:
                self.chrome_mark("star", ox+ow-24*unit, nav_y+14*unit, 16*unit, "#c4c7c5", dark)
        hit((x+w-(136 if roomy else 47)*unit,nav_y+4*unit,26*unit,34*unit),"downloads","Загрузки · Ctrl+J")
        self.chrome_mark("download", x+w-(131 if roomy else 42)*unit, nav_y+12*unit, 18*unit,"#c4c7c5",strap)
        if roomy:
            self.fill("#32332f", x+w-104*unit, nav_y+5*unit, 70*unit, 34*unit, 17*unit)
            label("Учебный", x+w-96*unit, nav_y+13*unit, 12*unit, "#e2e2e2", width=58*unit)
        self.chrome_mark("more", x+w-24*unit, nav_y+12*unit, 16*unit, "#c4c7c5",strap)
        hit((x+w-28*unit,nav_y+4*unit,27*unit,34*unit), "menu", "Меню браузера · Alt+F")
        top = nav_y+nav_h
        if window.get("bookmarks"):
            self.fill(strap, x, top, w, books_h)
            entry_titles = {item["path"]:item["title"] for item in window.get("entries",[]) if item.get("path")}
            titles = {tab.get("url"):tab.get("title") for tab in tabs}
            titles.update(entry_titles)
            px = x+12*unit
            for index, bookmark in enumerate(window.get("savedBookmarks", [])):
                if px >= x+w-164*unit:
                    break
                caption = titles.get(bookmark) or self.browser_short_address(bookmark)
                bw = min(212*unit, self.text_layout(caption, 13*unit, family=self.chrome_font).get_pixel_size()[0]+28*unit,
                         x+w-148*unit-px)
                self.chrome_site_mark(bookmark,px,top+11*unit,15*unit,"#c4c7c5",strap)
                label(caption,px+21*unit,top+10*unit,13*unit,"#eeeeee",width=max(1,bw-21*unit))
                hit((px-3,top+4*unit,bw+5*unit,books_h-8*unit), "saved-bookmark", "Открыть закладку: " + caption, index)
                px += bw+8*unit
            if w>=345:
                self.fill("#686868",x+w-151*unit,top+10*unit,1,16*unit)
                self.chrome_mark("folder",x+w-135*unit,top+10*unit,17*unit,"#c4c7c5",strap)
                label("Все закладки",x+w-112*unit,top+9*unit,13*unit,"#eeeeee",width=108*unit)
                hit((x+w-148*unit,top+4*unit,147*unit,books_h-8*unit), "bookmark-manager", "Все закладки")
            top += books_h
        self.fill("#222326",x,top-1,w,1)
        return top-y

    def chrome(self, window, x, y, w, h):
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        body_top = self.chrome_top(window, x, y, w)
        self.fill("#f8f9fb", x, y + body_top, w, max(1, h - body_top))
        tabs = window.get("tabs", [])
        tab = tabs[window["activeTab"]] if tabs else {}
        body = window.get("body", "") or tab.get("body", "")
        scale = window.get("zoom", 100) / 100
        url = window.get("url", "")
        top = y + body_top
        status = window.get("status", "")
        show_status = not self.scene.get("examMode") and bool(status) and status != "Готово"
        bottom = y + h - (24 if show_status else 0 if url == "chrome://history" else 8)
        entries = window.get("entries", [])
        search_home = url in ("https://www.google.com/","about:blank")
        if search_home or url.startswith("https://www.google.com/search?q="):
            self.browser_search_page(window, x, top, w, bottom, search_home, body, entries, scale)
        elif window.get("sourceReview"):
            self.chrome_source_review(window, x, top, w, bottom)
        elif url == "chrome://history":
            self.chrome_history(window, x, top, w, bottom, entries)
        elif url in ("chrome://bookmarks", "chrome://downloads"):
            self.browser_manager(window, x, top, w, bottom, url, entries, scale)
        else:
            self.browser_document(window, x, top, w, bottom, url,
                                  tab.get("title", "Новая вкладка"), body, entries, scale)
        if window.get("zoom", 100) != 100:
            self.fill("#303134", x + w - 160, y + body_top + 2, 150, 25, 5)
            label("Масштаб  " + str(window["zoom"]) + "%", x + w - 147, y + body_top + 8, 10)
        if window.get("focus") == "find":
            left = x + max(10, w - 300)
            box_width = min(290, w - 20)
            find_y = top + 3
            self.fill("#303134", left, find_y, box_width, 38, 6)
            self.chrome_mark("search", left+8, find_y+11, 14, "#c4c7c5", "#303134")
            field(window.get("input", ""), window, left+29, find_y+10, box_width-42,
                  13, "#f3f3f3", scroll_key=("find", window.get("id")))
        elif url not in ("chrome://bookmarks", "chrome://history", "chrome://downloads") and window.get("focus") in ("downloads", "history", "bookmarks"):
            self.fill("#303134", x + max(10, w - 300), y + 64, min(290, w - 20), 38, 5)
            label({"find": "Поиск", "downloads": "Загрузки", "history": "История", "bookmarks": "Закладки"}.get(window["focus"], "")
                       + "  " + window.get("input", ""), x + max(20, w - 290), y + 74, 11, width=min(270, w - 40))
        if show_status:
            self.fill("#32332f", x, y + h - 24, w, 24)
            label(status, x + 9, y + h - 19, 11, "#e2e2e2", width=w - 18)
        if window.get("tabSearch"):
            self.chrome_tab_search(window, x, y + min(body_top, 42), w, y + h)
        if window.get("chromeMenu") and window.get("active"):
            self.draw_chrome_menu(window, x, y, w, h, y + body_top)

    def draw_chrome_menu(self, window, x, y, width, height, top):
        label = partial(self.label, family=self.chrome_font)
        menu = window["chromeMenu"]
        rows, selected = menu["rows"], menu["selected"]
        hit = partial(self.chrome_surface_hit, window)
        hit((x, y, width, height), "menu", "Закрыть меню браузера")
        left = x + width - min(334, width - 12) - 6
        panel = x + width - 6 - left
        top = max(y + 5, min(top, y + height - 170))
        header, controls = 35, 30
        span = y + height - top - 6
        pitch = max(24, min(28, (span-header-10)//len(rows)))
        paged = len(rows) * pitch + header + 10 > span
        visible = min(len(rows), max(1, int((span-header-10-(controls if paged else 0))/pitch)))
        start = min(max(0, selected-visible+1), len(rows)-visible)
        pane_height = header + visible * pitch + 10 + (controls if paged else 0)
        self.fill("#515357", left, top, panel, pane_height, 9)
        self.fill("#303134", left+1, top+1, panel-2, pane_height-2, 8)
        label("Команды браузера",left+13,top+11,14,"#f2f2f2",width=panel-105,bold=True)
        label(str(window.get("zoom",100))+"%",left+panel-64,top+11,12,"#c4c7c5",width=55)
        self.fill("#515357",left+9,top+header-3,panel-18,1)
        for i, entry in enumerate(rows[start:start+visible], start):
            row_y = top + header + (i-start)*pitch
            if i == selected:
                self.fill("#384962",left+6,row_y,panel-12,pitch-2,5)
            color = "#f2f2f2" if entry["enabled"] else "#757773"
            show_keys = not self.scene.get("examMode")
            key_width = min(109, panel*.39) if show_keys else 0
            label(entry["title"],left+14,row_y+6,13,color,width=panel-key_width-21)
            if show_keys:
                label(entry["keys"],left+panel-key_width,row_y+7,11,
                      "#c4c7c5" if entry["enabled"] else color,width=key_width-7)
            hit((left+5,row_y,panel-10,pitch-1),"menu-option",
                entry["title"] if entry["enabled"] else None, i)
        if paged:
            row_y = top + header + visible*pitch
            for index, (glyph, action, caption) in enumerate((("↑", "menu-prev", "Предыдущий пункт"),
                                                            ("↓", "menu-next", "Следующий пункт"))):
                offset = left + panel / 2 + (index-1)*44
                self.fill("#384962", offset+3,row_y+3,38,controls-7,5)
                label(glyph,offset+17,row_y+4,15,"#f2f2f2")
                hit((offset+3,row_y+3,38,controls-7), action, caption)

    def chrome_tab_search(self, window, x, top, width, bottom):
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        search = window["tabSearch"]
        rows, selected = search["rows"], search["selected"]
        left, pane, pitch = x+8, min(520, width-16), 39
        visible = min(len(rows), max(0, int((bottom-top-110)/pitch)))
        start = min(max(0, selected-visible+1), max(0,len(rows)-visible))
        if pane < 105 or bottom-top < 102:
            return
        self.fill("#16171a", left-1, top, pane+2, 104+visible*pitch, 11)
        self.fill("#303134", left, top+1, pane, 102+visible*pitch, 10)
        self.fill("#a7c6fa", left+10, top+10, pane-20, 35, 7)
        self.fill("#27282b", left+11, top+11, pane-22, 33, 6)
        self.chrome_mark("search", left+19, top+20, 15, "#bdc1c6", "#27282b")
        if not window.get("input"):
            label("Поиск открытых вкладок", left+44, top+18, 13, "#bdc1c6", width=pane-65)
        field(window["input"], window, left+44, top+18, pane-65, 13, "#f3f4f6",
              focused=window.get("active"), scroll_key=("tabs-search",window["id"]), selection_color="#415c84")
        label("Открытые вкладки · " + str(len(rows)) if rows else "Нет совпадений",
              left+13, top+55, 12, "#bdc1c6", width=pane-26)
        for i in range(start, start+visible):
            item = rows[i]
            y = top+75+(i-start)*pitch
            chosen = i == selected
            tone = "#41536d" if chosen else "#303134"
            self.fill(tone, left+6, y, pane-12, pitch-2, 6)
            self.chrome_site_mark(item["url"], left+15, y+10, 17, "#d4e3fb" if chosen else "#bdc1c6", tone)
            label(item["title"], left+43, y+3, 13, "#f3f4f6", width=pane-60)
            label(self.browser_short_address(item["url"]), left+43, y+20, 11, "#c2c8d0", width=pane-60)
            if window.get("active") and self.browser_tab_command:
                self._nb_hit((left+6,y,pane-12,pitch-2), "browser-tabs:select",
                             "Перейти: " + item["title"], path=str(i))
        if not self.scene.get("examMode"):
            label("↑ ↓ выбрать  ·  Enter открыть  ·  Esc закрыть", left+13, top+80+visible*pitch,
                  11, "#bdc1c6", width=pane-26)

    def chrome_source_review(self, window, x, top, width, bottom):
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        review = window["sourceReview"]
        pane, left = min(660,width-28), x+14
        left += max(0,(width-28-pane)/2)
        area=max(0, min(216,bottom-top-16))
        if area < 100 or pane < 145:
            return
        self.fill("#e4e8ef",left,top+8,pane,area,10)
        self.fill("#ffffff",left+1,top+9,pane-2,area-2,9)
        label("Лист сверки",left+16,top+19,20,"#202124",width=pane-32)
        if review["saved"]:
            label("Сверка сохранена",left+16,top+53,15,"#246143",width=pane-32)
            for i, line in enumerate(review["saved"].splitlines()):
                label(line,left+16,top+79+i*21,13,"#3f4651",width=pane-32)
            return
        if area >= 170:
            label("Скопируйте ссылку действующей редакции и внесите её трёхзначный код.",
                  left+16,top+52,13,"#4c5159",width=pane-32)
        row = top+(82 if area>=170 else 55)
        focused = window.get("focus")=="source-review" and window.get("active")
        self.fill("#3078d2" if focused else "#c1c5cf",left+16,row,154,36,6)
        self.fill("#ffffff",left+17,row+1,152,34,5)
        code = review["code"]
        if not code:
            label("Контрольный код",left+25,row+9,13,"#555d69",width=123)
        if focused or code:
            field(code,window,left+25,row+9,135,13,"#202124",focused=focused,
                  scroll_key=("source-review",window.get("id")), selection_color="#a7c6fa", caret_color="#1f334c")
        if window.get("active") and self.browser_tab_command:
            self._nb_hit((left+16,row,154,36),"browser-tabs:review","Контрольный код")
        if area >= 154:
            label("Адрес из буфера",left+16,row+44,12,"#555d69",width=pane-32)
            label(review["copied"] or "Адрес не скопирован",left+16,row+63,13,"#20324c",width=pane-32)

    @staticmethod
    def browser_address_parts(value):
        # The lesson can navigate to an arbitrary typed string. Malformed
        # URLs should render as plain text rather than aborting the frame.
        try:
            parts = urlsplit(value)
            return parts.netloc.lower(), parts.path
        except ValueError:
            return "", ""

    @staticmethod
    def browser_short_address(value):
        host, path = DesktopView.browser_address_parts(value)
        if not host:
            return value
        path = path.strip("/").replace("/", "  ›  ")
        return host + ("  ›  " + path if path else "")

    def browser_centered(self, value, center, y, size, color, width):
        measure = self.text_layout(value, size, family=self.chrome_font)
        advance = min(width, measure.get_pixel_size()[0])
        self.label(value, center - advance / 2, y, size, color, width=width, family=self.chrome_font)

    def google_wordmark(self, x, y, size, centered):
        colors = ("#4285f4", "#ea4335", "#fbbc05", "#4285f4", "#34a853", "#ea4335")
        word = "Google"
        layout = self.text_layout(word, size, family=self.chrome_font)
        attrs = Pango.AttrList()
        for i, color in enumerate(colors):
            rgb = ink(color)
            attr = Pango.attr_foreground_new(*(round(value * 65535) for value in (rgb.red, rgb.green, rgb.blue)))
            attr.start_index, attr.end_index = i, i + 1
            attrs.insert(attr)
        layout.set_attributes(attrs)
        point = Graphene.Point()
        point.init(x - layout.get_pixel_size()[0] / 2 if centered else x, y)
        self.snapshot.save()
        self.snapshot.translate(point)
        self.snapshot.append_layout(layout, ink(colors[0]))
        self.snapshot.restore()

    def browser_search_bar(self, x, y, width, value, active):
        self.fill("#dadce0" if active else "#dfe1e5", x, y, width, 39, 20)
        self.fill("#ffffff", x + 1, y + 1, width - 2, 37, 19)
        label = partial(self.label, family=self.chrome_font)
        label("⌕", x + 14, y + 7, 18, "#70757a", width=22)
        label(value, x + 43, y + 10, 14, "#202124" if active else "#5f6368", width=width - 60)

    def browser_search_page(self, window, x, top, width, bottom, home, query, entries, scale):
        label = partial(self.label, family=self.chrome_font)
        pad = min(36, width * .075)
        self.fill("#ffffff", x, top, width, bottom - top)
        if home:
            logo_size = 49 if bottom - top < 300 else 64
            label("Учебный поиск", x + width - 124, top + 12, 11, "#5f6368", width=110)
            logo_y = top + max(22, min(74, (bottom - top - 133) * .35))
            self.google_wordmark(x + width / 2, logo_y, logo_size * min(1.18, scale), True)
            bar_w = min(584, width - 2 * pad)
            bar_y = logo_y + (logo_size + 20) * min(1.18, scale)
            if window.get("active") and self.chrome_surface_command:
                self._nb_hit((x+(width-bar_w)/2,bar_y,bar_w,44),"browser-surface:page-search","Введите поисковый запрос",path=window["id"])
            self.browser_search_bar(x + (width - bar_w) / 2, bar_y, bar_w, "Поиск в Google", False)
            self.browser_centered("Поиск в адресной строке" if self.scene.get("examMode") else "Начните поиск в адресной строке: Ctrl+L", x + width / 2, bar_y + 54,
                                  12, "#5f6368", bar_w)
            if bottom - bar_y > 106:
                self.fill("#f1f3f4", x, bottom - 32, width, 32)
                label("Учебная копия · Интернет не используется", x + pad, bottom - 24, 11,
                      "#5f6368", width=width - 2 * pad)
            return
        left = x + (133 if width >= 700 else pad)
        bar_w = min(612, x + width - left - pad)
        if width >= 700:
            self.google_wordmark(x + pad, top + 14, 22, False)
        if window.get("active") and self.chrome_surface_command:
            self._nb_hit((left,top+9,bar_w,40),"browser-surface:page-search","Изменить поисковый запрос",path=window["id"])
        self.browser_search_bar(left, top + 9, bar_w, query, True)
        label("Все", left + 4, top + 55, 12, "#202124", width=66)
        label("Учебный поиск", left + 45, top + 55, 11, "#5f6368", width=bar_w - 45)
        self.fill("#ebedf0", x, top + 76, width, 1)
        self.fill("#202124", left + 4, top + 74, 24, 2)
        first_y = top + 86
        if not entries:
            label("По этому запросу ничего не найдено", left, first_y + 6, 16, "#202124", width=bar_w)
            label("Проверьте слова в запросе или попробуйте другой.", left, first_y + 34, 13,
                  "#5f6368", width=bar_w)
            return

        pitch = min(84, max(46, (bottom - first_y) / min(3, len(entries))))
        visible = max(1, int((bottom - first_y + 3) / pitch))
        selected = window.get("item", -1)
        start = max(0, selected - visible + 1)
        for i, entry in enumerate(entries[start:start + visible], start):
            row_y = first_y + (i - start) * pitch
            if window.get("active") and self.chrome_surface_command:
                self._nb_hit((left,row_y,bar_w,max(1,min(pitch-2,bottom-row_y))),"browser-surface:search-result",
                             "Открыть: "+entry["title"],cell=i,path=window["id"])
            if i == selected and window.get("focus") == "body":
                self.fill("#e9f1fd", left - 8, row_y - 3, bar_w + 12, pitch - 2, 8)
                self.fill("#1a73e8", left - 8, row_y + 3, 2, pitch - 14)
            path = entry.get("path", "")
            host, _ = self.browser_address_parts(path)
            self.fill("#e9eef6", left + 1, row_y + 2, 22, 22, 11)
            self.browser_centered((host[:1] or "↗").upper(), left + 12, row_y + 5, 11, "#36567d", 20)
            label(self.browser_short_address(path), left + 33, row_y + 3, 11, "#5f6368", width=bar_w - 33)
            label(entry["title"], left, row_y + 23, min(22, 18 * scale), "#1a0dab", width=bar_w)
            detail = entry.get("detail") or {
                "github.com": "Исходный код, документация и выпуски проекта.",
                "docs.python.org": "Руководство и справочные материалы по Python.",
            }.get(host, "")
            if not detail and path == "https://practice.local/tutorials/touch-typing":
                detail = "Советы и упражнения для слепой печати."
            if pitch >= 64 and detail:
                label(detail, left, row_y + 49, 12, "#4d5156", width=bar_w)

    def browser_history_hotspot(self, action, path):
        prefix = "browser-history:"
        if not action.startswith(prefix) or self.browser_history_command is None:
            return False
        self.browser_history_command(action[len(prefix):], path)
        return True

    def browser_tab_hotspot(self, action, path):
        prefix = "browser-tabs:"
        if not action.startswith(prefix) or self.browser_tab_command is None:
            return False
        self.browser_tab_command(action[len(prefix):], path)
        return True

    def chrome_history(self, window, x, top, width, bottom, entries):
        """Paint in Chrome logical units and bind clicks to the same scaled controls."""
        density = self.chrome_density(width)
        def hit(rx, ry, rw, rh, action, title, path=""):
            self._nb_hit((x+rx*density,top+ry*density,rw*density,rh*density),
                         "browser-history:"+action,title,path=path)
        self.snapshot.save()
        self.snapshot.translate(Graphene.Point().init(x, top))
        self.snapshot.scale(density, density)
        try:
            self._draw_chrome_history(window, 0, 0, width/density, (bottom-top)/density, entries, hit)
        finally:
            self.snapshot.restore()

    def _draw_chrome_history(self, window, x, top, width, bottom, entries, hit):
        """Only the local lesson's visit ledger is rendered, never host history."""
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        bg, card, fg, muted, blue = "#252629", "#2d2e31", "#e2e2e2", "#bdc1c6", "#a7c6fa"
        self.fill(bg, x, top, width, bottom-top)
        roomy = width >= 725 and bottom-top >= 140
        rail = min(254, width*.24) if roomy else 0
        if roomy:
            self.chrome_mark("chrome",x+18,top+13,27,fg,bg)
            label("История",x+65,top+13,22,fg,bold=True,width=rail-70)
            self.fill("#89b3f8",x,top+64,rail,40,22)
            self.fill("#89b3f8",x,top+64,rail/2,40)
            self.chrome_mark("history",x+24,top+74,18,"#161c22","#89b3f8")
            label("История Chrome",x+64,top+74,14,"#17212a",bold=True,width=rail-72)
            label("Посещения в тренажёре",x+64,top+118,12,muted,width=rail-72)
        else:
            self.chrome_mark("chrome",x+16,top+6,20,fg,bg)
            label("История",x+43,top+6,16,fg,bold=True,width=width-60)
        left = x+rail+max(14,(width-rail-960)/2)
        pane = min(960,x+width-left-14)
        if pane <= 85:
            return
        shallow = bottom-top < 290
        sy, sh = top+(8 if roomy else 31), 35 if shallow else 42
        sw = min(698,pane-2)
        query = window.get("historySearch") or ""
        selected = window.get("item", -1)
        focused = (window.get("active", True) and window.get("focus") == "history" and selected < 0)
        interactive = window.get("active", True) and self.browser_history_command and "historySearch" in window
        stroke = 1.6 if focused else 1
        self.fill(blue if focused else "#515357",left+3,sy,sw,sh,sh/2)
        self.fill("#292929",left+3+stroke,sy+stroke,sw-2*stroke,sh-2*stroke,sh/2-stroke)
        self.chrome_mark("search",left+17,sy+(sh-16)/2,16,muted,"#292929")
        search_y = sy+(sh-17)/2
        if not query:
            label("Поиск в истории",left+40,search_y,13,muted,width=sw-48)
        if query or focused:
            field(query,window,left+40,search_y,sw-48,13,fg,focused=focused,
                  scroll_key=("history-search",window.get("id")),selection_color="#415c84",caret_color=fg)
        if interactive:
            hit(left+3,sy,sw,sh,"search","Поиск в истории · Ctrl+F")
        nav_y = sy+sh+(4 if shallow else 10)
        label("Недавние",left+19,nav_y+8,14,blue,bold=True,width=pane-36)
        line_y = nav_y+(26 if shallow else 42)
        self.fill("#3c3d41",left+4,line_y,pane-4,1)
        self.fill(blue,left+19,line_y-2,72,3,1.5)
        panel_y = line_y+(9 if shallow else 24)
        if bottom-panel_y < 28:
            return
        head_h, pitch = (32,31) if shallow else (58,44)
        visible = min(len(entries), max(0,int((bottom-panel_y-head_h-8)/pitch)))
        first = max(0,min(len(entries)-visible,selected-visible+1)) if visible else 0
        panel_h = min(bottom-panel_y-3, head_h+visible*pitch+9)
        self.fill("#212225",left-1,panel_y-1,pane+2,panel_h+2,10)
        self.fill(card,left,panel_y,pane,panel_h,10)
        heading = ("Найдено: "+str(len(entries))) if query else "Посещения в этом занятии"
        if not entries:
            heading = "Ничего не найдено" if query else "История пока пуста"
        label(heading,left+24,panel_y+(8 if shallow else 25),16,fg,bold=True,width=pane-48)
        if visible == 0:
            return
        for idx, entry in enumerate(entries[first:first+visible],first):
            row_y = panel_y+head_h+(idx-first)*pitch
            chosen = idx == selected
            path, title = entry.get("path",""), entry.get("title","")
            row_bg = "#384962" if chosen else card
            if chosen:
                self.fill(row_bg,left+8,row_y+2,pane-16,pitch-4,6)
                self.fill(blue,left+8,row_y+6,2,pitch-12,1)
            self.chrome_site_mark(path,left+22,row_y+(pitch-16)/2,16,blue if chosen else muted,row_bg)
            ty = row_y+(pitch-16)/2
            host,_ = self.browser_address_parts(path)
            title_w = min(self.text_layout(title,13,family=self.chrome_font).get_pixel_size()[0]+6,
                          pane*(.66 if pane>=330 else .74),pane-72)
            label(title,left+48,ty,13,fg,bold=True,width=title_w)
            if host and pane-title_w >= 168:
                label(host,left+58+title_w,ty+1,12,muted,width=pane-84-title_w)
            if chosen and pane >= 260 and not self.scene.get("examMode"):
                label("Enter",left+pane-57,ty+1,11,blue,width=44)
            if interactive and path:
                hit(left+8,row_y+2,pane-16,pitch-4,"entry","Выбрать: "+title+" · Enter — открыть",path=path)
        if len(entries)>visible:
            track = max(6,panel_h-head_h-10)
            thumb = max(19,track*visible/len(entries))
            read = (track-thumb)*first/(len(entries)-visible)
            self.fill("#3b3c40",left+pane-5,panel_y+head_h,3,track,1.5)
            self.fill("#9aa0a6",left+pane-5,panel_y+head_h+read,3,thumb,1.5)

    def browser_manager(self, window, x, top, width, bottom, url, entries, scale):
        label = partial(self.label, family=self.chrome_font)
        hit = partial(self.chrome_surface_hit, window)
        title, icon = {"chrome://bookmarks": ("Закладки", "☆"),
                       "chrome://downloads": ("Загрузки", "↓")}[url]
        self.fill("#f3f6fc", x, top, width, bottom - top)
        self.fill("#dce7fc", x, top, width, 46)
        label(icon, x + 18, top + 12, 18, "#29466b", width=23)
        label(title, x + 54, top + 12, 18, "#202124", width=170)
        panel_w = min(650, width - 38)
        panel_x = x + (width - panel_w) / 2
        row_y = top + 58
        pitch = min(55, max(38, 46 * scale))
        if not entries:
            label("Пока ничего нет", panel_x + 16, row_y + 11, 14, "#5f6368", width=panel_w - 32)
            return
        visible = max(1, int((bottom - row_y) / pitch))
        selected = window.get("item", -1)
        if url == "chrome://downloads":
            # The filename and its Show in folder control share one download card.
            # They remain distinct keyboard targets in the original entries list.
            files = [(i, row) for i, row in enumerate(entries) if row.get("kind") == "file"]
            can_reveal = 0 <= selected < len(entries) and entries[selected].get("kind") == "reveal"
            current = next((n for n, (i, _) in enumerate(files)
                            if selected == i or can_reveal and selected == i+1), -1)
            first = max(0, current-visible+1)
            for idx, entry in files[first:first+visible]:
                bw = min(148, panel_w * .43)
                bx = panel_x + panel_w - bw - 8
                self.fill("#ffffff", panel_x, row_y, panel_w, pitch-3, 8)
                if selected == idx:
                    self.fill("#dbe9fc", panel_x+5, row_y+3, bx-panel_x-10, pitch-9, 5)
                label("↓", panel_x+12, row_y+10, 17, "#365e98")
                label(entry["title"], panel_x+36, row_y+4, 14, "#1a427e", width=bx-panel_x-45)
                label("Загрузки", panel_x+36, row_y+22, 11, "#5f6368", width=bx-panel_x-45)
                hit((panel_x, row_y, bx-panel_x-3, pitch-3), "page-entry", "Открыть " + entry["title"], idx)
                focused = can_reveal and selected == idx+1
                self.fill("#1a5ea9" if focused else "#e6edf8", bx, row_y+6, bw, pitch-16, 12)
                if focused: self.fill("#dbe9fc", bx+2, row_y+8, bw-4, pitch-20, 10)
                self.browser_centered("Показать в папке" if bw>113 else "В папку",
                                      bx+bw/2, row_y+11, 12, "#174682", bw-8)
                hit((bx,row_y+6,bw,pitch-16), "reveal-download", "Показать в папке: " + entry["title"], idx)
                row_y += pitch
            return
        start = max(0, selected - visible + 1)
        self.fill("#ffffff", panel_x, row_y, panel_w, min(len(entries), visible) * pitch, 9)
        for i, entry in enumerate(entries[start:start + visible], start):
            if i == selected:
                self.fill("#deeafd", panel_x + 4, row_y + 2, panel_w - 8, pitch - 4, 6)
            label(icon, panel_x + 13, row_y + 11, 16, "#4b6586")
            label(entry["title"], panel_x + 42, row_y + 5, 14, "#202124", width=panel_w - 58)
            label(self.browser_short_address(entry.get("path", "")), panel_x + 42, row_y + 23, 11,
                  "#526274", width=panel_w - 58)
            hit((panel_x,row_y,panel_w,pitch-2), "page-entry", "Открыть " + entry["title"], i)
            row_y += pitch

    def browser_document(self, window, x, top, width, bottom, url, title, body, entries, scale):
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        host, path = self.browser_address_parts(url)
        repository, python = host == "github.com", host == "docs.python.org"
        release = repository and "/releases" in path
        page_bg = "#ffffff" if repository else "#f6f7f9" if python else "#fafbfc"
        header = "#f6f8fa" if repository else "#285273" if python else "#173640"
        site_name = "◉  GitHub" if repository else "Python" if python else (host or "Материалы")
        if host == "practice.local":
            if path.startswith("/workshop/"):
                site_name, header, page_bg = "Мастерская  /  Отчёты", "#25493d", "#fcfcf8"
            elif path.startswith("/handbook/"):
                site_name, header, page_bg = "Справочник  /  Рабочие инструкции", "#583f3b", "#fcf9f5"
            elif path.startswith("/releases/"):
                site_name, header, page_bg = "Версии  /  Журнал изменений", "#3f3b5c", "#faf9fe"
        text_ink = "#1f2328" if repository else "#263342"
        pad = min(64, width * .07)
        left, pane = x + pad, width - pad * 2
        self.fill(page_bg, x, top, width, bottom - top)
        self.fill(header, x, top, width, 32)
        label(site_name, left, top + 6, 15, "#1f2328" if repository else "#ffffff", width=pane)
        content = top + 43
        if python and width >= 680:
            self.fill("#e8eef3", left, content, 145, bottom - content - 5)
            label("Содержание", left + 12, content + 10, 13, "#234968", width=121)
            label("Документация", left + 12, content + 39, 12, "#234968", width=121)
            label("Версия Python 3", left + 12, content + 61, 11, "#536c7f", width=121)
            left, pane = left + 166, pane - 166
        label(title, left, content, min(31, 24 * scale), text_ink, width=pane)
        if repository:
            label("Релизы" if release else "Код", left, content + 32, 12, "#1f2328", width=pane)
            self.fill("#d0d7de", left, content + 51, pane, 1)
            self.fill("#fd8c73", left, content + 49, 52 if release else 29, 2)
            content += 20
        body_y = content + 39
        if repository:
            self.fill("#d0d7de", left, body_y, pane, bottom - body_y - 7, 6)
            self.fill("#ffffff", left + 1, body_y + 1, pane - 2, bottom - body_y - 9, 5)
            label("◇  Заметки к выпуску" if release else "▤  README", left + 12, body_y + 7, 11, "#57606a", width=pane - 24)
            body_y, left, pane = body_y + 28, left + 12, pane - 24
        body_cursor = window.get("bodyCursor", 0)
        body_anchor = window.get("bodyAnchor", 0)
        body_field = dict(window, cursor=body_cursor, anchor=body_anchor)
        pitch = 22 * scale
        max_lines = max(1, int((bottom - body_y - 3) / pitch))
        lines = body.split("\n")
        target_line = body.encode("utf-16-le")[:max(0, body_cursor) * 2].decode("utf-16-le", "ignore").count("\n")
        first_line = max(0, target_line - max_lines + 1) if body_cursor != body_anchor else 0
        offset = 0
        for i, line in enumerate(lines):
            if i >= first_line and body_y + pitch <= bottom - 3:
                field(line, body_field, left, body_y, pane, 14 * scale, text_ink, offset=offset,
                      focused=body_cursor != body_anchor)
                body_y += pitch
            offset += self.units(line) + 1
        if entries:
            row_h = min(34, 29 * scale)
            selected = window.get("item", -1)
            start_y = min(body_y + 7, bottom - row_h)
            if selected >= 0:
                start_y = min(start_y, max(content + 24, bottom - min(len(entries), selected + 1) * row_h))
            visible = max(1, int((bottom - start_y + 1) / row_h))
            start = max(0, selected - visible + 1)
            if start_y < body_y + 2:
                self.fill(page_bg, left - 3, start_y, pane + 6, bottom - start_y)
            for i, entry in enumerate(entries[start:start + visible], start):
                row_y = start_y + (i - start) * row_h
                if selected == i and window.get("focus") == "body":
                    self.fill("#d8e8ff", left - 4, row_y, pane + 5, row_h - 2, 5)
                label("↓" if entry.get("kind") == "download" else "↗", left + 4, row_y + 2, 13, "#365d88")
                label(entry["title"], left + 23, row_y + 2, 13 * scale, "#205496", width=pane - 25)
                self.chrome_surface_hit(window, (left,row_y,pane,row_h-2), "page-entry", entry["title"], i)

    def workbench_mark(self, name, x, y, size, color):
        """Draw common editor icons without relying on optional font glyphs."""
        color = self.foreground(color)
        paths = (((2, 11), (2, 2), (10, 2), (10, 4)),
                 ((2, 11), (4, 11)), ((5, 5), (14, 5), (14, 14), (5, 14), (5, 5))) if name == "copy" else (
                 ((4, 5.5), (4, 10.5)), ((11.5, 6), (11.5, 7.5), (9.5, 9.5), (4, 9.5)))
        scale, stroke = size / 16, size * 1.35 / 16
        for path in paths:
            for (x1, y1), (x2, y2) in zip(path, path[1:]):
                offset = Graphene.Point()
                offset.init(x + x1 * scale, y + y1 * scale)
                self.snapshot.save()
                self.snapshot.translate(offset)
                self.snapshot.rotate(degrees(atan2(y2 - y1, x2 - x1)))
                self.fill(color, -stroke / 2, -stroke / 2, hypot(x2 - x1, y2 - y1) * scale + stroke, stroke, stroke / 2)
                self.snapshot.restore()
        if name == "branch":
            for cx, cy in ((4, 3.5), (4, 12.5), (11.5, 4)):
                mx, my = x + cx * scale, y + cy * scale
                outer, inner = 2.65 * scale, 1.3 * scale
                self.fill(color, mx - outer, my - outer, 2 * outer, 2 * outer, outer)
                self.fill(CODE_BG, mx - inner, my - inner, 2 * inner, 2 * inner, inner)

    def code_file_icon(self, name, x, y):
        if name.lower().endswith(".ipynb"):
            # A compact, high contrast notebook badge that remains readable at small sizes.
            self.fill("#f4a261", x+1, y+4, 12, 8, 4)
            self.fill(CODE_BG, x+3, y+6, 8, 4, 2)
            self.fill("#f4a261", x+11, y+2, 2, 2)
            self.fill("#b1bac4", x+1, y+12, 2, 2)
        elif name.lower().endswith(".py"):
            self.python_file_icon(x,y)
        else:
            self.fill("#8b949e",x+2,y+1,10,13,1)
            self.fill(CODE_INSET,x+3,y+2,8,11)
            for line in (5,8):
                self.fill("#58a6ff" if name.lower().endswith(".md") else "#8b949e",x+4,y+line,5,1)

    def code_source_control(self, source, x, y, width, height):
        changes = source.get("changes", [])
        self.label("⌄  CHANGES",x+8,y+37,10,CODE_FG,width=width-75,bold=True)
        branch=source.get("branch","main")
        self.workbench_mark("branch",x+width-61,y+38,12,CODE_MUTED)
        self.label(branch,x+width-44,y+37,10,CODE_MUTED,width=38)
        focus = source.get("focus")
        message, caret = source.get("message", ""), source.get("messageCursor", 0)
        self.fill("#2f81f7" if focus == "scm-message" else CODE_BORDER, x+8, y+57, width-16, 27, 3)
        self.fill(CODE_BG, x+9, y+58, width-18, 25, 2)
        if focus == "scm-message":
            # Keep the insertion point visible as a long message is edited.
            start = max(0, caret - max(4, int((width-32)/7)))
            displayed = message[start:caret] + "│" + message[caret:]
        else:
            displayed = message or ("Message" if self.scene.get("examMode") else "Message (Ctrl+Enter)")
        self.label(displayed, x+14, y+63, 11, CODE_FG if message or focus=="scm-message" else CODE_MUTED, width=width-29)
        self._nb_hit((x+8,y+57,width-16,27), "explorer:scm-message", "Сообщение локального коммита")
        enabled = source.get("canCommit", False) and bool(message.strip())
        self.fill("#238636" if enabled else "#182821", x+8, y+89, width-16, 23, 3)
        self.label("✓  Commit",x+(width-self.text_width("✓  Commit",11))/2,y+93,11,"#ffffff" if enabled else CODE_MUTED,width=width/2+10)
        if enabled:
            self._nb_hit((x+8,y+89,width-16,23), "explorer:scm-commit", "Зафиксировать подготовленные изменения")
        selected = source.get("selected", -1)
        # Flatten headers and files into a viewport, so a keyboard selection scrolls
        # into view without rendering over the lower status bar.
        listing = []
        for staged, heading in ((True,"Staged Changes"), (False,"Changes")):
            group = [(i,c) for i,c in enumerate(changes) if bool(c.get("staged")) == staged]
            if not group and staged:
                continue
            listing += [(-1,(heading,len(group)))] + group
        slot = next((n for n,(i,_) in enumerate(listing) if i==selected), 0) if selected>=0 else 0
        capacity = max(0,int((height-139)/22))
        start = max(0,slot-capacity+1)
        for n,(i,item) in enumerate(listing[start:start+capacity]):
            row = y+119+22*n
            if i == -1:
                self.fill(CODE_INSET, x,row,width,21)
                self.label("⌄  " + item[0], x+8,row+2,11,CODE_FG,width=width-32)
                self.fill("#30363d",x+width-27,row+3,20,15,7)
                self.label(str(item[1]),x+width-17-self.text_width(str(item[1]),10)/2,row+3,10,CODE_FG,width=17)
                continue
            path,state,staged = item["path"],item["state"],item.get("staged",False)
            if i==selected: self.fill(CODE_LIST_SELECTION,x+1,row,width-3,21)
            self.code_file_icon(path.split("/")[-1],x+7,row+3)
            self.label(path.split("/")[-1],x+25,row+2,11,CODE_FG,width=width-69)
            self.label(state,x+width-18,row+2,11, "#ff7b72" if state=="D" else "#d29922" if state=="M" else "#7ee787",width=15)
            self.label("−" if staged else "+",x+width-43,row+1,14,CODE_FG,width=16)
            self._nb_hit((x,row,width-48,21),"explorer:" + ("scm-index" if staged else "source-control"),"Diff: "+path,path=path)
            self._nb_hit((x+width-48,row,25,21),"explorer:scm-" + ("unstage" if staged else "stage"),"Убрать из индекса" if staged else "Подготовить",path=path)
        if focus == "scm-menu" and 0<=selected<len(changes):
            it=changes[selected]; staged=it.get("staged",False)
            top=y+max(56,min(height-51,119+(slot-start+1)*22))
            self.fill(CODE_BORDER,x+9,top,width-18,28,3)
            self.fill("#1f2937",x+10,top+1,width-20,26,2)
            self.label("Unstage Changes" if staged else "Stage Changes",x+18,top+6,11,CODE_FG,width=width-32)
            self._nb_hit((x+9,top,width-18,28),"explorer:scm-" + ("unstage" if staged else "stage"),"Применить к выбранному файлу",path=it["path"])
        if not changes and height>187:
            self.label("Рабочая копия чиста",x+10,y+146,11,CODE_MUTED,width=width-21)

    def code_working_diff(self, source, x, y, width, height, tab_h):
        idx, rows = source.get("selected", -1), source.get("changes", [])
        if not 0 <= idx < len(rows):
            return False
        change = rows[idx]
        path = change["path"]
        self.fill(CODE_BG, x, y, width, height - 19)
        self.fill(CODE_INSET, x, y, width, tab_h)
        tab_width = min(width, max(190, self.text_width(path.split("/")[-1], 12) + 135))
        self.fill(CODE_BG, x, y, tab_width, tab_h)
        self.fill("#f78166", x, y, tab_width, 2)
        self.fill(CODE_BORDER, x + tab_width - 1, y, 1, tab_h)
        self.label(path.split("/")[-1] + (" (Index)" if change.get("staged") else " (Working Tree)"), x + 13, y + 7, 12, CODE_FG, width=tab_width - 21)
        self.label("  ›  ".join(path.split("/")), x + 12, y + tab_h + 5, 11, CODE_MUTED, width=width - 20)
        pane = width / 2
        body = y + tab_h + 24
        aligned = change.get("rows") or []
        visible = max(0, int((y + height - 40 - body) / 19))
        first = next((i for i, row in enumerate(aligned) if row["changed"]), 0)
        start = max(0, first - 2)
        for col, side, bg, ink, sign, title in (
            (x, "before", "#351b21", "#ff7b72", "−", "HEAD" if change.get("staged") else "Index"),
            (x + pane, "after", "#142b22", "#7ee787", "+", "Index" if change.get("staged") else "Working Tree"),
        ):
            self.fill(CODE_INSET, col, body, pane, 24)
            self.label(title, col + 12, body + 4, 11, CODE_MUTED, width=pane - 17)
            for i, pair in enumerate(aligned[start:start + visible]):
                row = body + 25 + i*19
                line = pair.get(side)
                tint = pair["changed"] and line is not None
                if pair["changed"]:
                    self.fill(bg if tint else CODE_INSET, col, row, pane, 19)
                if line is None:
                    continue
                self.label(str(line["number"]), col + 6, row + 2, 10, CODE_MUTED, width=29, mono=True)
                self.label(sign if tint else "", col + 29, row + 1, 11, ink, width=11)
                self.label(line["text"], col + 43, row + 1, 11, CODE_FG, width=pane - 47, mono=True)
        self.fill(CODE_BORDER, x + pane, body, 1, max(1, y + height - body - 19))
        return True

    def python_file_icon(self, x, y):
        """Two-tone Python badge at the Explorer's file-icon size."""
        self.fill("#58a6ff", x + 1, y + 1, 9, 7, 2)
        self.fill("#e3b341", x + 4, y + 7, 9, 7, 2)
        self.fill(CODE_BG, x + 6, y + 3, 1, 1)
        self.fill(CODE_BG, x + 9, y + 11, 1, 1)

    def code_welcome(self, window, x, y, w, h):
        width = min(760, w - 42)
        left = x + (w - width) / 2
        compact = h < 250
        columns = width >= 415 or compact and width >= 350
        top = y + max(10, min(61, (h - 258) / 2))
        section_y = top + (47 if compact else 75)
        start_width = min(294, width * .53) if columns else width
        row_height = 28 if compact else 42
        gap = 6
        self.fill(CODE_INSET, x, y + h - 19, w, 19)
        self.fill(CODE_BORDER, x, y + h - 19, w, 1)
        self.app_icon("code", left, top + 2, 32 if compact else 40)
        heading = left + (45 if compact else 54)
        self.label("Visual Studio Code", heading, top - 1, 22 if compact else 24, CODE_FG,
                   width=left + width - heading, bold=True)
        self.label("Папка проекта не открыта", heading + 1, top + (26 if compact else 31), 13, CODE_MUTED,
                   width=left + width - heading - 1)
        self.label("Начало", left, section_y, 14, CODE_FG, bold=True)
        first_row = section_y + 23
        for index, (glyph, title, keys) in enumerate((("folder", "Открыть папку", "Ctrl+K → Ctrl+O"),
                                                      ("history", "Открыть недавнее", "Ctrl+R"))):
            row = first_row + index * (row_height + gap)
            self.fill(CODE_BORDER, left, row, start_width, row_height, 7)
            self.fill(CODE_ROW, left + 1, row + 1, start_width - 2, row_height - 2, 6)
            self.chrome_mark(glyph, left + 9, row + (row_height - 15) / 2, 15, "#58a6ff", CODE_ROW)
            keys_size = 10 if start_width < 235 else 11
            show_keys = not self.scene.get("examMode")
            keys_width = self.text_width(keys, keys_size) + 12 if show_keys else 0
            self.label(title, left + 31, row + (row_height - 17) / 2, 11 if start_width < 235 else 13,
                       CODE_FG, width=start_width - keys_width - 41, bold=True)
            if show_keys:
                self.label(keys, left + start_width - keys_width + 3, row + (row_height - 15) / 2, keys_size,
                           CODE_MUTED, width=keys_width - 9)
        recent_x = left + start_width + 25 if columns else left
        recent_y = section_y if columns else first_row + 2 * (row_height + gap) + 9
        recent_width = left + width - recent_x
        recent = (self.scene.get("circleProject") or {}).get("recentProjects", ())
        self.label("Недавние проекты", recent_x, recent_y, 14, CODE_FG, width=recent_width, bold=True)
        row_top = recent_y + 23
        item_height = 29 if compact else 37
        capacity = max(0, int((y + h - 23 - row_top) / item_height))
        for index, item in enumerate(recent[:min(5, capacity)]):
            row = row_top + index * item_height
            self.fill(CODE_BORDER, recent_x, row + item_height - 1, recent_width, 1)
            self.chrome_mark("folder", recent_x + 2, row + (item_height - 14) / 2, 14, CODE_MUTED, CODE_BG)
            self.label(item["title"], recent_x + 23, row + (1 if compact else 4), 12, "#58a6ff",
                       width=recent_width - 25, bold=True)
            path = item["path"]
            if path.startswith("/home/student/"):
                path = "~" + path[len("/home/student"):]
            self.label(path, recent_x + 23, row + (14 if compact else 19), 9 if compact else 11,
                       CODE_MUTED, width=recent_width - 25)
        if not recent and capacity:
            self.label("Список пока пуст", recent_x, row_top + 5, 12, CODE_MUTED, width=recent_width)
        focus = window.get("focus")
        if focus in ("quick-open", "palette"):
            self.editor_picker(window, x, y, w, h, "Палитра команд" if focus == "palette" else "Открыть файл")

    def code_pane_tab(self, tab, x, y, w, h, focused):
        background = CODE_ROW if focused else CODE_INSET
        self.fill(background, x, y, w - 1, h)
        self.fill(CODE_BORDER, x, y + h - 1, w - 1, 1)
        if focused:
            self.fill("#58a6ff", x, y, w - 1, 2)
        title = tab.get("title", "")
        self.code_file_icon(title, x + 11, y + (h - 16) / 2)
        self.label(title, x + 33, y + (h - 17) / 2, 12, CODE_FG if focused else CODE_MUTED,
                   width=w - 46, bold=focused)

    def code(self, window, x, y, w, h):
        # Only an immersive, comfortably wide editor gets the desktop-style
        # title bar. The editor embedded in lessons keeps its compact chrome.
        wide = self.presentation_app == "code" and w >= 870
        rail, tab_h, line_h = (48, 34, 20) if wide else (35, 28, 22)
        self.fill(CODE_BG, x, y, w, h)
        if wide:
            self.app_icon("code", x + 9, y + 7, 16)
            self.label("File  Edit  Selection  View  Go  Run  Terminal  Help", x + 35, y + 6, 12, CODE_FG, width=385)
            box_w = min(380, w * .34)
            box_x = x + (w - box_w) / 2 + 65
            self.fill(CODE_ROW, box_x, y + 4, box_w, 21, 5)
            title = "Visual Studio Code" if window.get("url") == "welcome" else window.get("projectName") or "Visual Studio Code"
            self.label("⌕   " + title,
                       box_x + 11, y + 6, 11, CODE_MUTED, width=box_w - 22)
            if window.get("url") != "welcome":
                self.editor_hit(window, (box_x, y + 4, box_w, 21), "file-search", "Быстрый поиск файла · Ctrl+P")
            self.label("−      □      ×", x + w - 92, y + 5, 12, CODE_MUTED)
            self.fill(CODE_BORDER, x, y + 28, w, 1)
            y, h = y + 29, h - 29
        if window.get("url") == "welcome":
            self.code_welcome(window, x, y, w, h)
            return
        split = window.get("split", False)
        other = window.get("otherTab") or {}
        paired_files = window.get("comparisonSplit")
        self.fill(CODE_BG, x, y, rail, max(1, h - 19))
        self.fill(CODE_BORDER, x + rail - 1, y, 1, h - 19)
        step = 44 if wide else 33
        for i, icon in enumerate(("▤", "⌕", "", "›_", "▦", "☷")):
            if y + 28 + i * step >= y + h - 19:
                break
            active_icon = {"explorer": 0, "project-search": 1, "changes": 2, "extensions": 4}.get(window.get("view"), 0)
            if i == active_icon and window.get("sidebar", True):
                self.fill(CODE_FG if wide else "#f78166", x, y + i * step, 2, step - 1)
            color = CODE_FG if i == active_icon else CODE_MUTED
            if i == 2:
                size = 20 if wide else 17
                self.workbench_mark("branch", x + (rail - size) / 2, y + i * step + (step - size) / 2, size, color)
                changes=window.get("sourceControl")
                count=(len({c["path"] for c in changes.get("changes",[])}) if changes is not None else len(window.get("changedFiles", [])))
                if count:
                    badge=str(min(count,99));bx=x+rail-21;by=y+(i+1)*step-18
                    self.fill("#1f6feb",bx,by,17,16,8)
                    self.label(badge,bx+(17-self.text_width(badge,10))/2,by+1,10,"#ffffff",width=15)
                self._nb_hit((x,y+i*step,rail,step),"explorer:scm-open","Source Control · Git")
            else:
                self.label(icon, x + (12 if wide else 8), y + 9 + i * step,
                           (16 if wide else 14) if i == 3 else (21 if wide else 18), color)
                actions = {0: ("explorer", "Проводник файлов"), 1: ("search", "Поиск по проекту"),
                           3: ("terminal", "Показать или скрыть терминал"), 4: ("extensions", "Расширения"),
                           5: ("editors", "Открытые редакторы")}
                action, title = actions[i]
                self.editor_hit(window, (x, y + i * step, rail, step), action, title)
        show_tree = window.get("explorerActions") and window.get("focus") in ("explorer", "file-name", "project-search", "project-results")
        sidebar = (min(225,int(w*.24)) if wide else min(155,int(w*.36))) if window.get("sidebar",True) and (w>450 or show_tree and w>275) else 0
        if sidebar:
            self.fill(CODE_INSET, x + rail, y, sidebar, h - 19)
            self.fill(CODE_BORDER, x + rail - 1 + sidebar, y, 1, h - 19)
            self.label({"extensions": "РАСШИРЕНИЯ", "project-search": "ПОИСК", "changes": "SOURCE CONTROL"}.get(
                window.get("view"), "ПРОВОДНИК"), x + rail + 12, y + 10, 10, CODE_FG)
            if wide:
                self.label("···", x + rail + sidebar - 23, y + 8, 14, CODE_MUTED)
            view = window.get("view", "explorer")
            tabs = window.get("tabs", [])
            if view == "changes":
                shown = window.get("changedFiles", [])
                if not shown:
                    shown = ["Изменений нет"]
            elif view == "extensions":
                shown = ["Python", "Pylance"]
            else:
                shown = window.get("projectFiles", [])
            if view == "changes" and window.get("sourceControl") is not None:
                self.code_source_control(window["sourceControl"], x + rail, y, sidebar, h)
            elif view == "explorer" and window.get("explorerActions"):
                self.working_explorer(window,x+rail,y,sidebar,h)
            elif view == "project-search":
                self.editor_search_sidebar(window, x + rail, y, sidebar, h)
            else:
                project = window.get("projectName", "")
                self.label(("⌄  " + project.upper()) if view == "explorer" and project else "",
                           x + rail + 9, y + 35, 10, CODE_FG, bold=True, width=sidebar - 14)
                if window.get("focus") in ("explorer", "file-name") and view == "explorer":
                    entries = window.get("entries", [])
                    selected = window.get("item", -1)
                    visible = max(1, int((h-92)/22))
                    first = max(0, selected-visible+1)
                    expanded = set(window.get("expandedFolders", ()))
                    for idx, entry in enumerate(entries[first:first+visible], first):
                        row_y = y + 55 + 22*(idx-first)
                        if idx == selected:
                            self.fill(CODE_LIST_SELECTION, x+rail+1, row_y, sidebar-3, 22)
                        depth = entry.get("path","").count("/") - window.get("projectRootDepth", 3) - 1
                        left = x+rail+8+13*max(0,depth)
                        folder = entry.get("kind") == "folder"
                        self.label(("⌄" if entry["path"] in expanded else "›") if folder else "▤",
                                   left, row_y+2, 12, CODE_MUTED)
                        left += 15
                        width = max(2, x+rail+sidebar-left-4)
                        if idx == selected and window.get("focus") == "file-name":
                            self.fill(CODE_BG, left-2, row_y+1, width, 20, 2)
                            self.field(window.get("input",""), window, left, row_y+2, width-3, 12,
                                       CODE_FG, mono=False, caret_color=CODE_FG)
                        else:
                            self.label(entry.get("title",""), left, row_y+2, 12, CODE_FG, width=width)
                    shown = []
                for i, name in enumerate(shown):
                    if y + 80 + 22 * i >= y + h - 18:
                        break
                    if view == "explorer" and name == window.get("projectRelative"):
                        self.fill(CODE_LIST_SELECTION, x + rail, y + 55 + 22 * i, sidebar - 2, 22)
                    left = x + rail + 14
                    if view == "explorer" and name.lower().endswith(".py"):
                        self.python_file_icon(left, y + 57 + 22 * i)
                        left += 17
                    self.label(name, left, y + 57 + 22 * i, 12,
                               CODE_FG if name == window.get("projectRelative") else CODE_MUTED,
                               width=x + rail + sidebar - left - 4)
        editor_x = x + rail + sidebar
        secondary_width = min(200, int(w * .23)) if window.get("secondarySidebar") and (not paired_files or w >= 1050) else 0
        editor_w = w - rail - sidebar - secondary_width
        if secondary_width:
            right = x + w - secondary_width
            self.fill(CODE_INSET, right, y, secondary_width, h - 19)
            self.fill(CODE_BORDER, right, y, 1, h - 19)
            self.label("ДОПОЛНИТЕЛЬНАЯ ПАНЕЛЬ", right + 9, y + 10, 10, CODE_MUTED,
                       bold=True, width=secondary_width - 18)
        if window.get("focus") in ("changes", "scm-message", "scm-menu") and self.code_working_diff(
                window.get("sourceControl") or {}, editor_x, y, editor_w, h, tab_h):
            self.fill(CODE_INSET, x, y + h - 19, w, 19)
            self.label("Git · " + self.scene.get("terminal",{}).get("branch","main"), x + 9, y + h - 17, 10, CODE_MUTED)
            return
        self.fill(CODE_INSET, editor_x, y, editor_w, tab_h)
        self.fill(CODE_BORDER, editor_x, y + tab_h - 1, editor_w, 1)
        tabs = window.get("tabs", [])
        active_index = min(max(0, window.get("activeTab", 0)), max(0, len(tabs) - 1))
        pane = editor_w / 2 if split else editor_w
        current = editor_x + (pane if split and window.get("group") == 1 else 0)
        inactive = editor_x if current != editor_x else editor_x + pane
        if paired_files:
            focused = window.get("active") and window.get("focus") == "body"
            self.code_pane_tab(tabs[active_index] if tabs else {}, current, y, pane, tab_h, focused)
            self.code_pane_tab(other, inactive, y, pane, tab_h, False)
        requested_tabs = [
            max(88, ceil(self.text_width(tab.get("title", ""), 12)) + 34
                + (17 if tab.get("title", "").lower().endswith((".py", ".ipynb")) else 0))
            for tab in (() if paired_files else tabs)]
        first_tab, widths = fit_code_tabs(requested_tabs, editor_w, active_index)
        visible_tabs = tabs[first_tab:first_tab + len(widths)]
        left = editor_x + (18 if first_tab else 0)
        if first_tab:
            self.label("‹", editor_x + 6, y + 5, 15, "#c6ccd4")
            self.editor_hit(window, (editor_x, y, 18, tab_h), "tab", "Предыдущая открытая вкладка", first_tab - 1)
        if not paired_files and first_tab + len(widths) < len(tabs):
            self.label("›", editor_x + editor_w - 16, y + 5, 15, "#c6ccd4")
            self.editor_hit(window, (editor_x + editor_w - 18, y, 18, tab_h), "tab",
                            "Следующая открытая вкладка", first_tab + len(widths))
        for i, (tab, tab_width) in enumerate(zip(visible_tabs, widths)):
            active = first_tab + i == active_index
            self.fill(CODE_BG if active else CODE_INSET, left, y, tab_width - 1, tab_h)
            self.fill(CODE_BORDER, left + tab_width - 1, y, 1, tab_h)
            if active:
                self.fill("#f78166", left, y, tab_width - 2, 2)
            tab_title = tab.get("title", "")
            text_x = left + 9
            if tab_title.lower().endswith((".py", ".ipynb")):
                self.code_file_icon(tab_title, text_x, y + (9 if wide else 6))
                text_x += 17
            self.label(tab_title, text_x, y + (8 if wide else 7), 12, CODE_FG if active else CODE_MUTED,
                       width=left + tab_width - text_x - 21)
            close_area = 23 if len(tabs) > 1 and tab_width > 59 else 0
            if close_area or tab.get("modified"):
                self.label("●" if tab.get("modified") else "×", left + tab_width - 18,
                           y + (7 if wide else 5), 12, CODE_MUTED)
            self.editor_hit(window, (left, y, tab_width - close_area, tab_h), "tab", tab_title, first_tab + i)
            if close_area:
                self.editor_hit(window, (left + tab_width - close_area, y, close_area, tab_h), "close",
                                "Закрыть «" + tab_title + "»", first_tab + i)
            left += tab_width
        name = tabs[active_index]["title"] if tabs else ""
        body_top = tab_h + 29
        bottom = h * .54 if window.get("panel") else h - 19
        lines_visible = max(1, int((bottom - body_top) / line_h))
        def document(path, body, left, active, syntax, notebook):
            self.label("  ›  ".join(path.split("/")), left + 12, y + tab_h + 5, 11, CODE_MUTED, width=pane - 22)
            if notebook:
                self.notebook_page(window, notebook, path, left, y + body_top - 20, pane,
                                   (h * .54 if window.get("panel") else h - 20) - body_top + 20, active)
                return
            cursor = window.get("bodyCursor", 0) if active else 0
            line_num = body.encode("utf-16-le")[:cursor * 2].decode("utf-16-le", "ignore").count("\n")
            first = max(0, line_num - lines_visible + 1)
            offset = 0
            field = dict(window, cursor=cursor, anchor=window.get("bodyAnchor", cursor) if active else cursor)
            lines = body.split("\n")
            for i, raw in enumerate(lines):
                line_break = 1 if i + 1 < len(lines) else 0
                line = raw
                if line_break and raw.endswith("\r"):
                    line_break = 2
                    line = raw[:-1]
                if i >= first + lines_visible:
                    break
                if i >= first:
                    ly = y + body_top + (i - first) * line_h
                    if i == line_num and active:
                        self.fill(CODE_ROW, left, ly - 2, pane, line_h)
                    self.label(str(i + 1).rjust(2), left + 9, ly, 11,
                               CODE_FG if active and i == line_num else CODE_LINE_NO, mono=True)
                    self.field(line, field, left + 43, ly, pane - 56, 14, CODE_FG, offset=offset,
                               line_break=line_break, syntax=syntax, selection_color=CODE_SELECTION, caret_color=CODE_FOCUS,
                               focused=active and (window.get("focus") == "body" or field["cursor"] != field["anchor"]))
                offset += self.units(line) + line_break
        document(window.get("projectRelative") or name, window.get("body", ""), current, True, window.get("syntax", ()), window.get("notebook"))
        if split:
            filename = "/".join(other.get("url", "").rsplit("/", 2)[-2:]) if paired_files else other.get("title", "")
            document(filename, other.get("body", ""), inactive, False, other.get("syntax", ()), other.get("notebook"))
            rule_top = 0 if paired_files else tab_h + 1
            self.fill(CODE_BORDER, editor_x + pane, y + rule_top, 1, max(1, bottom - rule_top))
        if window.get("panel"):
            panel_top = y if window.get("panelMaximized") else y + h * .54
            panel_height = y + h - 19 - panel_top
            self.fill(CODE_INSET, editor_x, panel_top, editor_w, panel_height)
            if self.scene.get("diagnosticWorkspace") and window.get("focus") != "terminal":
                self.label("ПРОБЛЕМЫ" if self.scene.get("examMode") else "ПРОБЛЕМЫ · F8",
                           editor_x + 10, panel_top + 6, 10, "#f3cc73", bold=True)
                problems = [item["title"] for item in window.get("entries", ()) if item.get("kind") == "problem"]
                if window.get("focus") != "code-quick-fix":
                    self.label(problems[0] if problems else "Нет диагностик", editor_x + 10, panel_top + 26, 11, "#d1dceb", width=editor_w-20)
            else:
                self.editor_terminal(window, editor_x, panel_top, editor_w, panel_height)
        focus = window.get("focus", "editor")
        if focus == "code-quick-fix":
            choices = [item.get("title", "") for item in window.get("entries", ())]
            pw = min(w - 24, 480)
            px, py = x + (w - pw) / 2, y + 37
            self.fill(CODE_ROW, px, py, pw, 110, 7)
            self.label("Быстрые исправления", px + 10, py + 8, 13, "#eef1f8", width=pw - 20, bold=True)
            for index, title in enumerate(choices):
                row = py + 32 + 23 * index
                if index == window.get("optionIndex"):
                    self.fill(CODE_SELECTION, px + 5, row - 2, pw - 10, 22, 4)
                self.label(title, px + 10, row, 12, "#eef1f8", width=pw - 20)
            if not self.scene.get("examMode"):
                self.label("↑↓ — выбрать   Enter — применить   Esc — закрыть", px + 10, py + 84, 10, "#b4bfcd", width=pw-20)
        elif focus in ("symbol-references", "symbol-rename") or focus == "project-results" and not sidebar:
            search_results = focus == "project-results"
            references = focus == "symbol-references" or search_results
            choices = [item.get("title", "") for item in window.get("entries", [])] if references else []
            selected = min(max(0, window.get("optionIndex", 0)), max(0, len(choices) - 1))
            visible = min(6, len(choices), max(1, int((h - 100) / 25)))
            first = max(0, selected - visible + 1)
            pw = min(620, w - 24)
            px = x + (w - pw) / 2
            py = y + 34
            self.fill("#121419", px - 1, py + 2, pw + 2, 76 + visible * 25, 8)
            self.fill(CODE_ROW, px, py, pw, 76 + visible * 25, 8)
            title = (f"Поиск «{window.get('projectSearchQuery', '')}» · {len(choices)}" if search_results else
                     f"Использования · {len(choices)}" if references else "Переименовать символ")
            self.label(title, px + 12, py + 8, 13, "#eef1f8", width=pw - 24, bold=True)
            if references:
                for row, index in enumerate(range(first, min(len(choices), first + visible))):
                    iy = py + 34 + row * 25
                    if index == selected:
                        self.fill(CODE_SELECTION, px + 6, iy - 2, pw - 12, 23, 4)
                    self.label(choices[index], px + 13, iy, 12, "#eef1f8", width=pw - 26)
                if not choices:
                    self.label("Совпадений нет" if search_results else "Использования не найдены", px + 12, py + 32, 11, "#b4bfcd", width=pw - 24)
                tip = "↑↓ — выбрать   Enter — открыть   Esc — закрыть"
            else:
                self.fill(CODE_INSET, px + 7, py + 28, pw - 14, 22, 4)
                self.field(window.get("input", ""), window, px + 12, py + 30, pw - 24, 13, "#eef1f8")
                tip = "Enter — переименовать   Esc — отменить"
            if not self.scene.get("examMode"):
                self.label(tip, px + 12, py + 55 + visible * 25, 10, "#b4bfcd", width=pw - 24)
        elif focus in ("palette", "clone-url", "quick-open", "symbols", "find", "replace-find", "replace-with", "goto-line") or focus == "project-search" and not sidebar:
            titles = {"palette": "Палитра команд", "clone-url": "Git: Clone · HTTPS-ссылка (учебная копия)", "quick-open": "Открыть файл", "symbols": "Символы файла",
                      "find": "Найти", "replace-find": "Найти для замены", "replace-with": "Заменить на",
                      "project-search": "Поиск по проекту", "goto-line": "Перейти к строке"}
            self.editor_picker(window, x, y, w, h, titles[focus])
        self.fill(CODE_BG, x, y + h - 19, w, 19)
        self.fill(CODE_BORDER, x, y + h - 19, w, 1)
        self.workbench_mark("branch", x + 9, y + h - 15, 11, CODE_MUTED)
        self.label(self.scene.get("terminal",{}).get("branch","main") + "    ⓧ " + str(self.scene.get("diagnosticProblemCount", 0)) + "   ⚠ 0", x + 23, y + h - 16, 9, CODE_MUTED)
        notice = window.get("terminalNotice")
        if notice and focus == "body" and not window.get("panel") and w > 280:
            tw = min(w - 25, self.text_width(notice, 12) + 42)
            tx, ty = x + w - tw - 11, y + h - 66
            self.fill("#455462", tx, ty, tw, 36, 5)
            self.fill("#27323c", tx + 1, ty + 1, tw - 2, 34, 4)
            self.label("✓", tx + 10, ty + 7, 14, "#93d4b0")
            self.label(notice, tx + 30, ty + 8, 12, "#e1e9ef", width=tw-38)
        elif notice and w > 420:
            self.label(notice, x + 100, y + h - 16, 10, "#accfae", width=w-374)
        before = window.get("body", "").encode("utf-16-le")[:window.get("bodyCursor", 0) * 2].decode("utf-16-le", "ignore")
        line, col = before.count("\n") + 1, self.units(before.rsplit("\n", 1)[-1]) + 1
        support = "Python" if name.lower().endswith(".py") else "Текст"
        status = f"Стр {line}, стлб {col}    UTF-8    {support}    {self.scene.get('layout', 'EN')}"
        if window.get("notebook"):
            nb = window["notebook"]
            mode = "Фокус вне блокнота" if window.get("focus") != "body" else "Редактирование" if nb["editing"] else "Выбор ячеек"
            status = f"Ячейка {nb['selected']+1}/{len(nb['cells'])}   ·   {mode}"
        self.label(status, x + max(105, w - 265), y + h - 16, 9, CODE_MUTED, width=min(w - 110, 260))

    def terminal_rows(self, output, width):
        original, columns, cached = self._terminal_wrap
        if output == original and width == columns:
            return cached
        rows = []
        for line in output:
            line = line.expandtabs(8)
            layout = self.text_layout(line, 13, mono=True)
            layout.set_width(width * Pango.SCALE)
            layout.set_wrap(Pango.WrapMode.CHAR)
            encoded = line.encode("utf-8")
            rows.extend(encoded[row.start_index:row.start_index + row.length].decode("utf-8")
                        for row in layout.get_lines_readonly())
        self._terminal_wrap = output, width, rows
        return rows

    def scroll_terminal(self, delta):
        key, _, limit, _, _ = self._terminal_view
        stamp, offset = self._terminal_scroll[key]
        self._terminal_scroll[key] = (stamp, min(limit, max(0, offset + delta)))
        self.queue_draw()

    def terminal_wheel(self, dy):
        if not dy or not self._terminal_view or not self.notebook_interaction_clear():
            return False
        _, (x, y, w, h), limit, _, _ = self._terminal_view
        if not limit or not self._notebook_pointer_pos:
            return False
        px, py = self._notebook_pointer_pos
        if not (x <= px < x + w and y <= py < y + h):
            return False
        step = max(1, round(abs(dy) * 3))
        self.scroll_terminal(step if dy < 0 else -step)
        return True

    def terminal_viewport_key(self, key, shift):
        if not shift or key not in ("PageUp", "PageDown") or not self._terminal_view or not self.notebook_interaction_clear():
            return False
        _, _, _, page, focused = self._terminal_view
        if not focused:
            return False
        self.scroll_terminal(page if key == "PageUp" else -page)
        return True

    def terminal(self, window, x, y, w, h, embedded=False):
        terminal = self.scene.get("terminal", {})
        powershell = terminal.get("shell") == "powershell"
        self.fill("#181818" if embedded else "#012456" if powershell else "#291726", x, y, w, h)
        if w < 60 or h < 28:
            return
        value = self.scene.get("terminalInput", "")
        key = (window.get("id"), window.get("activeTerminalId"))
        active = window.get("active") and self.notebook_interaction_clear()
        focused = active and (not embedded or window.get("focus") in ("terminal", "reverse-search"))
        stamp = (terminal.get("lastCommand"), terminal.get("cwd"), value)
        previous, offset = self._terminal_scroll.get(key, (stamp, 0))
        if not active or previous != stamp:
            offset = 0
        completion = window.get("terminalCompletion") if focused and not offset else None
        options = completion.get("options", []) if completion is not None else []
        selected = completion.get("index", -1) if completion is not None else -1
        row_height, left = 20, x + 16
        capacity = max(0, int((h - 30) / row_height))
        shelf = min(3, max(1, len(options)), max(0, capacity - 1)) if completion is not None else 0
        visible = capacity - shelf
        width = int(w - 36)
        output = self.terminal_rows(tuple(terminal.get("output", [])), width)
        limit = max(0, len(output) - visible)
        offset = min(limit, offset)
        if active:
            self._terminal_view = (key, (x, y, w, h), limit, max(1, visible), focused)
            if key not in self._terminal_scroll and len(self._terminal_scroll) >= 32:
                self._terminal_scroll.pop(next(iter(self._terminal_scroll)))
            self._terminal_scroll[key] = (stamp, offset)
        end = len(output) - offset
        recent = output[max(0, end - visible):end]
        for index, line in enumerate(recent):
            self.label(line, left, y + 8 + index * row_height, 13,
                       "#e7effb" if powershell else "#dccfdc", width=width, mono=True)
        if limit:
            track = max(1, h - 18)
            thumb = min(track, max(14, track * visible / len(output)))
            thumb_y = y + 9 + (track - thumb) * (1 - offset / limit)
            self.fill("#566272", x + w - 8, y + 9, 3, track, 1)
            self.fill("#a9bacb", x + w - 8, thumb_y, 3, thumb, 1)
        baseline = y + 8 + len(recent) * row_height
        if offset:
            self.label(f"История вывода · До конца: {offset}", left, baseline, 11, "#a9bacb", width=width)
            return
        if terminal.get("followingLog"):
            status = ("Новая ошибка получена · просмотр продолжается" if terminal.get("logIncidentArrived")
                      else "Просмотр открыт · ожидаются новые записи")
            self.label(status, left, baseline, 12, "#f1c77c", width=width)
            return
        prefix = terminal.get("prompt") or ("student@ubuntu:" + terminal.get("cwd", "~").replace("/home/student", "~", 1) + "$ ")
        if window.get("focus") == "reverse-search":
            prefix = "Поиск «"
            query = window.get("query", "")
            value = query + "»  ›  " + (value if query and value else
                                         "Нет совпадений" if query else "Введите фрагмент команды")
        shift = self.units(prefix)
        field = dict(window, cursor=shift + window.get("cursor", 0), anchor=shift + window.get("anchor", 0))
        self.field(prefix + value, field, left, baseline, width, 13, "#e5efe4",
                   focused=focused, scroll_key=("terminal", *key))
        if not shelf:
            return
        first = max(0, selected - shelf + 1)
        options = options or ["Нет вариантов дополнения"]
        panel_width = min(width, 380)
        for row, option in enumerate(options[first:first + shelf]):
            top = baseline + (row + 1) * row_height
            if row + first == selected:
                self.fill("#303c47", left - 4, top, panel_width + 4, row_height, 3)
            suffix = f"  ·  {len(options)} вариантов" if row == shelf - 1 and len(options) > shelf else ""
            self.label(option + suffix, left + 1, top + 1, 12, "#c8d3de", width=panel_width - 3, mono=True)
