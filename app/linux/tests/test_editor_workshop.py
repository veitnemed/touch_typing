"""Black-box checks shared with the native keyboard walkthrough."""
import ast
import re
import json
from pathlib import Path
import subprocess
import tempfile

from diagnostic_gestures import diagnostic_gestures
import sys
from types import ModuleType
from unittest.mock import Mock, patch
from xml.etree import ElementTree

from platform_linux import EngineError
from test_selection_live import EditorCase, script_output


LESSONS = ("selection-tabs", "run-cells", "definitions", "comments", "diagnostics", "quick-open")


def marked_document(state):
    return next((index, file) for index, file in enumerate(state['files']) if file['focusStart'] >= 0)


def navigate_mark(state, symbol=False):
    """Follow the visible tab and line marker with ordinary editor gestures."""
    target, document = marked_document(state)
    files = state['files']
    right = (target - state['active']) % len(files)
    if right:
        left = len(files) - right
        yield from ['LCtrl+PageDown' if right <= left else 'LCtrl+PageUp'] * min(right, left)
    text, caret = document['text'], document['caret']
    start, end = document['focusStart'], document['focusEnd']
    row = text.count('\n', 0, start)
    current_row = text.count('\n', 0, caret)
    last_row = text.count('\n')
    start_key, origin = min(((None, current_row), ('LCtrl+Home', 0), ('LCtrl+End', last_row)),
                            key=lambda choice: abs(row - choice[1]) + int(choice[0] is not None))
    if start_key:
        yield start_key
    delta = row - origin
    yield from ['Down' if delta > 0 else 'Up'] * abs(delta)
    already_on_line = start_key is None and not delta
    if not symbol:
        if already_on_line and document['anchor'] != caret:
            yield 'Home'
        return
    if already_on_line and start <= caret <= end:
        return
    yield 'Home'
    row_start = text.rfind('\n', 0, start) + 1
    column = row_start
    while column < start:
        # Ctrl+Right skips whitespace and one run of punctuation or one word.
        edge = column
        while text[edge].isspace():
            edge += 1
        word = text[edge].isalnum() or text[edge] == '_'
        while edge < len(text) and not text[edge].isspace() and (text[edge].isalnum() or text[edge] == '_') == word:
            edge += 1
        if edge > end:
            yield from ['Right'] * (start - column)
            break
        yield 'LCtrl+Right'
        column = edge


def gestures(state, desktop):
    """Choose the action solely from the visible project, files and task."""
    task = state["task"]
    lesson = state["lessonId"]
    if lesson == "run-cells":
        if task.startswith("Выполните"):
            yield "RCtrl+Enter"
        else:
            number, = [idx for idx, f in enumerate(state["files"], 1) if f["name"] in task]
            yield f"LAlt+{number}"
    elif lesson == "definitions":
        if task.startswith("Вернитесь"):
            yield "LAlt+Left" if desktop == "windows" else "LCtrl+LAlt+-"
        else:
            yield from navigate_mark(state, symbol=True)
            yield "F12"
    elif lesson == "comments":
        if task.startswith("Выделите"):
            yield from navigate_mark(state)
            _, target = marked_document(state)
            block = target["text"][target["focusStart"]:target["focusEnd"]]
            yield from ["LCtrl+L"] * len(block.splitlines())
        else:
            yield "RCtrl+/"
    elif lesson == "diagnostics":
        yield from diagnostic_gestures(state)
    elif lesson == "quick-open":
        if state["picker"] is None:
            yield "LCtrl+P"
        else:
            filename = re.search(r"(\w+)\.py", task).group(1)
            yield from filename.upper()[:3]
            yield "Enter"
    else:
        raise AssertionError(lesson)


