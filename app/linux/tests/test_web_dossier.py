"""The recipient sees only data that was actually pasted into its document."""
from collections import Counter
import re

import test_field_assignments as boards
from test_field_chrome_protocol import active
from test_selection_live import EditorCase


def dossier(state):
    return active(state)["fieldPage"]["dossier"]


class BrowserDocuments(EditorCase):
    begin = boards.FieldAssignments.begin
    gesture = boards.FieldAssignments.gesture
    keys = boards.FieldAssignments.keys

    def test_incorrect_address_is_previewed_as_pasted_and_never_accepted(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                first = self.begin("chrome-01", desktop, seed=13)
                empty = dossier(first)
                self.assertEqual("cinema", empty["kind"])
                source = self.keys("LCtrl+2", "Home", "Enter")
                row = active(source)["fieldPage"]["rows"][0]
                self.assertNotIn(row[1], first["task"])
                pending = self.keys("LCtrl+L", "LCtrl+C", "LCtrl+1", "LCtrl+V")
                draft = dossier(pending)
                self.assertEqual("Принять", draft["action"])
                item = draft["items"][0]
                self.assertEqual("pending", item["state"])
                self.assertTrue(item["focused"])
                self.assertEqual(pending["clipboard"], item["detail"])
                self.assertEqual(" · ".join(row[1:]), item["primary"])
                self.assertEqual(empty["items"][1:], draft["items"][1:])
                rejected = self.keys("Enter")
                self.assertTrue(rejected["failed"])
                self.assertEqual(0, rejected["solved"])
                self.assertEqual(empty, dossier(rejected))
                state = rejected
                for _ in range(50):
                    if state["solved"]:
                        break
                    state = self.keys(*boards.guided(state))
                saved = dossier(state)["items"][0]
                self.assertEqual("saved", saved["state"])
                self.assertNotEqual(item["detail"], saved["detail"])
                self.assertEqual(1, state["errors"])

    def test_browser_actions_cannot_fill_in_a_form_or_reveal_a_future_answer(self):
        for desktop in ("ubuntu", "windows"):
            state = self.begin("chrome-02", desktop, seed=13)
            blank = dossier(state)
            self.assertEqual({"empty"}, {i["state"] for i in blank["items"]})
            self.assertTrue(all(not i["primary"] and not i["detail"] for i in blank["items"]))
            before = [i["label"] for i in blank["items"]]
            self.assertEqual({"Посадка", "Платформы"}, set(before))
            self.assertFalse(blank["action"])
            # Neither a closed tab nor a personal bookmark is part of the trip form.
            for _ in range(50):
                if state["solved"] == 2:
                    break
                state = self.keys(*boards.guided(state))
            self.assertEqual(2, state["solved"])
            self.assertTrue(active(state)["fieldPage"]["bookmarked"])
            back = dossier(self.keys("LCtrl+1"))
            self.assertEqual(before, [i["label"] for i in back["items"]])
            self.assertTrue(all(not i["primary"] and not i["detail"] for i in back["items"]))
            self.assertFalse(back["action"])

    def test_a_partial_find_result_remains_visible_without_implying_a_full_record(self):
        state = self.begin("night-01")
        headings = {r["label"] for r in dossier(state)["items"]}
        self.assertEqual({"Звонок", "Выпуск", "Расписка"}, headings)
        source = self.keys("LCtrl+2", "LCtrl+F", "Query:шестой", "Esc", "LCtrl+C")
        self.assertEqual("Шестой", source["clipboard"])
        current = self.keys("LCtrl+1", "LCtrl+V")
        item = dossier(current)["items"][0]
        self.assertEqual("Шестой", item["primary"])
        self.assertFalse(item["detail"])
        self.assertTrue(self.keys("Enter")["failed"])
        self.assertEqual(dossier(state), dossier(self.engine.call("selection-state")))

    def test_destinations_have_a_unique_purpose_and_finish_with_actual_records(self):
        brands = set()
        for index in range(1, 11):
            with self.subTest(index=index):
                state = self.begin(f"chrome-{index:02}", seed=417 + index)
                initial = dossier(state)
                self.assertTrue(initial["note"])
                self.assertFalse(initial["done"] or initial["action"])
                self.assertFalse(any(i["primary"] or i["detail"] for i in initial["items"]))
                brands.add(initial["brand"])
                values = {}
                for _ in range(140):
                    if state["finished"]:
                        break
                    form = (active(state).get("fieldPage") or {}).get("dossier")
                    if form:
                        self.assertEqual(initial["kind"], form["kind"])
                        self.assertLessEqual(sum(i["focused"] for i in form["items"]), 1)
                        for i, item in enumerate(form["items"]):
                            if item["state"] == "pending":
                                values[i] = (item["primary"], item["detail"])
                            if item["state"] == "saved" and i in values:
                                self.assertEqual(values[i], (item["primary"], item["detail"]))
                    state = self.keys(*boards.guided(state))
                final = dossier(state)
                self.assertTrue(state["finished"] and final["done"])
                self.assertFalse(final["action"])
                self.assertTrue(final["items"])
                self.assertEqual(initial["issue"], final["issue"])
                for item in final["items"]:
                    self.assertTrue(item["primary"] and item["detail"])
                    self.assertEqual("saved", item["state"])
                    self.assertFalse(item["focused"])
                    self.assertEqual(item["type"] == "link", item["detail"].startswith("https://"))
                    self.assertNotRegex(item["label"], "Вкладка|Закрыта|Посещённая|Готово")
                if index == 8:
                    self.assertEqual({"Старт", "Финиш", "Организаторы"}, {i["label"] for i in final["items"]})
                    self.assertEqual(2, len({i["detail"] for i in final["items"] if i["type"] == "link"}))
        self.assertEqual(10, len(brands))

    def test_earlier_edition_and_final_evidence_are_distinct_for_all_six_callers(self):
        start = self.begin("night-01")
        ticket = re.search(r"\d+", start["heading"])[0]
        self.assertIn("WP-" + ticket, dossier(start)["issue"])
        for n in (2, 3, 4):
            listing = self.keys(f"LCtrl+{n}", "Home")
            document = active(listing)["fieldPage"]["web"]
            items = document["items"]
            ordinary = [item for item in items if item["code"] != "ST-002"]
            pairs = Counter(item["name"] for item in ordinary)
            self.assertEqual([2] * 6, sorted(pairs.values()))
            callback = [item for item in items if item["code"] == "ST-002"]
            self.assertEqual(int(document["site"] == "calls"), len(callback))
            if callback:
                self.assertEqual("21:06 · повторный", callback[0]["value"])
            seen = set()
            for entry in items:
                opened = self.keys("Enter")
                doc = active(opened)["fieldPage"]["web"]["items"][0]
                self.assertEqual(entry["code"], doc["code"])
                seen.add((doc["note"], doc["text"]))
                self.assertTrue(doc["note"] and doc["text"])
                self.keys("LAlt+Left", "Down")
            self.assertEqual(len(items), len(seen))
