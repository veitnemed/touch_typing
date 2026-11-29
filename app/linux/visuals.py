"""Shared finger colors and diagrams for the GTK views."""
from functools import lru_cache
import io
import math

import cairo
from gi.repository import Gdk, GLib, Graphene, Gtk, Pango
from platform_linux import FINGERS

def color(ctx, value, alpha=1):
    ctx.set_source_rgba(*(int(value[start:start + 2], 16) / 255 for start in (1, 3, 5)), alpha)


def texture(surface):
    content = io.BytesIO()
    surface.write_to_png(content)
    return Gdk.Texture.new_from_bytes(GLib.Bytes.new(content.getvalue()))


class TypingRecoveryGauge(Gtk.Widget):
    def __init__(self):
        super().__init__()
        self.set_halign(Gtk.Align.CENTER)
        self.progress, self.lift, self.light = 0, 0, False

    def do_measure(self, _orientation, _for_size):
        return 104, 104, -1, -1

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        if width <= 0 or height <= 0:
            return
        scale = self.get_scale_factor()
        surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, width * scale, height * scale)
        ctx = cairo.Context(surface)
        ctx.scale(scale, scale)
        self.paint(ctx, width, height)
        surface.flush()
        pixels = Gdk.MemoryTexture.new(surface.get_width(), surface.get_height(), Gdk.MemoryFormat.B8G8R8A8_PREMULTIPLIED,
                                       GLib.Bytes.new(bytes(surface.get_data())), surface.get_stride())
        snapshot.append_texture(pixels, Graphene.Rect().init(0, 0, width, height))

    def paint(self, ctx, width, height):
        x, y = width / 2, height / 2
        ready = self.progress >= 1
        track, plate, accent = (("#dbe5e0", "#d5e5de", "#2b6e5b") if self.light else
                                ("#35434b", "#293e40", "#89e3ca"))
        color(ctx, track)
        ctx.set_line_width(3)
        ctx.arc(x, y, 47, 0, math.tau)
        ctx.stroke()
        color(ctx, accent)
        ctx.set_line_cap(cairo.LINE_CAP_ROUND)
        ctx.arc(x, y, 47, -math.pi / 2, -math.pi / 2 + math.tau * self.progress)
        ctx.stroke()

        ctx.translate(x, y - self.lift)
        color(ctx, accent)
        ctx.set_line_width(6)
        ctx.move_to(-20, 0)
        ctx.line_to(20, 0)
        ctx.stroke()
        for direction in (-1, 1):
            ctx.save()
            ctx.scale(direction, 1)
            color(ctx, plate)
            ctx.set_line_width(6)
            ctx.move_to(26, -6)
            ctx.line_to(26, 6)
            ctx.stroke()
            color(ctx, accent if ready else ("#376557" if self.light else "#73bda9"))
            ctx.set_line_width(9)
            ctx.move_to(18, -10)
            ctx.line_to(18, 10)
            ctx.stroke()
            ctx.restore()


# Each tint matches the corresponding key zone in style.css.
FINGER_COLORS = ("#ffb5cd", "#ffd195", "#c8e995", "#9ce6dd", "#adccff",
                 "#c8e995", "#ffd195", "#ffb5cd", "#dcc3ff", "#dcc3ff")
HAND_FINGERS = {"left": (0, 1, 2, 3, 8), "right": (7, 6, 5, 4, 9)}
FINGERTIPS = ((11, 44), (37, 22), (64, 14), (92, 24), (123, 83))


@lru_cache(maxsize=96)
def hand_texture(chosen, side):
    canvas = cairo.ImageSurface(cairo.FORMAT_ARGB32, 272, 296)
    ctx = cairo.Context(canvas)
    ctx.scale(2, 2)
    if side == "right":
        ctx.translate(136, 0)
        ctx.scale(-1, 1)
    # The fingers are filled inside one smooth outline so the same diagram
    # remains readable at the reduced size used beside a narrow keyboard.
    ctx.move_to(42, 145)
    ctx.curve_to(27, 145, 14, 137, 12, 123)
    ctx.line_to(3, 47)
    ctx.curve_to(1, 33, 16, 30, 21, 43)
    ctx.line_to(28, 66)
    ctx.line_to(26, 26)
    ctx.curve_to(23, 8, 45, 6, 48, 23)
    ctx.line_to(54, 57)
    ctx.line_to(53, 16)
    ctx.curve_to(52, 0, 75, 0, 75, 16)
    ctx.line_to(76, 57)
    ctx.line_to(81, 24)
    ctx.curve_to(83, 9, 103, 10, 103, 24)
    ctx.line_to(97, 95)
    ctx.line_to(116, 76)
    ctx.curve_to(130, 65, 142, 80, 130, 92)
    ctx.line_to(96, 130)
    ctx.curve_to(89, 140, 80, 145, 68, 145)
    ctx.close_path()
    silhouette = ctx.copy_path()
    ctx.clip()

    color(ctx, "#eef3f8")
    ctx.paint()
    for code, (left, right, shoulder) in zip(HAND_FINGERS[side][:4],
                                             ((0, 28, 79), (28, 53, 67), (53, 77, 63), (77, 106, 68))):
        color(ctx, FINGER_COLORS[code])
        ctx.move_to(left, 0)
        ctx.line_to(right, 0)
        ctx.line_to(right, shoulder + 7)
        ctx.curve_to(right - 7, shoulder + 1, left + 7, shoulder + 3, left, shoulder + 14)
        ctx.close_path()
        ctx.fill()
    color(ctx, FINGER_COLORS[HAND_FINGERS[side][4]])
    ctx.move_to(109, 68)
    ctx.line_to(136, 68)
    ctx.line_to(136, 105)
    ctx.line_to(97, 129)
    ctx.curve_to(107, 106, 96, 100, 96, 93)
    ctx.close_path()
    ctx.fill()

    ctx.reset_clip()
    ctx.append_path(silhouette)
    color(ctx, "#35455c")
    ctx.set_line_width(2.4)
    ctx.set_line_join(cairo.LINE_JOIN_ROUND)
    ctx.stroke()
    for code, (x, y) in zip(HAND_FINGERS[side], FINGERTIPS):
        if code in chosen:
            color(ctx, "#2b2454")
            ctx.arc(x, y, 7, 0, math.tau)
            ctx.fill()
            color(ctx, "#fffefa")
            ctx.arc(x, y, 3.6, 0, math.tau)
            ctx.fill()
    return texture(canvas)


