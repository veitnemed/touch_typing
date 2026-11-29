"""Exercise Win+Space with physical keys and a separate X window taking real focus."""
import ctypes as C
import subprocess
import time

from test_preview2_native import QA
from test_typing_mixed_native import NativeMixed, ptr, x, xkb_group


class LayoutSwitchWindow(NativeMixed):
    def wait_for(self, condition, message):
        deadline = time.monotonic() + 4
        while not condition() and time.monotonic() < deadline:
            yield
        assert condition(), message

    def move_to_other_window(self):
        assert x.XSetInputFocus(ptr, self.other, 1, 0)
        x.XSync(ptr, False)
        yield from self.wait_for(lambda: not self.window.is_active(), "Expected a real FocusOut")

    def return_to_trainer(self):
        self.focus_window()
        yield from self.wait_for(self.window.is_active, "Trainer did not regain focus")

    def switch(self, side="LSuper", popup=False):
        previous = xkb_group()
        def paused():
            return self.lab.state["paused"] if self.lab else self.paused
        initially_paused = paused()
        if popup:
            yield from self.move_to_other_window()
        # A desktop may consume both key events. Observe the OS group itself.
        yield from QA.chord(self, side + "+Space")
        assert xkb_group() == 1 - previous, ("The physical layout shortcut did not switch XKB", side)
        if popup:
            yield from self.return_to_trainer()
            deadline = time.monotonic() + .4
            while time.monotonic() < deadline:
                assert paused() == initially_paused, "Layout chooser changed the pause state"
                yield

    def typing(self):
        yield from self.chord("Alt+2")
        self.typing_catalog_tabs["mixed"].grab_focus()
        yield from self.chord("Enter")
        self.typing_rows["Bilingual"].grab_focus()
        yield from self.chord("Enter")
        assert self.workout == "typing" and self.state["wantedLayout"] == "EN"
        while self.state["wantedLayout"] == "EN":
            yield from self.chord(self.state["key"])
        position = self.state["progressDone"], self.state["errors"]
        yield from self.switch(popup=True)
        assert not self.paused, "Opening the system layout chooser paused bilingual typing"
        yield from self.wait_for(lambda: self.layout == "RU", "Layout indicator still shows EN")
        assert (self.state["progressDone"], self.state["errors"]) == position
        yield from self.chord(self.state["key"])
        assert self.state["progressDone"] == position[0] + 1

        yield from self.chord("Esc")
        assert self.paused and self.practice_pause_layer.get_mapped()
        position = self.state["progressDone"], self.state["errors"]
        yield from self.switch("RSuper")
        yield from self.switch(popup=True)
        assert self.paused and (self.state["progressDone"], self.state["errors"]) == position
        yield from self.chord("Space")
        assert not self.paused

        # Keep the old behavior when the learner actually switches applications.
        yield from self.move_to_other_window()
        yield from self.wait_for(lambda: self.paused, "Leaving the trainer did not pause it")
        yield from self.switch()  # Already working in a different window.
        yield from self.return_to_trainer()
        assert self.paused, "A later layout change in another window resumed the lesson"
        yield from QA.chord(self, "Esc")
        assert not self.workout and self.mode == "typing"

    def live(self):
        self.navigate("home")
        self.home_cards["chrome"].grab_focus()
        yield from self.chord("Enter")
        lab = self.lab
        yield from self.wait_for(lambda: lab.active and not lab.state["paused"], "Live did not start")
        assert lab.window_only_keys
        position = (lab.state["solved"], lab.state["errors"], lab.state["task"]["id"])
        yield from self.switch("RSuper")
        yield from self.switch(popup=True)
        assert not lab.state["paused"], "Using the system layout chooser paused Live"
        assert (lab.state["solved"], lab.state["errors"], lab.state["task"]["id"]) == position
        yield from self.chord("Esc")
        assert lab.state["paused"]
        yield from self.switch()
        assert lab.state["paused"], "A modified Space resumed Live"
        yield from self.chord("Space")
        yield from self.wait_for(lambda: not lab.state["paused"], "Space did not resume Live")
        yield from self.chord("Esc")
        yield from QA.chord(self, "Esc")
        assert self.lab is None or not self.lab.active

    def shortcuts(self):
        self.navigate("shortcuts")
        self.set_group("tab-new")
        yield from self.chord("F5")
        assert self.workout == "shortcuts" and not self.paused
        position = self.state["solved"], self.state["score"]["count"]
        yield from self.switch("RSuper")
        yield from self.switch(popup=True)
        assert not self.paused, "Switching system layout paused shortcut practice"
        yield from self.chord("Esc")
        assert self.paused
        yield from self.switch()
        assert self.paused, "A modified Space resumed shortcut practice"
        assert (self.state["solved"], self.state["score"]["count"]) == position
        yield from self.chord("Space")
        assert not self.paused

        # Forward layout is an authored exercise. It requires a real A/Ф pair.
        yield from self.chord("Esc")
        yield from QA.chord(self, "Esc")
        self.set_group("layout-forward")
        yield from self.chord("F5")
        assert self.state["activity"] == "layout"
        yield from self.chord("A")
        assert self.state["activity"] == "layout-after"
        yield from self.switch()
        assert not self.paused and self.state["solved"] == 0
        yield from self.chord("A")
        assert self.state["solved"] == 1, self.state["status"]

    def exercise(self):
        x.XCreateSimpleWindow.argtypes = [C.c_void_p, C.c_ulong, C.c_int, C.c_int,
                                          C.c_uint, C.c_uint, C.c_uint, C.c_ulong, C.c_ulong]
        x.XCreateSimpleWindow.restype = C.c_ulong
        x.XMapWindow.argtypes = x.XDestroyWindow.argtypes = [C.c_void_p, C.c_ulong]
        self.other = x.XCreateSimpleWindow(ptr, x.XDefaultRootWindow(ptr), 0, 0, 32, 32, 0, 0, 0)
        x.XMapWindow(ptr, self.other)
        x.XSync(ptr, False)
        try:
            subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", "",
                            "-option", "grp:win_space_toggle"], check=True)
            yield from self.return_to_trainer()
            yield from self.os_layout("EN")
            yield from self.typing()
            yield from self.live()
            yield from self.shortcuts()
            print("PASS physical Win+Space, popup focus, pause controls and lesson input across all three modes")
        finally:
            x.XDestroyWindow(ptr, self.other)
            x.XSync(ptr, False)


if __name__ == "__main__":
    app = LayoutSwitchWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
