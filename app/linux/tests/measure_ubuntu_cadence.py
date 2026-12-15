"""Compare action and timer traffic on the ordinary packaged Ubuntu engine.

Use two ten-minute segments of real time. Vary the two inputs independently.
The four runs use separate profiles in the same VM. A unit of work is one
solved diagnostic step, even if its keyboard route includes several chords.
"""
from contextlib import closing
import csv
import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
from time import monotonic, sleep
from unittest.mock import patch
from xml.etree import ElementTree

from diagnostic_gestures import diagnostic_gestures
from platform_linux import Engine, ROOT


def memory(engine):
    path = Path("/proc", str(engine.process.pid), "status")
    names = ("VmRSS", "RssAnon", "RssFile", "RssShmem", "VmHWM", "Threads")
    fields = {line.split(":")[0]: int(line.split()[1]) for line in path.read_text().splitlines()
              if line.split(":")[0] in names}
    return [fields[key] for key in names]


def solve(engine, view):
    count = 0
    previous = view["practice"]["solved"]
    for chord in diagnostic_gestures(view):
        keys = chord.split("+")
        for down in (True, False):
            for key in keys if down else reversed(keys):
                view = engine.call("selection-key", session=view["session"], pressed=down, key=key, repeat=False)
                count += 1
    assert view["practice"]["solved"] == previous + 1 and view["practice"]["errors"] == 0
    return view, count


def wait_until(due):
    remaining = due - monotonic()
    if remaining > 0:
        sleep(remaining)


def run(home, action_factor, timer_factor, out):
    assert action_factor in (1, 10) and timer_factor in (1, 10)
    assert Path(os.environ["TOUCH_TYPING_ENGINE"]).resolve() == (ROOT / "engine/TouchTyping.Engine").resolve()
    lesson = "diagnostics"
    actions = polls = events = 0
    writer = csv.writer(out, lineterminator="\n")
    writer.writerow(("action_rate", "timer_rate", "wall_s", "active_s", "actions", "rounds", "events",
                     "polls", "errors", "pending", "rss_kib", "anonymous_kib", "file_kib", "shared_kib",
                     "peak_kib", "threads"))
    with closing(Engine()) as engine:
        engine.require_typing_protocol()
        engine.call("configure", layout="EN", platform="linux", freshAttempts=True)
        catalog = engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        assert any(x["id"] == lesson and x["available"] for x in catalog["selection"]["lessons"])
        view = engine.call("selection-start", id=lesson, desktopProfile="ubuntu", practiceSeconds=600)

        def observe(result):
            assert not engine.pending.qsize() and not engine.disconnected and not engine.storage_error
            assert result["solved"] == actions and result["completed"] == actions // 20
            assert result["errors"] == 0
            writer.writerow((action_factor, timer_factor, round(monotonic() - start, 3),
                             result["seconds"], actions, result["completed"], events, polls,
                             result["errors"], engine.pending.qsize(), *memory(engine)))
            out.flush()

        start = monotonic()
        for period in range(2):
            if period:
                view = engine.call("selection-extend", session=view["session"])
                assert not view["finished"] and view["practice"]["duration"] == 1200
            begin = monotonic()
            # A 98 ms grid gives the same 4.9 s baseline as the hour trial.
            # Keep twelve seconds in hand for a clean timed ending.
            for tick in range(6000):
                step = tick % (50 // action_factor) == 0
                clock = tick % (10 // timer_factor) == 0
                if not (step or clock):
                    continue
                wait_until(begin + tick * .098)
                if step:
                    view, count = solve(engine, view)
                    actions += 1
                    events += count
                if clock:
                    reply = engine.call("selection-state", clockOnly=True, session=view["session"])
                    assert reply.get("clockOnly") and reply["session"] == view["session"]
                    assert reply["practice"]["solved"] == actions and not reply["practice"]["errors"]
                    polls += 1
                if tick % 100 == 0:
                    observe(reply["practice"])
            wait_until(begin + 600.5)
            view = engine.call("selection-state", clockOnly=True, session=view["session"])
            polls += 1
            result = view["practice"]
            assert view["finished"] and result["skillsSaved"] and not result["saveError"]
            assert result["activeMilliseconds"] == (period + 1) * 600000 and result["endReason"] == "time"
            assert actions == (period + 1) * 120 * action_factor
            assert polls == (period + 1) * (600 * timer_factor + 1)
            observe(result)
        engine.call("selection-leave", session=view["session"])

    with closing(Engine()) as reopened:
        reopened.call("configure", layout="EN", platform="linux", freshAttempts=True)
        summary = reopened.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        assert next(row for row in summary["selection"]["lessons"] if row["id"] == lesson)["best"]
        profile = Path(home, "TouchTypingStudio", "progress.xml")
        rows = ElementTree.parse(profile).findall("./LiveSkills/LiveSkillRecord")
        assert len(rows) == 2 and all(int(row.get("Errors")) == 0 for row in rows)
        saved = {row.get("Key"): int(row.get("Solved")) for row in rows}
        assert saved == {"ubuntu/issue": actions // 2, "ubuntu/fix": actions // 2}, saved


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Use assertions for all input, result and persistence checks.")
    with TemporaryDirectory() as home, patch.dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home,
                                                  NABIRASHKA_DEV_PROFILE="", TOUCH_TYPING_QA_LEGACY_LIVE="0"):
        run(home, int(sys.argv[1]), int(sys.argv[2]), sys.stdout)
