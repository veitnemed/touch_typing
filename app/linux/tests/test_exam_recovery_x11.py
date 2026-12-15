"""Navigate a real timed failure, both drills and the exam retry in GTK."""
from test_desktop_289_x11 import DesktopWindow
from test_typing_mixed_native import out


class RecoveryWindow(DesktopWindow):
    def accept_character(self):
        char = self.state["after"][0]
        yield from self.chord("Space" if char == " " else char.upper())

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        mode = "exam:en-letters"
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            yield from self.chord("Alt+2")
            yield from self.activate(self.typing_catalog_tabs["exams"])
            yield from self.activate(self.typing_catalog_tabs["EN"])
            yield from self.until(lambda: self.typing_rows[mode].get_width() > 0)
            assert self.typing_arcade.scene == "typing-exams"
            self.capture_widget_png(out / f"exam-catalog-{scale}.png")
            yield from self.click_card(self.typing_rows[mode])
            assert self.typing_arcade.scene == "typing-exam-active"
            original = self.state["after"]
            for _ in range(self.state["errorLimit"] + 1):
                yield from self.accept_character()
                yield from self.chord("1")
            assert self.result_kind == "typing" and self.state["examFailed"]
            fade = self.theme_crossfade
            if fade.tick_id:
                assert fade.previous.get_parent() is self.result_overlay
                assert fade.previous.get_next_sibling() is self.page
            assert self.correction_button.has_focus() and self.correction_button.has_css_class("reference-primary")
            self.capture_widget_png(out / f"exam-failed-{scale}.png")
            yield from self.until(lambda: not fade.tick_id)
            assert fade.previous.get_parent() is fade and fade.previous.get_paintable() is None
            self.capture_widget_png(out / f"exam-settled-{scale}.png")
            if scale == 125:
                for stage in (1, 2):
                    assert self.correction_button and self.result_default is self.correction_button
                    yield from self.activate(self.correction_button)
                    yield from self.until(lambda: self.workout == "typing")
                    assert self.state["reviewStage"] == stage and self.state["sourceMode"] == mode
                    assert self.typing_arcade.scene == "typing-exams"
                    for _ in range(self.state["progressTotal"]):
                        yield from self.accept_character()
                    yield from self.until(lambda: self.result_kind == "typing")
                    self.capture_widget_png(out / f"exam-review-result-{stage}.png")
                assert self.result_default is self.result_again
            yield from self.activate(self.result_again)
            yield from self.until(lambda: self.workout == "typing")
            assert self.state["mode"] == mode and self.state["progressDone"] == 0
            assert self.state["after"] != original
            yield from self.chord("Esc")
            yield from self.chord("Esc")
            assert self.workout is None and self.typing_section == "exams"
        print("PASS GTK: timed exams, targeted practice, control and both retry paths.", flush=True)


if __name__ == "__main__":
    app = RecoveryWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
