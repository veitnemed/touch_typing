"""Independent everyday routes use files and effects, including valid alternatives."""

import re

import test_terminal_basics as terminal
from test_selection_live import EditorCase


class DailyTerminalVariants(EditorCase):
    begin = terminal.BasicsTests.begin
    send = terminal.BasicsTests.send
    enter = terminal.BasicsTests.enter
    clue = terminal.BasicsTests.clue
    solve_step = terminal.BasicsTests.solve_step

    def independent(self, number, desktop, seed):
        self.state = self.engine.call('selection-start', id=f'field-basics-{number:02}',
            desktopProfile=desktop, seed=seed, verifyClock=True, practiceSeconds=600, recall=True)
        self.assertEqual('', self.state['coach']['command'])
        self.windows = desktop == 'windows'
        self.list = 'dir' if self.windows else 'ls'
        self.read = 'type' if self.windows else 'cat'
        self.copy = 'copy' if self.windows else 'cp'

    def arg(self, path):
        path = path.replace('/', '\\') if self.windows else path
        return f'"{path}"' if ' ' in path else path

    def step(self, command):
        self.advance(500)
        start = self.state['prompt']
        state = self.send(command)
        match = max(i for i, row in enumerate(state['history']) if row == start + command)
        self.assertEqual(0, state['errors'])
        return state['history'][match + 1:]

    def completed(self):
        result = self.engine.call('selection-finish')['practice']
        self.assertEqual((1, 1, 0), (result['completed'], result['independent'], result['errors']))
        self.assertFalse(result['saveError'])
        return result

    def test_from_documents_reuses_the_list_path_for_the_sibling_folder(self):
        for desktop in terminal.DESKTOPS:
            with self.subTest(desktop=desktop):
                self.independent(2, desktop, 6)
                original = self.state['prompt']
                target = self.arg('../Pictures')
                seen = self.step(f'{self.list} {target}')
                self.assertIn('caption.txt', seen)
                self.assertEqual(original, self.state['prompt'])
                self.state = self.tap('Up')
                self.assertEqual(f'{self.list} {target}', self.state['input'])
                self.tap('Home')
                for _ in self.list:
                    self.tap('Delete')
                self.enter('cd')
                self.assertEqual(f'cd {target}', self.state['input'])
                self.state = self.tap('Enter')
                self.assertIn('Pictures', self.state['prompt'])
                notice, = self.step(f'{self.read} caption.txt')
                named = re.search(r'\b[a-z]+[.]txt\b', notice)[0]
                self.step('cd ..')
                self.assertNotIn('Pictures', self.state['prompt'])
                self.send(f'{self.read} {named}')
                result = self.completed()
                histories = [row for row in result['skills'] if row['id']=='shell-history']
                self.assertEqual([1], [row['independent'] for row in histories])

    def test_a_completed_spaced_basename_points_to_a_quoted_sibling_path(self):
        for desktop in terminal.DESKTOPS:
            with self.subTest(desktop=desktop):
                self.independent(3, desktop, 13)
                self.assertIn('delivery note.txt', self.step(self.list))
                self.enter(f'{self.read} deli')
                completed = self.tap('Tab')
                self.assertIn('delivery', completed['input'])
                self.assertIn('.txt', completed['input'])
                self.state = self.tap('Enter')
                self.assertEqual(2, self.state['solved'])
                filename = re.search(r'check time[.]txt', self.state['history'][-1])[0]
                self.assertIn(filename, self.step(f'{self.list} {self.arg("../Documents")}'))
                self.send(f'{self.read} {self.arg("../Documents/" + filename)}')
                self.completed()

    def test_copy_to_current_subfolder_and_verify_source_using_history(self):
        for desktop in terminal.DESKTOPS:
            with self.subTest(desktop=desktop):
                self.independent(5, desktop, 5)
                self.assertIn('archive', self.state['prompt'])
                inspect = f'{self.list} {self.arg("../../Downloads")}'
                filename, = [name for name in self.step(inspect) if name.endswith('-final.txt')]
                self.step(f'{self.copy} {self.arg("../../Downloads/" + filename)} .')
                self.assertIn(filename, self.step(self.list))
                self.assertIn('МАКЕТ УТВЕРЖДЁН', self.step(f'{self.read} {filename}'))
                for _ in range(4):
                    self.state = self.tap('Up')
                self.assertEqual(inspect, self.state['input'])
                self.state = self.tap('Enter')
                self.completed()

    def test_move_can_rename_across_directories_and_verify_both_paths(self):
        for desktop in terminal.DESKTOPS:
            with self.subTest(desktop=desktop):
                self.independent(6, desktop, 1)
                inspect = f'{self.list} Downloads'
                filename, = [name for name in self.step(inspect) if name.endswith('.txt')]
                src = self.arg('Downloads/' + filename)
                output = self.arg('Documents/desk-note.txt')
                move = f'Move-Item -Path {src} -Destination {output}' if self.windows else f'mv {src} {output}'
                self.step(move)
                self.state = self.tap('Up')
                self.state = self.tap('Up')
                self.assertEqual(inspect, self.state['input'])
                self.state = self.tap('Enter')
                self.assertEqual('desk.log', self.state['history'][-1])
                self.step('cd Documents')
                self.send(f'{self.read} desk-note.txt')
                self.completed()

    def test_kit_uses_both_files_named_in_the_read_purpose_note(self):
        for desktop in terminal.DESKTOPS:
            with self.subTest(desktop=desktop):
                self.independent(10, desktop, 0)
                notice, = self.step(f'{self.read} covering.txt')
                first, second = re.search(r'нужны (.+[.]txt) и (.+[.]txt) из Downloads', notice).groups()
                self.step('mkdir packet')
                self.step(f'{self.copy} {self.arg("../../Downloads/" + first)} packet')
                self.step('cd packet')
                self.step(f'{self.copy} {self.arg("../../../Downloads/" + second)} .')
                self.assertEqual({first, second}, set(self.step(self.list)))
                file = self.arg(second)
                search = f'Select-String -Path {file} -Pattern PICKUP' if self.windows else f'grep PICKUP {file}'
                self.send(search)
                self.completed()

    def test_wrong_version_and_move_leave_the_starter_copy_and_originals_intact(self):
        for desktop in terminal.DESKTOPS:
            with self.subTest(desktop=desktop):
                self.begin(5, desktop, seed=0)
                self.windows = desktop == 'windows'
                self.read = 'type' if self.windows else 'cat'
                self.copy = 'copy' if self.windows else 'cp'
                for _ in range(2):
                    self.solve_step()
                out = self.arg('Documents/desk-copy.txt')
                original = self.arg('Pictures/press sheets/new proof.txt')
                draft = self.arg('Pictures/press sheets/draft.txt')
                self.send(f'{self.copy} {draft} {out}', fail=True)
                self.send(f'{self.read} {out}')
                self.assertEqual('ПРОБНАЯ ПОДПИСЬ', self.state['history'][-1])
                mover = 'move' if self.windows else 'mv'
                self.send(f'{mover} {original} {out}', fail=True)
                self.send(f'{self.read} {original}')
                self.assertIn('ПОДПИСЬ УТВЕРЖДЕНА', self.state['history'][-2:])
                self.assertEqual((2, 2), (self.state['solved'], self.state['errors']))
                if self.windows:
                    self.send(f'Copy-Item -LiteralPath {original} -Destination {out}')
                else:
                    self.send(f'cp {original} {out}')
                self.assertEqual(3, self.state['solved'])
                self.solve_step()
                self.solve_step()
                self.assertTrue(self.state['finished'] and self.state['saved'])
