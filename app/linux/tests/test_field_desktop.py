"""The lesson state and the original Live desktop must never disagree."""
from test_selection_live import EditorCase
from test_field_assignments import change_window_keys, file_page, labels


class FieldDesktopCase(EditorCase):
    file_page = file_page

    def begin(self, name, platform="ubuntu"):
        return self.engine.call("selection-start", id="field-" + name,
                                desktopProfile=platform, seed=13, verifyClock=True)

    @staticmethod
    def active(state):
        scene = state["scene"]
        window, = [w for w in scene["windows"] if w["active"]]
        assert window["id"] == scene["activeWindow"]
        return window

    def click(self, state, source, action, **args):
        return self.engine.call("selection-pointer", session=state["session"], source=source,
                                action=action, **args)

    def keys(self, *sequence):
        for label in sequence:
            state = self.tap(*label.split("+"))
        return state

    def switch_to_window(self, state, window_id):
        if self.active(state)["id"] == window_id:
            return state
        self.key("LAlt")
        try:
            for _ in state["scene"]["windows"]:
                preview = self.tap("Tab")
                if preview["scene"]["switchTarget"] == window_id:
                    break
            else:
                self.tap("Esc")
                self.fail((window_id, preview["scene"]["switchTarget"]))
        finally:
            selected = self.key("LAlt", False)
        self.assertEqual(window_id, self.active(selected)["id"])
        return selected


