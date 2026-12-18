"""Actual GTK path from the catalog through assessment, proof frames and re-entry."""
import os
import traceback

from gi.repository import GLib

from test_preview2_native import QA, out
from test_dataclasses_course import SOLUTIONS
from course_data import CourseProgress
from course_runner import runtime_ready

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

    def exercise(self):
        self.navigate("home")
        for _ in range(12):
            yield
        self.focus_window()
        assert self.course_entry.get_mapped()
        self.course_entry.grab_focus()
        yield from self.chord("Enter")
        assert self.mode == "dataclasses-course"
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
        start = first.get_next_sibling().get_next_sibling().get_next_sibling().get_first_child()
        start.grab_focus()
        yield from self.chord("Enter")
        if os.environ.get("COURSE_QA_RESTART"):
            assert academy.step["id"] == "sampling_decl"
            assert "sampling_decl" in academy.progress.passed
            assert academy.editor.value() == SOLUTIONS["sampling_decl"].strip() + "\n"
            print("PASS course resumed after a new application process", flush=True)
            return
        assert academy.step["id"] == "why"
        for _ in range(10):
            yield
        self.capture("01-theory.png")
        academy.next_button.grab_focus()
        yield from self.chord("Enter")
        assert academy.step["id"] == "typo" and "why" in academy.progress.passed
        academy.choice_buttons[1].set_active(True)
        academy.check_button.grab_focus()
        yield from self.chord("Enter")
        assert self.status() == "Не совпало"
        self.capture("02-wrong-answer.png")
        academy.choice_buttons[2].set_active(True)
        academy.check_button.grab_focus()
        yield from self.chord("Enter")
        assert self.status() == "Верно"
        assert not academy.check_button.get_sensitive() and academy.next_button.has_css_class("dc-primary")
        self.capture("03-correct-answer.png")
        academy.focused_chip.get_parent().get_last_child().grab_focus()
        yield from self.chord("Enter")
        assert academy.step["id"] == "sampling_decl"
        academy.editor.set_value("print(6 * 7)")
        academy.editor.focus()
        yield from self.chord("Ctrl+Shift+Enter")
        yield from self.wait_result()
        assert self.status() == "Вывод программы"
        assert "sampling_decl" not in academy.progress.passed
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
        academy.editor.set_value(SOLUTIONS["sampling_decl"].strip() + "\n")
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
        assert restored.current == "sampling_decl"
        assert "sampling_decl" in restored.passed
        assert restored.drafts["sampling_decl"] == actual_draft
        self.course_entry.emit("clicked")
        self.course_view.show_step(0, 7)
        assert self.course_view.editor.value() == actual_draft
        if self.window_size[0] <= 960:
            assert self.course_view.content.get_width() <= 880
        print("PASS course entry, X11 keyboard, theory, wrong/correct answers, real WASI syntax/pass, draft and progress", flush=True)


if __name__ == "__main__":
    app = CourseWindowTest()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
