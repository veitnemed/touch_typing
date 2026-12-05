"""Exercise the reading shelf through the public typing protocol."""
import os
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine


class ReadingCourse(unittest.TestCase):
    def setUp(self):
        profile = self.enterContext(tempfile.TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": profile}))
        self.engine = Engine(verify=True)
        self.addCleanup(self.engine.close)
        self.library = self.engine.call("configure", platform="linux", layout="RU")
        self.cards = [card for card in self.library["typing"]["lessons"]
                      if card["id"].startswith("lesson:reading-")]

    def test_six_cards_and_every_complete_passage_on_its_keyboard(self):
        self.assertEqual(len(self.cards), 6)
        for card in self.cards:
            language = card["language"]
            tier = card["id"].split("-")[-1]
            self.assertEqual(card["group"], "words")
            keys = {cap[field] for row in self.library["keyboard"] for cap in row
                    for field in (language.lower(), language.lower() + "Shift")}
            bodies = set()
            for index in range(card["roundCount"]):
                with self.subTest(card=card["id"], index=index):
                    state = self.engine.call("typing-start", mode=card["id"], round=index, layout=language)
                    body = state["after"]
                    self.assertTrue(state["source"])
                    self.assertGreaterEqual(len(body), 600)
                    self.assertEqual(len(body), state["progressTotal"])
                    self.assertEqual(set(body) - keys - {" "}, set())
                    self.assertEqual(body, body.strip())
                    self.assertNotIn("  ", body)
                    if tier == "words":
                        self.assertRegex(body, r"^[а-яёa-z ]+$")
                    elif tier == "sentences":
                        self.assertRegex(body, r"^[А-ЯЁA-Z][а-яёА-ЯЁa-zA-Z ,.]+\.$")
                    else:
                        self.assertRegex(body, r"""[;:'"!?()-]""")
                    self.assertNotIn(body, bodies)
                    bodies.add(body)
            self.assertGreaterEqual(len(bodies), 10)

    def test_whole_shelf_rotates_and_current_piece_has_its_own_credit(self):
        for card in self.cards:
            options = {"mode": card["id"], "layout": card["language"]}
            titles = [self.engine.call("typing-start", **options)["source"] for _ in range(card["roundCount"])]
            self.assertEqual(len(set(titles)), card["roundCount"])
            self.assertNotEqual(titles[-1], self.engine.call("typing-start", **options)["source"])
            run = self.engine.call("typing-start", round=card["roundCount"] - 1, cycles=2,
                                   trueType=True, **options)
            first = run["after"]
            next_run = run
            for char in first:
                next_run = self.engine.call("typing-key", text=char, layout=card["language"])
            self.assertEqual(next_run["progressDone"], len(first))
            self.assertEqual(next_run["round"], 1)
            self.assertNotEqual(run["source"], next_run["source"])
            zero = self.engine.call("typing-start", round=0, **options)
            self.assertEqual((next_run["source"], next_run["after"]), (zero["source"], zero["after"]))
