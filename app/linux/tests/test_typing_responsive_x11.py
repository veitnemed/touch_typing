"""Slow a single owned RPC and observe the real GTK/XTest typing window."""

import json
import subprocess
from threading import Event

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


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = ResponsiveTyping()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
