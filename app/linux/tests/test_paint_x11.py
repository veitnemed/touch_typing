"""Exercise the optional dark paint backdrop with real RU and EN GTK keystrokes."""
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

    def select_reading(self, language):
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.practice_language_buttons[language])
        lesson = f"lesson:reading-{language.lower()}-words"
        yield from self.activate_button(self.true_type_buttons[lesson])

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        assert not self.library["typingPaint"]
        settings = Gtk.Settings.get_default()
        old_motion = settings.get_property("gtk-enable-animations")
        try:
            for language in ("RU", "EN"):
                settings.set_property("gtk-enable-animations", True)
                yield from self.os_layout(language)
                self.navigate("typing")
                yield from self.select_reading(language)
                stage = self.typing_arcade
                assert not stage.light
                assert not stage.paint_enabled
                # The actual visual toggle's keyboard activation cannot type a space.
                old_count = self.state["progressDone"]
                yield from self.click_card(self.typing_paint_toggle)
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
                yield from self.delay(1350)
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
                assert stage.paint_field.active, "Paint is individually enabled, even if desktop motion is off"
                self.screenshot("paint-" + language.lower() + "-desktop-motion-off")
                yield from self.delay(1400)
                assert not stage.paint_field.active
                # Disabling clears pigment immediately and persists the setting.
                yield from self.click_card(self.typing_paint_toggle)
                assert not self.library["typingPaint"] and not stage.paint_enabled
                assert not any(stage.paint_field.surface.get_data())
                yield from self.chord(self.state["key"])
                assert stage.paint_field.serial == 0
                yield from self.activate_button(self.finish_button)
                assert self.workout is None
            # Clicking Paint must return typing focus before the next space.
            self.library = self.call("typing-save-set", title="Paint pointer focus", content="a b " * 180)
            custom = self.library["typing"]["sets"][-1]["id"]
            self.library = self.call("settings", typingPaint=False)
            yield from self.os_layout("EN")
            self.navigate("typing")
            yield from self.activate_button(self.typing_catalog_tabs["free"])
            self.start_typing_card(None, custom, true_type=True)
            yield from self.wait_for_typing_reply()
            assert self.workout == "typing" and self.state["mode"] == custom
            stage = self.typing_arcade
            yield from self.click_card(self.typing_paint_toggle)
            assert self.window.get_focus() is self.typing_hero
            for index, key in enumerate(("A", "Space", "B"), 1):
                yield from self.chord(key)
                assert self.state["progressDone"] == stage.paint_field.serial == index
                assert stage.paint_enabled and self.library["typingPaint"]
            yield from self.activate_button(self.finish_button)
            # A mixed lesson keeps the same painting across real RU → EN → RU input.
            self.library = self.call("settings", typingPaint=True, typingVisualEffects=False)
            yield from self.os_layout("RU")
            self.navigate("typing")
            yield from self.activate_button(self.typing_catalog_tabs["free"])
            self.typing_cycles.set_selected(5)
            yield from self.activate_button(self.true_type_buttons["Bilingual"])
            stage = self.typing_arcade
            assert stage.paint_enabled and not stage.enabled
            surfaces = stage.paint_field.surfaces
            visited = []
            typed = 0
            for _ in range(900):
                language = self.state["wantedLayout"]
                if language and (not visited or visited[-1] != language):
                    visited.append(language)
                    self.screenshot("paint-mixed-" + "-".join(visited).lower())
                if visited == ["RU", "EN", "RU"]:
                    break
                if self.layout != self.state["wantedLayout"]:
                    yield from self.os_layout(self.state["wantedLayout"])
                key = "+".join(filter(None, (self.state.get("modifier"), self.state["key"])))
                yield from self.chord(key)
                typed += 1
                assert stage.paint_field.serial == typed
                assert stage.paint_field.surfaces is surfaces
                assert not stage.enabled and not stage.light
            assert visited == ["RU", "EN", "RU"], visited
            assert self.state["errors"] == 0
            yield from self.delay(1400)
            assert all(any(surface.get_data()) for surface in surfaces)
            assert bytes(surfaces[0].get_data())[3::4] == bytes(surfaces[1].get_data())[3::4]
            # Finishing clears both pictures without changing the saved switch.
            yield from self.chord("F10")
            assert self.workout is None and not stage.paint_enabled and stage.paint_field.serial == 0
            assert all(not any(surface.get_data()) for surface in stage.paint_field.surfaces)
            assert self.library["typingPaint"]
            self.navigate("settings")
            assert self.library["typingPaint"]
            print("PASS optional paint: real strokes, dark theme, masks, settling, pause, reduced motion and RU/EN continuity", flush=True)
        finally:
            settings.set_property("gtk-enable-animations", old_motion)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = PaintWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