class HandView(Gtk.Widget):
    def __init__(self, side):
        super().__init__()
        self.side = side
        self.chosen = None
        self.set_valign(Gtk.Align.CENTER)
        self.highlight(())

    def highlight(self, chosen):
        relevant = tuple(code for code in HAND_FINGERS[self.side] if code in chosen)
        if self.chosen == relevant:
            return
        self.chosen = relevant
        self.surface = hand_texture(relevant, self.side)
        caption = "Левая рука" if self.side == "left" else "Правая рука"
        if relevant:
            caption += " · " + ", ".join(FINGERS[code] for code in relevant)
        self.update_property([Gtk.AccessibleProperty.LABEL], [caption])
        self.queue_draw()

    def do_snapshot(self, snapshot):
        w, h = self.get_width(), self.get_height()
        rect = Graphene.Rect()
        rect.init(0, 0, w, h)
        snapshot.append_texture(self.surface, rect)


class ChartView(Gtk.Widget):
    """Constrain the chart's natural size regardless of backing texture resolution."""
    def __init__(self, picture, light_picture, description):
        super().__init__()
        self.picture = picture
        self.light_picture = light_picture
        self.theme_handler = 0
        self.set_halign(Gtk.Align.CENTER)
        self.update_property([Gtk.AccessibleProperty.LABEL], [description])

    def do_root(self):
        Gtk.Widget.do_root(self)
        self.theme_handler = self.get_root().connect("notify::css-classes", lambda *_: self.queue_draw())

    def do_unroot(self):
        if self.theme_handler:
            self.get_root().disconnect(self.theme_handler)
            self.theme_handler = 0
        Gtk.Widget.do_unroot(self)

    def do_measure(self, orientation, _for_size):
        return (320, 620, -1, -1) if orientation == Gtk.Orientation.HORIZONTAL else (145, 180, -1, -1)

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        if width <= 0 or height <= 0:
            return
        scale = min(width / 620, height / 180)
        bounds = Graphene.Rect()
        bounds.init((width - 620 * scale) / 2, (height - 180 * scale) / 2,
                    620 * scale, 180 * scale)
        root = self.get_root()
        light = root is not None and root.has_css_class("reference-light")
        snapshot.append_texture(self.light_picture if light else self.picture, bounds)


def rgba(value):
    result = Gdk.RGBA()
    result.parse(value)
    return result


