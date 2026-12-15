"""The visible course is the source of search terms. Never depend on a card's id."""
import gi
gi.require_version("Gdk", "4.0")
gi.require_version("Gtk", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("Pango", "1.0")

from selection_live import catalog_index, catalog_layout_lookup, catalog_match, catalog_query, course_progress
from test_selection_live import EditorCase


class CatalogSearchTests(EditorCase):
    def setUp(self):
        super().setUp()
        catalog = self.engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        self.assertFalse(catalog.get("practiceSkills"))
        self.sections = {course["id"]: course["assignments"] for course in catalog["classes"]}
        self.skills = {}
        for section in self.sections:
            data = self.engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True, skillsFor=section)
            self.skills[section] = data["practiceSkills"] or {}
        self.skills["basics"] = self.skills["terminal"]
        self.sections["code"] = self.sections["code"] + catalog["selection"]["lessons"]
        self.sections["basics"] = next(course["terminalLessons"] for course in catalog["classes"]
                                       if course["id"] == "terminal")

    def test_public_card_counts_include_the_introductory_lessons_and_skill_workshops(self):
        catalog = self.engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        summaries = {c["id"]: course_progress(c, catalog["selection"]) for c in catalog["classes"]}
        self.assertEqual({"ubuntu", "chrome", "code", "terminal", "workday", "circle"}, set(summaries))
        self.assertEqual("Тренировки 0/11 · Навыки 0/6", summaries.pop("code"))
        self.assertEqual("С нуля 0/10 · Практика 0/10", summaries.pop("terminal"))
        self.assertEqual({"Тренировки 0/10"}, set(summaries.values()))

    def test_home_card_counts_only_completed_available_work_in_the_correct_section(self):
        waiting = dict(available=True)
        solved = dict(available=True, best=dict(accuracy=0, errors=7))
        retired = dict(available=False, best=dict(accuracy=100))
        selection = {"lessons": [waiting, solved, retired]}
        card = {"id": "code", "assignments": [waiting, waiting, retired], "terminalLessons": [solved]}
        self.assertEqual("Тренировки 0/2 · Навыки 1/2", course_progress(card, selection))
        card["id"] = "terminal"
        self.assertEqual("С нуля 1/1 · Практика 0/2", course_progress(card, selection))
        card["id"] = "ubuntu"
        self.assertEqual("Тренировки 0/2", course_progress(card, selection))
        self.assertEqual("Навыки 1/2", course_progress({"id": "code"}, selection))

    def find(self, text, section="code"):
        query = catalog_query(text)
        found = []
        for item in self.sections[section]:
            keys = item.get("shortcuts") or ""
            index = catalog_index(item, keys if isinstance(keys, str) else " · ".join(keys))
            if item["available"] and catalog_match(query, index, self.skills[section].get(item["id"], ())) is not None:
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

    def test_wrong_layout_offers_only_a_real_match_from_the_current_section(self):
        keyboard = self.engine.call("library")["keyboard"]

        def find(text, section="code"):
            candidates = []
            for item in self.sections[section]:
                if item["available"]:
                    keys = item.get("shortcuts") or ""
                    index = catalog_index(item, keys if isinstance(keys, str) else " · ".join(keys))
                    candidates.append((item["id"], index, self.skills[section][item["id"]]))
            return catalog_layout_lookup(text, keyboard, candidates)

        for text, expected in (("А3", "f3"), ("секд+ыршае+ь", "ctrl+shift+m"),
                               ("секд+.", "ctrl+/"), (";ehyfk", "журнал")):
            with self.subTest(text=text):
                other, found = find(text)
                self.assertEqual(expected, other)
                self.assertTrue(found)
                self.assertEqual(self.find(expected), list(found))
        other, found = find("пкуз", "basics")
        self.assertEqual(("grep", self.find("grep", "basics")), (other, list(found)))
        for text in ("а1", "а123", "журnaл", "а3 журнал"):
            self.assertEqual(("", {}), find(text), text)
        for section in self.sections:
            expected = self.find("f3", section)
            other, matches = find("а3", section)
            self.assertEqual(("f3" if expected else "", expected), (other, list(matches)), section)
        self.assertEqual("", find("F3")[0])
        self.assertEqual(("", {"proper": ""}), catalog_layout_lookup(
            "А3", keyboard, [("proper", "строка а3", ()), ("other", "поиск f3", ())]))
        self.assertEqual(("", {}), catalog_layout_lookup("ф", keyboard, [("one", "a", ())]))
        self.assertEqual(("возврат", {"phrase": "Возврат к вызову"}), catalog_layout_lookup(
            "djpdhfn", keyboard, [("phrase", "f12", ("Возврат к вызову",))]))

    def test_whole_keys_and_non_latin_forms(self):
        self.assertEqual([], self.find("ctrl+p", "chrome"))
        self.assertEqual([], self.find("f1"))
        self.assertEqual(["field-code-08"], self.find("Alt+Up"))
        self.assertEqual(["field-code-04", "definitions"], self.find("контрол + alt + -"))
        self.assertEqual(["field-code-03", "field-code-10", "comments"], self.find("Ctrl+/"))
        self.assertEqual(self.find("↑", "basics"), self.find("Up", "basics"))
        self.assertEqual(["field-basics-07", "field-basics-10"], self.find("grep", "basics"))
        self.assertEqual([], self.find("grep", "terminal"))

    def test_every_numbered_notebook_tab_and_return_to_call_shortcut(self):
        for i in range(1, 5):
            with self.subTest(tab=i):
                self.assertEqual(["run-cells"], self.find(f"Alt + {i}"))
        for key in ("Alt+0", "Alt+5", "Alt+12", "Alt+Left", "Ctrl+Alt+Left"):
            self.assertEqual([], self.find(key), key)
        self.assertEqual(["field-code-04"], self.find("F12 Ctrl+L Ctrl+Alt+−"))

    def test_usable_skill_names_from_the_same_plans_as_review(self):
        for section, items in self.sections.items():
            for item in items:
                if not item["available"]:
                    continue
                with self.subTest(section=section, lesson=item["id"]):
                    skills = self.skills[section][item["id"]]
                    self.assertTrue(skills)
                    self.assertEqual(list(dict.fromkeys(skills)), skills)
                    for title in skills:
                        self.assertIn(item["id"], self.find(title.upper(), section), title)
        self.assertEqual(["field-code-07", "diagnostics"], self.find("Исправление опечатки"))
        self.assertEqual(["field-code-04", "definitions"], self.find("Возврат к вызову"))
        self.assertEqual([], self.find("edit-link"))

    def test_only_requested_section_carries_skill_index(self):
        for section in self.sections:
            group = self.sections[section]
            if section == "terminal":
                group = group + self.sections["basics"]
            elif section == "basics":
                continue
            self.assertEqual({item["id"] for item in group if item["available"]}, set(self.skills[section]))
        for args in ({"skillsFor": "retired"}, {"skillsFor": "code", "menuOnly": False}):
            data = self.engine.call("lab-catalog", desktopProfile="ubuntu", **({"menuOnly": True} | args))
            self.assertFalse(data.get("practiceSkills"))

    def test_match_shows_only_the_skill_that_explains_a_hit(self):
        index = catalog_index({"title": "От вызова к источнику"}, "F12 · Ctrl+L")
        skills = ["Переход к определению", "Возврат к вызову"]
        self.assertEqual("", catalog_match(catalog_query("источнику F12"), index, skills))
        self.assertEqual("Возврат к вызову", catalog_match(catalog_query("F12 возврат"), index, skills))
        self.assertIsNone(catalog_match(catalog_query("возврат определению"), index, skills))

    def test_input_is_literal_and_invisible_ids_do_not_match(self):
        for text in ("[", "(.*)", ".*", "field-code-02", "diagnostics", "Ctrl+F8", "⌘"):
            with self.subTest(text=text):
                self.assertEqual([], self.find(text))
