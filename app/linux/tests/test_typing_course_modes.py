"""Exercise the shared course roster the GTK and WPF catalogs actually use."""
import gzip
import json
import os
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError
from test_registered_keyboard import SETUP, transitions

# Don't let deletion from the common roster quietly delete a user-visible route.
PREVIOUS_PRIMARY = {"Russian", "English", "WordsRU", "WordsEN", "Symbols", "Project",
                    "WeakRU", "WeakEN", "Digits", "TopRow", "WordsDigits"}


class CourseModes(unittest.TestCase):
    def test_windows_utf8_preamble_on_first_request(self):
        temp, env = self.temp_profile()
        with temp, env:
            engine = Engine(verify=True)
            try:
                command = engine.process.args
            finally:
                engine.close()
            hello = b'{"command":"hello"}\n'
            result = subprocess.run(command, input=b"\xef\xbb\xbf" + hello + hello,
                                    stdout=subprocess.PIPE, timeout=15, check=True)
            replies = [json.loads(line) for line in result.stdout.splitlines()]
            self.assertEqual(len(replies), 2)
            for reply in replies:
                self.assertTrue(reply["ok"], reply)
                self.assertIn("typing-input-outcome", reply["value"]["capabilities"])

    def open_engine(self):
        self.engine = Engine(verify=True)
        return self.engine.call("configure", platform=self.platform, layout=self.layout,
                                forward=SETUP[self.platform][0], backward=SETUP[self.platform][1])

    def temp_profile(self):
        root = TemporaryDirectory()
        env = patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": root.name})
        return root, env

    def start(self, mode=None, **options):
        mode_arg = {} if mode is None else {"mode": mode}
        return self.engine.call("typing-start", **mode_arg, layout=self.layout, seed=13, **options)

    def advance(self, s):
        if s.get("expectedKind") == "command":
            def submit(operation, **args):
                return self.engine.call(operation, layout=s["wantedLayout"], **args)
            return transitions("typing-physical", s["expected"], submit)
        if s.get("expectedKind") == "text":
            expected = s["expected"]
            text = {"·": " ", "↵": "\n", "⇥": "\t"}.get(expected, expected)
        else:
            text = s["after"][0]
            if text == "⌫":
                text = "\b"
        self.assertEqual(len(text), 1, s["expected"])
        return self.engine.call("typing-key", text=text, layout=s["wantedLayout"])

    def teach_miss(self, mode):
        s = self.start(mode)
        s = self.advance(s)
        miss = self.engine.call("typing-key", text="~", layout=s["wantedLayout"])
        self.assertEqual((miss["progressDone"], miss["errors"]), (1, 1))
        s = self.advance(s)
        self.assertEqual(s["progressDone"], 2)
        self.engine.call("typing-stop", layout=s["wantedLayout"])

    def test_shorts_navigation_modes(self):
        self.platform = "linux"
        for self.layout in ("EN", "RU"):
            temp, env = self.temp_profile()
            with temp, env:
                self.open_engine()
                try:
                    for mode in ("ShortsArrows", "ShortsNavigation"):
                        run = self.start(mode)
                        self.assertTrue(run["logicalNavigation"])
                        self.assertGreaterEqual(run["progressTotal"], 350)
                        self.assertLessEqual(run["progressTotal"], 550)
                        arrows = dict.fromkeys(("Up", "Down", "Left", "Right", "Home", "End"), 0)
                        first = run["expected"]
                        wrong = "Right" if first != "Right" else "Left"
                        miss = transitions("typing-physical", wrong, lambda op, **args:
                            self.engine.call(op, layout=self.layout, **args))
                        self.assertEqual((miss["progressDone"], miss["errors"]), (0, 0))
                        while not run["finished"]:
                            old = run
                            if old["expectedKind"] == "command":
                                if old["expected"] in arrows:
                                    arrows[old["expected"]] += 1
                                    if old["expected"] in ("Home", "End"):
                                        direction = "влево" if old["expected"] == "Home" else "вправо"
                                        self.assertIn(direction, old["expectedNote"])
                                        self.assertEqual(old["expectedDisplay"], "⟦" + old["expected"] + "⟧")
                                fake = self.engine.call("typing-key", text="x", layout=self.layout)
                                self.assertEqual(fake["progressDone"], old["progressDone"])
                            run = self.advance(old)
                            self.assertEqual(run["progressDone"], old["progressDone"] + 1)
                            if mode == "ShortsNavigation" and not run["finished"]:
                                previous, current = old["navigation"], run["navigation"]
                                if old["expected"] == "Backspace":
                                    line = "first" if previous["row"] == 0 else "second"
                                    self.assertEqual(len(current[line]), len(previous[line]) - 1)
                                    self.assertEqual(current["column"], previous["column"] - 1)
                                elif old["expected"] in arrows:
                                    self.assertEqual((current["first"], current["second"]),
                                                     (previous["first"], previous["second"]))
                                    if old["expected"] in ("Home", "End"):
                                        line = "first" if previous["row"] == 0 else "second"
                                        destination = 0 if old["expected"] == "Home" else len(previous[line])
                                        self.assertEqual(current["row"], previous["row"])
                                        self.assertNotEqual(previous["column"], destination)
                                        self.assertEqual(current["column"], destination)
                        self.assertTrue(all(arrows.values()), arrows)
                        if mode == "ShortsArrows":
                            self.assertLessEqual(max(arrows.values()) - min(arrows.values()), 1)
                finally:
                    self.engine.close()

    def test_navigation_flow_six_stages_preserve_the_live_document(self):
        motions = {"Left", "Right", "Up", "Down", "Home", "End"}
        for self.platform, self.layout, level in (("windows", "RU", 0), ("linux", "EN", 2)):
            temp, env = self.temp_profile()
            with self.subTest(layout=self.layout), temp, env:
                self.open_engine()
                try:
                    state = self.start("NavigationFlow", level=level, cycles=2, trueType=True, examMode=True)
                    self.assertFalse(state["examMode"])
                    self.assertTrue(all(350 <= n <= 550 for n in state["cycleLengths"]))
                    stages, commands, names, routes = [], set(), 0, set()
                    selections, replacements = set(), 0
                    route = []
                    for done in range(state["progressTotal"]):
                        frame = state["navigation"]
                        self.assertTrue(state["logicalNavigation"])
                        self.assertEqual(state["wantedLayout"], self.layout)
                        stage = frame["stage"]
                        if not stages or stages[-1] != stage:
                            stages.append(stage)
                        lines = list(frame["lines"])
                        row, col = frame["row"], frame["column"]
                        fragment = frame["fragment"]
                        self.assertTrue(2 <= len(lines) <= 4 and all(len(line) <= 42 for line in lines))
                        self.assertTrue(0 <= row < len(lines) and 0 <= col <= len(lines[row]))
                        if stage >= 5:
                            for field in ("expectedKeys", "expectedTargets", "expectedNote", "key", "modifier", "handHint"):
                                self.assertFalse(state[field], field)
                        if state["expectedKind"] == "command":
                            key = state["expected"].removeprefix("Shift+")
                            selecting = state["expected"].startswith("Shift+")
                            self.assertEqual(frame["anchorRow"] is not None, selecting)
                            if selecting:
                                selections.add(key)
                            self.assertIn(key, motions)
                            self.assertEqual(fragment, "")
                            if stage == 1:
                                self.assertNotIn(key, ("Home", "End"))
                            if stage == 6:
                                route.append(key)
                            if stage >= 5:
                                self.assertEqual((state["expectedDisplay"], state["before"], state["after"]), ("", "", ""))
                            else:
                                self.assertIn(key, state["expectedKeys"])
                            commands.add(key)
                            end = len(lines[row])
                            choices = {"Left": (row, col-1), "Right": (row, col+1),
                                       "Home": (row, 0), "End": (row, end)}
                            for name, other in (("Up", row-1), ("Down", row+1)):
                                if 0 <= other < len(lines):
                                    choices[name] = (other, min(col, len(lines[other])))
                            dest = frame["targetRow"], frame["targetColumn"]
                            if selecting and key in ("Right", "Left"):
                                self.assertEqual(row, dest[0])
                                self.assertGreater((dest[1] - col) * (1 if key == "Right" else -1), 0)
                                self.assertTrue(0 < dest[1] < end)
                            else:
                                self.assertEqual(choices[key], dest)
                                if stage >= 5:
                                    self.assertEqual(list(choices.values()).count(dest), 1, frame)
                            self.assertNotEqual((row, col), dest)
                            row, col = choices[key]
                        else:
                            self.assertGreaterEqual(stage, 3)
                            self.assertTrue(fragment)
                            letter = fragment[0]
                            self.assertEqual(state["expected"], "·" if letter == " " else letter)
                            if letter.isalpha():
                                self.assertEqual(letter.isascii(), self.layout == "EN")
                            if stage == 4 and letter.isupper():
                                names += 1
                            if frame["replacing"]:
                                replacements += 1
                                (row, col), (last, end) = sorted(((row, col), (frame["anchorRow"], frame["anchorColumn"])))
                                lines[row:last+1] = [lines[row][:col] + lines[last][end:]]
                                self.assertEqual(lines, frame["previewLines"])
                            lines[row] = lines[row][:col] + letter + lines[row][col:]
                            col += 1
                        state = self.advance(state)
                        self.assertEqual((state["progressDone"], state["errors"]), (done + 1, 0))
                        after = state["navigation"]
                        if after and after["lines"] == lines:
                            self.assertEqual((after["row"], after["column"]), (row, col))
                            if len(fragment) > 1:
                                self.assertEqual(after["fragment"], fragment[1:])
                        elif stage >= 3:
                            # A new scene may open only after the old passage is complete.
                            self.assertEqual(len(fragment), 1)
                            for line in lines:
                                self.assertTrue(line[0].isupper() and line.endswith(".") and "  " not in line, lines)
                            if stage == 6:
                                routes.add(tuple(route))
                                route = []
                    self.assertTrue(state["finished"])
                    self.assertEqual(stages, [1, 2, 3, 4, 5, 6] * 2)
                    self.assertEqual(commands, motions)
                    self.assertEqual(selections, motions)
                    self.assertGreaterEqual(replacements, 40)
                    self.assertGreaterEqual(names, 16)
                    self.assertGreaterEqual(len(routes), 3)
                    stats = state["navigationStats"]
                    self.assertEqual(stats["accuracy"], 100)
                    self.assertTrue(stats["toMotionCount"] and stats["toTextCount"])
                finally:
                    self.engine.close()

    def test_navigation_flow_shift_confusions_and_adaptive_checkpoint(self):
        self.platform, self.layout = "windows", "RU"
        temp, env = self.temp_profile()
        with temp, env:
            self.open_engine()
            try:
                def physical(key, pressed):
                    return self.engine.call("typing-physical", key=key, layout=self.layout, pressed=pressed)
                state = self.start("NavigationFlow", cycles=5)
                physical("Left", True)
                ignored = physical("Left", False)
                self.assertEqual((ignored["waitingForInput"], ignored["errors"]), (True, 0))
                state = self.advance(state)
                wanted = state["expected"]
                physical("LShift", True)
                for _ in range(3):
                    state = physical("K", True)
                physical("K", False)
                state = physical("LShift", False)
                self.assertEqual((state["progressDone"], state["errors"], state["navigationStats"]["mixups"]), (1, 1, 1))
                self.assertTrue(state["navigationStats"]["lastMixup"])
                self.assertEqual(state["navigationStats"]["weakest"], wanted)
                state = self.advance(state)
                self.assertFalse(state["navigationStats"]["lastMixup"])
                while not (state["expectedKind"] == "text" and state["expected"].isupper()):
                    state = self.advance(state)
                before = state["progressDone"]
                physical("Right", True)
                state = physical("Right", False)
                self.assertEqual((state["progressDone"], state["errors"], state["navigationStats"]["mixups"]), (before, 2, 2))
                self.assertTrue(state["navigationStats"]["adaptive"])
                while state["navigation"]["stage"] < 4:
                    state = self.advance(state)
                state = self.advance(state)  # Home reaches the first missing capital
                self.assertEqual(len(state["navigation"]["fragment"]), 1)
                state = self.advance(state)
                self.assertEqual(state["expected"], "Right")
                self.engine.call("typing-suspend")
                self.engine.close()
                reopened = self.open_engine()
                self.assertEqual(reopened["typing"]["draft"]["id"], state["id"])
                resumed = self.engine.call("typing-continue", id=state["id"], layout=self.layout)
                for field in ("id", "navigation", "navigationStats", "progressDone", "progressTotal", "errors"):
                    self.assertEqual(resumed[field], state[field], field)
                self.assertEqual(self.advance(resumed)["progressDone"], resumed["progressDone"] + 1)
            finally:
                self.engine.close()

    def test_navigation_flow_single_exam_penalty_and_next_infinite_cycle(self):
        self.platform, self.layout = "windows", "EN"
        temp, env = self.temp_profile()
        with temp, env:
            self.open_engine()
            try:
                state = self.start("NavigationFlow", infinite=True)
                missed = set()
                for _ in range(551):
                    if state["cycle"] == 2:
                        break
                    kind = state["expectedKind"]
                    if state["navigation"]["stage"] == 6 and kind not in missed:
                        position = state["progressDone"]
                        for _ in range(3):
                            if kind == "command":
                                wrong = "Right" if state["expected"] != "Right" else "Left"
                                state = transitions("typing-physical", wrong, self.engine.call)
                            else:
                                state = self.engine.call("typing-key", text="~", layout=self.layout)
                            self.assertEqual((state["progressDone"], state["errors"]), (position, len(missed)+1))
                        missed.add(kind)
                    state = self.advance(state)
                self.assertEqual(missed, {"text", "command"})
                self.assertEqual((state["cycle"], state["navigation"]["stage"], state["errors"]), (2, 1, 2))
                self.assertFalse(state["finished"])
                self.assertEqual(sum(r["errors"] for r in state["navigationStats"]["directions"]), 1)
            finally:
                self.engine.close()

    def test_bilingual_practice_requires_switches_and_tracks_a_whole_attempt(self):
        mode = "Bilingual"
        for self.platform, self.layout, other in (("linux", "EN", "RU"), ("windows", "RU", "EN")):
            temp, env = self.temp_profile()
            with self.subTest(platform=self.platform), temp, env:
                lib = self.open_engine()
                try:
                    cards = {item["id"]: item["title"] for item in lib["typing"]["modes"]}
                    self.assertEqual(cards[mode], "Смена раскладки")
                    self.assertNotIn(mode, [item["id"] for item in lib["typing"]["actionModes"]])
                    basic = self.start(mode)
                    first, second = basic["after"].split(". ", 1)
                    self.assertTrue(first[0].isupper() and second[0].isupper())
                    self.assertEqual((basic["wantedLayout"], basic["wrongLayout"]), (self.layout, False))
                    for _ in first + ".":
                        self.assertEqual(basic["wantedLayout"], self.layout)
                        basic = self.advance(basic)
                    self.assertEqual(basic["after"][0], " ")
                    early = self.engine.call("typing-key", text=" ", layout=other)
                    self.assertEqual((early["progressDone"], early["wantedLayout"], early["wrongLayout"], early["errors"]),
                                     (len(first) + 2, other, False, 0))

                    endless = self.start(mode, level=1, infinite=True)
                    prompt = endless["after"]
                    self.assertTrue(prompt[0].isupper() and prompt.rstrip().endswith("."))
                    for _ in prompt:
                        endless = self.advance(endless)
                    self.assertFalse(endless["finished"])
                    self.assertEqual((endless["wantedLayout"], endless["progressDone"]), (self.layout, len(prompt)))
                    self.assertNotEqual(endless["after"], prompt)

                    run = self.start(mode, level=2)
                    # The preceding endless run earns credit at 60 typed characters.
                    endless_xp = 20 if len(prompt) >= 60 else 0
                    self.assertEqual(self.engine.call("journey-state")["xp"], endless_xp)
                    self.assertTrue(run["after"][0].isupper())
                    while run["wantedLayout"] == self.layout:
                        run = self.advance(run)
                    count = run["progressDone"]
                    self.assertTrue(run["wrongLayout"])
                    wrong = self.engine.call("typing-key", text="x" if self.layout == "EN" else "ч", layout=self.layout)
                    self.assertEqual((wrong["progressDone"], wrong["errors"]), (count, 1))
                    # Text composed in the old layout cannot bypass a switch.
                    wrong = self.engine.call("typing-key", text=run["after"][0], layout=self.layout)
                    self.assertEqual(wrong["progressDone"], count)
                    # The native layout event alone has no cost and advances no text.
                    switched = self.engine.call("typing-state", layout=other)
                    self.assertEqual((switched["wrongLayout"], switched["progressDone"], switched["errors"]),
                                     (False, count, wrong["errors"]))
                    self.engine.call("typing-pause", layout=other)
                    paused = self.advance(switched)
                    self.assertEqual((paused["running"], paused["progressDone"]), (False, count))
                    self.engine.call("typing-suspend", layout=other)
                    self.engine.close()
                    self.open_engine()
                    run = self.engine.call("typing-continue", id=switched["id"], layout=other)
                    self.assertEqual((run["after"], run["wantedLayout"], run["progressDone"]),
                                     (switched["after"], other, count))
                    while not run["finished"]:
                        run = self.advance(run)
                    self.assertEqual(run["progressDone"], run["progressTotal"])
                    records = self.engine.call("typing-records", level=2, cycles=1, layout=other)
                    self.assertEqual(records[mode]["band"], "green")
                    self.assertNotIn(mode, self.engine.call("typing-records", level=1, cycles=1, layout=other))
                    self.assertEqual(self.engine.call("journey-state")["xp"], endless_xp + 20)
                finally:
                    self.engine.close()

    def test_grouped_curriculum_has_distinct_rounds_on_its_selected_layout(self):
        self.platform, self.layout = "linux", "EN"
        temp, env = self.temp_profile()
        with temp, env:
            lib = self.open_engine()
            try:
                groups = ["basic"] * 8 + ["words"] * 4 + ["punctuation"] * 4 + ["numbers"] * 8
                ru_ids = [*range(1, 9), *range(21, 25), *range(17, 21), *range(9, 17)]
                en_ids = [*range(25, 33), *range(49, 53), *range(45, 49), *range(33, 45)]
                for language, ids, card_groups in (("RU", ru_ids, groups), ("EN", en_ids, groups + ["symbols"] * 4)):
                    lesson_cards = [row for row in lib["typing"]["lessons"] if row.get("sourceLessonId") and row["language"] == language]
                    self.assertEqual([c["sourceLessonId"] for c in lesson_cards], ids)
                    self.assertEqual([c["id"] for c in lesson_cards], [f"lesson:stamina-{language.lower()}-{i}" for i in ids])
                    self.assertEqual([c["group"] for c in lesson_cards], card_groups)
                    layout_key = language.lower()
                    glyphs = {cap[field] for row in lib["keyboard"] for cap in row
                              for field in (layout_key, layout_key + "Shift")
                              if len(cap[field]) == 1 and cap["key"] not in ("Left", "Up", "Down", "Right")}
                    glyphs.add(" ")
                    for card in lesson_cards:
                        with self.subTest(lesson=card["id"]):
                            self.assertTrue(card["specimen"] and card["groupTitle"])
                            self.assertEqual((card["roundCount"], card["completedRounds"]), (5, 0))
                            material = []
                            for index in range(card["roundCount"]):
                                run = self.start(card["id"], round=index)
                                text = run["after"]
                                self.assertEqual(run["wantedLayout"], language)
                                self.assertEqual(len(text), run["progressTotal"])
                                self.assertTrue(1 <= len(text) <= 4000)
                                self.assertEqual(set(text) - glyphs, set())
                                self.assertEqual(text, text.strip())
                                material.append(text)
                            self.assertEqual(len(set(material)), card["roundCount"])
                            repeated = self.engine.call("typing-start", mode=card["id"], round=0, layout=language, seed=71)
                            self.assertEqual(repeated["after"], material[0], "Revisiting the same round changed its text")
                            if card["sourceLessonId"] == ids[0]:
                                opening = "вввооо " if language == "RU" else "dddjjj "
                                self.assertTrue(all(text.startswith(opening) for text in material))
                            if card["sourceLessonId"] in (12, 36):
                                for text in material:
                                    self.assertEqual(len(text), 296)
                                    self.assertEqual(sorted(text.split(" ")), [f"{n:02d}" for n in range(1, 100)])
            finally:
                self.engine.close()

    def test_number_phrases_cover_all_digits_without_splitting_the_short_phrases(self):
        for self.platform, self.layout, letters in (("linux", "RU", "а-яё"), ("windows", "EN", "a-z")):
            temp, env = self.temp_profile()
            with self.subTest(layout=self.layout), temp, env:
                lib = self.open_engine()
                try:
                    mode = f"lesson:number-phrases-{self.layout.lower()}"
                    cards = lib["typing"]["lessons"]
                    number_cards = [c for c in cards if c["language"] == self.layout and c["group"] == "numbers"]
                    self.assertEqual(len([c for c in number_cards if c["sourceLessonId"]]), 8)
                    card = next(c for c in number_cards if c["id"] == mode)
                    self.assertEqual((card["sourceLessonId"], card["roundCount"], card["completedRounds"]), (0, 5, 0))
                    self.assertEqual(card["title"], "Числа + короткие слова" if self.layout == "RU" else "Numbers + short words")
                    self.assertEqual(card["groupTitle"], "Цифры и символы")
                    totals, authored = set(), set()
                    for index in range(card["roundCount"]):
                        run = self.start(mode, round=index)
                        text = run["after"]
                        self.assertEqual(run["wantedLayout"], self.layout)
                        self.assertEqual(run["cycleLengths"], [len(text)])
                        self.assertEqual(run["timeLimit"], 0)
                        self.assertTrue(350 <= len(text) <= 550)
                        units = text.split(" ")
                        self.assertEqual(len(units) % 3, 0)
                        phrases = list(zip(units[::3], units[1::3], units[2::3]))
                        self.assertGreaterEqual(len(phrases), 30)
                        self.assertEqual(len(phrases), len(set(phrases)))
                        self.assertTrue(all(re.fullmatch(f"[{letters}]{{1,7}}", word)
                                            for first, _, last in phrases for word in (first, last)), phrases)
                        lengths = [len(number) for _, number, _ in phrases]
                        self.assertEqual(lengths, sorted(lengths))
                        self.assertEqual(set(lengths), {1, 2, 3})
                        self.assertTrue(all(re.fullmatch(r"[1-9][0-9]{0,2}", number) for _, number, _ in phrases))
                        self.assertEqual(set(re.findall(r"[0-9]", text)), set("0123456789"))
                        authored.add(text)
                        totals.add(len(text))
                        repeat = self.engine.call("typing-start", mode=mode, round=index, layout=self.layout, seed=55)
                        self.assertEqual(repeat["after"], text)
                    self.assertEqual(len(authored), 5)
                    a = self.start(mode, cycles=2)
                    b = self.engine.call("typing-start", mode=mode, cycles=2, seed=31, layout=self.layout)
                    self.assertNotEqual(a["after"], b["after"])
                    self.assertTrue(all(size in totals for size in a["cycleLengths"]))
                    self.assertEqual(a["progressTotal"], sum(a["cycleLengths"]))
                finally:
                    self.engine.close()

    def test_number_phrases_have_separate_saved_rounds_and_reject_a_wrong_digit(self):
        for self.platform, self.layout in (("linux", "RU"), ("windows", "EN")):
            temp, env = self.temp_profile()
            with self.subTest(layout=self.layout), temp, env:
                mode = f"lesson:number-phrases-{self.layout.lower()}"
                other = "lesson:number-phrases-en" if self.layout == "RU" else "lesson:number-phrases-ru"
                old = "lesson:stamina-ru-12" if self.layout == "RU" else "lesson:stamina-en-36"
                self.open_engine()
                try:
                    run = self.start(mode, round=0)
                    while not run["after"][0].isdigit():
                        run = self.advance(run)
                    position = run["progressDone"]
                    expected = run["after"][0]
                    self.assertEqual(run["key"], expected)  # Upper row is the guide.
                    wrong = "1" if expected != "1" else "2"
                    missed = self.engine.call("typing-key", text=wrong, layout=self.layout)
                    self.assertEqual((missed["progressDone"], missed["errors"]), (position, 1))
                    while not run["finished"]:
                        run = self.advance(run)
                    self.assertEqual((run["progressDone"], run["errors"]), (run["progressTotal"], 1))
                    self.engine.call("typing-stop", layout=self.layout)
                finally:
                    self.engine.close()
                lib = self.open_engine()
                try:
                    passes = {c["id"]: c.get("completedRounds") for c in lib["typing"]["lessons"]}
                    self.assertEqual((passes[mode], passes[other], passes[old]), (1, 0, 0))
                    records = self.engine.call("typing-records", cycles=1, layout=self.layout)
                    self.assertEqual(records[mode]["band"], "green")
                    self.assertNotIn(old, records)
                    self.assertNotIn(other, records)
                finally:
                    self.engine.close()

    def test_course_card_rounds_survive_restart_and_count_only_qualified_variants(self):
        self.platform, self.layout = "windows", "EN"
        temp, env = self.temp_profile()
        mode = "lesson:stamina-ru-1"
        with temp, env:
            self.open_engine()
            try:
                def completed_rounds():
                    cards = self.engine.call("library")["typing"]["lessons"]
                    return next(card["completedRounds"] for card in cards if card["id"] == mode)

                self.assertEqual(completed_rounds(), 0)
                state = self.start(mode, cycles=2)
                first_round, _ = state["cycleLengths"]
                while state["progressDone"] < first_round:
                    state = self.advance(state)
                self.assertEqual(completed_rounds(), 0)
                self.engine.call("typing-suspend", layout="RU")
                self.engine.close()
                self.open_engine()
                state = self.engine.call("typing-continue", id=state["id"], layout="RU")
                for _ in range(80):
                    state = self.engine.call("typing-key", text="с", layout="RU")
                while not state["finished"]:
                    state = self.advance(state)
                self.assertEqual(completed_rounds(), 1)
                self.assertIn(mode, self.engine.call("typing-records", cycles=2, layout="EN"))
                state = self.start(mode)
                self.assertEqual(state["round"], 2)
                while not state["finished"]:
                    state = self.advance(state)
                self.assertEqual(completed_rounds(), 2)
                state = self.start(mode, cycles=2)
                self.assertEqual(state["round"], 3)
                original_record = self.engine.call("typing-records", cycles=2, layout=self.layout)[mode]
                while state["cycle"] == 1:
                    state = self.advance(state)
                self.engine.call("typing-stop", layout="RU")
                self.assertEqual(completed_rounds(), 3)
                self.assertEqual(self.engine.call("typing-records", cycles=2, layout=self.layout)[mode], original_record)
                self.assertEqual(self.start(mode)["round"], 4)
            finally:
                self.engine.close()

    def test_previous_course_keeps_its_record_route_credit_and_interrupted_text(self):
        self.platform, self.layout = "linux", "EN"
        temp, env = self.temp_profile()
        with temp, env:
            original = gzip.decompress((Path(__file__).parent / "fixtures/v1.9.9-course-progress.xml.gz").read_bytes())
            profile = Path(temp.name) / "TouchTypingStudio-QA" / "progress.xml"
            profile.parent.mkdir()
            profile.write_bytes(original)
            old_words = "lesson:keys-en-short-words"
            new_words = "lesson:stamina-en-50"
            lib = self.open_engine()
            try:
                self.assertEqual(profile.read_bytes(), original)
                plan = self.engine.call("journey-state")
                self.assertEqual((plan["goal"], plan["done"], plan["xp"]), ("fluency", 1, 20))
                self.assertEqual((plan["steps"][1]["target"], plan["steps"][1]["done"]), (new_words, True))
                cards = {card["id"]: card for card in lib["typing"]["lessons"]}
                self.assertNotIn(old_words, cards)
                self.assertEqual(cards[new_words]["completedRounds"], 0)
                records = self.engine.call("typing-records", layout="EN")
                self.assertIn(old_words, records)
                self.assertNotIn(new_words, records)
                options = self.engine.call("mode-options", scope="typing", mode=old_words)
                self.assertEqual(options["level"], 2)
                draft = lib["typing"]["draft"]
                saved = self.engine.call("typing-continue", id=draft["id"], layout="EN")
                self.assertEqual((saved["mode"], saved["progressDone"], saved["cycleLengths"]),
                                 ("lesson:keys-en-anchor", 7, [369, 389]))
                self.assertEqual(saved["after"][:12], "jf fjfj jfjf")
                saved = self.advance(saved)
                self.assertEqual(saved["progressDone"], 8)
                while not saved["finished"]:
                    saved = self.advance(saved)
                self.assertTrue(saved["finished"])
                self.assertEqual(self.engine.call("journey-state")["done"], 2)
                current = self.engine.call("library")["typing"]["lessons"]
                self.assertEqual(next(c for c in current if c["id"] == "lesson:stamina-en-25")["completedRounds"], 0)
            finally:
                self.engine.close()

    def test_roster_constraints_and_all_free_choices_in_both_client_configs(self):
        for self.platform in ("linux", "windows"):
            for self.layout in ("RU", "EN"):
                temp, env = self.temp_profile()
                with temp, env:
                    lib = self.open_engine()
                    try:
                        cat = lib["typing"]
                        modes = [m["id"] for m in cat["modes"]]
                        mixed = {m["id"] for m in cat["actionModes"]}
                        self.assertTrue(PREVIOUS_PRIMARY <= set(modes))
                        arts = [m["id"] for kind in ("lessons", "projects") for m in cat[kind]]
                        self.assertEqual(len(arts), len(set(arts)))
                        self.assertGreaterEqual(len(cat["lessons"]), 36)
                        self.assertGreaterEqual(len(cat["projects"]), 4)
                        # StudioProfile uses the host OS for these defaults, even
                        # when the test configures a different frontend.
                        windows_defaults = os.name == "nt"
                        self.assertEqual((lib["showKeys"], lib["showHands"], lib["liveShowKeys"], lib["liveShowHands"]),
                                         (windows_defaults, windows_defaults, False, False))
                        self.assertIsNone(cat["draft"])
                        first = self.start()
                        self.assertEqual((first["mode"], first["cycles"], first["timeLimit"], first["progressVisible"]),
                                         ("Russian", 1, 0, True))
                        for weak in ("WeakRU", "WeakEN"):
                            with self.assertRaisesRegex(EngineError, "с промахами"):
                                self.start(weak)
                        # The old weak modes are real personalized training, not
                        # invented content when a fresh user has no observations.
                        for prose in ("Russian", "English"):
                            self.teach_miss(prose)
                        for params in (dict(title="Заметка", content="study note\n\nвторая строка"),
                                       dict(title="Символы", content="%?№#-_=/", symbols=True)):
                            cat = self.engine.call("typing-save-set", **params)["typing"]
                        sets = [m["id"] for m in cat["sets"]]
                        self.assertEqual(len(sets), 2)
                        for mode in modes + arts + sets:
                            with self.subTest(client=self.platform, layout=self.layout, mode=mode):
                                finite = self.start(mode, cycles=2, level=2)
                                self.assertEqual((finite["mode"], finite["cycles"], finite["progressDone"],
                                                  finite["progressVisible"]), (mode, 2, 0, True))
                                self.assertEqual(bool(finite.get("typedActions")), mode in mixed)
                                self.assertEqual(sum(finite["cycleLengths"]), finite["progressTotal"])
                                if mode in ("lesson:stamina-ru-12", "lesson:stamina-en-36"):
                                    self.assertEqual(finite["cycleLengths"], [296, 296])
                                elif mode.startswith("lesson:reading-"):
                                    self.assertTrue(all(600 <= n <= 4000 for n in finite["cycleLengths"]))
                                elif mode.startswith("lesson:stamina-"):
                                    self.assertTrue(all(1 <= n <= 4000 for n in finite["cycleLengths"]))
                                elif mode in ("Project", "CodeAssist", "CodeMixed") or mode.startswith("project:"):
                                    self.assertTrue(all(350 <= n <= 900 for n in finite["cycleLengths"]))
                                    # Switching layouts limits the visible preview, so only
                                    # single-layout code exposes the end of the program here.
                                    if mode != "CodeMixed":
                                        self.assertTrue(finite["after"].endswith("\n"))
                                else:
                                    self.assertTrue(all(350 <= n <= 550 for n in finite["cycleLengths"]))
                                for n in range(1, 21 if mode in modes else 3):
                                    finite = self.advance(finite)
                                    self.assertEqual(finite["progressDone"], n)
                                self.engine.call("typing-stop", layout=self.layout)
                                infinite = self.start(mode, infinite=True)
                                self.assertEqual((infinite["mode"], infinite["cycles"], infinite["progressTotal"],
                                                  infinite["progressVisible"], infinite["cycleLengths"]), (mode, 0, None, False, []))
                                infinite = self.advance(infinite)
                                self.assertEqual(infinite["progressDone"], 1)
                                self.assertFalse(infinite["finished"])
                                self.engine.call("typing-stop", layout=self.layout)
                        print(f"Typing {self.platform}/{self.layout}: {len(modes)} primary, {len(arts)} authored "
                              f"and {len(sets)} custom routes with finite/infinite attempts.")
                    finally:
                        self.engine.close()

    def test_restart_at_cycle_boundary_preserves_input_and_user_preferences(self):
        for self.platform, self.layout, mode in (("linux", "RU", "Russian"), ("windows", "EN", "WordsDigitsHotkeys")):
            temp, env = self.temp_profile()
            with temp, env:
                self.open_engine()
                try:
                    options = self.engine.call("settings", keys=True, hands=False, liveKeys=False, liveHands=True)
                    self.assertEqual((options["showKeys"], options["showHands"], options["liveShowKeys"], options["liveShowHands"]),
                                     (True, False, False, True))
                    s = self.start(mode, cycles=2)
                    first, total = s["cycleLengths"][0], s["progressTotal"]
                    while s["progressDone"] < first:
                        s = self.advance(s)
                    self.assertEqual((s["cycle"], s["progressFraction"]), (2, first / total))
                    fields = ("id", "progressDone", "progressTotal", "cycleLengths", "after", "expected")
                    wanted = {key: s[key] for key in fields}
                    self.engine.call("typing-suspend", layout=self.layout)
                    self.engine.close()
                    reopened = self.open_engine()
                    self.assertEqual((reopened["showKeys"], reopened["showHands"], reopened["liveShowKeys"],
                                      reopened["liveShowHands"]), (True, False, False, True))
                    self.assertEqual(reopened["typing"]["draft"]["id"], wanted["id"])
                    restored = self.engine.call("typing-continue", id=wanted["id"], layout=self.layout)
                    self.assertEqual({key: restored[key] for key in fields}, wanted)
                    typed = self.advance(restored)
                    self.assertEqual(typed["progressFraction"], (first + 1) / total)
                finally:
                    self.engine.close()

    def test_bilingual_work_note_is_whole_varied_and_resumable_without_new_primary_card(self):
        mode = "lesson:work-note-bilingual"
        for self.platform, self.layout in (("linux", "RU"), ("windows", "EN")):
            temp, env = self.temp_profile()
            with self.subTest(platform=self.platform), temp, env:
                lib = self.open_engine()
                try:
                    primary = {item["id"] for item in lib["typing"]["modes"]}
                    self.assertTrue(PREVIOUS_PRIMARY <= primary)
                    self.assertNotIn(mode, primary)
                    rows = [item for item in lib["typing"]["lessons"] if item["id"] == mode]
                    self.assertEqual([(item["title"], item["language"]) for item in rows],
                                     [("Заметка коллеге · RU / EN", "EN / RU")])
                    notes = [self.start(mode, round=number)["after"] for number in range(6)]
                    self.assertEqual(len(set(notes)), 6)
                    for note in notes:
                        self.assertTrue(350 <= len(note) <= 550)
                        self.assertRegex(note, r"\b[0-9]{2}\.[0-9]{2}\b")
                        self.assertRegex(note, r"\b[0-9]{2}:[0-9]{2}\b")
                        self.assertRegex(note, r"\b[a-z]+/[a-z0-9_]+\.[a-z]+\b")
                        self.assertRegex(note, r"\b[a-z]+@example\.test\b")
                        self.assertTrue(note.splitlines()[0].startswith("Тема: "))
                        self.assertTrue(note.splitlines()[-1].isascii() and note.endswith("."))

                    s = self.start(mode, round=0, cycles=2)
                    self.assertEqual((s["after"], s["cycleLengths"], s["wantedLayout"]),
                                     (notes[0], [len(note) for note in notes[:2]], "RU"))
                    first, second = s["cycleLengths"]
                    wrong = self.engine.call("typing-key", text="T", layout="EN")
                    self.assertEqual((wrong["progressDone"], wrong["errors"]), (0, 0))
                    route = []
                    for i in range(first + second):
                        current = notes[0] if i < first else notes[1]
                        pos = i if i < first else i - first
                        self.assertEqual(s["after"], current[pos:])  # no truncation, extra blank, or duplicate note
                        wanted = s["wantedLayout"]
                        if i == 1:
                            self.assertEqual(self.engine.call("typing-key", text="~", layout=wanted)["errors"], 1)
                        if not route or route[-1] != wanted:
                            route.append(wanted)
                        s = self.advance(s)
                        self.assertEqual(s["progressDone"], i + 1)
                        if i + 1 == first:
                            self.assertEqual((s["cycle"], s["after"], s["progressFraction"]),
                                             (2, notes[1], first / (first + second)))
                        if current[pos:pos + 6] == "pickup":
                            draft = {name: s[name] for name in ("id", "cycle", "progressDone", "progressTotal", "after")}
                            self.engine.call("typing-suspend", layout=wanted)
                            self.engine.close()
                            self.open_engine()
                            s = self.engine.call("typing-continue", id=draft["id"], layout=wanted)
                            self.assertEqual({name: s[name] for name in draft}, draft)
                    self.assertTrue(s["finished"])
                    self.assertIn(["RU", "EN", "RU"], [route[i:i+3] for i in range(len(route))])
                    self.assertEqual((s["progressDone"], s["errors"]), (first + second, 1))
                    self.assertNotIn(mode, self.engine.call("typing-records", cycles=1, layout=self.layout))
                    self.assertEqual(self.engine.call("typing-records", cycles=2, layout=self.layout)[mode]["band"], "green")
                    trial = self.start(mode, infinite=True)
                    text = trial["after"]
                    self.assertNotIn(text.removesuffix("\n"), notes)
                    self.assertTrue(text.startswith("Тема: ") and 350 <= len(text.rstrip()) <= 550)
                    self.assertFalse(trial["progressVisible"])
                    for _ in range(len(text)):
                        trial = self.advance(trial)
                    self.assertFalse(trial["finished"])
                    self.assertTrue(trial["after"].startswith("Тема: ") and 350 <= len(trial["after"].rstrip()) <= 550)
                    self.assertNotEqual(trial["after"], text)
                finally:
                    self.engine.close()

    def test_checkpoint_from_previous_preview_engine(self):
        # Unmodified anonymized XML from an engine built at f905eb4 (preview.6):
        # settings changed, English 447 correct + 1 miss, WordsEN two-cycle
        # draft suspended after 23 symbols. Duration is from automated input.
        self.platform, self.layout = "linux", "EN"
        temp, env = self.temp_profile()
        with temp, env:
            fixture = Path(__file__).parent / "fixtures/preview6-words-draft.xml.gz"
            same = gzip.decompress(fixture.read_bytes())
            trail = Path(temp.name) / "TouchTypingStudio-QA" / "progress.xml"
            trail.parent.mkdir()
            trail.write_bytes(same)
            lib = self.open_engine()
            try:
                self.assertEqual(trail.read_bytes(), same)
                self.assertEqual((lib["showKeys"], lib["showHands"], lib["liveShowKeys"], lib["liveShowHands"]),
                                 (True, False, False, True))
                row = lib["typingHistory"][0]
                self.assertEqual((row["count"], row["errors"]), (447, 1))
                best = self.engine.call("typing-records")["English"]
                self.assertEqual((best["accuracy"], best["seconds"]), (100.0 * 447 / 448, row["seconds"]))
                draft = lib["typing"]["draft"]
                self.assertEqual((draft["mode"], draft["done"], draft["total"]), ("WordsEN", 23, 1026))
                s = self.engine.call("typing-continue", id=draft["id"], layout=self.layout)
                self.assertEqual((s["id"], s["after"], s["progressDone"], s["cycleLengths"]),
                                 (draft["id"], " appeared boat ", 23, [504, 522]))
                self.assertEqual(self.advance(s)["progressDone"], 24)
            finally:
                self.engine.close()


if __name__ == "__main__":
    unittest.main()
