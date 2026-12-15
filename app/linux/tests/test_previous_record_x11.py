"""Read a real 2.9.0 record from the card, complete today's exercise, reopen it."""
from contextlib import closing
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from unittest.mock import patch

from test_editor_workshop import gestures
from test_preview2_native import QA
from test_profile_upgrade import ProfileUpgrade, Engine
from test_selection_live_x11 import EditorWindow


class PreviousRecord(EditorWindow):
    production = True

    def __init__(self):
        super().__init__()
        self.window_size = (1190, 675)

    def exercise(self):
        visit = os.environ["RECORD_VISIT"]
        self.focus_window()
        yield from self.os_layout("EN")
        assert self.mode == "dashboard" and self.smoke is None
        yield from self.tab_to_card(self.dashboard_cards["home"])
        yield from self.until(lambda: self.mode == "home")
        yield from self.tab_to_card(self.home_cards["code"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        yield from self.choose_one_assignment()
        yield from self.chord("LCtrl+F")
        for char in "ctrl+shift+m":
            yield from self.chord("LShift+=" if char == "+" else char.upper())
        yield from QA.chord(self, "Enter")
        card = self.selection_training_cards["diagnostics"]
        yield from self.until(card.has_focus)
        yield from self.proof(visit, 100)
        self.inside(card)
        lines = [w.get_label() for w in card.get_child() if w.has_css_class("workshop-card-detail")]
        print("Legacy marker", visit, lines, flush=True)
        prior, = [line for line in lines if line.startswith("Прежний урок F8")]
        assert "100% · ошибок 0 · " in prior and prior.endswith(" с")
        assert prior in card.get_tooltip_text()
        assert len(lines) == (2 if visit == "reopen" else 1)
        assert (visit == "reopen") == any(line.startswith("Рекорд") for line in lines)
        for label in card.get_child():
            if label.has_css_class("workshop-card-detail"):
                self.inside(label)
                assert not label.get_layout().is_ellipsized()
        if visit == "reopen":
            return
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        view = self.selection
        assert view.state["lessonId"] == "diagnostics"
        assert not view.previous_best
        for step in range(20):
            for keys in gestures(view.state, "ubuntu"):
                yield from self.chord(keys)
            assert view.state["solved"] == step + 1, view.state["task"]
        assert view.state["report"]["newRecord"] and view.state["report"]["saved"]
        yield from self.proof("new-record", 100)
        print("PASS separate personal best for the Problems lesson", flush=True)


def run():
    if "RECORD_VISIT" in os.environ:
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        app = PreviousRecord()
        status = app.run([])
        raise SystemExit(1 if app.smoke_failure else status)
    # Only seed a new temporary home. Both engines use their normal storage path.
    test = ProfileUpgrade()
    with tempfile.TemporaryDirectory() as home, patch.dict(
            os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home, NABIRASHKA_DEV_PROFILE=""):
        with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(test.old_engine(Path(home), "2.9.0"))), closing(Engine()) as old:
            old.call("configure", layout="EN", platform="linux")
            record = test.finish_workshop(old, "diagnostics", legacy=True)
            print("Saved on 2.9.0", record, flush=True)
        for visit in ("initial", "reopen"):
            subprocess.run([sys.executable, "-B", __file__], env=os.environ | {"RECORD_VISIT": visit},
                           check=True, timeout=60)


if __name__ == "__main__":
    run()
