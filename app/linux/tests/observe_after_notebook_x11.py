"""Short real catalog transitions with and without the editor."""
import subprocess
from observe_sections_x11 import NavigationSampler
from test_preview2_native import QA


class SectionReturn(NavigationSampler):
    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        yield from QA.chord(self, "LAlt+1")
        yield from self.until(lambda: self.mode == "home")
        yield from self.tab_to_card(self.home_cards["code"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from self.choose_one_assignment()
        yield from self.tab_to_card(self.express_card)
        yield from self.until(lambda: self.mode == "selection-live")
        yield from self.chord("LCtrl+Enter")
        assert self.selection.state["solved"] == 1
        for chord in ("Esc", "Left", "Enter"):
            yield from QA.chord(self, chord)
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "home")
        for n, key in enumerate(("LAlt+2", "LAlt+1", "LAlt+1", "LAlt+0", "LAlt+1")):
            if n == 1:
                self.ui_scale.set_percent(125)
                yield from self.os_layout("EN")
            yield from QA.chord(self, key)
            print("Section return", key, self.mode, sorted(self.control_keycodes), sorted(self.physical_keyboard.down), flush=True)
            yield from self.proof("return-" + str(n), 125)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = SectionReturn()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
