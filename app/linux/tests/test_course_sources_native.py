"""Exercise the bilingual catalog on disposable X11 with a private HTTPS handler."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time

from test_journey_native import JourneyWindow, out
from gi.repository import Gio, Gtk


class CourseSources(JourneyWindow):
    def exercise(self):
        receipt = Path(os.environ["TOUCH_TYPING_QA_BROWSER_RECEIPT"])
        handler = Gio.AppInfo.get_default_for_uri_scheme("https")
        assert handler and handler.get_id() == "typing-qa-browser.desktop", "A private test browser is required"
        self.focus_window()
        yield from self.chord("Alt+2")
        for lang, size in (("RU", 24), ("EN", 28)):
            yield from self.activate_button(self.typing_catalog_tabs[lang])
            modes = [mode for mode in self.typing_section_modes[lang] if self.typing_lessons[mode].get("sourceLessonId")]
            assert len(modes) == size
            for mode in modes:
                control = self.typing_rows[mode]
                link = control.get_next_sibling()
                source_id = int(mode.rsplit("-", 1)[1])
                uri = f"https://stamina-online.com/ru/workout/lesson/{source_id}"
                assert isinstance(link, Gtk.LinkButton) and link.get_uri() == uri
            first = self.typing_rows[modes[0]]
            link = first.get_next_sibling()
            receipt.unlink(missing_ok=True)
            assert first.grab_focus()
            yield from self.chord("Shift+Tab")
            assert self.window.get_focus() is link
            yield from self.chord("Enter")
            deadline = time.monotonic() + 5
            while not receipt.exists() and time.monotonic() < deadline:
                yield
            assert receipt.read_text() == link.get_uri()
            assert self.mode == "typing" and self.workout is None
            if lang == "EN":
                first.grab_focus()
                self.capture_widget_png(out / "catalog-english.png")
            yield from self.activate_button(first)
            assert self.state["mode"] == modes[0] and self.workout == "typing"
            yield from self.chord("Esc")
            yield from self.chord("Esc")
        print("PASS 52 source actions, real HTTPS handoff in both layouts, independent offline starts", flush=True)


if __name__ == "__main__":
    if "--private-browser" not in sys.argv:
        with tempfile.TemporaryDirectory(prefix="typing-browser-") as folder:
            root = Path(folder)
            apps = root / "data/applications"
            apps.mkdir(parents=True)
            config = root / "config"
            config.mkdir()
            receiver = root / "receive.py"
            receiver.write_text(
                "#!/usr/bin/python3\nimport sys\nfrom pathlib import Path\n"
                "p = Path(__file__).with_name('pending')\np.write_text(sys.argv[1])\n"
                "p.replace(p.with_name('received'))\n")
            receiver.chmod(0o700)
            (apps / "typing-qa-browser.desktop").write_text(
                f'[Desktop Entry]\nType=Application\nName=QA browser\nExec="{receiver}" %u\n'
                'MimeType=x-scheme-handler/https;\n')
            (config / "mimeapps.list").write_text(
                "[Default Applications]\nx-scheme-handler/https=typing-qa-browser.desktop;\n")
            env = dict(os.environ, XDG_CONFIG_HOME=str(config), XDG_DATA_HOME=str(apps.parent),
                       TOUCH_TYPING_QA_DATA_ROOT=str(apps.parent),
                       TOUCH_TYPING_QA_BROWSER_RECEIPT=str(root / "received"))
            raise SystemExit(subprocess.run([sys.executable, __file__, "--private-browser"], env=env).returncode)
    app = CourseSources()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
