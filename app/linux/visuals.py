"""Shared finger colors and diagrams for the GTK views."""
from collections import deque
from functools import lru_cache
import io
import math
from pathlib import Path
import random

import cairo
import gi

from paint import PaintField

gi.require_version("GdkPixbuf", "2.0")
from gi.repository import Gdk, GdkPixbuf, GLib, Graphene, Gsk, Gtk, Pango
from platform_linux import FINGERS, MODIFIERS, ROOT, key_label

def color(ctx, value, alpha=1):
    ctx.set_source_rgba(*(int(value[start:start + 2], 16) / 255 for start in (1, 3, 5)), alpha)


def texture(surface):
    content = io.BytesIO()
    surface.write_to_png(content)
    return Gdk.Texture.new_from_bytes(GLib.Bytes.new(content.getvalue()))


def arcade_phase(fraction):
    return min(4, int(max(0, fraction) * 5))


PHASE_COLORS = ("#ff7287", "#ffae67", "#efcf6a", "#70d6dd", "#ba8cff")
DAY_PHASE_COLORS = ("#b62d50", "#a94e12", "#856300", "#16767f", "#7046a8")
TRUE_TYPE_COLORS = ("#74cfc8", "#6bc6d7", "#86bdf1", "#9baaf0", "#a4cadc")
TRUE_TYPE_DAY_COLORS = ("#217c77", "#267b91", "#376fa0", "#5969a0", "#3e7d90")
# Typing success never borrows the coral phase used by other modes; red is
# reserved for a wrong key, including at the beginning of a lesson.
TYPING_COLORS = ("#70d6dd", *PHASE_COLORS[1:])
TYPING_DAY_COLORS = ("#16767f", *DAY_PHASE_COLORS[1:])
LIGHT_DESK_BACKGROUND = "#f6f3f9"
SCENE_ATLAS_WIDTH, SCENE_ATLAS_HEIGHT = 1280, 256
SCENE_SPRITE_WIDTH = 416
SCENE_ATTACK_NAMES = ("DDoS", "SYN FLOOD", "BRUTE FORCE", "DNS SPOOF", "MITM", "SQLi", "XSS", "SLOWLORIS")
# Each highlight is registered to a lit object in one edge of the source artwork.
SCENE_LIGHTS = {
    "code": ((0, 162, 155, 22, 23, "#bde975"), (1, 295, 122, 76, 51, "#9fe880")),
    "exam-active": ((0, 309, 192, 34, 41, "#ffc878"),),
    "exams": ((0, 155, 207, 32, 13, "#c6ef82"), (1, 304, 70, 53, 26, "#ffe8a0")),
    "git": ((0, 206, 103, 47, 21, "#fff094"), (1, 272, 64, 46, 48, "#d0f18a")),
    "text": ((0, 289, 180, 59, 32, "#f7de8b"), (1, 169, 178, 39, 19, "#d7f0a1")),
}


@lru_cache(maxsize=12)
def halo(ink):
    surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, 256, 96)
    ctx = cairo.Context(surface)
    ctx.scale(128, 48)
    gradient = cairo.RadialGradient(1, 1, 0, 1, 1, 1)
    rgb = tuple(int(ink[i:i + 2], 16) / 255 for i in (1, 3, 5))
    for stop, alpha in ((0, 1), (.48, .46), (1, 0)):
        gradient.add_color_stop_rgba(stop, *rgb, alpha)
    ctx.set_source(gradient)
    ctx.paint()
    return texture(surface)


@lru_cache(maxsize=20)
def tea_steam(frame):
    """Two translucent wisps drawn in source-art coordinates."""
    surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, 94, 61)
    brush = cairo.Context(surface)
    brush.set_line_width(3)
    phase = frame * math.tau / 20
    for index in (0, 1):
        drift = 5 * math.sin(phase + index)
        shade = .5 + .5 * math.sin(phase + index * 1.4)
        brush.set_source_rgba(.49, .43, .48, .24 + .30 * shade)
        x = 25 + index * 19
        brush.move_to(x, 58)
        brush.curve_to(x + 10, 44, x - 16 + drift, 32, x + drift, 13)
        brush.stroke()
    return texture(surface)


def pixel_rect(snapshot, ink, x, y, width, height):
    snapshot.append_color(ink, Graphene.Rect().init(round(x), round(y), width, height))


def shortcut_cap_labels(key):
    if key in MODIFIERS:
        family = key[1:]
        side = "left" if key[0] == "L" else "right"
        return key_label(family), ("Левый " if side == "left" else "Правый ") + family, side
    label = key_label(key)
    return label, label, "neutral"


def shortcut_cap(key):
    label, spoken, side = shortcut_cap_labels(key)
    cap = Gtk.Label(label=label)
    cap.add_css_class("keytile")
    cap.add_css_class("cap-" + side)
    if key in MODIFIERS or key in ("Ctrl", "Alt", "Shift", "Super"):
        cap.add_css_class("modifier-cap")
    cap.update_property([Gtk.AccessibleProperty.LABEL], [spoken])
    if side == "neutral":
        return cap

    cap.set_tooltip_text(spoken)
    notch = Gtk.Box(accessible_role=Gtk.AccessibleRole.PRESENTATION)
    notch.add_css_class("shortcut-side-notch")
    notch.add_css_class("cap-" + side)
    notch.set_can_target(False)
    notch.set_size_request(7, 2)
    notch.set_valign(Gtk.Align.START)
    notch.set_halign(Gtk.Align.START if side == "left" else Gtk.Align.END)
    notch.set_margin_top(5)
    notch.set_margin_start(6)
    notch.set_margin_end(6)
    marked_cap = Gtk.Overlay(child=cap)
    marked_cap.add_overlay(notch)
    return marked_cap


@lru_cache(maxsize=16)
def catalog_cap_ink(value):
    ink = Gdk.RGBA()
    ink.parse(value)
    return ink


