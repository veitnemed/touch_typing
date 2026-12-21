"""Navigate and check the rich lesson reader in the packaged native GTK window."""
import os

import gi

gi.require_version("Gtk", "4.0")
from gi.repository import Gtk

from course_data import validate_lesson
from test_dataclasses_course_x11 import CourseWindowTest, REVIEWED, solution_for


FIXTURE = [
    {"type": "p", "text": "В этом примере **параметры** вынесены в `Sampling`. "
                          "У двух прогонов одинаковые имена полей, но независимые значения."},
    {"type": "ol", "items": ["Назовите поля до создания объекта.", "Сравните полученные настройки."]},
    {"type": "h", "text": "Где хранятся входные данные"},
    {"type": "table", "caption": "Два способа представления настроек",
     "headers": ["Запись", "Что видно до запуска", "Когда проверить"],
     "rows": [["`settings['fs']`", "Ключ хранится в словаре, и опечатку можно заметить только при обращении.",
               "На входе проверьте наличие ключей и их значения."],
              ["`settings.fs`", "Аннотация и имя лежат рядом: редактор может предложить подсказку, пока вы печатаете.",
               "Явная проверка не заменяется подсказкой редактора."],
              ["`replace(settings, fs=8)`", "Новый объект оставляет исходные параметры на месте, но вложенные значения нужно рассматривать отдельно.",
               "Сравните значения обоих объектов перед расчётом."]]},
    {"type": "note", "label": "Важно", "tone": "warning",
     "text": "Аннотация `float` сама не проверяет входное значение. Код ниже печатает число; "
             "после него можно сравнить ожидаемый и полученный вывод."},
    {"type": "ul", "items": ["Сравните входы.", "Пересчитайте зависимые значения."]},
    {"type": "code", "text": "from dataclasses import dataclass\n\n@dataclass\nclass Sampling:\n    fs: float\n\nprint(Sampling(8).fs)"},
    {"type": "output", "text": "8"},
]


def children(widget):
    yield widget
    child = widget.get_first_child()
    while child is not None:
        yield from children(child)
        child = child.get_next_sibling()


def styled(widget, name):
    return [child for child in children(widget) if child.has_css_class(name)]


