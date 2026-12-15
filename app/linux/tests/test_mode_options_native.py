"""Change settings through GTK controls, leave, and launch the same mode from its card."""
from test_typing_cycles_native import TypingCycles


class OptionsWindow(TypingCycles):
    def exercise(self):
        self.focus_window()
        self.navigate("typing")
        self.typing_settings.set_expanded(True)
        self.typing_pick.set_selected(self.typing_indexes["Bilingual"])
        self.typing_level.set_selected(2)
        self.typing_cycles.set_selected(3)
        self.typing_time.set_selected(1)
        self.typing_pick.set_selected(self.typing_indexes["Project"])
        assert self.typing_level.get_selected() == self.typing_cycles.get_selected() == self.typing_time.get_selected() == 0
        self.navigate("shortcuts")
        group = self.group_picker.get_selected()
        self.tier_picker.set_selected(2)
        self.limit_picker.set_selected(1)
        self.run_picker.set_selected(1)
        self.group_picker.set_selected((group + 1) % len(self.groups))
        assert self.tier_picker.get_selected() == 0
        self.group_picker.set_selected(group)
        assert [p.get_selected() for p in (self.tier_picker, self.limit_picker, self.run_picker)] == [2, 1, 1]
        self.navigate("typing")
        self.show_typing_section("free")
        self.typing_pick.set_selected(self.typing_indexes["Bilingual"])
        assert [p.get_selected() for p in (self.typing_level, self.typing_cycles, self.typing_time)] == [2, 3, 1]
        self.typing_rows["Bilingual"].emit("clicked")
        yield from self.wait_for_typing_reply()
        assert self.state["level"] == 2 and self.state["cycles"] == 4 and self.state["timeLimit"] == 60
        yield from self.chord("Esc")
        assert self.paused and self.practice_pause_layer.get_mapped()
        yield from self.chord("Esc")
        assert not self.workout
        self.navigate("home")
        menu, missions, level, style, length, timer, start = self.home_configure["chrome"]
        menu.emit("clicked")
        level.set_selected(1)
        style.set_selected(1)
        length.set_selected(3)
        timer.set_selected(1)
        selected = missions.get_selected()
        self.navigate("home")
        menu, missions, level, style, length, timer, start = self.home_configure["chrome"]
        menu.emit("clicked")
        assert [p.get_selected() for p in (level, style, length, timer, missions)] == [1, 1, 3, 1, selected]
        self.navigate("home")
        self.home_cards["chrome"].emit("clicked")
        for _ in range(60):
            if self.lab and self.lab.active:
                break
            yield
        assert (self.lab.state["level"], self.lab.state["actionLimit"], self.lab.state["timeLimit"]) == (1, 60, 180)
        assert self.lab.state["guidance"] == "independent", self.lab.state["guidance"]
        print("PASS independent typing, shortcut and Live settings applied to actual GTK lessons", flush=True)


if __name__ == "__main__":
    app = OptionsWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
