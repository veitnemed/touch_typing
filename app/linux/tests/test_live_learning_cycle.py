"""Walk the default learning cycle by delivering physical input to the packaged engine."""
import os
import unittest
from tempfile import TemporaryDirectory
from unittest.mock import patch

from platform_linux import Engine
from test_live_route_policy import advance, begin
from test_project_file_practice import active


def start(engine, app="chrome", desktop="ubuntu", **settings):
    return begin(engine, app, desktop=desktop, learningCycle=True, adaptiveGuide=True,
                 **({"singleSession": True, "explicitTransitions": True} | settings))


class LearningCycleTests(unittest.TestCase):
    def profile(self, check, desktop="ubuntu"):
        with TemporaryDirectory() as root, patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": root}):
            engine = Engine(verify=True)
            try:
                engine.call("configure", platform="windows" if desktop == "windows" else "linux", layout="EN")
                check(engine)
            finally:
                engine.close()

    def test_ten_cards_start_unlimited_and_collect_independent_evidence(self):
        for desktop in ("ubuntu", "windows"):
            for app in (desktop, "chrome", "code", "terminal", "workday"):
                with self.subTest(desktop=desktop, app=app):
                    def exercise(engine):
                        state = start(engine, app, desktop)
                        first_mission = state["mission"]
                        self.assertEqual((state["actionLimit"], state["timeLimit"]), (0, 0))
                        stages = set()
                        coached = set()
                        for _ in range(110):
                            stage, skill = state["coachStage"], state["task"]["id"]
                            stages.add(stage)
                            if stage == "practice":
                                coached.add(skill)
                            if stage in ("recall", "consolidate"):
                                self.assertIn(skill, coached)
                                self.assertFalse(state["showGuide"])
                                self.assertIsNone(state["guide"])
                                self.assertTrue(state["coachPrompt"])
                            self.assertFalse(state["finished"] or state["limitDecisionPending"])
                            if state["transitionPending"]:
                                engine.call("lab-advance-scene")
                                state = engine.call("lab-resume")
                            elif state["mission"] != first_mission and "consolidate" in stages:
                                break
                            else:
                                state = advance(engine, state)
                        self.assertNotEqual(first_mission, state["mission"])
                        self.assertTrue({"practice", "recall", "consolidate"} <= stages)
                        result = engine.call("lab-limit-choice", choice="finish")
                        self.assertTrue(result["finished"] and result["saved"])
                        self.assertTrue(engine.call("lab-result")["completed"])
                    self.profile(exercise, desktop)

    def test_hint_requeues_pause_preserves_and_mastery_persists(self):
        def exercise(engine):
            state = start(engine, routeKind="mission", mission="chrome-reader")
            while state["coachStage"] != "recall": state = advance(engine, state)
            skill = state["task"]["id"]
            assisted = engine.call("lab-hint")
            self.assertTrue(assisted["showGuide"])
            self.assertEqual(assisted["learningCaption"], "Повтор с подсказкой")
            self.assertIn("подсказка открыта", assisted["coachReason"])
            engine.call("lab-pause")
            self.assertEqual(engine.call("lab-resume")["task"]["id"], skill)
            state = advance(engine, state)
            while state["task"]["id"] != skill: state = advance(engine, state)
            self.assertEqual((state["coachStage"], state["showGuide"]), ("recall", False))
            while state["coachStage"] != "consolidate": state = advance(engine, state)
            confirmed = state["task"]["id"]
            state = advance(engine, state)
            engine.call("lab-leave")
            state = start(engine, routeKind="mission", mission="chrome-reader")
            while state["task"]["id"] != confirmed: state = advance(engine, state)
            self.assertEqual((state["coachStage"], state["showGuide"]), ("application", False))
        self.profile(exercise)

    def test_off_target_actions_preserve_recall_and_cannot_earn_first_try(self):
        from pathlib import Path
        import xml.etree.ElementTree as ET
        from test_live_coach import PROFILE
        from test_project_file_practice import active, chord

        def exercise(engine):
            state = start(engine, routeKind="mission", mission="chrome-reader", physicalHands=True, singleSession=False)
            for keys in ("LCtrl+L", "RCtrl+C", "RCtrl+T"):
                state = chord(engine, keys)
            self.assertEqual((state["task"]["id"], state["coachStage"]), ("url", "recall"))
            browser = active(state)
            click = engine.call("lab-browser-surface-action", owner=browser["id"], action="address", slot=-1)
            self.assertEqual(active(click), browser)
            self.assertEqual(click["feedback"], "recovery")
            for count, keys in enumerate(("RCtrl+T", "RCtrl+W", "RAlt+D"), 1):
                state = chord(engine, keys)
                self.assertEqual((state["solved"], state["errors"]), (3, count))
                self.assertIn("окно сохранено", state["status"])
                self.assertEqual(active(state), browser)
                self.assertTrue(state["showGuide"])
            self.assertEqual(chord(engine, "LCtrl+L")["solved"], 4)
            self.assertTrue(engine.call("lab-stop")["saved"])
            path = Path(os.environ["TOUCH_TYPING_QA_DATA_ROOT"]) / PROFILE
            events = ET.parse(path).findall("./ShortcutHistory/ShortcutAttempt")
            correct = [a for a in events if a.findtext("CoachStage") == "recall" and a.findtext("Correct") == "true"]
            self.assertEqual(len(correct), 1)
            self.assertEqual((correct[0].findtext("FirstTry"), correct[0].findtext("Assisted")), ("false", "true"))
        self.profile(exercise)

    def test_editor_picker_cannot_change_a_recall_answer_or_paused_feedback(self):
        def exercise(engine):
            state = start(engine, "code", routeKind="mission", mission="code-guide")
            for _ in range(12):
                if state["reviewingExample"] and state["task"]["id"] == "quick-next":
                    break
                state = advance(engine, state)
            self.assertTrue(state["reviewingExample"])
            self.assertEqual(state["task"]["id"], "quick-next")
            window = active(state)
            self.assertEqual(window["focus"], "quick-open")
            self.assertGreater(len(window["entries"]), 1)
            alternate = (window["optionIndex"] + 1) % len(window["entries"])
            for action in ("select", "choose"):
                with self.subTest(action=action):
                    clicked = engine.call("lab-picker-action", action=action, index=alternate)
                    self.assertEqual(active(clicked), window)
                    self.assertEqual((clicked["solved"], clicked["errors"]), (state["solved"], state["errors"]))
                    self.assertEqual(clicked["feedback"], "recovery")

            engine.call("lab-pause")
            engine.call("lab-resume")
            paused = engine.call("lab-pause")
            self.assertEqual(paused["feedback"], "ready")
            self.assertFalse(paused["showGuide"])
            for command, args in (
                ("lab-picker-action", dict(action="select", index=alternate)),
                ("lab-editor-surface-action", dict(owner=window["id"], action="tab", slot=0)),
                ("lab-explorer-action", dict(action="select", path="README.md")),
                ("lab-terminal-action", dict(action="kill", id="terminal-1")),
                ("lab-notebook-action", dict(action="cell-select", cell=0, offset=0)),
                ("lab-browser-history-focus", dict(action="search", path="")),
                ("lab-browser-tab-search", dict(action="select", index="0")),
                ("lab-browser-surface-action", dict(owner=window["id"], action="address", slot=-1)),
            ):
                with self.subTest(command=command):
                    clicked = engine.call(command, **args)
                    self.assertTrue(clicked["paused"])
                    self.assertEqual(clicked["scene"], paused["scene"])
                    self.assertEqual((clicked["status"], clicked["feedback"]), (paused["status"], paused["feedback"]))
            self.assertFalse(engine.call("lab-hint")["showGuide"])
            resumed = engine.call("lab-resume")
            self.assertEqual(resumed["task"], state["task"])
            self.assertEqual(advance(engine, resumed)["solved"], state["solved"] + 1)
        self.profile(exercise)

    def test_blocked_desktop_shortcut_can_be_demonstrated_without_mastery(self):
        from test_live_coach import seek

        def exercise(engine):
            state = start(engine, "ubuntu", routeKind="mission", mission="ubuntu-start")
            review = seek(engine, state, lambda s: s["reviewingExample"] and s["task"]["keys"] == "Alt+Tab")
            self.assertTrue(review["canSimulateWindowSwitch"])
            after = engine.call("lab-switch-demonstration")
            self.assertEqual((after["solved"], after["simulatedWindowSwitches"]), (review["solved"], 1))
            self.assertNotEqual(review["task"], after["task"])
            self.assertEqual(advance(engine, after)["solved"], after["solved"] + 1)
        self.profile(exercise)

    def test_leaving_immediately_after_help_reopens_a_mastered_skill(self):
        from test_live_coach import seek
        from test_project_file_practice import chord
        for help_action in ("miss", "hint"):
            with self.subTest(help_action=help_action):
                def exercise(engine):
                    def reader():
                        return start(engine, routeKind="mission", mission="chrome-reader")

                    state = seek(engine, reader(), lambda s: s["coachStage"] == "consolidate" and s["task"]["id"] == "url")
                    advance(engine, state)
                    engine.call("lab-leave")
                    self.assertEqual(reader()["coachStage"], "application")
                    state = chord(engine, "F9") if help_action == "miss" else engine.call("lab-hint")
                    self.assertTrue(state["showGuide"])
                    engine.call("lab-leave")
                    self.assertEqual(reader()["coachStage"], "practice")
                self.profile(exercise)

    def test_cards_count_only_consolidated_skills_in_their_desktop(self):
        def exercise(engine):
            def learned(desktop):
                catalog = engine.call("lab-catalog", desktopProfile=desktop)
                return next(item["learnedShortcutIds"] for item in catalog["classes"] if item["id"] == "chrome")

            state = start(engine, routeKind="mission", mission="chrome-reader")
            while state["coachStage"] != "consolidate":
                state = advance(engine, state)
            self.assertEqual(learned("ubuntu"), [])
            target = state["task"]["id"]
            advance(engine, state)
            engine.call("lab-leave")
            self.assertEqual(learned("ubuntu"), [target])
            self.assertEqual(learned("windows"), [])
        self.profile(exercise)

    def test_draft_reconstructs_scene_in_middle_of_recall(self):
        def exercise(engine):
            state = start(engine, singleSession=False)
            while state["coachStage"] != "consolidate": state = advance(engine, state)
            engine.call("lab-pause")
            engine.call("lab-leave")
            restored = start(engine, singleSession=False, **{"continue": True})
            for key in ("mission", "coachStage", "solved", "task", "showGuide", "scenarioCompletedGoals"):
                self.assertEqual(restored[key], state[key], key)
            self.assertEqual(advance(engine, restored)["solved"], state["solved"] + 1)
        self.profile(exercise)

    def test_recorded_loop_and_personal_circle_preserve_the_authored_episode(self):
        from test_personal_circle import CircleTest
        for route, app, desktop, mission in (("recorded-loop", "code", "ubuntu", "code-recording-navigation"),
                                             ("circle", "workday", "windows", "")):
            with self.subTest(route=route):
                def exercise(engine):
                    state = start(engine, app, desktop, routeKind=route, mission=mission, physicalHands=True)
                    self.assertTrue(state["learningCycle"])
                    phases = set()
                    for _ in range(220):
                        key = "recordedLaps" if route == "recorded-loop" else "circleCompleted"
                        if state[key] > 0: break
                        phases.add(state["coachStage"])
                        before = state["solved"]
                        state = CircleTest.step(self, engine, state)
                        self.assertEqual(state["solved"], before + 1)
                    self.assertEqual(state[key], 1)
                    self.assertTrue({"practice", "recall", "consolidate"} <= phases)
                    self.assertFalse(state["finished"])
                    if route == "circle":
                        self.assertTrue(engine.call("lab-limit-choice", choice="finish")["saved"])
                        wins = engine.call("circle-settings")
                        self.assertEqual(sum(wins[k + "Completed"] for k in ("code", "chrome", "windows")), 1)
                    else:
                        self.assertEqual(state["task"]["id"], "circle-folder-picker")
                        self.assertTrue(engine.call("lab-stop")["saved"])
                    self.assertTrue(engine.call("lab-result")["completed"])
                self.profile(exercise, desktop)

    def test_exam_and_explicit_budget_keep_their_rules(self):
        def exercise(engine):
            exam = start(engine, routeKind="exam")
            self.assertFalse(exam["learningCycle"] or exam["showGuide"])
            engine.call("lab-leave")
            state = start(engine, actionLimit=4)
            for _ in range(4): state = advance(engine, state)
            self.assertTrue(state["limitDecisionPending"])
            self.assertTrue(engine.call("lab-limit-choice", choice="finish")["saved"])
        self.profile(exercise)


if __name__ == "__main__":
    unittest.main()
