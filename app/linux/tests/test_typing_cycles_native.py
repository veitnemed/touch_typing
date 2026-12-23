"""Finite/infinite proof in the production GTK window and engine (isolated user profile).

Run inside Xvfb with PYTHONPATH pointing at the extracted Linux application and
TOUCH_TYPING_QA_OUTPUT / TOUCH_TYPING_QA_DATA_ROOT set to disposable directories.
The launcher starts and closes the application twice. XTest sends the actual
US-layout key events (including the long first cycle); it does not paste lesson
text or inject engine state. Optional TOUCH_TYPING_QA_VIDEO=1 dwells at landmarks.
"""
import json
import os
from pathlib import Path
import subprocess
import sys
import time

import gi

gi.require_version("Gtk", "4.0")
from gi.repository import GLib, Gtk
from test_preview2_native import QA, codes, out, ptr, x, xt


class TypingCycles(QA):
    def do_activate(self):
        if self.window:
            self.window.present()
            return
        # Do not open the special smoke startup page or verification engine.
        self.smoke = None
        super().do_activate()
        GLib.timeout_add(500, self.smoke_test)

    def landmark(self, name):
        for _ in range(7):
            yield
        self.capture_widget_png(out / (name + ".png"))
        yield from self.video_hold(name)

    def wait_for_error_recovery(self, resume=True):
        assert self.state["errorPause"] is not None
        deadline = time.monotonic() + 5
        while self.state["errorPause"]["remainingMs"] > 0:
            assert time.monotonic() < deadline, self.state["errorPause"]
            yield
        if self.state["errorPause"].get("awaitingCorrect"):
            return
        if resume and hasattr(self.typing_recovery_view, "resume"):
            position = self.state["progressDone"]
            yield from self.chord("Space")
            assert self.state["errorPause"] is None and self.state["progressDone"] == position

    def type_words(self, count):
        """Unmodified Latin/space events; read only what the application shows."""
        left = count
        while left:
            upcoming = self.state["after"][:min(16, left)]
            assert upcoming and all(c == " " or "a" <= c <= "z" for c in upcoming), repr(upcoming)
            wanted = self.state["progressDone"] + len(upcoming)
            for char in upcoming:
                code = codes["Space" if char == " " else char.upper()]
                xt.XTestFakeKeyEvent(ptr, code, 1, 0)
                xt.XTestFakeKeyEvent(ptr, code, 0, 0)
            x.XFlush(ptr)
            for _ in range(160):
                if self.state["progressDone"] == wanted:
                    break
                yield
            assert self.state["progressDone"] == wanted, (self.state["progressDone"], wanted, upcoming)
            left -= len(upcoming)

    def exercise(self):
        self.focus_window()
        assert self.mode == "dashboard"
        yield from self.chord("Alt+2")
        assert self.mode == "typing"
        checkpoint = out / "typing-native-checkpoint.json"
        if os.environ["TT_CYCLES_PHASE"] == "reopen":
            prior = json.loads(checkpoint.read_text())
            item = self.library["typing"]["savedClassic"]
            assert item["id"] == prior["id"] and item["done"] == prior["done"] > 0
            assert self.typing_continue.has_focus()
            yield from self.chord("Enter")
            yield from self.wait_for_typing_reply()
            assert self.workout == "typing" and self.state["id"] == prior["id"]
            assert all(self.state[key] == value for key, value in prior["saved"].items())
            assert f'{item["done"]}/{item["total"]}' == self.typing_counter.get_label()
            yield from self.landmark("07-resumed")
            yield from self.type_words(1)
            assert self.state["progressDone"] == prior["done"] + 1
            yield from self.chord("F10")
            assert self.result_kind == "typing"
            yield from self.chord("Alt+2")
            assert not self.library["typing"].get("savedClassic") and self.typing_continue is None
            self.typing_catalog_tabs["free"].grab_focus()
            yield from self.chord("Enter")
            self.typing_pick.set_selected(self.typing_indexes["WordsEN"])
            yield from self.chord("F5")
            assert self.workout == "typing" and self.state["progressDone"] == self.state["errors"] == 0
            assert self.state["before"] == "" and self.state["cycles"] == 2
            yield from self.type_words(1)
            yield from self.landmark("07-restarted-one-more")
            yield from self.chord("F10")
            assert self.result_kind == "typing"
            yield from self.chord("Alt+2")
            self.typing_pick.set_selected([item[0] for item in self.typing_options].index("WordsEN"))
            self.typing_settings.set_expanded(True)
            self.typing_cycles.set_selected(5)
            yield from self.chord("F5")
            yield from self.type_words(620)
            assert self.state["running"] and not self.state["finished"]
            assert not self.typing_progress.get_visible() and not self.typing_progress.get_mapped()
            assert self.typing_counter.get_label() == "Набрано: 620"
            assert self.state["progressTotal"] is None
            yield from self.landmark("08-infinite-no-bar")
            yield from self.chord("F10")
            assert self.result_kind == "typing"
            print("PASS GTK: explicit resume restores both cycles, a fresh card starts at zero and infinite hides the meter.", flush=True)
            return
        self.typing_catalog_tabs["free"].grab_focus()
        yield from self.chord("Space")
        default = f"lesson:reading-{self.practice_layout().lower()}-words"
        assert self.typing_choice == default and self.typing_cycles.get_selected() == 0
        assert "600" in self.typing_summary.get_label()
        self.typing_cycles.set_selected(5)
        assert "600" not in self.typing_summary.get_label() and "Бесконечная" in self.typing_summary.get_label()
        self.typing_cycles.set_selected(0)
        assert self.typing_time.get_selected() == 0
        self.typing_pick.set_selected(self.typing_indexes["WordsEN"])
        yield from self.chord("F5")
        assert self.workout == "typing" and self.typing_progress.get_mapped()
        assert not self.guide.board.get_mapped() and not any(h.get_mapped() for h in self.guide.hands.values())
        assert self.state["cycles"] == 1 and 350 <= self.state["progressTotal"] <= 550
        assert self.typing_counter.get_label() == f'0/{self.state["progressTotal"]}'
        yield from self.landmark("01-classic-one-cycle")
        yield from self.chord("F10")
        yield from self.chord("Alt+2")
        self.typing_pick.set_selected([item[0] for item in self.typing_options].index("WordsEN"))
        self.typing_settings.set_expanded(True)
        self.typing_cycles.set_selected(1)
        yield from self.landmark("02-two-cycles-setup")
        yield from self.chord("F5")
        first, second = self.state["cycleLengths"]
        total = first + second
        assert 350 <= first <= 550 and 350 <= second <= 550
        yield from self.chord("1")
        assert self.state["progressDone"] == 0 and self.typing_counter.get_label() == f"0/{total}"
        assert self.state["errors"] == 0 and self.state["errorPause"] is None
        yield from self.type_words(1)
        yield from self.chord("1")
        assert self.state["errors"] == 1 and self.state["progressDone"] == 1
        yield from self.wait_for_error_recovery()
        if not hasattr(self.typing_recovery_view, "resume"):
            yield from self.chord("Space")
            assert self.state["progressDone"] == 1 and self.typing_recovery_prompt.get_mapped()
        yield from self.type_words(first - 2)
        assert self.state["errorPause"] is None
        yield from self.landmark("03-before-boundary")
        yield from self.type_words(1)
        assert self.typing_counter.get_label() == f"{first}/{total}"
        yield from self.landmark("04-cycle-boundary")
        yield from self.type_words(1)
        assert self.typing_counter.get_label() == f"{first+1}/{total}"
        yield from self.landmark("05-next-character")
        yield from self.chord("F8")
        assert self.paused and self.state["progressDone"] == first + 1
        yield from self.chord("Q")
        assert self.state["progressDone"] == first + 1
        yield from self.chord("Space")
        assert not self.paused and self.state["progressDone"] == first + 1
        keys = ("mode", "cycle", "cycles", "cycleLengths", "progressDone", "progressTotal", "progressFraction",
                "after", "before", "errors", "expected", "topMistakes")
        checkpoint.write_text(json.dumps(dict(done=first+1, id=self.state["id"],
                                              saved={k: self.state[k] for k in keys})))
        yield from self.landmark("06-before-closing")
        self.window.close()
        assert self.close_dialog is not None
        # Suspending the attempt completes asynchronously and closes the last window.
        self.hold()
        try:
            blocked = Path(os.environ["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml.writing"
            blocked.mkdir()
            try:
                self.close_dialog.response(Gtk.ResponseType.ACCEPT)
                yield from self.wait_for_typing_reply()
                panel, _, retry, _ = self.typing_save_panel
                assert panel.get_mapped() and self.window.get_focus() is retry
                assert self.workout and self.state["progressDone"] == first + 1
                yield from self.landmark("06-write-failed")
            finally:
                blocked.rmdir()
            yield from self.chord("Space")
            yield from self.wait_for_typing_reply()
            assert self.allow_close and not self.workout
            assert not self.window.get_mapped()
        finally:
            self.release()
        print(f"PASS GTK: accepted {first}/{total} → {first+1}/{total}; error and pause do not move cursor.", flush=True)


if __name__ == "__main__":
    if not os.environ.get("TT_CYCLES_PHASE"):
        root = Path(os.environ["TOUCH_TYPING_QA_DATA_ROOT"]) / "gtk-classic-native"
        root.mkdir(parents=True, exist_ok=False)
        for phase in ("start", "reopen"):
            env = dict(os.environ, TT_CYCLES_PHASE=phase, XDG_DATA_HOME=str(root))
            subprocess.run([sys.executable, __file__], env=env, check=True)
    else:
        app = TypingCycles()
        code = app.run([])
        raise SystemExit(1 if app.smoke_failure else code)
