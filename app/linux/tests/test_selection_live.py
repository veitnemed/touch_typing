"""Drive the same public commands as the two clients, deriving answers from the prompts."""
import ast
from contextlib import closing
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


def gesture(task):
    for fragment, keys in (
        ("Выделите", ("LCtrl", "L")), ("Скопируйте", ("RCtrl", "C")),
        ("Вставьте", ("RCtrl", "V")), ("влево", ("LShift", "Left")),
        ("вправо", ("RShift", "Right")), ("вверх", ("LShift", "Up")),
        ("вниз", ("RShift", "Down")), ("слева", ("LCtrl", "PageUp")),
        ("справа", ("LCtrl", "PageDown")), ("предыдущей активной", ("RCtrl", "Tab"))
    ):
        if fragment in task:
            return keys
    raise AssertionError(task)


class SelectionTests(unittest.TestCase):
    def setUp(self):
        self.data = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=str(self.data),
                                     NABIRASHKA_DEV_PROFILE=str(self.data), TOUCH_TYPING_QA_LEGACY_LIVE="0"))
        self.engine = self.open()
        self.path = self.data / "TouchTypingStudio-QA" / "progress.xml"

    def open(self, verify=True):
        return self.enterContext(closing(Engine(verify=verify)))

    def start(self, seed=13):
        return self.engine.call("selection-start", seed=seed, verifyClock=True)

    def advance(self, milliseconds):
        return self.engine.call("selection-test-clock", milliseconds=milliseconds)

    def key(self, key, down=True, repeat=False):
        return self.engine.call("selection-key", key=key, pressed=down, repeat=repeat)

    def tap(self, *keys):
        for key in keys:
            self.key(key)
        for key in reversed(keys):
            state = self.key(key, False)
        return state

    def complete(self, state, delay=1000):
        for _ in range(60):
            if state["finished"]:
                return state["report"]
            self.advance(delay)
            state = self.tap(*gesture(state["task"]))
        self.fail("editor did not complete in 60 gestures")

    def test_archive_flag_cannot_open_an_ordinary_profile(self):
        with patch.dict(os.environ, GITHUB_ACTIONS="true", TOUCH_TYPING_QA_LEGACY_LIVE="1",
                        XDG_DATA_HOME=str(self.data), NABIRASHKA_UPDATE_OFFLINE="1", NABIRASHKA_DEV_PROFILE=""):
            engine = self.open(False)
            self.assertFalse(engine.call("lab-catalog")["legacyTraining"])
            with self.assertRaisesRegex(EngineError, "закрыта"):
                engine.call("lab-start", app="chrome", mission="chrome-reader", routeKind="mission")

    def test_only_one_route_on_both_desktops_even_with_legacy_history(self):
        engine = self.open(False)
        for desktop in ("ubuntu", "windows"):
            catalog = engine.call("lab-catalog", desktopProfile=desktop)
            self.assertFalse(catalog["legacyTraining"])
            self.assertEqual(["code"], [e["id"] for e in catalog["classes"] if e["available"]])
            self.assertTrue(catalog["selection"]["available"])
            for key in ("recordedMissions", "exams", "missions"):
                self.assertFalse(any(m["available"] for m in catalog[key]))
            for app in catalog["classes"]:
                with self.assertRaisesRegex(EngineError, "закрыта"):
                    engine.call("lab-start", app=app["id"], desktopProfile=desktop, **{"continue": True})
        for operation in ("circle-settings", "lab-next-mission", "selection-start"):
            with self.assertRaisesRegex(EngineError, "закрыта"):
                engine.call(operation, id="circle", app="workday")
        engine.call("selection-start", verifyClock=True)
        with self.assertRaises(EngineError):
            engine.call("selection-test-clock", milliseconds=999)

    def test_three_files_correct_caret_clipboard_and_balanced_routes(self):
        routes = set()
        for seed in range(28):
            state = self.start(seed)
            self.assertEqual([f["name"] for f in state["files"]], ["main.py", "model.py", "storage.py"])
            self.assertEqual(state["total"], 20)
            initial = [ast.dump(ast.parse(f["text"])) for f in state["files"]]
            prior = copied = None
            route = []
            while not state["finished"]:
                self.assertFalse(state["hint"])
                self.assertNotRegex(state["task"], "Ctrl|Shift|PageUp|PageDown|Tab")
                modifier, key = gesture(state["task"])
                active = state["active"]
                before = state["files"][active]
                first, last = sorted((before["anchor"], before["caret"]))
                solved = state["solved"]
                state = self.tap(modifier, key)
                self.assertEqual(state["errors"], 0)
                route.append(key)
                self.assertLessEqual(len(route), 60)
                after = state["files"][active]
                if key in ("PageUp", "PageDown", "Tab"):
                    target = prior if key == "Tab" else (active + (1 if key == "PageDown" else -1)) % 3
                    self.assertEqual(state["active"], target)
                    prior = active
                else:
                    self.assertEqual(active, state["active"])
                if key in ("Left", "Right"):
                    self.assertEqual(before["anchor"], after["anchor"])
                    self.assertEqual(after["caret"] - before["caret"], 1 if key == "Right" else -1)
                if key in ("Up", "Down"):
                    self.assertEqual(before["anchor"], after["anchor"])
                    line = lambda f: f["text"].count("\n", 0, f["caret"])
                    self.assertEqual(line(after) - line(before), 1 if key == "Down" else -1)
                if key == "L":
                    self.assertTrue(after["text"][after["anchor"]:after["caret"]].endswith("\n"))
                if key == "C":
                    copied = before["text"][first:last]
                    self.assertTrue(copied)
                    self.assertEqual(before, after)
                if key == "V":
                    self.assertEqual(after["text"], before["text"][:first] + copied + before["text"][last:])
                    self.assertEqual(after["caret"], first + len(copied))
                    self.assertEqual(after["caret"], after["anchor"])
                if state["solved"] == solved:
                    self.assertEqual(gesture(state["task"])[1], key)
                else:
                    self.assertEqual(state["solved"], solved + 1)
            routes.add(tuple(route))
            self.assertEqual([ast.dump(ast.parse(f["text"])) for f in state["files"]], initial)
            self.assertEqual(state["solved"], 20)
            self.assertEqual(state["report"]["accuracy"], 100)
            self.assertEqual([r["tasks"] for r in state["report"]["byShortcut"]], [2] * 10)
            self.assertEqual(state["report"]["weakest"], [])
        self.assertGreater(len(routes), 20)
        self.assertFalse(any(m["available"] for m in self.engine.call("lab-catalog")["missions"]))

    def test_wrong_side_two_errors_one_hint_and_held_arrows(self):
        state = self.start()
        tried = set()
        correct = 0
        while not state["finished"]:
            modifier, key = gesture(state["task"])
            if modifier.endswith("Ctrl") and key not in tried:
                other = "LCtrl" if modifier == "RCtrl" else "RCtrl"
                wrong = self.tap(other, key)
                self.assertFalse(wrong["hint"])
                self.assertEqual(wrong["taskErrors"], 1)
                wrong = self.tap("LCtrl", "RCtrl", key)
                self.assertTrue(wrong["hint"].startswith("Левый" if modifier == "LCtrl" else "Правый"))
                self.assertEqual(wrong["files"], state["files"])
                self.assertEqual(wrong["active"], state["active"])
                tried.add(key)
            self.key(modifier)
            solved = state["solved"]
            state = self.key(key)
            correct += 1
            if key == "Tab":
                self.assertIsNotNone(state["switcher"])
                self.assertEqual(state["solved"], solved)
                self.key(key, False)
                state = self.key(modifier, False)
            else:
                while state["solved"] == solved:
                    self.assertLess(correct, 60)
                    state = self.key(key, repeat=True)
                    correct += 1
                self.assertEqual(self.key(key, repeat=True), state)
                self.key(key, False)
                state = self.key(modifier, False)
            self.assertFalse(state["hint"])
        self.assertEqual(len(tried), 6)
        report = state["report"]
        self.assertEqual(report["errors"], 12)
        self.assertAlmostEqual(report["accuracy"], 100 * correct / (correct + 12))
        self.assertEqual(len(report["weakest"]), 3)
        for row in report["byShortcut"]:
            self.assertEqual(row["errors"], 2 if row["label"].startswith("Ctrl") else 0)

    def test_page_navigation_num_lock_warning_is_not_a_shortcut_or_a_fault(self):
        state = self.start()
        self.assertEqual(self.tap("NumLock"), state)
        checked = set()
        for _ in range(60):
            if state["finished"]:
                break
            modifier, key = gesture(state["task"])
            if key in ("PageUp", "PageDown") and key not in checked:
                digit = "9" if key == "PageUp" else "3"
                before = state
                self.key(modifier)
                notice = self.key("NumPad" + digit)
                self.assertEqual(self.key("NumPad" + digit, repeat=True), notice)
                self.key("NumPad" + digit, False)
                self.assertIn("Num Lock", notice["hint"])
                self.assertNotIn("Ctrl", notice["hint"])
                self.assertFalse(notice["wrong"])
                for field in ("solved", "task", "active", "files", "taskErrors", "errors"):
                    self.assertEqual(before[field], notice[field], field)
                self.assertEqual(self.tap("NumLock"), before)
                self.key(modifier, False)
                wrong = self.tap(modifier, digit)
                self.assertFalse(wrong["hint"])
                self.assertEqual(wrong["taskErrors"], 1)
                other = self.tap("RCtrl", "NumPad" + digit)
                self.assertEqual(other["taskErrors"], 2)
                self.assertIn("Левый Ctrl + " + key, other["hint"])
                self.assertIn(digit + " на цифровом блоке", other["hint"])
                self.assertEqual(other["active"], before["active"])
                self.assertEqual(other["solved"], before["solved"])
                checked.add(key)
            state = self.tap(modifier, key)
            self.assertFalse(state["hint"])
        self.assertEqual(checked, {"PageUp", "PageDown"})
        self.assertEqual(state["report"]["errors"], 4)

    def test_pause_mru_release_order_and_unfinished_session(self):
        state = self.start()
        self.assertEqual(self.advance(30000)["seconds"], 0)
        self.key("W")
        self.assertEqual(self.key("W", repeat=True)["errors"], 1)
        self.key("W", False)
        self.assertTrue(self.advance(40000)["waitingForInput"])
        self.assertFalse(self.path.exists())
        with self.assertRaises(EngineError):
            self.engine.call("selection-result")
        for _ in range(60):
            if gesture(state["task"])[1] == "Tab":
                break
            state = self.tap(*gesture(state["task"]))
        self.advance(500)
        self.key("RCtrl")
        preview = self.tap("Tab")
        self.assertEqual(preview["switcher"]["order"][0], state["active"])
        self.engine.call("practice-hold", scope="live")
        self.assertIsNone(self.key("RCtrl", False)["switcher"])
        self.assertEqual(self.advance(90000)["seconds"], .5)
        self.engine.call("selection-resume")
        self.key("W", repeat=True)  # late event after focus loss
        self.key("RCtrl")
        self.tap("Tab")
        self.tap("Tab")
        wrong = self.key("RCtrl", False)
        self.assertEqual(wrong["active"], state["active"])
        self.assertEqual(wrong["errors"], 2)
        self.assertEqual(wrong["taskErrors"], 1)
        self.key("RCtrl")
        self.key("Tab")
        ok = self.key("RCtrl", False)
        self.assertEqual(ok["active"], preview["switcher"]["selected"])
        self.assertEqual(self.key("Tab", False)["solved"], state["solved"] + 1)
        self.engine.call("selection-leave")
        with self.assertRaises(EngineError):
            self.engine.call("selection-state")
        self.assertFalse(self.path.exists())
        self.assertNotEqual(state["session"], self.start()["session"])

    def test_record_timing_accuracy_retry_and_concurrent_writers(self):
        state = self.start()
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        report = self.complete(state)
        self.assertFalse(report["saved"])
        self.assertIsNone(report["best"])
        self.assertTrue(report["saveError"])
        self.path.rmdir()
        report = self.engine.call("selection-result")["report"]
        self.assertTrue(report["saved"] and report["newRecord"])
        self.assertAlmostEqual(report["averageSeconds"], report["seconds"] / 20)
        self.assertAlmostEqual(sum(r["averageSeconds"] * r["tasks"] for r in report["byShortcut"]), report["seconds"])
        self.assertEqual(report, self.advance(60000)["report"])
        self.assertEqual(report, self.tap("W")["report"])
        self.assertEqual(report, self.engine.call("selection-result")["report"])
        self.assertNotIn("main.py", self.path.read_text(encoding="utf-8-sig"))
        self.assertEqual(self.open().call("lab-catalog")["selection"]["best"], report["best"])
        self.start()
        lower = self.complete(self.tap("W"), 1)
        self.assertFalse(lower["newRecord"])
        self.assertEqual(lower["best"], report["best"])
        first = self.engine
        pending = self.start()
        self.engine = self.open()
        better = self.complete(self.start(), 200)
        self.assertTrue(better["newRecord"])
        self.engine = first
        stale = self.complete(pending, 500)
        self.assertFalse(stale["newRecord"])
        self.assertEqual(stale["best"], better["best"])