class ReaderWindowTest(CourseWindowTest):
    def __init__(self):
        super().__init__()
        self.window_size = (int(os.environ.get("COURSE_QA_WIDTH", "960")),
                            int(os.environ.get("COURSE_QA_HEIGHT", "600")))

    def authored_lesson(self):
        academy = self.course_view
        target = "piling41_constructor"
        lesson_index, step_index = academy.positions[target]
        lesson = academy.lessons[lesson_index][2]
        entry = academy.lesson_entries[lesson["id"]]
        assert entry.grab_focus()
        yield from self.chord("Enter")
        if academy.current[1] != step_index:
            yield from self.select_step(target)
        assert academy.step["id"] == target
        document = styled(academy.content, "dc-document")[0]
        table = styled(document, "dc-table")[0]
        cells = styled(table, "dc-table-data")
        longest = max(cells, key=lambda cell: len(cell.get_text()))
        assert longest.grab_focus()
        yield from self.chord("Ctrl+A")
        for _ in range(10):
            yield
        assert longest.has_focus() and longest.get_selection_bounds()
        assert table.get_width() <= academy.content.get_width() <= (1024 if academy.narrow else 840)
        if self.window_size[0] <= 960:
            assert longest.get_layout().get_line_count() > 1
        self.capture("reader-04-authored-table.png")
        console = next(view for view in styled(document, "dc-console")
                       if view.get_buffer().get_text(*view.get_buffer().get_bounds(), True)
                       == "Декоратор остановил объявление")
        assert console.grab_focus()
        for _ in range(10):
            yield
        self.capture("reader-05-authored-code-output.png")
        print("PASS native lesson 4.1: selected cell, wrapping and printed decorator result.", flush=True)

    def exercise(self):
        yield from self.open_course()
        if os.environ.get("COURSE_QA_AUTHORED"):
            yield from self.authored_lesson()
            return
        academy = self.course_view
        first = academy.positions["config_first_start"]
        lesson = academy.lessons[first[0]][2]
        step = lesson["steps"][first[1]]
        academy.start_button.grab_focus()
        yield from self.chord("Enter")
        assert academy.current == first
        authored = styled(academy.content, "dc-body")
        assert any("Сколько страниц в «Каштанке»" in widget.get_text() for widget in authored)
        assert "64" in self.text_views(academy.content)
        assert any("print(book['pages'])" in text for text in self.text_views(academy.content))
        self.capture("reader-00-config-first.png")
        academy.show_index()
        # Exercise all new block types even with older course data. This never
        # writes content to the package or replaces a user's stored course.
        validate_lesson(dict(lesson, steps=[dict(step, blocks=FIXTURE)]))
        step["blocks"] = FIXTURE
        academy.start_button.grab_focus()
        yield from self.chord("Enter")
        assert academy.current == first and not self.window.has_css_class("reference-light")
        for _ in range(10):
            yield

        document = styled(academy.content, "dc-document")[0]
        paragraphs = styled(document, "dc-body")
        assert paragraphs[0].get_text().startswith("В этом примере параметры вынесены в Sampling.")
        assert "DejaVu Sans Mono" in paragraphs[0].get_label()
        assert "line-height" in paragraphs[0].get_attributes().to_string()
        assert len(styled(document, "dc-list-item")) == 4
        assert styled(document, "dc-callout-warning")[0].get_mapped()
        assert len(styled(document, "dc-theory-heading")) == 1
        table = styled(document, "dc-table")[0]
        headers = styled(table, "dc-table-head")
        cells = styled(table, "dc-table-data")
        assert len(headers) == 3 and len(cells) == 9
        assert sum(cell.has_css_class("dc-table-col-rule") for cell in (*headers, *cells)) == 8
        longest = max(cells, key=lambda cell: len(cell.get_text()))
        assert longest.get_layout().get_line_count() > 1, longest.get_text()
        assert table.get_width() <= academy.content.get_width() <= (1024 if academy.narrow else 840)
        h = academy.scroll.get_hadjustment()
        assert h.get_upper() - h.get_page_size() <= 1

        area = academy.scroll.get_vadjustment()
        assert academy.scroll.grab_focus()
        area.set_value(0)
        yield from self.chord("PageDown")
        assert area.get_value() > 0
        yield from self.chord("PageUp")
        assert area.get_value() == 0
        self.capture("reader-01-theory.png")
        assert longest.grab_focus() and longest.get_selectable()
        yield from self.chord("Ctrl+A")
        bounds = longest.get_selection_bounds()
        assert bounds and bounds[-1] > bounds[-2], bounds
        assert longest.has_focus() and self.window.get_focus_visible()
        for _ in range(10):
            yield
        ok, visible = longest.compute_bounds(academy.content)
        assert ok
        geometry = (visible.get_y(), visible.get_height(), area.get_value(), area.get_page_size())
        assert area.get_value() - 2 <= visible.get_y(), geometry
        assert visible.get_y() + visible.get_height() <= area.get_value() + area.get_page_size() + 2, geometry
        self.capture("reader-02-table-selection.png")

        output = styled(document, "dc-console")[0]
        python = styled(document, "dc-code")[0]
        assert isinstance(output, Gtk.TextView) and not output.get_editable()
        assert output.get_wrap_mode() == Gtk.WrapMode.WORD_CHAR
        code = python.get_buffer()
        assert code.get_start_iter().has_tag(code.get_tag_table().lookup("keyword"))
        assert output.get_buffer().get_tag_table().get_size() == 0
        assert len(styled(document, "dc-example-output")) == 1
        assert output.grab_focus()
        for _ in range(10):
            yield
        self.capture("reader-03-code-output.png")
        assert academy.next_button.grab_focus()
        yield from self.chord("Enter")
        assert academy.step["id"] == "config_first_same_output"
        assert lesson["steps"][0]["id"] in academy.progress.passed
        assert academy.scroll.get_vadjustment().get_value() == 0
        yield from self.select_step("config_first_dictionary")
        attempt = REVIEWED["config_first_dictionary"]["misconceptions"][0]
        academy.editor.set_value(attempt["source"])
        academy.editor.focus()
        yield from self.chord("Ctrl+Enter")
        yield from self.wait_result()
        assert self.status() == "Решение пока не принято", self.status()
        assert attempt["failed_check"] in academy.feedback.get_first_child().get_next_sibling().get_text()
        academy.editor.set_value(solution_for("config_first_dictionary"))
        academy.editor.focus()
        yield from self.chord("Ctrl+Enter")
        yield from self.wait_result()
        assert self.status() == "Решение принято", self.status()
        assert "config_first_dictionary" in academy.progress.passed
        self.capture("reader-06-dictionary-accepted.png")
        print("PASS rich reader: light theme, code/output, lists, callout, table wrap and keyboard selection, "
              "PageDown/PageUp, next step and retained progress.", flush=True)


if __name__ == "__main__":
    app = ReaderWindowTest()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
