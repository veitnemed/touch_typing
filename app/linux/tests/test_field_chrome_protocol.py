"""Exercise browser focus, navigation and lesson evidence under both desktop profiles."""

import re
from urllib.parse import urlsplit
from xml.etree import ElementTree

import test_field_assignments as assignments
from test_selection_live import EditorCase


def active(state):
    return next(window for window in state["scene"]["windows"] if window["active"])


class FieldChromeProtocol(EditorCase):
    begin = assignments.FieldAssignments.begin
    gesture = assignments.FieldAssignments.gesture
    keys = assignments.FieldAssignments.keys

    def state(self):
        return self.engine.call("selection-state")

    def write(self, text):
        for char in text:
            key = "Space" if char == " " else char.upper()
            self.engine.call("selection-key", key=key, pressed=True, repeat=False, character=char)
            self.key(key, False)
        return self.state()

    def follow_hints(self, state, predicate):
        for _ in range(90):
            if predicate(state):
                return state
            self.assertFalse(state["finished"], state["task"])
            state = self.keys(*assignments.guided(state))
        self.fail((state["task"], state["hint"], state["feedback"]))

    def test_address_refocus_copy_cut_undo_and_escape_keep_the_actual_input(self):
        for profile in ("ubuntu", "windows"):
            with self.subTest(profile=profile):
                self.begin("chrome-09", profile)
                original = self.keys("LCtrl+L")["input"]
                typed = self.write("maun.test")
                self.assertEqual("maun.test", typed["input"])
                focused = self.keys("LAlt+D")
                self.assertEqual(("maun.test", 0, 9), (focused["input"], focused["inputAnchor"], focused["caret"]))
                copied = self.keys("LCtrl+C")
                self.assertEqual(("address", "http://maun.test/"), (copied["field"], copied["clipboard"]))
                cut = self.keys("Home", "LShift+Right", "LShift+Right", "LCtrl+X")
                self.assertEqual(("un.test", "ma"), (cut["input"], cut["clipboard"]))
                restored = self.keys("LCtrl+Z")
                self.assertEqual(("maun.test", 0, 2), (restored["input"], restored["inputAnchor"], restored["caret"]))
                self.assertEqual("un.test", self.keys("LCtrl+Y")["input"])
                reverted = self.keys("Esc")
                self.assertEqual(("address", original), (reverted["field"], reverted["input"]))
                self.assertEqual(len(original), abs(reverted["caret"] - reverted["inputAnchor"]))

    def test_copy_expands_only_a_complete_bare_lesson_url(self):
        self.begin("chrome-09")
        for text, expected in (("desk.test", "http://desk.test/"), ("alias.test/jun", "http://alias.test/jun"),
                               ("notes.txt", "notes.txt"), ("two words", "two words")):
            self.keys("LCtrl+L")
            self.write(text)
            copied = self.keys("LCtrl+A", "LCtrl+C")
            self.assertEqual((text, expected, 0), (copied["input"], copied["clipboard"], copied["solved"]))
        self.keys("LCtrl+L")
        self.write("desk.test1")
        partial = self.keys("Home", "LShift+End", "LShift+Left", "LCtrl+C")
        self.assertEqual("desk.test", partial["clipboard"])
        self.keys("Esc", "Esc", "LCtrl+F")
        self.write("desk.test")
        self.assertEqual("desk.test", self.keys("LCtrl+A", "LCtrl+C")["clipboard"])

    def test_minimize_and_return_preserves_the_unsent_address_and_selection(self):
        for profile, minimize in (("ubuntu", ("LSuper+H",)), ("windows", ("LSuper+Down", "LSuper+Down"))):
            with self.subTest(profile=profile):
                window = active(self.begin("workday-05", profile))["id"]
                self.keys("LCtrl+L")
                self.write("draft.test")
                before = self.keys("Home", "LShift+Right", "LShift+Right")
                self.assertNotEqual(window, active(self.keys(*minimize))["id"])
                after = self.keys("LAlt+Tab")
                self.assertEqual(window, active(after)["id"])
                for key in ("field", "input", "inputAnchor", "caret", "solved"):
                    self.assertEqual(before[key], after[key], key)

    def test_unsent_address_and_selection_belong_to_their_tab(self):
        for profile in ("ubuntu", "windows"):
            with self.subTest(profile=profile):
                self.begin("chrome-01", profile)
                original = self.keys("LCtrl+2", "LCtrl+L")["input"]
                self.write("pending.test")
                edited = self.keys("Home", "LShift+Right", "LShift+Right")
                other = self.keys("LCtrl+1", "LCtrl+L")
                self.assertNotEqual(edited["input"], other["input"])
                restored = self.keys("LCtrl+2")
                proof = ("field", "input", "inputAnchor", "caret")
                self.assertEqual(tuple(edited[k] for k in proof), tuple(restored[k] for k in proof))
                self.assertEqual("pending.test", self.keys("LCtrl+Z")["input"])
                self.keys("LCtrl+A", "Backspace", "LCtrl+1")
                reverted = self.keys("LCtrl+2")
                self.assertEqual((original, 0, len(original)),
                                 (reverted["input"], reverted["inputAnchor"], reverted["caret"]))
                self.write("not-committed.test")
                closed = self.keys("LCtrl+W", "LCtrl+LShift+T", "LCtrl+L")
                self.assertEqual(original, closed["input"])

    def test_full_link_copy_keeps_omnibox_and_partial_copy_is_not_a_lesson_link(self):
        self.begin("chrome-01")
        detail = self.keys("LCtrl+2", "Home", "Enter", "LCtrl+L")
        address = detail["input"]
        partial = self.keys("Home", "LShift+Right", "LCtrl+C")
        self.assertEqual((address[:1], "address"), (partial["clipboard"], partial["field"]))
        copied = self.keys("LCtrl+L", "LCtrl+C")
        self.assertEqual((address, "address"), (copied["clipboard"], copied["field"]))

    def test_history_search_enter_does_not_open_an_unfocused_result(self):
        for profile in ("ubuntu", "windows"):
            with self.subTest(profile=profile):
                state = self.begin("chrome-07", profile)
                reference = state["task"].split()[-1].rstrip(".")
                self.keys("LCtrl+H")
                self.write(reference)
                filtered = self.keys("LCtrl+H", "Down", "Enter")
                self.assertEqual((0, "history", reference), (filtered["solved"], filtered["field"], filtered["input"]))
                blurred = self.keys("Esc", "Enter")
                self.assertEqual((0, "", "chrome://history"), (blurred["solved"], blurred["field"], active(blurred)["url"]))
                self.assertEqual("", active(blurred)["historySearch"])
                self.tap("LCtrl", "F")
                self.write(reference)
                for focus in ("clear", "side", "date", "check", "link"):
                    selected = self.tap("Tab")
                    self.assertEqual((0, focus, "chrome://history", reference),
                                     (selected["solved"], active(selected)["historyFocus"],
                                      active(selected)["url"], active(selected)["historySearch"]))
                self.assertEqual("check", active(self.tap("LShift", "Tab"))["historyFocus"])
                checked = self.tap("Space")
                w = active(checked)
                self.assertEqual((0, [w["entries"][0]["path"]]), (checked["solved"], w["historyChecked"]))
                self.assertFalse(active(self.tap("Space"))["historyChecked"])
                self.tap("Tab")
                visited = self.tap("Enter")
                self.assertEqual(1, visited["solved"])
                self.assertTrue(active(visited)["url"].endswith(reference))
                returned = self.keys("LAlt+Left", "Esc")
                self.assertEqual("chrome://history", active(returned)["url"])
                self.assertEqual(1, returned["solved"])
                again = self.keys("LAlt+Right")
                self.assertEqual(active(visited)["url"], active(again)["url"])

    def run_route(self, desktop, route):
        start = self.engine.call('selection-start', id='field-chrome-01', desktopProfile=desktop,
                                 seed=12, practiceSeconds=600, verifyClock=True)
        title, after = re.search(r'· «([^»]+)» после (\d+):00', start['task']).groups()
        source = self.keys('LCtrl+2')
        rows = source['rows']
        expected = next(i for i, row in enumerate(rows) if row[1] == title and int(row[2][:2]) >= int(after))
        if route in {'find', 'abandon', 'replace-clipboard', 'unsolved'}:
            fragment = re.search(r'Ctrl\+F — найти «([^»]+)»', source['hint'])[1]
            self.keys('LCtrl+F')
            selected = self.write(fragment)
            if selected['cursor'] != expected:
                self.tap('F3')
            self.assertEqual(expected, self.tap('Esc')['cursor'])
        if route == 'replace-clipboard':
            self.keys('Enter', 'LCtrl+L', 'LCtrl+C', 'LAlt+Left')
        if route == 'empty':
            self.keys('LCtrl+F', 'Esc')
        if route not in {'find', 'unsolved'}:
            if route == 'abandon':
                self.tap('Up' if expected > 0 else 'Down')
            self.keys('Home', *(['Down'] * expected))
        if route != 'unsolved':
            resolved = self.keys('Enter', 'LCtrl+L', 'LCtrl+C', 'LCtrl+1', 'LCtrl+V', 'Enter')
            self.assertEqual((1, 0), (resolved['solved'], resolved['errors']))
        report = self.engine.call('selection-finish')['practice']
        return {row['id']: row for row in report['skills']}

    def test_only_the_accepted_found_record_earns_search_evidence(self):
        for desktop in ('windows', 'ubuntu'):
            for route in ('direct', 'empty', 'abandon', 'replace-clipboard', 'unsolved', 'find'):
                with self.subTest(desktop=desktop, route=route):
                    result = self.run_route(desktop, route)
                    if route == 'find':
                        self.assertEqual(1, result['search']['solved'])
                        records = ElementTree.parse(self.path).findall('./LiveSkills/LiveSkillRecord')
                        self.assertEqual(1, sum(row.get('Key') == f'{desktop}/search' for row in records))
                    else:
                        self.assertNotIn('search', result)
                        self.assertEqual(int(route != 'unsolved'), int('url' in result))

    def test_history_controls_without_hits_and_escape_never_open_fallback_row(self):
        for profile in ("ubuntu", "windows"):
            with self.subTest(profile=profile):
                self.begin("chrome-07", profile)
                self.tap("LCtrl", "H")
                self.write("unknown-title")
                for stop in ("clear", "side", "date", "search"):
                    state = self.tap("Tab")
                    window = active(state)
                    self.assertEqual((stop, -1, [], 0), (window["historyFocus"], window["item"], window["entries"], state["solved"]))
                restored = self.keys("Tab", "Enter")
                self.assertEqual(("history", "", 0), (restored["field"], restored["input"], restored["solved"]))
                self.assertTrue(active(restored)["entries"])
                for stop in ("side", "date", "check", "link", "menu"):
                    self.assertEqual(stop, active(self.tap("Tab"))["historyFocus"])
                menu = self.tap("Enter")
                self.assertTrue(active(menu)["historyOptions"])
                self.assertTrue(menu["consumesEscape"])
                closed = self.tap("Esc")
                self.assertFalse(closed["paused"])
                self.assertFalse(active(closed)["historyOptions"])
                opened = self.keys("Enter", "Enter")
                self.assertEqual(("history", 0), (opened["field"], opened["solved"]))
                self.assertEqual(urlsplit(active(menu)["entries"][0]["path"]).hostname, opened["input"])

    def test_find_focus_copies_its_selection_and_does_not_navigate_away_from_detail(self):
        self.begin("chrome-01")
        detail = self.keys("LCtrl+2", "Home", "Enter")
        address = active(detail)["url"]
        word = detail["rows"][0][1].split()[0]
        self.keys("LCtrl+F")
        found = self.write(word)
        self.assertEqual((address, "find", word), (active(found)["url"], found["field"], found["input"]))
        arrows = self.keys("Down", "Up")
        self.assertEqual((found["cursor"], "find", word), (arrows["cursor"], arrows["field"], arrows["input"]))
        self.assertEqual("", self.keys("LCtrl+C")["clipboard"])
        copied = self.keys("LCtrl+A", "LCtrl+C")
        self.assertEqual((address, "find", word), (active(copied)["url"], copied["field"], copied["clipboard"]))
        repeated = self.keys("Esc", "F3")
        self.assertEqual((address, "find"), (active(repeated)["url"], repeated["field"]))
        self.assertNotEqual(address, active(self.keys("Esc", "LAlt+Left"))["url"])
        self.assertEqual(address, active(self.keys("LAlt+Right"))["url"])

    def test_temporary_tab_restore_recovers_identity_and_its_navigation_trail(self):
        for profile in ("ubuntu", "windows"):
            with self.subTest(profile=profile):
                state = self.begin("chrome-01", profile)
                listing = state["tabs"][1]["path"]
                self.keys("LCtrl+T")
                self.write(listing)
                self.keys("Enter", "Home")
                detail = self.tap("Enter")
                browser = active(detail)
                self.assertTrue(browser["canGoBack"])
                self.assertNotEqual(listing, browser["url"])
                closed = self.keys("LCtrl+F4")
                self.assertEqual(len(detail["tabs"]) - 1, len(closed["tabs"]))
                restored = self.keys("LCtrl+LShift+T")
                self.assertEqual(browser["url"], active(restored)["url"])
                self.assertEqual(len(detail["tabs"]), len(restored["tabs"]))
                self.assertEqual(listing, active(self.keys("LAlt+Left"))["url"])
                self.assertEqual(browser["url"], active(self.keys("LAlt+Right"))["url"])

    def test_browser_tab_shortcuts_stay_in_the_host_and_workspace_fallback_is_distinct(self):
        for profile in ("ubuntu", "windows"):
            with self.subTest(profile=profile):
                state = self.begin("workday-05", profile)
                browser = active(state)
                self.assertEqual("chrome", browser["app"])
                blank = self.keys("LCtrl+T")
                self.assertEqual(browser["id"], active(blank)["id"])
                previous = self.keys("LCtrl+PageUp")
                self.assertEqual((browser["id"], browser["url"]), (active(previous)["id"], active(previous)["url"]))
                rightmost = self.keys("LCtrl+9")
                self.assertEqual("about:blank", active(rightmost)["url"])
                again = self.keys("LCtrl+PageDown")
                self.assertEqual(browser["url"], active(again)["url"])
                following = self.keys("LCtrl+LAlt+PageDown")
                self.assertNotEqual(browser["id"], active(following)["id"])
                reversed_ = self.keys("LCtrl+LAlt+PageUp")
                self.assertEqual(browser["id"], active(reversed_)["id"])

    def test_history_tab_cannot_pose_as_new_tab_for_the_address_step(self):
        state = self.begin("chrome-09")
        target = state["task"].split()[-1]
        self.keys("LCtrl+H", "LCtrl+L")
        self.write(target)
        wrong_context = self.tap("Enter")
        self.assertEqual((0, "chrome://history"), (wrong_context["solved"], active(wrong_context)["url"]))
        self.keys("LCtrl+T")
        self.write(target)
        correct = self.tap("Enter")
        self.assertEqual(1, correct["solved"])
        self.assertTrue(active(correct)["url"].endswith(target))

    def test_home_visits_the_current_tab_and_cannot_replace_a_new_tab(self):
        start = self.begin("chrome-09")
        destination = start["task"].split()[-1]
        window = active(start)
        tab_id = window["tabs"][window["activeTab"]]["id"]
        home = self.keys("LAlt+Home")
        current = active(home)
        self.assertEqual("about:blank", current["url"])
        self.assertEqual(tab_id, current["tabs"][current["activeTab"]]["id"])
        self.assertEqual(len(start["tabs"]), len(home["tabs"]))
        self.keys("LCtrl+L")
        self.write(destination)
        self.assertEqual(0, self.tap("Enter")["solved"])
        self.assertEqual(window["url"], active(self.keys("LAlt+Left"))["url"])
        self.keys("LCtrl+T")
        self.write(destination)
        self.assertEqual(1, self.tap("Enter")["solved"])

    def test_browser_address_host_can_change_case_but_record_path_cannot(self):
        self.begin("chrome-01")
        address = active(self.keys("LCtrl+2", "Home", "Enter"))["url"]
        url = urlsplit(address)
        self.assertNotEqual(url.path, url.path.upper())
        self.keys("LCtrl+T")
        self.write(url.scheme + "://" + url.netloc + url.path.upper())
        incorrect = self.tap("Enter")
        self.assertEqual("about:blank", active(incorrect)["url"])
        self.assertIn("Адреса нет", incorrect["feedback"])
        self.keys("LCtrl+A")
        self.write(url.netloc.upper() + url.path)
        correct = self.tap("Enter")
        self.assertEqual(address, active(correct)["url"])

    def test_workday_verification_requires_a_successful_paste_from_the_current_draft(self):
        for profile in ("ubuntu", "windows"):
            with self.subTest(profile=profile):
                state = self.begin("workday-05", profile)
                proof = self.follow_hints(state, lambda s: "Проверьте ссылку из письма" in s["task"] and
                                          s["clipboard"].startswith("https://") and s["hint"].startswith("Ctrl+T"))
                url = proof["clipboard"]
                step = proof["solved"]
                self.keys("LCtrl+T")
                self.write("x" * 96)
                failed_paste = self.keys("LCtrl+V")
                self.assertEqual("x" * 96, failed_paste["input"])
                self.keys("LCtrl+A")
                self.write(url)
                typed = self.tap("Enter")
                self.assertEqual(step, typed["solved"])
                self.assertEqual(url, active(typed)["url"])
                pasted = self.keys("LCtrl+T", "LCtrl+V")
                self.assertEqual(url, pasted["input"])
                self.write("z")
                self.assertEqual(url, self.keys("LCtrl+Z")["input"])
                verified = self.tap("Enter")
                self.assertEqual(step + 1, verified["solved"])
                self.assertEqual(url, active(verified)["url"])

    def test_find_and_direct_navigation_resolve_the_same_row_by_its_content(self):
        seed = 12
        state = self.begin("chrome-01", seed=seed)
        title, after = re.search(r"· «([^»]+)» после (\d+):00", state["task"]).groups()
        source = self.keys("LCtrl+2")
        rows = source["rows"]
        fragment = re.search(r"^Ctrl\+F — найти «([^»]+)»", source["hint"])[1]
        self.assertIn(fragment, title)
        matches = [i for i, row in enumerate(rows) if row[1] == title]
        expected = next(i for i in matches if int(rows[i][2][:2]) >= int(after))
        finder = self.keys("LCtrl+F")
        self.assertTrue(finder["hint"].startswith(f"Введите «{fragment}»"))
        selected = self.write(fragment)
        self.assertEqual(matches[0], selected["cursor"])
        if matches[0] != expected:
            self.tap("F3")
        self.assertEqual(expected, self.tap("Esc")["cursor"])
        from_find = self.keys("Enter", "LCtrl+L", "LCtrl+C", "LCtrl+1", "LCtrl+V", "Enter")
        self.assertEqual((1, 0), (from_find["solved"], from_find["errors"]))
        self.begin("chrome-01", seed=seed)
        self.keys("LCtrl+2", "Home", *(["Down"] * expected))
        from_list = self.keys("Enter", "LCtrl+L", "LCtrl+C", "LCtrl+1", "LCtrl+V", "Enter")
        self.assertEqual((1, 0), (from_list["solved"], from_list["errors"]))
        self.assertEqual(from_find["rows"], from_list["rows"])
