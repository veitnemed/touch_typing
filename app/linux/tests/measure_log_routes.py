"""Replay complete Chapter 3 documents and count delivered keys, not minutes.

Run once on each candidate binary. Every shifted character is sent with an
individual press/release of Shift. Count Enter separately and exclude F1.
"""
import json

from measure_broadcast import Replay, unlock_next
from test_terminal_basics import SHIFTED_KEYS


def enter(runner, command):
    modifiers = 0
    for char in command:
        shift = char.isupper() or char in SHIFTED_KEYS
        key = "Space" if char == " " else SHIFTED_KEYS.get(char, char.upper())
        if shift:
            runner.key("LShift")
            modifiers += 1
        runner.engine.call("selection-key", key=key, character=char, pressed=True, repeat=False)
        state = runner.key(key, False)
        if shift:
            state = runner.key("LShift", False)
    assert state["input"] == command, (command, state["input"])
    state = runner.tap("Enter")
    assert not state["errors"] and not state["failed"], (command, state["feedback"])
    return state, modifiers


def report(desktop, seed=417):
    r = Replay()
    r.setUp()
    try:
        for i in [1, 2]:
            unlock_next(r, f"field-night-{i:02}", desktop, seed)
        for slot in range(6):
            state = r.engine.call("selection-start", id="field-night-03", desktopProfile=desktop,
                                  seed=seed+slot, verifyClock=True)
            commands = []
            modifiers = 0
            while not state["finished"] and len(commands) < 20:
                if "  ↵" not in state["hint"]:
                    state = r.tap("F1")
                command, sep, _ = state["hint"].partition("  ↵")
                assert sep and command and not state["input"], state
                state, count = enter(r, command)
                modifiers += count
                commands.append(command)
            assert state["finished"] and state["saved"]
            assert state["story"]["collected"] == slot + 1 and state["solved"] == 5
            print(json.dumps(dict(profile=desktop, seed=seed+slot, document=slot+1,
                                  characters=sum(map(len, commands)), shift=modifiers, enter=len(commands),
                                  receipt=state["story"]["receipt"], commands=commands),
                             ensure_ascii=False), flush=True)
    finally:
        r.doCleanups()


if __name__ == "__main__":
    for profile in ("ubuntu", "windows"):
        report(profile)
