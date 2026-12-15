"""Capture real GTK Live surfaces and verify F7 is optional in X11."""
import os
import subprocess
from pathlib import Path
from test_preview2_native import QA

class LiveVisual(QA):
    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.getenv("VISUAL_COMPACT") else (1672, 941)

    def exercise(self):
        out = Path(os.environ["TOUCH_TYPING_QA_OUTPUT"])
        modes = ("selection-tabs", "field-code-02", "field-chrome-01", "field-terminal-01",
                 "field-ubuntu-01", "field-windows-01", "field-workday-01", "field-circle-03", "night-express")
        if os.getenv("VISUAL_CIRCLE_ONLY"):
            modes = ("field-circle-03",)
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            self.navigate("home")
            for _ in range(15): yield
            self.capture_widget_png(out / f"home-{scale}.png")
            for ident in modes:
                self.navigate("home")
                self.library["desktopProfile"] = "windows" if ident == "field-windows-01" else "ubuntu"
                module = ident.split("-")[1] if ident.startswith("field-") else "code"
                self.open_reference_module(module)
                for _ in range(10): yield
                self.navigate("selection-live", selection_id=ident)
                for _ in range(20): yield
                view = self.selection
                assert view.state and not view.demo_active, ident
                self.capture_widget_png(out / f"{ident}-{scale}.png")
                self.focus_window()
                yield from self.chord("F7")
                assert view.demo_active, ident
                self.capture_widget_png(out / f"{ident}-demo-{scale}.png")
                demo = view.demo
                final = len(demo.steps) - 1
                middle = max(1, final // 2)
                while demo.active and demo.index < middle: yield
                if demo.active:
                    self.capture_widget_png(out / f"{ident}-demo-middle-{scale}.png")
                while demo.active and demo.index < final: yield
                if demo.active:
                    self.capture_widget_png(out / f"{ident}-demo-end-{scale}.png")
                    yield from self.chord("F7")
                assert not view.demo_active, ident
                self.capture_widget_png(out / f"{ident}-return-{scale}.png")
        print("PASS real Live modes at 100/125 and optional F7", flush=True)

if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = LiveVisual(); code = app.run([])
    raise SystemExit(1 if app.smoke_failure else code)
