"""Check the staged workday and practice circuits through their live protocol."""
import unittest

import test_field_assignments as assignments
from test_selection_live import EditorCase


class SignalShiftTests(EditorCase):
    def mail(self, state):
        active = next(window for window in state["scene"]["windows"] if window["active"])
        return active["fieldPage"]["mail"]

    def step(self, state):
        solved = state["solved"]
        for _ in range(25):
            for chord in assignments.guided(state):
                state = assignments.FieldAssignments.gesture(self, chord)
            self.assertFalse(state["errors"], (state["task"], state["feedback"]))
            if state["solved"] > solved:
                self.assertEqual(solved + 1, state["solved"])
                return state
        self.fail((state["task"], state["hint"], state["feedback"]))

    def show(self, state, fallback):
        demo = self.engine.call("selection-demo", windowFallback=fallback)
        frames = demo["steps"]
        self.assertTrue(demo["objective"] and 3 <= len(frames) <= 16)
        start, end = (frames[i]["state"] for i in (0, -1))
        self.assertEqual((state["task"], state["cue"], state["solved"]),
                         (start["task"], start["cue"], start["solved"]))
        self.assertNotEqual(state["session"], start["session"])
        self.assertEqual(state["solved"] + 1, end["solved"])
        self.assertFalse(end["errors"])
        self.assertEqual(state, self.advance(500))
        self.assertEqual(state, self.engine.call("selection-demo-end", session=state["session"]))
        return end

    def test_workday_and_circuits_complete_with_staged_deliverables(self):
        for desktop in ("ubuntu", "windows"):
            catalog = self.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)
            known_titles = set()
            for group in ("workday", "circle"):
                cards = next(module["assignments"] for module in catalog["classes"] if module["id"] == group)
                self.assertEqual([f"field-{group}-{i:02}" for i in range(1, 11)], [card["id"] for card in cards])
                for card in cards:
                    with self.subTest(id=card["id"], desktop=desktop):
                        self.assertNotIn(card["title"], known_titles)
                        known_titles.add(card["title"])
                        self.assertTrue(0 < len(card["skill"]) <= 32)
                        self.assertNotRegex(card["skill"], r"Ctrl|Alt|Shift|F\d")
                        for seed in (13, 2, -2147483648):
                            state = self.engine.call("selection-start", id=card["id"], desktopProfile=desktop,
                                                     seed=seed, verifyClock=True)
                            self.assertEqual(card["total"], state["total"])
                            stage_count = state["cue"]["phases"]
                            self.assertTrue(2 <= stage_count <= 4)
                            phases = {}
                            while not state["finished"]:
                                cue = state["cue"]
                                self.assertEqual(card["skill"], cue["skill"])
                                self.assertTrue(0 < len(cue["label"]) <= 24 and cue["focus"])
                                stage = phases.setdefault(cue["phase"], [])
                                stage.append(cue["label"])
                                if seed == 13:
                                    demo = self.show(state, desktop == "windows" and state["solved"] % 2 == 1)
                                self.advance(250)
                                state = self.step(state)
                                if seed == 13:
                                    self.assertEqual((demo["rows"], demo["cue"]), (state["rows"], state["cue"]))
                            self.assertEqual(list(range(1, stage_count + 1)), list(phases))
                            self.assertTrue(all(len(set(labels)) == 1 for labels in phases.values()))
                            self.assertEqual(stage_count, len({labels[0] for labels in phases.values()}))
                            if group == "circle":
                                if card["id"] == "field-circle-04":
                                    self.assertEqual([2, 2, 2, 3], [len(group) for group in phases.values()])
                                elif card["id"] == "field-circle-06":
                                    self.assertEqual([4, 4, 5], [len(group) for group in phases.values()])
                                else:
                                    self.assertEqual(3, stage_count)
                                    self.assertTrue(all(2 <= len(labels) <= 4 for labels in phases.values()))
                            self.assertTrue(state["saved"] and state["seconds"] > 0 and state["feedback"])
                            mail = self.mail(state)
                            self.assertTrue(mail["address"].endswith(".test"))
                            self.assertTrue(mail["sent"])
                            self.assertTrue(mail["to"] and mail["role"] and mail["subject"] and mail["context"])
                            self.assertNotEqual(card["title"], mail["subject"].split(" · ")[0])
                            self.assertNotIn(mail["context"], mail["lines"])
                            self.assertEqual((-1, -1), (mail["pendingFile"], mail["pendingLine"]))
                            if card["id"] == "field-circle-04":
                                self.assertEqual(2, len(set(mail["lines"])))
                                self.assertEqual(2, len(mail["lines"]))
                                self.assertTrue(all(url.startswith("https://") for url in mail["lines"]))
                            else:
                                self.assertGreaterEqual(len(mail["lines"]) + len(mail["attachments"]), 3)
                            if card["id"] in {"field-workday-03", "field-workday-07", "field-workday-10", "field-circle-06"}:
                                templates = [f for f in mail["attachments"] if f.endswith(".py")]
                                self.assertEqual(3 if group == "circle" else 1, len(set(templates)))
                                self.assertEqual(len(set(templates)), len(templates))
                            material = (seed & 0x7FFFFFFF) % 3
                            if card["id"] == "field-workday-02":
                                self.assertEqual(material + 2, len(mail["attachments"]))
                            if card["id"] == "field-workday-05":
                                self.assertEqual((3, 2), (len(mail["lines"]), len(mail["attachments"])))
                            if card["id"] == "field-circle-08":
                                bullets = {row.strip()[2:] for row in mail["lines"] if row.strip().startswith("- ")}
                                notes = {row.partition(": ")[2] for row in mail["lines"] if row.startswith("Уточнение №")}
                                self.assertEqual(3, len(notes))
                                self.assertFalse(bullets.intersection(notes))
                            if card["id"] == "field-circle-05":
                                self.assertEqual(6, len(mail["attachments"]))
                                self.assertTrue(all("-v" in attachment for attachment in mail["attachments"]))


if __name__ == "__main__":
    unittest.main()
