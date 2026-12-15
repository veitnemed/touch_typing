"""Workday follows the current bulletin through to an actual draft edit."""

import test_field_assignments as actions
from test_field_correspondence import draft
from test_field_terminal import SHIFTED_KEYS
from test_night_express import RU_KEYS
from test_selection_live import EditorCase


def active_page(state):
    return next(window['fieldPage'] for window in state['scene']['windows'] if window['active'])


def choose_window(case, state, title):
    current = actions.change_window_keys(state, title)
    state = case.keys(*current) if current else state
    case.assertEqual(title, active_page(state)['title'])
    return state


def send_text(case, text):
    for char in text:
        lower = char.lower()
        base = 'Space' if char == ' ' else SHIFTED_KEYS.get(char, RU_KEYS.get(lower, lower.upper()))
        physical = char.isupper() or char in SHIFTED_KEYS
        if physical:
            case.key('LShift')
        case.engine.call('selection-key', key=base, character=char, pressed=True, repeat=False)
        state = case.key(base, False)
        if physical:
            state = case.key('LShift', False)
    return state


def find_record(case, state, title, lookup):
    state = choose_window(case, state, title)
    case.assertEqual('code', active_page(state)['kind'])
    filtered = case.keys('LCtrl+F', 'LCtrl+A', 'Query:' + lookup.rsplit('№', 1)[-1])
    for _ in range(len(active_page(state)['rows'])):
        page = active_page(filtered)
        line = page['rows'][page['cursor']][0]
        if line.startswith(lookup + ':'):
            return case.keys('Esc'), line
        filtered = case.keys('F3')
    case.fail((title, lookup, active_page(filtered)['cursor']))


def read_revisions(case, state):
    lookup, title = actions.change_meta(state).groups()
    state, line = find_record(case, state, title, lookup)
    new = line.split('Действует: ', 1)[1].split('.', 1)[0]
    former = line.split('Прежнее: ', 1)[1].split('.', 1)[0]
    return state, former, new


def reach_draft(case, profile, seed, *, practice=False):
    state = (case.engine.call('selection-start', id='field-workday-08', desktopProfile=profile,
                              seed=seed, verifyClock=True, practiceSeconds=600, recall=True)
             if practice else case.begin('workday-08', profile, seed=seed))
    for _ in range(90):
        if actions.change_meta(state):
            return state
        state = case.keys(*actions.guided(state))
        case.assertFalse(state['failed'], state['feedback'])
    case.fail((profile, seed, state['task']))


def mail_title(state):
    return next(tab['title'] for tab in state['tabs'] if tab['kind'] == 'workday')


def fill_change(case, state, current, mode='all'):
    state = choose_window(case, state, mail_title(state))
    before = draft(state)
    case.assertEqual(1, before['editLine'])
    if mode == 'room':
        case.keys('End', 'LShift+Left', 'LShift+Left')
        current = current.rsplit(' ', 1)[-1]
    elif mode == 'all':
        case.keys('LCtrl+A')
    state = send_text(case, current)
    case.assertFalse(state['failed'])
    after = draft(state)
    case.assertNotEqual(before['lines'][1], after['lines'][1])
    case.assertEqual(before['lines'][:1] + before['lines'][2:], after['lines'][:1] + after['lines'][2:])
    return state


