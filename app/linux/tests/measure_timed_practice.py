"""Timed, ordinary Linux engine from an extracted archive. No verification clock.

Use PYTHONPATH=<extracted directory> and TOUCH_TYPING_ENGINE=<installed engine>.
Records only aggregate observations. The input comes from the visible JSON task.
"""
from argparse import ArgumentParser
from contextlib import closing
import csv
from math import ceil
import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
from time import monotonic, perf_counter_ns, sleep
from types import SimpleNamespace
from unittest.mock import patch
from xml.etree import ElementTree

import gi
gi.require_version("Gdk", "4.0")
gi.require_version("Gtk", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("Pango", "1.0")
from diagnostic_gestures import diagnostic_gestures
from platform_linux import Engine
from selection_live import workspace_request


def rss(child):
    status = Path("/proc", str(child.process.pid), "status").read_text().splitlines()
    return int(next(line.split()[1] for line in status if line.startswith("VmRSS:")))


def percentile(values, p):
    return round(sorted(values)[ceil(len(values) * p) - 1], 3)


def run(home, minutes, out):
    path = Path(home) / "TouchTypingStudio" / "progress.xml"
    samples, polls = [], []
    with closing(Engine()) as engine:
        engine.require_typing_protocol()
        engine.call("configure", layout="EN", platform="linux", freshAttempts=True)
        catalog = engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        lesson, = (item for item in catalog["selection"]["lessons"]
                   if item["id"] == "diagnostics" and item["available"])
        state = engine.call("selection-start", id=lesson["id"], desktopProfile="ubuntu", practiceSeconds=600)
        view = SimpleNamespace(host=SimpleNamespace(call=engine.call), state=state)
        out.writerow(("minutes", "wall_s", "active_s", "actions", "rounds", "errors", "key_events", "polls",
                      "p50_key_ms", "p95_key_ms", "p99_key_ms", "p95_poll_ms", "rss_kib", "profile_bytes"))
        started = monotonic()

        def poll():
            before = perf_counter_ns()
            view.state = workspace_request(view, "selection-state", clockOnly=True)
            polls.append((perf_counter_ns() - before) / 1e6)

        def solve():
            solved = view.state["practice"]["solved"]
            for chord in diagnostic_gestures(view.state):
                keys = chord.split("+")
                for down in (True, False):
                    for key in keys if down else reversed(keys):
                        before = perf_counter_ns()
                        view.state = workspace_request(view, "selection-key", key=key, pressed=down, repeat=False)
                        samples.append((perf_counter_ns() - before) / 1e6)
            practice = view.state["practice"]
            assert practice["solved"] == solved + 1 and practice["errors"] == 0, (solved, practice)
            assert not engine.disconnected and not engine.storage_error and not engine.pending.qsize()

        def observe():
            practice = view.state["practice"]
            out.writerow((minutes, round(monotonic() - started, 2), practice["seconds"], practice["solved"],
                          practice["completed"], practice["errors"], len(samples), len(polls),
                          *(percentile(samples, p) for p in (.5, .95, .99)), percentile(polls, .95),
                          rss(engine), path.stat().st_size))
            sys.stdout.flush()

        for segment in range(minutes // 10):
            if segment:
                view.state = workspace_request(view, "selection-extend")
                assert not view.state["finished"] and view.state["practice"]["duration"] == 600 * (segment + 1)
            for step in range(120):
                due = started + 600 * segment + step * 4.9
                while (delay := due - monotonic()) > 0:
                    sleep(min(delay, 1))
                    poll()
                    assert not view.state["finished"]
                solve()
                if (step + 1) % 20 == 0:
                    observe()
                    assert view.state["practice"]["completed"] == segment * 6 + (step + 1) // 20
            while not view.state["finished"]:
                assert monotonic() - started < 600 * (segment + 1) + 15
                sleep(.5)
                poll()
            result = view.state["practice"]
            assert result["activeMilliseconds"] == 600000 * (segment + 1)
            assert result["skillsSaved"] and not result["saveError"] and result["endReason"] == "time"
            observe()
        engine.call("selection-leave", session=view.state["session"])
    with closing(Engine()) as reopened:
        reopened.call("configure", layout="EN", platform="linux", freshAttempts=True)
        assert not reopened.storage_error
        saved = {node.get("Key"): int(node.get("Solved")) for node in
                 ElementTree.parse(path).findall("./LiveSkills/LiveSkillRecord")}
        for key in ("ubuntu/issue", "ubuntu/fix"):
            assert saved[key] == 6 * minutes, (key, saved[key])
        summary = reopened.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        assert next(item for item in summary["selection"]["lessons"] if item["id"] == lesson["id"])["best"]


if __name__ == "__main__":
    arguments = ArgumentParser()
    arguments.add_argument("--minutes", type=int, default=30)
    args = arguments.parse_args()
    if args.minutes < 10 or args.minutes % 10:
        arguments.error("Choose a positive multiple of ten minutes")
    with TemporaryDirectory() as root, patch.dict(os.environ, HOME=root, XDG_DATA_HOME=root, XDG_CONFIG_HOME=root,
                                                  NABIRASHKA_DEV_PROFILE="", TOUCH_TYPING_QA_LEGACY_LIVE="0"):
        run(root, args.minutes, csv.writer(sys.stdout, lineterminator="\n"))
