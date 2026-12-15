"""Verify packaged fonts, dark menu colors and light effects in a GTK window."""

import colorsys
import faulthandler
import subprocess

import gi

gi.require_version("GdkPixbuf", "2.0")
gi.require_version("Pango", "1.0")
from gi.repository import GdkPixbuf, Pango
from test_home_focus_x11 import contrast
from test_preview2_native import QA
from test_typing_mixed_native import NativeMixed, out


class Picture:
    def __init__(self, path):
        image = GdkPixbuf.Pixbuf.new_from_file(str(path))
        self.width = image.get_width()
        self.height = image.get_height()
        self.stride = image.get_rowstride()
        self.channels = image.get_n_channels()
        self.data = image.get_pixels()

    def at(self, x, y):
        start = y * self.stride + x * self.channels
        return tuple(self.data[start:start + self.channels])

    def region(self, left, top, right, bottom):
        for y in range(top, bottom):
            for x in range(left, right):
                yield self.at(x, y)


class VisualPractice(NativeMixed):
    def select(self, button):
        assert button.grab_focus()
        yield from self.chord("Enter")

    def dark_popup(self, control, rows, title):
        assert control.grab_focus()
        yield from self.chord("Space")
        popup = control.get_popover()
        assert popup.get_mapped()
        for _ in range(10):
            yield
        shot = out / (title + ".png")
        self.capture_widget_png(shot, popup)
        frame = Picture(shot)
        for button in rows:
            found, bounds = button.compute_bounds(popup)
            assert found
            x = round(bounds.get_x() + bounds.get_width() * .60)
            y = round(bounds.get_y() + bounds.get_height() * .78)
            surface = frame.at(x, y)
            assert max(surface[:3]) < 88 and (len(surface) == 3 or surface[3] == 255), (title, surface)

            def children(widget):
                yield widget
                child = widget.get_first_child()
                while child:
                    yield from children(child)
                    child = child.get_next_sibling()

            for child in children(button):
                color = child.get_style_context().get_color()
                rgb = tuple(round(component * 255) for component in (color.red, color.green, color.blue))
                assert min(rgb) >= 235 and contrast(rgb, surface[:3]) > 7, (title, rgb, surface)
        # The popover consumes Escape in its own key controller.
        yield from QA.chord(self, "Esc")
        assert not popup.get_mapped()

    def check_cyrillic_tape(self):
        tape = self.typing_text
        font = Pango.FontDescription.from_string(tape.TEXT_FONT)
        font.set_absolute_size(42 * Pango.SCALE)
        resolved = tape.get_pango_context().load_font(font)
        assert resolved and resolved.describe().get_family() == "DejaVu Sans Mono"
        latin = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"
        cyrillic = "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя"
        features = Pango.AttrList()
        # Older PyGObject releases do not safely marshal the borrowed
        # PangoAnalysis.font in a LayoutIter. Disabling fallback exercises
        # the configured face directly and fails on any missing character.
        features.insert(Pango.attr_fallback_new(False))
        advances = []
        for text in (latin, cyrillic):
            layout = tape.layout(text, font)
            layout.set_attributes(features)
            assert layout.get_unknown_glyphs_count() == 0
            advances.append(layout.get_size()[0] / len(text))
        assert advances[0] == advances[1], advances

    def captured_arcade(self, name):
        filename = out / (name + ".png")
        self.capture_widget_png(filename, self.typing_arcade)
        return Picture(filename)

    def type_character(self):
        progress = self.state["progressDone"]
        key = self.state["key"]
        if not key:
            char = self.state["after"][0]
            language = self.state["wantedLayout"].lower()
            key = "Space" if char == " " else next(
                ("Shift+" if shift else "") + cap["key"]
                for row in self.library["keyboard"] for cap in row
                for shift in ("", "Shift") if cap[language + shift] == char)
        yield from self.chord(key)
        assert self.state["progressDone"] == progress + 1

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        assert self.mode == "dashboard" and not self.window.has_css_class("reference-light")
        yield from self.dark_popup(self.navigation_menu, tuple(self.navigation.values()), "262-dark-sections")
        yield from self.dark_popup(self.navigation_menu, tuple(self.utility_actions.values()), "264-dark-tools")

        yield from self.chord("Alt+2")
        yield from self.select(self.typing_catalog_tabs["EN"])
        assert not self.window.has_css_class("reference-light")
        yield from self.landmark("262-en-switch")
        yield from self.select(self.typing_catalog_tabs["RU"])
        assert not self.window.has_css_class("reference-light")
        yield from self.landmark("264-ru-switch")
        yield from self.select(self.typing_catalog_tabs["free"])
        yield from self.select(self.practice_language_buttons["RU"])
        yield from self.os_layout("RU")
        yield from self.select(self.typing_rows["lesson:reading-ru-words"])
        assert self.workout == "typing" and not self.window.has_css_class("reference-light")
        self.check_cyrillic_tape()
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        yield from self.select(self.typing_catalog_tabs["exams"])
        yield from self.select(self.typing_rows["exam:ru-letters"])
        assert self.state["examTimed"] and self.window.has_css_class("reference-light")
        settings = self.window.get_settings()
        settings.set_property("gtk-enable-animations", True)
        for _ in range(10):
            yield
        idle = self.captured_arcade("262-light-desk")
        blank = idle.at(idle.width // 2, idle.height // 6)
        assert min(blank[:3]) >= 235 and (len(blank) == 3 or blank[3] == 255), blank
        width, height = idle.width, idle.height
        assert self.typing_arcade.scene == "typing-exam-active"
        # Both headlands and the small warm beacon are visible on the light horizon.
        for left, right in ((0, width // 4), (width * 3 // 4, width)):
            artwork = idle.region(left, height * 8 // 10, right, height)
            assert sum(max(p[:3]) < 208 for p in artwork) > 400
        light = idle.region(width * 4 // 5, height * 8 // 10, width, height)
        assert sum(p[0] - p[2] > 35 for p in light) > 5
        yield from self.landmark("262-light-lesson")
        assert not self.guide.get_mapped() and not self.page.has_css_class("typing-aids")
        assert self.typing_tape_frame.get_mapped() and self.typing_timer.get_mapped()

        for _ in range(12):
            yield from self.type_character()
        assert self.typing_arcade.ambient_frame is not None
        assert any(event[0] == "milestone" and event[5] for event in self.typing_arcade.events)
        motion = self.captured_arcade("262-light-milestone")
        hues = set()
        for pixel in motion.region(0, height // 4, width, height * 8 // 10):
            hue, saturation, value = colorsys.rgb_to_hsv(*(c / 255 for c in pixel[:3]))
            if saturation > .25 and value < .92:
                hues.add(round(hue * 10) % 10)
        assert len(hues) >= 3, hues

        settings.set_property("gtk-enable-animations", False)
        yield from self.type_character()
        assert self.typing_arcade.ambient_frame is None
        assert self.typing_arcade.events and not self.typing_arcade.events[-1][5]
        print("PASS dark menu contrast, Cyrillic font, light exam desk, multicolor milestone and reduced motion",
              flush=True)


if __name__ == "__main__":
    faulthandler.enable()
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = VisualPractice()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
