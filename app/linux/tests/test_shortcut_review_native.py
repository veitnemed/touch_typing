"""Exercise the GTK shortcut review from its usual result screen with real keys."""
from test_shortcut_catalog_native import ShortcutCatalogWindow
from test_live_outcomes_x11 import labels


class ShortcutReviewWindow(ShortcutCatalogWindow):
    def exercise(self):
        self.focus_window()
        yield from self.chord("Alt+6")
        yield from self.activate_button(self.command_library_tab)
        self.set_group("edit-copy")
        yield from self.activate_button(self.start_button)
        yield from self.chord("RCtrl+J")
        yield from self.chord("LCtrl+C")
        assert self.state["mistakeKey"] == self.state["highlightMistakeKey"] == "LCtrl"
        yield from self.chord("RCtrl+C")
        yield from self.chord("F10")
        assert self.result_kind == "shortcuts"
        result = self.call("shortcut-result")
        assert result.get("actionsPerMinute") is None
        assert "От 2 действий" in labels(self.result_overlay)
        mistake, = result["shortcutMistakes"]
        assert "правый Ctrl" in mistake["sideHint"] and mistake["errors"] == 2 and mistake["attempts"] == 3
        assert self.correction_button.get_label() == "Работа над ошибками · 40 заданий"
        yield from self.landmark("shortcut-review-offer")
        assert self.correction_button.has_focus() and self.correction_button.has_css_class("reference-primary")
        assert not self.result_again.has_css_class("reference-primary")
        yield from self.chord("Enter")
        assert self.workout == "shortcuts" and self.state["limit"] == 40
        yield from self.chord("RCtrl+C")
        yield from self.chord("Esc")
        yield from self.activate_button(self.practice_restart)
        assert self.state["solved"] == 0 and not self.paused

        for stage, length in enumerate((14, 13, 13), 1):
            assert self.shortcut_review_stage.get_mapped()
            assert self.shortcut_review_stage.get_label().startswith(f"Этап {stage} из 3")
            yield from self.landmark(f"shortcut-review-stage-{stage}")
            for solved in range(length):
                assert self.state["shortcutReview"]["stageSolved"] == solved
                yield from self.chord("RCtrl+C")
        assert self.result_kind == "shortcuts" and self.correction_button is None
        result = self.call("shortcut-result")
        assert result["solved"] == 40 and result["shortcutReview"]["stage"] == 3
        assert self.exit_hint.get_label() == "40/40"
        assert not self.shortcut_review_stage.get_visible() and not self.feedback.get_visible()
        assert result["shortcutMistakes"] == []
        if result.get("actionsPerMinute") is not None:
            assert f'{result["actionsPerMinute"]:.1f}'.replace(".", ",") in labels(self.result_overlay)
        yield from self.landmark("shortcut-review-complete")
        yield from self.activate_button(self.result_again)
        assert self.state["solved"] == 0 and self.state["shortcutReview"]["stage"] == 1
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        assert self.mode == "shortcuts" and not self.workout
        print("PASS shortcut analytics, 40-task review, restart and return", flush=True)


if __name__ == "__main__":
    app = ShortcutReviewWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
