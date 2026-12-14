"""The result must come from the requested files and operations."""
import re

import test_field_terminal as terminals
import test_live_broadcast as broadcast
from test_selection_live import EditorCase


class FieldTerminalSourceProofTests(EditorCase):
    begin = terminals.FieldTerminalTests.begin
    type_line = terminals.FieldTerminalTests.type_line
    press = terminals.FieldTerminalTests.press
    command = terminals.FieldTerminalTests.command
    quote = terminals.FieldTerminalTests.quote
    read = terminals.FieldTerminalTests.read
    write = terminals.FieldTerminalTests.write
    copy = terminals.FieldTerminalTests.copy
    enter = broadcast.NightShift.enter
    terminal = broadcast.NightShift.terminal
    gesture = broadcast.NightShift.gesture
    start_chapter = broadcast.NightShift.start_chapter
    complete = broadcast.NightShift.complete

    def start_newsroom(self, windows):
        self.windows = windows
        desktop = 'windows' if windows else 'ubuntu'
        for chapter in (1, 2):
            for slot in range(6):
                finished = self.complete(self.start_chapter(chapter, seed=13 + slot, desktop=desktop))
                self.assertEqual(slot + 1, finished['story']['collected'])
        self.current = self.start_chapter(3, seed=41, desktop=desktop)
        return re.search(r'WP-(\d+)', self.current['task'])[0]

    def run_for(self, bash, powershell, solved, *, succeeds=True):
        self.command(powershell if self.windows else bash, succeeds=succeeds)
        self.assertEqual(solved, self.current['solved'], self.current['feedback'])

    def test_reads_assembly_and_measurement_are_required_even_after_a_real_read(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                if windows:
                    self.path.unlink()
                    self.engine = self.open()
                tag = self.start_newsroom(windows)
                ticket = tag[3:]
                call_text = f'20:04  {tag}  CALL  landing  KEYS'
                call = self.quote(call_text)
                reply = f'20:51  {tag}  RECEIVED  scan-{ticket}-02.jpg'
                hold = f'20:53  {tag}  HOLD  remove from 21:00'

                self.run_for('echo 3 > night/count.txt', 'Set-Content night/count.txt 3', 0)
                self.run_for(f'cat calls.log | echo {call} > night/call.txt',
                             f'Get-Content calls.log | Write-Output {call} | Set-Content night/call.txt', 0,
                             succeeds=not windows)
                if windows:
                    self.command(f'Write-Output {call} | Set-Content night/call.txt')
                    self.assertEqual(0, self.current['solved'])
                self.assertIn('Содержимое совпало', self.current['feedback'])
                self.assertGreater(self.current['errors'], 0)
                self.run_for(f'echo {call} > decoy.txt', f'Set-Content decoy.txt {call}', 0)
                self.run_for(f"grep -F '{tag}' decoy.txt > night/call.txt",
                             f"Get-Content decoy.txt | Select-String -SimpleMatch '{tag}' | Set-Content night/call.txt", 0)

                self.run_for(f"cat calls.log | grep -E '{tag}' > stage.txt",
                             f"Select-String -SimpleMatch -Pattern '{tag}' -Path calls.log | "
                             'Write-Output | Select-Object -ExpandProperty Line > stage.txt', 0)
                self.copy('stage.txt', 'night/call.txt')
                self.assertEqual(1, self.current['solved'])
                self.run_for(f'echo {call} > night/call.txt | no-such-command',
                             f'Write-Output {call} | Set-Content night/call.txt | No-Such-Command', 1,
                             succeeds=False)
                self.run_for(f'echo {call} > night/call.txt', f'Set-Content night/call.txt {call}', 0)
                self.assertIn(call_text, self.read('calls.log'))
                before_demo = self.press('F7')
                demo = self.engine.call('selection-demo')['steps']
                self.assertEqual(0, demo[0]['state']['solved'])
                self.assertEqual(1, demo[-1]['state']['solved'])
                self.current = self.engine.call('selection-demo-end', session=before_demo['session'])
                self.assertEqual(0, self.current['solved'])
                self.copy('stage.txt', 'night/call.txt')
                self.assertEqual(1, self.current['solved'])
                self.run_for(f"grep -F -h '{tag}' cut.log > night/desk.txt",
                             f"Get-Content cut.log | Select-String -SimpleMatch '{tag}' | "
                             'Select-Object -ExpandProperty Line | Set-Content night/desk.txt', 2)

                first_fragment = 'Get-Content night/call.txt | Set-Content night/landing.txt'
                second_fragment = 'Get-Content night/desk.txt | Add-Content night/landing.txt'
                if windows:
                    self.write(call_text, 'night/landing.txt')
                    self.assertIn('gc night/call.txt,night/desk.txt | Set-Content night/landing.txt',
                                  self.press('F1')['hint'])
                self.run_for('cat night/call.txt > night/landing.txt', first_fragment, 2)
                if windows:
                    self.assertIn(second_fragment, self.press('F1')['hint'])
                self.write(reply, 'night/landing.txt', append=True)
                self.write(hold, 'night/landing.txt', append=True)
                self.assertEqual(2, self.current['solved'])
                self.run_for('cat night/desk.txt night/call.txt > night/landing.txt',
                             'gc night/desk.txt,night/call.txt | Set-Content night/landing.txt', 2)
                self.run_for('cat decoy.txt night/desk.txt > night/landing.txt',
                             'gc decoy.txt,night/desk.txt | Set-Content night/landing.txt', 2)
                self.assertIn('Содержимое совпало', self.current['feedback'])
                self.run_for('cat night/call.txt > night/landing.txt',
                             'Get-Content night/call.txt | Set-Content night/landing.txt', 2)
                self.run_for('cat night/desk.txt >> night/landing.txt',
                             'Get-Content night/desk.txt | Add-Content night/landing.txt', 3)
                actual_document = [call_text, reply, hold]
                history = self.current['history']
                preview = history.index('Тренажёр: файл night/landing.txt')
                self.assertEqual([f'Тренажёр: │ {row}' for row in actual_document],
                                 history[preview + 1:preview + 4])
                self.assertEqual(actual_document, self.read('night/landing.txt'))

                self.run_for('cat night/landing.txt | echo 3 > night/count.txt',
                             'Get-Content night/landing.txt | Write-Output 3 | Set-Content night/count.txt', 3,
                             succeeds=not windows)
                self.run_for('cat night/desk.txt > unrelated.txt',
                             'Get-Content night/desk.txt | Set-Content unrelated.txt', 3)
                self.write('extra line', 'unrelated.txt', append=True)
                self.run_for('wc -l < unrelated.txt > night/count.txt',
                             'Get-Content unrelated.txt | Measure-Object -Line | '
                             'Select-Object -ExpandProperty Lines | Set-Content night/count.txt', 3)
                self.run_for('head -n 1 night/landing.txt > piece.txt',
                             'Get-Content night/landing.txt -TotalCount 1 | Set-Content piece.txt', 3)
                self.run_for('cat piece.txt piece.txt piece.txt > repeated.txt',
                             'Get-Content piece.txt | Set-Content repeated.txt', 3)
                if windows:
                    self.command('Get-Content piece.txt | Add-Content repeated.txt')
                    self.command('Get-Content piece.txt | Add-Content repeated.txt')
                self.run_for('wc -l < repeated.txt > night/count.txt',
                             'Get-Content repeated.txt | Measure-Object -Line | '
                             'Select-Object -ExpandProperty Lines | Set-Content night/count.txt', 3)

                self.run_for('sort night/landing.txt | wc -l > night/count.txt',
                             'Get-Content night/landing.txt | Sort-Object | Measure-Object | '
                             'Select-Object -ExpandProperty Count | Set-Content night/count.txt', 4)
                self.run_for('echo 3 > night/count.txt', 'Set-Content night/count.txt 3', 3)
                self.run_for('wc -l < night/landing.txt > night/count.txt',
                             'Get-Content night/landing.txt -Raw | Measure-Object -Line | Write-Output | '
                             'Select-Object -ExpandProperty Lines | Set-Content night/count.txt', 4)
                self.copy('night/landing.txt', f'copy/wp-{ticket}.txt')
                self.assertEqual((5, True, 1), (self.current['solved'], self.current['saved'],
                                                self.current['story']['collected']))

    def test_ordinary_lesson_credits_a_copied_source_but_not_identical_literal_input(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(3, windows)
                self.copy('scanner.log', 'clone.log')
                incident = next(row for row in self.read('scanner.log') if 'SEAL OPEN' in row)
                self.write(incident, 'hold/selection.txt')
                self.assertEqual(0, self.current['solved'])
                if windows:
                    self.command(f'Select-String MISSING clone.log | Write-Output {self.quote(incident)} | '
                                 'Set-Content hold/selection.txt')
                    self.assertEqual(0, self.current['solved'])
                self.run_for("grep -F 'SEAL OPEN' < clone.log > hold/selection.txt",
                             "Get-Content clone.log | Select-String -SimpleMatch 'SEAL OPEN' | "
                             'Write-Output | Set-Content hold/selection.txt', 1)

    def test_powershell_combines_literal_paths_in_order_and_keeps_commas_in_names(self):
        self.begin(2, True)
        self.write("NORTH", 'hall A.txt')
        self.write("SOUTH", 'hall,B.txt')
        self.write("WEST", 'west.txt')
        self.write("AFTER", 'hall A.txt', append=True)
        self.assertEqual(["NORTH", "AFTER", "SOUTH", "WEST"],
                         self.command("Get-Content 'hall A.txt', 'hall,B.txt',west.txt"))
        self.assertEqual(["AFTER", "SOUTH"],
                         self.command("gc -Tail 1 -Path 'hall A.txt','hall,B.txt'"))
        self.assertEqual(["WEST", "SOUTH", "NORTH"],
                         self.command("gc -LiteralPath west.txt, 'hall,B.txt', 'hall A.txt' -TotalCount 1"))
        self.command("gc west.txt,'hall A.txt' | measure -Line | select -Expand Lines | Set-Content result.txt")
        self.assertEqual(["3"], self.read("result.txt"))
        for bad in ["gc west.txt,", "gc ,west.txt", "gc west.txt,,west.txt",
                    "gc -Tail 1,3 west.txt", "gc -Path west.txt 'hall A.txt',west.txt",
                    "gc west.txt,missing.txt | Set-Content result.txt",
                    "gc -Path west.txt,west.txt -Wait", "Set-Content west.txt,out.txt dummy",
                    "gc west.txt, -Tail 1", "gc -Path,'hall A.txt'",
                    "gc " + ",".join(["west.txt"]*33)]:
            with self.subTest(line=bad):
                self.command(bad, succeeds=False)
        self.assertEqual(["3"], self.read("result.txt"))
        self.assertEqual(["WEST"], self.read("west.txt"))
        self.assertEqual(0, self.current["solved"])

    def test_path_completion_in_assembly_changes_only_the_current_list_item(self):
        for seed in (417, 1176):
            with self.subTest(seed=seed):
                self.windows = True
                self.current = self.engine.call("selection-start", id="field-terminal-08",
                    desktopProfile="windows", seed=seed, verifyClock=True, practiceSeconds=600)
                instructions = dict(row.split() for row in self.read("desk/instructions.txt"))
                depot = instructions["DESTINATION"]
                self.command(f"mkdir {depot}")
                header = self.read("parts/header.txt")
                cargo = self.read("parts/cargo.txt")
                prefix = "gc parts/header.txt,parts/"
                self.type_line(prefix + "ca")
                completed = self.press("Tab")
                self.assertEqual(prefix + "cargo.txt", completed["input"])
                self.assertEqual(1, completed["solved"])
                self.type_line(f" | Set-Content {depot}/manifest.txt")
                self.assertEqual(2, self.press("Enter")["solved"])
                self.assertEqual(header + cargo, self.read(f"{depot}/manifest.txt"))
                skills = {row["id"]: row for row in self.engine.call("selection-finish")["practice"]["skills"]}
                self.assertEqual((1, 1),
                                 (skills["shell-complete"]["solved"], skills["shell-complete"]["independent"]))
                self.assertNotIn("shell-history", skills)

    def test_completion_keeps_quoted_commas_and_later_pipeline_stages(self):
        self.begin(1, True)
        self.write("HEADER", "hall A.txt")
        self.write("DETAIL", "hall,B.txt")
        self.write("DECOY", "hall,Backup.txt")
        first = "Get-Content -LiteralPath 'hall A.txt',"
        token, suffix = "'hall,B'", " | Set-Content result.txt"
        draft = first + token + suffix
        self.type_line(draft)
        for _ in suffix + "'":
            self.press("Left")
        self.press("LCtrl", "Space")
        self.press("Right")
        self.assertEqual(first + r"'.\hall,Backup.txt'" + suffix, self.current["input"])
        self.press("Esc")
        self.assertEqual(draft, self.current["input"])
        self.press("LCtrl", "Space")
        history = self.current["history"]
        self.press("Enter")
        self.assertEqual(history, self.current["history"])
        self.assertEqual(first + r"'.\hall,B.txt'" + suffix, self.current["input"])
        self.assertEqual(len(first + r"'.\hall,B.txt'"), self.current["caret"])
        self.press("Enter")
        self.assertEqual(["HEADER", "DETAIL"], self.read("result.txt"))
        self.assertEqual(0, self.current["solved"])

        self.begin(1, False)
        self.write("DETAIL", "hall,B.txt")
        self.type_line("cat hall,B")
        self.assertEqual(r"cat hall\,B.txt ", self.press("Tab")["input"])
        self.press("Enter")
        self.assertEqual("DETAIL", self.current["history"][-1])

    def test_confirmation_request_names_the_inbox_and_excludes_other_replies(self):
        for windows in (True, False):
            with self.subTest(windows=windows):
                self.begin(6, windows)
                sent = self.read("west/send.log")
                replies = self.read("east/receive.log")
                sent_tokens = {row.split()[2] for row in sent if row.split()[1] == "SENT"}
                target, = [row for row in replies
                           if row.split()[1] == "ACK" and row.split()[2] in sent_tokens]
                token = target.split()[2]
                self.assertEqual(1, sum(token in row for row in sent))
                if self.current["cue"]["focus"] == "proof/sent.txt":
                    self.run_for(f"grep -F '{token}' west/send.log > proof/sent.txt",
                                 f"gc west/send.log | sls '{token}' | Set-Content proof/sent.txt", 1)
                task = self.current["task"]
                self.assertIn("east/receive.log", task)
                self.assertIn("proof/ack.txt", task)
                self.assertIn("east/receive.log", self.press("F1")["hint"])
                start = self.current["solved"]
                self.run_for("grep -F ACK east/receive.log > proof/ack.txt",
                             "gc east/receive.log | sls ACK | Set-Content proof/ack.txt", start)
                self.run_for(f"grep -F 'ACK {token}' east/receive.log > proof/ack.txt",
                             f"gc east/receive.log | sls 'ACK {token}' | Set-Content proof/ack.txt", start+1)
                self.assertEqual([target], self.read("proof/ack.txt"))


    def test_roster_requires_unique_sort_of_the_current_attendance_not_a_typed_list(self):
        for windows in (True, False):
            with self.subTest(windows=windows):
                self.begin(5, windows)
                active = "attendance/active.txt"
                roster = "attendance/roster.txt"
                self.run_for(f"grep -F 'ACTIVE ' registrations.log > {active}",
                             f"gc registrations.log | sls 'ACTIVE ' | Set-Content {active}", 1)
                original = self.read(active)
                unique = sorted(set(original))
                self.assertGreater(len(original), len(unique))
                for i, line in enumerate(unique):
                    self.write(line, roster, append=i > 0)
                self.assertEqual(1, self.current["solved"])
                self.assertIn("Содержимое совпало", self.current["feedback"])
                self.run_for(f"sort -u {roster} > wrong.txt",
                             f"gc {roster} | Sort-Object -Unique | Set-Content wrong.txt", 1)
                self.copy("wrong.txt", roster)
                self.assertEqual(1, self.current["solved"])
                self.run_for(f"sort {active} > {roster}",
                             f"gc {active} | Sort-Object | Set-Content {roster}", 1)
                self.run_for(f"sort -u {active} > list.txt",
                             f"gc {active} | sort -Unique | Set-Content list.txt", 1)
                self.assertEqual(unique, self.read("list.txt"))
                self.copy("list.txt", roster)
                self.assertEqual(2, self.current["solved"])
                self.run_for(f"cat {active} | sort | uniq > {roster}",
                             f"Get-Content {active} | Sort-Object -Unique | Set-Content {roster}", 2)


    def test_scored_unique_sort_tracks_real_switches_and_operators_without_spaces(self):
        for windows in (True, False):
            with self.subTest(windows=windows):
                self.windows = windows
                self.current = self.engine.call("selection-start", id="field-terminal-05",
                    desktopProfile="windows" if windows else "ubuntu", seed=13, verifyClock=True,
                    practiceSeconds=600)
                self.run_for("grep -F 'ACTIVE ' registrations.log>attendance/active.txt",
                             "gc registrations.log|sls 'ACTIVE '|Set-Content attendance/active.txt", 1)
                self.run_for("sort -u attendance/active.txt>attendance/roster.txt",
                             "gc attendance/active.txt|sort -unique|Set-Content attendance/roster.txt", 2)
                rows = self.engine.call('selection-finish')['practice']['skills']
                skills = {row['id']: row['solved'] for row in rows}
                self.assertEqual((1, 1, 1, 2), tuple(skills.get(k) for k in
                                 ('grep', 'sort', 'unique', 'redirect')), skills)
                self.assertEqual(2 if windows else 0, skills.get('pipeline', 0))

    def prepare_inventory(self, windows, *, practice=False):
        self.windows = windows
        self.current = self.engine.call("selection-start", id="field-terminal-01", seed=13,
                                       desktopProfile="windows" if windows else "ubuntu",
                                       practiceSeconds=600 if practice else 0, verifyClock=True)
        self.command("mkdir review")
        terminals.FieldTerminalTests.extract(self, "intake.tsv", "RECEIVED", "review/intake.txt")
        self.copy("desk/format.txt", "review/format.txt")
        self.assertEqual(3, self.current["solved"])
        ticket = self.read("review/intake.txt")[0].split()[0]
        return f"inventory/{ticket}.txt"

    def test_delivery_needs_the_requested_source_after_typing_or_replacing_a_correct_copy(self):
        for windows in (True, False):
            with self.subTest(windows=windows):
                source = self.prepare_inventory(windows)
                dest = "review/first.txt"
                lines = self.read(source)
                self.assertEqual(3, len(lines))
                for i, line in enumerate(lines):
                    self.write(line, dest, append=i > 0)
                self.assertEqual(3, self.current["solved"])
                self.assertEqual(1, self.current["errors"])
                self.assertIn("Содержимое совпало", self.current["feedback"])
                self.assertEqual(lines, self.read(dest))
                self.assertFalse(self.current["saved"])
                self.copy(dest, "lookalike.txt")
                self.copy(source, dest)
                self.assertEqual(4, self.current["solved"])
                self.copy("lookalike.txt", dest)
                self.assertEqual(3, self.current["solved"])
                self.assertEqual(2, self.current["errors"])
                self.assertIn("Содержимое совпало", self.current["feedback"])
                self.copy(source, "staged.txt")
                self.copy("staged.txt", dest)
                self.assertEqual(4, self.current["solved"])
                terminals.FieldTerminalTests.combine(self, "review/intake.txt", "review/format.txt", "review/bounds.txt")
                self.assertTrue(self.current["finished"] and self.current["saved"])
                self.assertEqual(2, self.current["errors"])

    def test_streaming_and_copying_a_real_document_are_distinct_credit(self):
        for windows in (True, False):
            for streaming in (True, False):
                with self.subTest(windows=windows, streaming=streaming):
                    source = self.prepare_inventory(windows, practice=True)
                    if streaming:
                        self.run_for(f"cat {source} > review/first.txt",
                                     f"Get-Content {source} | Set-Content review/first.txt", 4)
                    else:
                        self.copy(source, "review/first.txt")
                        self.assertEqual(4, self.current["solved"])
                    self.assertEqual(0, self.current["errors"])
                    skills = self.engine.call("selection-finish")["practice"]["skills"]
                    count = {row["id"]: row["solved"] for row in skills}
                    self.assertEqual(1 if streaming else 2, count.get("cp"), count)


    def test_out_of_order_copy_does_not_count_literals_or_charge_again_on_inspection(self):
        for windows in (True, False):
            with self.subTest(windows=windows):
                self.begin(1, windows)
                self.command("mkdir review")
                original = self.read("desk/format.txt")
                dest = "review/format.txt"
                for i, line in enumerate(original):
                    self.write(line, dest, append=i > 0)
                self.assertEqual((1, 1), (self.current["solved"], self.current["errors"]))
                self.assertIn("Содержимое совпало", self.current["feedback"])
                self.assertEqual(original, self.read(dest))
                self.assertEqual(1, self.current["errors"])
                self.assertEqual("review/intake.txt", self.current["cue"]["focus"])
                self.copy("desk/format.txt", dest)
                self.assertEqual((2, 1), (self.current["solved"], self.current["errors"]))
                self.assertEqual("review/intake.txt", self.current["cue"]["focus"])
