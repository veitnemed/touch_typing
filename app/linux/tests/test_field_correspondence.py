"""Only an actual transfer changes an outgoing message."""
import test_field_assignments as actions
from test_selection_live import EditorCase


def pages(state):
    for win in state["scene"]["windows"]:
        if win.get("fieldPage"):
            yield win["fieldPage"]


def draft(state):
    return next(page["mail"] for page in pages(state) if page.get("mail"))


class Correspondence(EditorCase):
    begin = actions.FieldAssignments.begin
    gesture = actions.FieldAssignments.gesture
    keys = actions.FieldAssignments.keys

    def reach(self, state, predicate):
        for _ in range(120):
            if predicate(state):
                return state
            self.assertFalse(state["finished"], state["feedback"])
            state = self.keys(*actions.guided(state))
        self.fail((state["task"], state["hint"], state["feedback"]))

    def test_ctrl_s_changes_directory_only_and_the_saved_file_must_be_transferred(self):
        for profile in ("ubuntu", "windows"):
            with self.subTest(profile=profile):
                state = self.begin("workday-03", profile, seed=14)
                recipient = draft(state)["to"]
                before = self.reach(state, lambda s: s["solved"] == 2)
                name = before["task"].split()[1]
                self.assertTrue(name.endswith(".py"))

                def names(s):
                    return [r[0] for p in pages(s) if p["title"] == "Вложения" for r in p["rows"]]

                self.assertNotIn(name, names(before))
                saved = self.keys("LCtrl+S", "LCtrl+S")
                self.assertEqual(1, names(saved).count(name))
                self.assertEqual(3, saved["solved"])
                self.assertEqual([], draft(saved)["attachments"])
                self.assertFalse(draft(saved)["pending"] or draft(saved)["ready"])
                selected = self.reach(saved, lambda s: s["hint"].startswith("Ctrl+V"))
                self.assertEqual(name, selected["clipboard"])
                self.assertEqual([], draft(selected)["attachments"])
                pending = self.keys("LCtrl+V")
                self.assertEqual((0, [name]), (draft(pending)["pendingFile"], draft(pending)["attachments"]))
                self.assertEqual(3, pending["solved"])
                accepted = self.keys("Enter")
                self.assertEqual(4, accepted["solved"])
                self.assertEqual((-1, [name]), (draft(accepted)["pendingFile"], draft(accepted)["attachments"]))
                self.assertFalse(draft(accepted)["sent"])
                final = self.reach(accepted, lambda s: s["finished"])
                self.assertEqual(recipient, draft(final)["to"])
                self.assertEqual(1, draft(final)["attachments"].count(name))
                self.assertTrue(draft(final)["sent"])
                self.assertEqual(0, final["errors"])

    def test_six_personal_bookmarks_only_two_requested_links_go_to_the_recipient(self):
        for profile in ("ubuntu", "windows"):
            for seed in range(12, 15):
                with self.subTest(profile=profile, seed=seed):
                    state = self.begin("circle-04", profile, seed=seed)
                    state = self.reach(state, lambda s: s["solved"] == 6)
                    self.assertFalse(draft(state)["ready"])
                    self.assertEqual([], draft(state)["lines"])
                    first = self.reach(state, lambda s: s["solved"] == 7)
                    self.assertEqual(1, len(draft(first)["lines"]))
                    second = self.reach(first, lambda s: draft(s)["ready"])
                    self.assertEqual(2, len(set(draft(second)["lines"])))
                    self.assertFalse(draft(self.keys("Enter"))["sent"])
                    self.assertTrue(draft(self.keys("LCtrl+Enter"))["sent"])

    def test_link_from_a_fresh_tab_needs_the_directory_link_not_browser_back(self):
        for profile in ("ubuntu", "windows"):
            with self.subTest(profile=profile):
                state = self.begin("workday-05", profile, seed=14)
                state = self.reach(state, lambda s: s["solved"] == 3)
                self.assertTrue(state["hint"].startswith("Tab"), state["hint"])
                demo = self.engine.call("selection-demo")
                self.assertEqual(4, demo["steps"][-1]["state"]["solved"])
                self.assertNotIn("Alt + ←", [step["keys"] for step in demo["steps"]])
                restored = self.engine.call("selection-demo-end", session=state["session"])
                self.assertEqual(state, restored)
                self.assertTrue(self.keys("Tab")["hint"].startswith("Enter"))
                directory = self.keys("Enter")
                self.assertFalse(directory["detail"])
                self.assertEqual(3, directory["solved"])
                complete = self.reach(directory, lambda s: s["finished"])
                self.assertEqual(0, complete["errors"])
                self.assertEqual(2, len(draft(complete)["attachments"]))
                self.assertEqual(1, sum(url.startswith("https://") for url in draft(complete)["lines"]))
