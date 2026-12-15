"""First launch from the package, keyboard-only steps printed in its README."""
import subprocess

from test_live_navigation_x11 import NavigationAuditWindow
from test_preview2_native import QA
from test_selection_live_x11 import EditorWindow
from test_catalog_return_x11 import FollowFocus


class QuickStart(NavigationAuditWindow):
    production = True
    # Exercise the real initial catalog and journal generator, without a seed.
    call = EditorWindow.call

    def __init__(self):
        super().__init__()
        self.window_size = (1200, 680)

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        assert self.smoke is None and self.mode == "dashboard"
        assert self.dashboard_cards["typing"].has_focus()
        for target in ("shortcut-presets", "home"):
            yield from QA.chord(self, "Tab")
            assert self.dashboard_cards[target].has_focus()
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "home")
        assert self.lab_desktop_profile() == "ubuntu"
        yield from self.tab_to_card(self.home_cards["code"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from self.choose_one_assignment()
        yield from self.journal(100)
        assert self.selection_training_cards["field-code-11"].has_focus()
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "home" and self.home_cards["code"].has_focus())
        assert FollowFocus.caption(self.home_cards["code"]) == "Тренировки 1/11 · Навыки 0/6"
        yield from self.proof("guide-journal-complete", 100)
        yield from QA.chord(self, "Alt+0")
        yield from self.until(lambda: self.mode == "dashboard")
        assert self.dashboard_cards["home"].has_focus()
        print("PASS quick start from README: Tab Tab Enter, f3, two Enters, two journals, save, return", flush=True)

    def open(self, lesson):
        assert lesson == "field-code-11"
        for key in ("LCtrl+F", "F", "3"):
            yield from self.chord(key)
        assert self.catalog_search.entry.get_text().lower() == "f3"
        yield from QA.chord(self, "Enter")
        assert self.mode == "selection-catalog" and self.selection_training_cards[lesson].has_focus()
        yield from self.proof("guide-journal-match", 100)
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        assert self.selection.state["lessonId"] == lesson and self.selection.state["solved"] == 0
        yield from self.proof("guide-journal-start", 100)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = QuickStart()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
