"""Two overlapping ordinary Live windows must not teach each other retroactively."""
from xml.etree import ElementTree

from test_selection_live import EditorCase


class ConcurrentEvidence(EditorCase):
    def begin(self, worker, lesson):
        return worker.call("selection-start", desktopProfile="ubuntu", id=lesson, recall=True,
                           seed=13, practiceSeconds=600, verifyClock=True)

    def press(self, worker, *keys):
        for key in keys:
            worker.call("selection-key", key=key, pressed=True, repeat=False)
            state = worker.call("selection-key", key=key, pressed=False, repeat=False)
        return state

    def result(self, worker):
        practice = worker.call("selection-finish")["practice"]
        self.assertFalse(practice["saveError"])
        return next(row for row in practice["skills"] if row["id"] == "issue")

    def persisted(self):
        record = ElementTree.parse(self.path).find("./LiveSkills/LiveSkillRecord[@Key='ubuntu/issue']")
        return tuple(int(record.get(key, "0")) for key in ("Independent", "Returns", "Transfers"))

    def review(self):
        catalog = self.open().call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        return next(course.get("review") for course in catalog["classes"] if course["id"] == "code")

    def test_the_second_saved_window_did_not_see_the_first_windows_action(self):
        one, two = self.engine, self.open()
        self.begin(one, "field-code-07")
        self.begin(two, "diagnostics")
        for worker in one, two:
            self.assertEqual(1, self.press(worker, "F8")["solved"])
        # Both attempts precede both results.
        rendered = [self.result(worker) for worker in (two, one)]
        summary = tuple(sum(row[k] for row in rendered) for k in ("independent", "returning", "transfer"))
        self.assertEqual((2, 0, 0), summary)
        self.assertEqual(summary, self.persisted())
        later = self.open()
        self.begin(later, "diagnostics")
        self.press(later, "F8")
        row = self.result(later)
        self.assertEqual((1, 1), (row["returning"], row["transfer"]))
        self.assertEqual((3, 1, 1), self.persisted())

    def test_an_old_success_cannot_erase_a_newer_recommendation(self):
        early, late = self.engine, self.open()
        self.begin(early, "field-code-07")
        self.press(early, "F8")
        self.begin(late, "diagnostics")
        self.press(late, ",", "F8", ",", "F8")
        self.result(late)
        saved = self.review()
        self.assertEqual("field-code-07", saved["id"])
        self.result(early)
        self.assertEqual(saved, self.review())
        later = self.open()
        self.begin(later, saved["id"])
        self.press(later, "F8")
        self.result(later)
        self.assertIsNone(self.review())

    def test_retry_does_not_recompute_the_evidence_against_another_windows_save(self):
        early, late = self.engine, self.open()
        self.begin(early, "field-code-07")
        self.press(early, "F8")
        obstacle = self.path.with_suffix(".xml.writing")
        obstacle.mkdir(parents=True)
        try:
            self.assertTrue(early.call("selection-finish")["practice"]["saveError"])
        finally:
            obstacle.rmdir()
        self.begin(late, "diagnostics")
        self.press(late, "F1", "F8")
        self.assertEqual(1, self.result(late)["assisted"])
        saved = self.review()
        self.assertEqual("field-code-07", saved["id"])
        for _ in range(2):
            self.assertFalse(early.call("selection-result")["practice"]["saveError"])
            self.assertEqual(saved, self.review())
            self.assertEqual((1, 0, 0), self.persisted())
