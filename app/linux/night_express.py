"""Night Express: a compact VS Code workbench rendered with native vectors."""

import html
import re
import math
import sys
import textwrap
import xml.etree.ElementTree as ET
import cairo

from gi.repository import Gdk, GLib, Graphene, Gtk, Pango
from lab_render import CODE_SYNTAX

from practice_widgets import ReferenceCanvas

BG = "#080d14"
BAR = "#10151d"
LINE = "#292f38"
FG = "#e3e5e9"
MUTED = "#9298a2"
BLUE = "#43a5ff"
GREEN = "#78d895"
ORANGE = "#f6a841"


class ExpressCanvas(ReferenceCanvas):
    def __init__(self, owner):
        self.owner = owner
        self.hits = []
        self.hits_paused = False
        self.notebook_text_hits = []
        self.notebook_drag = None
        self.notebook_menu = False
        self.notebook_menu_index = 0
        self.notebook_menu_top = 0
        self.notebook_menu_items = []
        self.pointer_position = (0, 0)
        self.pointer_clicks = 0
        super().__init__(self.paint, 0)
        self.set_can_target(True)
        self.set_focusable(True)
        self.set_has_tooltip(True)
        self.connect("query-tooltip", self.query_tooltip)
        self.set_hexpand(True)
        self.set_vexpand(True)
        click = Gtk.GestureClick.new()
        click.connect("pressed", self.clicked)
        self.add_controller(click)
        drag = Gtk.GestureDrag()
        drag.set_button(Gdk.BUTTON_PRIMARY)
        drag.connect("drag-begin", self.notebook_drag_begin)
        drag.connect("drag-update", self.notebook_drag_update)
        drag.connect("drag-end", self.notebook_drag_end)
        self.add_controller(drag)
        click.group(drag)
        secondary = Gtk.GestureClick()
        secondary.set_button(Gdk.BUTTON_SECONDARY)
        secondary.connect("pressed", self.notebook_secondary)
        self.add_controller(secondary)
        scroll = Gtk.EventControllerScroll.new(Gtk.EventControllerScrollFlags.BOTH_AXES)
        scroll.connect("scroll", self.scrolled)
        self.add_controller(scroll)

    def query_tooltip(self, _widget, x, y, _keyboard, tooltip):
        scale = self.layout_scale(self.get_width(), self.get_height())
        if scale and (self.owner.state or {}).get("active") == 0:
            x, y = x / scale, y / scale
            w = self.get_width() / scale
            if w - 125 <= x <= w and 52 <= y <= 76:
                kernel = ((self.owner.state or {}).get("notebook") or {}).get("kernel") or {}
                tooltip.set_text(str(kernel.get("label") or "Python 3"))
                return True
        return False

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        if not width or not height:
            return
        factor = max(1.0, getattr(getattr(self.owner.host, "ui_scale", None), "factor", 1.0))
        scale = self.get_scale_factor() * factor
        key = (width, height, scale)
        if key != self.cached_key:
            pixel_w, pixel_h = math.ceil(width * scale), math.ceil(height * scale)
            surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, pixel_w, pixel_h)
            context = cairo.Context(surface)
            context.scale(scale, scale)
            self.paint(self, context, width, height)
            surface.flush()
            fmt = (
                Gdk.MemoryFormat.B8G8R8A8_PREMULTIPLIED
                if sys.byteorder == "little"
                else Gdk.MemoryFormat.A8R8G8B8_PREMULTIPLIED
            )
            self.cached_texture = Gdk.MemoryTexture.new(
                pixel_w,
                pixel_h,
                fmt,
                GLib.Bytes.new(bytes(surface.get_data())),
                surface.get_stride(),
            )
            self.cached_key = key
        snapshot.append_texture(self.cached_texture, Graphene.Rect().init(0, 0, width, height))

    def layout_scale(self, width, height):
        requested = max(1.0, getattr(getattr(self.owner.host, "ui_scale", None), "factor", 1.0))
        reference = min(width / 836, height / 470)
        return min(reference * requested, width / 680, height / 440)

    def clicked(self, _gesture, _count, x, y):
        if bool((self.owner.state or {}).get("paused")) != self.hits_paused:
            return
        scale = self.layout_scale(self.get_width(), self.get_height())
        if scale <= 0:
            return
        x, y = x / scale, y / scale
        self.pointer_position = (x, y)
        self.pointer_clicks = _count
        self.grab_focus()
        for x1, y1, x2, y2, action in reversed(self.hits):
            if x1 <= x <= x2 and y1 <= y <= y2:
                action()
                return
        if self.notebook_menu:
            self.notebook_menu = False
            self.redraw()

    def notebook_drag_begin(self, _gesture, x, y):
        self.notebook_drag = None
        if (self.owner.state or {}).get("paused") or self.notebook_menu:
            return
        scale = self.layout_scale(self.get_width(), self.get_height())
        if scale <= 0: return
        x, y = x / scale, y / scale
        hit = next((entry for entry in reversed(self.notebook_text_hits)
                    if entry[0] <= x <= entry[2] and entry[1] <= y <= entry[3]), None)
        if hit:
            _x1, _y1, _x2, _y2, cell, cell_id, picker = hit
            nb = (self.owner.state or {}).get("notebook") or {}
            cells = nb.get("cells") or []
            if cell < len(cells) and cells[cell].get("kind") == "markdown" and not (nb.get("editing") and nb.get("selected") == cell):
                return
            self.notebook_drag = (x, y, scale, cell, cell_id, picker(x, y), picker)

    def notebook_drag_update(self, _gesture, dx, dy):
        if not self.notebook_drag or abs(dx) + abs(dy) < 2: return
        x, y, scale, cell, cell_id, anchor, picker = self.notebook_drag
        self.owner.notebook_pointer("edit", cell, picker(x + dx / scale, y + dy / scale),
                                    anchor=anchor, cell_id=cell_id)

    def notebook_drag_end(self, *_):
        self.notebook_drag = None

    def notebook_secondary(self, _gesture, _count, x, y):
        if (self.owner.state or {}).get("active") != 0 or (self.owner.state or {}).get("paused"):
            return
        scale = self.layout_scale(self.get_width(), self.get_height())
        if scale <= 0: return
        x, y = x / scale, y / scale
        hit = next((entry for entry in reversed(self.notebook_text_hits)
                    if entry[0] <= x <= entry[2] and entry[1] <= y <= entry[3]), None)
        if hit:
            self.owner.notebook_pointer("select", hit[4], cell_id=hit[5])
            self.open_notebook_menu()

    def open_notebook_menu(self):
        self.notebook_menu = not self.notebook_menu
        self.notebook_menu_index = self.notebook_menu_top = 0
        self.redraw()

    def notebook_menu_key(self, key):
        if not self.notebook_menu: return False
        if key == "Esc":
            self.notebook_menu = False; self.redraw(); return True
        if key in ("Up", "Down"):
            delta = -1 if key == "Up" else 1
            index = self.notebook_menu_index + delta
            while 0 <= index < len(self.notebook_menu_items):
                if self.notebook_menu_items[index][2]:
                    self.notebook_menu_index = index; self.redraw(); break
                index += delta
            return True
        if key in ("Enter", "NumEnter") and self.notebook_menu_items:
            action, _caption, enabled = self.notebook_menu_items[self.notebook_menu_index]
            if enabled:
                self.notebook_menu = False
                nb = (self.owner.state or {}).get("notebook") or {}
                selected = nb.get("selected", -1); cells = nb.get("cells") or []
                cell_id = str(cells[selected].get("id") or "") if 0 <= selected < len(cells) else ""
                self.owner.notebook_pointer(action, selected, cell_id=cell_id)
                self.redraw()
            return True
        return key not in ("Tab",)

    def scrolled(self, controller, dx, dy):
        if not (self.owner.state or {}).get("paused"):
            horizontal = bool(dx or controller.get_current_event_state() & Gdk.ModifierType.SHIFT_MASK)
            self.owner.scroll_by(dx or dy, horizontal=horizontal)
        return True

    def redraw(self):
        self.cached_key = None
        self.queue_draw()

    def paint(self, _widget, cr, w, h):
        self.hits = []
        self.notebook_text_hits = []
        scale = self.layout_scale(w, h)
        if scale <= 0:
            return
        cr.scale(scale, scale)
        w, h = w / scale, h / scale
        state = getattr(self.owner, "demo_state", None) or self.owner.state or {}
        self.hits_paused = bool(state.get("paused"))

        def color(c):
            c = c.lstrip("#")
            cr.set_source_rgb(*(int(c[i : i + 2], 16) / 255 for i in (0, 2, 4)))

        def rect(x, y, width, height, c, stroke=None):
            if width <= 0 or height <= 0:
                return
            color(c)
            cr.rectangle(x, y, width, height)
            cr.fill()
            if stroke:
                color(stroke)
                cr.set_line_width(0.6)
                cr.rectangle(x + 0.3, y + 0.3, width - 0.6, height - 0.6)
                cr.stroke()

        def label(x, y, value, size=11, c=FG, mono=False, bold=False, markup=False):
            """Draw UTF-8 with Cairo's public font API; spans carry accent colors."""
            family = "DejaVu Sans Mono" if mono else "DejaVu Sans"
            weight = cairo.FONT_WEIGHT_BOLD if bold else cairo.FONT_WEIGHT_NORMAL
            cr.select_font_face(family, cairo.FONT_SLANT_NORMAL, weight)
            cr.set_font_size(size)
            baseline = y + size
            cursor = x

            def segment(value, foreground, underline=False):
                nonlocal cursor
                if not value:
                    return
                color(foreground)
                cr.move_to(cursor, baseline)
                cr.show_text(value)
                advance = cr.text_extents(value).x_advance
                if underline:
                    cr.set_line_width(0.6)
                    cr.move_to(cursor, baseline + 1)
                    cr.line_to(cursor + advance, baseline + 1)
                    cr.stroke()
                cursor += advance

            if markup:
                root = ET.fromstring("<root>" + str(value) + "</root>")
                segment(root.text or "", c)
                for item in root:
                    segment(
                        item.text or "",
                        item.get("foreground", c),
                        item.get("underline") == "single",
                    )
                    segment(item.tail or "", c)
            else:
                segment(str(value), c)
            return cursor - x

        def hit(x, y, width, height, action):
            self.hits.append((x, y, x + width, y + height, action))

        def rule(x, y, width, height=1):
            rect(x, y, width, height, LINE)

        def mark(x, y, notebook=False):
            col = BLUE if notebook else GREEN
            rect(x, y, 9, 10, "#112334", col)
            if notebook:
                rect(x + 2, y + 2, 5, 1, col)
                rect(x + 2, y + 4, 4, 1, col)
            else:
                rect(x + 3, y + 1, 0.6, 8, col)
                rect(x + 6, y + 1, 0.6, 8, col)
                rect(x + 1, y + 3, 7, 0.6, col)
                rect(x + 1, y + 6, 7, 0.6, col)

        rect(0, 0, w, h, BG)
        # Title/menu line and activity strip.
        rect(0, 0, w, 25, BAR)
        rule(0, 24, w)
        color(BLUE)
        cr.move_to(21, 5)
        cr.line_to(14, 11)
        cr.line_to(10, 8)
        cr.line_to(8, 10)
        cr.line_to(12, 14)
        cr.line_to(8, 18)
        cr.line_to(10, 20)
        cr.line_to(14, 17)
        cr.line_to(21, 22)
        cr.line_to(23, 21)
        cr.line_to(23, 6)
        cr.close_path()
        cr.fill()
        label(35, 6, "File   Edit   Selection   View   Go   Run   Terminal   Help", 10)
        label(331, 5, "‹   ›", 14, MUTED)
        search_x = max(390, (w - 260) / 2)
        search_w = min(260, max(90, w - search_x - 195))
        rect(search_x, 3, search_w, 19, "#1c222b", "#47505b")
        color(FG)
        cr.set_line_width(0.9)
        cr.arc(search_x + search_w / 2 - 47, 11, 3.2, 0, 2 * math.pi)
        cr.move_to(search_x + search_w / 2 - 49, 13)
        cr.line_to(search_x + search_w / 2 - 52, 16)
        cr.stroke()
        label(search_x + search_w / 2 - 38, 6, "night-express", 10)
        label(w - 138, 4, "◫   ▣", 14)
        label(w - 83, 4, "−", 15)
        label(w - 52, 5, "□", 12)
        label(w - 20, 4, "×", 15)
        hit(w - 26, 0, 26, 25, lambda: self.owner.host.window.close())
        hit(
            w - 59,
            0,
            30,
            25,
            lambda: (
                self.owner.host.window.unmaximize()
                if self.owner.host.window.is_maximized()
                else self.owner.host.window.maximize()
            ),
        )
        hit(w - 90, 0, 30, 25, lambda: self.owner.host.window.minimize())
        rect(0, 25, 36, h - 48, BAR)
        rule(35, 25, 1, h - 48)
        # Activity bar: thin vector strokes, matching the native editor icons.
        color("#c6cbd2")
        cr.set_line_width(1.25)
        cr.rectangle(12, 35, 11, 14)
        cr.move_to(15, 35)
        cr.line_to(15, 32)
        cr.line_to(25, 32)
        cr.line_to(25, 46)
        cr.line_to(23, 46)
        cr.stroke()
        cr.arc(18, 76, 6, 0, 2 * math.pi)
        cr.move_to(13.5, 80.5)
        cr.line_to(9, 85)
        cr.stroke()
        for x, y in ((15, 108), (15, 121), (23, 113)):
            cr.arc(x, y, 2, 0, 2 * math.pi)
        cr.move_to(15, 110)
        cr.line_to(15, 119)
        cr.move_to(17, 117)
        cr.line_to(21, 115)
        cr.stroke()
        cr.move_to(13, 141)
        cr.line_to(24, 147)
        cr.line_to(13, 153)
        cr.close_path()
        cr.stroke()
        for x, y in ((11, 176), (20, 176), (11, 185), (20, 185)):
            cr.rectangle(x, y, 7, 7)
        cr.stroke()
        cr.arc(18, h - 80, 8, 0, 2 * math.pi)
        cr.arc(18, h - 83, 2.7, 0, 2 * math.pi)
        cr.move_to(12.5, h - 75)
        cr.curve_to(13, h - 81, 23, h - 81, 23.5, h - 75)
        cr.stroke()
        label(9, h - 46, "⚙", 18, FG)
        side = 147
        left = 36 + side
        rect(36, 25, side, h - 48, "#0c1118")
        rule(left - 1, 25, 1, h - 48)
        label(52, 35, "EXPLORER", 9)
        label(left - 26, 32, "···", 14)
        label(43, 56, "⌄  NIGHT-EXPRESS", 10, FG, bold=True)
        files = state.get("files") or []
        active = state.get("active", 0)
        for i, file in enumerate(files):
            y = 72 + i * 18
            if i == active:
                rect(36, y - 1, side, 18, "#252b35")
            mark(56, y + 3, i == 0)
            label(73, y + 1, file.get("name", ""), 11)
            hit(36, y - 1, side, 18, lambda i=i: self.owner.select_tab(i))
        rule(36, h - 60, side)
        label(43, h - 56, "›  OUTLINE", 9)
        rule(36, h - 42, side)
        label(43, h - 38, "›  TIMELINE", 9)
        # Tabs; widths remain legible as the window changes size.
        rect(left, 25, w - left, 27, "#0b1017")
        rule(left, 51, w - left)
        widths = [126, 106, 123, 100]
        tx = left
        for i, file in enumerate(files):
            tw = widths[i]
            if tx >= w:
                break
            rect(tx, 25, tw, 27, "#0e141c" if i == active else "#0b1017")
            if i == active:
                rect(tx, 25, tw, 2, "#138bff")
            rule(tx + tw - 1, 25, 1, 27)
            mark(tx + 12, 34, i == 0)
            label(tx + 27, 33, file.get("name", ""), 10)
            if i == active:
                label(tx + tw - 12, 32, "×", 11)
            hit(tx, 25, tw, 27, lambda i=i: self.owner.select_tab(i))
            tx += tw
        if active == 0:
            rect(left, 52, w - left, 24, BAR)
            rule(left, 75, w - left)
            label(left + 10, 57, "+ Code    + Markdown    ▷ Run All    ↻    ···", 10)
            nb = state.get("notebook") or {}
            kernel = nb.get("kernel") or {}
            label(max(left + 320, w - 120), 57, ("Python 3 · " + ("работает" if kernel.get("state") == "busy" else "готов")), 10, MUTED)
            for x, width, action in ((10, 48, "add-below"), (58, 77, "add-markdown"),
                                     (135, 70, "run-all"), (205, 25, "restart")):
                hit(left + x, 52, width, 24, lambda action=action: self.owner.notebook_pointer(action))
            hit(left + 230, 52, 30, 24, self.open_notebook_menu)
            self.notebook(cr, w, h, left, 76, rect, label, rule, hit)
        else:
            rect(left, 52, w - left, 25, "#0d131b")
            label(left + 8, 58, "NIGHT-EXPRESS  ›", 9, MUTED)
            if 0 <= active < len(files):
                mark(left + 100, 58)
                label(left + 115, 58, files[active].get("name", ""), 9, MUTED)
            self.csv(cr, w, h, left, 77, rect, label, rule)
        rect(0, h - 23, w, 23, "#101720")
        rule(0, h - 23, w)
        label(14, h - 19, "⎇  main", 10)
        suffix = f"{state.get('solved',0)} / {state.get('total', len((state.get('notebook') or {}).get('cells') or []))}       " + (
            f"Cell {(state.get('notebook') or {}).get('selected',0)+1} of {len((state.get('notebook') or {}).get('cells') or [])}"
            if active == 0
            else self.csv_status()
        )
        label(max(left + 10, w - 220), h - 19, suffix, 9)
        hint = state.get("feedback") if state.get("wrong") else ""
        if state.get("finished"):
            hint = "Enter — ещё раз  ·  Esc — в каталог"
        if hint:
            cr.save()
            cr.rectangle(left + 8, h - 23, max(0, w - left - 230), 23)
            cr.clip()
            label(left + 8, h - 19, str(hint), 9, GREEN if state.get("finished") else MUTED)
            cr.restore()
        if state.get("switcher"):
            sw = state["switcher"]
            sx = max(left + 20, (w - 260) / 2)
            sy = 85
            rect(sx, sy, 260, 32 + 22 * len(sw.get("order", [])), "#202630", "#4a5260")
            label(sx + 10, sy + 8, "ОТКРЫТЫЕ РЕДАКТОРЫ", 9, MUTED)
            for n, i in enumerate(sw.get("order", [])):
                if i == sw.get("selected"):
                    rect(sx + 4, sy + 27 + n * 22, 252, 21, "#314760")
                if 0 <= i < len(files):
                    label(sx + 12, sy + 30 + n * 22, files[i].get("name", ""), 10)
        if state.get("paused"):
            # Keep the window controls live, but block every obscured editor hit.
            self.hits = self.hits[:3]
            rect(0, 0, w, h, "#10151d")
            actions = self.owner.pause_actions()
            panel_w = 40 + len(actions) * 96
            rect((w - panel_w) / 2, (h - 160) / 2, panel_w, 160, "#1b222d", "#444d59")
            x = (w - panel_w) / 2
            y = (h - 160) / 2
            label(x + 20, y + 18, "Пауза", 18, FG, bold=True)
            label(x + 20, y + 52, "F1 — подсказка  ·  F7 — показать после продолжения", 10, MUTED)
            for i, (name, action) in enumerate(actions):
                rect(x + 20 + i * 96, y + 85, 90, 30,
                     "#244768" if i == self.owner.pause_selection else "#303945", "#58616d")
                label(x + 26 + i * 96, y + 94, name, 10)
                hit(x + 20 + i * 96, y + 85, 90, 30, action)

    def csv_status(self):
        s = getattr(self.owner, "demo_state", None) or self.owner.state
        files = s.get("files") or []
        i = s.get("active", 0)
        if not 0 <= i < len(files):
            return ""
        f = files[i]
        src = f.get("text", "")
        pos = max(0, min(len(src), f.get("caret", 0)))
        line = src.count("\n", 0, pos) + 1
        col = pos - src.rfind("\n", 0, pos)
        return f"Ln {line}, Col {col}    UTF-8    CSV"

    def csv(self, cr, w, h, left, top, rect, label, rule):
        s = getattr(self.owner, "demo_state", None) or self.owner.state
        files = s.get("files") or []
        active = s.get("active", 0)
        if not 0 <= active < len(files):
            return
        f = files[active]
        src = f.get("text", "")
        lines = src.split("\n")
        caret = max(0, min(len(src), f.get("caret", 0)))
        current = src.count("\n", 0, caret)
        line_h = 18
        visible = max(1, int((h - top - 27) / line_h))
        start = self.owner.csv_scroll.get(active)
        changed = self.owner.csv_caret.get(active) != caret
        resized = self.owner.csv_viewport.get(active) != visible
        if start is None or changed or (resized and not start <= current < start + visible):
            start = max(0, min(max(0, len(lines) - visible), current - visible // 2))
            self.owner.csv_scroll[active] = start
        self.owner.csv_caret[active] = caret
        self.owner.csv_viewport[active] = visible
        cr.save()
        cr.rectangle(left, top, w - left, h - top - 23)
        cr.clip()
        offset = sum(len(x) + 1 for x in lines[:start])
        xtext = left + 60
        charw = 7.2
        a, b = sorted((f.get("anchor", caret), caret))
        find = s.get("find") or {}
        matches = find.get("matches") or []
        for row, line in enumerate(lines[start : start + visible]):
            y = top + 4 + row * line_h
            end = offset + len(line)
            label(left + 24, y, str(start + row + 1), 11, MUTED, mono=True)
            lo = max(offset, a)
            hi = min(end, b)
            if lo < hi or (a <= end < b and end == offset):
                selection_end = hi + (1 if b > end else 0)
                rect(
                    xtext + (lo - offset) * charw,
                    y - 1,
                    (selection_end - lo) * charw,
                    17,
                    "#193b65",
                )
            for m in matches:
                lo = max(offset, m.get("start", 0))
                hi = min(end, m.get("end", 0))
                if lo < hi:
                    rect(xtext + (lo - offset) * charw, y - 1, (hi - lo) * charw, 17, "#74562a")
            # CSV's numeric values have the blue/lilac accent seen in the editor.
            parts = line.split(",")
            colors = (FG, "#e3e5e9", "#bca2ed", "#8cc3e9")
            rich = ",".join(
                '<span foreground="{}">{}</span>'.format(colors[min(i, 3)], html.escape(part))
                for i, part in enumerate(parts)
            )
            label(xtext, y, rich, 12, FG, mono=True, markup=True)
            if a == b and offset <= caret <= end:
                rect(xtext + (caret - offset) * charw, y, 1, 16, "#d7dbe0")
            offset = end + 1
        cr.restore()
        if find:
            fw = min(290, w - left - 20)
            x = w - fw - 8
            y = top + 5
            rect(x, y, fw, 28, "#171e28", "#333c49")
            input_width = fw - 125
            border = "#547eaa" if find.get("focused", True) else "#38424f"
            rect(x + 5, y + 4, input_width, 20, "#202935", border)
            query = str(find.get("query", ""))
            caret = max(0, min(len(query), find.get("caret", len(query))))
            anchor = max(0, min(len(query), find.get("anchor", caret)))
            low, high = sorted((anchor, caret))
            # The input is monospaced: shift it just enough to expose its caret.
            scroll_x = max(0, caret * 6 - (input_width - 13))
            text_x = x + 10 - scroll_x
            cr.save()
            cr.rectangle(x + 7, y + 5, input_width - 4, 18)
            cr.clip()
            if low != high and find.get("focused", True):
                rect(text_x + low * 6, y + 6, (high - low) * 6, 16, "#315a86")
            label(text_x, y + 8, query, 10, mono=True)
            if find.get("focused", True):
                rect(text_x + caret * 6, y + 7, 1, 15, FG)
            cr.restore()
            label(x + fw - 115, y + 8, "Aa  ab .*", 8, MUTED)
            label(x + fw - 66, y + 8, f"{find.get('index',0)} of {find.get('count',0)}", 8)
            label(x + fw - 30, y + 8, "↑", 9)
            label(x + fw - 20, y + 8, "↓", 9)
            label(x + fw - 10, y + 8, "×", 9)
        if len(lines) > visible:
            rect(w - 4, top, 3, h - top - 23, "#151c25")
            rect(
                w - 4,
                top + (h - top - 23) * start / max(1, len(lines)),
                3,
                max(20, (h - top - 23) * visible / max(1, len(lines))),
                "#44536a",
            )

    def notebook(self, cr, w, h, left, top, rect, label, rule, hit):
        s = getattr(self.owner, "demo_state", None) or self.owner.state
        nb = s.get("notebook") or {}
        cells = nb.get("cells") or []
        selected = nb.get("selected", 0)
        line_height, gap = 19, 12
        viewport_bottom = h - 23
        viewport = viewport_bottom - top
        text_x = left + 85
        text_right = w - 12
        layouts = []
        y = top + 50
        font = Pango.FontDescription("DejaVu Sans Mono")
        font.set_absolute_size(13 * Pango.SCALE)
        def make_layout(text):
            layout = self.create_pango_layout(text)
            layout.set_font_description(font)
            layout.set_text(text, -1)
            return layout
        def units(text):
            return len(text.encode("utf-16-le")) // 2
        def prefix(text, n):
            return text.encode("utf-16-le")[:max(0, n)*2].decode("utf-16-le", "ignore")
        def px(layout, index):
            part = layout.get_text().encode("utf-8")[:max(0,index)].decode("utf-8", "ignore")
            cr.select_font_face("DejaVu Sans Mono", cairo.FONT_SLANT_NORMAL, cairo.FONT_WEIGHT_NORMAL)
            cr.set_font_size(13)
            return cr.text_extents(part).x_advance
        widest = 0
        invoice_id = nb.get("invoiceCellId") or "dispatch-6"
        invoice_index = next((i for i, cell in enumerate(cells) if cell.get("id") == invoice_id), len(cells)-1)
        for i, cell in enumerate(cells):
            source = str(cell.get("source", cell.get("code", "")))
            lines = source.split("\n")
            line_layouts = [make_layout(line) for line in lines]
            widest = max(widest, *(px(layout, len(line.encode("utf-8"))) for line,layout in zip(lines,line_layouts)))
            ch = line_height * len(lines) + 14
            output = str(cell.get("traceback") or cell.get("output") or "")
            cr.select_font_face("DejaVu Sans Mono", cairo.FONT_SLANT_NORMAL, cairo.FONT_WEIGHT_NORMAL)
            cr.set_font_size(12)
            columns = max(10, int((w-left-82) / max(1, cr.text_extents("M").x_advance)))
            output_lines = [part for line in output.split("\n")
                            for part in (textwrap.wrap(line, width=columns, replace_whitespace=False) or [""])] if output else []
            invoice = nb.get("invoice") if i == invoice_index else None
            oh = (108 if invoice.get("firstOrder") else 85) if invoice else (len(output_lines)*line_height+12 if output_lines else 8)
            if cell.get("stale"): oh += 15
            layouts.append((y, ch, oh, source, lines, line_layouts, output_lines, invoice))
            y += ch + oh + gap
        self.owner.notebook_max_scroll = max(0, y - viewport_bottom)
        self.owner.notebook_max_hscroll = max(0, widest - max(30, text_right-text_x) + 24)
        desired = min(self.owner.notebook_scroll, self.owner.notebook_max_scroll)
        horizontal = min(self.owner.notebook_hscroll, self.owner.notebook_max_hscroll)
        cell = cells[selected] if 0 <= selected < len(cells) else {}
        signature = (selected, cell.get("id"), nb.get("editing"), nb.get("caret"),
                     cell.get("source"), cell.get("code"), cell.get("output"),
                     cell.get("runs"), (nb.get("kernel") or {}).get("generation"), w, h)
        if signature != self.owner.notebook_signature and 0 <= selected < len(layouts):
            cy, ch, oh, source, lines, line_layouts, _, _ = layouts[selected]
            cursor_y = cy + 7
            if nb.get("editing"):
                before = prefix(source, nb.get("caret", 0))
                row = before.count("\n")
                cursor_y += row * line_height
                cursor_x = px(line_layouts[min(row, len(lines)-1)], len(before.split("\n")[-1].encode("utf-8")))
                if cursor_x < horizontal: horizontal = max(0, cursor_x - 20)
                if cursor_x > horizontal + text_right-text_x-16: horizontal = min(self.owner.notebook_max_hscroll, cursor_x-(text_right-text_x)+30)
            else:
                cursor_y = cy
            if cursor_y - desired < top+5: desired = max(0, cursor_y-top-5)
            if cursor_y + line_height - desired > viewport_bottom-8: desired = min(self.owner.notebook_max_scroll, cursor_y+line_height-viewport_bottom+8)
        # Reveal newly executed output without moving the viewport on ordinary
        # repaint, typing, selection changes, or a manually scrolled frame.
        scope = "demo" if getattr(self.owner, "demo_state", None) is not None else "live"
        snapshots = getattr(self, "notebook_run_snapshots", {})
        previous = snapshots.get(scope)
        runs = {str(c.get("id") or i): int(c.get("runs", c.get("execution", 0)) or 0)
                for i, c in enumerate(cells)}
        marker = bool(nb.get("invoice"))
        reveal = None
        if previous and previous[0] == s.get("session"):
            if marker and not previous[2]:
                reveal = invoice_index
            else:
                for i, c in enumerate(cells):
                    identity = str(c.get("id") or i)
                    if (identity in previous[1] and runs[identity] > previous[1][identity]
                            and (c.get("output") or c.get("traceback"))):
                        reveal = i
        snapshots[scope] = (s.get("session"), runs, marker)
        self.notebook_run_snapshots = snapshots
        if reveal is not None and 0 <= reveal < len(layouts):
            cy, ch, oh, *_ = layouts[reveal]
            # Keep source and output together where possible; otherwise the
            # result has priority and remains fully visible when it fits.
            visible_height = viewport - 12
            target_top = cy if ch + oh <= visible_height else cy + ch
            target_bottom = cy + ch + oh
            if target_bottom - target_top > visible_height:
                target_bottom = target_top + visible_height
            if target_top - desired < top + 5:
                desired = max(0, target_top - top - 5)
            if target_bottom - desired > viewport_bottom - 7:
                desired = min(self.owner.notebook_max_scroll, target_bottom - viewport_bottom + 7)
        self.owner.notebook_signature = signature
        self.owner.notebook_scroll, self.owner.notebook_hscroll = desired, horizontal
        caret_geometry = None
        if nb.get("editing") and 0 <= selected < len(layouts):
            cy, _ch, _oh, source, lines, line_layouts, *_ = layouts[selected]
            before = prefix(source, nb.get("caret", 0))
            row = min(before.count("\n"), len(lines)-1)
            caret_x = px(line_layouts[row], len(before.split("\n")[-1].encode("utf-8")))
            caret_geometry = (text_x + caret_x - horizontal, cy + 7 + row*line_height - desired)
        self.notebook_geometry = {
            "viewport": (top, viewport_bottom),
            "text_viewport": (text_x, text_right), "caret": caret_geometry,
            "cells": {str(c.get("id") or i): (layout[0]-desired, layout[0]+layout[1]-desired,
                         layout[0]+layout[1]+layout[2]-desired)
                      for i, (c, layout) in enumerate(zip(cells, layouts))},
            "invoice": invoice_id if marker else "",
        }
        cr.save(); cr.rectangle(left, top, w-left, viewport); cr.clip()
        label(left+27, top+14-desired, "Ночной экспресс", 20, FG, bold=True)
        range_start, range_end = nb.get("selectionStart", selected), nb.get("selectionEnd", selected)
        for i, (cy, ch, oh, source, lines, line_layouts, output_lines, invoice) in enumerate(layouts):
            cy -= desired
            if cy+ch+oh < top or cy > viewport_bottom: continue
            cell = cells[i]; cell_id = str(cell.get("id") or "")
            editing = i == selected and bool(nb.get("editing")) and nb.get("focus", "editor") == "editor"
            in_range = range_start <= i <= range_end
            if in_range and not editing: rect(left+63, cy, w-left-73, ch, "#192b3b")
            if i == selected: rect(left+6, cy, 3, ch, "#168fff")
            label(left+14, cy+7, "▷", 13, FG)
            n = cell.get("execution", 0)
            label(left+36, cy+8, f'[{n if n else " "}]', 10, FG, mono=True)
            hit(left+10, max(top,cy), 24, min(ch,viewport_bottom-max(top,cy)), lambda i=i, cell_id=cell_id: self.owner.notebook_pointer("run", i, cell_id=cell_id))
            hit(left+34, max(top,cy), 27, min(ch,viewport_bottom-max(top,cy)), lambda i=i, cell_id=cell_id: self.owner.notebook_pointer("select", i, cell_id=cell_id))
            rect(left+63, cy, w-left-73, ch, "#121820" if not in_range or editing else "#192b3b", "#168fff" if editing else "#323a44")
            cr.save(); cr.rectangle(text_x, max(top,cy), max(1,text_right-text_x), min(ch,viewport_bottom-max(top,cy))); cr.clip()
            caret, anchor = int(nb.get("caret",0)), int(nb.get("anchor",nb.get("caret",0)))
            sel_a, sel_b = sorted((caret, anchor))
            base = 0
            for j, (line, layout) in enumerate(zip(lines,line_layouts)):
                ly = cy+7+j*line_height
                line_units = units(line)
                if editing and sel_a != sel_b and sel_b > base and sel_a <= base+line_units:
                    a = len(prefix(line,max(0,sel_a-base)).encode("utf-8")); b = len(prefix(line,min(line_units,sel_b-base)).encode("utf-8"))
                    xa, xb = px(layout,a), px(layout,b)
                    rect(text_x+xa-horizontal, ly, max(2,xb-xa), line_height, "#315d85")
                if cell.get("kind") == "markdown" and not editing:
                    heading = re.match(r"^(#{1,6})\s+(.*)$", line)
                    label(text_x-horizontal, ly, heading.group(2) if heading else line,
                          15 if heading else 13, FG, bold=bool(heading))
                    base += line_units+1
                    continue
                spans = cell.get("syntax") or []
                cuts = {0, line_units}
                for token in spans:
                    a, b = int(token.get("start",0))-base, int(token.get("end",0))-base
                    if b > 0 and a < line_units:
                        cuts.update((max(0,a), min(line_units,b)))
                cuts = sorted(cuts)
                for a, b in zip(cuts, cuts[1:]):
                    segment = prefix(line,b)[len(prefix(line,a)):]
                    token = next((t for t in spans if int(t.get("start",0)) <= base+a < int(t.get("end",0))), {})
                    label(text_x+px(layout,len(prefix(line,a).encode("utf-8")))-horizontal, ly, segment, 13, CODE_SYNTAX.get(token.get("kind"),FG), mono=True)
                if editing and base <= caret <= base+line_units:
                    cx = px(layout,len(prefix(line,caret-base).encode("utf-8")))
                    rect(text_x+cx-horizontal,ly,1.5,line_height-1,"#e3e5e9")
                base += line_units+1
            cr.restore()
            def pick(x, yy, lines=lines, line_layouts=line_layouts, cy=cy, horizontal=horizontal):
                row = min(len(lines)-1, max(0, int((yy-cy-7)//line_height)))
                layout = line_layouts[row]
                line = lines[row]
                target = x-text_x+horizontal
                # The same Cairo font and advances are used to paint and hit-test.
                cr.select_font_face("DejaVu Sans Mono", cairo.FONT_SLANT_NORMAL, cairo.FONT_WEIGHT_NORMAL)
                cr.set_font_size(13)
                widths = [cr.text_extents(line[:n]).x_advance for n in range(len(line)+1)]
                column = min(range(len(widths)), key=lambda n: abs(widths[n]-target))
                return sum(units(value)+1 for value in lines[:row]) + units(line[:column])
            x1,y1,x2,y2 = left+63,max(top,cy),w-10,min(viewport_bottom,cy+ch)
            if y2 > y1:
                markdown_preview = cell.get("kind") == "markdown" and not editing
                self.notebook_text_hits.append((x1,y1,x2,y2,i,cell_id,pick))
                def activate_cell(i=i, cell_id=cell_id, pick=pick, markdown_preview=markdown_preview):
                    if markdown_preview and self.pointer_clicks < 2:
                        self.owner.notebook_pointer("select",i,cell_id=cell_id)
                    else:
                        self.owner.notebook_pointer("edit",i,pick(*self.pointer_position),cell_id=cell_id)
                hit(x1,y1,x2-x1,y2-y1,activate_cell)
            if invoice:
                x = left + 70
                y = cy + ch + 7
                label(x, y, "✓", 12, GREEN)
                label(x + 18, y, "Накладная №" + str(invoice.get("order", "")), 12, FG, bold=True)
                rule(x, y + 20, min(370, w - x - 12))
                columns = (
                    (0, "Поезд", "№" + str(invoice.get("train", ""))),
                    (72, "Назначение", str(invoice.get("city", ""))),
                    (173, "Отправление", str(invoice.get("time", ""))),
                    (
                        275,
                        "Груз",
                        str(invoice.get("quantity", ""))
                        + " "
                        + str(nb.get("quantityLabel") or "посылок"),
                    ),
                )
                for dx, heading, value in columns:
                    label(x + dx, y + 25, heading, 9, MUTED)
                    label(x + dx, y + 41, value, 11, FG, mono=True)
                if invoice.get("firstOrder"):
                    first = (f"Первая партия: №{invoice.get('firstOrder')}  ·  "
                             f"поезд №{invoice.get('firstTrain', '')}  ·  {invoice.get('firstCity', '')}  ·  "
                             f"{invoice.get('firstQuantity', '')} {nb.get('firstQuantityLabel') or 'посылок'}  ·  {invoice.get('firstTime', '')}")
                    label(x, y + 62, first, 10, MUTED)
                    label(x, y + 82, "Обе партии в пути", 11, GREEN)
                else:
                    label(x, y + 62, "Оригиналы отправлены в редакцию", 11, GREEN)
            for j, line in enumerate(output_lines if not invoice else []):
                label(left+70, cy+ch+7+j*line_height, line, 12, "#ed8a85" if cell.get("failed") else FG, mono=True)
            if cell.get("stale"):
                label(left+70, cy+ch+oh-14, "До перезапуска", 10, MUTED)
        cr.restore()
        if self.notebook_menu:
            self.draw_notebook_menu(w,h,left,top,rect,label,hit,nb)

    def draw_notebook_menu(self,w,h,left,top,rect,label,hit,nb):
        self.notebook_menu_items = [
            ("run-above","Выполнить выше",True),("run-below","Выполнить ниже",True),
            ("restart","Перезапустить ядро",True),("clear","Очистить результаты",True),
            ("add-above","Добавить выше",True),("add-below","Добавить ниже",True),
            ("add-markdown","Добавить Markdown",True),("copy-cell","Копировать ячейку",True),
            ("cut-cell","Вырезать ячейку",True),("paste-cell","Вставить ниже",bool(nb.get("canPasteCell"))),
            ("paste-above","Вставить выше",bool(nb.get("canPasteCell"))),
            ("duplicate-cell","Дублировать",True),("move-up","Переместить выше",True),
            ("move-down","Переместить ниже",True),("delete-cell","Удалить",True),
            ("undo","Отменить",bool(nb.get("canUndo"))),("redo","Повторить",bool(nb.get("canRedo"))),
            ("code","Преобразовать в код",True),("markdown","Преобразовать в Markdown",True)]
        row_h=20; visible=max(1,int((h-top-15)//row_h)); index=self.notebook_menu_index
        self.notebook_menu_top=max(0,min(self.notebook_menu_top,index))
        if index>=self.notebook_menu_top+visible: self.notebook_menu_top=index-visible+1
        x=min(w-225,left+180); y=top; count=min(visible,len(self.notebook_menu_items)-self.notebook_menu_top)
        rect(x,y,220,count*row_h+4,"#20252d","#59606b")
        for row in range(count):
            idx=row+self.notebook_menu_top; action,caption,enabled=self.notebook_menu_items[idx]
            if idx==index: rect(x+2,y+2+row*row_h,216,row_h,"#32475a")
            label(x+8,y+5+row*row_h,caption,10,FG if enabled else MUTED)
            if enabled:
                def activate(idx=idx):
                    self.notebook_menu_index=idx; self.notebook_menu_key("Enter")
                hit(x,y+row*row_h,220,row_h,activate)
