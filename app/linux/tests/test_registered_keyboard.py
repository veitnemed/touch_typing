"""Shared-engine keyboard acceptance (protocol events, not OS/hardware delivery).

The historical shortcut registry, the complete physical-key vocabulary, and
the mode entry below use the same `library` / `inspect` / `shortcut-*`
protocol as the app. `audit_live_shortcuts.py --matrix` additionally visits
the context-specific gestures from every authored Live mission.
"""
import os
import tempfile
import unittest
from collections import Counter
from pathlib import Path
from unittest.mock import patch

from platform_linux import Engine, EngineError, PHYSICAL

CONTROL = ("Ctrl", "Shift", "Alt", "Super")
SETUP = {
    "linux": ("Super+Space", "Shift+Super+Space"),
    "windows": ("Alt+Shift", "Ctrl+Shift"),
}


def transitions(operation, gesture, send, text="", right=False):
    """One physical stroke, including release; command labels are not typed."""
    tokens = gesture.split("+")
    keys = [(("R" if right else "L") + k) if k in CONTROL else k for k in tokens]
    for key in keys:
        state = send(operation, key=key, pressed=True, text=text if key == keys[-1] else "")
    for key in reversed(keys):
        state = send(operation, key=key, pressed=False, text="")
    return state


class RegisteredKeyboard(unittest.TestCase):
    def test_matebook_keyboard_geometry_and_saved_model(self):
        deck = self.engine.call("library")["matebookDeck"]
        keys = {cap["key"]: cap for cap in deck}
        self.assertEqual(len(keys), len(deck))
        area = set()
        for cap in deck:
            for x in range(cap["column"], cap["column"] + cap["width"]):
                for y in range(cap["row"], cap["row"] + cap["height"]):
                    self.assertNotIn((x, y), area, cap["key"])
                    area.add((x, y))
        self.assertEqual(area, {(x, y) for x in range(76) for y in range(23)})
        self.assertEqual(keys["Up"]["column"], keys["Down"]["column"])
        self.assertEqual(keys["Up"]["row"] + keys["Up"]["height"], keys["Down"]["row"])
        self.assertLess(keys["LCtrl"]["column"], keys["Fn"]["column"])
        self.assertLess(keys["Fn"]["column"], keys["LSuper"]["column"])
        self.assertEqual(keys["NumPad7"]["alias"], "Home")
        self.assertGreater(keys["NumPad0"]["width"], keys["NumPad1"]["width"])
        self.assertGreater(keys["NumEnter"]["height"], keys["NumDecimal"]["height"])
        self.assertFalse({"RSuper", "Menu", "Print"} & keys.keys())
        self.assertEqual(self.engine.call("settings", keyboardProfile="standard")["keyboardProfile"], "standard")
        self.engine.close()
        self.engine = Engine(verify=True)
        self.addCleanup(self.engine.close)
        self.assertEqual(self.engine.call("library")["keyboardProfile"], "standard")
        self.assertEqual(self.engine.call("settings", keyboardProfile="matebook-d16")["keyboardProfile"], "matebook-d16")

    def test_classic_keyboard_decks_keep_distinct_physical_positions(self):
        library = self.engine.call("library")
        profiles = {profile["id"]: profile for profile in library["keyboardProfiles"]}
        self.assertEqual(set(profiles), {"matebook-d16", "standard", "ansi-104", "ansi-tkl"})
        self.assertEqual(profiles["matebook-d16"]["deck"], library["matebookDeck"])
        self.assertEqual(profiles["standard"]["deck"], [])
        self.assertEqual([model for model, p in profiles.items() if p["supportsFn"]], ["matebook-d16"])

        desktop_decks = {}
        for model, columns, count in (("ansi-104", 92, 104), ("ansi-tkl", 74, 87)):
            with self.subTest(model=model):
                profile = profiles[model]
                self.assertEqual((profile["columns"], profile["rows"]), (columns, 26))
                deck = {cap["key"]: cap for cap in profile["deck"]}
                desktop_decks[model] = deck
                self.assertEqual(len(profile["deck"]), count)
                self.assertEqual(len(deck), count)
                cells = set()
                for key, cap in deck.items():
                    self.assertGreater(cap["width"], 0)
                    self.assertGreater(cap["height"], 0)
                    for x in range(cap["column"], cap["column"] + cap["width"]):
                        for y in range(cap["row"], cap["row"] + cap["height"]):
                            self.assertTrue(0 <= x < columns and 0 <= y < 26, key)
                            self.assertNotIn((x, y), cells, key)
                            cells.add((x, y))
                self.assertTrue({"Print", "ScrollLock", "Pause", "RSuper", "Menu"} <= deck.keys())
                self.assertEqual(deck["Left"]["row"], deck["Down"]["row"])
                self.assertEqual(deck["Up"]["column"], deck["Down"]["column"])
                self.assertLess(deck["F4"]["column"] + deck["F4"]["width"], deck["F5"]["column"])

        full = desktop_decks["ansi-104"]
        tkl = desktop_decks["ansi-tkl"]
        self.assertEqual(tkl, {key: cap for key, cap in full.items() if cap["group"] != "pad"})
        self.assertEqual(full["NumPad7"]["alias"], "Home")
        self.assertNotEqual(full["NumPad7"]["column"], full["Home"]["column"])
        self.assertEqual(full["NumEnter"]["height"], full["NumDecimal"]["height"] * 2)

    def test_classic_keyboard_selection_survives_reopen_and_rejects_bad_requests(self):
        old_map = self.engine.call("library")["keyboard"]
        for model in ("ansi-104", "ansi-tkl"):
            with self.subTest(model=model):
                result = self.engine.call("settings", keyboardProfile=model, fnMode="functions")
                self.assertEqual((result["keyboardProfile"], result["keyboard"]), (model, old_map))
                self.engine.close()
                self.engine = Engine(verify=True)
                self.addCleanup(self.engine.close)
                result = self.engine.call("library")
                self.assertEqual((result["keyboardProfile"], result["fnMode"]), (model, "functions"))
                for invalid in (None, 104, {}, [], "ansi-105", "ANSI-104", " ansi-tkl"):
                    with self.assertRaisesRegex(EngineError, "Неизвестный профиль клавиатуры"):
                        self.engine.call("settings", keyboardProfile=invalid, fnMode="hotkeys")
                with self.assertRaisesRegex(EngineError, "Выберите режим Fn"):
                    self.engine.call("settings", keyboardProfile="standard", fnMode=["hotkeys"])
                result = self.engine.call("library")
                self.assertEqual((result["keyboardProfile"], result["fnMode"]), (model, "functions"))

    def test_keyboard_preference_rolls_back_after_a_failed_write(self):
        self.engine.call("settings", keyboardProfile="ansi-tkl", fnMode="functions")
        profile = Path(os.environ["TOUCH_TYPING_QA_DATA_ROOT"]) / "TouchTypingStudio-QA" / "progress.xml"
        original = profile.read_bytes()
        block = profile.with_suffix(".xml.writing")
        block.mkdir()
        try:
            failed = self.engine.call("settings", keyboardProfile="ansi-104", fnMode="hotkeys")
            self.assertTrue(self.engine.storage_error)
            self.assertEqual((failed["keyboardProfile"], failed["fnMode"]), ("ansi-tkl", "functions"))
            self.assertEqual(profile.read_bytes(), original)
        finally:
            block.rmdir()
        saved = self.engine.call("settings", keyboardProfile="ansi-104", fnMode="hotkeys")
        self.assertFalse(self.engine.storage_error)
        self.assertEqual((saved["keyboardProfile"], saved["fnMode"]), ("ansi-104", "hotkeys"))

    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        env = patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": tmp.name})
        env.start()
        self.addCleanup(env.stop)
        self.engine = Engine(verify=True)
        self.addCleanup(self.engine.close)

    def configure(self, platform, layout):
        forward, backward = SETUP[platform]
        lib = self.engine.call("configure", platform=platform, layout=layout, forward=forward, backward=backward)
        self.assertEqual((lib["layout"], lib["forward"], lib["backward"]), (layout, forward, backward))
        return lib

    def test_physical_vocabulary_has_stable_latin_gesture_labels_in_ru_and_en(self):
        # Fn is not an OS-delivered key. Two distinct labels, e.g. NumPad7
        # and Home, are different physical keys even when they can do one job.
        self.assertEqual(len(PHYSICAL), len(set(PHYSICAL.values())))
        for platform in SETUP:
            for layout in ("RU", "EN"):
                with self.subTest(platform=platform, layout=layout):
                    lib = self.configure(platform, layout)
                    caps = {cap["key"]: cap for row in lib["keyboard"] for cap in row}
                    expected_positions = {"V": ("v", "м"), "B": ("b", "и"), "C": ("c", "с"),
                                          "P": ("p", "з"), "3": ("#", "№")}
                    for key, labels in expected_positions.items():
                        names = ("enShift", "ruShift") if key == "3" else ("en", "ru")
                        self.assertEqual(tuple(caps[key][n] for n in names), labels)
                    aux = {cap["key"]: cap for cap in lib["keyboardAux"]}
                    self.assertEqual(aux["NumPad7"]["alias"], "Home")
                    self.assertEqual(aux["NumDecimal"]["alias"], "Delete")
                    self.assertTrue(set(PHYSICAL.values()) <= set(caps) | set(aux) | {"Esc", "Print"} |
                                    {f"F{i}" for i in range(1, 13)})
                    for position in PHYSICAL.values():
                        with self.subTest(position=position):
                            description = self.engine.call("inspect", keys=position)
                            self.assertEqual(description["keys"], position)
                            self.assertEqual(description["steps"][0][0]["key"], position)
                    # Fn is a firmware layer on this profile, never pretend an
                    # app-delivered key was captured when only Fn was pressed.
                    with self.assertRaises(EngineError):
                        self.engine.call("inspect", keys="Fn")
                    for letter, alt in (("B", "и"), ("V", "м")):
                        klass = self.engine.call("inspect", keys=f"Ctrl+{letter}")
                        self.assertEqual(klass["keys"], f"Ctrl+{letter}")
                        self.assertEqual(klass["steps"][0][-1]["key"], letter)
                        self.assertEqual(caps[klass["steps"][0][-1]["key"]]["ru"], alt)
        self.assertEqual(PHYSICAL[55], "V")
        self.assertEqual(PHYSICAL[56], "B")
        self.assertEqual(PHYSICAL[79], "NumPad7")
        self.assertEqual(PHYSICAL[110], "Home")

    def test_every_visible_registered_shortcut_can_complete_in_both_layouts(self):
        verified = Counter()
        for platform in SETUP:
            for layout in ("RU", "EN"):
                lib = self.configure(platform, layout)
                caps = {cap["key"]: cap for row in lib["keyboard"] for cap in row}
                skills = [entry["skill"] for entry in lib["skills"] if not entry["skill"]["hidden"]]
                for skill in skills:
                    for names in (False, True):
                        with self.subTest(platform=platform, layout=layout, skill=skill["id"], names=names):
                            self._complete_shortcut(skill, layout, caps, names)
                            verified[platform, layout] += 1
        print("Registered shortcut practice, guided and names-only (including text/scene goals): " + ", ".join(f"{p}/{l}={n}" for (p, l), n in verified.items()))

    def test_numlock_home_alternate_is_not_the_top_row(self):
        self.configure("linux", "RU")
        lib = self.engine.call("shortcut-save", title="Добраться до домашней папки",
                               group="цифровой блок", keys="Alt+Home")
        id = next(e["skill"]["id"] for e in lib["skills"] if e["editable"])
        run = self.engine.call("shortcut-start", ids=[id], limit=3)
        hit = lambda keys: transitions("shortcut-key", keys, self.engine.call)
        self.assertEqual(hit("Alt+7")["solved"], 0)
        self.assertEqual(hit("Home")["solved"], 0)
        self.assertEqual(hit("Alt+NumPad7")["solved"], 1)
        self.assertEqual(hit("Alt+Home")["solved"], 2)
        self.assertEqual(hit("Alt+NumPad7")["solved"], 3)
        self.assertTrue(self.engine.call("shortcut-result")["finished"])

    def _complete_shortcut(self, skill, layout, caps, names):
        engine = self.engine.call
        run = engine("shortcut-start", ids=[skill["id"]], level=skill["tier"], limit=3,
                     physicalHands=True, namesOnly=names)
        self.assertEqual(run["namesOnly"], names)
        before = run["solved"]
        action = skill["action"]
        def chord(keys, text=""):
            return transitions("shortcut-key", keys, engine, text)

        if action in ("layout", "layout-back"):
            other = "ф" if layout == "EN" else "a"
            first = "a" if layout == "EN" else "ф"
            run = chord("A", first)
            self.assertEqual((run["solved"], run["activity"]), (before, "layout-after"))
            run = chord(skill["keys"])
            self.assertEqual(run["solved"], before)  # system switch alone isn't proof
            run = chord("A", other)
        elif action == "reboot":
            for letter in "reboot":
                run = chord(letter.upper(), letter)
            run = chord("Enter")
            self.assertTrue(run["verifiedScene"]["rebooted"])
        else:
            labels = skill["keys"].split(" → ")
            for step, label in enumerate(labels):
                if run["inputMode"] == "waiting":
                    # Observe the exact branch after consent. No invented substitute.
                    self.assertEqual(run["targetKeys"], "" if names else label)
                    run = engine("shortcut-input-mode", mode="exact", stepToken=run["stepToken"])
                self.assertEqual(run["inputKeys"], "" if names else label)
                if names:
                    self.assertFalse(run["guide"] or run["skill"]["keys"] or run["recallHint"])
                    physical = label  # Unsided modifiers deliberately use the left key in recall.
                else:
                    guide = run["guide"]
                    self.assertEqual(guide["keys"], skill["keys"])
                    self.assertEqual([cell["token"] for cell in guide["steps"][step]], label.split("+"))
                    physical = "+".join(cell["key"] for cell in guide["steps"][step])
                terminal = label.split("+")[-1]
                text = skill["character"] or caps.get(terminal, {}).get(layout.lower(), "")
                run = chord(physical, text)
                if step + 1 < len(labels):
                    self.assertEqual((run["solved"], run["step"]), (before, step + 1))
        self.assertEqual(run["solved"], before + 1, (skill, run["status"]))
        self.assertEqual(run["score"]["accuracy"], 100)
        self.assertEqual(run["score"]["substituteCount"], 0)


if __name__ == "__main__":
    unittest.main()
