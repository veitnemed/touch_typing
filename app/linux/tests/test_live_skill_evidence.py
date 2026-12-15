"""Practice evidence through real user commands and on-disk XML, never an answer API."""
import re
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

    def recall(self, lesson="diagnostics", desktop="ubuntu"):
        return self.engine.call("selection-start", id=lesson, desktopProfile=desktop,
                                seed=417, verifyClock=True, practiceSeconds=600, recall=True)

    def test_unavailable_help_and_non_submitting_editor_keys_do_not_affect_a_clean_step(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                start = self.recall(desktop=desktop)
                self.engine.call("selection-pause")
                self.assertFalse(self.engine.call("selection-demo", session=start["session"]))
                self.engine.call("selection-resume")
                self.assertFalse(self.engine.call("selection-demo", session="stale"))
                for keys in (("LCtrl", "F1"), ("LShift", "F1"), ("RAlt", "F1"),
                             ("LCtrl", "F8"), ("LAlt", "F8"), ("F7",), ("Left",)):
                    current = self.tap(*keys)
                    self.assertEqual(("", 0, 0), (current["hint"], current["errors"], current["solved"]))
                    self.assertEqual(start["files"], current["files"])
                self.assertEqual(0, self.advance(50000)["practice"]["seconds"])
                self.tap("F8")
                issue = self.skills()["issue"]
                self.assertEqual((1, 0, 0, 0), tuple(issue[k] for k in ("independent", "assisted", "errors", "demos")))

    def test_closing_automatic_guidance_does_not_add_help_to_a_corrected_step(self):
        self.recall()
        self.tap(",")
        self.assertTrue(self.tap(",")["hint"])
        self.assertFalse(self.tap("F1")["hint"])
        self.tap("F8")
        issue = self.skills()["issue"]
        self.assertEqual((1, 2, 0, 0, "С исправлением"),
                         tuple(issue[k] for k in ("solved", "errors", "assisted", "independent", "stage")))
        self.assertEqual("2", self.rows()["ubuntu/issue"].get("Errors"))

    def test_untouched_finished_and_aided_rounds_have_distinct_evidence(self):
        empty = self.recall()
        report = self.finish()
        self.assertEqual((0, 0, 0, 0, None),
                         tuple(report[k] for k in ("solved", "errors", "accuracy", "independent", "suggestion")))
        self.assertFalse(self.path.exists())
        self.extend(empty)
        for help_kind in ("hint", "demo", None):
            with self.subTest(help=help_kind):
                start = self.recall()
                if help_kind == "hint":
                    self.assertTrue(self.tap("F1")["hint"])
                    self.assertFalse(self.tap("F1")["hint"])
                if help_kind == "demo":
                    for _ in range(2):
                        self.assertTrue(self.engine.call("selection-demo", session=start["session"])["steps"])
                    self.engine.call("selection-demo-end", session=start["session"])
                self.complete_round(start)
                report = self.finish()
                issue = next(row for row in report["skills"] if row["id"] == "issue")
                self.assertEqual((20, 0, 100, int(help_kind is None)),
                                 tuple(report[k] for k in ("solved", "errors", "accuracy", "independent")))
                self.assertEqual(int(help_kind is not None), issue["assisted"])
                self.assertEqual(int(help_kind == "demo"), issue["demos"])

    def test_an_unfinished_failure_survives_save_retry_and_loses_priority_after_clean_steps(self):
        start = self.recall()
        failed = self.tap(",")
        self.assertEqual((0, 1, start["files"]), (failed["solved"], failed["errors"], failed["files"]))
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        report = self.finish()
        self.assertTrue(report["saveError"])
        self.path.rmdir()
        saved = self.engine.call("selection-result")["practice"]
        self.assertEqual(saved, self.engine.call("selection-result")["practice"])
        self.assertEqual((0, 1, 0), tuple(saved[k] for k in ("solved", "errors", "accuracy")))
        self.assertEqual("field-code-07", saved["suggestion"]["id"])
        self.assertEqual("Переход между ошибками", saved["suggestion"]["title"])
        self.assertEqual(("0", "1", "0"), tuple(self.rows()["ubuntu/issue"].get(k)
                                                  for k in ("Solved", "Errors", "Independent")))
        self.extend(start)
        self.tap("F8")
        corrected = self.skills()["issue"]
        self.assertEqual((1, 1, 0, 0), tuple(corrected[k] for k in ("solved", "errors", "assisted", "independent")))
        self.extend(start)
        for steps in range(2):
            state = self.engine.call("selection-state")
            for _ in range(2):
                for chord in flow.gestures(state, "ubuntu"):
                    state = self.tap(*chord.split("+"))
            report = self.finish()
            self.assertEqual(1, report["errors"])
            self.assertEqual(steps == 0, report["suggestion"] is not None)
            self.extend(start)
        row = self.rows()["ubuntu/issue"]
        self.assertEqual(("3", "1", "2", "2"), tuple(row.get(k) for k in ("Solved", "Errors", "Independent", "Streak")))
        self.assertIsNone(ElementTree.parse(self.path).find("EditorLessonBests"))

    def test_browser_noop_click_and_modified_help_differ_from_revealed_help(self):
        for bare in (False, True):
            with self.subTest(bare=bare):
                start = self.recall("field-chrome-01")
                title, hour = re.search(r"· «([^»]+)» после (\d+):00", start["task"]).groups()
                self.tap("LCtrl", "2")
                selected = self.tap("Home")
                match, = [i for i, (_, movie, time) in enumerate(selected["rows"])
                          if movie == title and int(time[:2]) > int(hour)]
                for _ in range(match):
                    selected = self.tap("Down")
                self.assertEqual(match, selected["cursor"])
                same = self.engine.call("selection-pointer", session=selected["session"], source="field-page",
                                        action="select", index=selected["cursor"])
                self.assertEqual(selected["cursor"], same["cursor"])
                hint = self.tap("F1") if bare else self.tap("LCtrl", "F1")
                self.assertEqual(bare, bool(hint["hint"]))
                for keys in (("Enter",), ("LCtrl", "L"), ("LCtrl", "C"), ("LCtrl", "1"), ("LCtrl", "V"), ("Enter",)):
                    self.tap(*keys)
                url = self.skills()["url"]
                self.assertEqual((1, 0, int(bare), int(not bare)),
                                 tuple(url[k] for k in ("solved", "errors", "assisted", "independent")))

    def test_notebook_pointer_only_assists_if_focus_or_caret_changes(self):
        for action in ("unmoved-caret", "enter-editor", "run-markdown"):
            with self.subTest(action=action):
                state = self.recall("night-express")
                if action == "unmoved-caret":
                    state = self.tap("Enter")
                if action == "run-markdown":
                    self.tap("B")
                    state = self.tap("M")
                book = state["notebook"]
                index = book["selected"]
                result = self.engine.call("selection-pointer", session=state["session"], source="notebook",
                                          action="run" if action == "run-markdown" else "edit",
                                          cell=index, cellId=book["cells"][index]["id"], offset=book["caret"])
                if action == "run-markdown":
                    self.assertEqual(book, result["notebook"])
                    self.tap("Up")
                else:
                    self.assertTrue(result["notebook"]["editing"])
                self.tap("LCtrl", "Enter")
                run = self.skills()["run"]
                self.assertEqual((1, int(action == "enter-editor"), int(action != "enter-editor")),
                                 tuple(run[k] for k in ("solved", "assisted", "independent")))

    def test_terminal_counts_help_from_the_menu_and_the_help_command_only_when_shown(self):
        for action in ("modified-key", "menu-dismiss", "menu-help", "help-command"):
            with self.subTest(action=action):
                start = self.recall("field-basics-01")

                def point(command, **payload):
                    return self.engine.call("selection-pointer", session=start["session"],
                                            source="terminal", action=command, **payload)

                if action == "modified-key":
                    self.assertFalse(self.tap("LCtrl", "F1")["coach"]["command"])
                elif action == "menu-dismiss":
                    point("menu")
                    self.assertFalse(point("dismiss")["coach"]["command"])
                elif action == "menu-help":
                    opened = point("menu")
                    choices = opened["scene"]["terminalWindow"]["rows"]
                    option = next(i for i, row in enumerate(choices) if row["shortcut"] == "F1")
                    self.assertEqual("pwd", point("option", id=str(option))["coach"]["command"])
                else:
                    for key in "HELP":
                        self.tap(key)
                    self.assertEqual("pwd", self.tap("Enter")["coach"]["command"])
                for key in "PWD":
                    self.tap(key)
                self.tap("Enter")
                result = self.skills()["location"]
                seen = action in ("menu-help", "help-command")
                self.assertEqual((1, 0, int(seen), int(not seen)),
                                 tuple(result[k] for k in ("solved", "errors", "assisted", "independent")))

    def test_source_of_help_explains_a_correct_result_without_counting_a_demo_twice(self):
        for origin in ("manual", "demo", "both", "none", "corrected"):
            with self.subTest(origin=origin):
                session = self.recall()
                if origin in ("manual", "both"):
                    self.tap("F1")
                if origin in ("demo", "both"):
                    for _ in range(2):
                        self.engine.call("selection-demo", session=session["session"])
                    self.engine.call("selection-demo-end", session=session["session"])
                if origin == "corrected":
                    self.tap(",")
                self.tap("F8")
                result = self.finish()
                row = result["skills"][0]
                self.assertEqual(int(origin in ("both", "demo")), row["withDemo"])
                self.assertEqual(row["withDemo"], row["demos"])
                self.assertEqual(int(origin == "manual"), row["withHint"])
                self.assertEqual(int(origin == "none"), row["independent"])
                self.assertEqual(int(origin == "corrected"), row["corrected"])
                self.assertEqual(row["assisted"], row["withHint"] + row["withDemo"])
                self.assertEqual(1, row["independent"] + row["corrected"] + row["assisted"])
                self.assertEqual(50 if origin == "corrected" else 100, result["accuracy"])
                reason = (result.get("suggestion") or {}).get("reason")
                self.assertEqual({"manual": "hint", "demo": "demo", "both": "demo", "corrected": "error"}.get(origin), reason)

                observation = result["takeaway"]
                if origin == "none":
                    self.assertIsNone(observation)
                else:
                    self.assertEqual((row["id"], row["title"], reason),
                                     tuple(observation[k] for k in ("ability", "title", "reason")))
                    self.assertEqual(observation["ability"], result["suggestion"]["ability"])
                    self.assertTrue(observation["text"])

    def test_result_uses_one_named_skill_instead_of_summing_related_operations(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                s = self.recall(desktop=desktop)
                self.assertIsNone(s["practice"]["takeaway"])
                for key in ("F8", ",", "F8"):
                    self.advance(300)
                    self.assertIsNone(self.tap(key)["practice"]["takeaway"])
                outcome = self.finish()
                thought = outcome["takeaway"]
                self.assertEqual(("issue", "clean"), (thought["ability"], thought["reason"]))
                self.assertEqual(3, outcome["solved"])
                self.assertIn("серия", thought["text"])
                self.assertIn("2", thought["text"])
                self.assertIn("2 из 2", next(r for r in outcome["skills"] if r["id"] == "issue")["detail"])
                self.assertTrue(all(r["detail"] for r in outcome["skills"]))
                self.assertNotIn("3", thought["text"])
                self.assertIsNone(outcome["suggestion"])
                self.assertIsNone(self.extend(s)["practice"]["takeaway"])
                self.tap("F1")
                self.tap("LCtrl", "Home")
                self.tap("F8")
                self.tap(",")
                review = self.finish()
                self.assertEqual(("fix", "hint"), (review["takeaway"]["ability"], review["takeaway"]["reason"]))
                self.assertEqual("fix", review["suggestion"]["ability"])
                self.assertEqual(100, review["accuracy"])
                self.assertEqual(review, self.finish())

    def test_personal_run_requires_consecutive_unaided_uses_in_this_practice(self):
        for divider in ("mistake", "demo", "hint"):
            with self.subTest(divider=divider):
                s = self.recall()
                self.tap("F8")
                self.tap(",")
                if divider == "demo":
                    self.engine.call("selection-demo", session=s["session"])
                    self.engine.call("selection-demo-end", session=s["session"])
                else:
                    self.tap("F1" if divider == "hint" else ",")
                state = self.engine.call("selection-state")
                for _ in range(5):
                    for chord in flow.gestures(state, "ubuntu"):
                        state = self.tap(*chord.split("+"))
                report = self.finish()
                issue = next(r for r in report["skills"] if r["id"] == "issue")
                self.assertEqual((3, 4), (issue["independent"], issue["solved"]))
                self.assertIn("3 из 4", issue["detail"])
                # Fixes had a clean series of three, jumps only two.
                self.assertEqual(("clean", "fix"), (report["takeaway"]["reason"], report["takeaway"]["ability"]))
                self.assertIn("3", report["takeaway"]["text"])
                self.assertIn("«" + report["takeaway"]["title"] + "»", report["takeaway"]["text"])
                self.assertIsNone(report["suggestion"])

    def test_visible_example_is_not_a_request_for_help_or_a_mouse_action(self):
        self.begin("field-basics-01")
        for key in ("P", "W", "D", "Enter"):
            self.tap(key)
        p = self.finish()
        skill = p["skills"][0]
        self.assertEqual((1, 0, 0, 0), tuple(skill[k] for k in ("guided", "withHint", "withPointer", "withDemo")))
        self.assertEqual("example", p["suggestion"]["reason"])
        self.assertEqual("example", p["takeaway"]["reason"])
        self.assertIn("образец", p["takeaway"]["text"])
        self.assertEqual(skill["id"], p["suggestion"]["ability"])

    def test_early_result_has_exact_active_time_and_distinguishes_timeout(self):
        s = self.begin()
        self.assertEqual(0, self.advance(23000)["practice"]["activeMilliseconds"])
        self.tap("F8")
        self.advance(217)
        self.engine.call("selection-pause")
        self.advance(14000)
        early = self.finish()
        self.assertEqual(("user", 217, 0), tuple(early[k] for k in ("endReason", "activeMilliseconds", "seconds")))
        self.extend(s)
        timed = self.advance(630000)["practice"]
        self.assertEqual(("time", 600000, 600), tuple(timed[k] for k in ("endReason", "activeMilliseconds", "seconds")))
        self.assertEqual("1", self.rows()["ubuntu/issue"].get("Solved"))

    def test_idle_end_and_preview_alone_never_count_and_never_write_a_profile(self):
        current = self.begin()
        with self.assertRaises(EngineError):
            self.extend(current)
        self.tap("F1")
        self.assertTrue(self.engine.call("selection-demo")["steps"])
        self.advance(50000)
        final = self.finish()
        self.assertEqual((0, 0, None), (final["solved"], final["seconds"], final["suggestion"]))
        self.assertFalse(final["skillsSaved"])
        self.assertIsNone(final["takeaway"])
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
        self.assertFalse(p["canExtend"] or p["suggestion"] or p["takeaway"])
        self.assertFalse(p["skillsSaved"])
        with self.assertRaises(EngineError):
            self.extend(s)
        failed_again = self.engine.call("selection-result")
        self.assertTrue(failed_again["practice"]["saveError"])
        self.assertFalse(failed_again["practice"]["skillsSaved"])
        self.path.rmdir()
        saved = self.engine.call("selection-result")
        self.assertFalse(saved["practice"]["saveError"])
        self.assertTrue(saved["practice"]["skillsSaved"])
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
        for index, key in enumerate(("F8", ",", ",", "F8", ",")):
            self.advance(400)
            if index == 4:
                self.tap("LCtrl", "Home")
                self.tap("F8")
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
            second = self.complete_round(start, delay=800, per_task=True)
            self.complete_round(second, delay=800, per_task=True)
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

    def test_failed_finish_keeps_the_only_copy_until_retry_or_confirmed_discard(self):
        failed = self.begin()
        self.tap("F8")
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        self.assertTrue(self.finish()["saveError"])
        keep = self.engine.call("selection-state")
        for payload in ({}, {"discardUnsaved": True}, {"session": failed["session"], "discardUnsaved": False},
                        {"session": failed["session"], "discardUnsaved": "true"},
                        {"session": failed["session"] + "x", "discardUnsaved": True}):
            with self.assertRaises(EngineError):
                self.engine.call("selection-leave", **payload)
            self.assertEqual(keep, self.engine.call("selection-state"))
        for lesson in ("diagnostics", "field-chrome-01", "night-express"):
            with self.assertRaises(EngineError):
                self.begin(lesson=lesson)
            self.assertEqual(keep, self.engine.call("selection-state"))
        self.path.rmdir()
        # Even if the disk recovers, the action must happen in the original result context.
        with self.assertRaises(EngineError):
            self.begin()
        retry = self.engine.call("selection-result")
        self.assertEqual(failed["session"], retry["session"])
        self.assertEqual(1, retry["practice"]["solved"])
        self.assertFalse(retry["practice"]["saveError"])
        self.assertEqual(retry, self.engine.call("selection-result"))
        self.assertNotEqual(failed["session"], self.begin()["session"])
        self.assertEqual("1", self.rows()["ubuntu/issue"].get("Solved"))

    def test_one_failed_round_cannot_be_dismissed_by_an_old_result(self):
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        for duration in (600, 0):
            previous = self.begin(duration=duration)
            completed = previous
            for _ in range(20):
                for chord in flow.gestures(completed, "ubuntu"):
                    completed = self.tap(*chord.split("+"))
            self.assertTrue(completed["finished"])
            self.assertTrue(completed["report"]["saveError"])
            for i in range(2):
                with self.assertRaises(EngineError):
                    self.begin(duration=duration)
                with self.assertRaises(EngineError):
                    self.engine.call("selection-leave")
                self.assertEqual(completed["session"], self.engine.call("selection-result")["session"])
            self.assertTrue(self.engine.call("selection-leave", session=previous["session"], discardUnsaved=True))
            with self.assertRaises(EngineError):
                self.engine.call("selection-state")
        self.path.rmdir()
        self.assertFalse(self.path.exists())
        self.begin()
        self.assertEqual([], self.finish()["skills"])
