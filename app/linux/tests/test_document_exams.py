import ast
import re
from test_typing_exams import ExamFixture


class Documents(ExamFixture):
    def test_material_and_entry(self):
        exams = self.library["typing"]["practicalExams"]
        self.assertEqual(len(exams), 6)
        for exam in exams:
            mode = exam["id"]
            issued = set()
            for seed in range(80):
                state = self.engine.call("typing-start", mode=mode, layout=exam["language"], seed=seed)
                value = state["after"]
                self.assertEqual(len(value), state["progressTotal"])
                issued.add(value)
                if mode.endswith("story"):
                    self.assertEqual(len(value.splitlines()), 4)
                    self.assertTrue(1000 <= len(value) <= 1200)
                elif mode.endswith("log"):
                    self.assertEqual(len(value.splitlines()), 8)
                    self.assertTrue(350 <= len(value) <= 450)
                elif mode.endswith("report"):
                    self.assertTrue(600 <= len(value) <= 700)
                    self.assertEqual(len(re.findall("[a-z_0-9]+[.]jpg", value)), 7)
                else:
                    ast.parse(value)
                    self.assertIsNotNone(state["code"])
                    self.assertFalse(state["code"]["assisted"])
                    self.assertTrue(350 <= len(value) <= 500)
            print(mode, "unique", len(issued))
            self.assertGreaterEqual(len(issued), 65)
            s = self.start(mode, verifyExamClock=True)
            self.change_clock(100)
            s = self.engine.call("typing-key", text="?", layout=s["wantedLayout"])
            self.assertTrue(s["waitingForInput"])
            self.assertEqual(s["seconds"], 0)
            s = self.type_next(s)
            self.change_clock(104)
            paused = self.engine.call("typing-pause")
            self.change_clock(184)
            s = self.engine.call("typing-resume")
            self.assertEqual(s["seconds"], paused["seconds"])
            self.assertEqual(s["seconds"], 4)
            switches = 0
            for i in range(1, s["progressTotal"]):
                before = s
                s = self.type_next(s)
                self.assertEqual(s["progressDone"], i+1, (mode,i,before["after"][:15]))
                switches += s["wantedLayout"] != before["wantedLayout"] and not s["finished"]
            if mode.endswith("report"):
                self.assertTrue(12 <= switches <= 16, switches)
            self.assertTrue(s["finished"] and s["examPassed"])
            self.assertEqual(s["errors"], 0)
            self.engine.call("typing-stop")
            fresh = self.start(mode, verifyExamClock=True)
            self.assertTrue(fresh["waitingForInput"])
            self.assertEqual((fresh["seconds"], fresh["progressDone"]), (0,0))
