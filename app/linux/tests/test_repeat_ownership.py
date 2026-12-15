"""Exercise repeat admission across real field editor page transitions."""
from test_field_editor_navigation_evidence import current_window
from test_selection_live import EditorCase


class RepeatOwnership(EditorCase):
    def begin(self, lesson="field-code-07"):
        return self.engine.call("selection-start", desktopProfile="ubuntu", id=lesson,
                                practiceSeconds=600, seed=13, verifyClock=True)

    @staticmethod
    def cursor(state):
        w = current_window(state)
        return w["url"], w["bodyCursor"], w["bodyAnchor"]

    def test_keep_repeat_in_place_but_never_apply_it_to_another_document(self):
        for lesson in ("field-code-07", "field-code-03", "field-code-06"):
            with self.subTest(lesson=lesson):
                self.begin(lesson)
                for route in (("LAlt", "2"), ("LCtrl", "PageDown")):
                    old = self.cursor(self.key("Right"))
                    here = self.cursor(self.tap(*route))
                    self.assertNotEqual(old[0], here[0])
                    self.assertEqual(here, self.cursor(self.key("Right", repeat=True)))
                    self.key("Right", False)
                    self.assertEqual(here[1] + 1, self.cursor(self.key("Right"))[1])
                    self.assertEqual(here[1] + 2, self.cursor(self.key("Right", repeat=True))[1])
                    self.key("Right", False)

    def test_tab_change_preserves_the_physical_control_key(self):
        first = self.cursor(self.begin())
        self.key("RCtrl")
        second = self.cursor(self.tap("PageDown"))
        third = self.cursor(self.tap("PageDown"))
        self.assertEqual(3, len({first[0], second[0], third[0]}))
        self.key("RCtrl", False)
        self.assertEqual(third[1] + 1, self.cursor(self.tap("Right"))[1])

    def test_lost_focus_invalidates_repeats_until_another_press(self):
        state = self.begin()
        original = self.cursor(self.key("Right"))
        self.engine.call("selection-pause", session=state["session"])
        self.engine.call("selection-resume", session=state["session"])
        self.assertEqual(original, self.cursor(self.key("Right", repeat=True)))
        self.key("Right", False)
        self.assertEqual(original[1] + 1, self.cursor(self.tap("Right"))[1])
