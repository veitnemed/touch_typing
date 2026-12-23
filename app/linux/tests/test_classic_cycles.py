"""Drive the same line protocol that GTK and WPF use, with an isolated profile per test."""
import json
import os
import tempfile
import unittest
from unittest.mock import patch
from pathlib import Path
from time import sleep
import xml.etree.ElementTree as ET

from platform_linux import Engine, EngineError


class ClassicCycles(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.profile = Path(tmp.name)
        env = patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": tmp.name})
        env.start()
        self.addCleanup(env.stop)
        self.start_engine()
        self.addCleanup(lambda: self.e.close())

    def start_engine(self):
        self.e = Engine(verify=True)
        self.e.call("configure", platform="linux", layout="EN")

    def key(self, text):
        return self.e.call("typing-key", text=text, layout="EN")

    def through(self, state, goal):
        """Type what is currently visible, never invoke an internal advance/complete hook."""
        while state["progressDone"] < goal:
            self.assertTrue(state["after"])
            char = state["after"][0]
            state = self.key("\b" if char == "⌫" else char)
        return state

    def test_ordinary_start_is_finite_and_ends_at_last_key(self):
        s = self.e.call("typing-start")
        self.assertEqual((s["mode"], s["cycles"], s["timeLimit"]), ("Russian", 1, 0))
        total = s["progressTotal"]
        self.assertGreaterEqual(total, 350)
        self.assertLessEqual(total, 550)
        self.assertEqual(s["cycleLengths"], [total])
        self.assertTrue(s["progressVisible"])
        before = s
        self.assertEqual(self.key("not a keystroke")["progressDone"], 0)
        self.assertEqual(self.key("!")["progressDone"], 0)
        self.assertEqual(self.through(before, 1)["errors"], 0)
        s = self.through(self.key("!"), total - 1)
        self.assertFalse(s["finished"])
        self.assertEqual(s["errors"], 1)
        end = self.through(s, total)
        self.assertEqual((end["progressDone"], end["progressFraction"], end["finished"],
                          end["running"], end["after"]), (total, 1, True, False, ""))
        self.assertEqual(self.key("!")["progressDone"], total)
        self.assertEqual(len(self.e.call("library")["typingHistory"]), 1)
        self.assertIsNone(self.e.call("library")["typing"]["draft"])

    def test_asymmetric_cycles_have_one_denominator_across_pause_and_restart(self):
        library = self.e.call("typing-save-set", title="Два отрывка", content="a" * 400 + "\n\n" + "b" * 500)
        tag = library["typing"]["sets"][-1]["id"]
        # The seeded verification profile starts with the 400-character passage.
        s = self.e.call("typing-start", mode=tag, cycles=2, seed=1)
        self.assertEqual(s["cycleLengths"], [400, 500])
        self.assertEqual(s["progressTotal"], 900)
        s = self.through(s, 399)
        self.assertEqual(self.key("x")["progressDone"], 399)
        s = self.through(s, 400)
        self.assertEqual((s["cycle"], s["progressDone"], s["progressTotal"], s["after"][0]), (2, 400, 900, "b"))
        paused = self.e.call("typing-pause")
        sleep(1.05)
        self.assertEqual(self.key("b")["progressDone"], 400)
        self.assertEqual(self.e.call("typing-state")["seconds"], paused["seconds"])
        item = self.e.call("library")["typing"]["draft"]
        self.assertEqual((item["id"], item["done"], item["total"]), (s["id"], 400, 900))
        self.e.close()
        self.start_engine()
        s = self.e.call("typing-continue", layout="EN")
        self.assertEqual((s["progressDone"], s["errors"], s["progressTotal"], s["id"]), (400, 1, 900, item["id"]))
        s = self.key("b")
        self.assertAlmostEqual(s["progressFraction"], 401 / 900)
        self.assertEqual(s["progressDone"], 401)
        self.e.call("typing-suspend")
        self.e.close()
        self.start_engine()
        s = self.e.call("typing-continue")
        end = self.through(s, 900)
        self.assertTrue(end["finished"])
        self.assertEqual(end["topMistakes"], [{"key": "a", "count": 1}])
        h = self.e.call("library")
        self.assertEqual(len(h["typingHistory"]), 1)
        self.assertEqual(h["typingHistory"][0]["count"], 900)
        self.assertIsNone(h["typing"]["draft"])
        with self.assertRaises(EngineError):
            self.e.call("typing-continue")

    def test_reading_continues_past_first_batch_and_persists_when_stopped(self):
        for tt in (False, True):
            s = self.e.call("typing-start", mode="lesson:reading-en-words", infinite=True, trueType=tt)
            goal = max(620, len(s["after"]) + 20)
            s = self.through(s, goal)
            self.assertTrue(s["running"] and s["after"] and not s["finished"])
            self.assertIsNone(s["progressTotal"])
            self.e.call("typing-stop")
            self.e.close()
            self.start_engine()
            self.assertEqual(self.e.call("library")["typingHistory"][0]["count"], goal)

    def test_infinite_opt_in_has_no_ratio_or_false_completion(self):
        s = self.e.call("typing-start", mode="English", cycles=3, infinite=True)
        self.assertEqual((s["progressVisible"], s["progressTotal"], s["cycleLengths"], s["cycles"]),
                         (False, None, [], 0))
        s = self.through(s, 600)
        self.assertTrue(s["running"])
        self.assertFalse(s["finished"])
        self.e.call("typing-pause")
        self.assertIsNone(self.e.call("library")["typing"]["draft"])
        self.e.call("typing-resume")
        self.assertEqual(self.through(s, 601)["progressDone"], 601)
        self.e.call("typing-stop")
        self.assertEqual(self.e.call("library")["typingHistory"][0]["count"], 601)
        s = self.e.call("typing-start", mode="English")
        self.assertTrue(s["progressVisible"])
        self.assertLessEqual(s["progressTotal"], 550)

    def test_timer_finishes_without_marking_an_incomplete_plan_as_completed(self):
        s = self.e.call("typing-start", mode="English", seconds=1)
        self.key(s["after"][0])
        sleep(1.05)
        state = self.e.call("typing-state")
        self.assertTrue(state["finished"])
        self.assertLess(state["progressDone"], state["progressTotal"])
        rows = ET.parse(self.profile / "TouchTypingStudio-QA" / "progress.xml")
        typed = next(row for row in rows.findall("./Results/TypingResult")
                     if row.findtext("Activity") == "TypingPractice")
        self.assertEqual(typed.findtext("Completed"), "false")
        self.assertIsNone(self.e.call("library")["typing"]["draft"])

    def test_stopped_attempt_cannot_be_resumed_or_saved_twice(self):
        s = self.e.call("typing-start", mode="English")
        state = self.key(s["after"][0])
        self.e.call("typing-stop")
        self.assertFalse(self.e.call("typing-resume")["running"])
        self.assertEqual(self.key(state["after"][0])["progressDone"], 1)
        self.e.call("typing-stop")
        self.assertEqual(len(self.e.call("library")["typingHistory"]), 1)

    def test_two_processes_completed_draft_cannot_resurrect_after_old_window_closes(self):
        lib = self.e.call("typing-save-set", title="Граница", content="a" * 400 + "\n\n" + "b" * 500)
        tag = lib["typing"]["sets"][-1]["id"]
        start = self.e.call("typing-start", mode=tag, cycles=2, seed=1)
        self.through(start, 400)
        self.e.call("typing-pause")
        other = Engine(verify=True)
        self.addCleanup(other.close)
        s = other.call("typing-continue", id=start["id"])
        self.assertEqual((s["progressDone"], s["progressTotal"]), (400, 900))
        for n in range(401, 901):
            s = other.call("typing-key", text="b")
            self.assertEqual(s["progressDone"], n)
        self.assertTrue(s["finished"])
        self.assertIsNone(other.call("library")["typing"]["draft"])
        # The first window remains at 400/900. A saving request must report
        # the conflict, and discarding the old view must preserve the winner.
        self.e.call("typing-suspend")
        with self.assertRaisesRegex(EngineError, "другом окне"):
            self.e.call("typing-stop")
        self.assertEqual(self.e.call("typing-discard"), "ok")
        self.e.close()
        self.start_engine()
        cat = self.e.call("library")
        self.assertIsNone(cat["typing"]["draft"])
        self.assertEqual([r["count"] for r in cat["typingHistory"]], [900])
        with self.assertRaises(EngineError):
            self.e.call("typing-continue", id=start["id"])

    def test_stale_card_or_diverged_window_cannot_overwrite_newer_draft(self):
        s = self.e.call("typing-start", mode="English", seed=2)
        s = self.key(s["after"][0])
        self.e.call("typing-pause")
        other = Engine(verify=True)
        self.addCleanup(other.close)
        # If the user's card became stale, never substitute a different session.
        with self.assertRaisesRegex(EngineError, "черновик"):
            other.call("typing-continue", id="not-the-selected-id")
        r = other.call("typing-continue", id=s["id"])
        r = other.call("typing-key", text=r["after"][0])
        other.call("typing-pause")
        self.assertEqual(r["progressDone"], 2)
        self.e.call("typing-resume")
        self.key(s["after"][0])
        self.key(s["after"][1])
        self.e.call("typing-pause")
        self.assertIn("другом окне", self.e.storage_error)
        self.assertEqual(self.e.call("typing-discard"), "ok")
        self.assertIsNone(self.e.storage_error)
        self.e.close()
        self.start_engine()
        resumed = self.e.call("typing-continue", id=r["id"])
        self.assertEqual((resumed["progressDone"], resumed["after"]), (2, r["after"]))
        self.assertEqual(len(self.e.call("library")["typingHistory"]), 0)

    def test_named_modes_generate_bounded_plans(self):
        cat = self.e.call("library")["typing"]
        for mode in ("Russian", "English", "WordsRU", "WordsEN", "Symbols", "Project", "CodeAssist",
                     cat["lessons"][0]["id"], cat["projects"][0]["id"]):
            for difficulty in (0, 2):
                with self.subTest(mode=mode, level=difficulty):
                    s = self.e.call("typing-start", mode=mode, level=difficulty, cycles=5)
                    self.assertEqual(len(s["cycleLengths"]), 5)
                    maximum = 900 if mode in ("Project", "CodeAssist") or mode.startswith("project:") else 550
                    self.assertTrue(all(350 <= n <= maximum for n in s["cycleLengths"]))
                    self.assertEqual(s["progressTotal"], sum(s["cycleLengths"]))
                    self.assertTrue(s["running"])

    def test_whole_number_round_resumes_verbatim_and_earns_its_own_record(self):
        mode = "lesson:stamina-en-36"
        started = self.e.call("typing-start", mode=mode, round=1)
        tape = started["after"]
        self.assertEqual((started["cycleLengths"], len(tape)), ([296], 296))
        state = self.through(started, 123)
        self.e.call("typing-suspend")
        self.e.close()
        self.start_engine()
        header = self.e.call("library")["typing"]["draft"]
        self.assertEqual((header["id"], header["done"], header["total"]), (started["id"], 123, 296))
        resumed = self.e.call("typing-continue", id=header["id"])
        self.assertEqual((resumed["before"], resumed["after"], resumed["round"]),
                         (tape[:123], tape[123:], 2))
        self.assertTrue(self.through(resumed, 296)["finished"])
        self.assertEqual(self.e.call("typing-records", round=1, layout="EN")[mode]["accuracy"], 100)
        self.assertEqual(self.e.call("typing-start", mode=mode, round=1, seed=932)["after"], tape)

    def test_endless_course_repeats_whole_rounds_in_order_with_no_inserted_exercises(self):
        mode = "lesson:stamina-en-36"
        last = self.e.call("typing-start", mode=mode, round=4)["after"]
        first = self.e.call("typing-start", mode=mode, round=0)["after"]
        s = self.e.call("typing-start", mode=mode, round=4, infinite=True, seed=42)
        self.assertEqual((s["round"], s["after"]), (5, last))
        s = self.through(s, 1)
        self.key("x")
        s = self.through(s, len(last))
        self.assertEqual((s["round"], s["before"], s["after"], s["errors"]), (1, "", first, 1))

    def test_long_frozen_course_material_has_scoped_bounds(self):
        mode = "lesson:stamina-en-25"
        s = self.e.call("typing-start", mode=mode)
        self.key(s["after"][0])
        self.e.call("typing-suspend")
        self.e.close()
        file = self.profile / "TouchTypingStudio-QA" / "progress.xml"
        xml = ET.parse(file)
        node = xml.find("ClassicTypingDraft")
        draft = json.loads(node.text)
        # Simulate a longer saved revision of the same lesson. Restore the
        # complete frozen sequence even if the installed revision differs.
        for candidate, length, valid in ((mode, 4000, True), (mode, 4001, False),
                                         ("English", 551, False), ("English", 349, False),
                                         ("lesson:stamina-en-999", 600, False)):
            with self.subTest(candidate=candidate, length=length):
                tape = s["after"][0] + "f" * (length - 1)
                draft.update(mode=candidate, total=length)
                draft["plan"]["cycles"] = [[tape]]
                draft["plan"]["attempts"][0]["target"] = tape
                node.text = json.dumps(draft)
                xml.write(file, encoding="utf-8", xml_declaration=True)
                self.start_engine()
                header = self.e.call("library")["typing"]["draft"]
                if valid:
                    self.assertEqual(header["total"], length)
                    resumed = self.e.call("typing-continue", id=s["id"])
                    self.assertEqual(resumed["after"], tape[1:])
                else:
                    self.assertIsNone(header)
                    with self.assertRaises(EngineError):
                        self.e.call("typing-continue", id=s["id"])
                self.e.close()

    def test_corrupt_draft_is_not_treated_as_a_fresh_successful_continuation(self):
        s = self.e.call("typing-start", mode="English")
        self.key(s["after"][0])
        self.e.call("typing-suspend")
        self.e.close()
        file = self.profile / "TouchTypingStudio-QA" / "progress.xml"
        xml = ET.parse(file)
        xml.find("ClassicTypingDraft").text = '{"format":"classic-v1","id":"bad"}'
        xml.write(file, encoding="utf-8", xml_declaration=True)
        self.start_engine()
        self.assertIsNone(self.e.call("library")["typing"]["draft"])
        with self.assertRaises(EngineError):
            self.e.call("typing-continue")
        fresh = self.e.call("typing-start")
        self.assertEqual(fresh["progressDone"], 0)
        self.assertTrue(fresh["progressVisible"])


class SavedClassicDesktop(unittest.TestCase):
    """Use the production engine and the same explicit choice as the close dialog."""

    def setUp(self):
        home = self.enterContext(tempfile.TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home,
                                     NABIRASHKA_DEV_PROFILE=""))
        self.file = Path(home) / "TouchTypingStudio/progress.xml"

    def open(self):
        engine = Engine()
        self.addCleanup(engine.close)
        engine.call("configure", layout="EN", platform="linux", freshAttempts=True)
        return engine

    @staticmethod
    def saved(engine):
        return engine.call("library")["typing"]["savedClassic"]

    @staticmethod
    def target(item):
        return {"id": item["id"], "revision": item["revision"]}

    def begin(self, engine, cycles=2):
        state = engine.call("typing-start", mode="lesson:stamina-en-25", cycles=cycles, layout="EN")
        self.assertEqual((state["progressDone"], state["errors"], state["cycles"]), (0, 0, cycles))
        self.assertFalse(state["canSaveForLater"])
        return self.next_key(engine, state)

    @staticmethod
    def next_key(engine, state):
        return engine.call("typing-key", text=state["after"][0], layout="EN")

    def checkpoint(self, engine):
        before = engine.call("typing-state", layout="EN")
        self.assertTrue(before["canSaveForLater"])
        engine.call("typing-pause", layout="EN")
        engine.call("typing-suspend", layout="EN", saveForLater=True)
        self.assertIsNone(engine.call("typing-state"))
        item = self.saved(engine)
        self.assertEqual((item["id"], item["done"], item["total"]),
                         (before["id"], before["progressDone"], before["progressTotal"]))
        return item

    def test_two_cycles_resume_the_exact_course_target_and_finish_once(self):
        engine = self.open()
        state = self.begin(engine)
        first, second = state["cycleLengths"]
        # A first-cycle error must survive both the boundary and the relaunch.
        self.assertEqual(1, engine.call("typing-key", text="x", layout="EN")["progressDone"])
        for pos in range(2, first + 8):
            state = self.next_key(engine, state)
            self.assertEqual((pos, first + second, 1 if pos < first else 2),
                             (state["progressDone"], state["progressTotal"], state["cycle"]))
        item = self.checkpoint(engine)
        engine.close()
        root = ET.parse(self.file)
        self.assertEqual([], root.findall("Results/TypingResult"))
        checkpoint = json.loads(root.findtext("ClassicTypingDraft"))
        self.assertEqual(2, checkpoint["cycle"])
        self.assertEqual(first + 7, checkpoint["done"])
        self.assertEqual([first, second], [sum(map(len, group)) for group in checkpoint["plan"]["cycles"]])
        original = "".join(checkpoint["plan"]["cycles"][1])
        self.assertTrue(original[7:].startswith(state["after"]) and state["after"])
        later = self.open()
        self.assertEqual(item, self.saved(later))
        restored = later.call("typing-continue", layout="EN", **self.target(item))
        for field in ("id", "mode", "cycle", "cycles", "cycleLengths", "progressDone", "progressTotal",
                      "progressFraction", "after", "before", "errors", "expected", "round", "topMistakes"):
            self.assertEqual(state[field], restored[field], field)
        for char in original[7:]:
            self.assertEqual(char, restored["after"][0])
            restored = self.next_key(later, restored)
        self.assertTrue(restored["finished"])
        self.assertIsNone(self.saved(later))
        later.call("typing-stop")
        later.call("typing-stop")
        later.close()
        last = self.open()
        self.assertIsNone(self.saved(last))
        with self.assertRaises(EngineError):
            last.call("typing-continue", **self.target(item))
        single, = ET.parse(self.file).findall("Results/TypingResult")
        self.assertEqual((item["id"], "true", str(first + second), "1"),
                         tuple(single.findtext(k) for k in ("PracticeAttemptId", "Completed", "Count", "Errors")))

    def test_fresh_card_abandonment_and_explicit_removal_are_separate(self):
        first = self.open()
        self.begin(first, 1)
        item = self.checkpoint(first)
        first.close()
        later = self.open()
        new = self.begin(later, 1)
        self.assertNotEqual(item["id"], new["id"])
        later.call("typing-suspend")
        self.assertEqual(item, self.saved(later))
        with self.assertRaises(EngineError):
            later.call("typing-forget", id=item["id"])
        self.assertEqual(item, self.saved(later))
        self.assertEqual("ok", later.call("typing-forget", **self.target(item)))
        current = self.open()
        self.assertIsNone(self.saved(current))
        self.assertEqual([], current.call("library")["typingHistory"])

    def test_stale_card_cannot_erase_or_resume_a_newer_revision_of_the_same_attempt(self):
        first = self.open()
        self.begin(first)
        old = self.checkpoint(first)
        newer = self.open()
        state = newer.call("typing-continue", layout="EN", **self.target(old))
        self.next_key(newer, state)
        latest = self.checkpoint(newer)
        self.assertEqual(old["id"], latest["id"])
        self.assertNotEqual(old["revision"], latest["revision"])
        for action in ("typing-continue", "typing-forget"):
            with self.assertRaisesRegex(EngineError, "изменилось"):
                first.call(action, **self.target(old))
        self.assertEqual(latest, self.saved(self.open()))

    def test_a_legacy_mixed_exercise_keeps_its_slot_until_the_user_confirms_replacement(self):
        # Only the old protocol emits mixed-v1. Import its XML into a
        # separate, ordinary desktop profile before asking for a new save.
        root = self.file.parent.parent
        with patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=str(root)):
            old = Engine(verify=True)
            self.addCleanup(old.close)
            old.call("configure", layout="EN", platform="linux")
            state = old.call("typing-start", mode="Digits", layout="EN", cycles=1)
            self.assertEqual(self.next_key(old, state)["progressDone"], 1)
            old.call("typing-suspend")
            old.close()
        self.file.parent.mkdir(exist_ok=True)
        self.file.write_bytes((root / "TouchTypingStudio-QA/progress.xml").read_bytes())
        raw = ET.parse(self.file).findtext("ClassicTypingDraft")
        self.assertEqual(json.loads(raw)["format"], "mixed-v1")

        current = self.open()
        catalog = current.call("library")["typing"]
        self.assertIsNone(catalog["savedClassic"])
        revision = catalog["otherDraftRevision"]
        self.assertTrue(revision)
        self.begin(current)
        current.call("typing-suspend")
        self.assertEqual(ET.parse(self.file).findtext("ClassicTypingDraft"), raw)
        state = self.begin(current)
        with self.assertRaisesRegex(EngineError, "другое занятие"):
            current.call("typing-suspend", saveForLater=True)
        self.assertEqual(ET.parse(self.file).findtext("ClassicTypingDraft"), raw)
        current.call("typing-suspend", saveForLater=True, replaceRevision=revision)
        new = self.open().call("library")["typing"]
        self.assertIsNone(new["otherDraftRevision"])
        self.assertEqual(new["savedClassic"]["id"], state["id"])

    def test_cannot_replace_a_different_draft_without_confirming_the_exact_revision(self):
        engine = self.open()
        self.begin(engine)
        old = self.checkpoint(engine)
        state = self.begin(engine)
        with self.assertRaisesRegex(EngineError, "другое занятие"):
            engine.call("typing-suspend", saveForLater=True)
        self.assertEqual(old, self.saved(self.open()))
        engine.call("typing-suspend", saveForLater=True, replaceRevision=old["revision"])
        self.assertEqual(state["id"], self.saved(self.open())["id"])

    def test_old_window_cannot_checkpoint_over_a_completed_attempt_or_create_a_second_result(self):
        first = self.open()
        self.begin(first)
        item = self.checkpoint(first)
        other = self.open()
        for window in (first, other):
            state = window.call("typing-continue", layout="EN", **self.target(item))
            self.next_key(window, state)
        first.call("typing-stop")
        for attempt in range(2):
            with self.assertRaisesRegex(EngineError, "другом окне"):
                other.call("typing-suspend", saveForLater=True)
        other.call("typing-discard")
        current = self.open()
        self.assertIsNone(self.saved(current))
        self.assertEqual(1, len(current.call("library")["typingHistory"]))

    def test_failed_write_keeps_the_saved_plan_and_permits_an_exact_retry(self):
        engine = self.open()
        self.begin(engine)
        old = self.checkpoint(engine)
        state = engine.call("typing-continue", layout="EN", **self.target(old))
        self.next_key(engine, state)
        blocked = self.file.with_suffix(".xml.writing")
        blocked.mkdir()
        with self.assertRaisesRegex(EngineError, "Нет доступа для записи"):
            engine.call("typing-suspend", saveForLater=True)
        self.assertEqual(old, self.saved(self.open()))
        blocked.rmdir()
        current = self.checkpoint(engine)
        self.assertEqual(old["done"] + 1, current["done"])
        self.assertEqual(current, self.saved(self.open()))


if __name__ == "__main__":
    unittest.main()
