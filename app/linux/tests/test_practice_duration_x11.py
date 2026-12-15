"""Ten wall-clock minutes from the home card through a timed result and extension.

This is the ordinary, unseeded application. Only the delivery harness and the
disposable XDG directory are test infrastructure. No verification clock.
"""
from collections import defaultdict
import json
import subprocess
from time import monotonic, perf_counter_ns

from diagnostic_gestures import diagnostic_gestures
from test_preview2_native import QA
from test_route_lifetime_x11 import percentile, resident_kib
from test_selection_live_x11 import EditorWindow, out


class TimedPractice(EditorWindow):
    def __init__(self):
        super().__init__()
        self.samples = defaultdict(list)
        self.observations = []

    def call(self, operation, **payload):
        assert operation != "selection-test-clock" and not payload.get("verifyClock")
        started = perf_counter_ns()
        result = super().call(operation, **payload)
        elapsed = (perf_counter_ns() - started) / 1e6
        if operation == "selection-key":
            self.samples["key"].append(elapsed)
        elif operation == "selection-state" and result and result.get("clockOnly"):
            self.samples["timer"].append(elapsed)
        return result

    def observe(self, view, started):
        practice = view.state["practice"]
        record = dict(wall_s=round(monotonic() - started, 2), active_s=practice["seconds"],
                      solved=practice["solved"], rounds=practice["completed"], errors=practice["errors"],
                      gtk_kib=resident_kib("self"), engine_kib=resident_kib(self.engine.process.pid),
                      pending=self.engine.pending.qsize(), events=len(self.samples["key"]),
                      polls=len(self.samples["timer"]))
        self.observations.append(record)
        print("Timed practice", json.dumps(record, sort_keys=True), flush=True)

    def solve(self, view, step):
        for key in diagnostic_gestures(view.state):
            yield from self.chord(key)
        practice = view.state["practice"]
        assert (practice["solved"], practice["errors"]) == (step + 1, 0), (step, view.state["task"])

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        assert self.mode == "dashboard" and self.smoke is None
        yield from self.tab_to_card(self.dashboard_cards["home"])
        yield from self.until(lambda: self.mode == "home" and self.home_cards["code"].get_mapped())
        assert self.lab_desktop_profile() == "ubuntu"
        yield from self.tab_to_card(self.home_cards["code"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        assert self.live_practice_seconds == 600
        yield from self.tab_to_card(self.selection_training_cards["diagnostics"])
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        view = self.selection
        assert not view.state["practice"]["running"] and view.state["practice"]["remaining"] == 600
        started = monotonic()
        self.observe(view, started)
        for step in range(120):
            # Leave time for the last input and wait for the actual poll to
            # expire the exercise. The GTK loop stays responsive between keys.
            while monotonic() - started < step * 4.9:
                assert not view.state["finished"] and not view.state["paused"]
                yield
            yield from self.solve(view, step)
            if (step + 1) % 20 == 0:
                assert view.state["practice"]["completed"] == (step + 1) // 20
                self.observe(view, started)
            if step == 60:
                yield from self.proof("timed-midpoint", 100)
        while not view.state["finished"]:
            assert monotonic() - started < 620, "the timer did not finish"
            yield
        self.observe(view, started)
        result = view.state["practice"]
        assert (result["activeMilliseconds"], result["remaining"], result["endReason"]) == (600000, 0, "time")
        assert result["done"] and result["skillsSaved"] and not result["saveError"]
        assert result["solved"] == 120 and result["completed"] == 6 and result["errors"] == 0
        assert self.samples["timer"] and not self.engine.disconnected and not self.engine.storage_error
        assert not self.engine.pending.qsize()
        timings = {kind: dict(count=len(values), p50_ms=percentile(values, .5),
                               p95_ms=percentile(values, .95), p99_ms=percentile(values, .99))
                   for kind, values in self.samples.items()}
        print("Timed engine replies", json.dumps(timings, sort_keys=True), flush=True)
        (out / "timed-practice.json").write_text(json.dumps({
            "checkpoints": self.observations, "replies": timings}, sort_keys=True, indent=2) + "\n")
        yield from self.until(lambda: view.practice_result_controls["extend"].has_focus())
        yield from self.proof("timed-summary", 100)
        session = view.state["session"]
        yield from self.chord("Enter")
        assert view.state["session"] == session and not view.state["finished"]
        assert view.state["practice"]["duration"] == 1200
        yield from self.solve(view, 120)
        yield from self.chord("Esc")
        yield from self.until(lambda: view.state["paused"])
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "selection-catalog")
        print("PASS 600 real seconds, 120 clean actions, saved result, extension and 121st action", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = TimedPractice()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
