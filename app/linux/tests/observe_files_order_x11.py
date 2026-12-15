"""Ordinary keyboard entry, production deals and disposable X11 profile."""
import subprocess
from test_field_selection_x11 import FileSelectionWindow
from test_preview2_native import QA


class OrderWindow(FileSelectionWindow):
    production = True
    def __init__(self):
        super().__init__()
        self.window_size = (1672, 941)

    def launch(self, desktop, number):
        yield from self.tab_to_card(self.home_cards[desktop])
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from self.choose_one_assignment()
        yield from self.tab_to_card(self.selection_training_cards[f"field-{desktop}-{number:02}"])
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        yield from self.until(lambda: self.selection.canvas.desktop.get_mapped())
        assert self.live["solved"] == 0

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        yield from QA.chord(self, "LAlt+1")
        yield from self.until(lambda: self.mode == "home")
        assert self.lab_desktop_profile() == "ubuntu"
        for scale in (100, 125):
            self.desktop_theme(scale == 125)
            self.ui_scale.set_percent(scale)
            yield from self.until(lambda: abs(self.ui_scale.factor - scale / 100) < .01)
            print("Folder run", scale, self.ui_scale.factor, flush=True)
            for number in (8, 9):
                yield from self.ubuntu_toolbar(number, scale)
        yield from self.shrink_to_compact()
        yield from self.ubuntu_toolbar(8, "compact")


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = OrderWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
