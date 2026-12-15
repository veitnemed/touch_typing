"""Visit all published Ubuntu Live cards with real keys on an unseeded packaged client."""
import json
import subprocess
import time

from catalog_expectations import CODE_CARDS, PUBLIC_COUNT
from test_preview2_native import QA, out
from test_selection_live_x11 import EditorWindow


def lessons(module):
    return CODE_CARDS if module == "code" else [f"field-{module}-{number:02}" for number in range(1, 11)]


class AllCards(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (1200, 680)
        self.visited = set()
        self.taps = 0

    def key(self, name):
        self.taps += 1
        yield from QA.chord(self, name)

    def enter(self, control):
        for _ in range(36):
            if control.has_focus():
                assert control.get_mapped() and control.is_sensitive()
                yield from self.key("Enter")
                return
            yield from self.key("Tab")
        raise AssertionError(("unreachable", control, self.window.get_focus()))

    @staticmethod
    def stable(view):
        return {k: view.state.get(k) for k in
                ("lessonId", "session", "solved", "errors", "task", "files", "hint", "input", "active")}

    def observe(self, group, ident):
        start = self.taps
        print("OPEN", ident, flush=True)
        yield from self.enter(self.selection_training_cards[ident])
        yield from self.until(lambda: self.mode == "selection-live" and self.selection and self.selection.state)
        view = self.selection
        assert view.state["lessonId"] == ident and view.state["solved"] == 0, view.state["lessonId"]
        assert view.state["task"] and not view.state.get("paused")
        yield from self.until(lambda: view.get_mapped() and self.window.get_focus() is not None)
        focused = self.window.get_focus()
        assert focused is view or focused.is_ancestor(view), (ident, focused)
        yield from self.key("F1")
        yield from self.until(lambda: view.state.get("hint"))
        before = self.stable(view)
        yield from self.proof(ident, 100)
        yield from self.key("F7")
        yield from self.until(lambda: view.demo_active and view.demo.panel.get_mapped())
        assert view.demo.action.get_label() and view.demo_state["session"] != before["session"]
        for _ in range(4):
            yield
        self.inside(view.demo.panel)
        if ident == lessons(group)[0]:
            yield from self.proof(ident + "-show", 100)
        yield from self.key("F7")
        yield from self.until(lambda: not view.demo_active)
        assert self.stable(view) == before and not view.demo.timer
        for _ in range(3):
            if view.state.get("paused"):
                break
            yield from self.key("F9" if view.state.get("app") == "terminal" else "Esc")
        assert view.state["paused"], ident
        yield from self.key("Esc")
        yield from self.until(lambda: self.mode == "selection-catalog")
        card = self.selection_training_cards[ident]
        yield from self.until(lambda: card.has_focus() and card.get_mapped())
        assert ident not in self.visited
        self.visited.add(ident)
        row = {"group": group, "id": ident, "keys": self.taps-start, "task": before["task"],
               "hint": before["hint"], "returned": card.has_focus()}
        with (out / "visits.jsonl").open("a", encoding="utf-8") as report:
            report.write(json.dumps(row, ensure_ascii=False) + "\n")
        print("BACK", ident, len(self.visited), row["keys"], flush=True)

    def exercise(self):
        started = time.monotonic()
        self.focus_window()
        yield from self.os_layout("EN")
        assert self.smoke is None and self.mode == "dashboard"
        assert self.dashboard_cards["typing"].has_focus()
        yield from self.enter(self.dashboard_cards["home"])
        yield from self.until(lambda: self.mode == "home")
        assert self.taps == 3 and self.lab_desktop_profile() == "ubuntu"
        for module in ("ubuntu", "chrome", "code", "terminal", "workday", "circle"):
            yield from self.enter(self.home_cards[module])
            yield from self.until(lambda: self.mode == "selection-catalog" and self.catalog_search.entry.get_mapped())
            if self.live_practice_seconds:
                yield from self.enter(self.live_duration_controls["one"])
            assert self.live_practice_seconds == 0
            for group in (("basics", "terminal") if module == "terminal" else (module,)):
                if group == "terminal":
                    yield from self.enter(self.terminal_course_choices["practice"])
                    yield from self.until(lambda: self.terminal_course_tab == "practice")
                available = [key for key, card in self.selection_training_cards.items() if card.is_sensitive()]
                assert available == lessons(group), (group, available)
                for ident in lessons(group):
                    yield from self.observe(group, ident)
            yield from self.key("Esc")
            yield from self.until(lambda: self.mode == "home" and self.home_cards[module].has_focus())
        yield from self.key("Alt+0")
        yield from self.until(lambda: self.mode == "dashboard" and self.dashboard_cards["home"].has_focus())
        assert len(self.visited) == PUBLIC_COUNT
        print("PASS ordinary cards", len(self.visited), "gestures", self.taps,
              "elapsed", round(time.monotonic()-started, 2), flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = AllCards()
    result = app.run([])
    raise SystemExit(1 if app.smoke_failure else result)
