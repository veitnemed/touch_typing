"""Run the error pause in the normal GTK app with real X11 keyboard events."""

import subprocess
import time

from test_typing_cycles_native import codes, out, ptr, x, xt
from test_typing_mixed_native import NativeMixed


class ErrorPauseWindow(NativeMixed):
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
        self.window.get_settings().set_property("gtk-enable-animations", True)
        yield from self.chord("1")
        recovery = self.typing_recovery_view
        assert recovery.get_mapped() and not self.practice_content.get_sensitive()
        assert self.state["errors"] == 1 and self.state["progressDone"] == position
        assert recovery.status.get_label().startswith("Осталось")
        self.capture_widget_png(out / "typing-error-pause-dark.png")
        opening = self.bounds(recovery.panel)
        yield from self.send_key_transition("Space", True)
        yield from self.wait(.3)
        assert recovery.gauge.progress > 0 and recovery.gauge.lift > 0
        yield from self.os_layout("RU")
        yield from self.os_layout("EN")
        yield from self.chord("1")
        yield from self.wait_for_error_recovery()
        yield from self.wait(.1)
        assert self.bounds(recovery.panel) == opening
        assert recovery.status.get_label() == "Можно продолжать"
        yield from self.send_key_transition("Space", False)
        assert recovery.get_mapped(), "Space held before the deadline must not acknowledge the pause"
        yield from self.chord("Ctrl+Space")
        assert recovery.get_mapped(), "an operating-system or editor chord is not the Space acknowledgement"
        yield from self.send_key_transition("1", True)
        yield from self.chord("Space")
        yield from self.wait(.7)
        assert not recovery.get_mapped() and self.practice_content.get_sensitive()
        assert (self.state["progressDone"], self.state["errors"]) == (position, 1)
        assert self.window.get_focus() is self.typing_hero
        yield from self.send_key_transition("1", False)
        yield from self.chord("Space")
        assert self.state["progressDone"] == position + 1

        self.toggle_reference_theme()
        self.window.get_settings().set_property("gtk-enable-animations", False)
        yield from self.chord("1")
        yield from self.wait(.3)
        assert recovery.get_mapped() and recovery.gauge.lift == 0
        self.capture_widget_png(out / "typing-error-pause-light.png")
        yield from self.chord("Esc")
        assert self.paused and self.practice_pause_layer.get_mapped() and not recovery.get_mapped()
        yield from self.chord("Space")
        assert not self.paused and recovery.get_mapped()
        yield from self.wait_for_error_recovery()
        self.capture_widget_png(out / "typing-error-pause-ready-light.png")
        yield from self.chord("F10")
        assert self.result_kind == "typing" and not recovery.get_mapped()
        yield from self.chord("Alt+2")
        yield from self.chord("F5")
        assert self.workout == "typing" and self.state["errorPause"] is None
        print("PASS GTK: countdown, early/held/modified Space, stable panel, RU/EN, light theme, "
              "reduced motion, manual pause, finishing and a clean new attempt", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = ErrorPauseWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