class FieldDesktopTests(FieldDesktopCase):
    def test_native_folders_details_history_addresses_and_selection(self):
        for platform in ("windows", "ubuntu"):
            with self.subTest(desktop=platform):
                state = self.begin(platform+"-02", platform)
                scene, w = state["scene"], self.active(state)
                self.assertEqual(platform, scene["presentationApp"])
                self.assertEqual("win10" if platform == "windows" else "ubuntu", scene["desktopStyle"])
                self.assertEqual("files", w["app"])
                self.assertEqual(3 if platform == "windows" else 1, len(scene["windows"]))
                self.assertEqual(0 if platform == "windows" else 3, len(w["fieldPage"]["tabs"]))
                places = [x["title"] for x in w["fileManager"]["places"]]
                self.assertIn("Документы" if platform == "windows" else "Избранное", places)
                start = self.file_page(2, "Home", "LShift+Down", "RShift+Down")
                window = self.active(start)
                self.assertEqual([r[0] for r in start["rows"]], [e["title"] for e in window["entries"]])
                self.assertIn(" · ", window["entries"][0]["detail"])
                self.assertEqual((0, 2), (window["fieldPage"]["anchor"], window["item"]))
                address = self.active(self.keys("LCtrl+L"))
                self.assertEqual("file-address", address["focus"])
                self.assertEqual((0, len(address["input"])), (address["anchor"], address["cursor"]))
                self.assertTrue(address["input"].startswith("C:\\" if platform == "windows" else "/home/student/"))
                up = self.active(self.keys("Esc", "LAlt+Up"))
                self.assertTrue(up["folderCanBack"])
                self.assertEqual("/home/student", up["folder"])
                self.assertIn(window["folder"], [e["path"] for e in up["entries"]])
                back = self.active(self.keys("LAlt+Left"))
                self.assertEqual(window["folder"], back["folder"])
                self.assertTrue(back["folderCanForward"])
                self.assertEqual(up["folder"], self.active(self.keys("LAlt+Right"))["folder"])
                restore = self.tap("Esc")
                self.assertEqual(window["folder"], self.active(restore)["folder"])
                self.assertFalse(restore["consumesEscape"])
                filename = self.active(restore)["entries"][1]["title"]
                found = self.keys("LCtrl+F", *labels(filename))
                self.assertEqual("file-search", self.active(found)["focus"])
                self.assertEqual([filename], [e["title"] for e in self.active(found)["entries"]])
                self.assertEqual(1, self.active(self.tap("Esc"))["item"])

    def test_new_folder_inline_editor_then_back_and_reopen(self):
        for platform in ("windows", "ubuntu"):
            self.begin(platform+"-01", platform)
            editing = self.keys("LCtrl+LShift+N")
            folder = editing["task"].rstrip(".").split()[-1]
            draft = self.active(editing)
            self.assertEqual("file-name", draft["focus"])
            if platform == "windows":
                self.assertEqual("folder", draft["entries"][draft["item"]]["kind"])
            else:
                self.assertEqual([], draft["entries"])
                self.assertEqual("folder", draft["fieldPage"]["field"])
            self.assertFalse(self.active(self.tap("Esc"))["entries"])
            self.keys("LCtrl+LShift+N", *labels(folder), "Enter")
            child = self.active(self.tap("Enter"))
            self.assertTrue(child["folder"].endswith("/"+folder))
            self.assertTrue(child["folderCanBack"])
            parent = self.active(self.keys("LAlt+Up"))
            self.assertIn(folder, [e["title"] for e in parent["entries"]])
            self.assertEqual(child["folder"], self.active(self.tap("Enter"))["folder"])
            self.assertEqual(2, self.engine.call("selection-state")["solved"])

    def test_explorer_switch_preview_real_window_controls_and_desktop(self):
        state = self.begin("windows-02", "windows")
        first = self.active(state)["id"]
        self.key("LAlt")
        preview = self.tap("Tab")
        self.assertTrue(preview["scene"]["switcher"])
        self.assertEqual(first, self.active(preview)["id"])
        target = preview["scene"]["switchTarget"]
        self.assertNotEqual(first, target)
        self.tap("Esc")
        cancelled = self.key("LAlt", False)
        self.assertEqual(first, self.active(cancelled)["id"])
        self.assertTrue(cancelled["waitingForInput"])
        swapped = self.keys("LAlt+Tab")
        self.assertEqual(target, self.active(swapped)["id"])
        self.assertFalse(swapped["scene"]["switcher"])
        self.assertFalse(swapped["waitingForInput"])
        paired = self.keys("LSuper+Left")
        self.assertEqual("snap", paired["scene"]["desktopOverlay"])
        self.assertEqual("snapped-left", self.active(paired)["state"])
        self.assertTrue(paired["consumesEscape"])
        self.assertEqual("", self.tap("Esc")["scene"]["desktopOverlay"])
        self.assertEqual("maximized", self.active(self.keys("LSuper+Up"))["state"])
        hide = self.keys("RSuper+D")
        self.assertTrue(hide["scene"]["showDesktop"])
        self.assertEqual(hide["cursor"], self.tap("Down")["cursor"])
        self.assertFalse(self.keys("RSuper+D")["scene"]["showDesktop"])
        start = self.tap("LSuper")
        self.assertEqual("start", start["scene"]["desktopOverlay"])
        self.assertTrue(self.keys("F", "I")["scene"]["startApps"])
        self.assertEqual("", self.tap("Enter")["scene"]["desktopOverlay"])
        self.assertEqual("files", self.active(self.keys("LSuper+E"))["app"])

    def test_ubuntu_overview_minimize_and_restore(self):
        first = self.begin("ubuntu-02")
        wid = self.active(first)["id"]
        overview = self.tap("LSuper")
        self.assertTrue(overview["scene"]["overview"])
        self.assertTrue(overview["consumesEscape"])
        self.assertFalse(self.tap("Esc")["scene"]["overview"])
        minimized = self.click(first, "explorer", "gnome-minimize", path=wid)
        self.assertIsNone(minimized["scene"]["activeWindow"])
        self.assertEqual("minimized", minimized["scene"]["windows"][0]["state"])
        shown = self.click(minimized, "explorer", "gnome-dock", path="files")
        self.assertEqual(wid, self.active(shown)["id"])
        self.assertEqual("maximized", self.active(shown)["state"])
        restored = self.click(shown, "explorer", "gnome-maximize", path=wid)
        self.assertEqual("normal", self.active(restored)["state"])
        self.assertEqual("maximized", self.active(self.keys("LSuper+Up"))["state"])

    def test_stale_pointer_cannot_change_focus_or_score(self):
        old = self.begin("chrome-01")
        state = self.begin("chrome-01")
        for invalid in ({"slot": 100}, {"slot": -1}, {"slot": 3.14}, {"slot": "1"},
                        {"slot": None}, {"slot": 1, "windowId": "window-dead"},
                        {"slot": 1, "owner": "wrong"}):
            self.assertEqual(state, self.click(state, "chrome", "tab", **invalid))
        self.assertEqual(state, self.click(old, "chrome", "tab", slot=1))
        listing = self.click(state, "chrome", "tab", slot=1)
        self.assertEqual(1, self.active(listing)["activeTab"])
        self.assertEqual("list", self.active(listing)["fieldPage"]["role"])
        detail = self.click(listing, "field-page", "open", index=2)
        self.assertTrue(detail["detail"])
        self.assertEqual("detail", self.active(detail)["fieldPage"]["role"])
        self.assertTrue(self.active(detail)["canGoBack"])
        address = self.click(detail, "chrome", "address")
        self.assertEqual("url", self.active(address)["focus"])
        self.assertEqual(self.active(detail)["url"], self.active(address)["input"])
        self.assertEqual(0, address["solved"])
        self.tap("Esc")
        returned = self.click(address, "chrome", "back")
        self.assertTrue(self.active(returned)["canGoForward"])
        self.assertFalse(returned["detail"])
        paused = self.engine.call("selection-pause")
        self.assertEqual(paused, self.click(paused, "chrome", "tab", slot=0))

    def test_folder_hotspots_use_same_paths_and_reject_invalid_items(self):
        state = self.begin("ubuntu-02")
        tab = self.click(state, "explorer", "manager-tab", path="1")
        self.assertEqual(1, tab["active"])
        w = self.active(tab)
        self.assertEqual(tab, self.click(tab, "explorer", "manager-open", path="/etc/passwd"))
        self.assertEqual(tab, self.click(tab, "explorer", "manager-tab", path="-1"))
        selected = self.click(tab, "explorer", "manager-select", path=w["entries"][3]["path"])
        self.assertEqual(3, selected["cursor"])
        self.assertEqual(w["entries"][3]["title"], self.keys("LCtrl+C")["clipboard"])
        parent = self.click(selected, "explorer", "manager-up")
        self.assertNotEqual(w["folder"], self.active(parent)["folder"])
        child = self.click(parent, "explorer", "manager-open", path=w["folder"])
        self.assertEqual(w["folder"], self.active(child)["folder"])
        search = self.click(child, "explorer", "manager-search")
        self.assertEqual("file-search", self.active(search)["focus"])
        self.assertEqual(0, search["solved"])

    def test_browser_menu_tabs_bookmarks_and_offline_history(self):
        state = self.begin("chrome-01")
        self.assertEqual("review", self.active(state)["fieldPage"]["role"])
        menu = self.keys("LAlt+F")
        self.assertTrue(self.active(menu)["chromeMenu"]["rows"])
        self.assertTrue(menu["consumesEscape"])
        self.assertIsNone(self.active(self.tap("Esc"))["chromeMenu"])
        plus = self.click(state, "chrome", "new-tab")
        self.assertEqual("about:blank", self.active(plus)["url"])
        self.assertIsNone(self.active(plus)["fieldPage"])
        self.assertEqual("address", plus["field"])
        self.assertEqual(len(state["tabs"]) + 1, len(plus["tabs"]))
        unavailable = self.keys(*labels("outside.test"), "Enter")
        self.assertEqual("address", unavailable["field"])
        self.assertEqual("about:blank", self.active(unavailable)["url"])
        self.assertEqual(state["tabs"], self.keys("LCtrl+W")["tabs"])
        tabs = self.keys("LCtrl+LShift+A")
        self.assertEqual(len(state["tabs"]), len(self.active(tabs)["tabSearch"]["rows"]))
        switched = self.keys("Down", "Enter")
        self.assertEqual(1, switched["active"])
        self.assertIsNone(self.active(switched)["tabSearch"])
        detail = self.keys("Down", "Enter")
        link = self.active(detail)["url"]
        history = self.keys("LCtrl+H")
        self.assertEqual("chrome://history", self.active(history)["url"])
        self.assertIn(link, [row["path"] for row in self.active(history)["entries"]])
        self.assertEqual("chrome://history", self.active(self.tap("Enter"))["url"])
        self.assertTrue(self.keys(*(["Tab"] * 4), "Enter")["detail"])
        self.assertEqual(0, self.engine.call("selection-state")["solved"])

    def test_editor_explorer_actual_body_selection_and_notebook(self):
        state = self.begin("code-02")
        w = self.active(state)
        self.assertEqual("code", w["app"])
        self.assertTrue(w["notebook"]["simulated"])
        self.assertEqual(7, len(w["notebook"]["cells"]))
        self.assertEqual("code", w["notebook"]["cells"][0]["kind"])
        self.assertIn("check.ipynb", w["projectFiles"])
        self.assertFalse(self.active(self.keys("LCtrl+B"))["sidebar"])
        self.assertTrue(self.active(self.keys("LCtrl+B"))["sidebar"])
        source = self.click(state, "explorer", "open", path=w["explorerEntries"][1]["path"])
        editor = self.active(source)
        self.assertTrue(editor["syntax"])
        self.assertIsNone(editor["notebook"])
        selected = self.active(self.keys("Home", "LCtrl+L"))
        self.assertEqual(selected["body"].splitlines()[0] + "\n",
                         selected["body"][selected["bodyAnchor"]:selected["bodyCursor"]])
        quick = self.active(self.keys("LCtrl+P", "Down"))
        self.assertEqual("quick-open", quick["focus"])
        self.assertEqual(1, quick["item"])
        self.assertEqual(1, self.tap("Enter")["active"])

    def test_all_roles_and_windows_for_mixed_lessons(self):
        mail = self.begin("workday-01")
        w = self.active(mail)
        self.assertEqual("mail", w["fieldPage"]["role"])
        self.assertEqual({"files", "code", "chrome"}, {v["app"] for v in mail["scene"]["windows"]})
        self.assertTrue(w["url"].startswith("https://mail.practice.local/"))
        self.assertIn("Alt+", mail["hint"])
        self.assertIn("Ctrl+Alt+Page", mail["windowFallback"])
        self.assertIn("внутри тренажёра", mail["windowFallback"])
        for _ in range(len(mail["tabs"])):
            restored = self.keys("LCtrl+LAlt+PageDown")
        self.assertEqual(0, restored["active"])
        self.assertEqual(w["id"], self.active(restored)["id"])

    def test_grid_list_cursor_selection_favorites_cancel_and_search(self):
        start = self.begin("ubuntu-02")
        grid = self.keys("LAlt+2", "Home", "LCtrl+2")
        self.assertTrue(self.active(grid)["fieldPage"]["grid"])
        self.engine.call("selection-key", key="Down", gridColumns=4, pressed=True)
        self.assertEqual(4, self.key("Down", False)["cursor"])
        spread = self.keys("LShift+Right", "LShift+Right")
        self.assertEqual([4, 5, 6], self.active(spread)["fieldPage"]["selected"])
        view = self.keys("LCtrl+1")
        self.assertFalse(self.active(view)["fieldPage"]["grid"])
        self.assertEqual([4, 5, 6], self.active(view)["fieldPage"]["selected"])
        entry = self.active(view)["entries"][4]
        fav = self.click(start, "explorer", "manager-star", path=entry["path"])
        self.assertEqual([entry["path"]], self.active(fav)["fieldPage"]["starred"])
        invalid = self.click(fav, "explorer", "manager-star", path="/other/test")
        self.assertEqual(fav, invalid)
        stars = self.click(fav, "explorer", "manager-place", path="@starred")
        self.assertEqual([entry["path"]], [e["path"] for e in self.active(stars)["entries"]])
        removed = self.click(stars, "explorer", "manager-star", path=entry["path"])
        self.assertEqual([], self.active(removed)["entries"])
        # On the RU layout 'j' is 'о', present in every generated date.
        # Neither the displayed time nor an object's size is a filename.
        none = self.keys("Esc", "LCtrl+F", *labels("сегодня"))
        self.assertFalse(self.active(none)["entries"])
        none = self.keys("LCtrl+A", *labels("missing"))
        self.assertFalse(self.active(none)["entries"])
        cleared = self.click(none, "explorer", "manager-search-clear")
        self.assertEqual("find", cleared["field"])
        self.assertEqual(len(view["rows"]), len(self.active(cleared)["entries"]))
        addr = self.keys("Esc", "LCtrl+L", "A")
        cancel = self.click(addr, "explorer", "manager-address-cancel")
        self.assertEqual("", cancel["field"])
        self.assertEqual(0, cancel["solved"])
        self.assertEqual(self.active(view)["folder"], self.active(cancel)["folder"])

    def test_selection_batch_survives_sort_but_wrong_files_never_pass(self):
        import re
        for platform in ("ubuntu", "windows"):
            before = self.begin(platform+"-02", platform)
            name = before["task"].rstrip(".").split()[-1]
            self.file_page(3, "LCtrl+F", *labels(name), "Esc", "LCtrl+C")
            copied = self.file_page(1, "LCtrl+V")
            self.assertEqual(1, copied["solved"])
            ticket = re.search(r"номером (\d+)", copied["task"])[1]
            src = self.file_page(2, "Home")
            entries = self.active(src)["entries"]
            expected = {e["title"] for e in entries if "-"+ticket+"-" in e["title"]}
            self.assertEqual(3, len(expected))
            by_size = self.click(src, "explorer", "manager-sort", path="size")
            self.assertEqual("size", self.active(by_size)["fieldPage"]["sort"])
            self.keys("Home", "LShift+Down", "LShift+Down", "LCtrl+X")
            wrong = self.file_page(1, "LCtrl+V")
            self.assertEqual(1, wrong["solved"])
            self.assertTrue(wrong["failed"])
            self.assertEqual(copied["rows"], wrong["rows"])
            current = self.file_page(2, "Home")
            rows = self.active(current)["entries"]
            selected = [i for i, e in enumerate(rows) if e["title"] in expected]
            current = self.keys("Home", *(["Down"] * selected[0]))
            for i, j in zip(selected, selected[1:]):
                current = self.keys(*(["LCtrl+Down"] * (j-i)), "LCtrl+Space")
            self.assertEqual(selected, self.active(current)["fieldPage"]["selected"])
            changed = self.click(current, "explorer", "manager-sort", path="modified")
            data = self.active(changed)
            self.assertEqual(expected, {data["entries"][i]["title"] for i in data["fieldPage"]["selected"]})
            self.keys("LCtrl+X")
            success = self.file_page(1, "LCtrl+V")
            self.assertEqual(2, success["solved"])
            self.assertEqual("name", self.active(success)["fieldPage"]["sort"])
            self.assertEqual(sorted(expected | {name}, key=str.casefold), [row[0] for row in success["rows"]])
            remaining = self.file_page(2)
            self.assertTrue(expected.isdisjoint(row[0] for row in remaining["rows"]))

    def test_file_menu_keyboard_mouse_size_and_hidden_directory(self):
        self.begin("ubuntu-02")
        src = self.keys("LAlt+3")
        menu = self.keys("F10")
        self.assertTrue(menu["consumesEscape"])
        self.assertEqual("folder", self.active(menu)["fieldPage"]["fileMenu"]["kind"])
        self.assertEqual(menu, self.click(menu, "explorer", "manager-option", path="999"))
        self.assertEqual(menu, self.click(menu, "explorer", "manager-option", path="2"))
        self.assertEqual(menu, self.click(menu, "explorer", "manager-tab", path="0"))
        self.assertIsNone(self.active(self.keys("Esc"))["fieldPage"]["fileMenu"])
        main = self.click(src, "explorer", "manager-menu", path="main")
        self.assertEqual("main", self.active(main)["fieldPage"]["fileMenu"]["kind"])
        self.keys("Esc")
        view = self.click(src, "explorer", "manager-menu", path="view")
        self.assertEqual(0, self.active(view)["fieldPage"]["fileMenu"]["index"])
        more = self.keys("Right", "Right")
        self.assertEqual(1, self.active(more)["fieldPage"]["zoom"])
        less = self.click(more, "explorer", "manager-zoom", path="-1")
        self.assertEqual(0, self.active(less)["fieldPage"]["zoom"])
        desc = self.keys("Down", "Down", "Enter")
        self.assertTrue(self.active(desc)["fieldPage"]["descending"])
        self.assertEqual(list(reversed(src["rows"])), desc["rows"])
        pinned = self.keys("LCtrl+D")
        self.assertIn(self.active(src)["folder"], [e["path"] for e in self.active(pinned)["fileManager"]["places"]])
        public = self.keys("LAlt+Home")
        self.assertNotIn(".Trash", [e["title"] for e in self.active(public)["entries"]])
        all_dirs = self.keys("LCtrl+H")
        self.assertIn(".Trash", [e["title"] for e in self.active(all_dirs)["entries"]])
        self.assertEqual(0, self.keys("Esc")["solved"])

    def test_file_modal_new_folder_claims_keys_without_losing_active_tab(self):
        start = self.begin("ubuntu-01")
        menu = self.click(start, "explorer", "manager-menu", path="folder")
        draft = self.click(menu, "explorer", "manager-option", path="0")
        self.assertTrue(draft["waitingForInput"])
        self.assertEqual("folder", draft["field"])
        self.assertEqual(draft, self.click(draft, "explorer", "manager-tab", path="1"))
        self.assertEqual(0, self.keys("LAlt+2", "LCtrl+W", "LSuper+E")["active"])
        self.assertFalse(self.tap("Q")["waitingForInput"])
        cancel = self.click(draft, "explorer", "manager-name-cancel")
        self.assertEqual(0, cancel["solved"])
        self.assertFalse(cancel["rows"])
        ready = self.keys("LCtrl+LShift+N", *labels(start["task"].rstrip(".").split()[-1]))
        applied = self.click(ready, "explorer", "manager-name-ok")
        self.assertEqual(1, applied["solved"])
        self.assertEqual(1, len(applied["rows"]))

    def test_restoring_tabs_clipboard_and_explorer_windows(self):
        for desktop in ("ubuntu", "windows"):
            self.begin(desktop+"-02", desktop)
            original = self.file_page(2, "Down", "LCtrl+C")
            closed = self.keys("LCtrl+W")
            self.assertEqual(len(original["tabs"])-1, len(closed["tabs"]))
            reopened = self.keys("LCtrl+LShift+T")
            self.assertEqual(original["tabs"], reopened["tabs"])
            self.assertEqual(original["cursor"], reopened["cursor"])
            self.assertEqual(original["clipboard"], reopened["clipboard"])
            self.assertEqual(self.active(original)["id"], self.active(reopened)["id"])
            temp = self.keys("LCtrl+N")
            self.assertEqual(len(reopened["scene"]["windows"])+1, len(temp["scene"]["windows"]))
            self.assertEqual("", temp["field"])
            addr = self.keys("LCtrl+L")
            cancelled = self.click(addr, "explorer", "manager-address-cancel")
            self.assertEqual(temp["tabs"], cancelled["tabs"])
            undo = self.keys("LCtrl+W")
            self.assertEqual(reopened["tabs"], undo["tabs"])
            self.assertEqual(reopened["active"], undo["active"])
        page = self.begin("chrome-01")
        address = self.keys("LCtrl+L", *labels("custom"))
        closed = self.click(page, "chrome", "close-tab", slot=1)
        self.assertEqual("custom", closed["input"])
        self.assertEqual("address", closed["field"])
        restored = self.click(closed, "chrome", "restore-tab")
        self.assertEqual(1, restored["active"])
        self.assertEqual(page["tabs"], restored["tabs"])
        self.assertEqual(0, restored["solved"])
        self.assertEqual(address["errors"], restored["errors"])


    def test_accidental_browser_close_during_restore_can_be_undone(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin("workday-04", desktop)
                source = self.keys("LCtrl+LAlt+PageUp")
                self.assertEqual("chrome", source["tabs"][source["active"]]["kind"])
                closed = self.keys("LCtrl+W")
                self.assertEqual(0, closed["solved"])
                self.assertIn("Ctrl+Shift+T", closed["hint"])
                undone = self.keys("LCtrl+LShift+T")
                self.assertEqual(source["tabs"], undone["tabs"])
                self.assertEqual(0, undone["solved"])
                restored = self.keys("LCtrl+LShift+T")
                self.assertEqual(1, restored["solved"])
                self.assertEqual(len(source["tabs"])+1, len(restored["tabs"]))

    def test_definition_reopens_hidden_editor_without_damaging_undo_close(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                state = self.begin("code-04", desktop)
                self.assertEqual(["check.ipynb", "duration.py", "loop.py"], [t["title"] for t in state["tabs"]])
                self.keys("LAlt+2", "LCtrl+W")
                lines = self.active(self.keys("LAlt+2"))["body"].splitlines()
                call_index = next(i for i, line in enumerate(lines) if line.startswith("total = duration_"))
                wrong = self.keys("LCtrl+G", *labels(str(call_index+1)), "Enter", "F12")
                self.assertEqual((0, 1), (wrong["solved"], wrong["errors"]))
                definition = self.keys("End", "LCtrl+Left", "LCtrl+Left", "F12")
                self.assertEqual(1, definition["solved"])
                self.assertEqual(1, definition["active"])
                self.assertTrue(definition["rows"][definition["cursor"]][0].startswith("def duration_"))
                self.assertEqual(state["tabs"], definition["tabs"])
                pasted = self.keys("LAlt+3", "LCtrl+W", "LAlt+2", "Down", "LCtrl+C",
                                   "LAlt+1", "Enter", "LCtrl+V")
                self.assertTrue(pasted["notebook"]["cells"][0]["source"].startswith("    minutes = "))
                back = self.keys("LCtrl+Home", "LShift+Tab", "LCtrl+Enter")
                self.assertEqual(2, back["solved"])
                returned = self.keys("LAlt+Left" if desktop == "windows" else "LCtrl+LAlt+-")
                self.assertEqual(3, returned["solved"])
                self.assertEqual(call_index, returned["cursor"])
                self.assertEqual(2, returned["active"])
                self.assertEqual(state["tabs"], returned["tabs"])


    def test_explorer_ribbon_keyboard_and_pointer_share_real_selection(self):
        def ribbon(s):
            return self.active(s)["fieldPage"]["fileMenu"]

        self.begin("windows-01", "windows")
        source = self.file_page(2, "Home", "F10")
        self.assertEqual("win-home", ribbon(source)["kind"])
        self.assertEqual(1, ribbon(source)["index"])
        self.assertEqual(11, len(ribbon(source)["rows"]))
        for invalid in ("-1", "99", "0", "bogus"):
            keep = self.click(source, "explorer", "manager-option", path=invalid)
            self.assertEqual(ribbon(source), ribbon(keep))
        copied = self.keys("Enter")
        self.assertEqual(source["rows"][0][0], copied["clipboard"])
        share = self.keys("F10", "Right")
        self.assertEqual("win-share", ribbon(share)["kind"])
        self.assertTrue(all(not row["enabled"] for row in ribbon(share)["rows"]))
        stay = self.keys("Down", "Enter")
        self.assertEqual(-1, ribbon(stay)["index"])
        hidden = self.keys("Right", "End", "Up", "Enter")
        self.assertFalse(self.active(hidden)["fieldPage"]["extensions"])
        self.assertEqual(source["rows"][0][0], self.active(hidden)["entries"][0]["title"])
        home = self.click(hidden, "explorer", "manager-menu", path="win-home")
        result = self.click(home, "explorer", "manager-option", path="10")
        self.assertEqual(list(range(1, len(source["rows"]))), self.active(result)["fieldPage"]["selected"])
        empty = self.keys("F10", "End", "Up", "Enter")
        self.assertFalse(self.active(empty)["fieldPage"]["selected"])
        allfiles = self.keys("F10", "End", "Enter")
        self.assertEqual(list(range(len(source["rows"]))), self.active(allfiles)["fieldPage"]["selected"])
        self.assertEqual(0, allfiles["solved"])
        self.assertEqual("win-file", ribbon(self.keys("LAlt+F"))["kind"])
        self.assertIsNone(ribbon(self.tap("Esc")))
        self.assertFalse(self.tap("F10")["paused"])
        home = self.keys("Esc", "LAlt+D")
        self.assertEqual("file-address", self.active(home)["focus"])
        self.assertEqual(source["tabs"], home["tabs"])


    def test_editor_uses_character_offsets_partial_copy_and_real_line_boundaries(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin("code-02", desktop)
                source = self.active(self.keys("LAlt+2"))
                body = source["body"]
                selected = self.keys("LCtrl+Home", "LShift+Right", "LShift+Right", "LCtrl+C")
                self.assertEqual(body[:2], selected["clipboard"])
                self.assertEqual((0, 2), (self.active(selected)["bodyAnchor"], self.active(selected)["bodyCursor"]))
                back = self.active(self.keys("LCtrl+Tab", "LCtrl+Tab"))
                self.assertEqual(2, back["bodyCursor"])
                self.assertEqual(0, back["bodyAnchor"])
                copied = self.keys("LCtrl+Home", "LShift+Down", "LCtrl+C")
                self.assertEqual(body.splitlines(keepends=True)[0], copied["clipboard"])
                self.assertEqual(0, copied["cursor"])
                lines = self.keys("LCtrl+L", "LCtrl+C")
                self.assertEqual("".join(body.splitlines(keepends=True)[:2]), lines["clipboard"])
                whole = self.keys("LCtrl+A", "LCtrl+C")
                self.assertEqual(body, whole["clipboard"])
                end = self.keys("LCtrl+End", "LCtrl+LShift+Left")
                self.assertLess(self.active(end)["bodyCursor"], self.active(end)["bodyAnchor"])
                self.assertEqual(len(body), self.active(end)["bodyAnchor"])

    def test_incomplete_fragment_of_correct_line_is_not_a_valid_copy(self):
        start = self.begin("code-02")
        target = start["task"].split("«")[1].split("»")[0]
        source = self.keys("LAlt+2", "LCtrl+F", *labels(target.split()[0]), "Esc", "Home", "LShift+Right", "LCtrl+C")
        self.assertEqual(target[0], source["clipboard"])
        unchanged = self.keys("LCtrl+Tab", "LCtrl+V")
        self.assertEqual("", unchanged["notebook"]["cells"][0]["code"])
        preview = self.keys("Enter", "LCtrl+V")
        self.assertEqual(target[0], preview["notebook"]["cells"][0]["code"])
        failed = self.keys("LCtrl+Enter")
        self.assertEqual(0, failed["solved"])
        self.assertEqual(1, failed["errors"])
        self.assertIn("фрагмент", failed["feedback"])
        accepted = self.keys("LCtrl+Tab", "LCtrl+L", "LCtrl+C", "LCtrl+Tab", "Enter", "LCtrl+A", "LCtrl+V", "LCtrl+Enter")
        self.assertEqual(1, accepted["solved"])
        self.assertEqual(1, accepted["errors"])


    def test_breadcrumbs_search_and_windows_folder_aliases(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop+"-01", desktop)
                source = self.file_page(2)
                window = self.active(source)
                path = window["folder"]
                crumbs = window["fieldPage"]["breadcrumbs"]
                self.assertEqual(path, crumbs[-1]["path"])
                self.assertEqual([False]*(len(crumbs)-1)+[True], [p["active"] for p in crumbs])
                self.assertNotIn("project", [p["title"] for p in window["fileManager"]["places"]])
                forged = self.click(source, "explorer", "manager-breadcrumb", path="/home/student/.Trash")
                self.assertEqual(path, self.active(forged)["folder"])
                parent = self.click(source, "explorer", "manager-breadcrumb", path="/home/student")
                self.assertEqual("/home/student", self.active(parent)["folder"])
                self.keys("LCtrl+F")
                for char in crumbs[-1]["label"]:
                    self.engine.call("selection-key", key="A", character=char, pressed=True)
                    found = self.key("A", False)
                self.assertEqual([path], [p["path"] for p in self.active(found)["entries"]])
                opened = self.keys("Enter")
                self.assertEqual(path, self.active(opened)["folder"])
                self.assertEqual("", opened["field"])
                self.assertEqual(0, opened["solved"])
                if desktop == "windows":
                    users = self.keys("LAlt+Up", "LAlt+Up")
                    self.assertEqual(r"C:\Users", self.active(users)["windowsPath"])
                    self.assertEqual(["Student"], [e["title"] for e in self.active(users)["entries"]])
                    root = self.keys("LAlt+Up")
                    self.assertIn("Users", [e["title"] for e in self.active(root)["entries"]])
                    documents = self.keys("LAlt+D", *labels(r"C:\USERS\student\Documents"), "Enter")
                    self.assertEqual("/home/student/Документы", self.active(documents)["folder"])

    def test_delete_uses_selection_after_ctrl_arrows_not_focus_rectangle(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop+"-06", desktop)
                rows = self.file_page(2)
                filename = rows["task"].rstrip(".").split()[-1]
                find = self.keys("LCtrl+F", *labels(filename), "Esc")
                location = find["cursor"]
                other = self.keys("LCtrl+Down" if location == 0 else "LCtrl+Up")
                self.assertNotEqual(location, other["cursor"])
                self.assertEqual([location], self.active(other)["fieldPage"]["selected"])
                confirm = self.keys("Delete")
                self.assertIn(filename, confirm["input"])
                done = self.keys("Enter")
                self.assertEqual(1, done["solved"])
                self.assertNotIn(filename, [item[0] for item in done["rows"]])
                self.assertEqual(rows["rows"], self.keys("LCtrl+Z")["rows"])


    def test_confirmations_native_fields_cancel_focus_and_underlying_hotspots(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop+"-06", desktop)
                initial = self.file_page(2)
                filename = initial["task"].rstrip(".").split()[-1]
                delete = self.keys("LCtrl+F", *labels(filename), "Esc", "Delete")
                w = self.active(delete)
                confirm = w["fieldPage"]["confirmation"]
                self.assertEqual(("delete", filename, False), (confirm["kind"],confirm["name"],confirm["cancel"]))
                self.assertIn("КБ", confirm["detail"])
                cancelled = self.keys("Tab")
                self.assertTrue(self.active(cancelled)["fieldPage"]["confirmation"]["cancel"])
                blocked = self.click(cancelled,"explorer","manager-up")
                self.assertEqual(w["folder"], self.active(blocked)["folder"])
                self.assertEqual(cancelled["rows"], self.keys("Space")["rows"])
                self.assertEqual(0, self.keys("Delete", "Right", "Enter")["solved"])
                reopened = self.keys("Delete")
                self.assertFalse(self.active(reopened)["fieldPage"]["confirmation"]["cancel"])
                self.assertEqual("", self.click(reopened,"confirmation","cancel")["field"])
                self.assertEqual(0, self.click(reopened,"confirmation","accept")["solved"])
                confirm = self.keys("Delete")
                self.assertEqual(1, self.click(confirm,"confirmation","accept")["solved"])
                self.begin("chrome-06", desktop)
                self.keys("LCtrl+LShift+T","Home","Enter")
                question = self.keys("LCtrl+D")
                w = self.active(question)
                self.assertEqual("bookmark", w["fieldPage"]["confirmation"]["kind"])
                self.assertEqual(w["url"], w["fieldPage"]["confirmation"]["detail"])
                closed = self.keys("LShift+Tab", "Enter")
                self.assertEqual(1, closed["solved"])
                self.assertFalse(closed["bookmarked"])
                self.assertFalse(closed["paused"])

    def test_editor_closed_tab_stays_in_project_tree_and_quick_open(self):
        start = self.begin("code-02")
        initial = self.active(start)
        second = initial["explorerEntries"][1]
        closed = self.keys("LAlt+2", "Right", "Right", "LCtrl+W")
        self.assertEqual(initial["projectFiles"], self.active(closed)["projectFiles"])
        self.assertNotIn(second["title"], [t["title"] for t in closed["tabs"]])
        reopened = self.keys("LCtrl+P", *labels(second["title"]), "Enter")
        self.assertEqual(2, self.active(reopened)["bodyCursor"])
        self.assertEqual(1, reopened["active"])
        closed = self.keys("LCtrl+W")
        double_clicked = self.click(closed, "explorer", "open", path=second["path"])
        self.assertEqual(start["tabs"], double_clicked["tabs"])
        self.assertEqual(double_clicked["tabs"], self.keys("LCtrl+LShift+T")["tabs"])

    def test_windows_start_search_task_view_and_snap_validate_targets(self):
        for name in ("windows-01", "workday-07"):
            start = self.begin(name, "windows")
            def click(state, key, path=""):
                return self.click(state, "explorer", "desktop-" + key, path=path)
            menu = click(start, "start")
            self.assertEqual("start", menu["scene"]["desktopOverlay"])
            ignored = click(menu, "close", self.active(start)["id"])
            self.assertEqual(start["tabs"], ignored["tabs"])
            self.assertEqual("start", click(ignored, "launch", "bogus")["scene"]["desktopOverlay"])
            self.assertEqual("", click(menu, "dismiss")["scene"]["desktopOverlay"])
            self.assertEqual("start", click(menu, "search")["scene"]["desktopOverlay"])
            search = self.keys(*labels("explorer"))
            self.assertEqual(["files"], search["scene"]["startApps"])
            rejected = click(search, "launch", "chrome")
            self.assertEqual("start", rejected["scene"]["desktopOverlay"])
            files = click(rejected, "launch", "files")
            self.assertEqual("files", self.active(files)["app"])
            self.assertEqual("", files["scene"]["desktopOverlay"])
            other = click(files, "task-view")
            self.assertEqual("task-view", other["scene"]["desktopOverlay"])
            ids = other["scene"]["desktopOverlayWindows"]
            stale = click(other, "choose", "invalid-window-id")
            self.assertEqual("task-view", stale["scene"]["desktopOverlay"])
            changed = click(stale, "choose", ids[-1])
            self.assertEqual(ids[-1], self.active(changed)["id"])
            self.assertFalse(changed["scene"]["desktopOverlay"])
            prompt = self.keys("LSuper+Left")
            chosen = prompt["scene"]["desktopOverlayWindows"][-1]
            pair = click(prompt, "choose", chosen)
            self.assertEqual(chosen, self.active(pair)["id"])
            self.assertEqual("snapped-right", self.active(pair)["state"])
            self.assertEqual("", pair["scene"]["desktopOverlay"])
            self.assertEqual(0, pair["solved"])
            self.assertEqual(0, pair["errors"])
        search = self.keys("RSuper+S")
        self.assertEqual("start", search["scene"]["desktopOverlay"])
        for c in "про":
            state = self.engine.call("selection-key", key="A", pressed=True, character=c)
            self.key("A", False)
        self.assertEqual(["files"], state["scene"]["startApps"])
        self.assertEqual("files", self.active(self.tap("Enter"))["app"])
        earlier = self.keys("LCtrl+W")
        reopened = self.keys("LSuper+E")
        self.assertEqual(len(earlier["tabs"])+1, len(reopened["tabs"]))
        self.assertEqual("files", self.active(reopened)["app"])
        during = self.keys("LSuper+E")
        self.assertEqual(len(reopened["tabs"])+1, len(during["tabs"]))
        self.assertEqual("/home/student", self.active(during)["folder"])
        self.assertEqual(self.active(reopened)["id"], self.active(self.keys("LCtrl+W"))["id"])

    def test_browser_address_can_never_open_a_file_window_or_editor(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                home = self.begin("workday-01", desktop)
                titles = home["tabs"]
                code = next(t for t in titles if t["kind"] == "code")
                site = next(t for t in titles if t["kind"] == "chrome")
                for tab in (titles[0], site):
                    page = self.engine.call("selection-state")
                    route = change_window_keys(page, tab["title"])
                    if route:
                        page = self.keys(*route)
                    self.assertEqual(titles.index(tab), page["active"])
                    self.assertEqual("chrome", self.active(page)["app"])
                    invalid = self.keys("LCtrl+L", *labels(code["title"]), "Enter")
                    self.assertEqual(page["active"], invalid["active"])
                    self.assertEqual("address", invalid["field"])
                    self.assertEqual(self.active(page)["id"], self.active(invalid)["id"])
                    self.assertEqual(0, invalid["solved"])
                    self.tap("Esc")
                self.assertEqual(site["path"], self.active(self.keys("LCtrl+L", *labels("wall.test/"), "Enter"))["url"])

    def test_chrome_shortcuts_keep_user_tab_and_restore_slots(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin("chrome-09", desktop)
                page = self.keys("LCtrl+T")
                before = self.active(page)
                dest = page["task"].split()[-1]
                extra = self.keys("LCtrl+T")
                self.assertEqual(3, len(extra["tabs"]))
                second = self.keys("LCtrl+2", "LCtrl+L", *labels(dest), "Enter")
                self.assertEqual(1, second["solved"])
                self.assertEqual(1, second["active"])
                self.assertEqual("https://"+dest, self.active(second)["url"])
                self.assertEqual(self.active(extra)["tabs"][2]["id"], self.active(second)["tabs"][2]["id"])
                self.assertEqual(before["tabs"][1]["id"], self.active(second)["tabs"][1]["id"])
                for name, prefix in (("chrome-01", ["LCtrl+2", "LCtrl+W"]), ("chrome-02", [])):
                    self.begin(name, desktop)
                    tabs = self.keys(*prefix, *(["LCtrl+T"] * 12))
                    self.assertEqual(8, len(tabs["tabs"]))
                    restored = self.keys("LCtrl+1", "LCtrl+LShift+T")
                    self.assertEqual(9, len(restored["tabs"]))
                    self.assertEqual(9, len(set(t["id"] for t in self.active(restored)["tabs"])))
                    self.assertEqual(1 if name == "chrome-02" else 0, restored["solved"])


    def test_browser_history_reopens_closed_detail_in_place_with_back_and_forward(self):
        for desktop in ("ubuntu", "windows"):
            for via in ("pointer", "keyboard"):
                with self.subTest(desktop=desktop, via=via):
                    self.begin("chrome-01", desktop)
                    source = self.keys("LCtrl+2", "Home", "Enter")
                    link = self.active(source)["url"]
                    history = self.keys("LCtrl+W", "LCtrl+H")
                    entries = self.active(history)["entries"]
                    index = next(i for i, row in enumerate(entries) if row["path"] == link)
                    if via == "keyboard":
                        opened = self.keys(*(["Tab"] * 4), *(["Down"] * index), "Enter")
                    else:
                        opened = self.click(history, "browser-history", "entry", path=link)
                    self.assertTrue(opened["detail"])
                    self.assertEqual(source["rows"], opened["rows"])
                    self.assertEqual(link, self.active(opened)["url"])
                    self.assertEqual(history["active"], opened["active"])
                    self.assertEqual("chrome://history", self.active(self.keys("LAlt+Left"))["url"])
                    forward = self.keys("LAlt+Right")
                    self.assertEqual(link, self.active(forward)["url"])
                    self.assertEqual(link, self.keys("LCtrl+L", "LCtrl+C")["clipboard"])
                    self.assertEqual(0, forward["errors"])

    def test_omnibox_keeps_tab_identity_selection_and_independent_routes(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin("chrome-01", desktop)
                initial = self.keys("LCtrl+2", "Home", "Down", "Down")
                new = self.keys("LCtrl+T")
                def identifiers(s):
                    return [tab["id"] for tab in self.active(s)["tabs"]]
                self.assertEqual(len(identifiers(initial)) + 1, len(identifiers(new)))
                copy = self.keys(*labels("airtime.test"), "Enter")
                self.assertEqual(identifiers(new), identifiers(copy))
                self.assertEqual(new["active"], copy["active"])
                self.assertEqual(initial["rows"], copy["rows"])
                self.assertEqual(0, copy["cursor"])
                detail = self.keys("Down", "Enter")
                self.assertTrue(detail["detail"])
                left = self.keys("LCtrl+2")
                self.assertFalse(left["detail"])
                self.assertEqual(2, left["cursor"])
                right = self.keys(f'LCtrl+{new["active"] + 1}')
                self.assertEqual(detail["rows"], right["rows"])
                self.assertEqual(1, self.keys("LAlt+Left")["cursor"])
                back = self.keys("LAlt+Left")
                self.assertEqual("about:blank", self.active(back)["url"])
                self.assertEqual("https://airtime.test", self.active(self.keys("LAlt+Right"))["url"])
                branch = self.keys("LCtrl+L", *labels("screens.test"), "Enter", "LAlt+Right")
                self.assertEqual("https://screens.test", self.active(branch)["url"])
                self.assertEqual(identifiers(new), identifiers(branch))
                self.assertEqual(initial["tabs"], self.keys("LCtrl+W")["tabs"])

    def test_browser_restore_uses_only_browser_documents(self):
        for desktop in ("ubuntu", "windows"):
            for via in ("menu", "keys"):
                with self.subTest(desktop=desktop, via=via):
                    self.begin("workday-04", desktop)
                    closed = self.file_page(2, "LCtrl+W")
                    if closed["tabs"][closed["active"]]["title"] != "Почта":
                        closed = self.keys(*change_window_keys(closed, "Почта"))
                    self.assertEqual("Почта", closed["tabs"][closed["active"]]["title"])
                    if via == "menu":
                        menu = self.keys("LAlt+F")
                        options = self.active(menu)["chromeMenu"]["rows"]
                        index = next(i for i, row in enumerate(options) if row["action"] == "restore-tab")
                        self.assertTrue(options[index]["enabled"])
                        restored = self.click(menu, "chrome", "menu-option", slot=index)
                    else:
                        restored = self.keys("LCtrl+LShift+T")
                    self.assertEqual(1, restored["solved"])
                    self.assertEqual("chrome", self.active(restored)["app"])
                    self.assertNotIn("Вложения", [t["title"] for t in restored["tabs"]])
                    self.assertEqual(0, restored["errors"])
                    again = self.keys("LCtrl+LShift+T")
                    self.assertEqual("chrome", self.active(again)["app"])
                    self.assertNotIn("Вложения", [t["title"] for t in again["tabs"]])
                    self.assertEqual(1, again["solved"])


    def test_site_back_link_returns_to_list_even_from_a_direct_history_visit(self):
        for desktop in ("ubuntu", "windows"):
            self.begin("chrome-01", desktop)
            record = self.keys("LCtrl+2", "Home", "Down", "Enter")
            link = self.active(record)["url"]
            normal = self.click(record, "field-page", "back")
            self.assertEqual("list", self.active(normal)["fieldPage"]["role"])
            self.assertEqual(1, normal["cursor"])
            self.assertTrue(self.active(normal)["canGoForward"])
            history = self.keys("LCtrl+H")
            reopened = self.click(history, "browser-history", "entry", path=link)
            self.assertTrue(reopened["detail"])
            listing = self.click(reopened, "field-page", "back")
            self.assertEqual("list", self.active(listing)["fieldPage"]["role"])
            self.assertEqual(1, listing["cursor"])
            self.assertEqual(link, self.active(self.keys("LAlt+Left"))["url"])
            self.assertEqual("chrome://history", self.active(self.keys("LAlt+Left"))["url"])
