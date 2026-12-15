"""Exercise the Problems list, editor focus and graded artifacts via selection-key."""
import json
import re
from xml.etree import ElementTree

from diagnostic_gestures import diagnostic_gestures, diagnostic_target, panel_route
from test_selection_live import EditorCase


class DiagnosticPanelTests(EditorCase):
    def start(self, desktop='ubuntu', seed=13, duration=0):
        return self.engine.call('selection-start', id='diagnostics', desktopProfile=desktop,
                                seed=seed, practiceSeconds=duration, verifyClock=True)

    def send(self, *chords):
        state = self.engine.call('selection-state')
        for chord in chords:
            state = self.tap(*chord.split('+'))
        return state

    def solve_step(self, state, *, prefer_panel=False):
        done = self.send(*diagnostic_gestures(state, prefer_panel=prefer_panel))
        self.assertEqual(state['solved'] + 1, done['solved'], (state['task'], done['feedback'], done['task']))
        return done

    def test_json_marker_starts_at_the_next_token_and_never_teleports_the_caret(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                self.start(desktop)
                first = self.send('F8')
                current = first['files'][0]
                prefix = re.search(r' ("\w+"): ', current['text'].splitlines()[1].lstrip())
                token = prefix[1]
                offset = current['text'].index(token)
                self.assertEqual((offset, offset + len(token), offset, offset),
                    tuple(current[k] for k in ('focusStart', 'focusEnd', 'caret', 'anchor')))
                again = self.send(',', 'F8')
                second = again['files'][1]
                second_token = re.search(r' ("\w+"): ', second['text'].splitlines()[1].lstrip())[1]
                end = second['text'].index(second_token) + len(second_token)
                self.assertEqual((end, end), (second['anchor'], second['caret']))
                refused = self.send(',')
                self.assertEqual((3, 1, second), (refused['solved'], refused['errors'], refused['files'][1]))
                self.assertEqual(end, self.send('F8')['files'][1]['caret'])
                fresh = self.send('LCtrl+Home', 'F8')
                self.assertEqual(end - len(second_token), fresh['files'][1]['caret'])
                receipt = self.send('Left', ',')['completedProject']
                # Both placements around a single space give valid JSON.
                self.assertIn(' ,'+token, receipt['files'][0]['text'])
                self.assertIn(', '+second_token, receipt['files'][1]['text'])

    def test_cross_file_preview_preserves_the_real_cursor_and_both_user_files(self):
        state = self.start(seed=417)
        here = self.send('F8', ',', 'F8')
        preview = self.engine.call('selection-demo', session=state['session'])
        steps = preview['steps']
        self.assertEqual(here['files'], steps[0]['state']['files'])
        self.assertIn('Ctrl + Home', [frame['keys'] for frame in steps])
        self.assertEqual(0, steps[-1]['state']['problems']['errors'])
        self.engine.call('selection-demo-end', session=state['session'])
        returned = self.engine.call('selection-state')
        self.assertEqual(here['files'], returned['files'])
        self.assertEqual((3, 0), (returned['solved'], returned['errors']))

    def test_trees_preview_a_real_location_but_only_enter_confirms_it(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                start = self.start(desktop)
                self.assertEqual((False, 'editor', None, 2), tuple(
                    start['problems'][key] for key in ('open', 'focus', 'selected', 'errors')))
                other_key = self.send('LCtrl+M', 'LCtrl+LAlt+LShift+M')
                self.assertEqual(start, other_key)
                panel = self.send('LCtrl+LShift+M')
                self.assertEqual((0, 'problems', 'file-0'),
                                 (panel['solved'], panel['problems']['focus'], panel['problems']['selected']))
                selected = self.send('End')
                row = next(row for row in selected['problems']['rows'] if row['id'] == selected['problems']['selected'])
                doc = selected['files'][row['fileIndex']]
                self.assertEqual('problem', row['kind'])
                self.assertEqual(row['fileIndex'], selected['active'])
                self.assertNotEqual(start['active'], selected['active'])
                self.assertEqual(row['line'], doc['text'][:doc['anchor']].count('\n') + 1)
                self.assertEqual(row['line'], doc['text'][:doc['caret']].count('\n') + 1)
                self.assertEqual(row['column'], doc['anchor'] - doc['text'].rfind('\n', 0, doc['anchor']))
                self.assertGreater(doc['caret'], doc['anchor'])
                self.assertEqual(selected, self.send(',', 'F8', 'LCtrl+F1'))
                wrong = self.send('Enter')
                self.assertEqual((0, 1, 'editor', selected['active'], True),
                                 (wrong['solved'], wrong['errors'], wrong['problems']['focus'], wrong['active'],
                                  wrong['problems']['open']))
                self.assertEqual(selected['files'], wrong['files'])
                self.assertIn('другой файл', wrong['feedback'])
                for view in (start, selected, wrong):
                    self.assertEqual(diagnostic_target(start), view['cue']['focus'])
                    self.assertNotIn(doc['name'], view['task'])
                self.assertEqual(0, self.send(',')['solved'])
                reread = self.send('LCtrl+LShift+M')
                self.assertEqual(selected['problems']['selected'], reread['problems']['selected'])
                corrected = self.send(*panel_route(reread['problems'], diagnostic_target(start)))
                self.assertEqual((1, 'editor'), (corrected['solved'], corrected['problems']['focus']))
                self.assertEqual(corrected, self.key('Enter', repeat=True))
                self.assertEqual(1, self.send(',')['solved'])  # Range still selected.
                self.assertEqual(corrected['files'], self.engine.call('selection-state')['files'])
                fixed = self.send('Left', ',')
                self.assertEqual((2, 1, True), (fixed['solved'], fixed['problems']['errors'], fixed['problems']['open']))
                self.assertFalse(any(row['file'] == diagnostic_target(start) for row in fixed['problems']['rows']))
                closed = self.send('LCtrl+LShift+M', 'LCtrl+LShift+M')
                self.assertEqual((False, 'editor', 2), (closed['problems']['open'], closed['problems']['focus'], closed['solved']))

    def test_required_panel_route_can_recover_after_a_real_but_uncredited_f8(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                state = self.start(desktop)
                for _ in range(4):
                    state = self.solve_step(state)
                self.assertTrue(state['task'].startswith('В панели'))
                target = diagnostic_target(state)
                jumped = self.send('F8')
                if jumped['files'][jumped['active']]['name'] != target:
                    jumped = self.send('F8')
                self.assertEqual(target, jumped['files'][jumped['active']]['name'])
                self.assertEqual((4, 0), (jumped['solved'], jumped['errors']))
                self.assertGreaterEqual(jumped['files'][jumped['active']]['focusStart'], 0)
                self.assertEqual(4, self.send(',')['solved'])
                shown = self.send('F1')
                self.assertIn('Ctrl+Shift+M', shown['hint'])
                panel = self.send('LCtrl+LShift+M', 'Home', 'Left')
                self.assertFalse(panel['problems']['rows'][0]['expanded'])
                self.assertEqual(2, panel['problems']['errors'])
                expanded = self.send('Enter')
                self.assertTrue(expanded['problems']['rows'][0]['expanded'])
                self.assertEqual(4, expanded['solved'])
                arrived = self.solve_step(expanded)
                self.assertEqual('editor', arrived['problems']['focus'])
                self.assertEqual(target, arrived['files'][arrived['active']]['name'])
                self.assertFalse(arrived['hint'])

    def test_demo_copies_current_focus_and_shows_the_empty_panel_without_saving(self):
        for desktop in ('ubuntu', 'windows'):
            with self.subTest(desktop=desktop):
                state = self.start(desktop, duration=600)
                for _ in range(2):
                    state = self.solve_step(state, prefer_panel=True)
                focused = self.send('LCtrl+LShift+M', 'Home', 'Left')
                demonstration = self.engine.call('selection-demo', session=focused['session'])['steps']
                self.assertEqual(focused['problems'], demonstration[0]['state']['problems'])
                self.assertEqual(focused['files'], demonstration[0]['state']['files'])
                self.assertNotEqual(focused['session'], demonstration[0]['state']['session'])
                self.assertTrue(any(frame['keys'] == '→' for frame in demonstration))
                final = demonstration[-1]['state']
                self.assertTrue(final['problems']['open'] and final['stageComplete'])
                self.assertFalse(final['finished'] or final.get('saved'))
                self.assertEqual(([], 0, 4), (final['problems']['rows'], final['problems']['errors'], final['solved']))
                self.assertTrue(all(isinstance(json.loads(file['text']), dict) for file in final['files']))
                self.assertEqual(focused, self.advance(50000))
                self.assertEqual(focused, self.engine.call('selection-demo-end', session=focused['session']))
                self.assertFalse(self.path.exists())

    def test_series_repair_real_json_and_preserve_distinct_navigation_evidence(self):
        routes, signs, starter_titles, context_starts = set(), set(), set(), set()
        for desktop in ('ubuntu', 'windows'):
            for seed in range(10):
                with self.subTest(desktop=desktop, seed=seed):
                    state = self.start(desktop, seed=seed)
                    starter_titles.add(state['scriptTitle'])
                    scratch, steps = {}, []
                    for action in range(20):
                        if action % 4 == 0:
                            scratch = {f['name']: f['text'] for f in state['files']}
                            context_starts.add((state['scriptNumber'], state['problems']['open'],
                                                state['problems']['focus'], tuple(r['expanded'] for r in state['problems']['rows'] if r['kind'] == 'file')))
                            for broken in scratch.values():
                                with self.assertRaises(json.JSONDecodeError):
                                    json.loads(broken)
                        path = tuple(diagnostic_gestures(state))
                        if action % 2:
                            signs.add(path[-1])
                        steps.append(path)
                        state = self.solve_step(state)
                        if action % 4 == 3:
                            receipt = state['completedProject'] or state['report']['projects'][-1]
                            self.assertTrue(receipt['output'])
                            payload = json.loads(receipt['code'])
                            self.assertEqual(set(scratch), set(payload))
                            complete = state['completedProject'] or state
                            for f in complete['files']:
                                self.assertEqual(payload[f['name']], json.loads(f['text']))
                                before, after = scratch[f['name']], f['text']
                                at = next(i for i, (a, b) in enumerate(zip(before, after)) if a != b)
                                replaced = at + int(len(before) == len(after))
                                self.assertEqual(after, before[:at] + after[at] + before[replaced:])
                    routes.add(tuple(steps))
                    self.assertTrue(state['finished'] and state['report']['saved'])
                    self.assertEqual((20, 0, 5), (state['solved'], state['errors'], state['report']['scripts']))
                    by_shortcut = {row['label']: row for row in state['report']['byShortcut']}
                    self.assertIn('Enter', by_shortcut)
                    self.assertIn('F8', by_shortcut)
                    self.assertNotIn('Ctrl + Shift + M', by_shortcut)
                    self.assertEqual(10, sum(by_shortcut[name]['tasks'] for name in ('Enter', 'F8', 'Shift + F8') if name in by_shortcut))
        self.assertEqual({',', 'LShift+;', ']'}, signs)
        self.assertGreaterEqual(len(starter_titles), 5)
        self.assertGreaterEqual(len(routes), 6)
        self.assertGreaterEqual(len(context_starts), 5)
        records = ElementTree.parse(self.path).findall('./EditorLessonBests/EditorLessonRecord')
        self.assertEqual(['diagnostics-problems'], [record.findtext('Lesson') for record in records])

    def test_ubuntu_continuation_uses_each_projects_real_repairs(self):
        from diagnostic_gestures import correction
        state = self.start("ubuntu", seed=13, duration=600)
        openings, projects = [], []
        for batch in range(3):
            fixes = []
            for step in range(20):
                if step % 4 == 0:
                    projects.append(state["scriptTitle"])
                if step in (1, 3):
                    fixes.append(correction(state["task"]))
                if step == 1 and batch == 1:
                    # Replaying the first comma in the next project must not work.
                    wrong = self.send(",")
                    self.assertEqual((1, 1, state["files"]), (wrong["solved"], wrong["errors"], wrong["files"]))
                    demo = self.engine.call("selection-demo", session=state["session"])
                    self.assertEqual(wrong["files"], demo["steps"][0]["state"]["files"])
                    self.assertEqual(2, demo["steps"][-1]["state"]["solved"])
                    state = self.engine.call("selection-demo-end", session=state["session"])
                    self.assertEqual(wrong["files"], state["files"])
                state = self.send(*diagnostic_gestures(state))
                self.assertEqual((step + 1) % 20, state["solved"], state["task"])
                if step == 3:
                    receipt = state["completedProject"]
                    self.assertEqual(2, len(json.loads(receipt["code"])))
                    self.assertTrue(receipt["output"])
            self.assertEqual((batch + 1, 20 * (batch + 1)), (state["practice"]["completed"], state["practice"]["solved"]))
            if batch == 0:
                self.assertEqual([",", ","], fixes)
            else:
                self.assertNotEqual(fixes[0], fixes[1])
                self.assertNotEqual(openings[-1], fixes[0])
            openings.append(fixes[0])
        self.assertEqual(10, len(set(projects[:10])))
        self.assertEqual(1, state["practice"]["errors"])
        self.assertEqual(0, state["solved"])
        self.assertEqual(0, self.start("ubuntu")["solved"])
        self.assertEqual(",", correction(self.send("F8")["task"]))

    def test_earlier_drill_requires_a_complete_record_and_uses_the_best_valid_entry(self):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        entries = [(19, 0, 20), (20, -1, 2), (20, 0, -3), (20, 1, 50), (20, 0, 70), (20, 0, 61)]
        rows = ''.join(f'<EditorLessonRecord><Lesson>diagnostics</Lesson><Best><Correct>{n}</Correct>'
                       f'<Errors>{errors}</Errors><Seconds>{seconds}</Seconds></Best></EditorLessonRecord>'
                       for n, errors, seconds in entries)
        self.path.write_text(f'<StudioProfile><EditorLessonBests>{rows}</EditorLessonBests></StudioProfile>')
        self.engine = self.open()
        catalog = self.engine.call('lab-catalog', desktopProfile='ubuntu', menuOnly=True)['selection']['lessons']
        card = next(row for row in catalog if row['id'] == 'diagnostics')
        self.assertEqual((61, 100, 0), tuple(card['earlierDrill'][k] for k in ('seconds', 'accuracy', 'errors')))
        self.assertIsNone(card['best'])

    def test_old_marker_benchmark_survives_without_being_compared_to_the_new_work(self):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        self.path.write_text('<StudioProfile><EditorLessonBests><EditorLessonRecord>'
                             '<Lesson>diagnostics</Lesson><Best><Correct>20</Correct><Errors>0</Errors>'
                             '<Seconds>1</Seconds></Best></EditorLessonRecord></EditorLessonBests></StudioProfile>')
        self.engine = self.open()
        for desktop in ('ubuntu', 'windows'):
            catalog = self.engine.call('lab-catalog', desktopProfile=desktop)['selection']['lessons']
            card = next(card for card in catalog if card['id'] == 'diagnostics')
            self.assertIsNone(card['best'])
            self.assertEqual(1, card['earlierDrill']['seconds'])
            self.assertEqual(['diagnostics'], [row['id'] for row in catalog if row.get('earlierDrill')])
        state = self.start()
        for _ in range(20):
            self.advance(300)
            state = self.solve_step(state)
        self.assertTrue(state['report']['newRecord'] and state['report']['saved'])
        new = state['report']['best']
        self.assertGreater(new['seconds'], 1)
        records = {record.findtext('Lesson'): record.findtext('Best/Seconds') for record in
                   ElementTree.parse(self.path).findall('./EditorLessonBests/EditorLessonRecord')}
        self.assertEqual({'diagnostics', 'diagnostics-problems'}, set(records))
        self.assertEqual('1', records['diagnostics'])
        self.assertEqual(new['seconds'], float(records['diagnostics-problems']))
        self.engine = self.open()
        catalog = self.engine.call('lab-catalog', desktopProfile='windows')['selection']['lessons']
        self.assertEqual(new, next(card for card in catalog if card['id'] == 'diagnostics')['best'])
