"""Replay complete practices with visible prompts, publishing observed counts.

Set TOUCH_TYPING_ENGINE to the built binary. Run this file separately from
unittest. The clock below is virtual. It cannot measure typing speed, human
learning or the performance of either native window system.
"""
from argparse import ArgumentParser
import csv
import hashlib
import json
from pathlib import Path
import re
import time
import traceback

import test_field_assignments as boards
from test_editor_workshop import LESSONS, gestures
from test_night_express import NightExpressTests
from test_terminal_basics import BasicsTests


class Replay(NightExpressTests):
    gesture = boards.FieldAssignments.gesture
    enter = BasicsTests.enter

    def terminal(self, s):
        if s["following"]:
            self.advance(2000)
            return self.tap("LCtrl", "C")
        if s["coach"]:
            if not s["coach"]["command"]:
                s = self.tap("F1")
            cmd = s["coach"]["command"]
        else:
            if "  ↵" not in s["hint"]:
                s = self.tap("F1")
            cmd, delimiter, _ = s["hint"].partition("  ↵")
            assert delimiter, (s["task"], s["hint"])
        assert cmd and not s["input"]
        assert self.enter(cmd)["input"] == cmd
        return self.tap("Enter")

    def express(self, s):
        step = s["solved"]
        if not step:
            return self.run_cell()
        offset = 0 if step <= 3 else 3
        message = s["notebook"]["cells"][offset]["output"]
        order_id = re.search(r"[зЗ]аказ №(\d+)", message)[1]
        orders, cargo, trains = [list(csv.reader(f["text"].splitlines()))[1:] for f in s["files"][1:]]
        [order] = [row for row in orders if row[0] == order_id]
        _, city, quantity, shelf = order
        if step - offset == 1:
            self.copy_rows(1, order_id)
        elif step - offset == 2:
            self.copy_rows(2, shelf, sum(r[0] == shelf for r in cargo))
        else:
            services = [r for r in trains if r[1] == city]
            [match] = [i for i, row in enumerate(services, 1) if int(row[3]) >= int(quantity)]
            self.copy_rows(3, city, match=match)
        self.paste()
        return self.run_cell()

    def attempt(self, state, lesson, desktop):
        if lesson == "night-express":
            return self.express(state)
        if lesson.startswith(("field-terminal-", "field-basics-")):
            return self.terminal(state)
        if lesson == "selection-tabs":
            return self.solve_piece(state)
        keys = gestures(state, desktop) if lesson in LESSONS else boards.guided(state)
        for chord in keys:
            state = self.gesture(chord)
        return state

    def sample(self, lesson, desktop, seed, minimum):
        data = {"id": lesson, "desktop": desktop, "seed": seed, "clock": "virtual", "steps": 0}
        begin = time.monotonic()
        q = {"keys": 0, "hints": 0}
        send = self.engine.call

        def observe(command, **values):
            if command == "selection-key" and values["pressed"]:
                if values["key"] == "F1":
                    q["hints"] += 1
                else:
                    q["keys"] += 1
            return send(command, **values)

        self.engine.call = observe
        s = {}
        try:
            s = observe("selection-start", id=lesson, desktopProfile=desktop, seed=seed,
                        verifyClock=True, practiceSeconds=600)
            materials, cues, prompts, outcomes = set(), set(), set(), set()
            sessions, current = [], None
            signature = None
            for _ in range(max(500, minimum * 32)):
                if current != s["session"]:
                    if signature is not None:
                        # Some desks open with the same empty form or prompt. Include
                        # the contents encountered during the work, not just page one.
                        materials.add(signature.hexdigest()[:16])
                    current = s["session"]
                    assert current not in sessions
                    sessions.append(current)
                    signature = hashlib.sha256()
                p = s["practice"]
                assert not s["finished"] and not s["paused"] and not p["errors"]
                assert not s.get("stageComplete") and not s.get("saveError")
                assert p["completed"] == len(sessions) - 1
                if p["lastResult"]:
                    outcomes.add(p["lastResult"])
                data["steps"] = p["solved"]
                if p["solved"] >= minimum and p["completed"] >= 3 and not s["solved"]:
                    break
                cues.add(s["cue"]["label"])
                prompts.add(s["task"])
                self.advance(150)
                sample = [s.get(name) for name in ("task", "rows", "history", "scriptTitle", "tabs")]
                sample.append([file.get("text") for file in s.get("files", [])])
                signature.update(json.dumps(sample, sort_keys=True, ensure_ascii=False).encode())
                s = self.attempt(s, lesson, desktop)
            else:
                raise RuntimeError("No hand-off")
            assert len(materials) >= 2, "Less than two distinct sets of tasks and visible data in the completed rounds"
            data.update(rounds=p["completed"], inputs=q["keys"], hints=q["hints"],
                        contexts=len(materials), prompts=len(prompts), skill=s["cue"]["skill"],
                        phases=sorted(cues), outcomes=len(outcomes), independent=p["independent"],
                        activeVirtualSec=p["seconds"])
            self.assertTrue(p["running"])
            final = self.advance(600000)
            self.assertTrue(final["finished"])
            self.assertEqual((600, p["solved"], p["completed"]),
                             tuple(final["practice"][key] for key in ("seconds", "solved", "completed")))
        except Exception as exc:
            data.update(error=str(exc), task=s.get("task"), hint=s.get("hint"),
                        feedback=s.get("feedback"), trace=traceback.format_exc(limit=4))
        finally:
            self.engine.call = send
            data["wallSec"] = round(time.monotonic() - begin, 3)
        return data


def main():
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("file", type=Path)
    parser.add_argument("--desktop", choices=["ubuntu", "windows", "both"], default="both")
    parser.add_argument("--pattern", default=".*")
    parser.add_argument("--seeds", default="417,1176")
    parser.add_argument("--minimum", type=int, default=30)
    args = parser.parse_args()
    runner = Replay()
    runner.setUp()
    total = failures = 0
    desktops = ("ubuntu", "windows") if args.desktop == "both" else (args.desktop,)
    try:
        with args.file.open("w", encoding="utf-8") as out:
            for desktop in desktops:
                catalog = runner.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)
                ids = [row["id"] for group in catalog["classes"]
                       for row in group["assignments"] + group.get("terminalLessons", [])]
                for lesson in [*ids, *LESSONS]:
                    if not re.fullmatch(args.pattern, lesson):
                        continue
                    for seed in map(int, args.seeds.split(",")):
                        item = runner.sample(lesson, desktop, seed, args.minimum)
                        print(json.dumps(item, ensure_ascii=False), file=out, flush=True)
                        total += 1
                        if "error" in item:
                            failures += 1
                        print("FAIL" if "error" in item else "OK", desktop, lesson, seed, item["steps"],
                              item.get("error", "")[:120], flush=True)
    finally:
        runner.doCleanups()
    print("PROTOCOL", total, "FAIL", failures)
    return int(bool(failures or not total))


if __name__ == "__main__":
    raise SystemExit(main())
