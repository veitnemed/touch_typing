"""Run the error pause in the normal GTK app with real X11 keyboard events."""

import subprocess
import time

from test_typing_cycles_native import codes, out, ptr, x, xt
from test_typing_mixed_native import NativeMixed


class ErrorPauseWindow(NativeMixed):
    def do_activate(self):
        self.window_size = (960, 600)
        super().do_activate()
        self.window.unmaximize()
        self.window.set_default_size(*self.window_size)

    def send_key_transition(self, key, down):
        code = codes[key]
        before = self.received.get((code, down), 0)
        assert xt.XTestFakeKeyEvent(ptr, code, down, 0)
        x.XFlush(ptr)
        for _ in range(80):
            if self.received.get((code, down), 0) > before:
                return
            yield
        raise AssertionError((key, down, "transition not delivered"))

    @staticmethod
    def wait(seconds):
        deadline = time.monotonic() + seconds
        while time.monotonic() < deadline:
            yield

    def bounds(self, widget):
        valid, rect = widget.compute_bounds(self.window)
        assert valid
        return rect.get_x(), rect.get_y(), rect.get_width(), rect.get_height()

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        yield from self.chord("Alt+2")
        self.typing_catalog_tabs["free"].grab_focus()
        yield from self.chord("Enter")
        self.typing_pick.set_selected(self.typing_indexes["WordsEN"])
        yield from self.chord("F5")
        yield from self.type_words(len(self.state["after"].split(" ", 1)[0]))
        assert self.state["after"][0] == " "
        position = self.state["progressDone"]
        ribbon = self.bounds(self.typing_text)
        yield from self.chord("1")
        recovery = self.typing_recovery_view
        assert recovery.get_mapped() and recovery.ring.get_mapped()
        assert recovery.status.get_label().isdigit()
        assert not self.practice_content.get_sensitive()
        assert (self.state["progressDone"], self.state["errors"]) == (position, 1)
        self.capture_widget_png(out / "typing-challenge-dark.png")

        yield from self.send_key_transition("Space", True)
        yield from self.wait_for_error_recovery(resume=False)
        yield from self.wait(.15)
        assert not recovery.get_mapped() and self.practice_content.get_sensitive()
        assert self.bounds(self.typing_text) == ribbon
        yield from self.send_key_transition("Space", False)
        yield from self.chord("Ctrl+Space")
        yield from self.chord("A")
        assert self.state["errorPause"]["awaitingCorrect"]
        assert (self.state["progressDone"], self.state["errors"]) == (position, 1)

        yield from self.chord("Esc")
        assert self.paused and self.practice_pause_layer.get_mapped()
        yield from self.chord("Space")
        assert not self.paused and self.state["errorPause"]["awaitingCorrect"]
        assert self.state["progressDone"] == position
        yield from self.chord("Space")
        assert (self.state["progressDone"], self.state["errors"], self.state["errorPause"]) == (position + 1, 1, None)
        assert self.window.get_focus() is self.typing_hero
        print("PASS GTK: countdown circle, fixed ribbon, held and modified input, and only the expected key opens the gate.", flush=True)

        yield from self.chord("F10")
        yield from self.chord("Alt+2")
        self.typing_catalog_tabs["free"].grab_focus()
        yield from self.chord("Enter")
        self.navigation_language_buttons["EN"].grab_focus()
        yield from self.chord("Enter")
        yield from self.choose("NavigationFlow", layout="EN")
        editor = self.navigation_editor
        yield from self.chord(self.state["expected"])
        frame, hint = editor.frame, editor.caps()
        move = self.state["expected"]
        yield from self.chord("LShift+" + editor.MOTIONS[move][0])
        recovery = self.typing_recovery_view
        assert self.state["navigationStats"]["lastMixup"]
        assert recovery.get_mapped() and not recovery.hint.get_visible()
        assert "Shift" in recovery.title.get_text() and "Ctrl" in recovery.title.get_text()
        assert editor.mixup and editor.miss
        yield from self.wait_for_error_recovery(resume=False)
        assert self.state["errorPause"]["awaitingCorrect"]
        assert not self.typing_recovery_prompt.get_visible()
        assert editor.frame == frame and editor.caps() == hint
        assert not editor.mixup and not editor.miss
        yield from self.chord(move)
        assert self.state["progressDone"] == 2 and not self.state["errorPause"]
        print("PASS GTK navigation: Shift/Ctrl mixup and visual-only retry.", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = ErrorPauseWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
