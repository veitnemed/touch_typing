"""Use an isolated X11 display/profile and the ordinary packaged GTK client."""
from test_typing_cycles_native import TypingCycles, out
from test_typing_mixed_native import NativeMixed


class JourneyWindow(TypingCycles):
    def do_activate(self):
        self.window_size = (960, 600)
        super().do_activate()
        self.window.unmaximize()
        self.window.set_default_size(960, 600)

    def activate_button(self, control):
        assert control.grab_focus()
        yield from self.chord("Enter")

    def journey_state(self):
        return self.call("journey-state", desktopProfile=self.lab_desktop_profile())

    def exercise(self):
        self.focus_window()
        assert self.mode == "home"
        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["RU"])
        self.typing_cycles.set_selected(2)
        yield from self.chord("Alt+5")
        assert self.mode == "journey" and not self.journey_create.get_sensitive()
        assert len(self.journey_goals) == 4
        self.capture_widget_png(out / "journey-onboarding.png")

        yield from self.activate_button(self.journey_goals["fluency"])
        self.journey_layout.set_selected(1)
        yield from self.activate_button(self.journey_create)
        plan = self.journey_state()
        assert plan["layout"] == "EN" and plan["next"]["target"] == "lesson:stamina-en-25"
        yield from self.activate_button(self.journey_actions[plan["next"]["id"]])
        assert self.from_plan and self.workout == "typing" and self.state["mode"] == plan["next"]["target"]
        yield from NativeMixed.os_layout("EN")
        yield from self.type_words(self.state["progressTotal"])
        assert self.state["errors"] == 0

        assert self.result_default.get_label() == "К плану"
        yield from self.chord("Enter")
        plan = self.journey_state()
        assert self.mode == "journey" and plan["done"] == 1 and plan["xp"] == 20
        self.capture_widget_png(out / "journey-progress.png")
        yield from self.chord("Alt+2")
        assert not self.from_plan and self.typing_section == "RU" and self.typing_cycles.get_selected() == 2
        self.typing_cycles.set_selected(0)
        yield from self.activate_button(self.typing_catalog_tabs["EN"])
        cards = [self.typing_rows[mode] for mode in self.typing_section_modes["EN"][:4]]
        bounds = [card.compute_bounds(self.window)[1] for card in cards]
        assert len({rect.get_y() for rect in bounds}) == 1
        for rect in bounds:
            assert 1.4 <= rect.get_height() / rect.get_width() <= 1.55
            assert rect.get_y() + rect.get_height() < self.window.get_height()
        assert self.typing_record_labels["lesson:stamina-en-25"][0].get_label() == "100%"
        self.capture_widget_png(out / "journey-cards.png")

        yield from self.chord("Alt+5")
        live = next(step for step in plan["steps"] if step["kind"] == "live")
        yield from self.activate_button(self.journey_actions[live["id"]])
        for _ in range(80):
            if self.lab and self.lab.active:
                break
            yield
        assert self.from_plan and self.lab.active and self.lab.state["mission"] == live["mission"]
        assert self.lab.state["routeKind"] == "mission" and self.lab.state["actionLimit"] == 0
        self.return_live_catalog()
        assert self.mode == "journey" and self.journey_state()["xp"] == 20

        yield from self.activate_button(self.journey_change)
        yield from self.activate_button(self.journey_goals["keyboard"])
        self.journey_layout.set_selected(0)
        yield from self.activate_button(self.journey_create)
        plan = self.journey_state()
        assert plan["next"]["kind"] == "shortcuts"
        yield from self.activate_button(self.journey_actions[plan["next"]["id"]])
        assert self.workout == "shortcuts" and self.from_plan and self.state["limit"] == 5
        while self.workout == "shortcuts":
            before = self.state["solved"]
            keys = self.state["inputKeys"]
            assert keys, self.state
            # The visible guide is the authority for left/right modifiers.
            chord = "+".join(key["key"] for key in self.state["guide"]["steps"][0])
            yield from self.chord(chord)
            assert self.state["solved"] == before + 1
        yield from self.chord("Esc")
        assert self.mode == "journey"
        plan = self.journey_state()
        assert plan["xp"] == 30 and plan["steps"][0]["done"]
        self.toggle_reference_theme()
        for _ in range(4):
            yield
        self.capture_widget_png(out / "journey-light.png")
        print("PASS goal selection, keyboard-only launch and return, typing and shortcut credit, "
              "named Live mission, no credit for early exit, both themes and portrait course tiles", flush=True)


if __name__ == "__main__":
    app = JourneyWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