class CatalogKeyTitle(Gtk.Widget):
    """Decorative keycaps for a course title; the button supplies its accessible name."""

    # (key face, lower edge) pairs from the four finger colors and rose text shelf.
    PALETTES = (
        ("#c9e998", "#7c9459"), ("#b6d0f5", "#6f88ad"),
        ("#c6b9f0", "#7f73a4"), ("#9ce5d8", "#5b978f"),
        ("#ffd098", "#a57448"), ("#ffb4cb", "#a36781"),
    )

    def __init__(self, title, tones):
        super().__init__(accessible_role=Gtk.AccessibleRole.PRESENTATION)
        self.groups = title.split()
        self.tones = tones
        self.add_css_class("catalog-key-title")
        self.set_can_target(False)

    def do_get_request_mode(self):
        return Gtk.SizeRequestMode.HEIGHT_FOR_WIDTH

    @staticmethod
    def row_width(words, cap_width):
        return sum(len(word) * (cap_width + 2) - 2 for word in words) + max(0, len(words) - 1) * 6

    def arrangement(self, width):
        ideal = 21
        preferred = self.row_width(self.groups, ideal)
        if width < 0 or preferred <= width:
            return [self.groups], ideal
        # Keep each word legible at narrower sizes and wrap only between words.
        rows = [[]]
        for word in self.groups:
            if rows[-1] and self.row_width([*rows[-1], word], 13) > width:
                rows.append([])
            rows[-1].append(word)
        widest = max(rows, key=lambda words: self.row_width(words, 13))
        count = sum(map(len, widest)) or 1
        width_per_cap = (width - self.row_width(widest, 0)) // count
        return rows, max(8, min(ideal, width_per_cap))

    def do_measure(self, orientation, for_size):
        if orientation == Gtk.Orientation.HORIZONTAL:
            minimum = max((self.row_width([word], 13) for word in self.groups), default=0)
            return minimum, self.row_width(self.groups, 21), -1, -1
        rows, _ = self.arrangement(for_size)
        height = 28 * len(rows)
        return height, height, -1, -1

    @staticmethod
    def paint_key(snapshot, x, y, width, height, face, edge):
        bounds = Graphene.Rect().init(x, y, width, height)
        shape = Gsk.RoundedRect()
        shape.init_from_rect(bounds, 3)
        snapshot.push_rounded_clip(shape)
        snapshot.append_color(edge, bounds)
        snapshot.append_color(face, Graphene.Rect().init(x, y, width, height - 3))
        snapshot.append_color(catalog_cap_ink("rgba(255,255,255,0.44)"),
                              Graphene.Rect().init(x + 2, y, width - 4, 1))
        snapshot.pop()

    def do_snapshot(self, snapshot):
        rows, cap_width = self.arrangement(self.get_width())
        y = max(0, (self.get_height() - len(rows) * 28) // 2)
        face_font = Pango.FontDescription.from_string("Roboto Bold")
        face_font.set_absolute_size(min(16, cap_width) * Pango.SCALE)
        layout = self.create_pango_layout("")
        layout.set_font_description(face_font)
        ink = catalog_cap_ink("#201925")
        word_index = 0
        for words in rows:
            x = 0
            for word in words:
                face, edge = map(catalog_cap_ink, self.PALETTES[self.tones[word_index % len(self.tones)]])
                for glyph in word:
                    self.paint_key(snapshot, x, y, cap_width, 24, face, edge)
                    layout.set_text(glyph, -1)
                    rect, logical = layout.get_pixel_extents()
                    snapshot.save()
                    snapshot.translate(Graphene.Point().init(x + (cap_width - rect.width) // 2 - rect.x,
                                                            y + (21 - logical.height) // 2 - logical.y))
                    snapshot.append_layout(layout, ink)
                    snapshot.restore()
                    x += cap_width + 2
                x += 4
                word_index += 1
            y += 28


@lru_cache(maxsize=10)
def arcade_icon(name):
    filename = name + ".png"
    for folder in (ROOT / "arcade", ROOT.parent / "assets" / "arcade"):
        path = Path(folder) / filename
        if path.is_file():
            try:
                return Gdk.Texture.new_from_filename(str(path))
            except GLib.Error:
                continue
    return None


@lru_cache(maxsize=5)
def lesson_sprites(scene):
    atlas = arcade_icon("lesson-scene-" + scene)
    if not atlas or (atlas.get_width(), atlas.get_height()) != (SCENE_ATLAS_WIDTH, SCENE_ATLAS_HEIGHT):
        return ()
    pixels = Gdk.pixbuf_get_from_texture(atlas)
    if pixels is None:
        return ()
    return tuple(pixels.new_subpixbuf(x, 0, SCENE_SPRITE_WIDTH, SCENE_ATLAS_HEIGHT)
                 for x in (0, SCENE_ATLAS_WIDTH - SCENE_SPRITE_WIDTH))


@lru_cache(maxsize=10)
def scaled_lesson_sprites(scene, width, height):
    # Filter the higher-density master at the actual device size to retain fine edges.
    return tuple(Gdk.Texture.new_for_pixbuf(sprite.scale_simple(width, height, GdkPixbuf.InterpType.BILINEAR))
                 for sprite in lesson_sprites(scene))


@lru_cache(maxsize=1)
def desk_references():
    for directory in (ROOT / "arcade", ROOT.parent / "assets" / "arcade"):
        try:
            lines = (directory / "desk-references.txt").read_text(encoding="utf-8").splitlines()
        except (OSError, UnicodeError):
            continue
        references = tuple(line.split("|", 1)[0].strip() for line in lines
                           if "|" in line and not line.startswith("#"))
        if references:
            return references
    return ("TUX", "ELIZA")


_last_desk_reference = None
_last_attack_name = None


def next_desk_reference():
    global _last_desk_reference
    choices = tuple(label for label in desk_references() if label != _last_desk_reference)
    _last_desk_reference = random.choice(choices or desk_references())
    return _last_desk_reference


def next_scene_attack():
    global _last_attack_name
    _last_attack_name = random.choice(tuple(name for name in SCENE_ATTACK_NAMES if name != _last_attack_name))
    return _last_attack_name


class PixelMark(Gtk.Widget):
    PIXELS = (
        "...x..x.x...",
        "..x...x..x..",
        ".x...x....x.",
        "x....x.....x",
        ".x..x.....x.",
        "..x.x....x..",
        "...xx...x...",
    )

    def __init__(self):
        super().__init__(accessible_role=Gtk.AccessibleRole.PRESENTATION)
        self.add_css_class("reference-mark")
        self.set_size_request(42, 36)

    def do_snapshot(self, snapshot):
        cell = 2
        width, height = self.get_width(), self.get_height()
        x = (width - len(self.PIXELS[0]) * cell) // 2
        y = (height - len(self.PIXELS) * cell) // 2
        ink = rgba("#fff0ff")
        for row, pattern in enumerate(self.PIXELS):
            for col, value in enumerate(pattern):
                if value == "x":
                    pixel_rect(snapshot, ink, x + col * cell, y + row * cell, cell, cell)


class ArcadeMeter(Gtk.ProgressBar):
    """Keep the native progress value while changing the stage's palette."""

    def __init__(self):
        super().__init__()
        self.add_css_class("arcade-meter")
        self.tone = None

    def update(self, fraction, level=0):
        fraction = min(1.0, max(0.0, fraction))
        self.set_fraction(fraction)
        tone = f"arcade-tone-{arcade_phase(fraction)}"
        if tone != self.tone:
            if self.tone:
                self.remove_css_class(self.tone)
            self.add_css_class(tone)
            self.tone = tone


@lru_cache(maxsize=2)
def exam_motion_ink(light):
    return rgba("#b8785c" if light else "#ffd29a")


class ArcadeFeedback(Gtk.Widget):
    """Draw original pixel effects from accepted actions, never from input capture."""

    TONES = (PHASE_COLORS, DAY_PHASE_COLORS)
    SCENE_REFERENCE_HEIGHT = 145
    MOTION_US = 3_900_000

    def __init__(self, *, bezel=False, desk=False, edges_only=False, paint=False, paint_edges=False):
        super().__init__(accessible_role=Gtk.AccessibleRole.PRESENTATION)
        self.set_can_target(False)
        self.set_focusable(False)
        self.set_overflow(Gtk.Overflow.HIDDEN)
        self.set_halign(Gtk.Align.FILL)
        self.set_valign(Gtk.Align.FILL)
        self.connect("map", lambda widget: widget.bind_motion())
        self.connect("unmap", lambda widget: widget.unbind_motion())
        self.edges_only = edges_only
        self.bezel = bezel
        self.desk = desk
        self.scene = None
        self.attack_name = None
        self.exam_progress = (0, 0, False)
        self.exam_horizon_cache = None
        self.attack_caption = None
        self.ambient_frame = None
        self.ambient_until = 0
        self.paused = False
        self.motion_handlers = ()
        self.desk_reference = None
        self.desk_caption = None
        self.enabled = False
        self.events = deque(maxlen=7)
        self.sample = None
        self.tick_id = 0
        self.tone = 0
        self.light = False
        self.true_type = False
        self.pending_error = False
        self.paint_field = PaintField() if desk or paint else None
        self.paint_edges = paint_edges
        self.paint_enabled = False
        self.paint_guards = ()
        self.paint_avoid = ()

    def paint_bounds(self, widgets):
        """Return mapped widget bounds in paint-field coordinates."""
        width, height = self.get_width(), self.get_height()
        if not width or not height:
            return ()
        bounds = ([(self.paint_field.WIDTH * .10, 0, self.paint_field.WIDTH * .80, self.paint_field.HEIGHT)]
                  if self.paint_edges else [])
        for guard in widgets:
            if not guard.get_mapped():
                continue
            valid, area = guard.compute_bounds(self)
            if not valid:
                continue
            if isinstance(guard, Gtk.Label):
                if not guard.get_text():
                    continue
                x, y = guard.get_layout_offsets()
                w, h = guard.get_layout().get_pixel_size()
                rect = (area.get_x() + x, area.get_y() + y, w, h)
            else:
                rect = (area.get_x(), area.get_y(), area.get_width(), area.get_height())
            bounds.append((rect[0] * self.paint_field.WIDTH / width,
                           rect[1] * self.paint_field.HEIGHT / height,
                           rect[2] * self.paint_field.WIDTH / width,
                           rect[3] * self.paint_field.HEIGHT / height))
        return tuple(bounds)

    def set_paint(self, enabled):
        enabled = bool(enabled and self.paint_field)
        if self.paint_enabled == enabled:
            return
        self.paint_enabled = enabled
        if not enabled:
            self.paint_field.reset()
        self.update_motion()
        self.queue_draw()

    def set_scene(self, scene, *, preview=False):
        if self.scene != scene:
            self.scene = scene
            self.attack_name = next_scene_attack() if scene == "exams" else None
            self.attack_caption = None
            self.ambient_until = 0
            self.ambient_frame = None
            if preview:
                self.mark_activity()
            self.queue_draw()

    def set_exam_progress(self, passed, total, *, started=False):
        progress = (passed, total, started)
        if progress != self.exam_progress:
            self.exam_progress = progress
            self.queue_draw()

    def paint_stroke(self, kind="ink"):
        if not self.paint_enabled or not self.motion_focus():
            return
        self.paint_field.set_light(self.light)
        # Paint is individually opt-in. The desktop's broad GTK animation
        # switch is disabled on many installations and made all marks pop in
        # fully formed, despite the user explicitly enabling this effect.
        if self.paint_field.stroke(GLib.get_monotonic_time(), kind=kind,
                                   protected=self.paint_bounds((*self.paint_guards, *self.paint_avoid))):
            self.ensure_frame()
            self.queue_draw()

    def pause_paint(self, paused):
        if paused != self.paused:
            self.paused = paused
            self.update_motion()
            self.queue_draw()

    def bind_motion(self, *_):
        root = self.get_root()
        if isinstance(root, Gtk.Window):
            settings = self.get_settings()
            self.motion_handlers = ((root, root.connect("notify::is-active", self.update_motion)),
                                    (settings, settings.connect("notify::gtk-enable-animations", self.update_motion)))
        self.update_motion()

    def unbind_motion(self, *_):
        for owner, handler in self.motion_handlers:
            owner.disconnect(handler)
        self.motion_handlers = ()
        self.reset()

    def motion_focus(self):
        root = self.get_root()
        return (not self.paused and self.get_mapped()
                and isinstance(root, Gtk.Window) and root.is_active())

    def update_motion(self, *_):
        focused = self.motion_focus()
        if self.paint_enabled:
            self.paint_field.set_paused(not focused, GLib.get_monotonic_time())
        if not focused:
            self.events.clear()
        ambient = self.refresh_ambient_frame()
        if focused and (ambient or self.events or self.paint_enabled and self.paint_field.active):
            self.ensure_frame()
        elif self.tick_id:
            self.remove_tick_callback(self.tick_id)
            self.tick_id = 0
        self.queue_draw()

    def ensure_frame(self):
        if not self.tick_id:
            self.tick_id = self.add_tick_callback(self.animate)

    def mark_activity(self):
        if self.scene or self.desk:
            self.ambient_until = GLib.get_monotonic_time() + self.MOTION_US
            if self.refresh_ambient_frame():
                self.ensure_frame()

    def stop_scene_motion(self):
        self.ambient_until = 0
        self.update_motion()

    def reset(self):
        if self.tick_id:
            self.remove_tick_callback(self.tick_id)
            self.tick_id = 0
        self.events.clear()
        if self.paint_field:
            self.paint_field.reset()
        self.pending_error = False
        self.sample = None
        self.ambient_frame = None
        self.ambient_until = 0
        self.paused = False
        self.desk_reference = None
        self.desk_caption = None
        self.enabled = False
        self.queue_draw()

    def observe(self, done, errors, fraction=0, level=0, *, enabled=True, light=False, command=False, true_type=False, pending=False):
        first_error = true_type and pending and not self.pending_error
        self.true_type, self.pending_error = true_type, pending
        phase = arcade_phase(fraction)
        if (phase, light, enabled) != (self.tone, self.light, self.enabled):
            self.tone, self.light, self.enabled = phase, light, enabled
            self.queue_draw()
        moving = self.get_settings().get_property("gtk-enable-animations")
        previous = self.sample
        self.sample = (done, errors, phase)
        if self.desk:
            if self.desk_reference is None:
                self.desk_reference = next_desk_reference()
                self.queue_draw()
        if not enabled or previous and (done < previous[0] or errors < previous[1]):
            self.events.clear()
            self.queue_draw()
            return
        if not previous or (done, errors) == previous[:2]:
            return
        if errors > previous[1]:
            if true_type:
                if not first_error:
                    return
                self.events.clear()
                kind = "alarm"
            else:
                kind = "miss"
        elif done > previous[0]:
            if phase != previous[2] or done // 12 != previous[0] // 12:
                kind = "milestone"
            else:
                kind = "command" if command else "hit"
        else:
            return
        now = GLib.get_monotonic_time()
        duration = 1800 if kind == "alarm" else (460 if kind == "milestone" else 330 if kind in ("miss", "command") else 220) if moving else 150
        self.events.append((kind, self.tone, done + errors, now, duration * 1000, moving))
        self.ensure_frame()
        self.queue_draw()

    def animate(self, _widget, _clock):
        now = GLib.get_monotonic_time()
        had_events = bool(self.events)
        had_paint = self.paint_enabled and self.paint_field.active and self.paint_field.paused_at is None
        self.events = deque((event for event in self.events if event[3] + event[4] > now), maxlen=7)
        if had_paint:
            self.paint_field.settle(now)
        painting = (self.paint_enabled and self.paint_field.active and self.paint_field.paused_at is None)
        if had_events or had_paint:
            self.queue_draw()
        if not self.refresh_ambient_frame() and not self.events and not painting:
            self.tick_id = 0
            return GLib.SOURCE_REMOVE
        return GLib.SOURCE_CONTINUE

    def refresh_ambient_frame(self):
        now = GLib.get_monotonic_time()
        animate = (now < self.ambient_until and self.motion_focus()
                   and self.get_settings().get_property("gtk-enable-animations"))
        # The exam glow changes slowly; ten distinct frames per second are
        # sufficient and do not rebuild the cached landscape.
        if animate and self.scene in ("typing-exams", "typing-exam-active"):
            frame = (now // 100_000 % 60) * 2
        else:
            frame = (now // 50_000) % 120 if animate else None
        if frame != self.ambient_frame:
            self.ambient_frame = frame
            self.queue_draw()
        return frame is not None

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        if width < 24 or height < 14:
            return
        tones = ((TRUE_TYPE_COLORS, TRUE_TYPE_DAY_COLORS) if self.true_type else
                 (TYPING_COLORS, TYPING_DAY_COLORS) if self.desk else self.TONES)[int(self.light)]
        bounds = Graphene.Rect().init(0, 0, width, height)
        has_typing_canvas = self.sample and self.desk
        if has_typing_canvas:
            background = LIGHT_DESK_BACKGROUND if self.light else "#000000"
            snapshot.append_color(rgba(background), bounds)
        scene_drawn = self.scene and self.draw_lesson_scene(snapshot, width, height)
        if has_typing_canvas and not scene_drawn:
            self.draw_desk(snapshot, width, height)
        if self.paint_enabled and self.paint_field.serial:
            self.draw_paint(snapshot, bounds)
        if self.enabled and not self.bezel:
            snapshot.push_opacity(.065)
            snapshot.append_texture(halo(tones[self.tone]), Graphene.Rect().init(0, height * .37, width, height * .85))
            snapshot.pop()
        now = GLib.get_monotonic_time()
        motion_allowed = Gtk.Settings.get_default().get_property("gtk-enable-animations")
        for kind, tone, serial, start, duration, moving in self.events:
            progress = min(1.0, (now - start) / duration) if moving and motion_allowed else 0.0
            if kind == "alarm":
                # One broad breathing pulse; both its onset and fade have zero velocity.
                envelope = math.sin(math.pi * progress) ** 2 if motion_allowed else .18
                radius = min(width * .62, height * .92)
                snapshot.push_opacity((.78 if self.light else .94) * envelope)
                snapshot.append_texture(halo("#f02053" if self.light else "#ff2449"),
                                        Graphene.Rect().init(width / 2 - radius, height * .5 - radius * .68,
                                                             radius * 2, radius * 1.36))
                snapshot.pop()
                continue
            ink_hex = ("#b62d50" if self.light else "#ff636e") if kind == "miss" else tones[tone]
            sparks = tones if self.light and kind == "milestone" else (ink_hex,)
            if moving and motion_allowed:
                self.draw_edge_trails(snapshot, width, height, ink_hex, serial, progress, kind, sparks=sparks)
            if self.edges_only:
                continue
            cx, cy = width * .5, height * (.78 if not self.bezel else .54)
            radius = min(width * .36, 120 + progress * width * .22)
            intensity = .29 if self.light else .18
            snapshot.push_opacity((intensity if kind == "milestone" else intensity * .6) * (1 - progress))
            snapshot.append_texture(halo(ink_hex), Graphene.Rect().init(cx - radius, cy - radius * .26, radius * 2, radius * .52))
            snapshot.pop()
            count = 11 if kind == "milestone" else 7
            for index in range(count):
                ink = rgba(sparks[index % len(sparks)])
                ink.alpha = (.86 if self.light else .56) * (1 - progress)
                angle = math.pi * (.09 + .82 * index / (count - 1))
                spread = (23 + progress * (100 if kind == "milestone" else 62)) * (1 + .11 * ((index + serial) % 3))
                x = cx + math.cos(angle) * spread * 1.75
                y = cy - math.sin(angle) * spread * .42
                pixel_rect(snapshot, ink, x, y, 5 if self.light else 4, 3 if self.light else 2)

    def draw_paint(self, snapshot, bounds):
        field = self.paint_field
        field.set_light(self.light)
        brush = cairo.Context(field.frame)
        brush.set_operator(cairo.OPERATOR_CLEAR)
        brush.paint()
        brush.set_operator(cairo.OPERATOR_OVER)
        field.draw(brush, field.WIDTH, field.HEIGHT, GLib.get_monotonic_time(),
                   self.paint_bounds(self.paint_guards))
        field.frame.flush()
        pigment = Gdk.MemoryTexture.new(field.WIDTH, field.HEIGHT,
            Gdk.MemoryFormat.B8G8R8A8_PREMULTIPLIED, GLib.Bytes.new(bytes(field.frame.get_data())),
            field.frame.get_stride())
        snapshot.append_texture(pigment, bounds)

    def draw_edge_trails(self, snapshot, width, height, tint, serial, progress, kind, *, sparks=()):
        accent = kind == "milestone"
        count = 12 if accent else 7
        field = min(width * (.095 if self.edges_only else .25), 96 if self.edges_only else 240)
        speed = progress * (2 - progress)
        for side in range(2):
            origin_y = height * (.54 if self.edges_only else .38 + (serial * 7 + side * 3) % 13 / 42)
            for i in range(count):
                seed = (serial * 19 + i * 31 + side * 47) % 97
                angle = ((i + .5) / count - .5) * 2.5
                reach = (.18 + .78 * speed) * (.5 + seed / 190)
                dx, dy = math.cos(angle), math.sin(angle)
                x = 4 + field * reach * dx
                y = origin_y + dy * reach * min(field, height * .42)
                if side:
                    x, dx = width - x, -dx
                tail = 3 + (12 if accent else 7) * (1 - progress)
                plume = sparks[(i + side) % len(sparks)] if sparks else tint
                ink = rgba(plume if i % 4 else ("#393144" if self.light else "#d7d0de"))
                ink.alpha = (.86 if self.light else .68) * (1 - progress)
                stroke = (3 if self.light else 2) if i % 3 == 0 else (2 if self.light else 1)
                snapshot.save()
                snapshot.translate(Graphene.Point().init(x, y))
                snapshot.rotate(math.degrees(math.atan2(dy, dx)))
                snapshot.append_color(ink, Graphene.Rect().init(-tail, -stroke / 2, tail, stroke))
                snapshot.restore()
                if seed % 4 == 0:
                    snapshot.append_color(ink, Graphene.Rect().init(x - 3, y - stroke / 2, 6, stroke))
                    snapshot.append_color(ink, Graphene.Rect().init(x - stroke / 2, y - 3, stroke, 6))

    def draw_lesson_scene(self, snapshot, width, height):
        if self.scene in ("typing-exams", "typing-exam-active"):
            self.draw_exam_horizon(snapshot, width, height)
            if self.ambient_frame is not None:
                self.draw_exam_motion(snapshot, width, height)
            return True
        draw_height = round(self.SCENE_REFERENCE_HEIGHT * min(width / 1280, height / 660))
        draw_width = round(draw_height * SCENE_SPRITE_WIDTH / SCENE_ATLAS_HEIGHT)
        density = self.get_scale_factor()
        sprites = scaled_lesson_sprites(self.scene, draw_width * density, draw_height * density)
        if not sprites:
            return False
        top = height - draw_height
        origins = (0, width - draw_width)
        for sprite, left in zip(sprites, origins):
            snapshot.append_texture(sprite, Graphene.Rect().init(left, top, draw_width, draw_height))
        scale = draw_height / SCENE_ATLAS_HEIGHT
        if self.attack_name:
            self.draw_attack_caption(snapshot, top, scale)
        if self.desk_reference:
            self.draw_scene_caption(snapshot, width, height)
        if self.ambient_frame is not None:
            self.draw_scene_motion(snapshot, top, scale, origins)
        return True

    def draw_exam_horizon(self, snapshot, width, height):
        # A shallow transparent landscape leaves the exercises and cards unobstructed.
        h = min(height * .24, max(55, 145 * min(width / 1280, height / 660)))
        top = height - h
        key = (width, round(h), self.scene, self.exam_progress)
        if self.exam_horizon_cache and self.exam_horizon_cache[0] == key:
            snapshot.append_texture(self.exam_horizon_cache[1], Graphene.Rect().init(0, top, width, h))
            return
        surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, width, max(1, round(h)))
        ctx = cairo.Context(surface)
        ctx.scale(width, round(h))
        passed, total, started = self.exam_progress
        epilogue = total and passed == total and not started
        dawn = (passed + (.4 if started and passed == 0 else 0) + (.8 if epilogue else 0)) / (total + .8)
        light = self.scene == "typing-exam-active"

        def mix(a, b):
            return tuple(x + (y - x) * dawn for x, y in zip(a, b))
        def fill(color, alpha):
            ctx.set_source_rgba(*color, alpha)
        def shape(points, color, alpha):
            fill(color, alpha)
            ctx.move_to(*points[0])
            for point in points[1:]: ctx.line_to(*point)
            ctx.close_path(); ctx.fill()

        sky = cairo.LinearGradient(0, 0, 0, 1)
        glow = mix((.48,.37,.58), (.99,.62,.48)) if not light else mix((.70,.57,.72), (.99,.69,.52))
        sky.add_color_stop_rgba(0, *glow, 0)
        sky.add_color_stop_rgba(.55, *glow, .12 if not light else .15)
        sky.add_color_stop_rgba(.82, *glow, .23 if not light else .24)
        sky.add_color_stop_rgba(1, *glow, .07)
        ctx.rectangle(0, 0, 1, 1); ctx.set_source(sky); ctx.fill()

        # Long, irregular silhouettes, with gentle slopes and broken rocky ridges.
        distant = mix((.40,.38,.53), (.65,.47,.54)) if not light else mix((.47,.47,.58), (.64,.48,.54))
        shape([(0,.71),(.045,.65),(.08,.57),(.105,.55),(.12,.58),(.15,.55),(.18,.61),
               (.205,.57),(.235,.47),(.255,.43),(.27,.44),(.29,.50),(.315,.52),(.34,.61),
               (.37,.58),(.405,.50),(.425,.51),(.46,.59),(.49,.61),(.54,.70),(1,.73),(1,1),(0,1)], distant, .36 if not light else .34)
        mid = mix((.30,.31,.43), (.50,.37,.42)) if not light else mix((.40,.45,.53), (.53,.44,.47))
        shape([(0,.84),(.06,.79),(.11,.77),(.15,.79),(.19,.76),(.23,.78),(.27,.72),
               (.31,.69),(.34,.73),(.39,.75),(.43,.71),(.47,.73),(.51,.70),(.55,.74),
               (.60,.78),(.66,.80),(.72,.79),(1,.81),(1,1),(0,1)], mid, .32 if not light else .28)
        water = mix((.29,.34,.45), (.59,.42,.43)) if not light else mix((.46,.53,.60), (.66,.53,.52))
        fill(water, .21 if not light else .22); ctx.rectangle(0,.79,1,.21); ctx.fill()
        # A low, diffuse wash leads the eye from the lighthouse over the water.
        beam = cairo.LinearGradient(.59,.87,.86,.87)
        beam.add_color_stop_rgba(0, 1,.76,.53,0)
        beam.add_color_stop_rgba(1, 1,.76,.53,.14 if not light else .12)
        ctx.move_to(.58,.87); ctx.line_to(.865,.755); ctx.line_to(.865,.80); ctx.line_to(.58,.94)
        ctx.close_path(); ctx.set_source(beam); ctx.fill()
        coast = mix((.22,.23,.33), (.39,.29,.35)) if not light else mix((.35,.41,.49), (.47,.38,.41))
        shape([(.58,1),(.60,.975),(.63,.94),(.66,.91),(.69,.91),(.71,.89),(.74,.90),(.77,.88),(.79,.89),
               (.81,.86),(.825,.85),(.84,.80),(.85,.805),(.86,.78),(.875,.79),(.89,.81),
               (.91,.80),(.93,.82),(.95,.79),(.97,.80),(1,.77),(1,1),(.58,1)], coast, .72 if not light else .57)
        foreground = mix((.17,.19,.27), (.31,.23,.29)) if not light else mix((.30,.36,.44), (.40,.32,.36))
        shape([(.76,1),(.79,.97),(.81,.98),(.83,.94),(.85,.95),(.87,.91),(.89,.92),
               (.91,.89),(.94,.91),(.96,.88),(.98,.89),(1,.87),(1,1)], foreground, .52 if not light else .40)

        moonx, moony = .72, .29 + .13 * dawn
        moon = mix((.86,.85,.93),(1,.79,.64)) if not light else mix((.55,.50,.65),(.78,.51,.47))
        fill(moon, .82 if not light else .55)
        ctx.save(); ctx.translate(moonx,moony); ctx.scale(1 / width, 1 / h)
        ctx.arc(0,0,max(3.5,min(7,h*.052)),0,math.tau); ctx.fill(); ctx.restore()
        reflection = mix((.75,.74,.85),(.98,.72,.56)) if not light else mix((.48,.50,.62),(.72,.52,.49))
        fill(reflection, .38 if not light else .36)
        for x,y,w in ((.706,.82,.028),(.713,.855,.020),(.702,.885,.027),(.715,.915,.017),(.703,.95,.029),(.718,.975,.012)):
            ctx.rectangle(x,y,w,.006); ctx.fill()
        fill((.99,.75,.53) if not light else (.72,.43,.33), .26 if not light else .25)
        for x,y,w in ((.78,.845,.035),(.745,.88,.025),(.77,.918,.038)):
            ctx.rectangle(x,y,w,.005); ctx.fill()

        # A soft halo keeps the lantern luminous without adding visual noise.
        ctx.save(); ctx.translate(.867,.51); ctx.scale(.035,.20)
        lantern_glow = cairo.RadialGradient(0,0,0,0,0,1)
        lantern_glow.add_color_stop_rgba(0, 1,.73,.43, .22 if not light else .15)
        lantern_glow.add_color_stop_rgba(1, 1,.73,.43, 0)
        ctx.set_source(lantern_glow); ctx.arc(0,0,1,0,math.tau); ctx.fill(); ctx.restore()
        # A compact lighthouse: masonry, shadow side, gallery, lantern and roof.
        tower = mix((.78,.76,.78),(.94,.81,.70)) if not light else mix((.61,.58,.64),(.73,.60,.57))
        shape([(.860,.80),(.863,.55),(.871,.55),(.875,.80)], tower, .96 if not light else .85)
        shape([(.870,.56),(.871,.56),(.875,.80),(.871,.80)], foreground, .25)
        fill(foreground, .72); ctx.rectangle(.859,.535,.017,.018); ctx.fill()
        fill(tower, .92); ctx.rectangle(.862,.485,.011,.050); ctx.fill()
        fill((1,.76,.43), .94); ctx.rectangle(.864,.493,.007,.031); ctx.fill()
        shape([(.859,.485),(.8675,.448),(.876,.485)], foreground, .88)
        fill(foreground, .75); ctx.rectangle(.8635,.655,.003,.035); ctx.fill()
        image = texture(surface)
        self.exam_horizon_cache = key, image
        snapshot.append_texture(image, Graphene.Rect().init(0, top, width, h))

    def draw_exam_motion(self, snapshot, width, height):
        """Animate only a small lantern glow and water glints over the cached horizon."""
        h = min(height * .24, max(55, 145 * min(width / 1280, height / 660)))
        top = height - h
        phase = self.ambient_frame * math.tau / 120
        pulse = .5 + .5 * math.sin(phase)
        light = self.scene == "typing-exam-active"
        snapshot.push_opacity((.10 if light else .15) + (.10 if light else .14) * pulse)
        snapshot.append_texture(halo("#cf8057" if light else "#ffc28a"),
                                Graphene.Rect().init(width * .827, top + h * .30, width * .08, h * .42))
        snapshot.pop()
        ink = exam_motion_ink(light)
        snapshot.push_opacity((.14 if light else .19) + (.14 if light else .18) * pulse)
        for x, y, w in ((.782, .846, .027), (.752, .882, .018), (.777, .920, .028)):
            snapshot.append_color(ink, Graphene.Rect().init(width * x, top + h * y,
                                                           width * w, max(.7, h * .007)))
        snapshot.pop()

    def draw_attack_caption(self, snapshot, top, scale):
        size = min(12, max(7, round(scale * 20)))
        if self.attack_caption is None or self.attack_caption[0] != size:
            label = self.create_pango_layout(self.attack_name)
            font = Pango.FontDescription.from_string("Pixelify Sans Bold")
            font.set_absolute_size(size * Pango.SCALE)
            label.set_font_description(font)
            self.attack_caption = size, label, label.get_pixel_extents()[0]
        _, label, ink = self.attack_caption
        snapshot.save()
        snapshot.translate(Graphene.Point().init(149 * scale - ink.x - ink.width / 2,
                                                  top + 110 * scale - ink.y - ink.height / 2))
        snapshot.append_layout(label, rgba("#d0ef9d"))
        snapshot.restore()

    def draw_scene_motion(self, snapshot, top, scale, origins):
        phase = self.ambient_frame * math.tau / 120
        for side, x, y, width, height, tint in SCENE_LIGHTS[self.scene]:
            pulse = .5 + .5 * math.sin(phase * 2 + side * 1.7)
            snapshot.push_opacity(.12 + .47 * pulse)
            snapshot.append_texture(halo(tint), Graphene.Rect().init(
                origins[side] + (x - width / 2) * scale, top + (y - height / 2) * scale,
                width * scale, height * scale))
            snapshot.pop()
        if self.scene == "exams":
            scan = rgba("#9ede7a")
            scan.alpha = .19
            pixel_rect(snapshot, scan, 62 * scale, top + (64 + self.ambient_frame % 56) * scale,
                       172 * scale, max(1, scale * 2))
        if self.scene == "exam-active":
            area = Graphene.Rect().init(origins[1] + 290 * scale, top + 103 * scale, 94 * scale, 61 * scale)
            snapshot.append_texture(tea_steam(self.ambient_frame // 3 % 20), area)

    def draw_scene_caption(self, snapshot, width, height):
        key = ("scene", self.desk_reference)
        if self.desk_caption is None or self.desk_caption[0] != key:
            label = self.create_pango_layout(self.desk_reference)
            font = Pango.FontDescription.from_string("DejaVu Sans Mono Bold 8")
            label.set_font_description(font)
            self.desk_caption = key, label, label.get_pixel_extents()[0]
        _, label, ink = self.desk_caption
        left, top = (width - ink.width) / 2, height - ink.height - 11
        pixel_rect(snapshot, rgba("#424046" if self.light else "#1b1423"), left - 7, top - 4,
                   ink.width + 14, ink.height + 8)
        snapshot.save()
        snapshot.translate(Graphene.Point().init(left - ink.x, top - ink.y))
        snapshot.append_layout(label, rgba("#fff5d8" if self.light else "#e1edff"))
        snapshot.restore()

    def draw_desk(self, snapshot, width, height):
        prefix = "lesson-day-" if self.light else "lesson-desk-"
        left, rail, right = (arcade_icon(prefix + name) for name in ("left", "rail", "right"))
        if not (left and rail and right):
            return
        scale = min(width / (left.get_width() + rail.get_width() + right.get_width()), height / 660)
        lw, rw = left.get_width() * scale, right.get_width() * scale
        def place(sprite, x, w):
            h = sprite.get_height() * scale
            snapshot.append_texture(sprite, Graphene.Rect().init(x, height - h, w, h))
        place(left, 0, lw)
        place(rail, lw, width - lw - rw)
        place(right, width - rw, rw)
        left_y = height - left.get_height() * scale
        self.draw_desk_caption(snapshot, left_y, scale)
        if self.ambient_frame is None:
            return
        # Isolate the small sky details so the horizon and buildings stay still.
        phase = self.ambient_frame * math.tau / 120
        for sprite, origin, x, y, w, h, dx, dy in (
                (left, 0, 221, 12, 32, 45, 2.2 * (1 - math.cos(phase)), 0),
                (right, width - rw, 133, 0, 34, 36, 1.7 * math.sin(phase), -2.4 * (1 - math.cos(phase)))):
            base_y = height - sprite.get_height() * scale
            clip = Graphene.Rect().init(origin + (x - 1) * scale, base_y + (y - 1) * scale, (w + 8) * scale, (h + 2) * scale)
            snapshot.append_color(rgba(LIGHT_DESK_BACKGROUND if self.light else "#000000"), clip)
            snapshot.push_clip(clip)
            snapshot.append_texture(sprite, Graphene.Rect().init(origin + dx * scale, base_y + dy * scale,
                                                                  sprite.get_width() * scale, sprite.get_height() * scale))
            snapshot.pop()
        self.draw_desk_motion(snapshot, width - rw, left_y, height - right.get_height() * scale, scale, phase)

    def draw_desk_caption(self, snapshot, top, scale):
        x, y, w, h = (31, 72, 64, 13) if self.light else (58, 26, 63, 29)
        area = Graphene.Rect().init(x * scale, top + y * scale, w * scale, h * scale)
        snapshot.append_color(rgba("#455e65" if self.light else "#0a0b15"), area)
        key = (self.desk_reference, round(scale, 4), self.light)
        if self.desk_caption is None or self.desk_caption[0] != key:
            label = self.create_pango_layout(self.desk_reference or "")
            font = Pango.FontDescription.from_string("DejaVu Sans Mono Bold")
            size = (11.5 if self.light else 13) * scale * Pango.SCALE
            font.set_absolute_size(size)
            label.set_font_description(font)
            ink, _ = label.get_pixel_extents()
            if ink.width > 58 * scale:
                font.set_absolute_size(size * (58 * scale / ink.width))
                label.set_font_description(font)
                ink, _ = label.get_pixel_extents()
            self.desk_caption = key, label, ink
        _, label, ink = self.desk_caption
        snapshot.push_clip(area)
        snapshot.save()
        snapshot.translate(Graphene.Point().init(
            (x + w / 2) * scale - ink.x - ink.width / 2,
            top + (y + h / 2) * scale - ink.y - ink.height / 2))
        snapshot.append_layout(label, rgba("#fff5d8" if self.light else "#e1edff"))
        snapshot.restore()
        snapshot.pop()

    def draw_desk_motion(self, snapshot, right, left_y, right_y, scale, phase):
        def detail(ink, opacity, x, y, w, h, base_x, base_y):
            tint = rgba(ink)
            tint.alpha = opacity
            snapshot.append_color(tint, Graphene.Rect().init(
                base_x + x * scale, base_y + y * scale, w * scale, h * scale))

        swell = .5 + .5 * math.sin(phase)
        pulse = .5 + .5 * math.sin(phase * 2)
        if self.light:
            # A turning lighthouse lamp, a wake below the paper boat, and a telescope glint.
            detail("#fff3be", .28 + .36 * swell, 214 + 7 * swell, 53, 7, 8, right, right_y)
            detail("#ecfbf8", .20 + .48 * pulse, 99 + 4 * swell, 111, 7 + 3 * pulse, 2, right, right_y)
            detail("#edfef6", .19 + .38 * swell, 119 - 4 * swell, 123, 9, 2, right, right_y)
            detail("#fff1bf", .16 + .58 * pulse, 182, 63, 4, 3, 0, left_y)
        else:
            # CRT cursor, activity lights on the hardware, and a leaf catching the light.
            detail("#83efdb", .15 + .53 * pulse, 62, 49, 6, 2, 0, left_y)
            detail("#c3fbff", .17 + .67 * swell, 66, 94, 3, 2, 0, left_y)
            detail("#eea5ff", .13 + .60 * (1 - swell), 73, 94, 3, 2, 0, left_y)
            detail("#c0ffe8", .10 + .40 * pulse, 273 - 3 * swell, 34, 4, 2, right, right_y)


def arcade_stage(content, *, bezel=False, desk=False, paint=False):
    effects = ArcadeFeedback(bezel=bezel, desk=desk, paint=paint)
    stage = Gtk.Overlay(child=effects)
    stage.add_overlay(content)
    stage.set_measure_overlay(content, True)
    return stage, effects


# Each tint matches the corresponding key zone in style.css.
FINGER_COLORS = ("#ffb5cd", "#ffd195", "#c8e995", "#9ce6dd", "#adccff",
                 "#c8e995", "#ffd195", "#ffb5cd", "#dcc3ff", "#dcc3ff")
HAND_FINGERS = {"left": (0, 1, 2, 3, 8), "right": (7, 6, 5, 4, 9)}
FINGERTIPS = ((11, 44), (37, 22), (64, 14), (92, 24), (123, 83))


@lru_cache(maxsize=80)
def hand_texture(chosen, side, light=False):
    canvas = cairo.ImageSurface(cairo.FORMAT_ARGB32, 408, 444)
    ctx = cairo.Context(canvas)
    ctx.scale(3, 3)
    ctx.set_antialias(cairo.ANTIALIAS_BEST)
    if side == "right":
        ctx.translate(136, 0)
        ctx.scale(-1, 1)
    ctx.set_line_join(cairo.LINE_JOIN_ROUND)
    ctx.set_line_cap(cairo.LINE_CAP_ROUND)
    ctx.move_to(32, 130)
    ctx.curve_to(32, 127, 34, 125, 38, 125)
    ctx.line_to(86, 125)
    ctx.curve_to(89, 125, 91, 128, 91, 130)
    ctx.line_to(89, 142)
    ctx.curve_to(89, 145, 87, 146, 84, 146)
    ctx.line_to(39, 146)
    ctx.curve_to(35, 146, 33, 144, 33, 141)
    ctx.close_path()
    color(ctx, "#a588d3")
    ctx.fill_preserve()
    color(ctx, "#ffffff" if light else "#564471")
    ctx.set_line_width(2)
    ctx.stroke()
    ctx.scale(1, .92)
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

    palm = cairo.LinearGradient(30, 65, 92, 145)
    palm.add_color_stop_rgb(0, .98, .97, 1)
    palm.add_color_stop_rgb(1, .82, .79, .93)
    ctx.set_source(palm)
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

    # Soft finger pads retain the zone colors even when no finger is selected.
    for x, y in FINGERTIPS:
        color(ctx, "#ffffff", .48)
        ctx.move_to(x - 3, y + 3)
        ctx.curve_to(x - 4, y, x - 3, y - 3, x, y - 4)
        ctx.set_line_width(2.4)
        ctx.stroke()
    ctx.save()
    if side == "right":
        ctx.translate(116, 0)
        ctx.scale(-1, 1)
    color(ctx, "#806aa2")
    ctx.set_line_width(2.5)
    for points in (((51, 101), (45, 106), (51, 111)),
                   ((61, 99), (55, 113)), ((65, 101), (71, 106), (65, 111))):
        ctx.move_to(*points[0])
        for point in points[1:]:
            ctx.line_to(*point)
        ctx.stroke()
    ctx.restore()
    ctx.reset_clip()
    ctx.append_path(silhouette)
    color(ctx, "#ffffff" if light else "#594b6e")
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
        self.theme_handler = 0
        self.set_valign(Gtk.Align.CENTER)
        self.highlight(())

    def do_root(self):
        Gtk.Widget.do_root(self)
        self.theme_handler = self.get_root().connect("notify::css-classes", lambda *_: self.queue_draw())

    def do_unroot(self):
        if self.theme_handler:
            self.get_root().disconnect(self.theme_handler)
            self.theme_handler = 0
        Gtk.Widget.do_unroot(self)

    def highlight(self, chosen):
        relevant = tuple(code for code in HAND_FINGERS[self.side] if code in chosen)
        if self.chosen == relevant:
            return
        self.chosen = relevant
        caption = "Левая рука" if self.side == "left" else "Правая рука"
        if relevant:
            caption += " · " + ", ".join(FINGERS[code] for code in relevant)
        self.update_property([Gtk.AccessibleProperty.LABEL], [caption])
        self.queue_draw()

    def do_snapshot(self, snapshot):
        w, h = self.get_width(), self.get_height()
        rect = Graphene.Rect()
        rect.init(0, 0, w, h)
        root = self.get_root()
        guide = self.get_parent()
        while guide and not guide.has_css_class("lesson-guide"):
            guide = guide.get_parent()
        light = bool(root and root.has_css_class("reference-light") and guide and guide.has_css_class("paint-outline"))
        snapshot.append_texture(hand_texture(self.chosen, self.side, light), rect)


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


class NavigationFlowView(Gtk.Widget):
    """A two-to-four-line editor. Only the engine moves the caret or inserts text."""

    # Physical QWERTY cap, movement, finger. Keep these labels even in a Russian lesson.
    MOTIONS = {"Left": ("J", "←", 4), "Down": ("K", "↓", 5), "Right": ("L", "→", 6),
               "Up": ("I", "↑", 5), "Home": ("U", "Home", 4), "End": ("O", "End", 6)}
    STAGES = ("Ориентация", "Границы строк", "Выделение и замена", "Имена и регистр", "Связный текст", "Экзамен")
    SELECTION_STAGES = ("Вправо", "Влево", "Границы строки", "По строкам", "Уточнение", "Без подсказок")
    FLASH_US = 240_000
    PURPLE, WHITE, SHIFT, MISS, GOOD = "#c5a5ff", "#faf8ff", "#ffb56d", "#ff687d", "#64e2b2"

    def __init__(self):
        super().__init__(accessible_role=Gtk.AccessibleRole.LABEL)
        self.set_hexpand(True)
        self.set_overflow(Gtk.Overflow.HIDDEN)
        self.tick_id = 0
        self.connect("unmap", lambda *_: self.stop_tick())
        self.connect("map", lambda *_: self.sync_tick())
        self.reset()

    def reset(self):
        self.stop_tick()
        self.frame = self.command = self.progress = None
        self.legacy_selection = self.selecting = False
        self.miss = self.mixup = self.animated = self.show_hints = False
        self.last_draw = self.accepted = 0
        self.layout_hint = ""
        self.layouts = {}

    def do_measure(self, orientation, for_size):
        return (300, 900, -1, -1) if orientation == Gtk.Orientation.HORIZONTAL else (148, 218, -1, -1)

    def stop_tick(self):
        if self.tick_id:
            self.remove_tick_callback(self.tick_id)
            self.tick_id = 0

    def sync_tick(self):
        if self.get_mapped() and self.animated and (self.accepted or self.command and not self.selecting):
            if not self.tick_id:
                self.tick_id = self.add_tick_callback(self.animate)
        else:
            self.stop_tick()

    def animate(self, widget, clock):
        now = GLib.get_monotonic_time()
        if now - self.last_draw >= 33_000:
            self.last_draw = now
            self.queue_draw()
        if now - self.accepted >= self.FLASH_US:
            self.accepted = 0
            if self.selecting or not self.command:
                self.tick_id = 0
                self.queue_draw()
                return GLib.SOURCE_REMOVE
        return GLib.SOURCE_CONTINUE

    def update(self, state, *, animated, show_keys, layout):
        frame = state.get("navigation")
        if not frame:
            self.animated = False
            self.stop_tick()
            return
        self.legacy_selection = state["mode"] == "NavigationSelection"
        self.selecting = state["expected"].startswith("Shift+")
        command = state["expected"].removeprefix("Shift+") if not frame["fragment"] else None
        retry = (state.get("errorPause") or {}).get("awaitingCorrect")
        mixup = not retry and state["navigationStats"]["lastMixup"]
        miss = not retry and (not state["correct"] or mixup)
        progress = (state["progressDone"], state["errors"], miss, mixup)
        hints = show_keys and frame["stage"] <= 4
        layout_hint = state["wantedLayout"] if not self.legacy_selection and layout != state["wantedLayout"] else ""
        # Polls, pause/resume and hint toggles must not restart the success flash.
        if (self.progress, self.frame, self.command, self.animated, self.show_hints, self.layout_hint) == (
                progress, frame, command, animated, hints, layout_hint):
            return
        if not animated or miss:
            self.accepted = 0
        elif self.progress and self.progress[0] < progress[0]:
            self.accepted = GLib.get_monotonic_time()
        self.miss, self.mixup = miss, mixup
        self.animated, self.show_hints, self.layout_hint = animated, hints, layout_hint
        self.progress, self.frame, self.command = progress, frame, command
        self.layouts.clear()
        lines, row, col = self.preview(frame)
        lines = list(lines)
        line = lines[row]
        lines[row] = line[:col] + "│" + frame["fragment"].replace(" ", "·") + line[col:]
        description = [self.stage_name(), " + ".join(self.caps())]
        if self.selecting:
            description.append(f'Начало выделения: строка {frame["anchorRow"] + 1}, позиция {frame["anchorColumn"] + 1}. '
                               f'Цель: строка {frame["targetRow"] + 1}, позиция {frame["targetColumn"] + 1}.')
        self.update_property([Gtk.AccessibleProperty.LABEL], ["\n".join([*description, *lines])])
        self.sync_tick()
        self.queue_draw()

    @staticmethod
    def preview(frame):
        if frame.get("replacing"):
            return frame["previewLines"], frame["insertRow"], frame["insertColumn"]
        return frame["lines"], frame["row"], frame["column"]

    def stage_name(self):
        stages = self.SELECTION_STAGES if self.legacy_selection else self.STAGES
        return stages[self.frame["stage"] - 1]

    def caps(self):
        if not self.show_hints:
            return ()
        if self.command:
            letter, symbol, _ = self.MOTIONS[self.command]
            if self.legacy_selection:
                return "Shift", symbol
            return ("Ctrl", "Shift", letter + " " + symbol) if self.selecting else ("Ctrl", letter + " " + symbol)
        head = self.frame["fragment"][0]
        return ("Shift", head) if head.isupper() else ()

    def layout(self, value, size, face="DejaVu Sans Mono"):
        key = (value, size, face)
        if key not in self.layouts:
            font = Pango.FontDescription.from_string(face)
            font.set_absolute_size(size * Pango.SCALE)
            layout = self.create_pango_layout(value)
            layout.set_font_description(font)
            self.layouts[key] = layout
        return self.layouts[key]

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        frame = self.frame
        if not frame or width <= 0 or height <= 0:
            return

        def rect(x, y, w, h, color, alpha=1, radius=0):
            ink = rgba(color)
            ink.alpha = alpha
            bounds = Graphene.Rect().init(x, y, w, h)
            if radius:
                clip = Gsk.RoundedRect()
                clip.init_from_rect(bounds, radius)
                snapshot.push_rounded_clip(clip)
            snapshot.append_color(ink, bounds)
            if radius:
                snapshot.pop()

        def draw(value, x, center, size, color, alpha=1, face="DejaVu Sans Mono"):
            if not value:
                return
            layout = self.layout(value, size, face)
            ink = rgba(color)
            ink.alpha = alpha
            snapshot.save()
            snapshot.translate(Graphene.Point().init(x, round(center - layout.get_pixel_size()[1] / 2)))
            snapshot.append_layout(layout, ink)
            snapshot.restore()

        lines, row, col = self.preview(frame)
        fragment = frame["fragment"].replace(" ", "·")
        shift = fragment and fragment[0].isupper()
        accent = self.PURPLE if self.command else self.SHIFT if shift else self.WHITE
        active = self.MISS if self.miss else accent
        now = GLib.get_monotonic_time()
        flash = max(0, 1 - (now - self.accepted) / self.FLASH_US) ** 2 if self.accepted else 0
        rect(0, 0, width, height, "#191621", radius=13)
        rect(9, 44, width - 18, 1, "#3b334e")
        if self.selecting and frame.get("sceneStart") and flash:
            # Confirm the previous selection without painting it over the new passage.
            rect(15, 40, width - 30, 4, self.PURPLE, .65 * flash, 2)
            flash = 0
        # Six notches show the current stage without adding an instruction line.
        for i in range(6):
            color = self.GOOD if i + 1 < frame["stage"] else self.PURPLE if i + 1 == frame["stage"] else "#49405e"
            rect(16 + i * 10, 19, 7, 6, color, radius=3)
        if width >= 700:
            draw(f'{frame["stage"]} / 6   {self.stage_name()}', 84, 22, 14, "#c6bbd6", face="Sans")
        if self.layout_hint:
            draw(self.layout_hint, width - 42, 22, 15, self.SHIFT)
        if self.mixup and width >= 520 and (not self.selecting or self.show_hints):
            draw("Нужен Shift" if self.selecting else "Shift ↔ Ctrl", width - 166, 22, 15, self.MISS, face="Sans Bold")
        elif self.miss:
            draw("×", width - 68, 22, 22, self.MISS)
        elif self.selecting and self.show_hints and width >= 740 and not self.layout_hint:
            draw("Выделите подчёркнутое", width - 201, 22, 14, self.PURPLE, face="Sans")
        caps = self.caps()
        if caps:
            size = 14 if width >= 420 else 11
            sizes = [20 if self.selecting and len(label) == 1 else size for label in caps]
            widths = [self.layout(label, sz, "Sans Bold").get_pixel_size()[0] + 16 for label, sz in zip(caps, sizes)]
            x = round((width - sum(widths) - 22 * (len(widths) - 1)) / 2)
            for i, (label, w) in enumerate(zip(caps, widths)):
                if i:
                    draw("+", x - 16, 22, 15, accent)
                tint = self.SHIFT if label == "Shift" else accent
                rect(x, 8, w, 28, tint, .16, 7)
                rect(x, 33, w, 3, tint, .65, 1.5)
                draw(label, x + 8, 21, sizes[i], tint, face="Sans Bold")
                x += w + 22

        origin = 54 if width >= 480 else 34
        row_height = min(58, (height - 56) / len(lines))
        top = 45 + (height - 45 - row_height * len(lines)) / 2
        # Use the actual monospace advance including font hinting, so neither the
        # end marker nor the suffix can be cut off at fractional display scales.
        longest = max(len(line) + (len(fragment) if i == row else 0) for i, line in enumerate(lines))
        size = min(28, int(row_height * .68))
        while True:
            cell = self.layout("M", size).get_size()[0] / Pango.SCALE
            if cell * longest <= width - origin - 18 or size <= 7:
                break
            size -= 1
        marker_height = min(row_height - 3, size * 1.34)
        if self.selecting:
            anchor = frame["anchorRow"], frame["anchorColumn"]
            target = frame["targetRow"], frame["targetColumn"]

        def span(i, end):
            # A half-cell after the last glyph represents the selected line break.
            (first, start), (last, stop) = sorted((anchor, end))
            if first <= i <= last:
                left = start if i == first else 0
                right = stop if i == last else len(lines[i]) + .5
                if right > left:
                    return origin + left * cell, (right - left) * cell
            return None

        for i, line in enumerate(lines):
            cy = top + row_height * (i + .5)
            if i == row:
                rect(8, cy - row_height / 2, width - 16, row_height, active, .085 + .06 * flash, 7)
            if self.selecting:
                if selected := span(i, (row, col)):
                    x, w = selected
                    rect(x, cy - marker_height / 2, w, marker_height, "#8b92ff", .46 + .27 * flash, 3)
                y = cy + marker_height / 2
                if goal := span(i, target):
                    x, w = goal
                    rect(x, y - 2, w, 2, self.PURPLE, radius=1)
                if i == target[0]:
                    rect(origin + target[1] * cell - 3, y - 4, 6, 6, self.PURPLE, radius=3)
            draw(str(i + 1), origin / 3, cy, min(15, size), active if i == row else "#8d839f")
            if row == i and fragment:
                x = origin + col * cell
                if frame.get("replacing"):
                    rect(x, cy - marker_height / 2, len(fragment) * cell, marker_height, "#8b92ff", .38, 3)
                draw(line[:col], origin, cy, size, self.WHITE)
                rect(x, cy - marker_height / 2, cell, marker_height, active, radius=3)
                draw(fragment[0], x, cy, size, "#171320")
                draw(fragment[1:], x + cell, cy, size, self.WHITE, .52)
                draw(line[col:], x + len(fragment) * cell, cy, size, self.WHITE)
            else:
                draw(line, origin, cy, size, self.WHITE, .94 if row == i or self.selecting else .76)
        if self.command and not self.selecting:
            x, cy = origin + frame["targetColumn"] * cell, top + (frame["targetRow"] + .5) * row_height
            pulse = .5 + .5 * math.sin(now / 185_000) if self.animated else .65
            rect(x - 6, cy - marker_height / 2, 12, marker_height, self.PURPLE, .15 + pulse * .24, 5)
            rect(x - 1.5, cy - marker_height / 2, 3, marker_height, self.PURPLE, .65 + .35 * pulse, 1.5)
            rect(x - 4, cy - marker_height / 2, 8, 3, self.PURPLE, radius=1.5)
        rect(origin + col * cell - 2, top + (row + .5) * row_height - marker_height / 2,
             2, marker_height, self.MISS if self.miss else self.WHITE)


class CodeRowLayout:
    """Map source columns to UTF-8 indices and to the actual Pango caret stops."""

    def __init__(self, layout, source):
        self.source = source
        self.layout = layout
        self.shown = source.expandtabs(4)
        layout.set_text(self.shown, -1)
        layout.set_single_paragraph_mode(True)
        self.attrs = Pango.AttrList()
        self.indices = None
        if not source.isascii() or "\t" in source:
            self.indices = [0]
            width = 0
            for char in source:
                cells = 4 - width % 4 if char == "\t" else 1
                width += cells
                self.indices.append(self.indices[-1] + (cells if char.isascii() else len(char.encode("utf-8"))))

    def byte(self, column):
        column = max(0, min(column, len(self.source)))
        return column if self.indices is None else self.indices[column]

    def color(self, first, last, shade):
        if last <= first:
            return
        rgb = tuple(int(shade[i:i + 2], 16) * 257 for i in (1, 3, 5))
        attr = Pango.attr_foreground_new(*rgb)
        attr.start_index, attr.end_index = self.byte(first), self.byte(last)
        if attr.end_index > attr.start_index:
            self.attrs.change(attr)

    def x(self, column):
        # Multiplying a rounded glyph width by the column accumulates a
        # displacement of several characters on a single long line.
        return self.layout.get_cursor_pos(self.byte(column))[0].x / Pango.SCALE


class CodePracticeView(Gtk.Widget):
    """Draw four fixed rows, with paint and movement confined to the terminal."""

    ACCENTS = ((186, 135, 233), (212, 133, 234), (241, 146, 199))
    SHELL_ACCENTS = ((122, 220, 193), (119, 222, 226), (177, 229, 255))
    ROW_COUNT = 4
    MOTION_US = 490_000
    PAIR_MOTION_US = 390_000
    COMPLETION_MOTION_US = 150_000
    SUGGESTION_LIMIT = 4
    PAIRED_TINT = "#b1ece2"
    PENDING = "#887d92"
    TARGET = "#503863"
    ERROR = "#ff8ba6"
    KEY_INK = "#211528"
    SYNTAX = {"comment": "#c0adca", "string": "#bfdbca", "number": "#e7b5a2",
              "function": "#ebd8ef", "operator": "#a7c7fc"}

    def __init__(self):
        super().__init__()
        self.guide_height = None
        self.add_css_class("code-viewport")
        self.set_hexpand(True)
        self.set_overflow(Gtk.Overflow.HIDDEN)
        self.connect("unmap", lambda widget: widget.settle())
        self.line = None
        self.rows = ()
        self.column = self.cursor_row = self.cursor_column = 0
        self.closing = ()
        self.highlights = ()
        self.indent = 0
        self.errors = ()
        self.correct = True
        self.blocked = False
        self.dedent = 0
        self.accent = self.progress_color(0)
        self.outgoing = ()
        self.tick_id = 0
        self.started_at = 0
        self.slide = 0
        self.slide_from = 0
        self.elapsed = 1
        self.particles = ()
        self.pair_tick_id = 0
        self.pair_trails = ()
        self.suggestions = ()
        self.suggestion_index = 0
        self.suggestion_prefix = ""
        self.wrong_completion = None
        self.completion_id = None
        self.completion_span = None
        self.completion_tick_id = 0

    def do_measure(self, orientation, _for_size):
        if orientation == Gtk.Orientation.HORIZONTAL:
            return 280, 1040, -1, -1
        if self.guide_height is not None:
            return self.guide_height, self.guide_height, -1, -1
        return 195, 295, -1, -1

    def set_guide_height(self, height):
        if self.guide_height != height:
            self.guide_height = height
            self.queue_resize()

    @classmethod
    def progress_color(cls, fraction, syntax=None):
        scale = max(0.0, min(1.0, fraction)) * 2
        index = 0 if scale <= 1 else 1
        amount = scale - index
        palette = cls.SHELL_ACCENTS if syntax == "shell" else cls.ACCENTS
        start, end = palette[index:index + 2]
        return "#" + "".join(f"{int(a + (b - a) * amount + .5):02x}" for a, b in zip(start, end))

    def reset(self):
        self.line = None
        self.completion_id = None
        self.settle()

    def settle(self):
        if self.tick_id:
            self.remove_tick_callback(self.tick_id)
            self.tick_id = 0
        self.outgoing = ()
        self.slide = 0
        self.elapsed = 1
        self.clear_pair_trails()
        self.clear_completion_flash()
        self.queue_draw()

    def clear_completion_flash(self):
        if self.completion_tick_id:
            self.remove_tick_callback(self.completion_tick_id)
            self.completion_tick_id = 0
            self.queue_draw()
        self.completion_span = None

    def clear_pair_trails(self):
        if self.pair_tick_id:
            self.remove_tick_callback(self.pair_tick_id)
            self.pair_tick_id = 0
        self.pair_trails = ()

    def update(self, code, *, accent, correct, typed_tail="", target_tail="", transition=False,
               moving=True, pair_motion=True, active=True, blocked=False):
        line = code["line"]
        rows = tuple(code["rows"][:self.ROW_COUNT])
        column = code["column"]
        highlights = tuple(tuple((span["start"], span["end"], span["kind"]) for span in row)
                           for row in code.get("highlights", ()))
        suggestions = tuple((option["name"], option["kind"]) for option in code.get("suggestions", ())) if active else ()
        wrong = code.get("wrongCompletion")
        hidden = code.get("hiddenPending", 0)
        if not pair_motion:
            self.clear_completion_flash()
        elif self.completion_span and (wrong or column < self.completion_span[1]):
            self.clear_completion_flash()
        values = (line, rows, column, code.get("cursorLine", 0), code.get("cursorColumn", column),
                  tuple(code.get("closing", ())), highlights, code.get("indent", 0), code.get("dedent", 0), accent, correct,
                  self.wrong_positions(typed_tail[hidden:], target_tail[hidden:]), suggestions,
                  code.get("suggestionIndex", 0), code.get("suggestionPrefix", ""), wrong, blocked)
        current = (self.line, self.rows, self.column, self.cursor_row, self.cursor_column,
                   self.closing, self.highlights, self.indent, self.dedent, self.accent, self.correct, self.errors,
                   self.suggestions, self.suggestion_index, self.suggestion_prefix, self.wrong_completion, self.blocked)
        if completion := code.get("completion"):
            if completion["id"] != self.completion_id:
                self.completion_id = completion["id"]
                if pair_motion and line == self.line and self.get_mapped():
                    self.clear_completion_flash()
                    start = completion["start"]
                    self.completion_span = (start, start + completion["length"], GLib.get_monotonic_time())
                    self.completion_tick_id = self.add_tick_callback(self.animate_completion)
                    self.queue_draw()
        if not moving and self.tick_id:
            self.remove_tick_callback(self.tick_id)
            self.tick_id = 0
            self.outgoing = ()
            self.slide, self.elapsed = 0, 1
            self.queue_draw()
        if self.pair_trails and (not pair_motion or line != self.line):
            self.clear_pair_trails()
            self.queue_draw()
        if values == current:
            return
        if pair_motion and code["assisted"] and line == self.line and rows and rows == self.rows and self.get_mapped():
            closing = values[5]
            self.pair_trails = tuple(trail for trail in self.pair_trails if trail[1] in closing)
            if column > self.column:
                start = GLib.get_monotonic_time()
                self.pair_trails += tuple((column - 1, position, start) for position in closing
                                          if position not in self.closing)
            if self.pair_trails and not self.pair_tick_id:
                self.pair_tick_id = self.add_tick_callback(self.animate_pairs)
        animate = moving and transition and self.line is not None and line == self.line + 1 and self.rows and self.get_mapped()
        if animate:
            self.outgoing = (self.rows[0], self.line, self.highlights[0] if self.highlights else (), accent)
            self.started_at = GLib.get_monotonic_time()
            self.slide = self.slide_from = min(1.7, self.slide + 1)
            self.elapsed = 0
            randomizer = random.Random(line)
            self.particles = tuple((randomizer.random() ** .65, randomizer.uniform(-14, 14),
                                    randomizer.uniform(-12, 104), randomizer.uniform(-26, 17),
                                    randomizer.choice((1.5, 2, 2.5, 3.2, 4.2, 5.2)),
                                    randomizer.choice((accent, accent, "#cf72ca", "#e992ac")))
                                   for _ in range(66))
            if not self.tick_id:
                self.tick_id = self.add_tick_callback(self.animate)
        elif line != self.line:
            self.settle()
        (self.line, self.rows, self.column, self.cursor_row, self.cursor_column,
         self.closing, self.highlights, self.indent, self.dedent, self.accent, self.correct, self.errors,
         self.suggestions, self.suggestion_index, self.suggestion_prefix, self.wrong_completion, self.blocked) = values
        current_row = rows[self.cursor_row] if self.cursor_row < len(rows) else ""
        next_key = current_row[self.cursor_column:self.cursor_column + 1]
        cue = {" ": "Пробел", "\t": "Tab", "": "Enter"}.get(next_key, next_key)
        if wrong:
            status = f"Вставлено «{wrong['text']}». Исправьте клавишей Backspace."
        elif blocked:
            status = "Исправьте ввод клавишей Backspace."
        elif suggestions:
            selected = suggestions[self.suggestion_index][0]
            status = f"Подсказки. Выбрано «{selected}». Tab — вставить. Стрелки вверх и вниз — выбрать."
        else:
            status = f"Следующая клавиша — {cue}."
        self.update_property([Gtk.AccessibleProperty.LABEL],
                             [f"Практика кода. Строка {line + self.cursor_row + 1}. {status}\n" + "\n".join(rows)])
        self.queue_draw()

    @staticmethod
    def wrong_positions(typed, target):
        # This viewport may show the next line while True Type still has
        # an error pending before the newline.
        row = column = 0
        errors = []
        for actual, expected in zip(typed, target):
            if actual != expected:
                errors.append((row, column))
            if expected == "\n":
                row += 1
                column = 0
            else:
                column += 1
        return tuple(errors)

    def animate(self, _widget, _clock):
        self.elapsed = min(1, (GLib.get_monotonic_time() - self.started_at) / self.MOTION_US)
        self.slide = self.slide_from * (1 - self.elapsed) ** 3
        self.queue_draw()
        if self.elapsed == 1:
            self.slide = 0
            self.elapsed = 1
            self.outgoing = ()
            self.tick_id = 0
            return GLib.SOURCE_REMOVE
        return GLib.SOURCE_CONTINUE

    def animate_pairs(self, _widget, _clock):
        now = GLib.get_monotonic_time()
        self.pair_trails = tuple(trail for trail in self.pair_trails if now - trail[2] < self.PAIR_MOTION_US)
        self.queue_draw()
        if not self.pair_trails:
            self.pair_tick_id = 0
            return GLib.SOURCE_REMOVE
        return GLib.SOURCE_CONTINUE

    def animate_completion(self, _widget, _clock):
        self.queue_draw()
        if GLib.get_monotonic_time() - self.completion_span[2] >= self.COMPLETION_MOTION_US:
            self.completion_span = None
            self.completion_tick_id = 0
            return GLib.SOURCE_REMOVE
        return GLib.SOURCE_CONTINUE

    def draw_pair_arcs(self, snapshot, row, start, y, row_height):
        now = GLib.get_monotonic_time()
        tint = rgba(self.PAIRED_TINT)
        for opener, closer, triggered in self.pair_trails:
            phase = max(0, min(1, (now - triggered) / self.PAIR_MOTION_US))
            tip = min(1, .08 + 1.65 * phase)
            fade = max(0, 1 - max(0, (phase - .57) / .43))
            left = start + (row.x(opener) + row.x(opener + 1)) / 2
            distance = start + (row.x(closer) + row.x(closer + 1)) / 2 - left
            rise = min(row_height * .29, 6 + distance * .13)
            resolution = 20
            snapshot.push_opacity(fade)
            for step in range(int(tip * resolution)):
                a, b = step / resolution, (step + 1) / resolution
                xa, xb = distance * a, distance * b
                ya, yb = -rise * math.sin(math.pi * a), -rise * math.sin(math.pi * b)
                snapshot.save()
                snapshot.translate(Graphene.Point().init(left + xa, y + ya))
                snapshot.rotate(math.degrees(math.atan2(yb - ya, xb - xa)))
                snapshot.push_opacity(max(.16, 1 - (tip - a) * 1.23))
                pixel_rect(snapshot, tint, 0, -1, math.hypot(xb - xa, yb - ya) + 1, 2)
                snapshot.pop()
                snapshot.restore()
            head = Graphene.Rect().init(left + distance * tip - 6, y - rise * math.sin(math.pi * tip) - 6, 12, 12)
            snapshot.append_texture(halo(self.PAIRED_TINT), head)
            snapshot.pop()

    @classmethod
    def suggestion_window(cls, row_y, row_height, height, stride, count, selected):
        """Return a slice and origin that leave the typing row uncovered."""
        below = int((height - row_y - row_height - 12) // stride)
        above = int((row_y - 12) // stride)
        size = min(cls.SUGGESTION_LIMIT, count, max(above, below))
        if size < 1:
            return 0, 0, 0
        start = max(0, selected - size + 1)
        y = row_y + row_height if below >= size else row_y - stride * size - 8
        return start, size, y

    def draw_suggestions(self, snapshot, draw_layout, caret_x, row_y, row_height, width, height):
        prefix = self.suggestion_prefix
        font = Pango.FontDescription.from_string("DejaVu Sans Mono 11")

        def label(value):
            layout = self.create_pango_layout(value)
            layout.set_font_description(font)
            return layout

        stride = max(24, label("Tab").get_pixel_size()[1] + 8)
        first, size, y = self.suggestion_window(row_y, row_height, height, stride,
                                                len(self.suggestions), self.suggestion_index)
        if not size:
            return
        options = self.suggestions[first:first + size]
        items = [label(name) for name, _ in options]
        menu_width = min(width - 16, max(174, max(item.get_pixel_size()[0] for item in items) + 71))
        menu_height = stride * len(items) + 8
        x = max(8, min(caret_x, width - menu_width - 8))
        bounds = Graphene.Rect().init(x, y, menu_width, menu_height)
        clip = Gsk.RoundedRect()
        clip.init_from_rect(bounds, 6)
        snapshot.push_rounded_clip(clip)
        pixel_rect(snapshot, rgba("#211827"), x, y, menu_width, menu_height)
        snapshot.append_border(clip, [1.] * 4, [rgba("#594267")] * 4)
        for i, (item, (name, kind)) in enumerate(zip(items, options)):
            top = y + 4 + i * stride
            selected = i + first == self.suggestion_index
            if selected:
                pixel_rect(snapshot, rgba("#3c2a49"), x + 4, top, menu_width - 8, stride)
            glyph = {"method": "ƒ", "function": "ƒ", "class": "◇", "module": "□",
                     "property": "·", "attribute": "·"}.get(kind, "·")
            icon = label(glyph)
            draw_layout(icon, x + 11, top + (stride - icon.get_pixel_size()[1]) / 2, self.accent)
            item.set_width(int(max(50, menu_width - (79 if selected else 36)) * Pango.SCALE))
            item.set_ellipsize(Pango.EllipsizeMode.END)
            if prefix and name.startswith(prefix):
                highlight = Pango.attr_weight_new(Pango.Weight.BOLD)
                highlight.start_index, highlight.end_index = 0, len(prefix.encode("utf-8"))
                attrs = Pango.AttrList()
                attrs.insert(highlight)
                item.set_attributes(attrs)
            draw_layout(item, x + 28, top + (stride - item.get_pixel_size()[1]) / 2,
                        "#faf3fb" if selected else "#c1b2c8")
            if selected:
                tab = label("Tab")
                tw, th = tab.get_pixel_size()
                cap_x, cap_y = x + menu_width - tw - 18, top + (stride - th) / 2
                pixel_rect(snapshot, rgba("#513a61"), cap_x - 5, cap_y - 1, tw + 10, th + 2)
                draw_layout(tab, cap_x, cap_y, "#f5e8fb")
        snapshot.pop()

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        if width <= 0 or height <= 0:
            return
        pad = min(8 if self.guide_height is not None else 28, width * .035)
        row_height = (height - 2 * pad) / self.ROW_COUNT
        if row_height <= 0:
            return
        font = Pango.FontDescription.from_string("DejaVu Sans Mono")
        font.set_absolute_size(min(36, max(17, min(width / 34, row_height * .61))) * Pango.SCALE)
        sample = self.create_pango_layout("M")
        sample.set_font_description(font)
        cell = sample.get_size()[0] / Pango.SCALE
        gutter = cell * max(3, len(str((self.line or 0) + self.ROW_COUNT)) + 1)
        start = pad + gutter
        available = width - start - pad
        caret_x = None
        outgoing_left = start

        def rectangle(x, y, w, h):
            return Graphene.Rect().init(x, y, w, h)

        def draw_layout(layout, x, y, ink):
            snapshot.save()
            snapshot.translate(Graphene.Point().init(x, y))
            snapshot.append_layout(layout, rgba(ink))
            snapshot.restore()

        def draw_key(key, x, y, key_width, key_height, shade):
            # One key occupies one actual character. The spacebar is drawn
            # from strokes so it also works with fonts missing U+2423.
            x, right = round(x), round(x + key_width)
            key_width = max(1, right - x)
            pixel_rect(snapshot, rgba(shade), x, y, key_width, key_height)
            if key == " ":
                ink = rgba(self.KEY_INK)
                stroke = max(1, round(key_width * .115))
                inset = max(1, round(key_width * .17))
                bottom = round(y + key_height * .63)
                depth = max(stroke * 2, round(key_height * .2))
                pixel_rect(snapshot, ink, x + inset, bottom - depth, stroke, depth)
                pixel_rect(snapshot, ink, x + inset, bottom - stroke, key_width - 2 * inset, stroke)
                pixel_rect(snapshot, ink, right - inset - stroke, bottom - depth, stroke, depth)
            else:
                icon = self.create_pango_layout("⇥" if key == "\t" else "↵")
                icon.set_font_description(font)
                iw, ih = icon.get_size()
                draw_layout(icon, x + (key_width - iw / Pango.SCALE) / 2,
                            y + (key_height - ih / Pango.SCALE) / 2, self.KEY_INK)

        def paint_row(source, index, y, hovered=False, completed=False):
            nonlocal caret_x, outgoing_left
            wrong = self.wrong_completion if index == 0 and not completed else None
            closing = self.closing if index == 0 and not completed else ()
            if wrong:
                source = source[:wrong["start"]] + wrong["text"] + source[wrong["end"]:]
                shift = len(wrong["text"]) - (wrong["end"] - wrong["start"])
                closing = tuple(position + shift if position >= wrong["end"] else position for position in closing)
            layout = self.create_pango_layout("")
            layout.set_font_description(font)
            row = CodeRowLayout(layout, source)
            typed = self.column if index == 0 else 0
            row.color(0, typed, "#f8f2f9")
            syntax = self.outgoing[2] if completed else self.highlights[index] if index < len(self.highlights) else ()
            for first, last, kind in syntax:
                ink = self.accent if kind == "keyword" else self.SYNTAX.get(kind)
                if ink:
                    row.color(first, last if completed else min(typed, last), ink)
            for position in closing:
                row.color(position, position + 1, self.PAIRED_TINT)
            if wrong:
                row.color(wrong["start"], wrong["start"] + len(wrong["text"]), self.ERROR)
            missed_keys = []
            if not completed:
                for row_index, column in self.errors:
                    if row_index == index:
                        raw = column + typed
                        if source[raw:raw + 1] in ("", " ", "\t"):
                            missed_keys.append(raw)
                        else:
                            row.color(raw, raw + 1, self.ERROR)
            target = hovered and not (wrong or self.blocked or self.cursor_column in closing)
            key = source[self.cursor_column:self.cursor_column + 1]
            special = key in ("", " ", "\t")
            if target and not special:
                row.color(self.cursor_column, self.cursor_column + 1, "#ffffff")
            layout.set_attributes(row.attrs)
            line_width, line_height = (v / Pango.SCALE for v in layout.get_size())
            vertical = y + (row_height - line_height) / 2
            key_height = max(4, min(row_height - 2, line_height - 2))
            top = y + (row_height - key_height) / 2
            # Follow the input line only. Preview rows must not pan back
            # and forth with the current line or start halfway through a word.
            left = start
            if hovered:
                at = row.x(self.cursor_column)
                left -= max(0, min(at + 4 * cell, line_width + cell) - available)
                caret_x = left + at
            elif completed:
                left -= max(0, line_width + cell - available)
                outgoing_left = left
            snapshot.push_clip(rectangle(start - 3, 0, max(0, available + 3), height))
            spaces = len(row.shown) - len(row.shown.lstrip(" "))
            for indent in range(4, spaces + 1, 4):
                guide_x = left + (indent - .5) * cell
                if guide_x < start:
                    continue
                if guide_x > width - pad:
                    break
                ink = "#655171" if index == 0 and indent <= self.indent else "#372d3e"
                pixel_rect(snapshot, rgba(ink), guide_x, y + 3, 1, row_height - 6)
            for position in closing:
                x, end = left + row.x(position), left + row.x(position + 1)
                pixel_rect(snapshot, rgba("#20372f"), x + 1, top, end - x - 2, key_height)
                pixel_rect(snapshot, rgba("#599e8e"), x + 2, top + key_height, end - x - 4, 1)
            if index == 0 and not completed and self.completion_span:
                first, end, began = self.completion_span
                opacity = max(0, 1 - (GLib.get_monotonic_time() - began) / self.COMPLETION_MOTION_US)
                snapshot.push_opacity(opacity * .65)
                pixel_rect(snapshot, rgba(self.accent), left + row.x(first), top,
                           row.x(end) - row.x(first), key_height)
                snapshot.pop()
            if target and not special:
                span = left + row.x(self.cursor_column + 1) - caret_x
                pixel_rect(snapshot, rgba(self.TARGET), caret_x, top, span, key_height)
            draw_layout(layout, left, vertical, "#f8f2f9" if completed else self.PENDING)
            for column in missed_keys:
                draw_key(source[column:column + 1], left + row.x(column), top, cell, key_height, self.ERROR)
            if hovered:
                tone = self.accent if self.correct and not self.blocked and not wrong else self.ERROR
                if target and special:
                    draw_key(key, caret_x, top, cell, key_height, tone)
                pixel_rect(snapshot, rgba(tone), caret_x - 1, top, 2, key_height)
                if self.pair_trails and index == 0:
                    self.draw_pair_arcs(snapshot, row, left, vertical + 3, row_height)
            snapshot.pop()
            number = (self.line or 0) + index + 1
            if completed:
                number = self.outgoing[1] + 1
            label = self.create_pango_layout(str(number))
            label.set_font_description(font)
            draw_layout(label, start - cell - label.get_pixel_size()[0], vertical,
                        self.accent if hovered else "#85798a")

        snapshot.push_clip(rectangle(0, 0, width, height))
        snapshot.append_color(rgba("#08080b"), rectangle(0, 0, width, height))
        snapshot.push_clip(rectangle(0, pad, width, height - 2 * pad))
        pixel_rect(snapshot, rgba("#332738"), start - cell * .46, pad + 2, 1, height - 2 * pad - 4)
        for index, value in enumerate(self.rows):
            y = pad + (index + self.slide) * row_height
            active_row = index == self.cursor_row
            if active_row:
                snapshot.append_color(rgba("#171019"), rectangle(0, y, width, row_height))
            paint_row(value, index, y, active_row)
        if self.outgoing and self.elapsed < .72:
            snapshot.push_opacity((1 - self.elapsed / .72) ** 2)
            old_y = pad + (self.slide - 1) * row_height
            paint_row(self.outgoing[0], -1, old_y, completed=True)
            snapshot.pop()
        snapshot.pop()
        if self.outgoing:
            progress = self.elapsed
            # Pigment stays near the opening line while the text moves into
            # place. Its drift follows the black panel's upper edge instead
            # of disappearing immediately with the moving glyph baseline.
            span = max(2 * cell, len(self.outgoing[0].expandtabs(4)) * cell)
            opacity = min(1, .58 + progress * 8) * (1 - progress) ** 1.15
            snapshot.push_clip(rectangle(0, 0, width, pad + row_height * .71))
            snapshot.push_opacity(opacity * .57)
            snapshot.append_texture(halo(self.outgoing[3]), rectangle(outgoing_left - 10, pad - row_height * .36,
                                                                      span * 1.12, row_height * .93))
            snapshot.pop()
            snapshot.push_opacity(opacity)
            for location, jitter, dx, dy, size, shade in self.particles:
                x = outgoing_left + span * location + dx * progress
                y = pad + row_height * .16 + jitter + dy * progress
                diameter = 2 * size * (.92 + progress * .49)
                snapshot.append_texture(halo(shade), rectangle(x, y, diameter, diameter))
                if size > 3:
                    pixel_rect(snapshot, rgba(shade), x + diameter * .42, y + diameter * .42, 2, 2)
            snapshot.pop()
            snapshot.pop()
        if self.suggestions and caret_x is not None and not (self.blocked or self.wrong_completion):
            self.draw_suggestions(snapshot, draw_layout, caret_x,
                                  pad + (self.cursor_row + self.slide) * row_height, row_height, width, height)
        snapshot.pop()


class PracticeLine(Gtk.Widget):
    """A clipped text stream with a fixed insertion point."""
    __gtype_name__ = "TouchTypingPracticeLine"
    WORD_GAP = "\u2003"
    TEXT_FONT = "DejaVu Sans Mono"

    def __init__(self):
        # A bare custom widget can be omitted from the GTK accessibility
        # tree even though update() supplies the next symbol as its label.
        super().__init__(accessible_role=Gtk.AccessibleRole.LABEL)
        self.set_size_request(320, 70)
        self.set_hexpand(True)
        self.before = ""
        self.after = ""
        self.correct = True
        self.command = ""
        self.command_keys = ()
        self.typed_tail = self.target_tail = ""
        self.blocked = False
        self.true_type = False
        self.waiting_first = False
        self.phase = 0
        self.placeholder = "Пробел или Enter — начать набор"

    def update(self, before, after, correct, command="", *, command_keys=(), typed_tail="", target_tail="", blocked=False, true_type=False, waiting_first=False):
        if self.true_type != true_type or self.waiting_first != waiting_first:
            self.true_type, self.waiting_first = true_type, waiting_first
            self.queue_draw()
        values = (before[-160:], after[:160], correct, command, tuple(command_keys), typed_tail, target_tail, blocked)
        current_values = (self.before, self.after, self.correct, self.command, self.command_keys, self.typed_tail,
                          self.target_tail, self.blocked)
        if values != current_values:
            (self.before, self.after, self.correct, self.command, self.command_keys,
             self.typed_tail, self.target_tail, self.blocked) = values
            current = self.target_tail[:1] if self.waiting_first and self.typed_tail else self.after[:1]
            if blocked:
                label = "Исправьте ошибку клавишей Backspace"
            elif command:
                spoken = " + ".join(shortcut_cap_labels(key)[1] for key in self.command_keys)
                label = "Сочетание: " + (spoken or command.strip("⟦⟧"))
            elif current == " ":
                label = "Следующая клавиша — пробел"
            else:
                label = "Следующий символ — " + self.printable(current)
            if typed_tail:
                mistakes = [f"{self.printable(actual)!r} вместо {self.printable(expected)!r}"
                            for actual, expected in zip(typed_tail, target_tail) if actual != expected]
                if mistakes:
                    label += ". Ошибки: " + ", ".join(mistakes)
            self.update_property([Gtk.AccessibleProperty.LABEL], [label])
            self.queue_draw()

    @staticmethod
    def printable(value):
        return value.replace("\n", "↵").replace("\t", "⇥")

    def snapshot_command(self, snapshot, pivot, width, height, font, draw, light):
        before = self.layout(self.printable(self.before).replace(" ", self.WORD_GAP), font)
        w, h = before.get_pixel_size()
        draw(before, pivot - w - 4, (height - h) / 2, "#58486b" if light else "#e2dce9")
        command_font = font.copy()
        command_font.set_absolute_size(22 * Pango.SCALE)
        tokens = [shortcut_cap_labels(key) for key in self.command_keys]
        labels = [self.layout(token[0], command_font) for token in tokens]
        plus = self.layout("+", command_font)
        separator = plus.get_pixel_size()[0] + 8
        sizes = [max(35, label.get_pixel_size()[0] + 18) for label in labels]
        total = sum(sizes) + separator * (len(sizes) - 1)
        scale = min(1., (width - pivot - 6) / max(total, 1))
        ink = "#191728"
        border = rgba("#e84d76" if not self.correct else "#463b59")
        colors = {"left": "#8ed4ff", "right": "#ffc580", "neutral": "#ded5f5"}
        snapshot.save()
        snapshot.translate(Graphene.Point().init(pivot, (height - 43 * scale) / 2))
        snapshot.scale(scale, scale)
        x = 0
        for i, ((_, _, side), label, cap_width) in enumerate(zip(tokens, labels, sizes)):
            if i:
                w, h = plus.get_pixel_size()
                draw(plus, x + (separator - w) / 2, (38 - h) / 2, "#584768" if light else "#fff")
                x += separator
            pixel_rect(snapshot, border, x, 0, cap_width, 42)
            pixel_rect(snapshot, rgba(colors[side]), x + 2, 2, cap_width - 4, 35)
            if side != "neutral":
                pixel_rect(snapshot, rgba(ink), x + (4 if side == "left" else cap_width - 11), 4, 7, 3)
            w, h = label.get_pixel_size()
            draw(label, x + (cap_width - w) / 2, (38 - h) / 2, ink)
            x += cap_width
        snapshot.restore()
        tail = self.printable(self.after[len(self.command):]).replace(" ", self.WORD_GAP)
        following = self.layout(tail, font)
        draw(following, pivot + total * scale + 7, (height - following.get_pixel_size()[1]) / 2,
             "#2c2042" if light else "#fff")

    def layout(self, value, font):
        layout = self.create_pango_layout(value)
        layout.set_font_description(font)
        layout.set_single_paragraph_mode(True)
        return layout

    @staticmethod
    def visible_run(layout, origin, width):
        """Keep complete glyph cells at both edges of the one-line tape."""
        edges = [4, width - 4]
        for side, edge in enumerate(edges):
            inside, index, _ = layout.xy_to_index(round((edge - origin) * Pango.SCALE), 0)
            if inside:
                cell = layout.index_to_pos(index)
                start = origin + cell.x / Pango.SCALE
                end = start + cell.width / Pango.SCALE
                low, high = sorted((start, end))
                if low < edge < high:
                    edges[side] = high if side == 0 else low
        return edges

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        if width <= 0 or height <= 0:
            return
        pivot = width / 3
        font = Pango.FontDescription.from_string(self.TEXT_FONT)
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
        snapshot.append_color(rgba("#eae1f3" if light else "#1a1428"), rect(0, 0, pivot, height))
        snapshot.append_color(rgba("#faf5ff" if light else "#241b37"), rect(pivot, 0, width - pivot, height))
        if not self.before and not self.after and not self.typed_tail:
            if self.placeholder:
                font.set_absolute_size(15 * Pango.SCALE)
                hint = self.layout(self.placeholder, font)
                hint_width, hint_height = hint.get_pixel_size()
                draw(hint, (width - hint_width) / 2, (height - hint_height) / 2, "#435b61" if light else "#cad4db")
        elif self.command and self.command_keys and self.after.startswith(self.command):
            self.snapshot_command(snapshot, pivot, width, height, font, draw, light)
        else:
            # Shape one layout so the caret, surrounding glyphs and baseline
            # all use the same kerning and fallback font metrics.
            # Only the rendered gaps are wider. The target stays one Space.
            before = self.printable(self.before).replace(" ", self.WORD_GAP)
            confirmed_length = len(before)
            error_ranges = []
            offset = len(before.encode("utf-8"))
            for actual, expected in zip(self.typed_tail, self.target_tail):
                wrong = actual != expected
                glyph = ("·" if wrong else self.WORD_GAP) if expected == " " else self.printable(expected)
                end = offset + len(glyph.encode("utf-8"))
                if wrong and not error_ranges:
                    error_ranges.append((offset, end))
                before += glyph
                offset = end
            command_end = len(self.command)
            after = (self.printable(self.after[:command_end]) +
                     self.printable(self.after[command_end:]).replace(" ", self.WORD_GAP))
            if self.waiting_first and self.typed_tail:
                after = before[confirmed_length:] + after
                before = before[:confirmed_length]
            if self.blocked:
                after = "⌫" + after
            if self.command:
                token_width = self.layout(self.command, font).get_pixel_size()[0]
                room = max(80, width - pivot - 16)
                if token_width > room:
                    font.set_absolute_size(font.get_size() * room / token_width)
            layout = self.layout(before + after, font)
            before_end = len(before.encode("utf-8"))
            attrs = Pango.AttrList()
            previous_ink = (0x5858, 0x4848, 0x6b6b) if light else (0xe2e2, 0xdcdc, 0xe9e9)
            ranges = [(0, before_end, previous_ink)]
            if self.typed_tail:
                tentative = (0xb3b3, 0x3939, 0x6c6c) if light else (0xffff, 0xc0c0, 0xe4e4)
                confirmed_end = len(self.printable(self.before).replace(" ", self.WORD_GAP).encode("utf-8"))
                tentative_end = len((before + after).encode("utf-8"))
                ranges.append((confirmed_end, tentative_end, tentative))
                tint = (0xffff, 0xeeee, 0xf4f4) if light else (0x3c3c, 0x1e1e, 0x3232)
                pending_fill = Pango.attr_background_new(*tint)
                pending_fill.start_index, pending_fill.end_index = confirmed_end, tentative_end
                attrs.insert(pending_fill)
            if after:
                count = len((self.command or after[0]).encode("utf-8"))
                tone = (0x1919, 0x1010, 0x2a2a)
                palette = ((TRUE_TYPE_DAY_COLORS if light else TRUE_TYPE_COLORS) if self.true_type else
                           (TYPING_DAY_COLORS if light else TYPING_COLORS))
                shade = palette[self.phase] if self.correct else "#ff8797"
                if light and self.correct:
                    tone = (0xffff, 0xffff, 0xffff)
                fill = tuple(int(shade[index:index + 2], 16) * 257 for index in (1, 3, 5))
                highlight = (Pango.attr_underline_new(Pango.Underline.SINGLE) if self.typed_tail else
                             Pango.attr_background_new(*fill))
                highlight.start_index, highlight.end_index = before_end, before_end + count
                attrs.insert(highlight)
                if not self.typed_tail:
                    ranges.append((before_end, before_end + count, tone))
            for start_index, end_index, (red, green, blue) in ranges:
                attr = Pango.attr_foreground_new(red, green, blue)
                attr.start_index, attr.end_index = start_index, end_index
                attrs.insert(attr)
            for start, end in error_ranges:
                red = (0xc0c0, 0, 0x3434) if light else (0xffff, 0x4d4d, 0x7373)
                error_fill = (0xffff, 0xd4d4, 0xe0e0) if light else (0x5b5b, 0x1111, 0x2727)
                for mark in (Pango.attr_foreground_new(*red), Pango.attr_background_new(*error_fill),
                             Pango.attr_weight_new(Pango.Weight.BOLD), Pango.attr_underline_new(Pango.Underline.SINGLE)):
                    mark.start_index, mark.end_index = start, end
                    attrs.change(mark)
            layout.set_attributes(attrs)
            caret, _ = layout.get_cursor_pos(before_end)
            _, line_height = layout.get_pixel_size()
            origin = pivot - caret.x / Pango.SCALE
            left, right = self.visible_run(layout, origin, width)
            snapshot.push_clip(rect(left, 0, max(0, right - left), height))
            draw(layout, origin, (height - line_height) / 2, "#2c2042" if light else "#fff")
            snapshot.pop()
            if not self.command and not self.blocked and self.after.startswith(" "):
                cell = layout.index_to_pos(before_end).width / Pango.SCALE
                left, right = pivot + cell * .20, pivot + cell * .80
                bottom = height * .56
                depth = font.get_size() / Pango.SCALE * .18
                stroke = 3
                ink = rgba(("#b3396c" if light else "#ffc0e4") if self.typed_tail else
                           "#fff" if light and self.correct else "#19102a")
                snapshot.append_color(ink, rect(left, bottom - depth, stroke, depth))
                snapshot.append_color(ink, rect(left, bottom - stroke, right - left, stroke))
                snapshot.append_color(ink, rect(right - stroke, bottom - depth, stroke, depth))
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
