"""Verify the curated Practice catalog and the new workouts with native input."""
import os
from pathlib import Path
import subprocess

from test_typing_mixed_native import NativeMixed


class PracticeCatalogWindow(NativeMixed):
    SHARED = ("Project", "CodeAssist", "CodeMixed", "GitBasics", "GitAdvanced",
              "Bilingual", "BilingualDigits", "BilingualSymbols")

    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.environ.get("NABIRASHKA_SMALL") == "1" else (1440, 900)

    def select(self, button):
        assert button.grab_focus()
        yield from self.chord("Enter")

    def expect_reading_layout(self, selected):
        for language in ("RU", "EN"):
            for tier in ("words", "sentences", "marks"):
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
        assert self.workout == "typing" and self.state["mode"] == mode
        assert not self.window.has_css_class("reference-light")

    def return_from_card(self, mode):
        yield from self.select(self.finish_button)
        assert not self.workout and self.typing_section == "free"
        for _ in range(50):
            if self.window.get_focus() is self.typing_rows[mode]:
                return
            yield
        raise AssertionError(f"Lost focus on returning to {mode}")

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        yield from self.chord("Alt+2")
        yield from self.select(self.typing_catalog_tabs["RU"])
        assert not self.practice_languages.get_mapped()
        assert not self.typing_rows["lesson:reading-ru-words"].get_mapped()
        yield from self.select(self.typing_catalog_tabs["free"])
        yield from self.select(self.practice_language_buttons["EN"])
        self.expect_reading_layout("EN")
        profile = Path(os.environ["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml"
        assert "<TypingPracticeLayout>EN</TypingPracticeLayout>" in profile.read_text()
        section = self.practice_readings.get_parent()
        assert [child.get_first_child().get_label() for child in section.get_parent()] == [
            "Связный текст", "Код", "Терминал", "Комбинирование"]
        assert self.typing_pick.get_parent() is None
        assert "WordsEN" in self.typing_indexes and "WordsEN" not in self.typing_rows
        assert not any(mode.startswith(("project:", "set:")) for mode in self.typing_rows)
        shared = [self.typing_rows[mode] for mode in self.SHARED]
        yield from self.chord("Left")
        self.expect_reading_layout("RU")
        assert all(self.typing_rows[mode] is row for mode, row in zip(self.SHARED, shared, strict=True))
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

        yield from self.os_layout("RU")
        mode = "lesson:reading-ru-words"
        yield from self.start_card(mode)
        yield from self.enter_next_key()
        yield from self.return_from_card(mode)
        assert self.practice_language_buttons["RU"].get_active()

        yield from self.os_layout("EN")
        yield from self.select(self.practice_language_buttons["EN"])
        yield from self.landmark("275-practice-en")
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
