"""One physical finger per simultaneous key, and beginner practice for each Alt."""
import os
from types import SimpleNamespace
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine, PhysicalKeyboard
from test_registered_keyboard import transitions


class AltGuidance(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        environment = patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": folder.name})
        environment.start()
        self.addCleanup(environment.stop)
        self.engine = Engine(verify=True)
        self.addCleanup(self.engine.close)

    def guide(self, keys, **options):
        return self.engine.call("inspect", keys=keys, **options)

    @staticmethod
    def positions(guide):
        return [(row["key"], row["finger"]) for row in guide["steps"][0]]

    def test_alt_tab_uses_right_thumb_and_left_little_and_other_collisions_are_avoided(self):
        for platform in ("linux", "windows"):
            for layout in ("RU", "EN"):
                with self.subTest(platform=platform, layout=layout):
                    self.engine.call("configure", platform=platform, layout=layout, rightAltMode="alt")
                    a = self.guide("Alt+Tab")
                    self.assertEqual((a["keys"], a["note"], self.positions(a)),
                                     ("Alt+Tab", "", [("RAlt", 9), ("Tab", 0)]))
                    self.assertEqual(self.positions(self.guide("Ctrl+Tab")), [("RCtrl", 7), ("Tab", 0)])
                    self.assertEqual(self.positions(self.guide("Alt+Right")), [("LAlt", 8), ("Right", 7)])
                    for chord in ("Alt+Shift+Tab", "Ctrl+Shift+Tab", "Ctrl+Shift+F12", "Super+Space", "LCtrl+Tab", "Alt+Super+Space"):
                        items = self.positions(self.guide(chord))
                        fingers = {f for _, f in items}
                        self.assertTrue(-1 not in fingers and len(fingers) == len(items), (chord, items))
                    self.assertEqual(self.positions(self.guide("LAlt+Tab", fingers="LAlt=0")),
                                     [("LAlt", 8), ("Tab", 0)])
                    self.assertEqual(self.positions(self.guide("RAlt+D", fingers="RAlt=7")),
                                     [("RAlt", 9), ("D", 2)])
                    self.assertEqual(self.positions(self.guide("Alt+Tab", fingers="LAlt=8"))[0], ("LAlt", 8))
                    self.assertEqual(self.positions(self.guide("Ctrl+Shift+V")), [("RCtrl", 6), ("RShift", 7), ("V", 3)])

    def test_altgr_and_unconfirmed_native_layouts_do_not_get_right_alt_as_alt(self):
        for capability in ("altgr", "unknown"):
            with self.subTest(capability=capability):
                a = self.guide("Alt+Tab", rightAltMode=capability, fingers="RAlt=9")
                self.assertEqual(self.positions(a), [("LAlt", 8), ("Tab", 0)])
                self.assertIn("левый Alt", a["note"])
                explicit = self.guide("RAlt+D", rightAltMode=capability)
                self.assertEqual(self.positions(explicit), [("RAlt", 9), ("D", 2)])
                self.assertIn("не подтверждён", explicit["note"])

    def test_default_hotkeys_catalog_preserves_originals_and_added_sides_are_exact(self):
        baseline = {"Ctrl+C", "Ctrl+V", "Ctrl+X", "Ctrl+Z", "Ctrl+S", "Ctrl+A", "F2"}
        for platform in ("linux", "windows"):
            for layout in ("RU", "EN"):
                for mode in ("alt", "altgr", "unknown"):
                    with self.subTest(platform=platform, layout=layout, mode=mode):
                        self.engine.call("configure", platform=platform, layout=layout, rightAltMode=mode)
                        s = self.engine.call("typing-start", mode="Hotkeys", layout=layout, seed=5)
                        before = set()
                        for _ in range(14):
                            before.add(s["expected"])
                            s = transitions("typing-physical", s["expected"], self.engine.call)
                        self.assertEqual(before, baseline)
                        self.assertEqual((s["progressDone"], s["expected"]), (14, "LAlt+Right"))
                        self.assertEqual(s["expectedTargets"][0], {"key": "LAlt", "finger": 8})
                        self.assertIn("Вперёд по истории", s["expectedNote"])
                        self.assertEqual(transitions("typing-physical", "RAlt+Right", self.engine.call)["progressDone"], 14)
                        s = transitions("typing-physical", "LAlt+Right", self.engine.call)
                        self.assertEqual((s["progressDone"], s["expected"]),
                                         (15, {"alt": "RAlt+D", "altgr": "RAlt", "unknown": "LAlt+Left"}[mode]))
                        if mode == "alt":
                            self.assertEqual(s["expectedTargets"], [{"key": "RAlt", "finger": 9}, {"key": "D", "finger": 2}])
                            self.assertIn("адресную строку", s["expectedNote"])
                            self.assertEqual(transitions("typing-physical", "LAlt+D", self.engine.call)["progressDone"], 15)
                            stopped = self.engine.call("typing-state", rightAltMode="altgr")
                            self.assertIn("не подтверждён", stopped["expectedNote"])
                            failed = transitions("typing-physical", "RAlt+D", self.engine.call)
                            self.assertEqual((failed["progressDone"], failed["errors"]), (15, stopped["errors"]))
                            self.engine.call("typing-state", rightAltMode="alt")
                        elif mode == "altgr":
                            self.assertEqual(s["expectedTargets"], [{"key": "RAlt", "finger": 9}])
                            self.assertIn("только положение", s["expectedNote"])
                            self.assertEqual(transitions("typing-physical", "LAlt", self.engine.call)["progressDone"], 15)
                        else:
                            self.assertIn("Роль правой клавиши не подтверждена", s["expectedNote"])
                        s = transitions("typing-physical", s["expected"], self.engine.call)
                        self.assertEqual(s["progressDone"], 16)
                        self.assertEqual(s["held"], [])
                        extra = set()
                        for _ in range(11):
                            extra.add(s["expected"])
                            guides = [key["finger"] for key in s["expectedTargets"]]
                            self.assertEqual(len(guides), len(set(guides)), s["expected"])
                            s = transitions("typing-physical", s["expected"], self.engine.call)
                        self.assertEqual(extra, {"Ctrl+F", "Ctrl+Y", "Ctrl+T", "Ctrl+W", "Ctrl+Shift+T",
                            "Ctrl+Left", "Ctrl+Right", "Ctrl+Backspace", "Ctrl+Delete", "Shift+Home", "Shift+End"})
                        self.assertTrue(s["progressDone"] == 27)
                        self.assertNotIn("Alt+Tab", s["after"])

    def test_altgr_cannot_credit_a_generic_alt_target_with_or_without_synthetic_ctrl(self):
        for layout in ("EN", "RU"):
            for mode in ("altgr", "unknown"):
                with self.subTest(layout=layout, mode=mode):
                    self.engine.call("configure", platform="linux", layout=layout, rightAltMode=mode)
                    s = self.engine.call("typing-start", mode="Hotkeys", layout=layout, level=2, seed=5)
                    for _ in range(16):
                        if s["expected"] == "Alt+Left":
                            break
                        s = transitions("typing-physical", s["expected"], self.engine.call)
                    self.assertEqual(s["expected"], "Alt+Left")
                    before = s["progressDone"], s["errors"]
                    for chord in ("RAlt+Left", "LCtrl+RAlt+Left"):
                        s = transitions("typing-physical", chord, self.engine.call)
                        self.assertEqual((s["progressDone"], s["errors"]), before)
                    s = transitions("typing-physical", "LAlt+Left", self.engine.call)
                    self.assertEqual((s["progressDone"], s["errors"]), (before[0] + 1, before[1]))

    def test_opposite_hand_guides_and_physical_progress(self):
        for layout in ("EN", "RU"):
            self.engine.call("configure", layout=layout, rightAltMode="alt")
            for gesture, physical in (("Ctrl+C", "RCtrl+C"), ("Ctrl+P", "LCtrl+P"),
                                      ("Alt+F", "RAlt+F"), ("Shift+Right", "LShift+Right"),
                                      ("Ctrl+Shift+V", "RCtrl+RShift+V")):
                with self.subTest(layout=layout, gesture=gesture):
                    targets = self.guide(gesture, physicalHands=True)["steps"][0]
                    self.assertEqual("+".join(row["key"] for row in targets), physical)
            run = self.engine.call("typing-start", mode="Hotkeys", layout=layout, seed=5, physicalHands=True)
            for _ in range(7):
                if run["expected"] == "Ctrl+C":
                    break
                run = transitions("typing-physical", "+".join(run["expectedKeys"]), self.engine.call)
            self.assertEqual(run["expected"], "Ctrl+C")
            before = run["progressDone"]
            wrong = transitions("typing-physical", "LCtrl+C", self.engine.call)
            self.assertEqual(wrong["progressDone"], before)
            self.assertIn("правый Ctrl", wrong["handHint"])
            correct = transitions("typing-physical", "RCtrl+C", self.engine.call)
            self.assertEqual(correct["progressDone"], before + 1)
            self.assertFalse(correct["handHint"])

    def test_modifier_sides_follow_the_physical_letter_or_digit_in_both_layouts(self):
        for layout in ("EN", "RU"):
            for mode in ("alt", "altgr", "unknown"):
                self.engine.call("configure", layout=layout, rightAltMode=mode)
                for side, triggers in (("R", "123456QWERTASDFGZXCVB"), ("L", "7890YUIOPHJKLNM")):
                    for trigger in triggers:
                        for group in ("Ctrl", "Alt", "Shift", "Ctrl+Shift", "Ctrl+Alt"):
                            gesture = group + "+" + trigger
                            step = self.guide(gesture, physicalHands=True)["steps"][0]
                            expected = [("L" if token == "Alt" and mode != "alt" else side) + token
                                        for token in group.split("+")]
                            self.assertEqual([cell["key"] for cell in step], expected + [trigger],
                                             (layout, mode, gesture))

    def test_space_uses_the_free_thumb_and_either_generic_side_can_complete(self):
        call = self.engine.call
        call("configure", layout="EN", rightAltMode="alt")
        for modifier in ("Ctrl", "Alt", "Shift"):
            gesture = modifier + "+Space"
            for side, thumb in (("", 9), ("L", 9), ("R", 8)):
                with self.subTest(gesture=side + gesture):
                    guide = self.guide(side + gesture, physicalHands=True)
                    keys = self.positions(guide)
                    self.assertEqual(keys[0][0], (side or "L") + modifier)
                    self.assertEqual(keys[1], ("Space", thumb))
            library = call("shortcut-save", title="Проверка пробела", group="Команды", keys=gesture)
            for names in (True, False):
                run = call("shortcut-start", ids=[library["selectedId"]], physicalHands=True, namesOnly=names)
                for solved, side in enumerate(("L", "R"), 1):
                    if run["inputMode"] == "waiting":
                        call("shortcut-input-mode", mode="exact", stepToken=run["stepToken"])
                    run = transitions("shortcut-key", side + gesture, call)
                    self.assertEqual(run["solved"], solved)

    def test_split_modifiers_credit_and_single_super_and_altgr_fallback(self):
        for combo in ("RCtrl+RShift+V", "RCtrl+LShift+V", "LCtrl+RShift+V"):
            run = self.engine.call("shortcut-start", ids=["terminal-paste"], physicalHands=True)
            wrong = transitions("shortcut-key", "LCtrl+LShift+V", self.engine.call)
            self.assertEqual(wrong["solved"], 0)
            self.assertIn("правый Ctrl", wrong["status"])
            self.assertEqual(transitions("shortcut-key", combo, self.engine.call)["solved"], 1)
        self.engine.call("configure", platform="windows", layout="EN", rightAltMode="altgr")
        run = self.engine.call("shortcut-start", ids=["alt-right"], physicalHands=True)
        self.assertEqual(transitions("shortcut-key", "LCtrl+RAlt", self.engine.call)["solved"], 1)
        run = self.engine.call("shortcut-start", ids=["window-close"], physicalHands=True)
        self.engine.call("shortcut-input-mode", mode="exact", stepToken=run["stepToken"])
        wrong = transitions("shortcut-key", "LCtrl+RAlt+F4", self.engine.call)
        self.assertEqual(wrong["solved"], 0)
        self.assertEqual(transitions("shortcut-key", "LAlt+F4", self.engine.call)["solved"], 1)
        for key in ("LSuper", "RSuper"):
            run = self.engine.call("shortcut-start", ids=["window-max"], physicalHands=True)
            self.engine.call("shortcut-input-mode", mode="exact", stepToken=run["stepToken"])
            # A right-handed arrow uses left Super when available.
            result = transitions("shortcut-key", key + "+Up", self.engine.call)
            self.assertEqual(result["solved"], int(key == "LSuper"))

    def test_modifier_only_chords_split_hands_unless_the_sides_are_fixed(self):
        def start(gesture):
            library = self.engine.call("shortcut-save", title="Проверка модификаторов", group="Сочетания", keys=gesture)
            skill = next(s["skill"] for s in library["skills"] if s["skill"]["id"] == library["selectedId"])
            state = self.engine.call("shortcut-start", ids=[skill["id"]], physicalHands=True)
            if state["needsSystem"]:
                state = self.engine.call("shortcut-input-mode", mode="exact", stepToken=state["stepToken"])
            return state

        start("Ctrl+Shift")
        for wrong in ("LCtrl+LShift", "RCtrl+RShift"):
            # Includes both key releases: the hint must survive key-up.
            state = transitions("shortcut-key", wrong, self.engine.call)
            self.assertEqual(state["solved"], 0)
            self.assertIn("левый Ctrl + правый Shift", state["status"])
        for solved, correct in enumerate(("LCtrl+RShift", "RCtrl+LShift"), 1):
            self.assertEqual(transitions("shortcut-key", correct, self.engine.call)["solved"], solved)
        start("LCtrl+LShift")
        self.assertEqual(transitions("shortcut-key", "LCtrl+RShift", self.engine.call)["solved"], 0)
        self.assertEqual(transitions("shortcut-key", "LCtrl+LShift", self.engine.call)["solved"], 1)
        self.engine.call("configure", rightAltMode="altgr")
        start("Ctrl+Alt")
        self.assertEqual(transitions("shortcut-key", "LCtrl+RAlt", self.engine.call)["solved"], 0)
        self.assertEqual(transitions("shortcut-key", "RCtrl+LAlt", self.engine.call)["solved"], 1)

    def test_linux_queries_right_alt_role_from_real_position_not_the_keyboard_language_name(self):
        gdk = SimpleNamespace(keyval_name=lambda value: value)
        mode = SimpleNamespace(name="GdkX11Display")
        native_group = [0]
        device = SimpleNamespace(get_active_layout_index=lambda: native_group[0])
        report = SimpleNamespace(__gtype__=mode, get_name=lambda: ":22",
                                 get_default_seat=lambda: SimpleNamespace(get_keyboard=lambda: device))
        with patch("platform_linux._x11_physical_codes", return_value={113: "RAlt", 38: "A"}):
            keyboard = PhysicalKeyboard(gdk, report)
        def map_keycode(code):
            self.assertEqual(code, 113)
            return True, [SimpleNamespace(group=0, level=0), SimpleNamespace(group=0, level=1)], ["Alt_R", "Meta_R"]
        report.map_keycode = map_keycode
        self.assertEqual(keyboard.right_alt_mode(), "alt")
        report.map_keycode = lambda _: (True, [SimpleNamespace(group=i, level=0) for i in range(2)], ["Alt_R", "ISO_Level3_Shift"])
        self.assertEqual(keyboard.right_alt_mode(), "alt")
        native_group[0] = 1
        self.assertEqual(keyboard.right_alt_mode(), "altgr")
        report.map_keycode = lambda _: (True, [SimpleNamespace(group=0, level=0)], ["Super_R"])
        self.assertEqual(keyboard.right_alt_mode(), "unknown")


if __name__ == "__main__":
    unittest.main()
