"""Exercise the collapsible section menu and accessible focus in both themes."""
import gi
gi.require_version("Gtk", "4.0")
gi.require_version("GdkPixbuf", "2.0")
from gi.repository import GdkPixbuf, Gtk
from test_preview2_native import QA, out


def luminance(rgb):
    channels = [value / 255 for value in rgb]
    linear = [(v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4) for v in channels]
    return sum(v * k for v, k in zip(linear, (.2126, .7152, .0722)))


def contrast(a, b):
    high, low = sorted((luminance(a), luminance(b)), reverse=True)
    return (high + .05) / (low + .05)


def exercise_header_focus(self):
    self.navigate('home')
    self.focus_window()
    for _ in range(20):
        yield
    selected = self.navigation['home']
    other = self.navigation['typing']
    hotkeys = self.navigation['shortcuts']
    history = self.navigation['history']
    self.navigation_menu.grab_focus()
    assert not self.navigation_menu.get_popover().get_mapped()
    yield from self.chord('Tab')
    theme = self.window.get_focus()
    assert theme is self.theme_button
    yield from self.chord('Space')
    assert self.window.has_css_class('reference-light')
    self.navigation_menu.grab_focus()
    yield from self.chord('Space')
    assert self.navigation_menu.get_popover().get_mapped()
    selected.grab_focus()
    menu = self.navigation_menu.get_popover()
    frames = {}
    order = ((selected, 'selected'), (other, 'unselected'), (hotkeys, 'hotkeys'), (history, 'history'))
    for button, name in order:
        if button is not selected:
            yield from QA.chord(self, 'Tab')
        assert button.has_focus() and button.has_visible_focus(), name
        assert not (button.get_state_flags() & Gtk.StateFlags.PRELIGHT), name
        for _ in range(25):
            yield
        path = out / ('home-light-focus-' + name + '.png')
        self.capture_widget_png(path, menu)
        img = GdkPixbuf.Pixbuf.new_from_file(str(path))
        frames[name] = img.get_pixels(), img.get_rowstride(), img.get_n_channels()
    # Compare each tab against the same pixels when the other tab has
    # focus. This excludes the dark fill/border of the selected tab.
    def rgb(frame, x, y):
        raw, stride, channels = frames[frame]
        start = y * stride + x * channels
        return tuple(raw[start:start + 3])

    contrasts = []
    for button, name in order:
        off = 'unselected' if name == 'selected' else 'selected'
        mapped, rect = button.compute_bounds(menu)
        assert mapped
        x = round(rect.get_x() + rect.get_width() / 2)
        y = round(rect.get_y())
        ratios = [contrast(rgb(name, x, y + i), rgb(off, x, y + i)) for i in range(12)]
        # At least two consecutive, legible pixels of focus outline.
        contrasts.append((name, max(min(a, b) for a, b in zip(ratios, ratios[1:]))))
    assert all(ratio >= 3 for _, ratio in contrasts), contrasts
    yield from QA.chord(self, 'Esc')
    assert not self.navigation_menu.get_popover().get_mapped()
    theme.grab_focus()
    yield from self.chord('Space')
    assert not self.window.has_css_class('reference-light')

    def open_settings():
        self.focus_window()
        yield from self.chord('Tab')
        focus = self.window.get_focus()
        assert focus is self.utility_menu or focus.get_ancestor(Gtk.MenuButton) is self.utility_menu
        yield from self.chord('Space')
        assert self.utility_menu.get_popover().get_mapped()
        assert self.utility_actions['settings'].grab_focus()
        # A native GTK popover can handle Enter without the main window key controller.
        yield from QA.chord(self, 'Enter')
        for _ in range(60):
            if self.mode == 'settings':
                break
            yield
        assert self.mode == 'settings'

    yield from open_settings()
    theme_switch = self.aid_controls['lightTheme']
    for light in (True, False):
        assert theme_switch.grab_focus()
        yield from self.chord('Space')
        for _ in range(50):
            if self.window.has_css_class('reference-light') == light:
                break
            yield
        assert self.window.has_css_class('reference-light') == light
        assert self.call('library')['lightTheme'] == light
    control = self.aid_controls['liveKeys']
    before = control.get_active()
    control.grab_focus()
    for expected in (not before, before):
        yield from self.chord('Space')
        for _ in range(50):
            if control.get_active() == expected:
                break
            yield
        assert self.call('library')['liveShowKeys'] == expected
    yield from QA.chord(self, 'Esc')
    assert self.mode == 'home'
    configure = self.home_configure['chrome'][0]
    configure.grab_focus()
    yield from self.chord('Enter')
    assert not self.reference_catalog_board.get_visible()
    yield from self.chord('Esc')
    assert self.reference_catalog_board.get_visible() and configure.has_focus()
    assert self.theme_button.grab_focus()
    yield from self.chord('Space')
    assert self.call('library')['lightTheme']
    self.navigate('shortcut-presets')
    self.theme_button.grab_focus()
    yield from open_settings()
    self.capture_widget_png(out / 'app-settings-light.png')
    yield from QA.chord(self, 'Esc')
    assert self.mode == 'shortcut-presets' and self.window.has_css_class('reference-light')
    self.toggle_reference_theme()
    print('PASS app menu, independent Live aids, theme storage and return to current catalog', flush=True)


class FocusTest(QA):
    exercise = exercise_header_focus


if __name__ == '__main__':
    app = FocusTest()
    result = app.run([])
    raise SystemExit(1 if app.smoke_failure else result)
