"""Use an actual GTK lesson to search, inspect, and open a tab in the existing project."""
import gi
gi.require_version("Gtk", "4.0")

from test_journey_native import JourneyWindow
from test_notebook_workbench_native import WorkbenchWindow
from test_typing_cycles_native import out
from test_typing_mixed_native import NativeMixed


class EditorListsWindow(JourneyWindow):
    def exercise(self):
        self.focus_window()
        yield from NativeMixed.os_layout("EN")
        lab = self.starter("code", "code-go-definition")
        for _ in range(50):
            if lab.active and not lab.state["paused"]:
                break
            yield

        def active():
            return next(w for w in lab.state["scene"]["windows"] if w["active"])

        yield from self.chord("Ctrl+P")
        for key in ("E", "D", "T", "Space"):
            yield from self.chord(key)
        w = active()
        entries = w["entries"]
        assert w["focus"] == "quick-open" and len(entries) >= 5, (w["focus"], entries)
        assert all(e["kind"] == "editor" and e["detail"] for e in entries)
        assert {e["path"] for e in entries} == {t["id"] for t in w["tabs"]}
        yield from self.chord("Down")
        self.capture_widget_png(out / "open-project-tabs.png")
        selected = active()["entries"][active()["optionIndex"]]
        yield from WorkbenchWindow.pointer(self, "picker:select", cell=1)
        yield from self.chord("Enter")
        assert active()["focus"] == "body" and active()["tabs"][active()["activeTab"]]["id"] == selected["path"]
        assert active()["url"].endswith(selected["detail"])
        print("PASS five real project tabs, keyboard filtering, selection and exact file navigation.", flush=True)
        yield from self.chord("Ctrl+Shift+P")
        yield from self.typed({"id": "palette-choose", "text": "Create New Terminal"})
        w = active()
        assert w["panel"] and len(w["terminalTabs"]) == 1
        first = w["activeTerminalId"]
        yield from WorkbenchWindow.pointer(self, "shell:new")
        second = active()["activeTerminalId"]
        assert second != first and len(active()["terminalTabs"]) == 2
        yield from WorkbenchWindow.pointer(self, "shell:select", path=first)
        assert active()["activeTerminalId"] == first
        yield from WorkbenchWindow.pointer(self, "shell:kill", path=second)
        assert active()["activeTerminalId"] == first and len(active()["terminalTabs"]) == 1
        yield from WorkbenchWindow.pointer(self, "shell:kill", path=first)
        assert not active()["panel"] and active()["terminalTabs"] == [] and active()["terminalNotice"]
        print("PASS real X11 pointer creation, activation, named deletion and last-session close.", flush=True)

        solved = lab.state["solved"]
        w = active()
        slot = w["activeTab"]
        url, original = w["url"], w["body"]
        yield from self.chord("X")
        assert active()["tabs"][slot]["modified"]
        yield from WorkbenchWindow.pointer(self, "editor:close", cell=slot)
        dialog = active()["editorClose"]
        assert dialog == {"title": w["tabs"][slot]["title"], "selected": 0}
        yield from self.chord("Tab")
        assert active()["editorClose"]["selected"] == 1
        self.capture_widget_png(out / "editor-dirty-close.png")
        yield from self.chord("Esc")
        assert not lab.state["paused"] and not active()["editorClose"] and active()["tabs"][slot]["modified"]
        yield from WorkbenchWindow.pointer(self, "editor:close", cell=slot)
        yield from WorkbenchWindow.pointer(self, "editor:close-choice", cell=1)
        assert all(tab["url"] != url for tab in active()["tabs"])
        assert next(f["content"] for f in lab.state["scene"]["terminal"]["files"] if f["path"] == url) == original

        yield from WorkbenchWindow.pointer(self, "editor:search")
        for key in ("D", "E", "F"):
            yield from self.chord(key)
        assert active()["input"] == "def" and len(active()["searchResults"]) >= 2
        self.capture_widget_png(out / "editor-project-search.png")
        self.toggle_reference_theme()
        for _ in range(10):
            yield
        self.capture_widget_png(out / "editor-project-search-light.png")
        original_path = active()["searchResults"][0].split(":", 1)[0]
        yield from WorkbenchWindow.pointer(self, "editor:search-result", cell=0)
        assert active()["focus"] == "body" and active()["url"].endswith("/" + original_path)
        yield from WorkbenchWindow.pointer(self, "editor:editors")
        assert active()["pickerMode"] == "open-editors" and len(active()["entries"]) >= 4
        yield from self.chord("Esc")
        w = active()
        other = next(slot for slot, tab in enumerate(w["tabs"]) if slot != w["activeTab"])
        yield from WorkbenchWindow.pointer(self, "editor:tab", cell=other)
        assert active()["url"] == w["tabs"][other]["url"]
        assert lab.state["solved"] == solved
        print("PASS tab save prompt, escape cancel, discard, project search and match navigation without shortcut credit.", flush=True)


if __name__ == "__main__":
    app = EditorListsWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
