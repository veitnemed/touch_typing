"""Paired Ubuntu actions on the extracted engine. Fixed seeds, disposable verification clock."""
from contextlib import contextmanager
import csv
import hashlib
from pathlib import Path
import sys

from test_field_editor_navigation_evidence import current_window
from test_field_file_state import FileOrderHints
from test_journal_extract import JournalExtract
from test_live_adaptation import LiveAdaptationTests
from test_workday_change_draft import WorkdayChangeDraft


@contextmanager
def temporary(case_type):
    case = case_type()
    try:
        case.setUp()
        yield case
    finally:
        case.doCleanups()


def journal(case, seed, method):
    state = case.start_card(seed, practice=True)
    expected = current_window(state)["body"]
    positions, switches = [], 0
    for step in range(2):
        name, destination, key, index, rows = case.source(state)
        positions.append((name, index + 1))
        if method == "filter":
            switches += case.search(key, index)
        else:
            case.goto(index + 1)
        state = case.paste(destination)
        assert (state["solved"], state["errors"]) == (step + 1, 0)
        expected += "\n".join(rows[index:index+2]) + "\n"
        assert current_window(state)["body"] == expected
    assert "архив" not in expected
    assert switches == int(method == "filter")
    result = case.engine.call("selection-finish")["practice"]
    assert not result["saveError"]
    credits = {entry["id"]: entry["independent"] for entry in result["skills"]}
    assert all(credits[k] == 2 for k in ("select", "copy", "transfer"))
    assert credits.get("search", 0) == (2 if method == "filter" else 0)
    return positions, hashlib.sha256(expected.encode()).hexdigest(), credits.get("search", 0)


def folder(case, number, seed, method):
    state, _, column, edge, criterion, target = case.source("ubuntu", number, seed, recall=False)
    original = state["rows"].index(target)
    if method == "sort":
        down = 4 if column == "size" else 2 if edge is max else 3
        state = case.keys("F10", "Esc", "Tab", "Tab", "Tab", "Space", *(["Down"] * down), "Enter", "Tab")
        page = case.active(state)["fieldPage"]
        assert page["sort"] == column
        state = case.keys("Home" if page["descending"] == (edge is max) else "End")
    else:
        state = case.keys("Home", *(["Down"] * original))
    assert state["rows"][state["cursor"]] == target
    after = case.submit(state)
    assert after["solved"] == state["solved"] + 1 and after["errors"] == 0
    assert target in after["rows"]
    return state["task"], column, edge.__name__, original + 1, target[0], len(state["rows"])


class CountTransfers(LiveAdaptationTests):
    moves = 0

    def keys(self, *sequence):
        self.moves += sequence.count("LCtrl+X")
        return super().keys(*sequence)


def paired(output, seeds):
    with (output / "journal.csv").open("w", encoding="utf-8") as stream:
        out = csv.writer(stream, lineterminator="\n")
        out.writerow(("seed", "first", "first_row", "second", "second_row", "output_sha256", "search", "go_to_line"))
        for seed in seeds:
            with temporary(JournalExtract) as case:
                a = journal(case, seed, "filter")
            with temporary(JournalExtract) as case:
                b = journal(case, seed, "go")
            assert a[:2] == b[:2]
            out.writerow((seed, *a[0][0], *a[0][1], a[1], a[2], b[2]))
    print("PASS journal", len(seeds), "pairs", flush=True)

    with (output / "files.csv").open("w", encoding="utf-8") as stream:
        out = csv.writer(stream, lineterminator="\n")
        out.writerow(("seed", "column", "goal", "position", "file", "total"))
        for number in (8, 9):
            for seed in seeds:
                with temporary(FileOrderHints) as case:
                    a = folder(case, number, seed, "sort")
                with temporary(FileOrderHints) as case:
                    b = folder(case, number, seed, "scan")
                assert a == b
                out.writerow((seed, *a[1:]))
    print("PASS Files", 2 * len(seeds), "pairs", flush=True)

    with (output / "mail.csv").open("w", encoding="utf-8") as stream:
        out = csv.writer(stream, lineterminator="\n")
        out.writerow(("seed", "action", "typed", "pasted", "independent_typed", "independent_pasted"))
        for seed in seeds:
            with temporary(WorkdayChangeDraft) as case:
                typed = case.draft_transfer("ubuntu", seed, "typed")
            with temporary(WorkdayChangeDraft) as case:
                pasted = case.draft_transfer("ubuntu", seed, "pasted")
            for skill in ("select", "copy", "transfer", "save"):
                first, second = typed.get(skill, (0, 0)), pasted.get(skill, (0, 0))
                assert tuple(y-x for x, y in zip(first, second)) == ((0, 0) if skill == "save" else (1, 1))
                out.writerow((seed, skill, first[0], second[0], first[1], second[1]))
    print("PASS mail", len(seeds), "pairs", flush=True)

    with (output / "origins.csv").open("w", encoding="utf-8") as stream:
        out = csv.writer(stream, lineterminator="\n")
        out.writerow(("seed", "route", "select", "copy", "transfer", "save"))
        for seed in seeds:
            for route in ("abandoned", "duplicate", "noop", "restored"):
                with temporary(WorkdayChangeDraft) as case:
                    result = case.draft_transfer("ubuntu", seed, route)
                scores = [result.get(skill, (0, 0))[1] for skill in ("select", "copy", "transfer", "save")]
                assert scores == [int(route == "restored")] * 3 + [1], (seed, route, result)
                out.writerow((seed, route, *scores))
    print("PASS draft provenance", 4 * len(seeds), "routes", flush=True)

    with (output / "adaptation.csv").open("w", encoding="utf-8") as stream:
        out = csv.writer(stream, lineterminator="\n")
        out.writerow(("hint_on_move", "round", "kind"))
        moves = []
        for hint in (False, True):
            with temporary(CountTransfers) as case:
                series, score = case.handoff_series("ubuntu", hint, rounds=12)
            assert score["solved"] == 60 and not score["errors"] and not score["saveError"]
            assert set(series) == {0, 1, 2} and all(a != b for a, b in zip(series, series[1:]))
            # A round starting with the path also contains a move. Count
            # actual cut gestures separately and compare with the saved skill.
            skill, = [s for s in score["skills"] if s["id"] == "file-cut"]
            assert case.moves == skill["solved"] == sum(kind in (1, 2) for kind in series)
            assert skill["independent"] == (0 if hint else case.moves)
            moves.append(case.moves)
            for i, kind in enumerate(series, 1):
                out.writerow((int(hint), i, ("copy", "move", "path_and_move")[kind]))
        assert moves[1] > moves[0], moves
    print("PASS adaptation", moves, flush=True)


if __name__ == "__main__":
    folder_path = Path(sys.argv[1])
    folder_path.mkdir(exist_ok=True, parents=True)
    paired(folder_path, range(int(sys.argv[2]) if len(sys.argv) > 2 else 24))
