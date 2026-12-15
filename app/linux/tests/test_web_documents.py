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


class BrowserFindHints(EditorCase):
    gesture = PublicationNavigation.gesture
    keys = PublicationNavigation.keys
    write = PublicationNavigation.write
    state = PublicationNavigation.state

    def cinema(self, desktop, seed=643, recall=True):
        first = self.engine.call("selection-start", id="field-chrome-01", desktopProfile=desktop,
                                 seed=seed, verifyClock=True, practiceSeconds=600, recall=recall)
        name, hour = re.search(r"· «([^»]+)» после (\d+):00", first["task"]).groups()
        listing = self.keys("LCtrl+2", "Home")
        target, = [item for item in web(listing)["items"]
                   if item["name"] == name and int(item["value"][:2]) > int(hour)]
        return target

    def change_query(self, query):
        self.keys("LCtrl+F", "LCtrl+A")
        return self.write(query) if query else self.tap("Backspace")

    def send_address(self):
        return self.keys("Esc", "Enter", "LCtrl+L", "LCtrl+C", "LCtrl+1", "LCtrl+V", "Enter")

    def assert_saved_address(self, state, target):
        destination = page(state)["dossier"]["items"][0]
        self.assertEqual("saved", destination["state"])
        self.assertTrue(destination["detail"].endswith("/" + target["id"]), destination)

    def test_short_and_unmatched_queries_offer_a_replacement_without_rewriting_the_field(self):
        for desktop in ("ubuntu", "windows"):
            for query in ("", "6", "5", ":", "Тихий двор 20:45"):
                with self.subTest(desktop=desktop, query=query):
                    target = self.cinema(desktop)
                    typed = self.change_query(query)
                    if query:
                        typed = self.tap("F3")
                    found = web(typed)
                    self.assertNotEqual(target["index"], typed["cursor"])
                    self.assertEqual("", typed["hint"])
                    hinted = self.tap("F1")
                    self.assertEqual((query, typed["caret"], typed["inputAnchor"], 0, 0), tuple(
                        hinted[k] for k in ("input", "caret", "inputAnchor", "solved", "errors")))
                    self.assertEqual(found["match"], web(hinted)["match"])
                    if query.endswith("20:45"):
                        self.assertEqual(0, web(hinted)["count"])
                    fragment, = re.findall(r"«([^»]+)»", hinted["hint"])
                    self.assertIn(fragment, target["name"])
                    if query:
                        self.assertTrue(hinted["hint"].startswith("Ctrl+A —"), hinted["hint"])
                    self.assertNotIn("F3", hinted["hint"])
                    if query == "6":
                        self.assertEqual((21, 2, "i1.code"), (found["count"], found["current"], found["match"]["node"]))
                        following = self.tap("F3")
                        self.assertEqual(("6", 3, 0), (following["input"], web(following)["current"], following["errors"]))
                        self.assertEqual(hinted["hint"], following["hint"])
                    armed = self.tap("LCtrl", "A")
                    self.assertTrue(armed["hint"].startswith("Введите «"), armed["hint"])
                    chosen = self.write(fragment)
                    self.assertEqual(2, web(chosen)["count"])
                    if chosen["cursor"] != target["index"]:
                        self.assertTrue(chosen["hint"].startswith("F3 —"))
                        chosen = self.tap("F3")
                    self.assertEqual(target["index"], chosen["cursor"])
                    self.assertTrue(chosen["hint"].startswith("Esc —"))
                    result = self.send_address()
                    self.assertEqual((1, 0), (result["solved"], result["errors"]))
                    self.assert_saved_address(result, target)

    def test_valid_alternatives_and_cycle_reach_the_same_record_without_error_or_extra_input(self):
        for desktop in ("ubuntu", "windows"):
            for form in ("partial", "name", "hour", "value", "code", "manual"):
                with self.subTest(desktop=desktop, form=form):
                    target = self.cinema(desktop)
                    alternatives = {"partial": target["name"][1:4].upper(), "name": target["name"].upper(),
                                    "hour": target["value"][:2], "value": target["value"],
                                    "code": target["code"].lower()}
                    if form != "manual":
                        chosen = self.change_query(alternatives[form])
                        original = web(chosen)
                        self.assertGreater(original["count"], 0)
                        last = self.tap("LShift", "F3")
                        self.assertEqual(original["count"], web(last)["current"])
                        self.assertEqual(original["match"], web(self.tap("F3"))["match"])
                        chosen = self.tap("F1")
                        for _ in range(original["count"]):
                            if chosen["cursor"] == target["index"]:
                                break
                            self.assertTrue(chosen["hint"].startswith("F3 —"), chosen["hint"])
                            chosen = self.tap("F3")
                        self.assertEqual(target["index"], chosen["cursor"])
                        self.assertEqual(alternatives[form], chosen["input"])
                        self.assertTrue(chosen["hint"].startswith("Esc —"))
                        outcome = self.send_address()
                    else:
                        self.keys(*(["Down"] * target["index"]))
                        outcome = self.keys("Enter", "LCtrl+L", "LCtrl+C", "LCtrl+1", "LCtrl+V", "Enter")
                    self.assertEqual((1, 0), (outcome["solved"], outcome["errors"]))
                    self.assert_saved_address(outcome, target)
                    performed = self.engine.call("selection-finish")["practice"]["skills"]
                    self.assertEqual(form != "manual", any(row["id"] == "search" and row["solved"] for row in performed))

    def test_wrong_address_is_rejected_and_f7_does_not_change_find_or_selection(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                target = self.cinema(desktop)
                wanted_site = active(self.state())["url"]
                self.keys("LCtrl+3")
                self.change_query("совпадений нет здесь")
                other = self.tap("F1")
                self.assertEqual(0, web(other)["count"])
                self.assertTrue(other["hint"].startswith("Esc —"))
                self.assertNotIn(target["name"], other["hint"])
                self.keys("F1", "Esc", "LCtrl+2", "Home")
                first = self.change_query("6")
                bad = self.keys("F3", "LShift+Left")
                self.assertNotEqual(first["cursor"], bad["cursor"])
                self.assertNotEqual(bad["caret"], bad["inputAnchor"])
                demo = self.engine.call("selection-demo", session=bad["session"])
                self.assertTrue(any(step["keys"] == "Ctrl + F" for step in demo["steps"]))
                self.assertEqual((1, 0), tuple(demo["steps"][-1]["state"][key] for key in ("solved", "errors")))
                live = self.engine.call("selection-demo-end", session=bad["session"])
                for key in ("input", "caret", "inputAnchor", "cursor", "field", "clipboard", "rows", "solved", "errors"):
                    self.assertEqual(bad[key], live[key], key)
                self.assertEqual(web(bad), web(live))
                rejected = self.send_address()
                self.assertEqual((0, 1, True), (rejected["solved"], rejected["errors"], rejected["failed"]))
                self.assertIn("Сверьте запись", rejected["feedback"])
                detail = self.keys("LCtrl+2")
                self.assertNotEqual(wanted_site, active(detail)["url"])
                detail = self.change_query(target["name"] + " ?")
                self.assertEqual(0, web(detail)["count"])
                self.assertTrue(self.tap("F1")["hint"].startswith("Esc —"))
                self.keys("Esc", "LAlt+Left")
                found = self.change_query(target["value"])
                self.assertEqual(target["index"], found["cursor"])
                result = self.send_address()
                self.assertEqual((1, 1), (result["solved"], result["errors"]))
                self.assert_saved_address(result, target)
