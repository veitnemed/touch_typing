"""Unseeded production GTK route from the main card to the next real JSON pair."""
import json
import subprocess

from diagnostic_gestures import correction, diagnostic_gestures
from test_preview2_native import QA
from test_selection_live_x11 import EditorWindow


class DiagnosticRoute(EditorWindow):
    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        assert self.mode == "dashboard" and self.smoke is None
        yield from self.tab_to_card(self.dashboard_cards["home"])
        yield from self.until(lambda: self.mode == "home" and self.home_cards["code"].get_mapped())
        assert self.lab_desktop_profile() == "ubuntu"
        yield from self.tab_to_card(self.home_cards["code"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        assert self.live_practice_seconds == 600
        yield from self.tab_to_card(self.selection_training_cards["diagnostics"])
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        view = self.selection
        first = view.state["session"]
        assert not view.demo_active and not view.state.get("hint")
        projects = set()
        for step in range(40):
            state = view.state
            assert state["practice"]["solved"] == step, (step, state["task"], state["feedback"])
            assert not view.side_panel.get_visible() and not view.preview.get_visible()
            if step % 4 == 0:
                projects.add(state['scriptTitle'])
            if step == 20:
                assert state["session"] != first and state["practice"]["completed"] == 1
                assert not state["paused"] and not state["finished"]
            if step == 21:
                assert correction(state["task"]) in ("]", "LShift+;")
                yield from self.proof("second-pair", 100)
                yield from self.chord(",")
                assert view.state["files"] == state["files"] and view.state["errors"] == 1
                yield from QA.chord(self, "F7")
                yield from self.until(lambda: view.demo_active)
                yield from QA.chord(self, "F7")
                yield from self.until(lambda: not view.demo_active)
                assert view.state["files"] == state["files"] and view.state["active"] == state["active"]
                assert view.input_widget().has_focus()
            for key in diagnostic_gestures(view.state):
                yield from self.chord(key)
            assert view.state["practice"]["solved"] == step + 1, (step, view.state["task"], view.state["feedback"])
            if step == 23:
                assert len(json.loads(view.state["completedProject"]["code"])) == 2
                yield from self.proof("repaired-pair", 100)
        assert len(projects) == 10 and view.state["practice"]["completed"] == 2
        assert view.state["practice"]["errors"] == 1
        yield from self.chord("Esc")
        yield from self.until(lambda: view.state["paused"])
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from self.tab_to_card(self.selection_training_cards["diagnostics"])
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        assert self.selection.state["session"] not in (first, view.state["session"])
        assert self.selection.state["practice"]["solved"] == 0
        print("PASS Ubuntu production profile: dashboard, Live, VS Code, 40 actions in ten projects, correction, F7 and fresh return", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = DiagnosticRoute()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
