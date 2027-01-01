"""Round-trip a legacy profile through the production plan commands."""
from tempfile import TemporaryDirectory
import os
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


class PlanTest(unittest.TestCase):
    def test_navigation_flow_migrates_old_pins_without_losing_layout_or_length(self):
        with TemporaryDirectory() as root, patch.dict(os.environ, NABIRASHKA_DEV_PROFILE=root):
            e = Engine(False)
            try:
                e.call("configure", platform="windows", layout="RU")
                for mode in ("ShortsNavigation", "NavigationSelection", "NavigationFlow"):
                    e.call("mode-options", scope="typing", mode=mode, level=2, length=3, timer=1)
                    for layout in ("EN", "RU"):
                        pins = e.call("training-plan", action="pin", kind="typing", mode=mode,
                                      layout=layout, title="Навигация в тексте", exam=True, trueType=True)["pins"]
                self.assertEqual([p["layout"] for p in pins], ["EN", "RU"])
                for pin in pins:
                    self.assertEqual((pin["mode"], pin["title"], pin["level"], pin["volume"], pin["seconds"]),
                                     ("NavigationFlow", "Навигация в тексте", 2, 3, 60))
                    self.assertFalse(pin["exam"] or pin["trueType"])
            finally:
                e.close()
            e = Engine(False)
            try:
                self.assertEqual(e.call("training-plan")["pins"], pins)
                self.assertEqual(e.call("training-plan", action="remove", key=pins[0]["key"])["pins"], pins[1:])
            finally:
                e.close()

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

    def test_names_use_shortcut_rules(self):
        for platform in ("linux", "windows"):
            with self.subTest(platform=platform), TemporaryDirectory() as root, patch.dict(os.environ, NABIRASHKA_DEV_PROFILE=root):
                e = Engine(False)
                try:
                    e.call("configure", platform=platform, layout="EN")
                    for mode in ("GitBasics", "GitAdvanced", "preset:vscode", "command:edit-copy"):
                        with self.assertRaises(EngineError):
                            e.call("typing-start", mode="names:" + mode, layout="EN")
                    def hidden(s):
                        self.assertTrue(s["namesOnly"] and s["skill"]["title"])
                        for field in ("guide", "inputKeys", "targetKeys", "substituteKeys", "highlightMistakeKey", "status", "examHint"):
                            self.assertFalse(s[field], field)
                        for field in ("keys", "note", "fingers", "character"):
                            self.assertFalse(s["skill"][field])
                        return s
                    def chord(*keys):
                        for down in (True, False):
                            for key in keys if down else reversed(keys):
                                s = hidden(e.call("shortcut-key", key=key, pressed=down))
                        return s
                    for ctrl in ("LCtrl", "RCtrl"):
                        s = hidden(e.call("shortcut-start", ids=["edit-undo"], namesOnly=True, limit=10))
                        self.assertIn("Отменить", s["skill"]["title"])
                        for i in range(4):
                            s = chord(ctrl, "J")
                            self.assertEqual(s["solved"], 0)
                            self.assertEqual(s["recallHint"], "Ctrl+Z" if i >= 2 else "")
                            if i == 2:
                                e.call("shortcut-pause")
                                self.assertEqual(e.call("shortcut-resume")["recallHint"], "Ctrl+Z")
                        s = chord(ctrl, "Z")
                        self.assertEqual(s["solved"], 1)
                        self.assertFalse(s["recallHint"])
                        self.assertEqual(s["score"]["correct"], 1)
                        self.assertEqual(s["score"]["count"], 5)
                    s = hidden(e.call("shortcut-start", ids=["code-open-folder"], namesOnly=True, limit=10))
                    for _ in range(4):
                        s = chord("LCtrl")
                        self.assertFalse(s["recallHint"])
                    baseline = s["score"]["count"]
                    for down in (True, True, True, True, False):
                        s = hidden(e.call("shortcut-key", key="X", pressed=down))
                        self.assertFalse(s["recallHint"])
                    self.assertEqual(s["score"]["count"], baseline + 1)
                    self.assertFalse(chord("RCtrl", "X")["recallHint"])
                    s = chord("LCtrl", "K")
                    self.assertEqual(s["step"], 1)
                    self.assertFalse(s["recallHint"])
                    for down in (True, True, True, False):
                        s = e.call("shortcut-key", key="X", pressed=down)
                        self.assertEqual(s["recallHint"], "Ctrl+K → Ctrl+O")
                        self.assertEqual(s["solved"], 0)
                    self.assertEqual(chord("RCtrl", "O")["solved"], 1)
                    s = hidden(e.call("shortcut-start", preset="vscode", namesOnly=True, fixedLength=True))
                    self.assertEqual(s["preset"], "vscode")
                    normal = e.call("shortcut-start", ids=["edit-undo"], limit=10)
                    self.assertTrue(normal["guide"] and normal["targetKeys"])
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