class WorkdayChangeDraft(EditorCase):
    begin = actions.FieldAssignments.begin
    gesture = actions.FieldAssignments.gesture
    keys = actions.FieldAssignments.keys

    def test_current_values_from_three_different_sources_and_both_profiles(self):
        for profile in ('ubuntu', 'windows'):
            for seed in (12, 13, 14):
                with self.subTest(profile=profile, seed=seed):
                    state = reach_draft(self, profile, seed)
                    initial = choose_window(self, state, mail_title(state))
                    before = draft(initial)
                    self.assertEqual(5, initial['total'])
                    state, former, correct = read_revisions(self, initial)
                    self.assertEqual('' if seed == 13 else former, before['lines'][1])
                    state = fill_change(self, state, correct, {12:'room', 13:'blank', 14:'all'}[seed])
                    self.assertEqual(initial['solved'], state['solved'])
                    self.assertEqual(correct, draft(state)['lines'][1])
                    state = self.keys('LCtrl+S')
                    self.assertEqual(initial['solved'] + 1, state['solved'])
                    self.assertEqual(0, state['errors'])
                    self.assertFalse(draft(state)['sent'])
                    for _ in range(80):
                        if state['finished']:
                            break
                        state = self.keys(*actions.guided(state))
                    final = draft(state)
                    self.assertEqual((5, 0, True), (state['solved'], state['errors'], state['saved']))
                    self.assertTrue(final['sent'])
                    self.assertEqual((before['address'], before['subject'], before['to']),
                                     (final['address'], final['subject'], final['to']))
                    self.assertEqual(correct, final['lines'][1])
                    self.assertEqual(1, len(final['attachments']))
                    self.assertTrue(any(line.startswith('https://changes.test/') for line in final['lines']))
                    self.assertTrue(any(line.startswith('Кому сообщить №') for line in final['lines']))

    def test_untouched_or_reverted_text_cannot_save_or_send(self):
        for profile in ('ubuntu', 'windows'):
            with self.subTest(profile=profile):
                state = reach_draft(self, profile, 12)
                state = choose_window(self, state, mail_title(state))
                checkpoint = state['solved']
                self.assertEqual(3, checkpoint)
                draft_before = draft(state)
                early = self.keys('LCtrl+Enter')
                self.assertEqual((checkpoint, 0, False), (early['solved'], early['errors'], draft(early)['sent']))
                stale = self.keys('LCtrl+S')
                self.assertEqual((checkpoint, 1, False), (stale['solved'], stale['errors'], draft(stale)['ready']))
                state, _, value = read_revisions(self, stale)
                edited = fill_change(self, state, value, 'room')
                self.assertEqual(value, draft(edited)['lines'][1])
                saved = self.keys('LCtrl+S')
                self.assertEqual(checkpoint + 1, saved['solved'])
                self.assertTrue(draft(saved)['ready'])
                self.assertEqual(-1, draft(saved)['editLine'])
                reviewing = self.keys('PageDown')
                self.assertEqual(draft(saved), draft(reviewing))
                self.assertEqual(1, draft(self.keys('Home'))['editLine'])
                self.assertEqual(-1, draft(self.keys('LCtrl+S'))['editLine'])
                restored = self.keys('LCtrl+Z')
                self.assertEqual(1, draft(restored)['editLine'])
                self.assertEqual(draft_before['lines'], draft(restored)['lines'])
                self.assertEqual(draft_before['attachments'], draft(restored)['attachments'])
                self.assertFalse(draft(restored)['ready'])
                # The demonstration starts on the actual undone value. A
                # replay reconstructed from solved steps would send it as-is.
                steps = self.engine.call('selection-demo')['steps']
                self.assertEqual(draft(restored), draft(steps[0]['state']))
                self.assertEqual(['Ctrl + S', 'Ctrl + Enter'],
                                 [step['keys'] for step in steps if step['keys']][-2:])
                self.assertEqual(value, draft(steps[-1]['state'])['lines'][1])
                self.assertEqual(checkpoint + 2, steps[-1]['state']['solved'])
                resumed = self.engine.call('selection-demo-end', session=restored['session'])
                self.assertEqual(restored, resumed)
                refused = self.keys('LCtrl+Enter')
                self.assertEqual((checkpoint + 1, 2, False), (refused['solved'], refused['errors'], draft(refused)['sent']))
                fixed = fill_change(self, refused, value, 'room')
                self.assertTrue(draft(fixed)['ready'])
                sent = self.keys('LCtrl+Enter')
                self.assertEqual((5, 2, True), (sent['solved'], sent['errors'], sent['saved']))
                self.assertEqual(value, draft(sent)['lines'][1])

    def test_focus_partial_draft_f1_and_disposable_preview(self):
        state = reach_draft(self, 'windows', 13)
        state, _, current = read_revisions(self, state)
        state = choose_window(self, state, mail_title(state))
        partial = send_text(self, current[:4])
        shown = self.keys('F1')
        self.assertIn('Ctrl+A — выделить строку письма', shown['hint'])
        self.assertEqual(draft(partial), draft(shown))
        self.assertGreater(draft(shown)['end'], 0)
        other = choose_window(self, shown, 'Вложения')
        returned = choose_window(self, other, mail_title(other))
        self.assertEqual(draft(shown), draft(returned))
        demo = self.engine.call('selection-demo')['steps']
        self.assertEqual(draft(returned), draft(demo[0]['state']))
        self.assertTrue(any('Ctrl + F' in step['keys'] for step in demo))
        self.assertTrue(any('Ctrl + S' in step['keys'] for step in demo))
        self.assertEqual(returned['solved'] + 1, demo[-1]['state']['solved'])
        self.assertEqual(current, draft(demo[-1]['state'])['lines'][1])
        restored = self.engine.call('selection-demo-end', session=returned['session'])
        self.assertEqual(returned, restored)
        self.assertEqual(current[:4], draft(restored)['lines'][1])

    def test_pasting_a_whole_source_with_old_and_new_values_fails(self):
        state = reach_draft(self, 'ubuntu', 14)
        lookup, title = actions.change_meta(state).groups()
        state, line = find_record(self, state, title, lookup)
        state = self.keys('LCtrl+L', 'LCtrl+C')
        state = choose_window(self, state, mail_title(state))
        old = draft(state)
        checkpoint = state['solved']
        pasted = self.keys('LCtrl+A', 'LCtrl+V')
        self.assertEqual(line, draft(pasted)['lines'][1])
        bad = self.keys('LCtrl+S')
        self.assertEqual((checkpoint, 1), (bad['solved'], bad['errors']))
        self.assertEqual(old['attachments'], draft(bad)['attachments'])
        source = choose_window(self, bad, title)
        _, line = find_record(self, source, title, lookup)
        value = line.split('Действует: ', 1)[1].split('.', 1)[0]
        start = line.index(value, line.index('Действует: '))
        source = self.keys('Home', *(['Right']*start), *(['LShift+Right']*len(value)), 'LCtrl+C')
        state = choose_window(self, source, mail_title(bad))
        correct = self.keys('LCtrl+A', 'LCtrl+V')
        self.assertEqual(value, draft(correct)['lines'][1])
        accepted = self.keys('LCtrl+S')
        self.assertEqual((checkpoint + 1, 1), (accepted['solved'], accepted['errors']))

    def draft_transfer(self, profile, seed, route):
        state = reach_draft(self, profile, seed, practice=True)
        lookup, title = actions.change_meta(state).groups()
        state, row = find_record(self, state, title, lookup)
        value = row.split('Действует: ', 1)[1].split('.', 1)[0]
        if route == 'typed':
            state = fill_change(self, state, value)
        else:
            if route == 'duplicate':
                # Another visible record can have the same valid value. It
                # is not evidence that the requested record was selected.
                matching = next(text for text, in active_page(state)['rows']
                                if text.startswith(lookup.split(' №')[0] + ' №')
                                and not text.startswith(lookup + ':') and 'Действует: ' + value + '.' in text)
                state, row = find_record(self, state, title, matching.split(':', 1)[0])
            if route == 'noop':
                state = fill_change(self, state, value)
                state, row = find_record(self, state, title, lookup)
            start = row.index('Действует: ') + len('Действует: ')
            copied = self.keys('Home', *(['Right']*start), *(['LShift+Right']*len(value)), 'LCtrl+C')
            self.assertEqual(value, copied['clipboard'])
            state = choose_window(self, copied, mail_title(copied))
            state = self.keys('LCtrl+A', 'LCtrl+V')
            self.assertEqual(value, draft(state)['lines'][1])
            if route == 'abandoned':
                self.keys('LCtrl+A')
                state = send_text(self, value)
            elif route == 'restored':
                self.keys('LCtrl+A')
                send_text(self, 'wrong')
                state = self.keys('LCtrl+Z')
        self.assertEqual(value, draft(state)['lines'][1])
        saved = self.keys('LCtrl+S')
        self.assertEqual((state['solved'] + 1, 0), (saved['solved'], saved['errors']))
        self.assertFalse(draft(saved)['sent'])
        rows = self.engine.call('selection-finish')['practice']['skills']
        return {r['id']: (r['solved'], r['independent']) for r in rows}

    def test_exact_value_transfer_is_counted_only_when_used_to_correct_the_draft(self):
        for profile in ('ubuntu', 'windows'):
            for seed in (12, 13, 14):
                with self.subTest(profile=profile, seed=seed):
                    typed = self.draft_transfer(profile, seed, 'typed')
                    pasted = self.draft_transfer(profile, seed, 'pasted')
                    for skill in ('select', 'copy', 'transfer'):
                        old = typed.get(skill, (0, 0))
                        new = pasted.get(skill, (0, 0))
                        self.assertEqual((1, 1), tuple(y-x for x, y in zip(old, new)), (skill, typed, pasted))
                    self.assertEqual(typed['save'], pasted['save'])

    def test_draft_retype_noop_or_unrelated_record_are_not_transfer_credit(self):
        for profile in ('ubuntu', 'windows'):
            for route in ('abandoned', 'duplicate', 'noop', 'restored'):
                with self.subTest(profile=profile, route=route):
                    rows = self.draft_transfer(profile, 13, route)
                    for skill in ('select', 'copy', 'transfer'):
                        self.assertEqual((1, 1) if route == 'restored' else (0, 0),
                                         rows.get(skill, (0, 0)), (skill, rows))

    def test_limit_selection_clipboard_and_already_correct_preview(self):
        state = reach_draft(self, 'ubuntu', 14)
        state, _, value = read_revisions(self, state)
        state = choose_window(self, state, mail_title(state))
        self.keys('LCtrl+A')
        full = send_text(self, 'a' * 96)
        self.assertEqual('a' * 96, draft(full)['lines'][1])
        self.assertEqual(draft(full), draft(send_text(self, 'x')))
        # Pasting a selection that does not fit is atomic.
        self.keys('LCtrl+A', 'LCtrl+C', 'End', 'LShift+Left')
        partial = self.engine.call('selection-state')
        rejected = self.keys('LCtrl+V')
        self.assertEqual(draft(partial), draft(rejected))
        self.assertIn('только текст после «Действует»', rejected['feedback'])
        self.keys('LCtrl+A', 'LCtrl+X')
        self.assertEqual('a' * 96, draft(self.keys('LCtrl+Z'))['lines'][1])
        correct = fill_change(self, self.engine.call('selection-state'), value)
        frames = self.engine.call('selection-demo')['steps']
        self.assertEqual(['Ctrl + S'], [f['keys'] for f in frames if f['keys']])
        self.assertEqual(draft(correct), draft(frames[0]['state']))
        self.assertEqual(correct, self.engine.call('selection-demo-end', session=correct['session']))
        self.assertEqual(correct['solved'] + 1, self.keys('LCtrl+S')['solved'])
