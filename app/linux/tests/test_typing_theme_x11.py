"""Verify a dark studio and light input only during actual typing exams."""
import subprocess
from test_preview2_native import QA
from test_typing_mixed_native import NativeMixed


class TypingTheme(NativeMixed):
    def theme(self, light):
        assert self.window.has_css_class("reference-light") == light
        assert not hasattr(self, "theme_button")

    def option(self, widget, key="Enter"):
        assert widget.grab_focus()
        yield from self.chord(key)

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        yield from self.os_layout("EN")
        # An old saved preference cannot turn a catalog or global page light.
        self.library = self.call("settings", lightTheme=True)
        self.navigate("home")
        self.focus_window()
        for _ in range(10):
            yield
        self.theme(False)
        yield from self.chord("Alt+2")
        for locale in ("RU", "EN"):
            yield from self.option(self.typing_catalog_tabs[locale])
            self.theme(False)
        yield from self.option(self.typing_catalog_tabs["free"])
        yield from self.option(self.practice_language_buttons["RU"])
        yield from self.os_layout("RU")
        yield from self.option(self.typing_rows["lesson:reading-ru-words"])
        self.theme(False)
        yield from self.chord(self.state["key"])
        yield from self.chord("Esc")
        assert self.paused
        self.theme(False)
        yield from self.chord("Space")
        yield from self.chord("F10")
        assert self.result_kind == "typing"
        self.theme(False)
        yield from self.chord("Esc")
        self.theme(False)
        yield from self.os_layout("EN")
        yield from self.option(self.typing_rows["Bilingual"])
        self.theme(False)
        initial = self.state["wantedLayout"]
        for _ in range(500):
            yield from self.os_layout(self.state["wantedLayout"])
            yield from self.chord(self.state["key"])
            self.theme(False)
            if self.state["wantedLayout"] != initial:
                break
        else:
            raise AssertionError("Mixed exercise did not switch language")
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        self.theme(False)
        yield from self.option(self.typing_catalog_tabs["exams"])
        for locale in ("RU", "EN"):
            yield from self.option(self.typing_catalog_tabs[locale])
            self.theme(False)
            yield from self.os_layout(locale)
            yield from self.option(self.typing_rows[f"exam:{locale.lower()}-letters"])
            assert self.workout == "typing" and self.state["isExam"]
            self.theme(True)
            yield from self.chord("Esc")
            assert self.paused
            self.theme(True)
            yield from self.chord("Esc")
            self.theme(False)
        # Shortcut practice stays dark while a Russian layout is active.
        yield from self.os_layout("RU")
        self.navigate("shortcuts")
        self.set_group("edit-copy")
        yield from self.option(self.start_button)
        assert self.workout == "shortcuts" and self.guide.board.has_css_class("monochrome")
        self.theme(False)
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        self.theme(False)
        yield from QA.chord(self, "Alt+1")
        assert self.mode == "home"
        self.theme(False)
        print("PASS dark catalogs, RU and mixed practice, light RU/EN exams, pauses and dark results", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = TypingTheme()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
