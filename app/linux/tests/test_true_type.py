"""Public engine contract used by GTK and WPF for editable lessons."""
import os
from pathlib import Path
import xml.etree.ElementTree as ET
from contextlib import closing
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine


class TrueTypeTests(unittest.TestCase):
    def setUp(self):
        profile = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=profile))
        self.progress = Path(profile) / "TouchTypingStudio-QA" / "progress.xml"
        self.engine = self.open()

    def open(self, fresh=True):
        engine = self.enterContext(closing(Engine(verify=True)))
        engine.call("configure", layout="EN", platform="linux", freshAttempts=fresh)
        return engine

    def start(self, mode="lesson:stamina-en-25", **options):
        return self.engine.call("typing-start", mode=mode, seed=3, pauseOnError=True,
                                **{"trueType": True, "layout": "EN", **options})

    def key(self, text, layout="EN"):
        return self.engine.call("typing-key", text=text, layout=layout)

    def test_every_course_and_project_card_accepts_and_corrects_a_typo(self):
        library = self.engine.call("configure", platform="linux", layout="EN", freshAttempts=True)["typing"]
        for entry in library["lessons"] + library["projects"]:
            with self.subTest(mode=entry["id"]):
                layout = "RU" if entry.get("language") == "RU" else "EN"
                initial = self.start(entry["id"], layout=layout)
                first = initial["after"][0]
                ignored = self.key("!" if first != "!" else "#", layout)
                self.assertEqual((ignored["errors"], ignored["trueTypeInput"], ignored["progressDone"]), (0, "", 0))
                started = self.key("\b" if first == "⌫" else first, initial["wantedLayout"])
                target = started["after"]
                actual = "!" if target[0] != "!" else "#"
                typo = self.key(actual, layout)
                self.assertEqual((typo["trueType"], typo["trueTypeInput"], typo["after"], typo["errorPause"]),
                                 (True, actual, target[1:], None))
                restored = self.key("\b", layout)
                self.assertEqual(restored["after"], target)
                key = "\b" if target[0] == "⌫" else target[0]
                self.assertGreater(self.key(key, restored["wantedLayout"])["progressDone"], started["progressDone"])

    def test_limit_counts_from_oldest_mismatch_not_most_recent(self):
        opening = self.start()["after"]
        self.key(opening[0])
        text = opening[1:]
        self.assertFalse(self.key("paste")["waitingForInput"])
        first = self.key("!")
        self.assertEqual((first["trueTypeInput"], first["trueTypeTarget"], first["after"]), ("!", text[0], text[1:]))
        self.assertTrue(first["running"])
        self.assertIsNone(first["errorPause"])
        for ch in text[1:6]:
            state = self.key(ch)
            self.assertTrue(state["correct"])
        self.key("?")
        for ch in text[7:11]:
            state = self.key(ch)
        self.assertEqual(state["trueTypeInput"], "!" + text[1:6] + "?" + text[7:11])
        self.assertEqual(state["trueTypeTarget"], text[:11])
        self.assertEqual((state["trueTypeBlocked"], state["progressDone"], state["errors"]), (True, 1, 2))
        for ch in (text[11], "x", " "):
            blocked = self.key(ch)
            self.assertEqual((blocked["trueTypeInput"], blocked["after"], blocked["errors"]),
                             (state["trueTypeInput"], text[11:], 2))
        self.engine.call("typing-pause")
        self.assertEqual(self.key("\b")["trueTypeInput"], state["trueTypeInput"])
        self.engine.call("typing-resume")
        self.assertFalse(self.key("\b")["trueTypeBlocked"])
        self.assertTrue(self.key(text[10])["trueTypeBlocked"])
        for _ in range(11):
            state = self.key("\b")
        self.assertEqual((state["trueTypeInput"], state["after"], state["errors"]), ("", text, 2))
        self.assertEqual(self.key(text[0])["progressDone"], 2)
        self.assertEqual(self.key("\b")["progressDone"], 1)

    def test_wrong_final_character_requires_correction_and_history_replays_style(self):
        state = self.start()
        source = state["after"]
        for char in source[:-1]:
            state = self.key(char)
        end = self.key("!")
        self.assertEqual((end["after"], end["finished"], end["trueTypeBlocked"]), ("", False, True))
        self.assertFalse(self.key("x")["finished"])
        self.key("\b")
        final = self.key(source[-1])
        self.assertTrue(final["finished"])
        self.assertEqual((final["count"], final["errors"]), (len(source), 1))
        row, = self.engine.call("practice-history")
        self.assertTrue(row["launch"]["trueType"])
        replay = self.engine.call("typing-start", **row["launch"])
        self.assertEqual((replay["trueType"], replay["trueTypeInput"], replay["progressDone"]), (True, "", 0))

    def test_bilingual_draft_preserves_typed_glyphs_and_original_target(self):
        self.engine = self.open(fresh=False)
        state = self.start("Bilingual", layout="RU")
        opening = state["after"]
        current_layout = "RU" if ord(opening[0]) > 127 else "EN"
        state = self.key(opening[0], current_layout)
        source = state["after"]
        for char in ("z", "~"):
            state = self.key(char, "RU")
        self.assertEqual(state["trueTypeInput"], "z~")
        self.engine.call("typing-suspend")
        self.engine = self.open(fresh=False)
        resumed = self.engine.call("typing-continue", id=state["id"], layout="RU", pauseOnError=True)
        self.assertEqual((resumed["trueType"], resumed["trueTypeInput"], resumed["trueTypeTarget"]),
                         (True, "z~", source[:2]))
        self.assertEqual((resumed["after"], resumed["errors"], resumed["errorPause"]), (source[2:], 2, None))
        self.key("\b", "RU")
        self.key("\b", "RU")
        current_layout = "RU" if source[0].isalpha() and ord(source[0]) > 127 else "EN"
        self.assertEqual(self.key(source[0], current_layout)["progressDone"], 2)

    def test_text_only_practice_infinite_and_language_courses(self):
        for mode, layout in (("Digits", "EN"), ("TopRow", "RU"), ("WordsDigits", "RU"), ("Russian", "RU"),
                             ("lesson:stamina-ru-1", "RU"), ("Bilingual", "EN"), ("Project", "EN")):
            with self.subTest(mode=mode):
                state = self.start(mode, layout=layout, infinite=True)
                self.assertTrue(state["trueType"] and state["infinite"])
                expected = state["after"][0]
                wrong = "!" if expected != "!" else "#"
                self.assertEqual(self.key(wrong, layout)["trueTypeInput"], "")
                self.assertEqual(self.key("\b", layout)["after"], state["after"])

    def test_ordinary_training_counts_errors_and_exams_wait_for_correct_input(self):
        state = self.start(trueType=False)
        self.assertFalse(state["trueType"])
        self.assertIsNone(self.key("!")["errorPause"])
        self.key(state["after"][0])
        self.assertIsNotNone(self.key("!")["errorPause"])
        for mode in ("lesson:stamina-en-25", "exam:en-letters"):
            with self.subTest(mode=mode):
                state = self.start(mode, examMode=True)
                self.assertTrue(state["isExam"])
                self.assertFalse(state["trueType"])
                state = self.key("!" if state["after"][0] != "!" else "#")
                self.assertEqual((state["trueTypeInput"], state["progressDone"], state["errors"]), ("", 0, 0))
                state = self.key(state["after"][0])
                self.assertEqual((state["progressDone"], state["errors"]), (1, 0))
                state = self.key("!" if state["after"][0] != "!" else "#")
                self.assertEqual((state["trueTypeInput"], state["progressDone"], state["errors"]), ("", 1, 1))
                self.assertIsNone(state["errorPause"])

    def test_ending_with_pending_typos_records_each_missed_key_for_practice(self):
        library = self.engine.call("typing-save-set", title="Motor trace", content="abcd efgh " * 45)
        mode = library["typing"]["sets"][-1]["id"]
        self.start(mode)
        self.key("a")
        for char in "xcy":
            self.key(char)
        # Rewinding the entire suffix must not erase the second typo at position two.
        for _ in range(3):
            self.key("\b")
        self.engine.call("typing-stop")
        motor = ET.parse(self.progress).findall("./Motor/MotorSample")
        self.assertEqual({sample.findtext("Sequence"): int(sample.findtext("Errors")) for sample in motor if len(sample.findtext("Sequence")) == 1 and int(sample.findtext("Errors")) > 0}, {"b": 1, "d": 1})

    def test_tab_expansion_cannot_jump_over_the_limit(self):
        for prefix, expanded in (("abc", True), ("abcdefgh", False)):
            with self.subTest(prefix=prefix):
                text = (prefix + "\n    body\n") * 45
                library = self.engine.call("typing-save-set", title="Indentation " + prefix, content=text)
                mode = library["typing"]["sets"][-1]["id"]
                state = self.start(mode)
                self.assertTrue(state["after"].startswith(prefix + "\n    body"))
                self.key(prefix[0])
                self.key("!")
                for char in prefix[2:] + "\n":
                    self.key(char)
                state = self.key("\t")
                tail = "!" + prefix[2:] + "\n"
                self.assertEqual(state["trueTypeInput"], tail + ("    " if expanded else ""))
                self.assertEqual(state["after"][:4], "body" if expanded else "    ")
                self.assertEqual(state["errors"], 1)
