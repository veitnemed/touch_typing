import csv
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

import check_course_continuity as replay


class CourseContinuity(unittest.TestCase):
    def test_both_seeds_cover_each_ordinary_entry_and_the_separate_campaign(self):
        keys = replay.routes()
        self.assertEqual(318, len(keys))
        for seed in replay.SEEDS:
            for mode in ("ordinary", "length"):
                self.assertIn((mode, "field-code-02", seed), keys)
                self.assertIn((mode, "field-code-11", seed), keys)
                self.assertIn((mode, "run-cells", seed), keys)
            self.assertIn(("campaign", "field-night-05", seed), keys)
        with (replay.GOLD / "course-3.1.10.csv").open() as stream:
            self.assertEqual(keys, {(r["mode"], r["id"], int(r["seed"])) for r in csv.DictReader(stream)})

    def test_unearned_assistance_and_credit_are_rejected(self):
        key = ("ordinary", "field-code-02", 417)
        skill = dict.fromkeys(replay.CREDITS, 0)
        skill.update(title="Чтение", solved=2, independent=1, assisted=1, guided=1)
        record = {"skills": {"read": skill}}
        self.assertEqual(1, len(list(replay.skill_rows(key, record))))
        for change in (dict(withHint=1), dict(independent=0), dict(transfer=2), dict(errors=1), dict(guided=-1)):
            with self.subTest(change=change), self.assertRaises(ValueError):
                list(replay.skill_rows(key, {"skills": {"read": {**skill, **change}}}))

    def test_future_details_are_absent_and_unlocked_files_are_present(self):
        key = ("campaign", "field-night-02", 1176)
        saved = dict(finished=False, chapters=[
            dict(id=f"field-night-{i:02d}", complete=i <= 2, collected=6 if i <= 2 else 0, required=6)
            for i in range(1, 6)], folder=dict(correction="", items=[
                dict(tag=f"entry{i}", voice="Voice", document="Document", proof="Proof", held="", caption="", sent=False)
                for i in range(6)]))
        self.assertEqual(11, len(list(replay.folder_rows(key, saved))))
        first = saved["folder"]["items"][0]
        for field, value in (("sent", True), ("document", ""), ("held", "21:04"), ("tag", "entry1")):
            prior, first[field] = first[field], value
            with self.subTest(field=field), self.assertRaises(ValueError):
                list(replay.folder_rows(key, saved))
            first[field] = prior

    def test_wall_time_is_ignored_but_swapping_two_results_is_detected(self):
        with TemporaryDirectory() as home:
            path = Path(home) / "course.csv"
            columns = ("mode", "id", "seed", "steps", "wallSec")
            def read(first, second, stamp):
                path.write_text(f"mode,id,seed,steps,wallSec\nordinary,a,417,{first},{stamp}\n"
                                f"ordinary,b,417,{second},{stamp}\n")
                return replay.indexed(path, columns, 3)
            self.assertEqual(read(5, 6, 1), read(5, 6, 2))
            self.assertNotEqual(read(5, 6, 1), read(6, 5, 1))
            path.write_text("mode,id,seed,steps,wallSec\n" + "ordinary,a,417,5,1\n" * 2)
            with self.assertRaisesRegex(ValueError, "duplicate"):
                replay.indexed(path, columns, 3)
