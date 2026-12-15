"""Record working set boundaries under many ordinary Ubuntu editor actions.

No GUI and no accelerated clock. This is a throughput test, not a timed
exercise. Five clock polls per solved action approximate the total number
of state exchanges in the half-hour run without waiting for each tick.
"""
from contextlib import closing
import csv
import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
from time import monotonic
from unittest.mock import patch

from diagnostic_gestures import diagnostic_gestures
from platform_linux import Engine, ROOT


def memory(engine):
    status = Path("/proc", str(engine.process.pid), "status").read_text().splitlines()
    entries = {line.split(":")[0]: int(line.split()[1]) for line in status
               if line.startswith(("VmRSS:", "RssAnon:", "RssFile:", "RssShmem:"))}
    return entries["VmRSS"], entries["RssAnon"], entries["RssFile"], entries["RssShmem"]


def run(out, steps):
    assert steps > 0 and steps % 120 == 0
    version = (ROOT / "VERSION").read_text().strip()
    assert Path(os.environ["TOUCH_TYPING_ENGINE"]).resolve() == (ROOT / "engine/TouchTyping.Engine").resolve()
    with closing(Engine()) as engine:
        engine.require_typing_protocol()
        engine.call("configure", layout="EN", platform="linux", freshAttempts=True)
        catalog = engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        lesson, = (item for item in catalog["selection"]["lessons"]
                   if item["id"] == "diagnostics" and item["available"])
        view = engine.call("selection-start", id=lesson["id"], desktopProfile="ubuntu", practiceSeconds=600)
        writer = csv.writer(out, lineterminator="\n")
        writer.writerow(("version", "wall_s", "actions", "rounds", "key_events", "polls", "errors",
                         "pending", "rss_kib", "anonymous_kib", "file_kib", "shared_kib"))
        started = monotonic()
        events = polls = 0
        for step in range(1, steps + 1):
            for chord in diagnostic_gestures(view):
                keys = chord.split("+")
                for down in (True, False):
                    for key in keys if down else reversed(keys):
                        view = engine.call("selection-key", key=key, pressed=down, repeat=False,
                                           session=view["session"])
                        events += 1
            practice = view["practice"]
            assert view["session"] and not view["finished"]
            assert practice["solved"] == step and not practice["errors"]
            for _ in range(5):
                state = engine.call("selection-state", clockOnly=True, session=view["session"])
                polls += 1
                assert state["session"] == view["session"] and state["practice"]["solved"] == step
            assert not engine.disconnected and not engine.storage_error and not engine.pending.qsize()
            if step % 120 == 0:
                assert practice["completed"] == step // 20
                writer.writerow((version, round(monotonic() - started, 2), step, practice["completed"],
                                 events, polls, practice["errors"], engine.pending.qsize(), *memory(engine)))
                out.flush()
        engine.call("selection-leave", session=view["session"])


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run without -O so the route checks remain active.")
    with TemporaryDirectory() as home, patch.dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home,
                                                  NABIRASHKA_DEV_PROFILE="", TOUCH_TYPING_QA_LEGACY_LIVE="0"):
        run(sys.stdout, int(sys.argv[1]))
