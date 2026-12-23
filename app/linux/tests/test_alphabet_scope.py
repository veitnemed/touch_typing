"""Distinguish complete drills from coverage across many natural passages."""
from contextlib import closing
import os
import re
from statistics import mean
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine


class AlphabetScope(unittest.TestCase):
    def test_drills_and_phrases(self):
        home = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=home))
        engine = self.enterContext(closing(Engine(verify=True)))
        engine.call("configure", platform="linux", freshAttempts=True)
        for layout, mode, first, letters in (
                ("RU", "Russian", 21, "абвгдеёжзийклмнопрстуфхцчшщъыьэюя"),
                ("EN", "English", 49, "abcdefghijklmnopqrstuvwxyz")):
            alphabet = set(letters)

            def text(name, level, seed, **options):
                return engine.call("typing-start", mode=name, layout=layout, level=level,
                                   seed=seed, **options)["after"].lower()

            for number in range(first, first + 4):
                name = f"lesson:stamina-{layout.lower()}-{number}"
                for seed in range(20):
                    self.assertFalse(alphabet.difference(text(name, 0, seed)), (name, seed))
                for index in range(5):
                    self.assertFalse(alphabet.difference(text(name, 0, 0, round=index)), (name, index))
            prior_length = {mode: 0, 'Bilingual': 0}
            for level in range(3):
                for seed in range(20):
                    self.assertFalse(alphabet.difference(text("Words" + layout, level, seed)))
                for name in (mode, "Bilingual"):
                    with self.subTest(layout=layout, mode=name, level=level):
                        # TrueType joins the same frozen fragments into a complete cycle.
                        samples = [text(name, level, seed, trueType=True) for seed in range(100)]
                        self.assertFalse(alphabet.difference("".join(samples)))
                        self.assertTrue(any(alphabet.difference(s) for s in samples))
                        self.assertEqual(len(set(samples)), len(samples))
                        self.assertNotRegex(" ".join(samples), r"[{}]| {2}| ,")
                        sentences = [part for sample in samples for part in re.split(r"(?<=[.!?]) +", sample)
                                     if not alphabet.isdisjoint(part)]
                        self.assertGreater(mean(map(len, sentences)), prior_length[name])
                        prior_length[name] = mean(map(len, sentences))
                        if name == "Bilingual":
                            self.assertGreater(len(set(sentences)), 26)
                        elif level == 2:
                            self.assertTrue(all(any(c.isdigit() for c in sample) for sample in samples))
