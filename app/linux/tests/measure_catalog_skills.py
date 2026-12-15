"""Measure the optional search vocabulary with an isolated Ubuntu engine.

From the repository root, set PYTHONPATH=app/linux and TOUCH_TYPING_ENGINE to
the built executable. Prints CSV. Times are round trips, sizes are UTF-8 JSON
after parsing and compact encoding. Neither is a GUI latency measurement.
"""
from contextlib import closing
import json
import os
import statistics
import tempfile
import time
from unittest.mock import patch

from platform_linux import Engine


def measure(engine):
    def fetch(name):
        return engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True, skillsFor=name)

    catalog = fetch("")
    assert not catalog.get("practiceSkills")
    names = [""] + [course["id"] for course in catalog["classes"]]
    samples = {}
    for i in range(105):
        # Rotate the first request. Five warm-ups per section precede the sample.
        for name in names[i % len(names):] + names[:i % len(names)]:
            start = time.perf_counter_ns()
            result = fetch(name)
            elapsed = (time.perf_counter_ns() - start) / 1000000
            assert (result["practiceSkills"] is None) == (name == "")
            assert dict(result, practiceSkills=None) == catalog
            size = len(json.dumps(result, ensure_ascii=False, separators=(",", ":")).encode())
            count = len(result["practiceSkills"] or {})
            if i >= 5:
                samples.setdefault((name, size, count), []).append(elapsed)
    print("section,bytes,cards,n,median_ms,p95_ms")
    assert len(samples) == len(names)
    for (name, size, count), values in sorted(samples.items()):
        assert len(values) == 100
        print(f"{name or 'home'},{size},{count},100,{statistics.median(values):.3f},{sorted(values)[94]:.3f}")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as home, patch.dict(
            os.environ, XDG_DATA_HOME=home, TOUCH_TYPING_QA_DATA_ROOT=home, NABIRASHKA_DEV_PROFILE=home):
        with closing(Engine(verify=True)) as engine:
            measure(engine)
