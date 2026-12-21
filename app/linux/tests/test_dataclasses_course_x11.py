"""Actual GTK path from the catalog through assessment, proof frames and re-entry."""
import json
import os
from pathlib import Path
import traceback

from test_preview2_native import QA, out
from gi.repository import GLib, Gtk
from test_dataclasses_course import REVIEWED, SOLUTIONS
from course_data import CourseProgress
from course_runner import runtime_ready
from practice_widgets import ReferenceGlyph

PRACTICE = "intro_capture_fix"
INDEPENDENT = json.loads(Path(os.environ["COURSE_QA_INDEPENDENT"]).read_text(encoding="utf-8")) if os.environ.get("COURSE_QA_INDEPENDENT") else {}


def solution_for(step):
    return (INDEPENDENT.get(step) or SOLUTIONS[step]).strip() + "\n"


class CourseWindowTest(QA):
    def __init__(self):
        super().__init__()
        self.window_size = (int(os.environ.get("COURSE_QA_WIDTH", "1180")), int(os.environ.get("COURSE_QA_HEIGHT", "880")))

    def capture(self, name):
        self.capture_widget_png(out / name, self.window)

    def status(self):
        child = self.course_view.feedback.get_first_child()
        return child.get_label() if child else ""

    def wait_result(self):
        for _ in range(750):
            if not self.course_view.running:
                return
            yield
        raise AssertionError("Исполнитель не ответил из окна курса.")

    def select_step(self, step_id):
        academy = self.course_view
        module, index = academy.positions[step_id]
        assert academy.current[0] == module
        if academy.paper and academy.narrow:
            # The numbered strip is hidden on compact screens. Use the
            # visible arrows and verify every keyboard transition.
            start = academy.current[1]
            direction = 1 if index > start else -1
            for current in range(start, index, direction):
                controls = academy.compact.get_first_child().get_first_child()
                arrow = controls.get_last_child() if direction > 0 else controls.get_first_child()
                assert arrow.get_mapped() and arrow.grab_focus()
                yield from self.chord("Enter")
                assert academy.current == (module, current + direction)
        else:
            chip = academy.focused_chip.get_parent().get_first_child()
            for _ in range(index):
                chip = chip.get_next_sibling()
            assert chip and chip.get_mapped() and chip.grab_focus()
            yield from self.chord("Enter")
        assert academy.step["id"] == step_id

    def text_views(self, widget):
        if isinstance(widget, Gtk.TextView):
            buffer = widget.get_buffer()
            yield buffer.get_text(*buffer.get_bounds(), True)
        child = widget.get_first_child()
        while child is not None:
            yield from self.text_views(child)
            child = child.get_next_sibling()

    def advance(self):
        try:
            next(self.steps)
            return GLib.SOURCE_CONTINUE
        except StopIteration:
            pass
        except Exception:
            traceback.print_exc()
            self.smoke_failure = True
            try:
                self.failure_image()
            except Exception:
                traceback.print_exc()
        self.quit()
        return GLib.SOURCE_REMOVE

    def open_course(self):
        self.navigate("dashboard")
        for _ in range(12):
            yield
        self.focus_window()
        self.navigation_menu.popup()
        for _ in range(10):
            yield
        updates = self.utility_actions["updates"]
        item = self.course_menu_item
        assert updates.get_mapped() and updates.grab_focus()
        yield from self.chord("Tab")
        assert item.get_mapped() and item.has_focus()
        icon = item.get_child().get_first_child()
        assert isinstance(icon, ReferenceGlyph) and icon.name == "book"
        assert icon.get_mapped() and not icon.get_can_target()
        yield from self.chord("Shift+Tab")
        assert updates.has_focus()
        yield from self.chord("Tab")
        assert item.has_focus()
        yield from self.chord("Enter")
        assert self.mode == "dataclasses-course"

    def exercise(self):
        self.ui_scale.set_percent(int(os.environ.get("COURSE_QA_SCALE", "100")))
        yield from self.open_course()
        assert runtime_ready()
        academy = self.course_view
        for _ in range(10):
            yield
        if os.environ.get("COURSE_QA_INDEX_ONLY"):
            self.capture("00-course-index.png")
            return
        assert academy.current is None
        first = academy.content.get_first_child()
        assert first.get_label() == "От словаря к dataclass"
        if os.environ.get("COURSE_QA_PRIOR_COMPLETE"):
            assert academy.total == 107 and academy.count() == 90
            assert academy.progress_label.get_label() == "90 / 107"
            added = {key for key in academy.positions if key.startswith("config_first_")}
            assert set(academy.positions) - academy.progress.passed == added | {"piling52_audit_migration"}
            assert academy.start_button.get_label() == "Продолжить"
            self.capture("00-carried-completion.png")
            print("PASS a completed 3.4.2 course retains all 90 steps; only newly authored steps are open.", flush=True)
            return
        start = academy.start_button
        start.grab_focus()
        yield from self.chord("Enter")
        if os.environ.get("COURSE_QA_RESTART"):
            resume = os.environ.get("COURSE_QA_RESUME_ID", PRACTICE)
            assert academy.step["id"] == resume
            assert resume in academy.progress.passed
            assert academy.editor.value() == solution_for(resume)
            print("PASS course resumed after a new application process", flush=True)
            return
        assert academy.step["id"] == "config_first_start"
        for _ in range(10):
            yield
        self.capture("01-theory.png")
        academy.next_button.grab_focus()
        yield from self.chord("Enter")
        assert academy.step["id"] == "config_first_same_output"
        assert "config_first_start" in academy.progress.passed
        yield from self.select_step("intro_two_runs")
        academy.next_button.grab_focus()
        yield from self.chord("Enter")
        assert academy.step["id"] == "config_first_pair" and "intro_two_runs" in academy.progress.passed
        assert not academy.editor.value().strip()
        for _ in range(10): yield
        self.capture("02-pair.png")
        yield from self.select_step("config_first_film")
        assert not academy.editor.value().strip()
        for _ in range(10): yield
        self.capture("03-film.png")
        yield from self.select_step("intro_self")
        for _ in range(10):
            yield
        area = academy.scroll.get_vadjustment()
        assert area.get_upper() > area.get_page_size()
        assert "Каштанка (64 с.)\nКаштанка (64 с.)\nКаштанка (80 с.)" in self.text_views(academy.content)
        self.capture("01a-long-theory.png")
        yield from self.select_step("intro_q_self")
        academy.choice_buttons[0].set_active(True)
        academy.check_button.grab_focus()
        yield from self.chord("Enter")
        assert self.status() == "Не совпало"
        assert "Изменение a.pages" in academy.feedback.get_first_child().get_next_sibling().get_text()
        self.capture("02-wrong-answer.png")
        academy.choice_buttons[1].set_active(True)
        academy.check_button.grab_focus()
        yield from self.chord("Enter")
        assert self.status() == "Верно"
        assert not academy.check_button.get_sensitive() and academy.next_button.has_css_class("dc-primary")
        self.capture("03-correct-answer.png")
        yield from self.select_step(PRACTICE)
        solution = solution_for(PRACTICE)
        academy.editor.set_value(solution + "\n" + academy.step["sample"])
        academy.editor.focus()
        yield from self.chord("Ctrl+Shift+Enter")
        yield from self.wait_result()
        assert self.status() == "Вывод программы"
        assert PRACTICE not in academy.progress.passed
        assert academy.step["sample_output"] in self.text_views(academy.feedback)
        self.capture("04a-run-output.png")
        academy.editor.set_value("print(")
        academy.editor.focus()
        yield from self.chord("Ctrl+Enter")
        yield from self.wait_result()
        assert self.status() == "Выполнение остановлено"
        assert "SyntaxError" in academy.footer_status.get_label()
        for _ in range(10):
            yield
        self.capture("04-syntax-error.png")
        academy.editor.set_value(academy.step["starter"])
        academy.editor.focus()
        yield from self.chord("Ctrl+Enter")
        yield from self.wait_result()
        assert self.status() == "Выполнение остановлено"
        assert "не принимает fs" in academy.feedback.get_first_child().get_next_sibling().get_text()
        self.capture("04a-constructor-error.png")
        academy.editor.set_value(solution.replace("/ self.fs", "/ 4"))
        academy.editor.focus()
        yield from self.chord("Ctrl+Enter")
        yield from self.wait_result()
        assert self.status() == "Решение пока не принято"
        assert "частоту текущего объекта" in academy.feedback.get_first_child().get_next_sibling().get_text()
        self.capture("04b-diagnosis.png")
        academy.editor.set_value(solution)
        academy.editor.focus()
        yield from self.chord("Ctrl+Enter")
        yield from self.wait_result()
        for _ in range(25):
            yield
        assert self.status() == "Решение принято"
        assert not academy.check_button.get_sensitive() and academy.next_button.has_css_class("dc-primary")
        self.capture("05-accepted-code.png")
        actual_draft = academy.editor.value()
        academy.go_home()
        restored = CourseProgress()
        assert restored.current == PRACTICE
        assert PRACTICE in restored.passed
        assert restored.drafts[PRACTICE] == actual_draft
        yield from self.open_course()
        self.course_view.show_step(*self.course_view.positions[PRACTICE])
        assert self.course_view.editor.value() == actual_draft
        if self.window_size[0] <= 960:
            assert self.course_view.content.get_width() <= 880
        print("PASS course entry, X11 keyboard, theory, wrong/correct answers, real WASI syntax/pass, draft and progress", flush=True)
        if os.environ.get("COURSE_QA_FULL"):
            yield from self.final_project()

    def final_project(self):
        academy = self.course_view
        assert len(academy.lessons) == 10
        academy.show_index()
        entry = academy.lesson_entries["piling-5-2"]
        for _ in range(10):
            yield
        assert entry.grab_focus()
        yield from self.chord("Enter")
        assert academy.current[0] == 9
        assert academy.step["kind"] == "theory"
        self.capture("06-final-project-theory.png")
        lesson = academy.lessons[academy.current[0]][2]
        practices = [step for step in lesson["steps"] if step["kind"] == "code"]
        assert len(practices) == 4 and practices[-1]["id"] == "piling52_audit_migration"
        for step in practices:
            yield from self.select_step(step["id"])
            if step["id"] == "piling52_audit_migration":
                mistake = REVIEWED[step["id"]]["misconceptions"][0]
                academy.editor.set_value(mistake["source"])
                academy.editor.focus()
                yield from self.chord("Ctrl+Enter")
                yield from self.wait_result()
                assert self.status() == "Решение пока не принято"
                assert step["id"] not in academy.progress.passed
                detail = academy.feedback.get_first_child().get_next_sibling().get_text()
                expected_case = next(check for check in step["checks"] if check["label"] == mistake["failed_check"])
                assert expected_case["label"] in detail
                assert expected_case["feedback"].replace("`", "").replace("**", "") in detail
                assert any("Получено:" in text and "Ожидалось:" in text for text in self.text_views(academy.feedback))
                for _ in range(10):
                    yield
                self.capture("07a-capstone-first-difference.png")
            academy.editor.set_value(solution_for(step["id"]))
            academy.editor.focus()
            yield from self.chord("Ctrl+Enter")
            yield from self.wait_result()
            for _ in range(12):
                yield
            assert self.status() == "Решение принято", (step["id"], self.status())
            assert step["id"] in academy.progress.passed
        self.capture("07-final-project-accepted.png")
        final = practices[-1]["id"]
        academy.go_home()
        restored = CourseProgress()
        assert restored.current == final and final in restored.passed
        assert restored.drafts[final] == solution_for(final)
        print(f"PASS complete catalog, {len(practices)} final project assessments, durable result: {final}", flush=True)


if __name__ == "__main__":
    app = CourseWindowTest()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
