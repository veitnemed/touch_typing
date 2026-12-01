"""Exercise the arcade catalog and effects with real keys on disposable X11."""
import math
import os

from gi.repository import Gtk
from test_typing_cycles_native import TypingCycles, out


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
        yield from self.chord("Alt+2")
        yield from self.choose(self.typing_catalog_tabs["EN"])
        assert self.typing_catalog_tabs["course"].has_css_class("selected")
        cards = [self.typing_rows[mode] for mode in self.typing_section_modes["EN"][:4]]
        bounds = [card.compute_bounds(self.window)[1] for card in cards]
        assert len({rect.get_y() for rect in bounds}) == 1
        assert all(card.has_css_class("training-card") for card in cards)
        assert all(90 <= rect.get_height() <= rect.get_width() for rect in bounds)
        assert all(rect.get_x() + rect.get_width() <= self.window.get_width() for rect in bounds)
        yield from self.landmark(f"arcade-course-{width}")

        yield from self.choose(self.typing_catalog_tabs["free"])
        assert self.COMMAND_MODES <= self.typing_rows.keys()
        assert all(self.typing_rows[mode].get_mapped() and self.typing_rows[mode].has_css_class("training-card")
                   for mode in ("Bilingual", "Project", "Hotkeys"))
        assert not self.course_languages.get_mapped()
        yield from self.landmark(f"arcade-practice-{width}")
        self.save_typing_error_pause(0)
        yield from self.choose(self.typing_rows["WordsEN"])
        assert self.navigation["typing"].has_css_class("active")
        assert self.typing_progress.has_css_class("arcade-tone-0")
        yield from self.chord("1")
        assert self.state["errors"] == 1 and self.state["progressDone"] == 0
        assert self.typing_arcade.events[-1][0] == "miss"
        yield from self.type_words(1)
        assert self.typing_arcade.events[-1][0] == "hit"
        total = self.state["progressTotal"]
        first, second = math.ceil(total * .31), math.ceil(total * .71)
        yield from self.type_words(first - 1)
        assert self.typing_progress.has_css_class("arcade-tone-1")
        yield from self.type_words(second - first)
        assert self.typing_progress.has_css_class("arcade-tone-2")
        self.capture_widget_png(out / f"arcade-playing-{width}.png")

        yield from self.chord("Esc")
        assert self.paused and self.state["progressDone"] == second
        yield from self.chord("Esc")
        assert not self.workout and not self.library["typing"].get("draft")
        assert self.typing_section == "free"
        self.toggle_reference_theme()
        yield from self.landmark(f"arcade-practice-light-{width}")
        settings = Gtk.Settings.get_default()
        animate = settings.get_property("gtk-enable-animations")
        settings.set_property("gtk-enable-animations", False)
        try:
            yield from self.choose(self.typing_rows["Hotkeys"])
            assert self.state["progressDone"] == 0 and self.state["expectedKind"] == "command"
            yield from self.chord("+".join(self.state["expectedKeys"]))
            assert self.state["progressDone"] == 1
            assert self.typing_arcade.events[-1][0] == "command" and not self.typing_arcade.events[-1][5]
            self.capture_widget_png(out / f"arcade-command-light-{width}.png")
        finally:
            settings.set_property("gtk-enable-animations", animate)
        print(f"PASS arcade GTK {width}×{height}: unified typing, meter phases, three effects and reduced motion", flush=True)


if __name__ == "__main__":
    application = ArcadeCatalog()
    application.run([])
    raise SystemExit(bool(application.smoke_failure))
