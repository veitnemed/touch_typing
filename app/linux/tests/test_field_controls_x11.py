"""Exercise file, browser and desktop controls with X11 events in a throwaway profile."""
import ctypes as C
import os
import subprocess

from test_field_live_x11 import FieldWindow
from test_field_assignments import labels
from test_preview2_native import QA, ptr, x, xt
from gi.repository import GdkX11, Graphene
from lab_view import DesktopView


class ControlWindow(FieldWindow):
    @property
    def mission_window(self):
        return next(w for w in self.selection.state["scene"]["windows"] if w["active"])

    @property
    def field_page(self):
        return self.mission_window["fieldPage"]

    def hit(self, label, path=None, horizontal=.5, button=1, cell=None):
        """Use the coordinates registered by the real widget, not a model command."""
        surface = self.selection.canvas.desktop
        for _ in range(5):
            yield
        hit = next((h for h in reversed(surface._notebook_hits) if h[1] == label
                    and (path is None or h[-1] == path) and (cell is None or h[3] == cell)), None)
        assert hit, ("missing target", label, path, sorted(set(h[1] for h in surface._notebook_hits)))
        (bx, by, bw, bh) = hit[0]
        ok, point = surface.compute_point(self.window, Graphene.Point().init(bx+bw*horizontal, by+bh*.5))
        assert ok
        xid = GdkX11.X11Surface.get_xid(self.window.get_surface())
        rx, ry, child = C.c_int(), C.c_int(), C.c_ulong()
        # Widget coordinates exclude the client-side window border.
        sx, sy = self.window.get_surface_transform()
        scale = self.window.get_surface().get_scale_factor()
        assert x.XTranslateCoordinates(ptr, xid, x.XDefaultRootWindow(ptr),
                                       round((point.x+sx)*scale), round((point.y+sy)*scale),
                                       C.byref(rx), C.byref(ry), C.byref(child))
        assert xt.XTestFakeMotionEvent(ptr, -1, rx.value, ry.value, 0)
        x.XSync(ptr, False)
        for _ in range(3):
            yield
        assert xt.XTestFakeButtonEvent(ptr, button, 1, 0)
        assert xt.XTestFakeButtonEvent(ptr, button, 0, 0)
        x.XSync(ptr, False)
        for _ in range(8):
            yield

    def files_test(self, scale, windows):
        view = self.selection
        hit = "explorer:manager-"
        assert isinstance(view.canvas.desktop, DesktopView)
        assert self.mission_window["app"] == "files"
        if not windows:
            yield from self.hit(hit+"menu", "folder")
            assert self.field_page["fileMenu"]["kind"] == "folder"
            yield from self.proof("files-folder-menu", scale)
            yield from self.hit(hit+"option", "0")
            assert view.state["field"] == "folder"
            assert view.state["waitingForInput"]
            yield from self.proof("files-new-folder", scale)
            yield from self.hit(hit+"name-cancel")
            assert not view.state["field"] and not view.state["paused"]
            yield from self.hit(hit+"tab", "1")
            assert view.state["active"] == 1
        else:
            yield from self.chord("LCtrl+LShift+N")
            assert self.mission_window["focus"] == "file-name"
            yield from self.proof("explorer-new-folder", scale)
            yield from self.sequence("Esc", "LAlt+Tab")
            assert view.state["active"] == 1
        original_folder = self.mission_window["folder"]
        yield from self.hit(hit+"breadcrumb", "/home/student")
        assert self.mission_window["folder"] == "/home/student"
        yield from self.proof("explorer-parent" if windows else "files-parent", scale)
        yield from self.sequence("LAlt+Left")
        assert self.mission_window["folder"] == original_folder
        entry = self.mission_window["entries"][2]
        yield from self.hit(hit+"select", entry["path"])
        assert self.mission_window["item"] == 2, self.mission_window["item"]
        surface_name = "explorer" if windows else "files"
        yield from self.hit(hit+"select", entry["path"], button=3)
        menu = self.field_page["fileMenu"]
        assert menu and menu["kind"] == ("win-context" if windows else "context"), menu
        yield from self.proof(surface_name+"-context", scale)
        hits = view.canvas.desktop._notebook_hits
        x0, y0, width, height = next(h[0] for h in hits if h[1] == hit+"select" and h[-1] == entry["path"])
        options = [h[0] for h in hits if h[1] == hit+"option"]
        assert options
        for left, top, _, span in options:
            if top < y0 + height and y0 < top + span:
                assert left >= x0 + min(142, width * .33), (entry, (x0, y0, width, height), options)

        yield from self.chord("End")
        yield from self.hit(hit+"option", str(len(menu["rows"])-1))
        properties = self.field_page["properties"]
        assert properties and properties["name"] == entry["title"], properties
        assert not self.field_page["fileMenu"] and not view.state["paused"]
        yield from self.proof(surface_name+"-properties", scale)
        if not windows:
            yield from self.hit(hit+"property-star")
            assert self.field_page["properties"]["starred"]
            yield from self.hit(hit+"property-star")
            assert not self.field_page["properties"]["starred"]
        yield from self.hit(hit+"dismiss")
        assert not self.field_page["properties"]
        yield from self.chord("LShift+F10")
        assert self.field_page["fileMenu"], view.state["field"]
        yield from self.sequence("Esc", "LShift+Down", "LShift+Down", "LAlt+Enter")
        assert self.field_page["properties"]["count"] == 3
        yield from self.proof(surface_name+"-many-properties", scale)
        yield from self.chord("Esc")
        assert not view.state["paused"]
        assert self.field_page["selected"] == [2,3,4], self.field_page["selected"]
        yield from self.proof("explorer-selection" if windows else "files-selection", scale)
        yield from self.chord("LCtrl+L")
        assert self.mission_window["focus"] == "file-address"
        yield from self.proof("explorer-path" if windows else "files-path", scale)
        if windows:
            yield from self.chord("Esc")
        else:
            yield from self.hit(hit+"address-cancel")
            assert not view.state["field"]
        paths = [item["path"] for item in self.mission_window["entries"]]
        yield from self.hit(hit+"search")
        # A one-letter query can also match a supporting file or its extension.
        yield from self.sequence(*labels("jxz"))
        assert view.state["input"] == "jxz" and not self.mission_window["entries"]
        yield from self.proof("explorer-search" if windows else "files-search", scale)
        if not windows:
            yield from self.hit(hit+"search-clear")
            assert [item["path"] for item in self.mission_window["entries"]] == paths
        yield from self.sequence("LCtrl+A", *labels(entry["title"]), "Down", "Down")
        assert self.mission_window["focus"] == "file-results"
        assert [e["path"] for e in self.mission_window["entries"]] == [entry["path"]]
        yield from self.proof("explorer-results" if windows else "files-results", scale)
        yield from self.hit(hit+"select", entry["path"])
        assert self.mission_window["focus"] == "file-results"
        yield from self.chord("LCtrl+C")
        assert view.state["clipboard"] == entry["title"]
        yield from self.sequence("Esc", "LShift+Down", "LShift+Down")
        assert self.field_page["selected"] == [2,3,4]
        yield from self.hit(hit+"sort", "name")
        assert self.field_page["descending"]
        yield from self.hit(hit+"sort", "name")
        assert not self.field_page["descending"]
        if windows:
            yield from self.hit(hit+"menu", "win-home")
            assert self.field_page["fileMenu"]["kind"] == "win-home"
            yield from self.proof("explorer-home", scale)
            yield from self.chord("End")
            assert self.field_page["fileMenu"]["index"] == 10
            previous = set(self.field_page["selected"])
            yield from self.hit(hit+"option", "10")
            assert set(self.field_page["selected"]) == set(range(len(self.mission_window["entries"]))) - previous
            yield from self.hit(hit+"menu", "win-view")
            yield from self.proof("explorer-view", scale)
            yield from self.hit(hit+"option", "0")
            assert not self.field_page["navigation"]
            yield from self.hit(hit+"menu", "win-file")
            yield from self.proof("explorer-file-menu", scale)
            yield from self.sequence("Left", "Enter")
            assert self.field_page["navigation"]
            yield from self.hit("explorer:desktop-show-desktop")
            assert view.state["scene"]["showDesktop"]
            yield from self.hit("explorer:desktop-show-desktop")
            assert not view.state["scene"]["showDesktop"]
            bar = "explorer:desktop-"
            yield from self.hit(bar+"start")
            assert view.state["scene"]["desktopOverlay"] == "start"
            yield from self.proof("explorer-start", scale)
            yield from self.hit(bar+"dismiss", horizontal=.92)
            assert not view.state["scene"]["desktopOverlay"]
            yield from self.hit(bar+"search")
            yield from self.sequence("E", "X", "P")
            assert view.state["scene"]["startApps"] == ["files"]
            yield from self.proof("explorer-system-search", scale)
            yield from self.hit(bar+"launch", "files")
            assert not view.state["scene"]["desktopOverlay"]
            yield from self.hit(bar+"task-view")
            assert view.state["scene"]["desktopOverlay"] == "task-view"
            target = view.state["scene"]["desktopOverlayWindows"][-1]
            yield from self.proof("explorer-task-view", scale)
            yield from self.hit(bar+"choose", target)
            assert self.mission_window["id"] == target
            yield from self.chord("LSuper+Left")
            assert view.state["scene"]["desktopOverlay"] == "snap"
            yield from self.proof("explorer-snap", scale)
            yield from self.hit(bar+"choose", view.state["scene"]["desktopOverlayWindows"][0])
            assert not view.state["scene"]["desktopOverlay"]
            yield from self.proof("explorer-pair", scale)
            yield from self.sequence("F10", "End")
            yield from self.proof("explorer-narrow-ribbon", scale)
            assert self.field_page["fileMenu"]["index"] >= 0
            yield from self.sequence("Esc", "LSuper+D")
            assert view.state["scene"]["showDesktop"]
            yield from self.proof("explorer-desktop", scale)
            yield from self.sequence("LSuper+D", "LSuper+Up")
            assert self.mission_window["state"] == "maximized"
        else:
            yield from self.chord("Home")
            top = self.mission_window["entries"][0]
            yield from self.hit(hit+"star", top["path"])
            assert top["path"] in self.field_page["starred"]
            yield from self.hit(hit+"menu", "view")
            assert self.field_page["fileMenu"]["kind"] == "view"
            yield from self.proof("files-view-menu", scale)
            yield from self.hit(hit+"zoom", "+1")
            assert self.field_page["zoom"] == 1
            yield from self.sequence("Esc", "LCtrl+0", "LCtrl+2")
            yield from self.proof("files-grid", scale)
            n = view.canvas.desktop.field_grid_columns
            assert n > 1 and self.field_page["grid"]
            yield from self.chord("Down")
            assert self.mission_window["item"] == min(n, len(paths) - 1), (n, len(paths), self.mission_window["item"])
            yield from self.hit(hit+"view")
            assert not self.field_page["grid"]
            yield from self.chord("F10")
            assert self.field_page["fileMenu"]["kind"] == "folder"
            yield from self.chord("Esc")
            assert self.field_page["fileToolbar"] == "location"
            yield from self.hit(hit+"menu", "main")
            assert self.field_page["fileMenu"]["kind"] == "main"
            yield from self.proof("files-main-menu", scale)
            yield from self.sequence("Esc", "LCtrl+T")
            assert len(self.field_page["tabs"]) == 4 and not view.state["field"]
            yield from self.chord("LCtrl+L")
            assert self.mission_window["focus"] == "file-address"
            yield from self.chord("Esc")
            assert not view.state["field"]
            yield from self.chord("LCtrl+W")
            assert len(self.field_page["tabs"]) == 3
            yield from self.chord("LSuper")
            assert view.state["scene"]["overview"]
            yield from self.proof("files-overview", scale)
            yield from self.chord("Esc")
        assert view.state["solved"] == 0 and not view.state["paused"]

    def browser_test(self, scale):
        view = self.selection
        assert self.field_page["role"] == "review"
        yield from self.sequence("LCtrl+2", "Down", "Enter")
        assert self.field_page["role"] == "detail"
        link = self.mission_window["url"]
        yield from self.hit("field-page:link", cell=0)
        assert self.field_page["role"] == "list"
        yield from self.chord("LCtrl+LShift+A")
        assert self.mission_window["tabSearch"]
        yield from self.proof("browser-search-tabs", scale)
        yield from self.sequence("Esc", "LCtrl+H")
        assert self.mission_window["url"] == "chrome://history"
        yield from self.proof("browser-history", scale)
        slot = next(i for i, item in enumerate(self.mission_window["entries"]) if item["path"] == link)
        identity = self.mission_window["tabs"][-1]["id"]
        yield from self.sequence(*(["Tab"] * 4), *(["Down"] * slot), "Enter")
        assert self.mission_window["url"] == link and self.field_page["role"] == "detail"
        assert self.mission_window["tabs"][-1]["id"] == identity
        yield from self.chord("LAlt+Left")
        assert self.mission_window["url"] == "chrome://history" and self.mission_window["canGoForward"]
        yield from self.sequence("LCtrl+W", "LCtrl+T")
        identity = self.mission_window["tabs"][-1]["id"]
        tab_count = len(self.mission_window["tabs"])
        yield from self.sequence(*labels("airtime.test"), "Enter")
        assert self.mission_window["url"] == "https://airtime.test"
        assert self.mission_window["tabs"][-1]["id"] == identity and len(self.mission_window["tabs"]) == tab_count
        yield from self.proof("browser-same-site", scale)
        yield from self.sequence("LCtrl+W", "LAlt+F")
        assert self.mission_window["chromeMenu"]
        yield from self.proof("browser-menu", scale)
        yield from self.chord("Esc")
        assert not view.state["paused"]

    def terminal_test(self, scale, windows):
        view = self.selection
        prefix = "powershell" if windows else "bash"

        def controls():
            return view.state["scene"]["terminalWindow"]

        assert self.mission_window["app"] == "terminal"
        yield from self.sequence("P", "W", "D", "Enter", "F10")
        assert controls()["menu"] and not view.state["paused"]
        yield from self.proof(prefix+"-menu", scale)
        zoom_row = next(i for i, row in enumerate(controls()["rows"]) if row["shortcut"] == "Ctrl++")
        for _ in range(len(controls()["rows"])):
            if controls()["index"] == zoom_row:
                break
            yield from self.chord("Down")
        assert controls()["index"] == zoom_row
        yield from self.hit("shell:option", str(zoom_row))
        assert controls()["zoom"] == 1 and not controls()["menu"]
        assert not controls()["maximized"]
        yield from self.proof(prefix+"-window", scale)
        yield from self.hit("shell:maximize")
        assert controls()["maximized"]
        yield from self.hit("shell:menu")
        assert controls()["menu"]
        yield from self.sequence("Esc", "LCtrl+0")
        assert controls()["zoom"] == 0 and not view.state["paused"]
        yield from self.hit("shell:maximize")
        assert not controls()["maximized"]

    def popup_test(self, scale, module, desktop):
        view = self.selection
        if module == "code":
            yield from self.sequence("LAlt+2", "LCtrl+Home", "LShift+Right", "LShift+Right")
            assert self.mission_window["bodyCursor"] == 2
            assert self.mission_window["bodyAnchor"] == 0
            yield from self.physical("LCtrl", True)
            try:
                yield from self.chord("Tab")
                assert view.state["preview"] == 1
                yield from self.proof("vscode-switcher-"+desktop, scale)
            finally:
                yield from self.physical("LCtrl", False)
            assert view.state["active"] == 0
            yield from self.chord("LCtrl+Tab")
            assert self.mission_window["bodyCursor"] == 2
            return
        if module == "chrome":
            yield from self.sequence("LCtrl+LShift+T", "Home", "Enter", "LCtrl+D")
            assert self.field_page["confirmation"]["kind"] == "bookmark"
            yield from self.proof("browser-bookmark-"+desktop, scale)
            yield from self.hit("confirmation:cancel")
            assert not view.state["field"] and not view.state["bookmarked"]
            return
        name = view.state["task"].rstrip(".").split()[-1]
        yield from self.file_page(2)
        yield from self.sequence("LCtrl+F", *labels(name), "Esc", "Delete")
        assert self.field_page["confirmation"]["kind"] == "delete"
        assert self.field_page["confirmation"]["name"] == name
        yield from self.proof(module+"-trash", scale)
        yield from self.chord("Tab")
        assert self.field_page["confirmation"]["cancel"]
        yield from self.chord("Enter")
        assert not view.state["field"] and view.state["solved"] == 0
        yield from self.chord("Delete")
        yield from self.hit("confirmation:accept")
        assert view.state["solved"] == 1 and not view.state["paused"]
        yield from self.chord("LCtrl+Z")
        assert view.state["solved"] == 2

    def exercise(self):
        self.focus_window()
        for desktop in ("ubuntu", "windows"):
            for scale in (100, 125):
                if os.getenv("FIELD_DESKTOP", desktop) != desktop:
                    continue
                self.desktop_theme(os.getenv("FIELD_SAGE") == "1" or scale == 125)
                self.ui_scale.set_percent(scale)
                yield from self.os_layout("EN")
                yield from QA.chord(self, "LAlt+1")
                yield from self.until(lambda: self.mode == "home")
                yield from self.activate(self.live_os_choices[desktop])
                yield from self.until(lambda: self.lab_desktop_profile() == desktop and desktop in self.home_cards)
                for module, number in ((desktop, 1), ("chrome", 1), ("terminal", 1),
                                       (desktop, 6), ("chrome", 6), ("code", 2)):
                    print("Checking controls", desktop, module, number, scale, flush=True)
                    yield from self.tab_to_card(self.home_cards[module])
                    yield from self.until(lambda: self.mode == "selection-catalog")
                    if module == "terminal" and "field-terminal-01" not in self.selection_training_cards:
                        yield from self.activate(self.terminal_course_choices["practice"])
                        yield from self.until(lambda: "field-terminal-01" in self.selection_training_cards)
                    yield from self.tab_to_card(self.selection_training_cards[f"field-{module}-{number:02}"])
                    yield from self.until(lambda: self.mode == "selection-live")
                    yield from self.until(lambda: self.selection.canvas.desktop.get_mapped())
                    assert not self.selection.demo_active
                    yield from self.chord("F7")
                    yield from self.until(lambda: self.selection.demo_active)
                    # The optional demonstration owns a separate scene.
                    yield from self.activate(self.selection.demo.skip_button)
                    yield from self.until(lambda: not self.selection.demo_active)
                    if number != 1:
                        yield from self.popup_test(scale, module, desktop)
                    elif module == desktop:
                        yield from self.files_test(scale, desktop == "windows")
                    elif module == "chrome":
                        yield from self.browser_test(scale)
                    else:
                        yield from self.terminal_test(scale, desktop == "windows")
                    yield from self.sequence("Esc", "Left")
                    yield from QA.chord(self, "Enter")
                    yield from self.until(lambda: self.mode == "selection-catalog")
                    yield from QA.chord(self, "Esc")
                    yield from self.until(lambda: self.mode == "home")
                yield from QA.chord(self, "LAlt+2")
        print("PASS Live original windows, keyboard, native pointer hotspots and overlays", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = ControlWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
