"""Check shared shortcut presets through the teaching engine protocol."""
from collections import Counter
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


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
        self.assertFalse(state["waitingForInput"])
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

    def save(self, preset_id, title, items):
        return self.engine.call("shortcut-preset-save", id=preset_id, title=title,
                                items=[dict(id=command, weight=weight) for command, weight in items])["selectedId"]

    def finish_set(self, preset, **options):
        engine = self.engine
        state = engine.call("shortcut-start", preset=preset, physicalHands=True, **options)
        self.assertEqual(state["preset"], preset)
        self.assertTrue(state["presetTitle"])
        self.assertEqual(state["tier"], 0)
        self.assertTrue(state["waitingForInput"])
        self.assertEqual(state["seconds"], 0)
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

    def test_personal_and_edited_builtins_survive_restart(self):
        second = self.open_engine()
        own = self.save("", "Моя тренировка", [("edit-copy", 4), ("edit-paste", 1)])
        self.save("editing", "Буфер обмена", [])
        saved = self.presets(second)
        self.assertEqual(saved[own]["items"][0]["weight"], 4)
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
