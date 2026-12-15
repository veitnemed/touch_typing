"""Exercise the timed Live controls with real GTK key delivery and verify clock."""
import os
import subprocess
import time
from pathlib import Path
from test_selection_live_x11 import EditorWindow
from test_preview2_native import QA
from test_selection_live import source_gestures
from test_field_live_x11 import FieldWindow
from test_field_assignments import guided


class TimedLive(EditorWindow):
    def __init__(self):
        super().__init__()
        if os.getenv("PRACTICE_COMPACT"): self.window_size = (960, 600)

    def do_activate(self):
        QA.do_activate(self)

    def call(self, operation, **payload):
        if operation == "selection-start":
            payload.update(seed=13, verifyClock=True)
        return super().call(operation, **payload)

    def wait_time(self, seconds):
        until = time.monotonic() + seconds
        while time.monotonic() < until: yield

    def exercise(self):
        out = Path(os.environ["TOUCH_TYPING_QA_OUTPUT"])
        self.focus_window()
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            self.navigate("home")
            for _ in range(20): yield
            self.open_reference_module("code")
            for _ in range(20): yield
            assert self.mode == "selection-catalog"
            assert set(self.live_duration_controls) == {"ten", "one"}
            assert self.live_duration_controls["one"].grab_focus()
            yield from self.chord("Space")
            assert self.live_practice_seconds == 0
            self.capture_widget_png(out / f"duration-catalog-{scale}.png")
            yield from self.tab_to_card(self.selection_training_cards["selection-tabs"])
            yield from self.until(lambda: self.mode == "selection-live")
            view = self.selection
            if view.demo_active: yield from self.chord("F7")
            assert not view.state.get("practice")
            for solved in range(4):
                if view.state["active"]: yield from self.chord("RCtrl+Tab")
                before = view.state
                for gesture in source_gestures(before): yield from self.chord(gesture)
                yield from self.chord("LCtrl+Tab")
                yield from self.chord("RCtrl+V")
                assert view.state["solved"] == solved + 1
            assert not view.state["finished"] and view.state["scriptNumber"] == 2
            assert not view.state.get("stageComplete")
            assert view.state.get("completedProject") and "Enter — следующий проект" not in view.feedback.get_label()
            self.capture_widget_png(out / f"duration-project-transition-{scale}.png")
            yield from self.chord("Esc")
            yield from QA.chord(self, "Esc")
            yield from self.until(lambda: self.mode == "selection-catalog")
            assert self.live_duration_controls["ten"].grab_focus()
            yield from self.chord("Space")
            assert self.live_practice_seconds == 600
            yield from self.tab_to_card(self.selection_training_cards["selection-tabs"])
            yield from self.until(lambda: self.mode == "selection-live")
            view = self.selection
            if view.demo_active: yield from self.chord("F7")
            for gesture in source_gestures(view.state): yield from self.chord(gesture)
            assert view.state["practice"]["running"]
            before_demo = view.state["practice"]["remaining"]
            yield from self.chord("F7")
            assert view.demo_active
            self.call("selection-test-clock", milliseconds=1000)
            yield from self.wait_time(.8)
            assert view.state["practice"]["remaining"] == before_demo
            yield from self.chord("F7")
            assert not view.demo_active
            original_render = view.render
            redraws = []
            def count_render(state):
                redraws.append(state)
                return original_render(state)
            view.render = count_render
            advanced = self.call("selection-test-clock", milliseconds=3000)
            assert advanced and advanced["practice"]["remaining"] <= 597
            yield from self.wait_time(1.7)
            assert view.state["practice"]["remaining"] <= 597
            assert not redraws, "clock-only updates reconstructed the editor"
            self.capture_widget_png(out / f"duration-editor-active-{scale}.png")
            yield from self.chord("Esc")
            assert view.state["paused"]
            actions = view.panel.get_last_child()
            finish = next(child for child in iterate(actions) if getattr(child, "get_label", lambda: None)() == "Завершить")
            finish.emit("clicked")
            assert view.state["finished"] and view.state["practice"]["done"]
            self.capture_widget_png(out / f"duration-editor-result-{scale}.png")
            yield from self.chord("Esc")
            yield from self.until(lambda: self.mode == "selection-catalog")
            yield from self.tab_to_card(self.selection_training_cards["field-code-02"])
            yield from self.until(lambda: self.mode == "selection-live")
            view = self.selection
            if view.demo_active: yield from self.chord("F7")
            yield from self.chord("LAlt+2")
            assert view.state["practice"]["running"]
            redraws = []
            original_redraw = view.canvas.redraw
            def count_canvas():
                redraws.append(True); return original_redraw()
            view.canvas.redraw = count_canvas
            advanced = self.call("selection-test-clock", milliseconds=3000)
            assert advanced and advanced["practice"]["remaining"] <= 597
            yield from self.wait_time(1.7)
            assert view.state["practice"]["remaining"] <= 597 and not redraws
            self.capture_widget_png(out / f"duration-field-active-{scale}.png")
            first_session = view.state["session"]
            view.csv_scroll["sentinel"] = 42
            view.canvas.desktop.field_scroll["sentinel"] = 42
            for _ in range(125):
                yield from FieldWindow.sequence(self, *guided(view.state))
                if view.state["practice"]["completed"]: break
            assert view.state["practice"]["completed"] == 1
            assert view.state["session"] != first_session and not view.demo_active
            assert "sentinel" not in view.csv_scroll and "sentinel" not in view.canvas.desktop.field_scroll
            assert view.state["practice"]["lastResult"] and view.last_practice_notice
            self.capture_widget_png(out / f"duration-field-next-{scale}.png")
            yield from self.chord("Esc")
            assert view.state["paused"] and len(view.pause_actions()) == 5
            yield from self.chord("Tab")
            assert view.pause_selection == 1
            yield from self.chord("Enter")
            assert view.state["finished"] and view.state["practice"]["done"]
            assert view.practice_result_layer.get_visible()
            self.capture_widget_png(out / f"duration-field-result-{scale}.png")
            yield from self.chord("Esc")
            yield from self.until(lambda: self.mode == "selection-catalog")
            yield from self.tab_to_card(self.selection_training_cards["night-express"])
            yield from self.until(lambda: self.mode == "selection-live")
            view = self.selection
            if view.demo_active: yield from self.chord("F7")
            yield from self.chord("LCtrl+Enter")
            assert view.state["practice"]["running"] and view.state["solved"] == 1
            yield from self.chord("Esc")
            assert view.state["paused"] and len(view.pause_actions()) == 5
            yield from self.chord("Tab"); yield from self.chord("Enter")
            assert view.state["finished"] and view.state["practice"]["done"]
            self.capture_widget_png(out / f"duration-express-result-{scale}.png")
            previous_session = view.state["session"]
            yield from self.chord("Enter")
            assert not view.state["finished"] and view.state["session"] == previous_session
            yield from self.chord("Esc"); yield from self.chord("Tab"); yield from self.chord("Enter")
            assert view.state["finished"]
            assert view.practice_result_controls["repeat"].grab_focus()
            yield from self.chord("Enter")
            assert not view.state["finished"] and view.state["session"] != previous_session
            if view.demo_active: yield from self.chord("F7")
            yield from self.chord("LCtrl+Enter")
            assert view.state["practice"]["running"]
            self.call("selection-test-clock", milliseconds=600000)
            yield from self.until(lambda: view.state["finished"] and view.state["practice"]["done"])
            assert view.practice_result_layer.get_visible()
            yield from self.chord("Esc")
            yield from self.until(lambda: self.mode == "selection-catalog")
            yield from QA.chord(self, "Esc")
            assert self.mode == "home"
            # A live log still updates in the single-assignment mode.
            self.open_reference_module("terminal")
            for _ in range(10): yield
            assert self.live_duration_controls["one"].grab_focus()
            yield from self.chord("Space")
            self.terminal_course_choices["practice"].emit("clicked")
            yield from self.tab_to_card(self.selection_training_cards["field-terminal-02"])
            yield from self.until(lambda: self.mode == "selection-live")
            view = self.selection
            if view.demo_active: yield from self.chord("F7")
            yield from FieldWindow.text_line(self, view, "grep -F 'WAIT ' dispatch.log > review/pending.txt")
            yield from FieldWindow.text_line(self, view, "tail -f dispatch.log")
            assert view.state["following"] and not view.state.get("practice")
            self.call("selection-test-clock", milliseconds=1600)
            yield from self.until(lambda: any(line.startswith("23:04 READY") for line in view.state["history"]))
            self.capture_widget_png(out / f"duration-live-log-{scale}.png")
            yield from self.chord("LCtrl+C")
            assert not view.state["following"] and view.state["solved"] == 3
            yield from self.chord("Esc")
            yield from QA.chord(self, "Esc")
            yield from self.until(lambda: self.mode == "selection-catalog")
            yield from QA.chord(self, "Esc")
            assert self.mode == "home"
        print("PASS Live 10-minute controls, project transition, editor, field and live-log polling", flush=True)


def iterate(parent):
    child = parent.get_first_child()
    while child:
        yield child
        child = child.get_next_sibling()


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = TimedLive(); code = app.run([])
    raise SystemExit(1 if app.smoke_failure else code)