class PracticeLine(Gtk.Widget):
    """A clipped text stream with a fixed insertion point."""
    __gtype_name__ = "TouchTypingPracticeLine"

    def __init__(self):
        super().__init__()
        self.set_size_request(320, 70)
        self.set_hexpand(True)
        self.before = ""
        self.after = ""
        self.correct = True
        self.command = ""
        self.placeholder = "Пробел или Enter — начать набор"

    def update(self, before, after, correct, command=""):
        values = (before[-160:], after[:160], correct, command)
        if values != (self.before, self.after, self.correct, self.command):
            self.before, self.after, self.correct, self.command = values
            self.update_property([Gtk.AccessibleProperty.LABEL], [
                ("Сочетание: " + command.strip("⟦⟧")) if command else
                "Следующий символ — " + self.printable(self.after[:1], current=True)])
            self.queue_draw()

    @staticmethod
    def printable(value, current=False):
        return value.replace("\n", "↵").replace("\t", "⇥")

    def layout(self, value, font):
        layout = self.create_pango_layout(value)
        layout.set_font_description(font)
        layout.set_single_paragraph_mode(True)
        return layout

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        if width <= 0 or height <= 0:
            return
        pivot = width / 3
        font = Pango.FontDescription.from_string("DejaVu Sans Mono")
        font.set_absolute_size(min(49, max(35, width / 22)) * Pango.SCALE)

        def rect(x, y, w, h):
            value = Graphene.Rect()
            value.init(x, y, w, h)
            return value

        def draw(label, x, y, ink):
            point = Graphene.Point()
            point.init(x, y)
            snapshot.save()
            snapshot.translate(point)
            snapshot.append_layout(label, rgba(ink))
            snapshot.restore()

        snapshot.push_clip(rect(0, 0, width, height))
        root = self.get_root()
        light = root is not None and root.has_css_class("reference-light")
        snapshot.append_color(rgba("#e8efec" if light else "#18232b"), rect(0, 0, pivot, height))
        snapshot.append_color(rgba("#fbfdfb" if light else "#202e38"), rect(pivot, 0, width - pivot, height))
        if not self.before and not self.after:
            if self.placeholder:
                font.set_absolute_size(15 * Pango.SCALE)
                hint = self.layout(self.placeholder, font)
                hint_width, hint_height = hint.get_pixel_size()
                draw(hint, (width - hint_width) / 2, (height - hint_height) / 2, "#435b61" if light else "#cad4db")
        else:
            # Shape one layout so the caret, surrounding glyphs and baseline
            # all use the same kerning and fallback font metrics.
            before, after = self.printable(self.before), self.printable(self.after)
            if self.command:
                token_width = self.layout(self.command, font).get_pixel_size()[0]
                room = max(80, width - pivot - 16)
                if token_width > room:
                    font.set_absolute_size(font.get_size() * room / token_width)
            layout = self.layout(before + after, font)
            before_end = len(before.encode("utf-8"))
            caret, _ = layout.get_cursor_pos(before_end)
            attrs = Pango.AttrList()
            previous_ink = (0x5555, 0x6969, 0x6969) if light else (0xa0a0, 0xb1b1, 0xbaba)
            ranges = [(0, before_end, previous_ink)]
            if after:
                count = len((self.command or after[0]).encode("utf-8"))
                tone = (0x1111, 0x2828, 0x2222)
                fill = (0x7575, 0xdada, 0xbdbd) if self.correct else (0xffff, 0xa1a1, 0xabab)
                highlight = Pango.attr_background_new(*fill)
                highlight.start_index, highlight.end_index = before_end, before_end + count
                attrs.insert(highlight)
                ranges.append((before_end, before_end + count, tone))
            for start_index, end_index, (red, green, blue) in ranges:
                attr = Pango.attr_foreground_new(red, green, blue)
                attr.start_index, attr.end_index = start_index, end_index
                attrs.insert(attr)
            layout.set_attributes(attrs)
            _, line_height = layout.get_pixel_size()
            draw(layout, pivot - caret.x / Pango.SCALE, (height - line_height) / 2, "#1b333a" if light else "#ecf2f6")
        snapshot.pop()


def series_chart(points, peak_label, footer, accessibility):
    """Render a compact result chart with a rose dot for each recorded miss."""
    return ChartView(_chart_texture(points, peak_label, footer, False),
                     _chart_texture(points, peak_label, footer, True), accessibility)


def _chart_texture(points, peak_label, footer, light):
    width, height = 620, 180
    canvas = cairo.ImageSurface(cairo.FORMAT_ARGB32, width, height)
    ctx = cairo.Context(canvas)
    start_x, end_x, top, bottom = 49, 601, 20, 140
    maximum = max((value for _, value, _ in points if value is not None), default=0) or 1
    end = max((position for position, _, _ in points), default=1) or 1

    def label(value, x, y):
        color(ctx, "#456058" if light else "#a9aaa9")
        ctx.move_to(x, y)
        ctx.show_text(value)

    ctx.select_font_face("Noto Sans")
    ctx.set_font_size(11)
    for index in range(5):
        y = top + index * (bottom - top) / 4
        color(ctx, "#cedbd6" if light else "#353c39")
        ctx.set_line_width(1)
        ctx.move_to(start_x, y)
        ctx.line_to(end_x, y)
        ctx.stroke()
        label(str(round(maximum * (4 - index) / 4)), 12, y + 4)
    label(peak_label, start_x, 14)
    label("0", start_x, bottom + 22)
    label(footer(end), end_x - 75, bottom + 22)
    controls = []
    error_points = []
    for position, value, missed in points:
        x = start_x + position / end * (end_x - start_x)
        if value is not None:
            y = bottom - value / maximum * (bottom - top)
            controls.append((x, y))
        if missed:
            error_points.append((x, bottom - 4))
    if controls:
        color(ctx, "#255c9c" if light else "#388df8")
        ctx.set_line_width(2.4)
        ctx.move_to(*controls[0])
        for x, y in controls[1:]:
            ctx.line_to(x, y)
        ctx.stroke()
        for x, y in controls:
            ctx.arc(x, y, 3, 0, math.tau)
            ctx.fill()
    color(ctx, "#a12843" if light else "#e44c53")
    for x, y in error_points:
        ctx.arc(x, y, 3.8, 0, math.tau)
        ctx.fill()
    return texture(canvas)
