"""Exercise GTK request admission and reply ordering without a display."""

import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError, EngineReply
from typing_session import TypedKey, TypingSession


class FakeEngine:
    disconnected = False

    def __init__(self):
        self.operations = []

    def submit(self, operation, *, timeout=None, **payload):
        reply = EngineReply()
        self.operations.append((operation, payload, reply))
        return reply


class SessionTests(unittest.TestCase):
    def setUp(self):
        self.engine = FakeEngine()
        self.callbacks = []
        self.results = []
        self.errors = []
        self.warnings = []
        self.session = TypingSession(lambda: self.engine,
                                     lambda fn, *args: self.callbacks.append((fn, args)),
                                     lambda *args: self.errors.append(args), self.warnings.append)
        self.session.attach({"id": "first"})

    def receive(self, result):
        self.results.append(result)

    def deliver(self):
        for callback, args in self.callbacks:
            callback(*args)
        self.callbacks.clear()

    def test_explicit_save_for_later_is_sent_after_pending_input_and_before_exit(self):
        self.session.input(TypedKey("A", "a", "EN"), self.receive)
        self.session.finish("typing-suspend", "EN", lambda: False, self.receive,
                            saveForLater=True, replaceRevision="confirmed")
        typed, ended = self.engine.operations
        self.assertEqual(["typing-key", "typing-suspend"], [typed[0], ended[0]])
        self.assertEqual(dict(layout="EN", saveForLater=True, replaceRevision="confirmed"), ended[1])
        typed[2].set_result({"id": "first"})
        self.deliver()
        self.assertFalse(self.results)
        ended[2].set_result({"id": "first"})
        self.deliver()
        self.assertEqual([None], self.results)

    def test_polls_coalesce_only_on_same_side_of_input(self):
        self.session.request("typing-state", self.receive, layout="RU")
        self.session.request("typing-state", self.receive, layout="RU")
        self.session.input(TypedKey("A", "a", "EN"), self.receive)
        self.session.request("typing-state", self.receive, layout="RU")
        first, key, latest = self.engine.operations
        self.assertEqual([first[0], key[0], latest[0]], ["typing-state", "typing-key", "typing-state"])
        self.assertEqual(key[1], {"physicalKey": "A", "text": "a", "layout": "EN"})
        first[2].set_result({"id": "first", "text": "first poll"})
        self.deliver()
        self.session.request("typing-state", self.receive, layout="RU")
        self.assertEqual(len(self.engine.operations), 3, "older poll cannot clear the new tail")
        key[2].set_result({"id": "first", "text": "key"})
        latest[2].set_result({"id": "first", "text": "new poll"})
        self.deliver()
        self.assertEqual([result["text"] for result in self.results], ["first poll", "key", "new poll"])

    def test_late_reply_is_ignored_even_if_new_session_reuses_id(self):
        self.session.input(TypedKey("A", "a", "EN"), self.receive)
        old = self.engine.operations[-1][2]
        old.set_result({"id": "first"})
        self.session.attach({"id": "first"})
        self.deliver()
        self.assertEqual(self.results, [])
        self.assertEqual(self.session.pending, 0)

    def test_old_process_reply_cannot_reach_the_current_window(self):
        reply = self.session.request("typing-state", self.receive, layout="EN")
        self.engine = FakeEngine()
        reply.set_exception(EngineError("old process"))
        self.deliver()
        self.assertEqual((self.results, self.errors), ([], []))

    def test_reply_must_belong_to_current_attempt(self):
        reply = self.session.request("typing-state", self.receive, layout="EN")
        reply.set_result({"id": "previous"})
        self.deliver()
        self.assertFalse(self.results)
        self.assertEqual(len(self.errors), 1)
        self.assertTrue(self.errors[0][1])

    def test_finish_is_ordered_after_input_and_only_its_result_is_displayed(self):
        self.session.input(TypedKey("A", "a", "EN"), self.receive)
        self.session.finish("typing-stop", "EN", lambda: True, self.receive)
        self.assertEqual(self.session.phase, "closing")
        key, stop = self.engine.operations
        self.assertEqual([key[0], stop[0]], ["typing-key", "typing-stop"])
        key[2].set_result({"id": "first", "progressDone": 1})
        stop[2].set_result({"id": "first"})
        self.deliver()
        self.assertFalse(self.results)
        operation, _, reply = self.engine.operations[-1]
        self.assertEqual(operation, "typing-result")
        result = {"state": {"id": "first", "progressDone": 1}}
        reply.set_result(result)
        self.deliver()
        self.assertEqual(self.results, [result])

    def test_second_resume_does_not_duplicate_a_pending_transition(self):
        self.session.resume("typing-resume", self.receive, layout="EN")
        self.session.resume("typing-resume", self.receive, layout="EN")
        self.assertEqual(len(self.engine.operations), 1)
        self.engine.operations[0][2].set_result({"id": "first"})
        self.deliver()
        self.assertEqual(self.results, [{"id": "first"}])
        self.assertIsNone(self.session.phase)

    def test_storage_warning_belongs_to_the_reply_that_reported_it(self):
        reply = self.session.request("typing-state", self.receive, layout="EN")
        reply.storage_error = "statistics could not be saved"
        reply.set_result({"id": "first"})
        self.deliver()
        self.assertEqual(self.warnings, ["statistics could not be saved"])
        self.assertEqual(self.results, [{"id": "first"}])


