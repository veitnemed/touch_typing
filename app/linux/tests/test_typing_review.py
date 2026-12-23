"""Real shared-engine requests used by both native clients; not a GUI/keyboard test."""
from collections import Counter
import json
import os
from pathlib import Path
import tempfile
import time
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET

from platform_linux import Engine, EngineError


class TypingReviewProtocol(unittest.TestCase):
    def setUp(self):
        remote = tempfile.TemporaryDirectory()
        self.addCleanup(remote.cleanup)
        self.root = Path(remote.name)
        env = patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": str(self.root)})
        env.start()
        self.addCleanup(env.stop)
        self.eng = Engine(verify=True)
        self.eng.call("configure", layout="EN", platform="linux")
        self.addCleanup(lambda: self.eng.close())

    def result(self):
        return self.eng.call("typing-result", layout="EN")["state"]

    def start_review(self, id):
        return self.eng.call("typing-review-start", sourceId=id, layout="EN")

    def xml(self):
        return ET.parse(self.root / "TouchTypingStudio-QA" / "progress.xml")

    def ticket(self, id):
        return next(x for x in self.xml().findall("./TypingReviews/TypingReviewTicket") if x.findtext("SourceId") == id)

    def reopen(self):
        self.eng.close()
        self.eng = Engine(verify=True)
        return self.eng.call("configure", layout="EN", platform="linux")

    def main(self, first, second=None, errors=None, chars=400):
        # Fixed authored blocks in a real custom set, as made in the parameter panel.
        # Use the ordinary source protocol; no fake finish or injection of a result row.
        original = self.eng.call("typing-save-set", title="Один исходный результат",
                                 content=first * chars + (("\n\n" + second * 500) if second else ""))
        mode = original["typing"]["sets"][-1]["id"]
        state = self.eng.call("typing-start", mode=mode, seed=1, cycles=2 if second else 1)
        if second:
            self.assertEqual(state["cycleLengths"], [chars, 500])
        schedule = dict(errors or {})
        while not state["finished"]:
            at = state["progressDone"]
            for _ in range(schedule.pop(at, 0)):
                wrong = "x" if state["after"][0] != "x" else "q"
                state = self.eng.call("typing-key", text=wrong)
                self.assertEqual(at, state["progressDone"])
            state = self.eng.call("typing-key", text=state["after"][0])
        self.assertFalse(schedule)
        self.eng.call("typing-stop")
        return self.result()

    def physical(self, keys):
        for key in keys:
            self.eng.call("typing-physical", key=key, pressed=True)
        for key in reversed(keys):
            state = self.eng.call("typing-physical", key=key, pressed=False)
        return state

    def review_step(self, state, engine=None):
        engine = engine or self.eng
        if state.get("errorPause"):
            remaining = state["errorPause"]["remainingMs"]
            if remaining:
                time.sleep((remaining + 40) / 1000)
            state = engine.call("typing-state", layout=state["wantedLayout"])
            self.assertEqual(state["errorPause"]["remainingMs"], 0)
            state = engine.call("typing-recovery-resume", layout=state["wantedLayout"])
        if state["expectedKind"] == "command":
            return self.physical(state["expectedKeys"])
        return engine.call("typing-key", text=state["after"][0], layout=state["wantedLayout"])

    @staticmethod
    def words(plan, layout=None):
        start = 0
        words = []
        for end in plan["groupEnds"]:
            group = plan["units"][start:end]
            start = end
            word = "".join(a["value"] for a in group).strip()
            if (layout is None or group[0]["layout"] == layout) and word.isalpha():
                words.append(word)
        return words

    def test_weighted_scope_all_cycles_exact_counts_restart_and_single_result(self):
        # 1st cycle: ж 20 misses. 2nd: 7 ten and % six misses (full mistakes, not only last fragment).
        original = self.eng.call("typing-save-set", title="ж, 7, %: два цикла",
                                 content="ж" * 400 + "\n\n" + "7%" * 250)
        state = self.eng.call("typing-start", mode=original["typing"]["sets"][-1]["id"], seed=1, cycles=2)
        self.assertEqual(state["cycleLengths"], [400, 500])
        hits = {1: ("ж", 20), 400: ("7", 10), 401: ("%", 6)}
        while not state["finished"]:
            expected = state["after"][0]
            if state["progressDone"] in hits:
                char, n = hits.pop(state["progressDone"])
                self.assertEqual(char, expected)
                for _ in range(n):
                    self.eng.call("typing-key", text="!")
            state = self.eng.call("typing-key", text=expected)
        source = self.result()
        self.assertTrue(source["reviewAvailable"])
        self.assertEqual(source["errors"], 36)
        id = source["attemptId"]
        self.assertEqual(self.result()["attemptId"], id)
        self.assertTrue(self.eng.call("typing-history-result", sourceId=id)["state"]["reviewAvailable"])
        self.assertEqual(self.eng.call("library")["typing"]["reviewDrafts"], [])
        start = self.start_review(id)
        self.assertTrue(start["isReview"])
        self.assertFalse(start["reviewAvailable"])
        self.assertLessEqual(150, start["progressTotal"])
        self.assertLessEqual(start["progressTotal"], 200)
        frozen = self.ticket(id).findtext("Plan")
        plan = json.loads(frozen)
        units = plan["units"]
        frequencies = Counter(a["value"] for a in units)
        self.assertTrue({"ж", "7", "%", " "}.issubset(frequencies))
        self.assertGreaterEqual(len({word for word in self.words(plan, "RU") if "ж" in word}), 5)
        self.assertEqual(self.start_review(id)["progressDone"], 0)  # double activation
        boundary = next(i for i, unit in enumerate(units) if unit["value"] == " ")
        state = start
        for _ in range(boundary):
            state = self.review_step(state)
        self.assertEqual(state["after"][0], " ")
        rejected = self.eng.call("typing-key", text=units[boundary + 1]["value"])
        self.assertEqual((rejected["progressDone"], rejected["errors"]), (boundary, 1))
        state = self.review_step(rejected)
        self.assertEqual((state["progressDone"], state["after"][0]), (boundary + 1, units[boundary + 1]["value"]))
        for _ in units[boundary + 1:23]:
            state = self.review_step(state)
        self.assertEqual(self.eng.call("typing-pause")["progressDone"], 23)
        library = self.reopen()
        self.assertEqual(library["typing"]["reviewDrafts"][0]["sourceId"], id)
        restored = self.start_review(id)
        self.assertEqual((restored["progressDone"], restored["errors"]), (23, 1))
        self.assertEqual(self.ticket(id).findtext("Plan"), frozen)
        for _ in units[23:]:
            state = self.review_step(state)
        self.assertTrue(state["finished"])
        for _ in range(2):
            self.eng.call("typing-stop")
            self.assertTrue(self.result()["isReview"])
            self.assertFalse(self.result()["reviewAvailable"])
        self.reopen()
        with self.assertRaises(EngineError):
            self.start_review(id)
        self.assertEqual(self.eng.call("library")["typing"]["reviewDrafts"], [])
        history = self.eng.call("typing-history-result", sourceId=id)["state"]
        self.assertTrue(history["isHistory"])
        self.assertFalse(history["reviewAvailable"])
        self.assertEqual(history["topMistakes"][0], {"key": "ж", "count": 20})
        matches = [x for x in self.xml().findall("./Results/TypingResult") if x.findtext("ReviewOf") == id]
        self.assertEqual(len(matches), 1)
        self.assertEqual((matches[0].findtext("Completed"), matches[0].findtext("Errors")), ("true", "1"))
        self.assertEqual(matches[0].findtext("Activity"), "TypingMistakeReview")
        # The correction (not just the original exercise) is independently
        # openable after restart, and this is a strictly read-only operation.
        review_id = "review/" + id
        ledger = self.root / "TouchTypingStudio-QA" / "progress.xml"
        before = ledger.read_bytes()
        entry = next(r for r in self.eng.call("library")["typingHistory"] if r["sourceId"] == review_id)
        first = self.eng.call("typing-history-result", sourceId=review_id)["state"]
        second = self.eng.call("typing-history-result", sourceId=review_id)["state"]
        self.assertEqual(first, second)
        self.assertEqual((first["count"], first["errors"], first["accuracy"], first["attemptId"]),
                         (entry["count"], entry["errors"], entry["accuracy"], review_id))
        self.assertEqual((first["isReview"], first["isHistory"], first["finished"], first["reviewAvailable"]),
                         (True, True, True, False))
        self.assertEqual(sum(m["count"] for m in first["topMistakes"]), 1)
        with self.assertRaises(EngineError):
            self.start_review(review_id)
        self.assertEqual(ledger.read_bytes(), before)
        # Only source-specific mistakes: a second attempt's sole 'a' must not be diluted by these errors.
        other = self.main("a", errors={1:25})
        self.assertNotEqual(other["attemptId"], id)
        self.start_review(other["attemptId"])
        other_plan = json.loads(self.ticket(other["attemptId"]).findtext("Plan"))
        self.assertEqual({a["layout"] for a in other_plan["units"]}, {"EN"})
        self.assertGreaterEqual(len({word for word in self.words(other_plan) if "a" in word}), 10)

    def test_true_threshold_97_5_but_not_exact_98_or_abandoned(self):
        # 390/(390+10)=97.5; 392/(392+8)=98 with finite, pre-planned lengths.
        src = self.main("e", errors={1:10}, chars=390)
        self.assertEqual(src["accuracy"], 97.5)
        self.assertTrue(src["reviewAvailable"])
        self.assertEqual(src["accuracyLabel"], "97,5%")
        under = self.main("e", errors={1:8}, chars=391)
        self.assertTrue(under["reviewAvailable"])
        self.assertAlmostEqual(under["accuracy"], 100*391/399)
        self.assertEqual(under["accuracyLabel"], "97,99%")
        self.assertEqual(self.eng.call("typing-history-result", sourceId=under["attemptId"])["state"]["accuracyLabel"], "97,99%")
        self.assertEqual(next(r for r in self.eng.call("library")["typingHistory"] if r["sourceId"] == under["attemptId"])["accuracyLabel"], "97,99%")
        equal = self.main("e", errors={1:8}, chars=392)
        self.assertEqual((equal["accuracy"], equal["accuracyLabel"]), (98.0, "98%"))
        self.assertFalse(equal["reviewAvailable"])
        with self.assertRaises(EngineError):
            self.start_review(equal["attemptId"])
        state = self.eng.call("typing-start", mode="English", infinite=True)
        self.eng.call("typing-key", text="ж")
        self.eng.call("typing-key", text=state["after"][0])
        self.eng.call("typing-stop")
        self.assertFalse(self.result()["reviewAvailable"])

    def test_error_bars_and_full_focus_rounds_after_reopening(self):
        # Four candidates, including a Cyrillic character. Recent difficulty on D
        # must displace an originally more frequent mistake on Б in the focused set.
        source = self.main("aБcD", chars=25, errors={4: 12, 1: 6, 2: 4, 3: 2})
        source_id = source["attemptId"]
        bars = source["errorBars"]
        self.assertEqual([(b["symbol"], b["count"]) for b in bars], [("a",12),("Б",6),("c",4),("D",2)])
        self.assertEqual([b["label"] for b in bars], ["50%", "25%", "16,7%", "8,3%"])
        self.assertEqual(self.eng.call("typing-history-result", sourceId=source_id)["state"]["errorBars"], bars)
        state = self.start_review(source_id)
        total = state["progressTotal"]
        missed = False
        while not state["finished"]:
            if not missed and state["after"][0] == "D":
                state = self.eng.call("typing-key", text="?", layout=state["wantedLayout"])
                missed = True
            state = self.review_step(state)
        self.assertTrue(missed)
        first = self.result()
        self.assertEqual(first["errorBars"][0]["label"], "100%")
        next_id = first["nextReviewId"]
        self.assertEqual((first["reviewStage"], first["nextReviewLength"]), (1, total))
        self.assertTrue(first["nextReviewCaption"].startswith("Раунд 2 · "))
        self.assertEqual(self.eng.call("library")["typing"]["reviewDrafts"], [])
        self.reopen()
        archive_id = "review/" + source_id
        self.assertEqual(self.eng.call("typing-history-result", sourceId=archive_id)["state"]["nextReviewId"], next_id)
        state = self.start_review(next_id)
        self.assertEqual((state["progressTotal"], state["reviewStage"], state["reviewTotalStages"]), (total, 2, 3))
        weights = json.loads(self.ticket(next_id).findtext("Weights"))
        self.assertEqual({item["value"] for item in weights}, {"a", "D"})
        while not state["finished"]:
            state = self.review_step(state)
        second = self.result()
        third_id = second["nextReviewId"]
        self.assertTrue(third_id and second["nextReviewCaption"].startswith("Раунд 3 · "))
        self.assertEqual((second["nextReviewLength"], second["errorBars"]), (total, []))
        third = self.start_review(third_id)
        self.assertEqual((third["progressTotal"], third["reviewStage"], third["reviewTotalStages"]), (total, 3, 3))
        weights = json.loads(self.ticket(third_id).findtext("Weights"))
        self.assertTrue({item["value"] for item in weights}.issubset({"a", "D"}))
        while not third["finished"]:
            third = self.review_step(third)
        self.assertIsNone(self.result()["nextReviewId"])
        self.assertIsNone(self.eng.call("typing-history-result", sourceId=archive_id)["state"]["nextReviewId"])
        self.assertEqual(self.eng.call("typing-history-result", sourceId=source_id)["state"]["errorBars"], bars)
        with self.assertRaises(EngineError):
            self.start_review(next_id)

    def test_concentrated_errors_survive_high_overall_accuracy(self):
        # 4/390 on a versus 2/10 on z, with two wrong presses on the first z.
        result = self.main("a" * 39 + "z", chars=10, errors={4:1, 1:1, 2:1, 3:1, 39:2, 79:1})
        self.assertGreater(result["accuracy"], 98)
        self.assertTrue(result["reviewAvailable"])
        self.assertEqual(result["errors"], 7)
        self.assertEqual(result["focusSummary"], "«z» · с ошибкой в 2 из 10 позиций")
        self.reopen()
        history = self.eng.call("typing-history-result", sourceId=result["attemptId"])["state"]
        self.assertEqual(history["focusSummary"], result["focusSummary"])
        self.start_review(result["attemptId"])
        weights = json.loads(self.ticket(result["attemptId"]).findtext("Weights"))
        self.assertIn(("z", 10, 2), [(w["value"], w["positions"], w["failed"]) for w in weights])

    def test_local_rate_survives_retries_and_followup(self):
        cases = [
            ("a" * 10 + "b" + "d" * 389, {2:1, 1:1, 10:21}, {"a"}),
            ("a" * 10 + "b" * 100 + "c" * 100 + "d" * 190,
             {2:1, 1:1, 10:1, 11:1, 12:1, 13:1, 14:1, 110:1}, {"a","b"}),
        ]
        for passage, mistakes, focus in cases:
            with self.subTest(focus=focus):
                result = self.main(passage, chars=1, errors=mistakes)
                key = result["attemptId"]
                for expected in (focus, {"a"}):
                    state = self.start_review(key)
                    while not state["finished"]:
                        state = self.review_step(state)
                    key = self.result()["nextReviewId"]
                    weights = json.loads(self.ticket(key).findtext("Weights"))
                    self.assertEqual({w["value"] for w in weights}, expected)
                    a = next(w for w in weights if w["value"] == "a")
                    self.assertEqual((a["positions"], a["failed"]), (10, 2))

    def test_finished_high_accuracy_keeps_symbol_shares_without_offering_review(self):
        source = self.main("f", chars=100, errors={1:1})
        self.assertFalse(source["reviewAvailable"])
        self.assertEqual(source["errorBars"], [{"symbol": "f", "count": 1, "share": 100, "label": "100%"}])
        self.assertEqual(self.eng.call("typing-history-result", sourceId=source["attemptId"])["state"]["errorBars"],
                         source["errorBars"])

    def test_top_five_percentages_use_every_error_as_denominator(self):
        result = self.main("abcdef", chars=25, errors={6:6,1:5,2:4,3:3,4:2,5:1})
        self.assertEqual(result["errors"], 21)
        bars = result["errorBars"]
        self.assertEqual([bar["symbol"] for bar in bars], list("abcde"))
        for bar in bars:
            self.assertAlmostEqual(bar["share"], 100 * bar["count"] / 21)
        self.assertLess(sum(bar["share"] for bar in bars), 100)

    def test_single_symbol_focus_rehearses_missed_space_in_its_original_context(self):
        source = self.main("ж", chars=400, errors={1:20})
        state = self.start_review(source["attemptId"])
        missed = False
        while not state["finished"]:
            if not missed and state["after"][0] == " ":
                state = self.eng.call("typing-key", text="ж", layout="RU")
                missed = True
            state = self.review_step(state)
        first = self.result()
        self.assertEqual(first["errorBars"][0]["symbol"], "Пробел")
        state = self.start_review(first["nextReviewId"])
        observed = []
        while not state["finished"]:
            observed.append(state["after"][0])
            self.assertEqual(state["wantedLayout"], "RU")
            state = self.review_step(state)
        words = "".join(observed).split(" ")
        self.assertGreater(len(words), 10)
        self.assertTrue(any("ж" in word for word in words))

    def test_equal_source_miss_weights_do_not_create_artificial_weakest_key(self):
        source = self.main("a", "b", errors={1: 20, 400: 20})
        self.assertTrue(source["reviewAvailable"])
        state = self.start_review(source["attemptId"])
        plan = json.loads(self.ticket(source["attemptId"]).findtext("Plan"))
        words = self.words(plan)
        self.assertEqual(len(plan["units"]), state["progressTotal"])
        self.assertGreaterEqual(sum("a" in word for word in words), len(words) // 3)
        self.assertGreaterEqual(sum("b" in word for word in words), len(words) // 3)

    def test_bilingual_review_space_switch_and_word_initial_case(self):
        source = self.main("A", "Б", errors={1: 20, 400: 20})
        state = self.start_review(source["attemptId"])
        plan = json.loads(self.ticket(source["attemptId"]).findtext("Plan"))
        ends = plan["groupEnds"]
        units = plan["units"]
        starts = {0, *ends[:-1]}
        switches = 0
        previous_layout = None
        for at, atom in enumerate(units):
            char = state["after"][0]
            self.assertEqual((char, state["wantedLayout"]), (atom["value"], atom["layout"]))
            if previous_layout and previous_layout != atom["layout"]:
                switches += 1
                self.assertEqual(units[at - 1]["value"], " ")
                self.assertIn(at, starts)
            if char.isupper():
                self.assertIn(at, starts)
            if char == " ":
                self.assertEqual(state["key"], "Space")
                self.assertIn(at + 1, starts)
            previous_layout = atom["layout"]
            state = self.review_step(state)
        self.assertEqual(switches, 1)
        self.assertTrue(state["finished"])
        self.assertEqual(state["errors"], 0)

    def test_save_failure_is_retryable_without_a_second_completion(self):
        source = self.main("a", errors={1:20})
        id = source["attemptId"]
        state = self.start_review(id)
        total = state["progressTotal"]
        for _ in range(total - 1):
            state = self.review_step(state)
        # A local directory cannot be overwritten as the profile's temporary XML.
        # This transient I/O fault is scoped exclusively to the disposable test profile.
        barrier = self.root / "TouchTypingStudio-QA" / "progress.xml.writing"
        barrier.mkdir()
        try:
            with self.assertRaises(EngineError):
                self.review_step(state)
            self.assertFalse(self.ticket(id).findtext("Completed") == "true")
        finally:
            barrier.rmdir()
        self.assertTrue(self.eng.call("typing-state")["finished"])
        self.assertFalse(self.result()["reviewAvailable"])
        self.assertEqual(self.ticket(id).findtext("Completed"), "true")
        self.assertEqual(sum(r.findtext("ReviewOf")==id for r in self.xml().findall("./Results/TypingResult")), 1)

    def test_a_failed_source_save_never_offers_a_phantom_correction(self):
        original = self.eng.call("typing-save-set", title="Durable source", content="a" * 390)
        state = self.eng.call("typing-start", mode=original["typing"]["sets"][-1]["id"])
        self.eng.call("typing-key", text="a")
        for _ in range(10):
            self.eng.call("typing-key", text="z")
        for _ in range(state["progressTotal"] - 2):
            self.eng.call("typing-key", text="a")
        barrier = self.root / "TouchTypingStudio-QA" / "progress.xml.writing"
        barrier.mkdir()
        try:
            self.eng.call("typing-key", text="a")
            with self.assertRaises(EngineError):
                self.result()
            self.assertFalse(self.xml().findall("./TypingReviews/TypingReviewTicket"))
        finally:
            barrier.rmdir()
        self.eng.call("typing-stop")
        self.assertTrue(self.result()["reviewAvailable"])

    def test_second_window_cannot_rewind_or_duplicate_a_review(self):
        source = self.main("a", errors={1:20})
        id = source["attemptId"]
        state = self.start_review(id)
        second = Engine(verify=True)
        try:
            other = second.call("typing-review-start", sourceId=id)
            for _ in range(3):
                state = self.review_step(state)
            self.eng.call("typing-pause")
            self.review_step(other, second)
            with self.assertRaises(EngineError):
                second.call("typing-pause")
            self.assertEqual(self.ticket(id).findtext("Position"), "3")
            reloaded = second.call("typing-review-start", sourceId=id)
            self.assertEqual(reloaded["progressDone"], 3)
            while not reloaded["finished"]:
                reloaded = self.review_step(reloaded, second)
            self.review_step(self.eng.call("typing-resume"))
            with self.assertRaises(EngineError):
                self.eng.call("typing-suspend")
            self.assertEqual(self.ticket(id).findtext("Completed"), "true")
            self.assertEqual(sum(r.findtext("ReviewOf")==id for r in self.xml().findall("./Results/TypingResult")), 1)
        finally:
            second.close()

    def test_only_legitimately_finished_timed_infinite_attempt_qualifies(self):
        for mode in ("English", "Digits"):
            with self.subTest(mode=mode):
                state = self.eng.call("typing-start", mode=mode, infinite=True, seconds=1)
                self.eng.call("typing-key", text=state["after"][0])
                self.eng.call("typing-key", text="ж")
                time.sleep(1.04)
                self.assertTrue(self.eng.call("typing-state")["finished"])
                self.assertTrue(self.result()["reviewAvailable"])

    def test_reading_a_new_prompt_never_spends_the_time_limit(self):
        for mode in ("English", "WordsRU", "Digits", "Hotkeys", "exam:en-letters"):
            with self.subTest(mode=mode):
                state = self.eng.call("typing-start", mode=mode, seconds=1, infinite=True, seed=48)
                self.assertTrue(state["running"] and state["waitingForInput"])
                self.eng.call("typing-key", text="paste")
                self.eng.call("typing-key", text="\x1b")
                if state.get("typedActions"):
                    for key in ("CapsLock", "LShift"):
                        self.eng.call("typing-physical", key=key, pressed=True)
                        self.eng.call("typing-physical", key=key, pressed=False)
                self.eng.call("typing-pause")
                self.eng.call("typing-key", text="?")
                self.eng.call("typing-resume")
                time.sleep(1.05)
                idle = self.eng.call("typing-state")
                self.assertTrue(idle["running"] and not idle["finished"] and idle["waitingForInput"])
                self.assertEqual((idle["seconds"], idle["errors"], idle["progressDone"]), (0, 0, 0))
                if idle.get("expectedKind") == "command":
                    self.eng.call("typing-physical", key="F13", pressed=True)
                    first = self.eng.call("typing-physical", key="F13", pressed=False)
                else:
                    first = self.eng.call("typing-key", text="?")
                self.assertEqual((first["waitingForInput"], first["errors"]), (True, int(first.get("expectedKind") == "command")))
                self.assertEqual(first["seconds"], 0)
                if first.get("expectedKind") == "command":
                    self.physical(first["expectedKeys"])
                else:
                    self.eng.call("typing-key", text=first["after"][0], layout=first["wantedLayout"])
                time.sleep(1.05)
                after = self.eng.call("typing-state")
                self.assertGreaterEqual(after["seconds"], 1)
                self.assertEqual(after["finished"], mode != "exam:en-letters")

    def test_review_waits_for_its_own_first_input_and_resumes_saved_time(self):
        source = self.main("a", errors={1: 30})["attemptId"]
        before = self.start_review(source)
        self.assertTrue(before["waitingForInput"] and before["running"])
        time.sleep(1.05)
        self.assertEqual(self.eng.call("typing-state")["seconds"], 0)
        wrong = self.eng.call("typing-key", text="?")
        self.assertTrue(wrong["waitingForInput"])
        self.assertEqual(wrong["errors"], 0)
        self.review_step(wrong)
        time.sleep(1.05)
        paused = self.eng.call("typing-pause")
        self.assertGreaterEqual(paused["seconds"], 1)
        time.sleep(1.05)
        self.assertEqual(self.eng.call("typing-state")["seconds"], paused["seconds"])
        self.reopen()
        restored = self.start_review(source)
        self.assertTrue(restored["running"] and not restored["waitingForInput"])
        self.assertEqual((restored["seconds"], restored["errors"]), (paused["seconds"], 0))

    def test_existing_classic_and_mixed_drafts_keep_active_time(self):
        for mode in ("English", "Digits"):
            with self.subTest(mode=mode):
                state = self.eng.call("typing-start", mode=mode)
                text = state["after"][0] if mode == "English" else state["expected"]
                first = self.eng.call("typing-key", text=text)
                self.assertEqual((first["waitingForInput"], first["progressDone"]), (False, 1))
                self.assertEqual((first["cpm"], first["wpm"], first["seconds"]), (0, 0, 0))
                self.assertEqual(self.eng.call("typing-result")["series"], [])
                time.sleep(1.05)
                saved = self.eng.call("typing-suspend")
                self.assertGreaterEqual(saved["seconds"], 1)
                self.assertGreater(saved["cpm"], 0)
                self.reopen()
                restored = self.eng.call("typing-continue", id=state["id"])
                self.assertFalse(restored["waitingForInput"])
                self.assertEqual((restored["seconds"], restored["progressDone"]), (saved["seconds"], 1))
                self.eng.call("typing-stop")

    def test_damaged_new_draft_never_breaks_existing_profile_or_silently_starts_over(self):
        src = self.main("a", errors={1:20})
        self.start_review(src["attemptId"])
        self.eng.close()
        path = self.root / "TouchTypingStudio-QA" / "progress.xml"
        doc = ET.parse(path)
        doc.find("./TypingReviews/TypingReviewTicket/Plan").text = '{"units":null,"groupEnds":[0]}'
        doc.write(path, encoding="utf-8", xml_declaration=True)
        self.eng = Engine(verify=True)
        library = self.eng.call("configure", layout="EN", platform="linux")
        self.assertFalse(library["typing"]["reviewDrafts"])
        self.assertEqual(len(library["typingHistory"]), 1)
        with self.assertRaises(EngineError):
            self.start_review(src["attemptId"])
        self.assertTrue(self.eng.call("typing-start", mode="English")["running"])

    def test_system_correction_requires_capture_again_after_pause_restart_and_is_once_only(self):
        self.eng.call("configure", platform="windows", layout="RU")
        s = self.eng.call("typing-start", mode="SystemHotkeys", layout="RU", seed=17, systemCapture=True)
        missed = False
        while not s["finished"]:
            if s["expected"] == "Alt+Super+1" and not missed:
                self.physical(["LAlt", "1"])  # partial chord should not pass; source of the corrective target
                missed = True
            s = self.physical(s["expectedKeys"])
        self.assertTrue(missed)
        src = self.result()
        source = src["attemptId"]
        self.assertEqual((src["reviewAvailable"], src["reviewRequiresCapture"], src["count"], src["errors"]),
                         (True, True, 44, 1))
        history = self.eng.call("typing-history-result", sourceId=source)["state"]
        self.assertTrue(history["reviewRequiresCapture"])
        self.assertEqual(src["topMistakes"], [{"key": "Win+Alt+1", "count": 1}])
        self.assertEqual(history["topMistakes"], src["topMistakes"])
        with self.assertRaisesRegex(EngineError, "захват"):
            self.start_review(source)
        self.assertFalse(self.eng.call("library")["typing"]["reviewDrafts"])
        def open_captured():
            return self.eng.call("typing-review-start", sourceId=source, layout="RU", systemCapture=True)
        s = open_captured()
        self.assertEqual((s["sourceMode"], history["sourceMode"]), ("SystemHotkeys", "SystemHotkeys"))
        self.assertEqual((s["requiresSystemCapture"], s["expectedDisplay"]), (True, "⟦Win+Alt+1⟧"))
        missed_review = self.physical(["LAlt", "1"])
        self.assertEqual((missed_review["progressDone"], missed_review["errorPause"]["durationMs"]), (0, 2000))
        real = s["expectedKeys"]
        self.assertTrue("LSuper" in real and "1" in real)
        self.assertEqual(self.review_step(missed_review)["progressDone"], 1)
        self.eng.call("typing-pause")
        for cmd, args in (("typing-resume", {}), ("typing-review-start", {"sourceId":source})):
            with self.assertRaisesRegex(EngineError, "захват"):
                self.eng.call(cmd, **args)
        self.assertFalse(self.eng.call("typing-state")["running"])
        self.eng.call("typing-resume", systemCapture=True)
        self.eng.call("typing-suspend")
        draft = self.eng.call("library")["typing"]["reviewDrafts"][0]
        self.assertEqual(draft["sourceMode"], "SystemHotkeys")
        self.eng.close()
        # Profiles from before the two catalog sections existed lack SourceMode.
        tree = self.xml()
        old_ticket = tree.find("./TypingReviews/TypingReviewTicket")
        old_ticket.remove(old_ticket.find("SourceMode"))
        tree.write(self.root / "TouchTypingStudio-QA" / "progress.xml", encoding="utf-8", xml_declaration=True)
        self.eng = Engine(verify=True)
        cat = self.eng.call("configure", platform="windows", layout="RU")
        self.assertTrue(cat["typing"]["reviewDrafts"][0]["reviewRequiresCapture"])
        self.assertEqual(cat["typing"]["reviewDrafts"][0]["sourceMode"], "SystemHotkeys")
        with self.assertRaisesRegex(EngineError, "захват"):
            self.start_review(source)
        s = open_captured()
        self.assertEqual(s["progressDone"], 1)
        while not s["finished"]:
            s = self.review_step(s)
        self.assertFalse(self.result()["reviewAvailable"])
        archive = self.eng.call("typing-history-result", sourceId="review/" + source)["state"]
        self.assertEqual(archive["sourceMode"], "SystemHotkeys")
        with self.assertRaises(EngineError):
            open_captured()
        self.assertEqual(sum(r.findtext("ReviewOf") == source for r in self.xml().findall("./Results/TypingResult")), 1)

    def test_command_drill_never_accepts_command_name_as_text(self):
        s = self.eng.call("typing-start", mode="Hotkeys", level=0, layout="RU")
        inserted = False
        while not s["finished"]:
            if s["expected"] == "Ctrl+V" and not inserted:
                for _ in range(25):
                    self.physical(["F10"])
                inserted = True
            s = self.physical(s["expectedKeys"])
        self.assertTrue(inserted)
        src = self.result()
        self.assertTrue(src["reviewAvailable"])
        state = self.start_review(src["attemptId"])
        self.assertEqual((state["expectedKind"], state["expected"]), ("command", "Ctrl+V"))
        for literal in ("Ctrl+V", *"Ctrl+V"):
            self.assertEqual(self.eng.call("typing-key", text=literal)["progressDone"], 0)
        wrong = self.physical(["F10"])
        self.assertEqual((wrong["progressDone"], wrong["errors"], wrong["errorPause"]["durationMs"]), (0, 1, 2000))
        self.assertEqual(self.physical(["RCtrl", "V"])["progressDone"], 0)
        time.sleep((wrong["errorPause"]["remainingMs"] + 45) / 1000)
        self.assertEqual(self.eng.call("typing-recovery-resume")["progressDone"], 0)
        self.assertEqual(self.physical(["RCtrl", "V"])["progressDone"], 1)
        self.eng.call("typing-suspend")
        self.reopen()
        state = self.start_review(src["attemptId"])
        self.assertEqual(state["progressDone"], 1)
        if state["after"].startswith(" "):
            state = self.review_step(state)
        self.assertEqual(state["expected"], "Ctrl+V")
        self.assertEqual(self.physical(["LCtrl", "V"])["progressDone"], state["progressDone"] + 1)


if __name__ == "__main__":
    unittest.main()
