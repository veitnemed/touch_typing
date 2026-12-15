"""Check real F7 HUD replacement, scene bounds and input restoration on X11."""

import copy
import os
import subprocess
import time
from pathlib import Path

from test_field_live_x11 import FieldWindow


class DemoHud(FieldWindow):
    def call(self, operation, **payload):
        if operation == "selection-start":
            payload.update(seed=13, verifyClock=True)
        return super().call(operation, **payload)

    def shot(self, name):
        for _ in range(6):
            yield
        self.capture_widget_png(Path(os.environ["TOUCH_TYPING_QA_OUTPUT"]) / (name + ".png"))

    def bounds(self, widget):
        ok, r = widget.compute_bounds(self.window)
        assert ok
        return r.get_x(), r.get_y(), r.get_width(), r.get_height()

    def stable(self, view):
        s = view.state
        return {
            key: copy.deepcopy(s.get(key))
            for key in ("session", "scene", "task", "input", "solved", "errors", "clipboard")
        }

    def exercise(self):
        self.ui_scale.set_percent(int(os.getenv("F7_HUD_SCALE", "100")))
        self.focus_window()
        self.navigate("home")
        for _ in range(12):
            yield
        self.open_reference_module("code")
        self.live_practice_seconds = 600
        for name, ident in (("ordinary", "field-code-07"), ("story", "field-night-01")):
            yield from self.check_workspace(name, ident)
        print("F7 HUD scale", os.getenv("F7_HUD_SCALE"), "fitted", self.ui_scale.factor, flush=True)

    def check_workspace(self, name, ident):
        self.navigate("selection-live", selection_id=ident)
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        view = self.selection
        canvas = view.canvas
        assert bool(view.state.get("story")) == (name == "story")
        yield from self.chord("F1")
        for _ in range(8):
            yield
        before = self.stable(view)
        assert canvas.task.get_label() and view.state.get("hint")
        assert canvas.feedback.get_visible() and view.state["hint"] in canvas.feedback.get_label(), (
            name,
            view.state.get("hint"),
            canvas.feedback.get_label(),
        )
        visible_hint = canvas.feedback.get_label()
        yield from self.shot(name + "-before")
        yield from self.chord("F7")
        yield from self.until(lambda: view.demo_active and view.demo.panel.get_mapped())
        demo = view.demo
        assert canvas.hud_content.get_opacity() == 0 and not canvas.hud_content.get_can_target()
        assert demo.action.get_label() and demo.skip_button.get_mapped()
        stage = self.bounds(canvas.stage)
        hud = self.bounds(canvas.hud_overlay)
        panel = self.bounds(demo.panel)
        assert stage[1] + stage[3] <= hud[1] + 1, (name, stage, hud, panel)
        assert panel[1] >= hud[1] - 1 and panel[1] + panel[3] <= hud[1] + hud[3] + 1, (
            stage,
            hud,
            panel,
        )
        self.inside(demo.skip_button)
        self.inside(demo.action)
        assert self.stable(view) == before
        yield from self.shot(name + "-demo-0")
        yield from self.until(lambda: demo.index >= 1)
        assert demo.keys.get_label() and demo.action.get_label()
        yield from self.shot(name + "-demo-key")
        self.inside(demo.skip_button)
        self.inside(demo.action)
        yield from self.until(lambda: demo.index >= 2 or not demo.active)
        if demo.active:
            yield from self.shot(name + "-demo-change")
        if demo.active:
            yield from self.chord("F7")
        yield from self.until(lambda: not view.demo_active)
        assert (
            not demo.panel.get_visible()
            and canvas.hud_content.get_opacity() == 1
            and canvas.hud_content.get_can_target()
        )
        assert self.stable(view) == before and canvas.feedback.get_label() == visible_hint
        yield from self.shot(name + "-restored")
        yield from self.chord("F1")
        for _ in range(6):
            yield
        assert not canvas.feedback.get_visible(), canvas.feedback.get_label()
        yield from self.chord("F7")
        yield from self.until(lambda: view.demo_active)
        if name == "ordinary":
            yield from self.chord("F8")
            assert not view.demo_active and view.state["solved"] == 1
            deadline = time.monotonic() + 2.2
            while time.monotonic() < deadline:
                yield
            assert view.state["solved"] == 1 and not canvas.feedback.get_visible()
            yield from self.chord(",")
            assert view.state["errors"] >= 1
            yield from self.shot(name + "-error")
            yield from self.chord("F7")
            yield from self.until(lambda: view.demo_active)
            for _ in range(3):
                if view.state["paused"]:
                    break
                yield from self.chord("Esc")
            assert view.state["paused"] and not view.demo_active
            yield from self.shot(name + "-paused")
            yield from self.chord("Enter")
            yield from self.until(lambda: not view.state["paused"])
            assert view.state["solved"] == 1 and view.state["errors"] >= 1
            yield from self.shot(name + "-resumed")
        else:
            yield from self.chord("Esc")
            assert view.state["paused"] and not view.demo_active
            yield from self.chord("Enter")
            yield from self.until(lambda: not view.state["paused"])
            after = self.stable(view)
            assert all(
                after[k] == before[k]
                for k in ("session", "scene", "task", "input", "solved", "errors", "clipboard")
            )
            assert not canvas.feedback.get_visible()
            yield from self.shot(name + "-resumed")
        print("PASS", name, "F7 single HUD, exact scene and pause", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = DemoHud()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
