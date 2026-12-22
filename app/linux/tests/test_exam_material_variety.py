"""Main timed exams should vary their language while covering the advertised skills."""
import os
import re
from statistics import mean
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine
from test_registered_keyboard import SETUP


def word_trigrams(text):
    words = re.findall(r"[^\W\d_]+", text.lower())
    return set(zip(words, words[1:], words[2:]))


class ExamMaterialVariety(unittest.TestCase):
    def setUp(self):
        directory = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": directory}))
        self.engine = Engine(verify=True)
        self.addCleanup(self.engine.close)
        forward, backward = SETUP["linux"]
        self.library = self.engine.call("configure", platform="linux", layout="EN",
                                        forward=forward, backward=backward)

    def sample(self, language, kind, seed):
        return self.engine.call("typing-start", mode=f"exam:{language.lower()}-{kind}",
                                layout=language, seed=seed)["after"]

    def test_adjacent_variants_have_different_wording_even_without_the_numbers(self):
        for language in ("RU", "EN"):
            for kind, maximum_average in (("words", .17), ("punctuation", .23),
                                          ("numbers", .17), ("symbols", .23)):
                with self.subTest(language=language, kind=kind):
                    variants = [word_trigrams(self.sample(language, kind, seed)) for seed in range(1, 81)]
                    overlaps = [len(current & previous) / len(current)
                                for previous, current in zip(variants, variants[1:])]
                    self.assertLess(mean(overlaps), maximum_average)

    def test_varied_notes_keep_their_level_constraints_on_each_layout(self):
        for language in ("RU", "EN"):
            layout = language.lower()
            supported = {cap[key] for row in self.library["keyboard"] for cap in row
                         for key in (layout, layout + "Shift") if len(cap[key]) == 1} | {" "}
            for kind, minimum in (("words", 600), ("punctuation", 400), ("numbers", 450), ("symbols", 500)):
                for seed in range(1, 49):
                    with self.subTest(language=language, kind=kind, seed=seed):
                        text = self.sample(language, kind, seed)
                        self.assertGreaterEqual(len(text), minimum)
                        self.assertLess(len(text), minimum + 150)
                        self.assertLessEqual(set(text), supported)
                        self.assertNotRegex(text, r"\{[a-zA-Z]+\}")
                        if kind == "words":
                            self.assertTrue(all(c.isalpha() or c == " " for c in text))
                            self.assertGreaterEqual(sum(c.isupper() for c in text), 5)
                        elif kind == "punctuation":
                            self.assertNotRegex(text, r"\d")
                            self.assertTrue({'"', '?', '.', ','} <= set(text))
                            if language == "EN":
                                self.assertIn("'", text)
                        elif kind == "numbers":
                            date_sep = r"\." if language == "RU" else "/"
                            amount = r"\d+,\d{2} руб\." if language == "RU" else r"\d+\.\d{2} dollars\b"
                            self.assertRegex(text, rf"\b\d{{2}}{date_sep}\d{{2}}\b")
                            self.assertRegex(text, r"\b\d{2}:\d{2}\b")
                            self.assertRegex(text, r"\b\d+-\d+\b")
                            self.assertRegex(text, amount)
                        else:
                            self.assertIn("№" if language == "RU" else "#", text)
                            self.assertGreaterEqual(len(set(text) & set("%+*-=/()[]{}<>_&@")), 6)
                            self.assertRegex(text, r"\d+%")
                            self.assertRegex(text, r"\d+\s*[-+*/]\s*\d+")
                            self.assertRegex(text, r"[^\W\d_]+_\d+")
                            if language == "EN":
                                self.assertRegex(text, r"\w+@example\.test\b")
                                self.assertRegex(text, r"\[[^\]\n]+\]")


if __name__ == "__main__":
    unittest.main()
