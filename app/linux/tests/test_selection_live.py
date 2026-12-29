"""Exercise the actual editor protocol without an expected-key oracle."""
import ast
from catalog_expectations import assignment_count
from contextlib import closing, redirect_stdout
from io import StringIO
import os
from pathlib import Path
import tempfile
import unittest
from xml.etree import ElementTree
from unittest.mock import patch

from platform_linux import Engine, EngineError


def source_gestures(state):
    """Solve using only visible text, the gold highlight and ordinary editing."""
    assert not state["active"] and not state["stageComplete"]
    source = state["files"][0]
    start, end = source["focusStart"], source["focusEnd"]
    text = source["text"]
    assert 0 <= start < end <= len(text)
    line = text.count("\n", 0, start)
    column = start - text.rfind("\n", 0, start) - 1
    yield "LCtrl+Home"
    for _ in range(line):
        yield "Down"
    for _ in range(column):
        yield "Right"
    if not column and text[end:end+1] in ("", "\n"):
        for _ in range(1 + text.count("\n", start, end)):
            yield "LCtrl+L"
    elif text[start:end].isidentifier():
        yield "LCtrl+LShift+Right"
    else:
        for _ in range(end-start):
            yield "LShift+Right"
    yield "RCtrl+C"



def script_output(code):
    """Run a vetted lesson fragment and return what it prints."""
    output = StringIO()
    with redirect_stdout(output):
        exec(code, {})
    return output.getvalue().strip()

class EditorCase(unittest.TestCase):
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

    def solve_piece(self, state, delay=1):
        if state["active"]:
            state = self.tap("RCtrl", "Tab")
        for keys in source_gestures(state):
            self.advance(delay)
            copied = self.tap(*keys.split("+"))
        self.assertTrue(copied["clipboardReady"], (state["scriptTitle"], state["part"], copied["clipboard"]))
        self.tap("LCtrl", "Tab")
        return self.tap("RCtrl", "V")

    def complete(self, state, delay=1000):
        for _ in range(20):
            if state["finished"]:
                break
            state = self.solve_piece(state, delay)
        self.assertTrue(state["finished"])
        return state["report"]


