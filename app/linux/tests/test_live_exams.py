"""Live exam protocol across a completed, abandoned and reopened attempt."""
import os
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine


class LiveExamProtocol(unittest.TestCase):
    def test_hidden_answers_and_persistent_result(self):
        with tempfile.TemporaryDirectory() as data, patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": data}):
            engine = Engine(verify=True)
            try:
                def begin():
                    state = engine.call("lab-start", app="chrome", desktopProfile="ubuntu", level=0,
                                        mode="drill", routeKind="exam", guidance="guided", adaptiveGuide=True, seed=41)
                    self.assertTrue(state["paused"])
                    return engine.call("lab-resume")

                def chord(keys):
                    for key in keys:
                        engine.call("lab-key", key=key, pressed=True)
                    for key in reversed(keys):
                        state = engine.call("lab-key", key=key, pressed=False)
                    return state

                def card():
                    exams = engine.call("lab-catalog", desktopProfile="ubuntu")["exams"]
                    return next(e for e in exams if e["app"] == "chrome" and e["level"] == 0)

                keys = {
                    "Создайте вкладку": ["RCtrl", "T"],
                    "Выделите адрес страницы": ["LCtrl", "L"],
                    "Откройте поиск в документе": ["RCtrl", "F"],
                    "Перейдите на следующую вкладку": ["RCtrl", "Tab"],
                    "Закройте текущую вкладку": ["RCtrl", "W"],
                }
                self.assertIsNone(card()["bestCorrect"])
                state = begin()
                for step in range(5):
                    self.assertFalse(state["sceneUsesEscape"] or state["showGuide"] or state["canSimulateWindowSwitch"])
                    self.assertIsNone(state["guide"])
                    self.assertIsNone(state["commandTheory"])
                    self.assertFalse(any(state["task"][f] for f in ("keys", "physicalKeys", "hint", "text")))
                    self.assertFalse(engine.call("lab-hint")["showGuide"])
                    self.assertEqual((step + 1, 5), (state["scenarioStep"], state["scenarioLength"]))
                    state = chord(keys[state["task"]["title"]])
                self.assertTrue(state["finished"] and state["saved"])
                result = engine.call("lab-result")
                self.assertTrue(result["completed"] and result["examPassed"])
                self.assertEqual((5, 5, 5), (result["examCorrect"], result["examTotal"], result["examRequired"]))

                state = begin()
                for step in range(3):
                    task = state["task"]
                    for error in range(1, 4):
                        state = chord(["F1"])
                        self.assertEqual((state["scenarioStep"], state["examStepErrors"], state["examHintsUsed"]),
                                         (step + 1, error, step + (error == 3)))
                        self.assertEqual(state["task"], task)
                        self.assertEqual(bool(state["examHintKeys"]), step < 2 and error == 3)
                    if step < 2:
                        state = chord(["F1"])
                        self.assertEqual(step + 1, state["examHintsUsed"])
                        state = chord(keys[task["title"]])
                        self.assertFalse(state["examHintKeys"] or state["examStepErrors"])
                self.assertTrue(state["examFailed"] and state["finished"] and state["paused"])
                self.assertTrue(engine.call("lab-resume")["examFailed"])
                self.assertEqual(2, chord(keys[state["task"]["title"]])["scenarioCompletedGoals"])
                self.assertTrue(engine.call("lab-result")["examFailed"])
                self.assertEqual(0, begin()["examHintsUsed"])
                self.assertEqual(0, engine.call("lab-stop")["scenarioCompletedGoals"])
                self.assertFalse(engine.call("lab-result")["completed"])
                engine.close()
                engine = Engine(verify=True)
                item, = engine.call("practice-history")
                self.assertEqual((item["kind"], item["launch"]["routeKind"], item["launch"]["examMode"]), ("live", "exam", True))
                replay = engine.call("lab-start", **item["launch"], seed=41)
                self.assertEqual((replay["solved"], replay["errors"], replay["examHintsUsed"]), (0, 0, 0))
                self.assertEqual(5, card()["bestCorrect"])
                self.assertTrue(card()["passed"])
                self.assertFalse(engine.call("lab-catalog", desktopProfile="ubuntu")["drafts"])
            finally:
                engine.close()

    def test_exam_overlays_keep_the_route_and_hide_keyboard_controls(self):
        with tempfile.TemporaryDirectory() as data, patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": data}):
            engine = Engine(verify=True)
            try:
                routes = (
                    dict(app="code", desktopProfile="ubuntu", routeKind="recorded-loop", mission="code-recording-navigation"),
                    dict(app="workday", desktopProfile="windows", routeKind="circle"),
                    dict(app="chrome", desktopProfile="ubuntu", routeKind="course"),
                )
                for route in routes:
                    with self.subTest(route=route["routeKind"]):
                        options = dict(level=0, mode="sandbox", guidance="guided", adaptiveGuide=True, seed=31, **route)
                        practice = engine.call("lab-start", **options)
                        exam = engine.call("lab-start", **options, examMode=True)
                        active = engine.call("lab-resume")
                        self.assertTrue(exam["examMode"] and exam["scene"]["examMode"] and not exam["showGuide"])
                        self.assertEqual((exam["routeKind"], exam["mission"], exam["task"]["title"]),
                                         (practice["routeKind"], practice["mission"], practice["task"]["title"]))
                        for count in range(1, 4):
                            engine.call("lab-key", key="F7", pressed=True)
                            active = engine.call("lab-key", key="F7", pressed=False)
                            self.assertEqual((0, count, int(count == 3)),
                                             (active["solved"], active["examStepErrors"], active["examHintsUsed"]))
                            self.assertEqual(active["task"]["title"], exam["task"]["title"])
                            self.assertFalse(active["task"]["physicalKeys"])
                        self.assertTrue(active["examHintKeys"] or active["examHintText"] or active["examHint"])
                        self.assertTrue(all(not w["status"] for w in active["scene"]["windows"]))
            finally:
                engine.close()


if __name__ == "__main__":
    unittest.main()
