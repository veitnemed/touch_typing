"""Accuracy records actual exercise input by physical cap and layout."""
from contextlib import closing
import os
from tempfile import TemporaryDirectory
import time
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


class TypingKeyAccuracy(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root))
        self.engine = self.open()

    def open(self):
        engine = self.enterContext(closing(Engine(verify=True)))
        engine.call("configure", platform="linux", layout="EN", freshAttempts=True)
        return engine

    def custom(self, passage, **options):
        library = self.engine.call("typing-save-set", title="Точность клавиш", content=passage)
        return self.engine.call("typing-start", mode=library["typing"]["sets"][-1]["id"], seed=1, **options)

    def key(self, text, layout="EN", engine=None, **key_info):
        return (engine or self.engine).call("typing-key", text=text, layout=layout, **key_info)

    def accuracy(self, layout="EN", engine=None, **options):
        return (engine or self.engine).call("typing-key-accuracy", layout=layout, **options)

    def test_same_cap_separate_layouts_and_case_with_incomplete_attempt(self):
        self.assertEqual(self.accuracy(), {})
        self.assertEqual(self.accuracy("RU"), {})
        start = self.custom("aAфФ aAфФ " * 45)
        self.assertTrue(start["after"].startswith("aAфФ "))
        self.key("a")
        self.key("z")
        self.key("A")
        self.engine.call("typing-pause")
        self.key("ф", "RU")  # a key while the modal is open
        self.engine.call("typing-resume")
        self.key("a", "RU")
        self.key("ф", "RU")
        self.key("Ф", "RU")
        self.key(" ", "RU")
        self.engine.call("typing-suspend")
        fresh = self.open()
        self.assertEqual(self.accuracy(engine=fresh), {"A": {"correct": 2, "attempts": 3}})
        self.assertEqual(self.accuracy("RU", engine=fresh), {
            "A": {"correct": 2, "attempts": 3}, "Space": {"correct": 1, "attempts": 1},
        })
        for layout in ("EN", "RU"):
            self.assertEqual(self.accuracy(layout, fresh, layer="base")["A"]["attempts"], 2 if layout == "RU" else 1)
            self.assertEqual(self.accuracy(layout, fresh, layer="symbols")["A"], {
                "correct": 1, "attempts": 1 if layout == "RU" else 2, "legacyCorrect": 0, "legacyAttempts": 0,
            })
        self.assertNotIn("Space", self.accuracy("RU", fresh, layer="symbols"))

    def test_digits_and_shifted_symbols_use_distinct_maps(self):
        self.custom("1!2@ " * 80)
        self.key("1")
        self.key("2")  # The missed key is !, even though 2 was pressed.
        self.key("!")
        self.key("2")
        self.key("@")
        self.assertEqual(self.accuracy(layer="base")["1"]["attempts"], 1)
        self.assertEqual(self.accuracy(layer="symbols")["1"], {
            "correct": 1, "attempts": 2, "legacyCorrect": 0, "legacyAttempts": 0,
        })
        self.assertEqual(self.accuracy(layer="symbols")["2"]["attempts"], 1)
        self.assertEqual(self.accuracy("RU", layer="symbols"), {})
        with self.assertRaises(EngineError):
            self.accuracy(layer="bogus")

    def selected(self, keys, **options):
        return self.engine.call("typing-key-review-start", keys=keys, **{
            "layout": "EN", "layer": "base", "wordsOnly": False, **options,
        })

    def finish_selection(self, state):
        passage = []
        while not state["finished"]:
            char = state["after"][0]
            next_state = self.key(char, state["wantedLayout"])
            self.assertEqual(next_state["progressDone"], state["progressDone"] + 1)
            passage.append(char)
            state = next_state
        return "".join(passage), self.engine.call("typing-result")["state"]

    def test_custom_revision_restarts_and_saves_exactly_once(self):
        state = self.selected(["A", "O", "A"], layout="RU", layer="base", wordsOnly=True)
        source_id = state["attemptId"]
        self.assertEqual((state["reviewStage"], state["wantedLayout"], state["progressDone"]), (1, "RU", 0))
        state = self.key(state["after"][0], "RU")
        self.assertEqual(state["progressDone"], 1)
        self.engine.call("typing-suspend")
        state = self.engine.call("typing-review-start", sourceId=source_id, layout="RU")
        self.assertEqual((state["attemptId"], state["progressDone"]), (source_id, 0))
        passage, result = self.finish_selection(state)
        self.assertTrue(all(c in "абвгдеёжзийклмнопрстуфхцчшщъыьэюя " for c in passage))
        self.assertGreaterEqual(passage.count("ф"), 4)
        self.assertGreaterEqual(passage.count("щ"), 4)
        self.assertTrue(result["nextReviewId"])
        self.assertEqual(self.engine.call("typing-result")["state"]["attemptId"], result["attemptId"])
        scores = self.engine.call("library")["typingHistory"]
        self.assertEqual(sum(row["sourceId"] == "review/" + source_id for row in scores), 1)

    def test_selected_letter_stays_in_focus_after_a_miss_on_a_context_letter(self):
        state = self.selected(["Z"], wordsOnly=True)
        missed = False
        while not state["finished"]:
            char = state["after"][0]
            if not missed and char not in "z ":
                self.key("z")
                missed = True
            state = self.key(char)
        self.assertTrue(missed)
        for stage in (2, 3):
            next_id = self.engine.call("typing-result")["state"]["nextReviewId"]
            state = self.engine.call("typing-review-start", sourceId=next_id, layout="EN")
            self.assertEqual(state["reviewStage"], stage)
            text, _ = self.finish_selection(state)
            self.assertGreaterEqual(text.count("z"), 5, text)

    def test_selected_letters_survive_all_rounds_and_outnumber_context(self):
        for layout, keys, targets in (("EN", "VGI", "vgi"), ("RU", "OWZ", "щця")):
            state = self.selected(list(keys), layout=layout, wordsOnly=True)
            length = state["progressTotal"]
            self.assertTrue(300 <= length <= 400)
            passages = set()
            for stage in (1, 2, 3):
                self.assertEqual(state["reviewStage"], stage)
                text, result = self.finish_selection(state)
                self.assertEqual(len(text), length)
                letters = text.replace(" ", "")
                self.assertTrue(letters.isalpha() and letters.islower())
                self.assertGreater(sum(letters.count(t) for t in targets), len(letters) / 2)
                for t in targets:
                    self.assertGreater(letters.count(t), 5)
                passages.add(text)
                if stage < 3:
                    state = self.engine.call("typing-review-start", sourceId=result["nextReviewId"], layout=layout)
            self.assertEqual(len(passages), 3)

    def test_new_context_for_control(self):
        import re
        for lang, key in [("RU", "6"), ("EN", ";")]:
            state = self.selected([key], layout=lang, layer="symbols")
            rehearsed = set()
            for stage in (1, 2, 3):
                self.assertEqual(state["reviewStage"], stage)
                passage, result = self.finish_selection(state)
                times = set(re.findall(r"\d\d:\d\d", passage))
                self.assertGreaterEqual(len(times), 4, passage)
                self.assertNotIn(" :", passage)
                if stage == 3:
                    self.assertTrue(times.isdisjoint(rehearsed))
                else:
                    rehearsed.update(times)
                    state = self.engine.call("typing-review-start", sourceId=result["nextReviewId"], layout=lang)

    def test_hyphen_stays_inside_words(self):
        for layout in ("RU", "EN"):
            state = self.selected(["-"], layout=layout)
            for stage in (1, 2, 3):
                passage, result = self.finish_selection(state)
                self.assertRegex(passage, r"\w-\w")
                self.assertNotIn(" - ", passage)
                if stage < 3:
                    state = self.engine.call("typing-review-start", sourceId=result["nextReviewId"], layout=layout)

    def test_exact_selected_symbol(self):
        for lang, key, layer, target in [("EN", "A", "symbols", "A"), ("RU", "A", "symbols", "Ф"),
                                         ("EN", ";", "symbols", ":"), ("RU", "6", "symbols", ":"),
                                         ("EN", ".", "base", "."), ("RU", "/", "base", ".")]:
            with self.subTest(lang=lang, target=target):
                if layer == "symbols":
                    with self.assertRaises(EngineError):
                        self.selected([key], layout=lang, layer=layer, wordsOnly=True)
                passage, _ = self.finish_selection(self.selected([key], layout=lang, layer=layer))
                self.assertGreaterEqual(passage.count(target), 4)

    def test_custom_target_layers_and_invalid_selection_keep_the_live_attempt(self):
        state = self.selected(["1", "3", "A"], layout="RU", layer="symbols")
        for keys, options in [([], {}), (["A", 1], {}), (["LCtrl"], {}), (["NumPad1"], {}),
                              (["1"], {"wordsOnly": True}), (["A"], {"layout": "DE"}),
                              (["A"], {"layer": "bad"}), (["A"] * 65, {})]:
            with self.subTest(keys=keys, options=options), self.assertRaises(EngineError):
                self.selected(keys, **options)
        self.assertEqual(self.engine.call("typing-state")["attemptId"], state["attemptId"])
        passage, _ = self.finish_selection(state)
        self.assertTrue({"!", "№", "Ф"}.issubset(passage))
        self.assertFalse(any(c in passage for c in "13"))

    def test_true_type_and_backspace_do_not_move_counts_to_wrong_key(self):
        self.custom("abc " * 100, trueType=True)
        self.key("a")
        self.key("z")  # expected b
        pending = self.key("c")
        self.assertEqual(pending["trueTypeInput"], "zc")
        self.key("\b")
        self.key("\b")
        self.key("b")
        self.key("c")
        self.assertEqual(self.accuracy(), {
            "A": {"correct": 1, "attempts": 1},
            "B": {"correct": 1, "attempts": 2},
            "C": {"correct": 2, "attempts": 2},
        })

    def test_punctuation_maps_to_layout_specific_physical_positions(self):
        self.custom(":; :; " * 70)
        self.key(":", "EN")
        self.key(";", "RU")
        self.key(" ", "RU")
        self.key(":", "RU")
        self.assertEqual(self.accuracy(), {";": {"correct": 1, "attempts": 1}})
        self.assertEqual(self.accuracy("RU"), {
            "4": {"correct": 1, "attempts": 1}, "6": {"correct": 1, "attempts": 1},
            "Space": {"correct": 1, "attempts": 1},
        })

    def test_digit_modes_use_the_target_layout_for_shared_keys(self):
        start = self.engine.call("typing-start", mode="Digits", seed=5, layout="RU")
        self.assertTrue(start["typedActions"])
        digit = start["after"][0]
        self.key("!")
        second = self.key(digit)["after"][0]
        self.key("!")
        scores = self.accuracy("RU")
        self.assertEqual(scores[digit]["correct"], 1)
        self.assertEqual(scores[second]["attempts"] - scores[second]["correct"], 1)
        self.assertEqual(sum(row["attempts"] for row in scores.values()), 2)
        self.assertEqual(self.accuracy(), {})

    def test_correct_pad_strikes_use_the_reported_key_without_moving_mistakes(self):
        self.custom("88888 " * 70)
        self.key("8", physicalKey="NumPad8")
        self.key("9", physicalKey="NumPad9")
        self.assertEqual(self.accuracy(layer="base", byTarget=True),
                         {"8": {"correct": 1, "attempts": 2, "legacyCorrect": 0, "legacyAttempts": 0}})
        sample = self.accuracy(layer="base", byTarget=True, focus=True)["8"]
        self.assertEqual((sample["recentSessions"], sample["recentAttempts"], sample["recentMisses"]), (1, 2, 1))
        self.key("8", physicalKey="8")
        self.key("8", physicalKey="NumPad9")  # contradictory hardware detail is ignored
        self.key("8")  # compatibility with clients that only send the symbol
        self.assertEqual(self.accuracy(), {
            "8": {"correct": 3, "attempts": 4}, "NumPad8": {"correct": 1, "attempts": 1},
        })

        mixed = self.engine.call("typing-start", mode="Digits", seed=5, layout="RU")
        digit = mixed["after"][0]
        self.key(digit, "RU", physicalKey="NumPad" + digit)
        self.assertEqual(self.accuracy("RU"), {"NumPad" + digit: {"correct": 1, "attempts": 1}})

    def test_parallel_windows_merge_only_new_presses_and_flush_on_eof(self):
        first = self.engine
        self.custom("a" * 400)
        self.key("a")
        second = self.open()
        library = second.call("library")
        mode = library["typing"]["sets"][-1]["id"]
        second.call("typing-start", mode=mode, seed=2)
        self.key("a", engine=second)
        self.key("w", engine=second)
        second.call("typing-stop")
        first.close()
        reopened = self.open()
        self.assertEqual(self.accuracy(engine=reopened), {"A": {"correct": 2, "attempts": 3}})
        reopened.call("typing-start", mode=mode, seed=3)
        self.key("a", engine=reopened)
        reopened.call("typing-start", mode=mode, seed=4)
        self.assertEqual(self.accuracy(engine=reopened), {"A": {"correct": 3, "attempts": 4}})

    def test_exam_uses_exercise_scoring_and_excludes_blocked_events(self):
        start = self.engine.call("typing-start", mode="exam:en-letters", seed=2, layout="EN")
        first = start["after"][0]
        self.key("!")
        self.assertEqual(self.accuracy(), {})
        next_state = self.key(first)
        second = next_state["after"][0]
        self.key("!")
        self.key("!")  # same-position retries are ignored by timed exams
        self.key("\b")
        self.key("multiple")
        self.key(second)
        counts = self.accuracy()
        self.assertEqual(sum(row["attempts"] for row in counts.values()), 3)
        self.assertEqual(sum(row["correct"] for row in counts.values()), 2)
        self.assertEqual(counts[second.upper()]["attempts"] - counts[second.upper()]["correct"], 1)

    def test_error_review_counts_the_target_key_once_per_typing_event(self):
        start = self.custom("a" * 400)
        state = self.key("a")
        for _ in range(12):
            self.key("q")
        while not state["finished"]:
            state = self.key(state["after"][0])
        self.engine.call("typing-stop")
        baseline = self.accuracy()
        review = self.engine.call("typing-review-start", sourceId=start["id"], layout="EN")
        self.assertEqual(review["expectedKind"], "text")
        review = self.key(review["after"][0])
        baseline = self.accuracy()
        cap = review["key"]
        expected = review["after"][0]
        missed = self.key("!" if expected != "!" else "@")
        self.assertIsNotNone(missed["errorPause"])
        self.assertEqual(missed["inputOutcome"]["kind"], "miss")
        self.assertEqual(missed["inputOutcome"]["expectedKey"], cap)
        self.assertTrue(missed["inputOutcome"]["errorPauseStarted"])
        self.assertEqual(self.key(expected)["inputOutcome"]["kind"], "skip")
        time.sleep((missed["errorPause"]["remainingMs"] + 30) / 1000)
        self.engine.call("typing-recovery-resume")
        accepted = self.key(expected)
        self.assertEqual(accepted["progressDone"], 2)
        self.assertEqual(accepted["inputOutcome"]["kind"], "correct")
        self.engine.call("typing-suspend")
        previous = baseline.get(cap, {"correct": 0, "attempts": 0})
        self.assertEqual(self.accuracy()[cap], {"correct": previous["correct"] + 1,
                                                "attempts": previous["attempts"] + 2})

    def test_code_ignores_automatically_inserted_closer_and_indent(self):
        state = self.engine.call("typing-start", mode="CodeAssist", level=0, seed=0, layout="EN")
        first = state["code"]["rows"][0]
        self.assertTrue(first.startswith("def "))
        close = first.rindex(")")
        for character in first[:close]:
            state = self.key(character)
        self.assertTrue(state["code"]["rightExit"])
        before = self.accuracy()
        self.engine.call("typing-code-edit", key="Right", layout="EN")
        self.assertEqual(self.accuracy(), before)
        for character in first[close + 1:] + "\n":
            state = self.key(character)
        self.assertGreater(state["code"]["indent"], 0)
        after = self.accuracy()
        self.assertEqual(after.get("Space"), before.get("Space"))
        self.assertEqual(after["Enter"], {"correct": 1, "attempts": 1})


if __name__ == "__main__":
    unittest.main()
