"""Check 120 consecutive returns to the dashboard in a synthetic profile."""
import subprocess
from test_route_lifetime_x11 import RouteLifetime


class Inspect(RouteLifetime):
    def watch(self, tag, control):
        super().watch(tag, control)
        if tag == "editor":
            for name in ("workspace", "info_overlay", "editor_content", "artifact_art"):
                self.watched[name].append(getattr(control, name).weak_ref())
        if tag == "typing":
            for name in ("typing_hero", "typing_text", "typing_paint_toggle", "typing_controls"):
                self.watched[name].append(getattr(self, name).weak_ref())

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        yield from self.ready()
        for cycle in range(1, 121):
            yield from self.cycle()
            if cycle in (1, 3, 6, 9, 12, 18, 24, 36, 48, 60, 72, 84, 96, 108, 120):
                yield from self.measure(cycle)
        assert self.checkpoints == 120 and not self.engine.disconnected and not self.engine.storage_error
        assert not any(any(row["retired"].values()) or row["pending"] for row in self.snapshots)
        print("PASS 120 keyboard returns to dashboard", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = Inspect()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
