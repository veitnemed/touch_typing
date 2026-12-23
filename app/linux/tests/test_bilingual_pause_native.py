"""Exercise both layouts and the pause surfaces on a disposable X11 desktop."""
import subprocess

from test_preview2_native import QA
from test_typing_mixed_native import DEV, NativeMixed, ptr, x, xkb_group


class BilingualPause(NativeMixed):
    def geometry(self, *widgets):
        bounds = []
        for widget in widgets:
            valid, rect = widget.compute_bounds(self.window)
            assert valid and widget.get_mapped()
            bounds.append((rect.get_x(), rect.get_y(), rect.get_width(), rect.get_height()))
        return bounds

    def do_activate(self):
        self.window_size = (960, 600)
        super().do_activate()
        self.window.unmaximize()
        self.window.set_default_size(960, 600)

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru,fr", "-option", "", "-option", "grp:alt_shift_toggle"], check=True)
        yield from self.os_layout("EN")
        yield from self.chord("Alt+2")
        self.typing_catalog_tabs["free"].grab_focus()
        yield from self.chord("Enter")
        card = self.typing_rows["Bilingual"]
        assert card.has_css_class("training-card") and card.grab_focus()
        assert self.typing_choice == "Bilingual"
        self.typing_settings.set_expanded(True)
        assert self.typing_level.get_mapped()
        self.typing_level.set_selected(2)
        yield from self.landmark("bilingual-phrases")
        yield from self.chord("F5")
        assert self.state["level"] == 2 and self.state["after"][:1].isupper()
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        self.typing_level.set_selected(0)
        yield from self.landmark("bilingual-catalog")
        self.typing_rows["Bilingual"].grab_focus()
        yield from self.chord("Enter")
        assert self.workout == "typing" and self.state["wantedLayout"] == "EN"
        yield from self.type_to_layout_change(140)
        assert self.state["wantedLayout"] == "RU"
        done = self.state["progressDone"]
        assert self.typing_layout_hint.get_mapped() and self.typing_layout_hint.has_css_class("switch-needed")
        yield from self.landmark("bilingual-switch")
        surfaces = (self.typing_layout_hint, self.typing_text, self.typing_hero)
        warning_geometry = self.geometry(*surfaces)
        yield from self.chord("A")
        assert self.state["progressDone"] == done and self.state["errors"] == 1
        yield from self.wait_for_error_recovery()
        self.update_layout(None, self.state["after"][0])
        assert self.bilingual_input_layout == "EN", "A Cyrillic glyph alone must not change the observed layout"
        assert x.XkbLockGroup(ptr, DEV, 2)
        x.XSync(ptr, False)
        for _ in range(60):
            if self.typing_layout_hint.get_label() == "Выберите раскладку RU":
                break
            yield
        assert self.bilingual_input_layout is None and xkb_group() == 2
        yield from self.landmark("bilingual-unsupported-layout")
        assert self.geometry(*surfaces) == warning_geometry, "An unsupported keyboard layout shifted the lesson"
        yield from self.chord("A")
        assert (self.state["progressDone"], self.state["errors"]) == (done, 1)
        yield from self.os_layout("EN")
        # The layout shortcut can be consumed by XKB before GTK dispatches it.
        yield from QA.chord(self, "Alt+Shift")
        assert xkb_group() == 1
        # The hint is drawn from live XKB. A reply already in flight can
        # describe the old EN snapshot for one more frame. Observe both.
        for _ in range(60):
            if (self.layout == self.bilingual_input_layout == "RU" and
                    not self.typing_layout_hint.has_css_class("switch-needed") and not self.state["wrongLayout"]):
                break
            yield
        else:
            raise AssertionError(("RU did not settle", xkb_group(), self.layout, self.bilingual_input_layout,
                                  self.typing_layout_hint.get_label(), self.state["wrongLayout"]))
        assert (self.state["progressDone"], self.state["errors"]) == (done, 1)
        yield from self.landmark("bilingual-layout-ready")
        assert self.geometry(*surfaces) == warning_geometry, "Switching from the orange notice shifted the lesson"
        yield from self.type_guided_character()
        yield from self.chord("F8")
        assert self.paused and self.practice_pause_layer.get_mapped() and not self.practice_content.get_sensitive()
        assert self.window.get_focus() is self.practice_resume
        position = self.state["progressDone"], self.state["errors"]
        yield from self.chord("A")
        yield from self.chord("Tab")
        if hasattr(self, "practice_restart"):
            assert self.window.get_focus() is self.practice_restart
            yield from self.chord("Tab")
        assert self.window.get_focus() is self.practice_finish
        yield from self.chord("Shift+Tab")
        if hasattr(self, "practice_restart"):
            assert self.window.get_focus() is self.practice_restart
            yield from self.chord("Shift+Tab")
        assert self.window.get_focus() is self.practice_resume
        assert position == (self.state["progressDone"], self.state["errors"])
        yield from self.landmark("typing-pause-dark")
        assert not self.window.has_css_class("reference-light")
        yield from QA.chord(self, "Space")
        assert not self.paused and not self.practice_pause_layer.get_mapped()
        assert self.window.get_focus() is self.typing_hero
        yield from self.type_guided_character()
        yield from self.landmark("bilingual-active-dark")
        if hasattr(self, "practice_restart"):
            origin = self.typing_origin
            options = self.typing_start_options.copy()
            yield from self.chord("Esc")
            yield from self.chord("Tab")
            assert self.window.get_focus() is self.practice_restart
            yield from QA.chord(self, "Enter")
            assert self.workout == "typing" and not self.paused
            assert self.state["progressDone"] == self.state["errors"] == 0
            assert self.typing_start_options == options and self.typing_origin == origin
            assert self.window.get_focus() is self.typing_hero
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        self.show_typing_section("RU")
        self.show_typing_section("free")
        self.typing_rows["Bilingual"].grab_focus()
        yield from self.chord("Enter")
        assert self.workout == "typing" and not self.window.has_css_class("reference-light")
        yield from self.landmark("bilingual-active-light")
        yield from self.chord("Esc")
        yield from self.landmark("typing-pause-light")
        yield from self.chord("Esc")
        assert self.typing_section == "free"
        yield from self.landmark("bilingual-catalog-light")

        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", "", "-option", "grp:alt_shift_toggle"], check=True)
        yield from self.os_layout("EN")
        self.typing_catalog_tabs["free"].grab_focus()
        yield from self.chord("Enter")
        self.typing_pick.set_selected(self.typing_indexes["WordsEN"])
        yield from self.chord("F5")
        assert self.workout == "typing" and self.state["wantedLayout"] == "EN"
        yield from self.landmark("plain-layout-ready")
        surfaces = (self.typing_text, self.typing_hero)
        ready_geometry = self.geometry(*surfaces)
        for group in (1, 0):
            yield from QA.chord(self, "Alt+Shift")
            assert xkb_group() == group
            for _ in range(60):
                if self.typing_detail.has_css_class("switch-needed") == bool(group):
                    break
                yield
            assert self.typing_detail.has_css_class("switch-needed") == bool(group)
            yield from self.landmark("plain-layout-warning" if group else "plain-layout-reset")
            assert self.geometry(*surfaces) == ready_geometry, "The single-layout warning moved the text field"
        yield from self.chord("Esc")
        yield from self.chord("Esc")

        self.navigate("shortcuts")
        assert not self.window.has_css_class("reference-light")
        self.set_group("tab-new")
        yield from self.chord("F5")
        assert self.workout == "shortcuts"
        yield from self.chord(self.shortcut_control_keys()[2])
        assert self.paused and self.practice_pause_layer.get_mapped()
        yield from self.landmark("shortcuts-pause-light")
        yield from QA.chord(self, "Space")
        assert not self.paused and self.window.get_focus() is self.hero
        self.pause_live()
        assert self.window.get_focus() is self.practice_resume
        yield from self.chord("Shift+Tab")
        assert self.window.get_focus() is self.practice_finish
        for key, expected in (("Right", self.practice_resume), ("Down", self.practice_restart),
                              ("Left", self.practice_resume), ("Up", self.practice_finish)):
            yield from self.chord(key)
            assert self.window.get_focus() is expected
        assert self.window.get_focus() is self.practice_finish
        yield from QA.chord(self, "Enter")
        assert self.result_kind == "shortcuts"
        from test_exams_native import ExamWindow
        for w, h in ((1140, 710), (720, 600)):
            yield from ExamWindow.resize_window(self, w, h)
            for _ in range(90):
                if self.body.has_css_class("small-training-window") == (w == 720):
                    break
                yield
            assert self.body.has_css_class("small-training-window") == (w == 720)
            yield from self.landmark(f"collage-shortcut-result-{w}")
        print("PASS GTK stable keyboard layout cues in the bilingual and regular lessons, pause, resume and both themes", flush=True)


if __name__ == "__main__":
    app = BilingualPause()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
