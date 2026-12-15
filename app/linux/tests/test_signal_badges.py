"""Contract for the shared, renderer-safe Live mission marks."""
import json
import math
from pathlib import Path
import re
import unittest


BADGES = Path(__file__).resolve().parents[1] / "engine" / "live-badges.json"
TOKEN = re.compile(r"[MLCZ]|[-+]?(?:\d*\.\d+|\d+\.?\d*)(?:[eE][-+]?\d+)?")


class SignalBadgesTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.badges = json.loads(BADGES.read_text(encoding="utf-8"))

    def test_complete_and_distinct(self):
        expected = {f"field-{group}-{i:02}" for group in
                    ("basics", "terminal", "chrome", "ubuntu", "windows", "workday", "circle")
                    for i in range(1, 11)}
        expected |= {f"field-code-{i:02}" for i in range(2, 11)}
        expected |= {f"field-night-{i:02}" for i in range(1, 6)}
        expected |= {"night-express", "selection-tabs", "run-cells", "definitions",
                     "comments", "diagnostics", "quick-open"}
        self.assertEqual(expected, set(self.badges))
        self.assertEqual(len(expected), len(set(self.badges.values())))

    def test_paths_fit_both_renderers(self):
        for name, path in self.badges.items():
            with self.subTest(name=name):
                tokens = TOKEN.findall(path)
                self.assertEqual(re.sub(r"[\s,]+", "", path), "".join(tokens))
                self.assertLess(len(path), 4096)
                self.assertEqual("M", tokens[0])
                index = 0
                while index < len(tokens):
                    command = tokens[index]
                    self.assertIn(command, ("M", "L", "C", "Z"))
                    count = {"M": 2, "L": 2, "C": 6, "Z": 0}[command]
                    values = tokens[index + 1:index + 1 + count]
                    self.assertEqual(count, len(values))
                    for value in values:
                        number = float(value)
                        self.assertTrue(math.isfinite(number) and 1 <= number <= 23)
                    index += count + 1


if __name__ == "__main__":
    unittest.main()
