"""Measure how F1 affects two rounds, including a saved extension, on Ubuntu.

Run against the extracted package, with its root and app/linux/tests on
PYTHONPATH. Three isolated verification profiles start with the same card
and seed. A reads the displayed prompts, sometimes requesting F1. B copies
only the exercise actions in the first round. C repeats A, including F1,
until extension, then copies only the exercise actions. The second material
may depend on assistance in the first, so B is never used in the second pair.

All gestures come from A, even when B or C does not request F1. This checks
accounting and repeatability, not learning or independent problem solving.
"""
from contextlib import contextmanager
import csv
import os
from pathlib import Path
import sys
from unittest.mock import patch
from xml.etree import ElementTree

from catalog_expectations import CODE_CARDS
from measure_live_precision import Replay
from platform_linux import ROOT


@contextmanager
def profile():
    case = Replay()
    try:
        case.setUp()
        yield case
    finally:
        case.doCleanups()


def start(case, lesson, seed):
    catalog = case.engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
    cards = [row["id"] for group in catalog["classes"]
             for row in group["assignments"] + group.get("terminalLessons", [])]
    cards += [row["id"] for row in catalog["selection"]["lessons"] if row["available"]]
    assert len(cards) == 77 and set(cards) == set(lessons()) and lesson in cards
    return case.engine.call("selection-start", id=lesson, desktopProfile="ubuntu",
                            seed=seed, verifyClock=True, practiceSeconds=600)


def lessons():
    yield from CODE_CARDS
    for group in ("ubuntu", "chrome", "basics", "terminal", "workday", "circle"):
        for i in range(1, 11):
            yield f"field-{group}-{i:02d}"


def finish(case, number):
    end = case.advance(600000)
    result = end["practice"]
    assert end["finished"] and result["done"] and not result["saveError"]
    if (ROOT / "VERSION").read_text().strip() == "3.1.10":
        # The earlier protocol only exposes the result and the on-disk counters.
        assert "skillsSaved" not in result
    else:
        assert result["skillsSaved"]
    assert result["completed"] == number and result["solved"] and not result["errors"]
    assert result["duration"] == result["seconds"] == 600 * number
    assert result["checked"] == number - 1
    assert not case.engine.pending.qsize() and not case.engine.disconnected and not case.engine.storage_error
    skills = {r["id"]: r for r in result["skills"]}
    assert len(skills) == len(result["skills"]) > 0
    xml = ElementTree.parse(case.path).findall("./LiveSkills/LiveSkillRecord")
    disk = {r.get("Key"): r for r in xml}
    assert len(disk) == len(xml) == len(skills)
    for k, r in skills.items():
        assert not (r["errors"] or r["corrected"] or r["withDemo"] or r["withPointer"])
        assert r["solved"] == r["independent"] + r["assisted"] > 0
        assert r["assisted"] == r["withHint"] + r["guided"]
        for field in ("solved", "independent", "assisted", "errors"):
            assert int(disk["ubuntu/" + k].get(field.capitalize())) == r[field], (k, field)
    return end, skills


def play(lesson, number, a, b, left, right, mirror=None):
    """B receives the same gestures except F1. An optional third copy receives all."""
    assert left["task"] == right["task"] and left.get("app") == right.get("app")
    start_count = left["practice"]["solved"]
    send = a.engine.call
    presses = hints = 0

    def paired(command, **values):
        nonlocal right, presses, hints
        assert command in {"selection-state", "selection-test-clock", "selection-key"}
        event = command == "selection-key"
        if event and values["key"] == "F1":
            hints += int(values["pressed"])
        else:
            right = b.engine.call(command, **values)
            if event:
                presses += int(values["pressed"])
        if mirror is not None:
            mirror.engine.call(command, **values)
        return send(command, **values)

    with patch.object(a.engine, "call", paired):
        for _ in range(350):
            a.advance(150)
            left = a.attempt(left, lesson, "ubuntu")
            x, y = left["practice"], right["practice"]
            assert all(x[k] == y[k] for k in ("solved", "errors", "completed")), (lesson, number)
            assert not x["errors"] and not left["finished"] and not right["finished"]
            if x["completed"] == number:
                break
            assert left["task"] == right["task"], (lesson, number)
        else:
            raise AssertionError((lesson, number, "round did not complete"))
    assert x["solved"] > start_count and presses > 0
    return x["solved"] - start_count, presses, hints


def rows(lesson, seed, number, counts, original, repeated, prior):
    actions, presses, hints = counts
    assert original.keys() == repeated.keys()
    for skill, first in sorted(original.items()):
        def changes(row):
            keys = ("solved", "independent", "withHint", "guided")
            delta = [row[k] - prior.get(skill, {}).get(k, 0) for k in keys]
            assert min(delta) >= 0 and sum(delta[1:]) == delta[0]
            return delta
        credits, independent, with_hint, guided = changes(first)
        total, without_f1, asked, shown = changes(repeated[skill])
        assert credits == total and asked == 0 and independent <= without_f1
        if hints == 0:
            assert independent == without_f1
        if credits:
            yield (lesson, seed, number, actions, presses, hints, skill, credits,
                   independent, with_hint, guided, without_f1, shown)


def extend(case, end):
    state = case.engine.call("selection-extend", session=end["session"])
    assert not state["finished"] and state["practice"]["duration"] == 1200
    return state


def compare(lesson, seed):
    with profile() as a, profile() as b, profile() as c:
        assert len({a.data, b.data, c.data}) == 3
        left, right, mirror = (start(r, lesson, seed) for r in (a, b, c))
        assert left["task"] == mirror["task"]
        counts = play(lesson, 1, a, b, left, right, mirror=c)
        end_a, first = finish(a, 1)
        _, other = finish(b, 1)
        end_c, warm = finish(c, 1)
        assert first == warm, (lesson, seed, "first-round mismatch")
        assert end_a["practice"]["independent"] == end_c["practice"]["independent"] == 0
        yield from rows(lesson, seed, 1, counts, first, other, {})

        counts = play(lesson, 2, a, c, extend(a, end_a), extend(c, end_c))
        end_a, second = finish(a, 2)
        end_c, other = finish(c, 2)
        assert end_c["practice"]["independent"] == 1
        assert end_a["practice"]["independent"] == int(counts[2] == 0)
        yield from rows(lesson, seed, 2, counts, second, other, first)


def main():
    if not __debug__:
        raise SystemExit("Run without -O to enable assertions.")
    assert Path(os.environ["TOUCH_TYPING_ENGINE"]).resolve() == (ROOT / "engine/TouchTyping.Engine").resolve()
    print("Package", (ROOT / "BUILD_SHA").read_text().strip(), file=sys.stderr)
    target = csv.writer(sys.stdout, lineterminator="\n")
    target.writerow(("lesson", "seed", "round", "actions", "keys", "f1", "skill", "credits",
                     "independent", "withHint", "guided", "noF1Independent", "noF1Guided"))
    for lesson in lessons():
        for seed in (417, 1176):
            target.writerows(compare(lesson, seed))
            sys.stdout.flush()
        print("PASS", lesson, file=sys.stderr, flush=True)


if __name__ == "__main__":
    main()
