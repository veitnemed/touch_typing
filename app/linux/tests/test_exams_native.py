"""Run the ordinary GTK client on a disposable X11 display with real keystrokes."""
import ctypes as C
import time
from unittest.mock import patch

from test_journey_native import JourneyWindow
from test_typing_cycles_native import out
from test_typing_mixed_native import NativeMixed
from test_preview2_native import GdkX11, ptr, x
from gi.repository import Gtk
from touch_typing import LabPage

x.XResizeWindow.argtypes = C.c_void_p, C.c_ulong, C.c_uint, C.c_uint


def labels(container):
    if isinstance(container, Gtk.Label):
        yield container.get_label()
    child = container.get_first_child()
    while child:
        if child.get_visible():
            yield from labels(child)
        child = child.get_next_sibling()


class ExamWindow(JourneyWindow):
    @staticmethod
    def wait_for_timer_tick():
        until = time.monotonic() + 1.1
        while time.monotonic() < until:
            yield

    def verify_exam_failure(self, lab):
        assert lab.result and "Экзамен не сдан" in labels(lab.modal_layer), list(labels(lab.modal_layer))
        controls = set(labels(lab.modal_layer))
        assert "Начать сначала" in controls
        assert not {"К прогрессу", "Продолжить", "Следующий эпизод"} & controls
        result = self.call("lab-result")
        assert result["examFailed"] and not result["examPassed"] and result["examHintsUsed"] == 3

    def vertical_bounds(self, widget):
        found, bounds = widget.compute_bounds(self.window)
        assert found
        return round(bounds.get_y(), 2), round(bounds.get_height(), 2)

    def painted_bounds(self, widget):
        """Measure allocated geometry in real frames, not a pending style update."""
        clock = self.window.get_frame_clock()
        frames = []

        def after_paint(_clock):
            if widget.get_mapped() and widget.get_height() > 0:
                frames.append(self.vertical_bounds(widget))

        signal = clock.connect("after-paint", after_paint)
        try:
            for _ in range(160):
                if len(frames) >= 3 and frames[-3:] == [frames[-1]] * 3:
                    return frames[-1]
                self.window.queue_draw()
                yield
            raise AssertionError(("No stable rendered bounds", frames))
        finally:
            clock.disconnect(signal)

    def resize_window(self, width, height):
        # A bare Xvfb has no window manager to honor set_default_size after map.
        surface = self.window.get_surface()
        xid = GdkX11.X11Surface.get_xid(surface)
        outer_width = width + surface.get_width() - self.window.get_width()
        outer_height = height + surface.get_height() - self.window.get_height()
        for attempt in range(90):
            if (self.window.get_width(), self.window.get_height()) == (width, height):
                return
            if attempt % 8 == 0:
                x.XResizeWindow(ptr, xid, outer_width, outer_height)
                x.XFlush(ptr)
            yield
        raise AssertionError(("Live native resize", (width, height),
                              (self.window.get_width(), self.window.get_height()),
                              (surface.get_width(), surface.get_height())))

    def unchanged_bounds(self, widget, expected):
        actual = yield from self.painted_bounds(widget)
        assert actual == expected, (widget.get_css_classes(), expected, actual)

    def exercise(self):
        self.focus_window()
        self.live_exam_button.popup()
        for _ in range(10):
            yield
        model = self.live_exam_course.get_model()
        self.live_exam_course.set_selected(next(i for i in range(model.get_n_items())
                                                if "Chrome" in model.get_string(i)))
        yield from self.activate_button(self.live_exam_start)
        for _ in range(60):
            if self.lab and self.lab.active and not self.lab.state["paused"]:
                break
            yield
        lab = self.lab
        assert lab and lab.exam_sheet.get_mapped() and lab.state["scenarioStep"] == 1
        assert not any(control.get_mapped() for control in (
            lab.guide_scroll, lab.settings_menu, lab.hint_button, lab.scene_row, lab.gesture))
        assert "Ctrl" not in " ".join(labels(lab.exam_sheet))
        yield from self.wait_for_timer_tick()
        assert lab.state["waitingForInput"] and lab.state["seconds"] == 0
        assert lab.exam_feedback.get_label() == "Отсчёт начнётся с первого верного действия"
        layout = self.vertical_bounds(lab.exam_goal)
        self.capture_widget_png(out / "exam-live.png")
        yield from self.chord("Esc")
        assert lab.modal_layer.get_mapped() and lab.state["paused"]
        yield from self.chord("Space")
        assert not lab.state["paused"] and lab.state["scenarioStep"] == 1
        # In an exam F1 is a submitted answer, including when it is wrong.
        for errors in range(1, 4):
            yield from self.chord("F1")
            assert lab.state["scenarioStep"] == 1 and lab.state["errors"] == errors
            assert bool(lab.state["examHintKeys"]) == (errors == 3)
            assert lab.state["waitingForInput"] and lab.state["seconds"] == 0
            assert self.vertical_bounds(lab.exam_goal) == layout, (layout, self.vertical_bounds(lab.exam_goal))
        chrome = next(item for item in self.call("lab-catalog")["classes"] if item["id"] == "chrome")
        answers = {item["title"]: item["keys"] for item in chrome["shortcuts"]}
        for step in range(1, 6):
            assert lab.state["scenarioStep"] == step
            yield from self.chord(answers[lab.exam_goal.get_label()])
            assert not lab.state["examHintKeys"]
            if lab.active:
                assert self.vertical_bounds(lab.exam_goal) == layout, (layout, self.vertical_bounds(lab.exam_goal))
        assert lab.result and "Экзамен сдан" in labels(lab.modal_layer), list(labels(lab.modal_layer))
        assert self.call("lab-result")["examCorrect"] == 5
        self.return_live_catalog()
        assert self.mode == "home"
        self.live_exam_button.popup()
        for _ in range(10):
            yield
        self.live_exam_course.set_selected(next(i for i in range(model.get_n_items())
                                               if "Chrome" in model.get_string(i)))
        yield from self.activate_button(self.live_exam_start)
        for _ in range(60):
            if self.lab and self.lab.active and not self.lab.state["paused"]:
                break
            yield
        lab = self.lab
        assert lab.active and lab.exam_sheet.get_mapped()
        assert (lab.state["scenarioStep"], lab.state["solved"], lab.state["examHintsUsed"]) == (1, 0, 0)
        for step in range(1, 4):
            for _ in range(3):
                yield from self.chord("F1")
            if step < 3:
                assert lab.active and lab.state["scenarioStep"] == step and lab.state["examHintsUsed"] == step
                yield from self.chord(answers[lab.exam_goal.get_label()])
        self.verify_exam_failure(lab)
        yield from self.chord("Enter")
        assert self.lab.active and self.lab.state["scenarioStep"] == 1 and self.lab.state["examHintsUsed"] == 0
        self.return_live_catalog()
        assert self.mode == "home"
        self.navigation_menu.popup()
        yield from self.activate_button(self.navigation["home"])
        yield from self.await_ui(lambda: self.mode == "home", "Live navigation returns to the catalog")

        # The configured difficulty and mission lead to an exam in that same scene.
        settings, mission, level, *_ = self.home_configure["chrome"]
        yield from self.activate_button(settings)
        level.set_selected(0)
        mission.set_selected(1)
        yield from self.activate_button(self.home_configure_exam["chrome"])
        for _ in range(60):
            if self.lab and self.lab.active and not self.lab.state["paused"]:
                break
            yield
        lab = self.lab
        assert lab.active and lab.state["routeKind"] == "mission" and lab.state["examMode"]
        assert lab.stage.get_mapped() and not lab.exam_sheet.get_mapped()
        assert lab.desktop.scene["examMode"] and not lab.state["task"]["keys"]
        assert not lab.guide_scroll.get_mapped() and not lab.hint_button.get_mapped()
        self.return_live_catalog()

        # A recorded exam retains its real simulated editor while masking the answer.
        self.focus_window()
        self.recorded_practice_button.popup()
        for _ in range(10):
            yield
        content = self.recorded_practice_button.get_popover().get_child()
        control = content.get_first_child().get_next_sibling()
        assert control.get_label() == "Экзамен по записи"
        # Delay polling deliberately: a slow poll must not shrink the footer
        # and enlarge the stage after their first actual rendered frame.
        poll = LabPage.tick
        with patch.object(LabPage, "tick", lambda _lab: None):
            yield from self.activate_button(control)
            yield from self.await_ui(lambda: self.lab and self.lab.active and not self.lab.state["paused"],
                                     "recorded exam did not start")
            lab = self.lab
            assert lab.state["routeKind"] == "recorded-loop" and lab.state["examMode"]
            assert lab.stage.get_mapped() and not lab.exam_sheet.get_mapped()
            assert lab.desktop.scene["examMode"] and not lab.state["task"]["keys"]
            assert not any(control.get_mapped() for control in (lab.guide_scroll, lab.settings_menu, lab.hint_button, lab.gesture))
            assert lab.task.get_tooltip_text() is None
            original_size = self.window.get_width(), self.window.get_height()
            layout = yield from self.painted_bounds(lab.stage)
            footer = self.vertical_bounds(lab.footer)
            self.capture_widget_png(out / "exam-recorded.png")
            poll(lab)
            yield from self.unchanged_bounds(lab.stage, layout)
            assert self.vertical_bounds(lab.footer) == footer

            # Native resize must select the right metrics without waiting for
            # an engine poll, and polling must preserve that allocated scene.
            yield from self.resize_window(original_size[0], 700)
            tall_layout = yield from self.painted_bounds(lab.stage)
            assert not lab.has_css_class("compact-height")
            assert self.vertical_bounds(lab.footer)[1] > footer[1]
            poll(lab)
            yield from self.unchanged_bounds(lab.stage, tall_layout)
            for height in (680, 681):
                yield from self.resize_window(original_size[0], height)
                boundary_layout = yield from self.painted_bounds(lab.stage)
                assert lab.has_css_class("compact-height") == (height <= 680)
                poll(lab)
                yield from self.unchanged_bounds(lab.stage, boundary_layout)
            yield from self.resize_window(*original_size)
            yield from self.unchanged_bounds(lab.stage, layout)
            assert self.vertical_bounds(lab.footer) == footer
            for _ in range(3):
                yield from self.chord("F1")
            assert lab.state["examHintsUsed"] == 1 and lab.gesture.get_mapped()
            yield from self.unchanged_bounds(lab.stage, layout)
            assert self.vertical_bounds(lab.footer) == footer
            self.capture_widget_png(out / "exam-recorded-hint.png")
            yield from self.chord("Ctrl+K")
            yield from self.chord("Ctrl+O")
            assert lab.state["solved"] == 1 and not lab.gesture.get_mapped()
            yield from self.unchanged_bounds(lab.stage, layout)
            assert self.vertical_bounds(lab.footer) == footer
            print("PASS rendered Live scene/footer stable before polling, after resizing, with hint and after answer", flush=True)
        self.return_live_catalog()

        self.focus_window()
        circle = self.circle_card
        assert circle is not None
        yield from self.activate_button(circle)
        assert self.mode == "circle"
        yield from self.activate_button(self.circle_exam)
        for _ in range(60):
            if self.lab and self.lab.active and not self.lab.state["paused"]:
                break
            yield
        lab = self.lab
        assert lab.active and lab.state["routeKind"] == "circle" and lab.state["examMode"]
        assert lab.stage.get_mapped() and not lab.exam_sheet.get_mapped()
        assert not lab.state["task"]["keys"] and not lab.guide_scroll.get_mapped()
        self.return_live_catalog()
        assert self.mode == "circle"
        print("PASS Live exam retries, earned hints, third-hint failure, clean restart and three simulation paths.")

        self.focus_window()
        self.navigation_menu.popup()
        yield from self.activate_button(self.navigation["typing"])
        yield from self.activate_button(self.typing_catalog_tabs["exams"])
        self.exam_language.set_selected(1)
        self.capture_widget_png(out / "exam-typing.png")
        assert len(self.typing_exams) == 13 and self.typing_choice == "exam:en-letters"
        assert not self.typing_settings.get_visible()
        yield from NativeMixed.os_layout("EN")
        yield from self.activate_button(self.typing_rows[self.typing_choice])
        assert self.state["isExam"] and not self.guide.get_mapped()
        assert not any(control.get_mapped() for control in self.hint_buttons.values())
        yield from self.chord("F4")
        assert not self.guide.get_mapped() and self.state["errors"] == 0
        yield from self.wait_for_timer_tick()
        assert self.state["waitingForInput"] and self.state["seconds"] == 0
        yield from self.type_words(self.state["progressTotal"])
        assert "Экзамен сдан" in labels(self.page)
        yield from self.chord("Esc")
        assert self.typing_exams["exam:en-letters"]["passed"]
        self.exam_language.set_selected(2)
        yield from self.activate_button(self.typing_rows["exam:mixed-note"])
        assert self.state["bilingual"] and self.typing_layout_hint.get_mapped()
        yield from self.chord("Esc")
        yield from self.activate_button(self.practice_finish)
        assert self.workout is None and self.result_kind is None and self.typing_section == "exams"
        assert self.window.get_focus() is self.typing_rows["exam:mixed-note"]
        assert self.typing_exams["exam:mixed-note"]["attempts"] == 0
        print("PASS keyboard-only Live and typing exams, pass boundary, pause, feedback, replay catalog and early exit.")


if __name__ == "__main__":
    app = ExamWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
