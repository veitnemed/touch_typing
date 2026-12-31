"""Verify the curated Practice catalog and the new workouts with native input."""
import os
import re
from pathlib import Path
import subprocess

from app_update import newer, package_version
from test_typing_mixed_native import NativeMixed
from test_preview2_native import QA


class PracticeCatalogWindow(NativeMixed):
    SHARED = ("Project", "CodeAssist", "CodeMixed", "GitBasics", "GitAdvanced",
              "Bilingual", "BilingualDigits", "BilingualSymbols", "ShortsArrows", "NavigationFlow", "NavigationSelection")

    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.environ.get("NABIRASHKA_SMALL") == "1" else (1440, 900)

    def select(self, button):
        assert button.grab_focus()
        yield from self.chord("Enter")

    def expect_reading_layout(self, selected):
        for language in ("RU", "EN"):
            for tier in ("words", "sentences", "marks", "longwords"):
                mode = f"lesson:reading-{language.lower()}-{tier}"
                assert self.typing_rows[mode].has_css_class("reading-course-card")
                assert self.typing_rows[mode].get_mapped() == (language == selected)
                assert mode not in self.typing_section_modes[language]
        assert self.practice_language_buttons[selected].get_active()
        assert all(self.typing_rows[mode].get_mapped() for mode in self.SHARED)
        assert not self.window.has_css_class("reference-light")

    def enter_next_key(self):
        key, modifier = self.state["key"], self.state["modifier"]
        assert key
        previous = self.state["progressDone"]
        yield from self.chord(f"{modifier}+{key}" if modifier else key)
        assert self.state["progressDone"] > previous

    def start_card(self, mode):
        assert self.typing_section == "free"
        yield from self.select(self.typing_rows[mode])
        assert self.workout == "typing" and self.state["mode"] == mode, (mode, self.state.get("mode"))
        assert not self.window.has_css_class("reference-light")

    def return_from_card(self, mode):
        yield from self.select(self.finish_button)
        assert not self.workout and self.typing_section == "free"
        for _ in range(50):
            if self.window.get_focus() is self.typing_rows[mode]:
                return
            yield
        raise AssertionError(f"Lost focus on returning to {mode}")

    def check_python_levels(self):
        manual, assist, mixed = "Project", "CodeAssist", "CodeMixed"
        pickers = self.python_level_pickers
        assert set(pickers) == set(self.SHARED).union(*self.practice_reading_modes.values())
        for mode, picker in pickers.items():
            if mode not in self.SHARED and not picker.get_mapped():
                continue
            assert picker.get_mapped() and picker.get_selected() == 0
            assert [picker.get_model().get_string(i) for i in range(3)] == ["Базовый", "Средний", "Сложный"]
            frame = picker.get_parent()
            measured, bounds = picker.compute_bounds(frame)
            card = self.typing_rows[mode].get_parent()
            assert measured and frame is card
            assert 0 <= bounds.get_y() <= 14 and bounds.get_y() + bounds.get_height() < card.get_height() / 2
            assert 0 <= card.get_width() - bounds.get_x() - bounds.get_width() <= 15
            assert bounds.get_x() > self.pin_buttons[mode].get_width() + 9
            assert bounds.get_x() >= 0 and bounds.get_x() + bounds.get_width() <= frame.get_width() + 1
        picker = pickers[manual]
        assert picker.grab_focus()
        # Open immediately, even when focus has jumped below the viewport.
        # GTK 4.14 cannot place its popover on an off-screen anchor.
        yield from self.chord("Space")
        from gi.repository import Gtk
        popup = next(child for child in picker if isinstance(child, Gtk.Popover))
        for _ in range(60):
            focused = self.window.get_focus()
            if popup.get_mapped() and focused and focused.is_ancestor(popup):
                break
            yield
        else:
            raise AssertionError(("Python difficulty popup did not receive focus", focused))
        found, area = picker.compute_bounds(self.typing_origin_scroller)
        bottom = area.get_y() + area.get_height()
        assert found and area.get_y() >= -1 and bottom <= self.typing_origin_scroller.get_height() + 1, (
            "menu anchor outside the catalog", area.get_y(), bottom, self.typing_origin_scroller.get_height())
        # The open GTK popover owns its arrow and Enter events.
        yield from QA.chord(self, "Down")
        yield from QA.chord(self, "Down")
        yield from QA.chord(self, "Enter")
        assert picker.get_selected() == 2 and not self.workout, (picker.get_selected(), self.workout)
        pickers[assist].set_selected(1)
        assert self.typing_level.get_selected() == 1
        assert [pickers[mode].get_selected() for mode in (manual, assist, mixed)] == [2, 1, 0]
        for mode, level, title in ((manual, 2, "Сложный"), (assist, 1, "Средний"), (mixed, 0, "Базовый")):
            yield from self.start_card(mode)
            assert self.state["level"] == level and title in self.typing_tag.get_label()
            yield from self.return_from_card(mode)
        assert [self.python_level_pickers[mode].get_selected() for mode in (manual, assist, mixed)] == [2, 1, 0]
        picker = self.python_level_pickers[manual]
        assert picker.grab_focus()
        section = picker.get_parent().get_parent().get_parent()
        measured, bounds = section.compute_bounds(self.page)
        assert measured
        self.typing_origin_scroller.get_vadjustment().set_value(max(0, bounds.get_y() - 45))
        yield from self.landmark("python-levels")
        self.typing_rows[manual].grab_focus()
        self.typing_level.set_selected(0)
        assert self.python_level_pickers[manual].get_selected() == 0

    def check_sentences(self, mode, level):
        assert self.typing_rows[mode].grab_focus()
        self.typing_level.set_selected(level)
        label = ("короткие предложения", "предложения средней длины", "длинные предложения")[level]
        assert label in self.typing_summary.get_label()
        yield from self.start_card(mode)
        assert self.state["bilingual"] and self.state["level"] == level
        assert self.state["code"] is None and self.typing_tape_frame.get_mapped()
        assert self.state["wantedLayout"] == "EN"
        first, second = self.state["after"].split(". ", 1)
        second = second.rstrip()
        assert second.endswith(".")
        for phrase, letters in ((first, "a-zA-Z"), (second[:-1], "а-яА-ЯёЁ")):
            assert phrase[0].isupper() and len(phrase.split()) > 1, phrase
            assert re.fullmatch(f"[{letters}0-9 ,]+", phrase), phrase
            if mode == "BilingualDigits":
                assert ", " in phrase and re.search("[0-9]", phrase), phrase
            else:
                assert not re.search("[0-9]", phrase), phrase
        yield from self.type_to_layout_change(140)
        assert self.state["progressDone"] == len(first) + 2
        assert self.state["after"].startswith(second) and self.state["wantedLayout"] == "RU"
        assert self.typing_layout_hint.get_mapped() and self.typing_layout_hint.has_css_class("switch-needed")
        yield from self.os_layout("RU")
        yield from self.type_guided_character()
        assert self.state["errors"] == 0 and not self.paused and not self.window.has_css_class("reference-light")
        yield from self.return_from_card(mode)
        yield from self.os_layout("EN")

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        yield from self.chord("Alt+2")
        yield from self.select(self.typing_catalog_tabs["RU"])
        assert not self.practice_languages.get_mapped()
        assert "lesson:reading-ru-words" not in self.typing_rows
        yield from self.select(self.typing_catalog_tabs["free"])
        yield from self.select(self.practice_language_buttons["EN"])
        self.expect_reading_layout("EN")
        profile = Path(os.environ["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml"
        assert "<TypingPracticeLayout>EN</TypingPracticeLayout>" in profile.read_text()
        section = self.practice_readings.get_parent()
        def section_heading(widget):
            if widget.has_css_class("typing-section-title"):
                return [widget.get_label()]
            titles = []
            child = widget.get_first_child()
            while child is not None:
                titles.extend(section_heading(child))
                child = child.get_next_sibling()
            return titles

        sections = list(section.get_parent())
        assert [section_heading(child.get_first_child()) for child in sections] == [
            ["Связный текст"], ["Код"], ["Терминал"], ["Комбинирование"], ["Печать и навигация"]]
        navigation = sections[-1]
        assert self.navigation_settings_button.get_mapped()
        assert self.navigation_settings_button.get_parent() is navigation.get_first_child()
        grid = navigation.get_last_child()
        assert "ShortsNavigation" not in self.typing_indexes
        cards = [self.typing_rows["ShortsArrows"], self.typing_rows["NavigationFlow"],
                 self.typing_rows["NavigationSelection"], self.navigation_text_card, self.navigation_switch_card]
        assert len(list(grid)) == len(cards)
        for card in cards:
            assert card.get_mapped() and card.get_sensitive()
            assert card.get_parent().get_parent() is grid
            assert card.has_css_class("training-card")
        assert all(card.has_css_class("typing-course-card") for card in cards[2:])
        assert self.practice_layout() == "EN"
        assert self.navigation_language_buttons["EN"].get_mapped()
        assert self.navigation_language_buttons["EN"].get_active()
        assert [badge.get_label() for badge in self.navigation_badges] == ["20 задач · EN"] * 2
        assert self.typing_pick.get_parent() is None
        assert "WordsEN" in self.typing_indexes and "WordsEN" not in self.typing_rows
        assert not any(mode.startswith(("project:", "set:")) for mode in self.typing_rows)
        shared = [self.typing_rows[mode] for mode in self.SHARED]
        yield from self.select(self.navigation_language_buttons["RU"])
        self.expect_reading_layout("RU")
        assert self.navigation_language_buttons["RU"].get_active()
        yield from self.chord("Right")
        self.expect_reading_layout("EN")
        assert self.navigation_language_buttons["EN"].get_active()
        yield from self.chord("Left")
        self.expect_reading_layout("RU")
        assert self.navigation_language_buttons["RU"].get_active()
        assert all(self.typing_rows[mode] is row for mode, row in zip(self.SHARED, shared, strict=True))
        assert self.practice_layout() == "RU"
        assert self.navigation_text_card.get_parent().get_parent() is grid
        assert self.navigation_switch_card.get_parent().get_parent() is grid
        assert [badge.get_label() for badge in self.navigation_badges] == ["20 задач · RU"] * 2
        assert "<TypingPracticeLayout>RU</TypingPracticeLayout>" in profile.read_text()
        yield from self.select(self.typing_catalog_tabs["exams"])
        yield from self.select(self.typing_catalog_tabs["EN"])
        assert self.exam_levels.get_visible_child_name() == "EN"
        assert not self.window.has_css_class("reference-light")
        yield from self.select(self.typing_catalog_tabs["course"])
        assert self.typing_catalog_tabs["RU"].get_active()
        self.navigate("home")
        self.navigate("typing")
        yield from self.select(self.typing_catalog_tabs["free"])
        self.expect_reading_layout("RU")
        yield from self.landmark("275-practice-ru")

        # All navigation cards share the practice language even if the
        # first interaction happens on a keyboard with the other layout.
        yield from self.os_layout("EN")
        for mode in ("ShortsArrows", "NavigationFlow", "NavigationSelection"):
            yield from self.start_card(mode)
            assert self.state["wantedLayout"] == "RU"
            if mode != "ShortsArrows":
                assert self.navigation_editor.get_mapped() and not self.typing_tape_frame.get_mapped()
                assert self.navigation_editor.layout_hint == ("RU" if mode == "NavigationFlow" else "")
                if mode == "NavigationSelection":
                    yield from self.chord("LShift+Right")
                    assert self.state["progressDone"] == 1
            yield from self.return_from_card(mode)

        yield from self.os_layout("RU")
        mode = "lesson:reading-ru-longwords"
        yield from self.start_card(mode)
        assert self.state["progressTotal"] >= 600 and self.state["after"].islower()
        yield from self.enter_next_key()
        yield from self.return_from_card(mode)
        assert self.practice_language_buttons["RU"].get_active()

        yield from self.os_layout("EN")
        yield from self.select(self.practice_language_buttons["EN"])
        yield from self.landmark("275-practice-en")
        if hasattr(self, "python_level_pickers"):
            yield from self.check_python_levels()
        # A new keyboard choice can land before GTK's first frame after Finish.
        # The delayed scroll restoration must never steal the new focus.
        self.typing_origin = ("card", "GitBasics", 0)
        self.return_from_typing()
        next_card = self.typing_rows["GitAdvanced"]
        assert next_card.grab_focus()
        for _ in range(8):
            yield
        assert self.window.get_focus() is next_card, "stale restoration stole a new choice"
        for mode in ("GitBasics", "GitAdvanced"):
            yield from self.start_card(mode)
            code = self.state["code"]
            assert code["syntax"] == "shell" and len(code["rows"]) == 4 and code["rows"][0].startswith("git ")
            assert self.code_heading.get_label() == "› Практика Git_"
            assert code["help"] and self.typing_detail.get_label() == code["help"]
            for _ in range(110):
                if self.state["key"] == "Enter":
                    break
                yield from self.enter_next_key()
            else:
                raise AssertionError("Could not reach the end of a Git command")
            yield from self.enter_next_key()
            assert self.state["code"]["line"] == code["line"] + 1 and self.state["errors"] == 0
            assert self.state["code"]["help"] and self.typing_detail.get_label() == self.state["code"]["help"]
            yield from self.landmark("275-" + mode)
            yield from self.return_from_card(mode)

        for mode in ("CodeMixed", "Bilingual", "BilingualDigits", "BilingualSymbols"):
            if mode in ("Bilingual", "BilingualDigits") and newer(package_version(), "3.4.12"):
                for level in range(3):
                    yield from self.check_sentences(mode, level)
                continue
            yield from self.start_card(mode)
            assert self.state["bilingual"]
            if mode == "CodeMixed":
                assert self.state["code"]["syntax"] == "python" and self.code_view.get_mapped()
            else:
                assert self.state["code"] is None and self.typing_tape_frame.get_mapped()
            assert self.state["wantedLayout"] == "EN"
            for _ in range(140):
                if self.state["wantedLayout"] == "RU":
                    break
                yield from self.enter_next_key()
            else:
                raise AssertionError(f"Missing RU handoff for {mode}")
            assert self.typing_layout_hint.get_mapped()
            yield from self.os_layout("RU")
            yield from self.enter_next_key()
            assert not self.window.has_css_class("reference-light")
            assert self.state["errors"] == 0 and not self.paused
            yield from self.return_from_card(mode)
            yield from self.os_layout("EN")
        print("PASS Practice layout persistence and isolation, reading origins, Git command lines, and all bilingual workouts.",
              flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = PracticeCatalogWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
