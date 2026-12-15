"""Exercise adaptive material selection through the real keyboard controller and XML profile."""
import re
from xml.etree import ElementTree

import test_field_assignments as boards
from platform_linux import EngineError
from test_selection_live import EditorCase


class LiveAdaptationTests(EditorCase):
    gesture = boards.FieldAssignments.gesture
    keys = boards.FieldAssignments.keys

    def begin(self, desktop, seed, lesson, *, engine=None, practice=True, recall=True):
        engine = engine if engine is not None else self.engine
        return engine.call('selection-start', id=lesson, desktopProfile=desktop, seed=seed, verifyClock=True,
                           recall=recall, practiceSeconds=600 if practice else 0)

    def route(self, desktop, seed, lesson):
        case = boards.FieldAssignments()
        case.setUp()
        try:
            state = self.begin(desktop, seed, lesson, engine=case.engine, practice=False)
            result = []
            for _ in range(120):
                if state['finished']:
                    self.assertEqual(0, state['errors'])
                    return result
                keys = boards.guided(state)
                if keys != ['F1']:
                    result.append((state['task'], keys))
                state = case.keys(*keys)
        finally:
            case.doCleanups()
        self.fail((lesson, desktop, seed))

    def file_round(self, state, route, signal='clean', early=False):
        seen = False
        for task, keys in route:
            self.assertEqual(task, state['task'])
            move = task.startswith('Переместите')
            if move and not seen:
                seen = True
                if signal == 'hint':
                    self.assertTrue(self.keys('F1')['hint'])
                    if early:
                        return self.engine.call('selection-state')
                if signal == 'modified':
                    self.assertFalse(self.keys('LCtrl+F1')['hint'])
                if signal == 'demo':
                    preview = self.engine.call('selection-demo', session=state['session'])
                    self.assertTrue(preview['steps'])
                    state = self.engine.call('selection-demo-end', session=state['session'])
                    if early:
                        return state
            if move and keys == ['LCtrl+X'] and signal == 'error':
                origin = state
                self.keys('LCtrl+C')
                switched = 'LAlt+Tab' if state['windows'] else 'LAlt+1'
                refused = self.keys(switched, 'LCtrl+V')
                self.assertEqual(state['solved'], refused['solved'])
                self.assertTrue(refused['failed'])
                self.assertIn('вырезание', refused['feedback'])
                if early:
                    return refused
                restored = self.keys('LAlt+Tab' if state['windows'] else 'LAlt+' + str(origin['active'] + 1))
                self.assertEqual(origin['heading'], restored['heading'])
            state = self.keys(*keys)
            if early and move and state['solved'] > 0 and state['task'] != task:
                return state
        return state

    def next_transfer(self, state):
        for _ in range(80):
            if state['task'].startswith(('Переместите', 'Скопируйте')):
                return state['task'].split()[0]
            state = self.keys(*boards.guided(state))
        self.fail(state['task'])

    def rows(self):
        if not self.path.is_file():
            return {}
        return {row.get('Key'): row.attrib for row in ElementTree.parse(self.path).findall('./LiveAdaptive/LiveAdaptiveFocus')}

    def test_only_real_difficulty_steers_to_move_on_another_material(self):
        for desktop in ('ubuntu', 'windows'):
            lesson = f'field-{desktop}-07'
            route = self.route(desktop, 14, lesson)
            for signal, expected in (('clean', 'Скопируйте'), ('modified', 'Скопируйте'),
                                     ('hint', 'Переместите'), ('error', 'Переместите'), ('demo', 'Переместите')):
                with self.subTest(desktop=desktop, signal=signal):
                    if self.path.is_file():
                        self.path.unlink()
                    start = self.begin(desktop, 14, lesson)
                    next_round = self.file_round(start, route, signal)
                    self.assertNotEqual(start['session'], next_round['session'])
                    self.assertEqual((1, 0), (next_round['practice']['completed'], next_round['solved']))
                    self.assertTrue(next_round['task'].startswith('Создайте'))
                    self.assertEqual(expected, self.next_transfer(next_round))
                    self.assertTrue(self.engine.call('selection-leave', session=next_round['session'], discardUnsaved=True))

    def handoff_series(self, desktop, need_help, rounds=6):
        """Read the actual folder after opening it. No hint other than the one under test."""
        state = self.begin(desktop, 14, f'field-{desktop}-07')
        windows = desktop == 'windows'
        back = 'LAlt+Tab' if windows else 'LAlt+1'
        def titles():
            pane = next(w for w in state['scene']['windows'] if w['active'])
            return [entry['title'] for entry in pane['entries']]

        series = []
        for number in range(rounds):
            session = state['session']
            path_first = state['task'].startswith('Откройте в')
            moved = False
            for _ in range(state['total']):
                task, step = state['task'], state['solved']
                if task.startswith('Создайте'):
                    state = self.keys('LCtrl+LShift+N', *boards.labels(task.split()[-1][:-1]), 'Enter')
                elif task.startswith('Откройте новую'):
                    state = self.keys('Enter')
                elif task.startswith('Откройте в'):
                    state = self.keys('LCtrl+N' if windows else 'LCtrl+T', 'LCtrl+L', 'LCtrl+A',
                                      *boards.labels(task.split()[-1]), 'Enter')
                elif 'переименуйте' in task:
                    old, new = task.split()[-3::2]
                    state = self.keys('Home', *['Down'] * titles().index(old), 'F2', 'LCtrl+A',
                                      *boards.labels(new[:-1]), 'Enter')
                else:
                    self.assertTrue(task.startswith(('Переместите', 'Скопируйте')), task)
                    cut = task.startswith('Переместите')
                    moved |= cut
                    if cut and need_help:
                        state = self.keys('F1')
                        self.assertTrue(state['hint'])
                    target = task.split()[-1][:-1]
                    if 'с большим номером' in task:
                        if not path_first:
                            state = self.keys('LAlt+Tab' if windows else 'LAlt+2')
                        pattern = re.compile(re.escape(target) + r'(\d+)\.\w+$')
                        _, index = max((int(found[1]), i) for i, title in enumerate(titles())
                                       if (found := pattern.fullmatch(title)))
                    else:
                        index = titles().index(target)
                    state = self.keys('Home', *['Down'] * index, 'LCtrl+X' if cut else 'LCtrl+C', back, 'LCtrl+V')
                self.assertEqual(step + 1 if session == state['session'] else 0, state['solved'], (task, state['feedback']))
                self.assertEqual(0, state['practice']['errors'])
            self.assertNotEqual(session, state['session'])
            self.assertEqual(number + 1, state['practice']['completed'])
            series.append(2 if path_first else int(moved))
        return series, self.engine.call('selection-finish')['practice']

    def test_persistent_difficulty_increases_real_transfers_without_losing_any_handoff(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                clean, first = self.handoff_series(desktop, False)
                assisted, second = self.handoff_series(desktop, True)
                self.assertEqual([2, 0, 1] * 2, clean)
                self.assertEqual((30, 30), (first['solved'], second['solved']))
                self.assertEqual({0, 1, 2}, set(assisted[:3]))
                self.assertTrue(all(a != b for a, b in zip(assisted, assisted[1:])))
                for series, score in ((clean, first), (assisted, second)):
                    skill = next(x for x in score['skills'] if x['id'] == 'file-cut')
                    self.assertEqual(sum(bool(m) for m in series), skill['solved'])
                    self.assertEqual(skill['solved'] if series is clean else 0, skill['independent'])
                self.assertGreater(sum(bool(m) for m in assisted), sum(bool(m) for m in clean))

    def test_partial_and_duplicate_rows_are_repaired_only_for_the_touched_ability(self):
        lesson, key = 'field-ubuntu-07', 'ubuntu/field-ubuntu-07/file-cut'
        route = self.route('ubuntu', 14, lesson)
        self.file_round(self.begin('ubuntu', 14, lesson), route, 'hint', early=True)
        self.engine.call('selection-leave')
        self.engine.close()
        doc = ElementTree.parse(self.path)
        rows = doc.find('LiveAdaptive')
        first = rows.find('LiveAdaptiveFocus')
        original = dict(first.attrib)
        first.set('Priority', '30')
        ElementTree.SubElement(rows, 'LiveAdaptiveFocus', dict(original, Priority='1'))
        ElementTree.SubElement(rows, 'LiveAdaptiveFocus', dict(original, Priority='4'))
        ElementTree.SubElement(rows, 'LiveAdaptiveFocus', dict(original, Key='windows/other/untouched'))
        doc.write(self.path, encoding='utf-8', xml_declaration=True)
        self.engine = self.open()
        self.file_round(self.begin('ubuntu', 14, lesson), route, 'hint', early=True)
        self.engine.call('selection-leave')
        restored = ElementTree.parse(self.path).findall('./LiveAdaptive/LiveAdaptiveFocus')
        self.assertEqual(['3'], [row.get('Priority') for row in restored if row.get('Key') == key])
        self.assertIn('windows/other/untouched', self.rows())


    def test_clean_rounds_keep_the_exact_seeded_cycle(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                state = self.begin(desktop, 12, 'field-code-08')
                rounds = []
                for _ in range(6):
                    session = state['session']
                    files = []
                    for _ in range(10):
                        if state['session'] != session:
                            break
                        task = state['task']
                        movement = re.fullmatch(r'В (.+) сдвиньте «(.+)» на строку (вверх|вниз)\.', task)
                        if movement:
                            target, row, direction = movement.groups()
                            index = next(i for i, tab in enumerate(state['tabs'])
                                         if tab['title'].removesuffix(' •') == target)
                            if state['active'] != index:
                                state = self.keys(f'LAlt+{index + 1}')
                            window = next(window for window in state['scene']['windows'] if window['active'])
                            line = window['body'].splitlines().index(row) + 1
                            arrow = 'LAlt+Up' if direction == 'вверх' else 'LAlt+Down'
                            keys = ['LCtrl+G', *str(line), 'Enter', arrow]
                        elif task.startswith('Сохраните'):
                            files.append(state['tabs'][state['active']]['title'].removesuffix(' •'))
                            keys = ['LCtrl+S']
                        else:
                            self.fail(task)
                        state = self.keys(*keys)
                        self.assertEqual(0, state['errors'], state['feedback'])
                    self.assertNotEqual(session, state['session'])
                    rounds.append(tuple(files))
                self.assertEqual([('schedule.md', 'poster.md'), ('schedule.md', 'invite.md'), ('schedule.md', 'pass.md')] * 2,
                                 rounds)
                self.assertFalse(self.rows())

    def test_desktop_profiles_keep_separate_signals_for_the_same_lesson(self):
        lesson = 'field-chrome-01'
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                state = self.begin(desktop, 12, lesson)
                for task, keys in self.route(desktop, 12, lesson):
                    self.assertEqual(task, state['task'])
                    if state['cue']['focus'] == 'Площадки':
                        self.assertIn('строка', state['task'])
                        self.assertTrue(self.keys('F1')['hint'])
                        break
                    state = self.keys(*keys)
                else:
                    self.fail(state['task'])
                self.engine.call('selection-finish')
                keys = self.rows()
                self.assertEqual('2', keys[f'{desktop}/{lesson}/transfer']['Priority'])
                if desktop == 'ubuntu':
                    self.assertNotIn(f'windows/{lesson}/transfer', keys)
                else:
                    self.assertEqual('2', keys[f'ubuntu/{lesson}/transfer']['Priority'])

    def test_a_final_goal_with_help_waits_for_an_intervening_goal(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                lesson = f'field-{desktop}-07'
                state = self.begin(desktop, 13, lesson)
                assisted = False
                for task, keys in self.route(desktop, 13, lesson):
                    self.assertEqual(task, state['task'])
                    if not assisted and task.startswith('Скопируйте'):
                        self.assertEqual(state['total'] - 1, state['solved'])
                        self.assertTrue(self.keys('F1')['hint'])
                        assisted = True
                    state = self.keys(*keys)
                self.assertTrue(assisted)
                self.assertEqual(1, state['practice']['completed'])
                # Material 0 would offer an earlier copy after opening the delivery
                # folder. Material 2's first source remains next until another goal.
                self.assertTrue(state['task'].startswith('Откройте в'), state['task'])
                self.assertEqual('2', self.rows()[f'{desktop}/{lesson}/file-copy']['Priority'])

    def test_a_persisted_signal_cannot_pull_its_original_material_forward(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                lesson = f'field-{desktop}-08'
                state = self.begin(desktop, 12, lesson)
                for task, keys in self.route(desktop, 12, lesson):
                    self.assertEqual(task, state['task'])
                    if task.startswith('Скопируйте') and state['solved'] == state['total'] - 1:
                        self.assertTrue(self.keys('F1')['hint'])
                        break
                    state = self.keys(*keys)
                else:
                    self.fail(state['task'])
                self.engine.call('selection-finish')
                key = f'{desktop}/{lesson}/file-copy'
                learned = self.rows()[key]
                self.assertEqual(('0', '2'), (learned['Material'], learned['Priority']))

                # The automatic example in this round does not raise or clear
                # the priority. Material 0 has an early copy, but it gave the signal.
                state = self.begin(desktop, 13, lesson, recall=False)
                for task, keys in self.route(desktop, 13, lesson):
                    self.assertEqual(task, state['task'])
                    state = self.keys(*keys)
                self.assertEqual(1, state['practice']['completed'])
                self.assertEqual(learned, self.rows()[key])
                self.assertTrue(state['task'].startswith('Переместите'), state['task'])
                self.assertIn('самый маленький', state['task'])

    def test_persistent_signal_decays_only_after_clean_work_in_other_conditions(self):
        desktop, lesson = 'ubuntu', 'field-ubuntu-07'
        key = f'{desktop}/{lesson}/file-cut'
        routes = {seed: self.route(desktop, seed, lesson) for seed in (13, 14)}

        def attempt(seed, signal, finish='selection-finish'):
            state = self.begin(desktop, seed, lesson)
            self.file_round(state, routes[seed], signal, early=True)
            return self.engine.call(finish)

        self.assertTrue(attempt(14, 'error', 'selection-leave'))
        self.assertEqual('2', self.rows()[key]['Priority'])
        document = ElementTree.parse(self.path)
        self.assertIsNone(document.find('./EditorLessonBests/EditorLessonRecord'))
        self.assertIsNone(document.find('./LiveSkills/LiveSkillRecord'))
        self.engine.close()
        self.engine = self.open()
        attempt(14, 'clean')
        self.assertEqual('2', self.rows()[key]['Priority'])
        attempt(13, 'clean')
        self.assertEqual('1', self.rows()[key]['Priority'])
        attempt(13, 'clean')
        self.assertEqual('1', self.rows()[key]['Priority'])
        attempt(14, 'clean')
        self.assertNotIn(key, self.rows())
        attempt(14, 'error')
        attempt(14, 'error')
        attempt(14, 'error')
        self.assertEqual('4', self.rows()[key]['Priority'])
        self.assertRegex(self.rows()[key]['Condition'], r'^[A-Za-z0-9/]+$')

    def test_two_engines_merge_difficulty_from_the_same_old_profile(self):
        desktop, lesson = 'ubuntu', 'field-ubuntu-07'
        route = self.route(desktop, 14, lesson)
        first, second = self.engine, self.open()
        state = self.begin(desktop, 14, lesson)
        self.file_round(state, route, 'hint', early=True)
        self.engine = second
        state = self.begin(desktop, 14, lesson)
        self.file_round(state, route, 'hint', early=True)

        self.assertTrue(first.call('selection-leave'))
        key = f'{desktop}/{lesson}/file-cut'
        self.assertEqual('2', self.rows()[key]['Priority'])
        self.assertTrue(second.call('selection-leave'))
        self.assertEqual('4', self.rows()[key]['Priority'])
        self.assertEqual(1, len(ElementTree.parse(self.path).findall('./LiveAdaptive/LiveAdaptiveFocus[@Key="%s"]' % key)))

    def test_preview_without_a_result_does_not_create_difficulty(self):
        lesson = 'field-ubuntu-07'
        route = self.route('ubuntu', 14, lesson)
        self.file_round(self.begin('ubuntu', 14, lesson), route, 'demo', early=True)
        self.engine.call('selection-finish')
        self.assertFalse(self.rows())
        self.file_round(self.begin('ubuntu', 14, lesson), route, 'hint', early=True)
        self.engine.call('selection-finish')
        self.assertEqual('2', self.rows()[f'ubuntu/{lesson}/file-cut']['Priority'])

    def test_weakness_without_another_opportunity_does_not_override_rotation(self):
        lesson = 'field-chrome-02'
        route = self.route('ubuntu', 12, lesson)
        state = self.begin('ubuntu', 12, lesson)
        hinted = False
        for task, keys in route:
            self.assertEqual(task, state['task'])
            if not hinted and 'в поиске вкладок' in task:
                self.assertTrue(self.keys('F1')['hint'])
                hinted = True
            state = self.keys(*keys)
        self.assertTrue(hinted)
        self.assertEqual(1, state['practice']['completed'])
        self.assertEqual('2', self.rows()[f'ubuntu/{lesson}/tab-search']['Priority'])
        for _ in range(65):
            if 'gate.test' in state['task']:
                break
            state = self.keys(*boards.guided(state))
        self.assertTrue(state['task'].startswith('Откройте в новой вкладке'), state['task'])

    def test_failed_finish_can_retry_once_and_discard_drops_pending_difficulty(self):
        desktop, lesson = 'ubuntu', 'field-ubuntu-07'
        route = self.route(desktop, 14, lesson)
        for discard in (False, True):
            with self.subTest(discard=discard):
                if self.path.is_file():
                    self.path.unlink()
                first = self.begin(desktop, 14, lesson)
                self.file_round(first, route, 'error', early=True)
                self.path.parent.mkdir(exist_ok=True)
                self.path.mkdir()
                stopped = self.engine.call('selection-finish')
                self.assertTrue(stopped['practice']['saveError'])
                with self.assertRaises(EngineError):
                    self.engine.call('selection-leave')
                self.path.rmdir()
                if discard:
                    self.assertTrue(self.engine.call('selection-leave', session=stopped['session'], discardUnsaved=True))
                    self.assertFalse(self.rows())
                else:
                    saved = self.engine.call('selection-result')
                    self.assertFalse(saved['practice']['saveError'])
                    self.assertEqual(saved, self.engine.call('selection-result'))
                    self.assertEqual('2', self.rows()[f'{desktop}/{lesson}/file-cut']['Priority'])
