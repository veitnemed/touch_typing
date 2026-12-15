"""Replay each chapter with a new profile per seed.

Make the transitions through real assignments, not by manufacturing XML.
If the paced interval leaves a chapter unfinished, the preparatory work
after that interval is excluded from all measurements.
"""
import argparse
import json
from pathlib import Path

from measure_live_precision import Replay


def unlock_next(runner, lesson, desktop, seed):
    for attempt in range(7):
        serial = runner.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)["serial"]
        if serial["finished"] or serial["current"] != lesson:
            return
        state = runner.engine.call("selection-start", id=lesson, desktopProfile=desktop,
                                   seed=seed+attempt, verifyClock=True)
        for _ in range(140):
            if state["finished"]:
                break
            state = runner.attempt(state, lesson, desktop)
        assert state["finished"] and state["saved"] and state["errors"] == 0
    raise AssertionError("Chapter was not completed")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("file", type=Path)
    parser.add_argument("--seeds", default="417,1176")
    parser.add_argument("--desktop", choices=["ubuntu", "windows", "both"], default="both")
    args = parser.parse_args()
    desktops = ("ubuntu", "windows") if args.desktop == "both" else (args.desktop,)
    with args.file.open("w", encoding="utf-8") as out:
        for desktop in desktops:
            for seed in map(int, args.seeds.split(",")):
                runner = Replay()
                runner.setUp()
                try:
                    serial = runner.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)["serial"]
                    for chapter in serial["chapters"]:
                        lesson = chapter["id"]
                        result = runner.sample(lesson, desktop, seed, 30, True)
                        assert "error" not in result, result
                        print(desktop, seed, lesson, result["steps"], result["rounds"], flush=True)
                        unlock_next(runner, lesson, desktop, seed)
                        # Include the saved archive only after completing the chapter.
                        # Counts above still end at the simulated time boundary.
                        saved = runner.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)["serial"]
                        result["archive"] = dict(
                            folder=saved["folder"], finished=saved["finished"],
                            chapters=[{k: c[k] for k in ("id", "complete", "collected", "required", "receipt")}
                                      for c in saved["chapters"]])
                        print(json.dumps(result, ensure_ascii=False), file=out, flush=True)
                    assert runner.engine.call("lab-catalog", desktopProfile=desktop)["serial"]["finished"]
                finally:
                    runner.doCleanups()


if __name__ == "__main__":
    main()
