"""Verify that real GTK events still run during slow Live and hotkey replies."""

import json
import time
from threading import Event

from test_preview2_native import QA, ptr, x, xt


class ResponsivePractice(QA):
    @staticmethod
    def await_condition(condition, description):
        deadline = time.monotonic() + 3
        while not condition():
            assert time.monotonic() < deadline, description
            yield

    def push_chord(self, codes):
        for key in codes:
            xt.XTestFakeKeyEvent(ptr, key, 1, 0)
        for key in reversed(codes):
            xt.XTestFakeKeyEvent(ptr, key, 0, 0)
        x.XFlush(ptr)

    def verify_slow_exchange(self, prefix, keys, progress, *, slow_poll):
        engine = self.engine
        original = engine._exchange
        waiting, unblocked = Event(), Event()
        keycodes = self.chord_codes(keys)
        observed = {(code, down): self.received.get((code, down), 0)
                    for code in keycodes for down in (True, False)}
        operations = []
        slow_command = prefix + ("-state" if slow_poll else "-key")
        start = progress()

        def delayed_exchange(message, deadline):
            packet = json.loads(message)
            if packet["command"] == slow_command and not waiting.is_set():
                waiting.set()
                assert unblocked.wait(2), "GTK did not dispatch events during the slow " + slow_command
            if packet["command"] == prefix + "-key":
                operations.append((packet["key"], packet["pressed"]))
            return original(message, deadline)

        engine._exchange = delayed_exchange
        try:
            if not slow_poll:
                self.push_chord(keycodes)
            yield from self.await_condition(waiting.is_set, slow_command)
            if slow_poll:
                self.push_chord(keycodes)
            yield from self.await_condition(
                lambda: all(self.received.get(event, 0) > count for event, count in observed.items()),
                "GTK stopped processing key events before the engine replied")
            assert progress() == start, progress()
            unblocked.set()
            yield from self.wait_for_practice_input()
            assert progress() == start + 1 and len(operations) == 2 * len(keycodes), (progress(), operations)
            half = len(keycodes)
            assert [key for key, down in operations[:half] if down] == [
                key for key, down in reversed(operations[half:]) if not down], operations
        finally:
            unblocked.set()
            engine._exchange = original

    def exercise(self):
        self.focus_window()
        for slow_poll in (False, True):
            lab = self.starter("chrome", "chrome-search-clone")
            assert lab.active and not lab.state["paused"]
            yield from self.verify_slow_exchange("lab", lab.state["task"]["keys"],
                                                 lambda: lab.state["solved"], slow_poll=slow_poll)
            self.return_live_catalog()
            self.navigate("shortcut-presets")
            self.start_shortcut_preset("editing")
            assert self.workout == "shortcuts" and not self.paused
            keys = "+".join(row["key"] for row in self.state["guide"]["steps"][self.state["step"]])
            yield from self.verify_slow_exchange("shortcut", keys, lambda: self.state["solved"], slow_poll=slow_poll)
            self.stop(show_result=False)
        print("PASS native GTK Live and hotkeys process keys during slow input and polls in FIFO order", flush=True)


if __name__ == "__main__":
    app = ResponsivePractice()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
