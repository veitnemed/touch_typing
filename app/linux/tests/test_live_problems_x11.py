"""Exercise the editor Problems tree with native keys and real engine snapshots."""
import copy
import json
import os
import subprocess
import time
from pathlib import Path

from test_selection_live_x11 import EditorWindow
from test_preview2_native import QA


class ProblemsWindow(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.getenv("PROBLEMS_SMALL") == "1" else (1672, 941)

    def call(self, operation, **payload):
        if operation == "selection-start" and payload.get("id") == "diagnostics":
            payload["seed"] = 13
        return super().call(operation, **payload)

    def capture(self, label):
        for _ in range(8):
            yield
        self.capture_widget_png(Path(os.environ["TOUCH_TYPING_QA_OUTPUT"]) / (label + ".png"))

    def assert_selected_visible(self, view):
        selected = view.problems_selected
        assert selected and selected.has_css_class("selected")
        ok, bounds = selected.compute_bounds(view.problems_rows)
        assert ok
        adjustment = view.problems_scroll.get_vadjustment()
        assert bounds.get_y() >= adjustment.get_value() - 1
        assert bounds.get_y() + bounds.get_height() <= adjustment.get_value() + adjustment.get_page_size() + 1

    def exercise(self):
        scale = int(os.getenv("PROBLEMS_SCALE", "125"))
        profile = os.getenv("PROBLEMS_PROFILE", "ubuntu")
        self.ui_scale.set_percent(scale)
        self.focus_window(); self.navigate("home")
        for _ in range(15): yield
        yield from self.activate(self.live_os_choices[profile])
        yield from self.until(lambda:self.lab_desktop_profile() == profile)
        self.live_practice_seconds = 0
        self.navigate("selection-live", selection_id="diagnostics")
        yield from self.until(lambda:self.mode == "selection-live" and self.selection.state)
        view = self.selection
        state = view.state
        assert isinstance(state.get("problems"), dict), state
        assert not state["problems"]["open"]
        assert not view.problems_panel.get_visible() and view.editor.get_cursor_visible()
        print("PROBLEMS", profile, scale, "fitted", self.ui_scale.factor,
              "start", json.dumps(state["problems"], ensure_ascii=False), flush=True)
        yield from self.capture("01-closed")

        if os.getenv("PROBLEMS_NEGATIVE") == "1":
            yield from QA.chord(self, "LCtrl+LShift+M")
            yield from self.until(lambda:(view.state.get("problems") or {}).get("focus") == "problems")
            yield from QA.chord(self, "End")
            yield from QA.chord(self, "Enter")
            assert view.state["errors"] == 1 and view.state["solved"] == 0
            yield from self.capture("negative-wrong-file")
            yield from QA.chord(self, "F1")
            assert view.state.get("hint")
            yield from self.capture("negative-hint")
            yield from QA.chord(self, "LCtrl+LShift+M")
            yield from self.until(lambda:(view.state.get("problems") or {}).get("focus") == "problems")
            yield from QA.chord(self, "LCtrl+LShift+M")
            yield from self.until(lambda:not (view.state.get("problems") or {}).get("open"))

        original = copy.deepcopy(view.state)
        yield from QA.chord(self, "F7")
        yield from self.until(lambda:view.demo_active)
        demo_saw_panel = False
        last_index = -1
        deadline = time.monotonic() + 25
        while view.demo_active:
            assert time.monotonic() < deadline, "F7 did not complete"
            if view.demo.index != last_index:
                last_index = view.demo.index
                frame = view.demo.state or {}
                model = frame.get("problems") or {}
                print("DEMO", last_index, json.dumps(model, ensure_ascii=False), flush=True)
                if model.get("open"):
                    demo_saw_panel = True
                    yield from self.capture("02-f7-panel-" + str(last_index))
                    assert view.problems_panel.get_visible()
                    assert not view.side_panel.get_visible() and not view.terminal.get_visible()
                    if model.get("focus") == "problems":
                        assert not view.editor.get_cursor_visible()
                        selected = next((r for r in model.get("rows", []) if r.get("id") == model.get("selected")), {})
                        if selected.get("kind") == "problem":
                            assert frame.get("active") == selected.get("fileIndex")
                            document = frame["files"][frame["active"]]["text"]
                            start = sum(len(part) for part in document.splitlines(keepends=True)[:selected["line"]-1])
                            assert view.buffer.get_iter_at_offset(start).has_tag(view.buffer.get_tag_table().lookup("problem-context"))
            yield
        assert demo_saw_panel, "F7 did not show the Problems tree"
        for key in ("session", "files", "active", "problems", "solved", "errors"):
            assert view.state.get(key) == original.get(key), key
        assert not view.problems_panel.get_visible()

        yield from QA.chord(self, "LCtrl+LShift+M")
        yield from self.until(lambda:(view.state.get("problems") or {}).get("focus") == "problems")
        assert view.state["problems"]["open"] and view.problems_panel.get_visible()
        assert not view.editor.get_cursor_visible()
        assert (view.state["solved"],view.state["errors"]) == (original["solved"],original["errors"])
        yield from QA.chord(self, "Home")
        yield from QA.chord(self, "Down")
        tree = view.state["problems"]
        selected = next(row for row in tree["rows"] if row["id"] == tree["selected"])
        assert selected["kind"] == "problem", tree
        assert view.state["active"] == selected["fileIndex"]
        assert view.problems_selected and view.problems_selected.has_css_class("keyboard-focus")
        source = view.state["files"][selected["fileIndex"]]["text"]
        parts = source.splitlines(keepends=True)
        line_start = sum(len(part) for part in parts[:selected["line"]-1])
        context = view.buffer.get_tag_table().lookup("problem-context")
        marker = view.buffer.get_tag_table().lookup("problem-marker")
        assert view.buffer.get_iter_at_offset(line_start).has_tag(context)
        content = parts[selected["line"]-1].rstrip("\r\n")
        assert any(view.buffer.get_iter_at_offset(line_start+i).has_tag(marker) for i in range(len(content)))
        yield from self.capture("03-problem-selected")
        self.assert_selected_visible(view)
        before_errors = tree["errors"]
        before_solved = view.state["solved"]
        assert before_solved == original["solved"]

        # Interrupt an optional F7 while the tree owns focus and return to it.
        tree_before = copy.deepcopy(view.state["problems"])
        files_before = copy.deepcopy(view.state["files"])
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda:view.state.get("paused"))
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda:not view.state.get("paused"))
        assert view.state["problems"] == tree_before and view.state["files"] == files_before
        assert not view.editor.get_cursor_visible() and view.problems_selected.has_css_class("keyboard-focus")
        yield from QA.chord(self, "F7")
        yield from self.until(lambda:view.demo_active)
        yield from QA.chord(self, "F7")
        yield from self.until(lambda:not view.demo_active)
        assert view.state["problems"] == tree_before and view.state["files"] == files_before
        assert not view.editor.get_cursor_visible() and view.problems_selected.has_css_class("keyboard-focus")
        self.assert_selected_visible(view)

        yield from QA.chord(self, "Enter")
        yield from self.until(lambda:(view.state.get("problems") or {}).get("focus") == "editor")
        assert view.problems_panel.get_visible() and view.editor.get_cursor_visible()
        assert view.problems_selected and not view.problems_selected.has_css_class("keyboard-focus")
        yield from self.capture("04-editor-focused")
        yield from QA.chord(self, "Left")
        yield from QA.chord(self, ",")
        yield from self.until(lambda:(view.state.get("problems") or {}).get("errors", before_errors) < before_errors)
        assert view.state["solved"] > before_solved
        assert all(row.get("id") != selected["id"] for row in view.state["problems"]["rows"])
        yield from self.capture("05-fixed")

        # The second real demonstration reaches a genuine zero-problem frame.
        preserved = copy.deepcopy(view.state)
        yield from QA.chord(self, "F7")
        yield from self.until(lambda:view.demo_active)
        found_empty = False
        last_index = -1
        deadline = time.monotonic() + 25
        while view.demo_active:
            assert time.monotonic() < deadline, "second F7 did not complete"
            if view.demo.index != last_index:
                last_index = view.demo.index
                frame = view.demo.state or {}
                model = frame.get("problems") or {}
                if model.get("open") and model.get("errors") == 0 and not model.get("rows"):
                    found_empty = True
                    yield from self.capture("06-f7-empty")
                    assert view.problems_panel.get_visible()
                    assert view.problems_rows.get_first_child().get_label() == "Проблем не найдено"
            yield
        assert found_empty, "F7 did not show the actual empty project"
        for key in ("session", "files", "active", "problems", "solved", "errors"):
            assert view.state.get(key) == preserved.get(key), key

        # Open the same tree again, then toggle it shut from its own focus.
        yield from QA.chord(self, "LCtrl+LShift+M")
        yield from self.until(lambda:(view.state.get("problems") or {}).get("focus") == "problems")
        self.assert_selected_visible(view)
        yield from QA.chord(self, "LCtrl+LShift+M")
        yield from self.until(lambda:not (view.state.get("problems") or {}).get("open"))
        assert not view.problems_panel.get_visible() and view.editor.get_cursor_visible()
        print("PASS Problems GTK X11", profile, scale, flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = ProblemsWindow(); status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
