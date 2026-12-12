"""Use XTest, not a mock view or pre-filled result, to complete the Live editor."""
import subprocess

from test_desktop_289_x11 import DesktopWindow
from test_preview2_native import QA, codes, ptr, x, xt
from test_selection_live import gesture
from test_typing_mixed_native import out


class EditorWindow(DesktopWindow):
    def physical(self, key, down):
        code = codes[key]
        count = self.received.get((code, down), 0)
        xt.XTestFakeKeyEvent(ptr, code, int(down), 0)
        x.XFlush(ptr)
        yield from self.until(lambda: self.received.get((code, down), 0) > count)

    def proof(self, name, scale):
        for _ in range(5):
            yield
        self.capture_widget_png(out / f"{name}-{scale}.png")

    def exercise(self):
        self.focus_window()
        for scale, layout in ((100, "EN"), (125, "RU")):
            yield from self.os_layout(layout)
            self.ui_scale.set_percent(scale)
            self.navigate("home")
            yield from self.until(lambda: self.home_cards["code"].get_mapped())
            assert [k for k, card in self.home_cards.items() if card.is_sensitive()] == ["code"]
            assert not self.circle_card.is_sensitive()
            yield from self.proof("live", scale)
            if scale == 100:
                self.engine.process.kill()
                self.engine.process.wait(timeout=5)
            yield from self.activate(self.home_cards["code"])
            assert self.mode == "selection-catalog"
            cards = self.selection_training_cards
            assert len(cards) > 1 and [k for k, card in cards.items() if card.is_sensitive()] == ["selection-tabs"]
            yield from self.proof("catalog", scale)
            if scale == 125:
                self.engine.process.kill()
                self.engine.process.wait(timeout=5)
            yield from self.activate(cards["selection-tabs"])
            assert self.mode == "selection-live"
            view = self.selection
            assert view.state["waitingForInput"] and not view.state["hint"] and not view.state["errors"]
            yield from self.proof("editor", scale)
            self.inside(view.workspace)
            # A real held Escape must not immediately pop the new pause screen.
            initial = self.received.get((codes["Esc"], True), 0)
            yield from self.physical("Esc", True)
            yield from self.until(lambda: self.received[(codes["Esc"], True)] >= initial + 2)
            yield from self.physical("Esc", False)
            assert view.state["paused"] and self.mode == "selection-live"
            yield from self.chord("Enter")
            assert not view.state["paused"]
            yield from self.chord("W")
            assert view.state["errors"] == 1 and not view.hint.get_visible()
            yield from self.chord("W")
            assert view.state["errors"] == 2 and view.hint.get_visible()
            yield from self.proof("hint", scale)
            seen = set()
            held_arrow = False
            while not view.state["finished"]:
                before = view.state
                modifier, key = gesture(before["task"])
                if key in ("Left", "Right", "Up", "Down") and not held_arrow:
                    yield from self.physical(modifier, True)
                    initial = self.received.get((codes[key], True), 0)
                    yield from self.physical(key, True)
                    yield from self.until(lambda: view.state["solved"] > before["solved"])
                    yield from self.until(lambda: self.received[(codes[key], True)] >= initial + 2)
                    yield from self.physical(key, False)
                    yield from self.physical(modifier, False)
                    held_arrow = True
                elif key == "Tab":
                    yield from self.physical(modifier, True)
                    yield from self.physical(key, True)
                    yield from self.physical(key, False)
                    assert view.state["switcher"] and view.switcher.get_visible()
                    if key not in seen:
                        yield from self.proof("switch", scale)
                    yield from self.physical(modifier, False)
                else:
                    yield from self.chord(modifier + "+" + key)
                assert view.state["errors"] == 2, (modifier, key, before["task"])
                assert before["task"] != view.state["task"] or before["solved"] < view.state["solved"]
                if key == "L" and key not in seen:
                    assert not view.buffer.get_has_selection()
                    yield from self.proof("line", scale)
                seen.add(key)
            assert len(seen) == 10 and view.state["solved"] == 20
            report = view.state["report"]
            assert report["saved"] and len(report["byShortcut"]) == 10
            yield from self.proof("result", scale)
            yield from self.chord("Enter")
            assert view.state["session"] != before["session"] and view.state["solved"] == 0
            yield from self.chord("Esc")
            yield from QA.chord(self, "Esc")
            assert self.mode == "selection-catalog"
            assert self.call("lab-catalog")["selection"]["best"]
        print("PASS GTK: all 20 actions at 100% and 125%, RU and EN, results, locks, hints and restart.", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = EditorWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
