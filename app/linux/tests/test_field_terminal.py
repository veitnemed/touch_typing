"""Solve every live terminal mission from its visible brief and shell output."""

import re
import shlex

from test_selection_live import EditorCase


SHIFTED_KEYS = dict(zip("~!@#$%^&*()_+{}|:\"<>?", "`1234567890-=[]\\;',./"))
TOTALS = (2, 2, 2, 2, 2, 2, 1, 3, 1, 2)


class FieldTerminalTests(EditorCase):
    def begin(self, mission, windows, seed=13):
        self.windows = windows
        self.current = self.engine.call("selection-start",
                                        id=f"field-terminal-{mission:02d}",
                                        desktopProfile="windows" if windows else "ubuntu",
                                        seed=seed, verifyClock=True)
        self.assertEqual(self.current["lessonId"], f"field-terminal-{mission:02d}")
        self.assertEqual(self.current["total"], TOTALS[mission - 1])
        self.assertEqual(self.current["solved"], 0)
        self.assertEqual(self.current["windows"], windows)
        self.assertTrue(self.current["task"])
        self.assertIn("учебных файлах", "\n".join(self.current["history"]))
        return self.current

    def type_line(self, text):
        for char in text:
            key = "Space" if char == " " else SHIFTED_KEYS.get(char, char.upper())
            self.engine.call("selection-key", key=key, character=char, pressed=True, repeat=False)
            self.current = self.key(key, False)
        return self.current

    def press(self, *keys):
        self.current = self.tap(*keys)
        return self.current

    def command(self, line, *, succeeds=True):
        self.assertEqual("", self.current["input"])
        prompt = self.current["prompt"]
        self.assertEqual(line, self.type_line(line)["input"])
        submitted = self.key("Enter")
        self.current = self.key("Enter", False)
        self.assertEqual(not succeeds, submitted["failed"], (line, submitted["feedback"]))
        history = self.current["history"]
        invocation = max(i for i, row in enumerate(history) if row == prompt + line)
        return [row for row in history[invocation + 1:]
                if not row.startswith(("✓ ", "↶ ", "Итог смены."))]

    def quote(self, text):
        return "'" + text.replace("'", "''") + "'" if self.windows else shlex.quote(text)

    def read(self, path):
        return self.command(("Get-Content " if self.windows else "cat ") + self.quote(path))

    def copy(self, source, target, recursive=False):
        if self.windows:
            return self.command("Copy-Item " + ("-Recurse " if recursive else "") +
                                self.quote(source) + " " + self.quote(target))
        return self.command("cp " + ("-r " if recursive else "") +
                            self.quote(source) + " " + self.quote(target))

    def move(self, source, target):
        return self.command(("Move-Item " if self.windows else "mv ") +
                            self.quote(source) + " " + self.quote(target))

    def write(self, text, path, append=False):
        if self.windows:
            verb = "Add-Content" if append else "Set-Content"
            return self.command(f"{verb} -Path {self.quote(path)} -Value {self.quote(text)}")
        return self.command(f"echo {self.quote(text)} {'>>' if append else '>'} {self.quote(path)}")

    def extract(self, path, text, target, append=False):
        if self.windows:
            verb = "Add-Content" if append else "Set-Content"
            return self.command(f"Get-Content {path} | Select-String -SimpleMatch "
                                f"{self.quote(text)} | {verb} {target}")
        return self.command(f"grep -F {self.quote(text)} {path} {'>>' if append else '>'} {target}")

    def dispatch(self):
        order = re.search(r"Накладная (Z-\d+)", "\n".join(self.current["history"]))[1]
        subdir = "orders"
        entries = self.command(("Get-ChildItem " if self.windows else "ls ") + subdir)
        self.assertIn(f"{order}.txt", entries)
        booking = self.read(f"orders/{order}.txt")
        town = next(line.split()[1] for line in booking if line.startswith("CITY "))
        crates = int(next(line.split()[1] for line in booking if line.startswith("CRATES ")))
        timetable = [line.split() for line in self.read("timetable.tsv")[1:]]
        rejected = next(route for route, city, free in timetable if city == town and int(free) < crates)
        train = next(route for route, city, free in timetable if city == town and int(free) >= crates)
        self.copy(f"orders/{order}.txt", f"outbox/{rejected}.txt")
        self.assertEqual(0, self.current["solved"])
        self.copy(f"orders/{order}.txt", f"outbox/{train}.txt")
        self.assertEqual(0, self.current["solved"])
        self.command(("Remove-Item " if self.windows else "rm ") + f"outbox/{rejected}.txt")
        self.assertEqual(1, self.current["solved"])
        self.assertEqual(booking, self.read(f"outbox/{train}.txt"))
        self.write(train, "desk/slot.txt")
        self.assertIn(train, self.current["feedback"])

    def alarms(self):
        sector = next(row.split()[1] for row in self.read("work-order.txt")
                      if row.startswith("SECTOR "))
        rows = self.read("track.log")
        self.assertGreater(sum(" ALARM" in row for row in rows), 3)
        self.assertEqual(3, sum(f"ALARM sector={sector}" in row for row in rows))
        self.extract("track.log", "ALARM", "reports/alarms.txt")
        self.assertEqual(0, self.current["solved"])
        self.extract("track.log", f"ALARM sector={sector}", "reports/alarms.txt")
        self.assertEqual(1, self.current["solved"])
        if self.windows:
            self.command("Get-Content reports/alarms.txt -Tail 1 | Set-Content reports/latest.txt")
        else:
            self.command("tail -n 1 reports/alarms.txt > reports/latest.txt")

    def quarantine(self):
        fields = next(line.split() for line in self.read("scanner.log") if "SEAL BROKEN" in line)
        parcel, ticket = fields[0], fields[-1]
        self.move(f"sorting/{parcel}.txt", "hold")
        self.assertEqual(1, self.current["solved"])
        self.assertIn("SEAL BROKEN", self.read(f"hold/{parcel}.txt"))
        self.write(ticket, "hold/recheck.txt")

    def restore(self):
        variants = [line.split() for line in self.read("catalog.tsv")[1:]]
        choice = max(item for item in variants if item[-1] == "APPROVED")[1]
        original = self.read("live/routes.ini")
        self.copy("live/routes.ini", "rollback/routes.ini")
        self.assertEqual(original, self.read("rollback/routes.ini"))
        self.assertEqual(1, self.current["solved"])
        self.write("wrong backup", "rollback/routes.ini")
        self.assertEqual(0, self.current["solved"])
        self.copy("live/routes.ini", "rollback/routes.ini")
        self.copy(f"snapshots/{choice}.ini", "live/routes.ini")

    def radio(self):
        rows = self.read("radio.txt")
        self.assertGreater(len(rows), len(set(rows)))
        if self.windows:
            self.command("Get-Content radio.txt | Sort-Object -Unique | Set-Content reports/stations.txt")
        else:
            self.command("sort radio.txt | uniq > reports/stations.txt")
        self.assertEqual(1, self.current["solved"])
        if self.windows:
            self.command("Get-Content reports/stations.txt -TotalCount 1 | Set-Content reports/fallback.txt")
        else:
            self.command("head -n 1 reports/stations.txt > reports/fallback.txt")

    def relay(self):
        outgoing = self.read("west/send.log")
        incoming = self.read("east/receive.log")
        sent_ids = {re.search(r"request=(\S+)", row)[1] for row in outgoing}
        ack_ids = {re.search(r"request=(\S+)", row)[1] for row in incoming if " ACK " in row}
        request, = sent_ids & ack_ids
        self.extract("west/send.log", request, "reports/receipt.txt")
        self.assertEqual(0, self.current["solved"])
        self.extract("east/receive.log", request, "reports/receipt.txt", append=True)
        self.assertEqual(1, self.current["solved"])
        evidence = self.read("reports/receipt.txt")
        self.assertIn("SENT", evidence[0])
        self.assertIn("ACK", evidence[1])
        self.write(request, "reports/request.txt")

    def drafts(self):
        rows = self.read("print-plan.txt")[1:]
        cancelled = [doc for doc, status in (row.split() for row in rows) if status == "CANCELLED"]
        self.assertEqual(2, len(cancelled))
        verb = "Remove-Item" if self.windows else "rm"
        for name in cancelled:
            self.command(f"{verb} queue/{name}.txt")

    def depot(self):
        instructions = dict(row.split() for row in self.read("instructions.txt"))
        folder, receipt = instructions["DESTINATION"], instructions["RECEIPT"]
        if self.windows:
            self.command(f"New-Item -ItemType Directory -Path {folder}")
            self.command(f"Get-Content parts/header.txt | Set-Content {folder}/manifest.txt")
            self.command(f"Get-Content parts/cargo.txt | Add-Content {folder}/manifest.txt")
        else:
            self.command(f"mkdir {folder}")
            self.command(f"cat parts/header.txt parts/cargo.txt > {folder}/manifest.txt")
        self.assertEqual(2, self.current["solved"])
        manifest = self.read(f"{folder}/manifest.txt")
        self.assertTrue(manifest[0].startswith("DEPOT "))
        self.assertTrue(manifest[-1].startswith("CRATE "))
        self.move(receipt, f"{folder}/receipt.txt")

    def ledger(self):
        note = self.read("notice.txt")
        _, ticket, _, car = note[0].split()
        format_line = note[1].removeprefix("FORMAT ")
        entry = format_line.replace("<ticket>", ticket).replace("<car>", car)
        self.write(entry, "ledger.log", append=True)
        self.assertIn(car, self.current["feedback"])

    def beacon(self):
        tag = re.search(r"пломбой (B-\d+)", "\n".join(self.current["history"]))[1]
        if self.windows:
            rows = self.command(f"Get-ChildItem -Path store -Recurse -Filter seal-{tag}.txt")
            marker, = [line for line in rows if line.endswith(f"seal-{tag}.txt")]
            kit = marker.rsplit("\\", 1)[0].split("\\station\\", 1)[1]
        else:
            rows = self.command(f"find store -name 'seal-{tag}.txt'")
            marker, = [line for line in rows if line.endswith(f"seal-{tag}.txt")]
            kit = marker.rsplit("/", 1)[0]
        self.copy(kit, "rescue", recursive=True)
        self.assertEqual(1, self.current["solved"])
        self.assertIn(f"SEAL {tag}", self.read(f"rescue/kit/seal-{tag}.txt"))
        self.write(kit, "rescue/source.txt")

    def routes(self):
        return (self.dispatch, self.alarms, self.quarantine, self.restore, self.radio,
                self.relay, self.drafts, self.depot, self.ledger, self.beacon)

    def test_all_missions_require_the_requested_workspace_changes(self):
        for windows in (False, True):
            for number, solve in enumerate(self.routes(), 1):
                with self.subTest(windows=windows, mission=number):
                    self.begin(number, windows)
                    solve()
                    self.assertTrue(self.current["finished"])
                    self.assertTrue(self.current["saved"])
                    self.assertEqual(TOTALS[number - 1], self.current["solved"])
                    self.assertEqual(0, self.current["errors"])
                    self.assertEqual(self.current["task"], self.current["feedback"])
                    self.assertIn("Итог смены. " + self.current["feedback"], self.current["history"])

    def test_review_history_without_starting_or_moving_the_input_caret(self):
        for windows in (False, True):
            start = self.begin(1, windows)
            self.assertTrue(self.press("LShift", "PageUp")["waitingForInput"])
            for _ in range(5):
                self.press("RShift", "PageUp")
            self.assertEqual(len(start["history"])-1, self.current["historyOffset"])
            self.assertGreater(self.press("F1")["historyOffset"], 0)
            for _ in range(5):
                self.press("LShift", "PageDown")
            self.assertEqual(0, self.current["historyOffset"])
            self.type_line("briefing")
            self.press("Left")
            self.assertGreater(self.press("LShift", "PageUp")["historyOffset"], 0)
            self.assertEqual(7, self.current["caret"])
            self.assertEqual(0, self.press("End")["historyOffset"])
            self.assertEqual("briefing", self.current["input"])
            self.assertEqual(0, self.press("Enter")["errors"])

    def test_departure_is_not_a_fixed_row_or_id(self):
        rows = set()
        codes = set()
        for seed in range(20):
            self.begin(1, False, seed)
            ticket = re.search(r"Накладная (Z-\d+)", "\n".join(self.current["history"]))[1]
            booking = dict(row.split() for row in self.read("orders/" + ticket + ".txt"))
            table = [line.split() for line in self.read("timetable.tsv")[1:]]
            position = next(i for i, (_, city, seats) in enumerate(table)
                            if city == booking["CITY"] and int(seats) >= int(booking["CRATES"]))
            rows.add(position)
            codes.add(table[position][0][-1])
        self.assertGreaterEqual(len(rows), 3)
        self.assertGreaterEqual(len(codes), 3)

    def test_seeds_change_visible_data_in_each_mission(self):
        witnesses = ("timetable.tsv", "track.log", "scanner.log", "catalog.tsv", "radio.txt",
                     "west/send.log", "print-plan.txt", "instructions.txt", "notice.txt", None)
        for number, filename in enumerate(witnesses, 1):
            with self.subTest(mission=number):
                def witness(seed):
                    source = self.begin(number, False, seed)
                    return self.read(filename) if filename else source["history"]
                first = witness(13)
                self.assertEqual(first, witness(13))
                self.assertNotEqual(first, witness(782))

    def test_editing_completion_history_errors_and_host_isolation(self):
        sentinel = self.data / "host-secret.txt"
        sentinel.write_text("untouched host file", encoding="utf-8")
        for windows in (False, True):
            with self.subTest(windows=windows):
                start = self.begin(1, windows)
                self.assertNotEqual(start["hint"], self.press("F1")["hint"])
                first = "Get-Content" if windows else "cat"
                self.type_line(first[:-1])
                self.assertEqual(first, self.press("Tab")["input"])
                self.type_line(" timet")
                self.assertEqual(first + " timetable.tsv", self.press("Tab")["input"])
                self.press("Enter")
                self.type_line("saved draft")
                self.assertEqual(first + " timetable.tsv", self.press("Up")["input"])
                self.assertEqual("saved draft", self.press("Down")["input"])
                self.press("Home")
                self.press("Delete")
                self.assertEqual("aved draft", self.current["input"])
                self.press("LCtrl", "C")
                self.assertEqual("", self.current["input"])
                self.command(first + " " + self.quote(str(sentinel)), succeeds=False)
                overwrite = (f"Set-Content -Path {self.quote(str(sentinel))} -Value overwrite"
                             if windows else f"echo overwrite > {self.quote(str(sentinel))}")
                self.command(overwrite, succeeds=False)
                self.assertEqual("untouched host file", sentinel.read_text(encoding="utf-8"))
                self.assertEqual(2, self.current["errors"])
                valid = self.read("timetable.tsv")
                self.assertTrue(valid[0].startswith("TRAIN"))
                self.assertFalse(self.current["failed"])

    def test_tab_completes_and_reads_paths_with_spaces(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(1, windows)
                self.command("mkdir 'meeting notes'")
                self.write("daily agenda", "meeting notes/draft agenda.txt")
                verb = "type" if windows else "cat"
                self.type_line(verb + " meet")
                folder = "'meeting notes\\'" if windows else r"meeting\ notes/"
                self.assertEqual(f"{verb} {folder}", self.press("Tab")["input"])
                self.assertEqual(len(f"{verb} {folder}") - int(windows), self.current["caret"])
                self.type_line("draft")
                path = "'meeting notes\\draft agenda.txt'" if windows else r"meeting\ notes/draft\ agenda.txt"
                self.assertEqual(f"{verb} {path}", self.press("Tab")["input"])
                self.press("Enter")
                self.assertTrue(self.current["scene"]["terminal"]["lastSuccess"])
                self.assertEqual("daily agenda", self.current["history"][-1])

                self.type_line(verb + " 'meeting notes/draft a")
                self.press("Tab")
                self.press("Enter")
                self.assertTrue(self.current["scene"]["terminal"]["lastSuccess"])
                self.assertEqual("daily agenda", self.current["history"][-1])

    def test_powershell_mkdir_and_rename_aliases(self):
        self.begin(1, True)
        self.command(r"MD 'C:\Users\Student\station\Meeting Notes\Daily'")
        self.assertIn("Meeting Notes\\", self.command("dir"))
        self.command("cd 'meeting notes/daily'")
        self.assertEqual([r"C:\Users\Student\station\Meeting Notes\Daily"], self.command("pwd"))
        self.command("mkdir -Path archive")
        self.write("daily agenda", "draft agenda.txt")
        self.command("copy 'draft agenda.txt' archive/draft.txt")
        self.command(r"move 'archive\draft.txt' 'archive\copy.txt'")
        self.command("ren 'draft agenda.txt' 'Final Agenda.txt'")
        self.assertEqual(["daily agenda"], self.command("type 'Final Agenda.txt'"))
        self.command("Rename-Item -Path 'FINAL AGENDA.TXT' -NewName 'final agenda.txt'")
        self.assertIn("final agenda.txt", self.command("dir"))
        self.command(r"Rename-Item -NewName 'Archive Copy.txt' -LiteralPath 'archive\copy.txt'")
        self.assertEqual(["daily agenda"], self.read("archive/Archive Copy.txt"))
        self.command("ren archive backup")
        self.assertEqual(["daily agenda"], self.read("backup/Archive Copy.txt"))

    def test_powershell_mkdir_and_rename_reject_conflicts_and_invalid_paths(self):
        self.begin(1, True)
        self.command("mkdir Notes")
        self.write("draft", "Notes/draft.txt")
        self.write("existing", "Notes/target.txt")
        before = self.current["scene"]["terminal"]
        for command in (
            "md notes", "mkdir Notes/draft.txt/new", "mkdir 'Notes/bad?name'",
            r"mkdir 'D:\Escape'", "ren Notes/draft.txt TARGET.TXT",
            "ren Notes/draft.txt ../moved.txt", "ren Notes/draft.txt 'CON.txt'",
            "Rename-Item -Path Notes/draft.txt -LiteralPath Notes/draft.txt -NewName renamed.txt",
            "ren Notes/missing.txt renamed.txt", "ren . moved",
        ):
            with self.subTest(command=command):
                self.command(command, succeeds=False)
                terminal = self.current["scene"]["terminal"]
                self.assertEqual(before["directories"], terminal["directories"])
                self.assertEqual(before["files"], terminal["files"])

    def terminal_window(self):
        scene = self.current["scene"]
        window = next(window for window in scene["windows"] if window["active"])
        self.assertEqual("terminal", scene["presentationApp"])
        self.assertEqual("terminal", window["app"])
        self.assertEqual(window["id"], scene["activeWindow"])
        self.assertEqual(self.current["input"], scene["terminalInput"])
        self.assertEqual(self.current["caret"], window["cursor"])
        return window

    def test_native_terminal_snapshot_and_completion(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                start = self.begin(1, windows)["scene"]
                first = self.terminal_window()
                self.assertTrue(first["activeTerminalId"])
                self.assertTrue(start["dock"])
                self.assertEqual(
                    ("win10", "powershell") if windows else ("ubuntu", "bash"),
                    (start["desktopStyle"], start["terminal"]["shell"]))
                self.assertEqual("EN", start["layout"])
                self.assertEqual(0, start["workspace"])
                self.assertEqual("", start["terminal"]["lastCommand"])
                self.assertEqual(self.current["prompt"], start["terminal"]["prompt"])
                self.assertEqual(self.current["history"], start["terminal"]["output"])

                self.press("LShift", "PageUp")
                self.assertGreater(self.current["scene"]["historyOffset"], 0)
                self.press("LShift", "PageDown")
                self.assertEqual(self.current["scene"]["historyOffset"], 0)
                self.type_line("Get-" if windows else "c")
                self.press("Tab")
                window = self.terminal_window()
                self.assertEqual((first["id"], first["activeTerminalId"]),
                                 (window["id"], window["activeTerminalId"]))
                completion = window["terminalCompletion"]
                self.assertGreater(len(completion["options"]), 1)
                if windows:
                    self.assertEqual(completion["options"][0], self.current["input"])
                    self.press("LShift", "Tab")
                    last = self.terminal_window()["terminalCompletion"]
                    self.assertEqual(len(last["options"]) - 1, last["index"])
                    self.assertEqual(last["options"][-1], self.current["input"])
                else:
                    self.assertEqual(-1, completion["index"])
                    self.assertEqual("c", self.current["input"])
                completed = self.current["input"]
                self.press("Esc")
                self.assertEqual(completed, self.current["input"])
                self.assertIsNone(self.terminal_window()["terminalCompletion"])
                self.press("LCtrl", "C")
                self.command("Get-Location" if windows else "pwd")
                scene = self.current["scene"]
                self.assertGreater(scene["version"], start["version"])
                self.assertEqual("Get-Location" if windows else "pwd", scene["terminal"]["lastCommand"])
                self.assertTrue(scene["terminal"]["lastSuccess"])
                self.assertEqual(self.current["history"], scene["terminal"]["output"])

    def test_bash_reverse_history_live_matches_and_escape_restore_selection(self):
        self.begin(1, False)
        older = "cat timetable.tsv"
        newer = "echo timetable preview"
        self.command(older)
        self.command(newer)
        self.type_line("echo unfinished")
        self.press("LShift", "Left")
        before = self.terminal_window()
        history = self.current["history"]
        self.press("LCtrl", "R")
        self.assertEqual("reverse-search", self.terminal_window()["focus"])
        self.type_line("timetable")
        self.assertEqual("timetable", self.terminal_window()["query"])
        self.assertEqual(newer, self.current["input"])
        self.press("LCtrl", "R")
        self.assertEqual(older, self.current["input"])
        self.press("Esc")
        after = self.terminal_window()
        self.assertEqual("body", after["focus"])
        self.assertEqual((before["anchor"], before["cursor"]), (after["anchor"], after["cursor"]))
        self.assertEqual("echo unfinished", self.current["input"])
        self.assertEqual(history, self.current["history"])

        self.press("LCtrl", "R")
        self.type_line("does not exist")
        self.press("Enter")
        self.assertEqual("reverse-search", self.terminal_window()["focus"])
        self.assertEqual(self.current["errors"], 0)
        self.press("Esc")
        self.press("LCtrl", "R")
        self.type_line("preview")
        self.press("Enter")
        self.assertEqual("body", self.terminal_window()["focus"])
        self.assertEqual("", self.current["input"])
        self.assertEqual(newer, self.current["scene"]["terminal"]["lastCommand"])
        self.assertGreater(self.current["history"].count("timetable preview"),
                           history.count("timetable preview"))

    def test_bash_readline_word_movement_kill_yank_and_terminal_clipboard(self):
        self.begin(1, False)
        line = "echo alpha beta"
        self.type_line(line)
        self.press("LAlt", "Left")
        self.assertEqual("beta", line[self.current["caret"]:])
        self.assertEqual("echo alpha ", self.press("LCtrl", "K")["input"])
        self.assertEqual(line, self.press("LCtrl", "Y")["input"])
        self.assertEqual(0, self.press("LCtrl", "A")["caret"])
        self.assertEqual(len(line), self.press("LCtrl", "E")["caret"])
        self.assertEqual("echo alpha ", self.press("LCtrl", "W")["input"])
        self.assertEqual(line, self.press("LCtrl", "Y")["input"])
        self.press("LAlt", "B")
        self.assertEqual("beta", self.press("LCtrl", "U")["input"])
        self.assertEqual(line, self.press("LCtrl", "Y")["input"])
        self.assertEqual(len(line), self.press("LAlt", "Right")["caret"])
        self.press("LCtrl", "A")
        self.press("LShift", "End")
        window = self.terminal_window()
        self.assertEqual((0, len(line)), (window["anchor"], window["cursor"]))
        self.press("LCtrl", "LShift", "C")
        self.assertEqual(line, self.current["scene"]["clipboard"])
        self.press("LCtrl", "C")
        self.assertEqual(line, self.press("LCtrl", "LShift", "V")["input"])

    def window_controls(self):
        return self.current["scene"]["terminalWindow"]

    def window_pointer(self, action, ident="", **overrides):
        payload = {
            "session": self.current["session"],
            "windowId": self.current["scene"]["activeWindow"],
            "source": "terminal", "action": action, "id": ident,
        }
        self.current = self.engine.call("selection-pointer", **(payload | overrides))
        return self.window_controls()

    def menu_row(self, shortcut):
        return next(i for i, row in enumerate(self.window_controls()["rows"])
                    if row["shortcut"] == shortcut)

    def test_terminal_caption_zoom_and_maximize_use_the_native_window(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(1, windows)
                expected = "Windows PowerShell" if windows else "student@ubuntu: ~/station"
                initial = self.window_controls()
                self.assertEqual(expected, initial["title"])
                self.assertEqual(expected, self.terminal_window()["title"])
                self.assertEqual((False, -1, 0, False),
                                 tuple(initial[key] for key in ("menu", "index", "zoom", "maximized")))
                self.assertTrue(all(set(row) == {"label", "shortcut", "enabled", "separator"}
                                    for row in initial["rows"]))
                self.assertTrue(any(row["separator"] and not row["enabled"] for row in initial["rows"]))

                self.press("LCtrl", "LShift", "=")
                self.assertEqual(1, self.window_controls()["zoom"])
                self.assertEqual(1, self.window_pointer("zoom-in")["zoom"])
                self.press("LCtrl", "-")
                self.assertEqual(0, self.window_controls()["zoom"])
                self.assertEqual(-1, self.window_pointer("zoom-out")["zoom"])
                self.press("LCtrl", "NumSubtract")
                self.assertEqual(-1, self.window_controls()["zoom"])
                self.press("LCtrl", "0")
                self.assertEqual(0, self.window_controls()["zoom"])
                self.window_pointer("zoom-in")
                self.assertEqual(0, self.window_pointer("zoom-reset")["zoom"])

                self.assertTrue(self.window_pointer("maximize")["maximized"])
                self.assertEqual("maximized", self.terminal_window()["state"])
                self.assertFalse(self.window_pointer("maximize")["maximized"])
                self.assertEqual("normal", self.terminal_window()["state"])
                self.current = self.advance(500)
                self.assertTrue(self.current["waitingForInput"])
                self.assertEqual(0, self.current["seconds"])
                self.command("cd orders")
                caption = expected if windows else expected + "/orders"
                self.assertEqual(caption, self.window_controls()["title"])
                self.assertEqual(caption, self.terminal_window()["title"])

    def test_terminal_menu_keyboard_and_pointer_share_editor_state(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(1, windows)
                self.press("F10")
                self.assertTrue(self.window_controls()["menu"])
                self.assertTrue(self.current["consumesEscape"])
                rows = self.window_controls()["rows"]
                copy = self.menu_row("Ctrl+Shift+C")
                paste = self.menu_row("Ctrl+Shift+V")
                history = self.menu_row("Ctrl+R")
                clear = self.menu_row("Ctrl+L")
                self.assertFalse(rows[copy]["enabled"])
                self.assertEqual(paste, self.window_controls()["index"])
                self.assertTrue(self.window_pointer("option", str(copy))["menu"])
                self.press("Down")
                self.assertEqual(history, self.window_controls()["index"])
                self.press("Up")
                self.assertEqual(paste, self.window_controls()["index"])
                self.press("Up")
                self.assertEqual(self.menu_row("F1"), self.window_controls()["index"])
                hint = self.current["hint"]
                self.press("Enter")
                self.assertNotEqual(hint, self.current["hint"])
                self.assertFalse(self.window_controls()["menu"])
                self.assertTrue(self.current["waitingForInput"])

                self.command("echo verified history")
                draft = "echo pending command"
                self.type_line(draft)
                self.press("LShift", "Home")
                self.assertTrue(self.window_pointer("menu")["rows"][copy]["enabled"])
                self.assertFalse(self.window_pointer("option", str(copy))["menu"])
                self.assertEqual(draft, self.current["scene"]["clipboard"])
                self.press("LCtrl", "C")
                self.press("F10")
                self.assertEqual(paste, self.window_controls()["index"])
                self.press("Enter")
                self.assertEqual(draft, self.current["input"])

                self.window_pointer("menu")
                self.window_pointer("option", str(history))
                self.type_line("verified")
                self.assertEqual("reverse-search", self.terminal_window()["focus"])
                self.assertEqual("echo verified history", self.current["input"])
                self.press("F10")
                self.press("Esc")
                self.assertFalse(self.window_controls()["menu"])
                self.assertEqual("reverse-search", self.terminal_window()["focus"])
                self.assertFalse(self.current["paused"])
                self.press("Esc")
                self.assertEqual(draft, self.current["input"])

                self.window_pointer("menu")
                self.assertFalse(self.window_pointer("dismiss")["menu"])
                self.window_pointer("menu")
                self.window_pointer("option", str(clear))
                self.assertEqual([], self.current["history"])
                self.assertEqual(draft, self.current["input"])
                self.assertEqual(0, self.current["errors"])

    def test_terminal_close_and_minimize_follow_pause_clock_and_preserve_draft(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(1, windows)
                self.current = self.advance(300)
                self.window_pointer("minimize")
                self.assertTrue(self.current["paused"])
                self.assertTrue(self.current["waitingForInput"])
                self.assertEqual(0, self.current["seconds"])
                self.current = self.engine.call("selection-resume")
                self.type_line("echo unfinished")
                self.press("LShift", "Left")
                before = self.terminal_window()
                self.current = self.advance(1100)
                self.press("F10")
                self.window_pointer("close", session="stale")
                self.assertFalse(self.current["paused"])
                self.window_pointer("close", windowId="stale")
                self.assertTrue(self.window_controls()["menu"])

                self.key("LShift")
                self.window_pointer("close")
                self.assertTrue(self.current["paused"])
                self.assertFalse(self.window_controls()["menu"])
                self.current = self.advance(2100)
                self.assertAlmostEqual(1.1, self.current["seconds"])
                self.press("X")
                self.assertEqual("echo unfinished", self.current["input"])
                after = self.terminal_window()
                self.assertEqual((before["anchor"], before["cursor"]), (after["anchor"], after["cursor"]))
                self.current = self.engine.call("selection-resume")
                self.assertFalse(self.current["paused"])
                self.press("X")
                self.assertEqual("echo unfinishex", self.current["input"])
                self.current = self.advance(700)
                self.assertAlmostEqual(1.8, self.current["seconds"])
