"""Paired Windows / GTK visual evidence, using the ordinary packaged menu."""
import os
from test_dataclasses_course_x11 import CourseWindowTest


class Capture(CourseWindowTest):
    def exercise(self):
        self.ui_scale.set_percent(100)
        yield from self.open_course()
        reader = self.course_view
        for _ in range(10):
            yield
        self.capture("catalog.png")
        for n, position in enumerate(reader.positions.values(), 1):
            reader.show_step(*position)
            for _ in range(5):
                yield
            self.capture(f"{n:03}.png")
            if n in (1, 4, 6, 11, 31, 72, 106, 110):
                adj = reader.scroll.get_vadjustment()
                adj.set_value(adj.get_upper())
                for _ in range(5):
                    yield
                self.capture(f"{n:03}-end.png")
        assert n == 110


if __name__ == "__main__":
    app = Capture()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
