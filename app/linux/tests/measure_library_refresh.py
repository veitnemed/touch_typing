"""Measure both wire forms on the same warm, isolated Linux engine.

Run with the installed Linux directory on PYTHONPATH and redirect stdout to CSV.
Do not include rendering, fixture setup, the size probe or equality checks in timings.
"""
from collections import defaultdict
from contextlib import closing
import csv
import json
import math
import os
from statistics import median
import sys
from tempfile import TemporaryDirectory
from time import perf_counter_ns
from types import SimpleNamespace
from unittest.mock import patch

import platform_linux
from platform_linux import Engine, refresh_library


def measure(engine, out, pairs=300):
    plans = {
        lang: dict(layout=lang, forward="Super+Space", backward="Super+Shift+Space", rightAltMode=alt,
                   freshAttempts=True, dock=["editor", "terminal"], desktopBindings={})
        for lang, alt in (("RU", "alt"), ("EN", "altgr"))}
    library = engine.call("configure", **plans["EN"])
    times = defaultdict(list)
    sizes = {}
    for lang, options in plans.items():
        for mode in ("full", "reuse"):
            lengths = []

            def count_bytes(line):
                lengths.append(len(line) + 1)  # terminating LF
                return json.loads(line)

            with patch.object(platform_linux, "json", SimpleNamespace(loads=count_bytes, dumps=json.dumps)):
                refresh_library(engine.call, library if mode == "reuse" else None, **options)
            sizes[lang, mode], = lengths

    for index in range(-32, pairs):
        lang = ("RU", "EN")[index % 2]
        modes = ("full", "reuse") if index % 4 < 2 else ("reuse", "full")
        results = {}
        for mode in modes:
            previous = library if mode == "reuse" else None
            start = perf_counter_ns()
            result = refresh_library(engine.call, previous, **plans[lang])
            elapsed = (perf_counter_ns() - start) / 1e6
            results[mode] = result
            if index >= 0:
                times[lang, mode].append(elapsed)
        if results["full"] != results["reuse"] or engine.storage_error:
            raise RuntimeError(f"Library changed in pair {index}")
        library = results["reuse"]

    out.writerow(("layout", "reply", "pairs", "wire_bytes", "p50_ms", "p95_ms", "p99_ms"))
    for key, samples in sorted(times.items()):
        samples.sort()
        out.writerow((*key, len(samples), sizes[key], round(median(samples), 3),
                      *(round(samples[math.ceil(len(samples)*p) - 1], 3) for p in (.95, .99))))


if __name__ == "__main__":
    with TemporaryDirectory() as home, patch.dict(os.environ, XDG_DATA_HOME=home,
                                                  XDG_CONFIG_HOME=home, NABIRASHKA_DEV_PROFILE=""):
        with closing(Engine()) as child:
            measure(child, csv.writer(sys.stdout, lineterminator="\n"))
