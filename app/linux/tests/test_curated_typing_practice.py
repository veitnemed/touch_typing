"""Practice catalog, typing layout, and multiline courses through the shared engine."""

import ast
from contextlib import closing
import os
from pathlib import Path
import re
import shlex
from statistics import mean
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


CYRILLIC = re.compile(r"[А-Яа-яЁё]")
LATIN = re.compile(r"[A-Za-z]")


class CuratedTypingPractice(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(TemporaryDirectory()))
        self.enterContext(patch.dict(os.environ, XDG_DATA_HOME=str(self.root / "xdg"),
                                     TOUCH_TYPING_QA_DATA_ROOT=str(self.root)))
        self.engine = self.open()

    def open(self, layout=None):
        engine = self.enterContext(closing(Engine(verify=True)))
        if layout is not None:
            engine.call("configure", platform="linux", layout=layout)
        return engine

    def start(self, mode, *, layout="EN", level=0, seed=14, **options):
        settings = {"seed": seed} if seed is not None else {}
        return self.engine.call("typing-start", mode=mode, layout=layout, level=level, **settings, **options)

    def type_next(self, state):
        return self.engine.call("typing-key", text=state["after"][0], layout=state["wantedLayout"])

    def test_public_practice_groups_and_accuracy_scale_have_one_catalog(self):
        catalog = self.engine.call("library")["typing"]
        groups = catalog["practiceGroups"]
        self.assertEqual([group["id"] for group in groups], ["code", "terminal", "combining", "navigation"])
        self.assertEqual(groups[-1]["modes"], ["ShortsArrows", "NavigationFlow"])
        for key in ("modes", "actionModes"):
            visible = {item["id"]: item["title"] for item in catalog[key]}
            self.assertNotIn("ShortsNavigation", visible)
            self.assertEqual(visible["NavigationFlow"], "Навигация в тексте")
            self.assertNotIn("NavigationSelection", visible)
        modes = [mode for group in groups for mode in group["modes"]]
        self.assertEqual(len(modes), len(set(modes)))
        self.assertLessEqual(set(modes), {row["id"] for row in catalog["modes"]})
        bands = catalog["accuracyBands"]
        self.assertEqual([(band["id"], band["minimum"]) for band in bands],
                         [("untested", -1), ("low", 0), ("developing", 70), ("steady", 85), ("strong", 95)])

    def test_green_threshold_relabels_adjacent_bands_and_rejects_invalid_updates(self):
        for n in (90, 99, 100, 95, 98):
            options = self.engine.call("settings", typingGreenThreshold=n)["typing"]
            self.assertEqual((90, 100), (options["greenMinimum"], options["greenMaximum"]))
            bands = options["accuracyBands"]
            self.assertEqual([b["minimum"] for b in bands], [-1, 0, 70, 85, n])
            self.assertEqual(bands[-2]["title"], f"85–{n-1}%")
            self.assertEqual(bands[-1]["title"], "100%" if n == 100 else f"{n}–100%")
        for value in ("95", 89, 101, None, 94.5, True):
            with self.assertRaises(EngineError):
                self.engine.call("settings", typingGreenThreshold=value, typingPracticeLayout="EN")
        library = self.open().call("library")
        self.assertEqual(library["typing"]["accuracyBands"][-1]["minimum"], 98)
        self.assertEqual(library["typingPracticeLayout"], "RU")

    def test_practice_layout_is_independent_persisted_and_atomic(self):
        self.assertEqual(self.engine.call("library")["typingPracticeLayout"], "RU")
        self.assertEqual(self.engine.call("configure", layout="EN")["typingPracticeLayout"], "EN")
        self.assertEqual(self.engine.call("configure", layout="RU")["typingPracticeLayout"], "EN")
        saved = self.engine.call("settings", typingPracticeLayout="RU")
        self.assertEqual(saved["typingPracticeLayout"], "RU")
        self.assertEqual(self.start("BilingualDigits", layout="EN")["wantedLayout"], "EN")
        for invalid in ("en", "JP", True, None, {}):
            with self.subTest(invalid=invalid), self.assertRaises(EngineError):
                self.engine.call("settings", typingPracticeLayout=invalid, typingPaint=True)
        self.engine.close()
        self.engine = self.open(layout="EN")
        profile = self.root / "TouchTypingStudio-QA" / "progress.xml"
        self.assertIn("<TypingPracticeLayout>RU</TypingPracticeLayout>", profile.read_text())
        self.assertFalse(self.engine.call("library")["typingPaint"])
        gate = profile.with_suffix(".xml.writing")
        gate.mkdir()
        try:
            self.assertEqual(self.engine.call("settings", typingPracticeLayout="EN")["typingPracticeLayout"], "RU")
            self.assertTrue(self.engine.storage_error)
            self.assertEqual(self.engine.call("library")["typingPracticeLayout"], "RU")
        finally:
            gate.rmdir()
        self.assertEqual(self.engine.call("settings", typingPracticeLayout="EN")["typingPracticeLayout"], "EN")
        self.engine.close()
        self.engine = self.open(layout="RU")
        self.assertEqual(self.engine.call("library")["typingPracticeLayout"], "EN")

    def test_all_new_modes_are_catalogued_and_all_mixed_variants_use_real_glyphs(self):
        ids = {card["id"] for card in self.engine.call("library")["typing"]["modes"]}
        self.assertTrue({"Project", "CodeAssist", "CodeMixed", "GitBasics", "GitAdvanced",
                         "Bilingual", "BilingualDigits", "BilingualSymbols", "WordsDigits"} <= ids)
        library = self.engine.call("library")
        keyboard = {cap[k] for row in library["keyboard"] for cap in row
                    for k in ("en", "ru", "enShift", "ruShift") if len(cap[k]) == 1} | {" ", "\n"}
        for mode in ("Bilingual", "BilingualDigits", "BilingualSymbols"):
            for level in range(3):
                with self.subTest(mode=mode, level=level):
                    variants = set()
                    for seed in range(4):
                        state = self.start(mode, level=level, seed=seed, layout="RU" if seed % 2 else "EN")
                        text = state["after"]
                        variants.add(text)
                        self.assertTrue(state["bilingual"])
                        self.assertIsNone(state["code"])
                        self.assertTrue(CYRILLIC.search(text) and LATIN.search(text))
                        self.assertLessEqual(set(text), keyboard)
                        if mode == "BilingualDigits":
                            self.assertTrue(any(c.isdigit() for c in text))
                        if mode == "BilingualSymbols":
                            self.assertTrue(any(c in "[]{}#@" for c in text))
                    self.assertGreaterEqual(len(variants), 3)

    def test_bilingual_cycles_alternate_independent_sentences_of_increasing_length(self):
        for mode in ("Bilingual", "BilingualDigits"):
            for layout in ("EN", "RU"):
                previous_length = 0
                for level in range(3):
                    with self.subTest(mode=mode, layout=layout, level=level):
                        # TrueType exposes the whole cycle, including the final sentence.
                        sizes, variants, partners = [], set(), {}
                        for seed in range(16):
                            state = self.start(mode, layout=layout, level=level, seed=seed, trueType=True)
                            text = state["after"]
                            self.assertEqual(len(text), state["progressTotal"])
                            self.assertTrue(350 <= len(text) <= 550)
                            self.assertTrue(text.endswith("."))
                            sentences = text[:-1].split(". ")
                            self.assertEqual(len(sentences) % 2, 0)
                            numbers = []
                            for i, sentence in enumerate(sentences):
                                ru = (layout == "RU") == (i % 2 == 0)
                                self.assertTrue(sentence and sentence[0].isupper() and sentence == sentence.strip())
                                self.assertRegex(sentence, CYRILLIC if ru else LATIN)
                                self.assertNotRegex(sentence, LATIN if ru else CYRILLIC)
                                self.assertGreaterEqual(len(sentence.split()), 2)
                                self.assertNotIn(".", sentence)
                                self.assertEqual(sentence.count(","), int(mode == "BilingualDigits" or level == 2))
                                if mode == "BilingualDigits":
                                    self.assertIn(", ", sentence)
                                    digits = re.findall(r"\d+", sentence)
                                    self.assertEqual(len(digits), 1)
                                    self.assertEqual(len(digits[0]), level + 1)
                                    numbers.append(digits[0])
                                else:
                                    self.assertNotRegex(sentence, r"\d")
                                sizes.append(len(sentence))
                            for a, b in zip(numbers[::2], numbers[1::2], strict=True):
                                self.assertNotEqual(a, b)
                            # Vary the actual material, not just its numbers or ordering.
                            templates = [re.sub(r"\d+", "#", s) for s in sentences]
                            variants.add(frozenset(templates))
                            for first, second in zip(templates[::2], templates[1::2], strict=True):
                                partners.setdefault(first, set()).add(second)
                        self.assertGreaterEqual(len(variants), 10)
                        self.assertTrue(any(len(choices) > 1 for choices in partners.values()))
                        average = mean(sizes)
                        self.assertGreater(average, previous_length)
                        previous_length = average

    def test_bilingual_input_switches_only_between_sentences(self):
        for mode in ("Bilingual", "BilingualDigits"):
            for layout, other in (("EN", "RU"), ("RU", "EN")):
                for level in range(3):
                    with self.subTest(mode=mode, layout=layout, level=level):
                        state = self.start(mode, layout=layout, level=level)
                        first, second = state["after"].split(". ", 1)
                        self.assertTrue(second.rstrip().endswith("."))
                        for char in first + ". ":
                            self.assertFalse(state["wrongLayout"])
                            state = self.engine.call("typing-key", text=char, layout=layout)
                        self.assertTrue(state["wrongLayout"])
                        self.assertEqual(state["wantedLayout"], other)
                        blocked = self.engine.call("typing-key", text=second[0], layout=layout)
                        self.assertEqual((blocked["progressDone"], blocked["errors"]), (len(first) + 2, 0))
                        state = self.engine.call("typing-state", layout=other)
                        for char in second:
                            self.assertFalse(state["wrongLayout"])
                            state = self.engine.call("typing-key", text=char, layout=other)
                        self.assertEqual((state["progressDone"], state["errors"]), (len(first) + 2 + len(second), 0))
                        self.assertEqual((state["wantedLayout"], state["wrongLayout"]), (layout, True))

    def test_switch_required_for_layout_specific_symbols_but_not_digits(self):
        state = self.start("BilingualSymbols")
        while not state["finished"] and state["after"][0] != "№":
            state = self.type_next(state)
        self.assertFalse(state["finished"], "the selected symbol exercise must contain №")
        self.assertEqual(state["wantedLayout"], "RU")
        wrong = self.engine.call("typing-key", text="№", layout="EN")
        self.assertTrue(wrong["wrongLayout"])
        self.assertEqual((wrong["progressDone"], wrong["errors"]), (state["progressDone"], state["errors"]))
        digit = self.type_next(state)
        self.assertTrue(digit["after"][0].isdigit())
        for layout in ("EN", "RU"):
            self.assertFalse(self.engine.call("typing-state", layout=layout)["wrongLayout"])
        self.assertEqual(self.engine.call("typing-key", text=digit["after"][0], layout="EN")["count"], digit["count"] + 1)

    def test_mixed_python_variants_compile_and_require_switch_in_each_direction(self):
        for level in range(3):
            variants = set()
            for _ in range(7):
                state = self.start("CodeMixed", level=level, seed=None)
                target = state["after"]
                tree = ast.parse(target)
                if level > 0:
                    self.assertTrue(any(isinstance(node, ast.Constant) and isinstance(node.value, str) and CYRILLIC.search(node.value)
                                        for node in ast.walk(tree)))
                self.assertTrue(any(line.lstrip().startswith("#") and CYRILLIC.search(line) for line in target.splitlines()))
                self.assertEqual(state["code"]["syntax"], "python")
                self.assertTrue(state["bilingual"])
                self.assertFalse(state["code"]["assisted"])
                self.assertEqual(len(state["code"]["rows"]), 4)
                variants.add(target)
            self.assertGreaterEqual(len(variants), 6)
        state = self.start("CodeMixed", layout="RU")
        switches = []
        layout = "RU"
        while len(switches) < 3:
            key = state["after"][0]
            state = self.engine.call("typing-state", layout=layout)
            if state["wrongLayout"]:
                wrong = self.engine.call("typing-key", text=key, layout=layout)
                self.assertEqual((wrong["progressDone"], wrong["errors"]), (state["progressDone"], state["errors"]))
                layout = state["wantedLayout"]
                switches.append(layout)
            state = self.engine.call("typing-key", text=key, layout=layout)
        self.assertEqual(switches, ["EN", "RU", "EN"])

    def test_shell_variants_rotate_each_workflow_without_replacement(self):
        starters = {
            "GitBasics": {"log", "status", "switch", "branch", "clone", "pull"},
            "GitAdvanced": {"log", "stash", "reflog", "worktree", "switch"}
        }
        observed_commands = set()
        for mode, expected in starters.items():
            first = []
            size = len(expected)
            for _ in range(2 * size + 1):
                state = self.start(mode, seed=None)
                code = state["code"]
                self.assertEqual((code["syntax"], code["assisted"], len(code["rows"])), ("shell", False, 4))
                self.assertEqual(code["highlights"][0][0], {"start": 0, "end": 3, "kind": "keyword"})
                self.assertTrue(code["help"])
                first.append(shlex.split(code["rows"][0])[1])
                self.assertTrue(state["after"].endswith("\n"))
                for line in state["after"].splitlines():
                    command = shlex.split(line)
                    self.assertEqual(command[0], "git")
                    observed_commands.add(command[3] if command[1] == "-C" else command[1])
            self.assertEqual(set(first[:size]), expected)
            self.assertEqual(set(first[size:2 * size]), expected)
            self.assertNotEqual(first[size - 1], first[size])
            self.assertNotEqual(first[2 * size - 1], first[2 * size])
        self.assertTrue({"status", "diff", "add", "commit", "switch", "reflog", "stash", "worktree"} <= observed_commands)

    def test_git_requires_final_enter_and_can_replay_a_completed_attempt(self):
        records = {}
        for mode in ("GitBasics", "GitAdvanced", "BilingualDigits", "BilingualSymbols"):
            with self.subTest(mode=mode):
                terminal = mode.startswith("Git")
                state = self.start(mode, cycles=2, level=2)
                total = state["progressTotal"]
                while state["progressDone"] < total - 1:
                    previous = state
                    state = self.type_next(state)
                    if terminal:
                        enter = previous["after"][0] == "\n"
                        self.assertEqual(state["code"]["line"], previous["code"]["line"] + enter)
                        if enter:
                            self.assertEqual(state["code"]["rows"][:3], previous["code"]["rows"][1:])
                self.assertFalse(state["finished"])
                if terminal:
                    self.assertEqual((state["after"], state["key"]), ("\n", "Enter"))
                    self.assertFalse(self.engine.call("typing-key", text="git status\n", layout="EN")["finished"])
                end = self.type_next(state)
                self.assertEqual((end["finished"], end["progressDone"], end["errors"]), (True, total, 0))
                records[mode] = end["id"]
        self.engine.close()
        self.engine = self.open(layout="EN")
        history = {entry["launch"]["mode"]: entry for entry in self.engine.call("practice-history")}
        for mode, identifier in records.items():
            launch = history[mode]["launch"]
            self.assertEqual((launch["mode"], launch["level"], launch["cycles"]), (mode, 2, 2))
            self.assertEqual(self.engine.call("typing-history-result", sourceId=identifier)["state"]["mode"], mode)
            replay = self.engine.call("typing-start", **launch)
            self.assertFalse(replay["finished"])
            self.assertEqual((replay["progressDone"], replay["mode"]), (0, mode))


if __name__ == "__main__":
    unittest.main()
