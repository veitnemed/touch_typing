"""Substitution pairs describe real text errors and survive a restart."""

import os
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine


class TypingConfusionTests(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root))
        self.engine = None
        self.addCleanup(lambda: self.engine.close())
        self.reopen()

    def reopen(self):
        if self.engine:
            self.engine.close()
        self.engine = Engine(verify=True)
        self.engine.call("configure", platform="linux", layout="EN")

    def key(self, text, layout="EN"):
        return self.engine.call("typing-key", text=text, layout=layout)

    def lesson(self, content, **settings):
        catalog = self.engine.call("typing-save-set", title="Проверка подмен", content=content)
        mode = catalog["typing"]["sets"][-1]["id"]
        return self.engine.call("typing-start", mode=mode, seed=6, layout="EN", **settings)

    def test_actual_substitutions_in_results_history_and_new_review(self):
        state = self.lesson("form from " * 40)
        self.assertEqual(state["after"][0], "f")
        for char in "form ":
            state = self.key(char)
        self.assertEqual(state["after"][0], "f")
        for _ in range(14):
            state = self.key("v")
        self.key("ф", "RU")  # Native layout mismatch, no comparable character.
        self.key("F")        # Same letter, differently shifted.
        self.engine.call("typing-suspend", layout="EN")
        self.reopen()
        state = self.engine.call("typing-continue", layout="EN")
        while not state["finished"]:
            state = self.key(state["after"][0])
        result = self.engine.call("typing-result", layout="EN")["state"]
        self.assertEqual(result["errors"], 16)
        self.assertEqual(result["confusions"], [{"expected": "f", "typed": "v", "layout": "EN", "count": 14}])
        source_id = result["attemptId"]
        historical = self.engine.call("typing-history-result", sourceId=source_id)["state"]
        self.assertEqual(historical["confusions"], result["confusions"])
        review = self.engine.call("typing-review-start", sourceId=source_id, layout="EN")
        letters = []
        while not review["finished"]:
            symbol = review["after"][0]
            letters.append(symbol)
            review = self.key(symbol)
        text = "".join(letters).lower()
        self.assertIn("f", text)
        self.assertIn("v", text)
        self.assertGreaterEqual(len(set(text.split())), 5)

    def test_true_type_does_not_infer_substitution_inside_pending_suffix(self):
        self.lesson("form from " * 40, trueType=True)
        self.key("f")
        self.key("p")  # intended o, then the suffix is unresolved
        self.key("z")
        self.engine.call("typing-stop", layout="EN")
        result = self.engine.call("typing-result", layout="EN")["state"]
        self.assertEqual(result["errors"], 2)
        self.assertEqual(result["confusions"], [{"expected": "o", "typed": "p", "layout": "EN", "count": 1}])


if __name__ == "__main__":
    unittest.main()
