"""File operations belong to the visible window and selected objects."""
from test_field_assignments import guided, labels
from test_field_desktop import FieldDesktopCase


class FolderViewTests(FieldDesktopCase):
    def test_folder_navigation_is_local_even_when_destination_is_already_open(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                desk = self.begin(desktop+"-02", desktop)
                source = self.keys("LAlt+2", "Home", "Down", "Down")
                source_path = self.active(source)["folder"]
                name = source["rows"][2][0]
                self.keys("LAlt+1")
                parent = self.keys("LAlt+Up")
                opened = self.click(parent, "explorer", "manager-open", path=source_path)
                self.assertEqual(self.active(desk)["id"], self.active(opened)["id"])
                self.assertEqual(0, opened["active"])
                self.assertEqual(source["rows"], opened["rows"])
                self.assertEqual(0, opened["cursor"])
                self.assertEqual(source_path, self.active(opened)["folder"])
                self.assertEqual(source["tabs"][1]["title"], opened["tabs"][0]["title"])
                self.keys("End", "LAlt+2")
                self.assertEqual(name, self.keys("LCtrl+C")["clipboard"])
                self.assertEqual(source["rows"], self.keys("LAlt+1")["rows"])
                back = self.keys("LAlt+Left")
                self.assertEqual(self.active(parent)["folder"], self.active(back)["folder"])
                self.assertEqual(source_path, self.active(self.keys("LAlt+Right"))["folder"])
                restored = self.tap("Esc")
                self.assertEqual(desk["tabs"], restored["tabs"])
                self.assertEqual(desk["rows"], restored["rows"])

    def test_independent_windows_can_complete_work_and_see_each_others_changes(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                desk = self.begin(desktop+"-06", desktop)
                original = self.keys("LAlt+2", "Home")
                target = next(i for i, row in enumerate(original["rows"]) if row[0] in desk["task"])
                extra = self.keys("LCtrl+T" if desktop == "ubuntu" else "LCtrl+N")
                self.assertEqual(4, len(extra["tabs"]))
                self.assertEqual(3, extra["active"])
                self.assertEqual("", extra["field"])
                self.assertEqual(original["rows"], extra["rows"])
                selected = self.keys("Home", *(["Down"]*target), "Delete", "Enter")
                self.assertEqual(1, selected["solved"])
                self.assertEqual(len(original["rows"])-1, len(selected["rows"]))
                other = self.keys("LAlt+2")
                self.assertEqual(selected["rows"], other["rows"])
                self.assertEqual(4, len(other["tabs"]))
                undo = self.keys("LCtrl+Z")
                self.assertEqual(2, undo["solved"])
                self.assertEqual(original["rows"], self.keys("LAlt+4")["rows"])
                copied = self.keys("Home", *(["Down"]*target), "LCtrl+C")
                delivered = self.keys("LAlt+1", "LCtrl+V")
                self.assertEqual(3, delivered["solved"])
                self.assertEqual(copied["clipboard"], delivered["rows"][0][0])
                self.assertEqual(0, delivered["errors"])
                self.assertEqual(3, len(self.keys("LAlt+4", "LCtrl+W")["tabs"]))

    def test_extra_view_creation_does_not_move_parent_from_documents(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                start = self.begin(desktop+"-01", desktop)
                name = start["task"].rstrip(".").split()[-1]
                extra = self.keys("LCtrl+N", "LCtrl+LShift+N", *labels(name), "Enter")
                self.assertEqual(name, extra["rows"][0][0])
                child = self.tap("Enter")
                self.assertEqual(2, child["solved"])
                self.assertTrue(self.active(child)["folder"].endswith("/"+name))
                # Ctrl+N opened another window. Alt+1 only selects a tab
                # within the current Files window.
                other = self.keys("LAlt+Tab")
                self.assertEqual(self.active(start)["folder"], self.active(other)["folder"])
                self.assertIn(name, [e["title"] for e in self.active(other)["entries"]])
                first = self.tap("Enter")
                self.assertEqual(self.active(child)["folder"], self.active(first)["folder"])
                self.assertEqual(0, first["active"])
                self.assertEqual(0, first["errors"])

    def test_multiple_folder_views_are_bounded_and_close_only_the_chosen_one(self):
        start = self.begin("ubuntu-01")
        full = self.keys(*(["LCtrl+N"]*16))
        self.assertEqual(9, len(full["tabs"]))
        self.assertEqual(7, len(full["scene"]["windows"]))
        tidied = self.keys(*(["LCtrl+W"]*6))
        self.assertEqual(start["tabs"], tidied["tabs"])
        self.assertEqual(1, len(tidied["scene"]["windows"]))
        self.assertEqual(start["task"], tidied["task"])

    def test_enter_requires_the_created_folder_to_be_selected(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                start = self.begin(desktop+"-01", desktop)
                name = start["task"].rstrip(".").split()[-1]
                created = self.keys("LCtrl+LShift+N", *labels(name), "Enter")
                self.assertEqual(1, created["solved"])
                untouched = self.keys("LCtrl+Space", "Enter")
                self.assertEqual(1, untouched["solved"])
                self.assertEqual([], self.active(untouched)["fieldPage"]["selected"])
                self.assertEqual(created["tabs"], untouched["tabs"])
                opened = self.keys("LCtrl+Space", "Enter")
                self.assertEqual(2, opened["solved"])
                self.assertTrue(self.active(opened)["folder"].endswith(name))

    def test_correct_path_reuses_the_tab_and_window_that_received_the_address(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                state = self.begin(desktop+"-07", desktop)
                for _ in range(40):
                    if state["solved"] == 3:
                        break
                    state = self.keys(*guided(state))
                self.assertEqual(3, state["solved"])
                target = state["task"].split()[-1]
                extra = self.keys("LCtrl+N")
                if desktop == "windows":
                    prepared = self.keys("LSuper+Left", "Esc")
                    self.assertEqual("snapped-left", self.active(prepared)["state"])
                else:
                    prepared = self.keys("LCtrl+T")
                    self.assertEqual(2, len(self.active(prepared)["tabs"]))
                window = self.active(prepared)
                resolved = self.keys("LCtrl+L", *labels(target), "Enter")
                self.assertEqual(4, resolved["solved"])
                actual = self.active(resolved)
                for key in ("id", "state", "activeTab"):
                    self.assertEqual(window[key], actual[key], key)
                self.assertEqual([x["id"] for x in window["tabs"]], [x["id"] for x in actual["tabs"]])
                self.assertEqual(self.active(extra)["folder"], self.active(self.keys("LAlt+Left"))["folder"])
                self.assertEqual(actual["folder"], self.active(self.keys("LAlt+Right"))["folder"])

    def test_search_down_stays_in_results_and_copy_uses_the_visible_file(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop+"-02", desktop)
                src = self.keys("LAlt+3")
                name = next(row[0] for row in src["rows"] if row[0] in src["task"])
                results = self.keys("LCtrl+F", *labels(name), "Down", "Down")
                window = self.active(results)
                self.assertEqual("file-results", window["focus"])
                self.assertEqual([name], [e["title"] for e in window["entries"]])
                self.assertEqual(0, window["item"])
                self.assertEqual([0], window["fieldPage"]["selected"])
                self.assertEqual("file-search", self.active(self.tap("Tab"))["focus"])
                self.assertEqual(name, self.keys("Down", "LCtrl+C")["clipboard"])
                done = self.keys("LAlt+1", "LCtrl+V")
                self.assertEqual(1, done["solved"])
                self.assertEqual(0, done["errors"])

    def test_search_preserves_identity_for_filtered_multiple_selection_and_parent_folders(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                start = self.begin(desktop+"-01", desktop)
                self.keys("LAlt+Up", "LCtrl+F")
                for c in "Документы":
                    self.engine.call("selection-key", key="A", pressed=True, character=c)
                    self.key("A", False)
                filtered = self.tap("Down")
                self.assertEqual(1, len(self.active(filtered)["entries"]))
                self.assertEqual(self.active(start)["folder"], self.active(self.tap("Enter"))["folder"])
                self.keys("LAlt+2")
                results = self.keys("LCtrl+F", "3", "Down")
                entries = self.active(results)["entries"]
                self.assertTrue(entries)
                self.assertTrue(all("3" in e["title"] for e in entries))
                selected = self.keys("LShift+End")
                self.assertEqual(list(range(len(entries))), self.active(selected)["fieldPage"]["selected"])
                self.assertEqual([e["title"] for e in entries], self.keys("LCtrl+C")["clipboard"].splitlines())
                returned = self.tap("Esc")
                self.assertEqual(len(entries), len(self.active(returned)["fieldPage"]["selected"]))

    def test_close_reopen_reserves_slots_and_tab_ids_are_not_reused(self):
        self.begin("windows-01", "windows")
        earlier = self.keys("LCtrl+N", "LCtrl+N")
        closed = self.keys("LAlt+Tab", "LCtrl+W", "LCtrl+N")
        before = {tab["id"] for win in earlier["scene"]["windows"] for tab in win["tabs"]}
        ids = [tab["id"] for win in closed["scene"]["windows"] for tab in win["tabs"]]
        self.assertEqual(len(closed["tabs"]), len(set(ids)))
        self.assertEqual(1, len(set(ids) - before))
        full = self.keys(*(["LCtrl+N"]*4))
        self.assertEqual(9, len(full["tabs"]))
        restored = self.keys("LAlt+2", "LCtrl+W", "LCtrl+N", "LCtrl+LShift+T")
        self.assertEqual(9, len(restored["tabs"]))
        self.assertEqual(full["tabs"], restored["tabs"])

    def test_properties_follow_selection_not_focus_and_modal_keys_are_local(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop+"-01", desktop)
                initial = self.keys("LAlt+2", "Home", "Down", "LCtrl+Down")
                row = initial["rows"][1]
                details = self.keys("LAlt+Enter")
                file = self.active(details)["fieldPage"]["properties"]
                self.assertEqual(row, [file["name"], file["modified"], file["size"]])
                self.assertEqual("Документ PDF", file["type"])
                self.assertTrue(file["location"].endswith(details["tabs"][1]["title"]))
                self.assertEqual(1, file["count"])
                self.assertFalse(file["folder"])
                self.assertTrue(details["consumesEscape"])
                # Neither a chord nor a stale menu item may execute behind the dialog.
                blocked = self.keys("Down", "LCtrl+N", "LCtrl+C", "LCtrl+Tab", "LAlt+Tab")
                self.assertEqual(details["tabs"], blocked["tabs"])
                self.assertEqual("", blocked["clipboard"])
                self.assertEqual(2, blocked["cursor"])
                ignored = self.click(blocked, "explorer", "manager-option", path="0")
                self.assertEqual(file, self.active(ignored)["fieldPage"]["properties"])
                closed = self.tap("Esc")
                self.assertFalse(closed["paused"])
                self.assertIsNone(self.active(closed)["fieldPage"]["properties"])
                self.assertEqual([1], self.active(closed)["fieldPage"]["selected"])
                many = self.keys("LCtrl+Space", "LAlt+Enter")
                summary = self.active(many)["fieldPage"]["properties"]
                self.assertEqual(2, summary["count"])
                kb = sum(int(r[2].split()[0]) for r in initial["rows"][1:3])
                self.assertEqual(f"{kb} КБ", summary["size"])
                self.assertEqual("", summary["modified"])
                done = self.click(many, "explorer", "manager-dismiss")
                self.assertIsNone(self.active(done)["fieldPage"]["properties"])
                self.assertEqual([1, 2], self.active(done)["fieldPage"]["selected"])

    def test_context_menu_respects_multi_selection_uses_clipboard_and_closes_safely(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop+"-01", desktop)
                source = self.keys("LAlt+2", "Home", "LShift+Down", "LShift+Down")
                rows = self.active(source)["entries"]
                wrong = self.click(source, "explorer", "manager-context", path="/other-window/unknown")
                self.assertEqual(source, wrong)
                opened = self.click(source, "explorer", "manager-context", path=rows[1]["path"])
                page = self.active(opened)["fieldPage"]
                self.assertEqual([0, 1, 2], page["selected"])
                menu = page["fileMenu"]
                self.assertEqual("context" if desktop == "ubuntu" else "win-context", menu["kind"])
                self.assertFalse(next(r for r in menu["rows"] if r["shortcut"] == "F2")["enabled"])
                copied = self.click(opened, "explorer", "manager-option",
                                    path=str(next(i for i, r in enumerate(menu["rows"]) if r["shortcut"] == "Ctrl+C")))
                self.assertEqual("\n".join(row["title"] for row in rows[:3]), copied["clipboard"])
                self.assertEqual(0, copied["solved"])
                self.assertIsNone(self.active(copied)["fieldPage"]["fileMenu"])
                opened = self.click(copied, "explorer", "manager-context", path=rows[-1]["path"])
                self.assertEqual([len(rows)-1], self.active(opened)["fieldPage"]["selected"])
                prop = self.keys("End", "Enter")
                self.assertEqual(rows[-1]["title"], self.active(prop)["fieldPage"]["properties"]["name"])
                done = self.keys("Esc", "LShift+F10", "Esc")
                self.assertIsNone(self.active(done)["fieldPage"]["fileMenu"])
                self.assertFalse(done["paused"])
                self.assertEqual(0, done["errors"])

    def test_inspection_of_filtered_results_preserves_matches_and_rejects_hidden_targets(self):
        for desktop in ("ubuntu", "windows"):
            self.begin(desktop+"-01", desktop)
            view = self.keys("LAlt+2")
            entries = self.active(view)["entries"]
            search = self.keys("LCtrl+F", *labels(entries[4]["title"]), "Down")
            ignored = self.click(search, "explorer", "manager-context", path=entries[3]["path"])
            self.assertEqual(search, ignored)
            details = self.keys("LShift+F10", "End", "Enter")
            self.assertEqual(entries[4]["title"], self.active(details)["fieldPage"]["properties"]["name"])
            copied = self.keys("Esc", "LCtrl+C")
            self.assertEqual("results", copied["field"])
            self.assertEqual(entries[4]["title"], copied["clipboard"])
            self.assertEqual(1, len(self.active(copied)["entries"]))

    def test_file_details_star_parent_folder_and_path_shortcuts(self):
        self.begin("ubuntu-01")
        source = self.keys("LAlt+2", "Home", "LAlt+Enter")
        marked = self.click(source, "explorer", "manager-property-star")
        item = self.active(marked)["fieldPage"]["properties"]
        self.assertTrue(item["starred"])
        closed = self.tap("Esc")
        only = self.click(closed, "explorer", "manager-place", path="@starred")
        self.assertEqual([item["name"]], [e["title"] for e in self.active(only)["entries"]])
        details = self.keys("LAlt+Enter")
        unmarked = self.click(details, "explorer", "manager-property-star")
        self.assertFalse(self.active(unmarked)["fieldPage"]["properties"]["starred"])
        self.assertEqual(item["name"], self.active(unmarked)["fieldPage"]["properties"]["name"])
        self.assertFalse(self.active(self.tap("Esc"))["entries"])
        home = self.keys("LAlt+Home")
        info = self.keys("LAlt+Enter")
        directory = self.active(info)["fieldPage"]["properties"]
        self.assertTrue(directory["folder"])
        self.assertEqual(self.active(home)["entries"][0]["title"], directory["name"])
        root = self.keys("Esc", "/")
        self.assertEqual(("address", "/", 1), (root["field"], root["input"], root["caret"]))
        self.assertEqual("/", self.active(self.tap("Enter"))["folder"])

        self.begin("windows-06", "windows")
        source = self.keys("LAlt+2", "Home", "F4")
        self.assertEqual("address", source["field"])
        self.assertTrue(source["input"].startswith("C:\\Users\\Student\\"))
        idx = next(i for i, row in enumerate(source["rows"]) if row[0] in source["task"])
        prompt = self.keys("Esc", *(["Down"]*idx), "LCtrl+D")
        self.assertEqual("confirm", prompt["field"])
        self.assertEqual(1, self.tap("Enter")["solved"])
        self.assertEqual(2, self.keys("LCtrl+Z")["solved"])

    def test_select_by_typing_name_in_explorer_only_and_restart_after_idle(self):
        self.begin("windows-01", "windows")
        source = self.keys("LAlt+2", "Home")
        prefix = source["rows"][0][0][0].upper()
        first = self.tap(prefix)
        self.assertEqual(1, first["cursor"])
        self.assertEqual(2, self.tap(prefix)["cursor"])
        chosen = source["rows"][6][0]
        typed = self.keys(*labels(chosen[1:]))
        self.assertEqual(6, typed["cursor"])
        self.assertEqual("", typed["field"])
        # Prefix selection leaves the full directory visible, including the
        # supporting document that does not share the numbered file prefix.
        names = [e["title"] for e in self.active(typed)["entries"]]
        self.assertEqual([row[0] for row in source["rows"]], names)
        self.assertEqual(12, sum(name.upper().startswith(prefix) for name in names))
        self.assertTrue(any(not name.upper().startswith(prefix) for name in names))
        self.advance(1100)
        again = self.tap(prefix)
        self.assertEqual(7, again["cursor"])
        self.assertEqual(source["rows"][7][0], self.keys("LCtrl+C")["clipboard"])
        filtered = self.keys("F3", *labels(chosen))
        self.assertEqual("find", filtered["field"])
        self.assertEqual([chosen], [e["title"] for e in self.active(filtered)["entries"]])
        self.assertEqual(0, filtered["errors"])
        self.begin("ubuntu-01")
        search = self.keys("LAlt+2", "Home", "I")
        self.assertEqual("find", search["field"])
        self.assertEqual("i", search["input"])

    def test_relative_paths_preserve_history_and_do_not_reach_real_disk(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop+"-01", desktop)
                start = self.active(self.keys("LAlt+2"))
                parent = self.keys("LCtrl+L", ".", ".", "Enter")
                self.assertEqual("/home/student", self.active(parent)["folder"])
                self.assertEqual(start["id"], self.active(parent)["id"])
                home = self.keys("LAlt+Left")
                self.assertEqual(start["folder"], self.active(home)["folder"])
                suffix = r".\..\Desktop" if desktop == "windows" else "./../Desktop"
                desktop_view = self.keys("LCtrl+L", *labels(suffix), "Enter")
                self.assertEqual("/home/student/Desktop", self.active(desktop_view)["folder"])
                bogus = self.keys("LCtrl+L", *labels("../../../../etc/passwd"), "Enter")
                self.assertEqual("address", bogus["field"])
                self.assertEqual(self.active(desktop_view)["folder"], self.active(bogus)["folder"])
                self.assertEqual(0, bogus["solved"])
                original = self.keys("Esc", "LAlt+Left")
                self.assertEqual(start["folder"], self.active(original)["folder"])


    def test_repeat_find_opens_only_the_visible_directory(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop+"-01", desktop)
                filtered = self.keys("LAlt+Up", "LCtrl+F", *labels("Документы"), "Esc", "Down", "LCtrl+F")
                window = self.active(filtered)
                self.assertEqual(["Документы"], [e["title"] for e in window["entries"]])
                self.assertEqual(0, window["item"])
                self.assertEqual("/home/student/Документы", self.active(self.tap("Enter"))["folder"])

    def test_reopening_filter_drops_hidden_focus_and_multi_selection(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop+"-02", desktop)
                page = self.keys("LAlt+3", "Home")
                first = self.active(page)["entries"][0]
                self.keys("LCtrl+F", *labels(first["title"]), "Esc", "Down")
                found = self.keys("LCtrl+F")
                self.assertEqual(0, self.active(found)["item"])
                self.assertEqual(first["title"], self.keys("LCtrl+C")["clipboard"])
                again = self.keys("Home", "LShift+Down", "LCtrl+Up", "LCtrl+F")
                menu = self.click(again, "explorer", "manager-context", path=first["path"])
                rows = self.active(menu)["fieldPage"]["fileMenu"]["rows"]
                copy = next(i for i, row in enumerate(rows) if row["shortcut"] == "Ctrl+C")
                result = self.click(menu, "explorer", "manager-option", path=str(copy))
                self.assertEqual(first["title"], result["clipboard"])
                self.assertEqual(0, result["errors"])

    def test_starred_standard_folder_opens_and_can_be_removed(self):
        self.begin("ubuntu-01")
        home = self.keys("LAlt+Home")
        path = "/home/student/Desktop"
        context = self.click(home, "explorer", "manager-context", path=path)
        self.assertTrue(self.active(context)["fieldPage"]["fileMenu"])
        props = self.keys("End", "Enter")
        self.click(props, "explorer", "manager-property-star")
        stars = self.click(self.tap("Esc"), "explorer", "manager-place", path="@starred")
        self.assertEqual([("Desktop", path)], [(e["title"], e["path"]) for e in self.active(stars)["entries"]])
        self.assertEqual(path, self.active(self.tap("Enter"))["folder"])
        back = self.keys("LAlt+Left")
        empty = self.click(back, "explorer", "manager-star", path=path)
        self.assertFalse(self.active(empty)["entries"])
