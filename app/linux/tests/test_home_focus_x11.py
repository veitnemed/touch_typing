"""Exercise the single application menu, dark chrome and accessible focus."""
import gi
gi.require_version("Gtk", "4.0")
from gi.repository import Gtk
from app_update import package_version
from practice_widgets import ReferenceGlyph
from test_preview2_native import QA, out


def luminance(rgb):
    channels = [v / 255 for v in rgb]
    linear = [v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4 for v in channels]
    return sum(v * k for v, k in zip(linear, (.2126, .7152, .0722)))


def contrast(a, b):
    high, low = sorted((luminance(a), luminance(b)), reverse=True)
    return (high + .05) / (low + .05)


def exercise_header_focus(self):
    self.navigate("home")
    self.focus_window()
    assert not self.window.has_css_class("reference-light")
    expected_sections = {"home", "typing", "shortcuts"}
    if hasattr(self, "build_progress"):
        expected_sections.add("progress")
    if hasattr(self, "build_plan"):
        expected_sections.add("plan")
    assert set(self.navigation) == expected_sections
    assert not hasattr(self, "theme_button") and not hasattr(self, "utility_menu")
    self.navigation_menu.grab_focus()
    yield from self.chord("Space")
    popup = self.navigation_menu.get_popover()
    assert popup.get_mapped()
    controls = (*self.navigation.values(), *self.utility_actions.values())
    controls[0].grab_focus()
    for i, control in enumerate(controls):
        if i:
            yield from QA.chord(self, "Tab")
        assert control.has_focus(), (i, self.window.get_focus(), control)
        ink = control.get_style_context().get_color()
        assert min(ink.red, ink.green, ink.blue) > .9
    self.capture_widget_png(out / "264-menu.png", popup)
    self.utility_actions["settings"].grab_focus()
    yield from QA.chord(self, "Enter")
    assert self.mode == "settings" and "lightTheme" not in self.aid_controls
    control = self.aid_controls["liveKeys"]
    initial = control.get_active()
    control.grab_focus()
    for active in (not initial, initial):
        yield from self.chord("Space")
        for _ in range(50):
            if self.call("library")["liveShowKeys"] == active:
                break
            yield
        assert self.call("library")["liveShowKeys"] == active
        assert not self.window.has_css_class("reference-light")
    yield from QA.chord(self, "Esc")
    assert self.mode == "home"
    for key in ("Alt+4", "Alt+5"):
        yield from self.chord(key)
        assert self.mode == "home"
    self.navigate("shortcut-presets")
    self.navigation_menu.grab_focus()
    yield from self.chord("Space")
    self.utility_actions["settings"].grab_focus()
    yield from QA.chord(self, "Enter")
    assert self.mode == "settings"
    yield from QA.chord(self, "Esc")
    assert self.mode == "shortcut-presets" and not self.window.has_css_class("reference-light")
    if tuple(map(int, package_version().partition("-")[0].split("."))) >= (2, 6, 9):
        yield from exercise_menu_components(self)
    print("PASS single dark menu, section ordering, settings focus and removed history/theme actions", flush=True)


def exercise_menu_components(self):
    self.navigation_menu.grab_focus()
    yield from self.chord("Space")
    assert self.menu_version.get_mapped() and self.menu_version.get_label() == f"Версия {package_version()}"
    assert "components" not in self.utility_actions
    update = self.utility_actions["updates"]
    for action, glyph in zip(self.utility_actions.values(), ("gear", "edit", "refresh"), strict=True):
        icon = action.get_child().get_first_child()
        assert isinstance(icon, ReferenceGlyph) and icon.name == glyph
        assert icon.get_width() > 0 and icon.get_mapped() and not icon.get_can_target()
        assert isinstance(icon.get_next_sibling(), Gtk.Label)
    assert update.get_tooltip_text().startswith("Обновления")
    for name, nav in {**self.navigation, "editor": self.utility_actions["editor"]}.items():
        label = nav.get_child().get_first_child().get_next_sibling()
        key = label.get_next_sibling()
        if name in ("progress", "plan"):
            assert key is None
        else:
            assert key.get_label() == {"typing": "Alt+2", "home": "Alt+1", "shortcuts": "Alt+6",
                                       "editor": "Alt+3"}[name]
            assert key.get_mapped() and key.get_width() > 0 and not key.get_focusable()
    assert self.menu_home_key.get_mapped() and self.menu_home_key.get_label() == "Главная · Alt+0"
    self.utility_actions["updates"].grab_focus()
    yield from QA.chord(self, "Enter")
    assert self.mode == "updates"
    yield from QA.chord(self, "Esc")
    assert self.mode == "shortcut-presets"
    self.navigation_menu.grab_focus()
    yield from self.chord("Space")
    self.utility_actions["settings"].grab_focus()
    yield from QA.chord(self, "Enter")
    assert self.mode == "settings" and self.dictionary_settings.grab_focus()
    yield from QA.chord(self, "Enter")
    assert self.mode == "components"
    assert set(self.dictionary_controls) == {"RU", "EN"}
    choose, remove = self.dictionary_controls["RU"]
    assert choose.get_label() == "Установить из файла" and not remove.get_visible()
    self.change_dictionary("RU", "ветер весна вода вечер время")
    choose, remove = self.dictionary_controls["RU"]
    assert choose.get_label() == "Заменить файл" and remove.get_mapped()
    remove.grab_focus()
    yield from QA.chord(self, "Enter")
    choose, remove = self.dictionary_controls["RU"]
    assert choose.get_label() == "Установить из файла" and not remove.get_visible()
    yield from QA.chord(self, "Esc")
    assert self.mode == "settings"
    yield from QA.chord(self, "Esc")
    assert self.mode == "shortcut-presets"
    print("PASS version, update icon and optional dictionaries in Settings", flush=True)


class FocusTest(QA):
    exercise = exercise_header_focus


if __name__ == "__main__":
    app = FocusTest()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
