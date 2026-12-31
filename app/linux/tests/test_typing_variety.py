"""Sample independent launches through the same shared catalog both clients use."""
import ast
import os
import re
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine
from test_live_route_policy import advance as advance_live
from test_registered_keyboard import transitions


class TypingVariety(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(tempfile.TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": root, "TOUCH_TYPING_QA_LEGACY_LIVE": "1"}))
        self.engine = Engine(verify=True)
        self.addCleanup(self.engine.close)
        self.catalog = self.engine.call("configure", platform="linux", layout="RU")["typing"]

    def draw(self, mode, level=0, **settings):
        return [self.engine.call("typing-start", mode=mode, level=level, seed=seed, **settings)["after"].strip()
                for seed in range(10, 20)]

    def selection_opening(self, layout, level, seed):
        # The ribbon flattens word boundaries into runs of identical arrows.
        # Compare the passages and the actual distances between selection stops.
        state = self.engine.call("typing-start", mode="NavigationSelection", layout=layout,
                                 level=level, seed=seed, systemCapture=True)
        passages, distances = [], []
        for _ in range(5):
            frame = state["navigation"]
            self.assertTrue(frame["sceneStart"])
            line = frame["lines"][frame["row"]]
            start, end = frame["column"], frame["targetColumn"]
            self.assertTrue(0 <= start < end <= len(line))
            passages.append(line)
            distances.append(end - start)
            for _ in range(end - start):
                state = transitions("typing-physical", "Shift+Right", self.engine.call)
            self.assertEqual(state["progressDone"], sum(distances))
            self.assertEqual(state["errors"], 0)
        return tuple(passages), tuple(distances)

    def test_course_keycaps_keep_groups_and_leave_named_lessons_as_titles(self):
        lessons = self.engine.call("library")["typing"]["lessons"]
        groups = {lesson["id"]: lesson["keyGroups"] for lesson in lessons if lesson.get("sourceLessonId")}
        for lesson in lessons:
            if lesson.get("sourceLessonId") and lesson.get("keyGroups"):
                self.assertEqual(" ".join(lesson["keyGroups"]), lesson["title"])
        self.assertEqual(groups["lesson:stamina-en-25"], ["df", "jk"])
        self.assertEqual(groups["lesson:stamina-ru-2"], ["фы", "дж"])
        self.assertEqual(groups["lesson:stamina-en-32"], ["z", "!", "?", "/"])
        self.assertEqual(groups["lesson:stamina-en-41"], ["`", "[", "]", "\\"])
        self.assertEqual(groups["lesson:stamina-en-49"], [])
        self.assertEqual(groups["lesson:stamina-en-36"], [])

    def test_python_symbols_are_three_distinct_non_code_lessons(self):
        cards = [lesson for lesson in self.catalog["lessons"] if lesson["group"] == "python-symbols"]
        expected = ['():,._"', "[]+=/{}", '():,._"[]+=/{}@*#']
        self.assertEqual([card["id"] for card in cards], [f"lesson:python-symbols-{level}" for level in range(1, 4)])
        for card, symbols in zip(cards, expected, strict=True):
            with self.subTest(mode=card["id"]):
                self.assertEqual((card["language"], card["sourceLessonId"], card["roundCount"]), ("EN", 0, 5))
                self.assertEqual(set("".join(card["keyGroups"])), set(symbols))
                previous = set()
                for seed in range(10, 20):
                    state = self.engine.call("typing-start", mode=card["id"], layout="EN", cycles=2, seed=seed)
                    self.assertIsNone(state["code"])
                    self.assertEqual(state["cycleLengths"][0], len(state["after"]))
                    self.assertTrue(all(350 <= length <= 550 for length in state["cycleLengths"]))
                    self.assertEqual(set(state["after"]), set(symbols + " "))
                    if "+" in symbols:
                        self.assertIn("+=", state["after"])
                    self.assertNotIn(state["after"], previous)
                    previous.add(state["after"])
                self.assertEqual(len(set(self.draw(card["id"], round=0))), 1)

        trial = self.engine.call("typing-start", mode=cards[-1]["id"], layout="EN", trueType=True, seed=10)
        for position, symbol in enumerate(trial["after"], 1):
            trial = self.engine.call("typing-key", text=symbol, layout="EN")
            self.assertEqual((trial["progressDone"], trial["errors"]), (position, 0))
        self.assertTrue(trial["finished"])

    def test_new_course_attempts_rotate_blocks_after_gradual_key_introduction(self):
        cards = {card["id"]: card for card in self.engine.call("library")["typing"]["lessons"]}
        key_lessons = [f"lesson:stamina-ru-{number}" for number in range(1, 9)]
        key_lessons += [f"lesson:stamina-en-{number}" for number in range(25, 33)]
        key_lessons += ["lesson:stamina-ru-9", "lesson:stamina-en-33",
                        "lesson:stamina-ru-17", "lesson:stamina-en-45"]
        for mode in key_lessons:
            with self.subTest(mode=mode):
                card = cards[mode]
                keys = card["title"].replace(" ", "")
                pair = {keys[0], keys[len(keys) // 2]}
                starts = []
                for seed in range(30, 38):
                    text = self.engine.call("typing-start", mode=mode, seed=seed,
                                            layout=card["language"])["after"]
                    starts.append(text.split(" ", 1)[0])
                    self.assertLessEqual(set(starts[-1]), pair)
                    self.assertTrue(set(keys) <= set(text[:150]), mode)
                self.assertGreaterEqual(len(set(starts)), 3, mode)
        for mode in ("lesson:stamina-ru-21", "lesson:stamina-en-49",
                     "lesson:stamina-en-50", "lesson:stamina-ru-12"):
            with self.subTest(mode=mode):
                self.assertEqual(len({text[:80] for text in self.draw(mode)}), 10)
                fixed = [self.engine.call("typing-start", mode=mode, round=0,
                                          seed=seed)["after"] for seed in (2, 91)]
                self.assertEqual(fixed[0], fixed[1], "An explicitly selected round must stay stable")

    def test_new_attempts_across_primary_modes_lessons_and_exams(self):
        # Weak practice requires a saved letter error in the actual language.
        # An arbitrary unseeded opening could place the only miss on a
        # space/punctuation mark and yield no usable word-review evidence.
        for mode, layout in (("Russian", "RU"), ("English", "EN")):
            state = self.engine.call("typing-start", mode=mode, seed=13, layout=layout)
            state = self.engine.call("typing-key", text=state["after"][0], layout=layout)
            self.assertEqual(state["progressDone"], 1)
            for _ in range(20):
                if state["after"][0].isalpha() and state["after"][0].islower():
                    break
                state = self.engine.call("typing-key", text=state["after"][0], layout=layout)
            else:
                self.fail(f"No letter in the seeded opening of {mode}")
            before = state["progressDone"]
            expected = state["after"][0]
            state = self.engine.call("typing-key", text="1", layout=layout)
            self.assertEqual((state["progressDone"], state["errors"]), (before, 1))
            state = self.engine.call("typing-key", text=expected, layout=layout)
            self.assertEqual(state["progressDone"], before + 1)
            self.engine.call("typing-stop", layout=layout)
            review = self.engine.call("typing-start", mode="Weak" + layout, seed=13, layout=layout)
            self.assertTrue(review["after"], mode)

        groups = {}
        for entry in self.catalog["modes"]:
            mode = entry["id"]
            for level in range(1 if mode == "SystemHotkeys" else 3):
                if mode == "NavigationSelection":
                    for layout in ("RU", "EN"):
                        with self.subTest(mode=mode, layout=layout, level=level):
                            openings = [self.selection_opening(layout, level, seed) for seed in range(10, 20)]
                            passages, distances = zip(*openings)
                            self.assertEqual(len(set(passages)), 10)
                            self.assertEqual(len(set(distances)), 10)
                elif mode in ("Project", "CodeAssist", "CodeMixed"):
                    # The normal launcher uses a rotating deck. Independent test seeds
                    # can legitimately choose the same fixed program.
                    groups[mode, level] = [self.engine.call("typing-start", mode=mode, level=level)["after"]
                                           for _ in range(10)]
                else:
                    groups[mode, level] = self.draw(mode, level, layout="RU", systemCapture=True)
        for group in ("lessons", "exams"):
            for entry in self.catalog[group]:
                groups[entry["id"], 0] = self.draw(entry["id"])
        for (mode, level), texts in groups.items():
            with self.subTest(mode=mode, level=level):
                required = (10, 9, 8)[level] if mode == "CodeMixed" else 10
                self.assertGreaterEqual(len(set(texts)), required)
                if mode.startswith("exam:") and not mode.endswith("letters") or mode in ("Russian", "English", "Bilingual") and level == 2:
                    # Shuffling ten copies of the same sentences is insufficient.
                    sets = {frozenset(s.strip().lower() for s in re.split(r"[.!?\n]+", text) if s.strip()) for text in texts}
                    self.assertEqual(len(sets), 10)
                if mode == "lesson:work-note-bilingual":
                    for text in texts:
                        self.assertTrue(350 <= len(text) <= 550)
                        self.assertTrue(text.startswith("Тема: ") and text.splitlines()[-1].isascii())
        print(f"Ten launches of {len(groups)} mode/level combinations: {10 * len(groups)} first passages.")

    def test_endless_session_renews_the_material_each_time_through_the_course(self):
        for mode in ("lesson:stamina-ru-1", "Bilingual"):
            state = self.engine.call("typing-start", mode=mode, level=2, infinite=True, seed=924, layout="RU")
            texts = []
            for step in range(10):
                text = state["after"]
                if mode.startswith("lesson:"):
                    self.assertEqual(state["round"], 1 + step % state["rounds"])
                self.assertTrue(text)
                texts.append(text.strip())
                for char in text:
                    state = self.engine.call("typing-key", text=char, layout=state["wantedLayout"])
            self.assertEqual(len(set(texts)), 10, mode)
            self.assertEqual(state["errors"], 0)

    def test_fixed_word_rounds_and_basic_alphabets(self):
        for layout, basic, first, letters in (("ru", 1, 21, "абвгдеёжзийклмнопрстуфхцчшщъыьэюя"),
                                               ("en", 25, 49, "abcdefghijklmnopqrstuvwxyz")):
            basic_text = "".join(self.engine.call("typing-start", mode=f"lesson:stamina-{layout}-{n}",
                                                  seed=7)["after"] for n in range(basic, basic + 8))
            self.assertLessEqual(set(letters), set(basic_text))
            for n in range(first, first + 4):
                for index in range(5):
                    text = self.engine.call("typing-start", mode=f"lesson:stamina-{layout}-{n}",
                                            round=index)["after"]
                    self.assertLessEqual(set(letters), set(text.lower()), (n, index))
                    for word in text.split():
                        self.assertTrue(word.istitle() if n == first + 3 else word.islower())

    def test_word_lesson_rounds_cover_the_alphabet_without_repeating_words(self):
        alphabets = {"RU": "абвгдеёжзийклмнопрстуфхцчшщъыьэюя", "EN": "abcdefghijklmnopqrstuvwxyz"}
        for layout, start in (("RU", 21), ("EN", 49)):
            for offset in range(4):
                mode = f"lesson:stamina-{layout.lower()}-{start + offset}"
                with self.subTest(mode=mode):
                    rounds = self.draw(mode, layout=layout)
                    for target in rounds:
                        original = target.split()
                        if offset == 3:
                            self.assertTrue(all(word[0].isupper() and word[1:].islower() for word in original))
                        else:
                            self.assertTrue(all(word.islower() for word in original))
                        words = [word.lower() for word in original]
                        self.assertEqual(len(words), len(set(words)))
                        self.assertLessEqual(set(alphabets[layout]), set("".join(words)))
                    self.assertGreaterEqual(len(set(" ".join(rounds).lower().split())), 100)

    def test_practice_and_short_exam_words_cover_each_layout_with_large_banks(self):
        alphabets = {"RU": "абвгдеёжзийклмнопрстуфхцчшщъыьэюя", "EN": "abcdefghijklmnopqrstuvwxyz"}
        lengths = ((2, 5), (3, 10), (6, 24))
        for layout, alphabet in alphabets.items():
            modes = [(f"Words{layout}", level, bounds) for level, bounds in enumerate(lengths)]
            modes.append((f"exam:{layout.lower()}-letters", 0, (2, 5)))
            for mode, level, (minimum, maximum) in modes:
                with self.subTest(mode=mode, level=level):
                    all_words = set()
                    for target in self.draw(mode, level, layout=layout):
                        words = target.split()
                        self.assertEqual(len(words), len(set(words)))
                        self.assertEqual(set(alphabet), set("".join(words)))
                        self.assertTrue(all(minimum <= len(word) <= maximum for word in words))
                        all_words.update(words)
                    self.assertGreaterEqual(len(all_words), 130)

    def test_words_and_numbers_deal_new_labels_in_both_layouts(self):
        used = {"RU": set(), "EN": set()}
        for seed in range(10, 20):
            state = self.engine.call("typing-start", mode="WordsDigits", level=0, seed=seed, layout="RU")
            typed = []
            for _ in range(state["progressTotal"]):
                char = state["after"][0]
                typed.append(char)
                state = self.engine.call("typing-key", text=char, layout=state["wantedLayout"])
            self.assertTrue(state["finished"])
            self.assertEqual(state["errors"], 0)
            labels = re.findall(r"\b([а-яёa-z]+) \d+", "".join(typed))
            self.assertGreaterEqual(len(labels), 25)
            self.assertEqual(len(labels), len(set(labels)))
            for label in labels:
                used["EN" if label.isascii() else "RU"].add(label)
        self.assertTrue(all(len(labels) >= 60 for labels in used.values()), used)

    def test_supplied_sources_and_numbered_rounds_remain_reproducible(self):
        custom = "Встреча в 08:15 on Friday."
        study = self.engine.call("typing-save-set", title="Личная строка", content=custom)["typing"]["sets"][-1]["id"]
        self.assertEqual(set(self.draw(study)), {custom})
        for course in ("lesson:stamina-en-25", "lesson:work-note-bilingual", "lesson:home-motion"):
            with self.subTest(course=course):
                self.assertEqual(len(set(self.draw(course, round=0))), 1)

    def test_python_exercises_rotate_real_code_structures_without_relaunch_collision(self):
        types = [(mode, level) for mode in ("Project", "CodeAssist") for level in range(3)]
        types.extend((project["id"], level) for project in self.catalog["projects"] for level in range(3))

        class StripValues(ast.NodeTransformer):
            def visit_Constant(self, node):
                return ast.Constant(type(node.value).__name__)

        for mode, level in types:
            with self.subTest(mode=mode, level=level):
                shapes = []
                for _ in range(9):
                    target = self.engine.call("typing-start", mode=mode, level=level)["after"]
                    self.assertTrue(target.endswith("\n"))
                    compile(target, f"{mode}.py", "exec")
                    shape = ast.dump(StripValues().visit(ast.parse(target)))
                    self.assertNotIn(shape, shapes[-2:])
                    shapes.append(shape)
                self.assertGreaterEqual(len(set(shapes)), 3)

    def test_hotkey_groups_vary_the_first_task_and_single_commands_vary_context(self):
        presets = [entry for entry in self.engine.call("shortcut-presets")["presets"] if entry["builtin"]]
        self.assertTrue(presets)
        for entry in presets:
            with self.subTest(preset=entry["id"]):
                self.assertGreaterEqual(entry["count"], 3)
                first = [self.engine.call("shortcut-start", preset=entry["id"])["skill"]["id"] for _ in range(3)]
                self.assertEqual(len(set(first)), 3)
        paste = [self.engine.call("shortcut-start", ids=["terminal-paste"])["scene"]["clipboard"] for _ in range(6)]
        for index in range(0, 6, 3):
            self.assertEqual(len(set(paste[index:index + 3])), 3)
        self.assertTrue(all(left != right for left, right in zip(paste, paste[1:])))

    def test_live_courses_rotate_three_actual_missions_per_desktop_class_and_level(self):
        for desktop in ("ubuntu", "windows"):
            catalog = self.engine.call("lab-catalog", desktopProfile=desktop)
            for entry in catalog["classes"]:
                for level in range(3):
                    with self.subTest(desktop=desktop, app=entry["id"], level=level):
                        starts = [self.engine.call("lab-start", app=entry["id"], mode="sandbox", routeKind="course",
                                                   desktopProfile=desktop, level=level) for _ in range(3)]
                        self.assertEqual(len({state["mission"] for state in starts}), 3)
                        self.assertTrue(all(state["solved"] == 0 and state["scenarioLength"] > 0 for state in starts))

    def test_new_workday_and_windows_scenarios_finish_with_verified_actions(self):
        scenarios = (
            ("ubuntu", "workday", 0, "workday-recover-notes"),
            ("ubuntu", "workday", 2, "workday-review-stations"),
            ("windows", "workday", 0, "workday-windows-review-windows"),
            ("windows", "windows", 2, "windows-desktop-audit-project"),
        )
        for desktop, app, level, mission in scenarios:
            for seed in range(3):
                with self.subTest(mission=mission, seed=seed):
                    self.engine.call("configure", platform="linux", layout="EN")
                    state = self.engine.call("lab-start", app=app, desktopProfile=desktop, level=level,
                                             routeKind="mission", mode="sandbox", mission=mission,
                                             nativeEnglishInput=True, seed=seed)
                    length = state["scenarioLength"]
                    state = self.engine.call("lab-resume")
                    for _ in range(length):
                        state = advance_live(self.engine, state)
                    self.assertTrue(state["finished"])
                    self.assertEqual((state["solved"], state["errors"]), (length, 0))


if __name__ == "__main__":
    unittest.main()
