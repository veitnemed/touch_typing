"""Check shared shortcut presets through the teaching engine protocol."""
from collections import Counter
import os
from pathlib import Path
from string import ascii_uppercase
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError, keyd_merged_modifiers, practice_label
from test_registered_keyboard import transitions


class ShortcutPresetsTest(unittest.TestCase):
    def setUp(self):
        directory = self.enterContext(tempfile.TemporaryDirectory())
        self.profile = Path(directory) / "TouchTypingStudio-QA" / "progress.xml"
        self.profile.parent.mkdir()
        self.profile.write_text("<StudioProfile><ShowKeys>true</ShowKeys></StudioProfile>")
        self.enterContext(patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": directory}))
        self.engine = self.open_engine()

    def open_engine(self):
        engine = Engine(verify=True)
        self.addCleanup(engine.close)
        engine.call("configure", layout="EN", forward="Super+Space", backward="Super+Shift+Space")
        return engine

    def presets(self, engine=None):
        return {row["id"]: row for row in (engine or self.engine).call("shortcut-presets")["presets"]}

    def test_builtin_caption_survives_restart_and_reset_without_binding_changes(self):
        e = self.engine
        name = "Отменить правку"
        for bad in ("Ctrl+Z", "Вернуть через Ctrl + Z", "Нажать F1", "Правка ⌘Z", ""):
            with self.assertRaises(EngineError):
                e.call("shortcut-title", id="edit-undo", title=bad)
        e.call("shortcut-title", id="edit-undo", title=name)
        e.close()
        e = self.open_engine()
        s = e.call("shortcut-start", ids=["edit-undo"], namesOnly=True)
        self.assertEqual(s["skill"]["title"], name)
        self.assertFalse(s["examMode"] or s["guide"])
        for key in ("X", "Z"):
            for k in ("RCtrl", key):
                s = e.call("shortcut-key", key=k, pressed=True)
            for k in (key, "RCtrl"):
                s = e.call("shortcut-key", key=k, pressed=False)
            self.assertEqual(s["solved"], int(key == "Z"))
        e.call("shortcut-result")
        entry = next(x for x in self.presets(e)["editing"]["items"] if x["id"] == "edit-undo")
        self.assertEqual((entry["title"], entry["keys"]), (name, "Ctrl+Z"))
        e.call("shortcut-hide", id="edit-undo", hide=True)
        e.call("shortcut-title", id="edit-undo", reset=True)
        row = next(x for x in e.call("library")["skills"] if x["skill"]["id"] == "edit-undo")
        self.assertTrue(row["skill"]["hidden"])
        self.assertEqual(row["skill"]["title"], "Отменить последнее изменение")
        self.assertEqual(row["score"]["correct"], 1)

    def test_names_only_generic_ctrl_accepts_either_side_but_explicit_and_guided_are_strict(self):
        e = self.engine

        def chord(*keys):
            for k in keys:
                state = e.call("shortcut-key", key=k, pressed=True)
            for k in reversed(keys):
                state = e.call("shortcut-key", key=k, pressed=False)
            return state

        for command, letter in (("edit-copy", "C"), ("edit-undo", "Z"), ("edit-paste", "V"), ("tab-new", "T")):
            with self.subTest(command=command):
                e.call("shortcut-start", ids=[command], physicalHands=True, namesOnly=True, limit=3)
                self.assertEqual(chord("LCtrl", letter)["solved"], 1)
                self.assertEqual(chord("RCtrl", letter)["solved"], 2)
                self.assertEqual(chord("LAlt", letter)["solved"], 2)
                self.assertEqual(chord("LCtrl", "LShift", letter)["solved"], 2)
                self.assertEqual(chord("LCtrl", letter)["solved"], 3)
        for side in ("LCtrl", "RCtrl"):
            e.call("shortcut-start", ids=["code-open-folder"], physicalHands=True, namesOnly=True, limit=3)
            self.assertEqual(chord(side, "K")["step"], 1)
            self.assertEqual(chord(side, "O")["solved"], 1)
        for command, right, wrong in (("ctrl-left", "LCtrl", "RCtrl"), ("ctrl-right", "RCtrl", "LCtrl")):
            e.call("shortcut-start", ids=[command], physicalHands=True, namesOnly=True, limit=3)
            self.assertEqual(chord(wrong)["solved"], 0)
            self.assertEqual(chord(right)["solved"], 1)
        e.call("shortcut-start", ids=["edit-copy"], physicalHands=True, limit=3)
        self.assertEqual(chord("LCtrl", "C")["solved"], 0)
        self.assertEqual(chord("RCtrl", "C")["solved"], 1)

    def test_keyd_defaults_require_active_keyboard_and_unambiguous_config(self):
        root = self.profile.parent
        devices = root / "proc/bus/input/devices"
        config = root / "etc/keyd/default.conf"
        for path in (devices, config):
            path.parent.mkdir(parents=True)
        devices.write_text('N: Name="keyd virtual keyboard"\n')
        default = "[ids]\n*\n[main]\ncapslock = overload(nav, capslock)\n"
        config.write_text(default)
        with patch.object(Path, "is_socket", return_value=False):
            self.assertFalse(keyd_merged_modifiers(root))
        with patch.object(Path, "is_socket", return_value=True):
            self.assertEqual(keyd_merged_modifiers(root), {"Ctrl", "Shift"})
            for text, expected in ((default + "rightcontrol = rightcontrol\n", {"Shift"}),
                                   (default + "rightshift=rightshift\n", {"Ctrl"}),
                                   (default.replace("*", "abcd:1234"), set()),
                                   (default + "include custom\n", set())):
                config.write_text(text)
                self.assertEqual(keyd_merged_modifiers(root), expected)
            config.write_text(default)
            other = config.with_name("another.conf")
            other.touch()
            self.assertFalse(keyd_merged_modifiers(root))
            other.unlink()
            devices.write_text('N: Name="keyd virtual pointer"\n')
            self.assertFalse(keyd_merged_modifiers(root))
            devices.unlink()
            self.assertFalse(keyd_merged_modifiers(root))
        for side in ("L", "R"):
            for family in ("Ctrl", "Alt", "Shift"):
                self.assertEqual(practice_label(side + family), family)
        self.assertEqual(practice_label("1"), "1")

    def test_keyd_recovers_only_the_merged_family(self):
        call = self.engine.call
        def tap(label):
            return transitions("shortcut-key", label, call)
        call("shortcut-start", ids=["edit-copy"], physicalHands=True, mergedCtrl=True, limit=5)
        self.assertEqual(tap("LCtrl+C")["solved"], 1)
        self.assertEqual(tap("RCtrl+C")["solved"], 2)
        self.assertEqual(tap("LCtrl+C")["solved"], 2)
        call("shortcut-start", ids=["ctrl-right"], physicalHands=True, mergedShift=True, limit=3)
        self.assertEqual(tap("LCtrl")["solved"], 0)
        call("shortcut-start", ids=["ctrl-right"], physicalHands=True, mergedCtrl=True, limit=3)
        self.assertEqual(tap("LCtrl")["solved"], 1)
        saved = call("shortcut-save", title="Отметить строку", group="Работа", keys="RCtrl+RShift+1")
        own = next(row["skill"]["id"] for row in saved["skills"] if row["editable"])
        for names in (True, False):
            for shift in (True, False):
                call("shortcut-start", ids=[own], namesOnly=names, physicalHands=True,
                     mergedCtrl=True, mergedShift=shift, limit=3)
                self.assertEqual(tap("LCtrl+LShift+1")["solved"], int(shift))
        call("configure", platform="windows", layout="EN")
        call("shortcut-start", ids=["ctrl-right"], physicalHands=True, mergedCtrl=True, limit=3)
        self.assertEqual(tap("LCtrl")["solved"], 0)

    def test_text_task_does_not_leave_the_previous_chord_held(self):
        call = self.engine.call
        preset = self.save("", "Команды с вводом текста", [("edit-copy", 1), ("reboot", 1)])
        for names in (True, False):
            with self.subTest(names=names):
                state = call("shortcut-start", preset=preset, physicalHands=True,
                             namesOnly=names, seed=1, limit=4)
                self.assertEqual(state["skill"]["id"], "edit-copy")
                state = transitions("shortcut-key", "RCtrl+C", call)
                self.assertEqual((state["skill"]["id"], state["held"]), ("reboot", []))
                for letter in "reboot":
                    transitions("shortcut-key", letter.upper(), call, letter)
                state = transitions("shortcut-key", "Enter", call)
                self.assertEqual((state["skill"]["id"], state["solved"]), ("edit-copy", 2))
                state = transitions("shortcut-key", "RCtrl+C", call)
                self.assertEqual((state["solved"], state["score"]["count"]), (3, 3))

    def test_saved_side_specific_ctrl_has_clear_feedback_and_keeps_binding(self):
        e = self.engine
        saved = e.call("shortcut-save", title="Перейти к первому окну", group="Работа",
                       keys="RCtrl+1")
        own = next(row["skill"]["id"] for row in saved["skills"] if row["editable"])
        preset = e.call("shortcut-preset-save", title="Рабочие команды",
                        items=[dict(id=own, weight=1, customTitle="1-ое окно",
                                    customCategory="VS Code")])["selectedId"]

        def chord(*keys):
            for key in keys:
                e.call("shortcut-key", key=key, pressed=True)
            for key in reversed(keys):
                state = e.call("shortcut-key", key=key, pressed=False)
            return state

        for names in (True, False):
            for layout in ("EN", "RU"):
                e.call("configure", layout=layout, forward="Super+Space", backward="Super+Shift+Space")
                state = e.call("shortcut-start", preset=preset, namesOnly=names,
                               physicalHands=True, limit=3)
                self.assertEqual(state["skill"]["title"], "1-ое окно")
                for attempt in range(3):
                    state = chord("LCtrl", "1")
                    self.assertEqual(state["solved"], 0)
                    self.assertEqual(state["score"]["count"], attempt + 1)
                    self.assertEqual(state["recallSideFeedback"], "Неверная сторона клавиши Ctrl." if names else "")
                    self.assertEqual(state["recallHint"], "RCtrl+1" if names and attempt == 2 else "")
                state = chord("RCtrl", "2")
                self.assertEqual(state["solved"], 0)
                self.assertEqual(state["recallSideFeedback"], "")
                self.assertEqual(chord("RCtrl", "LShift", "1")["solved"], 0)
                state = chord("RCtrl", "1")
                self.assertEqual((state["solved"], state["score"]["correct"]), (1, 1))
                self.assertEqual(state["recallSideFeedback"], "")
                e.call("shortcut-result")
                e.call("shortcut-start", preset=preset, namesOnly=names, physicalHands=True,
                       mergedCtrl=True, limit=3)
                self.assertEqual(chord("1")["solved"], 0)
                self.assertEqual(chord("LCtrl", "LAlt", "1")["solved"], 0)
                self.assertEqual(chord("LCtrl", "2")["solved"], 0)
                held = e.call("shortcut-key", key="LCtrl", pressed=True)
                self.assertEqual(held["held"], ["Ctrl"])
                self.assertEqual(chord("1")["solved"], 1)
                self.assertEqual(chord("1")["solved"], 2)
                self.assertEqual(e.call("shortcut-key", key="LCtrl", pressed=False)["held"], [])
                e.call("shortcut-result")
        entry, = self.presets(e)[preset]["items"]
        self.assertEqual((entry["keys"], entry["customTitle"]), ("RCtrl+1", "1-ое окно"))

    def test_names_only_modifiers_layout_and_simulated_command_reveal_once(self):
        e = self.engine
        def tap(*keys, text=""):
            for key in keys:
                e.call("shortcut-key", key=key, pressed=True, text=text)
            for key in reversed(keys):
                state = e.call("shortcut-key", key=key, pressed=False)
            return state
        for ident, wrong, hint in (("ctrl-left", "RAlt", "LCtrl"),
                                   ("layout-forward", "B", "A → Super+Space → A"),
                                   ("reboot", "Enter", "reboot → Enter")):
            e.call("shortcut-start", ids=[ident], namesOnly=True, limit=3)
            for index in range(3):
                state = tap(wrong)
                self.assertEqual(state["solved"], 0)
                self.assertEqual(state["score"]["count"], index + 1)
                self.assertEqual(state["recallHint"], hint if index == 2 else "")
        # The command is a local simulation, not a system launch.
        for c in "reboot":
            tap(c.upper(), text=c)
        self.assertEqual(tap("Enter")["solved"], 1)

    def test_names_only_history_does_not_replace_guided_replay(self):
        e = self.engine
        modes = [(False, False), (True, False), (False, True), (True, True)]
        for names, exam in modes:
            e.call("shortcut-start", ids=["edit-copy"], namesOnly=names, examMode=exam, limit=3)
            for _ in range(3):
                for key, pressed in (("RCtrl", True), ("C", True), ("C", False), ("RCtrl", False)):
                    e.call("shortcut-key", key=key, pressed=pressed)
            e.call("shortcut-result")
        e.close()
        e = self.open_engine()
        rows = {r["id"]: r for r in e.call("practice-history")}
        for names, exam in modes:
            key = "shortcuts/edit-copy" + ("/exam" if exam else "") + ("/names" if names else "")
            row = rows[key]
            self.assertEqual(row["launch"]["namesOnly"], names)
            self.assertEqual(row["launch"]["examMode"], exam)
            state = e.call("shortcut-start", **row["launch"])
            self.assertEqual((state["namesOnly"], state["examMode"]), (names, exam))

    def test_invalid_names_only_replay_hides_until_preset_titles_are_fixed(self):
        e = self.engine
        preset = e.call("shortcut-preset-save", title="Правка текста", items=[
            dict(id="edit-copy", weight=1), dict(id="edit-paste", weight=1)])["selectedId"]
        for names in (False, True):
            state = e.call("shortcut-start", preset=preset, namesOnly=names, limit=3)
            while not state["finished"]:
                trigger = "C" if state["skill"]["id"] == "edit-copy" else "V"
                for key, pressed in (("RCtrl", True), (trigger, True), (trigger, False), ("RCtrl", False)):
                    state = e.call("shortcut-key", key=key, pressed=pressed)
            e.call("shortcut-result")
        prefix = "shortcuts/preset/" + preset
        def replay_ids():
            return {r["id"] for r in e.call("practice-history")}
        self.assertIn(prefix + "/names", replay_ids())
        def edit(titles):
            e.call("shortcut-preset-save", id=preset, title="Правка текста", items=[
                dict(id=ident, weight=1, customTitle=title, customCategory="Общие")
                for ident, title in zip(("edit-copy", "edit-paste"), titles)])
        edit(("Операция", "Операция"))
        self.assertFalse(self.presets()[preset]["canRecall"])
        self.assertNotIn(prefix + "/names", replay_ids())
        self.assertIn(prefix, replay_ids())
        e.close(); e = self.open_engine()
        self.assertNotIn(prefix + "/names", replay_ids())
        edit(("Копировать", "Вставить"))
        self.assertIn(prefix + "/names", replay_ids())
        self.assertIn(prefix, replay_ids())

    def test_terminal_category_preserved_in_builtin_preset(self):
        e = self.engine
        item = next(row for row in self.presets()["terminal"]["items"] if row["id"] == "terminal-open")
        self.assertEqual(item["category"], "Терминал")
        for names in (False, True):
            for seed in range(100):
                state = e.call("shortcut-start", preset="terminal", namesOnly=names, seed=seed)
                if state["skill"]["id"] == "terminal-open":
                    self.assertEqual(state["skill"]["category"], "Терминал")
                    break
            else:
                self.fail("terminal-open was not selected from the builtin terminal preset")

    def test_names_only_rejects_ambiguous_titles_but_keeps_normal_practice(self):
        e = self.engine
        preset = e.call("shortcut-preset-save", title="Одинаковые вопросы", frequencyLevels=3,
            items=[dict(id="recorded/a", weight=1, customTitle="Открыть окно", customCategory="Chrome"),
                   dict(id="recorded/b", weight=1, customTitle="Открыть окно", customCategory="Chrome")],
            recorded=[dict(id="recorded/a", keys="Ctrl+T"), dict(id="recorded/b", keys="Ctrl+N")])["selectedId"]
        self.assertFalse(self.presets()[preset]["canRecall"])
        with self.assertRaises(EngineError):
            e.call("shortcut-start", preset=preset, namesOnly=True)
        self.assertTrue(e.call("shortcut-start", preset=preset)["guide"])
        # Distinct categories may share the same generic icon. The client
        # visibly writes the category in its question header.
        ids = [row["id"] for row in self.presets()[preset]["items"]]
        e.call("shortcut-preset-save", id=preset, title="Разные группы", items=[
            dict(id=ident, weight=1, customTitle="Открыть окно", customCategory=category)
            for ident, category in zip(ids, ("Личные", "Редактор"))])
        self.assertTrue(self.presets()[preset]["canRecall"])
        state = e.call("shortcut-start", preset=preset, namesOnly=True, seed=13)
        self.assertIn(state["skill"]["category"], ("Личные", "Редактор"))

    def test_profile_with_retired_lcd_preference_keeps_other_settings(self):
        self.engine.close()
        self.profile.write_text("<StudioProfile><ShowKeys>false</ShowKeys>"
                                "<ShortcutLcdStyle>true</ShortcutLcdStyle></StudioProfile>")
        restored = self.open_engine()
        library = restored.call("library")
        self.assertFalse(library["showKeys"])
        self.assertNotIn("shortcutLcdStyle", library)
        self.assertTrue(restored.call("shortcut-start", preset="editing", level=0)["waitingForInput"])

    def test_repeated_resume_preserves_active_chord_but_real_pause_discards_it(self):
        engine = self.engine
        state = engine.call("shortcut-start", ids=["edit-copy"], physicalHands=True, limit=3)
        self.assertTrue(state["waitingForInput"])
        state = engine.call("shortcut-key", key="RCtrl", pressed=True)
        self.assertEqual(state["held"], ["RCtrl"])
        self.assertTrue(state["waitingForInput"])
        resumed = engine.call("shortcut-resume")
        self.assertEqual(resumed["held"], state["held"])
        self.assertEqual(resumed["stepToken"], state["stepToken"])
        engine.call("shortcut-key", key="C", pressed=True, text="c")
        engine.call("shortcut-key", key="C", pressed=False)
        state = engine.call("shortcut-key", key="RCtrl", pressed=False)
        self.assertEqual((state["solved"], state["feedback"]), (1, "good"))
        engine.call("shortcut-key", key="RCtrl", pressed=True)
        engine.call("practice-hold", scope="shortcuts")
        paused = engine.call("shortcut-state")
        self.assertTrue(paused["paused"])
        self.assertEqual(paused["held"], [])
        released = engine.call("shortcut-key", key="RCtrl", pressed=False)
        self.assertEqual((released["solved"], released["held"]), (1, []))
        resumed = engine.call("shortcut-resume")
        self.assertFalse(resumed["paused"])
        self.assertEqual((resumed["solved"], resumed["held"]), (1, []))

    def save(self, preset_id, title, items, *, frequencies=5):
        return self.engine.call("shortcut-preset-save", id=preset_id, title=title,
                                items=[dict(id=command, weight=weight) for command, weight in items],
                                **({"frequencyLevels": frequencies} if frequencies != 5 else {}))["selectedId"]

    def finish_set(self, preset, *, mistake=None, **options):
        engine = self.engine
        state = engine.call("shortcut-start", preset=preset, physicalHands=True, **options)
        self.assertEqual(state["preset"], preset)
        self.assertTrue(state["presetTitle"])
        self.assertEqual(state["tier"], 0)
        self.assertTrue(state["waitingForInput"])
        self.assertEqual(state["seconds"], 0)
        if mistake:
            engine.call("shortcut-key", key=mistake, pressed=True)
            state = engine.call("shortcut-key", key=mistake, pressed=False)
            self.assertEqual(state["feedback"], "error")
        seen = []
        while not state["finished"]:
            solved = state["solved"]
            seen.append(state["skill"]["id"])
            while state["solved"] == solved:
                if state["needsSystem"]:
                    waiting = state
                    self.assertEqual(waiting["inputMode"], "waiting")
                    state = engine.call("shortcut-input-mode", mode="exact", stepToken=state["stepToken"])
                keys = [key["key"] for key in state["guide"]["steps"][state["step"]]]
                for key in keys:
                    text = state["skill"]["character"] if key == keys[-1] else ""
                    state = engine.call("shortcut-key", key=key, pressed=True, text=text)
                for key in reversed(keys):
                    state = engine.call("shortcut-key", key=key, pressed=False)
                self.assertNotEqual(state["feedback"], "error", state)
        result = engine.call("shortcut-result")
        self.assertEqual(result["score"]["correct"], len(seen))
        self.assertEqual(result["solved"], result["limit"])
        self.assertEqual(result["preset"], preset)
        return seen

    def test_starters_cover_their_members_at_every_difficulty(self):
        cards = self.presets()
        self.assertEqual(list(cards), ["editing", "vscode", "browser", "desktop", "terminal", "taskbar", "navigation", "digits"])
        self.assertEqual([card["count"] for card in cards.values()], [4, 12, 9, 8, 8, 10, 8, 10])
        self.assertTrue(cards["desktop"]["needsSystem"])
        self.assertFalse(cards["browser"]["needsSystem"])
        for card in cards.values():
            with self.subTest(card=card["id"]):
                self.assertTrue(card["builtin"])
                self.assertFalse(card["modified"])
                seen = self.finish_set(card["id"], limit=3, level=0)
                self.assertEqual(set(seen), {item["id"] for item in card["items"]})

    def test_frequency_spreads_repeats_while_keeping_all_members(self):
        items = [("edit-copy", 5), ("edit-paste", 2), ("edit-undo", 1)]
        preset = self.save("", "Текст и буфер", items)
        sessions = []
        for seed in range(10):
            order = self.finish_set(preset, seed=seed, limit=30)
            counts = Counter(order)
            self.assertEqual(len(order), 30)
            self.assertGreater(counts["edit-copy"], counts["edit-paste"])
            self.assertGreater(counts["edit-paste"], counts["edit-undo"])
            self.assertGreater(counts["edit-undo"], 0)
            self.assertLess(order.index("edit-undo"), len(order) // 2)
            sessions.append(order)
        self.assertGreater(len({tuple(order) for order in sessions}), 1)
        self.assertEqual(self.finish_set(preset, limit=3).count("edit-copy"), 3)

    def test_repetition_targets_set_lesson_length_for_each_command(self):
        cards = self.presets()
        self.assertEqual(cards["editing"]["sessionLengths"], {"4": 16, "6": 24, "10": 40})
        self.assertEqual(cards["vscode"]["sessionLengths"]["6"], 72)
        self.assertEqual(cards["taskbar"]["sessionLengths"]["10"], 100)
        self.assertEqual(Counter(self.finish_set("editing")),
                         Counter({item["id"]: 6 for item in cards["editing"]["items"]}))
        preset = self.save("", "Жесты", [("key-j", 1), ("key-t", 3), ("key-space", 5)])
        self.assertEqual(self.presets()[preset]["sessionLengths"], {"4": 18, "6": 24, "10": 36})
        for repetitions in (4, 6, 10):
            with self.subTest(repetitions=repetitions):
                seen = self.finish_set(preset, repetitions=repetitions, limit=3, seed=17)
                self.assertEqual(Counter(seen), {"key-j": repetitions,
                    "key-t": repetitions + 2, "key-space": repetitions + 4})
                self.assertEqual(set(seen[:6]), {"key-j", "key-t", "key-space"})
        with self.assertRaises(EngineError):
            self.engine.call("shortcut-start", preset=preset, repetitions=2)

    def test_fixed_length_presets_run_configured_weighted_and_varied_actions(self):
        preset = self.save("", "Буфер", [("edit-copy", 3), ("edit-paste", 2), ("edit-undo", 1)], frequencies=3)
        self.assertTrue(all(card["fixedLength"] == 100 for card in self.presets().values()))
        sessions = [self.finish_set(preset, fixedLength=True, seed=seed, repetitions=2, limit=3) for seed in range(6)]
        for route in sessions:
            counts = Counter(route)
            self.assertEqual(len(route), 100)
            self.assertGreater(counts["edit-copy"], counts["edit-paste"])
            self.assertGreater(counts["edit-paste"], counts["edit-undo"])
            self.assertGreater(counts["edit-undo"], 0)
            self.assertTrue(all(left != right for left, right in zip(route, route[1:])))
        self.assertEqual(len({tuple(order) for order in sessions}), len(sessions))
        self.assertGreater(len({tuple(order[:6]) for order in sessions}), 3)

        started = [self.engine.call("shortcut-start", preset=preset, fixedLength=True)["skill"]["id"] for _ in range(8)]
        self.assertTrue(all(left != right for left, right in zip(started, started[1:])))

        preset = self.save(preset, "Одна клавиша", [("key-j", 1)], frequencies=3)
        self.assertEqual(self.finish_set(preset, fixedLength=True), ["key-j"] * 100)

    def test_global_length_validation_persistence_and_active_run_snapshot(self):
        start = self.engine.call("shortcut-presets")
        rules = self.engine.call("configure", layout="EN")["shortcutPresetRules"]
        self.assertEqual(rules["capacity"], 60)
        self.assertEqual(rules["frequencies"], ["Редко", "Часто", "Очень часто"])
        self.assertEqual(len(rules["frequencies"]), start["frequencyLevels"])
        self.assertEqual(rules["groupOrder"][:3], ["Редактирование", "VS Code", "Вкладки"])
        self.assertEqual([start[key] for key in ("sessionLength", "minimumLength", "maximumLength", "lengthStep",
                                                "defaultLength", "frequencyLevels")], [100, 50, 200, 10, 100, 3])
        before = self.profile.read_bytes()
        for length in (0, 49, 51, 65, 201, True, 130.4, "120"):
            with self.subTest(length=length), self.assertRaises(EngineError):
                self.engine.call("shortcut-preset-settings", sessionLength=length)
        self.assertEqual(self.profile.read_bytes(), before)
        self.engine.call("shortcut-preset-settings", sessionLength=50)
        running = self.engine.call("shortcut-start", preset="editing", fixedLength=True)
        self.assertEqual(running["limit"], 50)
        other = self.open_engine()
        saved = other.call("shortcut-preset-settings", sessionLength=200)
        self.assertEqual(saved["sessionLength"], 200)
        self.assertTrue(all(preset["fixedLength"] == 200 for preset in saved["presets"]))
        self.assertEqual(self.engine.call("shortcut-state")["limit"], 50)
        self.assertEqual(len(self.finish_set("editing", fixedLength=True)), 200)
        self.assertEqual(self.engine.call("shortcut-start", preset="editing", fixedLength=True, limit=50)["limit"], 50)
        self.assertEqual(self.engine.call("shortcut-start", ids=["key-j"], limit=10)["limit"], 10)
        self.engine.close()
        self.engine = self.open_engine()
        self.assertEqual(self.engine.call("shortcut-presets")["sessionLength"], 200)

    def test_new_frequency_levels_keep_legacy_weights_on_unchanged_edit(self):
        ids = ["edit-copy", "edit-paste", "edit-undo", "edit-cut", "key-j"]
        old = list(zip(ids, range(1, 6), strict=True))
        preset = self.save("", "Старый набор", old)
        normalized = [1, 2, 2, 3, 3]
        members = self.presets(self.open_engine())[preset]["items"]
        self.assertEqual([item["weight"] for item in members], normalized)
        self.assertEqual([item["legacyWeight"] for item in members], list(range(1, 6)))
        self.save(preset, "Новое имя", list(zip(ids, normalized, strict=True)), frequencies=3)
        kept = self.presets()[preset]["items"]
        self.assertEqual([item["legacyWeight"] for item in kept], list(range(1, 6)))
        before = self.profile.read_bytes()
        with self.assertRaises(EngineError):
            self.save(preset, "Неверная частота", [("edit-copy", 4)], frequencies=3)
        self.assertEqual(self.profile.read_bytes(), before)

    def test_fixed_length_runs_all_sixty_unique_gestures_once(self):
        gestures = [f"{modifier}+{key}" for modifier in ("Ctrl", "Alt", "Shift") for key in ascii_uppercase][:60]
        result = self.engine.call("shortcut-preset-save", title="Большой набор",
            recorded=[dict(id=f"recorded/{index}", keys=keys, title=f"Действие {index+1}", category="VS Code") for index, keys in enumerate(gestures)],
            items=[dict(id=f"recorded/{index}", weight=index % 5 + 1) for index in range(len(gestures))])
        preset = result["selectedId"]
        rows = self.presets()[preset]["items"]
        self.assertEqual(len(rows), 60)
        self.engine.call("shortcut-preset-settings", sessionLength=60)
        self.assertEqual(Counter(self.finish_set(preset, fixedLength=True)), Counter(row["id"] for row in rows))
        self.engine.call("shortcut-preset-settings", sessionLength=50)
        decks = [self.finish_set(preset, fixedLength=True, seed=seed) for seed in range(12)]
        self.assertTrue(all(len(deck) == len(set(deck)) == 50 for deck in decks))
        self.assertEqual({item for deck in decks for item in deck}, {row["id"] for row in rows})
        self.assertGreater(len({frozenset(deck) for deck in decks}), 1)

    def test_fixed_length_best_uses_finished_attempt_and_current_preset_members(self):
        preset = self.save("", "Одна клавиша", [("key-j", 1)])
        fixed = dict(fixedLength=True)
        self.engine.call("shortcut-start", preset=preset, **fixed)
        self.engine.call("shortcut-key", key="J", pressed=True)
        self.engine.call("shortcut-key", key="J", pressed=False)
        self.assertIsNone(self.presets()[preset]["record"])
        self.finish_set(preset, **fixed, mistake="K")
        result = self.engine.call("shortcut-result")
        expected = dict(accuracy=result["score"]["accuracy"], seconds=result["seconds"])
        self.assertAlmostEqual(expected["accuracy"], 99.0)
        self.assertEqual(self.presets(self.open_engine())[preset]["record"], expected)
        launch = next(activity["launch"] for activity in self.engine.call("practice-history")
                      if activity["launch"].get("preset") == preset)
        self.assertTrue(launch["fixedLength"])
        self.assertEqual(launch["limit"], 100)
        self.finish_set(preset, **fixed)
        best = self.presets()[preset]["record"]
        self.assertEqual(best["accuracy"], 100)
        self.finish_set(preset, **fixed, mistake="K")
        self.assertEqual(self.presets()[preset]["record"], best)
        self.save(preset, "Другой вес", [("key-j", 2)])
        self.assertIsNone(self.presets()[preset]["record"])
        self.save(preset, "Переименованный набор", [("key-j", 1)])
        self.assertEqual(self.presets()[preset]["record"], best)
        self.engine.call("shortcut-preset-settings", sessionLength=60)
        self.assertIsNone(self.presets()[preset]["record"])
        self.finish_set(preset, **fixed, mistake="K")
        legacy_record = self.presets()[preset]["record"]
        self.assertAlmostEqual(legacy_record["accuracy"], 98.4)
        self.assertEqual(self.presets(self.open_engine())[preset]["record"], legacy_record)
        self.engine.call("shortcut-preset-settings", sessionLength=100)
        self.assertEqual(self.presets()[preset]["record"], best)
        self.engine.call("configure", layout="RU")
        self.assertIsNone(self.presets()[preset]["record"])

    def test_recorded_gestures_use_existing_commands_and_commit_with_preset(self):
        operations = dict(title="Записано с клавиатуры",
            items=[dict(id="recorded/1", weight=3), dict(id="recorded/2", weight=1)],
            recorded=[dict(id="recorded/1", keys="control+c"),
                      dict(id="recorded/2", keys="LShift+F11", title="Новая команда"),
                      dict(id="recorded/unused", keys="LShift+F12")])
        before = self.profile.read_bytes()
        write_path = self.profile.with_name("progress.xml.writing")
        write_path.mkdir()
        with self.assertRaises(EngineError):
            self.engine.call("shortcut-preset-save", **operations)
        self.assertEqual(self.profile.read_bytes(), before)
        write_path.rmdir()
        duplicate = [dict(id="edit-copy", weight=1), *operations["items"]]
        with self.assertRaises(EngineError):
            self.engine.call("shortcut-preset-save", **(operations | dict(items=duplicate)))
        self.assertEqual(self.profile.read_bytes(), before)
        result = self.engine.call("shortcut-preset-save", **operations)
        preset = self.presets(self.open_engine())[result["selectedId"]]
        first, second = preset["items"]
        self.assertEqual((first["id"], first["keys"], first["weight"], first["legacyWeight"]), ("edit-copy", "Ctrl+C", 2, 3))
        self.assertTrue(second["id"].startswith("own/"))
        self.assertEqual((second["keys"], second["title"]), ("LShift+F11", "Новая команда"))
        self.assertNotIn("LShift+F12", self.profile.read_text())

    def test_preset_action_names_are_required_and_local_to_the_set(self):
        def inspect(keys, **context):
            return self.engine.call("shortcut-preset-inspect", keys=keys, **context)
        self.assertEqual(inspect("Ctrl+C"), {"id": "edit-copy", "keys": "Ctrl+C", "title": "Скопировать выделение"})
        self.assertEqual(inspect("RCtrl+C"), {"id": "", "keys": "RCtrl+C", "title": "Скопировать выделение"})
        self.assertEqual(inspect("LAlt+F9"), {"id": "", "keys": "LAlt+F9", "title": ""})
        self.assertEqual(inspect("RCtrl+T")["title"], "")
        self.assertEqual(inspect("RCtrl+L")["title"], "Выделить адрес страницы")
        self.assertEqual(inspect("RCtrl+L", title="vs code (мой набор)")["title"], "Выделить текущую строку")
        self.assertEqual(inspect("RCtrl+RShift+E", preset="vscode")["title"], "Показать проводник или переключить фокус")
        self.engine.call("configure", platform="windows")
        self.assertEqual(inspect("RCtrl+Q", preset="vscode")["title"], "Быстро открыть представление")
        self.engine.call("configure", platform="linux")
        self.assertEqual(inspect("RCtrl+Q", preset="vscode")["title"], "")

        def save(items, preset_id="", recorded=()):
            return self.engine.call("shortcut-preset-save", id=preset_id, title="Действия",
                                    items=items, recorded=list(recorded))["selectedId"]

        named = save([dict(id="edit-copy", weight=1, customTitle="Копировать из отчёта")])
        before = self.profile.read_bytes()
        with self.assertRaises(EngineError):
            save([dict(id="recorded/1", weight=1, customTitle=None)], recorded=[dict(id="recorded/1", keys="LAlt+F9")])
        self.assertEqual(self.profile.read_bytes(), before)
        # Simulate the XML written in 3.5.2 before mandatory action names.
        import xml.etree.ElementTree as ET
        tree = ET.parse(self.profile)
        root = tree.getroot()
        def child(parent, tag, value=None):
            result = ET.SubElement(parent, tag)
            result.text = value
            return result
        shortcuts = root.find("Shortcuts")
        if shortcuts is None: shortcuts = child(root, "Shortcuts")
        shortcut = child(shortcuts, "SavedShortcut")
        for key, value in (("Id", "own/legacy"), ("Title", "LAlt+F9"), ("Group", "Мои сочетания"), ("Gesture", "LAlt+F9")):
            child(shortcut, key, value)
        preset = child(root.find("ShortcutPresets"), "SavedShortcutPreset")
        unnamed = "preset/legacy"
        child(preset, "Id", unnamed); child(preset, "Title", "Старый набор")
        item = child(child(preset, "Items"), "ShortcutPresetItem")
        child(item, "Id", "own/legacy"); child(item, "Weight", "1")
        tree.write(self.profile, encoding="utf-8", xml_declaration=True)
        reopened = self.open_engine()
        self.assertEqual(self.presets(reopened)[named]["items"][0]["customTitle"], "Копировать из отчёта")
        self.assertEqual(reopened.call("shortcut-start", preset=named, fixedLength=True)["skill"]["title"], "Копировать из отчёта")
        library_copy = next(item["skill"] for item in reopened.call("library")["skills"] if item["skill"]["id"] == "edit-copy")
        self.assertEqual(library_copy["title"], "Скопировать выделение")
        self.assertTrue(self.presets(reopened)[named]["canRecall"])
        self.assertFalse(self.presets(reopened)[unnamed]["canRecall"])
        with self.assertRaises(EngineError):
            reopened.call("shortcut-start", preset=unnamed, namesOnly=True)
        self.assertIsNone(self.presets(reopened)[unnamed]["items"][0]["customTitle"])
        self.assertEqual(reopened.call("shortcut-start", preset=unnamed, fixedLength=True)["skill"]["keys"], "LAlt+F9")
        reopened.call("shortcut-preset-save", id=unnamed, title="Старый набор", items=[dict(id="own/legacy", weight=1,
            customTitle="Открыть архив", customCategory="Windows")])
        self.assertTrue(self.presets(reopened)[unnamed]["canRecall"])
        state = self.open_engine().call("shortcut-start", preset=unnamed, namesOnly=True)
        self.assertEqual((state["skill"]["title"], state["skill"]["category"], state["skill"]["keys"]), ("Открыть архив", "Windows", ""))

        self.save(named, "Старый клиент", [("edit-copy", 1)])
        self.assertEqual(self.presets()[named]["items"][0]["customTitle"], "Копировать из отчёта")
        save([dict(id="edit-copy", weight=1, customTitle=None)], preset_id=named)
        self.assertIsNone(self.presets()[named]["items"][0]["customTitle"])

    def test_all_builtin_presets_and_same_gesture_different_categories(self):
        e = self.engine
        for key, preset in self.presets().items():
            self.assertTrue(preset["canRecall"], key)
            state = e.call("shortcut-start", preset=key, namesOnly=True, seed=10)
            self.assertTrue(state["namesOnly"] and state["skill"]["title"])
            self.assertEqual(state["skill"]["keys"], "")
            self.assertIsNone(state["guide"])
        preset = e.call("shortcut-preset-save", title="Два приложения", frequencyLevels=3,
            items=[dict(id="recorded/a", weight=1, customTitle="Перейти к символу", customCategory="VS Code"),
                   dict(id="recorded/b", weight=1, customTitle="Открыть вкладку", customCategory="Chrome")],
            recorded=[dict(id="recorded/a", keys="Ctrl+T"), dict(id="recorded/b", keys="Ctrl+T")])["selectedId"]
        e.close(); e = self.open_engine()
        rows = self.presets(e)[preset]["items"]
        self.assertEqual(len({r["id"] for r in rows}), 2)
        self.assertEqual({(r["customTitle"], r["category"], r["keys"]) for r in rows},
                         {("Перейти к символу", "VS Code", "Ctrl+T"), ("Открыть вкладку", "Chrome", "Ctrl+T")})
        s = e.call("shortcut-start", preset=preset, namesOnly=True, fixedLength=True, seed=1, limit=50)
        seen = set()
        for _ in range(50):
            seen.add((s["skill"]["id"], s["skill"]["title"], s["skill"]["category"]))
            for k, pressed in (("RCtrl", True), ("T", True), ("T", False), ("RCtrl", False)):
                s = e.call("shortcut-key", key=k, pressed=pressed)
        self.assertEqual(s["solved"], 50)
        self.assertEqual(len(seen), 2)
        for bad in ("", "Ctrl+X", "А" * 81):
            with self.assertRaises(EngineError):
                e.call("shortcut-save", title=bad, group="Chrome", keys="Ctrl+X")

    def test_mistake_highlight_identifies_pressed_key_in_two_key_chord(self):
        self.engine.call("shortcut-start", ids=["edit-copy"], physicalHands=True, limit=3)
        key = self.engine.call
        key("shortcut-key", key="RCtrl", pressed=True)
        state = key("shortcut-key", key="X", pressed=True)
        self.assertEqual((state["highlightMistakeKey"], state["feedback"], state["solved"]), ("X", "error", 0))
        key("shortcut-key", key="X", pressed=False)
        state = key("shortcut-key", key="C", pressed=True)
        self.assertEqual((state["highlightMistakeKey"], state["feedback"], state["solved"]), (None, "good", 1))
        key("shortcut-key", key="C", pressed=False)
        key("shortcut-key", key="RCtrl", pressed=False)
        key("shortcut-key", key="RCtrl", pressed=True)
        state = key("shortcut-key", key="RCtrl", pressed=False)
        self.assertEqual((state["mistakeKey"], state["highlightMistakeKey"]), ("RCtrl", None))
        key("shortcut-key", key="LCtrl", pressed=True)
        state = key("shortcut-key", key="C", pressed=True)
        self.assertEqual((state["highlightMistakeKey"], state["solved"]), ("LCtrl", 1))

    def test_mistake_highlight_does_not_expose_longer_or_hidden_chords(self):
        for command, options in (("code-palette", {}), ("terminal-transfer", {}), ("edit-copy", dict(examMode=True))):
            with self.subTest(command=command, options=options):
                self.engine.call("shortcut-start", ids=[command], limit=3, **options)
                state = self.engine.call("shortcut-key", key="X", pressed=True)
                self.assertEqual((state["mistakeKey"], state["highlightMistakeKey"], state["solved"]), ("X", None, 0))

    def test_personal_and_edited_builtins_survive_restart(self):
        second = self.open_engine()
        own = self.save("", "Моя тренировка", [("edit-copy", 4), ("edit-paste", 1)])
        self.save("editing", "Буфер обмена", [])
        saved = self.presets(second)
        self.assertEqual(saved[own]["items"][0]["weight"], 3)
        self.assertEqual(saved["editing"]["title"], "Буфер обмена")
        self.assertEqual(saved["editing"]["count"], 0)
        self.assertTrue(saved["editing"]["modified"])
        with self.assertRaises(EngineError):
            second.call("shortcut-start", preset="editing")
        self.engine.close()
        self.engine = self.open_engine()
        self.assertEqual(self.presets(), saved)
        self.assertTrue(self.engine.call("library")["showKeys"])
        self.engine.call("shortcut-preset-reset", id="editing")
        self.engine.call("shortcut-preset-delete", id=own)
        restored = self.presets(second)
        self.assertFalse(restored["editing"]["modified"])
        self.assertEqual(restored["editing"]["count"], 4)
        self.assertNotIn(own, restored)

    def test_hidden_wrong_layout_and_deleted_commands(self):
        library = self.engine.call("shortcut-save", title="Тестовая команда", group="Личные", keys="Ctrl+Y")
        command = next(row["skill"]["id"] for row in library["skills"] if row["skill"]["id"].startswith("own/"))
        symbol = "symbol-EN-35"
        own = self.save("", "Команды разных раскладок", [(command, 1), (symbol, 4), ("edit-copy", 2)])
        self.engine.call("shortcut-hide", id="edit-copy", hide=True)
        self.engine.call("configure", layout="RU")
        saved = self.presets()[own]
        self.assertEqual([(item["id"], item["available"]) for item in saved["items"]],
                         [(command, True), (symbol, False), ("edit-copy", False)])
        self.assertEqual(saved["sessionLengths"]["6"], 6)
        self.assertEqual(set(self.finish_set(own, limit=3)), {command})
        self.save(own, "Переносимые команды", [(command, 5), (symbol, 4), ("edit-copy", 2)])
        self.engine.call("shortcut-delete", id=command)
        self.engine.call("shortcut-hide", id="edit-copy", hide=False)
        self.engine.call("configure", layout="EN")
        saved = self.presets()[own]
        self.assertEqual([item["id"] for item in saved["items"]], [symbol, "edit-copy"])
        self.assertEqual(saved["count"], 2)

    def test_invalid_or_failed_saves_leave_last_good_version(self):
        saved = self.presets()
        for items in [[("edit-copy", 0)], [("edit-copy", 6)], [("missing", 1)], [("edit-copy", 1), ("edit-copy", 2)]]:
            with self.subTest(items=items), self.assertRaises(EngineError):
                self.save("editing", "Изменённый набор", items)
        self.assertEqual(self.presets(), saved)
        write_path = self.profile.with_name("progress.xml.writing")
        write_path.mkdir()
        with self.assertRaises(EngineError):
            self.save("editing", "Изменённый набор", [("edit-copy", 3)])
        self.assertEqual(self.presets(), saved)
        write_path.rmdir()
        self.save("editing", "Изменённый набор", [("edit-copy", 3)])
        self.assertTrue(self.presets()["editing"]["modified"])

    def test_edits_apply_to_next_series_and_pause_keeps_the_current_action(self):
        preset = self.save("", "Первый набор", [("edit-copy", 1), ("edit-paste", 1)])
        second = self.open_engine()
        state = self.engine.call("shortcut-start", preset=preset, limit=10)
        self.assertIn(state["skill"]["id"], ("edit-copy", "edit-paste"))
        paused = self.engine.call("shortcut-pause")
        self.assertTrue(paused["paused"])
        self.assertEqual(paused["stepToken"], state["stepToken"])
        second.call("shortcut-preset-save", id=preset, title="Новый набор", items=[{"id": "edit-undo", "weight": 1}])
        resumed = self.engine.call("shortcut-resume")
        self.assertEqual(resumed["presetTitle"], "Первый набор")
        self.assertEqual(resumed["skill"], state["skill"])
        self.assertEqual(resumed["solved"], 0)
        self.assertFalse(resumed["paused"])
        self.assertEqual(set(self.finish_set(preset, limit=3)), {"edit-undo"})
