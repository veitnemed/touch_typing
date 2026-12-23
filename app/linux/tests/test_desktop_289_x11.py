"""Check the new course, keyboard selection and countdown in the GTK window."""

import ctypes
import math
import subprocess
import time
from pathlib import Path
from tempfile import TemporaryDirectory

from ui_scale import PERCENTAGES
from practice_widgets import inside_widget

from app_update import package_version
from test_preview2_native import QA, ptr, x
from test_typing_mixed_native import NativeMixed, out
from gi.repository import GdkX11


class DesktopWindow(NativeMixed):
    def __init__(self):
        super().__init__()
        self.window_size = (1640, 900)

    @staticmethod
    def until(check):
        deadline = time.monotonic() + 5
        while not check():
            assert time.monotonic() < deadline, "native window did not reach the expected state"
            yield

    def inside(self, control):
        found, bounds = control.compute_bounds(self.window)
        assert found and bounds.get_width() > 0 and bounds.get_height() > 0
        assert 0 <= bounds.get_x() and bounds.get_x() + bounds.get_width() <= self.window.get_width()
        assert 0 <= bounds.get_y() and bounds.get_y() + bounds.get_height() <= self.window.get_height()
        return bounds

    def shrink_to_compact(self):
        self.window.unmaximize()
        xid = GdkX11.X11Surface.get_xid(self.window.get_surface())
        x.XResizeWindow.argtypes = [ctypes.c_void_p, ctypes.c_ulong, ctypes.c_uint, ctypes.c_uint]
        assert x.XResizeWindow(ptr, xid, 960, 600)
        x.XSync(ptr, False)
        yield from self.until(lambda: 0 < self.window.get_width() <= 960 and 0 < self.window.get_height() <= 600)

    def activate(self, control):
        assert control.grab_focus()
        yield from self.chord("Enter")

    def open_navigation(self, name):
        self.navigation_menu.popup()
        control = self.navigation.get(name) or self.utility_actions[name]
        assert control.grab_focus()
        yield from QA.chord(self, "Enter")
        assert self.mode == name

    def choose_keyboard(self, marker, profile):
        yield from self.open_navigation("settings")
        picker = self.keyboard_profile_picker
        options = picker.get_model()
        index = next(i for i in range(options.get_n_items()) if marker in options.get_string(i))
        picker.set_selected(index)
        assert self.call("library")["keyboardProfile"] == profile
        yield from self.open_navigation("progress")
        yield from self.until(lambda: self.typing_progress_view.guide.board.get_mapped())
        board = self.typing_progress_view.guide.board
        self.inside(board)
        self.inside(self.typing_progress_view.legend)
        self.inside(self.typing_progress_view.start_button)
        assert {"F1", "Insert", "Delete", "Home", "Left", "Right"} <= set(board.cells)
        assert ("NumPad1" in board.cells) == (profile == "ansi-104")

    def open_english_course(self):
        yield from self.chord("Alt+2")
        yield from self.activate(self.typing_catalog_tabs["course"])
        yield from self.activate(self.typing_catalog_tabs["EN"])

    def confirm_course_width(self):
        def all_course_columns_fit():
            cards = [card for mode, card in self.typing_rows.items()
                     if mode.startswith("lesson:stamina-en-") and card.get_mapped()]
            if len(cards) < 4:
                return False
            width = self.window.get_width()
            for card in cards:
                measured, bounds = card.compute_bounds(self.window)
                if not measured or bounds.get_x() < 0 or bounds.get_x() + bounds.get_width() > width:
                    return False
            return True
        yield from self.until(all_course_columns_fit)
        # The catalog also recalculates its inset on the periodic layout tick.
        until = time.monotonic() + .45
        yield from self.until(lambda: time.monotonic() >= until)
        assert all_course_columns_fit(), "course cards must stay inside the viewport after reflow"

    def check_recovery(self, percent, lesson):
        yield from self.open_english_course()
        yield from self.confirm_course_width()
        card = self.typing_rows[lesson]
        assert card.grab_focus()

        def focused_card_visible():
            measured, bounds = card.compute_bounds(self.window)
            return measured and 0 <= bounds.get_y() and bounds.get_y() + bounds.get_height() <= self.window.get_height()

        yield from self.until(focused_card_visible)
        self.capture_widget_png(out / f"python-cards-{percent}.png")
        yield from self.chord("Enter")
        assert self.workout == "typing" and self.state["mode"] == lesson
        assert self.state["waitingForInput"] and self.state["seconds"] == 0
        yield from self.chord("A")
        assert self.state["waitingForInput"] and self.state["errors"] == 0
        assert not self.state["errorPause"] and not self.typing_recovery_view.ring.get_mapped()
        physical = "+".join(filter(None, (self.state.get("modifier"), self.state["key"])))
        yield from self.chord(physical)
        assert self.state["progressDone"] == 1
        wrong = "A" if self.state["key"] != "A" else "Z"
        yield from self.chord(wrong)
        recovery = self.typing_recovery_view
        # Mapping can precede the frame that allocates the newly shown overlay.
        yield from self.until(lambda: recovery.ring.get_mapped() and
                              recovery.ring.get_width() > 0 and recovery.ring.get_height() > 0)
        first = recovery.ring.fraction
        assert first > .7 and recovery.status.get_label().isdigit()
        self.inside(recovery.ring)
        self.capture_widget_png(out / f"penalty-{percent}-start.png")
        yield from self.until(lambda: .15 < recovery.ring.fraction < .45)
        assert recovery.ring.fraction < first / 2 + .1
        self.capture_widget_png(out / f"penalty-{percent}-end.png")
        yield from self.wait_for_error_recovery(resume=False)
        assert not recovery.ring.get_mapped()
        yield from self.chord(wrong)
        assert self.state["progressDone"] == self.state["errors"] == 1
        physical = "+".join(filter(None, (self.state.get("modifier"), self.state["key"])))
        yield from self.chord(physical)
        assert (self.state["progressDone"], self.state.get("errorPause")) == (2, None)
        yield from self.chord("F10")
        assert self.result_kind == "typing"

    def check_exam(self, exam, layout):
        yield from self.chord("Alt+2")
        yield from self.activate(self.typing_catalog_tabs["exams"])
        yield from self.activate(self.typing_catalog_tabs[layout])
        yield from self.activate(self.typing_rows[exam])
        assert self.state["isExam"] and self.state["mode"] == exam
        assert self.state["minimumCpm"] == 120 and self.state["errorLimit"] == 5
        assert self.state["waitingForInput"]
        if self.typing_exams[exam].get("exactLength"):
            assert self.state["progressTotal"] == (400 if "-short-" in exam else 500)
        else:
            assert self.state["progressTotal"] >= 600
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        assert self.workout is None

    def scale_retry(self):
        yield from self.open_navigation("settings")
        original = self.ui_scale.path
        with TemporaryDirectory() as directory:
            dest = Path(directory) / "interface-scale"
            dest.mkdir()
            self.ui_scale.path = dest
            try:
                assert self.scale_picker.grab_focus()
                yield from self.until(lambda: inside_widget(self.window.get_focus(), self.scale_picker))
                self.scale_picker.set_selected(PERCENTAGES.index(120))
                yield from self.until(lambda: self.retry_scale.get_mapped() and self.retry_scale.get_width() > 0)
                assert self.ui_scale.save_error and self.ui_scale.percent == 120
                assert "Не удалось сохранить" in self.scale_status_label.get_label()
                assert "ограничено размером окна" in self.scale_status_label.get_label()
                yield from self.landmark("scale-compact-error")
                for control in (self.scale_picker, self.scale_status_label, self.retry_scale):
                    self.inside(control)
                yield from self.chord("Tab")
                assert self.retry_scale.has_focus(), self.window.get_focus()
                yield from self.landmark("scale-compact-retry")
                for control in (self.scale_picker, self.scale_status_label, self.retry_scale):
                    self.inside(control)
                yield from self.chord("Enter")
                assert self.ui_scale.save_error and self.retry_scale.has_focus()
                assert list(dest.parent.iterdir()) == [dest]
                dest.rmdir()
                yield from self.chord("Enter")
                assert not self.ui_scale.save_error and not self.retry_scale.get_visible()
                assert dest.read_text(encoding="utf-8").strip() == "120"
                assert "Не удалось" not in self.scale_status_label.get_label()
                yield from self.landmark("scale-compact-saved")
                assert inside_widget(self.window.get_focus(), self.scale_picker)
                self.inside(self.scale_picker)
                self.inside(self.scale_status_label)
            finally:
                self.ui_scale.path = original

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        self.library = self.call("settings", typingErrorPauseSeconds=3)
        first_width = None
        for percent, marker, profile, lesson, exam, layout in (
            (100, "104", "ansi-104", "lesson:python-symbols-1", "exam:en-short-120", "EN"),
            (125, "87", "ansi-tkl", "lesson:python-symbols-3", "exam:ru-caps-120", "RU"),
        ):
            self.ui_scale.set_percent(percent)
            yield from self.until(lambda: math.isclose(self.ui_scale.factor, percent / 100, abs_tol=.01))
            version = self.header_version
            assert version.get_label().endswith(package_version())
            name_width = self.inside(self.navigation_menu).get_width()
            assert self.inside(version).get_x() > self.inside(self.navigation_menu).get_x()
            if first_width is None:
                first_width = name_width
            else:
                assert name_width > first_width * 1.15
            yield from self.chord("Alt+6")
            assert self.mode == "shortcut-presets"
            yield from self.activate(self.preset_cards["editing"][1])
            yield from self.until(lambda: self.preset_editor.preset_save.get_width() > 0)
            self.inside(self.preset_editor.preset_save)
            self.inside(self.preset_editor.preset_search)
            yield from self.landmark(f"preset-editor-{percent}")
            yield from self.chord("Esc")
            assert self.mode == "shortcut-presets"
            yield from self.choose_keyboard(marker, profile)
            self.capture_widget_png(out / f"keyboard-{percent}.png")
            yield from self.check_recovery(percent, lesson)
            yield from self.check_exam(exam, layout)
            yield from self.choose("WordsEN", layout="EN")
            if not self.library["showKeys"]:
                yield from self.chord("F4")
            if not self.library["showHands"]:
                yield from self.chord("F7")
            yield from self.check_aids(f"typing-ansi-{percent}")
            if percent == 100:
                yield from self.shrink_to_compact()
                yield from self.until(lambda: self.guide.compact and self.guide.get_width() > 0)
                yield from self.check_aids("typing-ansi-full-compact")
                xid = GdkX11.X11Surface.get_xid(self.window.get_surface())
                assert x.XResizeWindow(ptr, xid, *self.window_size)
                x.XSync(ptr, False)
                yield from self.until(lambda: self.window.get_width() > 1600 and not self.guide.compact)
            if percent == 125:
                yield from self.shrink_to_compact()
                yield from self.until(lambda: self.guide.compact and self.guide.get_width() > 0)
                yield from self.check_aids("typing-ansi-compact")
            yield from self.chord("F7")
            yield from self.chord("F4")
            yield from self.chord("Esc")
            yield from self.chord("Esc")
        yield from self.open_english_course()
        yield from self.confirm_course_width()
        self.capture_widget_png(out / "course-compact.png")
        yield from self.activate(self.typing_catalog_tabs["free"])
        yield from self.activate(self.typing_rows["CodeAssist"])
        assert self.workout == "typing" and self.code_view.get_mapped()
        yield from self.chord("F4")
        yield from self.chord("F7")
        yield from self.check_aids("typing-code-compact")
        assert len(self.code_view.rows) == 4 and not self.state["progressDone"]
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        yield from self.scale_retry()
        print("PASS GTK 100% and 125%: branded header, current version, both ANSI decks and advancing countdown.", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = DesktopWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
