"""Through the real Practice catalog and physical X11 key transitions."""
import os
import subprocess
from test_typing_mixed_native import NativeMixed, out
from gi.repository import GdkPixbuf, Gtk


class SelectionWindow(NativeMixed):
    def __init__(self):
        super().__init__()
        self.window_size = (1280, 720)
        if os.getenv("SELECTION_SCALE") == "125":
            self.window_size = (1440, 900)

    def exercise(self):
        scale = int(os.getenv("SELECTION_SCALE", "100"))
        self.ui_scale.set_percent(scale)
        prefs = Gtk.Settings.get_default()
        prefs.set_property("gtk-enable-animations", False)
        yield from self.chord("Alt+2")
        self.typing_catalog_tabs["free"].grab_focus()
        yield from self.chord("Enter")
        self.navigation_language_buttons["EN"].grab_focus()
        yield from self.chord("Enter")
        yield from self.choose("NavigationFlow", layout="EN")
        editor = self.navigation_editor
        for _ in range(2):
            yield from self.chord(self.state["expected"])
        for _ in range(35):
            yield
        assert not editor.animated
        # Sample the text area itself. The old green bar persisted indefinitely
        # after a vertical movement when the frame clock was disabled.
        path = out / "static-document.png"
        self.capture_widget_png(path, editor)
        bitmap = GdkPixbuf.Pixbuf.new_from_file(str(path))
        pixels, stride, channels = bitmap.get_pixels(), bitmap.get_rowstride(), bitmap.get_n_channels()
        for y in range(46, bitmap.get_height()):
            for x in range(bitmap.get_width()):
                offset = y * stride + x * channels
                r, g, b = pixels[offset:offset + 3]
                assert not (g > 130 and g - r > 45 and g - b > 12), (x, y, r, g, b)
        yield from self.landmark("navigation-static")
        yield from self.chord("F10")
        prefs.set_property("gtk-enable-animations", True)
        lang = "EN" if scale == 100 else "RU"
        yield from self.chord("Alt+2")
        self.navigation_language_buttons[lang].grab_focus()
        yield from self.chord("Enter")
        assert "NavigationSelection" not in self.typing_rows
        yield from self.choose("NavigationFlow", layout=lang)
        editor = self.navigation_editor
        if not self.library["showKeys"]:
            yield from self.chord("F4")
        assert editor.caps() == ("Ctrl", "L →"), editor.caps()
        assert self.ui_scale.factor == scale / 100
        yield from self.landmark("start")
        mapping = {" ": "Space"}
        for row in self.library["keyboard"]:
            for cap in row:
                for suffix, prefix in (("", ""), ("Shift", "Shift+")):
                    char = cap[lang.lower() + suffix]
                    if len(char) == 1 and char != " ":
                        mapping[char] = prefix + cap["key"]
        captured = set()
        total = self.state["progressTotal"]
        for done in range(total):
            frame = self.state["navigation"]
            assert editor.frame == frame
            key = self.state["expected"]
            if frame["stage"] >= 5:
                assert not editor.caps()
            if self.state["expectedKind"] == "command":
                direction = key.removeprefix("Shift+")
                letter = editor.MOTIONS[direction][0]
                select = key.startswith("Shift+")
                assert editor.selecting == select
                if select and "miss" not in captured:
                    assert editor.caps()[:2] == ("Ctrl", "Shift")
                    yield from self.landmark("target")
                    yield from self.chord("Ctrl+" + letter)
                    assert self.state["navigation"] == frame and self.state["errors"] == 1
                    assert self.state["navigationStats"]["lastMixup"]
                    yield from self.landmark("miss")
                    if self.state["errorPause"]:
                        yield from self.wait_for_error_recovery()
                    yield from self.chord("Esc")
                    assert self.paused
                    yield from self.chord("Space")
                    assert not self.paused and self.state["navigation"] == frame
                    captured.add("miss")
                if select and frame["column"] != frame["anchorColumn"] and "range" not in captured:
                    yield from self.landmark("selected")
                    captured.add("range")
                shift = ("RShift+" if done % 2 else "LShift+") if select else ""
                yield from self.chord("Ctrl+" + shift + letter)
            else:
                if frame["replacing"] and "replace" not in captured:
                    yield from self.landmark("replace")
                    captured.add("replace")
                yield from self.chord(mapping[frame["fragment"][0]])
            if done + 1 < total:
                assert self.state["progressDone"] == done + 1, (done, key, frame, self.last_event)
        assert captured == {"miss", "range", "replace"}
        for _ in range(100):
            if self.result_kind:
                break
            yield
        assert self.result_kind == "typing"
        yield from self.landmark("result")
        yield from self.choose("NavigationFlow", layout=lang)
        assert self.state["navigationStats"]["previousAccuracy"] is not None
        assert self.state["progressDone"] == 0
        print("PASS Ctrl navigation, Shift selection, replacement, recovery, result and repeat", total, scale, lang)


if __name__ == "__main__":
    os.environ["XDG_CONFIG_HOME"] = str(out / "config")
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = SelectionWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
