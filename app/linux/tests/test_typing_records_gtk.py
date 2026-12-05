"""Check the real GTK course entry and record badges on a disposable X11 display.

Run with PYTHONPATH=<extracted app>:<repo>/linux/tests, TOUCH_TYPING_QA_OUTPUT
and TOUCH_TYPING_QA_DATA_ROOT set to temporary directories. The engine runs
in ordinary user mode, not verification mode. Seed only the temporary profile;
requests, navigation, record selection and widget rendering are production code.
"""
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import shutil


def write_fixture(directory):
    # Deliberate synthetic observations, not results from real learners.
    fixture = Path(__file__).resolve().parents[2] / "qa/fixtures/typing-card-boundaries.xml"
    target = Path(directory) / "TouchTypingStudio"
    target.mkdir(parents=True)
    shutil.copyfile(fixture, target / "progress.xml")


def run_window():
    from gi.repository import GLib
    from app_update import package_version
    from test_preview2_native import QA, out

    class RecordWindow(QA):
        def do_activate(self):
            if self.window:
                self.window.present()
                return
            self.smoke = None
            super().do_activate()
            GLib.timeout_add(500, self.smoke_test)

        def exercise(self):
            self.focus_window()
            assert self.mode == "home"
            yield from self.chord("Alt+2")
            assert self.mode == "typing"
            self.typing_catalog_tabs["course"].grab_focus()
            yield from self.chord("Enter")
            self.typing_catalog_tabs["EN"].grab_focus()
            yield from self.chord("Enter")
            for suffix, band, expected in ((25, "green", ("98%", "00:44")), (26, "orange", ("94%", "01:07")),
                                            (27, "red", ("86%", "01:32")), (28, "gray", ("—", "—"))):
                mode = "lesson:stamina-en-" + str(suffix)
                widget = self.typing_rows[mode]
                assert widget.get_mapped() and widget.has_css_class("typing-record-" + band), mode
                labels = self.typing_record_labels[mode]
                assert tuple(label.get_label() for label in labels) == expected
                assert labels[0].get_mapped() == (suffix != 28)
            drill = self.typing_rows["lesson:stamina-en-25"].get_child().get_first_child()
            assert drill.has_css_class("course-keys")
            assert [[cap.get_label() for cap in group] for group in drill] == [["d", "f"], ["j", "k"]]
            assert all(cap.has_css_class(f"finger-{finger}") for finger, cap in
                       zip((2, 3, 4, 5), (cap for group in drill for cap in group), strict=True))
            named = self.typing_rows["lesson:stamina-en-49"].get_child().get_first_child()
            if tuple(map(int, package_version().split("."))) >= (2, 7, 1):
                assert named.has_css_class("catalog-key-title") and named.groups == ["Alphabet"]
                # At the compact desktop width the painted title still leaves
                # the independent action clear of both record values.
                for suffix in (25, 26, 27):
                    mode = f"lesson:stamina-en-{suffix}"
                    overlay = self.typing_rows[mode].get_parent()
                    chip = self.true_type_buttons[mode].compute_bounds(overlay)[1]
                    accuracy = self.typing_record_labels[mode][0].compute_bounds(overlay)[1]
                    assert accuracy.get_x() + accuracy.get_width() <= chip.get_x()
            else:
                assert named.get_label() == "Alphabet"
            self.capture_widget_png(out / "course-lesson-records.png")
            self.typing_catalog_tabs["free"].grab_focus()
            yield from self.chord("Enter")
            for _ in range(10): yield
            expected = {
                "Russian": ("red", "89,99%", "01:11"),
                "English": ("green", "98%", "00:25"),
                "WordsRU": ("green", "98%", "—"),
                "WordsEN": ("green", "97,49%", "00:32"),
                "Digits": ("green", "97,5%", "00:20"),
                "TopRow": ("orange", "90%", "00:40"),
            }
            for mode, (band, accuracy, duration) in expected.items():
                control = self.typing_rows[mode]
                labels = tuple(w.get_label() for w in self.typing_record_labels[mode])
                assert labels == (accuracy, duration), (mode, labels)
                assert control.get_mapped() and control.has_css_class("typing-record-" + band), mode
            assert "прежней версии" in self.typing_rows["WordsRU"].get_tooltip_text()
            assert "прежней версии" not in self.typing_rows["Digits"].get_tooltip_text()
            assert "Hotkeys" in self.typing_rows
            self.capture_widget_png(out / "typing-course-records.png")
            yield from self.video_hold("typing-menu-accuracy-and-time")
            self.typing_settings.set_expanded(True)
            self.typing_cycles.set_selected(1)
            for _ in range(8): yield
            assert all(self.typing_rows[mode].has_css_class("typing-record-gray") for mode in expected)
            self.typing_cycles.set_selected(0)
            self.typing_settings.set_expanded(False)
            self.typing_rows["English"].grab_focus()
            yield from self.chord("Enter")
            assert self.workout == "typing" and self.state["mode"] == "English", self.state
            yield from self.chord("F10")
            yield from self.chord("Alt+2")
            assert self.typing_rows["English"].has_css_class("typing-record-green")
            assert tuple(w.get_label() for w in self.typing_record_labels["English"]) == ("98%", "00:25")
            yield from self.chord("Alt+6")
            self.command_series_tab.grab_focus()
            yield from self.chord("Enter")
            assert self.typing_rows["Hotkeys"].get_mapped()
            assert "Нет завершённых" in self.typing_rows["Hotkeys"].get_tooltip_text()
            assert tuple(label.get_label() for label in self.typing_record_labels["Hotkeys"]) == ("—", "—")
            print("PASS GTK course records, 1024×600: unified catalog, seven rendered bands/pairs, "
                  "config change to gray, Enter starts row, exit preserves winner.", flush=True)

    app = RecordWindow()
    code = app.run([])
    return 1 if app.smoke_failure else code


if __name__ == "__main__":
    if os.environ.get("TT_RECORDS_UI_FIXTURE") == "prepared":
        raise SystemExit(run_window())
    # Never write to a real default profile.
    with tempfile.TemporaryDirectory(dir=os.environ["TOUCH_TYPING_QA_DATA_ROOT"]) as folder:
        write_fixture(folder)
        subprocess.run([sys.executable, __file__], check=True, env=dict(os.environ,
                       XDG_DATA_HOME=folder, TT_RECORDS_UI_FIXTURE="prepared"))
