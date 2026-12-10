"""Slow a single owned RPC and observe the real GTK/XTest typing window."""

import json
import subprocess
from threading import Event
from time import monotonic

from test_typing_mixed_native import NativeMixed
from test_preview2_native import codes, ptr, x, xt


class ResponsiveTyping(NativeMixed):
    def push_native_key(self, char):
        code = codes["Space" if char == " " else char.upper()]
        xt.XTestFakeKeyEvent(ptr, code, 1, 0)
        xt.XTestFakeKeyEvent(ptr, code, 0, 0)
        x.XFlush(ptr)
        return code

    def exercise(self):
        self.focus_window()
        yield from self.choose("WordsEN", layout="EN")
        assert not self.state.get("typedActions") and not self.state["progressDone"]
        first, second = self.state["after"][:2]
        engine = self.engine
        original = engine._exchange
        waiting, unblocked = Event(), Event()
        keys = []

        def slow_first_key(message, deadline):
            operation = json.loads(message)
            if operation["command"] == "typing-key":
                keys.append(operation["text"])
                if len(keys) == 1:
                    waiting.set()
                    assert unblocked.wait(2), "GTK did not release a stalled typing reply"
            return original(message, deadline)

        engine._exchange = slow_first_key
        try:
            self.push_native_key(first)
            for _ in range(90):
                if waiting.is_set():
                    break
                yield
            assert waiting.is_set() and self.state["progressDone"] == 0
            code = codes["Space" if second == " " else second.upper()]
            prior = self.received.get((code, True), 0)
            self.push_native_key(second)
            for _ in range(60):
                if self.received.get((code, True), 0) > prior:
                    break
                yield
            assert self.received.get((code, True), 0) > prior, "GTK stopped accepting events while IPC was pending"
            assert self.state["progressDone"] == 0 and keys == [first]
            self.navigate("home")
            assert self.typing_session.phase == "closing"
            unblocked.set()
            yield from self.wait_for_typing_reply()
            assert keys == [first, second], keys
            assert self.mode == "home" and not self.workout and not self.result_kind
        finally:
            unblocked.set()
            engine._exchange = original
        print("PASS GTK queued typing input stays responsive, preserves order and ignores abandoned view replies", flush=True)
        yield from self.physical_key_behind_poll()

    def physical_key_behind_poll(self):
        yield from self.choose("WordsDigits", layout="EN")
        assert self.state.get("typedActions")
        keys = self.chord_codes("+".join(self.state["expectedKeys"]))
        trigger = keys[-1]
        prior = self.received.get((trigger, True), 0)
        engine = self.engine
        original = engine._exchange
        waiting, unblocked = Event(), Event()
        operations = []

        def delayed_poll(message, deadline):
            operation = json.loads(message)["command"]
            operations.append(operation)
            if operation == "typing-state" and not waiting.is_set():
                waiting.set()
                assert unblocked.wait(2), "GTK did not release a delayed poll"
            return original(message, deadline)

        engine._exchange = delayed_poll
        try:
            for _ in range(90):
                if waiting.is_set():
                    break
                yield
            assert waiting.is_set()
            for code, down in [(key, True) for key in keys] + [(key, False) for key in reversed(keys)]:
                xt.XTestFakeKeyEvent(ptr, code, down, 0)
            x.XFlush(ptr)
            budget = monotonic() + 0.6
            while monotonic() < budget:
                yield
            assert self.received.get((trigger, True), 0) > prior
            assert not engine.disconnected and self.state["progressDone"] == 0
            unblocked.set()
            yield from self.wait_for_typing_reply()
            assert self.state["progressDone"] == 1 and self.state["errors"] == 0, self.state
            physical = operations.index("typing-physical")
            text = operations.index("typing-key")
            assert physical < text and operations[0] == "typing-state", operations
        finally:
            unblocked.set()
            engine._exchange = original
        print("PASS physical and text input survive a delayed mixed typing poll", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = ResponsiveTyping()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
