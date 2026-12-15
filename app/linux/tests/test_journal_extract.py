"""Transfer the approved journal entries using visible text, never the hint."""
import re

from catalog_expectations import CODE_MISSIONS
import test_field_editor_navigation_evidence as editor
from test_selection_live import EditorCase


class JournalExtract(EditorCase):
    begin = editor.FieldEditorNavigationEvidence.begin
    keys = editor.FieldEditorNavigationEvidence.keys
    gesture = editor.FieldEditorNavigationEvidence.gesture
    pick = editor.FieldEditorNavigationEvidence.pick
    type = editor.FieldEditorNavigationEvidence.type
    goto = editor.FieldEditorNavigationEvidence.goto

    def start_card(self, seed=13, practice=False):
        menu = self.engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        group = next(g for g in menu["classes"] if g["id"] == "code")
        cards = [c for c in group["assignments"] if c["available"]]
        self.assertEqual(CODE_MISSIONS, [c["id"] for c in cards])
        card = next(c for c in cards if c["title"] == "Выписка из двух журналов")
        return self.begin(card["id"], seed=seed, practice=practice)

    def source(self, state):
        name, dest, target = re.search(r"из (\S+) в (\S+) 2 строки с «([^»]+)»", state["task"]).groups()
        opened = self.pick(name)
        rows = editor.current_window(opened)["body"].splitlines()
        key = target.split()[0]
        self.assertEqual(2, sum(key in row for row in rows))
        start = rows.index(target)
        return name, dest, key, start, rows

    def search(self, key, wanted):
        self.keys("LCtrl+F", "LCtrl+A")
        self.type(key)
        match = self.engine.call("selection-state")
        first = match["cursor"]
        if first != wanted:
            self.keys("F3")
        self.assertEqual(wanted, self.keys("Esc")["cursor"])
        return int(first != wanted)

    def paste(self, dest, lines=2):
        copied = self.keys(*["LCtrl+L"] * lines, "LCtrl+C")
        self.assertEqual(lines, len(copied["clipboard"].splitlines()))
        self.pick(dest)
        return self.keys("LCtrl+End", "LCtrl+V")

    def test_current_match_status_is_independent_of_the_previous_selection(self):
        name, _, key, _, _ = self.source(self.start_card())
        self.keys("LCtrl+F", "LCtrl+A")
        self.type(key)
        first = editor.current_window(self.engine.call("selection-state"))
        self.assertIn(name, first["title"])
        self.assertEqual("Совпадение 1 из 2", first["status"])
        self.type("x")
        for state in (self.engine.call("selection-state"), self.keys("F3")):
            window = editor.current_window(state)
            self.assertEqual(key + "x", window["input"])
            self.assertEqual("Совпадений нет", window["status"])
            self.assertEqual((first["bodyAnchor"], first["bodyCursor"]),
                             (window["bodyAnchor"], window["bodyCursor"]))
            self.assertEqual(0, state["solved"])
        self.assertEqual("Совпадение 1 из 2", editor.current_window(self.keys("Backspace"))["status"])
        self.assertEqual("Совпадение 2 из 2", editor.current_window(self.keys("F3"))["status"])
        self.assertEqual("Совпадение 1 из 2", editor.current_window(self.keys("LShift+F3"))["status"])
        self.assertNotIn("Совпадение", editor.current_window(self.keys("Esc"))["status"])

    def test_two_sources_three_materials_and_unscored_demo(self):
        destinations, results = set(), set()
        for seed in (1, 2, 3, 5, 6, 7, 11, 12, 13, 14):
            with self.subTest(seed=seed):
                state = self.start_card(seed)
                self.assertEqual(3, state["total"])
                expected = editor.current_window(state)["body"]
                original = expected
                originals = {}
                nexts = 0
                for step in range(2):
                    prior = state
                    preview = self.engine.call("selection-demo", session=state["session"])["steps"]
                    self.assertGreater(preview[-1]["state"]["solved"], step)
                    self.assertEqual(prior, self.engine.call("selection-demo-end", session=state["session"]))
                    name, dest, key, index, rows = self.source(state)
                    originals[name] = rows
                    nexts += self.search(key, index)
                    state = self.paste(dest)
                    self.assertEqual((step+1, 0), (state["solved"], state["errors"]))
                    expected += "\n".join(rows[index:index+2]) + "\n"
                    self.assertEqual(expected, editor.current_window(state)["body"])
                    self.assertEqual(original, editor.current_document(state)["savedBody"])
                self.assertEqual(1, nexts)
                saved = self.keys("LCtrl+S")
                self.assertTrue(saved["saved"] and saved["finished"])
                self.assertEqual(expected, editor.current_document(saved)["savedBody"])
                self.assertNotIn("архив", expected)
                for tab in editor.current_window(saved)["tabs"]:
                    if tab["title"] in originals:
                        self.assertEqual(originals[tab["title"]], tab["savedBody"].splitlines())
                        self.assertEqual(tab["body"], tab["savedBody"])
                destinations.add(dest)
                results.add(expected)
        self.assertEqual((3, 10), (len(destinations), len(results)))

    def test_archive_incomplete_selection_and_undo(self):
        state = self.start_card()
        original = editor.current_window(state)["body"]
        name, dest, key, start, rows = self.source(state)
        old = rows.index(key + " · архив")
        self.search(key, old)
        for errors, lines in enumerate((2, 1), 1):
            if lines == 1:
                self.pick(name)
                self.goto(start + 1)
            rejected = self.paste(dest, lines)
            self.assertEqual((0, errors, original), (rejected["solved"], rejected["errors"],
                                                     editor.current_window(rejected)["body"]))
        self.pick(name)
        self.goto(start + 1)
        self.assertEqual(1, self.paste(dest)["solved"])
        undone = self.keys("LCtrl+Z")
        self.assertEqual((0, original), (undone["solved"], editor.current_window(undone)["body"]))
        self.assertEqual(0, self.keys("LCtrl+S")["solved"])

    def test_alternative_navigation_completes_without_search_credit(self):
        for method in ("search", "line"):
            with self.subTest(method=method):
                state = self.start_card(practice=True)
                for _ in range(2):
                    _, dest, key, index, _ = self.source(state)
                    if method == "search":
                        self.search(key, index)
                    else:
                        self.goto(index + 1)
                    state = self.paste(dest)
                self.assertEqual((2, 0), (state["solved"], state["errors"]))
                practice = self.engine.call("selection-finish")["practice"]
                self.assertFalse(practice["saveError"])
                skills = {s["id"]: s["independent"] for s in practice["skills"]}
                self.assertEqual((2, 2, 2), tuple(skills[k] for k in ("transfer", "select", "copy")))
                self.assertEqual(2 if method == "search" else 0, skills.get("search", 0))
