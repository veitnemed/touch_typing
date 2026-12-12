"""Complete the four-cell dispatch with XTest and the real desktop engine."""
import os
import re
import subprocess

from test_selection_live_x11 import EditorWindow, QA
from test_night_express import RU_KEYS


class DispatchWindow(EditorWindow):
    reference = True
    production = os.getenv("EXPRESS_PRODUCTION") == "1"

    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.getenv("EXPRESS_SMALL") else (1672, 941)

    def do_activate(self):
        # Use the verified engine to replay the reference, with a different
        # unseeded shipment immediately afterwards. No editor state injection.
        if self.production:
            super().do_activate()
        else:
            QA.do_activate(self)

    def call(self, operation, **payload):
        if self.reference and operation == "selection-start":
            payload["seed"] = 417
        return super().call(operation, **payload)

    def keys(self, *labels):
        for label in labels:
            yield from self.chord(label)

    def search(self, tab, query, count):
        yield from self.keys("LAlt+" + str(tab + 1), "LCtrl+F")
        yield from self.os_layout("RU" if query[0].lower() in RU_KEYS else "EN")
        for char in query:
            key = RU_KEYS.get(char.lower(), char.upper())
            yield from self.chord(("LShift+" if char.isupper() else "") + key)
        state = self.selection.state
        assert state["active"] == tab and state["find"]["query"] == query, state["find"]
        assert state["find"]["count"] == count, state["find"]

    def deliver(self, step):
        yield from self.keys("LCtrl+C", "LCtrl+Tab", "LCtrl+V")
        state = self.selection.state
        assert state["active"] == 0 and state["notebook"]["selected"] == step
        assert state["notebook"]["cells"][step]["pasted"]
        yield from self.chord("RCtrl+Enter")

    def walkthrough(self, view, scale):
        yield from self.chord("LCtrl+Enter")
        assert view.state["solved"] == 1
        yield from self.proof("01-order", scale)
        yield from self.search(1, "417", 1)
        yield from self.chord("LCtrl+L")
        yield from self.proof("02-search", scale)
        yield from self.deliver(1)
        assert view.state["solved"] == 2
        yield from self.proof("03-check", scale)
        yield from self.search(2, "B-14", 3)
        yield from self.keys("LCtrl+L", "LShift+Down", "LShift+Down")
        yield from self.proof("04-warehouse", scale)
        yield from self.deliver(2)
        assert view.state["solved"] == 3
        yield from self.proof("04-cargo", scale)
        yield from self.search(3, "Казань", 2)
        yield from self.chord("LCtrl+L")
        yield from self.proof("05-train-56", scale)
        yield from self.deliver(3)
        assert view.state["solved"] == 3 and view.state["errors"] == 1
        assert "8 мест" in view.state["notebook"]["cells"][3]["output"]
        yield from self.proof("06-capacity", scale)
        yield from self.keys("LCtrl+Tab", "F3", "LCtrl+L")
        assert view.state["find"]["index"] == 2
        yield from self.proof("07-train-82", scale)
        yield from self.deliver(3)
        assert view.state["finished"] and view.state["report"]["saved"]
        assert view.state["notebook"]["invoice"]["train"] == 82
        yield from self.proof("08-waybill", scale)
        yield from self.check_completed_walkthrough(view, view.demo_button)
        self.reference = False
        previous = view.state["session"]
        yield from self.chord("Enter")
        assert view.state["session"] != previous and not view.state["solved"]

    def exercise(self):
        self.focus_window()
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            self.reference = not self.production
            yield from self.os_layout("EN")
            yield from QA.chord(self, "LAlt+1")
            yield from self.until(lambda: self.mode == "home")
            yield from self.tab_to_card(self.home_cards["code"])
            yield from self.until(lambda: self.mode == "selection-catalog")
            yield from self.proof("00-catalog", scale)
            yield from self.tab_to_card(self.express_card)
            yield from self.until(lambda: self.mode == "selection-live")
            view = self.selection
            assert view.state["waitingForInput"] and not self.reference_title_handle.get_visible()
            yield from self.proof("00-start", scale)
            # UiScale rounds the inner allocation up to the nearest logical
            # pixel. Allow that rounding, but never a clipped status bar.
            ok, bounds = view.canvas.compute_bounds(self.window)
            assert ok and bounds.get_width() > 0 and bounds.get_height() > 0
            assert bounds.get_x() >= -1 and bounds.get_y() >= -1
            assert bounds.get_x() + bounds.get_width() <= self.window.get_width() + self.ui_scale.factor
            assert bounds.get_y() + bounds.get_height() <= self.window.get_height() + self.ui_scale.factor
            if self.reference:
                yield from self.walkthrough(view, scale)
            yield from self.keys("LCtrl+Enter", "Esc")
            assert view.state["paused"]
            yield from self.chord("Enter")
            assert not view.state["paused"] and view.state["solved"] == 1
            original = view.state["notebook"]["cells"][0]["output"]
            yield from self.keys("Esc", "Tab", "Enter", "LCtrl+Enter")
            prompt = view.state["notebook"]["cells"][0]["output"]
            assert original != prompt
            order = re.search(r"№(\d+)", prompt)[1]
            yield from self.search(1, order, 1)
            yield from self.keys("Esc", "LCtrl+L")
            yield from self.deliver(1)
            _, city, qty, shelf = view.state["clipboard"].split(",")
            yield from self.search(2, shelf, 3)
            yield from self.keys("LCtrl+L", "LCtrl+L", "LCtrl+L")
            yield from self.deliver(2)
            yield from self.search(3, city, 2)
            rows = view.state["files"][3]["text"].splitlines()
            first = next(line for line in rows if "," + city + "," in line)
            if int(first.split(",")[-1]) < int(qty):
                yield from self.chord("Enter")
            yield from self.chord("LCtrl+L")
            yield from self.deliver(3)
            assert view.state["finished"] and view.state["errors"] == 0
            assert view.state["notebook"]["invoice"]["order"] == int(order)
            yield from self.proof("09-random", scale)
            yield from self.chord("Esc")
            assert self.mode == "selection-catalog" and self.reference_title_handle.get_visible()
            assert self.call("lab-catalog")["selection"]["mission"]["best"]["accuracy"] == 100
            yield from QA.chord(self, "Esc")
            assert self.mode == "home"
            yield from QA.chord(self, "LAlt+2")
        print("PASS Night Express: keyboard, pause and new manifests at 100/125%.", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = DispatchWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
