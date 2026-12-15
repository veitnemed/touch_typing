"""Check the ancillary arcade panels on the native GTK surface."""
import os
import time
from pathlib import Path

import touch_typing
from touch_typing import Gtk
from app_update import UpdateClient, package_version
from test_preview2_native import QA, codes, out, ptr, x, xt


def descendants(parent):
    child = parent.get_first_child()
    while child:
        yield child
        yield from descendants(child)
        child = child.get_next_sibling()


class ArcadeSurfaces(QA):
    def __init__(self):
        super().__init__()
        self.window_size = tuple(map(int, os.environ.get("TT_ARCADE_SIZE", "1024x600").split("x")))

    def check_panel(self, panel):
        visible, bounds = panel.compute_bounds(self.window)
        assert visible and panel.get_mapped(), panel
        assert bounds.get_width() > 0
        assert bounds.get_x() >= 0, (panel, bounds.get_x(), bounds.get_width())
        assert bounds.get_x() + bounds.get_width() <= self.window.get_width()

    def transfer_focus(self):
        # The network phases are local fixtures. X11 delivers the actual keys.
        card = self.update_card
        calls = []
        def show(phase):
            self.updater.state = {"state": phase, "received": 50, "total": 100}
            self.refresh_update()

        def start(operation):
            calls.append(operation)
            show("downloading" if operation == "download" else "checking")

        def opened(condition):
            timeout = time.monotonic() + 4
            while not condition():
                assert time.monotonic() < timeout, (self.updater.state, calls, self.window.get_focus())
                yield

        self.updater.start = start
        card.restart = lambda: calls.append("restart")
        show("available")
        assert card.action.grab_focus()
        code = codes["Enter"]
        prior = self.received.get((code, True), 0)
        assert xt.XTestFakeKeyEvent(ptr, code, 1, 0)
        x.XFlush(ptr)
        try:
            yield from opened(lambda: calls == ["download"])
            assert card.bar.has_focus() and card.bar.get_visible()
            self.capture_widget_png(out / "update-focus-busy.png")
            show("verifying")
            show("installing")
            assert card.bar.has_focus()
            show("ready")
            assert card.action.has_focus() and card.action.get_label() == "Перезапустить"
            yield from opened(lambda: self.received.get((code, True), 0) > prior + 2)
        finally:
            xt.XTestFakeKeyEvent(ptr, code, 0, 0)
            x.XFlush(ptr)
        yield from opened(lambda: code not in self.physical_keyboard.down)
        deadline = time.monotonic() + .4
        while time.monotonic() < deadline:
            yield
        assert calls == ["download"] and card.action.has_focus(), calls
        self.capture_widget_png(out / "update-focus-ready.png")
        yield from self.chord("Enter")
        yield from opened(lambda: calls == ["download", "restart"])
        show("error")
        assert card.recheck.grab_focus()
        yield from self.chord("Enter")
        yield from opened(lambda: calls[-1] == "check")
        assert card.bar.has_focus()
        show("error")
        assert card.action.has_focus() and card.action.get_label() == "Повторить"
        self.capture_widget_png(out / "update-focus-again.png")
        show("downloading")
        assert card.bar.has_focus()
        yield from self.chord("LShift+Tab")
        elsewhere = self.window.get_focus()
        assert elsewhere and elsewhere is not card.bar
        show("ready")
        assert self.window.get_focus() is elsewhere
        show("checking")
        show("available")
        assert self.window.get_focus() is elsewhere
        print("PASS update request keeps focus, held Enter does not restart, Tab and background checks preserve choice",
              flush=True)

    def exercise(self):
        warnings = []
        provider = Gtk.CssProvider()
        provider.connect("parsing-error", lambda _, section, error: warnings.append(str(error)))
        provider.load_from_path(str(Path(touch_typing.__file__).with_name("style.css")))
        assert not warnings, warnings
        self.focus_window()
        self.updater = UpdateClient(package_version(), None, None)
        self.navigate("settings")
        for _ in range(12):
            yield
        cards = [w for w in descendants(self.page) if w.has_css_class("studio-settings-card")]
        length_picker = getattr(self, "shortcut_length_picker", None)
        assert len(cards) == 5 + (length_picker is not None)
        if length_picker is not None:
            assert length_picker.get_mapped()
            assert length_picker.get_model().get_n_items() == 16
        for panel in cards:
            self.check_panel(panel)
        self.capture_widget_png(out / "arcade-settings.png")
        diagnostic = next(w for w in descendants(self.page) if w.has_css_class("settings-diagnostics"))
        diagnostic.set_expanded(True)
        assert any(isinstance(w, Gtk.Button) and w.get_label() == "Запустить автопроверку"
                   for w in descendants(diagnostic))

        self.navigate("updates")
        for phase, caption in (("idle", "Проверить"), ("available", "Обновить"),
                               ("error", "Повторить"), ("ready", "Перезапустить")):
            self.updater.state = {"state": phase}
            self.updater.target = "2.9.0" if phase != "idle" else None
            self.update_card.refresh()
            for _ in range(6):
                yield
            self.check_panel(self.update_card)
            assert self.update_card.action.get_label() == caption
        self.capture_widget_png(out / "arcade-updates.png")
        yield from self.transfer_focus()

        self.navigate("components")
        for _ in range(12):
            yield
        panels = [w for w in descendants(self.page) if w.has_css_class("studio-settings-card")]
        assert len(panels) == 2
        for panel in panels:
            self.check_panel(panel)
        self.capture_widget_png(out / "arcade-components.png")

        self.navigate("home")
        settings_button = self.home_configure["chrome"][0]
        settings_button.emit("clicked")
        for _ in range(12):
            yield
        live_panel = next(w for w in descendants(self.reference_catalog)
                          if w.has_css_class("reference-settings-panel") and w.get_mapped())
        self.check_panel(live_panel)
        self.capture_widget_png(out / "arcade-live-settings.png")
        yield from self.chord("Esc")
        assert settings_button.has_focus()

        for section in ("shortcut", "text"):
            self.navigate("editor", editor_section=section)
            for _ in range(12):
                yield
            for style in ("editor-library", "editor-form"):
                self.check_panel(next(w for w in descendants(self.editor_host) if w.has_css_class(style)))
            self.capture_widget_png(out / f"arcade-editor-{section}.png")

        self.navigate("typing")
        self.show_typing_section("free")
        self.select_typing_language("EN")
        self.typing_rows["lesson:reading-en-words"].emit("clicked")
        for _ in range(120):
            if self.workout == "typing":
                break
            yield
        assert self.workout == "typing"
        for _ in range(4):
            yield from self.chord(self.state["key"])
        assert self.state["progressDone"] == 4
        self.typing_pause()
        for _ in range(12):
            yield
        panel = self.practice_pause_layer.get_first_child()
        self.check_panel(panel)
        self.capture_widget_png(out / "arcade-pause.png")
        # Enter defaults to staying in the application when an ongoing
        # lesson is closed accidentally.
        assert self.close_request()
        assert self.close_dialog.get_default_widget() == self.close_dialog.get_widget_for_response(Gtk.ResponseType.CANCEL)
        self.capture_widget_png(out / "arcade-close.png", self.close_dialog)
        self.close_dialog.response(Gtk.ResponseType.CANCEL)
        assert self.workout == "typing" and self.paused
        self.stop()
        for _ in range(12):
            yield
        self.check_panel(next(w for w in descendants(self.page) if w.has_css_class("reference-modal-panel")))
        self.capture_widget_png(out / "arcade-result.png")
        print("PASS settings, update states, dictionaries, editor, pause, close and result panels", flush=True)


if __name__ == "__main__":
    app = ArcadeSurfaces()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
