"""Exercise the shared result controls with XTest and a disposable Live engine.

The fixture injects the 2.9.3 result contract while an older engine is used to
open real sessions. The integration run can also exercise real engine results.
"""
import copy
import ctypes as C
import os
import subprocess
from pathlib import Path

from test_selection_live_x11 import EditorWindow
from test_preview2_native import QA, ptr, x, xt
from gi.repository import GdkX11, Graphene, Gtk


class PracticeResultWindow(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (960, 600)
        self.fixture_active = None
        self.calls = []

    def do_activate(self):
        QA.do_activate(self)

    def call(self, operation, **payload):
        self.calls.append((operation, dict(payload)))
        if operation == "selection-start":
            payload.update(seed=13, verifyClock=True)
        if operation == "selection-extend" and self.fixture_active:
            assert payload["session"] == self.fixture_active["session"]
            state = copy.deepcopy(self.fixture_active)
            if not (self.selection.state.get("practice") or {}).get("remaining"):
                state["practice"]["remaining"] = 600
            return state
        if operation == "selection-result" and self.fixture_active:
            state = copy.deepcopy(self.selection.state)
            state["practice"]["saveError"] = ""
            state["saveError"] = ""
            return state
        return super().call(operation, **payload)

    @staticmethod
    def controls(view):
        return view.practice_result_controls

    def result(self, view, *, remaining=470, error=True):
        self.fixture_active = copy.deepcopy(view.state)
        state = copy.deepcopy(view.state)
        state.update(finished=True, paused=False)
        practice = dict(state.get("practice") or {})
        practice.update(done=True, canExtend=True, remaining=remaining, seconds=130,
                        solved=9, completed=2, accuracy=90.0,
                        saveError="Нет доступа к файлу" if error else "",
                        suggestion={"id": "field-code-02" if view.state.get("lessonId") == "selection-tabs" else "selection-tabs",
                                    "title": "Перенос фрагментов", "skill": "Выделение строки"},
                        skills=[dict(id=f"skill-{i}", title=f"Навык {i + 1}", stage="Закрепляется",
                                     solved=5, independent=3, assisted=2, demos=1, errors=1, accuracy=83.3,
                                     transfer=1, returning=1, streak=2, medianSeconds=4.5) for i in range(8)])
        state["practice"] = practice
        view.render(state)
        return state

    def focus(self, control):
        assert control.grab_focus()
        for _ in range(4): yield
        assert control.has_focus(), control

    @staticmethod
    def labels(widget):
        values = []
        if isinstance(widget, Gtk.Label): values.append(widget.get_label())
        child = widget.get_first_child()
        while child:
            values.extend(PracticeResultWindow.labels(child))
            child = child.get_next_sibling()
        return values

    def click(self, widget):
        point = Graphene.Point().init(widget.get_width() / 2, widget.get_height() / 2)
        ok, point = widget.compute_point(self.window, point)
        assert ok
        sx, sy = self.window.get_surface_transform()
        rx, ry, child = C.c_int(), C.c_int(), C.c_ulong()
        x.XTranslateCoordinates(ptr, GdkX11.X11Surface.get_xid(self.window.get_surface()),
                                x.XDefaultRootWindow(ptr), round(point.x - sx), round(point.y - sy),
                                C.byref(rx), C.byref(ry), C.byref(child))
        xt.XTestFakeMotionEvent.argtypes = [C.c_void_p, C.c_int, C.c_int, C.c_int, C.c_ulong]
        xt.XTestFakeButtonEvent.argtypes = [C.c_void_p, C.c_uint, C.c_int, C.c_ulong]
        xt.XTestFakeMotionEvent(ptr, -1, rx.value, ry.value, 0)
        xt.XTestFakeButtonEvent(ptr, 1, 1, 0); xt.XTestFakeButtonEvent(ptr, 1, 0, 0)
        x.XFlush(ptr)
        for _ in range(10): yield

    def tab_to(self, control):
        for _ in range(16):
            if control.has_focus(): return
            yield from self.chord("Tab")
        raise AssertionError(("control not reachable by Tab", control))

    def exercise_real(self):
        """Full 2.9.3 engine: resume the same attempt, then follow its recommendation."""
        out = Path(os.environ["TOUCH_TYPING_QA_OUTPUT"])
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            self.navigate("home"); self.open_reference_module("code")
            self.live_practice_seconds = 600
            self.navigate("selection-live", selection_id="night-express")
            empty = self.selection
            for _ in range(20): yield
            self.focus_window()
            yield from self.chord("F1"); yield from self.chord("F7")
            assert empty.demo_active
            yield from self.chord("F7"); yield from self.chord("Esc")
            yield from self.chord("Tab"); yield from self.chord("Enter")
            assert empty.state["finished"] and empty.state["practice"]["solved"] == 0
            assert any(row.get("demos") for row in empty.state["practice"]["skills"])
            assert "details" not in self.controls(empty)  # No attempt to explain yet.
            assert "Пока нет выполненных шагов" in self.labels(empty.practice_result_card)
            self.navigate("home")
            yield from self.until(lambda: self.home_cards["code"].get_mapped())
            yield from self.tab_to_card(self.home_cards["code"])
            yield from self.until(lambda: self.mode == "selection-catalog")
            assert self.selection_module == "code"
            self.live_practice_seconds = 600
            yield from self.tab_to_card(self.selection_training_cards["diagnostics"])
            yield from self.until(lambda: self.selection is not None)
            view = self.selection
            assert view.state["lessonId"] == "diagnostics"
            for _ in range(20): yield
            self.focus_window()
            yield from self.chord(",")
            assert view.state["errors"] >= 1
            for key in ("F8", ",", "F8"):
                self.call("selection-test-clock", milliseconds=1500)
                yield from self.chord(key)
            self.call("selection-test-clock", milliseconds=1500)
            view.send("selection-state")
            assert view.state["solved"] >= 3 and view.state["practice"]["running"]
            original = copy.deepcopy(view.state)
            yield from self.chord("Esc")
            assert view.state["paused"]
            yield from self.chord("Tab"); yield from self.chord("Enter")
            assert view.state["finished"] and view.state["practice"]["done"]
            controls = self.controls(view)
            assert controls["extend"].has_focus() and controls["extend"].get_label() == "Продолжить с этого места"
            assert controls.get("suggestion") and view.state["practice"].get("skills")
            self.capture_widget_png(out / f"real-result-{scale}.png")
            yield from self.tab_to(controls["details"])
            yield from self.chord("Enter")
            assert controls["details"].get_expanded()
            self.capture_widget_png(out / f"real-skills-{scale}.png")
            yield from self.chord("Enter")
            assert not controls["details"].get_expanded()
            yield from self.tab_to(controls["extend"])
            yield from self.chord("Enter")
            assert not view.state["finished"] and view.state["session"] == original["session"]
            for key in ("solved", "errors", "files", "active"):
                assert view.state.get(key) == original.get(key), key
            assert view.editor.has_focus()
            remaining = view.state["practice"]["remaining"]
            self.call("selection-test-clock", milliseconds=2000)
            view.send("selection-state")
            assert view.state["practice"]["remaining"] <= remaining - 2
            yield from self.chord("Esc")
            yield from self.chord("Tab"); yield from self.chord("Enter")
            assert view.state["finished"]
            suggestion = view.state["practice"]["suggestion"]
            yield from self.tab_to(self.controls(view)["suggestion"])
            yield from self.chord("Enter")
            for _ in range(20): yield
            view = self.selection
            assert view.state["lessonId"] == suggestion["id"] and not view.demo_active
            yield from self.chord("F1")
            assert view.state.get("hint")
            yield from self.chord("F7")
            assert view.demo_active
            yield from self.chord("F7")
            assert not view.demo_active
            start = [payload for name, payload in self.calls if name == "selection-start"][-1]
            assert start.get("recall") is True and start.get("practiceSeconds") == 600
            # Start the clock with a real action, then expire it through the test clock.
            if suggestion["id"].startswith("field-"):
                from test_field_assignments import guided
                from test_field_live_x11 import FieldWindow
                for _ in range(30):
                    for key in guided(view.state): yield from FieldWindow.sequence(self, key)
                    if view.state["practice"]["running"]: break
            elif suggestion["id"] == "night-express":
                yield from self.chord("LCtrl+Enter")
            elif suggestion["id"] == "selection-tabs":
                from test_selection_live import source_gestures
                for key in source_gestures(view.state): yield from self.chord(key)
            else:
                from test_editor_workshop import gestures
                for key in gestures(view.state, self.lab_desktop_profile()): yield from self.chord(key)
            assert view.state["practice"]["running"]
            session = view.state["session"]
            self.call("selection-test-clock", milliseconds=600000)
            yield from self.until(lambda: view.state.get("finished") and view.state["practice"].get("done"))
            controls = self.controls(view)
            assert controls["extend"].get_label() == "Ещё 10 минут"
            yield from self.tab_to(controls["extend"])
            yield from self.chord("Enter")
            assert view.state["session"] == session and not view.state["finished"]
            assert view.state["practice"]["remaining"] == 600
            # A focused editor may consume Escape, e.g. to close a picker.
            # Finish through the active timer, independent of editor focus.
            self.call("selection-test-clock", milliseconds=600000)
            yield from self.until(lambda: view.state.get("finished") and view.state["practice"].get("done"))
            assert view.state["session"] == session and view.state["practice"]["endReason"] == "time"
            yield from self.tab_to(self.controls(view)["catalog"])
            yield from self.chord("Enter")
            yield from self.until(lambda: self.mode == "selection-catalog")
            assert self.selection_module == "code" and self.selection is None
            yield from self.tab_to_card(self.selection_training_cards["diagnostics"])
            yield from self.until(lambda: self.selection is not None)
            back = self.selection.state
            assert back["lessonId"] == "diagnostics" and back["session"] != original["session"]
            assert back["solved"] == 0 and not back["finished"]
            # The same contract also drives the field desktop and Express hosts.
            for ident, action in (("field-code-02", "LAlt+2"), ("night-express", "LCtrl+Enter")):
                self.navigate("home"); self.open_reference_module("code")
                self.live_practice_seconds = 600
                self.navigate("selection-live", selection_id=ident)
                active = self.selection
                for _ in range(20): yield
                self.focus_window()
                yield from self.chord("F1")
                yield from self.chord(action)
                assert active.state["practice"]["running"]
                if ident.startswith("field-"):
                    from test_field_assignments import guided
                    from test_field_live_x11 import FieldWindow
                    for _ in range(80):
                        for key in guided(active.state): yield from FieldWindow.sequence(self, key)
                        if active.state["solved"]: break
                    assert active.state["solved"] > 0
                self.call("selection-test-clock", milliseconds=1500)
                active.send("selection-state")
                saved = copy.deepcopy(active.state)
                yield from self.chord("Esc")
                assert active.state["paused"]
                yield from self.chord("Tab"); yield from self.chord("Enter")
                assert active.state["finished"] and active.state["practice"]["done"]
                controls = self.controls(active)
                assert controls["extend"].has_focus() and controls["extend"].get_label() == "Продолжить с этого места"
                self.capture_widget_png(out / f"real-result-{ident}-{scale}.png")
                yield from self.tab_to(controls["extend"])
                yield from self.chord("Enter")
                assert not active.state["finished"] and active.state["session"] == saved["session"]
                for key in ("solved", "errors", "input", "find", "notebook"):
                    assert active.state.get(key) == saved.get(key), (ident, key)
                focused = self.window.get_focus()
                assert focused is active.canvas or focused and focused.is_ancestor(active.canvas)
        print("PASS real engine: continuation, recommendation, recall and elapsed extension", flush=True)

    def exercise(self):
        if not os.getenv("PRACTICE_FIXTURE"):
            yield from self.exercise_real()
            return
        out = Path(os.environ["TOUCH_TYPING_QA_OUTPUT"])
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            for ident in ("selection-tabs", "field-code-02", "night-express"):
                self.navigate("home"); self.open_reference_module("code")
                self.live_practice_seconds = 600
                self.navigate("selection-live", selection_id=ident)
                view = self.selection
                for _ in range(20): yield
                self.focus_window()
                assert view.state and not view.demo_active
                self.result(view)
                for _ in range(20): yield
                controls = self.controls(view)
                assert controls["save"].has_focus(), (ident, self.window.get_focus())
                assert controls["extend"].get_label() == "Продолжить с этого места"
                assert not controls["details"].get_expanded() and controls["save"].get_visible()
                self.capture_widget_png(out / f"result-{ident}-{scale}.png")
                yield from self.chord("Tab")
                assert self.window.get_focus() is not controls["save"]
                yield from self.chord("LShift+Tab")
                assert controls["save"].has_focus()
                yield from self.tab_to(controls["details"])
                yield from self.chord("Enter")
                assert controls["details"].get_expanded()
                yield from self.chord("Space")
                assert not controls["details"].get_expanded()
                yield from self.chord("Space")
                assert controls["details"].get_expanded()
                self.capture_widget_png(out / f"details-{ident}-{scale}.png")
                yield from self.tab_to(controls["save"])
                for _ in range(5): yield
                ok, bounds = controls["save"].compute_bounds(self.window)
                assert ok and bounds.get_y() >= 0 and bounds.get_y() + bounds.get_height() <= self.window.get_height() + 1, (ident, bounds)
                yield from self.chord("Enter")
                for _ in range(8): yield
                controls = self.controls(view)
                assert "save" not in controls and not view.state["practice"].get("saveError")
                saved_session = view.state["session"]
                yield from self.tab_to(controls["extend"])
                yield from self.chord("Space")
                assert not view.state["finished"] and view.state["session"] == saved_session
                assert any(name == "selection-extend" and payload.get("session") == saved_session for name, payload in self.calls)
                self.result(view, remaining=0, error=False)
                for _ in range(10): yield
                controls = self.controls(view)
                assert controls["extend"].get_label() == "Ещё 10 минут"
                yield from self.tab_to(controls["extend"])
                if ident == "field-code-02":
                    yield from self.click(controls["extend"])
                else:
                    yield from self.chord("Enter")
                assert not view.state["finished"] and view.state["practice"]["remaining"] == 600
                self.result(view, error=False)
                for _ in range(10): yield
                suggestion = self.controls(view)["suggestion"]
                requested = view.state["practice"]["suggestion"]["id"]
                yield from self.tab_to(suggestion)
                yield from self.chord("Enter")
                for _ in range(20): yield
                assert self.selection is not view and self.selection.state["lessonId"] == requested
                assert not self.selection.demo_active
                starts = [payload for name, payload in self.calls if name == "selection-start"]
                assert starts[-1].get("id") == requested and starts[-1].get("recall") is True
                assert starts[-1].get("practiceSeconds") == 600 and starts[-1].get("desktopProfile") == self.lab_desktop_profile()
                new_view = self.selection
                no_choice = self.result(new_view, error=False)
                actual_session = no_choice["session"]
                no_choice["session"] = ""
                no_choice["practice"].update(canExtend=True, suggestion=None, skills=[])
                new_view.render(no_choice)
                for _ in range(10): yield
                assert "extend" not in self.controls(new_view)
                no_choice["session"] = actual_session
                no_choice["practice"].update(canExtend=False, solved=0, errors=1,
                    skills=[dict(title="Навык с ошибкой", solved=0, independent=0, errors=1, stage="Новый")])
                new_view.render(no_choice)
                for _ in range(10): yield
                assert "details" in self.controls(new_view)
                root = new_view.panel if hasattr(new_view, "panel") else new_view.practice_result_card
                labels = self.labels(root)
                assert "Пока нет выполненных шагов" in labels and not any("0 из 0" in item for item in labels)
                no_choice["practice"].update(errors=0, skills=[dict(title="Пустой навык", solved=0, errors=0)])
                new_view.render(no_choice)
                for _ in range(10): yield
                assert set(self.controls(new_view)) == {"repeat", "catalog"}
                previous_session = new_view.state["session"]
                assert self.controls(new_view)["repeat"].has_focus()
                yield from self.chord("Enter")
                assert not new_view.state["finished"] and new_view.state["session"] != previous_session
                self.result(new_view, error=False)
                for _ in range(10): yield
                yield from self.chord("Esc")
                assert self.mode == "selection-catalog"
                self.fixture_active = None
        print("PASS shared result controls, extension, save and recall recommendation", flush=True)

if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = PracticeResultWindow(); status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
