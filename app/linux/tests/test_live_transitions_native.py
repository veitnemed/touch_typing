"""Verify the explicit boundary between Live scenes using the GTK keyboard path."""
from test_journey_native import JourneyWindow
from test_typing_cycles_native import out


class LiveTransitionWindow(JourneyWindow):
    def workspace(self, lab):
        found, bounds = lab.stage.compute_bounds(self.window)
        assert found
        return round(bounds.get_y(), 2), round(bounds.get_height(), 2)

    def exercise(self):
        self.focus_window()
        yield from self.chord("Alt+1")
        yield from self.activate_button(self.home_cards["chrome"])
        for _ in range(60):
            if self.lab and self.lab.active and not self.lab.state["paused"]:
                break
            yield
        lab = self.lab
        assert lab.active and lab.state["routeKind"] == "course"
        for _ in range(20):
            yield
        layout = self.workspace(lab)
        lab.toggle_goal_details(lab.settings_menu.get_popover())
        for _ in range(20):
            yield
        assert self.workspace(lab) == layout
        assert lab.details.get_mapped()
        lab.toggle_goal_details(lab.settings_menu.get_popover())
        first = lab.state["mission"]
        for _ in range(4 * lab.state["scenarioLength"] + 4):
            if lab.state["transitionPending"]:
                break
            yield from self.advance_goal(lab)
            assert self.workspace(lab) == layout, (self.workspace(lab), layout, lab.state["task"])
        assert lab.state["transitionPending"] and lab.state["mission"] == first
        assert lab.transition_bar.get_mapped() and lab.desktop.get_mapped()
        assert self.window.get_focus() is lab.transition_next
        solved = lab.state["solved"]
        completed = lab.state["scene"]
        yield from self.chord("N")
        assert lab.state["transitionPending"] and lab.state["scene"] == completed
        self.capture_widget_png(out / "live-transition.png")
        yield from self.chord("Shift+Tab")
        assert self.window.get_focus() is lab.transition_finish
        lab.render(lab.state)
        assert self.window.get_focus() is lab.transition_finish
        yield from self.chord("Tab")
        assert self.window.get_focus() is lab.transition_next
        yield from self.chord("Enter")
        assert lab.state["mission"] != first and not lab.state["transitionPending"]
        assert lab.state["solved"] == solved and not lab.state["paused"]
        assert not lab.transition_bar.get_visible()
        assert self.workspace(lab) == layout
        print("PASS Live keeps the final scene until a separate confirmation, with no extra scored key.", flush=True)


if __name__ == "__main__":
    app = LiveTransitionWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
