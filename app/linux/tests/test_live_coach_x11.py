"""The GTK learner actually sees hint → objective only → new workspace."""
from test_preview2_native import QA, out


class CoachWindowQA(QA):
    def exercise(self):
        self.navigate("home")
        for _ in range(22):
            yield
        self.focus_window()
        self.home_cards["chrome"].grab_focus()
        yield from self.chord("Enter")
        for _ in range(42):
            if self.lab and self.lab.active and not self.lab.state["paused"]:
                break
            yield
        lab = self.lab
        assert lab.active and lab.window_only_keys and lab.state["learningCycle"]
        assert lab.state["mission"] == "chrome-reader" and lab.state["actionLimit"] == 0
        assert lab.state["coachStage"] == "practice" and lab.gesture.get_visible()
        gestures = ("LCtrl+L", "RCtrl+C", "RCtrl+T")
        for keys in gestures:
            yield from self.chord(keys)
        assert lab.state["solved"] == 3 and lab.state["coachStage"] == "recall"
        assert not lab.gesture.get_visible() and lab.state["guide"] is None
        assert lab.task.get_label() == "Выделите адрес страницы"
        self.capture_widget_png(out / "coach-02-blind-recall.png")
        yield from self.chord("F1")
        assert lab.state["showGuide"] and lab.gesture.get_visible()
        assert "Повтор с подсказкой" in lab.scene_context.get_label()
        assert lab.state["solved"] == 3
        self.capture_widget_png(out / "coach-02b-requested-hint.png")
        # Close the assistance overlay before sending physical input to the workspace.
        if lab.details.get_visible():
            yield from self.chord("F1")
        for keys in gestures:
            yield from self.chord(keys)
        assert lab.state["solved"] == 6 and lab.state["coachStage"] == "recall"
        assert lab.state["task"]["id"] == "url" and not lab.gesture.get_visible()
        yield from self.chord(gestures[0])
        for keys in (gestures[1], gestures[2], gestures[0]):
            assert lab.state["coachStage"] == "consolidate" and not lab.gesture.get_visible()
            assert lab.state["guide"] is None and "Закрепление" in lab.scene_context.get_label()
            yield from self.chord(keys)
        assert lab.state["solved"] == 10 and lab.state["task"]["id"] == "paste"
        assert lab.state["coachStage"] == "practice" and lab.gesture.get_visible()
        self.capture_widget_png(out / "coach-03-next-action.png")
        print("PASS GTK real input: demonstration, recall, optional hint, independent confirmation and next action", flush=True)


if __name__ == "__main__":
    app=CoachWindowQA()
    code=app.run([])
    raise SystemExit(1 if app.smoke_failure else code)
