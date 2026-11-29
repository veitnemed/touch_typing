"""Native clicks on Ubuntu's dock, overview, and the file manager in both profiles."""

from test_desktop_simulation import HOME, PROJECT, RECENT
from test_live_course_cards_x11 import CourseCards, out
from test_notebook_workbench_native import WorkbenchWindow
from test_project_file_practice import active


class DesktopSimulationNative(CourseCards):
    def exercise(self):
        for profile, dock in (("ubuntu", "gnome-dock"), ("windows", "desktop-taskbar")):
            self.navigate("home")
            for _ in range(25):
                yield
            self.focus_window()
            self.live_os_choices[profile].grab_focus()
            yield from self.chord("Space")
            for _ in range(18):
                yield
            lab = yield from self.ordinary_card(profile)
            self.focus_window()
            assert lab and lab.active and not lab.state["paused"]

            def click(action, path=None):
                return WorkbenchWindow.pointer(self, "explorer:" + action, path=path)

            solved = lab.state["solved"]
            yield from click(dock, "files")
            files = active(lab.state)["id"]
            yield from click("manager-place", PROJECT)
            self.capture_widget_png(out / (profile + "-file-places.png"))
            assert active(lab.state)["folder"] == PROJECT
            yield from click("manager-back")
            assert active(lab.state)["folder"] == HOME
            yield from click("manager-forward")
            assert active(lab.state)["folder"] == PROJECT
            yield from click("manager-select", PROJECT + "/notes.txt")
            row = active(lab.state)
            assert row["entries"][row["item"]]["title"] == "notes.txt"
            yield from self.chord("Enter")
            assert active(lab.state)["app"] == "code", lab.state["task"]
            yield from click(dock, "files")
            assert active(lab.state)["id"] == files
            yield from click("manager-place", RECENT)
            assert active(lab.state)["entries"][-1]["title"] == "notes.txt"
            self.capture_widget_png(out / (profile + "-recent-files.png"))
            if profile == "ubuntu":
                yield from click("gnome-overview")
                assert lab.state["scene"]["overview"]
                self.capture_widget_png(out / "ubuntu-activities.png")
                code = next(window["id"] for window in lab.state["scene"]["windows"] if window["app"] == "code")
                yield from click("gnome-preview", code)
                assert active(lab.state)["id"] == code and not lab.state["scene"]["overview"]
            assert lab.state["solved"] == solved
            print("PASS", profile, "file places, navigation history, real recent items and window restoration", flush=True)

if __name__ == "__main__":
    app = DesktopSimulationNative()
    code = app.run([])
    raise SystemExit(1 if app.smoke_failure else code)
