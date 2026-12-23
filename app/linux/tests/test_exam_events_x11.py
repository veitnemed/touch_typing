"""Review the two language catalogs with synthetic records, then exercise real launches."""
from test_desktop_289_x11 import DesktopWindow
from test_typing_mixed_native import out
from test_workshop_x11 import children
from exam_art import ExamArt
from gi.repository import Gtk


class ExamEvents(DesktopWindow):
    def check_cards(self, cards, exams):
        widths = []
        for number, (card, exam) in enumerate(zip(cards, exams, strict=True), 1):
            widgets = tuple(children(card))
            picture, = (w for w in widgets if isinstance(w, ExamArt))
            assert picture.stage == exam["artStage"] and not picture.get_can_target()
            assert card.get_sensitive() and card.get_tooltip_text()
            widgets_text = [w.get_label() for w in widgets if isinstance(w, Gtk.Label)]
            assert f"{number:02d} / {len(exams):02d}" in widgets_text
            assert not any("Последняя" in t or "Рекорд" in t for t in widgets_text)
            rule, = (w for w in widgets if w.has_css_class("exam-rule"))
            title, = (w for w in widgets if w.has_css_class("exam-event-title"))
            length = ("" if exam["exactLength"] else "От ") + str(exam["minimumLength"])
            assert rule.get_label().splitlines() == [f'От {exam["minimumCpm"]} зн/мин', f"{length} знаков", "До 5 ошибок"]
            assert rule.get_layout().get_pixel_size()[0] <= rule.get_width()
            assert title.get_label() == exam["title"] and not title.get_layout().is_ellipsized()
            widths.append(card.get_width())
        assert len(cards) == 16 and max(widths) - min(widths) <= 2, widths
        assert any(isinstance(w, Gtk.Label) and w.get_mapped() and "Сдано 1 из 16" in w.get_label()
                   for w in children(self.page))

    def exercise(self):
        self.focus_window()
        yield from self.chord("Alt+2")
        # Populate only the lazy view model. The real engine still owns all attempts.
        for item in self.typing_exams.values():
            if item["stage"] == 1:
                item.update(passed=True, attempts=1, bestCpm=94, lastCpm=94, lastPassed=True)
            elif item["stage"] == 6:
                item.update(passed=False, attempts=1, lastPassed=False, lastReason="errors", lastErrors=6)
        for percent in (100, 125):
            self.ui_scale.set_percent(percent)
            yield from self.activate(self.typing_catalog_tabs["exams"])
            for language in ("RU", "EN"):
                yield from self.activate(self.typing_catalog_tabs[language])
                exams = sorted((item for item in self.typing_exams.values() if item["language"] == language and not item.get("practical")),
                               key=lambda item: item["stage"])
                cards = [self.typing_rows[item["id"]] for item in exams]
                yield from self.until(lambda: all(b.get_mapped() and b.get_width() > 0 for b in cards))
                for _ in range(10):
                    yield
                assert self.ui_scale.factor == percent / 100
                assert self.exam_levels.get_visible_child_name() == language
                self.check_cards(cards, exams)
                assert "Рекорд · 94" in cards[0].get_tooltip_text()
                assert "при лимите 5" in cards[5].get_tooltip_text()
                self.capture_widget_png(out / f"exam-events-{language}-{percent}.png")
        # On a compact display, keyboard focus must reveal the final exam.
        yield from self.shrink_to_compact()
        viewport = self.typing_origin_scroller.get_child()

        def visible(card):
            placed, bounds = card.compute_bounds(viewport)
            return (placed and card.has_focus() and 0 <= bounds.get_y()
                    and bounds.get_y() + bounds.get_height() <= viewport.get_height())

        assert cards[-1].grab_focus()
        # Wait for the periodic reflow too. A four-column layout may briefly
        # fit the old row and then put it out of view when it becomes three.
        yield from self.until(lambda: cards[-1].get_parent().query_child(cards[-1])[1] >= 5)
        for card in (cards[-1], cards[0], cards[-1]):
            assert card.grab_focus()
            yield from self.until(lambda: visible(card))
            self.inside(card)
        modes = [e["id"] for e in self.typing_exams.values()]
        practical = [m for m in modes if self.typing_exams[m].get("practical")]
        assert len(modes) - len(practical) == 32
        assert len(practical) == 6 and len(set(modes)) == 38
        for mode in modes:
            language = self.typing_exams[mode]["language"]
            yield from self.activate(self.typing_catalog_tabs[language])
            yield from self.activate(self.typing_rows[mode])
            yield from self.wait_for_typing_reply()
            assert self.workout == "typing" and self.state["isExam"] and self.state["mode"] == mode
            exam = self.typing_exams[mode]
            assert self.state["waitingForInput"] and self.state["minimumCpm"] == exam["minimumCpm"]
            if exam["exactLength"]:
                assert self.state["progressTotal"] == exam["minimumLength"]
            else:
                assert self.state["progressTotal"] >= exam["minimumLength"]
            yield from self.chord("Esc")
            yield from self.chord("Esc")
            yield from self.until(lambda: not self.workout and self.typing_section == "exams")
            assert self.exam_levels.get_visible_child_name() == language
        print("PASS exam events: compact history, visible criteria, both languages, 32 standard and 6 practical launches.")


if __name__ == "__main__":
    app = ExamEvents()
    result = app.run([])
    raise SystemExit(1 if app.smoke_failure else result)
