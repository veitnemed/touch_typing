"""Keyboard checks for personal practice and the split editor on an isolated X11 desktop."""
import os

from test_journey_native import JourneyWindow
from test_typing_cycles_native import TypingCycles, out


class PersonalCircleWindow(TypingCycles):
    activate_button = JourneyWindow.activate_button

    def do_activate(self):
        width, height = map(int, os.environ.get("CIRCLE_GEOMETRY", "960x600").split("x"))
        self.window_size = (width, height)
        super().do_activate()
        self.window.unmaximize()
        self.window.set_default_size(width, height)

    def frame(self, name):
        for _ in range(12):
            yield
        self.capture_widget_png(out / (name + "-" + str(self.window.get_width()) + ".png"))

    def exercise(self):
        self.focus_window()
        yield from self.chord("Alt+3")
        assert not self.editor_keyboard_choice.get_expanded()
        self.editor_keyboard_choice.set_expanded(True)
        yield from self.frame("editor")
        assert abs(self.window.get_width() - self.window_size[0]) <= 10
        assert self.editor_board.get_mapped() and self.editor_choice.get_width() < self.editor_host.get_width() * .43
        assert self.editor_board.get_width() < self.window.get_width() * .8
        self.editor_choice.query.set_text("терминал")
        for _ in range(30):
            yield
        self.editor_choice.set_selected(1)
        assert not self.edit_keys.get_sensitive() and self.edit_title.get_text()
        self.editor_choice.add_new.emit("clicked")
        for key in ("RCtrl", "C", "RShift", "V"):
            self.add_editor_key(key)
        assert self.edit_keys.get_text() == "RCtrl+C → RShift+V"
        assert self.editor_board.cells["V"][0].has_css_class("target")
        self.edit_title.set_text("Проверка конструктора")
        self.save_shortcut()
        assert self.edit_id.startswith("own/")
        yield from self.chord("Alt+5")
        yield from self.frame("journey-overview")
        yield from self.activate_button(self.journey_goals["developer"])
        yield from self.frame("journey-goal")
        yield from self.activate_button(self.journey_tabs["circle"])
        settings = self.call("circle-settings")
        self.circle_levels["chrome"].set_selected(3)
        for track in ("windows", "code"):
            self.circle_levels[track].set_selected(0)
        self.circle_levels["chrome"].set_selected(0)
        assert self.circle_levels["chrome"].get_selected() == 3
        assert self.call("circle-settings")["chromeLevel"] == 2
        self.circle_levels["windows"].set_selected(1)
        self.circle_levels["code"].set_selected(2)
        yield from self.frame("circle-settings")
        self.toggle_reference_theme()
        yield from self.frame("circle-light")
        self.toggle_reference_theme()
        self.circle_levels["windows"].set_selected(0)
        self.circle_levels["code"].set_selected(0)
        desktop = self.lab_desktop_profile()
        yield from self.activate_button(self.circle_start)
        for _ in range(100):
            if self.lab and self.lab.active and not self.lab.state["paused"]:
                break
            yield
        lab = self.lab
        assert lab.active and lab.state["routeKind"] == "circle" and lab.state["circleTrack"] == "chrome"
        assert lab.state.get("actionLimit") == lab.state.get("timeLimit") == 0
        assert lab.state["desktopProfile"] == "windows" and self.lab_desktop_profile() == desktop
        assert lab.state["circleLevel"] == 2
        task = lab.state["task"]["keys"]
        if task and "+" in task and "→" not in task:
            yield from self.chord(task)
            assert lab.state["solved"] == 1, (task, lab.state["status"])
        yield from self.frame("circle-active")
        yield from self.chord("Esc")
        assert lab.state["paused"] and lab.modal_layer.get_mapped()
        pos = lab.state["solved"]
        yield from self.chord("Space")
        for _ in range(40):
            if not lab.state["paused"]:
                break
            yield
        assert not lab.state["paused"] and pos == lab.state["solved"]
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        assert self.mode == "journey" and self.journey_section == "circle" and self.circle_start.get_mapped()
        assert self.circle_levels["chrome"].get_selected() == 3 and self.lab_desktop_profile() == desktop
        self.call("circle-settings", **{key: settings[key] for key in ("windowsLevel","codeLevel","chromeLevel")})
        print("PASS GTK editor library, keyboard composition, circle preferences, local Windows desktop, Escape pause and return", flush=True)


if __name__ == "__main__":
    app = PersonalCircleWindow()
    app.run([])
    raise SystemExit(1 if app.smoke_failure else 0)
