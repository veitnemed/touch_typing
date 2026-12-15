"""Drive the Night Express notebook using only its public editor protocol."""

import ast
import csv
import re

from platform_linux import EngineError
from test_selection_live import EditorCase


MISSION = "night-express"
FILES = ("dispatch.ipynb", "orders.csv", "warehouse.csv", "trains.csv")
RU_KEYS = dict(zip("йцукенгшщзхъфывапролджэячсмитьбюё", "QWERTYUIOP[]ASDFGHJKL;'ZXCVBNM,.`"))


def selected_text(document):
    start, end = sorted((document["anchor"], document["caret"]))
    return document["text"][start:end]


def matching_lines(state):
    text = state["files"][state["active"]]["text"]
    return [text.count("\n", 0, match["start"]) + 1 for match in state["find"]["matches"]]


class NightExpressTests(EditorCase):
    def start(self, seed=417):
        return self.engine.call("selection-start", id=MISSION, seed=seed, verifyClock=True)

    def run_cell(self):
        return self.tap("LCtrl", "Enter")

    def write_find(self, value):
        for character in value:
            key = "Space" if character == " " else RU_KEYS.get(character.lower(), character.upper())
            if character.isupper():
                self.key("LShift")
            self.engine.call("selection-key", key=key, pressed=True, repeat=False, character=character)
            state = self.key(key, False)
            if character.isupper():
                state = self.key("LShift", False)
        return state

    def find(self, value):
        self.tap("LCtrl", "F")
        self.tap("LCtrl", "A")
        state = self.write_find(value)
        search = state["find"]
        self.assertEqual(value, search["query"])
        self.assertEqual(len(value), search["caret"])
        return state

    def copy_rows(self, tab, query, rows=1, match=1):
        self.tap("LAlt", str(tab + 1))
        state = self.find(query)
        self.assertGreaterEqual(state["find"]["count"], match, query)
        # A reopened search can remember an earlier match of the same text.
        for _ in range((match - state["find"]["index"]) % state["find"]["count"]):
            self.tap("F3")
        self.last_matches = matching_lines(state)
        self.tap("Esc")
        for _ in range(rows):
            self.tap("LCtrl", "L")
        state = self.tap("RCtrl", "C")
        clipboard = state["clipboard"]
        self.assertTrue(clipboard)
        self.assertEqual(clipboard.rstrip("\n"), selected_text(state["files"][tab]).rstrip("\n"))
        return clipboard.rstrip("\n")

    def paste(self):
        state = self.tap("LAlt", "1")
        book = state["notebook"]
        target = book["targetCell"]
        if book["selected"] != target:
            if book["editing"]:
                self.tap("Esc")
                book = self.engine.call("selection-state")["notebook"]
                if book["editing"]:
                    self.tap("Esc")
            direction = "Down" if target > book["selected"] else "Up"
            for _ in range(abs(target - book["selected"])):
                state = self.tap(direction)
        source = state["notebook"]["cells"][target]["source"]
        if not state["notebook"]["editing"]:
            self.tap("Enter")
        self.tap("LCtrl", "Home")
        self.tap("Down")
        payload = source.split("\n", 1)[1].rsplit('\n"""', 1)[0]
        if payload:
            for _ in range(payload.count("\n")):
                self.tap("LShift", "Down")
            self.tap("LShift", "End")
        return self.tap("RCtrl", "V")

    def assert_cell(self, state, cell, status, execution=None, value=None, output=()):
        item = state["notebook"]["cells"][cell]
        self.assertEqual(status, item["status"], item["output"])
        if execution is not None:
            self.assertEqual(execution, item["execution"])
        if value is not None:
            assignment = ast.parse(item["code"]).body[0]
            self.assertEqual(value, ast.literal_eval(assignment.value).strip("\n"))
        for clue in output:
            self.assertIn(str(clue), item["output"])
        return item

    def test_clipboard_task_stays_on_source_until_the_rows_fit(self):
        def task_after_copy(tab, query, rows=1, match=1):
            self.copy_rows(tab, query, rows=rows, match=match)
            state = self.engine.call("selection-state")
            self.assertEqual("", state["hint"])
            self.assertEqual(0, state["errors"])
            return state["task"]

        self.start()
        self.run_cell()
        self.assertIn("заказ №417", task_after_copy(1, "432"))
        self.assertIn("Перенесите", task_after_copy(1, "417"))
        self.paste()
        self.assertEqual(2, self.run_cell()["solved"])

        self.assertIn("всю партию", task_after_copy(2, "B-14"))
        self.tap("LShift", "Down")
        self.tap("LShift", "Down")
        self.assertIn("Перенесите", self.tap("RCtrl", "C")["task"])
        self.paste()
        self.assertEqual(3, self.run_cell()["solved"])

        self.assertIn("нужно 12", task_after_copy(3, "Чикаго"))
        self.assertIn("Перенесите", task_after_copy(3, "Чикаго", match=2))
        self.paste()
        self.assertEqual(4, self.run_cell()["solved"])
        self.assertIn("заказ №432", task_after_copy(1, "417"))
        self.assertIn("Перенесите", task_after_copy(1, "432"))

    def test_reference_route_and_waybill_survive_held_enter(self):
        selection = self.engine.call("lab-catalog")["selection"]
        mission = selection["mission"]
        self.assertEqual((MISSION, "Ночной экспресс", True, 7, None),
                         tuple(mission[key] for key in ("id", "title", "available", "total", "best")))
        self.assertEqual(6, len(selection["lessons"]))
        self.assertNotIn(MISSION, [item["id"] for item in selection["lessons"]])

        state = self.start()
        self.assertEqual((MISSION, "Ночной экспресс", 0, 0, 7),
                         tuple(state[key] for key in ("lessonId", "title", "active", "solved", "total")))
        self.assertEqual(FILES, tuple(document["name"] for document in state["files"]))
        self.assertEqual("", state["files"][0]["text"])
        self.assertEqual((0, 7, None), tuple(state["notebook"][key] for key in ("selected", "count", "invoice")))
        source_texts = [f["text"] for f in state["files"]]
        for cell in range(7):
            self.assert_cell(state, cell, "idle", 0)
        self.assertIn("первую ячейку", state["task"])
        self.assertFalse(state["hint"])
        hinted = self.tap("F1")
        self.assertIn("Ctrl+Enter", hinted["hint"])
        for field in ("task", "files", "notebook", "solved", "errors", "seconds"):
            self.assertEqual(state[field], hinted[field])
        self.assertFalse(self.tap("F1")["hint"])

        state = self.run_cell()
        self.assertEqual((1, 0), (state["solved"], state["notebook"]["selected"]))
        self.assert_cell(state, 0, "success", 1, output=(417, "канцелярия", "orders.csv"))
        self.assertEqual("417,Чикаго,12,B-14", self.copy_rows(1, "417"))
        self.assertEqual([21], self.last_matches)
        self.assertEqual(1, self.paste()["notebook"]["selected"])
        state = self.run_cell()
        self.assertEqual(2, state["solved"])
        self.assert_cell(state, 1, "success", 2, "417,Чикаго,12,B-14", ("Чикаго", 12, "B-14", "warehouse.csv"))

        cargo = "B-14,BOX-071,5\nB-14,BOX-072,4\nB-14,BOX-073,3"
        self.tap("LAlt", "3")
        self.assertEqual([71, 72, 73], matching_lines(self.find("B-14")))
        self.tap("Esc")
        self.tap("LCtrl", "L")
        self.tap("LShift", "Down")
        self.tap("LShift", "Down")
        self.assertEqual(cargo, self.tap("RCtrl", "C")["clipboard"].rstrip("\n"))
        self.assertEqual(2, self.paste()["notebook"]["selected"])
        state = self.run_cell()
        self.assertEqual(3, state["solved"])
        self.assert_cell(state, 2, "success", 3, cargo, ("B-14", 12))

        self.assertEqual("56,Чикаго,22:10,8", self.copy_rows(3, "Чикаго"))
        self.assertEqual([6, 14], self.last_matches)
        notebook = self.paste()["notebook"]
        self.assertEqual(3, notebook["selected"])
        completed = notebook["cells"][:3]
        failed = self.run_cell()
        self.assertEqual((3, 1, False), (failed["solved"], failed["errors"], failed["finished"]))
        self.assertIsNone(failed["notebook"]["invoice"])
        self.assertEqual(completed, failed["notebook"]["cells"][:3])
        self.assert_cell(failed, 3, "error", 4, "56,Чикаго,22:10,8", (56, 8, 12, "trains.csv"))

        self.assertEqual("82,Чикаго,23:40,14", self.copy_rows(3, "Чикаго", match=2))
        self.paste()
        self.key("LCtrl")
        first_departure = self.key("Enter")
        self.assertEqual(4, first_departure["solved"])
        self.assertFalse(first_departure["finished"])
        self.assertIsNone(first_departure["notebook"]["invoice"])
        self.assertEqual(first_departure, self.key("Enter", repeat=True))
        self.key("Enter", False)
        self.key("LCtrl", False)
        self.assert_cell(first_departure, 3, "success", 5, "82,Чикаго,23:40,14", ("432", "книги для библиотеки", "orders.csv"))
        self.assertIsNone(self.engine.call("lab-catalog")["selection"]["mission"]["best"])
        for tab, query, rows in ((1, "432", 1), (2, "C-15", 2)):
            self.copy_rows(tab, query, rows)
            self.paste()
            self.assertEqual(tab + 4, self.run_cell()["solved"])
        self.copy_rows(3, "Аврора", match=2)
        self.paste()
        self.key("LCtrl")
        finished = self.key("Enter")
        self.assertEqual((7, 1, True, 0),
                         tuple(finished[key] for key in ("solved", "errors", "finished", "active")))
        self.assertEqual(completed, finished["notebook"]["cells"][:3])
        self.assert_cell(finished, 3, "success", 5, "82,Чикаго,23:40,14")
        self.assertEqual({"firstOrder": 417, "firstTrain": 82, "firstCity": "Чикаго", "firstTime": "23:40",
                          "firstQuantity": 12, "order": 432, "train": 92, "city": "Аврора", "time": "00:10",
                          "quantity": 10},
                         finished["notebook"]["invoice"])
        self.assertEqual(("посылок", "посылок"),
                         (finished["notebook"]["firstQuantityLabel"], finished["notebook"]["quantityLabel"]))
        self.assertEqual("Обе партии в пути", finished["task"])
        self.assertEqual(source_texts, [f["text"] for f in finished["files"]])
        self.assertEqual(finished, self.key("Enter", repeat=True))
        self.key("LCtrl", False)
        self.assertEqual(finished, self.key("Enter", repeat=True))
        self.key("Enter", False)
        report = self.engine.call("selection-result")["report"]
        self.assertEqual(finished["report"], report)
        self.assertTrue(report["saved"] and report["newRecord"])
        self.assertEqual(1, report["errors"])
        self.assertLess(report["accuracy"], 100)
        catalog = self.open().call("lab-catalog")["selection"]
        self.assertIsNotNone(catalog["mission"]["best"])
        self.assertIsNone(catalog["best"])
        self.assertTrue(all(item["best"] is None for item in catalog["lessons"]))

    def test_find_matches_editing_and_csv_selection_boundaries(self):
        self.start()
        self.tap("LAlt", "4")
        empty = self.tap("RCtrl", "F")["find"]
        self.assertEqual(("", 0, 0), (empty["query"], empty["count"], empty["index"]))
        state = self.find("Чикагъ")
        self.assertEqual((0, 0, []), tuple(state["find"][key] for key in ("count", "index", "matches")))
        self.tap("LShift", "Left")
        state = self.write_find("о")
        search = state["find"]
        text = state["files"][3]["text"]
        matches = [{"start": m.start(), "end": m.end()} for m in re.finditer("Чикаго", text)]
        self.assertEqual(("Чикаго", 6, 6), tuple(search[key] for key in ("query", "anchor", "caret")))
        self.assertEqual((2, 1, matches), tuple(search[key] for key in ("count", "index", "matches")))
        for keys, index in (("Enter", 2), ("F3", 1), ("RShift+Enter", 2), ("LShift+F3", 1)):
            self.assertEqual(index, self.tap(*keys.split("+"))["find"]["index"])

        search = self.tap("LCtrl", "L")
        self.assertTrue(search["find"]["focused"])
        self.assertEqual(matches, search["find"]["matches"])
        closed = self.tap("Esc")
        self.assertIsNone(closed["find"])
        self.assertFalse(closed["paused"])
        self.assertEqual(search["files"][3]["caret"], closed["files"][3]["caret"])
        selected = self.tap("LCtrl", "L")
        self.assertEqual("56,Чикаго,22:10,8", selected_text(selected["files"][3]).rstrip("\n"))
        self.tap("LCtrl", "Home")
        for key in ("Up", "Left"):
            document = self.tap("LShift", key)["files"][3]
            self.assertEqual((0, 0), (document["anchor"], document["caret"]))
        self.tap("LCtrl", "End")
        for key in ("Down", "Right"):
            document = self.tap("LShift", key)["files"][3]
            self.assertEqual((len(text), len(text)), (document["anchor"], document["caret"]))

    def test_find_select_all_keeps_ctrl_even_when_a_has_text_and_repeats(self):
        self.start()
        self.run_cell()
        self.tap("LAlt", "2")
        for ctrl in ("LCtrl", "RCtrl"):
            self.tap(ctrl, "F")
            self.write_find("93")
            self.key(ctrl)
            for repeat in (False, True):
                state = self.engine.call("selection-key", key="A", pressed=True, repeat=repeat, character="a")
                search = state["find"]
                self.assertEqual(("93", 0, 2), (search["query"], search["anchor"], search["caret"]))
            self.key(ctrl, False)
            self.key("A", False)
            state = self.write_find("417")
            self.assertEqual("417", state["find"]["query"])
            self.assertEqual("417", selected_text(state["files"][1]))
            self.assertEqual(1, state["solved"])

    def test_find_matches_the_other_keyboard_layout_when_needed(self):
        self.start()
        # These are the characters a learner actually types with an English
        # layout for Чикаго and a Russian layout for the Latin shelf code.
        for tab, query, target, lines in ((3, "Xbrfuj", "Чикаго", [6, 14]),
                                          (2, "И-14", "B-14", [71, 72, 73])):
            with self.subTest(query=query):
                self.tap("LAlt", str(tab + 1))
                state = self.find(query)
                self.assertEqual(lines, matching_lines(state))
                self.assertEqual(target, selected_text(state["files"][tab]))
                self.assertEqual(0, state["errors"])

    def test_switcher_layering_mru_and_pause_preserve_the_editor(self):
        self.start()
        waiting = self.advance(10000)
        self.assertTrue(waiting["waitingForInput"])
        self.assertEqual(0, waiting["seconds"])
        self.run_cell()
        self.advance(1200)
        self.assertEqual("417,Чикаго,12,B-14", self.copy_rows(1, "417"))
        orders = self.engine.call("selection-state")["files"][1]
        self.tap("LCtrl", "PageDown")
        self.assertEqual(1, self.tap("RCtrl", "PageUp")["active"])
        self.assertEqual(2, self.tap("LCtrl", "PageDown")["active"])
        self.tap("LAlt", "4")
        self.key("LCtrl")
        self.key("RCtrl")
        preview = self.tap("Tab")
        self.assertEqual(3, preview["active"])
        self.assertEqual({"order": [3, 2, 1, 0], "selected": 2}, preview["switcher"])
        self.assertEqual(1, self.tap("Tab")["switcher"]["selected"])
        self.assertEqual(3, self.key("LCtrl", False)["active"])
        switched = self.key("RCtrl", False)
        self.assertEqual((1, None), (switched["active"], switched["switcher"]))
        self.assertEqual(orders, switched["files"][1])

        searching = self.find("417")
        self.key("RCtrl")
        self.tap("Tab")
        cancelled = self.tap("Esc")
        self.assertIsNone(cancelled["switcher"])
        self.assertEqual(searching["find"], cancelled["find"])
        self.assertEqual(1, self.key("RCtrl", False)["active"])
        self.assertIsNone(self.tap("Esc")["find"])

        before = self.engine.call("selection-state")
        self.assertAlmostEqual(1.2, before["seconds"])
        paused = self.engine.call("selection-pause")
        self.assertTrue(paused["paused"])
        self.tap("LAlt", "1")
        self.run_cell()
        self.assertEqual(paused, self.advance(30000))
        resumed = self.engine.call("selection-resume")
        self.assertFalse(resumed["paused"])
        for key in ("active", "seconds", "solved", "files", "notebook", "clipboard", "errors"):
            self.assertEqual(before[key], resumed[key], key)
        self.paste()
        self.assertEqual(2, self.run_cell()["solved"])
        with self.assertRaises(EngineError):
            self.engine.call("selection-result")
        self.engine.call("selection-leave")
        with self.assertRaises(EngineError):
            self.engine.call("selection-state")
        self.assertFalse(self.path.exists())
        fresh = self.start()
        self.assertNotEqual(before["session"], fresh["session"])
        self.assertFalse(fresh["solved"] or fresh["clipboard"] or fresh["errors"])
        self.assertEqual([f["text"] for f in before["files"]], [f["text"] for f in fresh["files"]])

    def test_bad_input_and_protected_cells_leave_prior_results_intact(self):
        self.start()
        first = self.run_cell()["notebook"]["cells"][0]
        self.tap("Down")
        self.assert_rejected(1, [first])

        self.tap("LAlt", "2")
        self.find("417")
        self.tap("Esc")
        self.tap("Home")
        self.tap("LShift", "End")
        self.tap("LShift", "Left")
        partial = self.tap("LCtrl", "C")["clipboard"]
        self.assertEqual("417,Чикаго,12,B-1", partial)
        self.paste()
        self.assert_rejected(1, [first])
        self.copy_rows(1, "416")
        self.paste()
        self.assert_rejected(1, [first], output=(417,))
        self.assertTrue(self.engine.call("selection-state")["hint"])
        self.assertFalse(self.tap("F1")["hint"])
        self.assertTrue(self.tap("F1")["hint"])
        self.copy_rows(3, "82")
        self.paste()
        self.assert_rejected(1, [first])

        self.copy_rows(1, "417")
        self.paste()
        ready = self.run_cell()
        self.assertEqual(2, ready["solved"])
        completed = ready["notebook"]["cells"][:2]
        self.copy_rows(2, "B-13", rows=2)
        self.tap("LAlt", "1")
        self.tap("K")
        self.assertEqual(completed, self.tap("LCtrl", "V")["notebook"]["cells"][:2])
        reviewed = self.run_cell()["notebook"]["cells"][:2]
        self.assertGreater(reviewed[0]["execution"], completed[0]["execution"])
        self.assertEqual(reviewed[0]["output"], completed[0]["output"])
        self.assertEqual(reviewed[1], completed[1])
        completed = reviewed
        self.paste()
        self.assert_rejected(2, completed, output=("B-14",))
        self.copy_rows(2, "B-14", rows=2)
        self.paste()
        self.assert_rejected(2, completed, output=("B-14", 12))

        self.copy_rows(2, "B-14", rows=3)
        self.paste()
        ready = self.run_cell()
        self.assertEqual(3, ready["solved"])
        self.assertEqual("58,Джолиет,22:15,20", self.copy_rows(3, "58"))
        completed = self.paste()["notebook"]["cells"][:3]
        self.assert_rejected(3, completed, output=(58, "Чикаго"))
        self.copy_rows(3, "Чикаго", match=2)
        self.paste()
        state = self.run_cell()
        first_departure = state["notebook"]["cells"][:4]
        self.assertEqual(4, state["solved"])
        for step, (bad, good, clue) in enumerate((
                ((1, "417"), (1, "432"), "432"),
                ((2, "C-15", 3), (2, "C-15", 2), "C-15"),
                ((3, "Аврора"), (3, "Аврора", 1, 2), "9")), 4):
            self.copy_rows(*bad)
            before = self.paste()["notebook"]["cells"][:step]
            self.assert_rejected(step, before, (clue,))
            self.copy_rows(*good)
            self.paste()
            state = self.run_cell()
            self.assertEqual(first_departure, state["notebook"]["cells"][:4])
            self.assertEqual(step + 1, state["solved"])
        self.assertTrue(state["finished"])

    def assert_rejected(self, solved, completed, output=()):
        errors = self.engine.call("selection-state")["errors"]
        self.key("LCtrl")
        state = self.key("Enter")
        self.assertEqual(errors + 1, state["errors"])
        self.assertEqual(state, self.key("Enter", repeat=True))
        self.key("Enter", False)
        self.key("LCtrl", False)
        self.assertEqual(solved, state["solved"])
        self.assertFalse(state["finished"])
        self.assertIsNone(state["notebook"]["invoice"])
        self.assertEqual(completed, state["notebook"]["cells"][:solved])
        self.assert_cell(state, solved, "error", output=output)
        return state

    def _check_current_example(self, state, expected_csv):
        # The demonstration must follow this exact order, cargo and suitable
        # train, even when the first service to the city is too small.
        frames = self.engine.call("selection-demo")["steps"]
        step = state["solved"]
        self.assertEqual(step, frames[0]["state"]["solved"])
        self.assertEqual("Alt + " + str(2 + (step - 1) % 3), frames[1]["keys"])
        self.assertEqual(["Ctrl + V", "Ctrl + Enter"], [f["keys"] for f in frames[-2:]])
        pasted, last = (f["state"] for f in frames[-2:])
        self.assertNotEqual(state["session"], last["session"])
        self.assertEqual(0, last["errors"])
        self.assert_cell(pasted, step, "idle", value=expected_csv)
        self.assert_cell(last, step, "success", value=expected_csv)
        self.assertEqual(step + 1, last["solved"])
        self.assertFalse(last["finished"] or last["report"])
        self.assertEqual(step + 1 == last["total"], last["notebook"]["invoice"] is not None)
        self.assertEqual(last["notebook"]["cells"][step]["id"] if last["notebook"]["invoice"] else "",
                         last["notebook"]["invoiceCellId"])
        self.assertEqual(state, self.engine.call("selection-demo-end", session=state["session"]))

    def test_generated_puzzles_are_solved_from_notebook_clues_and_csv_data(self):
        orders, cities, areas, departures, manifests, goods = (set() for _ in range(6))
        suitable_matches, exact_capacity, quantity_labels = set(), set(), set()
        for seed in (*range(20), -(2**31), 2**31 - 1):
            with self.subTest(seed=seed):
                initial = self.start(seed)
                orders_csv, cargo_csv, trains_csv = [list(csv.reader(f["text"].splitlines()))[1:]
                                                     for f in initial["files"][1:]]
                stock = {}
                for shelf, _, quantity in cargo_csv:
                    stock[shelf] = stock.get(shelf, 0) + int(quantity)
                self.assertTrue(all(stock[shelf] == int(quantity) for _, _, quantity, shelf in orders_csv))
                state = self.run_cell()
                parsed, shipment_goods = [], []
                for offset in (0, 3):
                    self.assertFalse(state["finished"])
                    prompt = state["notebook"]["cells"][offset]["output"]
                    order, cargo_label = re.search(r"[зЗ]аказ №\s*(\d+) · ([^\n]+)", prompt).groups()
                    shipment_goods.append(cargo_label)
                    [row] = [row for row in orders_csv if row[0] == order]
                    _, city, quantity, area = row
                    self._check_current_example(state, ",".join(row))
                    self.assertEqual(",".join(row), self.copy_rows(1, order))
                    self.paste()
                    state = self.run_cell()
                    self.assert_cell(state, offset + 1, "success", output=(city, quantity, area))

                    cargo = [row for row in cargo_csv if row[0] == area]
                    self.assertIn(len(cargo), {2, 4} if offset else {3})
                    self.assertEqual(int(quantity), sum(int(row[2]) for row in cargo))
                    manifest = "\n".join(",".join(row) for row in cargo)
                    self._check_current_example(state, manifest)
                    self.assertEqual(manifest, self.copy_rows(2, area, rows=len(cargo)))
                    self.paste()
                    state = self.run_cell()
                    self.assertEqual(offset + 3, state["solved"])

                    to_city = [row for row in trains_csv if row[1] == city]
                    self.assertEqual(2, len(to_city))
                    self.assertTrue(any(int(row[3]) < int(quantity) for row in to_city))
                    [(match, train)] = [(index, row) for index, row in enumerate(to_city, 1)
                                        if int(row[3]) >= int(quantity)]
                    train_number, _, departure, _ = train
                    self._check_current_example(state, ",".join(train))
                    self.assertEqual(",".join(train), self.copy_rows(3, city, match=match))
                    self.paste()
                    state = self.run_cell()
                    parsed.append((int(order), int(train_number), city, departure, int(quantity)))
                    orders.add(order)
                    cities.add(city)
                    areas.add(area)
                    departures.add(departure)
                    manifests.add(tuple(tuple(row) for row in cargo))
                    suitable_matches.add(match)
                    if int(train[3]) == int(quantity):
                        exact_capacity.add(offset)
                self.assertEqual(2, len(set(shipment_goods)))
                goods.update(shipment_goods)
                quantity_labels.add((state["notebook"]["firstQuantityLabel"], state["notebook"]["quantityLabel"]))
                self.assertTrue(state["finished"])
                self.assertEqual((7, 0, 100), (state["solved"], state["errors"], state["report"]["accuracy"]))
                bill = state["notebook"]["invoice"]
                self.assertNotEqual(parsed[0][0], parsed[1][0])
                self.assertNotEqual(parsed[0][2], parsed[1][2])
                self.assertEqual(parsed[0], tuple(bill["first" + key] for key in
                                                  ("Order", "Train", "City", "Time", "Quantity")))
                self.assertEqual(parsed[1], tuple(bill[key] for key in ("order", "train", "city", "time", "quantity")))
        for values in (orders, cities, areas, departures, manifests, goods, quantity_labels):
            self.assertGreater(len(values), 1)
        self.assertEqual({1, 2}, suitable_matches)
        self.assertEqual({0, 3}, exact_capacity)

    def test_timed_practice_uses_fresh_shipments_and_keeps_cumulative_progress(self):
        state = self.engine.call("selection-start", id=MISSION, seed=417, verifyClock=True, practiceSeconds=600)
        previous = None
        for completed in range(1, 6):
            with self.subTest(round=completed):
                session = state["session"]
                before = state["practice"]["remaining"]
                files = state["files"]
                orders, cargo, trains = [list(csv.reader(f["text"].splitlines()))[1:] for f in files[1:]]
                state = self.run_cell()
                for offset in (0, 3):
                    prompt = state["notebook"]["cells"][offset]["output"]
                    order_id = re.search(r"[зЗ]аказ №(\d+)", prompt)[1]
                    if not offset:
                        self.assertNotEqual(previous, order_id)
                        previous = order_id
                    [order] = [row for row in orders if row[0] == order_id]
                    _, city, quantity, shelf = order
                    boxes = [row for row in cargo if row[0] == shelf]
                    services = [row for row in trains if row[1] == city]
                    [match] = [i for i, row in enumerate(services, 1) if int(row[3]) >= int(quantity)]
                    for tab, query, rows, position in ((1, order_id, 1, 1), (2, shelf, len(boxes), 1), (3, city, 1, match)):
                        self.copy_rows(tab, query, rows, position)
                        self.paste()
                        self.advance(300)
                        state = self.run_cell()
                self.assertNotEqual(session, state["session"])
                self.assertNotEqual(files, state["files"])
                self.assertEqual((0, 0, False), (state["solved"], state["errors"], state["finished"]))
                self.assertEqual((completed, completed * 7, completed - 1),
                                 tuple(state["practice"][key] for key in ("completed", "solved", "independent")))
                self.assertLessEqual(state["practice"]["remaining"], before)
                self.assertEqual("Обе партии отправлены", state["practice"]["lastResult"])
                self.assertEqual(state, self.key("Enter", repeat=True))
        result = self.engine.call("selection-finish")
        self.assertTrue(result["finished"] and result["practice"]["done"])
        self.assertEqual((35, 100), (result["practice"]["solved"], result["practice"]["accuracy"]))
        self.assertIsNotNone(self.engine.call("lab-catalog")["selection"]["mission"]["best"])

    def test_large_selections_empty_search_and_recovery(self):
        self.start()
        self.run_cell()
        self.tap("LAlt", "2")
        self.find("417")
        self.tap("Esc")
        self.tap("LCtrl", "L")
        original = self.tap("LCtrl", "C")["clipboard"]
        self.tap("LCtrl", "Home")
        self.tap("LCtrl", "LShift", "End")
        state = self.tap("LCtrl", "C")
        self.assertEqual(state["files"][1]["text"], state["clipboard"])
        self.assertNotEqual(original, state["clipboard"])
        self.tap("LCtrl", "F")
        self.write_find("x" * 75)
        self.assertEqual(64, self.tap("F3")["find"]["caret"])
        self.tap("LCtrl", "A")
        state = self.tap("Backspace")
        self.assertEqual((0, 0), (state["find"]["count"], state["find"]["index"]))
        self.assertEqual("", self.tap("Enter")["find"]["query"])
        self.copy_rows(1, "417")
        self.paste()
        self.assertEqual(2, self.run_cell()["solved"])

    def test_waybill_survives_storage_failure_and_retry(self):
        self.start()
        self.run_cell()
        for tab, query, rows, match in [(1, "417", 1, 1), (2, "B-14", 3, 1), (3, "Чикаго", 1, 2),
                                        (1, "432", 1, 1), (2, "C-15", 2, 1), (3, "Аврора", 1, 2)]:
            self.copy_rows(tab, query, rows, match)
            self.paste()
            self.advance(1000)
            if query == "Аврора":
                self.path.parent.mkdir(exist_ok=True)
                self.path.mkdir()
            state = self.run_cell()
        self.assertTrue(state["finished"])
        self.assertFalse(state["report"]["saved"])
        self.assertTrue(state["report"]["saveError"])
        self.path.rmdir()
        self.advance(90000)
        retried = self.engine.call("selection-result")
        self.assertEqual(state["notebook"], retried["notebook"])
        self.assertTrue(retried["report"]["saved"])
        self.assertEqual(6, retried["seconds"])
        self.assertEqual(retried["report"], self.engine.call("selection-result")["report"])
        self.assertNotIn("Чикаго", self.path.read_text(encoding="utf-8-sig"))
        self.assertEqual(100, self.open().call("lab-catalog")["selection"]["mission"]["best"]["accuracy"])

    def test_two_errors_restore_the_hint_and_a_valid_step_resets_it(self):
        self.start()
        self.run_cell()
        self.copy_rows(1, "417")
        self.paste()
        self.run_cell()
        self.copy_rows(2, "B-14", rows=2)
        for errors in (1, 2):
            self.paste()
            rejected = self.run_cell()
            self.assertEqual(errors, rejected["taskErrors"])
            self.assertEqual(errors == 2, bool(rejected["hint"]))
        self.assertIn("warehouse.csv", rejected["hint"])
        self.assertFalse(self.tap("F1")["hint"])
        self.copy_rows(2, "B-14", rows=3)
        self.paste()
        recovered = self.run_cell()
        self.assertEqual(0, recovered["taskErrors"])
        self.assertFalse(recovered["hint"])
        self.copy_rows(3, "Чикаго")
        self.paste()
        self.run_cell()
        self.assertFalse(self.tap("LCtrl", "Tab")["hint"])
        self.assertIn("F3", self.tap("F1")["hint"])
        self.assertNotIn("F3", self.tap("F3")["hint"])
        self.tap("LCtrl", "L")
        self.tap("LCtrl", "C")
        self.assertIn("Enter", self.tap("LAlt", "1")["hint"])
        self.tap("Enter")
        self.assertTrue(self.engine.call("selection-state")["notebook"]["editing"])
        self.assertFalse(self.tap("F1")["hint"])

    def test_nonverified_launches_ignore_requested_seed_and_clock(self):
        reference = [f["text"] for f in self.start()["files"]]
        engine = self.open(False)
        seen = set()
        previous = None
        for _ in range(8):
            state = engine.call("selection-start", id=MISSION, seed=417, verifyClock=True)
            self.assertNotEqual(reference, [f["text"] for f in state["files"]])
            self.assertNotEqual(previous, state["session"])
            previous = state["session"]
            seen.add(tuple(f["text"] for f in state["files"]))
        self.assertEqual(8, len(seen))
        with self.assertRaises(EngineError):
            engine.call("selection-test-clock", milliseconds=1000)
