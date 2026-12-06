"""Read the actual GTK desk raster across sessions and motion settings."""
import re
import subprocess
import time

from test_typing_visuals_x11 import VisualPractice
from visuals import desk_references


class DeskScene(VisualPractice):
    @staticmethod
    def settle(seconds):
        deadline = time.monotonic() + seconds
        while time.monotonic() < deadline:
            yield

    @staticmethod
    def caption_pixels(picture, light):
        scale = min(picture.width / 1280, picture.height / 660)
        x, y, width, height = (31, 72, 64, 13) if light else (58, 26, 63, 29)
        top = picture.height - 145 * scale
        return tuple(picture.region(
            round(x * scale), round(top + y * scale), round((x + width) * scale),
            round(top + (y + height) * scale)))

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        choices = desk_references()
        assert len(choices) == len(set(choices)) == 100
        assert all(re.fullmatch(r"[A-Z0-9-]{2,8}", label) for label in choices)
        assert "KALI" not in choices
        yield from self.chord("Alt+2")
        yield from self.select(self.typing_catalog_tabs["free"])
        settings = self.window.get_settings()
        previous = None
        for locale in ("EN", "RU"):
            light = locale == "RU"
            yield from self.os_layout(locale)
            settings.set_property("gtk-enable-animations", True)
            if light:
                yield from self.select(self.typing_catalog_tabs["exams"])
                yield from self.select(self.typing_catalog_tabs["RU"])
                mode = "exam:ru-letters"
            else:
                yield from self.select(self.practice_language_buttons["EN"])
                mode = "lesson:reading-en-words"
            yield from self.select(self.typing_rows[mode])
            assert self.workout == "typing" and self.window.has_css_class("reference-light") == light
            stage = self.typing_arcade
            label = stage.desk_reference
            assert label in choices and label != previous
            previous = label
            yield from self.settle(.3)
            static = self.captured_arcade(f"270-desk-{locale.lower()}-still")
            caption = self.caption_pixels(static, light)
            fill = (69, 94, 101) if light else (10, 11, 21)
            assert sum(max(abs(x - y) for x, y in zip(pixel[:3], fill)) <= 4 for pixel in caption) > 100
            assert sum(min(pixel[:3]) >= 185 for pixel in caption) > 8
            yield from self.type_character()
            yield from self.settle(.5)
            moving = self.captured_arcade(f"270-desk-{locale.lower()}-moving-a")
            yield from self.settle(.45)
            moved = self.captured_arcade(f"270-desk-{locale.lower()}-moving-b")
            assert stage.desk_reference == label and stage.ambient_frame is not None
            width, height = moved.width, moved.height
            assert any(a != b for a, b in zip(
                moving.region(width * 3 // 4, height * 4 // 5, width, height),
                moved.region(width * 3 // 4, height * 4 // 5, width, height)))
            assert all(a == b for a, b in zip(moving.region(0, 0, width, height // 4),
                                              moved.region(0, 0, width, height // 4)))
            settings.set_property("gtk-enable-animations", False)
            yield from self.settle(.3)
            reduced = self.captured_arcade(f"270-desk-{locale.lower()}-reduced")
            yield from self.settle(.25)
            assert stage.ambient_frame is None and not stage.tick_id
            assert stage.desk_reference == label
            assert reduced.data == self.captured_arcade(f"270-desk-{locale.lower()}-reduced-b").data
            yield from self.landmark(f"270-desk-{locale.lower()}-lesson")
            yield from self.chord("Esc")
            yield from self.chord("Esc")
            assert self.workout is None
        print("PASS two desk scenes, random session labels, isolated ambient motion and reduced motion", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = DeskScene()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
