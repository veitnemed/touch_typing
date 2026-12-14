"""Verify the identifier joins using only the ordinary terminal input and output."""

import re

import test_field_terminal as terminal
from test_selection_live import EditorCase


class FieldTerminalIdsTests(EditorCase):
    begin = terminal.FieldTerminalTests.begin
    type_line = terminal.FieldTerminalTests.type_line
    press = terminal.FieldTerminalTests.press
    command = terminal.FieldTerminalTests.command
    quote = terminal.FieldTerminalTests.quote
    read = terminal.FieldTerminalTests.read
    extract = terminal.FieldTerminalTests.extract
    combine = terminal.FieldTerminalTests.combine
    write = terminal.FieldTerminalTests.write
    copy = terminal.FieldTerminalTests.copy
    directory = terminal.FieldTerminalTests.directory

    @staticmethod
    def request(row):
        return re.search(r"\brequest=(REQ-\d{3})\b", row)[1]

    @staticmethod
    def track(row):
        return re.search(r"\btrack=(TRK-\d{3})\b", row)[1]

    def match_requests(self, sent, replies):
        sent_ids = {self.request(row) for row in sent}
        acknowledged = {self.request(row) for row in replies if row.split()[1] == "ACK"}
        accepted, = acknowledged & sent_ids
        unrelated, = acknowledged - sent_ids
        rejected, = [self.request(row) for row in replies if row.split()[1] == "NACK"]
        self.assertIn(rejected, sent_ids)
        self.assertEqual(3, len(sent_ids))
        self.assertEqual(3, len({self.request(row) for row in replies}))
        return accepted, unrelated, rejected

    def test_chronological_journals_have_no_fixed_target_row_time_or_unique_counter(self):
        sent_positions, reply_positions = set(), set()
        sent_times, reply_times = set(), set()
        for seed in range(12, 24):
            with self.subTest(seed=seed):
                self.begin(6, False, seed)
                sent, replies = self.read("west/send.log"), self.read("east/receive.log")
                accepted, _, _ = self.match_requests(sent, replies)
                self.assertEqual(sorted(sent + replies), sent + replies)
                for row in sent:
                    self.assertRegex(row, r"^22:\d{2} SENT request=REQ-\d{3} subject=PRINTOUT$")
                for row in replies:
                    self.assertRegex(row, r"^22:\d{2} (?:ACK|NACK) request=REQ-\d{3} counter=COUNTER-\d{3}$")
                self.assertEqual(1, len({row.split()[-1] for row in replies}))
                sent_position = [self.request(row) for row in sent].index(accepted)
                reply_position = [self.request(row) for row in replies].index(accepted)
                sent_positions.add(sent_position)
                reply_positions.add(reply_position)
                sent_times.add(sent[sent_position].split()[0])
                reply_times.add(replies[reply_position].split()[0])
        self.assertEqual({0, 1, 2}, sent_positions)
        self.assertEqual({0, 1, 2}, reply_positions)
        self.assertGreater(len(sent_times), 3)
        self.assertGreater(len(reply_times), 3)

    def test_only_ack_for_the_same_sent_request_counts(self):
        for windows in (False, True):
            for seed in range(12, 15):
                with self.subTest(windows=windows, seed=seed):
                    self.begin(6, windows, seed)
                    self.extract("west/send.log", "request=REQ-", "proof/sent.txt")
                    self.extract("east/receive.log", "ACK request=REQ-", "proof/ack.txt")
                    self.assertEqual(0, self.current["solved"])
                    self.assertEqual(3, len(self.read("proof/sent.txt")))
                    self.assertEqual(3, len(self.read("proof/ack.txt")))
                    self.extract("east/receive.log", "counter=COUNTER-", "proof/ack.txt")
                    self.assertEqual(0, self.current["solved"])

                    accepted, unrelated, rejected = self.match_requests(
                        self.read("west/send.log"), self.read("east/receive.log"))
                    self.extract("east/receive.log", f" ACK request={unrelated} ", "proof/ack.txt")
                    self.extract("west/send.log", f" request={rejected} ", "proof/sent.txt")
                    self.extract("east/receive.log", f" NACK request={rejected} ", "proof/ack.txt")
                    self.assertEqual(0, self.current["solved"])

                    self.extract("west/send.log", f" request={accepted} ", "proof/sent.txt")
                    self.extract("east/receive.log", f"ACK request={accepted}", "proof/ack.txt")
                    self.assertEqual(2, self.current["solved"])
                    self.combine("proof/sent.txt", "proof/ack.txt", "proof/exchange.txt")
                    self.write(accepted, "proof/request.txt")
                    self.directory("handover")
                    self.copy("proof/exchange.txt", "handover/confirmed.txt")
                    self.assertEqual(6, self.current["solved"])
                    self.assertTrue(self.current["saved"])

    def test_parcel_uses_the_manifest_and_the_shelf_on_its_route(self):
        legs = ("archive", "transit", "warehouse")
        positions = {leg: set() for leg in legs}
        for windows in (False, True):
            for seed in range(12, 18):
                with self.subTest(windows=windows, seed=seed):
                    self.begin(9, windows, seed)
                    for leg in legs:
                        self.extract(f"legs/{leg}.log", "track=TRK-", f"trace/{leg}.txt")
                        self.assertEqual(0, self.current["solved"])
                        self.assertEqual(2, len(self.read(f"trace/{leg}.txt")))
                    selected = self.read("origin.txt")[0].split()[1]
                    for leg, event in zip(legs, ("TAKEN", "LOADED", "STORED")):
                        journal = self.read(f"legs/{leg}.log")
                        self.assertEqual(sorted(journal), journal)
                        rows = [row for row in journal if "track=" in row]
                        self.assertEqual([event, event], [row.split()[2] for row in rows])
                        candidates = [self.track(row) for row in rows]
                        self.assertEqual(2, len(set(candidates)))
                        positions[leg].add(candidates.index(selected))
                    wrong_shelf, = [row.split()[-1] for row in rows if self.track(row) != selected]
                    wrong_track, = set(candidates) - {selected}
                    self.extract("legs/warehouse.log", f"track={wrong_track}", "trace/warehouse.txt")
                    self.assertEqual(0, self.current["solved"])

                    for leg in legs:
                        self.extract(f"legs/{leg}.log", f"track={selected} ", f"trace/{leg}.txt")
                    self.assertEqual(3, self.current["solved"])
                    stored, = self.read("trace/warehouse.txt")
                    shelf = stored.split()[-1]
                    self.assertNotEqual(wrong_shelf, shelf)
                    self.copy(f"inventory/{wrong_shelf}.txt", "trace/shelf.txt")
                    self.assertEqual(3, self.current["solved"])
                    self.copy(f"inventory/{shelf}.txt", "trace/shelf.txt")
                    self.assertEqual([f"SHELF {shelf}", f"TRACK {selected}", "WORKING BOX"],
                                     self.read("trace/shelf.txt"))
                    self.write(shelf, "trace/locator.txt")
                    self.combine("trace/archive.txt", "trace/transit.txt", "trace/moves.txt")
                    self.combine("trace/moves.txt", "trace/warehouse.txt", "trace/full.txt")
                    self.assertEqual(7, self.current["solved"])
                    self.assertTrue(self.current["saved"])
        self.assertEqual({leg: {0, 1} for leg in legs}, positions)

    def test_hints_and_demonstrations_consult_the_sources_and_restore_the_input(self):
        for windows in (False, True):
            for mission, seed in ((6, 12), (6, 14), (9, 12), (9, 14)):
                with self.subTest(windows=windows, mission=mission, seed=seed):
                    start = self.begin(mission, windows, seed)
                    focus = start["cue"]["focus"]
                    source = {"proof/ack.txt": "east/receive.log",
                              "proof/sent.txt": "west/send.log"}.get(focus, "origin.txt")
                    read_command = ("Get-Content " if windows else "cat ") + source
                    self.assertIn(read_command, self.press("F1")["hint"])
                    before_read = self.press("F7")
                    frames = self.engine.call("selection-demo")["steps"]
                    self.assertTrue(any(frame["state"]["input"] == read_command for frame in frames))
                    self.assertEqual(0, frames[-1]["state"]["solved"])
                    self.current = self.engine.call("selection-demo-end", session=before_read["session"])
                    self.assertEqual(before_read["history"], self.current["history"])
                    self.assertEqual(0, self.current["solved"])
                    if mission == 6:
                        selected, _, _ = self.match_requests(
                            self.read("west/send.log"), self.read("east/receive.log"))
                    else:
                        selected = self.read(source)[0].split()[1]
                    self.assertIn(selected, self.press("F1")["hint"])
                    self.type_line("draft")
                    draft = self.press("Left")
                    self.press("F7")
                    steps = self.engine.call("selection-demo")["steps"]
                    self.assertTrue(any(selected in step["state"]["input"] and focus in step["state"]["input"]
                                        for step in steps))
                    self.assertEqual(1, steps[-1]["state"]["solved"])
                    self.current = self.engine.call("selection-demo-end", session=draft["session"])
                    for field in ("input", "caret", "history", "solved", "errors"):
                        self.assertEqual(draft[field], self.current[field], field)
