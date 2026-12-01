"""Verify the completed-training history in an ordinary GTK session on X11."""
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
        assert self.mode == "home"
        yield from NativeMixed.os_layout("EN")
        yield from self.chord("Alt+5")
        assert self.mode == "history" and not self.history_cards
        assert self.call("practice-history") == []
        yield from self.landmark("activity-01-empty")

        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.typing_rows["WordsEN"])
        yield from self.type_words(3)
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        yield from self.chord("Alt+5")
        assert self.mode == "history" and not self.history_cards
        assert self.call("practice-history") == []

        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        self.typing_rows["WordsEN"].grab_focus()
        self.typing_level.set_selected(1)
        yield from self.activate_button(self.typing_rows["WordsEN"])
        assert self.state["level"] == 1
        yield from self.type_words(self.state["progressTotal"])
        assert self.result_kind == "typing" and self.state["errors"] == 0
        yield from self.chord("Alt+5")
        typing, = self.call("practice-history")
        assert typing["kind"] == "typing" and typing["launch"]["mode"] == "WordsEN"
        assert typing["launch"]["level"] == 1
        assert set(self.history_cards) == {typing["id"]}
        assert self.history_cards[typing["id"]].has_css_class("training-card")
        yield from self.landmark("activity-02-completed")
        only_card = self.history_cards[typing["id"]]
        assert 90 <= only_card.get_height() <= 150, only_card.get_height()
        assert only_card.get_width() <= self.window.get_width() // 2, only_card.get_width()

        yield from self.activate_button(self.history_cards[typing["id"]])
        assert self.from_history and self.workout == "typing" and self.state["mode"] == "WordsEN"
        assert self.state["level"] == 1
        assert (self.state["progressDone"], self.state["errors"], self.state["seconds"]) == (0, 0, 0)
        yield from self.type_words(1)
        yield from self.chord("Esc")
        assert self.paused and self.state["progressDone"] == 1
        yield from self.chord("Esc")
        assert self.mode == "history" and not self.from_history
        assert set(self.history_cards) == {typing["id"]}

        yield from self.chord("Alt+6")
        self.preset_repetition_picker.set_selected(0)
        yield from self.activate_button(self.preset_cards["editing"][0])
        assert self.workout == "shortcuts" and self.state["preset"] == "editing"
        total = self.state["limit"]
        for _ in range(total):
            keys = "+".join(key["key"] for key in self.state["guide"]["steps"][self.state["step"]])
            yield from self.chord(keys)
        assert self.result_kind == "shortcuts"
        yield from self.chord("Alt+5")
        rows = self.call("practice-history")
        assert len(rows) == 2, rows
        shortcuts = next(item for item in rows if item["kind"] == "shortcuts")
        assert shortcuts["launch"]["preset"] == "editing"
        assert set(self.history_cards) == {typing["id"], shortcuts["id"]}
        self.toggle_reference_theme()
        yield from self.landmark("activity-03-history-light")
        heights = [card.get_height() for card in self.history_cards.values()]
        assert all(90 <= height <= 150 for height in heights), heights
        yield from self.activate_button(self.history_cards[shortcuts["id"]])
        assert self.from_history and self.workout == "shortcuts" and self.state["preset"] == "editing"
        assert self.state["solved"] == 0 and self.state["limit"] == total
        escape = self.chord_codes("Esc")[0]
        presses = self.received.get((escape, True), 0)
        releases = self.received.get((escape, False), 0)
        previously_down = dict(self.physical_keyboard.down)
        yield from self.chord("Esc")
        yield from self.await_ui(lambda: self.received.get((escape, False), 0) > releases,
                                 "Escape is delivered to the shortcut replay window")
        assert self.paused, (self.state["exitKey"], self.received.get((escape, True), 0) - presses,
                             previously_down, self.physical_keyboard.down, self.window.is_active())
        yield from self.chord("Esc")
        yield from self.await_ui(lambda: self.mode == "history", "Escape returns to the history page")
        assert self.mode == "history" and len(self.history_cards) == 2
        print("PASS completed GTK history: empty, abandoned attempts excluded, typing and preset replay from zero, both themes", flush=True)


if __name__ == "__main__":
    app = JourneyWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
