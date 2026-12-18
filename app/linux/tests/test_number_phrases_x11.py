"""Public typing catalog through real XTest input on a disposable X11 profile."""
import os
import re
import subprocess
import sys
import time

from test_preview2_native import codes, out, ptr, x, xt
from test_typing_mixed_native import DEV, NativeMixed

OLD = "lesson:stamina-ru-12"
NEW = "lesson:number-phrases-ru"
ENGLISH = "lesson:number-phrases-en"


class NumberPhrasesWindow(NativeMixed):
    def __init__(self):
        super().__init__()
        self.window_size = (int(os.environ.get("TT_NUMBERS_WIDTH", "960")),
                            int(os.environ.get("TT_NUMBERS_HEIGHT", "600")))
        self.phase = os.environ.get("TT_NUMBERS_PHASE", "candidate")

    def activate(self, control):
        assert control.get_mapped() and control.grab_focus()
        yield from self.chord("Enter")

    def open_russian_course(self):
        if self.mode != "dashboard":
            yield from self.chord("Alt+0")
        assert self.mode == "dashboard"
        yield from self.activate(self.dashboard_cards["typing"])
        assert self.mode == "typing" and self.workout is None
        yield from self.activate(self.typing_catalog_tabs["course"])
        if self.typing_section != "RU":
            yield from self.activate(self.typing_catalog_tabs["RU"])
        assert self.typing_section == "RU"
        assert OLD in self.typing_rows

    def cards(self):
        return {row["id"]: row for row in self.call("library")["typing"]["lessons"]}

    def records(self):
        return self.call("typing-records", level=0, cycles=1, layout="RU", timer=0)

    def digits_only(self):
        yield from self.activate(self.typing_rows[OLD])
        assert self.workout == "typing" and self.state["mode"] == OLD
        assert self.state["timeLimit"] == 0 and self.state["cycles"] == 1
        target = self.state["after"]
        assert len(target) == 296
        assert sorted(target.split()) == [f"{i:02}" for i in range(1, 100)]
        yield from self.type_cycle(target)
        assert self.cards()[OLD]["completedRounds"] == 1
        assert self.records()[OLD]["band"] == "green"
        print(f"PASS old Numbers 1–99: {len(target)} physical strokes and one saved round.", flush=True)

    def type_cycle(self, target, *, keypad_once=False):
        assert self.state["progressTotal"] == len(target) and not self.state["wrongLayout"]
        mapping = {cap["ru"]: cap["key"] for row in self.library["keyboard"] for cap in row
                   if len(cap["ru"]) == 1 and cap["key"] in codes}
        mapping[" "] = "Space"
        mapping.update({str(i): str(i) for i in range(10)})
        done = 0
        used_keypad = False
        while done < len(target):
            if keypad_once and not used_keypad and target[done].isdigit():
                assert self.state["key"] == target[done], self.state.get("key")
                assert x.XkbLockModifiers(ptr, DEV, 1 << 4, 1 << 4)
                x.XSync(ptr, False)
                yield from self.chord("NumPad" + target[done])
                assert self.last_event["keysym"] == "KP_" + target[done]
                assert self.state["progressDone"] == done + 1 and self.state["errors"] == 0
                done += 1
                used_keypad = True
                continue
            end = min(len(target), done + 12)
            if keypad_once and not used_keypad:
                end = next((i for i in range(done, end) if target[i].isdigit()), end)
            for char in target[done:end]:
                code = codes[mapping[char]]
                assert xt.XTestFakeKeyEvent(ptr, code, 1, 0)
                assert xt.XTestFakeKeyEvent(ptr, code, 0, 0)
            x.XFlush(ptr)
            deadline = time.monotonic() + 5
            while self.state["progressDone"] != end:
                assert time.monotonic() < deadline, (done, end, self.state)
                yield
            done = end
        assert not keypad_once or used_keypad
        deadline = time.monotonic() + 7
        while self.result_kind != "typing":
            assert time.monotonic() < deadline, self.state
            yield

    def exercise(self):
        self.focus_window()
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        yield from self.os_layout("RU")
        yield from self.open_russian_course()
        if self.phase == "baseline":
            assert NEW not in self.cards()
            yield from self.digits_only()
            self.capture_widget_png(out / "old-result.png")
            return
        cards = self.cards()
        assert cards[NEW]["title"] == "Числа + короткие слова"
        assert cards[NEW]["group"] == cards[OLD]["group"] == "numbers"
        assert cards[NEW]["language"] == "RU" and cards[ENGLISH]["language"] == "EN"
        assert self.typing_rows[NEW].get_mapped()
        if self.phase == "restart":
            assert cards[NEW]["completedRounds"] == cards[OLD]["completedRounds"] == 1
            assert cards[ENGLISH]["completedRounds"] == 0
            assert {NEW, OLD} <= self.records().keys()
            print("PASS a new application process restores both independent results.", flush=True)
            return
        assert cards[NEW]["completedRounds"] == 0
        yield from self.digits_only()
        old_record = self.records()[OLD]
        yield from self.open_russian_course()
        card = self.typing_rows[NEW]
        assert card.grab_focus()
        for _ in range(15):
            yield
        self.capture_widget_png(out / "01-number-phrases-card.png")
        yield from self.chord("Enter")
        assert self.workout == "typing" and self.state["mode"] == NEW
        assert self.state["timeLimit"] == 0 and self.state["cycles"] == 1
        expected = self.state["after"]
        assert 350 <= len(expected) <= 550
        assert {len(num) for num in re.findall(r"\b[0-9]+\b", expected)} == {1, 2, 3}
        for _ in range(10):
            yield
        self.capture_widget_png(out / "02-number-phrases-input.png")
        yield from self.type_cycle(expected, keypad_once=True)
        self.capture_widget_png(out / "03-number-phrases-result.png")
        cards = self.cards()
        assert cards[NEW]["completedRounds"] == cards[OLD]["completedRounds"] == 1
        assert cards[ENGLISH]["completedRounds"] == 0
        assert self.records()[OLD] == old_record
        assert self.records()[NEW]["band"] == "green"
        print(f"PASS new Number + short words: {len(expected)} physical strokes, including a real NumPad digit, "
              "completed round and separate result.", flush=True)


if __name__ == "__main__":
    if not os.environ.get("TT_NUMBERS_PHASE"):
        for phase in ("candidate", "restart"):
            subprocess.run([sys.executable, "-B", __file__], check=True,
                           env=os.environ | {"TT_NUMBERS_PHASE": phase})
        raise SystemExit(0)
    app = NumberPhrasesWindow()
    result = app.run([])
    raise SystemExit(1 if app.smoke_failure else result)
