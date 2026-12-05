"""Install an offline supplementary dictionary through the engine used by both clients."""

import json
import os
import tempfile
import time
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path
from unittest.mock import patch

from platform_linux import Engine, EngineError


class TypingDictionariesIntegration(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(tempfile.TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": root}))
        self.profile = Path(root, "TouchTypingStudio-QA", "progress.xml")
        self.engine = self.open_engine()

    def open_engine(self):
        client = Engine(verify=True)
        self.addCleanup(client.close)
        return client

    @staticmethod
    def counts(result):
        return {row["layout"]: row["customWords"] for row in result["dictionaries"]}

    def test_default_import_replace_and_remove_are_per_layout(self):
        status = self.engine.call("typing-dictionaries")
        self.assertEqual((status["minWords"], status["maxWords"], status["maxBytes"]), (5, 1200, 131072))
        self.assertEqual((status["minWordLength"], status["maxWordLength"]), (2, 24))
        self.assertEqual(self.counts(status), {"RU": 0, "EN": 0})
        self.assertFalse(self.profile.exists())

        ru = self.engine.call("typing-dictionary-install", layout="RU",
                              content="\ufeffЁЛКА\r\nёлка\tкино гора утро река е\u0308ж")
        self.assertEqual(self.counts(ru), {"RU": 6, "EN": 0})
        observer = self.open_engine()
        en = observer.call("typing-dictionary-install", layout="EN", content="echo delta hotel ocean moon stone")
        self.assertEqual(self.counts(en), {"RU": 6, "EN": 6})
        self.assertEqual(self.counts(self.engine.call("typing-dictionaries")), {"RU": 6, "EN": 6})
        replaced = self.engine.call("typing-dictionary-install", layout="EN", content="amber fern ruby wave sun")
        self.assertEqual(self.counts(replaced), {"RU": 6, "EN": 5})
        profile = ET.parse(self.profile)
        self.assertIn("ёж", profile.findtext("TypingDictionaryRussian").splitlines())
        self.assertEqual(profile.findtext("TypingDictionaryEnglish").splitlines(), ["amber", "fern", "ruby", "sun", "wave"])

        removed = observer.call("typing-dictionary-remove", layout="RU")
        self.assertEqual(self.counts(removed), {"RU": 0, "EN": 5})
        restarted = self.open_engine()
        self.assertEqual(self.counts(restarted.call("typing-dictionaries")), {"RU": 0, "EN": 5})
        self.assertEqual(self.counts(restarted.call("typing-dictionary-remove", layout="RU")), {"RU": 0, "EN": 5})

    def test_rejected_import_keeps_the_current_component(self):
        self.engine.call("typing-dictionary-install", layout="EN", content="echo delta hotel ocean moon")
        original = self.profile.read_bytes()
        too_many = " ".join("word" + chr(97 + i // 676) + chr(97 + i // 26 % 26) + chr(97 + i % 26)
                            for i in range(1201))
        for layout, content, error in (
            ("DE", "echo delta hotel ocean moon", "RU или EN"),
            ("EN", "echo Echo hotel ocean moon", "хотя бы 5"),
            ("EN", "echo delta hotel ocean луна", "раскладки"),
            ("RU", "луна гора река ёлка луг9", "раскладки"),
            ("EN", "x" * 25 + " echo delta hotel ocean moon", "2–24"),
            ("EN", too_many, "1200"),
            ("RU", "я" * 65537, "128 КБ"),
        ):
            with self.subTest(layout=layout, error=error):
                with self.assertRaisesRegex(EngineError, error):
                    self.engine.call("typing-dictionary-install", layout=layout, content=content)
                self.assertEqual(self.profile.read_bytes(), original)

    def test_invalid_saved_component_leaves_other_layout_available(self):
        self.engine.call("typing-dictionary-install", layout="EN", content="echo delta hotel ocean moon")
        profile = ET.parse(self.profile)
        ET.SubElement(profile.getroot(), "TypingDictionaryRussian").text = "broken layout"
        profile.write(self.profile, encoding="utf-8", xml_declaration=True)
        self.assertEqual(self.counts(self.engine.call("typing-dictionaries")), {"RU": 0, "EN": 5})
        self.assertEqual(self.counts(self.engine.call("typing-dictionary-remove", layout="RU")), {"RU": 0, "EN": 5})

    def test_installed_words_train_a_rare_pair_and_generated_draft_survives_removal(self):
        words = "qibla qigong qindar qintar qiviut".split()
        self.engine.call("typing-dictionary-install", layout="EN", content="\n".join(words))
        warmup = "a" * 360 + " "
        catalog = self.engine.call("typing-save-set", title="Rare transition", content=warmup + "abqi " * 4)
        mode = catalog["typing"]["sets"][-1]["id"]
        state = self.engine.call("typing-start", mode=mode, layout="EN", seed=5)
        while not state["finished"]:
            char = state["after"][0]
            if state["progressDone"] >= len(warmup):
                time.sleep(.7 if char == "i" else .065)
            state = self.engine.call("typing-key", text=char, layout="EN")
        result = self.engine.call("typing-result", layout="EN")["state"]
        self.assertEqual(result["errors"], 0)
        self.assertIn("qi", {row["pair"] for row in result["slowPairs"]})

        source = result["attemptId"]
        review = self.engine.call("typing-review-start", sourceId=source, layout="EN")
        path = f"./TypingReviews/TypingReviewTicket[SourceId='{source}']/Plan"
        plan = ET.parse(self.profile).findtext(path)
        units = json.loads(plan)["units"]
        passage = "".join(unit["value"] for unit in units)
        self.assertTrue(set(words).intersection(passage.split()), passage)
        self.engine.call("typing-dictionary-remove", layout="EN")
        reopened = self.open_engine().call("typing-review-start", sourceId=source, layout="EN")
        self.assertEqual((reopened["after"], reopened["progressTotal"]), (review["after"], review["progressTotal"]))
        self.assertEqual(ET.parse(self.profile).findtext(path), plan)


if __name__ == "__main__":
    unittest.main()
