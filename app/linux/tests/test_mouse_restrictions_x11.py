"""Verify the mouse filter using native XTest input on a disposable X11 display."""
import os
from collections import Counter
from pathlib import Path

from test_practice_focus_x11 import PracticeFocusWindow
from touch_typing import MOUSE_RESTRICTIONS, MOUSE_RESET_CHORD


class MouseRestrictionsWindow(PracticeFocusWindow):
    def exercise(self):
        for _ in range(10):
            yield
        self.focus_window()
        keys = [field for field, _ in MOUSE_RESTRICTIONS]
        assert not any(self.library[key] for key in keys)
        calls = Counter()
        controls = dict(self.window_action_controls, restrictMouseHome=self.home_button)
        for key, widget in controls.items():
            widget.connect("clicked", lambda _, action=key: calls.update((action,)))
        # Observe real Gtk.Window close requests without ending the test.
        closes = []
        self.window.connect("close-request", lambda *_: closes.append(True) or True)
        yield from self.click(controls["restrictMouseClose"])
        assert calls["restrictMouseClose"] == 1 and len(closes) == 1, (calls, closes)

        self.navigate("settings")
        for key in keys:
            control = self.mouse_restriction_controls[key]
            assert control.grab_focus()
            yield from self.chord("Space")
            assert control.get_active() and self.library[key], (key, self.library[key])
        self.navigate("home")
        for key, widget in controls.items():
            before = calls.copy()
            yield from self.click(widget)
            assert calls == before and self.mode == "home" and len(closes) == 1, (key, calls, self.mode)
        # A regular menu still responds to mouse; the same restricted logo
        # responds to keyboard activation and Alt+0.
        yield from self.click(self.navigation_menu)
        assert self.navigation_menu.get_popover().get_mapped()
        yield from self.chord("Esc")
        assert self.home_button.grab_focus()
        yield from self.chord("Space")
        assert self.mode == "dashboard" and calls["restrictMouseHome"] == 1
        self.navigate("home")
        yield from self.chord("Alt+0")
        assert self.mode == "dashboard"

        # A failed profile write must still restore pointer access for this run.
        blocker = Path(os.environ["TOUCH_TYPING_QA_DATA_ROOT"]) / "TouchTypingStudio-QA/progress.xml.writing"
        blocker.mkdir()
        try:
            yield from self.chord(MOUSE_RESET_CHORD)
            assert self.mouse_reset_pending and not any(self.mouse_restricted(key) for key in keys)
            assert self.engine.storage_error
            assert "не сохранён" in self.banner.get_label()
            self.navigate("home")
            yield from self.click(self.home_button)
            assert self.mode == "dashboard" and calls["restrictMouseHome"] == 2
        finally:
            blocker.rmdir()

        yield from self.chord(MOUSE_RESET_CHORD)
        assert not self.mouse_reset_pending
        assert not any(self.call("library")[key] for key in keys)
        yield from self.click(controls["restrictMouseClose"])
        assert len(closes) == 2
        print("PASS mouse-only window/logo restrictions, existing keyboard actions and persistent/fail-open recovery",
              flush=True)


if __name__ == "__main__":
    app = MouseRestrictionsWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
