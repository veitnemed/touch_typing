"""Review the two language catalogs with synthetic records, then exercise real launches."""
from test_desktop_289_x11 import DesktopWindow
from test_typing_mixed_native import out
from test_workshop_x11 import children
from exam_art import ExamArt
from gi.repository import Gtk


class ExamEvents(DesktopWindow):
    def check_cards(self, cards):
        widths = []
        for number, card in enumerate(cards, 1):
            widgets = tuple(children(card))
            picture, = (w for w in widgets if isinstance(w, ExamArt))
            assert picture.stage == number and not picture.get_can_target()
            assert card.get_sensitive() and card.get_tooltip_text()
            widgets_text = [w.get_label() for w in widgets if isinstance(w, Gtk.Label)]
            assert f"{number:02d} / 07" in widgets_text
            assert not any("Последняя" in t or "Рекорд" in t for t in widgets_text)
            rule, = (w for w in widgets if w.has_css_class("exam-rule"))
            title, = (w for w in widgets if w.has_css_class("exam-event-title"))
            layout = rule.get_layout()
            raw = layout.get_text().encode("utf-8")
            for line in layout.get_lines_readonly():
                value = raw[line.start_index:line.start_index + line.length].decode().strip()
                assert value != "ошибок" and not value.startswith("·"), value
            assert layout.get_pixel_size()[0] <= rule.get_width()
            assert not title.get_layout().is_ellipsized(), title.get_label()
            widths.append(card.get_width())
        assert len(cards) == 7 and max(widths) - min(widths) <= 2, widths
        heading, = (w for w in children(self.page) if isinstance(w, Gtk.Label)
                    and w.get_label() == "ИСПЫТАНИЯ НА СКОРОСТЬ" and w.get_mapped())
        measured, title = heading.compute_bounds(self.window)
        found, bounds = cards[5].compute_bounds(self.window)
        assert measured and found and abs(title.get_x() - bounds.get_x()) < 1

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
                exams = sorted((item for item in self.typing_exams.values() if item["language"] == language),
                               key=lambda item: item["stage"])
                cards = [self.typing_rows[item["id"]] for item in exams]
                yield from self.until(lambda: all(b.get_mapped() and b.get_width() > 0 for b in cards))
                for _ in range(10):
                    yield
                assert self.ui_scale.factor == percent / 100
                assert self.exam_levels.get_visible_child_name() == language
                self.check_cards(cards)
                assert "Рекорд · 94" in cards[0].get_tooltip_text()
                assert "при лимите 5" in cards[5].get_tooltip_text()
                self.capture_widget_png(out / f"exam-events-{language}-{percent}.png")
        modes = [e["id"] for e in self.typing_exams.values()]
        assert len(modes) == 14
        for mode in modes:
            language = self.typing_exams[mode]["language"]
            yield from self.activate(self.typing_catalog_tabs[language])
            yield from self.activate(self.typing_rows[mode])
            yield from self.wait_for_typing_reply()
            assert self.workout == "typing" and self.state["isExam"] and self.state["mode"] == mode
            assert self.state["progressTotal"] >= 600 and self.state["waitingForInput"]
            yield from self.chord("Esc")
            yield from self.chord("Esc")
            yield from self.until(lambda: not self.workout and self.typing_section == "exams")
            assert self.exam_levels.get_visible_child_name() == language
        print("PASS exam events: compact history, grouped criteria, both languages, 14 real launches.")


if __name__ == "__main__":
    app = ExamEvents()
    result = app.run([])
    raise SystemExit(1 if app.smoke_failure else result)
