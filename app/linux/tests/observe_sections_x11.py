"""Exercise only keyboard transitions in our own Xvfb process and synthetic profile."""
import subprocess

from test_preview2_native import QA
from test_selection_live_x11 import EditorWindow


class NavigationSampler(EditorWindow):
    def key_pressed(self, controller, keyval, code, modifiers):
        before = self.mode
        held = sorted(self.control_keycodes)
        handled = super().key_pressed(controller, keyval, code, modifiers)
        if code in (10, 11, 64, 37, 21):
            print("DOWN", code, str(modifiers), before, "->", self.mode, "held", held, "handled", handled, flush=True)
        return handled

    def key_released(self, controller, keyval, code, modifiers):
        handled = super().key_released(controller, keyval, code, modifiers)
        if code in (10, 11, 64, 37, 21):
            print("UP", code, str(modifiers), self.mode, "held", sorted(self.control_keycodes), flush=True)
        return handled

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        for n, label in enumerate(("LAlt+1", "LAlt+2", "LAlt+1", "LAlt+2", "LCtrl+LAlt+1", "LAlt+1")):
            if n == 2:
                self.ui_scale.set_percent(125)
                yield from self.os_layout("EN")
            yield from QA.chord(self, label)
            print("Section switch", n, label, self.mode, flush=True)
        yield from QA.chord(self, "LAlt+0")
        yield from self.tab_to_card(self.dashboard_cards["home"])
        yield from self.tab_to_card(self.home_cards["code"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from self.choose_one_assignment()
        for layout in ("RU", "EN"):
            yield from self.os_layout(layout)
            for part in ("LCtrl+F", "F", "3", "Enter"):
                yield from QA.chord(self, part)
            print("QUERY", layout, self.catalog_search.entry.get_text(), self.catalog_search.summary.get_text(),
                  "focus", self.selection_training_cards["field-code-11"].has_focus(), flush=True)
            yield from self.proof("query-" + layout.lower(), 125)
            assert self.selection_training_cards["field-code-11"].has_focus()
            assert self.layout == layout and self.catalog_search.entry.get_text() == ("а3" if layout == "RU" else "f3")
            assert ("«f3»" in self.catalog_search.summary.get_text()) == (layout == "RU")
            yield from QA.chord(self, "Esc")
            assert not self.catalog_search.entry.get_text()
        yield from self.os_layout("RU")
        for key in ("LCtrl+F", "F", "3", "Enter", "Enter"):
            yield from QA.chord(self, key)
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        assert self.selection.state["lessonId"] == "field-code-11"
        yield from self.proof("journal-from-ru", 125)
        print("PASS RU keyboard opened field-code-11 with a literal Cyrillic query", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = NavigationSampler()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
