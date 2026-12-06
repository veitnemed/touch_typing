"""Code rows, editor-style input, and scores in the real practice engine."""
from contextlib import closing
from pathlib import Path
import json
import os
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
from xml.etree import ElementTree as ET

from platform_linux import Engine


class CodePractice(unittest.TestCase):
    def setUp(self):
        self.profile = Path(self.enterContext(TemporaryDirectory()))
        self.enterContext(patch.dict(os.environ, XDG_DATA_HOME=str(self.profile / "xdg"),
                                     TOUCH_TYPING_QA_DATA_ROOT=str(self.profile)))
        self.engine = self.open()

    def open(self):
        engine = self.enterContext(closing(Engine(verify=True)))
        engine.call("configure", platform="linux", layout="EN")
        return engine

    def begin(self, mode="CodeAssist", *, seed=14, **options):
        return self.engine.call("typing-start", mode=mode, seed=seed, layout="EN", **options)

    def key(self, text):
        return self.engine.call("typing-key", text=text, layout="EN")

    def type(self, line):
        for character in line:
            result = self.key(character)
        return result

    def edit(self, key):
        return self.engine.call("typing-code-edit", key=key)

    def step(self, run):
        frame = run["code"]
        row = frame["rows"][0]
        column = frame["actionColumn"]
        return self.key(row[column] if column < len(row) else "\n")

    def test_manual_code_uses_exact_rows_highlights_and_enter(self):
        initial = self.begin(mode="Project")
        code = initial["code"]
        self.assertEqual(code["rows"], ["def total(prices):", "    result = 0",
                                       "    for price in prices:", "        result += price"])
        self.assertEqual((code["line"], code["column"], code["assisted"], code["closing"]), (0, 0, False, []))
        self.assertIn({"kind": "keyword", "start": 0, "end": 3}, code["highlights"][0])
        self.assertIn({"kind": "keyword", "start": 4, "end": 7}, code["highlights"][2])
        run = self.type(code["rows"][0])
        self.assertEqual(run["code"]["line"], 0)
        self.assertEqual(run["code"]["column"], len(code["rows"][0]))
        self.assertEqual(run["expected"], "↵")
        run = self.key("\n")
        self.assertEqual((run["code"]["line"], run["code"]["column"]), (1, 0))
        self.assertEqual(run["code"]["rows"], code["rows"][1:] + ["    return result"])
        self.assertEqual(run["count"], run["progressDone"])
        self.assertEqual(self.edit("Right")["code"], run["code"])

    def test_assisted_open_close_backspace_and_dedent(self):
        init = self.begin(trueType=True)
        self.assertFalse(init["trueType"])
        miss = self.key("x")
        self.assertTrue(miss["waitingForInput"])
        self.assertEqual((miss["seconds"], miss["progressDone"]), (0, 0))
        self.assertEqual(self.edit("Right")["progressDone"], 0)
        start = self.type("def total(")
        self.assertEqual((start["code"]["closing"], start["code"]["column"]), ([16], 10))
        undone = self.edit("Backspace")
        self.assertEqual((undone["code"]["closing"], undone["code"]["column"]), ([], 9))
        run = self.type("(prices")
        self.assertEqual((run["code"]["closing"], run["code"]["column"]), ([16], 16))
        skipped = self.edit("Right")
        self.assertEqual((skipped["code"]["closing"], skipped["code"]["column"]), ([], 17))
        self.assertEqual((skipped["progressDone"], skipped["count"]), (17, run["count"]))
        run = self.type(":\n")
        self.assertEqual((run["code"]["line"], run["code"]["column"], run["code"]["indent"]), (1, 4, 4))
        self.assertEqual((run["progressDone"], run["count"]), (23, 18))
        run = self.type("result = 0\nfor price in prices:\n")
        self.assertEqual((run["code"]["line"], run["code"]["column"], run["code"]["indent"]), (3, 8, 8))
        run = self.type("result += price\n")
        self.assertEqual((run["code"]["dedent"], run["code"]["column"], run["key"]), (4, 4, "R"))
        self.engine.call("typing-pause")
        self.assertEqual(self.edit("Dedent")["code"]["dedent"], 4)
        self.assertEqual(self.key("r")["progressDone"], run["progressDone"])
        self.engine.call("typing-resume")
        cleared = self.edit("Dedent")
        self.assertEqual((cleared["code"]["dedent"], cleared["count"]), (0, run["count"]))
        run = self.type("return result\n\n")
        self.assertEqual(run["code"]["line"], 6)
        self.assertEqual(run["code"]["dedent"], 4)
        self.assertEqual(self.edit("Backspace")["code"]["dedent"], 0)

    def test_correct_visible_character_trims_inherited_indent_and_types_once(self):
        self.begin()
        run = self.type("def total(prices:\nresult = 0\nfor price in prices:\nresult += price\n")
        self.assertEqual((run["code"]["dedent"], run["code"]["actionColumn"], run["expected"], run["key"]),
                         (4, 4, "r", "R"))
        wrong = self.key("x")
        self.assertEqual((wrong["progressDone"], wrong["count"], wrong["errors"], wrong["code"]),
                         (run["progressDone"], run["count"], run["errors"] + 1, run["code"]))
        other_layout = self.engine.call("typing-key", text="r", layout="RU")
        self.assertTrue(other_layout["wrongLayout"])
        self.assertEqual((other_layout["progressDone"], other_layout["errors"], other_layout["code"]),
                         (wrong["progressDone"], wrong["errors"], wrong["code"]))
        accepted = self.key("r")
        self.assertEqual((accepted["expected"], accepted["code"]["dedent"], accepted["code"]["column"]), ("e", 0, 5))
        self.assertEqual((accepted["progressDone"], accepted["count"], accepted["errors"]),
                         (run["progressDone"] + 1, run["count"] + 1, wrong["errors"]))

    def test_enter_on_whitespace_line_trims_surplus_and_keeps_real_indent(self):
        self.prepend_lesson("def marker():\n    if True:\n        pass\n    \n    return 1\n\n")
        before = self.type("ef marker(:\nif True:\npass\n")
        self.assertEqual((before["code"]["rows"][0], before["code"]["dedent"], before["expected"], before["key"]),
                         ("    ", 4, "↵", "Enter"))
        after = self.key("\n")
        self.assertEqual((after["code"]["rows"][0], after["code"]["line"], after["code"]["dedent"], after["expected"]),
                         ("    return 1", before["code"]["line"] + 1, 0, "r"))
        self.assertEqual((after["count"], after["errors"]), (before["count"] + 1, before["errors"]))

    def test_nested_brackets_and_string_closers_resume_or_overtype(self):
        self.begin(seed=1)
        run = self.type("readings = [")
        closer = run["code"]["rows"][0].rindex("]")
        self.assertEqual(run["code"]["closing"], [closer])
        run = self.type(run["code"]["rows"][0][run["code"]["column"]:])
        self.assertEqual(run["count"], run["progressDone"], "actually typing the closer counts one press")
        run = self.key("\n")
        while run["code"]["line"] < 2:
            run = self.step(run)
        run = self.type("print(round(")
        self.assertEqual(run["code"]["closing"], [22, 23])
        run_id = run["id"]
        self.engine.call("typing-suspend")
        self.engine = self.open()
        resumed = self.engine.call("typing-continue", id=run_id, layout="EN")
        self.assertEqual(resumed["code"], run["code"])
        self.assertEqual(resumed["count"], run["count"])
        while resumed["code"]["column"] < 22:
            resumed = self.step(resumed)
        first = self.edit("Right")
        second = self.edit("Right")
        self.assertEqual((first["code"]["closing"], second["code"]["closing"]), ([23], []))
        self.assertEqual((second["count"], second["progressDone"]), (resumed["count"], resumed["progressDone"] + 2))
        run = self.key("\n")
        run = self.type('zone = "')
        self.assertEqual(run["code"]["closing"], [len(run["code"]["rows"][0]) - 1])
        still_open = self.edit("Right")
        self.assertEqual(still_open["code"], run["code"], "Right can skip only at the actual closing glyph")

    def test_f_strings_keep_their_own_inserted_quotes(self):
        run = self.begin(seed=5)
        while run["code"]["line"] < 3:
            run = self.step(run)
        run = self.type('print(f"')
        row = run["code"]["rows"][0]
        self.assertEqual(run["code"]["closing"], [row.rindex('"'), row.rindex(")")])

    def test_enter_and_punctuation_can_pass_generated_closers_without_extra_input(self):
        self.begin()
        run = self.type("def total(prices")
        self.assertEqual(run["code"]["closing"], [16])
        self.assertEqual((run["expected"], run["key"], run["code"]["column"], run["code"]["actionColumn"]),
                         (":", ";", 16, 17))
        wrong = self.key("!")
        self.assertEqual((wrong["code"]["column"], wrong["count"], wrong["errors"], wrong["code"]["closing"]),
                         (16, run["count"], run["errors"] + 1, [16]))
        colon = self.key(":")
        self.assertEqual((colon["code"]["closing"], colon["code"]["column"]), ([], 18))
        self.assertEqual((colon["count"], colon["progressDone"]), (run["count"] + 1, run["progressDone"] + 2))
        self.assertEqual(self.key("\n")["code"]["line"], 1)

        run = self.begin(seed=1)
        while run["code"]["line"] < 2:
            run = self.step(run)
        run = self.type("print(round(average, 1")
        self.assertEqual(run["code"]["closing"], [22, 23])
        self.assertEqual((run["expected"], run["key"], run["code"]["column"], run["code"]["actionColumn"]),
                         ("↵", "Enter", 22, 24))
        advanced = self.key("\n")
        self.assertEqual((advanced["code"]["line"], advanced["code"]["column"]), (3, 0))
        self.assertEqual(advanced["progressDone"], run["progressDone"] + 3)
        self.assertEqual(advanced["count"], run["count"] + 1)
        self.assertEqual(advanced["errors"], run["errors"])

    def test_explicit_closer_takes_precedence_after_implicit_nested_skip(self):
        run = self.begin(seed=5)
        while run["code"]["line"] < 3:
            run = self.step(run)
        run = self.type('print(f"{zone.title')
        run = self.key("(")
        self.assertTrue(len(run["code"]["closing"]) >= 2)
        first = self.key(")")
        self.assertEqual(first["progressDone"], run["progressDone"] + 1)
        self.assertEqual(first["count"], run["count"] + 1)
        colon = self.key(":")
        self.assertEqual(colon["progressDone"], first["progressDone"] + 2)
        self.assertEqual(colon["count"], first["count"] + 1)
        self.assertEqual(colon["errors"], first["errors"])

    def prepend_lesson(self, prefix):
        run = self.begin()
        self.key("d")
        self.engine.call("typing-suspend")
        self.engine.close()

        # Exercise specific valid Python shapes without changing production lessons.
        compile(prefix, "test_prefix.py", "exec")
        path = self.profile / "TouchTypingStudio-QA" / "progress.xml"
        tree = ET.parse(path)
        node = tree.find("ClassicTypingDraft")
        draft = json.loads(node.text)
        segment = draft["plan"]["cycles"][0]
        segment[0] = prefix + segment[0]
        draft["plan"]["attempts"][0]["target"] = segment[0]
        draft["total"] += len(prefix)
        node.text = json.dumps(draft)
        tree.write(path, encoding="utf-8", xml_declaration=True)

        self.engine = self.open()
        return self.engine.call("typing-continue", id=run["id"], layout="EN")

    def test_correct_glyph_in_wrong_layout_cannot_pass_an_inserted_closer(self):
        # Adjacent Python string tokens provide an ASCII key after the generated quote.
        self.prepend_lesson('d = "a"f"{n}"\n')
        run = self.type(' = "a')
        self.assertEqual((run["expected"], run["key"], run["code"]["closing"]), ("f", "F", [6]))
        wrong = self.engine.call("typing-key", text="f", layout="RU")
        self.assertTrue(wrong["wrongLayout"])
        self.assertEqual((wrong["progressDone"], wrong["count"], wrong["errors"], wrong["code"]),
                         (run["progressDone"], run["count"], run["errors"], run["code"]))
        correct = self.key("f")
        self.assertEqual((correct["progressDone"], correct["count"], correct["code"]["closing"]),
                         (run["progressDone"] + 2, run["count"] + 1, []))

    def test_result_counts_physical_inputs_and_excludes_generated_motor_units(self):
        run = self.begin(cycles=2)
        self.assertEqual(len(run["cycleLengths"]), 2)
        observed, line, accepted = 0, 0, 0
        complete_rows = []
        while not run["finished"]:
            following = self.step(run)
            self.assertGreaterEqual(following["progressDone"], run["progressDone"])
            self.assertGreaterEqual(following["code"]["line"], line)
            self.assertLessEqual(following["code"]["line"] - line, 1)
            if following["code"]["line"] > line:
                self.assertEqual(run["code"]["rows"][1:], following["code"]["rows"][:3])
                complete_rows.append(run["code"]["rows"][0])
            if following["cycle"] != run["cycle"] or following["finished"]:
                compile("\n".join(complete_rows) + "\n", "completed_cycle.py", "exec")
                complete_rows.clear()
            self.assertTrue(following["code"] != run["code"], run)
            observed += 1
            accepted += following["count"] - run["count"]
            line, run = following["code"]["line"], following
            self.assertLess(observed, 1300)
        self.assertEqual(run["progressTotal"], run["progressDone"])
        self.assertGreater(run["progressDone"], accepted)
        self.assertEqual((run["accuracy"], run["count"]), (100, accepted))
        self.assertEqual(self.engine.call("typing-result")["state"]["count"], accepted)
        tree = ET.parse(self.profile / "TouchTypingStudio-QA" / "progress.xml")
        motor = tree.findall("./Motor/MotorSample")
        self.assertTrue(motor)
        total_single = sum(int(sample.findtext("Correct")) for sample in motor
                           if sample.findtext("Session") == "CodeAssist" and
                           len(sample.findtext("Sequence") or "") == 1)
        self.assertLessEqual(total_single, accepted)

    def test_infinite_source_never_loses_the_four_row_window(self):
        run = self.begin(infinite=True)
        for _ in range(220):
            following = self.step(run)
            if run["code"]["line"] < following["code"]["line"]:
                self.assertEqual(run["code"]["rows"][1:], following["code"]["rows"][:3])
            self.assertFalse(following["finished"])
            self.assertEqual(len(following["code"]["rows"]), 4)
            run = following
        exam = self.begin(examMode=True)
        self.assertTrue(exam["isExam"])
        self.assertFalse(exam["code"]["assisted"])


if __name__ == "__main__":
    unittest.main()
