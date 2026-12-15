"""Two ordinary GTK launches, one disposable profile, real keyboard events."""
import ctypes as C
import os
import traceback
import subprocess
import sys

from test_preview2_native import QA
from test_selection_live_x11 import EditorWindow


class ReviewRoute(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (1640, 900) if os.environ["REVIEW_VISIT"] == "first" else (960, 600)

    def key_pressed(self, controller, keyval, keycode, modifiers):
        if self.mode == "selection-catalog":
            control = self.window.get_focus()
            tag = next((k for k, v in getattr(self, "live_duration_controls", {}).items() if v is control), "")
            print("Key in catalog", keycode, type(control).__name__, tag, flush=True)
        return super().key_pressed(controller, keyval, keycode, modifiers)

    def finish(self, view):
        for _ in range(3):
            if view.state.get("paused"):
                break
            yield from QA.chord(self, "Esc")
        assert view.state["paused"]
        yield from QA.chord(self, "Tab")
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: view.state["finished"] and view.state["practice"]["done"])
        assert not view.state["practice"]["saveError"]

    def verify_cards(self):
        enabled = [ident for ident, control in self.selection_training_cards.items() if control.is_sensitive()]
        expected = ["night-express"] + [f"field-code-{i:02}" for i in range(2, 11)] + [
            "selection-tabs", "run-cells", "definitions", "comments", "diagnostics", "quick-open"]
        assert enabled == expected, enabled

    def exercise(self):
        first = os.environ["REVIEW_VISIT"] == "first"
        scale = 125 if first else 100
        self.ui_scale.set_percent(scale)
        self.focus_window()
        yield from self.os_layout("EN")
        assert self.mode == "dashboard" and self.smoke is None
        yield from self.tab_to_card(self.dashboard_cards["home"])
        yield from self.until(lambda: self.mode == "home" and self.home_cards["code"].get_mapped())
        yield from self.tab_to_card(self.home_cards["code"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        assert self.lab_desktop_profile() == "ubuntu"
        self.verify_cards()
        if first:
            assert self.selection_review_card is None
            yield from self.tab_to_card(self.selection_training_cards["diagnostics"])
            yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
            view = self.selection
            for chord in (",", "F8", ",", "F8"):
                yield from self.chord(chord)
            assert (view.state["solved"], view.state["errors"]) == (3, 1)
            yield from self.finish(view)
            assert view.state["practice"]["suggestion"]["id"] == "field-code-07"
            yield from self.proof("result", scale)
            yield from self.tab_to_card(view.practice_result_controls["catalog"])
            yield from self.until(lambda: self.mode == "selection-catalog" and self.selection_review_card)
            yield from self.until(self.selection_review_card.get_mapped)
            yield from self.proof("code-catalog", scale)
            print("PASS result saved on the first launch", flush=True)
            return

        card = self.selection_review_card
        yield from self.until(lambda: card is not None and card.get_mapped())
        assert "Переход между ошибками" in card.get_child().get_label()
        print("Choose one", flush=True)
        yield from self.choose_one_assignment()
        print("Choose ten", flush=True)
        assert not card.get_visible()
        yield from self.tab_to_card(self.live_duration_controls["ten"])
        print("Selected ten", flush=True)
        assert card.get_visible() and self.live_practice_seconds == 600
        yield from self.proof("reopened", scale)
        print("Opening review from the keyboard", flush=True)
        yield from self.tab_to_card(card)
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        view = self.selection
        assert view.state["lessonId"] == "field-code-07" and not view.state.get("hint")
        assert not view.demo_active
        assert self.window.get_focus() is view.canvas.desktop, self.window.get_focus()
        for _ in range(4):
            yield from self.chord("F8")
            if view.state["solved"] == 1:
                break
        assert view.state["solved"] == 1 and not view.state["errors"]
        yield from self.proof("another-document", scale)
        fix = {"Вставьте запятую (,)": ",", "Вставьте двоеточие (:)": "LShift+;",
               "Вставьте закрывающую скобку «)»": "LShift+0"}
        yield from self.chord(fix[view.state["task"]])
        assert view.state["solved"] == 2 and view.state["scene"]["diagnosticProblemCount"] == 3
        yield from self.finish(view)
        skill = next(row for row in view.state["practice"]["skills"] if row["id"] == "issue")
        assert skill["independent"] == skill["returning"] == 1
        yield from self.proof("transferred", scale)
        yield from self.tab_to_card(view.practice_result_controls["catalog"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        assert self.selection_review_card is None
        self.verify_cards()
        print("PASS restarted via dashboard and VS Code, selected review, fixed another file, returned to all 16 cards", flush=True)


if __name__ == "__main__":
    if "REVIEW_VISIT" not in os.environ:
        for visit in ("first", "second"):
            subprocess.run([sys.executable, "-B", __file__], env=dict(os.environ, REVIEW_VISIT=visit), check=True)
    else:
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        # Surface the Python call site of GTK criticals on the split CI runner.
        # GLib's structured log callback is not introspectable by PyGObject.
        glib = C.CDLL("libglib-2.0.so.0")
        writer = C.CFUNCTYPE(C.c_int, C.c_uint, C.c_void_p, C.c_size_t, C.c_void_p)
        glib.g_log_writer_default.argtypes = writer._argtypes_
        glib.g_log_set_writer_func.argtypes = [writer, C.c_void_p, C.c_void_p]
        glib.g_log_set_writer_func.restype = None
        criticals = []
        trace = C.CDLL(None)
        trace.backtrace.argtypes = [C.POINTER(C.c_void_p), C.c_int]
        trace.backtrace_symbols_fd.argtypes = [C.POINTER(C.c_void_p), C.c_int, C.c_int]
        trace.backtrace_symbols_fd.restype = None

        @writer
        def write_log(level, fields, size, data):
            if level & 8:  # G_LOG_LEVEL_CRITICAL
                criticals.append(level)
                traceback.print_stack(limit=14)
                frames = (C.c_void_p * 32)()
                trace.backtrace_symbols_fd(frames, trace.backtrace(frames, len(frames)), 2)
            return glib.g_log_writer_default(level, fields, size, data)

        glib.g_log_set_writer_func(write_log, None, None)
        app = ReviewRoute()
        status = app.run([])
        assert not criticals, "GTK emitted a critical on the ordinary catalog route"
        raise SystemExit(1 if app.smoke_failure else status)
