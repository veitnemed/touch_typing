"""A 20-step series has distinct physical routes, exact history and real edits."""
from test_editor_workshop import gestures, marked_document, navigate_mark
from test_selection_live import EditorCase


class EditorContextRoutes(EditorCase):
    profiles = (('ubuntu', ('LCtrl', 'LAlt', '-')), ('windows', ('LAlt', 'Left')))

    def begin(self, lesson, profile, seed, timed=False):
        practice = {'practiceSeconds': 600, 'recall': True} if timed else {}
        return self.engine.call('selection-start', id=lesson, desktopProfile=profile,
                                seed=seed, verifyClock=True, **practice)

    def tap_route(self, chords):
        state = self.engine.call('selection-state')
        for chord in chords:
            state = self.tap(*chord.split('+'))
        return state

    @staticmethod
    def content(state):
        return [(file['name'], file['text']) for file in state['files']]

    @staticmethod
    def row(document, offset):
        return document['text'].count('\n', 0, offset)

    def assert_preview_from_state(self, state, expected_step):
        demo = self.engine.call('selection-demo', session=state['session'])['steps']
        before, after = demo[0]['state'], demo[-1]['state']
        self.assertEqual((state['active'], state['files'], state['solved']),
                         (before['active'], before['files'], before['solved']))
        self.assertEqual(expected_step, after['solved'])
        endings = [frame['keys'] for frame in demo]
        self.assertEqual(state, self.engine.call('selection-demo-end', session=state['session']))
        return endings, after

    def test_definitions_include_local_cross_file_reverse_order_and_same_line_calls(self):
        for profile, back in self.profiles:
            for seed in (417, 1176):
                with self.subTest(profile=profile, seed=seed):
                    state = self.begin('definitions', profile, seed)
                    wrong = self.tap('F12')
                    self.assertEqual((0, 1, self.content(state)), (wrong['solved'], wrong['errors'], self.content(wrong)))
                    keys, _ = self.assert_preview_from_state(wrong, 2)
                    self.assertIn('F12', keys)
                    state = wrong
                    styles, call_relation = set(), set()
                    for part in range(10):
                        targeted, marked = marked_document(state)
                        at_call = self.tap_route(navigate_mark(state, symbol=True))
                        caller = at_call['files'][targeted]
                        origin = (caller['anchor'], caller['caret'])
                        self.assertEqual((targeted, part * 2), (at_call['active'], at_call['solved']))
                        if part % 2 == 0:
                            project_origin = (targeted, self.row(marked, marked['focusStart']))
                        else:
                            row = self.row(marked, marked['focusStart'])
                            call_relation.add('tab' if targeted != project_origin[0] else
                                              'same-line' if row == project_origin[1] else
                                              'above' if row < project_origin[1] else 'below')
                        jumped = self.tap('F12')
                        target = jumped['files'][jumped['active']]
                        self.assertEqual(part * 2 + 1, jumped['solved'])
                        self.assertEqual(target['focusStart'], target['caret'])
                        self.assertTrue(target['text'][target['caret']:].startswith(marked['text'][marked['focusStart']:marked['focusEnd']]))
                        self.assertEqual(self.content(at_call), self.content(jumped))
                        styles.add('local' if jumped['active'] == targeted else 'module')
                        inspected = self.tap('End')
                        if len(jumped['files']) > 1:
                            shifted = self.tap('LCtrl', 'PageUp')
                            if part == 0:
                                self.tap_route(['LCtrl+PageDown', 'LCtrl+PageUp', 'LCtrl+PageDown'])
                                shifted = self.tap('LCtrl', 'PageUp')
                                keys, _ = self.assert_preview_from_state(shifted, part * 2 + 2)
                                self.assertTrue(any(key.endswith('× 5') for key in keys), keys)
                                for _ in range(4):
                                    self.assertEqual(part * 2 + 1, self.tap(*back)['solved'])
                            intermediate = self.tap(*back)
                            self.assertEqual((inspected['active'], inspected['files'], part * 2 + 1),
                                             (intermediate['active'], intermediate['files'], intermediate['solved']))
                        state = self.tap(*back)
                        finished = state['completedProject'] if (part % 2 and part < 9) else state
                        accepted = finished['files'][targeted]
                        self.assertEqual(origin, (accepted['anchor'], accepted['caret']))
                    self.assertEqual({'local', 'module'}, styles)
                    self.assertTrue({'tab', 'same-line'} <= call_relation)
                    self.assertGreaterEqual(len(call_relation), 3)
                    self.assertEqual((20, 5, 1), (state['solved'], state['report']['scripts'], state['errors']))

    def test_comments_preserve_reverse_selection_and_use_a_real_tab_change(self):
        for profile, _ in self.profiles:
            for seed in (417, 1176):
                with self.subTest(profile=profile, seed=seed):
                    state = self.begin('comments', profile, seed)
                    boundaries = set()
                    for part in range(10):
                        target, marked = marked_document(state)
                        old_start, old_end = marked['focusStart'], marked['focusEnd']
                        old = marked['text'][old_start:old_end]
                        offset = old_end + (marked['text'][old_end:old_end + 1] == '\n')
                        if target != state['active']:
                            boundaries.add('different-tab')
                            unchanged = self.tap('LCtrl', '/')
                            self.assertEqual((part * 2, self.content(state)), (unchanged['solved'], self.content(unchanged)))
                        while state['active'] != target:
                            state = self.tap('LCtrl', 'PageDown')
                            self.assertEqual(part * 2, state['solved'])
                        if self.row(marked, old_start) < self.row(marked, state['files'][target]['caret']):
                            boundaries.add('above')
                        else:
                            boundaries.add('below')
                        strokes = ['LCtrl+Home'] + ['Down'] * self.row(marked, offset)
                        strokes += ['LShift+Up'] * len(old.splitlines())
                        selected = self.tap_route(strokes)
                        self.assertEqual(part * 2 + 1, selected['solved'])
                        exact = selected['files'][target]
                        self.assertEqual((offset, old_start), (exact['anchor'], exact['caret']))
                        if part in (1, 5):
                            keys, _ = self.assert_preview_from_state(selected, part * 2 + 2)
                            self.assertIn('Ctrl + /', keys)
                        edited = self.tap('LCtrl', '/')
                        result = edited['completedProject'] if part % 2 and part < 9 else edited
                        new = result['files'][target]
                        desired = []
                        for line in old.splitlines():
                            indent = len(line) - len(line.lstrip(' '))
                            body = line[indent + 2:] if part % 2 else '# ' + line[indent:]
                            desired.append(line[:indent] + body)
                        changed = '\n'.join(desired)
                        self.assertEqual(marked['text'][:old_start] + changed + marked['text'][old_end:], new['text'])
                        self.assertEqual((old_start + len(changed) + (offset - old_end), old_start),
                                         (new['anchor'], new['caret']))
                        self.assertEqual(target, result['active'])
                        self.assertEqual(self.row(marked, offset), self.row(new, new['anchor']))
                        state = edited
                    self.assertEqual({'different-tab', 'above', 'below'}, boundaries)
                    self.assertEqual((20, 5), (state['solved'], state['report']['scripts']))

    def test_a_selection_before_the_task_does_not_confirm_the_edit(self):
        state = self.begin('comments', 'ubuntu', 417)
        for _ in range(8):
            state = self.tap_route(gestures(state, 'ubuntu'))
        work = next(i for i, file in enumerate(state['files']) if file['name'].endswith('_active.py'))
        while state['active'] != work:
            state = self.tap('LCtrl', 'PageDown')
        line = len(state['files'][work]['text'].splitlines()) - 2
        self.tap_route(['LCtrl+Home'] + ['Down'] * line + ['LCtrl+L'] * 2)
        for _ in range(2):
            state = self.tap_route(gestures(self.engine.call('selection-state'), 'ubuntu'))
        self.assertEqual(10, state['solved'])
        while state['active'] != work:
            state = self.tap('LCtrl', 'PageDown')
        self.assertIn('Home', self.tap('F1')['hint'])
        blocked = self.tap('LCtrl', '/')
        self.assertEqual((10, 1, self.content(state)), (blocked['solved'], blocked['errors'], self.content(blocked)))
        _, after = self.assert_preview_from_state(blocked, 12)
        self.assertNotEqual(self.content(blocked), self.content(after))

    def test_f1_and_f7_start_from_a_wrong_visible_editor_state(self):
        for profile, _ in self.profiles:
            for lesson in ('definitions', 'comments'):
                with self.subTest(profile=profile, lesson=lesson):
                    state = self.begin(lesson, profile, 417, timed=True)
                    self.assertEqual(state, self.tap('LCtrl', 'F1'))
                    state = self.tap_route(gestures(state, profile))
                    self.tap_route(gestures(state, profile))
                    self.tap('LCtrl', 'Home')
                    self.tap('LShift', 'Down')
                    advice = self.tap('F1')
                    self.assertTrue(advice['hint'])
                    self.assertEqual(2, advice['solved'])
                    _, shadow = self.assert_preview_from_state(advice, 4)
                    if lesson == 'comments':
                        self.assertNotEqual(self.content(shadow), self.content(advice))
                    final = self.engine.call('selection-finish')['practice']
                    self.assertEqual(2, final['solved'])
                    counters = {row['id']: row['solved'] for row in final['skills']}
                    expected = {'definition': 1, 'back': 1} if lesson == 'definitions' else {'select': 1, 'comment': 1}
                    self.assertEqual(expected, counters)
                    self.assertEqual(1, sum(row['demos'] for row in final['skills']))
