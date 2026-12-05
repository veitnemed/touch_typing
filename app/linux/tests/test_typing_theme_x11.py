"""Verify the language-owned Typing theme in an isolated GTK/X11 session."""

import subprocess

from test_preview2_native import QA
from test_typing_mixed_native import NativeMixed


class TypingTheme(NativeMixed):
    def theme(self, light, locked=True):
        assert self.window.has_css_class("reference-light") == light
        assert self.window.has_css_class("typing-theme-lock") == locked
        assert self.theme_button.get_visible() != locked

    def option(self, widget, key="Enter"):
        assert widget.grab_focus()
        yield from self.chord(key)

    def phase(self, locale):
        self.theme(locale == "RU")
        assert self.typing_session_language == locale
        assert self.typing_arcade.light == (locale == "RU")

    def dismiss_workout(self):
        yield from self.chord("Esc")
        assert self.paused
        yield from self.chord("Esc")
        assert not self.workout and not self.paused

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        if not self.library.get("lightTheme"):
            yield from self.option(self.theme_button, "Space")
        self.theme(True, locked=False)
        yield from self.chord("Alt+2")
        self.theme(False)
        ru, en = (self.typing_catalog_tabs[key] for key in ("RU", "EN"))
        assert (ru.get_label(), en.get_label()) == ("RU", "EN")
        assert (ru.get_active(), en.get_active()) == (False, True)
        self.toggle_reference_theme()
        self.theme(False)
        assert self.call("library")["lightTheme"] is True
        yield from self.option(en, "Left")
        assert self.window.get_focus() is ru
        assert (ru.get_active(), en.get_active()) == (True, False)
        self.theme(True)
        yield from self.landmark("typing-theme-ru-course")
        yield from self.option(ru, "Right")
        assert self.window.get_focus() is en
        assert (ru.get_active(), en.get_active()) == (False, True)
        self.theme(False)
        yield from self.landmark("typing-theme-en-course")

        yield from self.option(self.typing_catalog_tabs["free"])
        self.theme(False)
        yield from self.os_layout("RU")
        yield from self.option(self.typing_rows["WordsRU"])
        self.phase("RU")
        yield from self.chord(self.state["key"])
        assert self.state["progressDone"] == 1
        yield from self.chord("Esc")
        assert self.paused
        self.theme(True)
        yield from self.chord("Space")
        self.phase("RU")
        yield from self.chord("F10")
        assert self.result_kind == "typing"
        self.theme(True)
        yield from self.option(self.result_default)
        assert self.workout == "typing" and self.state["progressDone"] == 0
        self.phase("RU")
        yield from self.dismiss_workout()
        self.theme(False)

        yield from self.option(self.typing_catalog_tabs["course"])
        yield from self.option(self.typing_catalog_tabs["RU"])
        yield from self.option(self.typing_catalog_tabs["free"])
        yield from self.os_layout("EN")
        yield from self.option(self.typing_rows["Bilingual"])
        self.phase("RU")
        assert self.state["wantedLayout"] == "EN"
        yield from self.os_layout("RU")
        self.phase("RU")
        assert self.state["wantedLayout"] == "EN"
        yield from self.dismiss_workout()

        yield from self.option(self.typing_catalog_tabs["exams"])
        self.exam_language.set_selected(1)
        self.theme(False)
        yield from self.os_layout("EN")
        yield from self.option(self.typing_rows["exam:en-letters"])
        self.phase("EN")
        assert self.state["isExam"]
        yield from self.type_words(self.state["progressTotal"])
        assert self.result_kind == "typing"
        self.theme(False)
        yield from self.chord("Alt+5")
        self.theme(True, locked=False)
        item = next(item for item in self.call("practice-history") if item["launch"]["mode"] == "exam:en-letters")
        yield from self.option(self.history_cards[item["id"]])
        assert self.from_history and self.workout == "typing"
        assert self.state["isExam"] and self.state["progressDone"] == 0
        self.phase("EN")
        yield from self.dismiss_workout()
        assert self.mode == "history"
        self.theme(True, locked=False)
        yield from self.option(self.theme_button, "Space")
        self.theme(False, locked=False)
        yield from self.chord("Alt+2")
        yield from self.option(self.typing_catalog_tabs["course"])
        yield from self.option(self.typing_catalog_tabs["RU"])
        self.theme(True)
        assert self.call("library")["lightTheme"] is False
        # GTK can consume a navigation release when it replaces the focused
        # toggle button. Test the actual destination rather than both events.
        yield from QA.chord(self, "Alt+1")
        assert self.mode == "home"
        self.theme(False, locked=False)
        print("PASS GTK language themes: RU/EN course, both pure themes, mixed layout, pause, exam and history replay.",
              flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = TypingTheme()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
