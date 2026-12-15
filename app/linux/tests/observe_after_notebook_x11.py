"""Observe section shortcuts before and after the packaged notebook route."""
import subprocess
from observe_sections_x11 import NavigationSampler
from qa_night_express_x11 import DispatchWindow


class SectionReturn(NavigationSampler, DispatchWindow):
    def exercise(self):
        yield from DispatchWindow.exercise(self)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = SectionReturn()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
