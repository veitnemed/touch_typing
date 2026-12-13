"""Complete source-revision workday through physical X11 keyboard events."""
import os
import subprocess
from pathlib import Path
from test_field_live_x11 import FieldWindow
from test_field_assignments import guided

class Workday(FieldWindow):
    def exercise(self):
        out = Path(os.environ["TOUCH_TYPING_QA_OUTPUT"])
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            self.navigate("home"); self.open_reference_module("workday")
            for _ in range(20): yield
            self.live_practice_seconds = 0
            self.navigate("selection-live", selection_id="field-workday-05")
            for _ in range(20): yield
            view = self.selection
            assert view and view.state and not view.demo_active
            self.focus_window()
            captured = set()
            trace = []
            for step in range(150):
                state = view.state
                for win in (state.get("scene") or {}).get("windows", []):
                    mail = (win.get("fieldPage") or {}).get("mail") or {}
                    if win.get("active") and mail:
                        tag = "selection" if mail.get("start") != mail.get("end") and mail.get("editLine", -1) >= 0 else "caret" if mail.get("editLine", -1) >= 0 else "attachments"
                        if tag == "attachments" and not mail.get("attachments"):
                            continue
                        if tag not in captured:
                            self.capture_widget_png(out / f"workday-{tag}-{scale}.png")
                            captured.add(tag)
                if state.get("finished"): break
                sequence = guided(state)
                active_mail = next((((w.get("fieldPage") or {}).get("mail") or {}) for w in (state.get("scene") or {}).get("windows", []) if w.get("active")), {})
                trace.append((state.get("hint"), sequence, active_mail.get("start"), active_mail.get("end"), active_mail.get("lines"), state.get("clipboard")))
                yield from self.sequence(*sequence)
                assert not view.state.get("failed"), (view.state.get("task"), view.state.get("feedback"))
            assert view.state.get("finished"), (view.state.get("task"), trace[-12:])
            assert {"caret", "selection", "attachments"} <= captured, captured
        print("PASS workday source revision with real keyboard", flush=True)

if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = Workday(); code = app.run([])
    raise SystemExit(1 if app.smoke_failure else code)
