"""Exercise the shared history contract using only normal practice requests."""
from contextlib import closing
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine
from test_project_file_practice import chord


class PracticeHistory(unittest.TestCase):
    def setUp(self):
        self.directory = self.enterContext(tempfile.TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=self.directory))

    def open(self, platform="linux"):
        engine = self.enterContext(closing(Engine(verify=True)))
        engine.call("configure", platform=platform, layout="EN", freshAttempts=True)
        return engine

    def test_only_completed_current_material_appears_and_replays_at_zero(self):
        engine = self.open()
        self.assertEqual(engine.call("practice-history"), [])
        library = engine.call("typing-save-set", title="Личный текст", content="a" * 400)
        mode = library["typing"]["sets"][-1]["id"]
        state = engine.call("typing-start", mode=mode, layout="EN", level=2, cycles=2, seconds=180)
        engine.call("typing-key", text="a", layout="EN")
        engine.call("typing-stop")
        self.assertEqual(engine.call("practice-history"), [])
        state = engine.call("typing-start", mode=mode, layout="EN", level=2, cycles=2, seconds=180)
        while not state["finished"]:
            state = engine.call("typing-key", text="a", layout="EN")
        reopened = self.open(platform="windows")
        row, = reopened.call("practice-history")
        self.assertEqual((row["kind"], row["title"], row["launch"]["mode"]), ("typing", "Личный текст", mode))
        self.assertEqual((row["launch"]["level"], row["launch"]["cycles"], row["launch"]["seconds"]), (2, 2, 180))
        fresh = reopened.call("typing-start", **row["launch"])
        self.assertEqual((fresh["progressDone"], fresh["errors"], fresh["seconds"]), (0, 0, 0))
        reopened.call("typing-save-set", id=mode[4:], title="Обновлённый текст", content="b" * 400)
        self.assertEqual(reopened.call("practice-history"), [])
        reopened.call("typing-delete-set", id=mode[4:])
        self.assertEqual(reopened.call("practice-history"), [])

    def test_a_completed_preset_repeats_the_set_and_an_abandoned_series_is_hidden(self):
        engine = self.open()
        def finish_step(state):
            for keys in state["guide"]["steps"]:
                physical = [key["key"] for key in keys]
                for key in physical:
                    state = engine.call("shortcut-key", key=key, pressed=True)
                for key in reversed(physical):
                    state = engine.call("shortcut-key", key=key, pressed=False)
            return state

        state = engine.call("shortcut-start", ids=["edit-cut", "edit-copy"], limit=8)
        self.assertEqual(finish_step(state)["solved"], 1)
        self.assertEqual(engine.call("practice-history"), [])
        profile = engine.call("shortcut-preset-save", id="", title="Буфер", items=[{"id": "edit-copy", "weight": 1}])
        preset = profile["selectedId"]
        state = engine.call("shortcut-start", preset=preset, repetitions=4)
        while not state["finished"]:
            state = finish_step(state)
        self.assertEqual(state["solved"], 4)
        row, = self.open().call("practice-history")
        self.assertEqual((row["kind"], row["title"], row["launch"]["preset"], row["launch"]["repetitions"]),
                         ("shortcuts", "Буфер", preset, 4))
        fresh = engine.call("shortcut-start", **row["launch"])
        self.assertEqual((fresh["solved"], fresh["limit"], fresh["seconds"]), (0, 4, 0))
        engine.call("shortcut-preset-delete", id=preset)
        self.assertEqual(engine.call("practice-history"), [])

    def test_live_replays_the_actual_mission_at_the_first_action(self):
        engine = self.open()
        options = dict(app="code", mode="sandbox", level=0, guidance="guided", seconds=0, seed=0,
                       desktopProfile="ubuntu", mission="code-guide", routeKind="mission")
        initial = engine.call("lab-start", **options, actionLimit=0)
        engine.call("lab-resume")
        self.assertEqual(chord(engine, initial["task"]["keys"])["solved"], 1)
        engine.call("lab-leave")
        self.assertEqual(engine.call("practice-history"), [])
        initial = engine.call("lab-start", **options, actionLimit=1)
        engine.call("lab-resume")
        self.assertTrue(chord(engine, initial["task"]["keys"])["finished"])
        row, = self.open().call("practice-history")
        self.assertEqual((row["kind"], row["launch"]["routeKind"], row["launch"]["mission"], row["launch"]["actionLimit"]),
                         ("live", "mission", "code-guide", 1))
        state = engine.call("lab-start", **row["launch"], seed=0)
        self.assertEqual((state["solved"], state["waitingForInput"], state["task"]["id"]),
                         (0, True, initial["task"]["id"]))

    def test_legacy_evidence_is_read_only_and_ignores_missing_descriptors(self):
        profile = Path(self.directory) / "TouchTypingStudio-QA" / "progress.xml"
        profile.parent.mkdir()
        profile.write_text("""<StudioProfile>
            <Journey><Goal>developer</Goal><Layout>EN</Layout></Journey>
            <Results>
              <TypingResult><Task>English</Task><Activity>LinuxTyping</Activity><Date>2026-10-10T12:00:00Z</Date><Count>350</Count></TypingResult>
              <TypingResult><Task>set:missing</Task><Activity>LinuxTyping</Activity><Date>2026-10-10T13:00:00Z</Date><Count>350</Count></TypingResult>
              <TypingResult><Task>Russian</Task><Activity>LinuxTyping</Activity><Completed>false</Completed>
                <Date>2026-10-10T13:00:00Z</Date><Count>42</Count></TypingResult>
              <TypingResult><Task>continuous-English</Task><Activity>ContinuousEnglish</Activity>
                <Date>2026-10-10T12:00:00Z</Date><Count>350</Count></TypingResult>
              <TypingResult><Task>continuous-Python</Task><Activity>ContinuousPython</Activity>
                <Date>2026-10-10T10:00:00Z</Date><Count>132</Count></TypingResult>
            </Results>
            <ShortcutHistory>
              <ShortcutAttempt><Skill>edit-copy</Skill><Date>2026-10-10T11:00:00Z</Date><Correct>true</Correct></ShortcutAttempt>
              <ShortcutAttempt><Skill>no-such-command</Skill><Date>2026-10-10T14:00:00Z</Date><Correct>true</Correct></ShortcutAttempt>
            </ShortcutHistory>
          </StudioProfile>""", encoding="utf-8")
        before = profile.read_bytes()
        engine = self.open()
        typed, shortcut, python = engine.call("practice-history")
        self.assertEqual((typed["launch"]["mode"], shortcut["launch"]["ids"]), ("English", ["edit-copy"]))
        self.assertEqual((python["launch"]["mode"], python["launch"]["infinite"]), ("Project", True))
        self.assertEqual(profile.read_bytes(), before)
