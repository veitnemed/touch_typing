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

    def exercise_modal(self, recovery, position, ribbon):
        assert recovery.get_mapped() and not self.practice_content.get_sensitive()
        assert not recovery.resume.get_sensitive() and recovery.status.get_label().startswith("Осталось")
        assert self.state["errors"] == 1 and self.state["progressDone"] == position
        x, y, width, height = self.bounds(recovery.panel)
        rx, ry, rw, rh = ribbon
        assert x < rx + rw and x + width > rx and y < ry + rh + 100 and y + height > ry
        if recovery.status.has_css_class("pause-countdown"):
            heading = recovery.panel.get_first_child()
            assert heading.get_first_child().get_label() == "Пауза после ошибки"
            assert heading.get_last_child().get_label() == "Esc — меню паузы"
        opening = self.bounds(recovery.panel)
        caption = recovery.status.get_label()
        self.capture_widget_png(out / "typing-challenge-dark.png")

        yield from self.send_key_transition("Space", True)
        yield from self.wait_for_error_recovery(resume=False)
        yield from self.wait(.15)
        assert recovery.resume.get_sensitive()
        assert recovery.status.get_label() == "Нажмите пробел, чтобы продолжить"
        if recovery.status.has_css_class("pause-countdown"):
            ready = self.bounds(recovery.panel)
            assert ready == opening, (opening, ready)
        assert recovery.status.get_label() != caption and self.bounds(self.typing_text) == ribbon
        self.capture_widget_png(out / "typing-challenge-ready.png")
        yield from self.send_key_transition("Space", False)
        assert recovery.get_mapped(), "a Space held before the deadline cannot resume"
        yield from self.chord("Ctrl+Space")
        assert recovery.get_mapped(), "modified Space cannot resume"
        yield from self.chord("A")
        assert recovery.get_mapped(), "ordinary keys cannot resume after the deadline"

        yield from self.chord("Esc")
        assert self.paused and self.practice_pause_layer.get_mapped() and not recovery.get_mapped()
        yield from self.chord("Space")
        assert not self.paused and recovery.get_mapped(), "ordinary pause resumes to the error pause"
        yield from self.chord("Space")
        assert not recovery.get_mapped() and self.practice_content.get_sensitive()
        assert self.bounds(self.typing_text) == ribbon
        assert (self.state["progressDone"], self.state["errors"]) == (position, 1)
        assert self.window.get_focus() is self.typing_hero
        yield from self.chord("Space")
        assert (self.state["progressDone"], self.state["errors"]) == (position + 1, 1)
        print("PASS GTK: centered recovery panel, held and modified input, manual pause, and consumed Space.", flush=True)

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
        self.window.get_settings().set_property("gtk-enable-animations", True)
        yield from self.chord("1")
        recovery = self.typing_recovery_view
        if hasattr(recovery, "resume"):
            yield from self.exercise_modal(recovery, position, ribbon)
            return
        assert recovery.get_mapped() and self.practice_content.get_sensitive()
        assert self.typing_pause_menu.get_sensitive() and self.typing_text.get_mapped()
        assert self.state["errors"] == 1 and self.state["progressDone"] == position
        assert recovery.status.get_prev_sibling().get_label() == "Усложнение"
        assert recovery.status.get_label().startswith("Осталось")
        assert recovery.gauge.get_mapped() and recovery.meter.get_mapped()
        opening = self.bounds(recovery.panel)
        assert self.bounds(self.typing_text) == ribbon and opening[1] >= ribbon[1] + ribbon[3]
        self.capture_widget_png(out / "typing-challenge-dark.png")
        yield from self.send_key_transition("Space", True)
        yield from self.wait(.3)
        assert recovery.gauge.progress > 0 and recovery.gauge.lift > 0
        yield from self.os_layout("RU")
        yield from self.os_layout("EN")
        yield from self.chord("1")
        assert self.bounds(recovery.panel) == opening and self.bounds(self.typing_text) == ribbon
        yield from self.wait_for_error_recovery()
        yield from self.wait(.1)
        assert self.typing_recovery_prompt.get_mapped()
        yield from self.send_key_transition("Space", False)
        assert self.typing_recovery_prompt.get_mapped(), "releasing a key held before the deadline cannot advance"
        yield from self.chord("Ctrl+Space")
        assert self.typing_recovery_prompt.get_mapped(), "a modified character cannot satisfy the gate"
        yield from self.send_key_transition("1", True)
        yield from self.chord("Space")
        yield from self.wait(.7)
        assert not recovery.get_mapped() and self.typing_controls.get_sensitive()
        assert self.bounds(self.typing_text) == ribbon
        assert (self.state["progressDone"], self.state["errors"]) == (position + 1, 1)
        assert self.window.get_focus() is self.typing_hero
        yield from self.send_key_transition("1", False)

        yield from self.chord("Esc")
        yield from self.chord("Esc")
        yield from self.os_layout("RU")
        self.typing_pick.set_selected(self.typing_indexes["WordsRU"])
        yield from self.chord("F5")
        assert self.workout == "typing" and not self.window.has_css_class("reference-light")
        recovery = self.typing_recovery_view
        self.window.get_settings().set_property("gtk-enable-animations", False)
        yield from self.chord("1")
        yield from self.wait(.3)
        assert recovery.get_mapped() and not recovery.gauge.light and recovery.gauge.lift == 0
        self.capture_widget_png(out / "typing-challenge-ru-dark.png")
        yield from self.chord("Esc")
        assert self.paused and self.practice_pause_layer.get_mapped() and not recovery.get_mapped()
        yield from self.chord("Space")
        assert not self.paused and recovery.get_mapped()
        yield from self.wait_for_error_recovery()
        self.capture_widget_png(out / "typing-challenge-ready-ru-dark.png")
        yield from self.chord("F10")
        assert self.result_kind == "typing" and not recovery.get_mapped()
        yield from self.chord("Alt+2")
        yield from self.chord("F5")
        assert self.workout == "typing" and self.state["errorPause"] is None
        print("PASS GTK: inline challenge below a stable ribbon, held and modified input, RU/EN, "
              "dark theme, reduced motion, manual pause and a clean new attempt", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = ErrorPauseWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
