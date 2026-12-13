"""Night Express: a compact VS Code workbench rendered with native vectors."""

import html
import re
import math
import sys
import xml.etree.ElementTree as ET
import cairo

from gi.repository import Gdk, GLib, Graphene, Gtk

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
        super().__init__(self.paint, 0)
        self.set_can_target(True)
        self.set_focusable(True)
        self.set_hexpand(True)
        self.set_vexpand(True)
        click = Gtk.GestureClick.new()
        click.connect("pressed", self.clicked)
        self.add_controller(click)
        scroll = Gtk.EventControllerScroll.new(Gtk.EventControllerScrollFlags.VERTICAL)
        scroll.connect("scroll", self.scrolled)
        self.add_controller(scroll)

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
        for x1, y1, x2, y2, action in reversed(self.hits):
            if x1 <= x <= x2 and y1 <= y <= y2:
                action()
                break

    def scrolled(self, _controller, _dx, dy):
        if not (self.owner.state or {}).get("paused"):
            self.owner.scroll_by(dy)
        return True

    def redraw(self):
        self.cached_key = None
        self.queue_draw()

    def paint(self, _widget, cr, w, h):
        self.hits = []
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
            label(left + 10, 57, "+  Code     +  Markdown    |    ▷  Run All    ···", 10)
            label(max(left + 240, w - 82), 57, "▣  Python 3  ⌄", 10)
            hit(left + 140, 52, 75, 24, self.owner.run_cell)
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
        # Layout all cells, then scroll just enough to expose the selected output.
        layouts = []
        # Shorter viewports need slightly tighter notebook spacing to keep
        # both the second cell and the invoice in view.
        compact = selected >= 3 and h < 460
        line_height = 16.5 if compact else 18
        cell_gap = 8 if compact else 12
        y = top + 54
        for i, cell in enumerate(cells):
            if i >= max(3, s.get("solved", 0) + 1):
                break
            code = cell.get("code", "").rstrip("\n").split("\n")
            code = code or [""]
            show_time = bool(cell.get("execution") and selected < 2)
            ch = line_height * len(code) + 12 + (11 if show_time else 0)
            output = str(cell.get("output") or "")
            invoice = nb.get("invoice") if i == len(cells) - 1 else None
            oh = (108 if invoice.get("firstOrder") else 85) if invoice else (len(output.split("\n")) * line_height + 10 if output else 10)
            layouts.append((y, ch, oh, code, output))
            y += ch + oh + cell_gap
        viewport = h - top - 23
        alignment = 0
        self.owner.notebook_max_scroll = max(0, y - (h - 28), alignment)
        selected_cell = cells[selected] if 0 <= selected < len(cells) else {}
        signature = (selected, selected_cell.get("code"), selected_cell.get("output"),
                     s.get("solved", 0), len(cells), bool(nb.get("invoice")), h)
        desired = min(self.owner.notebook_scroll, self.owner.notebook_max_scroll)
        if signature != self.owner.notebook_signature and layouts and 0 <= selected < len(layouts):
            cy, ch, oh, _, _ = layouts[selected]
            if cy - desired < top:
                desired = max(0, cy - top)
            elif cy + ch + oh - desired > h - 30:
                desired = max(0, cy + ch + oh - (h - 30))
            if selected >= 3 and len(layouts) > 1:
                # Keep the preceding output visible whenever the viewport permits.
                previous_y, previous_h, _, _, _ = layouts[selected - 1]
                previous_output = previous_y + previous_h
                needed = max(0, cy + ch + oh - (h - 30))
                desired = min(max(desired, needed, 0), self.owner.notebook_max_scroll)
                if previous_output - desired < top and cy + ch + oh - previous_output <= viewport:
                    desired = max(0, previous_output - top)
            solved = s.get("solved", 0)
            if solved >= 3 and selected == solved - 1 and selected + 1 < len(layouts):
                # Reveal the next destination while retaining the preceding output.
                next_y, next_height, _, _, _ = layouts[selected + 1]
                desired = max(desired, next_y + next_height - (h - 30))
                desired = min(desired, self.owner.notebook_max_scroll)
        self.owner.notebook_signature = signature
        self.owner.notebook_scroll = desired
        cr.save()
        cr.rectangle(left, top, w - left, viewport)
        cr.clip()
        label(left + 27, top + 14 - desired, "Ночной экспресс", 20, FG, bold=True)
        for i, (cy, ch, oh, code, output) in enumerate(layouts):
            cy -= desired
            if cy + ch + oh < top or cy > h - 23:
                continue
            if i == selected:
                rect(left + 6, cy, 2, ch, "#168fff")
            label(
                left + 14,
                cy + 7,
                "✓" if s.get("finished") and i == len(cells) - 1 else "▷",
                13,
                GREEN if s.get("finished") and i == len(cells) - 1 else FG,
            )
            n = cell_exec = cells[i].get("execution", 0)
            label(left + 36, cy + 8, f'[{n if n else " "}]', 10, FG, mono=True)
            hit(left + 8, cy, 45, ch, lambda i=i: self.owner.select_cell(i))
            rect(left + 63, cy, w - left - 73, ch, "#121820", "#323a44")
            multiline_string = False
            for j, line in enumerate(code):
                # Preserve all original code while applying simple Python syntax color.
                pattern = r'(""".*?"""|"[^"]*"|\b(?:from|import)\b|\b(?:next_order|check_order|check_cargo|dispatch)\b)'
                spans = []
                quote = '"' * 3
                if multiline_string:
                    close_at = line.find(quote)
                    if close_at < 0:
                        spans.append(f'<span foreground="#f2a375">{html.escape(line)}</span>')
                        label(
                            left + 85,
                            cy + 7 + j * line_height,
                            "".join(spans),
                            13,
                            FG,
                            mono=True,
                            markup=True,
                        )
                        continue
                    end = close_at + 3
                    spans.append(f'<span foreground="#f2a375">{html.escape(line[:end])}</span>')
                    line = line[end:]
                    multiline_string = False
                if line.count(quote) % 2:
                    multiline_string = True
                for part in re.split(pattern, line):
                    if part.startswith('"'):
                        col = "#f2a375"
                    elif part in ("from", "import"):
                        col = "#dbb4ef"
                    elif part in ("next_order", "check_order", "check_cargo", "dispatch"):
                        col = BLUE
                    else:
                        col = FG
                    spans.append(f'<span foreground="{col}">{html.escape(part)}</span>')
                label(
                    left + 85,
                    cy + 7 + j * line_height,
                    "".join(spans),
                    13,
                    FG,
                    mono=True,
                    markup=True,
                )
            if n and selected < 2:
                label(left + 72, cy + ch - 13, "✓  0.1s", 9, GREEN)
            invoice = nb.get("invoice") if i == len(cells) - 1 else None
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
            for j, line in enumerate(output.split("\n") if output and not invoice else []):
                # Filename links and order/warehouse identifiers are accents.
                parts = re.split(r"(\b[\w-]+\.csv\b|№\d+|\b[A-Z]-\d+\b|✓|✔)", line)
                rich = []
                for p in parts:
                    color = (
                        BLUE
                        if p.endswith(".csv")
                        else (
                            GREEN
                            if p in ("✓", "✔")
                            else (
                                ORANGE
                                if re.fullmatch(r"№\d+|[A-Z]-\d+", p or "")
                                else "#ed8a85" if cells[i].get("status") == "error" else FG
                            )
                        )
                    )
                    underline = ' underline="single"' if p.endswith(".csv") else ""
                    rich.append(f'<span foreground="{color}"{underline}>{html.escape(p)}</span>')
                label(
                    left + 70,
                    cy + ch + 7 + j * line_height,
                    "".join(rich),
                    12,
                    FG,
                    mono=True,
                    markup=True,
                )
        cr.restore()
