"""Sample independent launches through the same shared catalog both clients use."""
import os
import re
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine


class TypingVariety(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(tempfile.TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": root}))
        self.engine = Engine(verify=True)
        self.addCleanup(self.engine.close)
        self.catalog = self.engine.call("configure", platform="linux", layout="RU")["typing"]

    def draw(self, mode, level=0, **settings):
        return [self.engine.call("typing-start", mode=mode, level=level, seed=seed, **settings)["after"].strip()
                for seed in range(10, 20)]

    def test_new_attempts_across_primary_modes_lessons_and_exams(self):
        for mode in ("Russian", "English"):
            state = self.engine.call("typing-start", mode=mode)
            self.engine.call("typing-key", text="1")
            self.engine.call("typing-key", text=state["after"][0])
            self.engine.call("typing-stop")

        groups = {}
        for entry in self.catalog["modes"]:
            mode = entry["id"]
            for level in range(1 if mode == "SystemHotkeys" else 3):
                groups[mode, level] = self.draw(mode, level, layout="RU", systemCapture=True)
        for group in ("lessons", "exams"):
            for entry in self.catalog[group]:
                groups[entry["id"], 0] = self.draw(entry["id"])
        for (mode, level), texts in groups.items():
            with self.subTest(mode=mode, level=level):
                self.assertEqual(len(set(texts)), 10, f"Distinct first passages out of ten: {len(set(texts))}")
                if mode.startswith("exam:") and not mode.endswith("letters") or mode in ("Russian", "English", "Bilingual") and level == 2:
                    # Shuffling ten copies of the same sentences is insufficient.
                    sets = {frozenset(s.strip().lower() for s in re.split(r"[.!?\n]+", text) if s.strip()) for text in texts}
                    self.assertEqual(len(sets), 10)
                if mode == "lesson:work-note-bilingual":
                    for text in texts:
                        self.assertTrue(350 <= len(text) <= 550)
                        self.assertTrue(text.startswith("Тема: ") and text.splitlines()[-1].isascii())
        print(f"Ten launches of {len(groups)} mode/level combinations: {10 * len(groups)} first passages.")

    def test_endless_session_renews_the_material_each_time_through_the_course(self):
        for mode in ("lesson:stamina-ru-1", "Bilingual"):
            state = self.engine.call("typing-start", mode=mode, level=2, infinite=True, seed=924, layout="RU")
            texts = []
            for step in range(10):
                text = state["after"]
                if mode.startswith("lesson:"):
                    self.assertEqual(state["round"], 1 + step % state["rounds"])
                self.assertTrue(text)
                texts.append(text.strip())
                for char in text:
                    state = self.engine.call("typing-key", text=char, layout=state["wantedLayout"])
            self.assertEqual(len(set(texts)), 10, mode)
            self.assertEqual(state["errors"], 0)

    def test_supplied_sources_and_numbered_rounds_remain_reproducible(self):
        custom = "Встреча в 08:15 on Friday."
        study = self.engine.call("typing-save-set", title="Личная строка", content=custom)["typing"]["sets"][-1]["id"]
        self.assertEqual(set(self.draw(study)), {custom})
        for project in self.catalog["projects"]:
            with self.subTest(project=project["id"]):
                self.assertEqual(len(set(self.draw(project["id"]))), 1)
        for course in ("lesson:stamina-en-25", "lesson:work-note-bilingual", "lesson:home-motion"):
            with self.subTest(course=course):
                self.assertEqual(len(set(self.draw(course, round=0))), 1)


if __name__ == "__main__":
    unittest.main()
