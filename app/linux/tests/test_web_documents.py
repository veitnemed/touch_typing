"""Practice the same links by their published identity, never the answer index."""
import re

import test_field_assignments as assignments
import test_field_chrome_protocol as browser
from test_field_chrome_protocol import active
from test_selection_live import EditorCase


def page(state):
    return active(state)["fieldPage"]


def web(state):
    return page(state)["web"]


class PublicationNavigation(EditorCase):
    begin = assignments.FieldAssignments.begin
    gesture = assignments.FieldAssignments.gesture
    keys = assignments.FieldAssignments.keys
    write = browser.FieldChromeProtocol.write
    state = browser.FieldChromeProtocol.state

    def pointer(self, current, action, index):
        return self.engine.call("selection-pointer", session=current["session"],
                                windowId=active(current)["id"], source="field-page", action=action, index=index)

    def find(self, fragment):
        self.keys("LCtrl+F", "LCtrl+A")
        return self.write(fragment)

    def test_guide_opens_by_restoring_the_closed_tab_for_each_starting_layout(self):
        for desktop in ("ubuntu", "windows"):
            layouts = set()
            for seed in range(9):
                with self.subTest(desktop=desktop, seed=seed):
                    state = self.begin("chrome-06", desktop, seed)
                    layouts.add(len(state["tabs"]))
                    restored = self.keys("LCtrl+LShift+T", "Home")
                    self.assertEqual(1, restored["solved"])
                    self.assertEqual("https://double.test", active(restored)["url"])
                    self.assertTrue(active(restored)["title"].startswith("Шаблоны"))
                    self.assertEqual("guide", web(restored)["family"])
                    self.assertTrue(page(self.keys("Enter"))["detail"])
                    self.assertFalse(page(self.keys("LAlt+Left"))["detail"])
            self.assertEqual({2, 3}, layouts)

    def test_schedule_is_searchable_in_reading_order_and_preserves_choice_across_history(self):
        for profile in ("ubuntu", "windows"):
            mission = self.begin("chrome-01", profile)
            site = self.keys("LCtrl+2")
            content = web(site)
            self.assertEqual("cinema", content["family"])
            self.assertTrue(content["cover"] and content["alt"])
            self.assertEqual("brand", web(self.find(content["brand"].lower()))["match"]["node"])
            self.assertEqual("title", web(self.find(content["title"]))["match"]["node"])
            self.assertEqual("intro", web(self.find(content["intro"][:12]))["match"]["node"])
            self.assertIsNone(web(self.find(content["alt"][:15]))["match"])
            movie, hour = re.search(r"· «([^»]+)» после (\d+):00", mission["task"]).groups()
            pair = [item for item in content["items"] if item["name"] == movie]
            self.assertEqual(2, len(pair))
            self.assertEqual(pair[0]["note"], pair[1]["note"])
            self.assertNotEqual(pair[0]["value"], pair[1]["value"])
            found = self.find(movie.upper())
            self.assertEqual(2, web(found)["count"])
            self.assertEqual(pair[0]["index"], found["cursor"])
            previous = self.keys("LShift+F3")
            self.assertEqual((2, pair[1]["index"]), (web(previous)["current"], previous["cursor"]))
            self.assertEqual(1, web(self.keys("Enter"))["current"])
            if int(pair[0]["value"][:2]) <= int(hour):
                self.keys("F3")
            result = self.keys("Esc")
            chosen = content["items"][result["cursor"]]
            self.assertGreater(int(chosen["value"][:2]), int(hour))
            detail = self.keys("Enter")
            self.assertEqual(chosen["id"], web(detail)["items"][0]["id"])
            self.assertTrue(active(detail)["url"].endswith("/" + chosen["id"]))
            self.assertEqual(0, detail["solved"])
            self.assertGreater(len(web(detail)["links"]), 1)
            other = self.keys("Tab", "Tab", "Tab", "Enter")
            self.assertNotEqual(active(detail)["url"], active(other)["url"])
            self.assertEqual(web(detail)["items"][0]["text"], web(other)["items"][0]["text"])
            back = self.keys("LAlt+Left")
            self.assertEqual((active(detail)["url"], 2), (active(back)["url"], web(back)["link"]))
            self.assertEqual(chosen["index"], self.keys("LAlt+Left")["cursor"])
            self.assertEqual(active(detail)["url"], active(self.keys("LAlt+Right"))["url"])

    def test_find_sees_only_published_text_and_links_of_this_detail(self):
        self.begin("chrome-01")
        listing = self.keys("LCtrl+2")
        detail = self.keys("End", "Enter")
        item = web(detail)["items"][0]
        self.assertTrue(item["text"])
        first = web(listing)["items"][0]["code"]
        self.assertEqual(0, web(self.find(first))["count"])
        text = self.find(item["text"][:12])
        self.assertEqual(f"i{item['index']}.text", web(text)["match"]["node"])
        self.assertEqual((0, 12), (web(text)["match"]["start"], web(text)["match"]["length"]))
        back = self.find(web(detail)["links"][0]["label"])
        self.assertEqual("l0", web(back)["match"]["node"])
        focused = self.keys("Esc")
        self.assertEqual(0, web(focused)["link"])
        returned = self.keys("Enter")
        self.assertEqual(active(listing)["url"], active(returned)["url"])
        self.assertFalse(returned["detail"])
        self.assertEqual(0, web(self.find(item["text"][:12]))["count"])
        self.assertEqual(0, returned["solved"])

    def test_links_are_bounded_by_document_and_scroll_does_not_change_selection(self):
        self.begin("chrome-01")
        listing = self.keys("LCtrl+2", "Down")
        self.assertEqual(listing, self.pointer(listing, "link", 0))
        scroll = self.keys("PageDown")
        self.assertEqual("page-down", web(scroll)["scroll"]["action"])
        top = self.keys("LCtrl+Home")
        self.assertEqual("top", web(top)["scroll"]["action"])
        self.assertGreater(web(top)["scroll"]["id"], web(scroll)["scroll"]["id"])
        self.assertEqual(listing["cursor"], top["cursor"])
        detail = self.keys("Enter")
        for i in (-1, len(web(detail)["links"]), 2**43, "0"):
            self.assertEqual(detail, self.pointer(detail, "link", i))
        end = self.keys("End")
        self.assertEqual("bottom", web(end)["scroll"]["action"])
        focused = self.keys("LShift+Tab")
        self.assertIsNone(web(focused)["scroll"])
        self.assertEqual(len(web(detail)["links"])-1, web(focused)["link"])
        self.assertEqual(0, web(self.keys("Tab"))["link"])
        copied = self.pointer(detail, "link", 1)
        self.assertEqual(active(detail)["url"], active(copied)["url"])
        self.assertEqual(" · ".join(detail["rows"][0]), copied["clipboard"])
        linked = self.pointer(detail, "link", 2)
        self.assertEqual(web(detail)["links"][2]["url"], active(linked)["url"])
        self.assertEqual(0, linked["solved"])

    def test_topical_content_survives_reopen_instead_of_changing_with_task(self):
        self.begin("workday-05")
        mail = self.keys("LAlt+LShift+Tab")
        self.assertEqual("mail", web(mail)["site"])
        self.assertNotEqual(web(mail)["title"], web(mail)["brand"])
        detail = self.keys("Down", "Enter")
        self.assertEqual(1, len(web(detail)["items"]))
        self.assertTrue(web(detail)["items"][0]["text"])
        guides = self.keys("LCtrl+LShift+T")
        self.assertEqual("guide", web(guides)["site"])
        self.assertGreater(len(set(r["note"] for r in web(guides)["items"])), 5)
        self.assertEqual(web(detail), web(self.keys("LCtrl+2")))
        self.assertEqual(0, detail["solved"])

    def test_tab_navigation_does_not_leak_find_or_detail_between_sources(self):
        counts, slots = set(), set()
        for seed in range(9):
            goal = self.begin("chrome-01", seed=seed)
            movie = re.search(r"· «([^»]+)» после", goal["task"])[1]
            schedule = web(self.keys("LCtrl+2"))
            rows = schedule["items"]
            counts.add(len(rows))
            slots.add(tuple(item["index"] for item in rows if item["name"] == movie))
            self.assertEqual(len(rows), len({x["id"] for x in rows}))
            self.assertTrue(all(not x["text"] for x in rows))
            self.find(rows[-1]["code"])
            chosen = self.keys("Esc", "Enter")
            venues = self.keys("LCtrl+3")
            self.assertEqual("screens", web(venues)["site"])
            self.assertFalse(venues["detail"])
            self.assertEqual("", venues["field"])
            self.assertNotEqual(web(chosen)["items"][0]["id"], web(venues)["items"][0]["id"])
            self.assertEqual(web(chosen), web(self.keys("LCtrl+2")))
        self.assertGreater(len(counts), 2)
        self.assertGreater(len(slots), 4)


    def test_heading_is_text_not_a_row_and_tab_finds_the_first_link(self):
        self.begin("chrome-01")
        original = self.keys("LCtrl+2", "End")
        title = web(original)["title"]
        self.find(title.lower())
        closed = self.keys("Esc")
        self.assertEqual(("title", True, -1), (web(closed)["match"]["node"], web(closed)["selection"], closed["cursor"]))
        text = self.keys("LCtrl+C", "Enter")
        self.assertEqual((title, active(original)["url"], 0), (text["clipboard"], active(text)["url"], text["solved"]))
        self.assertEqual(0, self.keys("Tab")["cursor"])
        self.assertTrue(self.keys("Enter")["detail"])

    def test_esc_and_copy_takes_the_match_only_but_a_page_action_copies_the_entry(self):
        for profile in ("ubuntu", "windows"):
            self.begin("chrome-01", profile)
            site = self.keys("LCtrl+2")
            self.find("сосед")
            found = self.keys("Esc")
            match = web(found)["match"]
            self.assertTrue(match and web(found)["selection"])
            item = web(site)["items"][match["row"]]
            self.assertEqual(item["name"][:5], self.keys("LCtrl+C")["clipboard"])
            article = self.keys("Enter")
            full = " · ".join(article["rows"][0])
            self.assertNotEqual(full, article["clipboard"])
            self.assertEqual(article["clipboard"], self.keys("LCtrl+C")["clipboard"])
            copy = self.keys("Tab", "Tab")
            focus = web(copy)["links"][web(copy)["link"]]
            self.assertTrue(focus["copy"])
            self.assertFalse(focus["url"])
            by_space = self.keys("Space")
            self.assertEqual((full, 0), (by_space["clipboard"], by_space["solved"]))
            self.assertFalse(web(by_space)["selection"])
            self.assertEqual(full, self.keys("Enter")["clipboard"])
            self.assertEqual(active(article)["url"], active(self.state())["url"])

    def test_expense_register_matches_the_two_receipts_when_tabs_move(self):
        def rubles(piece):
            return int(piece.replace(" ", "").rstrip("₽"))

        layouts = set()
        for seed in range(12, 19):
            self.begin("chrome-05", seed=seed)
            tabs = [web(self.keys(f"LCtrl+{n}")) for n in range(2, 5)]
            layouts.add(tuple(t["site"] for t in tabs))
            self.assertEqual({"stay", "ride", "costs"}, {t["site"] for t in tabs})
            rows = {t["site"]: t["items"] for t in tabs}
            staff = [r["name"] for r in rows["stay"]]
            employee = next(name for name in staff if staff.count(name) == 2)
            def value(section, test, key="note"):
                matches = [r for r in rows[section] if r["name"] == employee and test(r)]
                self.assertEqual(1, len(matches))
                return rubles(matches[0][key])
            paid = value("stay", lambda r: r["value"] == "Оплачено")
            fare = value("ride", lambda r: r["value"] != "8 мая")
            total = value("costs", lambda r: r["note"] == "С проездом", "value")
            self.assertEqual(total, paid + fare)
        self.assertGreater(len(layouts), 1)

    def test_publication_command_never_credits_a_physical_copy_shortcut(self):
        start = self.engine.call("selection-start", id="field-chrome-01", desktopProfile="ubuntu",
                                 seed=13, practiceSeconds=600, verifyClock=True)
        for _ in range(60):
            if start["solved"] == 2:
                break
            start = self.keys(*assignments.guided(start))
        self.assertEqual(2, start["solved"])
        report = self.engine.call("selection-finish")["practice"]
        skills = {row["id"]: row for row in report["skills"]}
        self.assertIn("transfer", skills)
        self.assertNotIn("copy", skills)
        self.assertIn("search", skills)
