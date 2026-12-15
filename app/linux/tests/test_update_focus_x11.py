"""Follow the update button with X11 through success, a retry, and manual navigation."""
import time

from app_update import UpdateClient, package_version
from test_preview2_native import QA, codes, out, ptr, x, xt


class UpdateFocus(QA):
    def exercise(self):
        self.focus_window()
        self.updater = UpdateClient(package_version(), None, None)
        self.updater.state = {"state": "available"}
        self.updater.target = "3.4.0"
        self.navigate("dashboard")
        for _ in range(12):
            yield
        assert self.dashboard_cards["typing"].has_focus()
        for _ in range(6):
            yield from self.chord("Tab")
        assert self.dashboard_cards["updates"].has_focus()
        yield from self.chord("Enter")
        end = time.monotonic() + 4
        while self.mode != "updates":
            assert time.monotonic() < end
            yield
        for _ in range(8):
            yield
        assert self.update_card.get_mapped()
        for _ in range(3):
            if self.update_card.action.has_focus():
                break
            yield from self.chord("Tab")
        assert self.update_card.action.has_focus()
        yield from self.transfer_focus()

    def transfer_focus(self):
        # The network phases are local fixtures. X11 delivers the actual keys.
        card = self.update_card
        calls = []

        def show(phase):
            self.updater.state = {"state": phase, "received": 25_000_000, "total": 50_000_000}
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
        assert card.action.has_focus()
        code = codes["Enter"]
        prior = self.received.get((code, True), 0)
        assert xt.XTestFakeKeyEvent(ptr, code, 1, 0)
        x.XFlush(ptr)
        try:
            yield from opened(lambda: calls == ["download"])
            assert card.bar.has_focus() and card.bar.get_visible()
            yield from opened(lambda: card.bar.get_fraction() == .5)
            assert card.bar.has_visible_focus()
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
        assert card.action.has_visible_focus()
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
        for _ in range(8):
            yield
        assert card.action.has_visible_focus()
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
        assert card.action.grab_focus()
        show("downloading")
        assert card.bar.has_focus()
        yield from self.chord("Alt+0")
        yield from opened(lambda: self.mode == "dashboard")
        assert self.update_card is None
        current = self.dashboard_cards["updates"]
        assert current.has_focus()
        show("ready")
        assert current.has_focus()
        print("PASS update request keeps focus, held Enter does not restart, Tab and background checks preserve choice",
              flush=True)


if __name__ == "__main__":
    app = UpdateFocus()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
