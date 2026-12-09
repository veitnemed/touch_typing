"""Keyboard group selection without requiring GTK or an X11 connection."""
import ctypes as C
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

from platform_linux import InputSources, _XkbState, _x11_active_group, active_keyboard_layout, keyboard_layout_for_event

Gdk = SimpleNamespace(ModifierType=lambda bits: bits, keyval_to_unicode=lambda value: value)


def display(groups, backend="GdkWaylandDisplay", active=None):
    keyboard = SimpleNamespace() if active is None else SimpleNamespace(get_active_layout_index=lambda: active)
    seat = SimpleNamespace(get_keyboard=lambda: keyboard)
    return SimpleNamespace(__gtype__=SimpleNamespace(name=backend), get_name=lambda: ":29", get_default_seat=lambda: seat,
                           map_keycode=Mock(return_value=(True, [SimpleNamespace(group=g) for g in groups], [])),
                           translate_key=Mock(side_effect=lambda k, m, g: (g in groups, ord(groups.get(g, "?")), g, 0, 0)))


class ActiveKeyboardLayoutTest(unittest.TestCase):
    def test_current_gdk_group_uses_physical_a_and_is_not_the_first_group(self):
        primary = display({0: "a", 1: "ф"}, active=1)
        self.assertEqual(active_keyboard_layout(Gdk, primary), "RU")
        primary.translate_key.assert_called_once_with(38, 0, 1)

    def test_legacy_x11_queries_server_group_instead_of_space_or_tab_effective_group(self):
        primary = display({0: "a", 1: "ф"}, backend="GdkX11Display")
        with patch("platform_linux._x11_active_group", return_value=1) as server:
            self.assertEqual(active_keyboard_layout(Gdk, primary), "RU")
            server.assert_called_once_with(":29")
        primary.translate_key.assert_called_once_with(38, 0, 1)

    def test_gdk_invalid_group_falls_through_but_never_assumes_ambiguous_first_group(self):
        self.assertIsNone(active_keyboard_layout(Gdk, display({0: "a", 1: "ф"}, active=-1)))
        self.assertEqual(active_keyboard_layout(Gdk, display({0:"ф"}, active=-1)), "RU")
        self.assertIsNone(active_keyboard_layout(Gdk, display({0:"q"}, active=0)))
        self.assertIsNone(active_keyboard_layout(Gdk, None))

    def test_old_wayland_uses_gnome_source_but_fresh_gdk_and_x11_keep_their_own_group(self):
        source = Mock(return_value="RU")
        legacy = display({0: "a", 1: "ф"})
        self.assertEqual(active_keyboard_layout(Gdk, legacy, gnome_source=source), "RU")
        self.assertEqual(keyboard_layout_for_event(Gdk, legacy, " ", 0, gnome_source=source), "RU")
        current = display({0: "a", 1: "ф"}, active=0)
        self.assertEqual(active_keyboard_layout(Gdk, current, gnome_source=source), "EN")
        x11 = display({0: "a", 1: "ф"}, backend="GdkX11Display")
        with patch("platform_linux._x11_active_group", return_value=None):
            self.assertIsNone(active_keyboard_layout(Gdk, x11, gnome_source=source))
        self.assertEqual(source.call_count, 2)

    def test_session_wide_gnome_mru_requires_first_configured_supported_source(self):
        sources = InputSources.__new__(InputSources)
        sources.gnome_session = True
        sources.languages = "org.gnome.desktop.input-sources"
        active = []
        configured = [("xkb", "us"), ("xkb", "ru+phonetic"), ("ibus", "mozc-jp")]
        setting = Mock()
        setting.get_boolean.return_value = False
        setting.get_value.side_effect = lambda key: SimpleNamespace(
            unpack=lambda: active if key == "mru-sources" else configured)
        sources.settings = {sources.languages: setting}
        self.assertIsNone(sources.recent_layout())
        active[:] = [("xkb", "ru+phonetic"), ("xkb", "us")]
        self.assertEqual(sources.recent_layout(), "RU")
        active.reverse()
        self.assertEqual(sources.recent_layout(), "EN")
        active.insert(0, ("xkb", "ru"))
        self.assertIsNone(sources.recent_layout())
        active[0] = ("ibus", "mozc-jp")
        self.assertIsNone(sources.recent_layout())
        active.pop(0)
        setting.get_boolean.return_value = True
        self.assertIsNone(sources.recent_layout())
        setting.get_boolean.return_value = False
        sources.gnome_session = False
        self.assertIsNone(sources.recent_layout())

    def test_shared_glyph_uses_active_xkb_even_when_effective_group_is_other(self):
        board = display({0: "a", 1: "ф"}, backend="GdkX11Display")
        with patch("platform_linux._x11_active_group", return_value=1):
            for symbol in (" ", "", "7", "!", "\t", "\n"):
                with self.subTest(symbol=symbol):
                    self.assertEqual(keyboard_layout_for_event(Gdk, board, symbol, 0), "RU")
        with patch("platform_linux._x11_active_group", return_value=0):
            self.assertEqual(keyboard_layout_for_event(Gdk, board, " ", 1), "EN")
        with patch("platform_linux._x11_active_group", return_value=None):
            self.assertIsNone(keyboard_layout_for_event(Gdk, board, " ", 0))
        with patch("platform_linux._x11_active_group", side_effect=AssertionError("unneeded round trip")):
            self.assertEqual(keyboard_layout_for_event(Gdk, board, "э", 0), "RU")
            self.assertEqual(keyboard_layout_for_event(Gdk, board, "A", 1), "EN")
        wayland = display({0: "a", 1: "ф"})
        self.assertEqual(keyboard_layout_for_event(Gdk, wayland, " ", 1), "RU")

    def test_xkb_probe_returns_active_not_locked_byte_and_closes_connection(self):
        def fill(connection, device, record):
            self.assertEqual((connection, device), (7, 0x0100))
            row = C.cast(record, C.POINTER(_XkbState)).contents
            row.locked_group, row.group = 0, 1
            return 0  # Success, unlike Xlib Bool

        x11 = SimpleNamespace(XOpenDisplay=Mock(return_value=7),
                              XkbGetState=Mock(side_effect=fill),
                              XCloseDisplay=Mock())
        with patch("platform_linux._x11_library", return_value=x11):
            self.assertEqual(_x11_active_group(":29"), 1)
            x11.XOpenDisplay.assert_called_once_with(b":29")
            x11.XCloseDisplay.assert_called_once_with(7)
            x11.XkbGetState.side_effect = None
            x11.XkbGetState.return_value = 1
            self.assertIsNone(_x11_active_group(":29"))
            self.assertEqual(x11.XCloseDisplay.call_count, 2)
            x11.XOpenDisplay.return_value = None
            self.assertIsNone(_x11_active_group(":29"))
            self.assertEqual(x11.XCloseDisplay.call_count, 2)


if __name__ == "__main__":
    unittest.main()
