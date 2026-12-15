"""Exercise task validation and native line editing through the public controller."""
from pathlib import PurePosixPath
import re

import test_field_terminal as terminals
from test_selection_live import EditorCase


class FieldTerminalResultTests(EditorCase):
    begin = terminals.FieldTerminalTests.begin
    type_line = terminals.FieldTerminalTests.type_line
    press = terminals.FieldTerminalTests.press
    command = terminals.FieldTerminalTests.command
    quote = terminals.FieldTerminalTests.quote
    read = terminals.FieldTerminalTests.read
    copy = terminals.FieldTerminalTests.copy
    move = terminals.FieldTerminalTests.move
    extract = terminals.FieldTerminalTests.extract

    def start_card(self, windows, group, number, *, seed=13, practice=False, recall=False):
        self.windows = windows
        self.current = self.engine.call('selection-start', id=f'field-{group}-{number:02}',
                                        desktopProfile='windows' if windows else 'ubuntu', seed=seed,
                                        verifyClock=True, practiceSeconds=600 if practice else 0, recall=recall)
        return self.current

    def test_assembly_shows_stored_document_without_replacing_shell_output(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.start_card(windows, 'terminal', 8, practice=True)
                notes = dict(row.split() for row in self.read('desk/instructions.txt'))
                folder = notes['DESTINATION']
                output = f'{folder}/manifest.txt'
                preview = f'Тренажёр: файл {output}'
                receipt = f'{folder}/receipt.txt'
                first, second = 'parts/header.txt', 'parts/cargo.txt'
                rows = self.read(first) + self.read(second)
                self.command(('New-Item -ItemType Directory -Path ' if windows else 'mkdir ') + folder)
                self.command(('Get-Content ' if windows else 'cat ') + f'{folder}/missing.txt',
                             succeeds=False)
                self.extract(first, 'NO SUCH ROW', output)
                self.assertNotIn(preview, self.current['history'])
                self.command(f'Get-Content {first} | Set-Content {output}' if windows
                             else f'cat {first} > {output}')
                self.assertEqual(1, self.current['solved'])
                self.assertNotIn(preview, self.current['history'])
                # A valid assembly at a different destination is not the requested document.
                cmd = (f'Get-Content {first},{second} | Set-Content ' if windows else f'cat {first} {second} > ')
                self.assertEqual([], self.command(cmd + f'{folder}/other.txt'))
                self.assertEqual(1, self.current['solved'])
                self.assertNotIn(preview, self.current['history'])
                self.assertEqual([], self.command(cmd + output))
                history = self.current['history']
                at = history.index(preview)
                self.assertEqual([f'Тренажёр: │ {row}' for row in rows],
                                 history[at + 1:at + 1 + len(rows)])
                self.assertEqual(2, self.current['solved'])
                self.assertEqual(rows, self.read(output))
                self.assertEqual(1, self.current['history'].count(preview))
                # Rewriting the right file with incomplete data invalidates the result.
                self.command(f'Get-Content {first} | Set-Content {output}' if windows
                             else f'cat {first} > {output}')
                self.assertEqual(1, self.current['solved'])
                self.assertEqual(1, self.current['history'].count(preview))
                self.command(cmd + output)
                self.assertEqual(2, self.current['history'].count(preview))
                self.count_for_assembly(output, f'{folder}/count.txt')
                self.move(notes['RECEIPT'], receipt)
                self.extract('vault/stub.txt', 'STAMP ', f'{folder}/stamp.txt')
                # Submitting the last command replaces the history with the next set.
                finish = (f'Get-Content {output},{receipt} | Set-Content {folder}/handoff.txt' if windows
                          else f'cat {output} {receipt} > {folder}/handoff.txt')
                self.assertEqual(finish, self.type_line(finish)['input'])
                self.key('Enter')
                self.current = self.key('Enter', False)
                self.assertEqual(1, self.current['practice']['completed'])
                self.assertFalse(self.current['practice']['done'])
                self.assertFalse(self.current['finished'])
                self.assertTrue(self.path.exists())

    def count_for_assembly(self, source, target):
        self.command(f'Get-Content {source} | Measure-Object -Line | Select-Object -ExpandProperty Lines | Set-Content {target}'
                     if self.windows else f'wc -l < {source} > {target}')

    def test_exact_kit_rejects_an_extra_seal_and_can_be_repaired(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(10, windows)
                seal = self.read('dispatch.txt')[0].split()[1]
                marker = f'seal-{seal}.txt'
                decoy = f'seal-{seal}X.txt'
                if windows:
                    rows = self.command('Get-ChildItem -Path store -Recurse -Filter seal-*.txt -Name')
                    rows = ['store/' + row.replace('\\','/') for row in rows]
                else:
                    rows = self.command("find store -name 'seal-*.txt'")
                real_dir = str(next(PurePosixPath(line).parent for line in rows if line.endswith(marker)))
                wrong_dir = str(next(PurePosixPath(line).parent for line in rows if line.endswith(decoy)))
                self.copy(wrong_dir, 'rescue', recursive=True)
                self.assertEqual((0, 1), (self.current['solved'], self.current['errors']))
                self.assertIn('посторонние', self.current['feedback'])
                self.copy(real_dir, 'rescue', recursive=True)
                self.assertEqual((0, 1), (self.current['solved'], self.current['errors']))
                self.assertTrue(self.read(f'rescue/kit/{decoy}'))
                exact = f'Get-ChildItem -Path store -Recurse -Filter {marker} -Name' if windows else f"find store -name '{marker}'"
                self.command(exact)
                help_text = self.press('F1')['hint']
                self.assertIn(f'rescue/kit/{decoy}', help_text)
                self.command(('Remove-Item ' if windows else 'rm ') + f'rescue/kit/{decoy}')
                self.assertEqual((1, 1), (self.current['solved'], self.current['errors']))
                self.assertEqual(['STATE BROKEN'], self.read(f'{wrong_dir}/{decoy}')[1:])
                self.assertEqual(['STATE INTACT'], self.read(f'{real_dir}/{marker}')[1:])

    def test_new_source_file_does_not_change_the_expected_kit(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(10, windows)
                seal = self.read('dispatch.txt')[0].split()[1]
                marker = f'seal-{seal}.txt'
                if windows:
                    rows = self.command(f'Get-ChildItem -Path store -Recurse -Filter {marker} -Name')
                    rows = ['store/' + row.replace('\\', '/') for row in rows]
                else:
                    rows = self.command(f"find store -name '{marker}'")
                real_dir = str(PurePosixPath(rows[0]).parent)
                self.command(f'Set-Content {real_dir}/extra.txt other' if windows else f'echo other > {real_dir}/extra.txt')
                self.copy(real_dir, 'rescue', recursive=True)
                self.assertEqual((0, 1), (self.current['solved'], self.current['errors']))
                self.assertEqual(['other'], self.read('rescue/kit/extra.txt'))
                self.command(('Remove-Item ' if windows else 'rm ') + 'rescue/kit/extra.txt')
                self.assertEqual((1, 1), (self.current['solved'], self.current['errors']))

    def test_same_content_with_a_different_origin_does_not_confirm_transfer(self):
        for windows in (False, True):
            for seed in (12, 13):
                with self.subTest(windows=windows, seed=seed):
                    self.begin(3, windows, seed=seed)
                    incident = next(row for row in self.read('scanner.log') if 'SEAL OPEN' in row)
                    item = incident.split()[0]
                    source, backup, target = f'sorting/{item}.txt', f'vault/{item}.txt', f'hold/{item}.txt'
                    self.extract('scanner.log', 'SEAL OPEN', 'hold/selection.txt')
                    if seed == 13:
                        self.command(('Remove-Item ' if windows else 'rm ') + source)
                    self.copy(backup, target)
                    self.assertEqual((1, 1), (self.current['solved'], self.current['errors']))
                    self.assertIn('копи', self.current['feedback'])
                    if seed == 13:
                        self.copy(backup, source)
                        self.assertEqual(1, self.current['solved'])
                        self.move(source, target)
                    else:
                        self.copy(source, target)
                    self.assertEqual((2, 1), (self.current['solved'], self.current['errors']))

    def test_next_example_needs_another_request_after_observation(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.start_card(windows, 'terminal', 9, practice=True, recall=True)
                show = self.press('F1')
                read = 'Get-Content origin.txt' if windows else 'cat origin.txt'
                self.assertTrue(show['hint'].startswith(read))
                origin = self.command(read)
                self.assertEqual(0, self.current['solved'])
                self.assertNotIn('↵', self.current['hint'])
                self.assertNotIn('↵', self.press('LCtrl', 'F1')['hint'])
                ident = re.search(r'TRK-\d+', origin[0])[0]
                leg = re.search(r'legs/(\w+)\.log', self.current['task'])[1]
                self.extract(f'legs/{leg}.log', f'track={ident}', f'trace/{leg}.txt')
                self.assertEqual(1, self.current['solved'])
                final = self.advance(600000)
                skills = {row['id']: row for row in final['practice']['skills']}
                self.assertEqual(1, skills['read']['assisted'])
                self.assertEqual(1, skills['grep']['independent'])
                self.assertEqual(0, final['errors'])

    def test_windows_control_c_and_cut_respect_selection_bash_interrupts(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(1, windows)
                self.type_line('whole text')
                for _ in range(4):
                    self.press('LShift','Left')
                backed = self.press('LCtrl','C')
                if windows:
                    self.assertEqual(('whole text', 'text'), (backed['input'], backed['scene']['clipboard']))
                    cut = self.press('LCtrl','X')
                    self.assertEqual(('whole ', 'text'), (cut['input'], cut['scene']['clipboard']))
                    self.assertEqual('whole text', self.press('LCtrl','V')['input'])
                    self.assertEqual('', self.press('LCtrl','C')['input'])
                else:
                    self.assertEqual(('', 'pwd'), (backed['input'], backed['scene']['clipboard']))
                self.assertEqual((0, 0), (self.current['solved'], self.current['errors']))

    def test_bash_control_g_restores_the_original_draft_and_selection(self):
        self.begin(1, False)
        self.command('cat intake.tsv')
        self.type_line('partial draft')
        before = self.press('LShift','Left')
        self.press('LCtrl','R')
        self.type_line('cat')
        restored = self.press('LCtrl','G')
        self.assertEqual((before['input'], before['caret'], before['inputAnchor']),
                         (restored['input'], restored['caret'], restored['inputAnchor']))
        self.assertEqual(0, restored['errors'])

    def test_follow_starting_with_last_line_waits_for_the_new_marker(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.begin(2, windows)
                self.extract('dispatch.log','WAIT ','review/pending.txt')
                before = self.read('dispatch.log')[-1]
                line = 'Get-Content dispatch.log -Tail 1 -Wait' if windows else 'tail -n 1 -f dispatch.log'
                output = self.command(line)
                self.assertEqual([before], output)
                self.assertTrue(self.current['following'])
                self.press('LCtrl','C')
                self.assertEqual(1, self.current['solved'])
                self.command(line)
                self.current = self.advance(1600)
                self.press('LCtrl','C')
                self.assertEqual(3, self.current['solved'])
                self.assertTrue(self.current['prompt'])

    def test_bash_grep_distinguishes_basic_patterns_and_names_matching_files(self):
        self.begin(1, False)
        self.command('echo READY > one.txt')
        self.command('echo WAIT > two.txt')
        self.assertEqual([], self.command("grep 'READY|WAIT' one.txt two.txt"))
        self.assertEqual(['one.txt:1:READY', 'two.txt:1:WAIT'],
                         self.command("grep -En 'READY|WAIT' one.txt two.txt"))
        self.assertEqual(['READY', 'WAIT'], self.command("grep -Eh 'READY|WAIT' one.txt two.txt"))
        self.assertEqual(['one.txt:0', 'two.txt:1'], self.command('grep -Fc WAIT one.txt two.txt'))
        self.assertEqual(['READY'], self.command("grep 'RE\\(AD\\)Y' one.txt"))

    def test_basic_folder_instructions_name_the_folder_that_is_checked(self):
        for windows in (False, True):
            with self.subTest(windows=windows):
                self.start_card(windows, 'basics', 4)
                for _ in range(4):
                    coach = self.current['coach']
                    if not coach['command']:
                        coach=self.press('F1')['coach']
                    self.command(coach['command'])
                task = self.current['task']
                expected = task.split()[-1].strip('.')
                self.assertEqual('copies', expected)
                self.assertIn(expected, self.press('F1')['coach']['help'])
                self.command(f'mkdir {expected}')
                self.assertEqual((5, 0), (self.current['solved'], self.current['errors']))
