"""Follow the path in the real search output using the terminal keyboard."""
import os
import posixpath
import re
import subprocess

from test_field_basics_x11 import BasicsWindow, QA
from test_selection_live_x11 import EditorWindow


class LookupWindow(BasicsWindow):
    def call(self, operation, **payload):
        if operation == "selection-start":
            # The first two commands use one file. Reuse the command, not F1.
            return EditorWindow.call(self, operation, **dict(payload, seed=1176))
        return super().call(operation, **payload)

    @staticmethod
    def terminal_horizontal(view):
        desktop = view.canvas.desktop
        active = next(w for w in desktop.scene['windows'] if w.get('active'))
        key = ('terminal', active.get('id'), active.get('activeTerminalId'))
        return desktop.field_scroll.get(key, 0)

    def exercise(self):
        self.focus_window()
        for desktop, scale in (("ubuntu", 100), ("windows", 125)):
            windows = desktop == "windows"
            scale = int(os.getenv("FIELD_SCALE", scale))
            self.ui_scale.set_percent(scale)
            yield from self.os_layout("EN")
            yield from QA.chord(self, "LAlt+1")
            yield from self.until(lambda: self.mode == "home")
            yield from self.activate(self.live_os_choices[desktop])
            yield from self.until(lambda: self.lab_desktop_profile() == desktop)
            yield from self.tab_to_card(self.home_cards["terminal"])
            yield from self.until(lambda: self.mode == "selection-catalog")
            yield from self.choose_one_assignment()
            yield from self.activate(self.terminal_course_choices["basics"])
            yield from self.tab_to_card(self.selection_training_cards["field-basics-07"])
            yield from self.until(lambda: self.mode == "selection-live")
            view = self.selection
            first = view.state["coach"]["command"]
            assert "FREE" in first, first
            yield from self.proof(f"{desktop}-search", scale)
            yield from self.text_line(view, first)
            assert view.state["solved"] == 1 and not view.state["coach"]["command"]
            yield from self.chord("Up")
            assert view.state["input"] == first
            yield from self.chord("F7")
            yield from self.until(lambda: view.demo_active)
            yield from self.chord("F7")
            assert view.state["input"] == first and view.state["solved"] == 1
            if windows:
                yield from self.chord("LCtrl+Backspace")
            else:
                yield from self.sequence("LCtrl+A", "LAlt+F", "LAlt+F", "LCtrl+W")
            token = re.search(r"со словом (\w+)", view.state["task"])[1]
            yield from self.sequence(*["LShift+" + ch for ch in token])
            assert view.state["input"] == first.replace("FREE", token)
            yield from self.chord("Enter")
            assert view.state["solved"] == 2, view.state["feedback"]
            third = view.state["coach"]["command"]
            yield from self.enter_without_submit(view, third)
            for _ in range(8): yield
            before_scroll = self.terminal_horizontal(view)
            if windows and self.window.get_width() < 1100:
                assert before_scroll > 0, (third, before_scroll)
            yield from self.proof(f"{desktop}-long-input", scale)
            yield from self.chord("Enter")
            assert not view.state["failed"]
            for _ in range(8): yield
            assert view.state["solved"] == 3 and not view.state["coach"]["command"]
            after_scroll = self.terminal_horizontal(view)
            print('PROMPT SCROLL',desktop,'before',before_scroll,'after',after_scroll,flush=True)
            assert after_scroll == 0, (desktop, before_scroll, after_scroll)
            line = next(s for s in reversed(view.state["history"]) if "квитанция:" in s)
            stamp, receipt = re.search(r"отметка: «([^»]+)»; квитанция: «([^»]+)»", line).groups()
            path = posixpath.relpath(receipt.replace("\\", "/"), "Downloads")
            query = (f"Select-String -LiteralPath '{path}' -Pattern '{stamp}' -SimpleMatch"
                     if windows else f"grep -F '{stamp}' '{path}'")
            yield from self.proof(f"{desktop}-receipt", scale)
            yield from self.text_line(view, query)
            assert view.state["solved"] == 4 and view.state["saved"] and view.state["finished"]
            yield from self.proof(f"{desktop}-matched", scale)
            yield from QA.chord(self, "Esc")
            yield from self.until(lambda: self.mode == "selection-catalog")
            yield from QA.chord(self, "Esc")
            yield from self.until(lambda: self.mode == "home")
            yield from QA.chord(self, "LAlt+2")
            print(f"PASS {desktop} search, history edit, F7, literal stamp, saved result", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = LookupWindow()
    app.run([])
    raise SystemExit(1 if app.smoke_failure else 0)
