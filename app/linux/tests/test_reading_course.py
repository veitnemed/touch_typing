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

    def test_four_cards_per_language_and_every_complete_passage_on_its_keyboard(self):
        self.assertEqual(len(self.cards), 8)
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
                    if tier in ("words", "longwords"):
                        self.assertRegex(body, r"^[а-яёa-z ]+$")
                    elif tier == "sentences":
                        self.assertRegex(body, r"^[А-ЯЁA-Z][а-яёА-ЯЁa-zA-Z ,.]+\.$")
                    else:
                        self.assertRegex(body, r"""[;:'"!?()-]""")
                    self.assertNotIn(body, bodies)
                    bodies.add(body)
            self.assertGreaterEqual(len(bodies), 10)

    def test_long_word_passages_are_lowercase_and_practice_finger_transitions(self):
        for language, alphabet in (("RU", r"^[а-яё ]+$"), ("EN", r"^[a-z ]+$")):
            card = next(card for card in self.cards if card["id"].endswith("-longwords")
                        and card["language"] == language)
            fingers = {cap[language.lower()]: cap["finger"] for row in self.library["keyboard"] for cap in row
                       if len(cap[language.lower()]) == 1}
            for index in range(card["roundCount"]):
                with self.subTest(language=language, round=index):
                    state = self.engine.call("typing-start", mode=card["id"], layout=language, round=index)
                    self.assertRegex(state["after"], alphabet)
                    words = state["after"].split()
                    long_words = {word for word in words if len(word) >= 10}
                    self.assertGreaterEqual(len(long_words), 15)
                    awkward_pairs = {first + second for word in long_words for first, second in zip(word, word[1:])
                                     if first != second and fingers[first] == fingers[second]}
                    self.assertGreaterEqual(len(awkward_pairs), 6)

    def test_whole_shelf_rotates_and_current_piece_has_its_own_credit(self):
        for card in self.cards:
            options = {"mode": card["id"], "layout": card["language"]}
            titles = [self.engine.call("typing-start", **options)["source"] for _ in range(card["roundCount"])]
            self.assertEqual(len(set(titles)), card["roundCount"])
            self.assertNotEqual(titles[-1], self.engine.call("typing-start", **options)["source"])
            for settings in ({"cycles": 2}, {"infinite": True}):
                with self.subTest(card=card["id"], settings=settings):
                    run = self.engine.call("typing-start", round=card["roundCount"] - 1,
                                           trueType=True, **settings, **options)
                    first = run["after"]
                    state = run
                    for char in first:
                        state = self.engine.call("typing-key", text=char, layout=card["language"])
                    if not settings.get("infinite"):
                        self.assertEqual(state["progressDone"], len(first))
                    self.assertFalse(state["finished"])
                    self.assertEqual(state["round"], 1)
                    self.assertNotEqual(run["source"], state["source"])
                    zero = self.engine.call("typing-start", round=0, **options)
                    self.assertEqual((state["source"], state["after"]), (zero["source"], zero["after"]))
