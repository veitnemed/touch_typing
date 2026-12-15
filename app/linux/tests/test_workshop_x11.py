"""Walk the new VS Code path using ordinary GTK, XTest and a disposable profile."""
import subprocess
from catalog_expectations import CODE_MISSIONS
from unittest.mock import patch

from test_selection_live_x11 import EditorWindow
from test_editor_workshop import LESSONS, gestures
from selection_live import ArtifactArt, WorkshopChart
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


class Workshop(EditorWindow):
    def proof(self, name):
        for _ in range(5):
            yield
        self.capture_widget_png(out / f"{name}-{self.scale}.png")

    def walkthrough(self, lesson, desktop):
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.input_widget().get_mapped())
        view = self.selection
        start = view.state
        assert start["lessonId"] == lesson and start["waitingForInput"]
        assert start["solved"] == 0 and not start["errors"] and not start["hint"]
        self.check_editor_status(view.info_overlay, view.editor_row, view.task, view.pause_button, self.scale)
        self.inside(view.practice_status)
        assert view.practice_status.get_mapped() and view.practice_status.get_text() == "0/20"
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
            assert not view.state["hint"] and view.state["solved"] == step
            project = view.state["scriptTitle"]
            for key in gestures(view.state, desktop):
                # This walkthrough really uses Russian XKB. A right bracket
                # is unavailable there. Switch the real group for that edit.
                switch = key == "]" and desktop == "windows"
                if switch:
                    yield from self.os_layout("EN")
                elif desktop == "windows":
                    key = {",": "LShift+/", "LShift+;": "LShift+6"}.get(key, key)
                if lesson == "run-cells" and step == 1 and key == "RCtrl+Enter":
                    yield from self.chord("Tab")
                    assert view.pause_button.has_focus()
                if lesson == "definitions" and key == "F12":
                    origin = view.state["active"]
                    document = view.state["files"][origin]
                    caller = (origin, document["caret"], document["anchor"])
                yield from self.chord(key)
                if switch:
                    yield from self.os_layout("RU")
            assert view.state["solved"] == step + 1, (lesson, step, view.state["task"], view.state["feedback"])
            assert view.state["total"] == 20 and view.practice_status.get_text() == f"{step + 1}/20"
            if step < 19:
                assert view.practice_status.get_mapped() and view.practice_status.is_ancestor(view.info_overlay)
            else:
                assert not view.practice_status.get_mapped() and view.state["finished"]
            if (step + 1) % 4 == 0 and step < 19:
                receipt = view.state["completedProject"]
                assert receipt["title"] == project and receipt["output"] and receipt["code"]
                assert view.state["waitingForInput"] and not view.state["stageComplete"]
                assert view.state["scriptNumber"] == (step + 1) // 4 + 1
                if step == 3:
                    yield from self.proof(lesson + "-completed-project")
            if lesson != "run-cells" and not view.state["finished"]:
                card = view.state["artifact"]
                if view.terminal.get_visible():
                    assert view.terminal_output.get_label() == card["detail"]
                    assert (view.artifact_art.step, view.artifact_art.kind) == (card["step"], card["kind"])
                if lesson == "definitions" and step % 4 == 1:
                    active = view.state["active"]
                    returned = view.state["files"][active]
                    assert (active, returned["caret"], returned["anchor"]) == caller, (caller, returned)
                    assert any(file["focusStart"] >= 0 for file in view.state["files"])
                if step == 1:
                    yield from self.proof(lesson + "-halfway")
            if lesson == "run-cells" and step == 1:
                assert view.chart.get_mapped() and len(view.state["chart"]) == 5
                yield from self.proof("first-samples")
        report = view.state["report"]
        assert report["accuracy"] == 100 and not report["errors"] and report["saved"]
        assert len(view.report_project_buttons) == 5
        assert view.report_project_buttons[-1].has_css_class("active")
        labels = {c.get_label() for c in view.panel if isinstance(c, Gtk.Label)}
        assert report["headline"] in labels and report["outcome"] in labels
        assert report["projects"][-1]["title"] == view.report_preview.get_first_child().get_label()
        assert not view.report_preview.get_last_child().get_expanded()
        yield from self.proof(lesson + "-result")
        for i, button in enumerate(view.report_project_buttons):
            yield from self.activate(button)
            yield from self.until(lambda: button.has_css_class("active"))
            job = report["projects"][i]
            assert button.get_label() == f"{i + 1:02d}"
            assert job["title"] in button.get_tooltip_text()
            assert job["title"] == view.report_preview.get_first_child().get_label()
            assert job["output"] in {c.get_label() for c in view.report_preview if isinstance(c, Gtk.Label)}
            details = view.report_preview.get_last_child()
            assert isinstance(details, Gtk.Expander) and not details.get_expanded()
            yield from self.activate(details)
            yield from self.until(lambda: details.get_expanded() and details.get_child().get_mapped())
            code = details.get_child().get_last_child()
            assert code.get_mapped() and code.get_label() == job["code"]
            artwork = [item for item in children(details.get_child()) if isinstance(item, ArtifactArt)]
            charts = [item for item in details.get_child() if isinstance(item, WorkshopChart)]
            if lesson == "run-cells":
                assert not artwork
                assert len(charts) == 1 and charts[0].get_mapped()
                if i == 0:
                    yield from self.proof("result-chart")
            else:
                assert not charts
                assert len(artwork) == 1 and artwork[0].get_mapped()
                assert artwork[0].kind == job["artifact"]["kind"] and artwork[0].step == 4
                assert job["artifact"]["caption"] in {
                    c.get_label() for c in children(details.get_child()) if isinstance(c, Gtk.Label)
                }
            yield from self.activate(details)
            yield from self.until(lambda: not details.get_expanded())
            assert sum(b.has_css_class("active") for b in view.report_project_buttons) == 1
            assert view.state["session"] == start["session"]
        stats = next(c for c in view.panel if isinstance(c, Gtk.Expander))
        yield from self.activate(stats)
        yield from self.until(stats.get_expanded)
        assert stats.get_child().get_mapped()
        rows = [c.get_label() for c in children(stats.get_child())
                if isinstance(c, Gtk.Label) and c.has_css_class("selection-report-row")]
        assert len(rows) == len(report["byShortcut"]) > 0
        for line, item in zip(rows, report["byShortcut"]):
            assert f"Попыток {item['tasks']}" in line and "100%" in line
        if view.state["nextLesson"]:
            next_id = view.state["nextLesson"]["id"]
            next_button = action(view.panel, "Следующий урок")
            assert next_button.get_tooltip_text() == "Следующий урок · " + view.state["nextLesson"]["title"]
            yield from self.activate(next_button)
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
            yield from self.choose_one_assignment()
            assert [k for k, card in self.selection_training_cards.items() if card.is_sensitive()] == (
                CODE_MISSIONS + list(LESSONS))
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
