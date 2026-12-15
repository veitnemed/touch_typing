"""Append a file path practice card in a disposable copy of the engine.

Run from the source tree with the same environment as measure_editor_extension.py.
Desk input is simulated and the path samples are never passed to a shell.
"""
from contextlib import closing, contextmanager
from pathlib import Path
import os
import tempfile
from time import monotonic
from unittest.mock import patch

from disposable_engine import build_copy, replace
from test_typing_mode_records import ModeRecords
from platform_linux import Engine

EXTRA = "PracticePaths"
TITLE = "Пути к заметкам"


def append_mode(folder):
    run = folder / "TypingRun.cs"
    replace(run, '("Symbols", "Спецсимволы"),',
            '("Symbols", "Спецсимволы"), ("PracticePaths", "Пути к заметкам"),')
    replace(run, '            case "Symbols":', '''            case "PracticePaths":
                title = "Пути к заметкам";
                snippets = ["docs/drafts/first-note.md", "docs/review/second-note.md", "notes/meeting-plan.txt"];
                break;
            case "Symbols":''')
    replace(folder / "TypingCatalogRules.cs", 'GitTypingMaterial.AdvancedMode]),',
            'GitTypingMaterial.AdvancedMode, "PracticePaths"]),')


def current(case):
    menu = case.engine.call("library")["typing"]
    return ({row["id"]: row["title"] for row in menu["modes"]},
            {group["id"]: group["modes"] for group in menu["practiceGroups"]})


def fresh_attempts(program):
    """An ordinary user starts again after leaving, and keeps completed records."""
    @contextmanager
    def open_engine():
        with closing(Engine()) as engine:
            menu = engine.call("configure", platform="linux", layout="EN", freshAttempts=True)
            assert menu["typing"]["draft"] is None
            yield engine

    def type_text(engine, state, count):
        for _ in range(count):
            state = engine.call("typing-key", text=state["after"][0], layout="EN")
        assert not state["errors"]
        return state

    with tempfile.TemporaryDirectory() as home, patch.dict(
            os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home, NABIRASHKA_DEV_PROFILE=""):
        with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(program)):
            with open_engine() as engine:
                partial = type_text(engine, engine.call("typing-start", mode=EXTRA, layout="EN"), 8)
                assert partial["progressDone"] == 8
                engine.call("typing-suspend")
            with open_engine() as engine:
                assert EXTRA not in engine.call("typing-records")
                state = engine.call("typing-start", mode=EXTRA, layout="EN")
                assert state["progressDone"] == 0 and state["id"] != partial["id"]
                assert type_text(engine, state, state["progressTotal"])["finished"]
                record = engine.call("typing-records")[EXTRA]
                assert record["accuracy"] == 100 and not engine.storage_error
        with open_engine() as old:
            assert all(row["id"] != EXTRA for row in old.call("library")["typing"]["modes"])
            old.call("settings", keys=False)
            assert not old.storage_error
        with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(program)), open_engine() as engine:
            assert engine.call("typing-records")[EXTRA] == record
            print("PASS ordinary profile discarded_partial=8 next_start=0 completed_after_rollback=1")


def trial(case, program):
    fresh_attempts(program)
    case.setUp()
    case.start()
    modes, groups = current(case)
    assert EXTRA not in modes
    case.finish(case.engine.call("typing-start", mode="GitBasics", seed=27))
    baseline = case.card()["GitBasics"]
    case.close()
    with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(program)):
        case.start()
        updated, arranged = current(case)
        assert updated == modes | {EXTRA: TITLE}
        assert arranged == groups | {"terminal": groups["terminal"] + [EXTRA]}
        assert case.card()["GitBasics"] == baseline
        state = case.engine.call("typing-start", mode=EXTRA, layout="EN", seed=431)
        assert state["mode"] == EXTRA and state["title"] == TITLE
        for _ in range(8):
            state = case.engine.call("typing-key", text=state["after"][0], layout="EN")
        assert state["progressDone"] == 8 and not state["errors"]
        case.engine.call("typing-suspend")
        case.start()
        resumed = case.engine.call("typing-continue")
        for key in ("mode", "title", "id", "progressDone", "after"):
            assert resumed[key] == state[key], key
        finished = case.finish(resumed)
        assert not finished["errors"]
        case.start()
        card = case.card()[EXTRA]
        assert card["accuracy"] == 100 and case.card()["GitBasics"] == baseline
        case.close()
    case.start()
    assert current(case) == (modes, groups)
    assert case.card()["GitBasics"] == baseline
    case.engine.call("settings", keys=False)
    case.close()
    with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(program)):
        case.start()
        assert case.card()[EXTRA] == card and case.card()["GitBasics"] == baseline
    print(f'PASS previous={sum(map(len, groups.values()))} added=1 draft=8 count={finished["count"]}'
          ' older_read=1 records=2')


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as directory:
        started = monotonic()
        program = build_copy(Path(directory), append_mode)
        print(f"Disposable engine build_s={monotonic()-started:.3f}")
        case = ModeRecords()
        try:
            trial(case, program)
        finally:
            case.doCleanups()
