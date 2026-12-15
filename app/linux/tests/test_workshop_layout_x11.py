"""Run a whole notebook lesson in a compact client with the real GTK layout."""
import subprocess

from test_editor_workshop import gestures
from test_selection_live_x11 import EditorWindow


class CompactWorkshop(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (1220, 800)

    @staticmethod
    def top(view):
        ok, bounds = view.workspace.compute_bounds(view)
        assert ok
        return bounds.get_y()

    def check_layout(self, view, expected_y):
        for _ in range(5):
            yield
        # Fractional GTK scaling can round a 125% edge by half a device pixel.
        ok, bounds = view.workspace.compute_bounds(self.window)
        assert ok and bounds.get_x() >= 0 and bounds.get_x() + bounds.get_width() <= self.window.get_width() + 1
        assert bounds.get_y() >= 0 and bounds.get_y() + bounds.get_height() <= self.window.get_height() + 1
        assert abs(self.top(view) - expected_y) <= 1, (expected_y, self.top(view), view.state["task"])
        assert view.workspace.get_first_child().has_css_class("selection-vscode-titlebar")
        assert view.workspace.get_last_child() is view.info_overlay
        assert view.task.get_mapped() and view.task.get_label()
        assert not view.task.get_layout().is_ellipsized()
        tabs = list(view.tabs)
        assert len(tabs) == 4 and len(view.state["files"]) == 4
        for index, tab in enumerate(tabs):
            ok, bounds = tab.compute_bounds(self.window)
            assert ok and bounds.get_x() >= 0 and bounds.get_x() + bounds.get_width() <= self.window.get_width() + 1
            assert bounds.get_y() >= 0 and bounds.get_y() + bounds.get_height() <= self.window.get_height() + 1
            assert tab.get_mapped() and not tab.get_layout().is_ellipsized(), tab.get_label()
            assert view.state["files"][index]["name"] in tab.get_label()
            assert tab.has_css_class("active") == (index == view.state["active"])

    def exercise(self):
        self.focus_window()
        # A fixed 960 px window would cap both zoom levels near 100%.
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            yield from self.until(lambda: self.ui_scale.factor == scale / 100)
            self.live_practice_seconds = 0
            self.navigate("selection-live", selection_id="run-cells")
            view = self.selection
            yield from self.until(lambda: view.get_mapped() and view.workspace.get_height() > 0)
            for _ in range(10):
                yield
            initial = self.top(view)
            yield from self.check_layout(view, initial)
            assert view.practice_status.get_mapped() and view.practice_status.get_text() == "0/20"
            assert not view.hint.get_visible()
            yield from self.proof("compact-start", scale)
            target = int(next(gestures(view.state, "ubuntu"))[-1]) - 1
            other = next(i for i in range(4) if i not in (target, view.state["active"]))
            yield from self.chord(f"LAlt+{other+1}")
            assert view.state["wrong"] and view.state["active"] == other and not view.state["chart"]
            yield from self.check_layout(view, initial)
            assert view.feedback.get_mapped()
            yield from self.proof("compact-error", scale)
            yield from self.chord("F1")
            assert view.hint.get_mapped()
            yield from self.check_layout(view, initial)
            yield from self.chord("F1")
            for solved in range(20):
                if solved and solved % 4 == 0:
                    assert view.state["completedProject"] and view.practice_status.get_text() == f"{solved}/20"
                    assert view.state["scriptNumber"] == 1 + solved // 4
                    assert "Enter" not in view.feedback.get_label()
                for combo in gestures(view.state, "ubuntu"):
                    yield from self.chord(combo)
                assert view.state["solved"] == solved + 1
                if solved + 1 < 20:
                    yield from self.check_layout(view, initial)
                if solved == 3:
                    yield from self.proof("compact-complete", scale)
            assert view.state["finished"] and view.state["report"]["errors"] == 1
            yield from self.proof("compact-result", scale)
            projects = view.state["report"]["projects"]
            assert len(view.report_project_buttons) == len(projects) == 5
            assert [project["errors"] for project in projects] == [1, 0, 0, 0, 0]
            for index, choice in enumerate(view.report_project_buttons):
                project = projects[index]
                marker = " !" if project["errors"] else ""
                assert choice.get_label() == f"{index + 1:02d}{marker}"
                assert choice.has_css_class("has-errors") == bool(project["errors"])
                assert not choice.get_child().get_layout().is_ellipsized()
                tooltip = choice.get_tooltip_text()
                assert project["title"] in tooltip and f"Ошибок: {project['errors']}" in tooltip
                yield from self.activate(choice)
                yield from self.until(lambda: choice.has_css_class("active"))
                self.inside(choice)
                assert sum(button.has_css_class("active") for button in view.report_project_buttons) == 1
                heading = view.report_preview.get_first_child()
                yield from self.until(lambda: heading.get_mapped() and heading.get_width() > 0)
                assert heading.get_label() == project["title"]
                assert not heading.get_layout().is_ellipsized()
                assert not view.report_preview.get_last_child().get_expanded()
        # Small displays should still fit the project switcher after auto-fit.
        yield from self.shrink_to_compact()
        yield from self.until(lambda: self.ui_scale.factor <= 1)
        yield from self.proof("compact-result-fit", 125)
        for choice in view.report_project_buttons:
            self.inside(choice)
        yield from self.activate(view.report_project_buttons[0])
        yield from self.until(lambda: view.report_project_buttons[0].has_css_class("active"))
        assert view.report_preview.get_first_child().get_label() == projects[0]["title"]
        print("PASS compact workshop, keyboard, stable placement, all tabs and projects at 100/125% and auto-fit.")


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = CompactWorkshop()
    result = app.run([])
    raise SystemExit(1 if app.smoke_failure else result)
