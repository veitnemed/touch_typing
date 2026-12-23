"""Verify expected glyph feedback, first-correct startup and one smooth alarm."""
import os
import subprocess
from gi.repository import GLib
from app_update import newer, package_version
from test_typing_mixed_native import NativeMixed, out
from test_preview2_native import QA
from test_typing_visuals_x11 import Picture


class FeedbackWindow(NativeMixed):
    def __init__(self):
        super().__init__()
        if os.environ.get("NABIRASHKA_GALLERY") == "1":
            self.window_size = (1440, 900)

    def activate_button(self, button):
        assert button.grab_focus()
        yield from self.chord("Enter")

    def screenshot(self, name):
        self.capture_widget_png(out / (name + ".png"))

    @staticmethod
    def delay(milliseconds):
        deadline = GLib.get_monotonic_time() + milliseconds * 1000
        while GLib.get_monotonic_time() < deadline:
            yield

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        enforce_highlight = newer(package_version(), "2.8.4")
        self.library = self.call("settings", lightTheme=True, typingErrorPauseSeconds=3,
                                 **({"keys": True, "mistakeKeys": True} if enforce_highlight else {}))
        self.navigate("typing")
        self.focus_window()
        yield from self.delay(80)
        assert not self.window.has_css_class("reference-light")
        for lang in ("RU", "EN"):
            yield from self.os_layout(lang)
            yield from self.activate_button(self.typing_catalog_tabs["free"])
            yield from self.activate_button(self.practice_language_buttons[lang])
            assert not self.window.has_css_class("reference-light")
            self.screenshot("264-" + lang.lower() + "-catalog")
            mode = "lesson:reading-" + lang.lower() + "-words"
            yield from self.activate_button(self.true_type_buttons[mode])
            assert not self.window.has_css_class("reference-light")
            wanted = self.state["key"]
            wrong = "Q" if wanted != "Q" else "W"
            yield from self.chord(wrong)
            if enforce_highlight:
                assert self.state.get("errorPause") is None
                cell = self.guide.board.cells[wrong][0]
                assert not cell.has_css_class("miss"), (lang, self.state["errors"], self.typing_miss_key, cell.get_css_classes())
            assert self.state["waitingForInput"] and self.state["progressDone"] == self.state["seconds"] == self.state["errors"] == 0
            assert not any(event[0] == "alarm" for event in self.typing_arcade.events)
            yield from self.delay(1100)
            assert self.state["seconds"] == 0
            self.screenshot("264-" + lang.lower() + "-waiting")
            waiting_file = out / ("264-" + lang.lower() + "-opening-ribbon.png")
            self.capture_widget_png(waiting_file, self.typing_text)
            waiting = Picture(waiting_file)
            pivot = waiting.width // 3
            red = lambda rgb: rgb[0] > 120 and rgb[0] - rgb[1] > 70 and rgb[0] - rgb[2] > 35
            assert sum(map(red, waiting.region(pivot, 0, pivot + 45, waiting.height))) == 0
            assert sum(map(red, waiting.region(pivot - 45, 0, pivot, waiting.height))) == 0
            assert self.typing_text.waiting_first and self.state["key"] == wanted

            yield from self.chord(wanted)
            assert self.state["progressDone"] == 1 and not self.state["waitingForInput"]
            yield from self.delay(2000)
            self.screenshot("264-" + lang.lower() + "-correct")
            if lang == "RU" and os.environ.get("NABIRASHKA_GALLERY") == "1":
                yield from self.chord("F4")
                yield from self.chord("F7")
                yield from self.delay(180)
                self.screenshot("264-reading-ru-dark")
                yield from self.chord("F7")
                yield from self.chord("F4")
                yield from self.delay(100)

            header_file = out / ("264-" + lang.lower() + "-header.png")
            self.capture_widget_png(header_file, self.reference_home_header)
            header = Picture(header_file)
            assert max(header.at(header.width // 2, header.height // 2)[:3]) < 30
            contrast_pixels = sum(min(rgb[:3]) >= 140 and max(rgb[:3]) >= 220
                                  for rgb in header.region(15, 4, 200, header.height - 4))
            assert contrast_pixels > 100, contrast_pixels

            baseline_file = out / ("264-" + lang.lower() + "-alarm-idle.png")
            self.capture_widget_png(baseline_file, self.typing_arcade)
            wanted = self.state["key"]
            wrong = "Q" if wanted != "Q" else "W"
            yield from self.chord(wrong)
            if enforce_highlight:
                assert self.guide.board.cells[wrong][0].has_css_class("miss")
            alarm = next(event for event in self.typing_arcade.events if event[0] == "alarm")
            assert len(self.typing_text.target_tail) == 1 and self.typing_text.target_tail != self.typing_text.typed_tail
            self.capture_widget_png(out / "264-expected-first.png", self.typing_text)
            self.screenshot("264-" + lang.lower() + "-alarm-rise")
            if os.environ.get("NABIRASHKA_GALLERY") == "1" and lang == "RU":
                for frame in range(22):
                    self.screenshot(f"264-alarm-{frame:02}")
                    yield from self.delay(85)
                yield from self.chord("Backspace")
                yield from self.chord(wrong)
                alarm = next(event for event in self.typing_arcade.events if event[0] == "alarm")
            yield from self.delay(680)
            self.screenshot("264-" + lang.lower() + "-alarm-peak")
            peak_file = out / ("264-" + lang.lower() + "-alarm-visible.png")
            self.capture_widget_png(peak_file, self.typing_arcade)
            baseline, peak = Picture(baseline_file), Picture(peak_file)
            region = (peak.width // 4, peak.height // 4, peak.width * 3 // 4, peak.height * 3 // 4)
            pairs = list(zip(baseline.region(*region), peak.region(*region)))
            red_wash = [b[0] - (b[1] + b[2]) / 2 - a[0] + (a[1] + a[2]) / 2 for a, b in pairs]
            changed = sum(delta > 45 for delta in red_wash)
            assert changed > len(pairs) // 3, (lang, changed, len(pairs), max(red_wash))
            print("PASS visible smooth alarm", lang, changed, "central pixels above red contrast threshold", flush=True)

            # Erase and make a different mistake at the same target. The painted
            # ribbon is identical because both display the original target glyph.
            yield from self.chord("Backspace")
            yield from self.chord("W" if wrong == "Q" else "Q")
            self.capture_widget_png(out / "264-expected-second.png", self.typing_text)
            one = Picture(out / "264-expected-first.png")
            two = Picture(out / "264-expected-second.png")
            assert one.data == two.data
            alarm = next(event for event in self.typing_arcade.events if event[0] == "alarm")
            yield from self.chord("1")
            assert next(event for event in self.typing_arcade.events if event[0] == "alarm")[3] == alarm[3]
            assert sum(event[0] == "alarm" for event in self.typing_arcade.events) == 1
            yield from self.chord(self.state["key"])
            self.screenshot("264-" + lang.lower() + "-pending-pink")
            yield from self.delay(2000)
            assert not any(event[0] == "alarm" for event in self.typing_arcade.events)
            yield from self.chord("2")
            assert not any(event[0] == "alarm" for event in self.typing_arcade.events)
            for _ in range(len(self.state["trueTypeInput"])):
                yield from self.chord("Backspace")
            yield from self.chord(self.state["key"])
            self.screenshot("264-" + lang.lower() + "-repaired")
            self.navigation_menu.grab_focus()
            yield from self.chord("Space")
            assert self.navigation_menu.get_popover().get_mapped()
            self.screenshot("264-" + lang.lower() + "-menu")
            yield from QA.chord(self, "Esc")
            yield from self.activate_button(self.finish_button)
            assert self.workout is None and not self.window.has_css_class("reference-light")
        # A Russian-selected catalog remains dark while starting a mixed mode.
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.practice_language_buttons["RU"])
        yield from self.activate_button(self.typing_rows["BilingualDigits"])
        assert not self.window.has_css_class("reference-light")
        yield from self.activate_button(self.finish_button)
        yield from self.os_layout("EN")
        yield from self.activate_button(self.practice_language_buttons["EN"])
        yield from self.activate_button(self.typing_rows["lesson:reading-en-words"])
        yield from self.chord(self.state["key"])
        wrong = "Q" if self.state["key"] != "Q" else "W"
        yield from self.chord(wrong)
        assert not self.state["trueType"] and not any(event[0] == "alarm" for event in self.typing_arcade.events)
        assert not self.typing_text.typed_tail
        if self.state.get("errorPause") and not self.practice_content.get_sensitive():
            yield from self.chord("Esc")
            assert self.paused and self.practice_pause_layer.get_mapped()
            yield from self.activate_button(self.practice_finish)
        else:
            yield from self.activate_button(self.finish_button)
        for page in ("home", "shortcut-presets", "editor", "settings", "typing"):
            self.navigate(page)
            assert not self.window.has_css_class("reference-light")
        print("PASS first-correct startup, original red glyphs, pale pending input, one smooth alarm and locked dark chrome", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = FeedbackWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
