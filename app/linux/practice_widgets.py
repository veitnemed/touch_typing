"""Controls shared by the GTK lesson, catalogue, and practice results."""

import math
import sys

import cairo
from gi.repository import Gdk, GLib, Graphene, Gtk, Pango

from platform_linux import key_label
from studio_widgets import add, box, row, text
from typing_keyboard import needs_fn


def reveal_scroll_target(widget):
    """Reveal a clipped control or group in its enclosing viewports."""
    targets = []
    if widget is None or not widget.get_mapped():
        return targets
    ancestor = widget.get_parent()
    while ancestor is not None:
        if isinstance(ancestor, Gtk.ScrolledWindow):
            viewport = ancestor.get_child()
            adjustment = ancestor.get_vadjustment()
            if viewport is not None and viewport.get_mapped() and adjustment is not None:
                valid, bounds = widget.compute_bounds(viewport)
                if valid:
                    top, bottom = bounds.get_y(), bounds.get_y() + bounds.get_height()
                    height = viewport.get_height()
                    delta = top - 8 if top < 0 else bottom - height + 8 if bottom > height else 0
                    if delta:
                        current = adjustment.get_value()
                        target = max(adjustment.get_lower(), min(adjustment.get_upper() - adjustment.get_page_size(),
                                                                current + delta))
                        if abs(target - current) > .01:
                            adjustment.set_value(target)
                            targets.append((adjustment, target, delta > 0))
        ancestor = ancestor.get_parent()
    return targets


def reveal_setting(group):
    """Show the selected value, status and available action after a change."""
    # The retry action can appear during the same layout as the new scale.
    # GTK may also have queued a focus scroll for just the DropDown button.
    frames = 0

    def allocated(control, _clock):
        nonlocal frames
        window = control.get_root()
        if not isinstance(window, Gtk.Window) or not inside_widget(window.get_focus(), control):
            return GLib.SOURCE_REMOVE
        frames += 1
        if control.get_height() > 0:
            reveal_scroll_target(control)
        return GLib.SOURCE_CONTINUE if frames < 3 else GLib.SOURCE_REMOVE

    group.add_tick_callback(allocated)


def _settle_focused_dropdown(controller, targets):
    if controller.contains_focus() and controller.get_widget() and controller.get_widget().get_mapped():
        for adjustment, target, down in targets:
            # GTK may have queued a focus scroll. Do not recalculate geometry
            # before the new allocation: that would apply the offset twice.
            current = adjustment.get_value()
            if (down and current < target) or (not down and current > target):
                adjustment.set_value(target)
    return GLib.SOURCE_REMOVE


def dropdown(names, change=None):
    widget = Gtk.DropDown.new_from_strings(names)
    widget.set_enable_search(len(names) > 8)
    focus = Gtk.EventControllerFocus()
    state = {"clock": None, "handler": 0, "queued": False, "frames": 0}

    def stop_waiting():
        if state["clock"] is not None and state["handler"]:
            state["clock"].disconnect(state["handler"])
        state.update(clock=None, handler=0, queued=False, frames=0)

    def painted(_clock):
        control = focus.get_widget()
        if control is None or not control.get_mapped() or not focus.contains_focus():
            stop_waiting()
            return
        state["frames"] += 1
        if reveal_scroll_target(control) and state["frames"] < 3:
            control.queue_draw()
            return
        activate = state["queued"]
        stop_waiting()
        if activate and control.get_mapped() and focus.contains_focus():
            # GtkDropDown's focused child is its native button. Activating it
            # after allocation lets GTK place the popup on the correct monitor.
            child = control.get_first_child()
            if isinstance(child, Gtk.Button):
                child.emit("clicked")
            else:
                control.activate()

    def entered(controller):
        targets = reveal_scroll_target(controller.get_widget())
        if not targets:
            return
        GLib.idle_add(_settle_focused_dropdown, controller, targets, priority=GLib.PRIORITY_HIGH_IDLE)
        control = controller.get_widget()
        clock = control.get_frame_clock() if control is not None else None
        if clock is not None:
            stop_waiting()
            state["clock"] = clock
            state["handler"] = clock.connect("after-paint", painted)
            control.queue_draw()

    def pressed(_controller, keyval, _keycode, modifiers):
        if (state["handler"] and keyval in (Gdk.KEY_space, Gdk.KEY_Return, Gdk.KEY_KP_Enter)
                and not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK)):
            state["queued"] = True
            return True
        return False

    focus.connect("enter", entered)
    focus.connect("leave", lambda *_: stop_waiting())
    widget.add_controller(focus)
    keys = Gtk.EventControllerKey(propagation_phase=Gtk.PropagationPhase.CAPTURE)
    keys.connect("key-pressed", pressed)
    widget.add_controller(keys)
    widget.connect("unmap", lambda *_: stop_waiting())
    if change:
        widget.connect("notify::selected", lambda *_: change())
    return widget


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
    body = box(gap=3)
    body.set_vexpand(True)
    body.set_valign(Gtk.Align.CENTER)
    add(body, number, header)
    tile.append(body)
    if detail:
        subvalue = text(detail, "reference-stat-label")
        subvalue.set_xalign(.5)
        if tone == "speed" and name == "Слов/мин":
            subvalue.set_tooltip_text("Одно условное слово — пять знаков.")
        body.append(subvalue)
    return tile


