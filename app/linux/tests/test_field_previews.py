"""Live examples are animated snapshots, not input to the user's real attempt."""
import re

from test_field_assignments import guided
from test_selection_live import EditorCase


class PreviewTests(EditorCase):
    def begin(self, lesson, desktop="ubuntu", seed=33):
        return self.engine.call("selection-start", id=lesson, desktopProfile=desktop,
                                seed=seed, verifyClock=True)

    def exercise(self, state, **options):
        result = self.engine.call("selection-demo", **options)
        frames = result["steps"]
        ids = {frame["state"]["session"] for frame in frames}
        self.assertTrue(result["objective"] and result["title"] and result["icon"])
        self.assertEqual(len(ids), 1)
        self.assertNotIn(state["session"], ids)
        self.assertTrue(3 <= len(frames) <= 16, (state["lessonId"], len(frames)))
        self.assertEqual("", frames[0]["keys"])
        self.assertTrue(any(f["keys"] for f in frames))
        for frame in frames:
            self.assertTrue(frame["action"].strip())
            self.assertTrue(300 <= frame["ms"] <= 2200)
            shadow = frame["state"]
            self.assertEqual(shadow["lessonId"], state["lessonId"])
            self.assertFalse(any(shadow.get(k) for k in ("saved", "finished", "failed", "paused", "errors")),
                             (state["lessonId"], frame["keys"], shadow.get("feedback")))
        self.assertEqual(state, self.advance(17000))
        self.assertEqual(state, self.engine.call("selection-demo-end", session=state["session"]))
        return frames

    def test_every_lesson_has_a_distinct_vector_mark_and_renders_with_its_own_deal(self):
        seen = {}
        for desktop in ("ubuntu", "windows"):
            catalog = self.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)
            cards = [c for m in catalog["classes"] for c in m["assignments"] + m.get("terminalLessons", [])]
            cards.extend(catalog["selection"]["lessons"])
            self.assertEqual(76, len(cards))
            titles = {c["title"].strip().casefold() for c in cards}
            self.assertEqual(len(cards), len(titles))
            for item in cards:
                self.assertTrue(0 < len(item["title"]) <= 30, item["title"])
                self.assertNotIn("вместо", item["title"].lower())
                self.assertTrue(item["description"].strip(), item["id"])
            for card in cards:
                name = card["id"]
                with self.subTest(lesson=name, desktop=desktop):
                    icon = card["icon"]
                    self.assertRegex(icon, r"^M[MLCZ0-9. ]+$")
                    self.assertGreaterEqual(len(re.findall("[LC]", icon)), 2)
                    self.assertEqual(icon, seen.setdefault(name, icon))
                    state = self.begin(name, desktop, seed=-2147483648)
                    frames = self.exercise(state)
                    demo = frames[0]["state"]
                    for key in ("task", "prompt", "title", "files", "tabs", "rows", "history", "scriptTitle"):
                        self.assertEqual(state.get(key), demo.get(key), key)
                    if name.startswith("field-basics-"):
                        self.assertEqual(1, frames[-1]["state"]["solved"])
                    self.assertTrue(self.engine.call("selection-leave"))
        self.assertEqual(86, len(seen))
        self.assertEqual(len(seen), len(set(seen.values())))

    def test_each_board_checkpoint_can_be_replayed_without_credit_or_a_clock_charge(self):
        for desktop in ("ubuntu", "windows"):
            catalog = self.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)
            for module in catalog["classes"]:
                if module["id"] == "terminal":
                    continue
                for item in module["assignments"]:
                    if item["id"] == "night-express":
                        continue
                    with self.subTest(desktop=desktop, lesson=item["id"]):
                        live = self.begin(item["id"], desktop, seed=891)
                        checkpoint = -1
                        for _ in range(120):
                            if live["finished"]:
                                self.assertEqual(live["total"] - 1, checkpoint)
                                break
                            if live["solved"] != checkpoint:
                                checkpoint = live["solved"]
                                steps = self.exercise(live)
                                self.assertEqual(checkpoint, steps[0]["state"]["solved"])
                                self.assertEqual(live["task"], steps[0]["state"]["task"])
                                self.assertEqual(checkpoint+1, steps[-1]["state"]["solved"],
                                                 [step["keys"] for step in steps])
                                if any("Alt + Tab" in step["keys"] for step in steps):
                                    alternative = self.exercise(live, windowFallback=True)
                                    keys = [step["keys"] for step in alternative]
                                    self.assertFalse(any("Alt + Tab" in k for k in keys))
                                    self.assertTrue(any("Ctrl + Page" in k for k in keys))
                                    self.assertEqual(checkpoint + 1, alternative[-1]["state"]["solved"], keys)
                            self.advance(200)
                            for chord in guided(live):
                                if chord.startswith("LAlt+TabTab"):
                                    self.key("LAlt")
                                    for _ in range(chord.count("Tab")):
                                        self.tap("Tab")
                                    live = self.key("LAlt", False)
                                else:
                                    live = self.tap(*chord.split("+"))
                        else:
                            self.fail(live["hint"])

    def test_playback_does_not_consume_first_key_leak_time_or_hijack_another_lesson(self):
        s = self.begin("field-basics-01")
        demo = self.exercise(s)
        self.assertEqual(["", "p", "pw", "pwd"], [f["state"]["input"] for f in demo[:4]])
        self.assertIn("Enter", [f["keys"] for f in demo])
        self.assertEqual(0, self.advance(1000)["seconds"])
        self.engine.call("selection-demo")
        self.advance(1000)
        self.assertEqual("p", self.tap("P")["input"])
        self.advance(560)
        active = self.tap("W")
        original = self.engine.call("selection-demo")
        self.advance(40000)
        again = self.engine.call("selection-demo")
        self.assertEqual([x["keys"] for x in original["steps"]], [x["keys"] for x in again["steps"]])
        self.assertEqual(active, self.advance(10000))
        self.assertEqual(active, self.engine.call("selection-demo-end", session="stale"))
        self.assertEqual(active, self.advance(4000))
        self.assertEqual("pwd", self.tap("D")["input"])
        self.assertEqual(1, self.tap("Enter")["solved"])
        self.assertEqual(1.0, self.advance(440)["seconds"])
        next_lesson = self.begin("field-ubuntu-01")
        self.engine.call("selection-demo")
        self.assertEqual(next_lesson, self.engine.call("selection-demo-end", session=s["session"]))
        self.assertEqual(next_lesson, self.advance(19000))
        self.assertTrue(self.engine.call("selection-pause")["paused"])
        self.assertFalse(self.engine.call("selection-demo"))
        self.assertEqual(next_lesson, self.engine.call("selection-resume"))
        self.assertFalse(self.path.exists())

    def test_all_twenty_steps_in_each_editor_drill_use_the_active_project_and_piece(self):
        from test_editor_workshop import LESSONS, gestures
        for desktop in ("ubuntu", "windows"):
            for name in LESSONS:
                with self.subTest(desktop=desktop, lesson=name):
                    state = self.begin(name, desktop, seed=712 if desktop == "ubuntu" else 751)
                    for step in range(20):
                        if state["stageComplete"]:
                            end = self.exercise(state)
                            self.assertTrue(end[0]["state"]["stageComplete"])
                            self.assertEqual("Enter", end[1]["keys"])
                            state = self.tap("Enter")
                        frames = self.exercise(state)
                        start, last = frames[0]["state"], frames[-1]["state"]
                        self.assertEqual(step, start["solved"])
                        self.assertEqual(state["scriptTitle"], start["scriptTitle"])
                        self.assertEqual([f["text"] for f in state["files"]],
                                         [f["text"] for f in start["files"]])
                        if step < 19:
                            self.assertGreater(last["solved"], step, [f["keys"] for f in frames])
                        if name == "selection-tabs":
                            state = self.solve_piece(state)
                        else:
                            for chord in gestures(state, desktop):
                                self.advance(100)
                                state = self.tap(*chord.split("+"))
                        self.assertEqual(step + 1, state["solved"])
                    self.assertTrue(state["finished"])
                    self.assertEqual({}, self.engine.call("selection-demo"))

    def test_release_of_preexisting_modifiers_and_stale_pointer_events_keep_demo_frozen(self):
        self.begin("field-basics-01")
        self.tap("P")
        self.key("LCtrl")
        snapshot = self.advance(600)
        shadow = self.engine.call("selection-demo")["steps"][0]["state"]
        self.key("LCtrl", False)
        self.advance(10000)
        self.engine.call("selection-pointer", session=shadow["session"], action="window-close")
        self.assertEqual(snapshot, self.advance(5000))
        self.engine.call("selection-demo-end", session=snapshot["session"])
        self.assertEqual(1.0, self.advance(400)["seconds"])
        self.assertEqual("pw", self.tap("W")["input"])
