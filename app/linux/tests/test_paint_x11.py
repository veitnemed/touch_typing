"""Exercise the optional paint backdrop with real GTK keystrokes in both themes."""
import subprocess

from gi.repository import GLib, Gtk
from test_typing_mixed_native import NativeMixed, out


class PaintWindow(NativeMixed):
    def __init__(self):
        super().__init__()
        self.window_size = (1440, 900)

    @staticmethod
    def delay(milliseconds):
        deadline = GLib.get_monotonic_time() + milliseconds * 1000
        while GLib.get_monotonic_time() < deadline:
            yield

    def activate_button(self, button):
        assert button.grab_focus()
        yield from self.chord("Enter")

    def screenshot(self, name):
        self.capture_widget_png(out / (name + ".png"))

    def exercise(self):
        self.focus_window()
        assert not self.library["typingPaint"]
        settings = Gtk.Settings.get_default()
        old_motion = settings.get_property("gtk-enable-animations")
        try:
            for language in ("RU", "EN"):
                settings.set_property("gtk-enable-animations", True)
                yield from self.os_layout(language)
                self.navigate("typing")
                yield from self.activate_button(self.typing_catalog_tabs["course"])
                yield from self.activate_button(self.typing_catalog_tabs[language])
                lesson = "lesson:reading-" + language.lower() + "-words"
                yield from self.activate_button(self.true_type_buttons[lesson])
                stage = self.typing_arcade
                assert stage.light == (language == "RU")
                assert not stage.paint_enabled
                # The actual visual toggle's keyboard activation cannot type a space.
                old_count = self.state["progressDone"]
                yield from self.activate_button(self.typing_paint_toggle)
                assert self.library["typingPaint"] and stage.paint_enabled
                assert self.state["progressDone"] == old_count and stage.paint_field.serial == 0
                self.screenshot("paint-" + language.lower() + "-clean")
                yield from self.chord(self.state["key"])
                assert stage.paint_field.serial == 1
                for _ in range(32):
                    # Text keys, including punctuation and spaces, come from XTest.
                    yield from self.chord(self.state["key"])
                assert stage.paint_field.serial == 33
                assert len(stage.paint_field.active) <= 7
                yield from self.delay(420)
                self.screenshot("paint-" + language.lower() + "-wet")
                assert any(stage.paint_field.surface.get_data())
                assert any(stage.paint_field.frame.get_data())
                yield from self.delay(1050)
                assert not stage.paint_field.active
                self.screenshot("paint-" + language.lower() + "-settled")
                before = stage.paint_field.serial
                yield from self.chord("Esc")
                assert self.paused and stage.paint_field.paused_at is not None
                yield from self.chord("Q")
                yield from self.delay(350)
                assert stage.paint_field.serial == before
                yield from self.chord("Space")
                assert not self.paused and stage.paint_field.paused_at is None
                settings.set_property("gtk-enable-animations", False)
                yield from self.chord(self.state["key"])
                assert not stage.paint_field.active
                self.screenshot("paint-" + language.lower() + "-reduced-motion")
                # Disabling clears pigment immediately and persists the setting.
                yield from self.activate_button(self.typing_paint_toggle)
                assert not self.library["typingPaint"] and not stage.paint_enabled
                assert not any(stage.paint_field.surface.get_data())
                yield from self.chord(self.state["key"])
                assert stage.paint_field.serial == 0
                yield from self.activate_button(self.finish_button)
                assert self.workout is None
            # A visual setting survives finishing, but the accumulated painting does not.
            self.navigate("typing")
            yield from self.activate_button(self.typing_catalog_tabs["EN"])
            yield from self.activate_button(self.true_type_buttons["lesson:reading-en-words"])
            yield from self.activate_button(self.typing_paint_toggle)
            stage = self.typing_arcade
            yield from self.chord(self.state["key"])
            assert stage.paint_field.serial == 1
            yield from self.chord("F10")
            assert self.workout is None and not stage.paint_enabled and stage.paint_field.serial == 0
            assert self.library["typingPaint"]
            self.navigate("settings")
            assert self.library["typingPaint"]
            print("PASS optional paint: real text strokes, both palettes, masked text, settling, pause, reduced motion and disable", flush=True)
        finally:
            settings.set_property("gtk-enable-animations", old_motion)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = PaintWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
