"""Regression for a GTK popover interrupting real GNOME shortcut inhibition."""

import os
import time

import gi

gi.require_version("Gtk", "4.0")
from gi.repository import Gio, GLib
from platform_linux import PHYSICAL
from test_lab_window import LabWindowTest, practice_keys
from touch_typing import inside_widget


class WaylandOptionsWindow(LabWindowTest):
    def exercise(self):
        bus = Gio.bus_get_sync(Gio.BusType.SESSION)
        api = "org.gnome.Mutter.RemoteDesktop"

        def call(path, interface, method, args=None):
            return bus.call_sync(api, path, interface, method, args, None, Gio.DBusCallFlags.NONE, 3000, None)

        session, = call("/org/gnome/Mutter/RemoteDesktop", api, "CreateSession").unpack()
        call(session, api + ".Session", "Start")
        codes = {key: code - 8 for code, key in PHYSICAL.items()}

        def chord(label):
            keys = practice_keys(self, label)
            for key, down in [(key, True) for key in keys] + [(key, False) for key in reversed(keys)]:
                call(session, api + ".Session", "NotifyKeyboardKeycode", GLib.Variant("(ub)", (codes[key], down)))
                for _ in range(4):
                    yield

        try:
            # A fresh GNOME session may start in the overview. Close it
            # before the lesson requests any compositor permission.
            if not self.window.is_active():
                yield from chord("Esc")
                self.window.present()
            deadline = time.monotonic() + 5
            while not self.window.is_active():
                assert time.monotonic() < deadline, "GTK never gained focus on startup"
                yield
            self.navigate("home")
            self.home_cards["chrome"].emit("clicked")
            yield from self.await_lesson_capture(chord)
            lab = self.lab
            surface = lab.surface
            state = (lab.state["solved"], lab.state["errors"], lab.state["task"]["id"])
            popup = lab.settings_menu.get_popover()
            # Use the same native popover mapping as a mouse click. Only the
            # application chrome is driven here, never the consent machinery.
            lab.settings_menu.popup()
            deadline = time.monotonic() + .55
            while time.monotonic() < deadline:
                yield
            assert popup.get_mapped() and not lab.state["paused"], "Opening «Ещё» paused the live exercise"
            assert self.window.is_active() and surface.get_property("shortcuts-inhibited")
            assert inside_widget(self.window.get_focus(), popup)
            yield from chord("Tab")
            assert self.window.get_focus() is lab.aids["hands"]
            original = lab.aids["hands"].get_active()
            yield from chord("Space")
            assert lab.aids["hands"].get_active() is not original
            yield from chord("Ctrl+L")
            assert lab.state["waitingForInput"] and (lab.state["solved"], lab.state["errors"], lab.state["task"]["id"]) == state
            yield from chord("Esc")
            assert not popup.get_mapped() and not lab.state["paused"]
            assert self.window.get_focus() is lab.desktop and surface.get_property("shortcuts-inhibited")
            yield from chord("Ctrl+L")
            yield from self.wait_for_practice_input()
            assert lab.state["solved"] == state[0] + 1 and lab.state["errors"] == state[1]
            yield from chord("Esc")
            assert lab.state["paused"] and not popup.get_mapped()
            self.return_live_catalog()
            self.navigate("typing")
            self.show_typing_section("free")
            self.select_typing_language("EN")
            self.typing_rows["lesson:reading-en-words"].emit("clicked")
            for _ in range(20):
                yield
            assert self.workout == "typing" and self.window.is_active() and not self.paused
            menu = self.navigation_menu
            menu.popup()
            deadline = time.monotonic() + .55
            while time.monotonic() < deadline:
                yield
            assert menu.get_popover().get_mapped() and not self.paused, "A header menu paused typing"
            yield from chord("Q")
            yield from chord("Esc")
            assert not menu.get_popover().get_mapped() and not self.paused
            assert self.state["progressDone"] == self.state["errors"] == 0
            assert self.window.get_focus() is self.typing_hero
            print("PASS GNOME Wayland «Ещё»: real inhibition and keyboard input persist through the menu", flush=True)
            print("PASS GNOME Wayland typing: header menus leave the lesson and its input intact", flush=True)
        finally:
            call(session, api + ".Session", "Stop")


if __name__ == "__main__":
    if os.environ.get("WAYLAND_DISPLAY") != "training-qa" or os.environ.get("GDK_BACKEND") != "wayland":
        raise SystemExit("Use the disposable training-qa Wayland compositor and profile.")
    app = WaylandOptionsWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
