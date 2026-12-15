"""Context and data checks through the public keyboard protocol of Live."""
import re
from unittest import main

import test_field_assignments as routes
from test_field_assignments import labels, guided
from test_selection_live import EditorCase


def window(state):
    return next(w for w in state["scene"]["windows"] if w["active"])


class PrecisionNavigation(EditorCase):
    begin = routes.FieldAssignments.begin
    gesture = routes.FieldAssignments.gesture
    keys = routes.FieldAssignments.keys

    def until_goal(self, state, target):
        for _ in range(60):
            if state["solved"] == target:
                return state
            state = self.keys(*guided(state))
        self.fail((target, state["task"], state["feedback"]))

    def test_tab_search_needs_narrowed_results_and_the_chosen_site(self):
        for platform in ("ubuntu", "windows"):
            with self.subTest(platform=platform):
                state = self.begin("chrome-03", platform)
                target = state["task"].split()[-1].removesuffix(".")
                n = next(i+1 for i, t in enumerate(state["tabs"]) if target in t["path"])
                self.assertEqual(0, self.gesture("LCtrl+" + str(n))["solved"])
                direct = self.keys("LCtrl+LShift+A", "Enter")
                self.assertEqual((0, 0), (direct["solved"], direct["errors"]))
                none = self.keys("LCtrl+LShift+A", *labels("missing"), "Enter")
                self.assertEqual((0, "tabs"), (none["solved"], none["field"]))
                self.assertIn("нет", none["feedback"])
                wrong = self.keys("LCtrl+A", *labels("rates.test"), "Enter")
                self.assertTrue(wrong["failed"])
                self.assertEqual((0, 1), (wrong["solved"], wrong["errors"]))
                good = self.keys("LCtrl+LShift+A", *labels(target), "Enter")
                self.assertEqual((1, "", 1), (good["solved"], good["field"], good["errors"]))
                self.assertIn(target, good["tabs"][good["active"]]["path"])

    def test_history_result_must_come_from_history(self):
        start = self.begin("chrome-07")
        target = start["task"].split()[-1].removesuffix(".")
        direct = self.keys("LCtrl+T", *labels(target), "Enter")
        self.assertEqual(0, direct["solved"])
        self.assertTrue(direct["detail"])
        self.assertEqual(0, self.keys("LCtrl+H", *labels("unknown"), "Enter")["solved"])
        result = self.keys("LCtrl+A", *labels(target), *(["Tab"] * 5), "Enter")
        self.assertEqual(1, result["solved"])
        self.assertTrue(result["detail"])
        self.assertIn(target, window(result)["url"])

    def test_goto_validates_coordinates_and_definition_restores_the_exact_selection(self):
        for platform in ("ubuntu", "windows"):
            with self.subTest(platform=platform):
                self.begin("code-04", platform)
                source = window(self.gesture("LAlt+3"))
                text = source["body"]
                call = re.search(r"total = (duration_\d+)\(\)", text)
                start, end = call.span(1)
                row = text[:start].count("\n") + 1
                col = start - text.rfind("\n", 0, start)
                for bad in ("0", "999999999999", f"{row}:0", f"{row}:99", f"{row}:4:2"):
                    state = self.keys("LCtrl+G", *labels(bad), "Enter")
                    self.assertEqual(("line", 0), (state["field"], state["solved"]), bad)
                    self.assertEqual(source["bodyCursor"], window(state)["bodyCursor"])
                    self.tap("Esc")
                state = self.keys("LCtrl+G", *labels(f"{row}:{col}"), "Enter", "LCtrl+LShift+Right")
                self.assertEqual((start, end), (window(state)["bodyAnchor"], window(state)["bodyCursor"]))
                self.assertEqual(0, self.keys("LCtrl+F", "F12")["solved"])
                jumped = self.keys("Esc", "F12")
                self.assertEqual(1, jumped["solved"])
                self.assertIn("duration.py", jumped["tabs"][jumped["active"]]["title"])
                step = self.until_goal(jumped, 2)
                self.assertIn("Вернитесь", step["task"])
                back, wrong = ("LAlt+Left", "LCtrl+LAlt+-") if platform == "windows" else ("LCtrl+LAlt+-", "LAlt+Left")
                self.assertEqual(2, self.gesture(wrong)["solved"])
                returned = self.gesture(back)
                self.assertEqual((3, 0), (returned["solved"], returned["errors"]))
                self.assertEqual((start, end), (window(returned)["bodyAnchor"], window(returned)["bodyCursor"]))

    def test_f3_visits_two_matches_even_when_they_share_a_line(self):
        self.begin("code-04")
        source = self.keys("LAlt+3", "LCtrl+F", *labels("duration"), "Esc")
        w = window(source)
        offsets = [m.start() for m in re.finditer("duration", w["body"])]
        self.assertGreaterEqual(len(offsets), 3)
        self.assertNotIn("\n", w["body"][offsets[0]:offsets[1]])
        for i in [*range(len(offsets)), 0]:
            page = window(source)
            self.assertEqual((offsets[i], offsets[i]+8), (page["bodyAnchor"], page["bodyCursor"]))
            source = self.tap("F3")
        self.assertEqual(offsets[0], window(self.gesture("LShift+F3"))["bodyAnchor"])

    def test_diagnostics_require_exact_mark_and_undo_restores_both_data_and_score(self):
        opened = self.begin("code-07", seed=12)
        self.assertTrue(window(opened)["url"].endswith("brief.md"))
        self.assertEqual(opened["scene"], self.keys("LCtrl+F8")["scene"])
        marked = self.tap("F8")
        self.assertEqual((1, 0), (marked["solved"], marked["errors"]))
        original = window(marked)
        second = window(self.tap("F8"))
        self.assertEqual(original["url"], second["url"])
        self.assertGreater(second["bodyCursor"], original["bodyCursor"])
        other = self.tap("F8")
        self.assertEqual((1, 0), (other["solved"], other["errors"]))
        self.assertNotEqual(original["url"], window(other)["url"])
        self.assertEqual(second["bodyCursor"], window(self.keys("LShift+F8"))["bodyCursor"])
        self.assertEqual(original["bodyCursor"], window(self.keys("LShift+F8"))["bodyCursor"])
        for chord in ("LCtrl+S", "Left", ",", "F8", "."):
            state = self.gesture(chord)
            self.assertEqual(1, state["solved"])
            self.assertEqual(original["body"], window(state)["body"])
        self.assertEqual(2, state["errors"])
        fixed = self.tap(",")
        pos = original["bodyCursor"]
        self.assertEqual(2, fixed["solved"])
        self.assertEqual(original["body"][:pos] + "," + original["body"][pos:], window(fixed)["body"])
        undone = self.gesture("LCtrl+Z")
        self.assertEqual(1, undone["solved"])
        self.assertEqual(original["body"], window(undone)["body"])
        self.assertEqual(pos, window(undone)["bodyCursor"])
        self.assertEqual(2, self.tap(",")["solved"])
        self.assertTrue(self.until_goal(self.engine.call("selection-state"), fixed["total"])["saved"])

    def test_move_line_requires_correct_direction_and_focus(self):
        self.begin("code-08")
        selected = self.keys("LAlt+2", "LCtrl+G", "1", "Enter")
        text = window(selected)["body"].splitlines()
        at = text.index("Договориться о встрече")
        self.assertEqual(0, self.gesture("LAlt+Up")["solved"])
        wrong = self.keys("LCtrl+G", *labels(str(at + 1)), "Enter", "End", "LAlt+Down")
        self.assertEqual((0, text), (wrong["solved"], window(wrong)["body"].splitlines()))
        moved = self.gesture("LAlt+Up")
        expect = list(text)
        expect[at-1], expect[at] = expect[at], expect[at-1]
        self.assertEqual((1, expect), (moved["solved"], window(moved)["body"].splitlines()))
        elsewhere = self.keys("LAlt+3", "LCtrl+Z")
        self.assertEqual(1, elsewhere["solved"])
        undone = self.keys("LAlt+2", "LCtrl+Z")
        self.assertEqual((0, text), (undone["solved"], window(undone)["body"].splitlines()))
        self.assertEqual(1, self.gesture("LAlt+Up")["solved"])

    def test_paste_preserves_header_and_cannot_reuse_consumed_clip(self):
        state = self.begin("code-06")
        for _ in range(20):
            if state["clipboard"] and state["active"] == 0:
                break
            state = self.keys(*guided(state))
        clip = state["clipboard"]
        self.assertTrue(clip)
        body = window(state)["body"]
        bad = self.keys("LCtrl+Home", "LCtrl+V")
        self.assertEqual((0, 1, body), (bad["solved"], bad["errors"], window(bad)["body"]))
        good = self.keys("LCtrl+End", "LCtrl+V")
        self.assertEqual(body + clip + "\n", window(good)["body"])
        self.assertEqual(1, self.gesture("LCtrl+V")["solved"])
        undone = self.gesture("LCtrl+Z")
        self.assertEqual((0, clip, body), (undone["solved"], undone["clipboard"], window(undone)["body"]))
        self.assertEqual(1, self.gesture("LCtrl+V")["solved"])


if __name__ == "__main__":
    main()
