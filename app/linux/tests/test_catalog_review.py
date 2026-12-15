"""The next keyboard practice remains actionable across an engine restart."""
from xml.etree import ElementTree

from test_selection_live import EditorCase


class CatalogReview(EditorCase):
    def catalog(self):
        return self.engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)

    def review(self):
        classes = self.catalog()["classes"]
        self.assertFalse(any(course.get("review") for course in classes if course["id"] != "code"))
        return next(course["review"] for course in classes if course["id"] == "code")

    def begin(self, lesson="diagnostics", recall=False):
        return self.engine.call("selection-start", desktopProfile="ubuntu", id=lesson, recall=recall,
                                practiceSeconds=600, seed=13, verifyClock=True)

    def missed(self):
        self.begin()
        for key in (",", "F8", ",", "F8"):
            self.tap(key)
        return self.engine.call("selection-finish")["practice"]

    def saved(self):
        return [row.attrib for row in ElementTree.parse(self.path).findall("./LiveReviews/LiveReviewRecord")]

    def test_reopen_choose_and_complete_the_observed_skill_on_another_document(self):
        self.assertIsNone(self.review())
        before = self.catalog()["classes"]
        result = self.missed()
        self.assertEqual(("issue", "field-code-07"), (result["takeaway"]["ability"], result["suggestion"]["id"]))
        self.assertFalse(result["saveError"])
        self.engine.call("selection-leave")
        self.engine.call("settings", keys=False)
        self.assertEqual([{"Key": "ubuntu/code", "Source": "diagnostics", "Ability": "issue"}], self.saved())
        self.engine = self.open()
        review = self.review()
        self.assertEqual({k: result["suggestion"][k] for k in ("id", "title", "ability", "skill")} |
                         {"app": "code"}, review)
        self.assertEqual([[item["id"] for item in course["assignments"]] for course in before],
                         [[item["id"] for item in course["assignments"]] for course in self.catalog()["classes"]])
        self.begin(review["id"], recall=True)
        self.engine.call("selection-leave")
        self.assertEqual(review, self.review())
        start = self.begin(review["id"], recall=True)
        self.assertFalse(start["hint"])
        self.assertEqual(1, self.tap("F8")["solved"])
        confirmed = self.engine.call("selection-finish")["practice"]
        row = next(r for r in confirmed["skills"] if r["id"] == "issue")
        self.assertEqual((1, 1), (row["independent"], row["returning"]))
        self.assertFalse(self.saved())
        self.engine = self.open()
        self.assertIsNone(self.review())

    def test_no_phantom_suggestion_on_failed_write_and_retry_is_idempotent(self):
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        result = self.missed()
        self.assertTrue(result["saveError"])
        self.assertIsNone(result["suggestion"])
        self.assertIsNone(self.review())
        self.path.rmdir()
        for _ in range(2):
            saved = self.engine.call("selection-result")["practice"]
            self.assertFalse(saved["saveError"])
            self.assertEqual(saved["suggestion"]["id"], self.review()["id"])
            self.assertEqual(1, len(self.saved()))

    def test_no_review_from_passive_guidance_or_an_unrelated_clean_skill(self):
        self.begin("field-code-07")
        self.tap("F8")
        self.engine.call("selection-finish")
        self.assertIsNone(self.review())
        self.missed()
        prior = self.review()
        self.begin("quick-open")
        self.tap("LCtrl", "P")
        self.engine.call("selection-finish")
        self.assertEqual(prior, self.review())

    def test_search_reviews_lead_to_a_different_editor_project(self):
        self.path.parent.mkdir(exist_ok=True)
        for source, dest in (("field-code-02", "field-code-11"), ("field-code-11", "field-code-02")):
            with self.subTest(source=source):
                self.path.write_text('<StudioProfile><LiveReviews><LiveReviewRecord Key="ubuntu/code" '
                                     f'Source="{source}" Ability="search" /></LiveReviews></StudioProfile>')
                self.engine = self.open()
                review = self.review()
                self.assertEqual((dest, "search"), (review["id"], review["ability"]))
                self.assertEqual(dest, self.begin(review["id"], recall=True)["lessonId"])

    def test_retired_foreign_and_malformed_links_are_inert(self):
        self.path.parent.mkdir(exist_ok=True)
        for source, ability in (("retired", "issue"), ("field-chrome-01", "search"), ("diagnostics", "unknown")):
            with self.subTest(source=source, ability=ability):
                self.path.write_text('<StudioProfile><LiveReviews><LiveReviewRecord Key="ubuntu/code" '
                                     f'Source="{source}" Ability="{ability}" /></LiveReviews></StudioProfile>')
                self.engine = self.open()
                self.assertIsNone(self.review())
