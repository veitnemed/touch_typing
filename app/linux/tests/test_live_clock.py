"""Exercise timed Live polls independently from input, including expiry and log streaming."""
import json
from types import SimpleNamespace
from unittest.mock import Mock

import gi
gi.require_version("Gdk", "4.0")
gi.require_version("Gtk", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("Pango", "1.0")
from platform_linux import EngineError
from selection_live import workspace_request
import test_field_terminal_results as terminal
from test_selection_live import EditorCase

ROUTES = (("diagnostics", ("F8",)), ("night-express", ("LCtrl", "Enter")),
          ("field-code-02", ("LAlt", "2")), ("field-chrome-01", ("LCtrl", "2")),
          ("field-basics-01", ("P",)), ("field-ubuntu-01", ("LAlt", "2")))


class LiveClock(EditorCase):
    def begin(self, lesson="diagnostics", duration=600):
        return self.engine.call("selection-start", id=lesson, desktopProfile="ubuntu",
                                seed=13, verifyClock=True, practiceSeconds=duration)

    def poll(self, state):
        return self.engine.call("selection-state", clockOnly=True, session=state["session"])

    def test_idle_poll_preserves_every_field_of_all_workspaces(self):
        for lesson, keys in ROUTES:
            with self.subTest(lesson=lesson):
                initial = self.begin(lesson)
                self.assertEqual(initial, self.poll(initial))
                started = self.tap(*keys)
                self.assertTrue(started["practice"]["running"])
                current = self.advance(1234)
                clock = self.poll(current)
                self.assertEqual(set(clock), {"clockOnly", "session", "seconds", "practice"})
                self.assertTrue(clock["clockOnly"])
                self.assertLess(len(json.dumps(clock)), len(json.dumps(current)) / 2)
                view = SimpleNamespace(state=started, host=SimpleNamespace(call=self.engine.call))
                merged = workspace_request(view, "selection-state", clockOnly=True)
                self.assertEqual(merged, current)
                self.assertEqual(merged["practice"]["remaining"], 599)
                self.assertEqual(started["practice"]["remaining"], 600)
                self.assertEqual(current, self.engine.call("selection-state"))
                self.assertEqual(current, self.engine.call("selection-state", clockOnly=True))
                self.engine.call("selection-leave")

    def test_never_hide_pause_preview_expiry_or_a_failed_save(self):
        self.begin()
        state = self.tap("F8")
        self.assertEqual(self.engine.call("selection-pause"), self.poll(state))
        self.engine.call("selection-resume")
        self.assertTrue(self.engine.call("selection-demo")["steps"])
        watching = self.advance(50000)
        self.assertEqual(watching, self.poll(state))
        self.engine.call("selection-demo-end", session=state["session"])
        self.assertEqual(1, self.advance(599999)["practice"]["remaining"])
        self.assertTrue(self.poll(state)["clockOnly"])
        obstacle = self.path.with_suffix(".xml.writing")
        obstacle.mkdir(parents=True)
        try:
            result = self.advance(1)
            self.assertTrue(result["finished"] and result["practice"]["saveError"])
            self.assertEqual(result, self.poll(state))
        finally:
            obstacle.rmdir()
        saved = self.engine.call("selection-result", session=state["session"])
        self.assertTrue(saved["practice"]["skillsSaved"])
        self.assertEqual(saved, self.poll(state))
        self.engine.call("selection-extend", session=state["session"])
        self.assertEqual(600, self.poll(state)["practice"]["remaining"])

    def test_untimed_and_obsolete_views(self):
        state = self.begin(duration=0)
        self.assertEqual(self.tap("F8"), self.poll(state))
        self.begin()
        self.tap("F8")
        with self.assertRaises(EngineError):
            self.poll(state)
        wrong = dict(clockOnly=True, session="old", seconds=99, practice={})
        view = SimpleNamespace(host=SimpleNamespace(call=Mock(return_value=wrong)), state=state)
        self.assertIsNone(workspace_request(view, "selection-state", clockOnly=True))
        self.assertIs(view.state, state)

    def test_watching_a_log_always_polls_the_full_terminal(self):
        case = terminal.FieldTerminalResultTests()
        case.engine = self.engine
        case.start_card(False, "terminal", 2, practice=True)
        case.extract("dispatch.log", "WAIT ", "review/pending.txt")
        case.command("tail -n 1 -f dispatch.log")
        self.assertTrue(case.current["following"])
        self.assertEqual(case.current, self.poll(case.current))
        updated = self.advance(1600)
        self.assertNotEqual(updated["history"], case.current["history"])
        self.assertEqual(updated, self.poll(updated))
        case.press("LCtrl", "C")
        self.assertFalse(case.current["following"])
        self.assertTrue(self.poll(case.current)["clockOnly"])
