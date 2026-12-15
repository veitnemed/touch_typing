"""Observe both palette fades and native input in a small real GTK window."""

import subprocess

from test_typing_mixed_native import NativeMixed, out
from test_typing_visuals_x11 import Picture


class ThemeTransition(NativeMixed):
    def settle(self):
        for _ in range(80):
            if not self.theme_crossfade.tick_id:
                assert self.theme_crossfade.previous.get_paintable() is None
                return
            yield
        raise AssertionError("Palette fade did not finish")

    def sample(self, label):
        path = out / ("theme-" + label + ".png")
        self.capture_widget_png(path, self.theme_crossfade)
        frame = Picture(path)
        return sum(frame.at(12, frame.height // 2)[:3]) / 3

    def moving(self, light):
        assert self.window.has_css_class("reference-light") == light
        assert self.theme_crossfade.tick_id
        picture = self.theme_crossfade.previous
        assert picture.get_paintable() is not None and picture.get_visible()
        assert not picture.get_can_target() and not picture.get_focusable()
        assert 0 < picture.get_opacity() <= 1

    def midpoint(self):
        for _ in range(14):
            if .18 < self.theme_crossfade.previous.get_opacity() < .78:
                return
            assert self.theme_crossfade.tick_id, "Animation skipped its intermediate frames"
            yield
        raise AssertionError("No intermediate opacity in palette fade")

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        settings = self.window.get_settings()
        settings.set_property("gtk-enable-animations", True)
        yield from self.chord("Alt+2")
        self.typing_catalog_tabs["exams"].grab_focus()
        yield from self.chord("Enter")
        self.typing_catalog_tabs["EN"].grab_focus()
        yield from self.chord("Enter")
        yield from self.os_layout("EN")
        self.typing_rows["exam:en-letters"].grab_focus()
        for _ in range(10):
            yield
        dark = self.sample("dark")
        initial_size = (self.window.get_width(), self.window.get_height())

        yield from self.chord("Enter")
        self.moving(True)
        yield from self.midpoint()
        entering = self.sample("entering")
        yield from self.chord(self.state["after"][0].upper())
        assert self.state["progressDone"] == 1
        yield from self.settle()
        light = self.sample("light")
        assert dark + 15 < entering < light - 15, (dark, entering, light)
        assert initial_size == (self.window.get_width(), self.window.get_height())

        error_limit = self.state["errorLimit"]
        distinct_mistakes = any(hasattr(self.typing_recovery_view, marker) for marker in ("resume", "ring"))
        for miss in range(error_limit + 1):
            yield from self.chord("1")
            if distinct_mistakes and miss < error_limit:
                char = self.state["after"][0]
                yield from self.chord("Space" if char == " " else char.upper())
        assert self.result_kind == "typing" and self.state["examFailureReason"] == "errors"
        self.moving(False)
        yield from self.midpoint()
        # The old palette fades below the dimmer. The result itself must
        # already be opaque before the background transition has finished.
        assert self.theme_crossfade.previous.get_parent() is self.result_overlay
        assert self.theme_crossfade.previous.get_next_sibling() is self.page
        leaving = self.sample("leaving")
        yield from self.settle()
        result = self.sample("result")
        assert result < leaving < light - 15, (result, leaving, light)
        assert self.theme_crossfade.previous.get_parent() is self.theme_crossfade
        early = Picture(out / "theme-leaving.png")
        settled = Picture(out / "theme-result.png")
        # Compare the central rectangle of the result card, excluding the
        # translucent edge and any animation of the underlying canvas.
        mx, my = early.width // 2, early.height // 2
        def center(frame):
            return list(frame.region(mx-125, my-55, mx+125, my+55))
        assert center(early) == center(settled), "stale typing line covers focused results"

        yield from self.chord("Esc")
        settings.set_property("gtk-enable-animations", False)
        self.typing_catalog_tabs["RU"].grab_focus()
        yield from self.chord("Enter")
        yield from self.os_layout("RU")
        self.typing_rows["exam:ru-letters"].grab_focus()
        yield from self.chord("Enter")
        assert self.window.has_css_class("reference-light") and not self.theme_crossfade.tick_id
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        assert not self.window.has_css_class("reference-light") and not self.theme_crossfade.tick_id
        self.sample("reduced-motion")

        settings.set_property("gtk-enable-animations", True)
        yield from self.choose("Bilingual")
        assert not self.theme_crossfade.tick_id
        first_layout = self.state["wantedLayout"]
        yield from self.os_layout(first_layout)
        for _ in range(500):
            yield from self.chord(self.state["key"])
            assert not self.theme_crossfade.tick_id and not self.window.has_css_class("reference-light")
            if self.state["wantedLayout"] != first_layout:
                yield from self.os_layout(self.state["wantedLayout"])
                yield from self.chord(self.state["key"])
                break
        else:
            raise AssertionError("Mixed exercise did not switch language")
        assert not self.theme_crossfade.tick_id and not self.window.has_css_class("reference-light")
        print("PASS GTK exam fades in both directions, stable mixed theme and reduced motion", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = ThemeTransition()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
