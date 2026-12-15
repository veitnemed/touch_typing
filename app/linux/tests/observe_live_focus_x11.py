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

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        assert self.mode == "dashboard" and self.smoke is None
        yield from self.reach("dashboard", self.dashboard_cards["home"])
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "home" and self.home_cards["code"].get_mapped())
        yield from self.proof("entry", 100)
        yield from self.reach("first", self.home_cards["code"])
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "selection-catalog" and self.catalog_search.entry.get_mapped())
        yield from self.proof("catalog", 100)
        print("Focus path catalog", self.focus_name(), flush=True)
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
        yield from QA.chord(self, "Alt+0")
        yield from self.until(lambda: self.mode == "dashboard")
        yield from self.reach("back-to-dashboard", self.dashboard_cards["home"])


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = FollowFocus()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
