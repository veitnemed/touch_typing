"""Pair full and reduced Live clock polls at an identical point in each lesson.

Use the installed Linux directory on PYTHONPATH, and redirect stdout to CSV.
Clock advancement is simulated. The measured request latencies use real time.
"""
from collections import defaultdict
import csv
import json
import math
from statistics import median
import sys
from time import perf_counter_ns
from types import SimpleNamespace
from unittest.mock import patch

import platform_linux
from test_live_clock import LiveClock, ROUTES
from selection_live import workspace_request


def measure(case, out, lesson, keys, pairs=150):
    case.begin(lesson)
    started = case.tap(*keys)
    current = case.advance(1234)
    view = SimpleNamespace(host=SimpleNamespace(call=case.engine.call), state=started)
    times = defaultdict(list)
    lengths = {}
    for compact in (False, True):
        received = []

        def count(line):
            received.append(len(line) + 1)
            return json.loads(line)

        with patch.object(platform_linux, "json", SimpleNamespace(loads=count, dumps=json.dumps)):
            workspace_request(view, "selection-state", clockOnly=compact)
        lengths[compact], = received
    for index in range(-16, pairs):
        for compact in ((False, True) if index % 2 else (True, False)):
            start = perf_counter_ns()
            response = workspace_request(view, "selection-state", clockOnly=compact)
            elapsed = (perf_counter_ns() - start) / 1e6
            case.assertEqual(current, response)
            if index >= 0:
                times[compact].append(elapsed)
    for compact, values in sorted(times.items()):
        values.sort()
        out.writerow((lesson, "timer" if compact else "full", pairs, lengths[compact], round(median(values), 3),
                      *(round(values[math.ceil(len(values)*p) - 1], 3) for p in (.95, .99))))
    case.engine.call("selection-leave")


if __name__ == "__main__":
    out = csv.writer(sys.stdout, lineterminator="\n")
    out.writerow(("lesson", "reply", "pairs", "wire_bytes", "p50_ms", "p95_ms", "p99_ms"))
    case = LiveClock()
    try:
        case.setUp()
        for lesson, keys in ROUTES:
            measure(case, out, lesson, keys)
    finally:
        case.doCleanups()
