"""Distinguish a missing object, an empty string, and a forwarded object."""

import test_field_terminal as terminal
from test_selection_live import EditorCase


class FieldPowerShellStreamTests(EditorCase):
    begin = terminal.FieldTerminalTests.begin
    type_line = terminal.FieldTerminalTests.type_line
    command = terminal.FieldTerminalTests.command
    read = terminal.FieldTerminalTests.read
    write = terminal.FieldTerminalTests.write
    quote = terminal.FieldTerminalTests.quote

    def setUp(self):
        super().setUp()
        self.begin(1, True)
        self.command('New-Item empty.txt')
        self.write('', 'blank.txt')
        self.write('HIT alpha', 'flow.log')
        self.write('other', 'flow.log', append=True)
        self.write('HIT beta', 'flow.log', append=True)


    def test_zero_objects_do_not_execute_file_actions(self):
        self.write("original", "keep.txt")
        for command in ("Get-Content keep.txt", "Get-ChildItem -Name", "Test-Path keep.txt",
                        "New-Item -ItemType Directory -Path folder", "New-Item fresh.txt -Value text",
                        "Copy-Item keep.txt moved.txt", "Move-Item keep.txt moved.txt",
                        "Rename-Item -Path keep.txt -NewName moved.txt",
                        "Remove-Item -LiteralPath keep.txt", "Set-Location .."):
            with self.subTest(command=command):
                self.assertEqual([], self.command("Get-Content empty.txt | " + command))
        self.assertEqual([], self.command("gc empty.txt | Select-String HIT -Path flow.log | rm keep.txt"))
        self.assertEqual(["0"], self.command("gc empty.txt | measure | select -Expand Count"))
        for path in ("folder", "fresh.txt", "moved.txt"):
            self.assertEqual(["False"], self.command("Test-Path " + path))
        self.assertEqual(["original"], self.read("keep.txt"))

    def test_conflicting_input_and_explicit_paths_have_no_file_effects(self):
        self.write("original", "keep.txt")
        for command in ("Remove-Item keep.txt", "Move-Item keep.txt other.txt",
                        "Copy-Item -Path keep.txt -Destination other.txt",
                        "New-Item -Path other.txt -Value constant", "Set-Location .."):
            with self.subTest(command=command):
                self.command("Write-Output data | " + command, succeeds=False)
        self.assertEqual(["original"], self.read("keep.txt"))
        self.assertEqual(["False"], self.command("Test-Path other.txt"))

    def test_literal_forms_and_binding(self):
        for command, output in (
                ("Write-Output 'alpha beta'", ['alpha beta']),
                ("echo 'alpha beta'", ['alpha beta']),
                ('Write-Output alpha beta', ['alpha', 'beta']),
                ('Write-Output alpha,beta', ['alpha', 'beta']),
                ("Write-Output -InputObject 'first,part', '', second", ['first,part', '', 'second']),
                ("Write-Output ''", ['']),
                ('Get-Content blank.txt | Write-Output', ['']),
                ('Get-Content empty.txt | Write-Output', []),
                ("Get-Content empty.txt | Write-Output ''", []),
                ("Get-Content empty.txt | Write-Output -InputObject 'fallback'", [])):
            with self.subTest(command=command):
                self.assertEqual(output, self.command(command))
        for invalid in ('Write-Output', 'Write-Output -InputObject alpha beta',
                        'Write-Output alpha,beta gamma',
                        "Get-Content blank.txt | Write-Output 'fallback'",
                        "Get-Content flow.log | Write-Output -InputObject 'fallback'",
                        'Write-Output alpha | Select-Object -ExpandProperty Line'):
            with self.subTest(command=invalid):
                self.command(invalid, succeeds=False)

    def test_empty_filter_and_empty_line_write_differently(self):
        self.write('before', 'target.txt')
        empty = 'Select-String MISSING flow.log'
        self.assertEqual([], self.command(empty + " | Write-Output 'fallback'"))
        self.command("Select-String HIT flow.log | Write-Output 'fallback'", succeeds=False)
        for target in ('target.txt', 'new.txt'):
            for verb in ('Set-Content', 'Add-Content'):
                with self.subTest(target=target, verb=verb):
                    self.assertEqual([], self.command(f'{empty} | {verb} {target}'))
                    self.assertEqual([], self.command(f'{empty} | {verb} {target} -Value fixed'))
                    self.command(f'Get-Content blank.txt | {verb} {target} -Value fixed', succeeds=False)
        self.assertEqual(['False'], self.command('Test-Path new.txt'))
        self.assertEqual(['before'], self.read('target.txt'))
        self.command(empty + " | Write-Output 'fallback' >> target.txt")
        self.assertEqual(['before'], self.read('target.txt'))
        self.command(empty + " | Write-Output 'fallback' > target.txt")
        self.assertEqual([], self.read('target.txt'))
        self.assertEqual(['True'], self.command('Test-Path target.txt'))
        self.command("Write-Output '' | Set-Content target.txt")
        self.assertEqual([''], self.read('target.txt'))

    def test_match_and_measure_keep_properties_when_forwarded(self):
        match = 'Select-String HIT flow.log | Write-Output'
        self.assertEqual(['flow.log:1:HIT alpha', 'flow.log:3:HIT beta'], self.command(match))
        self.assertEqual(['HIT alpha', 'HIT beta'], self.command(match + ' | Select-Object -ExpandProperty Line'))
        self.assertEqual(['3'], self.command(match + ' | Select-String beta | select -Expand LineNumber'))
        self.assertEqual(['flow.log'], self.command(match + ' | Select-String beta | select -Expand Path'))
        self.assertEqual(['InputStream'], self.command('echo alpha | sls alpha | Write-Output | select -Expand Path'))
        self.assertEqual(['3'], self.command('gc flow.log | measure -Line | Write-Output | select -Expand Lines'))
        self.assertEqual(['0'], self.command('gc empty.txt | Write-Output | measure | select -Expand Count'))
        self.assertEqual(['1'], self.command("Write-Output '' | measure | select -Expand Count"))
        self.assertEqual(['0'], self.command("Write-Output '' | measure -Line | select -Expand Lines"))
        self.assertEqual([], self.command('gc empty.txt | Select-String HIT flow.log'))
        self.assertEqual([''], self.command("gc blank.txt | Select-String '^$' | select -Expand Line"))
        self.command('gc blank.txt | Select-String HIT flow.log', succeeds=False)
        self.command('Select-String HIT', succeeds=False)

    def test_reading_literal_blank_rows_and_raw_data(self):
        self.write('', 'rows.txt')
        self.write('alpha', 'rows.txt', append=True)
        self.write('', 'rows.txt', append=True)
        self.assertEqual(['', 'alpha', ''], self.command('gc rows.txt | Write-Output'))
        self.assertEqual(['\nalpha\n\n'], self.command('gc rows.txt -Raw | Write-Output'))
        self.assertEqual([], self.command('gc empty.txt -Raw | Write-Output'))
        self.assertEqual(['3'], self.command('gc rows.txt -Raw | measure -Line | select -Expand Lines'))
        self.assertEqual(['8'], self.command('gc rows.txt -Raw | measure -Character | select -Expand Characters'))
        self.command('gc rows.txt -Raw | Set-Content copy.txt')
        self.assertEqual(['', 'alpha', '', ''], self.read('copy.txt'))
