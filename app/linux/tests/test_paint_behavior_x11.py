"""Real GTK typing: paint entrance, red errors and Space's local cleaning sweep."""
import random
import subprocess

from gi.repository import GLib, Gtk

from test_paint_x11 import PaintWindow
from test_typing_mixed_native import out
from test_typing_visuals_x11 import Picture


def red_count(pixels):
    return sum(red > green * 1.7 and red > blue * 1.4 and alpha > 16
               for blue, green, red, alpha in zip(pixels[0::4], pixels[1::4], pixels[2::4], pixels[3::4]))


class PaintBehavior(PaintWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (1600, 900)

    def frame(self):
        return bytes(self.typing_arcade.paint_field.frame.get_data())

    def at_age(self, birth, milliseconds):
        while GLib.get_monotonic_time() < birth + milliseconds * 1000:
            yield

    def visible_change(self, clean_path, wet_path):
        clean, wet = Picture(clean_path), Picture(wet_path)
        assert (clean.width, clean.height) == (wet.width, wet.height)
        stage = self.typing_arcade
        valid, region = stage.compute_bounds(self.window)
        assert valid
        hidden = []
        for widget in (*stage.paint_guards, *stage.paint_avoid):
            if widget.get_mapped():
                valid, area = widget.compute_bounds(self.window)
                if valid:
                    hidden.append((area.get_x(), area.get_y(), area.get_x() + area.get_width(),
                                   area.get_y() + area.get_height()))
        changed = 0
        for y in range(max(0, round(region.get_y())), min(wet.height, round(region.get_y() + region.get_height())), 4):
            for x in range(max(0, round(region.get_x())), min(wet.width, round(region.get_x() + region.get_width())), 4):
                if any(left <= x < right and top <= y < bottom for left, top, right, bottom in hidden):
                    continue
                changed += max(abs(a - b) for a, b in zip(clean.at(x, y)[:3], wet.at(x, y)[:3])) > 6
        return changed

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        desktop_motion = Gtk.Settings.get_default()
        previous_motion = desktop_motion.get_property("gtk-enable-animations")
        desktop_motion.set_property("gtk-enable-animations", False)
        try:
            self.library = self.call("settings", typingPaint=True, typingVisualEffects=False,
                                     keys=True, hands=True)
            for language, glyph in (("EN", "a"), ("RU", "ф")):
                for true_type in (False, True):
                    title = f"Paint QA {language} {'True' if true_type else 'Normal'}"
                    self.library = self.call("typing-save-set", title=title, content=(glyph + " ") * 190)
                    mode = self.library["typing"]["sets"][-1]["id"]
                    yield from self.os_layout(language)
                    self.navigate("typing")
                    yield from self.activate_button(self.typing_catalog_tabs["free"])
                    self.start_typing_card(None, mode, true_type=true_type)
                    yield from self.wait_for_typing_reply()
                    assert self.workout == "typing" and self.state["mode"] == mode
                    stage = self.typing_arcade
                    field = stage.paint_field
                    field.random = random.Random(23 + int(true_type) + (language == "RU") * 2)
                    assert stage.paint_enabled and not stage.enabled
                    assert self.state["trueType"] == true_type
                    assert self.state["after"].startswith(glyph + " "), self.state["after"][:8]
                    yield from self.delay(100)
                    clean_path = out / f"paint-behavior-{language.lower()}-{int(true_type)}-clean.png"
                    self.capture_widget_png(clean_path)

                    # The desktop has animations disabled, matching the user's
                    # machine. Opted-in paint still visibly grows across frames.
                    yield from self.chord(self.state["key"])
                    assert self.state["progressDone"] == field.serial == 1
                    assert field.active[-1].kind == "ink"
                    birth = field.active[-1].born
                    masses = []
                    for age in (70, 260, 780):
                        yield from self.at_age(birth, age)
                        shot = self.frame()
                        masses.append(sum(shot[3::4]))
                        self.screenshot(f"paint-behavior-{language.lower()}-{int(true_type)}-ink-{age}")
                    assert 0 < masses[0] < masses[1] < masses[2], masses
                    painted_path = out / f"paint-behavior-{language.lower()}-{int(true_type)}-ink-780.png"
                    painted_pixels = self.visible_change(clean_path, painted_path)
                    assert painted_pixels > 60, (language, true_type, painted_pixels,
                                                 "the paint layer was hidden under the desk illustration")
                    assert red_count(self.frame()) == 0, (language, true_type, "correct key painted red")

                    error_before = self.state["errors"]
                    yield from self.chord("Z")
                    assert self.state["errors"] == error_before + 1
                    assert field.active[-1].kind == "error" and field.serial == 2
                    yield from self.delay(420)
                    assert red_count(self.frame()) > 60, (language, true_type, "error produced no red pigment")
                    self.screenshot(f"paint-behavior-{language.lower()}-{int(true_type)}-error")

                    if true_type:
                        yield from self.chord("X")
                        assert self.state["errors"] == error_before + 2
                        assert field.serial == 2, "A second typo inside the pending fragment must not re-alarm"
                        for _ in range(2):
                            yield from self.chord("Backspace")
                        assert not self.state["trueTypeInput"] and field.serial == 2
                    elif self.state.get("errorPause"):
                        while self.state["errorPause"]["remainingMs"] > 0:
                            yield
                        if hasattr(self.typing_recovery_view, "resume"):
                            yield from self.chord("Space")
                            assert self.state["progressDone"] == 1 and field.serial == 2

                    yield from self.delay(1400)
                    before = self.frame()
                    before_path = out / f"paint-behavior-{language.lower()}-{int(true_type)}-before-wipe.png"
                    self.capture_widget_png(before_path)
                    assert self.state["key"] == "Space", self.state["key"]
                    yield from self.chord("Space")
                    assert self.state["progressDone"] == 2 and field.serial == 3, (
                        language, true_type, self.state["progressDone"], field.serial, self.state.get("errorPause"))
                    assert field.active[-1].kind == "erase"
                    sweep = field.active[-1]
                    yield from self.at_age(sweep.born, 470)
                    wipe_path = out / f"paint-behavior-{language.lower()}-{int(true_type)}-wipe.png"
                    self.capture_widget_png(wipe_path)
                    wiped_pixels = self.visible_change(before_path, wipe_path)
                    assert wiped_pixels > 60, (language, true_type, wiped_pixels,
                                               "the eraser was hidden under another layer")
                    assert self.frame() != before, "Space must animate a changing, visible area"
                    yield from self.delay(1000)
                    after = self.frame()
                    stride = field.frame.get_stride()
                    x, y = sweep.x * field.WIDTH, sweep.y * field.HEIGHT
                    inside, outside = 0, 0
                    for yy in range(field.HEIGHT):
                        for xx in range(field.WIDTH):
                            offset = yy * stride + xx * 4 + 3
                            delta = before[offset] - after[offset]
                            if abs(xx - x) < sweep.radius * 1.7 and abs(yy - y) < sweep.radius * 1.7:
                                inside += max(0, delta)
                            else:
                                outside += abs(delta)
                    assert inside > 1000 and outside < 200, (
                        inside, outside, sum(before[3::4]), sum(after[3::4]), sweep,
                        [(mark.kind, mark.x, mark.y) for mark in field.active],
                        field.serial, self.state.get("errorPause"))
                    assert bytes(field.surfaces[0].get_data())[3::4] == bytes(field.surfaces[1].get_data())[3::4]
                    yield from self.activate_button(self.finish_button)
                    print("PASS native paint", language, "true type" if true_type else "ordinary",
                          "motion", masses, "visible pixels", painted_pixels, "red error", inside,
                          "local Space wipe pixels", wiped_pixels, flush=True)

            self.library = self.call("typing-save-set", title="Paint QA Opening Error", content="a " * 190)
            mode = self.library["typing"]["sets"][-1]["id"]
            yield from self.os_layout("EN")
            self.navigate("typing")
            yield from self.activate_button(self.typing_catalog_tabs["free"])
            self.start_typing_card(None, mode)
            yield from self.wait_for_typing_reply()
            assert self.workout == "typing" and self.state["mode"] == mode
            field = self.typing_arcade.paint_field
            assert self.state["waitingForInput"] and self.state["seconds"] == 0
            yield from self.chord("Z")
            assert self.state["waitingForInput"] and self.state["seconds"] == 0
            assert self.state["errors"] == 1 and self.state["progressDone"] == 0
            assert field.active[-1].kind == "error"
            while self.state["errorPause"]["remainingMs"] > 0:
                yield
            if hasattr(self.typing_recovery_view, "resume"):
                yield from self.chord("Space")
                assert self.state["waitingForInput"] and field.serial == 1
            yield from self.chord("A")
            assert not self.state["waitingForInput"] and self.state["progressDone"] == 1
            assert field.active[-1].kind == "ink"
            yield from self.activate_button(self.finish_button)

            self.library = self.call("typing-save-set", title="Paint QA Opening Space", content=" a " * 190)
            mode = self.library["typing"]["sets"][-1]["id"]
            self.navigate("typing")
            yield from self.activate_button(self.typing_catalog_tabs["free"])
            self.start_typing_card(None, mode)
            yield from self.wait_for_typing_reply()
            assert self.workout == "typing" and self.state["mode"] == mode
            field = self.typing_arcade.paint_field
            assert self.state["waitingForInput"] and self.state["after"].startswith(" a ")
            yield from self.delay(100)
            clean_path = out / "paint-behavior-first-space-clean.png"
            wet_path = out / "paint-behavior-first-space-wet.png"
            self.capture_widget_png(clean_path)
            yield from self.chord("Space")
            assert field.active[-1].kind == "erase" and not self.state["waitingForInput"]
            yield from self.at_age(field.active[-1].born, 550)
            self.capture_widget_png(wet_path)
            assert self.visible_change(clean_path, wet_path) > 10, "First Space needs a visible sweep on a blank canvas"
            yield from self.delay(900)
            assert not any(field.frame.get_data()), "The blank-canvas sweep must vanish after settling"
            yield from self.activate_button(self.finish_button)
            print("PASS native prestart red error, timer gate and first Space blank-canvas sweep", flush=True)
        finally:
            desktop_motion.set_property("gtk-enable-animations", previous_motion)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = PaintBehavior()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
