"""Follow the on-screen teaching examples with real keyboard input in GTK."""
import os
import subprocess
import time

from test_field_live_x11 import FieldWindow
from test_preview2_native import QA


class BasicsWindow(FieldWindow):
    def demo_frame(self, view, step):
        yield from self.until(lambda: view.demo_active and view.demo.index >= step)
        deadline = time.monotonic() + .27
        while time.monotonic() < deadline:
            yield
        self.inside(view.demo_panel)
        assert not view.state["solved"] and view.state["waitingForInput"]
        assert view.state["session"] != view.demo_state["session"]

    def lesson(self, number, scale, name):
        view = self.selection
        start = view.state
        print(name, number, scale, flush=True)
        assert start["lessonId"] == f"field-basics-{number:02}"
        assert start["coach"]["number"] == number and start["coach"]["shell"] == name
        assert not view.demo_active
        if number == 1:
            cue = start["coach"].get("entryCue") or ""
            assert cue and "pwd" in cue and "F1" in cue and "F7" in cue, start["coach"]
            assert view.canvas.feedback.get_label() == cue
            self.inside(view.canvas.feedback)
            layout = view.canvas.feedback.get_layout()
            assert layout.get_pixel_size()[1] <= view.canvas.feedback.get_height()
            yield from self.proof(f"{name}-entry-cue", scale)
            yield from self.chord("F1")
            assert view.canvas.feedback.get_label() == view.state["hint"]
            assert cue not in view.canvas.feedback.get_label()
            yield from self.proof(f"{name}-entry-f1", scale)
            yield from self.chord("F1")
            assert view.canvas.feedback.get_label() == cue
        yield from self.chord("F7")
        yield from self.demo_frame(view, 0)
        if number == 1:
            yield from self.proof(f"{name}-intro", scale)
            yield from self.demo_frame(view, 1)
            assert view.demo_state["input"] in ("p", "pw") and not view.state["input"]
            yield from self.demo_frame(view, 3)
            assert view.demo_state["input"] == "pwd" and not view.state["input"]
            yield from self.proof(f"{name}-typing", scale)
            yield from self.chord("F7")
            assert not view.demo_active and not view.state["input"]
            yield from self.chord("F7")
            yield from self.demo_frame(view, 0)
            yield from self.chord("P")
            assert not view.demo_active and view.state["input"] == "p"
            yield from self.sequence("W", "X", "Enter")
            assert view.state["failed"] and view.state["errors"] == 1 and not view.state["solved"]
            assert view.state["coach"]["command"] == "pwd"
            assert cue not in view.canvas.feedback.get_label()
            yield from self.proof(f"{name}-error", scale)
            yield from self.sequence("Up", "Backspace", "D", "Enter")
            assert view.state["solved"] == 1 and not view.state["input"]
            yield from self.chord("F7")
            yield from self.until(lambda: view.demo_active)
            assert view.state["solved"] == 1
            yield from self.chord("Esc")
            assert view.state["paused"] and not view.demo_active and not view.demo.timer
            yield from self.chord("Enter")
            assert not view.state["paused"] and view.state["solved"] == 1
            next_cue = view.state["coach"].get("entryCue") or ""
            assert next_cue and view.canvas.feedback.get_label() == next_cue
            yield from self.proof(f"{name}-second-cue", scale)
        else:
            yield from self.chord("F7")
            assert not view.demo_active

        canvas = view.canvas
        for solved in range(view.state["solved"], start["total"]):
            assert view.state["solved"] == solved
            coach = view.state["coach"]
            if (coach.get("guided") and not coach.get("recall") and coach.get("entryCue")
                    and not view.state.get("hint") and not view.state.get("failed")
                    and not view.state.get("taskErrors")):
                assert canvas.feedback.get_label() == coach["entryCue"]
                self.inside(canvas.feedback)
            if not coach["command"]:
                assert coach["recall"]
                assert not coach.get("entryCue")
                assert not view.canvas.feedback.get_label() or bool(view.state.get("hint"))
                yield from self.chord("F1")
                coach = view.state["coach"]
                assert coach["help"] and coach["command"]
            self.inside(canvas.task)
            assert canvas.task.get_label()
            if number in (1, 3, 10) and solved == 2:
                yield from self.proof(f"{name}-lesson-{number:02}", scale)
            yield from self.text_line(view, coach["command"])
            assert view.state["solved"] == solved + 1, (name, number, solved, coach, view.state["feedback"])
        assert view.state["saved"] and view.state["finished"]
        assert view.canvas.desktop.scene.get("_fieldFinished") is True
        yield from self.check_completed_walkthrough(view, canvas.coach_demo_button)
        assert canvas.coach_catalog.get_mapped() == bool(view.state["coach"]["nextId"])
        for action, key in ((canvas.coach_next, "Enter"), (canvas.coach_repeat, "Ctrl+R"),
                            (canvas.coach_catalog, "Esc")):
            if action is canvas.coach_catalog and not view.state["coach"]["nextId"]:
                continue
            assert action.get_mapped() and action.get_sensitive()
            assert key in action.get_label(), (key, action.get_label())
            self.inside(action)
        assert not canvas.coach_enter.get_mapped() and not canvas.coach_help.get_mapped()
        assert canvas.coach_command.get_label() == view.state["coach"]["keys"]
        if number in (1, 10):
            yield from self.proof(f"{name}-finish-{number:02}", scale)

    def exercise(self):
        self.focus_window()
        for desktop, name, scale in (("ubuntu", "Bash", 100), ("windows", "PowerShell", 125)):
            if os.environ.get("FIELD_DESKTOP", desktop) != desktop:
                continue
            scale = int(os.environ.get("FIELD_SCALE", scale))
            self.ui_scale.set_percent(scale)
            yield from self.os_layout("EN")
            yield from QA.chord(self, "LAlt+1")
            yield from self.until(lambda: self.mode == "home")
            yield from self.activate(self.live_os_choices[desktop])
            yield from self.until(lambda: self.lab_desktop_profile() == desktop)
            yield from self.tab_to_card(self.home_cards["terminal"])
            yield from self.until(lambda: self.mode == "selection-catalog")
            yield from self.choose_one_assignment()
            assert self.terminal_course_tab == "basics"
            assert len(self.selection_training_cards) == 10
            yield from self.proof(f"{name}-lessons", scale)
            yield from self.activate(self.terminal_course_choices["practice"])
            assert "field-terminal-01" in self.selection_training_cards
            assert len(self.selection_training_cards) == 10
            yield from self.proof(f"{name}-practice", scale)
            yield from self.activate(self.terminal_course_choices["basics"])
            yield from self.tab_to_card(self.selection_training_cards["field-basics-01"])
            yield from self.until(lambda: self.mode == "selection-live")
            total = 10 if self.full == "basics" else 2
            for number in range(1, total+1):
                yield from self.lesson(number, scale, name)
                previous = self.selection.state["session"]
                if number == total and total < 10:
                    yield from self.chord("LCtrl+R")
                    yield from self.until(lambda: self.selection.state["session"] != previous)
                    assert self.selection.state["lessonId"] == f"field-basics-{number:02}"
                    yield from self.sequence("Esc", "Left")
                    yield from QA.chord(self, "Enter")
                elif number == 10:
                    # Return leaves the keyboard grab before its release.
                    yield from QA.chord(self, "Enter")
                else:
                    yield from self.chord("Enter")
                    yield from self.until(lambda: self.selection.state["session"] != previous)
            yield from self.until(lambda: self.mode == "selection-catalog")
            assert "field-basics-01" in self.selection_training_cards
            section = next(c for c in self.selection_catalog["classes"] if c["id"] == "terminal")
            assert all(c["best"] for c in section["terminalLessons"][:total])
            assert not any(c["best"] for c in section["assignments"])
            yield from QA.chord(self, "Esc")
            yield from self.until(lambda: self.mode == "home")
            yield from QA.chord(self, "LAlt+2")
        print("PASS terminal basics, demonstrations, hints, keyboard and records", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = BasicsWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
