"""Verify native GTK editor shortcuts in the verified, isolated application."""

import ast
import json
import os
import re
import subprocess

from test_field_live_x11 import FieldWindow
from test_preview2_native import QA
from diagnostic_gestures import correction
from test_selection_live_x11 import EditorWindow


def current_window(state):
    return next(window for window in state["scene"]["windows"] if window["active"])


def current_document(state):
    win = current_window(state)
    return win["tabs"][win["activeTab"]]


class NavigationAuditWindow(FieldWindow):
    seed = 13

    def call(self, operation, **payload):
        if operation == "selection-start":
            payload["seed"] = self.seed
        return EditorWindow.call(self, operation, **payload)

    def open(self, lesson):
        yield from self.tab_to_card(self.selection_training_cards[lesson])
        yield from self.until(
            lambda: self.mode == "selection-live" and self.selection.state["lessonId"] == lesson
        )

    def catalog(self, finished=False):
        if finished:
            yield from self.chord("Enter")
            yield from self.until(lambda: self.selection.state["solved"] == 0)
        yield from self.sequence("Esc", "Left")
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "selection-catalog")

    def overlay(self, view, name, scale, *, exact=False):
        before = view.state
        yield from QA.chord(self, "F7")
        yield from self.until(lambda: view.demo_active and view.demo_panel.get_mapped())
        assert (
            view.state["session"] != view.demo_state["session"] and view.state["solved"] == before["solved"]
        )
        if exact:
            assert view.demo_state["files"] == before["files"], (view.demo_state["files"], before["files"])
        self.inside(view.demo_panel)
        yield from self.proof(name, scale)
        yield from QA.chord(self, "F7")
        yield from self.until(lambda: not view.demo_active)
        assert all(view.state[key] == before[key] for key in ("session", "solved", "errors", "task"))

    def field_diagnostics(self, scale):
        yield from self.open("field-code-07")
        view = self.selection
        yield from self.overlay(view, "field-07-f7", scale)
        initial = current_window(view.state)
        initial_count = view.state['scene'].get('diagnosticProblemCount')
        assert initial_count == 4, initial_count
        assert initial["url"].endswith("brief.md")
        yield from self.chord("F8")
        first = current_window(view.state)
        assert (view.state["solved"], view.state["errors"]) == (1, 0) and first["url"] != initial["url"]
        issue = (first.get("fieldPage") or {}).get("activeIssue")
        assert issue and issue["position"] == first["bodyCursor"] and issue["number"] == 1 and issue["total"] == 4, issue
        assert issue["file"] == current_document(view.state)["title"] and issue["message"]
        for _ in range(8): yield
        geometry = view.canvas.desktop._code_issue_visible
        assert geometry and geometry["position"] == issue["position"], (issue, geometry)
        assert geometry["y"] > geometry["caret_y"] and geometry["y"] + geometry["height"] <= geometry["bottom"] + 1, geometry
        assert view.canvas.pause_button.get_label() == "Пауза"
        yield from self.proof("field-07-goto-from-brief", scale)
        saved_state = (first["url"], first["bodyCursor"], first["body"], issue.copy())
        yield from self.overlay(view, "field-07-f7-with-issue", scale)
        again = current_window(view.state)
        assert (again["url"], again["bodyCursor"], again["body"], again["fieldPage"]["activeIssue"]) == saved_state
        yield from self.chord("Esc")
        closed = current_window(view.state)
        assert not view.state["paused"] and not (closed.get("fieldPage") or {}).get("activeIssue")
        assert closed["bodyCursor"] == first["bodyCursor"] and closed["body"] == first["body"]
        assert "Esc" in view.canvas.pause_button.get_label()
        for _ in range(5): yield
        assert view.canvas.desktop._code_issue_visible is None
        yield from self.proof("field-07-closed-message", scale)
        session, solved = view.state["session"], view.state["solved"]
        yield from self.chord("F8")
        reopened = current_window(view.state)
        assert (reopened.get("fieldPage") or {}).get("activeIssue")
        assert view.state["session"] == session and view.state["solved"] == solved
        yield from self.proof("field-07-reopened-message", scale)
        current_caret = reopened["bodyCursor"]
        yield from self.chord("Left")
        moved = current_window(view.state)
        assert not (moved.get("fieldPage") or {}).get("activeIssue") and moved["bodyCursor"] != current_caret
        assert not view.state["paused"] and "Esc" in view.canvas.pause_button.get_label()
        # Repeat from a fresh lesson so the rest of the original navigation
        # regression traverses the same entire diagnostic queue.
        view.restart()
        yield from self.until(lambda:view.state and not view.state.get("finished") and view.state["solved"] == 0)
        yield from self.chord("F8")
        first = current_window(view.state)
        assert (first.get("fieldPage") or {}).get("activeIssue")
        yield from self.sequence("F8", "F8")
        other = current_window(view.state)
        assert other["url"] != first["url"] and (view.state["solved"], view.state["errors"]) == (1, 0)
        yield from self.proof("field-07-next-file", scale)
        yield from self.sequence("LShift+F8", "LShift+F8")
        before = current_window(view.state)
        assert before["url"] == first["url"] and before["bodyCursor"] == first["bodyCursor"]
        assert "двоеточие" in view.state["task"]
        yield from self.chord(",")
        assert view.state["failed"] and current_window(view.state)["body"] == before["body"]
        yield from self.proof("field-07-wrong-sign", scale)
        assert view.state['scene']['diagnosticProblemCount'] == initial_count
        diagnostics = (current_window(view.state).get('fieldPage') or {}).get('diagnostics') or []
        assert before['bodyCursor'] in diagnostics, (before['bodyCursor'], diagnostics)
        marks = view.canvas.desktop._code_diagnostics_visible
        assert any(mark[0] == before['bodyCursor'] for mark in marks), (diagnostics, marks)
        for _, _, _, line_y, line_height in marks:
            assert line_height >= 20 and line_y >= 0
        print('DIAGNOSTICS BEFORE', initial_count, diagnostics, marks, flush=True)
        yield from self.chord("LShift+;")
        after = current_window(view.state)
        pos = before["bodyCursor"]
        assert (
            after["body"] == before["body"][:pos] + ":" + before["body"][pos:] and view.state["solved"] == 2
        )
        assert view.state['scene']['diagnosticProblemCount'] == initial_count - 1
        assert not (after.get("fieldPage") or {}).get("activeIssue")
        assert "Esc" in view.canvas.pause_button.get_label()
        yield from self.proof("field-07-corrected-diagnostic", scale)
        assert view.canvas.hud_overlay.issues.get_label() == "3"
        print('DIAGNOSTICS AFTER', view.state['scene']['diagnosticProblemCount'], flush=True)
        yield from self.chord("LCtrl+Z")
        assert view.state['scene']['diagnosticProblemCount'] == initial_count
        yield from self.proof("field-07-undo-diagnostic", scale)
        assert view.canvas.hud_overlay.issues.get_label() == "4"
        assert any(mark[0] == before['bodyCursor'] for mark in view.canvas.desktop._code_diagnostics_visible)
        print('DIAGNOSTICS UNDO', view.state['scene']['diagnosticProblemCount'], flush=True)
        yield from self.chord("LShift+;")
        assert view.state['scene']['diagnosticProblemCount'] == initial_count - 1
        assert current_window(view.state)["body"] == after["body"] and view.state["solved"] == 2
        yield from self.walkthrough(view, "field-code-07", scale)
        assert view.state["saved"] and view.state["errors"] == 1
        for doc in current_window(view.state)["tabs"]:
            if doc["title"].endswith(".py"):
                assert doc["savedBody"] == doc["body"]
                ast.parse(doc["body"])
        yield from self.proof("field-07-saved", scale)
        yield from self.catalog(finished=True)

    def search(self, scale):
        yield from self.open("field-code-09")
        view = self.selection
        source = view.state["cue"]["focus"]
        yield from self.chord("LCtrl+P")
        pool = current_window(view.state)["entries"]
        assert len(pool) >= 7 and not view.state["input"]
        yield from self.proof("field-09-list-with-decoys", scale)
        yield from self.text_line(view, source)
        assert view.state["heading"] == source and view.state["solved"] == 0
        yield from self.walkthrough(view, "field-code-09", scale)
        assert view.state["finished"] and view.state["saved"] and view.state["errors"] == 0
        assert len(current_document(view.state)["savedBody"].splitlines()) == 4
        yield from self.proof("field-09-saved", scale)
        yield from self.catalog(finished=True)

    def line(self, scale):
        yield from self.open("field-code-10")
        view = self.selection
        title, action, number = re.search(r"В (\S+) (\S+) строку (\d+)", view.state["task"]).groups()
        yield from self.chord("LCtrl+P")
        yield from self.text_line(view, title)
        yield from self.chord("LCtrl+G")
        yield from self.text_line(view, number)
        before = current_window(view.state)["body"].splitlines()
        yield from self.proof("field-10-confirmed-line", scale)
        yield from self.chord("LCtrl+/")
        after = current_window(view.state)["body"].splitlines()
        expected = before.copy()
        index = int(number) - 1
        expected[index] = (
            before[index].removeprefix("# ") if action.startswith("рас") else "# " + before[index]
        )
        assert view.state["solved"] == 1 and after == expected
        yield from self.walkthrough(view, "field-code-10", scale)
        assert view.state["finished"] and view.state["saved"] and view.state["errors"] == 0
        yield from self.proof("field-10-saved", scale)
        yield from self.catalog(finished=True)

    def journal(self, scale):
        yield from self.open("field-code-11")
        view = self.selection
        expected = current_window(view.state)["body"]
        wrong_first = 0
        for step in range(2):
            name, dest, target = re.search(r"из (\S+) в (\S+) 2 строки с «([^»]+)»", view.state["task"]).groups()
            key = target.split()[0]
            yield from self.chord("LCtrl+P")
            yield from self.text_line(view, name)
            assert view.state["heading"] == name
            rows = current_window(view.state)["body"].splitlines()
            index = rows.index(target)
            yield from self.chord("LCtrl+F")
            yield from self.enter_without_submit(view, key)
            if view.state["cursor"] != index:
                wrong_first += 1
                assert "архив" in rows[view.state["cursor"]]
                yield from self.proof("journal-archive", scale)
                yield from self.chord("F3")
            assert view.state["cursor"] == index
            yield from self.sequence("Esc", "LCtrl+L", "LCtrl+L")
            yield from self.proof(f"journal-block-{step + 1}", scale)
            canvas = view.canvas
            self.check_editor_status(canvas.hud_overlay, canvas.stage, canvas.task, canvas.pause_button, scale)
            assert canvas.desktop.scene["_nativeEditorStatus"] and not canvas.progress.get_mapped()
            yield from self.sequence("LCtrl+C", "LAlt+1", "LCtrl+End", "LCtrl+V")
            expected += "\n".join(rows[index:index+2]) + "\n"
            assert current_window(view.state)["body"] == expected
            assert (view.state["solved"], view.state["errors"]) == (step + 1, 0)
            assert view.state["heading"] == dest
        assert wrong_first == 1
        yield from self.chord("LCtrl+S")
        assert view.state["saved"] and view.state["finished"]
        assert current_document(view.state)["savedBody"] == expected and "архив" not in expected
        yield from self.proof("journal-saved", scale)
        yield from self.catalog(finished=True)
        print("PASS journal card, two approved blocks, archived match skipped and file saved", flush=True)

    def extra(self, scale):
        self.seed = 0
        yield from self.open("diagnostics")
        view = self.selection
        yield from self.until(lambda: view.editor.get_mapped() and view.editor.has_focus())
        # Backward navigation wraps via the other file before the target.
        yield from QA.chord(self, "LShift+F8")
        assert view.state["solved"] == 0
        assert view.state["errors"] == 0
        yield from QA.chord(self, "LShift+F8")
        yield from self.until(lambda: view.state["solved"] == 1)
        doc = view.state["files"][view.state["active"]]
        assert doc["caret"] == doc["focusEnd"] == doc["anchor"]
        yield from QA.chord(self, "LCtrl+Home")
        yield from QA.chord(self, "F8")
        yield from QA.chord(self, ",")
        yield from self.until(lambda: view.state["solved"] == 2)
        yield from self.overlay(view, "workshop-diagnostics-f7-after-backwards", scale, exact=True)
        for _ in range(100):
            if view.state.get("finished"):
                break
            before = view.state["solved"]
            task = view.state["task"]
            filename = re.search(r"«([^«»]+\.json)»", task).group(1)
            sign = correction(task)
            if sign:
                doc = view.state["files"][view.state["active"]]
                if task.startswith("Вставьте") and doc["caret"] != doc["anchor"]:
                    yield from QA.chord(self, "Left")
                yield from QA.chord(self, sign)
            else:
                panel = view.state["problems"]
                if panel["focus"] != "problems":
                    yield from QA.chord(self, "LCtrl+LShift+M")
                yield from QA.chord(self, "Home")
                panel = view.state["problems"]
                index = next(i for i, row in enumerate(panel["rows"])
                             if row["kind"] == "file" and row["file"] == filename)
                expanded = panel["rows"][index]["expanded"]
                for _ in range(index):
                    yield from QA.chord(self, "Down")
                if not expanded:
                    yield from QA.chord(self, "Right")
                yield from QA.chord(self, "Down")
                yield from QA.chord(self, "Enter")
            yield from self.until(lambda: view.state["solved"] > before or view.state.get("finished"))
        assert view.state["finished"] and view.state["errors"] == 0
        assert all(json.loads(item["code"]) is not None for item in view.state["report"]["projects"])
        yield from self.proof("workshop-diagnostics-finished", scale)

    def exercise(self):
        self.focus_window()
        desktop = os.environ.get("NAV_GTK_PROFILE", "ubuntu")
        scale = int(os.environ.get("NAV_GTK_SCALE", "125"))
        self.ui_scale.set_percent(scale)
        yield from self.os_layout("EN")
        yield from QA.chord(self, "LAlt+1")
        yield from self.until(lambda: self.mode == "home")
        yield from self.activate(self.live_os_choices[desktop])
        yield from self.until(lambda: self.lab_desktop_profile() == desktop)
        yield from self.tab_to_card(self.home_cards["code"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from self.choose_one_assignment()
        yield from self.field_diagnostics(scale)
        yield from self.search(scale)
        yield from self.line(scale)
        yield from self.journal(scale)
        yield from self.extra(scale)
        print(
            f"PASS {desktop} {scale}%: keyboard search, confirmed line, diagnostic queue, wrong sign recovery, saved files and exact F7",
            flush=True,
        )


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = NavigationAuditWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
