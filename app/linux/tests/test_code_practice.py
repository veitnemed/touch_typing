"""Python course material, code rows, editor-style input and scores in the shared engine."""
import ast
from contextlib import closing
from pathlib import Path
import json
import os
from string import ascii_letters, punctuation
from tempfile import TemporaryDirectory
import time
import unittest
from unittest.mock import patch
from xml.etree import ElementTree as ET

from platform_linux import Engine


class CodePractice(unittest.TestCase):
    TOTAL = ("def total(prices):\n    result = 0\n    for price in prices:\n"
             "        result += price\n    return result\n\nprint(total([2, 5]))\n")
    MEASUREMENTS = ("readings = [3, 5, 3]\naverage = sum(readings) / len(readings)\n"
                    "print(round(average, 1))\nprint(readings.count(readings[0]))\n")
    TICKET = 'zone = "station"\nprice = 4\nguests = 3\nprint(f"{zone.title()}: {price * guests}")\n'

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

    def test_authored_python_lesson_uses_one_enter_per_source_line(self):
        run = self.begin(mode="Project", level=0, seed=0)
        self.assertNotIn("\r", run["after"])
        first = run["code"]["rows"][0]
        self.assertTrue(first.endswith(":"))
        run = self.type(first)
        self.assertEqual(run["expected"], "↵")
        run = self.key("\n")
        self.assertEqual((run["code"]["line"], run["code"]["column"]), (1, 0))
        self.assertEqual((run["progressDone"], run["errors"]), (len(first) + 1, 0))

    def step(self, run):
        frame = run["code"]
        row = frame["rows"][0]
        column = frame["actionColumn"]
        return self.key(row[column] if column < len(row) else "\n")

    def test_manual_code_uses_exact_rows_highlights_and_enter(self):
        initial = self.prepend_lesson(self.TOTAL, mode="Project", confirmed=False)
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
        init = self.prepend_lesson(self.TOTAL, confirmed=False, trueType=True)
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
        self.prepend_lesson(self.TOTAL, confirmed=False)
        run = self.type("def total(prices):\nresult = 0\nfor price in prices:\nresult += price\n")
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
        before = self.type("ef marker():\nif True:\npass\n")
        self.assertEqual((before["code"]["rows"][0], before["code"]["dedent"], before["expected"], before["key"]),
                         ("    ", 4, "↵", "Enter"))
        after = self.key("\n")
        self.assertEqual((after["code"]["rows"][0], after["code"]["line"], after["code"]["dedent"], after["expected"]),
                         ("    return 1", before["code"]["line"] + 1, 0, "r"))
        self.assertEqual((after["count"], after["errors"]), (before["count"] + 1, before["errors"]))

    def test_nested_brackets_and_string_closers_resume_or_overtype(self):
        self.prepend_lesson(self.MEASUREMENTS.split("print(readings.count")[0] + self.TICKET, confirmed=False)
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
        for _ in range(120):
            if run["code"]["rows"][0].startswith("zone = "):
                break
            run = self.step(run)
        self.assertTrue(run["code"]["rows"][0].startswith("zone = "))
        run = self.type('zone = "')
        self.assertEqual(run["code"]["closing"], [len(run["code"]["rows"][0]) - 1])
        still_open = self.edit("Right")
        self.assertEqual(still_open["code"], run["code"], "Right can skip only at the actual closing glyph")

    def test_f_strings_keep_their_own_inserted_quotes(self):
        run = self.prepend_lesson(self.TICKET, confirmed=False)
        while run["code"]["line"] < 3:
            run = self.step(run)
        run = self.type('print(f"')
        row = run["code"]["rows"][0]
        self.assertEqual(run["code"]["closing"], [row.rindex('"'), row.rindex(")")])

    def test_generated_closer_requires_right_or_its_own_key(self):
        self.prepend_lesson(self.TOTAL, confirmed=False)
        run = self.type("def total(prices")
        self.assertEqual(run["code"]["closing"], [16])
        self.assertTrue(run["code"]["rightExit"])
        self.assertEqual((run["expected"], run["code"]["column"], run["code"]["actionColumn"]), (")", 16, 16))
        wrong = self.key(":")
        self.assertEqual((wrong["code"]["column"], wrong["count"], wrong["errors"], wrong["code"]["closing"]),
                         (16, run["count"], run["errors"] + 1, [16]))
        self.assertEqual(self.key("\n")["code"]["line"], 0)
        crossed = self.edit("Right")
        self.assertEqual((crossed["progressDone"], crossed["count"]), (run["progressDone"] + 1, run["count"]))
        self.assertEqual(self.edit("Backspace")["code"]["closing"], [16])
        crossed = self.key(")")
        self.assertEqual((crossed["progressDone"], crossed["count"]), (run["progressDone"] + 1, run["count"] + 1))
        self.assertEqual(self.type(":\n")["code"]["line"], 1)

    def test_nested_f_string_closers_count_only_one_per_navigation_key(self):
        run = self.prepend_lesson(self.TICKET, confirmed=False)
        while run["code"]["line"] < 3:
            run = self.step(run)
        run = self.type('print(f"{zone.title')
        run = self.key("(")
        self.assertTrue(len(run["code"]["closing"]) >= 2)
        first = self.key(")")
        self.assertEqual(first["progressDone"], run["progressDone"] + 1)
        self.assertEqual(first["count"], run["count"] + 1)
        invalid = self.key(":")
        self.assertEqual(invalid["progressDone"], first["progressDone"])
        outside_brace = self.edit("Right")
        self.assertEqual(outside_brace["progressDone"], first["progressDone"] + 1)
        self.assertEqual(outside_brace["errors"], first["errors"] + 1)
        self.assertEqual(self.key(":")["progressDone"], outside_brace["progressDone"] + 1)

    def count_prefix(self, *, pause_on_error=False):
        run = self.prepend_lesson(self.MEASUREMENTS, confirmed=False, pause_on_error=pause_on_error)
        while not run["code"]["rows"][0].startswith("print(readings.count("):
            run = self.step(run)
        return self.type("print(readings.c")

    def test_list_completion_can_be_filtered_or_navigated_and_uses_physical_score(self):
        start = self.count_prefix()
        frame = start["code"]
        self.assertEqual([item["name"] for item in frame["suggestions"]], ["clear", "copy", "count"])
        self.assertEqual((frame["suggestionIndex"], frame["suggestionPrefix"]), (0, "c"))
        self.assertEqual(self.edit("Down")["code"]["suggestionIndex"], 1)
        self.assertEqual(self.edit("Down")["code"]["suggestionIndex"], 2)
        self.assertEqual(self.edit("Up")["code"]["suggestionIndex"], 1)
        after_o = self.key("o")
        self.assertEqual(after_o["code"]["suggestionIndex"], 0)
        self.assertEqual([item["name"] for item in after_o["code"]["suggestions"]], ["copy", "count"])
        prefix = self.key("u")
        self.assertEqual([item["name"] for item in prefix["code"]["suggestions"]], ["count"])
        accepted = self.edit("Tab")
        self.assertEqual(accepted["code"]["completion"], {
            "id": 1, "start": prefix["code"]["column"], "length": 2})
        self.assertEqual(accepted["count"], prefix["count"])
        self.assertEqual(accepted["errors"], prefix["errors"])
        self.assertEqual(accepted["progressDone"], prefix["progressDone"] + 2)
        self.assertEqual(accepted["code"]["suggestions"], [])
        self.assertEqual(self.key("(")["code"]["completion"], accepted["code"]["completion"])

        start = self.count_prefix()
        self.edit("Up")
        via_arrows = self.key("\t")
        self.assertEqual(via_arrows["progressDone"], start["progressDone"] + 4)
        self.assertEqual(via_arrows["count"], start["count"])

        start = self.count_prefix()
        manual = self.type("ount")
        self.assertEqual(manual["count"], start["count"] + 4)
        self.assertIsNone(manual["code"]["completion"])

    def test_wrong_tab_is_one_error_and_repair_preserves_confirmed_prefix(self):
        self.engine.call("settings", typingErrorPauseSeconds=3)
        start = self.count_prefix()
        wrong = self.edit("Tab")
        self.assertEqual(wrong["errors"], start["errors"] + 1)
        self.assertEqual(wrong["progressDone"], start["progressDone"])
        self.assertIsNone(wrong["errorPause"])
        self.assertEqual(wrong["key"], "Backspace")
        frame = wrong["code"]
        self.assertEqual(frame["wrongCompletion"], {"start": 15, "end": 20, "text": "clear"})
        self.assertEqual(frame["cursorColumn"], 20)
        self.assertEqual(frame["suggestions"], [])
        self.assertEqual(self.key("o")["errors"], wrong["errors"])
        self.assertEqual(self.edit("Tab")["errors"], wrong["errors"])

        self.engine.call("typing-suspend")
        self.engine = self.open()
        restored = self.engine.call("typing-continue", id=start["id"], layout="EN")
        self.assertEqual(restored["code"]["wrongCompletion"], frame["wrongCompletion"])
        for word in ("clea", "cle", "cl"):
            self.assertEqual(self.edit("Backspace")["code"]["wrongCompletion"]["text"], word)
        repaired = self.key("\b")
        self.assertIsNone(repaired["code"]["wrongCompletion"])
        self.assertEqual(repaired["progressDone"], start["progressDone"])
        self.type("ou")
        completed = self.edit("Tab")
        self.assertEqual(completed["errors"], wrong["errors"])
        self.assertEqual(completed["progressDone"], start["progressDone"] + 4)

    def test_autocomplete_counts_tab_and_respects_the_penalty(self):
        self.engine.call("settings", typingErrorPauseSeconds=1)
        start = self.count_prefix(pause_on_error=True)
        wrong = self.key("\t")
        self.assertEqual(wrong["errors"], start["errors"] + 1)
        self.assertEqual(wrong["inputOutcome"]["kind"], "miss")
        self.assertEqual(wrong["inputOutcome"]["physicalKey"], "Tab")
        self.assertTrue(wrong["inputOutcome"]["errorPauseStarted"])
        self.assertEqual(wrong["errorPause"]["durationMs"], 1000)
        self.assertFalse(wrong["running"])
        self.assertEqual(self.edit("Backspace")["code"]["wrongCompletion"], wrong["code"]["wrongCompletion"])
        self.assertEqual(self.key("\t")["errors"], wrong["errors"])
        stats = self.engine.call("typing-key-accuracy", layout="EN")
        self.assertEqual(stats["Tab"], {"correct": 0, "attempts": 1})

        time.sleep((wrong["errorPause"]["remainingMs"] + 30) / 1000)
        self.assertEqual(self.key(" ")["errorPause"]["remainingMs"], 0)
        resumed = self.engine.call("typing-recovery-resume")
        self.assertTrue(resumed["errorPause"]["awaitingCorrect"])
        self.assertEqual(resumed["progressDone"], start["progressDone"])
        for _ in "lear":
            state = self.edit("Backspace")
        self.assertIsNone(state["code"]["wrongCompletion"])
        self.assertTrue(state["errorPause"]["awaitingCorrect"])
        self.assertEqual(self.key("x")["progressDone"], start["progressDone"])
        self.assertIsNone(self.key("o")["errorPause"])
        self.key("u")
        before = self.engine.call("typing-key-accuracy", layout="EN")
        completed = self.key("\t")
        self.assertEqual(completed["progressDone"], start["progressDone"] + 4)
        self.assertEqual(completed["inputOutcome"]["kind"], "auto-insert")
        self.assertEqual(completed["inputOutcome"]["automaticUnits"], 2)
        self.assertIsNone(completed["errorPause"])
        after = self.engine.call("typing-key-accuracy", layout="EN")
        self.assertEqual(after, {**before, "Tab": {"correct": 1, "attempts": 2}})

    def test_numpy_matplotlib_preference_and_completions_are_contextual(self):
        self.assertEqual(self.engine.call("library")["typingCodeLibrary"], "python")
        saved = self.engine.call("settings", typingCodeLibrary="numpy")
        self.assertEqual(saved["typingCodeLibrary"], "numpy")
        self.engine = self.open()
        self.assertEqual(self.engine.call("library")["typingCodeLibrary"], "numpy")
        self.prepend_lesson("import numpy as np\n\nsamples = np.array([3, 1, 4])\nprint(samples.mean())\n",
                            confirmed=False)
        run = self.type("import numpy as np\n\nsamples = np.a")
        self.assertEqual(run["code"]["library"], "numpy")
        names = {item["name"]: item["kind"] for item in run["code"]["suggestions"]}
        self.assertTrue({"arange", "array", "argmax"}.issubset(names))
        run = self.type("rray([")
        for _ in range(120):
            if run["code"]["rows"][0].startswith("print(samples.mean("):
                break
            run = self.step(run)
        self.assertTrue(run["code"]["rows"][0].startswith("print(samples.mean("))
        run = self.type("print(samples.m")
        names = {item["name"] for item in run["code"]["suggestions"]}
        self.assertTrue({"max", "mean", "min"}.issubset(names))
        self.assertNotIn("matshow", names)

        run = self.prepend_lesson("import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\nax.plot([1, 2])\n",
                                  confirmed=False, codeLibrary="matplotlib")
        self.assertEqual(run["code"]["library"], "matplotlib")
        for _ in range(150):
            if run["code"]["rows"][0].startswith("fig, ax"):
                break
            run = self.step(run)
        run = self.type("fig, ax = plt.s")
        names = {item["name"] for item in run["code"]["suggestions"]}
        self.assertTrue({"show", "subplots", "scatter"}.issubset(names))
        self.assertNotIn("std", names)
        for _ in range(150):
            if run["code"]["rows"][0].startswith("ax."):
                break
            run = self.step(run)
        self.assertTrue(run["code"]["rows"][0].startswith("ax."))
        run = self.type("ax.")
        names = {item["name"] for item in run["code"]["suggestions"]}
        self.assertTrue({"plot", "scatter", "set_title"}.issubset(names))
        self.assertNotIn("arange", names)

    def test_literal_and_local_class_members_ignore_strings_and_comments(self):
        self.prepend_lesson("d = [1, 2, 3].count(1)\nclass Box:\n    Field = 1\n"
                           "    def copy(self):\n        return self.Field\n\n"
                           "box = Box()\nprint(box.copy())\n"
                           "line = 'box.copy'  # box.copy\n")
        run = self.type(" = [1, 2, 3].c")
        self.assertEqual([item["name"] for item in run["code"]["suggestions"]], ["clear", "copy", "count"])
        while not run["code"]["rows"][0].startswith("print(box.copy"):
            run = self.step(run)
        run = self.type("print(box.")
        self.assertEqual({(item["name"], item["kind"]) for item in run["code"]["suggestions"]},
                         {("Field", "property"), ("copy", "method")})
        while not run["code"]["rows"][0].startswith("line ="):
            run = self.step(run)
        run = self.type("line = 'box.c")
        self.assertEqual(run["code"]["suggestions"], [])
        run = self.type("opy'  # box.c")
        self.assertEqual(run["code"]["suggestions"], [])

    def test_selecting_an_exact_but_shorter_name_requires_removing_a_typed_character(self):
        self.prepend_lesson("d = 0\nclass Box:\n    def copy(self):\n        return self\n"
                           "    def copycat(self):\n        return self\n\n"
                           "box = Box()\nbox.copycat()\n")
        run = self.type(" = 0")
        for _ in range(180):
            if run["code"]["rows"][0] == "box.copycat()":
                break
            run = self.step(run)
        self.assertEqual(run["code"]["rows"][0], "box.copycat()")
        start = self.type("box.copy")
        wrong = self.edit("Tab")
        self.assertEqual(wrong["code"]["wrongCompletion"]["text"], "copy")
        self.assertEqual(wrong["errors"], start["errors"] + 1)
        repaired = self.edit("Backspace")
        self.assertIsNone(repaired["code"]["wrongCompletion"])
        self.assertEqual(repaired["code"]["suggestionPrefix"], "cop")
        self.assertEqual(repaired["progressDone"], start["progressDone"] - 1)
        self.type("yc")
        self.assertEqual(self.edit("Tab")["code"]["completion"]["length"], 2)

    def prepend_lesson(self, prefix, *, mode="CodeAssist", confirmed=True, pause_on_error=False, **options):
        run = self.begin(mode=mode, pauseOnError=pause_on_error, **options)
        self.key(run["code"]["rows"][0][0])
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
        attempt = draft["plan"]["attempts"][0]
        attempt.update(target=segment[0], position=int(confirmed), seconds=0, strokes=[])
        draft["done"] = int(confirmed)
        draft["total"] += len(prefix)
        node.text = json.dumps(draft)
        tree.write(path, encoding="utf-8", xml_declaration=True)

        self.engine = self.open()
        return self.engine.call("typing-continue", id=run["id"], layout="EN", pauseOnError=pause_on_error)

    def test_true_type_caret_stays_visible_across_empty_rows_and_backtracking(self):
        self.prepend_lesson("x\n\n\n\n\nz = 42     + 3\n", mode="Project", trueType=True)
        for step in range(1, 12):
            state = self.key("q")
            code = state["code"]
            self.assertLess(code["cursorLine"], len(code["rows"]))
            self.assertEqual(code["line"] + code["cursorLine"], min(step, 5))
            self.assertEqual(len(state["trueTypeInput"]), step)
            if step == 5:
                self.assertEqual(code["hiddenPending"], 2)
                self.assertEqual(code["rows"][code["cursorLine"]], "z = 42     + 3")
                self.assertEqual(code["cursorColumn"], 0)
        self.assertTrue(state["trueTypeBlocked"])
        self.assertEqual(state["key"], "Backspace")
        for step in range(10, -1, -1):
            state = self.key("\b")
            code = state["code"]
            self.assertEqual(code["line"] + code["cursorLine"], min(step, 5))
        self.assertEqual((code["hiddenPending"], code["column"], code["cursorColumn"]), (0, 1, 1))
        self.assertEqual(state["key"], "Enter")

    def test_custom_python_exact_spaces_and_symbol_after_auto_indent(self):
        self.begin(mode="CodeCustom", codeText="def calc():\n    result = cfg.N +  2*x\n    return result")
        state = self.type("def calc():\n")
        self.assertEqual(state["code"]["cursorColumn"], 4)
        state = self.type("result = cfg.N +")
        for column, key, char in ((20, "Space", " "), (21, "Space", " "), (22, "2", "2")):
            self.assertEqual(state["code"]["cursorColumn"], column)
            self.assertEqual(state["key"], key)
            if column == 20:
                state = self.key("2")
                self.assertEqual((state["code"]["cursorColumn"], state["key"]), (20, "Space"))
            state = self.key(char)
        self.assertEqual(state["errors"], 1)

    def test_python_levels_offer_distinct_syntax_and_rotate_complete_snippets(self):
        class StripValues(ast.NodeTransformer):
            def visit_Constant(self, node):
                return ast.Constant(type(node.value).__name__)

        banks = (("Project", "python"), ("CodeAssist", "python"), ("CodeMixed", "python"),
                 ("CodeAssist", "numpy"), ("CodeAssist", "matplotlib"))
        beginner = set(ascii_letters + " :()\n")
        for mode, library in banks:
            for level in range(3):
                with self.subTest(mode=mode, library=library, level=level):
                    texts = [self.engine.call("typing-start", mode=mode, level=level, layout="EN",
                                              codeLibrary=library)["after"] for _ in range(40)]
                    trees = [ast.parse(code) for code in texts]
                    for code in texts:
                        compile(code, "<typing exercise>", "exec")
                    combined = "".join(texts)
                    if level == 0:
                        if mode == "CodeMixed":
                            combined = "".join(c for c in combined if not ("а" <= c.lower() <= "я" or c.lower() == "ё"))
                        extra = {"Project": {"."}, "CodeMixed": {"#"}}.get(mode, set())
                        self.assertLessEqual(set(combined), beginner | extra)
                        if mode == "Project":
                            self.assertTrue(all("fs: int" in code and "cfg.fs" in code for code in texts))
                            self.assertTrue(all(any(isinstance(node, ast.Attribute) and node.attr == "fs"
                                                    for node in ast.walk(tree)) for tree in trees))
                    elif level == 1:
                        self.assertTrue(all(set("[]{}") <= set(code) for code in texts))
                        self.assertFalse(any(getattr(node, "decorator_list", ()) for tree in trees for node in ast.walk(tree)))
                    else:
                        self.assertTrue(all(any(getattr(node, "decorator_list", ()) for node in ast.walk(tree))
                                            for tree in trees))
                        self.assertLessEqual(set(punctuation), set(combined))
                    shapes = [ast.dump(StripValues().visit(tree)) for tree in trees]
                    distinct_starts = 16 if library == "matplotlib" and level == 0 else 6
                    self.assertEqual(len(set(shapes[:distinct_starts])), distinct_starts,
                                     "Fresh starts must rotate through distinct programs before repeating.")
                    minimum = 13 if mode == "CodeMixed" or library != "python" else 20
                    self.assertGreaterEqual(len(set(shapes)), minimum)
                    initial_views = {"\n".join(code.splitlines()[:4]) for code in texts}
                    self.assertGreaterEqual(len(initial_views), minimum - 2)

    def test_correct_glyph_in_wrong_layout_cannot_pass_an_inserted_closer(self):
        # Adjacent Python string tokens provide an ASCII key after the generated quote.
        self.prepend_lesson('d = "a"f"{n}"\n')
        run = self.type(' = "a')
        self.assertEqual((run["expected"], run["code"]["closing"]), ('"', [6]))
        crossed = self.edit("Right")
        self.assertEqual((crossed["expected"], crossed["code"]["closing"]), ("f", []))
        wrong = self.engine.call("typing-key", text="f", layout="RU")
        self.assertTrue(wrong["wrongLayout"])
        self.assertEqual((wrong["progressDone"], wrong["count"], wrong["errors"], wrong["code"]),
                         (crossed["progressDone"], crossed["count"], crossed["errors"], crossed["code"]))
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
