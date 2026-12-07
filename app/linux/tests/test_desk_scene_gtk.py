"""Read the actual GTK desk raster across sessions and motion settings."""
import os
import re
import subprocess
import time

from test_preview2_native import out
from test_typing_visuals_x11 import Picture, VisualPractice
from visuals import arcade_icon, desk_references
from gi.repository import Gdk, Graphene, Gtk


class DeskScene(VisualPractice):
    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.environ.get("NABIRASHKA_SMALL") == "1" else (1440, 900)

    @staticmethod
    def settle(seconds):
        deadline = time.monotonic() + seconds
        while time.monotonic() < deadline:
            yield

    @staticmethod
    def caption_pixels(picture, light, authored):
        if not authored:
            scale = min(picture.width / 1280, picture.height / 660)
            x, y, width, height = (31, 72, 64, 13) if light else (58, 26, 63, 29)
            top = picture.height - 145 * scale
            return tuple(picture.region(round(x * scale), round(top + y * scale),
                                        round((x + width) * scale), round(top + (y + height) * scale)))
        middle = picture.width // 2
        return tuple(picture.region(middle - 45, picture.height - 30, middle + 45, picture.height - 6))

    def verify_scene(self, label, stage, scene):
        assert stage.scene == scene
        atlas = Gdk.pixbuf_get_from_texture(arcade_icon("lesson-scene-" + scene))
        atlas_width, atlas_height = atlas.get_width(), atlas.get_height()
        assert (atlas_width, atlas_height) in ((320, 64), (1280, 256)) and atlas.get_has_alpha(), scene
        source_edge = atlas_width * 13 // 40
        pixels = atlas.get_pixels()
        alpha_rows = [pixels[offset + 3:offset + atlas_width * 4:4]
                      for offset in range(0, atlas_height * atlas.get_rowstride(), atlas.get_rowstride())]
        assert all(not any(row[source_edge:atlas_width - source_edge]) for row in alpha_rows), scene
        if atlas_width == 1280:
            assert any(row and set(row) - {0, 255} for row in alpha_rows), scene

        # Render the whole widget allocation even when there is no opaque canvas.
        path = out / (label + ".png")
        paintable = Gtk.WidgetPaintable.new(stage)
        deadline = time.monotonic() + 1.25
        while True:
            width, height = stage.get_width(), stage.get_height()
            snapshot = Gtk.Snapshot()
            paintable.snapshot(snapshot, width, height)
            node = snapshot.to_node()
            if node or time.monotonic() >= deadline:
                break
            yield
        viewport = Graphene.Rect().init(0, 0, width, height)
        assert node and self.window.get_renderer().render_texture(node, viewport).save_to_png(str(path)), label
        picture = Picture(path)
        assert (picture.width, picture.height) == (width, height)
        band_height = round(145 * min(width / 1280, height / 660))
        edge_width = round(band_height * 104 / 64)
        top = height - band_height

        def rgba(pixel):
            alpha = pixel[3] if len(pixel) == 4 else 255
            return tuple(component * alpha // 255 for component in pixel[:3]) + (alpha,)

        background = rgba(picture.at(0, 0))
        assert background[3] == (255 if stage.desk and stage.sample else 0), label

        def artwork_pixels(left, upper, right, lower):
            # The independent accent halo can tint the clear area by up to 17 RGB levels.
            return sum(max(abs(a - b) for a, b in zip(rgba(pixel), background)) > 20
                       for pixel in picture.region(left, upper, right, lower))

        assert artwork_pixels(0, top - 4, width, top) == 0, label
        assert artwork_pixels(edge_width + 1, top, width - edge_width - 1, height - 31) == 0, label
        if stage.desk_reference:
            assert artwork_pixels(edge_width + 1, height - 31, width // 2 - 48, height) == 0, label
            assert artwork_pixels(width // 2 + 48, height - 31, width - edge_width - 1, height) == 0, label
        else:
            assert artwork_pixels(edge_width + 1, height - 31, width - edge_width - 1, height) == 0, label
        assert artwork_pixels(0, top, edge_width, height) > 400, label
        assert artwork_pixels(width - edge_width, top, width, height) > 400, label
        yield from self.landmark(label + "-window")

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        choices = desk_references()
        assert len(choices) == len(set(choices)) == 100
        assert all(re.fullmatch(r"[A-Z0-9-]{2,8}", label) for label in choices)
        assert "KALI" not in choices
        yield from self.chord("Alt+2")
        yield from self.select(self.typing_catalog_tabs["free"])
        authored = hasattr(self.typing_arcade, "scene")
        settings = self.window.get_settings()
        previous = None
        for locale in ("EN", "RU"):
            light = locale == "RU"
            yield from self.os_layout(locale)
            settings.set_property("gtk-enable-animations", True)
            if light:
                yield from self.select(self.typing_catalog_tabs["exams"])
                assert not self.window.has_css_class("reference-light")
                if authored:
                    yield from self.verify_scene("desk-exams-catalog", self.typing_arcade, "exams")
                    scroll = self.typing_origin_scroller.get_vadjustment()
                    end = scroll.get_upper() - scroll.get_page_size()
                    if end > 0:
                        scroll.set_value(end)
                        yield from self.landmark("desk-exams-catalog-footer")
                        scroll.set_value(0)
                yield from self.select(self.typing_catalog_tabs["RU"])
                mode = "exam:ru-letters"
            else:
                yield from self.select(self.practice_language_buttons["EN"])
                mode = "lesson:reading-en-words"
            yield from self.select(self.typing_rows[mode])
            assert self.workout == "typing" and self.window.has_css_class("reference-light") == light
            stage = self.typing_arcade
            if authored:
                yield from self.verify_scene(f"desk-{locale.lower()}-workout", stage, "exam-active" if light else "text")
            label = stage.desk_reference
            assert label in choices and label != previous
            previous = label
            yield from self.settle(.3)
            static = self.captured_arcade(f"270-desk-{locale.lower()}-still")
            caption = self.caption_pixels(static, light, authored)
            day, night = ((66, 64, 70), (27, 20, 35)) if authored else ((69, 94, 101), (10, 11, 21))
            fill = day if light else night
            tolerance = 12 if authored else 4
            assert sum(max(abs(x - y) for x, y in zip(pixel[:3], fill)) <= tolerance for pixel in caption) > 100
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
            if authored:
                assert stage.scene == ("exams" if light else None)

        if not authored:
            print("PASS original desk scenes, isolated ambient motion and reduced motion", flush=True)
            return
        yield from self.os_layout("EN")
        yield from self.select(self.typing_catalog_tabs["free"])
        for mode, scene in (("CodeAssist", "code"), ("GitBasics", "git")):
            yield from self.select(self.typing_rows[mode])
            assert self.workout == "typing"
            yield from self.verify_scene(f"desk-{scene}", self.typing_arcade, scene)
            yield from self.chord("Esc")
            yield from self.chord("Esc")
        assert self.typing_arcade.scene is None
        self.navigate("shortcuts")
        yield from self.chord("F5")
        assert self.workout == "shortcuts"
        yield from self.verify_scene("desk-hotkeys", self.shortcut_arcade, "exams")
        print("PASS authored scene routing, clear mode transitions, lower artwork, ambient motion and reduced motion",
              flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = DeskScene()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
