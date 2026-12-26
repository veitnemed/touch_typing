"""Record the actual packaged GTK trainer on a disposable X11 display.

Demonstration only: normal release tests do not invoke this script. All
learner actions use real XTest key events, and all goal data are observed
from the engine, just as in navigation_switch_native.py.
"""
import os
import signal
import subprocess
import time

from navigation_switch_native import RU
from test_true_type_x11 import TrueTypeWindow
from test_exams_native import ExamWindow
from test_typing_mixed_native import out


class NavigationDemo(TrueTypeWindow):
    def wait(self, seconds):
        deadline = time.monotonic() + seconds
        while time.monotonic() < deadline:
            yield

    def press(self, key, period=.20):
        started = time.monotonic()
        yield from self.chord(key)
        # Native harness itself consumes part of this interval.
        yield from self.wait(max(0, period - (time.monotonic() - started)))

    def type_text(self, value, language):
        for char in value:
            if char == " ":
                key = "Space"
            elif char == "\n":
                key = "Enter"
            elif char in "!?":
                key = "LShift+" + ("1" if char == "!" else ("7" if language == "RU" else "/"))
            else:
                physical = RU.get(char.lower(), char.upper()) if language == "RU" else char.upper()
                key = ("LShift+" if char.isupper() else "") + physical
            yield from self.press(key, .22 if char.isupper() else .19)

    def launch(self, language):
        yield from self.os_layout(language)
        yield from self.press("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.practice_language_buttons[language])
        yield from self.wait(.9)
        yield from self.activate_button(self.navigation_switch_card)
        view = self.selection
        assert view and view.state["lessonId"] == "navigation-switch"
        assert view.state["navigationTarget"]["sessionLayout"] == language
        assert view.editor.has_focus()
        assert not view.state["paused"]
        yield from self.wait(1.0)

    def goal(self, language, expected_kind):
        view = self.selection
        def state(): return view.state
        def doc(): return state()["files"][0]
        def target(): return state()["navigationTarget"]
        before = state()["solved"]
        errors = state()["errors"]
        assert target()["stage"] == 0 and not doc()["text"]
        prefix = target()["typingText"]
        yield from self.type_text(prefix, language)
        assert doc()["text"] == prefix
        assert target()["stage"] == 1 and target()["kind"] == expected_kind
        a, b = target()["start"], target()["end"]
        yield from self.wait(1.05)  # observe the newly appearing target

        # The first block always targets the middle word of a phrase.
        # Move by words where useful, then fine-tune by individual arrows.
        for _ in range(len(prefix) + 2):
            if target()["stage"] != 1 or doc()["caret"] == a:
                break
            at = doc()["caret"]
            # There is a complete intervening word: use the word movement.
            left_words = prefix[a:at].strip().split()
            key = "LCtrl+Left" if at > a and len(left_words) >= 1 else ("Left" if at > a else "Right")
            yield from self.press(key, .30)
        if expected_kind == "cursor":
            assert target()["stage"] == 2, (doc(), target())
            edited = prefix
        else:
            assert target()["stage"] == 1 and doc()["caret"] == a
            yield from self.wait(.68)
            for i in range(b-a):
                yield from self.press("LShift+Right", .25)
                if i == 0 and b-a > 1:
                    yield from self.wait(.78)  # selection visibly grows
            edited = prefix
            if expected_kind == "text":
                assert target()["stage"] == 1
                replacement = target()["replacementText"]
                yield from self.wait(.92)
                yield from self.type_text(replacement, language)
                edited = prefix[:a] + replacement + prefix[b:]
                assert doc()["text"] == edited
                yield from self.wait(.75)
                yield from self.press("Enter", .28)
        assert target()["stage"] == 2
        tail = target()["typingText"]
        assert doc()["text"] == edited
        yield from self.wait(1.05)
        if doc()["caret"] != len(edited) or doc()["anchor"] != len(edited):
            yield from self.press("LCtrl+End", .34)
            yield from self.wait(.48)
        assert doc()["caret"] == doc()["anchor"] == len(edited)
        yield from self.type_text(tail[:-1], language)
        assert doc()["text"] == edited + tail[:-1]
        yield from self.type_text(tail[-1:], language)
        assert state()["solved"] == before + 1 and state()["errors"] == errors, state()
        yield from self.wait(1.0)

    def exercise(self):
        # The isolated Xvfb display is exactly 1440x900. Keep the entire
        # application in the captured frame; no overlays or compositing.
        self.focus_window()
        yield from ExamWindow.resize_window(self, 1440, 900)
        self.ui_scale.set_percent(100)
        yield from self.wait(.65)
        self.focus_window()
        yield from self.os_layout("EN")
        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.practice_language_buttons["EN"])
        yield from self.wait(.5)
        video = out / "navigation-real-time.mp4"
        err = out / "navigation-video-ffmpeg.log"
        with err.open("wb") as log:
            encoder = subprocess.Popen(
                ["ffmpeg", "-hide_banner", "-loglevel", "warning", "-nostdin", "-y",
                 "-f", "x11grab", "-draw_mouse", "0", "-video_size", "1440x900",
                 "-framerate", "30", "-i", os.environ["DISPLAY"] + "+0,0",
                 "-an", "-t", "100", "-c:v", "libx264", "-preset", "veryfast",
                 "-crf", "21", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
                 str(video)], stdout=subprocess.DEVNULL, stderr=log)
            try:
                yield from self.wait(1.05)
                assert encoder.poll() is None, err.read_text()
                # Show typing / cursor / selection / editing in one session, then
                # explicitly return to the catalog and start a Russian session.
                yield from self.launch("EN")
                for kind in ("cursor", "selection", "text"):
                    yield from self.goal("EN", kind)
                yield from self.press("Esc")
                yield from self.wait(.8)
                yield from self.press("Esc")
                assert self.selection is None
                yield from self.wait(.6)
                yield from self.launch("RU")
                for kind in ("cursor", "selection"):
                    yield from self.goal("RU", kind)
                yield from self.wait(1.2)
            finally:
                if encoder.poll() is None:
                    encoder.send_signal(signal.SIGINT)
                    try:
                        encoder.wait(timeout=12)
                    except subprocess.TimeoutExpired:
                        encoder.kill()
                        encoder.wait()
        assert video.stat().st_size > 10000
        duration = float(subprocess.check_output(
            ["ffprobe", "-v", "error", "-show_entries", "format=duration",
             "-of", "default=noprint_wrappers=1:nokey=1", str(video)], text=True))
        assert 32 <= duration <= 100, duration
        print(f"PASS Native human-paced navigation demo: 3 EN goals, 2 RU goals, {duration:.1f}s", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    # NativeMixed expects a disposable profile configured by the caller.
    app = NavigationDemo()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
