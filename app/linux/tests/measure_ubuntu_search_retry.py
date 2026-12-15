"""Compare 24 Ubuntu search retries through the released engine's keyboard protocol.

The examples are ordinary lookups in the simulated course. No command is sent
to a system shell. Each pair differs by one rejected input during round one.
"""
import csv
from pathlib import Path
from shlex import quote
import sys

from test_terminal_adaptation import TerminalAdaptationTests

FIELDS = ("seed", "errorOnStep", "operation", "cleanOrder", "errorOrder",
          "cleanFirstChanged", "errorFirstChanged")
SEEDS = (14, 1, 5, 13, 0, 6)


# Index, journal, receipt, word, deferred status, phrase and literal stamp.
# Paths here are relative to the starting folder, as typed in the lesson.
MATERIALS = (
    ("slots.txt", "../Documents/counter logs/pickup.log", "../Documents/pickup-receipts.txt",
     "FREE", "RESERVED", "CHECK IN", "PASS [OK]"),
    ("guest-list.txt", "../Downloads/front-desk.log", "visitor cards/issued.txt",
     "STAFF", "PENDING", "GUIDE ARRIVES", "MAP [B]"),
    ("service intake.txt", "../Downloads/repair/shift.log", "repair-counter.txt",
     "SPARE", "WAITING", "FIX START", "POWER [OK]"),
    ("receipts.txt", "../Documents/audit/dispatch.log", "../Documents/day end.txt",
     "SENT", "REVIEW", "CLERK READY", "CLOSE [2]"),
    ("library register.txt", "../Downloads/library shift.log", "returns.txt",
     "RETURNED", "LOAN", "BOX OPEN", "DROP [5]"),
    ("night route.txt", "../Documents/relay.log", "counter checks/relay-receipts.txt",
     "STORED", "ACCEPTED", "SIGN OFF", "HANDOVER [E]"),
)


def queries(index):
    source, log, receipt, first, second, event, stamp = MATERIALS[index]

    def request(word, path, flag=""):
        kind = "phrase" if flag == "-F" else "word"
        place = "parent" if path.startswith("../") else "nested" if "/" in path else "local"
        condition = (place, " " in path, flag)
        return kind, condition, " ".join(x for x in ("grep", flag, quote(word), quote(path)) if x)

    yield request(first, source, "-i" if index in (1, 3) else "")
    related = request(second, receipt if index in (2, 5) else source)
    opened = request(event, log, "-F")
    yield from (opened, related) if index in (2, 5) else (related, opened)
    yield request(stamp, receipt, "-F")


def attempt(seed, fault):
    case = TerminalAdaptationTests()
    case.setUp()
    try:
        order = []
        case.begin(seed=seed, desktop="ubuntu", number=7)
        for turn in range(3):
            task = case.state["task"]
            material, = [i for i, items in enumerate(MATERIALS) if items[3] in task]
            order.append(material)
            for index, (_, _, command) in enumerate(queries(material), 1):
                if turn == 0 and index == fault:
                    previous = case.state["task"]
                    case.send("typo", fail=True)
                    assert case.state["task"] == previous
                case.advance(800)
                case.send(command)
                assert case.state["practice"]["solved"] == 4 * turn + index
        score = case.engine.call("selection-finish")["practice"]
        assert (score["solved"], score["completed"], score["errors"]) == (12, 3, int(bool(fault)))
        assert len(set(order)) == len(order)
        return order
    finally:
        case.doCleanups()


def first_new(order, step):
    kind, condition, _ = list(queries(order[0]))[step - 1]
    following = (item for index in order[1:] for item in queries(index))
    for n, (operation, other, _) in enumerate(following, 1):
        if operation == kind and condition != other:
            return n
    return 9  # Two rounds of four steps ended without a new condition.


def compare(out):
    reference = Path(__file__).resolve().parents[2] / "qa/precision/terminal-retry-2.9.30.csv"
    with reference.open(encoding="utf-8") as f:
        expected = [row for row in csv.DictReader(f) if row["desktop"] == "ubuntu"]
    assert len(SEEDS) == len(MATERIALS)
    assert len(expected) == len(SEEDS) * 4
    writer = csv.writer(out, lineterminator="\n")
    writer.writerow(FIELDS)
    for material, seed in enumerate(SEEDS):
        clean = attempt(seed, 0)
        for step in range(1, 5):
            after = attempt(seed, step)
            assert clean[0] == after[0] == material
            op = list(queries(material))[step - 1][0]
            a, b = first_new(clean, step), first_new(after, step)
            row = [seed, step, op, "".join(map(str, clean)), "".join(map(str, after)), a, b]
            old, = [r for r in expected if r["seed"] == str(seed) and r["errorOnStep"] == str(step)]
            assert list(map(str, row)) == [old[k] for k in FIELDS], (row, old)
            writer.writerow(row)
            out.flush()


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run without -O to check the course reference.")
    compare(sys.stdout)
