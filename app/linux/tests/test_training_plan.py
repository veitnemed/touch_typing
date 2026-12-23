"""Round-trip a legacy profile through the production plan commands."""
from tempfile import TemporaryDirectory
import os
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


class PlanTest(unittest.TestCase):
    def test_half_minute_keeps_all_legacy_timer_indices(self):
        with TemporaryDirectory() as root, patch.dict(os.environ, NABIRASHKA_DEV_PROFILE=root):
            e = Engine(False)
            try:
                e.call("configure", platform="linux", layout="EN")
                for timer, seconds in enumerate((0, 60, 180, 300, 600, 30)):
                    e.call("mode-options", scope="typing", mode="WordsEN", timer=timer)
                    pins = e.call("training-plan", action="pin", kind="typing", mode="WordsEN",
                                  layout="EN", title="Слова")["pins"]
                    self.assertEqual(pins[-1]["seconds"], seconds)
                    self.assertEqual(len(pins), timer + 1)
                for seconds in (30, 60):
                    texts = set()
                    for _ in range(3):
                        state = e.call("typing-start", mode="WordsEN", layout="EN", seconds=seconds)
                        self.assertEqual(state["timeLimit"], seconds)
                        self.assertTrue(state["waitingForInput"])
                        texts.add(state["after"])
                    self.assertEqual(len(texts), 3)
            finally:
                e.close()

    def test_only_effective_launch_choices_distinguish_pins(self):
        with TemporaryDirectory() as root, patch.dict(os.environ, NABIRASHKA_DEV_PROFILE=root):
            e = Engine(False)
            try:
                e.call("configure", platform="linux", layout="RU")
                def pin(mode, layout, exam=False):
                    return e.call("training-plan", action="pin", kind="typing", mode=mode,
                                  title=mode, layout=layout, exam=exam)["pins"]
                for mode in ("Project","GitBasics","GitAdvanced","CodeAssist","CodeMixed"):
                    with self.subTest(mode=mode):
                        first = pin(mode, "EN")
                        self.assertEqual(pin(mode, "RU"), first)
                en = pin("Bilingual", "EN")
                self.assertEqual(len(pin("Bilingual", "RU")), len(en) + 1)
                e.call("mode-options", scope="typing", mode="Project", length=5, timer=5)
                state = e.call("typing-start", mode="Project", infinite=True, cycles=0, examMode=True, seconds=30)
                self.assertEqual(state["cycles"], 1)
                pins = pin("Project", "EN", exam=True)
                self.assertEqual((pins[-1]["volume"], pins[-1]["seconds"]), (0, 30))
                e.call("mode-options", scope="typing", mode="Project", length=0)
                self.assertEqual(pin("Project", "EN", exam=True), pins)
            finally:
                e.close()

    def test_names_are_typing_only(self):
        with TemporaryDirectory() as root, patch.dict(os.environ, NABIRASHKA_DEV_PROFILE=root):
            e = Engine(False)
            try:
                e.call("configure", platform="linux", layout="RU")
                for mode in ("GitBasics", "GitAdvanced", "preset:vscode", "command:edit-copy"):
                    state = e.call("typing-start", mode="names:" + mode, layout="EN", level=0)
                    self.assertEqual(state["mode"], "names:" + mode)
                    self.assertTrue(state["after"])
                    self.assertNotIn("Ctrl+", state["after"])
                    if mode.startswith("Git"):
                        self.assertTrue(state["after"].startswith("git "))
                    if mode == "command:edit-copy":
                        self.assertIn("Скопировать выделение", state["after"])
            finally:
                e.close()

    def test_upgrade_and_restart(self):
        for platform in ("linux", "windows"):
            with self.subTest(platform=platform), TemporaryDirectory() as root, patch.dict(
                    os.environ, NABIRASHKA_DEV_PROFILE=root):
                current = os.environ["TOUCH_TYPING_ENGINE"]
                with patch.dict(os.environ, TOUCH_TYPING_ENGINE=os.getenv("PRE_PLAN_ENGINE", current)):
                    old = Engine(False)
                    try:
                        old.call("configure", platform=platform, layout="RU")
                        old.call("mode-options", scope="typing", mode="Project", level=2, length=3, timer=1)
                        old.call("settings", typingPracticeLayout="EN")
                    finally:
                        old.close()

                def plan(action="", **options):
                    return engine.call("training-plan", action=action, **options)["pins"]

                engine = Engine(False)
                try:
                    lib = engine.call("configure", platform=platform, layout="RU")
                    self.assertEqual(lib["typingPracticeLayout"], "EN")
                    self.assertEqual(plan(), [])
                    args = dict(kind="typing", mode="Project", title="Код", layout="EN", trueType=True)
                    entry, = plan("pin", **args)
                    self.assertEqual((entry["level"], entry["volume"], entry["seconds"]), (2, 3, 60))
                    self.assertEqual(plan("pin", **args), [entry])
                    args["trueType"] = False
                    self.assertEqual(plan("pin", **args), [entry])
                    self.assertFalse(entry["trueType"])
                    engine.call("mode-options", scope="typing", mode="Project", level=0)
                    shortcut = plan("pin", kind="command", mode="edit-copy", title="Копировать",
                                    level=2, count=20)[-1]
                    chosen = engine.call("shortcut-presets")["presets"][0]
                    preset = plan("pin", kind="preset", mode=chosen["id"], title=chosen["title"])[-1]
                    self.assertEqual(preset["volume"], chosen["fixedLength"])
                    self.assertEqual(plan("up", key=entry["key"])[0], entry)
                    self.assertEqual(plan("down", key=preset["key"])[-1], preset)
                    plan("up", key=preset["key"])
                    data = plan("down", key=entry["key"])
                    self.assertEqual(data, [preset, entry, shortcut])
                    with self.assertRaises(EngineError):
                        plan("pin", kind="command", mode="edit-copy", title="Копировать", count=-1)
                finally:
                    engine.close()
                engine = Engine(False)
                try:
                    engine.call("configure", platform=platform, layout="RU")
                    self.assertEqual(plan(), data)
                    for pin in data:
                        plan("remove", key=pin["key"])
                        plan("remove", key=pin["key"])
                    self.assertEqual(plan(), [])
                    self.assertEqual(engine.call("mode-options", scope="typing", mode="Project")["level"], 0)
                finally:
                    engine.close()
