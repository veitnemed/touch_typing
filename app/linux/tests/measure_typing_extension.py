"""Append a file path practice card in a disposable copy of the engine.

Run from the source tree with the same environment as measure_editor_extension.py.
Desk input is simulated and the path samples are never passed to a shell.
"""
from pathlib import Path
import os
import tempfile
from time import monotonic
from unittest.mock import patch

from disposable_engine import build_copy, replace
from test_typing_mode_records import ModeRecords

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


def trial(case, program):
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
