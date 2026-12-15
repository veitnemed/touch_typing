"""Follow the focus from the initial dashboard to and from a real editor card."""
import subprocess

from test_selection_live_x11 import EditorWindow
from test_preview2_native import QA


class FollowFocus(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (1200, 680)

    def focus_name(self):
        control = self.window.get_focus()
        if control is None:
            return "none"
        for group in ("dashboard_cards", "home_cards", "live_os_choices", "selection_training_cards",
                      "live_duration_controls"):
            for name, card in (getattr(self, group, {}) or {}).items():
                if control is card:
                    return name
        return type(control).__name__

    def reach(self, label, card):
        stops = [self.focus_name()]
        for _ in range(36):
            if card.has_focus():
                break
            yield from QA.chord(self, "Tab")
            stops.append(self.focus_name())
        print("Focus path", label, stops, flush=True)
        assert card.has_focus(), (label, stops)
        self.inside(card)
        expected = {"dashboard": 2, "first": 2}.get(label, 0)
        assert len(stops) - 1 == expected, (label, stops, expected)

    @staticmethod
    def caption(widget):
        if widget.has_css_class("selection-card-status"):
            return widget.get_label()
        for child in widget:
            found = FollowFocus.caption(child)
            if found:
                return found

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        assert self.mode == "dashboard" and self.smoke is None
        yield from self.reach("dashboard", self.dashboard_cards["home"])
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "home" and self.home_cards["code"].get_mapped())
        yield from self.proof("entry", 100)
        assert self.caption(self.home_cards["code"]) == "Тренировки 0/11 · Навыки 0/6"
        assert self.caption(self.home_cards["terminal"]) == "С нуля 0/10 · Практика 0/10"
        yield from self.reach("first", self.home_cards["code"])
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "selection-catalog" and self.catalog_search.entry.get_mapped())
        yield from self.proof("catalog", 100)
        yield from self.reach("format", self.live_duration_controls["ten"])
        yield from self.chord("LCtrl+F")
        for char in "ctrl+shift+m":
            yield from self.chord("LShift+=" if char == "+" else char.upper())
        yield from QA.chord(self, "Enter")
        assert self.selection_training_cards["diagnostics"].has_focus()
        yield from self.proof("issue-match", 100)
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        view = self.selection
        assert view.state["lessonId"] == "diagnostics" and not view.state.get("hint")
        yield from self.chord("F8")
        assert view.state["solved"] == 1 and not view.state["errors"]
        yield from self.proof("issue-found", 100)
        for key in ("Esc", "Tab", "Enter"):
            yield from QA.chord(self, key)
        yield from self.until(lambda: view.state["finished"])
        assert view.state["practice"]["skillsSaved"]
        yield from self.proof("saved", 100)
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from self.proof("lesson-return", 100)
        yield from self.reach("back-to-lesson", self.selection_training_cards["diagnostics"])
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "home")
        yield from self.proof("section-return", 100)
        yield from self.reach("back-to-section", self.home_cards["code"])
        assert self.caption(self.home_cards["code"]) == "Тренировки 0/11 · Навыки 0/6"
        yield from QA.chord(self, "Alt+0")
        yield from self.until(lambda: self.mode == "dashboard")
        yield from self.reach("back-to-dashboard", self.dashboard_cards["home"])
        yield from self.shrink_to_compact()
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "home" and self.home_cards["code"].get_mapped())
        yield from self.proof("entry", "compact")
        yield from self.reach("first", self.home_cards["code"])
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from self.choose_one_assignment()
        yield from self.os_layout("RU")
        for chord in ("LCtrl+F", "F", "3", "Enter"):
            yield from QA.chord(self, chord)
        assert self.catalog_search.entry.get_text() == "а3"
        assert "«f3»" in self.catalog_search.summary.get_text()
        assert self.selection_training_cards["field-code-11"].has_focus()
        assert self.layout == "RU"
        yield from self.proof("journal-ru", "compact")
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        assert self.selection.state["lessonId"] == "field-code-11"
        for chord in ("Esc", "Left", "Enter"):
            yield from QA.chord(self, chord)
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from self.proof("lesson-return", "compact")
        yield from self.reach("back-to-journal", self.selection_training_cards["field-code-11"])
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "home")
        yield from self.proof("section-return", "compact")
        yield from self.reach("back-to-section", self.home_cards["code"])


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = FollowFocus()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
