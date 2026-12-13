"""Physical GTK notebook focus, editing, selections and replay against the real engine.

Run under an isolated Xvfb/profile. NOTEBOOK_SMALL=1 selects 960×600;
otherwise 1672×941. Both UI scales are exercised in each run.
"""
import os
import ctypes as C
import subprocess
from pathlib import Path

from test_selection_live_x11 import EditorWindow
from test_preview2_native import QA, ptr, x, xt
from test_field_assignments import guided
from gi.repository import GdkX11, Graphene


class NotebookWindow(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.getenv("NOTEBOOK_SMALL") else (1672, 941)

    def do_activate(self):
        QA.do_activate(self)

    def call(self, operation, **payload):
        if operation == "selection-start":
            payload.update(seed=13 if payload.get("id", "").startswith("field-") else 417, verifyClock=True)
        return super().call(operation, **payload)

    def notebook(self, view):
        scene = view.state.get("scene") or {}
        if scene:
            window = next(w for w in scene["windows"] if w.get("active"))
            return window["notebook"]
        return view.state["notebook"]

    def snap(self, name, scale):
        for _ in range(5):
            yield
        size = "small" if os.getenv("NOTEBOOK_SMALL") else "large"
        self.capture_widget_png(Path(os.environ["TOUCH_TYPING_QA_OUTPUT"]) / f"{name}-{size}-{scale}.png")

    def drag(self, widget, x1, y1, x2, y2):
        def root_point(px, py):
            ok, point = widget.compute_point(self.window, Graphene.Point().init(px, py))
            assert ok
            sx, sy = self.window.get_surface_transform()
            rx, ry, child = C.c_int(), C.c_int(), C.c_ulong()
            assert x.XTranslateCoordinates(ptr, GdkX11.X11Surface.get_xid(self.window.get_surface()),
                    x.XDefaultRootWindow(ptr), round(point.x-sx), round(point.y-sy),
                    C.byref(rx), C.byref(ry), C.byref(child))
            return rx.value, ry.value
        xt.XTestFakeMotionEvent.argtypes = [C.c_void_p,C.c_int,C.c_int,C.c_int,C.c_ulong]
        xt.XTestFakeButtonEvent.argtypes = [C.c_void_p,C.c_uint,C.c_int,C.c_ulong]
        a, b = root_point(x1,y1), root_point(x2,y2)
        xt.XTestFakeMotionEvent(ptr,-1,*a,0); x.XFlush(ptr)
        for _ in range(3): yield
        xt.XTestFakeButtonEvent(ptr,1,1,0); x.XFlush(ptr)
        for _ in range(3): yield
        xt.XTestFakeMotionEvent(ptr,-1,*b,0); x.XFlush(ptr)
        for _ in range(5): yield
        xt.XTestFakeButtonEvent(ptr,1,0,0); x.XFlush(ptr)
        for _ in range(8): yield

    def click_at(self, widget, px, py, count):
        ok, point = widget.compute_point(self.window, Graphene.Point().init(px, py))
        assert ok
        sx, sy = self.window.get_surface_transform()
        rx, ry, child = C.c_int(), C.c_int(), C.c_ulong()
        assert x.XTranslateCoordinates(ptr, GdkX11.X11Surface.get_xid(self.window.get_surface()),
                x.XDefaultRootWindow(ptr), round(point.x-sx), round(point.y-sy), C.byref(rx), C.byref(ry), C.byref(child))
        xt.XTestFakeMotionEvent(ptr,-1,rx.value,ry.value,0)
        for _ in range(count):
            xt.XTestFakeButtonEvent(ptr,1,1,0); xt.XTestFakeButtonEvent(ptr,1,0,0)
        x.XFlush(ptr)
        for _ in range(10): yield

    def exercise(self):
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            for mission in ("field-code-02", "field-code-04", "night-express"):
                self.navigate("home")
                self.open_reference_module("code")
                self.live_practice_seconds = 0
                self.navigate("selection-live", selection_id=mission)
                for _ in range(20): yield
                self.focus_window()
                view = self.selection
                nb = self.notebook(view)
                assert not nb["editing"] and nb["focus"] == "container"
                yield from self.snap(mission + "-container", scale)
                yield from self.chord("Enter")
                assert self.notebook(view)["editing"]
                original = self.notebook(view)["cells"][0]["source"]
                for letter in "ABCDE":
                    yield from self.chord(letter)
                nb = self.notebook(view)
                assert nb["cells"][0]["source"] != original and nb["caret"] == 5
                yield from self.snap(mission + "-edit", scale)
                yield from self.chord("LShift+Left")
                nb = self.notebook(view)
                assert nb["caret"] != nb["anchor"]
                yield from self.snap(mission + "-selection", scale)
                for _ in range(5): yield
                if mission.startswith("field-"):
                    widget = view.canvas.desktop
                    box = next(part[0] for part in widget._notebook_hits if part[1] == "edit" and part[3] == 0)
                    x1,y1 = box[0]+10, box[1]+8
                    x2,y2 = x1+35,y1
                else:
                    widget = view.canvas
                    box = next(part for part in widget.notebook_text_hits if part[4] == 0)
                    factor = widget.layout_scale(widget.get_width(), widget.get_height())
                    x1,y1 = (box[0]+23)*factor, (box[1]+12)*factor
                    x2,y2 = x1+35*factor,y1
                yield from self.drag(widget,x1,y1,x2,y2)
                nb = self.notebook(view)
                assert nb["editing"] and nb["caret"] != nb["anchor"], (mission,scale,nb["caret"],nb["anchor"])
                yield from self.snap(mission + "-drag", scale)
                before = nb
                yield from self.chord("LCtrl+Tab")
                yield from self.chord("LCtrl+Tab")
                assert self.notebook(view) == before, (mission,scale,"tab focus/selection")
                yield from self.chord("F7")
                assert view.demo_active
                yield from self.chord("F7")
                assert not view.demo_active and self.notebook(view) == before
                yield from self.chord("Esc")
                assert self.notebook(view)["editing"]
                yield from self.chord("Esc")
                assert not self.notebook(view)["editing"]
                yield from self.chord("LShift+Down")
                nb = self.notebook(view)
                assert nb["selectionEnd"] > nb["selectionStart"]
                yield from self.snap(mission + "-range", scale)
                yield from self.chord("End")
                print(mission, scale, "End event", self.last_event.get("keysym"), "selected", self.notebook(view)["selected"], flush=True)
                for _ in range(self.notebook(view)["count"]):
                    if self.notebook(view)["selected"] == self.notebook(view)["count"]-1: break
                    yield from self.chord("Down")
                nb = self.notebook(view)
                assert nb["selected"] == nb["count"]-1, (mission, nb["selected"],nb["count"])
                for _ in range(5): yield
                def scroll_position():
                    if mission.startswith("field-"):
                        return view.canvas.desktop._notebook_view.vertical
                    return view.notebook_scroll
                scroll = scroll_position()
                if mission.startswith("field-"):
                    maximum = view.canvas.desktop._notebook_view.max_vertical
                else:
                    maximum = view.notebook_max_scroll
                if maximum > 1:
                    assert scroll > 0, (mission,scale,scroll,maximum)
                yield from self.snap(mission + "-scroll", scale)
                yield from self.chord("F7")
                yield from self.chord("F7")
                for _ in range(5): yield
                assert scroll_position() == scroll, (mission,scale,scroll_position(),scroll)
                print(mission, scale, "editing/selection/replay/range/scroll PASS", flush=True)
                if mission.startswith("field-"):
                    self.navigate("home")
                    self.open_reference_module("code")
                    self.navigate("selection-live", selection_id=mission)
                    for _ in range(20): yield
                    self.focus_window()
                    view = self.selection
                    for _ in range(35):
                        state = view.state
                        if state.get("notebook") and state["notebook"]["editing"] and state["clipboard"]:
                            break
                        for stroke in guided(state):
                            if stroke.startswith("LAlt+TabTab"):
                                yield from self.physical("LAlt", True)
                                for _ in range(stroke.count("Tab")): yield from self.chord("Tab")
                                yield from self.physical("LAlt", False)
                            else:
                                yield from self.chord(stroke)
                    else:
                        raise AssertionError((mission,view.state["task"],view.state["hint"]))
                    yield from self.chord("LCtrl+V")
                    assert self.notebook(view)["cells"][0]["source"] == view.state["clipboard"]
                    if mission == "field-code-04":
                        yield from self.chord("LCtrl+Home")
                        yield from self.chord("LShift+Tab")
                    yield from self.chord("LCtrl+Enter")
                    assert view.state["solved"] >= (2 if mission == "field-code-04" else 1)
                    assert self.notebook(view)["cells"][0]["status"] == "success"
                    yield from self.snap(mission + "-transfer", scale)
                    print(mission, scale, "real clipboard transfer/run PASS", flush=True)
            self.navigate("home")
            self.open_reference_module("code")
            self.navigate("selection-live", selection_id="night-express")
            for _ in range(20): yield
            self.focus_window()
            view = self.selection
            target_id = self.notebook(view)["cells"][0]["id"]
            for stroke in ("C", "V", "LCtrl+Enter"):
                yield from self.chord(stroke)
            copied = self.notebook(view)
            assert copied["count"] == 8 and copied["cells"][1]["id"] != target_id
            assert copied["selected"] == 1 and view.state["solved"] == 0
            yield from self.snap("night-express-copy-negative", scale)
            yield from self.chord("LCtrl+Z")
            assert self.notebook(view)["count"] == 7
            if self.notebook(view)["selected"]:
                yield from self.chord("Home")
            yield from self.chord("Enter")
            yield from self.chord("A")
            yield from self.chord("LCtrl+Enter")
            nb = self.notebook(view)
            assert view.state["solved"] == 0 and nb["cells"][0]["failed"], (view.state["solved"], nb["cells"][0])
            yield from self.snap("night-express-negative", scale)
            yield from self.chord("LCtrl+Z")
            yield from self.chord("LCtrl+Enter")
            nb = self.notebook(view)
            assert view.state["solved"] == 1 and nb["cells"][0]["output"]
            generation = nb["kernel"]["generation"]
            original = view.state
            yield from self.chord("F7")
            assert view.demo_active
            frames = view.demo.steps
            csv = next(i for i, frame in enumerate(frames) if frame["state"].get("active") == 1)
            result = next(i for i, frame in enumerate(frames)
                          if len((frame["state"].get("notebook") or {}).get("cells") or []) > 1
                          and frame["state"]["notebook"]["cells"][1].get("output"))
            for name, index in (("source",csv),("result",result)):
                view.demo._clear_timers()
                view.demo.index = index-1
                view.demo._next()
                yield from self.snap("night-express-f7-" + name, scale)
            yield from self.chord("F7")
            assert not view.demo_active and view.state["notebook"] == original["notebook"]
            yield from self.chord("LShift+F10")
            for _ in range(5): yield
            assert view.canvas.notebook_menu
            yield from self.chord("Down")
            yield from self.chord("Down")
            yield from self.chord("Enter")
            nb = self.notebook(view)
            assert nb["kernel"]["generation"] == generation + 1 and nb["cells"][0]["stale"]
            assert not nb["editing"] and nb["focus"] == "container" and view.state["solved"] == 1
            yield from self.snap("night-express-restart", scale)
            yield from self.chord("LShift+F10")
            for _ in range(6): yield from self.chord("Down")
            yield from self.chord("Enter")
            assert self.notebook(view)["cells"][1]["kind"] == "markdown"
            yield from self.chord("Enter")
            for key in "ABC": yield from self.chord(key)
            yield from self.chord("Esc")
            assert not self.notebook(view)["editing"]
            yield from self.snap("night-express-markdown", scale)
            for _ in range(5): yield
            widget = view.canvas
            hit = next(part for part in widget.notebook_text_hits if part[4] == 1)
            factor = widget.layout_scale(widget.get_width(), widget.get_height())
            px, py = (hit[0]+30)*factor, (hit[1]+12)*factor
            yield from self.click_at(widget,px,py,1)
            assert not self.notebook(view)["editing"]
            yield from self.click_at(widget,px,py,2)
            assert self.notebook(view)["editing"]
            print("night-express", scale, "negative/undo/restart/focus/markdown PASS", flush=True)
        print("PASS notebook physical keyboard at both scales", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = NotebookWindow()
    result = app.run([])
    raise SystemExit(1 if app.smoke_failure else result)
