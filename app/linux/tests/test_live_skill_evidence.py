"""Practice evidence through real user commands and on-disk XML, never an answer API."""
from xml.etree import ElementTree

from platform_linux import EngineError
import test_live_practice_flow as flow
from test_selection_live import EditorCase, source_gestures


class SkillEvidence(EditorCase):
    begin = flow.PracticeFlow.begin
    complete_round = flow.PracticeFlow.complete_round

    def finish(self):
        return self.engine.call("selection-finish")["practice"]

    def extend(self, state):
        return self.engine.call("selection-extend", session=state["session"])

    def rows(self):
        rows = ElementTree.parse(self.path).findall("./LiveSkills/LiveSkillRecord")
        self.assertEqual(len(rows), len({r.get("Key") for r in rows}))
        return {r.get("Key"): r for r in rows}

    def skills(self):
        return {r["id"]: r for r in self.finish()["skills"]}

    def test_idle_end_and_preview_alone_never_count_and_never_write_a_profile(self):
        current = self.begin()
        with self.assertRaises(EngineError):
            self.extend(current)
        self.tap("F1")
        self.assertTrue(self.engine.call("selection-demo")["steps"])
        self.advance(50000)
        final = self.finish()
        self.assertEqual((0, 0, None), (final["solved"], final["seconds"], final["suggestion"]))
        [row] = final["skills"]
        self.assertEqual((1, 0, 0, 0), (row["demos"], row["solved"], row["assisted"], row["independent"]))
        self.assertFalse(self.path.exists())
        self.assertFalse(self.extend(current)["practice"]["running"])
        self.tap("F8")
        self.assertEqual(1, self.skills()["issue"]["assisted"])

    def test_review_uses_actual_plan_and_freezes_the_exact_input_when_ending_early(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                s = self.begin("field-basics-01", desktop=desktop)
                for key in ["P", "W", "D", "Enter", "L"]:
                    self.tap(key)
                focused = self.tap("Home")
                self.advance(2123)
                p = self.finish()
                self.assertEqual((598, 1, True), (p["remaining"], p["solved"], p["canExtend"]))
                self.assertEqual(1, p["skills"][0]["assisted"])
                self.assertNotEqual(s["lessonId"], p["suggestion"]["id"])
                self.assertEqual(p["skills"][0]["title"], p["suggestion"]["skill"])
                self.assertEqual(p, self.advance(999999)["practice"])
                with self.assertRaises(EngineError):
                    self.engine.call("selection-extend", session="stale")
                resumed = self.extend(s)
                for field in ("session", "input", "caret", "task", "history", "solved"):
                    self.assertEqual(focused[field], resumed[field], field)
                self.assertTrue(resumed["practice"]["running"])
                self.assertEqual(598, resumed["practice"]["remaining"])
                self.assertEqual(p, self.finish())
                next_ = self.engine.call("selection-start", id=p["suggestion"]["id"],
                                         desktopProfile=desktop, practiceSeconds=600,
                                         verifyClock=True, recall=True, seed=18)
                self.assertTrue(next_["coach"]["recall"])
                self.assertFalse(next_["coach"]["guided"] or next_["coach"]["command"])
                self.assertFalse(self.advance(40000)["practice"]["running"])
                self.assertTrue(self.tap("F1")["coach"]["guided"])
                self.assertTrue(self.rows()[desktop + "/location"] is not None)

    def test_expiry_and_repeated_extension_do_not_duplicate_actions_or_time(self):
        start = self.begin()
        self.tap("F8")
        self.advance(1000)
        self.tap(",")
        for interval in (1, 2, 3):
            s = self.advance(900000)
            p = s["practice"]
            self.assertEqual((600 * interval, 0, 2), (p["seconds"], p["remaining"], p["solved"]))
            self.assertTrue(p["done"] and p["canExtend"])
            self.assertEqual(1, int(self.rows()["ubuntu/issue"].get("Solved")))
            resumed = self.extend(start)
            self.assertEqual((600 * interval, 600, 2), tuple(resumed["practice"][k] for k in
                             ("seconds", "remaining", "solved")))
            self.assertFalse(resumed["finished"] or resumed["paused"])
            self.assertEqual(s["files"], resumed["files"])
            with self.assertRaises(EngineError):
                self.extend(start)
        self.tap("F8")
        self.assertEqual(2, self.skills()["issue"]["independent"])
        self.assertEqual("2", self.rows()["ubuntu/issue"].get("Solved"))
        self.assertIsNone(ElementTree.parse(self.path).find("EditorLessonBests"))

    def test_failed_partial_save_then_retry_is_idempotent(self):
        s = self.begin()
        self.tap("F8")
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        p = self.finish()
        self.assertTrue(p["saveError"])
        self.assertNotIn(str(self.data), p["saveError"])
        self.assertFalse(p["canExtend"] or p["suggestion"])
        with self.assertRaises(EngineError):
            self.extend(s)
        failed_again = self.engine.call("selection-result")
        self.assertTrue(failed_again["practice"]["saveError"])
        self.path.rmdir()
        saved = self.engine.call("selection-result")
        self.assertFalse(saved["practice"]["saveError"])
        self.assertEqual(saved, self.engine.call("selection-result"))
        self.assertEqual("1", self.rows()["ubuntu/issue"].get("Solved"))
        self.extend(s)
        self.tap(",")
        self.assertEqual(2, self.finish()["solved"])
        self.assertEqual("1", self.rows()["ubuntu/issue"].get("Solved"))
        self.assertEqual("1", self.rows()["ubuntu/fix"].get("Solved"))

    def test_assembly_records_confirmed_operations_once_per_real_transfer(self):
        state = self.begin("selection-tabs")
        for chord in source_gestures(state):
            self.tap(*chord.split("+"))
        self.tap("LCtrl", "C")
        self.assertFalse(self.finish()["skills"])
        self.extend(state)
        self.tap("LCtrl", "Tab")
        self.tap("RCtrl", "V")
        skills = self.skills()
        self.assertEqual({"transfer", "copy", "select", "switch"}, set(skills))
        self.assertTrue(all(row["solved"] == row["independent"] == 1 for row in skills.values()))
        self.assertNotIn("source.py", self.path.read_text())

    def test_assistance_is_scoped_to_its_target_and_independence_requires_first_try(self):
        state = self.begin()
        self.engine.call("selection-demo")
        self.engine.call("selection-demo-end", session=state["session"])
        for key in ("F8", ",", ",", "F8", ","):
            self.advance(400)
            self.tap(key)
        skills = self.skills()
        self.assertEqual((2, 1, 1, 1, 0), tuple(skills["issue"][k] for k in
                         ("solved", "demos", "assisted", "errors", "independent")))
        self.assertEqual(2, skills["fix"]["independent"])
        self.assertAlmostEqual(0.4, skills["fix"]["medianSeconds"])
        self.assertEqual("field-code-07", self.finish()["suggestion"]["id"])

    def test_real_repeats_need_fresh_material_and_a_new_run_for_stability(self):
        for run in (0, 1):
            start = self.begin(seed=13 + run)
            second = self.complete_round(start, delay=800)
            self.complete_round(second, delay=800)
            skills = self.skills()
            for row in skills.values():
                self.assertEqual(20, row["independent"])
                self.assertGreaterEqual(row["transfer"], 7)
                self.assertEqual(run, row["returning"])
                self.assertEqual(run > 0, row["stage"] == "Стабильно")
                self.assertAlmostEqual(0.8, row["medianSeconds"])
                record = self.rows()["ubuntu/" + row["id"]]
                self.assertEqual(8, len(record.findall("Time")))
                self.assertEqual(str((run + 1) * 20), record.get("Independent"))
        self.begin(desktop="windows")
        self.tap("F8")
        self.assertFalse(self.skills()["issue"]["returning"])
        self.assertEqual("40", self.rows()["ubuntu/issue"].get("Solved"))
        self.assertEqual("1", self.rows()["windows/issue"].get("Solved"))

    def test_two_engines_do_not_clobber_each_other(self):
        self.begin()
        self.tap("F8")
        other = self.open()
        other.call("selection-start", id="diagnostics", seed=21, practiceSeconds=600,
                   desktopProfile="ubuntu", verifyClock=True)
        other.call("selection-key", key="F8", pressed=True, repeat=False)
        self.finish()
        other.call("selection-finish")
        self.assertEqual("2", self.rows()["ubuntu/issue"].get("Solved"))
