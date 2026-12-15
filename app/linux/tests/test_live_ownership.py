"""Late events from a closed workspace must never alter its successor."""
from types import SimpleNamespace
from unittest.mock import Mock

from platform_linux import EngineError
from test_selection_live import EditorCase
from test_editor_workshop import gestures


class LiveOwnership(EditorCase):
    def begin(self, seed):
        return self.engine.call("selection-start", id="diagnostics", seed=seed, practiceSeconds=600,
                                desktopProfile="ubuntu", verifyClock=True)

    def stale(self, previous, command, **payload):
        current = self.engine.call("selection-state")
        with self.assertRaises(EngineError):
            self.engine.call("selection-" + command, session=previous, **payload)
        self.assertEqual(current, self.engine.call("selection-state"), command)

    def test_closed_editor_cannot_type_pause_finish_save_replace_or_leave(self):
        previous = self.begin(17)["session"]
        current = self.begin(86)
        self.stale(previous, "key", key="F8", pressed=True)
        self.stale(previous, "pause")
        self.stale(previous, "start", id="quick-open", desktopProfile="ubuntu")
        self.assertEqual(1, self.tap("F8")["solved"])
        self.stale(previous, "finish")
        self.stale(previous, "result")
        self.stale(previous, "leave")
        self.assertFalse(self.path.exists())
        paused = self.engine.call("selection-pause", session=current["session"])
        self.assertTrue(paused["paused"])
        self.stale(previous, "resume")
        self.assertTrue(self.engine.call("selection-leave", session=current["session"]))

    def test_old_batch_cannot_dismiss_preview_or_release_a_new_key(self):
        state = self.begin(19)
        old = state["session"]
        for _ in range(20):
            for chord in gestures(state, "ubuntu"):
                state = self.tap(*chord.split("+"))
        current = state["session"]
        self.assertNotEqual(old, current)
        self.assertEqual(20, state["practice"]["solved"])
        self.stale(old, "finish")
        self.assertTrue(self.engine.call("selection-demo", session=current))
        self.stale(old, "key", key="F8", pressed=True)
        self.stale(old, "key", key="F8", pressed=False)
        self.engine.call("selection-demo-end", session=old)
        self.assertEqual(0, self.advance(120000)["practice"]["seconds"])
        self.engine.call("selection-demo-end", session=current)
        self.assertEqual(1, self.tap("F8")["solved"])

    def test_late_retry_is_rejected_even_when_storage_becomes_available(self):
        previous = self.begin(1)["session"]
        current = self.begin(2)["session"]
        self.tap("F8")
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        self.assertTrue(self.engine.call("selection-finish", session=current)["practice"]["saveError"])
        self.path.rmdir()
        self.stale(previous, "result")
        self.assertFalse(self.path.exists())
        self.assertFalse(self.engine.call("selection-result", session=current)["practice"]["saveError"])
        self.assertTrue(self.path.exists())

    def test_explicit_invalid_owner_is_not_a_legacy_message(self):
        self.begin(32)
        for token in [None, False, 7, "", {}]:
            with self.subTest(token=token):
                self.stale(token, "pause")
        self.assertTrue(self.engine.call("selection-pause")["paused"])

    def test_gtk_keeps_the_source_identity_and_drops_detached_events(self):
        import gi
        gi.require_version("Gdk", "4.0")
        gi.require_version("Gtk", "4.0")
        gi.require_version("Graphene", "1.0")
        from selection_live import workspace_request
        host = SimpleNamespace(call=Mock())
        one = SimpleNamespace(state={"session": "one"}, host=host)
        two = SimpleNamespace(state={"session": "two"}, host=host)
        host.selection = two
        for command in ("selection-key", "selection-finish", "selection-leave", "selection-start"):
            self.assertIsNone(workspace_request(one, command))
        host.call.assert_not_called()
        workspace_request(two, "selection-key", key="A")
        host.call.assert_called_once_with("selection-key", key="A", session="two")
        workspace_request(two, "selection-pointer", session="one")
        host.call.assert_called_with("selection-pointer", session="one")
        workspace_request(two, "selection-demo")
        host.call.assert_called_with("selection-demo", session="two")
        two._workspace_closed = True
        host.selection = None
        host.call.reset_mock()
        for command in ("selection-start", "selection-demo", "selection-key"):
            self.assertIsNone(workspace_request(two, command))
        host.call.assert_not_called()
        fresh = SimpleNamespace(host=host, state=None)
        workspace_request(fresh, "selection-start", id="diagnostics")
        host.call.assert_called_once_with("selection-start", id="diagnostics")
