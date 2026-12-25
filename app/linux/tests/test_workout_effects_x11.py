"""Exercise ambient artwork and the shared paint control through native input."""
import subprocess

from test_desk_scene_gtk import DeskScene
from test_preview2_native import codes, out, ptr, x, xt
from test_typing_visuals_x11 import Picture
from visuals import SCENE_ATTACK_NAMES


class WorkoutEffects(DeskScene):
    def paint_control_has_no_input(self, control, stage):
        assert control.get_mapped() and control.get_active() == stage.paint_enabled
        assert control.grab_focus()
        yield from self.chord("Space")
        assert control.get_active() and self.library["typingPaint"] and stage.paint_enabled
        assert stage.paint_field.serial == 0

    def check_ambient(self, label, stage):
        assert stage.ambient_frame is not None, label
        before = out / (label + "-motion-1.png")
        after = out / (label + "-motion-2.png")
        self.capture_widget_png(before)
        name = stage.attack_name
        cached = stage.exam_horizon_cache
        yield from self.settle(.43)
        if stage.scene in ("typing-exams", "typing-exam-active"):
            assert cached and cached is stage.exam_horizon_cache, "The beacon should reuse the horizon"
        self.capture_widget_png(after)
        assert stage.ambient_frame is not None and stage.attack_name == name, label
        first, later = Picture(before), Picture(after)
        assert (first.width, first.height) == (later.width, later.height)
        height = round(145 * min(first.width / 1280, first.height / 660))
        right = first.width * 4 // 5
        assert any(a != b for a, b in zip(
            first.region(right, first.height - height, first.width, first.height),
            later.region(right, later.height - height, later.width, later.height))), label

    def typing_paint(self, mode, label, *, animated=False):
        yield from self.select(self.typing_rows[mode])
        stage = self.typing_arcade
        assert self.workout == "typing"
        assert self.typing_paint_toggle.get_mapped() and stage.paint_enabled and not stage.paint_field.serial
        assert stage.light == (mode.startswith("exam:"))
        if animated:
            yield from self.check_ambient(label, stage)
        self.capture_widget_png(out / (label + "-paint-0.png"))
        for index in range(1, 5 if mode == "CodeAssist" else 2):
            yield from self.type_character()
            assert stage.paint_field.serial == index, (mode, stage.paint_field.serial, self.state)
            yield from self.settle(.68 if mode == "CodeAssist" else .23)
            self.capture_widget_png(out / (label + f"-paint-{index}.png"))
        assert any(stage.paint_field.frame.get_data()), label
        if mode == "CodeAssist":
            yield from self.chord("Esc")
            assert self.paused and not stage.tick_id and stage.ambient_frame is None
            assert stage.paint_field.paused_at is not None
            yield from self.chord("Space")
            assert not self.paused and stage.paint_field.serial == 4  # Resume is not a wash.
            yield from self.settle(stage.MOTION_US / 1_000_000 + .12)
            assert stage.ambient_frame is None and not stage.tick_id
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        assert not stage.paint_enabled and not stage.paint_field.serial

    def check_shortcut_space(self):
        custom = self.call("shortcut-save", title="Проверка совместного нажатия", group="Проверка", keys="Ctrl+Space")
        command = next(item["skill"]["id"] for item in custom["skills"] if item["editable"])
        assert self.begin_shortcut_run(ids=(command,), level=0, auto=False, limit=10)
        field = self.shortcut_arcade.paint_field
        # Release Ctrl first: the held modifiers at Space-up cannot decide whether to wash.
        for key, pressed in (("LCtrl", True), ("Space", True), ("LCtrl", False), ("Space", False)):
            assert xt.XTestFakeKeyEvent(ptr, codes[key], int(pressed), 0)
            x.XSync(ptr, False)
            yield
        yield from self.settle(.15)
        assert self.state["solved"] == 1 and field.serial == 1 and field.active[-1].kind == "ink"
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        assert self.begin_shortcut_run(ids=("key-space",), level=0, auto=False, limit=10)
        field = self.shortcut_arcade.paint_field
        yield from self.chord("Space")
        assert self.state["solved"] == 1 and field.serial == 1 and field.active[-1].kind == "erase"
        yield from self.chord("Esc")
        yield from self.chord("Esc")

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        settings = self.window.get_settings()
        settings.set_property("gtk-enable-animations", True)
        yield from self.os_layout("EN")
        yield from self.chord("Alt+2")
        yield from self.select(self.typing_catalog_tabs["free"])
        yield from self.select(self.practice_language_buttons["EN"])
        yield from self.select(self.typing_rows["lesson:reading-en-words"])
        stage = self.typing_arcade
        yield from self.check_ambient("text", stage)
        yield from self.paint_control_has_no_input(self.typing_paint_toggle, stage)
        self.capture_widget_png(out / "text-paint-0.png")
        yield from self.type_character()
        assert stage.paint_field.serial == 1
        yield from self.settle(.30)
        self.capture_widget_png(out / "text-paint-1.png")
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        yield from self.typing_paint("CodeAssist", "code", animated=True)
        yield from self.typing_paint("GitBasics", "git", animated=True)

        yield from self.select(self.typing_catalog_tabs["exams"])
        assert self.typing_arcade.scene == "typing-exams"
        assert not self.typing_arcade.attack_name
        scroll = self.typing_origin_scroller.get_vadjustment()
        scroll.set_value(scroll.get_upper() - scroll.get_page_size())
        yield from self.check_ambient("exams", self.typing_arcade)
        settings.set_property("gtk-enable-animations", False)
        assert self.typing_arcade.ambient_frame is None and not self.typing_arcade.tick_id
        assert not self.typing_arcade.attack_name
        settings.set_property("gtk-enable-animations", True)
        scroll.set_value(0)
        yield from self.select(self.typing_catalog_tabs["RU"])
        yield from self.os_layout("RU")
        yield from self.typing_paint("exam:ru-letters", "exam-active", animated=True)

        yield from self.os_layout("EN")
        self.navigate("shortcuts")
        assert self.begin_shortcut_run(ids=("code-open-folder",), level=1, auto=False, limit=10)
        stage = self.shortcut_arcade
        assert self.workout == "shortcuts" and stage.attack_name in SCENE_ATTACK_NAMES
        yield from self.check_ambient("hotkeys", stage)
        assert self.shortcut_paint_toggle.get_mapped() and stage.paint_enabled
        yield from self.chord(self.state["targetKeys"])
        assert self.state["step"] == 1 and self.state["solved"] == 0 and stage.paint_field.serial == 1
        yield from self.chord(self.state["targetKeys"])
        assert self.state["solved"] == 1 and stage.paint_field.serial == 2, self.state
        yield from self.settle(.30)
        self.capture_widget_png(out / "hotkeys-paint.png")
        yield from self.chord("Esc")
        assert self.paused and not stage.tick_id and stage.paint_field.paused_at is not None
        yield from self.chord("Esc")
        assert not stage.paint_enabled and not stage.paint_field.serial
        yield from self.check_shortcut_space()

        lab = self.starter("chrome", "chrome-search-clone")
        for _ in range(12):
            yield
        assert lab.paint_toggle.get_mapped() and lab.paint_stage.paint_enabled
        field = lab.paint_stage.paint_field
        yield from self.advance_goal(lab)
        assert lab.state["solved"] > 0 and field.serial >= 1, lab.state
        yield from self.settle(.3)
        assert any(field.frame.get_data())
        self.capture_widget_png(out / "live-paint.png")
        yield from self.chord("Esc")
        assert lab.state["paused"] and field.paused_at is not None and not lab.paint_stage.tick_id
        print("PASS native art motion, CRT labels, reduced motion, fixed canvas and shared paint through all workout surfaces",
              flush=True)


if __name__ == "__main__":
    app = WorkoutEffects()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
