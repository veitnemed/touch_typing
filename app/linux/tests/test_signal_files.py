"""Keyboard and checkpoint coverage for the two Live file-manager courses."""
import re
import unittest

import test_field_assignments as assignments
from test_selection_live import EditorCase


class SignalFilesTests(EditorCase):
    file_page = assignments.file_page

    def begin(self, lesson, desktop, seed, duration=0):
        return self.engine.call("selection-start", id=lesson, desktopProfile=desktop,
                                seed=seed, verifyClock=True, practiceSeconds=duration)

    def keys(self, *sequence):
        for chord in sequence:
            state = assignments.FieldAssignments.gesture(self, chord)
        return state

    def choose(self, index):
        return self.keys("Home", *(["Down"] * index))

    def active_window(self, state):
        scene = state["scene"]
        return next(window for window in scene["windows"] if window["id"] == scene["activeWindow"])

    def verify_demo(self, state, window_fallback=False):
        lesson = self.engine.call("selection-demo", windowFallback=window_fallback)
        frames = lesson["steps"]
        self.assertTrue(lesson["objective"] and 3 <= len(frames) <= 16)
        original, completed = frames[0]["state"], frames[-1]["state"]
        self.assertEqual((state["task"], state["cue"], state["solved"]),
                         (original["task"], original["cue"], original["solved"]))
        self.assertNotEqual(state["session"], original["session"])
        self.assertEqual(state["solved"] + 1, completed["solved"])
        self.assertFalse(completed["errors"])
        self.assertEqual(state, self.advance(500))
        self.assertEqual(state, self.engine.call("selection-demo-end", session=state["session"]))
        return completed

    def play_step(self, state):
        initial, session, errors = state["solved"], state["session"], state["errors"]
        for _ in range(30):
            state = self.keys(*assignments.guided(state))
            if session != state["session"]:
                self.assertIsNotNone(state.get("practice"))
                self.assertEqual(0, state["solved"])
                return state
            self.assertEqual(errors, state["errors"], (state["task"], state["feedback"]))
            if state["solved"] != initial:
                self.assertEqual(initial + 1, state["solved"])
                return state
        self.fail((state["task"], state["hint"], state["feedback"]))

    def test_all_three_materials_per_lesson_solve_by_keyboard_and_f7(self):
        names = set()
        results_count = (
            (2, 2, 2), (3, 4, 5), (2, 2, 2), (1, 1, 4), (4, 3, 5),
            (2, 2, 2), (2, 2, 2), (2, 2, 2), (2, 2, 2), (2, 2, 2),
        )
        for desktop in ("ubuntu", "windows"):
            catalog = self.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)
            cards = next(app["assignments"] for app in catalog["classes"] if app["id"] == desktop)
            self.assertEqual([f"field-{desktop}-{n:02}" for n in range(1, 11)],
                             [card["id"] for card in cards])
            for index, card in enumerate(cards):
                with self.subTest(id=card["id"]):
                    names.add(card["title"])
                    self.assertTrue(3 <= card["total"] <= 6)
                    self.assertTrue(0 < len(card["title"]) <= 30)
                    self.assertTrue(0 < len(card["skill"]) <= 32)
                    self.assertNotRegex(card["skill"], r"Ctrl|Alt|Shift|F\d")
                    result_names, tasks = set(), set()
                    for seed in (0, 1, 2, -2147483648):
                        state = self.begin(card["id"], desktop, seed)
                        if seed >= 0:
                            tasks.add(re.sub(r"\d{3}", "#", state["task"]))
                        self.assertEqual(card["total"], state["total"])
                        phases = state["cue"]["phases"]
                        self.assertTrue(2 <= phases <= 5)
                        labels = {}
                        while not state["finished"]:
                            cue = state["cue"]
                            self.assertEqual(card["skill"], cue["skill"])
                            self.assertTrue(0 < len(cue["label"]) <= 24)
                            self.assertEqual(cue["label"], labels.setdefault(cue["phase"], cue["label"]))
                            self.assertTrue(cue["focus"])
                            if seed >= 0:
                                projected = self.verify_demo(state, desktop == "windows" and state["solved"] % 2 == 1)
                            self.advance(250)
                            state = self.play_step(state)
                            if seed >= 0:
                                self.assertEqual((projected["rows"], projected["cue"]), (state["rows"], state["cue"]))
                        self.assertEqual(list(range(1, phases + 1)), list(labels))
                        self.assertEqual(len(labels), len(set(labels.values())))
                        self.assertTrue(state["saved"] and state["feedback"] and state["seconds"] > 0)
                        self.assertFalse(state["cue"]["focus"])
                        files = [row[0] for row in state["rows"]]
                        self.assertEqual(results_count[index][(seed & 0x7FFFFFFF) % 3], len(files))
                        self.assertEqual(len(files), len(set(files)))
                        if seed >= 0:
                            result_names.add(tuple(re.sub(r"\d{3}", "#", name) for name in files))
                    self.assertEqual(3, len(tasks))
                    self.assertEqual(3, len(result_names))
        self.assertEqual(20, len(names))


    def test_scoped_search_checks_source_version_and_keeps_original_after_rename(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                state = self.begin(f"field-{desktop}-03", desktop, 2)
                query = state["task"].rstrip(".").split()[-1]
                extra = self.file_page(3, "LCtrl+F", *assignments.labels(query), "Down")
                wrong_source = self.active_window(extra)["entries"]
                self.assertEqual(1, len(wrong_source))
                self.keys("LCtrl+C")
                failed = self.file_page(1, "LCtrl+V")
                self.assertEqual((0, 1, []), (failed["solved"], failed["errors"], failed["rows"]))

                originals = self.file_page(2)["rows"]
                search = self.keys("LCtrl+F", *assignments.labels(query), "Down")
                versions = [row["title"] for row in self.active_window(search)["entries"]]
                self.assertEqual(2, len(versions))
                self.assertIn("-v2.", versions[0])
                self.assertIn("-v3.", versions[1])
                self.keys("Down", "LCtrl+C")
                failed = self.file_page(1, "LCtrl+V")
                self.assertEqual((0, 2, []), (failed["solved"], failed["errors"], failed["rows"]))

                self.file_page(2, "LCtrl+F", "Down", "LCtrl+C")
                copied = self.file_page(1, "LCtrl+V")
                self.assertEqual(1, copied["solved"])
                original = next(row for row in originals if row[0] == versions[0])
                self.assertEqual([original], copied["rows"])
                renamed = self.play_step(copied)
                self.assertEqual(2, renamed["solved"])
                self.assertNotEqual(original[0], renamed["rows"][0][0])
                self.assertEqual(original[1:], renamed["rows"][0][1:])
                self.assertEqual(originals, self.file_page(2)["rows"])
                self.assertTrue(self.play_step(self.engine.call("selection-state"))["finished"])

    def test_size_and_date_criteria_use_file_rows_and_different_transfer_actions(self):
        for desktop in ("ubuntu", "windows"):
            for day in (False, True):
                number = 9 if day else 8
                for seed in range(3):
                    with self.subTest(desktop=desktop, lesson=number, material=seed):
                        state = self.begin(f"field-{desktop}-{number:02}", desktop, seed)
                        if day and seed == 2:
                            state = self.play_step(self.play_step(state))
                        previous = state["solved"]
                        destination = self.file_page(1)["rows"]
                        source = self.file_page(2)
                        rows = source["rows"]

                        def value(row):
                            return row[1] if day else int(row[2].split()[0])

                        smallest = (day and seed == 0) or (not day and seed == 2)
                        ascending = sorted(rows, key=value)
                        expected = ascending[0 if smallest else -1]
                        other = ascending[-1 if smallest else 0]
                        copy = day or seed == 0
                        key = "LCtrl+C" if copy else "LCtrl+X"

                        self.choose(rows.index(other))
                        self.keys(key)
                        refused = self.file_page(1, "LCtrl+V")
                        self.assertEqual((previous, 1, destination),
                                         (refused["solved"], refused["errors"], refused["rows"]))

                        source = self.file_page(2)
                        if desktop == "windows":
                            option = "По дате изменения" if day else "По размеру"
                            opened = self.keys("LAlt+V")
                            menu = self.active_window(opened)["fieldPage"]["fileMenu"]
                            index = next(i for i, row in enumerate(menu["rows"]) if row["label"] == option)
                            source = self.keys(*(["Down"] * (index - menu["index"])), "Enter")
                            self.assertEqual("modified" if day else "size",
                                             self.active_window(source)["fieldPage"]["sort"])
                            self.assertEqual(ascending[-1], source["rows"][0])
                        self.choose(source["rows"].index(expected))
                        prepared = self.keys(key)
                        self.assertIn(expected, prepared["rows"])
                        delivered = self.file_page(1, "LCtrl+V")
                        self.assertEqual(previous + 1, delivered["solved"])
                        self.assertCountEqual([*destination, expected], delivered["rows"])
                        if delivered["finished"]:
                            self.assertTrue(copy)
                            self.assertTrue(delivered["saved"])
                            if desktop == "windows":
                                origin = self.active_window(source)["id"]
                                view = next(w for w in delivered["scene"]["windows"] if w["id"] == origin)
                                self.assertIn(expected, view["fieldPage"]["rows"])
                        else:
                            self.assertEqual(copy, expected in self.file_page(2)["rows"])

    def test_address_needs_correct_folder_and_a_new_view_of_the_right_kind(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                state = self.begin(f"field-{desktop}-07", desktop, 1)
                for _ in range(3):
                    state = self.play_step(state)
                address = state["task"].split()[-1]
                original = self.active_window(state)["folder"]
                refused = self.keys("LCtrl+L", *assignments.labels(address), "Enter")
                self.assertEqual(3, refused["solved"])
                self.assertEqual(original, self.active_window(refused)["folder"])
                self.assertEqual(state["tabs"], refused["tabs"])

                new = "LCtrl+T" if desktop == "ubuntu" else "LCtrl+N"
                self.keys("Esc", new)
                unknown = self.keys("LCtrl+L", *assignments.labels(address + "-unknown"), "Enter")
                self.assertEqual((3, "address"), (unknown["solved"], unknown["field"]))
                self.assertEqual(original, self.active_window(unknown)["folder"])
                resolved = self.keys("LCtrl+A", *assignments.labels(address), "Enter")
                self.assertEqual(4, resolved["solved"])
                self.assertNotEqual(original, self.active_window(resolved)["folder"])
                self.assertTrue(self.play_step(resolved)["finished"])

    def test_timed_course_changes_material_without_a_continue_key(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                state = self.begin(f"field-{desktop}-01", desktop, 0, duration=600)
                materials = []
                rounds = 8
                for completed in range(rounds):
                    materials.append(re.sub(r"\d{3}", "#", state["task"]))
                    session = state["session"]
                    for _ in range(state["total"]):
                        self.advance(250)
                        state = self.play_step(state)
                    self.assertNotEqual(session, state["session"])
                    self.assertEqual(completed + 1, state["practice"]["completed"])
                    self.assertEqual((completed + 1) * state["total"], state["practice"]["solved"])
                    self.assertEqual(0, state["solved"])
                    self.assertFalse(state["finished"])
                    self.assertTrue(state["practice"]["lastResult"])
                    self.assertFalse(state["rows"])
                    self.assertNotIn("Следующая сцена", state["task"])
                all_materials = set(materials[:3])
                self.assertEqual(3, len(all_materials))
                for offset in range(0, len(materials), 3):
                    block = materials[offset:offset + 3]
                    self.assertEqual(len(block), len(set(block)))
                    self.assertLessEqual(set(block), all_materials)
                self.assertTrue(all(left != right for left, right in zip(materials, materials[1:])))
                finished = self.advance(600_000)
                self.assertTrue(finished["finished"] and finished["practice"]["done"])
                self.assertEqual(0, finished["practice"]["remaining"])
                self.assertEqual(rounds, finished["practice"]["completed"])


if __name__ == "__main__":
    unittest.main()
