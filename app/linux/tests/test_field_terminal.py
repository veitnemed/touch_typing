"""Solve every live terminal mission from its visible brief and shell output."""

import re
import shlex

from test_selection_live import EditorCase


SHIFTED_KEYS = dict(zip("~!@#$%^&*()_+{}|:\"<>?", "`1234567890-=[]\\;',./"))
TOTALS = (5, 5, 6, 5, 6, 6, 6, 6, 7, 6)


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
        cue = self.current["cue"]
        self.assertEqual((1, 3), (cue["phase"], cue["phases"]))
        self.assertTrue(0 < len(cue["label"]) <= 28 and 0 < len(cue["focus"]) <= 28)
        history = self.current["history"]
        self.assertTrue(history[0].strip())
        self.assertTrue(history[1].strip())
        self.assertNotEqual(history[0], history[1])
        self.assertTrue(any("briefing" in line and "F7" in line for line in history))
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
                if not row.startswith(("Тренажёр: ", "✓ ", "↶ ", "Итог."))]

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

    def edge(self, path, count, target, *, last=False):
        if self.windows:
            flag = "-Tail" if last else "-TotalCount"
            self.command(f"Get-Content {path} {flag} {count} | Set-Content {target}")
        else:
            tool = "tail" if last else "head"
            self.command(f"{tool} -n {count} {path} > {target}")

    def directory(self, path):
        return self.command(("New-Item -ItemType Directory -Path " if self.windows else "mkdir ") + path)

    def combine(self, first, second, target):
        if self.windows:
            self.command(f"Get-Content {first} | Set-Content {target}")
            self.command(f"Get-Content {second} | Add-Content {target}")
        else:
            self.command(f"cat {first} {second} > {target}")

    def count(self, source, target):
        if self.windows:
            self.command(f"Get-Content {source} | Measure-Object -Line | Select-Object -ExpandProperty Lines | Set-Content {target}")
        else:
            self.command(f"wc -l < {source} > {target}")

    def dispatch(self):
        rows = [line.split() for line in self.read("intake.tsv")[1:]]
        chosen, = [name for name, count, owner, state in rows
                   if (count, owner, state) == ("25", "DESK", "RECEIVED")]
        rejected = next(name for name, _, owner, _ in rows if owner == "STORE" and name.startswith("S-"))
        self.directory("review")
        self.extract("intake.tsv", "RECEIVED", "review/intake.txt")
        self.copy(f"inventory/{rejected}.txt", "review/first.txt")
        self.assertEqual(2, self.current["solved"])
        self.copy(f"inventory/{chosen}.txt", "review/first.txt")
        self.copy("desk/format.txt", "review/format.txt")
        self.combine("review/intake.txt", "review/format.txt", "review/bounds.txt")

    def follow(self):
        command = "Get-Content dispatch.log -Wait" if self.windows else "tail -f dispatch.log"
        return self.command(command)

    def alarms(self):
        self.extract("dispatch.log", "WAIT ", "review/pending.txt")
        old, = [line for line in self.follow() if " READY " in line]
        self.assertTrue(self.current["following"])
        self.current = self.advance(1600)
        new, = [line for line in self.current["history"] if " READY " in line and "BOX-" in line]
        self.assertNotEqual(old, new)
        self.press("LCtrl", "C")
        marker = next(word for word in new.split() if word.startswith("id="))
        self.extract("dispatch.log", marker, "review/delivery.txt")
        self.count("review/delivery.txt", "review/count.txt")

    def test_following_pauses_and_requires_new_marker_before_interrupt(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(2, windows, 782)
                self.press("LCtrl", "C")
                self.assertEqual(0, self.current["solved"])
                self.extract("dispatch.log", "WAIT ", "review/pending.txt")
                self.read("dispatch.log")
                self.assertEqual(1, self.current["solved"])
                old, = [line for line in self.follow() if " READY " in line]
                self.assertEqual(2, self.current["solved"])
                self.assertEqual("", self.current["prompt"])
                self.assertEqual("", self.type_line("x")["input"])
                self.assertIn("Ctrl+C", self.press("F1")["hint"])
                self.press("RCtrl", "C")
                self.assertEqual(1, self.current["solved"])
                self.assertFalse(self.current["following"])
                self.assertTrue(self.current["prompt"])
                self.command("gc -LiteralPath dispatch.log -Wait" if windows else "tail --follow dispatch.log")
                self.current = self.engine.call("selection-pause")
                self.assertTrue(self.current["paused"])
                self.current = self.advance(5000)
                self.assertNotIn("23:03 NOTE", "\n".join(self.current["history"]))
                self.current = self.engine.call("selection-resume")
                self.assertFalse(self.current["paused"])
                self.current = self.advance(800)
                self.assertIn("23:03 NOTE", "\n".join(self.current["history"]))
                self.assertNotIn("23:04 READY", "\n".join(self.current["history"]))
                self.current = self.advance(800)
                self.press("RCtrl", "C")
                self.assertFalse(self.current["following"])
                self.assertEqual(3, self.current["solved"])
                old_id = next(word for word in old.split() if word.startswith("id="))
                self.extract("dispatch.log", old_id, "review/delivery.txt")
                self.assertEqual(3, self.current["solved"])
                new, = [line for line in self.current["history"] if line.startswith("23:04 READY")]
                new_id = next(word for word in new.split() if word.startswith("id="))
                self.extract("dispatch.log", new_id, "review/delivery.txt")
                self.count("review/delivery.txt", "review/count.txt")
                self.assertTrue(self.current["saved"])

    def quarantine(self):
        incident = next(line for line in self.read("scanner.log") if "SEAL OPEN" in line)
        item, *_, ticket = incident.split()
        self.extract("scanner.log", "SEAL OPEN", "hold/selection.txt")
        self.move(f"sorting/{item}.txt", "hold")
        self.write(ticket, "hold/recheck.txt")
        self.edge(f"hold/{item}.txt", 2, "hold/identity.txt")
        self.combine("hold/identity.txt", "hold/selection.txt", "hold/card.txt")
        self.copy("desk/protocol.txt", "hold/protocol.txt")

    def restore(self):
        variants = [line.split() for line in self.read("versions.tsv")[1:]]
        choice, = [item[0] for item in variants if item[1:] == ["v3", "VERIFIED"]]
        self.copy("published.txt", "review/previous.txt")
        self.extract("versions.tsv", "VERIFIED", "review/provenance.txt")
        self.copy(f"versions/{choice}.txt", "review/approved.txt")
        self.combine("versions/open.txt", "review/approved.txt", "review/full.txt")
        self.copy("review/full.txt", "working/current.txt")

    def roster(self):
        rows = self.read("registrations.log")
        self.assertGreater(len(rows), len(set(rows)))
        self.extract("registrations.log", "ACTIVE ", "attendance/active.txt")
        if self.windows:
            self.command("Get-Content attendance/active.txt | Sort-Object -Unique | Set-Content attendance/roster.txt")
        else:
            self.command("sort attendance/active.txt | uniq > attendance/roster.txt")
        self.edge("attendance/roster.txt", 1, "attendance/open.txt")
        self.edge("attendance/roster.txt", 1, "attendance/close.txt", last=True)
        self.count("attendance/roster.txt", "attendance/count.txt")
        self.combine("attendance/open.txt", "attendance/close.txt", "attendance/bounds.txt")

    def relay(self):
        outgoing = self.read("west/send.log")
        incoming = self.read("east/receive.log")
        sent_ids = {re.search(r"request=(\S+)", row)[1] for row in outgoing}
        ack_ids = {re.search(r"request=(\S+)", row)[1] for row in incoming if " ACK " in row}
        request, = sent_ids & ack_ids
        self.extract("east/receive.log", request, "proof/ack.txt")
        self.extract("west/send.log", request, "proof/sent.txt")
        self.combine("proof/sent.txt", "proof/ack.txt", "proof/exchange.txt")
        self.write(request, "proof/request.txt")
        self.directory("handover")
        self.copy("proof/exchange.txt", "handover/confirmed.txt")

    def drafts(self):
        rows = self.read("print-plan.txt")[1:]
        cancelled = [doc for doc, status in (row.split() for row in rows) if status == "VOID"]
        main, = [doc for doc, status in (row.split() for row in rows) if status == "PRINT"]
        appendix, = [doc for doc, status in (row.split() for row in rows) if status == "ATTACH"]
        self.assertEqual(2, len(cancelled))
        verb = "Remove-Item " if self.windows else "rm "
        for name in reversed(cancelled):
            self.command(f"{verb}queue/{name}.txt")
        self.extract("print-plan.txt", " PRINT", "print/approved.txt")
        self.copy(f"queue/{main}.txt", "print/lead.txt")
        self.copy(f"queue/{appendix}.txt", "print/annex.txt")
        self.combine("print/lead.txt", "print/annex.txt", "print/full.txt")
        self.count("print/full.txt", "print/count.txt")

    def depot(self):
        instructions = dict(row.split() for row in self.read("desk/instructions.txt"))
        folder, receipt = instructions["DESTINATION"], instructions["RECEIPT"]
        self.directory(folder)
        self.combine("parts/header.txt", "parts/cargo.txt", f"{folder}/manifest.txt")
        self.count(f"{folder}/manifest.txt", f"{folder}/count.txt")
        self.move(receipt, f"{folder}/receipt.txt")
        self.extract("vault/stub.txt", "STAMP ", f"{folder}/stamp.txt")
        self.combine(f"{folder}/manifest.txt", f"{folder}/receipt.txt", f"{folder}/handoff.txt")

    def ledger(self):
        track = self.read("origin.txt")[0].split()[1]
        for leg in ("archive", "transit", "warehouse"):
            self.extract(f"legs/{leg}.log", f"track={track}", f"trace/{leg}.txt")
        shelf = self.read("trace/warehouse.txt")[0].split()[-1]
        self.copy(f"inventory/{shelf}.txt", "trace/shelf.txt")
        self.write(shelf, "trace/locator.txt")
        self.combine("trace/archive.txt", "trace/transit.txt", "trace/moves.txt")
        self.combine("trace/moves.txt", "trace/warehouse.txt", "trace/full.txt")

    def labeled_kit(self):
        tag = self.read("dispatch.txt")[0].split()[1]
        if self.windows:
            rows = self.command(f"Get-ChildItem -Path store -Recurse -Filter seal-{tag}.txt -Name")
            marker, = [line for line in rows if line.endswith(f"seal-{tag}.txt")]
            kit = "store/" + marker.replace("\\", "/").rsplit("/", 1)[0]
        else:
            rows = self.command(f"find store -name 'seal-{tag}.txt'")
            marker, = [line for line in rows if line.endswith(f"seal-{tag}.txt")]
            kit = marker.rsplit("/", 1)[0]
        self.copy(kit, "rescue", recursive=True)
        self.write(kit, "rescue/source.txt")
        self.edge("rescue/kit/index.txt", 1, "rescue/label.txt")
        self.extract("rescue/kit/index.txt", "BOX READY", "rescue/ready.txt")
        self.copy("rescue/kit/desk/pickup.txt", "rescue/pickup.txt")
        self.combine("rescue/label.txt", "rescue/pickup.txt", "rescue/handoff.txt")

    def routes(self):
        return (self.dispatch, self.alarms, self.quarantine, self.restore, self.roster,
                self.relay, self.drafts, self.depot, self.ledger, self.labeled_kit)

    def test_all_missions_require_the_requested_workspace_changes(self):
        for windows in (False, True):
            for number, solve in enumerate(self.routes(), 1):
                with self.subTest(windows=windows, mission=number):
                    self.begin(number, windows)
                    solve()
                    self.assertTrue(self.current["finished"])
                    self.assertTrue(self.current["saved"])
                    cue = self.current["cue"]
                    self.assertEqual((3, 3, ""), (cue["phase"], cue["phases"], cue["focus"]))
                    self.assertEqual(TOTALS[number - 1], self.current["solved"])
                    self.assertEqual(0, self.current["errors"])
                    self.assertEqual(self.current["task"], self.current["feedback"])
                    self.assertTrue(self.current["feedback"].strip())
                    self.assertEqual("Тренажёр: " + self.current["feedback"], self.current["history"][-1])

    def test_briefs_describe_the_artifact_at_each_end(self):
        for windows in (False, True):
            first = "\n".join(self.begin(1, windows)["history"])
            self.assertIn("В журнале поступлений", first)
            self.assertIn("принятую запись по пометке RECEIVED", first)
            second = "\n".join(self.begin(10, windows)["history"])
            self.assertIn("комплект с точной наклейкой", second)
            self.assertIn("По номеру найдите папку", second)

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

    def test_received_inventory_is_not_a_fixed_row_or_id(self):
        positions = set()
        codes = set()
        for seed in range(20):
            self.begin(1, False, seed)
            rows = [line.split() for line in self.read("intake.tsv")[1:]]
            position, = [i for i, (_, count, owner, state) in enumerate(rows)
                         if (count, owner, state) == ("25", "DESK", "RECEIVED")]
            positions.add(position)
            codes.add(rows[position][0])
        self.assertGreaterEqual(len(positions), 3)
        self.assertGreaterEqual(len(codes), 18)

    def test_seeds_change_visible_data_in_each_mission(self):
        witnesses = ("intake.tsv", "dispatch.log", "scanner.log", "versions.tsv", "registrations.log",
                     "west/send.log", "print-plan.txt", "desk/instructions.txt", "origin.txt", "dispatch.txt")
        for number, filename in enumerate(witnesses, 1):
            with self.subTest(mission=number):
                def witness(seed):
                    self.begin(number, False, seed)
                    return self.read(filename)
                first = witness(13)
                self.assertEqual(first, witness(13))
                self.assertNotEqual(first, witness(782))

    def test_mission_recovery_keeps_read_only_evidence_and_recovers_a_misplaced_item(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(3, windows)
                evidence = self.read("scanner.log")
                self.command("Set-Content scanner.log wrong" if windows else "echo wrong > scanner.log", succeeds=False)
                self.assertEqual(evidence, self.read("scanner.log"))
                incident = next(line for line in evidence if "SEAL OPEN" in line)
                item = incident.split()[0]
                self.extract("scanner.log", "SEAL OPEN", "hold/selection.txt")
                self.move(f"sorting/{item}.txt", "lost.txt")
                self.read("hold/selection.txt")
                state = self.press("F1")
                recovery = state["hint"].split("  ↵")[0]
                self.assertIn(f"vault/{item}.txt", recovery)
                self.assertIn(f"sorting/{item}.txt", recovery)
                self.command(recovery)
                self.assertEqual(1, self.current["solved"])
                self.move(f"sorting/{item}.txt", "hold")
                self.assertEqual(2, self.current["solved"])
                self.assertIn("SEAL OPEN", self.read(f"hold/{item}.txt"))

    def test_stage_reopens_and_guidance_repairs_a_blocked_destination(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                start = self.begin(1, windows)
                self.write("accidental file", "review")
                state = self.press("F1")
                repair = state["hint"].split("  ↵")[0]
                self.assertEqual(("Remove-Item " if windows else "rm ") + "review", repair)
                self.command(repair)
                rows = self.read("intake.tsv")
                chosen, = [row.split()[0] for row in rows if row.endswith("RECEIVED")]
                self.directory("review")
                self.extract("intake.tsv", "RECEIVED", "review/intake.txt")
                self.copy(f"inventory/{chosen}.txt", "review/first.txt")
                self.copy("desk/format.txt", "review/format.txt")
                self.assertEqual(3, self.current["cue"]["phase"])
                self.write("wrong version", "review/first.txt")
                self.assertEqual((2, 3), (self.current["cue"]["phase"], self.current["solved"]))
                self.assertNotEqual(start["cue"]["label"], self.current["cue"]["label"])
                self.assertEqual("review/first.txt", self.current["cue"]["focus"])

    def test_failed_pipeline_rolls_back_earlier_writes(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(1, windows)
                self.directory("review")
                self.write("protected draft", "review/slate.txt")
                invalid = ("Set-Content review/slate.txt wrong | missing-command" if windows
                           else "echo wrong > review/slate.txt | missing-command")
                self.command(invalid, succeeds=False)
                self.assertEqual(["protected draft"], self.read("review/slate.txt"))
                self.assertEqual(1, self.current["solved"])

    def test_editing_completion_history_errors_and_host_isolation(self):
        sentinel = self.data / "host-secret.txt"
        sentinel.write_text("untouched host file", encoding="utf-8")
        for windows in (False, True):
            with self.subTest(windows=windows):
                start = self.begin(1, windows)
                self.assertNotEqual(start["hint"], self.press("F1")["hint"])
                first = "Get-Content" if windows else "cat"
                self.type_line(first[:-1])
                separator = "" if windows else " "
                self.assertEqual(first + separator, self.press("Tab")["input"])
                self.type_line(" inta" if windows else "inta")
                completed = first + (r" .\intake.tsv" if windows else " intake.tsv ")
                self.assertEqual(completed, self.press("Tab")["input"])
                self.press("Enter")
                self.type_line("saved draft")
                self.assertEqual(completed, self.press("Up")["input"])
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
                valid = self.read("intake.tsv")
                self.assertTrue(valid[0].startswith("BOX"))
                self.assertFalse(self.current["failed"])

    def test_tab_completes_and_reads_paths_with_spaces(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(1, windows)
                self.command("mkdir 'meeting notes'")
                self.write("daily agenda", "meeting notes/draft agenda.txt")
                verb = "type" if windows else "cat"
                self.type_line(verb + " meet")
                folder = r"'.\meeting notes\'" if windows else r"meeting\ notes/"
                self.assertEqual(f"{verb} {folder}", self.press("Tab")["input"])
                self.assertEqual(len(f"{verb} {folder}") - int(windows), self.current["caret"])
                self.type_line("draft")
                path = r"'.\meeting notes\draft agenda.txt'" if windows else r"meeting\ notes/draft\ agenda.txt"
                self.assertEqual(f"{verb} {path}" + ("" if windows else " "), self.press("Tab")["input"])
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

    def test_layout_supplies_text_in_the_prompt_and_history_without_changing_shortcuts(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(1, windows)
                self.type_line("pw")

                def native(key, char):
                    self.engine.call("selection-key", key=key, character=char, pressed=True, repeat=False)
                    self.current = self.key(key, False)
                    return self.current["input"]

                self.assertEqual("pwй", native("Q", "й"))
                self.assertEqual("pwйЁ", native("`", "Ё"))
                self.assertEqual("pwйЁ", native("T", ""))
                self.assertEqual("pwй", self.press("Backspace")["input"])
                self.assertEqual("pw", self.press("Backspace")["input"])
                self.press("LCtrl", "R")
                native("Q", "й")
                self.assertEqual("reverse-search", self.terminal_window()["focus"])
                self.assertEqual("й", self.terminal_window()["query"])
                self.assertEqual("pw", self.press("Esc")["input"])
                self.assertEqual("pwd", native("D", "d"))
                self.assertEqual(0, self.current["solved"])

    def test_layout_badge_tracks_the_event_and_ignores_invalid_metadata_and_paused_input(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                start = self.engine.call("selection-start", id="field-terminal-01",
                                         desktopProfile="windows" if windows else "ubuntu", nativeLayout="RU")
                self.assertEqual("RU", start["scene"]["layout"])
                for layout in ("", "JP", "ru", {}, None):
                    self.engine.call("selection-key", key="Left", character="", nativeLayout=layout, pressed=True)
                    self.assertEqual("RU", self.key("Left", False)["scene"]["layout"])
                self.engine.call("selection-pause")
                paused = self.engine.call("selection-key", key="Q", character="q", nativeLayout="EN", pressed=True)
                self.assertEqual("RU", paused["scene"]["layout"])
                self.assertEqual("", paused["input"])
                self.engine.call("selection-resume")
                self.key("Q", False)
                real = self.engine.call("selection-key", key="Q", character="q", nativeLayout="EN", pressed=True)
                self.assertEqual("EN", real["scene"]["layout"])
                self.assertEqual("q", self.key("Q", False)["input"])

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
                if windows:
                    self.assertIsNone(completion)
                    first_choice = self.current["input"]
                    self.assertTrue(first_choice.startswith("Get-"))
                    self.press("LShift", "Tab")
                    self.assertIsNone(self.terminal_window()["terminalCompletion"])
                    last_choice = self.current["input"]
                    self.assertNotEqual(first_choice, last_choice)
                    self.press("Esc")
                    self.type_line("Get-")
                    self.press("LCtrl", "Space")
                    menu = self.terminal_window()["terminalCompletion"]
                    self.assertEqual((first_choice, last_choice), (menu["options"][0], menu["options"][-1]))
                    self.press("Esc")
                    self.assertEqual("Get-", self.current["input"])
                else:
                    self.assertGreater(len(completion["options"]), 1)
                    self.assertEqual(-1, completion["index"])
                    self.assertEqual("c", self.current["input"])
                completed = self.current["input"]
                self.press("Esc")
                self.assertEqual("" if windows else completed, self.current["input"])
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
        older = "cat intake.tsv"
        newer = "echo intake preview"
        self.command(older)
        self.command(newer)
        self.type_line("echo unfinished")
        self.press("LShift", "Left")
        before = self.terminal_window()
        history = self.current["history"]
        self.press("LCtrl", "R")
        self.assertEqual("reverse-search", self.terminal_window()["focus"])
        self.type_line("intake")
        self.assertEqual("intake", self.terminal_window()["query"])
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
        self.assertGreater(self.current["history"].count("intake preview"),
                           history.count("intake preview"))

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
                self.command("cd inventory")
                caption = expected if windows else expected + "/inventory"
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
                self.press("Esc")
                self.assertEqual("", self.current["input"])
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
                expected = "echo verified history" if windows else draft
                self.assertEqual(expected, self.current["input"])
                self.assertEqual(expected.index("verified") if windows else len(draft), self.current["caret"])

                self.window_pointer("menu")
                self.assertFalse(self.window_pointer("dismiss")["menu"])
                self.window_pointer("menu")
                self.window_pointer("option", str(clear))
                self.assertEqual([], self.current["history"])
                self.assertEqual(expected, self.current["input"])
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
