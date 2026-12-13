"""Chrome-history keyboard and pointer focus with the real Live engine.

Use a disposable Xvfb/profile. HISTORY_SMALL=1 tests 960×600; the default
window is 1672×941. Each run exercises both UI scales.
"""
import ctypes as C
import os
import subprocess
from pathlib import Path

import gi
gi.require_version("Graphene", "1.0")
from gi.repository import GdkX11, Graphene
from test_preview2_native import QA, ptr, x, xt
from test_selection_live_x11 import EditorWindow


class HistoryWindow(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.getenv("HISTORY_SMALL") else (1672, 941)

    def do_activate(self):
        QA.do_activate(self)

    def call(self, operation, **payload):
        if operation == "selection-start":
            payload.update(seed=13, verifyClock=True)
        return super().call(operation, **payload)

    @staticmethod
    def active(view):
        return next(w for w in view.state["scene"]["windows"] if w.get("active"))

    def snap(self, name, scale):
        for _ in range(5): yield
        size = "small" if os.getenv("HISTORY_SMALL") else "large"
        self.capture_widget_png(Path(os.environ["TOUCH_TYPING_QA_OUTPUT"]) / f"history-{name}-{size}-{scale}.png")

    def click_history(self, view, action, path=None):
        for _ in range(5): yield
        widget = view.canvas.desktop
        targets = [part for part in widget._notebook_hits
                   if part[1] == "browser-history:" + action and (path is None or part[6] == path)]
        assert targets, (action, path, [(part[1], part[6]) for part in widget._notebook_hits])
        bx, by, bw, bh = targets[-1][0]
        ok, point = widget.compute_point(self.window, Graphene.Point().init(bx+bw/2, by+bh/2))
        assert ok
        sx, sy = self.window.get_surface_transform()
        rx, ry, child = C.c_int(), C.c_int(), C.c_ulong()
        assert x.XTranslateCoordinates(ptr, GdkX11.X11Surface.get_xid(self.window.get_surface()),
                    x.XDefaultRootWindow(ptr), round(point.x-sx), round(point.y-sy),
                    C.byref(rx), C.byref(ry), C.byref(child))
        xt.XTestFakeMotionEvent.argtypes = [C.c_void_p,C.c_int,C.c_int,C.c_int,C.c_ulong]
        xt.XTestFakeButtonEvent.argtypes = [C.c_void_p,C.c_uint,C.c_int,C.c_ulong]
        xt.XTestFakeMotionEvent(ptr,-1,rx.value,ry.value,0)
        xt.XTestFakeButtonEvent(ptr,1,1,0); xt.XTestFakeButtonEvent(ptr,1,0,0)
        x.XFlush(ptr)
        for _ in range(8): yield

    def exercise(self):
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            self.navigate("home"); self.open_reference_module("chrome"); self.live_practice_seconds = 0
            self.navigate("selection-live", selection_id="field-chrome-01")
            if os.getenv("HISTORY_LIGHT"):
                self.window.add_css_class("reference-light")
            for _ in range(20): yield
            self.focus_window(); view = self.selection
            yield from self.chord("LCtrl+2")
            yield from self.chord("Enter")
            visited = self.active(view)["url"]
            assert "airtime.test/" in visited, visited
            yield from self.chord("LCtrl+H")
            history = self.active(view)
            assert history["url"] == "chrome://history" and history["historyFocus"] == "search", history
            for key in "AIRTIME": yield from self.chord(key)
            history = self.active(view)
            assert history["historySearch"] == "airtime" and history["entries"], history
            yield from self.snap("search", scale)
            for focus in ("clear", "side", "date", "check", "link", "menu"):
                yield from self.chord("Tab")
                history = self.active(view)
                assert history["historyFocus"] == focus, (focus, history)
                if focus in ("check", "link", "menu"):
                    assert 0 <= history["item"] < len(history["entries"]), history
                else:
                    assert history["item"] == -1, history
                if focus == "check":
                    selected_path = history["entries"][history["item"]]["path"]
                    yield from self.chord("Space")
                    assert selected_path in self.active(view)["historyChecked"]
                    yield from self.snap("checked", scale)
                    yield from self.chord("Space")
                    assert selected_path not in self.active(view)["historyChecked"]
                yield from self.snap(focus, scale)
            item = history["item"]
            path = history["entries"][item]["path"]
            yield from self.chord("Enter")
            assert self.active(view)["historyOptions"]
            yield from self.snap("options", scale)
            yield from self.chord("Esc")
            assert not self.active(view)["historyOptions"] and self.active(view)["historyFocus"] == "menu"
            assert not view.state["paused"]
            yield from self.chord("Enter")
            assert self.active(view)["historyOptions"]
            yield from self.click_history(view, "more", path)
            assert not self.active(view)["historyOptions"]
            # Re-enter the search, then exercise the separate pointer targets.
            yield from self.click_history(view, "search")
            assert self.active(view)["historyFocus"] == "search"
            if self.active(view).get("historySearch"):
                yield from self.click_history(view, "clear")
                assert not self.active(view)["historySearch"]
            for key in "AIRTIME": yield from self.chord(key)
            history = self.active(view)
            path = history["entries"][0]["path"]
            for action in ("side", "date"):
                yield from self.click_history(view, action)
                assert self.active(view)["historyFocus"] == action
            yield from self.click_history(view, "menu", path)
            assert self.active(view)["historyFocus"] == "menu" and self.active(view)["historyOptions"]
            yield from self.click_history(view, "more", path)
            assert not self.active(view)["historyOptions"]
            yield from self.click_history(view, "check", path)
            assert path in self.active(view)["historyChecked"]
            yield from self.click_history(view, "check", path)
            assert path not in self.active(view)["historyChecked"]
            yield from self.click_history(view, "entry", path)
            assert self.active(view)["url"] == path
            yield from self.chord("LAlt+Left")
            assert self.active(view)["url"] == "chrome://history"
            yield from self.snap("return", scale)
            yield from self.click_history(view, "search")
            for _ in range(5): yield from self.chord("Tab")
            history = self.active(view)
            assert history["historyFocus"] == "link", history
            keyboard_path = history["entries"][history["item"]]["path"]
            yield from self.chord("Enter")
            assert self.active(view)["url"] == keyboard_path
            yield from self.chord("LAlt+Left")
            assert self.active(view)["url"] == "chrome://history"
            yield from self.click_history(view, "search")
            yield from self.chord("LCtrl+A")
            for key in "ZZZX": yield from self.chord(key)
            assert not self.active(view)["entries"]
            yield from self.snap("empty", scale)
            for focus in ("clear", "side", "date", "search"):
                yield from self.chord("Tab")
                assert self.active(view)["historyFocus"] == focus
            yield from self.chord("LShift+Tab")
            assert self.active(view)["historyFocus"] == "date"
            print("PASS history", scale, "keyboard, pointer, empty, options and return", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = HistoryWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
