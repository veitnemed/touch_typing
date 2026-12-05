"""Exercise the arcade catalog and effects with real keys on disposable X11."""
import math
import os

from gi.repository import Gtk
from test_typing_cycles_native import TypingCycles, out
from visuals import arcade_phase


class ArcadeCatalog(TypingCycles):
    def __init__(self):
        super().__init__()
        self.window_size = tuple(map(int, os.environ.get("TT_ARCADE_SIZE", "960x600").split("x")))

    def do_activate(self):
        super().do_activate()
        self.window.unmaximize()
        self.window.set_default_size(*self.window_size)

    def choose(self, button):
        assert button.grab_focus()
        yield from self.chord("Enter")

    def exercise(self):
        self.focus_window()
        width, height = self.window_size
        yield from self.landmark(f"arcade-home-{width}")
        assert not self.navigation["typing"].get_mapped()
        self.navigation_menu.grab_focus()
        yield from self.chord("Space")
        assert self.navigation_menu.get_popover().get_mapped()
        yield from self.choose(self.navigation["typing"])
        assert self.mode == "typing" and not self.navigation_menu.get_popover().get_mapped()
        yield from self.choose(self.typing_catalog_tabs["EN"])
        assert self.typing_catalog_tabs["course"].has_css_class("selected")
        cards = [self.typing_rows[mode] for mode in self.typing_section_modes["EN"][:4]]
        bounds = [card.compute_bounds(self.window)[1] for card in cards]
        assert len({rect.get_y() for rect in bounds}) == 1
        assert all(card.has_css_class("training-card") for card in cards)
        assert all(90 <= rect.get_height() < rect.get_width() for rect in bounds)
        assert all(rect.get_x() + rect.get_width() <= self.window.get_width() for rect in bounds)
        yield from self.landmark(f"arcade-course-{width}")

        yield from self.choose(self.typing_catalog_tabs["free"])
        assert self.COMMAND_MODES <= self.typing_rows.keys()
        assert all(self.typing_rows[mode].get_mapped() and self.typing_rows[mode].has_css_class("training-card")
                   for mode in ("Bilingual", "Project", "Hotkeys"))
        assert not self.course_languages.get_mapped()
        yield from self.landmark(f"arcade-practice-{width}")
        yield from self.choose(self.typing_rows["WordsEN"])
        assert self.navigation["typing"].has_css_class("active")
        position = self.state["progressDone"]
        self.typing_pause_menu.emit("clicked")
        for _ in range(12): yield
        assert self.typing_duration_layer.get_mapped() and self.paused, (self.workout, self.paused)
        yield from self.chord("Esc")
        assert not self.typing_duration_layer.get_mapped() and not self.paused
        self.typing_pause_menu.emit("clicked")
        assert self.typing_duration_options[0].grab_focus()
        yield from self.chord("Space")
        for _ in range(35):
            if not self.paused: break
            yield
        assert not self.paused and self.workout == "typing" and self.state["progressDone"] == position
        if not self.library["showKeys"]:
            yield from self.chord("F4")
        if not self.library["showHands"]:
            yield from self.chord("F7")
        if not self.library["showMistakeKey"]:
            self.hint_buttons["mistakes"].set_active(True)
        assert self.guide.board.get_mapped() and self.library["showMistakeKey"] and self.typing_error_pause_seconds() == 0
        assert self.typing_progress.has_css_class("arcade-tone-0")
        deck = self.guide.board
        assert deck.matebook and deck.cells["Fn"][0].get_mapped() and deck.cells["NumPad7"][0].get_mapped()
        assert deck.cells["NumPad7"][0].get_label() == "7\nHome"
        up = deck.cells["Up"][0].compute_bounds(deck)[1]
        down = deck.cells["Down"][0].compute_bounds(deck)[1]
        assert abs(up.get_x() - down.get_x()) < 1 and up.get_y() < down.get_y()
        background = self.typing_arcade.get_parent()
        assert background.get_child() is self.typing_arcade
        assert self.typing_arcade.get_next_sibling() is self.practice_content
        assert not self.typing_arcade.get_can_target()
        # Under a Cyrillic layout these physical home keys have different legends.
        # Their home marks and the error surface use physical positions.
        for home in ("F", "J"):
            assert self.guide.board.cells[home][0].has_css_class("anchor")
        wrong_key = "J" if self.state["after"].startswith("f") else "F"
        yield from self.chord(wrong_key)
        assert self.state["errors"] == 1 and self.state["progressDone"] == 0
        assert self.guide.board.cells[wrong_key][0].has_css_class("miss")
        assert sum(cell.has_css_class("miss") for cell, _ in self.guide.board.cells.values()) == 1
        assert self.typing_arcade.events[-1][0] == "miss"
        yield from self.type_words(1)
        assert not self.guide.board.cells[wrong_key][0].has_css_class("miss")
        assert self.typing_arcade.events[-1][0] == "hit"
        trails = Gtk.Snapshot()
        self.typing_arcade.draw_edge_trails(trails, 320, 90, "#947cdc", 1, .4, "hit")
        paintable = trails.to_paintable()
        assert paintable is not None and paintable.get_intrinsic_width() > 0
        total = self.state["progressTotal"]
        for phase in range(1, 5):
            boundary = phase / 5
            assert arcade_phase(boundary - .00001) == phase - 1 and arcade_phase(boundary) == phase
            stop = math.ceil(total * boundary)
            yield from self.type_words(stop - self.state["progressDone"])
            assert self.typing_progress.has_css_class(f"arcade-tone-{phase}")
            assert self.typing_text.phase == self.typing_arcade.tone == phase and self.typing_arcade.events[-1][1] == phase
        assert arcade_phase(1) == arcade_phase(2) == 4 and arcade_phase(-1) == 0
        self.capture_widget_png(out / f"arcade-playing-{width}.png")

        yield from self.chord("Esc")
        assert self.paused and self.state["progressDone"] == stop and self.typing_arcade.ambient_frame is None
        yield from self.chord("Esc")
        assert not self.workout and not self.library["typing"].get("draft")
        assert self.typing_section == "free"
        yield from self.choose(self.typing_catalog_tabs["course"])
        yield from self.choose(self.typing_catalog_tabs["RU"])
        yield from self.choose(self.typing_catalog_tabs["free"])
        assert not self.window.has_css_class("reference-light")
        yield from self.landmark(f"arcade-practice-dark-{width}")
        settings = Gtk.Settings.get_default()
        animate = settings.get_property("gtk-enable-animations")
        settings.set_property("gtk-enable-animations", False)
        try:
            yield from self.choose(self.typing_rows["Hotkeys"])
            assert self.state["progressDone"] == 0 and self.state["expectedKind"] == "command"
            yield from self.chord("+".join(self.state["expectedKeys"]))
            assert self.state["progressDone"] == 1
            assert self.typing_arcade.events[-1][0] == "command" and not self.typing_arcade.events[-1][5]
            assert self.typing_arcade.ambient_frame is None
            self.capture_widget_png(out / f"arcade-command-dark-{width}.png")
        finally:
            settings.set_property("gtk-enable-animations", animate)
        print(f"PASS arcade GTK {width}×{height}: unified typing, meter phases, three effects and reduced motion", flush=True)


if __name__ == "__main__":
    application = ArcadeCatalog()
    application.run([])
    raise SystemExit(bool(application.smoke_failure))
