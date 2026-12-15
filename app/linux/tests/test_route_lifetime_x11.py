"""Repeated keyboard routes through the installed GTK application on X11.

Time inside Studio.navigate (including synchronous engine calls) separately
from native focus, frames and the harness. Count native widgets by a weak
GObject handle, not by Python wrapper identity or RSS alone.
"""
from collections import Counter, defaultdict
import gc
import json
import math
from pathlib import Path
import subprocess
from time import perf_counter_ns

# GTK draws the controls from textures. Verify the ordinary keyboard route
# on a minimal Ubuntu installation without the optional GI Cairo converter.
import sys
sys.modules["gi._gi_cairo"] = None

from test_dashboard_x11 import Dashboard
from test_editor_workshop import gestures
from test_preview2_native import QA
from test_typing_mixed_native import out
from gi.repository import Gtk


def resident_kib(pid):
    rows = Path("/proc", str(pid), "status").read_text().splitlines()
    return int(next(row.split()[1] for row in rows if row.startswith("VmRSS:")))


def percentile(values, fraction):
    return round(sorted(values)[math.ceil(len(values) * fraction) - 1], 3)


def detached_widgets(editor):
    """Count only top-level objects held by this editor outside the GTK tree.

    Some may be intentional (for example a popup awaiting its first use).
    Check the names and ownership before classifying any of these as waste.
    Do not keep widgets or closures from this pass in the sample.
    """
    def descendants(control):
        return 1 + sum(descendants(child) for child in control)

    held = {}
    for scope, owner in (("editor", editor), ("demo", editor.demo)):
        for name, value in vars(owner).items():
            if isinstance(value, Gtk.Widget) and value.get_parent() is None and value.get_root() is None:
                held.setdefault(value, (scope + "." + name, descendants(value)))
    return dict(sorted(held.values()))


