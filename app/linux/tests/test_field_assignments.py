"""Exercise Live through its public, keyboard-only client protocol.

The navigation loop uses the same prompts (including F1) as the learner.
Dedicated routes below make decisions from the data instead of the hints.
"""
import ast
from catalog_expectations import assignment_count
import os
import re
from unittest.mock import patch

from platform_linux import EngineError
from test_selection_live import EditorCase
from test_night_express import RU_KEYS


def labels(text):
    for char in text:
        if char == " ":
            yield "Space"
        elif char == ":":
            yield "LShift+;"
        elif char == "_":
            yield "LShift+-"
        elif char.isupper():
            yield "LShift+" + char
        else:
            yield char.upper()


def change_meta(state):
    return re.match(r"Сверьте «([^»]+)» в ([^ ]+)\. (?:Укажите новый зал|Впишите новый вход|Исправьте время доставки)", state["task"])


def workspace_page_keys(state, target):
    """Reach a zero-based workspace page through the controller's fallback."""
    count = len(state["tabs"])
    assert 0 <= target < count, (target, state["tabs"])
    distance = (target - state["active"]) % count
    if distance > count // 2:
        return ["LCtrl+LAlt+PageUp"] * (count - distance)
    return ["LCtrl+LAlt+PageDown"] * distance


def file_page_keys(state, number):
    """Use a local Files tab when this window owns it, otherwise change windows."""
    target = number - 1
    if target == state["active"]:
        return []
    window = next(window for window in state["scene"]["windows"] if window["active"])
    if not state["windows"]:
        for index, tab in enumerate((window.get("fieldPage") or {}).get("tabs", []), 1):
            if tab["index"] == target:
                return [f"LAlt+{index}"]
    return workspace_page_keys(state, target)


def file_page(case, number, *sequence):
    """Navigate the fixture to a file view before testing its own operations."""
    state = case.engine.call("selection-state")
    keys = file_page_keys(state, number)
    if keys:
        state = case.keys(*keys)
    case.assertEqual(number - 1, state["active"], (state["task"], state["feedback"], keys))
    return case.keys(*sequence) if sequence else state


def change_window_keys(state, title):
    target = next(i for i, tab in enumerate(state["tabs"]) if tab["title"] == title)
    return workspace_page_keys(state, target)


def guided_change(state, lookup, source):
    active = next(window["fieldPage"] for window in state["scene"]["windows"] if window["active"])
    document = next(window["fieldPage"] for window in state["scene"]["windows"]
                    if (window.get("fieldPage") or {}).get("title") == source)
    matching = [(i, row[0]) for i, row in enumerate(document["rows"]) if row[0].startswith(lookup + ":")]
    (position, row), = matching
    if document["cursor"] != position:
        if active["title"] != source:
            return change_window_keys(state, source)
        if state["field"] == "find":
            return ["F3"]
        return ["LCtrl+F", "LCtrl+A", "Query:" + lookup.rsplit("№", 1)[-1]]
    if active["title"] == source and state["field"] == "find":
        return ["Esc"]
    mail = next(tab["title"] for tab in state["tabs"] if tab["kind"] == "workday")
    if active["title"] != mail:
        return change_window_keys(state, mail)
    body = active["mail"]
    current = body["lines"][body["editLine"]]
    if current and abs(body["start"] - body["end"]) != len(current):
        return ["LCtrl+A"]
    value = row.split("Действует: ", 1)[1].split(".", 1)[0]
    return ["Query:" + value, "LCtrl+S"]


