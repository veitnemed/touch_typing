"""A credited search or selection must supply the material which was accepted."""
import re

import test_field_assignments as boards
import test_night_express as night
from test_selection_live import EditorCase


class SourceSearchEvidenceTests(EditorCase):
    gesture = boards.FieldAssignments.gesture
    keys = boards.FieldAssignments.keys
    run_cell = night.NightExpressTests.run_cell
    write_find = night.NightExpressTests.write_find
    find = night.NightExpressTests.find
    paste = night.NightExpressTests.paste

    def start_card(self, identifier, desktop, seed):
        return self.engine.call('selection-start', id=identifier, desktopProfile=desktop,
                                seed=seed, verifyClock=True, practiceSeconds=600, recall=True)

    def finish_skills(self):
        report = self.engine.call('selection-finish')['practice']
        return {row['id']: row['solved'] for row in report['skills']}

    def open_circle(self, state, filename):
        expected = next(i for i, t in enumerate(state['tabs']) if t['title'] == filename)
        for _ in state['tabs']:
            if state['active'] == expected:
                return state
            state = self.keys('LCtrl+LAlt+PageDown')
        self.fail((expected, state['active'], state['tabs']))

    def board_route(self, lesson, desktop, seed, route):
        state = self.start_card(lesson, desktop, seed)
        notebook = lesson == 'field-code-02'
        if notebook:
            fragment = re.search(r'panel_\d+', state['task'])[0]
            source = self.keys('LAlt+2')
        else:
            filename = re.search(r'\b([\w-]+\.md)', state['task'])[1]
            mailbox = state['tabs'][0]['title']
            fragment = re.search(r'«([^«»]+)»', state['task'])[1]
            source = self.open_circle(state, filename)
        row = next(i for i, fields in enumerate(source['rows']) if fragment in fields[0])
        line_address = ('LCtrl+G', *boards.labels(str(row + 1)), 'Enter')
        if route in ('address', 'discarded', 'same-line-f3', 'paste-then-search'):
            positioned = self.keys(*line_address)
            self.assertEqual(row, positioned['cursor'])
        if route not in ('address', 'paste-then-search'):
            term = fragment
            if route == 'discarded':
                term = '=' if notebook else '№'
            elif route == 'same-line-f3':
                sample = source['rows'][row][0].lower()
                term = next(c for c in sample if c.isalpha() and sample.count(c) > 1)
            found = self.keys('LCtrl+F', 'LCtrl+A', 'Query:' + term)
            if route == 'discarded':
                self.assertEqual(row, found['cursor'])
                self.keys('LCtrl+A', 'Backspace', 'Esc', *line_address)
            elif route == 'same-line-f3':
                self.assertEqual(row, found['cursor'])
                another = self.keys('F3')
                self.assertEqual(row, another['cursor'])
                self.assertNotEqual(found['feedback'], another['feedback'])
                self.keys('Esc')
            else:
                self.assertEqual(row, found['cursor'])
                self.keys('Esc')
        if route == 'collapsed':
            self.keys('Left')
        elif route != 'paste-then-search':
            self.keys('LCtrl+L')
        copied = self.keys('LCtrl+C')
        self.assertIn(fragment, copied['clipboard'])
        if notebook:
            self.keys('LCtrl+Tab', 'Enter', 'LCtrl+V')
            if route == 'paste-then-replace-copy':
                self.keys('LAlt+2', 'LCtrl+Home', 'LCtrl+C', 'LAlt+1')
            elif route == 'paste-then-search':
                self.keys('LAlt+2', 'LCtrl+F', 'LCtrl+A', 'Query:' + fragment, 'Esc', 'LCtrl+L', 'LCtrl+C', 'LAlt+1')
            moved = self.keys('LCtrl+Enter')
            result = moved['notebook']['cells'][0]['code']
        else:
            self.open_circle(copied, mailbox)
            moved = self.keys('LCtrl+V', 'Enter')
            active = next(window for window in moved['scene']['windows'] if window['active'])
            result = active['fieldPage']['mail']['lines'][0]
        self.assertEqual((1, 0), (moved['solved'], moved['errors']), moved['feedback'])
        return result, self.finish_skills()

    def test_editor_search_must_supply_the_accepted_text(self):
        for desktop in ('ubuntu','windows'):
            for lesson in ('field-code-02','field-circle-03'):
                for seed in (13,417):
                    examples = {}
                    routes = ('address','search','discarded','collapsed')
                    if lesson == 'field-circle-03':
                        routes += ('same-line-f3',)
                    for route in routes:
                        with self.subTest(desktop=desktop,lesson=lesson,seed=seed,route=route):
                            result, skills = self.board_route(lesson,desktop,seed,route)
                            examples[route] = result
                            self.assertEqual(1, skills['transfer'])
                            self.assertEqual(int(route in ('search','collapsed')), skills.get('search',0))
                            self.assertEqual(int(route in ('address','discarded','same-line-f3')), skills.get('goto-line',0))
                            self.assertEqual(int(route != 'collapsed'), skills.get('select',0))
                    self.assertEqual(1, len(set(examples.values())))

    def test_field_notebook_credits_the_paste_even_if_the_clipboard_changes(self):
        for desktop in ('ubuntu', 'windows'):
            for seed in (13, 417):
                with self.subTest(desktop=desktop, seed=seed):
                    replaced, original = self.board_route('field-code-02', desktop, seed, 'paste-then-replace-copy')
                    searched, later = self.board_route('field-code-02', desktop, seed, 'paste-then-search')
                    self.assertEqual(replaced, searched)
                    self.assertEqual((1, 1, 0), tuple(original.get(k, 0) for k in ('search', 'select', 'goto-line')))
                    self.assertEqual((0, 0, 1), tuple(later.get(k, 0) for k in ('search', 'select', 'goto-line')))

    def express_route(self, desktop, seed, route):
        self.start_card('night-express',desktop,seed)
        started = self.run_cell()
        number = re.search(r'Заказ №(\d+)', started['notebook']['cells'][0]['output'])[1]
        source = self.keys('LAlt+2')
        rows = source['files'][1]['text'].splitlines()
        destination = next(i for i,row in enumerate(rows) if row.startswith(number+','))
        if route in ('search', 'search-with-later-copy', 'collapsed'):
            self.find(number)
            self.keys('Esc', 'Left' if route=='collapsed' else 'LCtrl+L')
        else:
            if route=='discarded':
                result = self.find(',')
                self.assertGreater(result['find']['count'],1)
                self.keys('Esc','LCtrl+L')
                guide = self.engine.call('selection-state')['files'][1]
                self.assertNotEqual(rows[destination], night.selected_text(guide).strip())
            self.keys('LCtrl+Home', *(['Down']*destination))
        copied = self.keys('LCtrl+C')['clipboard'].strip()
        self.assertEqual(rows[destination], copied)
        self.paste()
        if route in ('search-with-later-copy', 'extra-search-after-paste'):
            self.keys('LAlt+2')
            if route=='search-with-later-copy':
                self.keys('LCtrl+Home','LCtrl+C')
            else:
                self.find(number)
                self.keys('Esc','LCtrl+L','LCtrl+C')
            self.keys('LAlt+1')
        state = self.run_cell()
        self.assertEqual((2,0), (state['solved'],state['errors']))
        return state['notebook']['cells'][1]['code'], self.finish_skills()

    def test_notebook_reads_evidence_from_the_pasted_copy_not_the_latest_selection(self):
        for desktop in ('ubuntu','windows'):
            for seed in (417,1176):
                outputs = set()
                for route in ('line','search','discarded','collapsed','search-with-later-copy','extra-search-after-paste'):
                    with self.subTest(desktop=desktop,seed=seed,route=route):
                        result, skills = self.express_route(desktop,seed,route)
                        outputs.add(result)
                        self.assertEqual((1,1), (skills['copy'],skills['transfer']))
                        self.assertEqual(int(route in ('search','collapsed','search-with-later-copy')), skills.get('search',0))
                        self.assertEqual(int(route in ('search','search-with-later-copy')), skills.get('select',0))
                self.assertEqual(1,len(outputs))

    def test_f1_and_f7_show_an_actual_match_and_keep_the_workspace_disposable(self):
        for desktop in ('ubuntu','windows'):
            for lesson in ('field-code-02','field-circle-03'):
                with self.subTest(desktop=desktop,lesson=lesson):
                    state = self.start_card(lesson,desktop,13)
                    if lesson=='field-code-02':
                        state = self.keys('LAlt+2')
                    else:
                        state = self.open_circle(state, re.search(r'\b([\w-]+\.md)',state['task'])[1])
                    saved = self.path.read_bytes() if self.path.is_file() else None
                    hint = self.tap('F1')
                    self.assertIn('Ctrl+F — найти',hint['hint'])
                    self.assertNotIn('Ctrl+G',hint['hint'])
                    demo = self.engine.call('selection-demo',session=state['session'])['steps']
                    commands = [frame['keys'] for frame in demo]
                    self.assertIn('Ctrl + F',commands)
                    self.assertIn('Esc',commands)
                    self.assertNotIn('Ctrl + G',commands)
                    self.assertEqual(1,demo[-1]['state']['solved'])
                    self.assertEqual(hint,self.engine.call('selection-demo-end',session=state['session']))
                    actual = self.path.read_bytes() if self.path.is_file() else None
                    self.assertEqual(saved, actual)
