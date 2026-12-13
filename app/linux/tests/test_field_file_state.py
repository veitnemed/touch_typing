"""Verify live file operations through the same keyboard and pointer as the UI."""
import re

from test_field_desktop import FieldDesktopCase
import test_field_assignments as assignments
from test_field_assignments import guided, labels


class FieldFileStateTests(FieldDesktopCase):
    def start(self, desktop, number, seed=13, *, practice=False, recall=False):
        return self.engine.call('selection-start', id=f'field-{desktop}-{number:02}',
                                desktopProfile=desktop, seed=seed, verifyClock=True,
                                practiceSeconds=600 if practice else 0, recall=recall)

    def until(self, state, predicate):
        for _ in range(90):
            if predicate(state):
                return state
            for chord in guided(state):
                state = assignments.FieldAssignments.gesture(self, chord)
        self.fail((state['task'], state['hint'], state['feedback']))

    def search(self, desktop, query, *, leave=True):
        key = 'LCtrl+E' if desktop == 'windows' else 'LCtrl+F'
        return self.keys(key, 'LCtrl+A', *labels(query), *(['Esc'] if leave else []))

    def selected_files(self, state):
        page = self.active(state)['fieldPage']
        return [page['rows'][i][0] for i in page['selected']]

    def order_by_size(self, state):
        return self.click(state, 'explorer', 'manager-sort', path='size', windowId=self.active(state)['id'])

    def assert_size_order(self, state):
        column = self.active(state)['fieldPage']
        self.assertEqual('size', column['sort'])
        sizes = [int(row[2].split()[0]) for row in state['rows']]
        self.assertEqual(sorted(sizes, reverse=column['descending']), sizes)

    def test_group_copy_preserves_source_and_selects_copies_in_destination(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                start = self.start(desktop, 5)
                goal = self.until(start, lambda s: s['solved'] == 2)
                ticket = re.search(r'номером (\d+)', goal['task'])[1]
                self.keys('LAlt+2')
                self.search(desktop, ticket)
                source = self.keys('LShift+Down')
                names = self.selected_files(source)
                self.assertEqual(2, len(names))
                result = self.keys('LCtrl+C', 'LAlt+1', 'LCtrl+V')
                self.assertEqual(3, result['solved'])
                self.assertCountEqual(names, self.selected_files(result))
                back = self.keys('LAlt+2')
                self.assertEqual(source['rows'], back['rows'])
                self.assertEqual(names, self.selected_files(back))

    def test_sorted_views_survive_transfer_rename_and_restore(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                start = self.start(desktop, 2)
                note = start['task'].rstrip('.').split()[-1]
                first = self.until(start, lambda s: s['solved'] == 1)
                desk = self.order_by_size(first)
                ticket = re.search(r'номером (\d+)', desk['task'])[1]
                self.keys('LAlt+2')
                self.search(desktop, ticket)
                self.keys('LShift+Down', 'LShift+Down', 'LCtrl+X', 'LAlt+1')
                moved = self.keys('LCtrl+V')
                self.assertEqual(2, moved['solved'])
                self.assert_size_order(moved)
                self.search(desktop, note)
                renamed = self.keys('F2', 'LCtrl+A', *labels('list-' + ticket), 'Enter')
                self.assertEqual(3, renamed['solved'])
                self.assert_size_order(renamed)

                start = self.start(desktop, 6, 0)
                goal = self.until(start, lambda s: 'отправьте в корзину' in s['task'])
                filename = goal['task'].rstrip('.').split()[-1]
                original = self.keys('LAlt+2')
                self.search(desktop, filename)
                removed = self.keys('Delete', 'Enter')
                self.assertEqual(goal['solved'] + 1, removed['solved'])
                ordered = self.order_by_size(removed)
                self.assert_size_order(ordered)
                ordered = self.order_by_size(ordered)
                self.assert_size_order(ordered)
                restored = self.keys('LCtrl+Z')
                self.assertEqual(removed['solved'] + 1, restored['solved'])
                self.assertCountEqual(original['rows'], restored['rows'])
                self.assertEqual([filename], self.selected_files(restored))
                self.assert_size_order(restored)

    def test_file_address_drafts_are_view_local_until_cancel(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                start = self.start(desktop, 10, 14)
                self.until(start, lambda s: s['solved'] == 2)
                self.keys('LCtrl+N', 'LCtrl+L', 'LCtrl+A', *labels('share-part'), 'LShift+Left', 'LShift+Left')
                typed = self.engine.call('selection-state')
                switched = self.keys('LAlt+Tab')
                self.assertNotEqual(self.active(typed)['id'], self.active(switched)['id'])
                self.assertEqual(('', ''), (switched['field'], switched['input']))
                other = self.keys('LCtrl+L', 'LCtrl+A', *labels('other-view'))
                back = self.keys('LAlt+Tab')
                self.assertEqual(self.active(typed)['id'], self.active(back)['id'])
                for key in ('field', 'input', 'inputAnchor', 'caret'):
                    self.assertEqual(typed[key], back[key], key)
                self.assertEqual('share-part', self.keys('LCtrl+L')['input'])
                self.keys('Esc')
                returned = self.keys('LAlt+Tab')
                self.assertEqual(other['input'], returned['input'])
                self.assertEqual('', self.keys('LAlt+Tab')['field'])
                survivor = self.keys('LCtrl+W')
                self.assertEqual(self.active(other)['id'], self.active(survivor)['id'])
                self.assertEqual(other['input'], survivor['input'])
                if desktop == 'ubuntu':
                    self.keys('Esc', 'LCtrl+T', 'LCtrl+L', 'LCtrl+A', *labels('tab-draft'))
                    edited = self.engine.call('selection-state')
                    away = self.keys('LCtrl+PageUp')
                    self.assertNotEqual(edited['active'], away['active'])
                    self.assertEqual(edited['input'], self.keys('LCtrl+PageDown')['input'])

    def test_undo_moving_then_copying_restores_matching_task_and_credits_once(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                start = self.start(desktop, 2, 12, practice=True)
                self.assertEqual(0, self.keys('LCtrl+Z')['solved'])
                ticket = re.search(r'номером (\d+)', start['task'])[1]
                self.keys('LAlt+2')
                self.search(desktop, ticket)
                source = self.keys('LShift+Down')
                files = self.selected_files(source)
                moved = self.keys('LCtrl+X', 'LAlt+1', 'LCtrl+V')
                self.assertEqual(1, moved['solved'])
                self.assertCountEqual(files, self.selected_files(moved))
                undone = self.keys('LCtrl+Z')
                self.assertEqual((start['task'], 0, []), (undone['task'], undone['solved'], undone['rows']))
                self.assertIn(start['cue']['focus'], undone['hint'])
                empty_paste = self.keys('LCtrl+V')
                self.assertEqual((0, 0, []), (empty_paste['solved'], empty_paste['errors'], empty_paste['rows']))
                self.assertEqual(0, self.keys('LCtrl+Z')['solved'])
                result = self.keys('LAlt+2')
                self.assertCountEqual(source['rows'], result['rows'])
                self.search(desktop, ticket)
                reapply = self.keys('LShift+Down', 'LCtrl+X', 'LAlt+1', 'LCtrl+V')
                self.assertEqual(1, reapply['solved'])
                note = reapply['task'].rstrip('.').split()[-1]
                self.keys('LAlt+3')
                originals = self.search(desktop, note)
                copied = self.keys('LCtrl+C', 'LAlt+1', 'LCtrl+V')
                self.assertEqual(2, copied['solved'])
                self.assertEqual([note], self.selected_files(copied))
                self.keys('LAlt+3')
                restored = self.keys('LCtrl+Z')
                self.assertEqual(1, restored['solved'])
                self.assertEqual(originals['rows'], restored['rows'])
                self.assertEqual([note], self.selected_files(restored))
                self.assertEqual(1, self.keys('LCtrl+Z')['solved'])
                self.assertEqual(files, [r[0] for r in self.keys('LAlt+1')['rows']])
                self.keys('LAlt+3', 'LCtrl+C', 'LAlt+1', 'LCtrl+V')
                final = self.advance(600000)
                skills = {row['id']: row['solved'] for row in final['practice']['skills']}
                self.assertEqual((1, 1, 2), (skills['file-cut'], skills['file-copy'], final['solved']))

    def test_copy_can_be_undone_and_reapplied_before_renaming(self):
        start = self.start('ubuntu', 3, 14)
        ticket = re.search(r'№(\d+)', start['task'])[1]
        source = self.keys('LAlt+2')
        name = next(row[0] for row in source['rows'] if row[0].endswith(f'-{ticket}-v2.pdf'))
        self.search('ubuntu', name)
        copied = self.keys('LCtrl+C', 'LAlt+1', 'LCtrl+V')
        self.assertEqual(1, copied['solved'])
        undone = self.keys('LCtrl+Z')
        self.assertEqual((0, []), (undone['solved'], undone['rows']))
        revisited = self.keys('LAlt+2')
        self.assertEqual(source['rows'], revisited['rows'])
        self.assertEqual([name], self.selected_files(revisited))
        self.keys('LCtrl+C', 'LAlt+1', 'LCtrl+V')
        renamed = self.keys('F2', 'LCtrl+A', *labels('final-' + ticket), 'Enter')
        self.assertEqual((2, f'final-{ticket}.pdf'), (renamed['solved'], renamed['rows'][0][0]))
        self.assertEqual(source['rows'], self.keys('LAlt+2')['rows'])
        self.assertEqual(2, self.keys('LAlt+1', 'LCtrl+Z')['solved'])

    def test_workday_search_evidence_requires_a_confirmed_attachment(self):
        for approved in (False, True):
            with self.subTest(approved=approved):
                start = self.engine.call('selection-start', id='field-workday-04', desktopProfile='ubuntu',
                                         seed=13, verifyClock=True, practiceSeconds=600)
                goal = self.until(start, lambda s: s['task'].startswith('В «Вложениях»'))
                self.assertIn('последнюю версию', goal['task'])
                ticket = re.search(r'№(\d+)', goal['task'])[1]
                # Other searches in the browser count independently. Capture the
                # evidence before selecting an attachment, with no pending paste.
                progress = self.engine.call('selection-finish')
                before = {row['id']: row['solved'] for row in progress['practice']['skills']}
                resumed = self.engine.call('selection-extend', session=progress['session'])
                self.assertEqual(resumed['task'], goal['task'])
                self.keys('LAlt+1')
                slot = next(i+1 for i, tab in enumerate(goal['tabs']) if tab['title'] == 'Вложения')
                self.keys(f'LAlt+{slot}')
                self.search('ubuntu', ticket, leave=False)
                first = self.keys('Down')
                self.assertEqual('results', first['field'])
                if approved: self.keys('Down')
                staged = self.keys('LCtrl+C', 'LAlt+Tab', 'LCtrl+V')
                self.assertTrue(self.active(staged)['fieldPage']['mail']['pending'])
                result = self.keys('Enter')
                self.assertEqual(goal['solved'] + int(approved), result['solved'])
                self.assertEqual(int(not approved), result['errors'])
                final = self.advance(600000)
                skills = {row['id']: row['solved'] for row in final['practice']['skills']}
                self.assertEqual(before.get('search', 0) + int(approved), skills.get('search', 0))

    def test_filter_evidence_belongs_to_the_accepted_selection(self):
        for desktop in ('ubuntu', 'windows'):
            for filtered in (True, False):
                with self.subTest(desktop=desktop, filtered=filtered):
                    start = self.start(desktop, 3, practice=True, recall=True)
                    self.assertFalse(start['hint'])
                    prefix = re.search(r'Для поиска введите ([a-z0-9-]+)', start['task'])[1]
                    self.keys('LAlt+2')
                    initial = self.search(desktop, prefix, leave=False)
                    first = initial['rows'][initial['cursor']][0]
                    self.assertIn('-v2.', first)
                    filtered_selection = self.keys('Down', 'Down')
                    second = filtered_selection['rows'][filtered_selection['cursor']][0]
                    self.assertIn('-v3.', second)
                    self.assertEqual('results', filtered_selection['field'])
                    if not filtered:
                        # Discard the filtered navigation and choose the same file in the list.
                        self.keys('Esc', 'Home', *(['Down'] * filtered_selection['cursor']))
                    pasted = self.keys('LCtrl+C', 'LAlt+1', 'LCtrl+V')
                    self.assertEqual((1, 0, second), (pasted['solved'], pasted['errors'], pasted['rows'][0][0]))
                    final = self.advance(600000)
                    skills = {row['id']: row['independent'] for row in final['practice']['skills']}
                    self.assertEqual(1, skills['file-copy'])
                    self.assertEqual(int(filtered), skills.get('search', 0))

    def test_size_comparison_cannot_be_solved_by_consistently_choosing_an_edge(self):
        for desktop in ('ubuntu', 'windows'):
            positions = {'smallest': set(), 'largest': set()}
            for seed in range(36):
                with self.subTest(desktop=desktop, seed=seed):
                    start = self.start(desktop, 8, seed)
                    source = self.keys('LAlt+2', 'End')
                    sizes = [int(row[2].split()[0]) for row in source['rows']]
                    smallest = 'маленький' in start['task']
                    target = min(sizes) if smallest else max(sizes)
                    index = sizes.index(target)
                    self.assertEqual(1, sizes.count(target))
                    positions['smallest' if smallest else 'largest'].add(index)
                    cut_or_copy = 'LCtrl+C' if start['task'].startswith('Скопируйте') else 'LCtrl+X'
                    if index != len(sizes) - 1:
                        bad = self.keys(cut_or_copy, 'LAlt+1', 'LCtrl+V')
                        self.assertEqual((0, 1, []), (bad['solved'], bad['errors'], bad['rows']))
                        self.keys('LAlt+2')
                    correct = self.keys('Home', *(['Down'] * index), cut_or_copy, 'LAlt+1', 'LCtrl+V')
                    self.assertEqual(1, correct['solved'])
                    self.assertEqual(target, int(correct['rows'][0][2].split()[0]))
            for group in positions.values():
                self.assertGreater(len(group), 2)
