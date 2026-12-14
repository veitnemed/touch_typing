"""An editor group, a browser window and an Explorer window have different scopes."""

import test_field_assignments as assignments
from test_field_desktop import FieldDesktopCase


class TabScope(FieldDesktopCase):
    gesture = assignments.FieldAssignments.gesture
    keys = assignments.FieldAssignments.keys

    def test_tab_keys_do_not_leave_a_single_mail_page_or_drop_its_draft_url(self):
        for profile in ("ubuntu", "windows"):
            self.begin("workday-05", profile)
            before = self.keys("LCtrl+L", *assignments.labels("edit"))
            for chord in ("LCtrl+1", "LCtrl+2", "LAlt+2", "LCtrl+9", "LCtrl+Tab",
                          "LCtrl+LShift+Tab", "LCtrl+PageDown", "LCtrl+PageUp"):
                with self.subTest(profile=profile, key=chord):
                    after = self.gesture(chord)
                    for key in ("active", "input", "field", "caret", "solved", "errors"):
                        self.assertEqual(before[key], after[key], key)
                    self.assertEqual(self.active(before)["id"], self.active(after)["id"])
            files = self.gesture("LAlt+Tab")
            self.assertEqual("files", self.active(files)["app"])
            for key in ("LCtrl+PageUp", "LCtrl+PageDown", "LAlt+3", "LCtrl+3"):
                self.assertEqual(files["active"], self.gesture(key)["active"])

    def test_tab_numbers_wrap_inside_the_second_browser_window(self):
        for profile in ("windows", "ubuntu"):
            start = self.begin("circle-01", profile)
            mail = self.active(start)
            self.assertEqual(1, len(mail["tabs"]))
            other = self.gesture("LAlt+Tab")
            self.assertIn("Ctrl+2", other["hint"])
            host = self.active(other)
            self.assertNotEqual(mail["id"], host["id"])
            self.assertEqual(3, len(host["tabs"]))
            for chord, index in (
                ("LCtrl+PageUp", 2), ("LCtrl+PageDown", 0), ("LCtrl+LShift+Tab", 2),
                ("LCtrl+Tab", 0), ("LAlt+2", 1 if profile == "ubuntu" else 0),
                ("LCtrl+2", 1), ("LCtrl+9", 2), ("LCtrl+4", 2), ("LCtrl+1", 0),
            ):
                with self.subTest(profile=profile, chord=chord):
                    state = self.gesture(chord)
                    window = self.active(state)
                    self.assertEqual(host["id"], window["id"])
                    self.assertEqual(index, window["activeTab"])
                    self.assertEqual(0, state["solved"])
            self.assertEqual(mail["id"], self.active(self.gesture("LAlt+Tab"))["id"])

    def test_editor_group_numbers_are_not_document_numbers_and_ctrl_tab_uses_mru(self):
        for profile in ("ubuntu", "windows"):
            state = self.begin("code-02", profile)
            self.assertIn("Alt+2", state["hint"])
            self.assertEqual(0, self.gesture("LCtrl+2")["active"])
            self.assertEqual(2, self.gesture("LAlt+3")["active"])
            self.assertEqual(2, self.gesture("RCtrl+1")["active"])
            self.key("LCtrl")
            self.assertEqual(2, self.tap("Tab")["active"])
            self.assertEqual(0, self.key("LCtrl", False)["active"])
            self.assertEqual(2, self.gesture("LCtrl+Tab")["active"])
            self.assertEqual(0, self.gesture("RCtrl+PageDown")["active"])
            self.assertEqual(2, self.gesture("LCtrl+PageUp")["active"])

    def test_files_tabs_views_and_independent_explorer_windows(self):
        self.begin("ubuntu-01")
        self.assertEqual(1, self.gesture("LAlt+2")["active"])
        for chord, grid in (("LCtrl+2", True), ("LCtrl+1", False)):
            state = self.gesture(chord)
            self.assertEqual(1, state["active"])
            self.assertEqual(grid, self.active(state)["fieldPage"]["grid"])
        self.assertEqual(2, self.gesture("LCtrl+PageDown")["active"])
        self.assertEqual(0, self.gesture("LCtrl+Tab")["active"])

        start = self.begin("windows-06", "windows")
        self.assertEqual(3, len(start["scene"]["windows"]))
        for chord in ("LCtrl+2", "LAlt+2", "LCtrl+Tab", "LCtrl+PageDown"):
            self.assertEqual(0, self.gesture(chord)["active"])
        self.assertEqual(1, self.gesture("LAlt+Tab")["active"])

    def test_trainer_fallback_reaches_same_letter_without_certifying_alt_tab(self):
        for profile in ("windows", "ubuntu"):
            for fallback in (False, True):
                with self.subTest(profile=profile, fallback=fallback):
                    state = self.engine.call("selection-start", id="field-workday-01", seed=13,
                                             desktopProfile=profile, verifyClock=True, practiceSeconds=600)
                    self.assertIn("внутри тренажёра", state["windowFallback"])
                    down = "LCtrl+LAlt+PageDown"
                    to_page = (down, down) if fallback else ("LAlt+TabTab",)
                    to_letter = (down, down) if fallback else ("LAlt+Tab",)
                    done = self.keys(*to_page, "Enter", "LCtrl+L", "LCtrl+C", *to_letter, "LCtrl+V", "Enter")
                    self.assertEqual((1, 0), (done["solved"], done["errors"]))
                    result = self.engine.call("selection-finish")["practice"]
                    skills = {row["id"] for row in result["skills"]}
                    self.assertEqual({"url"} if fallback else {"url", "window"}, skills)


    def test_desktop_and_start_menu_do_not_forward_shortcuts_to_the_hidden_editor(self):
        self.begin("circle-03", "windows")
        before = self.gesture("LAlt+Tab")
        self.assertEqual("code", self.active(before)["app"])
        self.assertTrue(self.active(before)["sidebar"])
        for open_key, close_key in (("RSuper+D", "RSuper+D"), ("LSuper", "Esc")):
            state = self.gesture(open_key)
            self.assertTrue(state["scene"]["showDesktop"] or state["scene"]["desktopOverlay"] == "start")
            for chord in ("LCtrl+B", "LAlt+2", "LCtrl+PageDown", "LAlt+F4"):
                with self.subTest(opening=open_key, chord=chord):
                    state = self.gesture(chord)
                    self.assertEqual(before["tabs"], state["tabs"])
                    self.assertEqual(before["active"], state["active"])
                    self.assertTrue(next(w for w in state["scene"]["windows"] if w["app"] == "code")["sidebar"])
            self.gesture(close_key)
        self.assertFalse(self.active(self.gesture("LCtrl+B"))["sidebar"])

    def test_chrome_restores_a_closed_tab_in_its_original_window_from_another_browser_window(self):
        for profile in ("ubuntu", "windows"):
            mail = self.begin("workday-05", profile)
            self.assertIn("Ctrl+Shift+T", mail["hint"])
            self.assertNotIn("Alt+Tab", mail["hint"])
            self.assertEqual("", mail["windowFallback"])
            self.assertEqual(0, self.gesture("LAlt+Tab")["solved"])
            self.assertEqual(0, self.gesture("LCtrl+LShift+T")["solved"])  # Files
            self.assertEqual(self.active(mail)["id"], self.active(self.gesture("LAlt+Tab"))["id"])
            restored = self.gesture("LCtrl+LShift+T")
            self.assertEqual((1, 0), (restored["solved"], restored["errors"]))
            self.assertNotEqual(self.active(mail)["id"], self.active(restored)["id"])
            self.assertEqual(2, len(self.active(restored)["tabs"]))
            self.assertEqual(1, self.gesture("LCtrl+LShift+T")["solved"])
