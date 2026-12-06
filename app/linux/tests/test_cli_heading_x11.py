"""Measure the rendered CLI title and its actual space above following controls."""
import os
from test_preview2_native import QA, out


class HeadingWindow(QA):
    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.environ.get("NABIRASHKA_SMALL") == "1" else (1440, 900)

    @staticmethod
    def descendants(widget):
        yield widget
        child = widget.get_first_child()
        while child:
            yield from HeadingWindow.descendants(child)
            child = child.get_next_sibling()

    def exercise(self):
        self.focus_window()
        for page in ("home", "typing", "shortcut-presets", "settings", "editor"):
            self.navigate(page)
            for _ in range(25):
                yield
            heading = next(w for w in self.descendants(self.window)
                           if w.has_css_class("terminal-heading") and w.get_mapped())
            width, height = heading.get_layout().get_pixel_size()
            assert 40 <= height <= 53, (page, heading.get_label(), width, height)
            group = heading.get_parent()
            _, title_page = heading.compute_bounds(self.window)
            if page == "home":
                # The OS switch shares the header row. The first card is the
                # next block beneath it, regardless of widget nesting.
                card_ok, card = self.home_cards["chrome"].compute_bounds(self.window)
                switch_ok, switch = self.live_os_choices["ubuntu"].get_parent().compute_bounds(self.window)
                assert card_ok and switch_ok
                gap = card.get_y() - title_page.get_y() - title_page.get_height()
                assert gap >= 16, (page, gap)
                assert switch.get_x() >= title_page.get_x() + title_page.get_width(), (page, switch.get_x())
                assert switch.get_y() + switch.get_height() <= card.get_y(), (page, switch.get_y(), card.get_y())
            elif group.has_css_class("utility-heading"):
                # The Back button is now on the same row. Settings continue in
                # the first panel and the editor continues with its tab strip.
                title_block = group.get_parent()
                following = group.get_next_sibling() or title_block.get_next_sibling()
                assert following and following.get_mapped(), page
                found, controls = following.compute_bounds(self.window)
                gap = controls.get_y() - title_page.get_y() - title_page.get_height()
                assert found and gap >= 8, (page, gap)
                delta = abs(title_page.get_x() + title_page.get_width() / 2 - self.window.get_width() / 2)
                assert delta <= 12, (page, delta)
            else:
                following = heading.get_next_sibling()
                assert following and following.get_mapped(), page
                mapped, title_bounds = heading.compute_bounds(group)
                found, controls_bounds = following.compute_bounds(group)
                assert mapped and found
                gap = controls_bounds.get_y() - title_bounds.get_y() - title_bounds.get_height()
                assert gap >= 23, (page, gap, title_bounds.get_height(), controls_bounds.get_y())
                assert gap - group.get_spacing() >= 15, (page, gap, group.get_spacing())
            assert title_page.get_x() >= 0 and title_page.get_x() + title_page.get_width() <= self.window.get_width()
            assert title_page.get_y() + title_page.get_height() <= self.window.get_height()
            print("MEASURE CLI", page, self.window.get_width(), self.window.get_height(),
                  "rendered", width, height, "following gap", gap, flush=True)
            self.capture_widget_png(out / ("264-cli-" + page + ".png"))
        print("PASS rendered CLI font size, actual title-to-controls gap and small catalog bounds", flush=True)


if __name__ == "__main__":
    app = HeadingWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
