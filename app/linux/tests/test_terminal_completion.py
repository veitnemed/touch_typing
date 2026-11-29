"""Exercise Bash and PowerShell completion with physical key events."""
import os
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine
from test_editor_course import enter
from test_live_route_policy import begin
from test_project_file_practice import active, chord
from test_terminal_practical import submit


class TerminalCompletionTests(unittest.TestCase):
    def setUp(self):
        profile = TemporaryDirectory()
        self.addCleanup(profile.cleanup)
        env = patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": profile.name})
        env.start()
        self.addCleanup(env.stop)
        self.engine = self.open_engine()
        self.addCleanup(lambda: self.engine.close())

    @staticmethod
    def open_engine():
        engine = Engine(verify=True)
        engine.call("configure", platform="linux", layout="EN")
        return engine

    def test_bash_quoted_paths_and_mid_word_completion_preserve_the_pipeline(self):
        e = self.engine
        begin(e, "terminal", routeKind="mission", mission="terminal-explore")
        state = submit(e, "echo ready > 'weekly report.txt'")
        self.assertTrue(state["scene"]["terminal"]["lastSuccess"])

        enter(e, "cat 'week' | wc -w")
        for _ in range(len("' | wc -w")):
            chord(e, "Left")
        state = chord(e, "Tab")
        self.assertEqual(state["scene"]["terminalInput"], "cat weekly\\ report.txt | wc -w")
        self.assertIsNone(active(state)["terminalCompletion"])
        state = chord(e, "Enter")
        self.assertEqual(state["scene"]["terminal"]["output"][-1].strip(), "1")
        self.assertEqual(state["solved"], 0)

        submit(e, "mkdir 'work dir'")
        submit(e, "touch 'work done.txt'")
        enter(e, "cd wo")
        state = chord(e, "Tab")
        self.assertEqual(state["scene"]["terminalInput"], "cd work\\ dir/")
        self.assertTrue(chord(e, "Enter")["scene"]["terminal"]["cwd"].endswith("/work dir"))

        enter(e, "pw")
        state = chord(e, "Tab")
        self.assertEqual(state["scene"]["terminalInput"], "pwd")

    def test_powershell_cycles_paths_and_preserves_the_pending_line_on_restart(self):
        e = self.engine
        opts = dict(app="terminal", level=0, mode="sandbox", guidance="guided", desktopProfile="windows", routeKind="mission",
                    mission="terminal-powershell-diagnostic", preserveDraft=True, nativeEnglishInput=True, seed=0)
        e.call("lab-start", **opts)
        e.call("lab-resume")
        enter(e, "Get-Content ")
        state = chord(e, "Tab")
        self.assertEqual(state["scene"]["terminalInput"], "Get-Content archive.log")
        self.assertEqual(active(state)["terminalCompletion"], {"options": ["archive.log", "sync.log"], "index": 0})
        state = chord(e, "Tab")
        self.assertEqual(state["scene"]["terminalInput"], "Get-Content sync.log")
        self.assertEqual(active(state)["terminalCompletion"]["index"], 1)
        state = chord(e, "Shift+Tab")
        self.assertEqual(state["scene"]["terminalInput"], "Get-Content archive.log")
        self.assertEqual(state["solved"], 0)

        e.call("lab-pause")
        e.close()
        self.engine = e = self.open_engine()
        state = e.call("lab-start", **opts, **{"continue": True})
        self.assertEqual(state["scene"]["terminalInput"], "Get-Content archive.log")
        self.assertEqual(active(state)["terminalCompletion"], {"options": ["archive.log", "sync.log"], "index": 0})
        e.call("lab-resume")
        state = chord(e, "Tab")
        self.assertEqual(state["scene"]["terminalInput"], "Get-Content sync.log")
        state = chord(e, "Left")
        self.assertIsNone(active(state)["terminalCompletion"])
        state = chord(e, "Enter")
        self.assertEqual(state["scene"]["terminal"]["lastCommand"], "Get-Content sync.log")
        self.assertTrue(state["scene"]["terminal"]["lastSuccess"])
        enter(e, "Get-Content SYNC.LOG -ta")
        state = chord(e, "Tab")
        self.assertEqual(state["scene"]["terminalInput"], "Get-Content SYNC.LOG -Tail")


if __name__ == "__main__":
    unittest.main()
