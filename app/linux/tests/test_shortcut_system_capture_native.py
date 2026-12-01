"""Press reserved chords on a disposable X11 display and verify release at each exit."""
from test_journey_native import JourneyWindow


class SystemChords(JourneyWindow):
    def exercise(self):
        self.focus_window()
        targets = [*("dock-" + n for n in "1234567890"),
                   "window-down", "window-left", "window-right", "window-max", "window-layout",
                   "code-sidebar", "chord-alt-j", "terminal-open", "window-close"]
        for attempt in range(10):
            self.navigate("shortcuts")
            for target in targets:
                self.set_group(target)
                yield from self.chord("F5")
                for _ in range(35):
                    if self.state["inputMode"] == "exact": break
                    yield
                assert self.state["inputMode"] == "exact" and self.shortcut_x11_grab, target
                physical = "+".join(item["key"] for item in self.state["guide"]["steps"][0])
                yield from self.chord(physical)
                assert self.state["solved"] == self.state["score"]["correct"] == 1, (target, physical, self.state)
                yield from self.chord("Esc")
                assert self.paused and not self.shortcut_x11_grab
                yield from self.chord("Esc")
                assert self.mode == "shortcuts" and self.workout is None
            yield from self.activate_button(self.command_series_tab)
            yield from self.activate_button(self.typing_rows["SystemHotkeys"])
            assert self.typing_x11_grab and self.workout == "typing"
            yield from self.chord("Esc")
            assert self.paused and not self.typing_x11_grab
            yield from self.chord("Space")
            assert self.typing_x11_grab and not self.paused
            yield from self.chord("Esc")
            yield from self.chord("Esc")
            assert not self.typing_x11_grab and self.mode == "typing"
            print(f"PASS {len(targets)} physical system chords and capture release {attempt + 1}/10", flush=True)


if __name__ == "__main__":
    app = SystemChords()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