def display_chord(chord, profile):
    parts = []
    for part in chord.split(" → "):
        keys = part.split("+") if part else []
        labels = [key_label(key) for key in keys]
        if any(needs_fn(key, profile) for key in keys):
            labels.insert(0, "Fn")
        parts.append(" + ".join(labels))
    return " → ".join(parts)


def inside_widget(widget, ancestor):
    while widget:
        if widget is ancestor:
            return True
        widget = widget.get_parent()
    return False


SECTION_SHORTCUTS = {"0": "dashboard", "1": "home", "2": "typing", "3": "editor", "6": "shortcut-presets"}


def section_destination(key, modifiers):
    mask = (Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK |
            Gdk.ModifierType.SUPER_MASK | Gdk.ModifierType.META_MASK | Gdk.ModifierType.HYPER_MASK)
    if modifiers & mask == Gdk.ModifierType.ALT_MASK:
        return SECTION_SHORTCUTS.get(key)
    return None


class ControlPopover(Gtk.Popover):
    """Keep local menu controls separate from the practice input stream."""

    def __init__(self, host, *, sections=False):
        # A modal popover takes a Wayland seat grab and invalidates the
        # practice shortcuts inhibitor.
        super().__init__(autohide=False)
        self.host = host
        self.controls = ()
        self.sections = sections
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
        if self.host.handle_mouse_reset_key(keyval, keycode, modifiers):
            return True
        if keycode in self.host.control_keycodes:
            return True
        if self.sections and Gdk.KEY_0 <= keyval <= Gdk.KEY_9:
            if section_destination(chr(keyval), modifiers):
                self.popdown()
                return self.host.open_section_key(chr(keyval), modifiers)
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
        if keycode in self.host.physical_keyboard.down or keycode == self.host.mouse_reset_keycode:
            self.host.key_released(controller, keyval, keycode, modifiers)
        else:
            self.host.control_keycodes.discard(keycode)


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
        elif name in ("chrome", "shortcut-category-chrome"):
            # Make the three segments rotationally identical with equal margins.
            for angle, color in ((0, (.89, .23, .19)), (120, (.98, .73, .12)), (240, (.13, .63, .31))):
                cr.save()
                cr.translate(24, 24)
                cr.rotate(math.radians(angle))
                rgb(*color)
                cr.move_to(-18.19, -10.5)
                cr.arc(0, 0, 21, math.radians(210), math.radians(330))
                cr.line_to(0, -10.5)
                cr.line_to(-9.1, 5.25)
                cr.close_path()
                cr.fill()
                cr.restore()
            rgb(.98,.99,1); circle(24,24,10.6)
            rgb(.12,.48,.89); circle(24,24,8.9)
        elif name in ("code", "shortcut-category-code"):
            # The crossing ribbon is centered and has a constant-width fold.
            rgb(.04, .52, .82)
            polygon((4,14),(10,10),(34,30),(34,18),(10,38),(4,34),(27,24),(4,14))
            rgb(.10, .68, .95)
            polygon((34,4),(44,9),(44,39),(34,44),(33,43),(33,5))
            rgb(.03, .44, .75)
            polygon((4,14),(10,10),(33,29),(33,35))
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
        elif name == "edit":
            cr.set_line_width(3.6)
            line((7, 41), (10, 30), (34, 6), (42, 14), (18, 38), (7, 41))
            line((28, 12), (36, 20))
            line((26, 41), (42, 41))
        elif name == "gear":
            cr.set_line_width(3.4)
            line((20, 5), (28, 5), (29, 11), (33, 13), (39, 11), (43, 18),
                 (38, 22), (38, 26), (43, 30), (39, 37), (33, 35), (29, 37),
                 (28, 43), (20, 43), (19, 37), (15, 35), (9, 37), (5, 30),
                 (10, 26), (10, 22), (5, 18), (9, 11), (15, 13), (19, 11), (20, 5))
            circle(24, 24, 6, False)
        elif name == "refresh":
            cr.set_line_width(3.8)
            cr.arc(24, 24, 16, math.radians(32), math.radians(346))
            cr.stroke()
            line((40, 9), (40, 20), (29, 20))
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
