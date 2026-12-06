"""Verify the return to a lesson card and the next fresh start with real keys."""
import os

from gi.repository import Gtk
from test_typing_cycles_native import TypingCycles, out
from test_typing_mixed_native import NativeMixed


class JourneyWindow(TypingCycles):
    def do_activate(self):
        self.window_size = tuple(map(int, os.environ.get("TT_HISTORY_SIZE", "960x600").split("x")))
        super().do_activate()
        self.window.unmaximize()
        self.window.set_default_size(*self.window_size)

    def activate_button(self, control):
        assert control.grab_focus()
        yield from self.chord("Enter")

    def find_button(self, container, caption):
        """Find a visible control by what the learner sees."""
        if isinstance(container, Gtk.Button) and container.get_label() == caption:
            return container
        child = container.get_first_child()
        while child:
            if child.get_visible() and (found := self.find_button(child, caption)):
                return found
            child = child.get_next_sibling()
        return None

    @staticmethod
    def await_ui(condition, label):
        for _ in range(90):
            if condition():
                return
            yield
        raise AssertionError(label)

    def exercise(self):
        self.focus_window()
        yield from NativeMixed.os_layout("EN")
        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.practice_language_buttons["EN"])
        mode = "lesson:reading-en-words"
        self.typing_level.set_selected(1)
        yield from self.activate_button(self.typing_rows[mode])
        yield from self.type_words(self.state["progressTotal"])
        assert self.result_kind == "typing" and self.state["errors"] == 0
        record, = self.call("practice-history")
        assert record["kind"] == "typing" and record["launch"]["mode"] == mode
        yield from self.chord("Esc")
        assert self.mode == "typing" and self.typing_section == "free"
        assert self.window.get_focus() is self.typing_rows[mode]
        yield from self.chord("Alt+5")
        assert self.mode == "typing"
        yield from self.activate_button(self.typing_rows[mode])
        assert self.state["waitingForInput"]
        assert (self.state["progressDone"], self.state["errors"], self.state["seconds"]) == (0, 0, 0)
        print("PASS completed lesson records, return to its catalog and fresh next attempt", flush=True)


if __name__ == "__main__":
    app = JourneyWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
