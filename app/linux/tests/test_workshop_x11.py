"""Walk the new VS Code path using ordinary GTK, XTest and a disposable profile."""
import subprocess
from unittest.mock import patch

from test_desktop_289_x11 import DesktopWindow
from test_editor_workshop import LESSONS, gestures
from selection_live import ArtifactArt
from test_preview2_native import QA
from test_typing_mixed_native import out
from gi.repository import GdkPixbuf, Gtk


def children(widget):
    for child in widget:
        yield child
        yield from children(child)


def action(panel, label):
    return next(button for button in children(panel)
                if isinstance(button, Gtk.Button) and (button.get_label() or "").startswith(label))


class Workshop(DesktopWindow):
    def proof(self, name):
        for _ in range(5):
            yield
        self.capture_widget_png(out / f"{name}-{self.scale}.png")

    def walkthrough(self, lesson, desktop):
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.editor.get_mapped())
        view = self.selection
        start = view.state
        assert start["lessonId"] == lesson and start["waitingForInput"]
        assert start["solved"] == 0 and not start["errors"] and not start["hint"]
        self.inside(view.progress_row)
        yield from self.proof(lesson)
        if lesson == "diagnostics":
            yield from self.chord("Tab")
            assert view.pause_button.has_focus()
            yield from self.chord("LShift+Tab")
            assert view.editor.has_focus() and not view.state["paused"]
            assert view.state["errors"] == 0 and view.state["waitingForInput"]
            yield from self.chord("LShift+Tab")
            yield from self.chord("Space" if self.scale == 125 else "Enter")
            yield from self.until(lambda: view.state["paused"])
            yield from self.chord("Enter")
            yield from self.until(lambda: not view.state["paused"])
            assert view.state["errors"] == 0 and view.state["waitingForInput"]
        if lesson == "quick-open":
            for _ in range(2):
                yield from self.chord("LCtrl+P")
                assert view.picker.get_mapped() and view.state["solved"] == 1
                yield from self.chord("LShift+1")
                assert view.state["picker"]["query"] == "!", view.state["picker"]
                yield from self.chord("Backspace")
                yield from self.chord("X")
                yield from self.chord("X")
                assert view.state["picker"]["query"] == ("чч" if desktop == "windows" else "xx")
                assert view.state["picker"]["selected"] == -1
                yield from self.chord("Esc")
                assert not view.state["picker"] and not view.state["paused"]
            yield from self.chord("Esc")
            assert view.state["paused"]
            yield from self.activate(action(view.panel, "Продолжить"))
            yield from self.until(lambda: not view.state["paused"])
            yield from self.chord("LCtrl+P")
            yield from self.proof("picker")
        else:
            yield from self.chord("F1")
            assert view.hint.get_mapped() and view.state["hint"]
            yield from self.chord("F1")
            assert not view.state["hint"]
        for step in range(view.state["solved"], 20):
            if view.state["stageComplete"]:
                assert view.terminal.get_visible()
                assert view.terminal_output.get_label() == view.state["output"]
                if step == 4:
                    yield from self.proof(lesson + "-completed-project")
                yield from self.chord("Enter")
            assert not view.state["hint"] and view.state["solved"] == step
            for key in gestures(view.state, desktop):
                if key == "," and desktop == "windows":
                    key = "LShift+/"  # the 125% walkthrough uses the real Russian XKB layout
                if lesson == "run-cells" and step == 1 and key == "RCtrl+Enter":
                    yield from self.chord("Tab")
                    assert view.pause_button.has_focus()
                yield from self.chord(key)
            assert view.state["solved"] == step + 1, (lesson, step, view.state["task"], view.state["feedback"])
            assert sum(s.has_css_class("done") for s in view.segments) == step + 1
            if lesson != "run-cells" and not view.state["finished"]:
                card = view.state["artifact"]
                if view.terminal.get_visible():
                    assert view.terminal_output.get_label() == card["detail"]
                    assert (view.artifact_art.step, view.artifact_art.kind) == (card["step"], card["kind"])
                if lesson == "definitions" and step == 1:
                    caller = view.state["files"][0]
                    assert caller["caret"] == start["files"][0]["caret"]
                    assert caller["caret"] < caller["focusStart"] and "курсор" in view.state["task"]
                if step == 1:
                    yield from self.proof(lesson + "-halfway")
            if lesson == "run-cells" and step == 1:
                assert view.chart.get_mapped() and len(view.state["chart"]) == 5
                yield from self.proof("first-samples")
        report = view.state["report"]
        assert report["accuracy"] == 100 and not report["errors"] and report["saved"]
        assert len(view.report_project_buttons) == 5
        assert view.report_project_buttons[-1].has_css_class("active")
        assert view.report_preview.get_last_child().get_label() == report["projects"][-1]["code"]
        yield from self.proof(lesson + "-result")
        for i, button in enumerate(view.report_project_buttons):
            yield from self.activate(button)
            yield from self.until(lambda: button.has_css_class("active"))
            assert view.report_preview.get_last_child().get_label() == report["projects"][i]["code"]
            artwork = [item for item in children(view.report_preview) if isinstance(item, ArtifactArt)]
            if lesson == "run-cells":
                assert not artwork
            else:
                job = report["projects"][i]
                assert len(artwork) == 1 and artwork[0].kind == job["artifact"]["kind"] and artwork[0].step == 4
                assert job["output"] in {c.get_label() for c in children(view.report_preview) if isinstance(c, Gtk.Label)}
            assert sum(b.has_css_class("active") for b in view.report_project_buttons) == 1
            assert view.state["session"] == start["session"]
        stats = next(c for c in view.panel if isinstance(c, Gtk.Expander))
        yield from self.activate(stats)
        yield from self.until(stats.get_expanded)
        assert stats.get_child().get_mapped()
        if view.state["nextLesson"]:
            next_id = view.state["nextLesson"]["id"]
            yield from self.activate(action(view.panel, "Следующий урок"))
            yield from self.until(lambda: self.selection is not view)
            assert self.selection.state["lessonId"] == next_id
        else:
            yield from self.activate(action(view.panel, "Повторить"))
            yield from self.until(lambda: view.state["session"] != start["session"])
            assert not view.state["solved"] and view.state["lessonId"] == lesson
            yield from self.chord("Esc")
            yield from self.chord("Esc")
            assert self.mode == "selection-catalog"
            assert all(item["best"] for item in self.selection_catalog["selection"]["lessons"][1:])
            yield from self.proof("completed-list")

    def exercise(self):
        self.focus_window()
        for scale, layout, desktop in ((100, "EN", "ubuntu"), (125, "RU", "windows")):
            self.scale = scale
            self.ui_scale.set_percent(scale)
            yield from self.os_layout(layout)
            yield from QA.chord(self, "Alt+1")
            yield from self.until(lambda: self.mode == "home")
            yield from self.activate(self.live_os_choices[desktop])
            yield from self.until(lambda: self.lab_desktop_profile() == desktop)
            yield from self.activate(self.home_cards["code"])
            assert self.mode == "selection-catalog"
            assert [k for k, card in self.selection_training_cards.items() if card.is_sensitive()] == (
                [f"field-code-{i:02}" for i in range(2, 11)] + ["night-express"] + list(LESSONS))
            yield from self.proof("catalog")
            yield from self.activate(self.selection_training_cards["run-cells"])
            for lesson in LESSONS[1:]:
                yield from self.walkthrough(lesson, desktop)
        print("PASS XTest: 200 scored steps, 50 project results, repeated Escape, hints and retry.", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = Workshop()
    # Minimal Ubuntu installations can draw GTK and Cairo without an SVG loader.
    # Run the entire catalog and both chart states under that constraint.
    load = GdkPixbuf.PixbufLoader.new_with_type

    def without_svg(kind):
        if kind == "svg":
            raise RuntimeError("An optional SVG loader is not installed")
        return load(kind)

    with patch.object(GdkPixbuf.PixbufLoader, "new_with_type", without_svg):
        status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
