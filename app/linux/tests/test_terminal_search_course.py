"""Starter search credits the intended filter on the actual source."""
import posixpath
import re
import shlex

import test_terminal_basics as basics
from test_selection_live import EditorCase


PROFILES = ('ubuntu', 'windows')


def shell_word(value):
    return "'" + value.replace("'", "''") + "'"


def parse_example(line, profile):
    if profile == 'ubuntu':
        _, *words = shlex.split(line)
        return words[-1], words[-2]
    words = [word[1:-1] if word.startswith("'") else word
             for word in re.findall(r"'[^']*'|\S+", line)]
    return words[words.index('-Path') + 1], words[words.index('-Pattern') + 1]


class SearchCourseTests(EditorCase):
    begin = basics.BasicsTests.begin
    enter = basics.BasicsTests.enter
    send = basics.BasicsTests.send
    clue = basics.BasicsTests.clue
    solve_step = basics.BasicsTests.solve_step

    def begin_search(self, profile, seed=1176, timed=False):
        if timed:
            self.state = self.engine.call('selection-start', id='field-basics-07', desktopProfile=profile,
                                          verifyClock=True, seed=seed, practiceSeconds=600, recall=True)
        else:
            self.begin(7, profile, seed=seed)
        return self.state

    def show(self, profile, source):
        command = ('cat ' if profile == 'ubuntu' else 'Get-Content -LiteralPath ') + shell_word(source)
        prompt = self.state['prompt']
        history = self.send(command)['history']
        command_entry = max(i for i, line in enumerate(history) if line == prompt + command)
        return history[command_entry + 1:]

    @staticmethod
    def search(profile, source, needle, option=''):
        if profile == 'ubuntu':
            flags = f' {option}' if option else ''
            return f'grep{flags} {shell_word(needle)} {shell_word(source)}'
        return f'Select-String -LiteralPath {shell_word(source)} -Pattern {shell_word(needle)}' + (
            f' {option}' if option else '')

    def test_six_distinct_workflows_complete_four_searches_on_each_profile(self):
        for profile in PROFILES:
            materials = set()
            purposes = set()
            for seed in range(40):
                first = self.begin_search(profile, seed=seed)
                script = first['task']
                if script in materials:
                    continue
                materials.add(script)
                self.assertEqual(4, first['total'])
                route = []
                for _ in range(4):
                    route.append(len(parse_example(self.clue(), profile)[1].split()))
                    self.solve_step()
                purposes.add(tuple(part > 1 for part in route))
                self.assertEqual((4, 0, True), (self.state['solved'], self.state['errors'], self.state['saved']))
                self.assertEqual('field-basics-08', self.state['coach']['nextId'])
                if len(materials) == 6:
                    break
            self.assertEqual(6, len(materials))
            self.assertEqual({(False, False, True, True), (False, True, False, True)}, purposes)

    def test_familiar_search_uses_clues_from_previous_output_without_f1(self):
        for profile in PROFILES:
            with self.subTest(profile=profile):
                start = self.begin_search(profile)
                first = start['coach']['command']
                self.assertEqual(1, self.send(first)['solved'])
                query = re.search(r'со словом (\w+)', self.state['task'])[1]
                self.assertFalse(self.state['coach']['command'])
                old = self.tap('Up')
                self.assertEqual(first, old['input'])
                if profile == 'ubuntu':
                    for stroke in (('LCtrl', 'A'), ('LAlt', 'F'), ('LAlt', 'F'), ('LCtrl', 'W')):
                        self.tap(*stroke)
                else:
                    self.tap('LCtrl', 'Backspace')
                expected = first.replace(parse_example(first, profile)[1], query)
                self.assertEqual(expected, self.enter(query)['input'])
                self.state = self.tap('Enter')
                self.assertEqual(2, self.state['solved'])
                # The phase introduces quoting and literal matching with an
                # example. The last query is built from its actual output.
                self.assertTrue(self.state['coach']['command'])
                ready = self.send(self.state['coach']['command'])
                output = next(line for line in reversed(ready['history']) if 'отметка:' in line and 'квитанция:' in line)
                needle, home_path = re.search(r'отметка: «([^»]+)»; квитанция: «([^»]+)»', output).groups()
                home_path = home_path.replace('\\', '/')
                self.assertFalse(ready['coach']['command'])
                relative = posixpath.relpath(home_path, 'Downloads')
                self.assertEqual(4, self.send(self.search(profile, relative, needle,
                                 '-F' if profile == 'ubuntu' else '-SimpleMatch'))['solved'])
                self.assertTrue(self.state['saved'])

    def test_equal_output_is_insufficient_without_the_requested_text_and_source(self):
        for profile in PROFILES:
            with self.subTest(profile=profile):
                start = self.begin_search(profile, timed=True)
                reference = self.clue()
                path, term = parse_example(reference, profile)
                canonical = path.replace('\\', '/')
                backup = '../Pictures/archive/' + canonical.rsplit('/', 1)[-1]
                lines = self.show(profile, path)
                self.assertEqual(lines, self.show(profile, backup))
                row, = [line for line in lines if term in line]
                incidental = row.split(' · ')[-1]
                pretty = f'{canonical.rsplit("/", 1)[-1]}:{lines.index(row)+1}:{row}'
                wrong_source = self.search(profile, backup, term)
                accidental = self.search(profile, path, incidental)
                bogus = (
                    f'grep OUTSIDE {shell_word(path)} | echo {shell_word(row)}' if profile == 'ubuntu' else
                    f'Select-String OUTSIDE {shell_word(path)} | Write-Output {shell_word(pretty)}'
                )
                bad = (wrong_source, accidental, bogus, self.search(profile, path, 'DOES-NOT-EXIST'))
                for number, line in enumerate(bad, 1):
                    state = self.send(line, fail=True)
                    self.assertEqual((0, number), (state['solved'], state['errors']))
                    self.assertEqual(start['prompt'], state['prompt'])
                # Numbered display and aliases/pipes must still carry the
                # verified lines from the source passed to the actual filter.
                if profile == 'ubuntu':
                    route = f"cat {shell_word(path)} | grep -n -F {shell_word(term)}"
                else:
                    route = f"type {shell_word(path)} | sls -SimpleMatch {shell_word(term)}"
                self.assertEqual(1, self.send(route)['solved'])
                summary = self.engine.call('selection-finish')['practice']
                grep = next(row for row in summary['skills'] if row['id'] == 'grep')
                self.assertEqual((1, len(bad)), (grep['solved'], grep['errors']))
                self.assertEqual(1, summary['solved'])

    def test_phrase_uses_both_parts_and_literal_metacharacters(self):
        for profile in PROFILES:
            with self.subTest(profile=profile):
                self.begin_search(profile)
                self.solve_step()
                self.solve_step()
                reference = self.clue()
                source, phrase = parse_example(reference, profile)
                self.assertIn(' ', phrase)
                for half in phrase.split():
                    self.assertEqual(2, self.send(self.search(profile, source, half), fail=True)['solved'])
                actual = self.send(reference)
                self.assertEqual(3, actual['solved'])
                recorded = '\n'.join(actual['history'])
                self.assertIn('отметка: «', recorded)
                self.assertIn('квитанция: «', recorded)
                reference = self.clue()
                source, stamp = parse_example(reference, profile)
                self.assertRegex(stamp, r' \[[^]]+\]$')
                self.assertEqual(3, self.send(self.search(profile, source, stamp), fail=True)['solved'])
                for half in stamp.split():
                    self.assertEqual(3, self.send(self.search(profile, source, half, '-F' if profile == 'ubuntu'
                                                           else '-SimpleMatch'), fail=True)['solved'])
                self.assertEqual(4, self.send(reference)['solved'])
                self.assertTrue(self.state['finished'] and self.state['saved'])
                self.assertEqual('field-basics-08', self.state['coach']['nextId'])

    def test_help_and_demo_follow_the_working_directory_and_preserve_draft(self):
        for profile in PROFILES:
            with self.subTest(profile=profile):
                start = self.begin_search(profile)
                old = self.clue()
                changed = self.send('cd ../Pictures' if profile == 'ubuntu' else 'cd ..\\Pictures')
                self.assertNotEqual(start['prompt'], changed['prompt'])
                self.assertEqual((0, 0), (changed['solved'], changed['errors']))
                self.state = self.tap('F1')
                if not self.state['coach']['help']:
                    self.state = self.tap('F1')
                current = self.state['coach']['command']
                self.assertNotEqual(old, current)
                source, term = parse_example(current, profile)
                self.assertTrue(source.startswith('../Downloads/' if profile == 'ubuntu' else '..\\Downloads\\'))
                self.assertEqual(parse_example(old, profile)[1], term)
                self.enter('unfinished filter')
                self.state = self.tap('Left')
                previous = self.state
                preview = self.engine.call('selection-demo', session=previous['session'])['steps']
                self.assertEqual(previous['prompt'], preview[0]['state']['prompt'])
                self.assertEqual(1, preview[-1]['state']['solved'])
                self.assertEqual(previous, self.engine.call('selection-demo-end', session=previous['session']))
                self.state = self.tap('Esc')
                self.assertEqual(1, self.send(current)['solved'])
