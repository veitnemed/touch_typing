"""Complete both shipments in the seven-cell dispatch with XTest and the real desktop engine."""
import os
import re
import subprocess

from test_selection_live_x11 import EditorWindow, QA
from test_night_express import RU_KEYS


class DispatchWindow(EditorWindow):
    def key_pressed(self, controller, keyval, code, modifiers):
        before = self.mode
        held = sorted(self.control_keycodes)
        handled = super().key_pressed(controller, keyval, code, modifiers)
        if code in (10, 11, 64) and before != "selection-live":
            print("DOWN", code, str(modifiers), before, "->", self.mode, "held", held, "handled", handled, flush=True)
        return handled

    def key_released(self, controller, keyval, code, modifiers):
        before = self.mode
        handled = super().key_released(controller, keyval, code, modifiers)
        if code in (10, 11, 64) and before != "selection-live":
            print("UP", code, str(modifiers), self.mode, "held", sorted(self.control_keycodes), flush=True)
        return handled

    reference = True
    production = os.getenv("EXPRESS_PRODUCTION") == "1"

    def __init__(self):
        super().__init__()
        self.demonstration_requests = 0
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
        if operation == "selection-demo":
            self.demonstration_requests += 1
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
        self.search_index = state["find"]["index"]
        yield from self.chord("Esc")

    def output_visible(self, view, cell_id, invoice=False):
        # Inspect the real rendered canvas coordinates, not only the engine state.
        for _ in range(6): yield
        geometry = view.canvas.notebook_geometry
        top, bottom = geometry["viewport"]
        cell_top, output_top, output_bottom = geometry["cells"][cell_id]
        if invoice:
            assert geometry["invoice"] == cell_id
        assert top <= output_top < output_bottom <= bottom, (cell_id, geometry)
        if output_bottom-cell_top <= bottom-top-12:
            assert cell_top >= top, (cell_id, geometry)

    def deliver(self, step):
        yield from self.keys("LCtrl+C", "LCtrl+Tab")
        state = self.selection.state
        assert state["active"] == 0
        nb = state["notebook"]
        target = next(i for i, cell in enumerate(nb["cells"]) if cell.get("id") == f"dispatch-{step}")
        if nb["editing"]:
            yield from self.chord("Esc")
            if self.selection.state["notebook"]["editing"]:
                yield from self.chord("Esc")
        for _ in range(8):
            selected = self.selection.state["notebook"]["selected"]
            if selected == target: break
            yield from self.chord("Down" if selected < target else "Up")
        assert self.selection.state["notebook"]["selected"] == target
        yield from self.keys("Enter", "LCtrl+Home", "Down", "Home", "LShift+End")
        for _ in range(6): yield
        geometry = self.selection.canvas.notebook_geometry
        cx, cy = geometry["caret"]
        assert geometry["viewport"][0] <= cy and cy + 19 <= geometry["viewport"][1], geometry
        assert geometry["text_viewport"][0] <= cx <= geometry["text_viewport"][1], geometry
        yield from self.chord("LCtrl+V")
        state = self.selection.state
        assert state["notebook"]["selected"] == target
        assert state["clipboard"].strip() in state["notebook"]["cells"][target]["source"]
        yield from self.chord("RCtrl+Enter")
        nb = self.selection.state["notebook"]
        item = nb["cells"][target]
        if item.get("output") or nb.get("invoiceCellId") == item.get("id"):
            yield from self.output_visible(self.selection, item["id"], bool(nb.get("invoice")))

    def second_shipment(self, view, scale):
        assert view.state["solved"] == 4 and not view.state["finished"]
        notebook = view.state["notebook"]
        assert notebook["invoice"] is None
        first = notebook["cells"][:4]
        order = re.search(r"заказ №(\d+)", first[3]["output"])[1]
        yield from self.proof("07b-second-order", scale)
        yield from self.search(1, order, 1)
        yield from self.chord("LCtrl+L")
        yield from self.deliver(4)
        _, city, qty, shelf = view.state["clipboard"].strip().split(",")
        rows = view.state["files"][2]["text"].splitlines()
        count = sum(row.startswith(shelf + ",") for row in rows)
        assert count in (2, 4)
        yield from self.search(2, shelf, count)
        yield from self.keys(*(["LCtrl+L"] * count))
        yield from self.deliver(5)
        yield from self.search(3, city, 2)
        services = [line for line in view.state["files"][3]["text"].splitlines() if "," + city + "," in line]
        if int(services[self.search_index - 1].split(",")[-1]) < int(qty):
            yield from self.chord("F3")
        yield from self.chord("LCtrl+L")
        yield from self.deliver(6)
        assert view.state["notebook"]["cells"][:4] == first
        assert view.state["notebook"]["invoice"]["order"] == int(order)
        assert view.state["notebook"]["firstQuantityLabel"] in {"посылка", "посылки", "посылок"}
        assert view.state["notebook"]["quantityLabel"] in {"посылка", "посылки", "посылок"}

    def check_optional_help(self, view):
        start = view.state
        requests = self.demonstration_requests
        assert not start["hint"] and not view.demo_active
        yield from self.chord("F1")
        assert "Ctrl+Enter" in view.state["hint"] and not view.demo_active
        assert self.demonstration_requests == requests
        yield from self.chord("F1")
        assert not view.state["hint"]

        yield from self.chord("F7")
        assert self.demonstration_requests == requests + 1 and view.demo_active
        assert view.demo.steps[0]["state"]["session"] != start["session"]
        yield from self.chord("F7")
        assert not view.demo_active and self.demonstration_requests == requests + 1
        for field in ("active", "solved", "task", "files", "hint", "seconds", "notebook", "errors"):
            assert view.state[field] == start[field], field

    def walkthrough(self, view, scale):
        # Keep a real extra cell after the final dispatch. The invoice must
        # follow its stable cell ID rather than the final position in the list.
        yield from self.keys("End", "B")
        if scale == 125:
            # Move the added cell above the final dispatch, shifting its index.
            yield from self.chord("LAlt+Up")
        yield from self.chord("Home")
        nb = view.state["notebook"]
        assert len(nb["cells"]) == 8
        assert nb["cells"][7 if scale == 125 else 6]["id"] == "dispatch-6"
        yield from self.chord("LCtrl+Enter")
        assert view.state["solved"] == 1
        yield from self.output_visible(view, "dispatch-0")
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
        assert view.state["solved"] == 3, (view.state["clipboard"], view.state["notebook"]["cells"][2])
        yield from self.proof("04-cargo", scale)
        yield from self.search(3, "Чикаго", 2)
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
        yield from self.second_shipment(view, scale)
        assert view.state["finished"] and view.state["report"]["saved"]
        assert view.state["notebook"]["invoice"]["firstTrain"] == 82
        assert view.state["notebook"]["invoice"]["train"] == 92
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
            if self.live_practice_seconds:
                yield from self.tab_to_card(self.live_duration_controls["one"])
                yield from self.until(lambda: self.live_practice_seconds == 0)
            requests = self.demonstration_requests
            yield from self.tab_to_card(self.express_card)
            yield from self.until(lambda: self.mode == "selection-live")
            view = self.selection
            assert view.state["waitingForInput"] and not self.reference_title_handle.get_visible()
            yield from self.proof("00-start", scale)
            self.check_editor_status(view.night_demo_overlay, view.canvas, view.night_instruction, view.night_pause, scale)
            assert self.demonstration_requests == requests and not view.demo_active
            yield from self.check_optional_help(view)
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
            yield from self.keys("LCtrl+L")
            yield from self.deliver(1)
            _, city, qty, shelf = view.state["clipboard"].strip().split(",")
            yield from self.search(2, shelf, 3)
            yield from self.keys("LCtrl+L", "LCtrl+L", "LCtrl+L")
            yield from self.deliver(2)
            yield from self.search(3, city, 2)
            rows = view.state["files"][3]["text"].splitlines()
            first = next(line for line in rows if "," + city + "," in line)
            if int(first.split(",")[-1]) < int(qty):
                yield from self.chord("F3")
            yield from self.chord("LCtrl+L")
            yield from self.deliver(3)
            yield from self.second_shipment(view, scale)
            assert view.state["finished"] and view.state["errors"] == 0
            assert view.state["notebook"]["invoice"]["firstOrder"] == int(order)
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
