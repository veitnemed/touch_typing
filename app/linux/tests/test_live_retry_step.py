"""Step recovery across real input, mouse actions, timers and draft replay."""
import json
import os
import tempfile
import time
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path
from unittest.mock import patch

from platform_linux import Engine
from test_editor_notebooks import advance, options


class RetryStepTest(unittest.TestCase):
    def setUp(self):
        data = self.enterContext(tempfile.TemporaryDirectory())
        self.profile = Path(data) / "TouchTypingStudio-QA" / "progress.xml"
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=data))
        self.open_engine()

    def open_engine(self):
        self.engine = Engine(verify=True)
        self.addCleanup(self.engine.close)
        self.engine.call("configure", platform="windows", layout="EN")

    def start(self, app, mission="", **overrides):
        args = dict(app=app, level=0, mode="sandbox", routeKind="mission", guidance="guided",
                    mission=mission, seed=0, seconds=0, nativeEnglishInput=True)
        self.engine.call("lab-start", **(args | overrides))
        return self.engine.call("lab-resume")

    def key(self, key, down=True, text=""):
        return self.engine.call("lab-key", key=key, pressed=down, text=text)

    def chord(self, *keys, text=""):
        for key in keys:
            self.key(key, text=text if key == keys[-1] else "")
        for key in reversed(keys):
            state = self.key(key, False)
        return state

    def retry(self):
        state = self.engine.call("lab-retry-step")
        self.assertTrue(state["canRetryStep"] and state["paused"])
        self.assertFalse(state["held"])
        return state

    @staticmethod
    def active(state):
        return next(w for w in state["scene"]["windows"] if w["active"])

    def test_browser_mouse_detour_lost_release_and_repeated_retry(self):
        self.start("chrome", "chrome-reader")
        start = self.chord("LCtrl", "L")
        window = self.active(start)
        self.assertEqual((start["solved"], start["task"]["id"]), (1, "copy"))
        changed = self.engine.call("lab-browser-surface-action", action="close-tab",
                                   owner=window["id"], slot=window["activeTab"])
        self.assertLess(len(self.active(changed)["tabs"]), len(window["tabs"]))
        self.key("LCtrl")
        self.key("F12")
        self.engine.call("lab-pause")
        for _ in range(2):
            s = self.retry()
            self.assertEqual(self.active(s), window)
            self.assertEqual((s["task"], s["solved"], s["errors"]), (start["task"], 1, 1))
        self.engine.call("lab-resume")
        self.key("F12", False)
        self.key("LCtrl", False)
        s = self.chord("LCtrl", "C")
        self.assertEqual((s["solved"], s["errors"]), (2, 1))

    def test_keypad_enter_and_saved_terminal_step_with_outstanding_edit(self):
        self.start("terminal", "terminal-essentials-locate")
        self.chord("P", text="pwd")
        earned = self.key("NumEnter")
        self.assertEqual(earned["solved"], 1)
        self.assertEqual(self.key("NumEnter")["scene"], earned["scene"])
        self.key("NumEnter", False)
        self.chord("C", text="cd /")
        detour = self.chord("Enter")
        self.assertNotEqual(detour["scene"]["terminal"]["cwd"], earned["scene"]["terminal"]["cwd"])
        self.chord("X", text="discard")
        restored = self.retry()
        self.assertEqual(restored["scene"]["terminal"], earned["scene"]["terminal"])
        self.assertEqual((restored["task"], restored["solved"]), (earned["task"], 1))
        self.engine.call("lab-resume")
        self.chord("A", text="later")
        self.engine.call("lab-pause")
        self.engine.close()
        self.open_engine()
        saved = self.start("terminal", "terminal-essentials-locate", **{"continue": True})
        self.assertEqual((saved["task"], saved["solved"], saved["scene"]["terminalInput"]),
                         (earned["task"], 1, "later"))
        again = self.retry()
        self.assertEqual(again["scene"]["terminalInput"], "")
        self.assertEqual(again["scene"]["terminal"], earned["scene"]["terminal"])

    def test_detour_before_prior_success_does_not_poison_next_checkpoint(self):
        state = self.start("chrome", "chrome-reader")
        window = self.active(state)
        pointer = lambda action, slot: self.engine.call("lab-browser-surface-action", owner=window["id"], action=action, slot=slot)
        pointer("new-tab", -1)
        pointer("tab", window["activeTab"])
        self.chord("LCtrl", "L")
        at_step = self.chord("LCtrl", "C")
        self.assertEqual((at_step["solved"], at_step["task"]["id"]), (2, "new-tab"))
        self.assertEqual(self.chord("LCtrl", "T")["solved"], 2)
        clean = self.retry()
        self.assertEqual([t["url"] for t in self.active(clean)["tabs"]], [t["url"] for t in window["tabs"]])
        self.assertEqual(clean["scene"]["clipboard"], window["url"])
        self.engine.call("lab-resume")
        self.assertEqual(self.chord("LCtrl", "T")["solved"], 3)

    def test_pre_upgrade_keypad_press_replays_without_submitting_pending_command(self):
        self.start("terminal", "terminal-essentials-locate")
        self.chord("P", text="pwd")
        self.engine.call("lab-pause")
        self.engine.close()
        xml = ET.parse(self.profile)
        trace = xml.find(".//LiveDraft/Trace")
        events = [e for e in json.loads(trace.text) if e["Key"] != "@step-evidence-v2"]
        events.extend([dict(Key="NumEnter", Down=down, Text="", NativeEnglish=False) for down in (True, False)])
        trace.text = json.dumps(events)
        xml.write(self.profile, encoding="utf-8")
        self.open_engine()
        old = self.start("terminal", "terminal-essentials-locate", **{"continue": True})
        self.assertEqual((old["solved"], old["scene"]["terminalInput"]), (0, "pwd"))
        self.assertEqual(self.retry()["scene"]["terminalInput"], "")
        self.engine.call("lab-resume")
        self.chord("P", text="pwd")
        self.assertEqual(self.chord("NumEnter")["solved"], 1)

    def test_layout_notice_clears_and_held_text_waits_for_a_fresh_press(self):
        self.start("terminal", "terminal-essentials-locate")
        s = self.engine.call("lab-key", key="A", pressed=True, text="ф", nativeLayout="RU")
        self.assertEqual(s["feedback"], "layout")
        notice = self.engine.call("lab-native-layout", layout="EN", takeOver=True)
        self.assertEqual(notice["feedback"], "ready")
        s = self.engine.call("lab-key", key="A", pressed=True, text="a", nativeLayout="EN")
        self.assertEqual(s["scene"]["terminalInput"], "")
        self.key("A", False)
        self.assertEqual(self.chord("A", text="a")["scene"]["terminalInput"], "a")

    def test_notebook_pointer_batch_and_escape_after_an_unrequested_edit(self):
        s = self.start("code", **{k: v for k, v in options(0, 0).items() if k != "app"})
        for _ in range(2):
            s = advance(self.engine, s)
        original = self.active(s)["notebook"]
        edited = self.engine.call("lab-notebook-action", action="edit", cell=1, offset=0)
        self.assertTrue(edited["sceneUsesEscape"])
        self.assertFalse(self.active(self.chord("Esc"))["notebook"]["editing"])
        self.engine.call("lab-notebook-action", action="run-all", cell=-1)
        self.engine.call("lab-state")  # deliver a kernel tick before rewinding
        self.assertEqual(self.active(self.retry())["notebook"], original)
        self.engine.call("lab-resume")
        self.assertEqual(self.active(self.engine.call("lab-state"))["notebook"], original)

    def test_exam_limit_and_finished_lesson_reject_recovery(self):
        self.start("chrome", routeKind="exam")
        state = self.engine.call("lab-retry-step")
        self.assertFalse(state["canRetryStep"] or state["paused"])
        self.engine.call("lab-stop")
        self.start("chrome", "chrome-reader", actionLimit=1, softFinish=True)
        self.assertTrue(self.chord("LCtrl", "L")["limitDecisionPending"])
        state = self.engine.call("lab-retry-step")
        self.assertTrue(state["limitDecisionPending"])
        self.assertFalse(state["canRetryStep"])
        self.engine.call("lab-limit-choice", choice="finish")
        state = self.engine.call("lab-retry-step")
        self.assertTrue(state["finished"])
        self.assertFalse(state["canRetryStep"])

    def test_retry_freezes_elapsed_time_and_never_opens_a_closed_transition(self):
        state = self.start("terminal", "terminal-essentials-locate", seconds=60)
        self.chord("P", text="p")
        time.sleep(1.05)
        stopped_at = self.retry()["seconds"]
        self.assertGreaterEqual(stopped_at, 1)
        time.sleep(1.05)
        self.assertEqual(self.engine.call("lab-state")["seconds"], stopped_at)
        self.engine.call("lab-stop")

        from test_editor_course import advance as editor_step
        state = self.start("code", routeKind="course", actionLimit=100, explicitTransitions=True)
        for _ in range(state["scenarioLength"]):
            state = editor_step(self.engine, state)
        self.assertTrue(state["transitionPending"])
        for op in ("lab-retry-step", "lab-resume", "lab-state"):
            pending = self.engine.call(op)
            self.assertTrue(pending["transitionPending"] and pending["paused"])
            self.assertFalse(pending["canRetryStep"])
            self.assertEqual((pending["solved"], pending["scene"]), (state["solved"], state["scene"]))
        self.assertTrue(self.engine.call("lab-advance-scene")["canRetryStep"])

    def test_circle_recorded_loop_and_drill_keep_task_and_counts(self):
        for args in (dict(app="workday", desktopProfile="windows", routeKind="circle"),
                     dict(app="code", mission="code-recording-navigation", desktopProfile="ubuntu", routeKind="recorded-loop"),
                     dict(app="chrome", routeKind="", mode="drill", actionLimit=20)):
            with self.subTest(args=args):
                initial = self.start(**args)
                self.chord("F12")
                s = self.retry()
                self.assertEqual((s["task"], s["solved"], s["scenarioStep"], s["recordedLaps"], s["circleCompleted"]),
                                 (initial["task"], 0, 1, 0, 0))
                self.engine.call("lab-stop")