class SelectionTests(EditorCase):
    def test_navigation_workshop_accepts_alternative_routes_and_exact_edits(self):
        def start():
            return self.engine.call("selection-start", id="navigation-text", seed=13, verifyClock=True)
        s = start()
        self.assertIn("Caps + L", s["hint"])
        self.assertEqual(s["total"], 20)
        blocked = self.tap("Left")
        self.assertEqual((blocked["solved"], blocked["navigation"]["movementErrors"]), (0, 1))
        self.assertFalse(blocked["navigationTarget"]["exam"])
        # An alternative route via the end of the document is also valid.
        s = self.tap("LCtrl", "End")
        while s["solved"] == 0:
            s = self.tap("Left")
        self.assertEqual(s["solved"], 1)
        while not s["finished"]:
            self.advance(100)
            done, target = s["solved"], s["navigationTarget"]
            if target["exam"]:
                self.assertEqual(s["hint"], "")
                self.assertEqual(self.tap("F1")["hint"], "")
                self.assertEqual(self.tap("F7")["hint"], "")
            a, b = target["start"], target["end"]
            file = s["files"][0]
            if target["kind"] == "cursor":
                while s["solved"] == done:
                    s = self.tap("Right" if s["files"][0]["caret"] < a else "Left")
                continue
            while s["files"][0]["caret"] != a:
                s = self.tap("Right" if s["files"][0]["caret"] < a else "Left")
            # In another selection exercise, use word movement instead of individual characters.
            if target["kind"] == "selection" and file["text"][a:b].isalpha() and b-a == 5:
                s = self.tap("LCtrl", "LShift", "Right")
            else:
                for _ in range(b-a):
                    s = self.tap("LShift", "Right")
            if target["kind"] == "selection":
                self.assertEqual(s["solved"], done + 1)
                continue
            self.assertEqual(s["solved"], done)
            # Wrong content cannot pass just by pressing Enter.
            wrong = self.tap("Enter")
            self.assertEqual(wrong["solved"], done)
            replacement = ("total" if "total" in s["task"] else "quick" if "quick" in s["task"] else
                           "return" if "ключевом" in s["task"] else "")
            if not replacement:
                s = self.tap("Backspace")
            else:
                for c in replacement:
                    s = self.engine.call("selection-key", key=c.upper(), pressed=True, character=c)
                    s = self.engine.call("selection-key", key=c.upper(), pressed=False, character="")
            s = self.tap("Enter")
            self.assertEqual(s["solved"], done + 1, s)
        report = s["report"]
        self.assertEqual(report["navigation"]["edits"], 5)
        self.assertEqual(report["navigation"]["submitted"], 10)
        self.assertEqual(report["navigation"]["editAccuracy"], 50)
        self.assertEqual(report["errors"], 6)
        self.assertAlmostEqual(report["accuracy"], 20 / 26 * 100)
        self.assertEqual(report["errors"], sum(report["navigation"][key] for key in
            ("editingErrors", "movementErrors", "selectionErrors")))
        self.assertTrue(report["saved"])
        self.assertGreater(report["navigation"]["actions"], 20)
        expected = report["navigation"]
        self.engine.close()
        self.engine = self.open()
        saved = self.engine.call("library")["navigationBest"]["navigation"]
        self.assertEqual(saved, expected)

    def test_navigation_guidance_reaches_exact_targets(self):
        s = self.engine.call("selection-start", id="navigation-text", seed=13)
        for _ in range(20):
            done = s["solved"]
            if done in (0, 1, 6, 7):
                direction = "вправо" if done in (0, 7) else "влево"
                self.assertIn(direction, s["task"])
                key, count = {0: ("Right", 3), 1: ("Left", 4), 6: ("Home", 1), 7: ("End", 1)}[done]
                for _ in range(count):
                    self.assertEqual(s["solved"], done)
                    s = self.tap(key)
                self.assertEqual(s["solved"], done + 1)
                continue
            if done in (5, 12, 13):
                expected = {5: ("Ctrl+Right", "Ctrl+Right", "Right"),
                            12: ("Down", "Ctrl+Right", "Right"),
                            13: ("Ctrl+Right", "Right", "Ctrl+Shift+Right")}[done]
                self.assertIn("Caps + L", s["hint"])
                for chord in expected:
                    s = self.tap(*chord.replace("Ctrl", "LCtrl").replace("Shift", "LShift").split("+"))
                if done == 13:
                    target = s["navigationTarget"]
                    f = s["files"][0]
                    self.assertEqual(sorted((f["caret"], f["anchor"])), [target["start"], target["end"]])
                    break
                self.assertEqual(s["solved"], done + 1)
                continue
            target = s["navigationTarget"]
            a, b = target["start"], target["end"]
            while s["files"][0]["caret"] != a and s["solved"] == done:
                s = self.tap("Right" if s["files"][0]["caret"] < a else "Left")
            if target["kind"] == "selection":
                for _ in range(b-a):
                    s = self.tap("LShift", "Right")
            self.assertEqual(s["solved"], done + 1)

    def test_navigation_shift_derivatives_and_reserved_events(self):
        e = self.engine
        def save(ident, event):
            return e.call("navigation-settings", action="save", id=ident,
                          name=ident, label=event, event=event)
        for event in ("Ctrl+NumEnter", "Ctrl+NumLock", "Ctrl+ScrollLock", "Ctrl+Shift+F11", "Ctrl+Shift+L", "Ctrl+F11"):
            with self.assertRaises(EngineError, msg=event):
                save("right", event)
        save("word-right", "Ctrl+Shift+L")
        with self.assertRaises(EngineError):
            save("right", "Ctrl+L")
        e.call("navigation-settings", action="reset")
        save("left", "Ctrl+H")
        save("right", "Ctrl+L")
        for ident, event in (("word-left", "Ctrl+Shift+H"), ("word-right", "Ctrl+Shift+L")):
            with self.assertRaises(EngineError):
                save(ident, event)
        s = e.call("selection-start", id="navigation-text", seed=13)
        self.key("LCtrl")
        s = self.key("L")
        self.assertEqual(s["files"][0]["caret"], 1)
        s = self.key("L", repeat=True)
        self.assertEqual(s["files"][0]["caret"], 2)
        s = self.key("L", repeat=True)
        self.assertEqual(s["solved"], 1)
        previous = s["files"][0]["caret"]
        s = self.key("L", repeat=True)
        self.assertEqual(s["files"][0]["caret"], previous)
        self.key("L", False)
        self.key("LCtrl", False)
        while s["solved"] < 8:
            target = s["navigationTarget"]["start"]
            s = self.tap("Right" if s["files"][0]["caret"] < target else "Left")
        s = self.tap("LCtrl", "LShift", "L")
        self.assertEqual((s["files"][0]["anchor"], s["files"][0]["caret"]), (0, 1))
        s = self.tap("LCtrl", "LShift", "L")
        self.assertEqual(s["solved"], 9)
        s = self.tap("LCtrl", "LShift", "H")
        self.assertEqual((s["files"][0]["anchor"], s["files"][0]["caret"]), (5, 4))
        s = self.tap("LShift", "Left")
        self.assertEqual(s["solved"], 10)

    def test_mixed_navigation_switch_continuous_documents(self):
        from collections import Counter
        completed_documents, initial_documents = set(), set()
        def typed(c):
            if c == "\n": return self.tap("Enter")
            key = "Space" if c == " " else c.upper() if c.isascii() else "A"
            if c.isupper(): self.key("LShift")
            s = self.engine.call("selection-key", key=key, pressed=True, character=c)
            self.engine.call("selection-key", key=key, pressed=False, character="")
            return self.key("LShift", False) if c.isupper() else s
        def enter_string(value):
            for c in value:
                s = typed(c)
            return s
        def scripts(text):
            return {"RU" if "\u0400" <= c <= "\u04ff" else "EN" for c in text if c.isalpha()}
        expected_replacements = {
            "EN": [("small", "large"), ("first", "last"), ("old", "new"), ("preliminary", "final"),
                   ("brief", "detailed"), ("internal", "public"), ("draft", "final"),
                   ("paper", "digital"), ("short", "detailed"), ("draft", "final"),
                   ("Friday", "Monday"), ("pending", "complete"), ("local", "shared"), ("morning", "evening")],
            "RU": [("малый", "большой"), ("первую", "последнюю"), ("старый", "новый"),
                   ("предварительные", "итоговые"), ("краткий", "подробный"), ("внутренний", "публичный"),
                   ("черновик", "финал"), ("бумажную", "цифровую"), ("короткие", "подробные"),
                   ("черновой", "итоговый"), ("пятницы", "понедельника"), ("начата", "завершена"),
                   ("личная", "общая"), ("утром", "вечером")],
        }
        for seed in range(20):
            layout = "EN" if seed % 2 == 0 else "RU"
            s = self.engine.call("selection-start", id="navigation-switch", layout=layout, seed=seed, verifyClock=True)
            self.assertEqual(s["total"], 20)
            initial = document = s["files"][0]["text"]
            initial_documents.add(initial)
            self.assertEqual(document.count("\n"), 8)
            self.assertEqual(scripts(document), {layout})
            self.assertTrue(s["waitingForInput"])
            self.assertEqual(s["seconds"], 0)
            append_count = typed_count = 0
            vertical = Counter()
            kinds = Counter()
            replacements = []
            def move(state, offset, solved, stage=1):
                for _ in range(len(state["files"][0]["text"]) + 4):
                    if state["solved"] != solved or state["navigationTarget"]["stage"] != stage:
                        return state
                    f = state["files"][0]
                    at, anchor, text = f["caret"], f["anchor"], f["text"]
                    if at == offset and at == anchor: return state
                    row, target_row = text[:at].count("\n"), text[:offset].count("\n")
                    if row != target_row:
                        key = "Up" if row > target_row else "Down"
                        vertical[key] += 1
                    elif at == offset:
                        key = "Left" if anchor > at else "Right"
                    else:
                        key = "Left" if at > offset else "Right"
                    state = self.tap(key)
                self.fail("cannot reach target")
            for i in range(20):
                goal = s["navigationTarget"]
                kind = goal["kind"]
                kinds[kind] += 1
                self.assertEqual(goal["stage"], 1)
                self.assertEqual(goal["sessionLayout"], layout)
                self.assertEqual(goal["typingText"], "")
                self.assertEqual(s["files"][0]["text"], document)
                self.assertEqual(scripts(document), {layout})
                a, b = goal["start"], goal["end"]
                if goal["exam"]:
                    self.assertEqual(self.tap("F1")["hint"], "")
                    self.assertEqual(self.tap("F7")["hint"], "")
                if i % 4 == 0:
                    before = s["seconds"]
                    self.advance(5000)
                    s = self.engine.call("selection-state")
                    self.assertEqual(s["seconds"], before)
                    self.assertTrue(s["waitingForInput"])
                if i in (0, 6):
                    file = s["files"][0]
                    at = file["caret"]
                    self.assertEqual((kind, a), ("cursor", b))
                    if i == 0:
                        self.assertIn("влево", s["task"])
                        self.assertIn("Начало строки", s["hint"])
                        self.assertIn("Caps + U", s["hint"])
                        self.assertLess(a, at)
                        self.assertEqual(a, document.rfind("\n", 0, at) + 1)
                        self.assertEqual((file["focusStart"], file["focusEnd"]), (a, a + 1))
                    else:
                        self.assertIn("вправо", s["task"])
                        self.assertIn("Конец строки", s["hint"])
                        self.assertIn("Caps + O", s["hint"])
                        self.assertGreater(a, at)
                        self.assertEqual(a, document.index("\n", at))
                        self.assertEqual((file["focusStart"], file["focusEnd"]), (a - 1, a))
                    # Check direct line-boundary commands and individual arrows in both languages.
                    s = self.tap("Home" if i == 0 else "End") if seed % 4 < 2 else move(s, a, i)
                    self.assertEqual(s["navigationTarget"]["stage"], 2)
                    self.assertEqual(s["files"][0]["caret"], a)
                elif kind == "cursor":
                    s = move(s, a, i)
                elif kind == "selection":
                    if i % 2:
                        s = move(s, b, i)
                        for _ in range(b-a): s = self.tap("LShift", "Left")
                    else:
                        s = move(s, a, i)
                        for _ in range(b-a): s = self.tap("LShift", "Right")
                else:
                    old = document[a:b]
                    replacement = goal["replacementText"]
                    self.assertEqual(goal["targetText"], old)
                    replacements.append((old, replacement))
                    s = move(s, a, i)
                    for _ in range(b-a):
                        s = self.tap("LShift", "Right")
                    self.assertEqual(s["solved"], i)
                    s = enter_string(replacement)
                    document = document[:a] + replacement + document[b:]
                    self.assertEqual(s["files"][0]["text"], document)
                    typed_count += len(replacement)
                    s = self.tap("Enter")
                self.assertEqual(s["files"][0]["text"], document)
                if s["solved"] == i:
                    self.assertEqual(s["navigationTarget"]["stage"], 2)
                    suffix = s["navigationTarget"]["typingText"]
                    self.assertTrue(suffix.startswith("\n"))
                    self.assertLess(len(suffix), 30)
                    self.assertEqual(s["navigationTarget"]["typingDocument"], document + suffix)
                    self.assertEqual(s["navigationTarget"]["typingRemaining"], suffix)
                    s = move(s, len(document), i, stage=2)
                    if seed == i == 0:
                        before = s["navigation"]["typingErrors"]
                        s = self.tap("Backspace")
                        self.assertEqual(s["files"][0]["text"], document)
                        self.assertEqual(s["navigation"]["typingErrors"], before + 1)
                    s = enter_string(suffix)
                    typed_count += len(suffix)
                    append_count += 1
                    document += suffix
                self.assertEqual(s["solved"], i + 1)
                self.assertEqual(s["files"][0]["text"], document)
                self.assertEqual(scripts(document), {layout})
            self.assertTrue(s["finished"])
            self.assertEqual(document.count("\n"), 12)
            self.assertEqual(replacements, expected_replacements[layout])
            self.assertEqual(kinds, {"text": 14, "cursor": 3, "selection": 3})
            self.assertEqual(append_count, 4)
            self.assertGreater(vertical["Up"], 0)
            self.assertGreater(vertical["Down"], 0)
            self.assertLess(typed_count, len(initial))
            self.assertLessEqual(typed_count, 220)
            completed_documents.add(document)
            nav = s["report"]["navigation"]
            self.assertEqual(nav["switches"], 8)
            self.assertEqual(nav["switchSamples"], 8)
            self.assertEqual(nav["edits"], 14)
            self.assertEqual(nav["submitted"], 14)
            self.assertEqual(nav["typedCharacters"], typed_count)
            self.assertEqual(nav["typingErrors"], 1 if seed == 0 else 0)
            if seed == 0:
                # Simulate a previous release's best using the actual profile
                # serializer format. An unbeatable old score must be ignored.
                self.engine.close()
                profile = ElementTree.parse(self.path)
                records = profile.findall(".//EditorLessonBests/*")
                entry = next(r for r in records if r.findtext("Lesson") == "navigation-switch-edits")
                entry.find("Lesson").text = "navigation-switch"
                entry.find("Best/Errors").text = "0"
                entry.find("Best/Seconds").text = "0.001"
                entry.find("Best/Navigation/Edits").text = "5"
                entry.find("Best/Navigation/Switches").text = "40"
                profile.write(self.path, encoding="utf-8", xml_declaration=True)
                self.engine = self.open()
                self.assertIsNone(self.engine.call("library")["navigationSwitchBest"])
        self.assertGreaterEqual(len(initial_documents), 15)
        self.assertGreaterEqual(len(completed_documents), 15)
        pin = self.engine.call("training-plan", action="pin", kind="navigation", mode="navigation-switch", title="Переключение")["pins"][0]
        self.assertEqual(pin["volume"], 20)
        self.engine.close()
        self.engine = self.open()
        self.assertEqual(self.engine.call("library")["navigationSwitchBest"]["navigation"]["switches"], 8)
        profile = ElementTree.parse(self.path)
        records = {r.findtext("Lesson"): r for r in profile.findall(".//EditorLessonBests/*")}
        self.assertEqual(records["navigation-switch"].findtext("Best/Navigation/Edits"), "5")
        self.assertEqual(records["navigation-switch"].findtext("Best/Navigation/Switches"), "40")
        self.assertEqual(records["navigation-switch-edits"].findtext("Best/Navigation/Edits"), "14")
        self.assertEqual(records["navigation-switch-edits"].findtext("Best/Navigation/Switches"), "8")

    def test_navigation_session_layout_is_nondestructive_and_pinned(self):
        e = self.engine
        def scripts(text):
            return {"RU" if "\u0400" <= c <= "\u04ff" else "EN" for c in text if c.isalpha()}
        def typed(c):
            key = "Space" if c == " " else c.upper() if c.isascii() else "A"
            if c.isupper():
                self.key("LShift")
            e.call("selection-key", key=key, pressed=True, character=c)
            s = e.call("selection-key", key=key, pressed=False, character="")
            return self.key("LShift", False) if c.isupper() else s
        for layout, wrong in (("EN", "Щ"), ("RU", "O")):
            s = e.call("selection-start", id="navigation-switch", layout=layout, seed=3, verifyClock=True)
            original = s["session"]
            document = s["files"][0]["text"]
            target = s["navigationTarget"]
            self.assertEqual((target["sessionLayout"], target["kind"], scripts(document)),
                             (layout, "cursor", {layout}))
            self.assertEqual(target["typingDocument"], "")
            s = typed(wrong)
            self.assertFalse(s["wrong"])
            self.assertEqual((s["session"], s["files"][0]["text"], s["errors"], s["navigation"]["typingErrors"]),
                             (original, document, 0, 0))
            self.advance(5000)
            s = e.call("selection-state")
            self.assertEqual((s["seconds"], s["waitingForInput"]), (0, True))
            at = target["start"]
            while s["navigationTarget"]["stage"] == 1:
                s = self.tap("Left" if s["files"][0]["caret"] > at else "Right")
            self.assertFalse(s["waitingForInput"])
            self.assertEqual(s["files"][0]["text"], document)
            self.assertEqual(s["navigationTarget"]["inputLayout"], layout)
            s = self.tap("LCtrl", "End")
            s = typed(wrong)
            self.assertTrue(s["wrong"])
            self.assertEqual((s["session"], s["files"][0]["text"], s["navigation"]["typingErrors"]),
                             (original, document, 1))
            s = self.tap("Enter")
            self.assertEqual((s["session"], s["files"][0]["text"], s["navigationTarget"]["sessionLayout"]),
                             (original, document + "\n", layout))
            e.call("settings", typingPracticeLayout="RU" if layout == "EN" else "EN")
            self.assertEqual(e.call("selection-state")["navigationTarget"]["sessionLayout"], layout)
            with self.assertRaises(EngineError):
                e.call("selection-start", id="navigation-switch", layout="invalid")
            self.assertEqual(e.call("selection-state")["session"], original)
            s = e.call("selection-start", id="navigation-switch", seed=3)
            self.assertEqual(s["navigationTarget"]["sessionLayout"], layout)
            e.call("selection-leave")
        e.call("settings", typingPracticeLayout="RU")
        s = e.call("selection-start", id="navigation-switch", seed=3)
        self.assertEqual(s["navigationTarget"]["sessionLayout"], "RU")
        e.call("selection-leave")
        for layout in ("EN", "RU"):
            e.call("training-plan", action="pin", kind="navigation", mode="navigation-switch", title="Переключение", layout=layout)
        pins = e.call("training-plan")["pins"]
        self.assertEqual({pin["layout"] for pin in pins}, {"EN", "RU"})
        self.assertEqual(len({pin["key"] for pin in pins}), 2)
        e.close()
        self.engine = self.open()
        pins = self.engine.call("training-plan")["pins"]
        self.assertEqual({pin["layout"] for pin in pins}, {"EN", "RU"})
        for pin in pins:
            s = self.engine.call("selection-start", id=pin["mode"], layout=pin["layout"], seed=3)
            self.assertEqual(s["navigationTarget"]["sessionLayout"], pin["layout"])
            self.engine.call("selection-leave")

    def test_navigation_ru_document_and_replacement_are_structured(self):
        e = self.engine
        s = e.call("selection-start", id="navigation-text", layout="RU", seed=13)
        while not s["finished"]:
            solved, target, file = s["solved"], s["navigationTarget"], s["files"][0]
            self.assertEqual(target["sessionLayout"], "RU")
            self.assertTrue(all("\u0400" <= c <= "\u04ff" for c in file["text"] if c.isalpha()))
            a, b = target["start"], target["end"]
            for _ in range(len(file["text"]) + 1):
                if s["solved"] != solved or s["files"][0]["caret"] == a: break
                s = self.tap("Right" if s["files"][0]["caret"] < a else "Left")
            if target["kind"] == "cursor":
                self.assertEqual(s["solved"], solved + 1)
                continue
            for _ in range(b-a):
                s = self.tap("LShift", "Right")
            if target["kind"] == "text":
                replacement = target["replacementText"]
                self.assertEqual(target["inputLayout"], "RU")
                self.assertTrue(all("\u0400" <= c <= "\u04ff" for c in replacement if c.isalpha()))
                if not replacement:
                    s = self.tap("Backspace")
                else:
                    for c in replacement:
                        e.call("selection-key", key="A", pressed=True, character=c)
                        s = e.call("selection-key", key="A", pressed=False, character="")
                s = self.tap("Enter")
            self.assertEqual(s["solved"], solved + 1)
        self.assertEqual((s["errors"], s["solved"]), (0, 20))

    def test_mixed_navigation_switch_clock_and_repeat_boundaries(self):
        def typed(c, release=True):
            if c == "\n": return self.tap("Enter")
            key = "Space" if c == " " else c.upper() if c.isascii() else "A"
            if c.isupper(): self.key("LShift")
            s = self.engine.call("selection-key", key=key, pressed=True, character=c)
            if release:
                s = self.engine.call("selection-key", key=key, pressed=False, character="")
                if c.isupper(): s = self.key("LShift", False)
            return s
        s = self.engine.call("selection-start", id="navigation-switch", seed=0, verifyClock=True)
        document = s["files"][0]["text"]
        s = typed("x")
        self.advance(5000)
        s = self.engine.call("selection-state")
        self.assertTrue(s["waitingForInput"])
        self.assertEqual((s["seconds"], s["errors"], s["files"][0]["text"]), (0,0,document))
        target = s["navigationTarget"]["start"]
        s = self.tap("Up")
        self.assertFalse(s["waitingForInput"])
        while s["navigationTarget"]["stage"] == 1:
            s = self.tap("Left" if s["files"][0]["caret"] > target else "Right")
        self.assertEqual(s["files"][0]["text"], document)
        suffix = s["navigationTarget"]["typingText"]
        self.advance(1000)
        self.engine.call("selection-pause")
        self.advance(5000)
        self.engine.call("selection-resume")
        self.advance(500)
        s = self.tap("LCtrl", "End")
        s = typed(suffix[0])
        self.assertEqual(s["navigation"]["switchSamples"], 1)
        self.assertAlmostEqual(s["navigation"]["switchAverageMs"], 1500)
        for c in suffix[1:-1]: s = typed(c)
        s = typed(suffix[-1], release=False)
        self.assertEqual(s["solved"], 1)
        self.assertEqual(s["files"][0]["text"], document + suffix)
        held = suffix[-1].upper()
        repeated = self.engine.call("selection-key", key=held, pressed=True, repeat=True, character=suffix[-1])
        self.assertEqual(repeated["files"][0]["text"], document + suffix)
        self.key(held, False)
        self.advance(750)
        s = self.tap("Up")
        self.assertEqual(s["navigation"]["switchSamples"], 2)
        self.assertAlmostEqual(s["navigation"]["switchAverageMs"], 1125)

    def test_navigation_plan_pin_is_finite_and_valid(self):
        plan = self.engine.call("training-plan", action="pin", kind="navigation", mode="navigation-text",
                                title="Навигация и редактирование текста")
        pin = plan["pins"][0]
        self.assertEqual((pin["kind"], pin["volume"]), ("navigation", 20))
        self.assertFalse(pin["exam"])
        with self.assertRaises(EngineError):
            self.engine.call("training-plan", action="level", key=pin["key"], level=2)
        with self.assertRaises(EngineError):
            self.engine.call("training-plan", action="pin", kind="navigation", mode="bad", title="bad")
        self.assertEqual(self.engine.call("training-plan", action="remove", key=pin["key"])["pins"], [])

    def test_navigation_bindings_are_local_and_remembered(self):
        initial = self.engine.call("navigation-settings")["bindings"]
        self.assertEqual(len(initial), 10)
        self.assertEqual(next(row["label"] for row in initial if row["id"] == "end"), "Caps + O")
        result = self.engine.call("navigation-settings", action="save", id="right",
                                  name="Моё вправо", label="Caps + L", event="Ctrl+D")
        self.assertEqual(next(row for row in result["bindings"] if row["id"] == "right")["event"], "Ctrl+D")
        with self.assertRaises(EngineError):
            self.engine.call("navigation-settings", action="save", id="left", name="Неверно", label="Ctrl+D", event="Ctrl+D")
        self.engine.close()
        self.engine = self.open()
        s = self.engine.call("selection-start", id="navigation-text", seed=13)
        self.assertIn("Моё вправо", s["hint"])
        s = self.tap("LCtrl", "D")
        self.assertEqual(s["files"][0]["caret"], 1)
        # Native arrows remain a valid alternative.
        self.assertEqual(self.tap("Right")["files"][0]["caret"], 2)

    def test_archive_flag_cannot_open_an_ordinary_profile(self):
        with patch.dict(os.environ, GITHUB_ACTIONS="true", TOUCH_TYPING_QA_LEGACY_LIVE="1",
                        XDG_DATA_HOME=str(self.data), NABIRASHKA_UPDATE_OFFLINE="1", NABIRASHKA_DEV_PROFILE=""):
            engine = self.open(False)
            self.assertFalse(engine.call("lab-catalog")["legacyTraining"])
            with self.assertRaisesRegex(EngineError, "закрыта"):
                engine.call("lab-start", app="chrome", mission="chrome-reader", routeKind="mission")

    def test_public_missions_open_on_both_desktops_without_unsealing_legacy_history(self):
        engine = self.open(False)
        for desktop in ("ubuntu", "windows"):
            catalog = engine.call("lab-catalog", desktopProfile=desktop)
            self.assertFalse(catalog["legacyTraining"])
            self.assertEqual([desktop, "chrome", "code", "terminal", "workday", "circle"],
                             [e["id"] for e in catalog["classes"] if e["available"]])
            self.assertTrue(all(len(e["assignments"]) == assignment_count(e["id"]) for e in catalog["classes"]))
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

    def test_upgrade_keeps_legacy_record_separate_from_new_assembly_score(self):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        self.path.write_text("<StudioProfile><SelectionBest><Correct>20</Correct><Errors>0</Errors>"
                             "<Seconds>1</Seconds></SelectionBest></StudioProfile>", encoding="utf-8")
        self.engine = self.open()
        self.assertIsNone(self.engine.call("lab-catalog")["selection"]["best"])
        report = self.complete(self.start())
        self.assertTrue(report["newRecord"] and report["saved"])
        profile = ElementTree.parse(self.path)
        self.assertEqual(profile.findtext("SelectionBest/Seconds"), "1")
        self.assertEqual(profile.findtext("AssemblyBest/Correct"), "20")
        self.assertGreater(float(profile.findtext("AssemblyBest/Seconds")), 1)
        self.assertEqual(self.open().call("lab-catalog")["selection"]["best"], report["best"])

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
        self.bad_paste()
        lower = self.complete(self.engine.call("selection-state"), 1)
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

    def test_all_projects_complete_with_only_visible_highlights(self):
        titles = [set() for _ in range(5)]
        previous = [None] * 5
        sources, kinds = set(), set()
        for round_number in range(6):
            state = self.engine.call("selection-start", verifyClock=True)
            self.assertEqual(["source.py", "main.py"], [f["name"] for f in state["files"]])
            self.assertEqual((20, 5, 4), (state["total"], state["scriptCount"], state["parts"]))
            for stage in range(5):
                title = state["scriptTitle"]
                self.assertNotEqual(title, previous[stage])
                previous[stage] = title
                if round_number < 5:
                    self.assertNotIn(title, titles[stage])
                titles[stage].add(title)
                source = state["files"][0]["text"]
                ast.parse(source)
                sources.add(source)
                expected = state["files"][1]["text"]
                self.assertEqual(expected.count("░░░░░"), 4)
                targets = set()
                preview = state["artifact"]
                self.assertTrue(state["task"].startswith("Выделите"))
                purpose = state["objective"]
                kinds.add(preview["kind"])
                self.assertEqual((title, 0), (preview["title"], preview["step"]))
                self.assertTrue(preview["caption"])
                details = {preview["detail"]}
                for part in range(4):
                    self.assertEqual((stage + 1, part + 1), (state["scriptNumber"], state["part"]))
                    self.assertFalse(state["hint"])
                    self.assertNotRegex(state["task"], "Ctrl|Shift|PageUp|PageDown|Tab")
                    src, main = state["files"]
                    self.assertEqual(source, src["text"])
                    self.assertEqual(main["text"], expected)
                    self.assertEqual(main["text"][main["focusStart"]:main["focusEnd"]], "░░░░░")
                    fragment = source[src["focusStart"]:src["focusEnd"]]
                    self.assertTrue(fragment and fragment not in targets)
                    targets.add(fragment)
                    expected = expected.replace("░░░░░", fragment, 1)
                    state = self.solve_piece(state)
                    completed = state["completedProject"] or state
                    card = completed["artifact"]
                    self.assertEqual(card["step"], part + 1)
                    self.assertEqual(card["title"], title)
                    self.assertEqual(card["kind"], preview["kind"])
                    self.assertNotIn(card["detail"], details)
                    self.assertTrue(0 < len(card["detail"]) <= 48)
                    details.add(card["detail"])
                    self.assertEqual(state["solved"], stage * 4 + part + 1)
                    self.assertEqual(state["solved"], state["streak"])
                    self.assertEqual(completed["files"][1]["text"], expected)
                    self.assertEqual(completed["files"][0]["text"], source)
                    self.assertEqual(completed["active"], 1)
                    self.assertFalse(state["clipboardReady"])
                self.assertEqual(completed["output"], script_output(expected), title)
                self.assertEqual(completed["output"], completed["artifact"]["detail"])
                self.assertNotIn(completed["output"], purpose)
                self.assertTrue(completed["output"])
                self.assertNotIn("░", expected)
                self.assertTrue(all(f["focusStart"] == f["focusEnd"] == -1 for f in completed["files"]))
                if stage == 0:
                    self.assertTrue(all("\n" + target + "\n" in "\n" + source for target in targets))
                if stage == 3:
                    self.assertTrue(any("\n" in target for target in targets))
                if stage != 4:
                    self.assertEqual(stage + 2, state["scriptNumber"])
                    self.assertEqual(1, state["part"])
                    self.assertNotIn("Enter", state["hint"])
                    self.assertNotEqual(title, state["scriptTitle"])
                    self.assertEqual(self.advance(40000), state)
                    self.assertEqual(self.key("V", repeat=True), state)
                    self.engine.call("selection-pause")
                    self.engine.call("selection-resume")
                    self.assertEqual(self.advance(30000), state)
                    self.assertFalse(state["active"] or state["clipboard"] or state["stageComplete"])
            report = state["report"]
            self.assertEqual((5, 20, 100, []), (report["scripts"], report["bestStreak"], report["accuracy"], report["weakest"]))
            self.assertEqual(state["output"], report["output"])
            self.assertEqual(len(report["projects"]), 5)
            self.assertEqual("Фрагменты перенесены", report["headline"])
            self.assertIn("Исходные файлы сохранены", report["outcome"])
            self.assertTrue(all(len(title) <= 30 for title in previous))
            self.assertTrue(all("вместо" not in title.lower() for title in previous))
            self.assertFalse(report["advice"])
            self.assertAlmostEqual(sum(p["seconds"] for p in report["projects"]), report["seconds"])
            self.assertEqual([p["title"] for p in report["projects"]], previous)
            self.assertTrue(report["saved"])
            for job in report["projects"]:
                self.assertEqual((job["title"], job["output"], 4),
                                 (job["artifact"]["title"], job["artifact"]["detail"], job["artifact"]["step"]))
        # No stage can depend on a particular previous draw. The five projects
        # must also work across the shuffled bag boundary.
        self.assertEqual(25, len(set.union(*titles)))
        self.assertEqual(kinds, {"ticket", "signal", "label", "receipt", "compass", "poster", "score"})
        self.assertGreaterEqual(len(sources), 25)
        self.assertFalse(any(m["available"] for m in self.engine.call("lab-catalog")["missions"]))

    def test_multiple_free_paths_and_tab_state(self):
        start = self.start()
        self.assertFalse(self.advance(30000)["seconds"])
        self.assertEqual(self.tap("W"), start)
        for key in ("X", "Z", "S", "N", "A", "W", "1", "9", "3"):
            self.assertEqual(self.tap("LCtrl", key), start)
        self.assertEqual(self.tap("LCtrl", "LAlt", "L"), start)
        whole = self.tap("LCtrl", "L")
        copied = self.tap("LCtrl", "C")
        self.assertTrue(copied["clipboardReady"])
        self.assertTrue(copied["clipboard"].endswith("\n"))
        self.assertEqual(copied["files"], whole["files"])
        self.assertEqual(self.tap("LCtrl", "V")["files"], whole["files"])
        self.tap("LCtrl", "PageDown")
        self.assertEqual(self.tap("LCtrl", "Tab")["files"], copied["files"])
        self.tap("RCtrl", "PageUp")
        fast = self.tap("LCtrl", "V")
        self.assertEqual(fast["solved"], 1)
        self.start()
        self.tap("End")
        self.tap("RShift", "Home")
        # Smart Home stops at indentation before going to column zero.
        if not self.tap("RCtrl", "C")["clipboardReady"]:
            self.tap("RShift", "Home")
        self.assertTrue(self.tap("RCtrl", "C")["clipboardReady"])
        self.tap("RCtrl", "RShift", "Tab")
        other = self.tap("RCtrl", "V")
        self.assertEqual(other["files"][1]["text"], fast["files"][1]["text"])
        self.assertEqual((other["solved"], other["errors"]), (1, 0))

    def bad_paste(self):
        self.tap("LCtrl", "Home")
        self.tap("RShift", "Right")
        self.assertFalse(self.tap("RCtrl", "C")["clipboardReady"])
        self.tap("LCtrl", "Tab")
        return self.tap("LCtrl", "V")

    def test_paste_requires_the_whole_marked_slot_and_recovers_caret(self):
        for movement in (("Left",), ("LShift", "Left"), ("Right",), ("RShift", "Right")):
            with self.subTest(movement=movement):
                start = self.start()
                self.tap("LCtrl", "L")
                self.assertTrue(self.tap("LCtrl", "C")["clipboardReady"])
                self.tap("LCtrl", "Tab")
                self.tap(*movement)
                blocked = self.tap("RCtrl", "V")
                self.assertEqual(0, blocked["solved"])
                self.assertTrue(blocked["clipboardReady"] and blocked["feedback"])
                self.assertEqual(start["files"][1], blocked["files"][1])
                self.assertEqual(start["artifact"], blocked["artifact"])
                self.assertEqual(1, self.tap("RCtrl", "V")["solved"])

    def test_noop_navigation_and_self_corrected_copy_do_not_add_successful_actions(self):
        self.start()
        self.tap("LCtrl", "Home")
        for _ in range(3):
            self.tap("LCtrl", "Home")
        self.tap("LShift", "Right")
        incomplete = self.tap("LCtrl", "C")
        self.assertFalse(incomplete["clipboardReady"])
        self.assertTrue(incomplete["feedback"])
        self.assertEqual(0, incomplete["errors"])
        report = self.complete(incomplete)
        rows = {row["label"]: row for row in report["byShortcut"]}
        self.assertEqual(20, rows["Ctrl + C"]["tasks"])
        self.assertEqual(0, report["errors"])
        self.assertEqual(100, report["accuracy"])
        baseline = self.complete(self.start())
        reference = {row["label"]: row["tasks"] for row in baseline["byShortcut"]}
        self.assertEqual(reference.get("Ctrl + Home", 0) + 1, rows["Ctrl + Home"]["tasks"])

    def test_copying_only_the_line_ending_explains_the_empty_selection(self):
        fresh = self.engine.call("selection-start", desktopProfile="ubuntu", id="selection-tabs",
                                 seed=13, verifyClock=True)
        for chord in ("LCtrl+Home", "End", "RShift+Right", "LCtrl+C"):
            copied = self.tap(*chord.split("+"))
        self.assertEqual("\n", copied["clipboard"])
        self.assertFalse(copied["clipboardReady"] or copied["wrong"])
        self.assertIn("перенос строки ↵", copied["editorNotice"])
        self.assertEqual(copied["feedback"], copied["editorNotice"])
        self.assertEqual((fresh["solved"], fresh["errors"]), (copied["solved"], copied["errors"]))
        self.assertEqual("", self.tap("LCtrl", "Home")["editorNotice"])

    def test_neutral_status_error_and_previous_file_have_distinct_lifetimes(self):
        fresh = self.start()
        self.assertEqual("", fresh["editorNotice"])
        copied = self.tap("LCtrl", "C")
        self.assertEqual("Сначала выделите подсвеченный текст", copied["editorNotice"])
        self.assertEqual((0, 0, True, False), (copied["solved"], copied["errors"],
                                             copied["waitingForInput"], copied["wrong"]))
        self.assertEqual(fresh["files"], copied["files"])
        self.assertEqual("", self.engine.call("selection-pause")["editorNotice"])
        self.assertEqual(copied["editorNotice"], self.engine.call("selection-resume")["editorNotice"])
        selected = self.tap("LShift", "Right")
        self.assertEqual("", selected["editorNotice"])
        incomplete = self.tap("LCtrl", "C")
        self.assertTrue(incomplete["editorNotice"])
        self.assertFalse(incomplete["wrong"])
        self.assertEqual("", self.tap("LCtrl", "Tab")["editorNotice"])
        wrong = self.tap("LCtrl", "V")
        self.assertTrue(wrong["wrong"] and wrong["feedback"])
        self.assertEqual((1, ""), (wrong["errors"], wrong["editorNotice"]))

        state = self.start()
        for _ in range(4):
            state = self.solve_piece(state)
        receipt = state["completedProject"]
        self.assertIn(receipt["title"], state["editorNotice"])
        self.assertNotIn("\n", state["editorNotice"])
        self.assertTrue(state["waitingForInput"])
        explained = self.tap("LCtrl", "V")
        self.assertEqual("Исходник защищён. Вставляйте в main.py", explained["editorNotice"])
        self.assertEqual(0, explained["errors"])
        self.assertEqual("", self.tap("LCtrl", "L")["editorNotice"])

    def test_protected_slot_feedback_streak_and_accuracy(self):
        state = self.start()
        initial = state["files"][1]["text"]
        self.assertEqual(self.tap("LCtrl", "C")["errors"], 0)
        self.assertTrue(self.tap("LCtrl", "C")["hint"])
        self.assertTrue(self.advance(12000)["waitingForInput"])
        self.start()
        wrong = self.bad_paste()
        self.assertTrue(wrong["wrong"])
        self.assertEqual(wrong["taskErrors"], 1)
        self.assertEqual(wrong["files"][1]["text"], initial)
        self.assertFalse(wrong["hint"])
        self.key("RCtrl")
        wrong = self.key("V")
        self.assertEqual(self.key("V", repeat=True), wrong)
        self.key("V", False)
        self.key("RCtrl", False)
        self.assertEqual((wrong["errors"], wrong["solved"], wrong["streak"]), (2, 0, 0))
        self.assertIn("Tab", wrong["hint"])
        self.assertTrue(self.tap("RCtrl", "PageDown")["hint"])
        self.assertFalse(self.tap("F1")["hint"])
        self.tap("LCtrl", "PageUp")
        ok = self.solve_piece(wrong)
        self.assertEqual((ok["solved"], ok["taskErrors"], ok["streak"]), (1, 0, 0))
        self.assertFalse(ok["hint"] or ok["wrong"])
        self.tap("LCtrl", "PageDown")
        for gesture in source_gestures(self.engine.call("selection-state")):
            self.tap(*gesture.split("+"))
        self.tap("RCtrl", "Tab")
        self.tap("RCtrl", "Home")
        guarded = self.tap("LCtrl", "V")
        self.assertEqual(guarded["solved"], 1)
        self.assertEqual(guarded["files"][1], ok["files"][1])
        self.assertEqual(guarded["errors"], 2)
        state = self.tap("LCtrl", "V")
        self.assertEqual(state["streak"], 1)
        report = self.complete(state)
        self.assertEqual(report["bestStreak"], 19)
        self.assertEqual([p["errors"] for p in report["projects"]], [2, 0, 0, 0, 0])
        self.assertIn("Ctrl + L", report["advice"])
        self.assertEqual(report["errors"], 2)
        self.assertAlmostEqual(report["accuracy"], 100 * 20 / 22)
        self.assertEqual(report["weakest"], ["Ctrl + V"])
        paste = next(row for row in report["byShortcut"] if row["label"] == "Ctrl + V")
        self.assertEqual((paste["tasks"], paste["errors"]), (22, 2))

    def test_page_navigation_num_lock_warning_is_not_a_shortcut_or_a_fault(self):
        state = self.start()
        self.assertEqual(self.tap("NumLock"), state)
        for key, digit in (("PageUp", "9"), ("PageDown", "3")):
            before = self.tap("F1")
            notice = self.tap("LCtrl", "NumPad" + digit)
            self.assertIn("Num Lock", notice["hint"])
            self.assertFalse(notice["wrong"])
            for field in ("solved", "task", "active", "files", "taskErrors", "errors"):
                self.assertEqual(before[field], notice[field])
            self.assertEqual(self.tap("NumLock"), before)
            after = self.tap("LCtrl", key)
            self.assertEqual(after["active"], 1 - before["active"])
            self.assertEqual((after["solved"], after["errors"]), (0, 0))

    def test_caret_origins_after_num_lock_and_round_trip_between_source_and_template(self):
        for seed in range(8):
            with self.subTest(seed=seed):
                self.start(seed)
                self.tap("LCtrl", "End")  # Always exercise a real move back to the origin.
                for tab in (1, 0):
                    self.tap("LCtrl", "NumPad9")
                    self.tap("LCtrl", "NumPad3")
                    self.assertEqual(self.tap("LCtrl", "Tab")["active"], tab)
                source = self.tap("NumLock")["files"][0]
                self.assertEqual(source["caret"], len(source["text"]))
                line_two = source["text"].index("\n") + 1
                for chord, pos in (("LCtrl+Home", 0), ("Right", 1), ("Left", 0),
                                   ("Down", line_two), ("Up", 0)):
                    state = self.tap(*chord.split("+"))
                    doc = state["files"][0]
                    self.assertEqual((doc["caret"], doc["anchor"]), (pos, pos), chord)
                    self.assertEqual((state["active"], state["solved"], state["errors"]), (0, 0, 0))

    def test_pause_mru_release_order_and_unfinished_session(self):
        state = self.start()
        self.assertEqual(self.advance(30000)["seconds"], 0)
        self.assertTrue(self.tap("F1")["hint"])
        self.assertTrue(self.advance(10000)["waitingForInput"])
        self.assertFalse(self.path.exists())
        with self.assertRaises(EngineError):
            self.engine.call("selection-result")
        self.tap("RCtrl", "L")
        self.advance(500)
        self.key("RCtrl")
        preview = self.tap("Tab")
        self.assertEqual(preview["switcher"]["order"], [0, 1])
        self.engine.call("practice-hold", scope="live")
        self.assertIsNone(self.key("RCtrl", False)["switcher"])
        self.assertEqual(self.advance(90000)["seconds"], .5)
        self.engine.call("selection-resume")
        self.assertEqual(self.key("Right", repeat=True)["files"], preview["files"])
        self.key("RCtrl")
        self.tap("Tab")
        self.tap("Tab")
        cancelled = self.key("RCtrl", False)
        self.assertEqual((cancelled["active"], cancelled["errors"]), (0, 0))
        self.key("LCtrl")
        self.key("Tab")
        ok = self.key("LCtrl", False)
        self.assertEqual(ok["active"], preview["switcher"]["selected"])
        self.assertEqual(self.key("Tab", False)["solved"], 0)
        self.engine.call("selection-leave")
        with self.assertRaises(EngineError):
            self.engine.call("selection-state")
        self.assertFalse(self.path.exists())
        self.assertNotEqual(state["session"], self.start()["session"])

    def test_escape_cancels_the_switcher_until_control_is_released(self):
        for ctrl in ("LCtrl", "RCtrl"):
            with self.subTest(ctrl=ctrl):
                start = self.start()
                self.key(ctrl)
                self.assertEqual(self.tap("Tab")["switcher"]["selected"], 1)
                closed = self.key("Esc")
                self.assertIsNone(closed["switcher"])
                self.assertEqual(closed, self.key("Esc", repeat=True))
                self.key("Esc", False)
                self.assertEqual(start, self.key(ctrl, False))
                self.assertEqual(1, self.tap(ctrl, "Tab")["active"])

    def test_held_motion_cannot_steal_the_slot_after_changing_files(self):
        for switch in ("Tab", "PageUp", "PageDown"):
            with self.subTest(switch=switch):
                self.start()
                self.key("Right")
                destination = self.tap("LCtrl", switch)
                self.assertEqual(destination["active"], 1)
                self.assertEqual(destination, self.key("Right", repeat=True))
                self.assertEqual(destination, self.key("Right", False))
                self.assertNotEqual(destination["files"], self.tap("Right")["files"])

    def test_held_arrows_clamp_and_maintain_selection(self):
        self.start()
        self.tap("LCtrl", "Home")
        self.key("LShift")
        self.key("Right")
        held = self.key("Right", repeat=True)
        self.assertEqual((held["files"][0]["anchor"], held["files"][0]["caret"]), (0, 2))
        self.key("Right", False)
        self.key("LShift", False)
        self.assertEqual(self.tap("Left")["files"][0]["caret"], 0)
        for key, boundary in (("Up", 0), ("Left", 0), ("End", None), ("Down", None), ("Right", None)):
            if key == "End":
                self.tap("LCtrl", key)
            state = self.tap("LShift", key)
            file = state["files"][0]
            self.assertEqual(file["caret"], len(file["text"]) if boundary is None else boundary)
        self.tap("LCtrl", "Home")
        self.tap("Right")
        self.tap("Right")
        down = self.tap("LShift", "Down")["files"][0]
        self.assertEqual(down["anchor"], 2)
        self.assertEqual(down["caret"], down["text"].index("\n") + 3)
        self.assertEqual(self.tap("RShift", "Up")["files"][0]["caret"], 2)
