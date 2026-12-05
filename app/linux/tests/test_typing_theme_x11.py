"""Verify dark catalogs and language-owned active input surfaces."""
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
        yield from self.os_layout("RU")
        yield from self.option(self.typing_rows["WordsRU"])
        self.theme(True)
        yield from self.chord(self.state["key"])
        yield from self.chord("Esc")
        assert self.paused
        self.theme(True)
        yield from self.chord("Space")
        yield from self.chord("F10")
        assert self.result_kind == "typing"
        self.theme(False)
        yield from self.option(self.result_default)
        self.theme(False)
        yield from self.os_layout("EN")
        yield from self.option(self.typing_rows["Bilingual"])
        self.theme(self.state["wantedLayout"] == "RU")
        initial = self.state["wantedLayout"]
        for _ in range(500):
            yield from self.os_layout(self.state["wantedLayout"])
            yield from self.chord(self.state["key"])
            self.theme(self.state["wantedLayout"] == "RU")
            if self.state["wantedLayout"] != initial:
                break
        else:
            raise AssertionError("Mixed exercise did not switch language")
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        self.theme(False)
        # Hybrid command steps are dark even when preceded by Russian text.
        yield from self.os_layout("RU")
        yield from self.option(self.typing_catalog_tabs["free"])
        yield from self.option(self.typing_rows["WordsDigitsHotkeys"])
        saw_russian = False
        for _ in range(600):
            if self.state.get("expectedKind") == "command":
                self.theme(False)
                if saw_russian:
                    break
            elif self.typing_glyph_language(self.state) == "RU":
                saw_russian = True
                self.theme(True)
            yield from self.chord(self.state["key"])
        else:
            raise AssertionError("Hybrid did not transition Russian text to a command")
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        self.theme(False)
        yield from QA.chord(self, "Alt+1")
        assert self.mode == "home"
        self.theme(False)
        print("PASS dark catalogs/global pages, RU input, mixed language transitions and dark results", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = TypingTheme()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
