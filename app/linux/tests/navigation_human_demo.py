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
        mapping = {" ": "Space", "\n": "Enter"}
        for row in self.library["keyboard"]:
            for cap in row:
                for suffix, prefix in (("", ""), ("Shift", "LShift+")):
                    character = cap[language.lower()+suffix]
                    if len(character) == 1 and character not in mapping:
                        mapping[character] = prefix + cap["key"]
        for char in value:
            assert char in mapping, ("no real physical key", char, language)
            key = mapping[char]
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
        assert target()["stage"] == 1 and target()["kind"] == expected_kind
        previous = doc()["text"]
        edited = previous
        a, b = target()["start"], target()["end"]
        assert previous and 0 <= a <= b <= len(previous)
        yield from self.wait(1.0)

        def motion(key, period=.30):
            position = (doc()["anchor"], doc()["caret"])
            count = state()["errors"]
            yield from self.press(key, period)
            assert state()["errors"] == count, (
                "invalid demo motion", key, position, (doc()["anchor"], doc()["caret"]), state()["feedback"])

        def caret_to(position, stage=1):
            for _ in range(len(doc()["text"]) + 4):
                if state()["solved"] != before or target()["stage"] != stage or doc()["caret"] == position:
                    return
                current = doc()["caret"]
                source = doc()["text"]
                current_line = source.count("\n", 0, current)
                target_line = source.count("\n", 0, position)
                if current_line > target_line:
                    key = "Up"
                elif current_line < target_line:
                    key = "Down"
                elif current > position and source[position:current].strip().split():
                    key = "LCtrl+Left"
                else:
                    key = "Left" if current > position else "Right"
                yield from motion(key)
                if key in ("Up", "Down"):
                    yield from self.wait(.20)
            raise AssertionError(("target not reached", position, doc(), target()))

        yield from caret_to(a)
        if expected_kind == "cursor":
            if state()["solved"] == before and target()["stage"] == 1 and doc()["anchor"] != doc()["caret"]:
                yield from motion("Right" if doc()["caret"] < len(previous) else "Left")
                yield from caret_to(a)
            assert state()["solved"] == before + 1 or target()["stage"] == 2
        else:
            assert state()["solved"] == before and target()["stage"] == 1 and doc()["caret"] == a
            assert b > a
            if doc()["anchor"] != a:
                yield from motion("Right" if a < len(previous) else "Left")
                yield from caret_to(a)
                assert doc()["caret"] == doc()["anchor"] == a
            yield from self.wait(.55)
            for i in range(b-a):
                yield from motion("LShift+Right", .25)
                if i == 0 and b-a > 1:
                    yield from self.wait(.72)
            if expected_kind == "text":
                assert state()["solved"] == before and target()["stage"] == 1
                original = previous[a:b]
                replacement = target()["replacementText"]
                assert target()["targetText"] == original
                assert replacement and original.casefold() != replacement.casefold()
                assert original in view.mixed_instruction.get_label()
                assert replacement in view.mixed_instruction.get_label()
                yield from self.wait(1.0)
                yield from self.type_text(replacement, language)
                edited = previous[:a] + replacement + previous[b:]
                assert doc()["text"] == edited
                yield from self.wait(.9)
                yield from self.press("Enter", .28)

        if state()["solved"] == before:
            assert target()["stage"] == 2 and target()["kind"] == "typing"
            tail = target()["typingText"]
            assert target()["typingDocument"] == edited + tail
            yield from self.wait(.85)
            if doc()["caret"] != len(edited) or doc()["anchor"] != len(edited):
                for _ in range(edited.count("\n") + 2):
                    if edited.count("\n", 0, doc()["caret"]) == edited.count("\n"):
                        break
                    yield from motion("Down", .34)
                    yield from self.wait(.18)
                if doc()["caret"] != len(edited) or doc()["anchor"] != len(edited):
                    yield from motion("End", .34)
                yield from self.wait(.7)
            assert doc()["caret"] == doc()["anchor"] == len(edited)
            yield from self.type_text(tail[:-1], language)
            assert doc()["text"] == edited + tail[:-1]
            yield from self.type_text(tail[-1:], language)
            edited += tail

        assert state()["solved"] == before + 1 and state()["errors"] == errors, state()
        assert doc()["text"] == edited, "completed document was reset or modified outside target"
        yield from self.wait(1.25)

    def exercise(self):
        # The isolated Xvfb display is exactly 1440x900. Keep the entire
        # application in the captured frame; no overlays or compositing.
        self.focus_window()
        yield from ExamWindow.resize_window(self, 1440, 900)
        self.ui_scale.set_percent(100)
        yield from self.wait(.65)
        self.focus_window()
        language = os.environ.get("TOUCH_TYPING_QA_DEMO_LANGUAGE", "RU")
        assert language in ("EN", "RU")
        yield from self.os_layout(language)
        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.practice_language_buttons[language])
        yield from self.wait(.5)
        video = out / "navigation-edit-emphasis-real-time.mp4"
        err = out / "navigation-video-ffmpeg.log"
        with err.open("wb") as log:
            encoder = subprocess.Popen(
                ["ffmpeg", "-hide_banner", "-loglevel", "warning", "-nostdin", "-y",
                 "-f", "x11grab", "-draw_mouse", "0", "-video_size", "1440x900",
                 "-framerate", "30", "-i", os.environ["DISPLAY"] + "+0,0",
                 "-an", "-t", "120", "-c:v", "libx264", "-preset", "veryfast",
                 "-crf", "21", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
                 str(video)], stdout=subprocess.DEVNULL, stderr=log)
            try:
                yield from self.wait(1.05)
                assert encoder.poll() is None, err.read_text()
                # A continuous single-language document through four real
                # goals, including semantic replacement and the next phase.
                yield from self.launch(language)
                ready = self.selection.state["files"][0]["text"]
                assert ready.count("\n") >= 8
                for kind in ("cursor", "text", "selection", "text"):
                    yield from self.goal(language, kind)
                state = self.selection.state
                assert state["solved"] == 4 and state["errors"] == 0
                assert state["navigation"]["edits"] == 2 and state["navigation"]["switches"] == 2
                assert state["files"][0]["text"] != ready and state["files"][0]["text"].count("\n") == ready.count("\n") + 1
                yield from self.wait(2.0)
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
        assert 15 <= duration <= 120, duration
        print(f"PASS Native human-paced navigation demo: 4 cumulative {language} goals (2 semantic edits, 1 short append), {duration:.1f}s", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    # NativeMixed expects a disposable profile configured by the caller.
    app = NavigationDemo()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
