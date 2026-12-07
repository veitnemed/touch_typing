"""Verify practice controls and real focus changes on a disposable X11 display."""

import ctypes as C
import time

import gi

gi.require_version("Graphene", "1.0")
gi.require_version("Gtk", "4.0")
from gi.repository import Graphene, Gtk
from app_update import newer, package_version
from test_preview2_native import QA, codes
from test_typing_mixed_native import ptr, x, xt
from touch_typing import inside_widget


class PracticeFocusWindow(QA):
    @staticmethod
    def wait_for(condition, message):
        deadline = time.monotonic() + 4
        while not condition() and time.monotonic() < deadline:
            yield
        assert condition(), message

    def click(self, widget):
        label = widget.get_label() or widget.__gtype__.name
        yield from self.wait_for(lambda: widget.get_mapped() and widget.get_width() > 0 and widget.get_height() > 0,
                                 f"«{label}» has no mapped allocation")
        # A newly started course can move its footer during the first layout
        # passes, especially with a different GTK/CSD version. Send the actual
        # XTest click only once GTK observed the pointer over the intended widget.
        motion = Gtk.EventControllerMotion()
        widget.add_controller(motion)
        try:
            known_position = None
            deadline = time.monotonic() + 4
            while time.monotonic() < deadline:
                native = widget.get_native()
                center = Graphene.Point().init(widget.get_width() / 2, widget.get_height() / 2)
                okay, point = widget.compute_point(native, center)
                assert okay, f"«{label}» has no position in its GTK surface"
                sx, sy = native.get_surface_transform()
                surface = native.get_surface()
                scale = surface.get_scale_factor()
                root_x, root_y, child = C.c_int(), C.c_int(), C.c_ulong()
                assert x.XTranslateCoordinates(ptr, surface.get_xid(), x.XDefaultRootWindow(ptr),
                                               round((point.x - sx) * scale), round((point.y - sy) * scale),
                                               C.byref(root_x), C.byref(root_y), C.byref(child))
                position = root_x.value, root_y.value
                if position == known_position and motion.contains_pointer():
                    break
                known_position = position
                assert xt.XTestFakeMotionEvent(ptr, -1, *position, 0)
                x.XSync(ptr, False)
                for _ in range(4):
                    yield
            else:
                raise AssertionError(f"X11 pointer did not enter «{label}» at {known_position}")
            assert xt.XTestFakeButtonEvent(ptr, 1, 1, 0)
            assert xt.XTestFakeButtonEvent(ptr, 1, 0, 0)
            x.XSync(ptr, False)
            for _ in range(10):
                yield
        finally:
            widget.remove_controller(motion)

    def hold_escape(self):
        code = codes["Esc"]
        repeats_before = self.received.get((code, True), 0)
        assert xt.XTestFakeKeyEvent(ptr, code, 1, 0)
        x.XFlush(ptr)
        deadline = time.monotonic() + .66
        while time.monotonic() < deadline:
            yield
        assert xt.XTestFakeKeyEvent(ptr, code, 0, 0)
        x.XFlush(ptr)
        yield from self.wait_for(lambda: code not in self.physical_keyboard.down and code not in self.control_keycodes,
                                 "Escape did not release")
        assert self.received.get((code, True), 0) > repeats_before + 1, "X11 sent no key repeat"

    def outside_window(self, paused):
        assert x.XSetInputFocus(ptr, self.other, 1, 0)
        x.XSync(ptr, False)
        yield from self.wait_for(lambda: not self.window.is_active() and paused(), "External focus did not pause")
        self.focus_window()
        yield from self.wait_for(self.window.is_active, "Trainer did not regain keyboard focus")
        assert paused(), "Regaining focus silently resumed the exercise"

    def live_options(self):
        self.navigate("home")
        self.home_cards["chrome"].grab_focus()
        yield from self.chord("Enter")
        yield from self.wait_for(lambda: self.lab and self.lab.active and not self.lab.state["paused"], "Live did not start")
        lab = self.lab
        position = lambda: (lab.state["solved"], lab.state["errors"], lab.state["task"]["id"])
        baseline = position()
        yield from self.click(lab.settings_menu)
        popup = lab.settings_menu.get_popover()
        yield from self.wait_for(lambda: popup.get_mapped() or lab.state["paused"],
                                 "Click over «Ещё» produced neither the menu nor a pause")
        assert popup.get_mapped() and not lab.state["paused"] and not lab.modal_layer.get_visible(), (
            "Click over «Ещё» must keep Live running", popup.get_mapped(), lab.state["paused"], lab.pause_notice)
        assert self.window.get_focus() is lab.aids["keys"]
        yield from self.chord("Shift+Tab")
        assert inside_widget(self.window.get_focus(), lab.settings_menu.get_popover()), (
            self.window.get_focus(), lab.settings_menu.get_popover().get_mapped(), lab.state["paused"])
        yield from self.chord("Tab")
        assert self.window.get_focus() is lab.aids["keys"]
        old = lab.aids["keys"].get_active()
        yield from self.chord("Space")
        assert lab.aids["keys"].get_active() is not old and position() == baseline
        yield from self.chord("Q")
        assert position() == baseline and lab.state["waitingForInput"]
        yield from self.hold_escape()
        assert not lab.settings_menu.get_popover().get_mapped() and not lab.state["paused"]
        assert self.window.get_focus() is lab.desktop and position() == baseline
        yield from self.chord("Ctrl+L")
        assert lab.state["solved"] == 1 and lab.state["errors"] == 0

        assert lab.settings_menu.grab_focus()
        yield from self.chord("Enter")
        yield from self.wait_for(popup.get_mapped, "Keyboard activation did not open «Ещё»")
        # A first outside click dismisses the popover. It does not activate Pause.
        yield from self.click(lab.pause)
        assert not lab.settings_menu.get_popover().get_mapped() and not lab.state["paused"]
        yield from self.click(lab.settings_menu)
        yield from self.wait_for(popup.get_mapped, "Second click did not open «Ещё»")
        yield from self.outside_window(lambda: lab.state["paused"])
        assert not lab.settings_menu.get_popover().get_mapped()
        yield from self.chord("Space")
        assert not lab.state["paused"] and lab.state["solved"] == 1
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        assert not self.lab or not self.lab.active

    def typing_duration(self):
        self.navigate("typing")
        self.show_typing_section("free")
        self.select_typing_language("EN")
        assert self.typing_rows["lesson:reading-en-words"].grab_focus()
        yield from self.chord("Enter")
        yield from self.wait_for(lambda: self.workout == "typing", "Enter did not start typing")
        assert self.workout == "typing" and self.state["progressDone"] == 0
        yield from self.wait_for(lambda: self.typing_pause_menu.get_width() > 0, "Typing controls have no layout")
        yield from self.click(self.typing_pause_menu)
        yield from self.wait_for(self.typing_duration_layer.get_visible, "Typing duration picker did not open")
        assert not self.practice_pause_layer.get_visible()
        yield from self.hold_escape()
        assert not self.typing_duration_layer.get_visible() and not self.paused
        assert self.state["progressDone"] == self.state["errors"] == 0
        yield from self.outside_window(lambda: self.paused)
        yield from self.chord("Space")
        yield from self.chord(self.state["key"])
        assert self.state["progressDone"] == 1 and self.state["errors"] == 0
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        assert not self.workout

    def chord_pause(self, exam=False):
        self.navigate("shortcuts")
        self.set_group("edit-copy")
        if newer("2.8.0", package_version()):
            self.shortcut_exam_toggle.set_active(exam)
        else:
            assert not hasattr(self, "shortcut_exam_toggle")
        yield from self.chord("F5")
        yield from self.wait_for(lambda: self.workout == "shortcuts", "F5 did not start shortcuts")
        assert self.workout == "shortcuts" and bool(self.state["examMode"]) == exam
        yield from self.outside_window(lambda: self.paused)
        yield from self.chord("Space")
        assert not self.paused and self.state["solved"] == self.state["score"]["count"] == 0
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        assert not self.workout

    def exercise(self):
        x.XkbSetAutoRepeatRate.argtypes = [C.c_void_p, C.c_uint, C.c_uint, C.c_uint]
        assert x.XkbSetAutoRepeatRate(ptr, 0x0100, 250, 28)
        self.focus_window()
        x.XCreateSimpleWindow.argtypes = [C.c_void_p, C.c_ulong, C.c_int, C.c_int,
                                          C.c_uint, C.c_uint, C.c_uint, C.c_ulong, C.c_ulong]
        x.XCreateSimpleWindow.restype = C.c_ulong
        x.XMapWindow.argtypes = x.XDestroyWindow.argtypes = [C.c_void_p, C.c_ulong]
        self.other = x.XCreateSimpleWindow(ptr, x.XDefaultRootWindow(ptr), 0, 0, 32, 32, 0, 0, 0)
        x.XMapWindow(ptr, self.other)
        x.XSync(ptr, False)
        try:
            yield from self.live_options()
            yield from self.typing_duration()
            yield from self.chord_pause()
            if newer("2.8.0", package_version()):
                yield from self.chord_pause(exam=True)
        finally:
            x.XDestroyWindow(ptr, self.other)
            x.XSync(ptr, False)
        print("PASS auxiliary focus, dismissal and real window focus in Live, typing, shortcuts and exams", flush=True)


if __name__ == "__main__":
    app = PracticeFocusWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
