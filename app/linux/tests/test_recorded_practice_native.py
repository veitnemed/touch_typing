"""Exercise the recorded workflow through the Live catalog and XTest."""
import gi
gi.require_version("Gtk", "4.0")

from test_journey_native import JourneyWindow
from test_typing_cycles_native import out
from test_typing_mixed_native import NativeMixed


def select_recorded_route(host):
    recorded, = host.call("lab-catalog")["recordedMissions"]
    settings, mission, level, *_ = host.home_configure[recorded["app"]]
    yield from host.activate_button(settings)
    level.set_selected(recorded["level"])
    model = mission.get_model()
    mission.set_selected(next(i for i in range(model.get_n_items()) if model.get_string(i) == recorded["title"]))
    return recorded["app"]


class RecordedPracticeWindow(JourneyWindow):
    def workspace(self, lab):
        found, bounds = lab.stage.compute_bounds(self.window)
        assert found
        return round(bounds.get_y(), 2), round(bounds.get_height(), 2)

    @staticmethod
    def active(lab):
        scene = lab.state["scene"]
        return next(window for window in scene["windows"] if window["id"] == scene["activeWindow"])

    @staticmethod
    def source_editor(window):
        return (window["tabs"][window["activeTab"]]["id"], window["url"], window["body"],
                window["bodyCursor"], window["bodyAnchor"])

    def advance_recorded(self, lab, task):
        if task["id"] == "circle-folder-open":
            options = self.active(lab)["entries"]
            assert len(options) >= 2
            for _ in options:
                w = self.active(lab)
                if w["entries"][w["optionIndex"]]["title"] == task["text"]:
                    break
                yield from self.chord("Down")
            else:
                raise AssertionError((task, options))
            yield from self.chord("Enter")
        elif task["id"] == "file-next":
            before = lab.state["solved"]
            for _ in self.active(lab)["entries"]:
                yield from self.chord("Down")
                if lab.state["solved"] != before:
                    break
        elif task["text"] and (task["id"] == "palette-choose" or not task["keys"]):
            yield from self.typed(task)
        else:
            for keys in (task["physicalKeys"] or task["keys"]).split(" → "):
                yield from self.chord(keys)

    def exercise(self):
        self.focus_window()
        yield from NativeMixed.os_layout("EN")
        module = yield from select_recorded_route(self)
        yield from self.activate_button(self.home_configure[module][-1])
        for _ in range(60):
            if self.lab and self.lab.active and not self.lab.state["paused"]:
                break
            yield
        lab = self.lab
        assert lab.active and lab.state["routeKind"] == "recorded-loop"
        assert lab.state["waitingForInput"] and lab.state["recordedLaps"] == 0
        assert self.active(lab)["url"] == "welcome"
        assert not lab.state["scene"]["circleProject"]["opened"]
        self.capture_widget_png(out / "recorded-welcome.png")
        layout = self.workspace(lab)
        stages = []
        maximized = False
        source_editor, created_tab = None, None
        for _ in range(60):
            if lab.state["recordedLaps"] == 1:
                break
            task = lab.state["task"]
            stages.append(task["id"])
            solved = lab.state["solved"]
            before = self.active(lab)
            yield from self.advance_recorded(lab, task)
            for _ in range(100):
                if lab.state["solved"] != solved:
                    break
                yield
            assert lab.state["solved"] == solved + 1 and lab.state["errors"] == 0, (
                task["id"], task["keys"], lab.state["status"], lab.state["errors"], stages)
            # Rehearsals use their own isolated pre-action scenes. Verify the
            # authored recording in its real workspace when the review returns.
            while lab.state.get("reviewingExample"):
                assert not lab.state["showGuide"] and lab.state["guide"] is None
                previous = lab.state["solved"]
                yield from self.advance_recorded(lab, lab.state["task"])
                assert lab.state["solved"] == previous + 1 and lab.state["errors"] == 0
            assert self.workspace(lab) == layout, (self.workspace(lab), layout, task["id"])
            scene = lab.state["scene"]
            window = self.active(lab)
            project = scene["circleProject"]
            if task["id"] == "circle-folder-picker":
                assert window["url"] == "welcome" and not project["opened"]
                assert project["path"] in {row["path"] for row in window["entries"]}
                self.capture_widget_png(out / "recorded-choose-folder.png")
                yield from self.chord("Esc")
                assert not lab.state["paused"] and self.active(lab)["focus"] == "body"
                assert lab.state["solved"] == solved + 1
                self.capture_widget_png(out / "recorded-chooser-canceled.png")
                yield from self.chord("Ctrl+K")
                yield from self.chord("Ctrl+O")
                assert not lab.state["paused"] and self.active(lab)["focus"] == "quick-open"
                assert lab.state["solved"] == solved + 1 and lab.state["errors"] == 0
            if task["id"] == "circle-folder-open":
                assert project["opened"] and window["url"] == project["file"]
                self.capture_widget_png(out / "recorded-open-project.png")
            if task["id"] == "circle-run":
                assert window["focus"] == "terminal" and window["url"] == project["file"]
                assert project["lastOutput"].strip().splitlines()[-1] in scene["terminal"]["output"]
                self.capture_widget_png(out / "recorded-run.png")
            if task["id"] == "split":
                source_editor = self.source_editor(before)
                assert window["split"] and window["group"] == 1
                assert window["otherTab"]["id"] == source_editor[0] and source_editor[1] == project["file"]
                self.capture_widget_png(out / "recorded-split.png")
            if task["id"] == "sidebar":
                assert not window["sidebar"] and window["url"] == before["url"]
                self.capture_widget_png(out / "recorded-explorer-hidden.png")
            if task["id"] == "explorer":
                assert window["sidebar"] and window["focus"] == "explorer"
                self.capture_widget_png(out / "recorded-explorer-open.png")
            if window.get("creatingProjectFile") and not before.get("creatingProjectFile"):
                assert task["id"] == "palette-choose" and window["focus"] == "file-name"
                self.capture_widget_png(out / "recorded-file-name.png")
            if task["id"] == "file-name-commit":
                created_tab = window["tabs"][window["activeTab"]]["id"]
                assert window["id"] == before["id"] and window["url"] == project["targetDirectory"] + "/" + task["text"]
                assert window["comparisonSplit"] and window["group"] == 1 and window["otherTab"]["id"] == source_editor[0]
                assert not window["body"]
                self.capture_widget_png(out / "recorded-new-file.png")
            if task["id"] == "focus-editor":
                assert window["comparisonSplit"] and window["group"] == 0 and self.source_editor(window) == source_editor
                assert window["otherTab"]["id"] == created_tab
                self.capture_widget_png(out / "recorded-left-editor-focused.png")
            if task["id"] == "focus-second":
                assert window["comparisonSplit"] and window["group"] == 1
                assert window["tabs"][window["activeTab"]]["id"] == created_tab
                self.capture_widget_png(out / "recorded-right-file-focused.png")
            if task["id"] == "close-tab" and before.get("comparisonSplit"):
                assert not window["split"] and not window["otherTab"] and window["group"] == 0
                assert self.source_editor(window) == source_editor and created_tab not in {tab["id"] for tab in window["tabs"]}
                self.capture_widget_png(out / "recorded-right-group-closed.png")
            if window.get("focus") in ("palette", "quick-open") and window.get("entries") and task["id"] != "circle-folder-picker":
                self.capture_widget_png(out / ("recorded-" + ("recent-projects" if window["focus"] == "quick-open" else "command-palette") + ".png"))
            if window.get("panelMaximized") and not maximized:
                maximized = True
                self.capture_widget_png(out / "recorded-terminal.png")
        assert lab.state["recordedLaps"] == 1 and lab.circle_progress.get_label() == "Кругов: 1"
        required = {"circle-folder-picker", "circle-folder-open", "circle-folder-close", "circle-run", "split", "focus-editor", "focus-second",
                    "sidebar", "explorer", "file-next", "file-name-commit", "new-file", "next-tab", "close-tab", "code-definition",
                    "code-back", "recorded-secondary-sidebar", "palette", "panel"}
        assert required <= set(stages), stages
        assert maximized and created_tab and lab.state["errors"] == 0
        assert self.active(lab)["url"] == "welcome" and not lab.state["scene"]["circleProject"]["opened"]
        assert not window.get("terminalSessions") and not window.get("panel")
        self.capture_widget_png(out / "recorded-lap.png")
        yield from self.chord("Esc")
        assert lab.state["paused"]
        yield from self.activate_button(lab.pause_actions[-1])
        assert lab.result and self.call("lab-result")["recordedLaps"] == 1
        print("PASS native recorded workflow: folder, Python run, Explorer, subfolder file creation, two editor groups, and next lap.", flush=True)


if __name__ == "__main__":
    app = RecordedPracticeWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
