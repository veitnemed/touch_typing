"""The visible course is the source of search terms. Never depend on a card's id."""
import gi
gi.require_version("Gdk", "4.0")
gi.require_version("Gtk", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("Pango", "1.0")

from selection_live import catalog_index, catalog_query
from test_selection_live import EditorCase


class CatalogSearchTests(EditorCase):
    def setUp(self):
        super().setUp()
        catalog = self.engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        self.sections = {course["id"]: course["assignments"] for course in catalog["classes"]}
        self.sections["code"] = self.sections["code"] + catalog["selection"]["lessons"]
        self.sections["basics"] = next(course["terminalLessons"] for course in catalog["classes"]
                                       if course["id"] == "terminal")

    def find(self, text, section="code"):
        query = catalog_query(text)
        found = []
        for item in self.sections[section]:
            keys = item.get("shortcuts") or ""
            index = catalog_index(item, keys if isinstance(keys, str) else " · ".join(keys))
            if item["available"] and all(term.search(index) for term in query):
                found.append(item["id"])
        return found

    def test_title_and_skill_return_each_available_card_in_original_order(self):
        for section, items in self.sections.items():
            expected = [item["id"] for item in items if item["available"]]
            with self.subTest(section=section):
                self.assertEqual(expected, self.find("   ", section))
                for item in items:
                    if item["available"]:
                        for field in ("title", "skill"):
                            self.assertIn(item["id"], self.find(item[field].upper(), section))

    def test_filter_projects_and_individual_skills_together(self):
        self.assertEqual(["field-code-07", "diagnostics"], self.find("F8 ошиб"))
        self.assertEqual(["diagnostics"], self.find("control + Shift + M"))
        self.assertEqual(["field-code-07"], self.find("ctrl+s f8"))
        self.assertEqual(["field-code-11"], self.find("F3"))
        self.assertEqual(["field-code-04", "definitions"], self.find("f12"))
        self.assertEqual(["field-code-09", "field-code-10", "quick-open"], self.find("Ctrl+P"))

    def test_whole_keys_and_non_latin_forms(self):
        self.assertEqual([], self.find("ctrl+p", "chrome"))
        self.assertEqual([], self.find("f1"))
        self.assertEqual(["field-code-08"], self.find("Alt+Up"))
        self.assertEqual(["definitions"], self.find("контрол + alt + -"))
        self.assertEqual(["field-code-03", "field-code-10", "comments"], self.find("Ctrl+/"))
        self.assertEqual(self.find("↑", "basics"), self.find("Up", "basics"))
        self.assertEqual(["field-basics-07", "field-basics-10"], self.find("grep", "basics"))
        self.assertEqual([], self.find("grep", "terminal"))

    def test_input_is_literal_and_invisible_ids_do_not_match(self):
        for text in ("[", "(.*)", ".*", "field-code-02", "diagnostics", "Ctrl+F8", "⌘"):
            with self.subTest(text=text):
                self.assertEqual([], self.find(text))