class WorkshopTests(EditorCase):
    def begin(self, lesson, desktop="ubuntu", **options):
        return self.engine.call("selection-start", id=lesson, desktopProfile=desktop, verifyClock=True, **options)

    def complete_lesson(self, lesson, desktop="ubuntu", state=None):
        state = state or self.begin(lesson, desktop)
        for step in range(20):
            if step and step % 4 == 0:
                self.assertEqual(step // 4, state["completedProjects"])
                self.assertEqual(state, self.advance(30000))
                self.assertTrue(state["waitingForInput"] and state["completedProject"])
            self.assertEqual((step, step // 4 + 1, step % 4 + 1),
                             (state["solved"], state["scriptNumber"], state["part"]))
            self.assertTrue(state["objective"])
            if lesson == "run-cells":
                self.assertIsNone(state["artifact"])
            else:
                preview = state["artifact"]
                self.assertEqual(step % 4, preview["step"])
                self.assertEqual(state["scriptTitle"], preview["title"])
                self.assertTrue(preview["detail"] and preview["caption"])
            self.assertFalse(state["hint"] or state["output"])
            self.assertNotRegex(state["task"], r"Ctrl|Alt|Tab|Shift|F8|F12")
            for chord in gestures(state, desktop):
                self.advance(100)
                state = self.tap(*chord.split("+"))
            self.assertEqual(step + 1, state["solved"], (lesson, state["task"], state["feedback"]))
            final = state["completedProject"] or state
            self.assertTrue(state["completedProject"] or state["milestone"])
            if lesson != "run-cells":
                self.assertEqual(step % 4 + 1, final["artifact"]["step"])
                self.assertNotEqual(preview["detail"], final["artifact"]["detail"])
            self.assertEqual(step == 19, state["stageComplete"])
            if (step + 1) % 4 == 0:
                project = state["report"]["projects"][-1] if state["finished"] else state["completedProject"]
                self.assertEqual(final["output"], project["output"])
                self.assertEqual(final["artifact"], project["artifact"])
                if lesson != "run-cells":
                    self.assertEqual(project["output"], project["artifact"]["detail"])
                    self.assertEqual(preview["title"], project["title"])
                self.assertTrue(project["fileName"] and project["code"] and project["output"])
                self.assertFalse(any(f["focusStart"] >= 0 for f in final["files"]))
                self.check_deliverable(lesson, final, project)
        self.assertTrue(state["finished"])
        self.assertEqual(state["report"], self.engine.call("selection-result")["report"])
        self.assertEqual(state, self.tap("Enter"))
        return state["report"]

    @staticmethod
    def run_project(directory, name):
        # A training project is independent of the test harness. Its sibling
        # modules must resolve even when the parent uses PYTHONSAFEPATH.
        return subprocess.run([sys.executable, "-B", "-S", name], cwd=directory,
                              env={"PYTHONSAFEPATH": "1", "PYTHONPATH": str(directory), "PYTHONUTF8": "1"},
                              capture_output=True, text=True, timeout=5, check=True)

    def test_lesson_imports_its_siblings_but_not_the_harness(self):
        with tempfile.TemporaryDirectory(prefix="проект с пробелами ") as directory:
            root = Path(directory)
            (root / "count.py").write_text("amount = 19", encoding="utf-8")
            (root / "main.py").write_text(
                "from count import amount\nfrom importlib.util import find_spec\n"
                "print(amount, find_spec('platform_linux'), find_spec('test_selection_live'))\n",
                encoding="utf-8")
            self.assertEqual("19 None None", self.run_project(root, "main.py").stdout.strip())

    def check_deliverable(self, lesson, state, project):
        code, output, files = project["code"], project["output"], state["files"]
        if lesson == "run-cells":
            matplotlib = ModuleType("matplotlib")
            matplotlib.pyplot = Mock()
            with patch.dict(sys.modules, matplotlib=matplotlib):
                self.assertEqual(output, script_output(code))
            values = project["chart"]
            self.assertEqual(10, len(values))
            matplotlib.pyplot.plot.assert_called_once_with(values, marker="o")
            matplotlib.pyplot.axvline.assert_called_once_with(4.5, linestyle="--")
            ranges, labels = matplotlib.pyplot.xticks.call_args.args
            self.assertEqual([2, 7], ranges)
            self.assertEqual(2, len(set(labels)))
            for label in labels:
                self.assertTrue(any(label in file["text"] for file in files))
            matplotlib.pyplot.show.assert_called_once()
        elif lesson in ("definitions", "comments"):
            with tempfile.TemporaryDirectory() as directory:
                project_dir = Path(directory)
                for file in files:
                    ast.parse(file["text"])
                    (project_dir / file["name"]).write_text(file["text"], encoding="utf-8")
                result = self.run_project(directory, project["fileName"])
            self.assertEqual(output, result.stdout.strip())
        elif lesson == "quick-open":
            manifest, *sources = files
            self.assertEqual([f["name"] for f in sources], re.findall(r"^\d+\. (.+)$", manifest["text"], re.M))
            values = [ast.literal_eval(node.value) for node in ast.parse(code).body]
            self.assertEqual(output, " · ".join(values))
        elif lesson == "diagnostics":
            payload = {file['name']: json.loads(file['text']) for file in files}
            self.assertEqual(payload, json.loads(code))
            self.assertEqual(0, state['problems']['errors'])
            self.assertTrue(output)

    def test_entire_workshop_uses_separate_records_and_ten_examples_per_skill(self):
        titles = ["Перенос фрагментов", "Запуск ячеек", "Переход к определению",
                  "Комментарии в коде", "Переход к ошибке", "Поиск файла по имени"]
        for desktop in ("ubuntu", "windows"):
            catalog = self.engine.call("lab-catalog", desktopProfile=desktop)["selection"]["lessons"]
            self.assertEqual(list(LESSONS), [item["id"] for item in catalog if item["available"]])
            self.assertEqual(titles, [item["title"] for item in catalog])
            self.assertTrue(all(item["total"] == 20 for item in catalog))
            self.assertEqual(6, len({item["skill"] for item in catalog}))
            self.assertIn("Alt+←" if desktop == "windows" else "Ctrl+Alt+−", catalog[2]["shortcuts"])
        endings, scripts = set(), set()
        for index, lesson in enumerate(LESSONS[1:], 1):
            with self.subTest(id=lesson):
                titles = set()
                best_seconds = float("inf")
                for desktop in ("ubuntu", "windows"):
                    start = self.begin(lesson, desktop)
                    self.assertEqual((start["nextLesson"] or {}).get("id"), (LESSONS + (None,))[index + 1])
                    self.assertIsNone(start["report"])
                    report = self.complete_lesson(lesson, desktop, start)
                    self.assertTrue(0 < len(report["headline"]) <= 34)
                    self.assertTrue(0 < len(report["outcome"]) <= 130)
                    self.assertNotEqual(start["lessonTitle"], report["headline"])
                    endings.add(report["headline"])
                    self.assertNotIn("{0}", report["outcome"])
                    scripts.update(project["title"] for project in report["projects"])
                    self.assertEqual((100, 0, 20, 5), (report["accuracy"], report["errors"],
                                                        report["bestStreak"], report["scripts"]))
                    self.assertGreater(report["seconds"], 0)
                    self.assertAlmostEqual(sum(p["seconds"] for p in report["projects"]), report["seconds"])
                    self.assertAlmostEqual(sum(r["averageSeconds"] * r["tasks"] for r in report["byShortcut"]),
                                           report["seconds"])
                    self.assertTrue(report["saved"])
                    # The next deal can need fewer navigation keys even at
                    # the same input cadence. Compare with the prior time.
                    self.assertEqual(report["seconds"] < best_seconds, report["newRecord"])
                    best_seconds = min(report["seconds"], best_seconds)
                    self.assertEqual(best_seconds, report["best"]["seconds"])
                    titles.update(p["title"] for p in report["projects"])
                self.assertEqual(10, len(titles))
                self.assertEqual(best_seconds, self.engine.call("lab-catalog")["selection"]["lessons"][index]["best"]["seconds"])
        self.assertEqual(5, len(endings))
        self.assertEqual(50, len(scripts))
        self.assertFalse(any("вместо" in title.lower() for title in scripts))
        persisted = self.open().call("lab-catalog")["selection"]
        self.assertIsNone(persisted["best"])
        self.assertEqual(5, sum(item["best"] is not None for item in persisted["lessons"]))
        xml = self.path.read_text(encoding="utf-8-sig")
        self.assertNotRegex(xml, r"\.py|\.ipynb|<Code>|<Output>|<Projects>|<Clipboard>|<Artifact>|<Detail>")

    def test_hints_wrong_commands_freeze_and_no_accidental_repeat(self):
        for lesson in LESSONS[1:]:
            with self.subTest(id=lesson):
                state = self.begin(lesson)
                self.advance(50000)
                mistakes = {"run-cells": ("LCtrl", "Enter"), "diagnostics": (",",), "definitions": ("F12",), "comments": ("LCtrl", "/")}
                first = mistakes.get(lesson, ("F9",))
                second = mistakes.get(lesson, ("RCtrl", "F9"))
                if lesson in ("definitions", "comments", "run-cells"):
                    self.assertEqual(state, self.tap("F9"))
                for key in first:
                    wrong = self.key(key)
                self.assertFalse(wrong["hint"])
                self.assertEqual(1, self.key(key, repeat=True)["errors"])
                for key in reversed(first):
                    self.key(key, False)
                wrong = self.tap(*second)
                self.assertTrue(wrong["wrong"] and wrong["hint"] and wrong["waitingForInput"])
                self.assertEqual(state["artifact"], wrong["artifact"])
                self.assertEqual((2, 0, 0, state["files"]),
                                 (wrong["taskErrors"], wrong["solved"], wrong["seconds"], wrong["files"]))
                self.assertFalse(self.tap("F1")["hint"])
                *navigation, chord = gestures(wrong, "ubuntu")
                self.tap_route(navigation)
                for key in chord.split("+"):
                    started = self.key(key)
                self.assertEqual(1, started["solved"])
                self.assertFalse(started["wrong"] or started["taskErrors"] or started["hint"])
                self.assertEqual(started, self.key(key, repeat=True))
                self.advance(300)
                paused = self.engine.call("selection-pause")
                self.assertEqual(paused, self.advance(100000))
                self.assertEqual(paused, self.tap("Enter"))
                resumed = self.engine.call("selection-resume")
                self.assertEqual(.3, resumed["seconds"])
                self.assertEqual(resumed, self.key(key, repeat=True))
                self.assertEqual(1, self.advance(700)["seconds"])
                with self.assertRaises(EngineError):
                    self.engine.call("selection-result")
                self.engine.call("selection-leave")
                with self.assertRaises(EngineError):
                    self.engine.call("selection-state")
        self.assertFalse(self.path.exists())

    def tap_route(self, chords):
        state = self.engine.call("selection-state")
        for chord in chords:
            state = self.tap(*chord.split("+"))
        return state

    def line(self, line):
        return self.tap_route(["LCtrl+Home", *(["Down"] * line)])

    def test_only_a_complete_temporary_or_work_block_counts_as_selected(self):
        for direction in ("forward", "backward"):
            with self.subTest(direction=direction):
                state = self.begin("comments")
                _, doc = marked_document(state)
                self.line(doc["text"].count("\n", 0, doc["focusStart"]))
                self.assertEqual(0, self.tap("LShift", "Right")["solved"])
                early = self.tap("LCtrl", "/")
                self.assertEqual((0, 1, doc["text"]), (early["solved"], early["errors"], early["files"][0]["text"]))
                if direction == "forward":
                    self.tap("Home")
                    exact = self.tap("RShift", "End")
                else:
                    self.tap("End")
                    exact = self.tap("RShift", "Home")
                self.assertEqual(1, exact["solved"])
                edited = self.tap("RCtrl", "/")
                self.assertEqual(2, edited["solved"])
                doc = edited["files"][0]
                self.assertEqual(direction == "backward", doc["caret"] < doc["anchor"])
                self.assertEqual('# ', doc['text'][min(doc['caret'],doc['anchor']):][:2])

    def test_system_toggles_and_a_held_arrow_never_score_a_project(self):
        for lesson in LESSONS[1:]:
            with self.subTest(lesson=lesson):
                state = self.begin(lesson)
                for key in ("CapsLock", "ScrollLock", "NumLock"):
                    self.assertEqual(state, self.tap(key))
                for _ in range(4):
                    for chord in gestures(state, "ubuntu"):
                        state = self.tap(*chord.split("+"))
                    for key in ("CapsLock", "ScrollLock"):
                        self.assertEqual(state, self.tap(key))
                self.assertTrue(state["completedProject"])
                fresh = state
                self.assertTrue(fresh["waitingForInput"])
                self.assertEqual(fresh, self.key("Down", repeat=True))
                self.assertEqual(fresh, self.key("Down", False))
                self.assertEqual((4, 0), (fresh["solved"], fresh["errors"]))

    def test_comment_hint_follows_the_moving_end_in_both_directions(self):
        for direction in ("forward", "backward"):
            state = self.begin("comments")
            _, doc = marked_document(state)
            row = doc["text"].count("\n", 0, doc["focusStart"])
            self.line(row if direction == "forward" else row + 1)
            stroke = "Down" if direction == "forward" else "Up"
            restore = "Up" if direction == "forward" else "Down"
            self.assertEqual(1, self.tap("LShift", stroke)["solved"])
            self.tap("LShift", stroke)
            self.assertIn("Shift + ↑" if direction == "forward" else "Shift + ↓", self.tap("F1")["hint"])
            self.assertEqual(1, self.tap("LShift", restore)["solved"])
            changed = self.tap("LCtrl", "/")
            self.assertEqual(2, changed["solved"])
            for _ in range(2):
                changed = self.tap_route(gestures(changed, "ubuntu"))
            self.assertTrue(changed["completedProject"])

    def test_comments_correct_selection_after_overshoot_does_not_count_twice(self):
        state = self.begin("comments")
        self.tap_route(navigate_mark(state))
        self.tap("Home")
        self.assertEqual(1, self.tap("LShift", "Down")["solved"])
        overshoot = self.tap("LShift", "Down")
        self.assertFalse(overshoot["milestone"])
        self.assertIn("границы", overshoot["feedback"])
        wrong = self.tap("LCtrl", "/")
        self.assertEqual((1, 1), (wrong["solved"], wrong["errors"]))
        self.assertEqual(1, self.tap("LShift", "Up")["solved"])
        state = self.tap("RCtrl", "NumDivide")
        self.assertEqual(2, state["solved"])
        for _ in range(2):
            state = self.tap_route(gestures(state, "ubuntu"))
        self.assertTrue(state["completedProject"]["output"])
        self.assertEqual(1, state["completedProject"]["errors"])

    def test_definition_history_depends_on_desktop_not_host_os(self):
        for desktop in ("ubuntu", "windows"):
            old = self.begin("definitions", desktop)
            self.tap_route(navigate_mark(old, symbol=True))
            state = self.tap("F12")
            self.assertEqual(1, state["active"])
            self.assertIn(state["files"][1]["name"][:-3], old["files"][0]["text"])
            chord, other = ("LCtrl+LAlt+-", "LAlt+Left") if desktop == "ubuntu" else ("LAlt+Left", "LCtrl+LAlt+-")
            self.assertTrue(self.tap(*other.split("+"))["wrong"])
            self.assertEqual(0, self.tap(*chord.split("+"))["active"])
            self.assertEqual(2, self.engine.call("selection-state")["solved"])

    def test_back_keeps_exact_callsite_and_next_lookup_needs_a_real_move(self):
        for desktop, back in (("ubuntu", ("LCtrl", "LAlt", "-")), ("windows", ("LAlt", "Left"))):
            with self.subTest(desktop=desktop):
                start = self.begin("definitions", desktop)
                ready = self.tap_route(navigate_mark(start, symbol=True))
                origin = ready["files"][0]["caret"]
                self.assertEqual(1, self.tap("F12")["active"])
                self.tap("End")  # inspecting the definition does not edit history
                restored = self.tap(*back)
                doc = restored["files"][0]
                self.assertEqual((0, 2, origin, origin), (restored["active"], restored["solved"],
                                                          doc["caret"], doc["anchor"]))
                self.assertNotEqual(doc["focusStart"], origin)
                self.assertIn("курсор", restored["task"])
                wrong = self.tap("F12")
                self.assertTrue(wrong["wrong"])
                self.assertEqual((1, 2), (wrong["active"], wrong["solved"]))
                self.assertEqual(doc, wrong["files"][0])
                self.assertEqual(doc, self.tap(*back)["files"][0])
                self.tap("LCtrl", "Home")
                blank = self.tap("F12")
                self.assertEqual((2, 2), (blank["solved"], blank["errors"]))
                self.assertIn("строке", blank["hint"])
                ready = self.tap_route(navigate_mark(blank, symbol=True))
                self.assertIn("определению", ready["task"])
                self.assertEqual(2, ready["solved"])
                current = ready["files"][0]
                direction = "Left" if current["caret"] == current["focusEnd"] else "Right"
                location = self.tap(direction)["files"][0]["caret"]
                self.assertEqual(3, self.tap("F12")["solved"])
                complete = self.tap(*back)
                self.assertTrue(complete["completedProject"])
                self.assertEqual(location, complete["completedProject"]["files"][0]["caret"])
                self.assertEqual(2, complete["completedProject"]["errors"])

    def test_cell_focus_and_plot_are_stable_across_misses(self):
        state = self.begin("run-cells")
        self.assertFalse(state["chart"])
        self.assertEqual(state["files"], self.tap("LCtrl", "Enter")["files"])
        state = self.tap(*next(gestures(state, "ubuntu")).split("+"))
        self.assertEqual([], state["chart"])
        editing = self.tap("Enter")
        self.assertTrue(editing["notebook"]["editing"] and editing["consumesEscape"])
        self.assertFalse(editing["wrong"])
        self.assertEqual(state["errors"], editing["errors"])
        self.assertFalse(self.tap("Esc")["notebook"]["editing"])
        state = self.tap("RCtrl", "NumEnter")
        self.assertEqual(5, len(state["chart"]))
        self.assertEqual(state["chart"], self.tap("RCtrl", "Enter")["chart"])
        self.tap(*next(gestures(state, "ubuntu")).split("+"))
        self.assertEqual(10, len(self.tap("LCtrl", "Enter")["completedProject"]["chart"]))

    def test_wrong_notebook_switch_is_visible_but_cannot_run_in_place_of_the_target(self):
        for second in (False, True):
            with self.subTest(second=second):
                state = self.begin("run-cells")
                if second:
                    self.tap(*next(gestures(state, "ubuntu")).split("+"))
                    state = self.tap("RCtrl", "Enter")
                chord = next(gestures(state, "ubuntu")).split("+")
                target = int(chord[1]) - 1
                wrong = next(i for i in range(4) if i not in (target, state["active"]))
                switched = self.tap("RAlt", str(wrong + 1))
                self.assertEqual((wrong, state["solved"], True), (switched["active"], switched["solved"], switched["wrong"]))
                self.assertEqual(state["chart"], switched["chart"])
                self.assertTrue(self.tap("LCtrl", "Enter")["wrong"])
                opened = self.tap(*chord)
                self.assertEqual((target, state["solved"] + 1), (opened["active"], opened["solved"]))
                lost = self.tap("LAlt", str(wrong + 1))
                self.assertEqual(wrong, lost["active"])
                self.assertIn("Откройте", lost["task"])
                self.assertEqual(state["chart"], self.tap("LCtrl", "Enter")["chart"])
                back = self.tap(*chord)
                self.assertFalse(back["wrong"])
                self.assertEqual(opened["solved"], back["solved"])
                self.assertEqual(target, back["active"])
                self.assertIn("Выполните", back["task"])
                finished = self.tap("LCtrl", "Enter")
                self.assertEqual(10 if second else 5, len((finished["completedProject"] or finished)["chart"]))
                self.assertEqual(state["solved"] + 2, finished["solved"])

    def test_search_advice_counts_failures_across_files_instead_of_filename_hints(self):
        state = self.begin("quick-open")
        for index in range(10):
            state = self.tap("LCtrl", "P")
            if index in (1, 2, 3):
                self.assertEqual(-1, self.tap("Q")["picker"]["selected"])
                self.assertTrue(self.tap("Enter")["wrong"])
                self.tap("LCtrl", "Backspace")
            sequence = list(gestures(state, "ubuntu"))
            for key in sequence[:-1]:
                self.tap(key)
            if index == 0:
                self.tap("Down")
                for _ in range(2):
                    self.assertTrue(self.tap("Enter")["wrong"])
                self.tap("Up")
            state = self.tap(sequence[-1])
            self.assertEqual(2 * (index + 1), state["solved"])
        self.assertEqual(5, state["report"]["errors"])
        self.assertIn("пуст", state["report"]["advice"])
        self.assertNotIn(".py", state["report"]["advice"])

    def test_quick_open_corrects_a_query_that_excludes_the_target(self):
        self.begin("quick-open")
        picker = self.tap("LCtrl", "P")
        target = re.search(r"(\w+)\.py", picker["task"]).group(1)
        self.tap("Q")
        empty = self.tap("Q")
        self.assertIn("запрос", empty["task"])
        self.assertIn("Backspace", self.tap("F1")["hint"])
        self.tap("RCtrl", "Backspace")
        for letter in target[:3].upper():
            valid = self.tap(letter)
        self.assertNotIn("Backspace", valid["hint"])
        self.assertEqual(2, self.tap("Enter")["solved"])

    def test_quick_open_closing_search_never_advances_or_destroys_query_on_error(self):
        start = self.begin("quick-open")
        open_state = self.tap("LCtrl", "P")
        self.assertEqual(0, open_state["picker"]["selected"])
        wrong = self.tap("Enter")
        self.assertTrue(wrong["wrong"])
        self.assertEqual(start["files"], wrong["files"])
        self.assertEqual(1, self.tap("Down")["picker"]["selected"])
        self.assertEqual(0, self.tap("Up")["picker"]["selected"])
        for _ in range(80):
            state = self.tap("Q")
        self.assertEqual({"items": [], "selected": -1, "query": "q"*64}, state["picker"])
        self.assertEqual(state["picker"], self.tap("Up")["picker"])
        self.assertTrue(self.tap("Enter")["wrong"])
        self.assertEqual(63, len(self.key("Backspace")["picker"]["query"]))
        self.assertEqual(62, len(self.key("Backspace", repeat=True)["picker"]["query"]))
        self.key("Backspace", False)
        self.assertEqual("", self.tap("RCtrl", "Backspace")["picker"]["query"])
        self.assertIsNone(self.tap("Esc")["picker"])
        self.assertEqual(1, self.tap("LCtrl", "P")["solved"])
        self.assertEqual(1, self.tap("LCtrl", "P")["picker"]["selected"])
        for gesture in gestures(open_state, "ubuntu"):
            state = self.tap(*gesture.split("+"))
        self.assertEqual((2, None, 2), (state["solved"], state["picker"], len(state["files"])))
        self.assertEqual(start["files"][0], state["files"][0])

    def native_key(self, key, character, shift=False):
        if shift:
            self.key("LShift")
        self.engine.call("selection-key", key=key, character=character, pressed=True)
        state = self.key(key, False)
        return self.key("LShift", False) if shift else state

    def test_layout_controls_text_but_shortcuts_remain_physical(self):
        for desktop in ("ubuntu", "windows"):
            self.begin("diagnostics", desktop)
            marked = self.tap("F8")
            for key, text, shifted in [(",", "б", False), ("/", "?", True), (",", "<", True),
                                       (",", "", False), (",", ",,", False)]:
                state = self.native_key(key, text, shifted)
                self.assertEqual(marked["files"], state["files"])
                if len(text) == 1:
                    self.assertTrue(state["wrong"])
            self.assertEqual(2, self.native_key("/", ",", True)["solved"])
            self.tap("F8")
            self.tap("LCtrl", "Home")
            self.tap("F8")
            self.assertTrue(self.native_key(",", ",")["completedProject"])

            self.begin("quick-open", desktop)
            self.key("LCtrl")
            self.native_key("P", "з")
            self.key("LCtrl", False)
            state = self.native_key("1", "!", True)
            self.assertEqual("!", state["picker"]["query"])
            state = self.native_key(".", ">", True)
            self.assertEqual("!>", state["picker"]["query"])
            self.assertEqual([], state["picker"]["items"])
            self.tap("LCtrl", "Backspace")
            stem = re.search(r"(\w+)\.py", state["task"]).group(1)
            mapping = str.maketrans("qwertyuiopasdfghjklzxcvbnm", "йцукенгшщзфывапролдячсмить")
            for letter in stem[:3]:
                state = self.native_key(letter.upper(), letter.translate(mapping))
            self.assertEqual(stem[:3].translate(mapping), state["picker"]["query"])
            self.assertEqual(stem + ".py", state["picker"]["items"][0])
            self.assertEqual(2, self.tap("Enter")["solved"])

    def test_search_requires_a_fragment_and_keeps_real_shifted_keys(self):
        start = self.begin("quick-open")
        prefix = re.search(r"\w+\.py", start["task"]).group()[:3]
        self.tap("LCtrl", "P")
        self.tap("LShift", "1")
        self.assertEqual("!>", self.tap("LShift", ".")["picker"]["query"])
        self.tap("LCtrl", "Backspace")
        for query in (".py", prefix[:1], prefix):
            for letter in query:
                state = self.tap(letter.upper())
            state = self.tap("Enter")
            if query == prefix:
                self.assertEqual(2, state["solved"])
                self.assertIsNone(state["picker"])
            else:
                self.assertEqual((1, query), (state["solved"], state["picker"]["query"]))
                self.tap("LCtrl", "Backspace")

    def test_diagnostics_only_change_the_intended_text_in_each_file(self):
        start = self.begin("diagnostics")
        self.assertEqual(start["files"], self.tap(",")["files"])
        for index in range(2):
            new = self.tap("F8")
            if index:
                self.tap("LCtrl", "Home")
                new = self.tap("F8")
            doc = new["files"][new["active"]]
            text, pos = doc["text"], doc["caret"]
            with self.assertRaises(json.JSONDecodeError):
                json.loads(text)
            self.assertIn(f'Строка {text.count(chr(10), 0, pos) + 1}', new["milestone"])
            self.assertTrue(self.tap("LShift", "/")["wrong"])
            fixed = self.native_key("/", ",", True) if not index else self.tap(",")
            changed = (fixed["completedProject"] or fixed)["files"][new["active"]]["text"]
            self.assertEqual(text[:pos] + "," + text[pos:], changed)
            self.assertIsInstance(json.loads(changed), dict)
        self.assertTrue(fixed["completedProject"])

    def test_records_are_merged_across_processes_and_retry_is_idempotent(self):
        other = self.open()
        self.begin("diagnostics")
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        result = self.complete_lesson("diagnostics")
        self.assertFalse(result["saved"])
        self.path.rmdir()
        saved = self.engine.call("selection-result")["report"]
        self.assertTrue(saved["saved"] and saved["newRecord"])
        self.assertEqual(saved, self.engine.call("selection-result")["report"])
        self.engine = other
        self.complete_lesson("definitions")
        items = ElementTree.parse(self.path).findall("./EditorLessonBests/EditorLessonRecord")
        self.assertEqual({"definitions", "diagnostics-problems"}, {entry.findtext("Lesson") for entry in items})
        self.assertEqual(2, len(items))

    def test_tab_order_uses_all_positions_and_varies_without_repeated_jumps(self):
        sequences = set()
        for seed in range(10):
            state = self.begin("run-cells", seed=seed)
            tabs = []
            for _ in range(10):
                before = state["active"]
                state = self.tap(*next(gestures(state, "ubuntu")).split("+"))
                self.assertNotEqual(before, state["active"])
                tabs.append(state["active"])
                selected = state["files"][state["active"]]["text"]
                values = ast.literal_eval(ast.parse(selected).body[0].value)
                chart = state["chart"]
                state = self.tap("LCtrl", "Enter")
                self.assertEqual(chart + values, (state["completedProject"] or state)["chart"])
            self.assertTrue(all(i != j for i, j in zip(tabs, tabs[1:])))
            self.assertEqual([2, 2, 3, 3], sorted(tabs.count(i) for i in range(4)))
            sequences.add(tuple(tabs))
        self.assertGreater(len(sequences), 5)

    def test_new_project_does_not_time_reading_even_after_a_pause(self):
        state = self.begin("diagnostics")
        for index, key in enumerate(("F8", ",", "F8", ",")):
            self.advance(1000)
            if index == 3:
                self.tap("LCtrl", "Home")
                self.tap("F8")
            state = self.tap(key)
        self.assertEqual(3, state["seconds"])
        self.assertEqual(1, state["completedProjects"])
        self.assertTrue(state["waitingForInput"])
        self.advance(10000)
        self.engine.call("selection-pause")
        self.engine.call("selection-resume")
        self.assertEqual(3, self.advance(45000)["seconds"])
        self.assertFalse(self.tap("LCtrl", "LShift", "M")["waitingForInput"])
        self.assertEqual(4, self.advance(1000)["seconds"])

    def test_search_is_not_a_fixed_number_of_down_keys_and_ctrl_esc_closes(self):
        positions = set()
        for seed in range(12):
            state = self.begin("quick-open", seed=seed)
            target = re.search(r"\w+\.py", state["task"]).group()
            self.key("LCtrl")
            self.tap("P")
            self.assertIsNone(self.tap("Esc")["picker"])
            self.key("LCtrl", False)
            state = self.tap("RCtrl", "P")
            self.assertEqual(1, state["solved"])
            seen = set()
            for index in range(16):
                picker = state["picker"]
                name = picker["items"][picker["selected"]]
                if name == target:
                    positions.add(index)
                    blocked = self.tap("Enter")
                    self.assertEqual(1, blocked["solved"])
                    self.assertEqual(state["picker"], blocked["picker"])
                    self.assertIn("имени", blocked["feedback"])
                    for letter in target[:3].upper():
                        self.tap(letter)
                    self.assertEqual(2, self.tap("Enter")["solved"])
                    break
                self.assertNotIn(name, seen)
                seen.add(name)
                state = self.tap("Down")
            else:
                self.fail("target missing from picker")
        self.assertNotIn(0, positions)
        self.assertGreater(len(positions), 3)

    def test_shuffled_bag_boundary_does_not_repeat_last_project(self):
        prior = None
        for _ in range(5):
            projects = self.complete_lesson("diagnostics")["projects"]
            titles = [p["title"] for p in projects]
            self.assertEqual(5, len(set(titles)))
            self.assertNotEqual(prior, titles[0])
            prior = titles[-1]

    def test_lightweight_menu_matches_full_catalog_without_old_exercise_payloads(self):
        for desktop in ("ubuntu", "windows"):
            summary = self.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)
            full = self.engine.call("lab-catalog", desktopProfile=desktop)
            self.assertEqual(full["selection"], summary["selection"])
            self.assertEqual([m for m in full["missions"] if m["app"] == "code"], summary["missions"])
            self.assertEqual(len(full["classes"]), len(summary["classes"]))
            for course, item in zip(full["classes"], summary["classes"]):
                for key in ("title", "id", "available", "description"):
                    self.assertEqual(course[key], item[key])
                self.assertEqual([], item["shortcuts"])
            self.assertTrue(any(c["shortcuts"] for c in full["classes"]))
            self.assertFalse(summary["recommendations"])
