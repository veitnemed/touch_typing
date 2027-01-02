"""Exercise all three corrective stages from the current result with real native keys."""
import time

import gi
gi.require_version("Gtk", "4.0")
from gi.repository import Gtk
from app_update import package_version
from test_typing_cycles_native import TypingCycles
from test_typing_mixed_native import NativeMixed
from test_typing_visuals_x11 import Picture
from test_preview2_native import out
from visuals import TYPING_COLORS, arcade_phase


class ReviewWindow(TypingCycles):
    def assert_review_tone(self, tone):
        palette = TYPING_COLORS[tone]
        expected = tuple(bytes.fromhex(palette[1:]))
        for field in (self.typing_text, self.typing_progress):
            name = out / f"review-{tone}-{field.__class__.__name__}.png"
            self.capture_widget_png(name, field)
            picture = Picture(name)
            assert any(pixel[:3] == expected for pixel in picture.region(0, 0, picture.width, picture.height)), (
                palette, field.get_css_classes(), self.state["progressFraction"])

    @staticmethod
    def visible_widgets(widget):
        if not widget.get_mapped():
            return
        yield widget
        child = widget.get_first_child()
        while child:
            yield from ReviewWindow.visible_widgets(child)
            child = child.get_next_sibling()

    def finish_repeat(self):
        stage = self.state["reviewStage"]
        total = self.state["progressTotal"]
        assert self.state["progressDone"] == 0
        print("Review round", stage, "length", total, flush=True)
        for index in range(total):
            assert self.state["progressDone"] == index and not self.state["errors"]
            yield from self.review_key()
        assert not self.workout and self.result_kind == "typing", stage

    def review_key(self):
        # Contextual review includes punctuation and capital letters.
        key = "+".join(filter(None, (self.state["modifier"], self.state["key"])))
        before = self.state["progressDone"]
        yield from self.chord(key)
        if self.workout == "typing":
            assert self.state["progressDone"] == before + 1, (key, before, self.state["after"][:16])

    def exercise(self):
        self.focus_window()
        assert self.mode == "dashboard"
        catalog = self.call("typing-save-set", title="Порог исправления · 391", content=("save notes " * 40)[:391])
        selected = catalog["typing"]["sets"][-1]["id"]
        yield from self.chord("Alt+2")
        assert self.mode == "typing"
        self.typing_settings.set_expanded(True)
        self.typing_pick.set_selected(next(i for i, item in enumerate(self.typing_options) if item[0] == selected))
        yield from self.chord("F5")
        for _ in range(45):
            if self.workout == "typing":
                break
            yield
        assert self.state["mode"] == selected and self.state["progressDone"] == 0
        self.save_typing_error_pause(0)
        yield from self.type_words(1)
        rank, mistakes = [], {}
        while self.workout == "typing" and len(rank) < 3:
            c = self.state["after"][0]
            if c in "sav" and c not in rank and c == "sav"[len(rank)]:
                misses = [4, 3, 1][len(rank)]
                for _ in range(misses):
                    yield from self.chord("X")
                rank.append(c)
                mistakes[c] = misses
            yield from self.chord("Space" if c == " " else c.upper())
        assert len(rank) == 3 and self.state["errors"] == sum(mistakes.values())
        total = self.state["progressTotal"]
        # A few observed intervals must be slow enough to reveal the live and
        # result timing UI; the remainder can be sent in efficient XTest batches.
        while self.state["progressDone"] < 44:
            c = self.state["after"][0]
            deadline = time.monotonic() + (.58 if c == "s" else .07)
            while time.monotonic() < deadline:
                yield
            yield from self.chord("Space" if c == " " else c.upper())
        assert any(item["key"] == "s" and item["medianMs"] >= 450
                   for item in self.state["slowKeys"]), self.state["slowKeys"]
        assert "Текущая клавиша · s" in (self.typing_counter.get_tooltip_text() or ""), self.typing_counter.get_tooltip_text()
        # Keep the slow key slow in the final rolling window as well. On fast
        # CI machines, a long clean tail can correctly remove an early weakness.
        if self.state["progressDone"] < total - 180:
            yield from self.type_words(total - self.state["progressDone"] - 180)
        while self.workout == "typing":
            c = self.state["after"][0]
            if c == "s":
                deadline = time.monotonic() + .52
                while time.monotonic() < deadline:
                    yield
            yield from self.chord("Space" if c == " " else c.upper())
        for _ in range(80):
            if self.result_kind == "typing":
                break
            yield
        assert self.result_kind == "typing" and self.correction_button.get_mapped()
        def visible_labels(widget):
            return [item.get_label() for item in self.visible_widgets(widget) if isinstance(item, Gtk.Label)]
        assert total == 391 and sum(mistakes.values()) == 8
        assert "97,99%" in set(visible_labels(self.window)), list(visible_labels(self.window))
        version = tuple(map(int, package_version().partition("-")[0].split(".")))
        if version >= (2, 7, 0):
            labels = set(visible_labels(self.window))
            assert "Слов/мин" in labels and any(label.endswith(" зн/мин") for label in labels), labels
            assert "Ошибки · 8" in labels and "50%" not in labels, labels
            track = next(item for item in self.visible_widgets(self.window) if type(item).__name__ == "ResultErrorTrack")
            path = out / "review-00-error-track.png"
            self.capture_widget_png(path, track)
            picture = Picture(path)
            def intensity(pixel):
                return sum(pixel[:3]) * (pixel[3] / 255 if len(pixel) == 4 else 1)
            near = intensity(picture.at(picture.width // 4, picture.height // 2))
            far = intensity(picture.at(3 * picture.width // 4, picture.height // 2))
            assert near > far + 150, (near, far)
        assert any(label.startswith("Медленно: s ") for label in visible_labels(self.window)), list(visible_labels(self.window))
        print("PASS GTK: 391 correct + 8 errors shows 97,99% plus correction, not 98%.", flush=True)
        choices = [w for w in self.visible_widgets(self.page) if isinstance(w, Gtk.Button)
                   and w.has_css_class("reference-primary")]
        assert choices == [self.correction_button] and self.correction_button.has_focus()
        yield from self.landmark("review-01-source-result")
        details = next(item for item in self.visible_widgets(self.window)
                       if isinstance(item, Gtk.Expander) and item.get_label() == "Разбор попытки")
        yield from self.chord("LShift+Tab")
        assert details.has_focus()
        yield from self.chord("Enter")
        assert details.get_expanded()
        assert "EN · s → x · ×4" in set(visible_labels(self.window))
        yield from self.landmark("review-01b-substitutions")
        yield from self.chord("Enter")
        assert not details.get_expanded() and details.get_child() is None
        self.save_typing_error_pause(1)
        yield from self.chord("Tab")
        assert self.correction_button.has_focus()
        yield from self.chord("Enter")
        for _ in range(60):
            if self.workout == "typing":
                break
            yield
        assert self.workout == "typing" and self.state["isReview"]
        assert self.state["reviewStage"] == 1 and self.state["reviewTotalStages"] == 3
        first_length = self.state["progressTotal"]
        minimum, maximum = (300, 400) if version >= (3, 5, 16) else (150, 200)
        assert minimum <= first_length <= maximum and "Этап 1/3" in self.typing_tag.get_label()
        assert not self.typing_pause_menu.get_sensitive()
        assert "минимум 2 с" in self.typing_pause_menu.get_tooltip_text()
        stage = self.typing_arcade
        review_has_paint = hasattr(stage, "attack_name")
        if review_has_paint:
            assert self.typing_paint_toggle.get_mapped() and self.typing_paint_toggle.grab_focus()
            yield from self.chord("Space")
            assert stage.paint_enabled and not stage.paint_field.serial and not self.state["progressDone"]
        yield from self.landmark("review-02-generated-drill")
        yield from self.chord("1")
        assert self.state["errors"] == 0 and not self.state["errorPause"]
        yield from self.review_key()
        yield from self.chord("1")
        assert self.state["errorPause"]["durationMs"] == 2000, self.state["errorPause"]
        if review_has_paint:
            assert stage.paint_field.active[-1].kind == "error"
        yield from self.wait_for_error_recovery()
        for i in range(11):
            yield from self.review_key()
        assert self.state["progressDone"] == 12 and self.state["errors"] == 1
        if hasattr(self, "practice_restart"):
            source = self.typing_review_source
            yield from self.chord("Esc")
            assert self.practice_restart.get_mapped()
            yield from NativeMixed.click_card(self, self.practice_restart)
            assert self.workout == "typing" and self.state["isReview"] and not self.paused
            assert self.window.get_focus() == self.typing_hero, "restart must return input focus to the exercise"
            first_length = self.state["progressTotal"]
            assert self.state["reviewStage"] == 1 and minimum <= first_length <= maximum
            assert self.state["progressDone"] == self.state["errors"] == 0 and self.typing_review_source == source
        print("Review round 1 length", first_length, flush=True)
        seen_tones = set()
        while self.workout == "typing":
            fraction = self.state["progressFraction"]
            tone = arcade_phase(fraction)
            if tone not in seen_tones and fraction >= tone * .2 + .03:
                self.assert_review_tone(tone)
                seen_tones.add(tone)
                print("Review tone", tone, self.state["progressDone"], flush=True)
            yield from self.review_key()
        assert seen_tones == set(range(5)), seen_tones
        assert self.result_kind == "typing" and self.correction_button.get_label().startswith("Раунд 2")
        self.correction_button.grab_focus()
        yield from self.chord("Enter")
        assert self.workout == "typing" and self.state["isReview"]
        assert self.state["reviewStage"] == 2 and "Этап 2/3" in self.typing_tag.get_label()
        followup = self.state["progressTotal"]
        assert followup == first_length
        yield from self.landmark("review-03-full-length-repeat")
        yield from self.finish_repeat()
        assert self.result_kind == "typing" and self.correction_button.get_label().startswith("Раунд 3")
        self.correction_button.grab_focus()
        yield from self.chord("Enter")
        assert self.workout == "typing" and self.state["isReview"]
        assert self.state["reviewStage"] == 3 and "Этап 3/3" in self.typing_tag.get_label()
        assert self.state["progressTotal"] == first_length
        yield from self.landmark("review-04-final-stage")
        yield from self.finish_repeat()
        assert self.correction_button is None
        self.result_default.grab_focus()
        yield from self.chord("Enter")
        assert self.mode == "typing" and not self.workout
        assert not hasattr(self, "history_cards") and "history" not in self.navigation
        print("PASS three full-length corrective stages, mandatory two-second pause and catalog return", followup, flush=True)


if __name__ == "__main__":
    app = ReviewWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