class ProcessTests(unittest.TestCase):
    def test_request_deadline_starts_when_the_wire_is_available(self):
        with TemporaryDirectory() as directory:
            launcher = Path(directory) / "engine"
            previous_started = Path(directory) / "poll-started"
            launcher.write_text(
                "#!" + sys.executable + "\n"
                "import json, sys, time\n"
                "from pathlib import Path\n"
                "for line in sys.stdin:\n"
                "    command = json.loads(line)['command']\n"
                "    if command == 'typing-state':\n"
                "        Path(" + repr(str(previous_started)) + ").touch()\n"
                "        time.sleep(0.35)\n"
                "    print(json.dumps({'ok': True, 'value': command}), flush=True)\n",
                encoding="utf-8",
            )
            launcher.chmod(0o700)
            with patch.dict(os.environ, {"TOUCH_TYPING_ENGINE": str(launcher)}):
                engine = Engine()
                try:
                    state = engine.submit("typing-state", timeout=1)
                    key = engine.submit("typing-physical", timeout=.2)
                    self.assertEqual(state.result(timeout=2), "typing-state")
                    self.assertTrue(previous_started.is_file())
                    self.assertEqual(key.result(timeout=2), "typing-physical")
                    self.assertFalse(engine.disconnected)
                finally:
                    engine.close()

    def test_async_timeout_disconnects_fifo_without_sending_queued_write(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            launcher = root / "engine"
            operations = root / "requests"
            launcher.write_text(
                "#!" + sys.executable + "\n"
                "import json, os, signal, sys\n"
                "for line in sys.stdin:\n"
                "    command = json.loads(line)['command']\n"
                "    with open(" + repr(str(operations)) + ", 'a') as log: print(command, file=log)\n"
                "    if command == 'typing-state': os.kill(os.getpid(), signal.SIGSTOP)\n"
                "    print(json.dumps({'ok': True, 'value': command}), flush=True)\n",
                encoding="utf-8",
            )
            launcher.chmod(0o700)
            with patch.dict(os.environ, {"TOUCH_TYPING_ENGINE": str(launcher)}):
                engine = Engine()
                try:
                    state = engine.submit("typing-state", timeout=.3, layout="EN")
                    key = engine.submit("typing-key", text="a", layout="EN")
                    self.assertFalse(state.done(), "the stalled read must not block submission")
                    with self.assertRaisesRegex(EngineError, "не ответил"):
                        state.result(timeout=2)
                    with self.assertRaises(EngineError):
                        key.result(timeout=2)
                    self.assertTrue(engine.disconnected)
                finally:
                    engine.close()
            self.assertEqual(operations.read_text().splitlines(), ["typing-state"])


if __name__ == "__main__":
    unittest.main()
