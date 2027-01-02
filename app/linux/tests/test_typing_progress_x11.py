"""Exercise the shared typing keyboard and Progress menu on a real GTK display."""

import subprocess

from test_typing_mixed_native import DEV, NativeMixed, out, ptr, x, xkb_group
from test_preview2_native import QA


class TypingProgress(NativeMixed):
    def __init__(self):
        super().__init__()
        self.window_size = (960, 600)

    def build_progress(self):
        super().build_progress()
        # Check the page before returning to GTK, without advancing the timer.
        height = self.body.get_height()
        assert height > 0
        assert self.page.has_css_class("compact-height") == (height <= 650), height
        print("PASS Progress layout ready on entry, body height", height, flush=True)

    def open_progress(self):
        self.navigation_menu.popup()
        assert self.navigation["progress"].grab_focus()
        yield from QA.chord(self, "Enter")
        assert self.mode == "progress" and self.navigation["progress"].has_css_class("active")
        assert not self.window.has_css_class("reference-light")

    def assert_keyboard_fits(self):
        view = self.typing_progress_view
        for widget in (view.guide.board, view.details, view.legend, view.start_button, view.selection_note):
            measured, bounds = widget.compute_bounds(self.window)
            assert measured
            assert 0 < bounds.get_x() < bounds.get_x() + bounds.get_width() <= self.window.get_width()
            assert 0 < bounds.get_y() < bounds.get_y() + bounds.get_height() <= self.window.get_height()

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        yield from self.open_progress()
        assert self.progress_language_buttons["EN"].grab_focus()
        yield from self.chord("Enter")
        assert self.progress_language_buttons["EN"].get_active()
        view = self.typing_progress_view
        assert view.keys and all(cap.has_css_class("accuracy-untested") for cap, _ in view.keys.values())
        assert "первых нажатий" in view.details.get_label()
        assert not view.add_mistakes.get_visible() and not view.suggestions
        yield from self.landmark("typing-progress-empty")
        self.assert_keyboard_fits()

        # A pre-counter profile knows the expected letter, but has no
        # attempts denominator. Suggestions must not paint a 0% key.
        view.paint("EN", {"D": {"historyMisses": 1}})
        assert view.suggestions == [("D", "d", 1)]
        assert "Ошибки из истории" in view.selection_note.get_label()
        assert "точность неизвестна" in view.keys["D"][0].get_tooltip_text()
        assert "после новых нажатий" in view.details.get_label()
        assert all(cap.has_css_class("accuracy-untested") for cap, _ in view.keys.values())
        yield from self.landmark("typing-progress-early")
        self.assert_keyboard_fits()
        assert view.add_mistakes.grab_focus()
        yield from self.chord("Enter")
        assert view.chosen() == {"D"} and view.start_button.has_focus()
        view.toggle_key("D")
        self.select_progress_language("EN")
        assert not view.chosen() and not view.suggestions

        # Multi-key selections are independent by language and Shift layer.
        assert not view.start_button.get_sensitive()
        view.toggle_key("A")
        view.toggle_key("S")
        assert view.chosen() == {"A", "S"} and view.start_button.get_sensitive()
        view.toggle_key("1")
        assert not view.start_button.get_sensitive() and "только буквы" in view.selection_note.get_label()
        view.words_only.set_active(False)
        assert view.start_button.get_sensitive()
        self.select_progress_layer("symbols")
        assert view.chosen() == set() and view.keys["1"][0].get_label() == "!"
        view.toggle_key("1")
        assert view.chosen() == {"1"}
        self.select_progress_language("RU")
        assert view.chosen() == set()
        self.select_progress_language("EN")
        assert view.chosen() == {"1"}
        self.select_progress_layer("base")
        assert view.chosen() == {"A", "S", "1"}
        for key in tuple(view.chosen()):
            view.toggle_key(key)
        view.words_only.set_active(True)

        # Fixed test values cover all band boundaries independently from the
        # generated lesson text. The remainder uses the real statistics store.
        data = {key: {"attempts": 100, "correct": correct} for key, correct in
                zip("ASDFGH", (69, 70, 84, 85, 94, 95))}
        view.paint("EN", data)
        assert [view.band(view.percentage(data[key])) for key in "ASDFGH"] == [
            "low", "developing", "developing", "steady", "steady", "strong"]
        for key in data:
            assert view.keys[key][0].has_css_class("accuracy-" + view.band(view.percentage(data[key])))
        assert view.guide.board.grab_focus()
        for _ in range(6):
            yield from self.chord("Right")
        assert view.selected == "H"
        assert view.details.get_label() == f"{view.keys['H'][0].get_label().splitlines()[0]} · 95% · 95 из 100 верно"
        yield from self.landmark("typing-progress-colors")
        self.assert_keyboard_fits()
        assert [item[0] for item in view.suggestions] == ["A", "S", "D"]
        assert "31 из 100" in view.selection_note.get_label() and not view.chosen()
        assert view.start_button.get_sensitive() and view.start_button.get_label() == "Отработать a, s, d"
        yield from self.chord("Enter")
        assert view.chosen() == {"H"}
        yield from self.chord("Shift+Tab")
        assert view.start_button.has_focus()
        yield from self.chord("Shift+Tab")
        assert view.add_mistakes.has_focus()
        yield from self.chord("Enter")
        assert view.chosen() == set("ASDH") and view.start_button.has_focus()
        assert not view.add_mistakes.get_sensitive()
        yield from self.landmark("typing-progress-added")
        for key in tuple(view.chosen()):
            view.toggle_key(key)
        assert view.guide.board.grab_focus()

        # Old accumulated data can all be green. Frequent letters should not
        # crowd out the three recurring problems with higher relative error.
        green = {letter: dict(attempts=100, correct=100) for letter in "ABCDEFGHIJKLMNOPQRSTUVWXYZ"}
        for letter, n, m in (("A", 10000, 60), ("E", 5000, 50), ("S", 300, 12), ("D", 200, 9), ("V", 500, 25)):
            green[letter] = dict(attempts=n, correct=n-m)
        view.select_key(None)
        view.paint("EN", green)
        assert all(view.keys[k][0].has_css_class("accuracy-strong") for k in green)
        assert [k for k, _, _ in view.suggestions] == list("VDS")
        assert view.start_button.get_label() == "Отработать v, d, s"
        assert all(view.keys[k][0].has_css_class("progress-key-focus") for k in "VDS")
        yield from self.landmark("typing-progress-all-green")
        self.assert_keyboard_fits()
        view.threshold.set_selected(100 - view.green_min)
        assert view.band_labels["steady"].get_label() == "85–99%"
        assert all(view.keys[k][0].has_css_class("accuracy-steady") for k in "AESDV")
        assert view.keys["B"][0].has_css_class("accuracy-strong")
        assert [k for k, _, _ in view.suggestions] == list("VDS")
        yield from self.landmark("typing-progress-strict")
        self.assert_keyboard_fits()
        view.threshold.set_selected(95 - view.green_min)
        assert view.band_labels["steady"].get_label() == "85–94%"
        assert all(view.keys[k][0].has_css_class("accuracy-strong") for k in green)
        view.paint("EN", None)
        assert not view.add_mistakes.get_visible() and not view.suggestions
        assert all(cap.has_css_class("accuracy-untested") for cap, _ in view.keys.values())
        assert "Не удалось загрузить статистику" in view.details.get_label()
        yield from self.chord("Right")
        assert view.selected in view.keys
        assert "Не удалось загрузить статистику" in view.details.get_label()

        assert self.progress_language_buttons["EN"].grab_focus()
        yield from self.chord("Left")
        assert self.progress_language_buttons["RU"].get_active() and xkb_group() == 0
        assert view.keys["A"][0].get_label().casefold() == "ф"
        assert all(cap.has_css_class("accuracy-untested") for cap, _ in view.keys.values())
        yield from self.chord("Right")
        assert self.progress_language_buttons["EN"].get_active() and view.keys["A"][0].get_label().casefold() == "a"

        yield from self.chord("Alt+2")
        assert self.typing_catalog_tabs["free"].grab_focus()
        yield from self.chord("Enter")
        assert self.practice_language_buttons["EN"].grab_focus()
        yield from self.chord("Enter")
        assert self.typing_rows["lesson:reading-en-words"].grab_focus()
        yield from self.chord("Space")
        assert set(self.guide.board.cells) == set(view.keys)
        key = self.state["key"]
        yield from self.chord(key)
        assert self.state["progressDone"] == 1
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        yield from self.open_progress()
        trained = self.typing_progress_view.keys[key][0]
        assert trained.has_css_class("accuracy-untested") and trained.get_label().endswith("\n1")
        assert "100% · 1 из 1 верно" in trained.get_tooltip_text()
        assert self.progress_language_buttons["RU"].grab_focus()
        yield from self.chord("Enter")
        assert trained.has_css_class("accuracy-untested")
        yield from self.landmark("typing-progress-russian")

        before = self.call("typing-key-accuracy", layout="EN")
        yield from self.choose("Digits", layout="EN")
        assert x.XkbLockModifiers(ptr, DEV, 1 << 4, 1 << 4)
        x.XSync(ptr, False)
        digit = self.state["expected"]
        pad = "NumPad" + digit
        yield from self.chord(pad)
        assert self.last_event["text"] == digit and self.state["progressDone"] == 1
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        yield from self.open_progress()
        assert self.progress_language_buttons["EN"].grab_focus()
        yield from self.chord("Enter")
        view = self.typing_progress_view
        assert pad not in view.accuracy
        assert view.accuracy[digit]["attempts"] == before.get(digit, {}).get("attempts", 0) + 1
        assert view.accuracy[digit]["correct"] == before.get(digit, {}).get("correct", 0) + 1
        assert view.keys[pad][0].has_css_class("accuracy-untested")

        self.library = self.call("settings", keyboardProfile="standard")
        yield from self.chord("Alt+2")
        yield from self.open_progress()
        view = self.typing_progress_view
        assert not view.guide.board.matebook and "F1" not in view.keys and "Space" in view.keys
        yield from self.landmark("typing-progress-standard")
        self.assert_keyboard_fits()
        assert (out / "typing-progress-colors.png").is_file()
        view.select_key("A")
        assert view.guide.board.grab_focus()
        yield from self.chord("Enter")
        assert view.chosen() == {"A"} and view.start_button.get_sensitive()
        assert view.start_button.grab_focus()
        yield from self.chord("Enter")
        yield from self.wait_for_typing_reply()
        assert self.workout == "typing" and self.state.get("isReview")
        assert self.typing_review_source.startswith("keys/")
        assert self.state.get("after") and self.state["after"].islower()
        yield from self.chord("Esc")
        assert self.paused
        self.restart_practice()
        yield from self.wait_for_typing_reply()
        assert self.workout == "typing" and not self.paused and self.state.get("isReview")
        yield from self.chord("Esc")
        assert self.paused
        yield from self.chord("Esc")
        yield from self.wait_for_typing_reply()
        assert self.mode == "progress"
        returned = self.typing_progress_view
        assert returned.chosen() == {"A"} and returned.start_button.has_focus()
        assert returned.words_only.get_active() and returned.start_button.get_sensitive()
        yield from self.landmark("typing-progress-return")
        self.assert_keyboard_fits()
        returned.toggle_key("A")
        # A real error in an abandoned exercise is immediately available from
        # the map, even though the workout did not qualify for a result.
        self.library = self.call("settings", typingErrorPauseSeconds=0)
        yield from self.choose("English", layout="EN")
        yield from self.type_guided_character()
        while not self.state["after"][0].islower():
            yield from self.type_guided_character()
        wrong_target = self.state["key"]
        yield from self.chord("Z" if wrong_target != "Z" else "X")
        yield from self.wait_for_typing_reply()
        assert self.state["errors"] == 1
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        yield from self.open_progress()
        self.select_progress_language("EN")
        view = self.typing_progress_view
        assert view.suggestions[0][0] == wrong_target and not view.chosen()
        assert view.accuracy[wrong_target]["recentMisses"] == 1
        assert view.start_button.get_sensitive()
        yield from self.landmark("typing-progress-early-exit")
        assert view.start_button.grab_focus()
        yield from self.chord("Enter")
        yield from self.wait_for_typing_reply()
        assert self.workout == "typing" and self.state["isReview"]
        assert self.key_review_options["keys"] == [wrong_target]
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        yield from self.wait_for_typing_reply()
        assert self.mode == "progress" and not self.typing_progress_view.chosen()
        print("PASS GTK progress menu, standard and MateBook geometry, five colors, RU/EN and recorded input", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = TypingProgress()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