class RouteLifetime(Dashboard):
    def __init__(self):
        super().__init__()
        self.window_size = (1100, 650)
        self.timings = defaultdict(list)
        self.calls = Counter()
        self.watched = defaultdict(list)
        self.snapshots = []
        self.checkpoints = 0
        self.detached = []
        self.initial_counts = None

    def navigate(self, page, *args, **kwargs):
        start = perf_counter_ns()
        result = super().navigate(page, *args, **kwargs)
        self.timings[page].append((perf_counter_ns() - start) / 1e6)
        return result

    def call(self, operation, **payload):
        self.calls[operation] += 1
        return super().call(operation, **payload)

    def watch(self, tag, control):
        assert control.get_root() is self.window, tag
        self.watched[tag].append(control.weak_ref())

    def measure(self, cycle):
        # Let the previous frame and idle handlers finish before asking about
        # retired widgets. A live reference to the newest page is allowed.
        for _ in range(5):
            yield
        gc.collect()
        for _ in range(3):
            yield
        gc.collect()
        retired = {key: sum(ref() is not None for ref in handles[:-1])
                   for key, handles in self.watched.items()}
        if cycle in (1, 12):
            # Count Python wrappers and callbacks without retaining instances
            # or collecting widget text, engine data or profile paths.
            counts = Counter(type(obj).__name__ for obj in gc.get_objects())
            if self.initial_counts is None:
                self.initial_counts = counts
            else:
                print("Route growth", json.dumps((counts - self.initial_counts).most_common(30)), flush=True)
        current = dict(cycle=cycle, gtk_kib=resident_kib("self"), engine_kib=resident_kib(self.engine.process.pid),
                       retired=retired, pending=self.engine.pending.qsize(), inputs=self.checkpoints)
        self.snapshots.append(current)
        print("Route memory", json.dumps(current, sort_keys=True), flush=True)

    def section(self, page):
        assert self.mode == "dashboard" and self.dashboard_cards[page].grab_focus()
        yield from self.keyboard("Enter", page)
        yield from self.until(lambda: self.body.get_first_child() is not None and
                              self.body.get_first_child().get_width() > 0)

    def dashboard(self):
        yield from self.keyboard("Alt+0", "dashboard")
        yield from self.ready()
        assert not self.selection and not self.workout and not self.result_kind

    def cycle(self):
        self.watch("dashboard", self.dashboard_cards["home"])
        yield from self.section("typing")
        self.watch("typing", self.typing_catalog_stack)
        self.watch("typing-options", self.typing_settings)
        # Practice controls are built alongside the catalog but initially hidden.
        for name in ("typing_hero", "typing_text", "typing_paint_toggle", "typing_controls"):
            self.watched[name].append(getattr(self, name).weak_ref())
        yield from self.dashboard()

        yield from self.section("shortcut-presets")
        self.watch("presets", self.preset_cards["editing"][0])
        yield from self.dashboard()

        yield from self.section("progress")
        self.watch("progress", self.typing_progress_view)
        self.watch("map", self.typing_progress_view.guide.board)
        yield from self.dashboard()

        yield from self.section("settings")
        self.watch("scale", self.scale_picker)
        yield from self.keyboard("Esc", "dashboard")
        yield from self.ready()

        yield from self.section("home")
        self.watch("live", self.home_cards["code"])
        yield from self.activate(self.home_cards["code"])
        self.watch("catalog", self.selection_training_cards["comments"])
        yield from self.activate(self.selection_training_cards["comments"])
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        self.watch("editor", self.selection)
        for name in ("workspace", "info_overlay", "editor_content", "artifact_art"):
            self.watched[name].append(getattr(self.selection, name).weak_ref())
        self.detached.append(detached_widgets(self.selection))
        initial = self.selection.state["solved"]
        for chord in gestures(self.selection.state, "ubuntu"):
            yield from self.chord(chord)
        assert self.selection.state["solved"] == initial + 1
        self.checkpoints += 1
        yield from self.chord("Esc")
        yield from self.until(lambda: self.selection.state["paused"])
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "selection-catalog" and self.home_button.get_mapped())
        self.watch("return", self.selection_training_cards["comments"])
        yield from self.dashboard()

    def examine_other_views(self):
        results = {}
        for ident in ("run-cells", "field-code-11", "night-express"):
            probes = defaultdict(list)
            for _ in range(3):
                yield from self.section("home")
                yield from self.activate(self.home_cards["code"])
                yield from self.activate(self.selection_training_cards[ident])
                yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
                probes["lesson"].append(self.selection.weak_ref())
                if ident == "run-cells":
                    probes["notebook"].append(self.selection.notebook_surface.weak_ref())
                    probes["demo"].append(self.selection.notebook_demo_surface.weak_ref())
                else:
                    probes["canvas"].append(self.selection.canvas.weak_ref())
                    if ident.startswith("field-"):
                        probes["desktop"].append(self.selection.canvas.desktop.weak_ref())
                yield from self.chord("Esc")
                yield from self.until(lambda: self.selection.state["paused"])
                yield from QA.chord(self, "Esc")
                yield from self.until(lambda: self.mode == "selection-catalog" and self.home_button.get_mapped())
                yield from self.dashboard()
            for _ in range(8):
                yield
            gc.collect()
            for _ in range(3):
                yield
            gc.collect()
            results[ident] = {key: sum(p() is not None for p in handles) for key, handles in probes.items()}
            print("Other views", ident, "retained", results[ident], flush=True)
        return results

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        yield from self.ready()
        for cycle in range(1, 13):
            yield from self.cycle()
            if cycle in (1, 3, 6, 9, 12):
                yield from self.measure(cycle)
        assert self.checkpoints == 12 and not self.engine.disconnected and not self.engine.storage_error
        retired = {"editor." + name for name in ("segment_groups", "eyebrow", "meta", "indicators",
                                                   "script_title", "progress", "demo_button", "cue")}
        retired.update({"demo.title", "demo.cue", "demo.objective_label"})
        assert all(retired.isdisjoint(roots) for roots in self.detached), self.detached
        totals = [sum(roots.values()) for roots in self.detached]
        print("Editor detached", json.dumps(dict(first=self.detached[0], counts=totals), sort_keys=True), flush=True)
        report = dict(samples=self.snapshots, calls=self.calls, detached=self.detached, transitions={
            name: dict(count=len(values), first_ms=round(values[0], 3), p50_ms=percentile(values[1:], .5),
                       p95_ms=percentile(values[1:], .95))
            for name, values in sorted(self.timings.items()) if len(values) >= 2})
        print("Route calls", json.dumps(self.calls, sort_keys=True), flush=True)
        print("Route times", json.dumps(report["transitions"], sort_keys=True), flush=True)
        report["other_views"] = yield from self.examine_other_views()
        (out / "route-lifetime.json").write_text(json.dumps(report, indent=2, sort_keys=True) + "\n")
        assert not any(any(retained.values()) for retained in report["other_views"].values()), report["other_views"]
        assert not any(self.snapshots[-1]["retired"].values()), self.snapshots[-1]
        assert all(row["pending"] == 0 for row in self.snapshots)
        print("PASS twelve keyboard returns after a completed editor action, no retained pages", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = RouteLifetime()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
