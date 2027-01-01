"""Combined navigation and compatibility with saved Shift-only practice."""
from contextlib import closing
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET

from platform_linux import Engine
from test_registered_keyboard import transitions


MODE = "NavigationSelection"


class SelectionPractice(unittest.TestCase):
    def setUp(self):
        root = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root))
        self.xml = Path(root) / "TouchTypingStudio-QA" / "progress.xml"
        self.open()

    def open(self, platform="linux", legacy=False):
        self.engine = self.enterContext(closing(Engine(verify=True)))
        self.engine.call("configure", platform=platform, layout="EN", freshAttempts=not legacy)

    def start(self, layout="EN", seed=13, **options):
        return self.engine.call("typing-start", mode=MODE, layout=layout, seed=seed, **options)

    def key(self, key, pressed):
        return self.engine.call("typing-physical", key=key, layout="EN", pressed=pressed)

    def stroke(self, label, right=False):
        return transitions("typing-physical", label, self.engine.call, right=right)

    def test_all_stages_both_languages_and_transfer(self):
        for lang, level in (("EN", 0), ("RU", 2)):
            with self.subTest(lang=lang):
                state = self.start(lang, level=level, trueType=True, examMode=True, physicalHands=True)
                self.assertFalse(state["examMode"])
                stages, actions, documents = set(), set(), set()
                for i in range(state["progressTotal"]):
                    frame = state["navigation"]
                    stage = frame["stage"]
                    stages.add(stage)
                    self.assertEqual(state["expectedKind"], "command")
                    self.assertEqual(state["wantedLayout"], lang)
                    self.assertTrue(state["expected"].startswith("Shift+"))
                    action = state["expected"].split("+")[1]
                    actions.add(action)
                    row, col = frame["row"], frame["column"]
                    anchor = frame["anchorRow"], frame["anchorColumn"]
                    target = frame["targetRow"], frame["targetColumn"]
                    self.assertNotEqual(anchor, target)
                    self.assertEqual(frame["sceneStart"], anchor == (row, col))
                    if stage >= 5:
                        self.assertFalse(state["expectedKeys"])
                        self.assertFalse(state["expectedDisplay"])
                    else:
                        self.assertIn(action, state["expectedKeys"])
                    lines = frame["lines"]
                    documents.add(tuple(lines))
                    if action in ("Up", "Down"):
                        row += 1 if action == "Down" else -1
                        col = min(col, len(lines[row]))
                    else:
                        col = {"Left": col - 1, "Right": col + 1,
                               "Home": 0, "End": len(lines[row])}[action]
                    self.assertTrue(0 <= row < len(lines) and 0 <= col <= len(lines[row]))
                    state = self.stroke(state["expected"], right=i % 2 == 0)
                    self.assertEqual((state["progressDone"], state["errors"]), (i + 1, 0))
                    after = state["navigation"]
                    if after and not after["sceneStart"]:
                        self.assertEqual((after["row"], after["column"]), (row, col))
                        self.assertEqual((after["anchorRow"], after["anchorColumn"]), anchor)
                        self.assertEqual(after["lines"], lines)
                        if target != (row, col):
                            self.assertEqual((after["targetRow"], after["targetColumn"]), target)
                    else:
                        self.assertEqual((row, col), target)
                self.assertEqual(actions, {"Left", "Right", "Home", "End", "Up", "Down"})
                self.assertEqual(stages, set(range(1, 7)))
                self.assertGreaterEqual(len(documents), 16)
                self.assertTrue(state["finished"])
                self.assertEqual(state["navigationStats"]["accuracy"], 100)

    def test_held_shift_wrong_direction_extra_modifiers_and_repeated_keydown(self):
        self.open("windows")
        start = self.start("RU", physicalHands=True)
        self.assertEqual(start["expected"], "Shift+Right")
        invalid = self.stroke("Right")
        self.assertTrue(invalid["waitingForInput"])
        self.assertFalse(invalid["correct"])
        self.assertEqual(invalid["errors"], 0)
        self.assertTrue(invalid["navigationStats"]["lastMixup"])
        self.key("RShift", True)
        for _ in range(3):
            self.key("Right", True)
        self.assertEqual(self.key("Right", False)["progressDone"], 1)
        self.key("Right", True)
        self.key("Right", False)
        frame = self.key("RShift", False)["navigation"]
        self.assertEqual(frame["column"], frame["anchorColumn"] + 2)
        for index, wrong in enumerate(("Right", "Ctrl+Shift+Right", "Shift+Left")):
            state = self.stroke(wrong)
            self.assertEqual(state["navigation"], frame)
            self.assertEqual((state["progressDone"], state["errors"]), (2, index + 1))
        self.assertEqual(state["navigationStats"]["mixups"], 1)
        self.assertEqual(self.engine.call("typing-key", text="x")["progressDone"], 2)
        self.assertEqual(self.stroke("Shift+Right")["progressDone"], 3)

    def test_restore_mid_range_and_independent_history(self):
        # Older clients write a mixed draft on suspend. Modern sessions keep it on pause.
        self.open(legacy=True)
        self.start("RU", cycles=5)
        self.stroke("Shift+Right")
        state = self.stroke("Right")
        self.engine.call("typing-suspend")
        self.engine.close()
        self.open(legacy=True)
        resumed = self.engine.call("typing-continue", id=state["id"], layout="RU")
        for field in ("navigation", "progressDone", "progressTotal", "navigationStats", "errors", "correct"):
            self.assertEqual(resumed[field], state[field], field)
        self.stroke("Shift+Right")
        self.engine.call("typing-stop")
        result = self.engine.call("typing-result")["state"]
        stats = result["navigationStats"]
        self.assertAlmostEqual(stats["accuracy"], 200/3)
        self.assertEqual(stats, self.engine.call("typing-history-result", sourceId=result["attemptId"])["state"]["navigationStats"])
        other = self.engine.call("typing-start", mode="NavigationFlow", layout="RU")
        self.assertEqual(other["navigationStats"]["trend"], [])
        self.engine.call("typing-discard")
        self.assertEqual(self.start()["navigationStats"]["trend"], [])
        self.engine.call("typing-discard")
        self.assertEqual(self.start("RU")["navigationStats"]["trend"], [stats["accuracy"]])

    def test_reject_corrupt_anchor_or_gesture_in_checkpoint(self):
        self.open(legacy=True)
        self.start()
        self.stroke("Shift+Right")
        self.engine.call("typing-suspend")
        self.engine.close()
        profile = ET.parse(self.xml)
        node = profile.find("ClassicTypingDraft")
        old = node.text
        for problem in ("row", "count", "gesture"):
            draft = json.loads(old)
            unit = draft["units"][0]
            if problem == "row":
                unit["selection"]["row"] = -1
            elif problem == "count":
                unit["selection"]["legs"][0]["count"] = 100000
            else:
                unit["value"] = "Right"
            node.text = json.dumps(draft, ensure_ascii=False)
            profile.write(self.xml, encoding="utf-8")
            self.open(legacy=True)
            self.assertFalse(self.engine.call("library")["typing"]["draft"])
            self.engine.close()

    def test_infinite_replay_new_data_and_late_errors(self):
        state = self.start(infinite=True)
        self.assertIsNone(state["progressTotal"])
        starts = []
        missed = False
        for _ in range(550):
            if state["navigation"]["sceneStart"]:
                starts.append(state["navigation"])
            if state["navigation"]["stage"] == 6 and not missed:
                for _ in range(3):
                    bad = self.stroke("Shift+Delete")
                    self.assertEqual(bad["errors"], 1)
                    self.assertEqual(bad["navigation"], state["navigation"])
                missed = True
            state = self.stroke(state["expected"])
            if state["cycle"] == 2:
                break
        self.assertTrue(missed)
        self.assertEqual(state["cycle"], 2)
        self.assertNotEqual(starts[0], state["navigation"])
        self.assertFalse(state["finished"])

    def test_flow_ctrl_layer_requires_shift_only_for_selection_and_restores_replacement(self):
        self.open(legacy=True)
        keys = dict(Left="J", Down="K", Up="I", Right="L", Home="U", End="O")
        for layout in ("RU", "EN"):
            state = self.engine.call("typing-start", mode="NavigationFlow", layout=layout, level=1,
                                     cycles=5, seed=343, physicalHands=True)
            for _ in range(30):
                if state["expected"].startswith("Shift+"):
                    break
                state = self.stroke("Ctrl+" + keys[state["expected"]])
            self.assertTrue(state["expected"].startswith("Shift+"))
            target = state["navigation"]
            letter = keys[state["expected"].split("+")[1]]
            for wrong in ("Ctrl+" + letter, "Alt+Shift+" + letter, "Ctrl+Alt+Shift+" + letter):
                bad = self.stroke(wrong)
                self.assertEqual(bad["navigation"], target)
            self.key("RCtrl", True)
            self.key("RShift", True)
            while state["expected"].startswith("Shift+"):
                frame = state["navigation"]
                for key in ("anchorRow", "anchorColumn", "targetRow", "targetColumn"):
                    self.assertEqual(frame[key], target[key])
                self.key(letter, True)
                repeated = self.key(letter, True)
                self.assertEqual(repeated["progressDone"], state["progressDone"] + 1)
                state = self.key(letter, False)
            self.assertTrue(state["navigation"]["replacing"])
            self.assertEqual(self.engine.call("typing-key", text=state["expected"], layout=layout)["progressDone"],
                             state["progressDone"])
            self.key("RCtrl", False)
            self.key("RShift", False)
            self.engine.call("typing-suspend")
            self.engine.close()
            self.open(legacy=True)
            resumed = self.engine.call("typing-continue", id=state["id"], layout=layout)
            self.assertEqual(resumed["navigation"], state["navigation"])
            typo = self.engine.call("typing-key", text="~", layout=layout)
            self.assertEqual(typo["navigation"], state["navigation"])
            for char in state["navigation"]["fragment"]:
                state = self.engine.call("typing-key", text=char, layout=layout)
            self.assertEqual(state["expected"], "End")
            self.assertEqual(self.stroke("Ctrl+Shift+O")["progressDone"], state["progressDone"])
            self.assertEqual(self.stroke("Ctrl+O")["progressDone"], state["progressDone"] + 1)
