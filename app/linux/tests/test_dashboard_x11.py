"""Test the primary launcher, all return paths and deferred catalog creation."""
import subprocess

from platform_linux import KEYBOARD_TABLES
from test_desktop_289_x11 import DesktopWindow
from test_editor_workshop import gestures
from test_preview2_native import QA
from test_typing_mixed_native import out


class Dashboard(DesktopWindow):
    sections = ("typing", "shortcut-presets", "home", "progress", "settings", "editor", "updates")

    def ready(self):
        yield from self.until(lambda: self.mode == "dashboard" and all(c.get_width() > 0 and c.get_mapped()
                              for c in self.dashboard_cards.values()))
        assert tuple(self.dashboard_cards) == self.sections
        for _ in range(6):
            yield

    def go_home(self):
        yield from self.click_card(self.home_button)
        yield from self.ready()
        assert self.selection is None and not self.workout and not self.result_kind
        assert not self.navigation_menu.get_popover().get_visible()
        assert not self.window.has_css_class("reference-light")

    def keyboard(self, key, mode):
        yield from QA.chord(self, key)
        yield from self.until(lambda: self.mode == mode)

    def verify_lazy_catalog(self):
        # A first visit constructs just the current language. Hidden tabs
        # stay absent until selected, then retain their own state and records.
        active = self.typing_section
        assert active in ("RU", "EN")
        other = "EN" if active == "RU" else "RU"
        assert not self.typing_catalog_stack.get_child_by_name(other)
        assert not self.typing_catalog_stack.get_child_by_name("free")
        assert not self.typing_catalog_stack.get_child_by_name("exams")
        first = self.typing_rows[self.typing_section_modes[active][0]]
        for section in (other, "free", "exams", "course", active):
            yield from self.activate(self.typing_catalog_tabs[section])
            name = self.course_language if section == "course" else section
            assert self.typing_catalog_stack.get_visible_child_name() == name
            assert self.typing_catalog_stack.get_visible_child().get_mapped()
        assert first.get_mapped() and self.typing_rows[self.typing_section_modes[active][0]] is first
        # A newly materialised section must fit before the next timer tick.
        width = self.body.get_width()
        available = self.catalog_columns(width - 2 * self.catalog_inset(width) - 40)
        assert all(current == min(maximum, available)
                   for _, _, maximum, current, _ in self.typing_card_grids)
        card = self.typing_catalog_tabs["free"]
        yield from self.activate(card)
        code = self.typing_rows["CodeAssist"]
        yield from self.activate(code)
        assert self.workout == "typing"
        yield from self.go_home()

    def card_focus(self, expected):
        yield from self.until(lambda: self.dashboard_cards[expected].has_focus())
        self.inside(self.dashboard_cards[expected])

    def all_keyboard_cards(self):
        yield from self.card_focus("typing")
        for key, destinations in (("Tab", self.sections[1:]), ("LShift+Tab", self.sections[-2::-1])):
            for target in destinations:
                yield from QA.chord(self, key)
                yield from self.card_focus(target)
        print("PASS all seven dashboard choices forward and backward in twelve Tab events", flush=True)

    def dashboard_shortcuts(self):
        for key, target in (("Alt+2", "typing"), ("Alt+6", "shortcut-presets"), ("Alt+1", "home")):
            card = self.dashboard_cards[target]
            badge = card.get_child().get_first_child().get_first_child()
            assert badge.get_label() == key, (target, key, badge.get_label())
            yield from self.keyboard(key, target)
            page = self.page
            yield from self.keyboard(key, target)
            assert self.page is page, (key, "repeated section command rebuilt its page")
            yield from self.keyboard("Alt+0", "dashboard")
            yield from self.ready()
            yield from self.card_focus(target)
        print("PASS dashboard shortcuts and Alt+0 restore each source card", flush=True)

    def keyboard_return(self, label):
        # Start where the program left the focus. Record empty stops too, so
        # the same run can measure the effect of changes to the GTK wrappers.
        stops = []
        for _ in range(36):
            focus = self.window.get_focus()
            key = next((k for k, widget in self.dashboard_cards.items() if focus is widget), None)
            stops.append(key or type(focus).__name__)
            if key == "settings":
                break
            yield from QA.chord(self, "Tab")
        assert stops[-1] == "settings" and "FlowBoxChild" not in stops, stops
        if label == 100:
            assert stops == list(self.sections[:5]), stops
        for _ in range(5):
            yield
        self.capture_widget_png(out / f"settings-focus-{label}.png")
        yield from self.keyboard("Enter", "settings")
        yield from self.until(lambda: self.page.get_mapped() and self.page.get_width() > 0)
        yield from self.keyboard("Esc", "dashboard")
        yield from self.ready()
        yield from self.card_focus("settings")
        self.capture_widget_png(out / f"settings-return-{label}.png")
        print("Dashboard keyboard", label, "stops", stops, "returned to settings",
              self.dashboard_cards["settings"].has_focus(), "scale", self.ui_scale.factor, flush=True)

    def section_shortcuts(self, scale):
        # Keep the exact same path for the initial measurement and its follow-up.
        layout = "RU" if scale == 125 else "EN"
        yield from self.os_layout(layout)
        yield from self.keyboard("Alt+6", "shortcut-presets")
        yield from self.until(lambda: self.command_library_tab.get_mapped() and self.command_library_tab.get_width() > 0)
        assert self.command_library_tab.grab_focus()
        yield from self.keyboard("Enter", "shortcuts")
        assert self.command_search.grab_focus()
        yield from QA.chord(self, "8")
        query = self.command_search.get_text()
        assert query == "8", query
        search = self.command_search
        nested = self.window.get_focus()
        for _ in range(4):
            yield
        self.capture_widget_png(out / f"section-query-{scale}.png")
        yield from QA.chord(self, "LCtrl+LAlt+2")
        preserved = (self.mode == "shortcuts" and self.command_search is search and
                     self.window.get_focus() is nested and search.get_text() == query)
        for _ in range(6):
            yield
        self.capture_widget_png(out / f"section-modifiers-{scale}.png")
        yield from self.keyboard("Alt+0", "dashboard")
        yield from self.ready()
        assert self.navigation_menu.grab_focus()
        yield from QA.chord(self, "Space")
        popup = self.navigation_menu.get_popover()
        yield from self.until(lambda: popup.get_mapped() and popup.get_width() > 0)
        for _ in range(5):
            yield
        self.capture_widget_png(out / f"section-menu-{scale}.png", popup)
        yield from QA.chord(self, "Alt+2")
        for _ in range(8):
            yield
        opened = self.mode == "typing" and not popup.get_mapped()
        print("Section route", scale, "layout", layout, "indicator", self.layout,
              "query-kept", preserved, "menu-Alt+2", opened, "focus",
              type(self.window.get_focus()).__name__, flush=True)
        assert preserved and opened and self.layout == layout
        assert self.layout_chips[layout].has_css_class("active")
        assert self.window.get_focus() is not None and self.window.get_focus().get_mapped()
        yield from self.keyboard("Alt+1", "home")
        yield from self.keyboard("Alt+2", "typing")
        yield from self.keyboard("Alt+0", "dashboard")
        yield from self.ready()
        yield from self.card_focus("typing")
        yield from self.os_layout("EN")

    def exercise(self):
        self.focus_window()
        assert self.mode == "dashboard"
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            yield from self.ready()
            assert self.ui_scale.factor == scale / 100
            self.capture_widget_png(out / f"dashboard-{scale}.png")
            boxes = [self.inside(button) for button in self.dashboard_cards.values()]
            for group in (boxes[:3], boxes[3:]):
                assert max(b.get_y() for b in group) - min(b.get_y() for b in group) < 1
                assert len({round(b.get_height()) for b in group}) == 1
                for a, b in zip(group, group[1:]):
                    assert a.get_x() + a.get_width() <= b.get_x()
            if scale == 100:
                yield from self.all_keyboard_cards()
            yield from self.keyboard_return(scale)
            yield from self.dashboard_shortcuts()
            for destination in self.sections:
                previous = self.library
                yield from self.click_card(self.dashboard_cards[destination])
                yield from self.until(lambda: self.mode == destination)
                assert not self.navigation_menu.get_popover().get_visible()
                if destination == "typing":
                    assert self.library is not previous
                    assert all(self.library[name] is previous[name] for name in KEYBOARD_TABLES)
                    assert self.library == self.call("library")
                    print("PASS dashboard keyboard tables reused with fresh results", scale, flush=True)
                if destination == "typing" and scale == 100:
                    yield from self.verify_lazy_catalog()
                elif destination == "home":
                    yield from self.activate(self.home_cards["code"])
                    yield from self.activate(self.selection_training_cards["comments"])
                    yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
                    assert not self.home_button.get_mapped()
                    for chord in gestures(self.selection.state, "ubuntu"):
                        yield from self.chord(chord)
                    assert self.selection.state["solved"] == 1
                    # The editor owns the window. Exit via the pause menu,
                    # then press the brand in the restored catalog.
                    yield from self.chord("Esc")
                    yield from self.until(lambda: self.selection.state["paused"])
                    yield from QA.chord(self, "Esc")
                    yield from self.until(lambda: self.mode == "selection-catalog" and self.home_button.get_mapped())
                    yield from self.go_home()
                elif destination in ("settings", "updates"):
                    # Navigation changes mode before the new page has been laid
                    # out. Exercise Escape from the same visible page a user sees.
                    assert self.utility_return == "dashboard"
                    yield from self.until(lambda: self.window.is_active() and self.page.get_mapped()
                                          and self.page.get_width() > 0 and self.page.get_height() > 0)
                    yield from self.keyboard("Esc", "dashboard")
                    yield from self.ready()
                else:
                    yield from self.go_home()
                yield from self.card_focus(destination)
            yield from self.keyboard("Alt+1", "home")
            yield from self.keyboard("Alt+0", "dashboard")
            yield from self.ready()
            yield from self.activate(self.dashboard_cards["shortcut-presets"])
            assert self.mode == "shortcut-presets"
            yield from self.activate(self.home_button)
            yield from self.ready()
            yield from self.open_navigation("progress")
            assert self.typing_progress_view.guide.board.get_mapped()
            yield from self.go_home()
            yield from self.section_shortcuts(scale)
        self.ui_scale.set_percent(100)
        yield from self.shrink_to_compact()
        yield from self.ready()
        yield from self.keyboard_return("compact")
        yield from self.section_shortcuts("compact")
        print("PASS: seven dashboard routes and returns, brand, keyboard, menu, lazy panes at 100/125%.", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = Dashboard()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