def guided(state):
    """Plan one short run of keys from what is visible in the viewport."""
    hint, task = state["hint"], state["task"]
    if (change := change_meta(state)) is not None:
        if hint.startswith("Ctrl+S — сохранить черновик"):
            return ["LCtrl+S"]
        return guided_change(state, *change.groups())
    if not hint:
        return ["F1"]
    if state["field"] in ("tabs", "history") and hint.startswith("Введите "):
        confirm = "Tab" if state["field"] == "history" else "Enter"
        return ["LCtrl+A", *labels(hint.split()[1]), confirm]
    if hint.startswith("Ctrl+Shift+A"):
        return ["LCtrl+LShift+A"]
    if state["field"] == "quick":
        return [*labels(state["cue"]["focus"]), "Enter"]
    if hint.startswith(("Alt+↑", "Alt+↓")):
        return ["LAlt+" + ("Up" if "↑" in hint else "Down")]
    if hint.startswith("↓ —"):
        return ["Down"]
    if hint.startswith("↑ —"):
        return ["Up"]
    if state["field"] == "confirm":
        return ["Enter"]
    if state["field"] in ("folder", "rename"):
        value = task.rstrip(".").split()[-1]
        return ["LCtrl+A", *labels(value), "Enter"]
    switch = re.match(r"Alt\+(Shift\+)?Tab(?: ×(\d+))? — открыть", hint)
    if switch:
        return ["LAlt+" + ("LShift+" if switch[1] else "") + "Tab" * int(switch[2] or 1)]
    go = re.search(r"(Alt|Ctrl)\+([1-9]) — открыть", hint)
    if go:
        return ["L" + go[1] + "+" + go[2]]
    if state["field"] == "address":
        if hint.startswith("Esc —"):
            return ["Esc"]
        if hint.startswith("Ctrl+A —"):
            return ["LCtrl+A"]
        if hint.startswith("Ctrl+L — выделить адрес"):
            return ["LCtrl+L"]
        if hint.startswith("Ctrl+V"):
            return ["LCtrl+V"]
        if hint.startswith("Enter — проверить"):
            return ["Enter"]
        if "скопировать" in hint:
            return ["LCtrl+C"]
        return ["LCtrl+A", *labels(task.split()[-1]), "Enter"]
    # Search by visible content and compare nearby entries. The translation
    # travels with each key, exactly as with a non-English input method.
    if hint.startswith("Ctrl+F — найти «"):
        return ["LCtrl+F", "LCtrl+A", "Query:" + hint.split("«")[1].split("»")[0]]
    if state["field"] == "find" and hint.startswith("Esc —"):
        return ["Esc"]
    if state["field"] == "find" and hint.startswith(("Введите «", "Ctrl+A — выделите запрос")):
        return ["LCtrl+A", "Query:" + hint.split("«")[1].split("»")[0]]
    if "Поможет сортировка" in task and hint.startswith(("Параметры вида", "Alt+V —")):
        # Sorting is optional. This keyboard-only route compares visible data
        # even when the OS profile offers the sort command in a pointer menu.
        use_size = "по размеру" in task
        pick = min if any(word in task for word in ("самый маленький", "самый ранний")) else max
        index = pick(range(len(state["rows"])), key=lambda i: int(state["rows"][i][2].split()[0])
                     if use_size else state["rows"][i][1])
        return ["Home"] + ["Down"] * index
    if "к строке " in hint or "Выберите строку" in hint:
        line = int(re.search(r"строк[еу] (\d+)", hint)[1])
        if "Ctrl+G" in hint:
            return ["LCtrl+G", *labels(str(line)), "Enter"]
        return ["Home"] + ["Down"] * (line-1)
    if "поиск" in hint or "найти фрагмент" in hint:
        return ["F1"]
    if hint.startswith("Shift+↓"):
        return ["LShift+Down"]
    if hint.startswith("Ctrl+L — выделить строку"):
        return ["LCtrl+L", "LCtrl+C"]
    if hint.startswith("Ctrl+Alt+−"):
        return ["LCtrl+LAlt+-"]
    if hint.startswith("End · Ctrl+←"):
        return ["End", "LCtrl+Left", "LCtrl+Left"]
    if hint.startswith("Alt+←"):
        return ["LAlt+Left"]
    return [hint.split(" — ")[0].replace("Ctrl+", "LCtrl+").replace("Shift+", "LShift+")]


class FieldAssignments(EditorCase):
    def begin(self, name, platform="ubuntu", seed=13):
        return self.engine.call("selection-start", id="field-" + name, desktopProfile=platform,
                                seed=seed, verifyClock=True)

    def gesture(self, name):
        if name.startswith("Query:"):
            for char in name[6:].lower():
                key = "Space" if char == " " else RU_KEYS.get(char, char.upper())
                self.engine.call("selection-key", key=key, character=char, pressed=True, repeat=False)
                state = self.key(key, False)
            return state
        if name.startswith("LAlt+TabTab"):
            self.key("LAlt")
            for _ in range(name.count("Tab")):
                self.tap("Tab")
            return self.key("LAlt", False)
        return self.tap(*name.split("+"))

    def keys(self, *sequence):
        for name in sequence:
            state = self.gesture(name)
        return state

    def replay(self, state, *, minimum=3):
        trace = []
        for _ in range(120):
            if state["finished"]:
                self.assertEqual(state["solved"], state["total"])
                self.assertGreaterEqual(len(trace), minimum)
                self.assertAlmostEqual(100 * state["solved"] / (state["solved"] + state["errors"]), state["accuracy"])
                self.assertTrue(state["saved"])
                self.assertFalse(state.get("saveError"))
                self.assertTrue(state["feedback"])
                return state
            sequence = guided(state)
            trace.append((state["task"], state["hint"], sequence))
            self.advance(275)
            errors = state["errors"]
            state = self.keys(*sequence)
            self.assertEqual(errors, state["errors"], (trace[-4:], state["feedback"]))
        self.fail(f"No progress: {trace[-6:]}")

    def test_solve_every_mission_both_profiles_by_keyboard(self):
        for desktop in ("ubuntu", "windows"):
            catalog = self.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)
            self.assertEqual([desktop, "chrome", "code", "terminal", "workday", "circle"],
                             [app["id"] for app in catalog["classes"]])
            for app in catalog["classes"]:
                assignments = app["assignments"]
                expected = assignment_count(app["id"])
                self.assertEqual(expected, len(assignments))
                self.assertEqual(expected, len(set(row["id"] for row in assignments)))
                self.assertEqual(expected, len(set(row["title"] for row in assignments)))
                if app["id"] == "code":
                    self.assertEqual("night-express", assignments[0]["id"])
                for spec in assignments:
                    self.assertTrue(spec["available"] and spec["description"])
                    if spec["id"] == "night-express" or app["id"] == "terminal":
                        continue  # These have separate suites.
                    with self.subTest(desktop=desktop, mission=spec["id"]):
                        name = spec["id"].removeprefix("field-")
                        start = self.begin(name, desktop)
                        self.assertEqual(start["app"], app["id"])
                        self.assertEqual(start["lessonTitle"], spec["title"])
                        self.assertEqual(start["total"], spec["total"])
                        self.assertTrue(start["waitingForInput"])
                        result = self.replay(start, minimum=spec["total"] * (1 if name == "code-07" else 2))
                        self.assertGreater(result["seconds"], 0)
                        if app["id"] == "code" and name not in ("code-02", "code-04"):
                            self.assertIsNone(result.get("notebook"))
                            self.assertTrue(all("•" not in tab["title"] for tab in result["tabs"]))
                        if name in ("code-02", "code-04"):
                            book = result["notebook"]
                            self.assertEqual(book["count"]-1, book["selected"])
                            for i, cell in enumerate(book["cells"], 1):
                                self.assertEqual(i, cell["execution"])
                                self.assertEqual("success", cell["status"])
                                syntax = ast.parse(cell["code"])
                                prints = any(isinstance(expr, ast.Call) and isinstance(expr.func, ast.Name)
                                             and expr.func.id == "print" for expr in ast.walk(syntax))
                                self.assertEqual(prints, bool(cell["output"]))
                                self.assertFalse(cell["stale"])
                        self.assertEqual(result, self.tap("Enter"))
                        again = self.begin(name, desktop, seed=41)
                        self.assertNotEqual(start["session"], again["session"])
                        self.assertNotEqual((start["heading"], start["task"]), (again["heading"], again["task"]))
                        self.replay(again)
            reopened = self.open().call("lab-catalog", desktopProfile=desktop, menuOnly=True)
            for app in reopened["classes"]:
                for spec in app["assignments"]:
                    if app["id"] != "terminal" and spec["id"] != "night-express":
                        self.assertEqual(100, spec["best"]["accuracy"], spec)

    def test_chrome_chooses_broadcast_and_screen_group_by_criteria(self):
        for seed in range(16):
            first = self.begin("chrome-01", seed=seed)
            movie, hour = re.search(r"· «([^»]+)» после (\d+):00", first["task"]).groups()
            shows = self.gesture("LCtrl+2")["rows"]
            valid = next(i for i, row in enumerate(shows) if row[1] == movie and int(row[2][:2]) >= int(hour))
            wrong = next(i for i, row in enumerate(shows) if row[1] == movie and i != valid)
            for i in [wrong, valid]:
                self.keys("Home", *(["Down"]*i), "Enter", "LCtrl+L")
                link = self.gesture("LCtrl+C")["clipboard"]
                self.assertTrue(link.endswith(shows[i][0].lower()))
                pending = self.keys("LCtrl+1", "LCtrl+V")
                self.assertEqual(0, pending["solved"])
                check = self.tap("Enter")
                self.assertEqual(1, check["errors"])
                if i == wrong:
                    self.assertTrue(check["failed"])
                    self.assertEqual(0, check["solved"])
                    self.keys("LCtrl+2", "LAlt+Left")
            self.assertEqual(1, check["solved"])
            self.assertIn(shows[valid][0], check["rows"][0][1])
            group, count = re.search(r"· «([^»]+)», минимум (\d+) экранов", check["task"]).groups()
            rows = self.gesture("LCtrl+3")["rows"]
            index = next(i for i, r in enumerate(rows) if r[1] == group and int(r[2].split()[-1]) >= int(count))
            review = self.keys(*(["Down"]*index), "LCtrl+C", "LCtrl+1", "LCtrl+V", "Enter")
            self.assertEqual((2, 2), (review["solved"], review["cue"]["phase"]))
            self.assertNotIn("Без звука", review["task"])
            finish = self.replay(review)
            self.assertTrue(finish["finished"] and finish["saved"])
            self.assertIn(movie, finish["feedback"])
            self.assertIn(shows[valid][2], finish["feedback"])

    def test_real_file_transfer_and_rename_preserve_original(self):
        for desktop in ("ubuntu", "windows"):
            self.begin(desktop + "-03", desktop)
            source = file_page(self, 2)
            ticket = re.search("№(\\d+)", source["task"])[1]
            versions = [i for i, row in enumerate(source["rows"]) if ticket in row[0]]
            self.assertEqual(2, len(versions))
            self.keys(*(["Down"]*versions[0]), "LCtrl+C")
            wrong = file_page(self, 1, "LCtrl+V")
            self.assertEqual(0, wrong["solved"])
            self.assertFalse(wrong["rows"])
            file_page(self, 2, "Down", "LCtrl+C")
            copied = file_page(self, 1, "LCtrl+V")
            self.assertEqual(1, copied["solved"])
            failed = self.keys("F2", *labels("outside"), "Enter")
            self.assertTrue(failed["failed"])
            self.assertEqual(copied["rows"], failed["rows"])
            renamed = self.keys("LCtrl+A", *labels("final-" + ticket), "Enter")
            self.assertEqual(2, renamed["solved"])
            self.assertTrue(renamed["rows"][0][0].startswith("final-"))
            original = file_page(self, 2)
            self.assertEqual(source["rows"], original["rows"])
            self.replay(original)

    def test_no_partial_moves_stale_clipboard_or_phantom_undo(self):
        start = self.begin("ubuntu-02")
        second = self.keys("LAlt+3", "LCtrl+F", *labels(start["task"].rstrip(".").split()[-1]),
                           "Esc", "LCtrl+C", "LAlt+1", "LCtrl+V")
        self.assertEqual(1, second["solved"])
        ticket = re.search(r"номером (\d+)", second["task"])[1]
        source = self.keys("LAlt+2", "LCtrl+F", *labels(ticket), "Esc")
        failed = self.keys("LCtrl+X", "LAlt+1", "LCtrl+V")
        self.assertTrue(failed["failed"])
        self.assertEqual(1, len(failed["rows"]))
        back = self.keys("LAlt+2", "LCtrl+Z")
        self.assertEqual(source["rows"], back["rows"])
        success = self.keys("LShift+Down", "LShift+Down", "LCtrl+X", "LAlt+1", "LCtrl+V")
        self.assertEqual(4, len(success["rows"]))
        self.assertFalse(success["clipboard"])
        moved = self.gesture("LAlt+2")
        self.assertEqual(len(back["rows"])-3, len(moved["rows"]))
        self.assertFalse(any(ticket in row[0] for row in moved["rows"]))
        self.replay(moved)
        restore = self.begin("windows-06", "windows")
        filename = restore["task"].rstrip(".").split()[-1]
        confirmation = file_page(self, 2, "LCtrl+F", *labels(filename), "Esc", "Delete")
        self.assertEqual("confirm", confirmation["field"])
        self.assertEqual(confirmation["rows"], self.tap("Esc")["rows"])
        self.replay(self.engine.call("selection-state"))

    def test_go_to_line_keeps_physical_digits_after_focus_without_leaking_into_search(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin("code-02", desktop)
                self.assertEqual("line", self.keys("LAlt+2", "LCtrl+G")["field"])
                self.assertEqual("", self.engine.call("selection-state")["input"])
                def translated(key, value=""):
                    self.engine.call("selection-key", key=key, pressed=True, repeat=False, character=value)
                    return self.key(key, False)
                self.assertEqual("", translated("A")["input"])
                self.key("LShift")
                self.assertEqual("", translated("1")["input"])
                self.key("LShift", False)
                self.assertEqual("1", translated("1")["input"])
                state = translated("0")
                self.assertEqual("10", state["input"])
                active = next(w for w in state["scene"]["windows"] if w["active"])
                self.assertEqual("10", active["fieldPage"]["input"])
                self.assertEqual("10", active["input"])
                self.assertEqual(9, self.tap("Enter")["cursor"])
                self.keys("LCtrl+G")
                self.assertEqual("4", translated("6", "4")["input"])
                self.keys("Esc", "LCtrl+F")
                self.assertEqual("", translated("6")["input"])

    def test_search_line_limits_mru_pause_records_and_invalid_ids(self):
        start = self.begin("code-02")
        self.advance(9000)
        self.assertTrue(self.tap("F1")["waitingForInput"])
        self.assertEqual(0, self.tap("F1")["seconds"])
        self.keys("LCtrl+P", *labels("panel"), "Enter")
        self.assertEqual(1, self.engine.call("selection-state")["active"])
        self.advance(2000)
        self.assertEqual("line", self.keys("LCtrl+G", *labels("999999999999"), "Enter")["field"])
        row = self.keys("LCtrl+A", "5", "Enter")
        self.assertEqual(4, row["cursor"])
        self.key("LCtrl")
        preview = self.key("Tab")
        self.assertIsNotNone(preview["switcher"])
        self.assertEqual(1, self.tap("Esc")["active"])
        self.key("Tab", False)
        self.key("LCtrl", False)
        self.key("RCtrl")
        self.tap("Tab")
        paused = self.engine.call("selection-pause")
        self.assertIsNone(paused["switcher"])
        self.assertTrue(paused["paused"])
        self.assertEqual(2, self.advance(18000)["seconds"])
        self.assertEqual(paused, self.tap("Enter"))
        self.engine.call("selection-resume")
        self.assertEqual(2, self.advance(0)["seconds"])
        self.key("RCtrl", False)
        self.assertEqual(1, self.key("Tab", repeat=True)["active"])
        self.key("Tab", False)
        self.assertEqual(0, self.gesture("LCtrl+Tab")["active"])
        self.assertEqual(1, self.gesture("LCtrl+Tab")["active"])
        with self.assertRaises(EngineError):
            self.engine.call("selection-result")
        for incompatible in ("field-windows-01", "field-code-01", "field-chrome-00", "field-circle-11",
                             "field-code-2", "field-chrome-01-extra", "field-"):
            with self.assertRaises(EngineError):
                self.engine.call("selection-start", id=incompatible, desktopProfile="ubuntu")
        self.assertEqual(start["session"], self.engine.call("selection-state")["session"])

    def test_production_restart_clears_state_and_ignores_test_seed(self):
        with patch.dict(os.environ, XDG_DATA_HOME=str(self.data)):
            engine = self.open(False)
            previous = ""
            for _ in range(10):
                data = engine.call("selection-start", id="field-workday-01", seed=13, verifyClock=True)
                self.assertNotEqual(previous, data["heading"])
                previous = data["heading"]
                self.assertEqual("", data["clipboard"])
                self.assertFalse(data["finished"])
            with self.assertRaises(EngineError):
                engine.call("selection-test-clock", milliseconds=20)

    def test_notebook_keeps_rejected_source_until_corrected_and_reviews_success(self):
        state = self.begin("code-02")
        ticket = re.search(r"panel_(\d+)", state["task"])[1]
        self.assertEqual(7, state["notebook"]["count"])
        bad = self.keys("LAlt+2", "Home", "LCtrl+L", "LCtrl+C", "LCtrl+Tab", "Enter", "LCtrl+V")
        self.assertEqual("idle", bad["notebook"]["cells"][0]["status"])
        bad = self.gesture("LCtrl+Enter")
        self.assertEqual("error", bad["notebook"]["cells"][0]["status"])
        self.assertEqual(1, bad["errors"])
        self.assertTrue(bad["clipboard"])
        self.assertEqual(0, bad["solved"])
        good = self.keys("LCtrl+Tab", "LCtrl+F", *labels("panel_"+ticket), "Esc", "LCtrl+L", "LCtrl+C", "LCtrl+Tab",
                         "Enter", "LCtrl+A", "LCtrl+V")
        self.assertTrue(good["notebook"]["cells"][0]["stale"])
        self.assertEqual(good["clipboard"], good["notebook"]["cells"][0]["code"])
        self.assertTrue(good["notebook"]["editing"])
        ok = self.gesture("LCtrl+Enter")
        self.assertEqual(0, ok["notebook"]["selected"])
        self.assertEqual(2, ok["notebook"]["cells"][0]["execution"])
        self.assertEqual("success", ok["notebook"]["cells"][0]["status"])
        self.assertFalse(ok["notebook"]["editing"])
        previous = self.gesture("LCtrl+Enter")
        self.assertEqual(0, previous["notebook"]["selected"])
        self.assertEqual(3, previous["notebook"]["cells"][0]["execution"])
        self.assertEqual(1, previous["solved"])
        self.assertEqual(1, self.tap("Down")["notebook"]["selected"])
        self.assertIn("timings.py", self.tap("F1")["hint"])
        end = self.replay(self.engine.call("selection-state"))
        self.assertEqual(1, end["errors"])
        self.assertEqual(previous["notebook"]["cells"][0], end["notebook"]["cells"][0])
        self.assertNotIn("panel_", self.path.read_text(encoding="utf-8-sig"))

    def test_editor_copy_cannot_replace_an_edit_or_leave_a_stale_clipboard(self):
        self.begin("code-03")
        source = self.keys("LAlt+2", "LCtrl+F", *labels("buzz"), "Esc")
        index = source["cursor"]
        selected = self.keys("LCtrl+L", "LShift+Down", "LCtrl+C")
        self.assertTrue(selected["clipboard"])
        self.assertIn("Ctrl+/", selected["hint"])
        self.assertEqual(0, self.keys("LCtrl+V", "LCtrl+S")["solved"])
        saved = self.gesture("LCtrl+/")
        self.assertEqual(1, saved["solved"])
        self.assertTrue(saved["tabs"][1]["title"].endswith("•"))
        self.assertEqual("", saved["clipboard"])
        self.assertTrue(all(r[0].startswith("# ") for r in saved["rows"][index:index+2]))
        self.replay(saved)

    def test_bookmark_confirmation_can_be_cancelled_and_forward_preserves_detail(self):
        self.begin("chrome-06")
        start = self.gesture("LCtrl+LShift+T")
        self.assertEqual(1, start["solved"])
        selection = self.keys("Home", "Down", "Enter")
        self.assertTrue(selection["detail"])
        self.assertEqual("confirm", self.gesture("LCtrl+D")["field"])
        cancel = self.tap("Esc")
        self.assertEqual(1, cancel["solved"])
        self.assertFalse(cancel["paused"])
        self.assertEqual(selection["rows"], cancel["rows"])
        listing = self.keys("LAlt+Left", "Down")
        self.assertFalse(listing["detail"])
        forward = self.gesture("LAlt+Right")
        self.assertTrue(forward["detail"])
        self.assertEqual(selection["rows"], forward["rows"])
        result = self.replay(self.gesture("LAlt+Left"))
        self.assertEqual(7, result["solved"])

    def test_open_new_directory_by_keyboard_and_validate_path(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                self.begin(desktop+"-07", desktop)
                initial = self.gesture("LCtrl+LShift+N")
                folder = initial["task"].rstrip(".").split()[-1]
                created = self.keys(*labels(folder), "Enter")
                self.assertEqual(folder, created["rows"][0][0])
                self.assertEqual(1, created["solved"])
                parent = created["tabs"][0]["path"]
                opened = self.tap("Enter")
                self.assertTrue(opened["tabs"][0]["path"].startswith(parent))
                self.assertTrue(opened["tabs"][0]["path"].endswith(folder))
                self.assertFalse(opened["rows"])
                while opened["solved"] < 3:
                    opened = self.keys(*guided(opened))
                path = opened["task"].split()[-1]
                key = "LCtrl+N" if desktop == "windows" else "LCtrl+T"
                self.assertEqual(2, len(opened["tabs"]))
                failed = self.keys(key, "LCtrl+L", *labels("outside"), "Enter")
                self.assertEqual("address", failed["field"])
                self.assertEqual(3, failed["solved"])
                self.assertEqual("", self.tap("Esc")["field"])
                if desktop == "windows":
                    path = path.lower().replace("\\", "/")
                done = self.keys("LCtrl+L", *labels(path), "Enter")
                self.assertEqual(4, done["solved"])
                self.assertEqual(3, len(done["tabs"]))
                self.assertEqual(2, done["active"])
                self.replay(done, minimum=1)

    def test_save_failure_is_recoverable_without_duplicating_results(self):
        self.begin("chrome-01")
        state = self.engine.call("selection-state")
        for _ in range(75):
            if state["solved"] == state["total"]-1:
                break
            self.advance(300)
            state = self.keys(*guided(state))
        self.assertEqual(7, state["total"])
        self.assertIsNone(state["accuracy"])
        self.assertEqual(state["total"] - 1, state["solved"])
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        state = self.tap("Enter")
        self.assertTrue(state["finished"] and state["saveError"])
        self.assertFalse(state["saved"])
        self.path.rmdir()
        self.advance(120000)
        retry = self.engine.call("selection-result")
        self.assertTrue(retry["saved"] and retry["newRecord"])
        self.assertEqual(state["seconds"], retry["seconds"])
        self.assertEqual(state["feedback"], retry["feedback"])
        self.assertEqual(state["rows"], retry["rows"])
        self.assertEqual(retry, self.engine.call("selection-result"))
        result = self.open().call("lab-catalog", desktopProfile="windows", menuOnly=True)
        self.assertEqual(100, result["classes"][1]["assignments"][0]["best"]["accuracy"])

    def test_submit_with_chrome_and_draft_buttons_uses_only_the_current_document(self):
        for desktop in ("ubuntu", "windows"):
            for name in ("workday-07", "chrome-01"):
                with self.subTest(desktop=desktop, name=name):
                    state = self.begin(name, desktop)
                    seen = []
                    for _ in range(120):
                        if state["finished"]:
                            break
                        self.advance(260)
                        window = next(w for w in state["scene"]["windows"] if w["active"])
                        view = window["fieldPage"] or {}
                        def click(action):
                            return self.engine.call("selection-pointer", session=state["session"],
                                                    windowId=window["id"], source="field-page", action=action)
                        if view.get("mail") and view["mail"]["ready"]:
                            self.assertTrue(view["mail"]["lines"])
                            self.assertEqual(2, len(view["mail"]["attachments"]))
                            self.assertTrue(view["mail"]["address"].endswith(".test"))
                            action = "send"
                        elif view.get("canAccept"):
                            action = "accept"
                        elif view.get("canSubmit"):
                            action = "submit"
                        else:
                            # A queued or premature click cannot dispatch the exercise.
                            early = click("send")
                            self.assertEqual(state["solved"], early["solved"])
                            self.assertFalse(early["finished"])
                            state = self.keys(*guided(state))
                            continue
                        before = state["solved"]
                        state = click(action)
                        self.assertEqual(before+1, state["solved"])
                        seen.append(action)
                    self.assertTrue(state["finished"] and state["saved"])
                    self.assertFalse(state.get("saveError"))
                    self.assertEqual(0, state["errors"])
                    self.assertIn("accept", seen)
                    self.assertEqual("send" if name.startswith("workday") else "submit", seen[-1])
                    self.assertEqual(state, click(seen[-1]))


    def test_opening_the_same_site_twice_preserves_clip_and_bookmark_provenance(self):
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                first = self.begin("chrome-01", desktop)
                movie, hour = re.search(r"· «([^»]+)» после (\d+):00", first["task"]).groups()
                extra = self.keys("LCtrl+T", *labels("airtime.test"), "Enter")
                index = next(i for i, row in enumerate(extra["rows"]) if row[1] == movie and int(row[2][:2]) >= int(hour))
                link = self.keys(*(["Down"]*index), "Enter", "LCtrl+L", "LCtrl+C")
                self.assertEqual(extra["tabs"][1]["path"]+"/"+extra["rows"][index][0].lower(), link["clipboard"])
                check = self.keys("LCtrl+1", "LCtrl+V", "Enter")
                self.assertEqual((1, 0), (check["solved"], check["errors"]))

                self.begin("chrome-06", desktop)
                extra = self.keys("LCtrl+LShift+T", "LCtrl+T", *labels("double.test"), "Enter")
                appeal = re.search(r"· «([^»]+)», текст", extra["task"])[1]
                index = next(i for i, row in enumerate(extra["rows"]) if row[1:] == [appeal, "Текст"])
                confirm = self.keys(*(["Down"]*index), "Enter", "LCtrl+D", "Enter")
                self.assertTrue(confirm["bookmarked"])
                self.assertEqual((2, 0), (confirm["solved"], confirm["errors"]))
                manager = self.keys("LCtrl+LShift+O")
                tab = next(w for w in manager["scene"]["windows"] if w["active"])
                self.assertEqual([confirm["tabs"][confirm["active"]]["path"]], [e["path"] for e in tab["entries"]])
