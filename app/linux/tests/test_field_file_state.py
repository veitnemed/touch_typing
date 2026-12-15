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
                self.file_page(2)
                self.search(desktop, ticket)
                source = self.keys('LShift+Down')
                names = self.selected_files(source)
                self.assertEqual(2, len(names))
                self.keys('LCtrl+C')
                result = self.file_page(1, 'LCtrl+V')
                self.assertEqual(3, result['solved'])
                self.assertCountEqual(names, self.selected_files(result))
                back = self.file_page(2)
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
                self.file_page(2)
                self.search(desktop, ticket)
                self.keys('LShift+Down', 'LShift+Down', 'LCtrl+X')
                self.file_page(1)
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
                original = self.file_page(2)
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
                self.file_page(2)
                self.search(desktop, ticket)
                source = self.keys('LShift+Down')
                files = self.selected_files(source)
                self.keys('LCtrl+X')
                moved = self.file_page(1, 'LCtrl+V')
                self.assertEqual(1, moved['solved'])
                self.assertCountEqual(files, self.selected_files(moved))
                undone = self.keys('LCtrl+Z')
                self.assertEqual((start['task'], 0, []), (undone['task'], undone['solved'], undone['rows']))
                self.assertIn(start['cue']['focus'], undone['hint'])
                empty_paste = self.keys('LCtrl+V')
                self.assertEqual((0, 0, []), (empty_paste['solved'], empty_paste['errors'], empty_paste['rows']))
                self.assertEqual(0, self.keys('LCtrl+Z')['solved'])
                result = self.file_page(2)
                self.assertCountEqual(source['rows'], result['rows'])
                self.search(desktop, ticket)
                self.keys('LShift+Down', 'LCtrl+X')
                reapply = self.file_page(1, 'LCtrl+V')
                self.assertEqual(1, reapply['solved'])
                note = reapply['task'].rstrip('.').split()[-1]
                self.file_page(3)
                originals = self.search(desktop, note)
                self.keys('LCtrl+C')
                copied = self.file_page(1, 'LCtrl+V')
                self.assertEqual(2, copied['solved'])
                self.assertEqual([note], self.selected_files(copied))
                self.file_page(3)
                restored = self.keys('LCtrl+Z')
                self.assertEqual(1, restored['solved'])
                self.assertEqual(originals['rows'], restored['rows'])
                self.assertEqual([note], self.selected_files(restored))
                self.assertEqual(1, self.keys('LCtrl+Z')['solved'])
                self.assertEqual(files, [r[0] for r in self.file_page(1)['rows']])
                self.file_page(3, 'LCtrl+C')
                self.file_page(1, 'LCtrl+V')
                final = self.advance(600000)
                skills = {row['id']: row['solved'] for row in final['practice']['skills']}
                self.assertEqual((1, 1, 2), (skills['file-cut'], skills['file-copy'], final['solved']))

    def test_copy_can_be_undone_and_reapplied_before_renaming(self):
        start = self.start('ubuntu', 3, 14)
        ticket = re.search(r'№(\d+)', start['task'])[1]
        source = self.file_page(2)
        name = next(row[0] for row in source['rows'] if row[0].endswith(f'-{ticket}-v2.pdf'))
        self.search('ubuntu', name)
        self.keys('LCtrl+C')
        copied = self.file_page(1, 'LCtrl+V')
        self.assertEqual(1, copied['solved'])
        undone = self.keys('LCtrl+Z')
        self.assertEqual((0, []), (undone['solved'], undone['rows']))
        revisited = self.file_page(2)
        self.assertEqual(source['rows'], revisited['rows'])
        self.assertEqual([name], self.selected_files(revisited))
        self.keys('LCtrl+C')
        self.file_page(1, 'LCtrl+V')
        renamed = self.keys('F2', 'LCtrl+A', *labels('final-' + ticket), 'Enter')
        self.assertEqual((2, f'final-{ticket}.pdf'), (renamed['solved'], renamed['rows'][0][0]))
        self.assertEqual(source['rows'], self.file_page(2)['rows'])
        self.assertEqual(2, self.file_page(1, 'LCtrl+Z')['solved'])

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
                if resumed['active'] != 0:
                    resumed = self.keys(*assignments.workspace_page_keys(resumed, 0))
                mail = self.active(resumed)['id']
                attachment_window, = [window['id'] for window in resumed['scene']['windows']
                                      if any(tab['title'] == 'Вложения' for tab in window['tabs'])]
                self.switch_to_window(resumed, attachment_window)
                self.search('ubuntu', ticket, leave=False)
                first = self.keys('Down')
                self.assertEqual('results', first['field'])
                if approved: self.keys('Down')
                self.keys('LCtrl+C')
                back = self.keys('LAlt+Tab')
                self.assertEqual(mail, self.active(back)['id'])
                staged = self.keys('LCtrl+V')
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
                    self.file_page(2)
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
                    self.keys('LCtrl+C')
                    pasted = self.file_page(1, 'LCtrl+V')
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
                    source = self.file_page(2, 'End')
                    sizes = [int(row[2].split()[0]) for row in source['rows']]
                    smallest = 'маленький' in start['task']
                    target = min(sizes) if smallest else max(sizes)
                    index = sizes.index(target)
                    self.assertEqual(1, sizes.count(target))
                    positions['smallest' if smallest else 'largest'].add(index)
                    cut_or_copy = 'LCtrl+C' if start['task'].startswith('Скопируйте') else 'LCtrl+X'
                    if index != len(sizes) - 1:
                        self.keys(cut_or_copy)
                        bad = self.file_page(1, 'LCtrl+V')
                        self.assertEqual((0, 1, []), (bad['solved'], bad['errors'], bad['rows']))
                        self.file_page(2)
                    self.keys('Home', *(['Down'] * index), cut_or_copy)
                    correct = self.file_page(1, 'LCtrl+V')
                    self.assertEqual(1, correct['solved'])
                    self.assertEqual(target, int(correct['rows'][0][2].split()[0]))
            for group in positions.values():
                self.assertGreater(len(group), 2)


class FileOrderHints(FieldDesktopCase):
    start = FieldFileStateTests.start
    search = FieldFileStateTests.search
    until = FieldFileStateTests.until

    def source(self, desktop, number, seed, *, recall=True):
        start = self.start(desktop, number, seed, practice=recall, recall=recall)
        task = self.until(start, lambda state: "Поможет сортировка" in state["task"])
        title, = re.findall(r"из «([^»]+)»", task["task"])
        source, = [i for i, tab in enumerate(task["tabs"]) if tab["title"] == title]
        state = self.file_page(source+1)
        column = "size" if number == 8 else "modified"
        edge = min if any(word in task["task"] for word in ("самый маленький", "самый ранний")) else max
        criterion = (lambda row: int(row[2].split()[0])) if number == 8 else (lambda row: row[1])
        target = edge(state["rows"], key=criterion)
        return state, source, column, edge, criterion, target

    def open_sort_menu(self, desktop, state):
        if desktop == "windows":
            return self.keys("LAlt+V")
        return self.click(state, "explorer", "manager-menu", path="view", windowId=self.active(state)["id"])

    def submit(self, state):
        copy = "LCtrl+X" if state["task"].startswith("Переместите") else "LCtrl+C"
        self.keys(copy)
        return self.file_page(1, "LCtrl+V")

    def comparable(self, state):
        fields = ("rows", "cursor", "anchor", "input", "inputAnchor", "caret", "field", "clipboard", "solved", "errors")
        page = self.active(state)["fieldPage"]
        return {key: state[key] for key in fields} | {key: page[key] for key in ("sort", "descending", "selected")}

    def test_ubuntu_toolbar_reads_the_real_order_then_submits_without_a_pointer(self):
        for number, seed in ((8, 13), (8, 14), (9, 0), (9, 13)):
            with self.subTest(lesson=number, seed=seed):
                state, _, column, edge, criterion, target = self.source("ubuntu", number, seed)
                wrong = "End" if state["rows"][0] == target else "Home"
                state = self.keys(wrong, "F1")
                self.assertIn("F10, Esc", state["hint"])
                self.assertEqual("folder", self.active(self.keys("F10"))["fieldPage"]["fileMenu"]["kind"])
                for key, control in (("Esc", "location"), ("Tab", "search"), ("Tab", "layout"), ("Tab", "view"),
                                     ("LShift+Tab", "layout"), ("Tab", "view")):
                    moved = self.keys(key)
                    self.assertEqual(control, self.active(moved)["fieldPage"]["fileToolbar"])
                    self.assertEqual(self.comparable(state), self.comparable(moved))
                    self.assertTrue(moved["consumesEscape"])
                menu = self.active(self.keys("Space"))["fieldPage"]["fileMenu"]
                self.assertEqual(("view", "А-Я"), (menu["kind"], menu["rows"][menu["index"]]["label"]))
                down = 4 if column == "size" else 2 if edge is max else 3
                sorted_once = self.keys(*(["Down"] * down), "Enter")
                page = self.active(sorted_once)["fieldPage"]
                self.assertEqual((column, "view"), (page["sort"], page["fileToolbar"]))
                self.assertEqual(state["rows"][state["cursor"]], sorted_once["rows"][sorted_once["cursor"]])
                self.assertEqual(sorted(state["rows"], key=criterion, reverse=page["descending"]), sorted_once["rows"])
                back = self.keys("Tab")
                self.assertFalse(self.active(back)["fieldPage"].get("fileToolbar"))
                correct = "Home" if page["descending"] == (edge is max) else "End"
                self.assertTrue(back["hint"].startswith(correct + " —"), back["hint"])
                chosen = self.keys(correct)
                self.assertEqual(target, chosen["rows"][chosen["cursor"]])
                result = self.submit(chosen)
                self.assertEqual((state["solved"] + 1, 0), (result["solved"], result["errors"]))
                self.assertIn(target, result["rows"])

    def test_ubuntu_sort_preview_shows_each_key_and_keeps_the_real_toolbar(self):
        for number, seed in ((8, 13), (9, 0)):
            with self.subTest(lesson=number):
                state, _, column, _, _, target = self.source("ubuntu", number, seed)
                live = self.keys("F10", "Esc", "Tab")
                demo = self.engine.call("selection-demo", session=state["session"])
                steps = demo["steps"]
                keys = [step["keys"] for step in steps]
                index = keys.index("F10")
                self.assertEqual(["F10", "Esc", "Tab", "Tab", "Tab", "Space"], keys[index:index + 6])
                self.assertEqual(["location", "search", "layout", "view"], [
                    self.active(frame["state"])["fieldPage"]["fileToolbar"] for frame in steps[index + 1:index + 5]])
                applied = keys.index("Enter", index + 6)
                self.assertEqual("Tab", keys[applied + 1])
                self.assertEqual(column, self.active(steps[applied]["state"])["fieldPage"]["sort"])
                self.assertIn(target, steps[-1]["state"]["rows"])
                after = self.engine.call("selection-demo-end", session=state["session"])
                self.assertEqual("search", self.active(after)["fieldPage"]["fileToolbar"])
                self.assertEqual(self.comparable(live), self.comparable(after))

    def test_ubuntu_toolbar_escape_pointer_and_document_switch_return_ownership(self):
        self.start("ubuntu", 2)
        original = self.keys("LAlt+3", "Home", "LShift+Down", "LCtrl+C")
        for keys in (("F10", "Esc", "Tab", "Esc"), ("F10", "Esc", "Tab", "Tab", "Tab", "Space", "Esc", "Esc")):
            state = self.keys(*keys)
            self.assertEqual(self.comparable(original), self.comparable(state))
            self.assertFalse(self.active(state)["fieldPage"].get("fileToolbar"))
            self.assertFalse(state["paused"])
        state = self.keys("F10", "Esc", "Tab", "LAlt+2")
        self.assertFalse(self.active(state)["fieldPage"].get("fileToolbar"))
        self.assertNotEqual(original["active"], state["active"])
        state = self.keys("F10", "Esc", "Tab", "Tab", "Tab")
        state = self.click(state, "explorer", "manager-sort", path="size", windowId=self.active(state)["id"])
        self.assertFalse(self.active(state)["fieldPage"].get("fileToolbar"))
        self.assertEqual("size", self.active(state)["fieldPage"]["sort"])
        self.assertEqual(original["clipboard"], state["clipboard"])

    def test_file_f1_uses_available_sort_and_the_right_end_in_both_directions(self):
        for desktop in ("ubuntu", "windows"):
            for number, seed in ((8, 13), (8, 14), (9, 0), (9, 13)):
                with self.subTest(desktop=desktop, lesson=number, seed=seed):
                    state, _, column, edge, criterion, target = self.source(desktop, number, seed)
                    wrong = "End" if state["rows"][0] == target else "Home"
                    state = self.keys(wrong, "F1")
                    self.assertNotEqual(target, state["rows"][state["cursor"]])
                    self.assertTrue(state["hint"].startswith("Alt+V" if desktop == "windows" else "Параметры вида"))
                    if desktop == "ubuntu":
                        self.assertIn("F10, Esc, Tab три раза, Пробел", state["hint"])
                    expected_option = re.search(r"выберите «([^»]+)»", state["hint"])[1]
                    menu = self.open_sort_menu(desktop, state)
                    self.assertIn(expected_option, menu["hint"])
                    menu_page = self.active(menu)["fieldPage"]["fileMenu"]
                    options = menu_page["rows"]
                    choice, = [i for i, row in enumerate(options) if row["label"] == expected_option and row["enabled"]]
                    index = menu_page["index"]
                    sorted_once = self.keys(*(["Down"] * (choice - index)), "Enter")
                    self.assertEqual(column, self.active(sorted_once)["fieldPage"]["sort"])
                    for state in (sorted_once, self.click(sorted_once, "explorer", "manager-sort", path=column,
                                                           windowId=self.active(sorted_once)["id"])):
                        page = self.active(state)["fieldPage"]
                        reverse = page["descending"]
                        correct_edge = "Home" if reverse == (edge is max) else "End"
                        self.assertEqual(sorted(state["rows"], key=criterion, reverse=reverse), state["rows"])
                        self.assertTrue(state["hint"].startswith(correct_edge + " —"), state["hint"])
                        self.assertEqual(target, state["rows"][0 if correct_edge == "Home" else -1])
                    chosen = self.keys(correct_edge)
                    self.assertEqual(target, chosen["rows"][chosen["cursor"]])
                    result = self.submit(chosen)
                    self.assertEqual((chosen["solved"] + 1, 0), (result["solved"], result["errors"]))
                    self.assertIn(target, result["rows"])

    def test_f7_sorts_a_shadow_and_preserves_a_sorted_live_view_and_next_step(self):
        for desktop in ("ubuntu", "windows"):
            for number, seed in ((8, 13), (8, 14), (9, 0), (9, 13)):
                with self.subTest(desktop=desktop, lesson=number, seed=seed):
                    state, _, column, _, criterion, target = self.source(desktop, number, seed)
                    for changed in (False, True, True):
                        if changed:
                            state = self.click(state, "explorer", "manager-sort", path=column, windowId=self.active(state)["id"])
                        before = self.comparable(state)
                        demo = self.engine.call("selection-demo", session=state["session"])
                        frames = demo["steps"]
                        sort_views = [step["state"] for step in frames
                                      if "sort" in self.active(step["state"])["fieldPage"]
                                      and self.active(step["state"])["fieldPage"]["sort"] == column]
                        self.assertTrue(sort_views)
                        self.assertEqual((state["solved"] + 1, 0), tuple(frames[-1]["state"][key] for key in ("solved", "errors")))
                        self.assertIn(target, frames[-1]["state"]["rows"])
                        for step in sort_views:
                            reverse = self.active(step)["fieldPage"]["descending"]
                            self.assertEqual(sorted(step["rows"], key=criterion, reverse=reverse), step["rows"])
                        state = self.engine.call("selection-demo-end", session=state["session"])
                        self.assertEqual(before, self.comparable(state))
                    index = state["rows"].index(target)
                    chosen = self.keys("Home", *(["Down"] * index))
                    result = self.submit(chosen)
                    self.assertEqual(chosen["solved"] + 1, result["solved"])
                    self.assertNotIn("Поможет сортировка", result["task"])

    def test_wrong_file_is_rejected_but_manual_choice_and_file_search_remain_possible(self):
        for desktop in ("ubuntu", "windows"):
            for number, seed in ((8, 13), (9, 0)):
                with self.subTest(desktop=desktop, lesson=number):
                    state, source, column, _, _, target = self.source(desktop, number, seed)
                    wrong = "End" if state["rows"][0] == target else "Home"
                    non_target = self.keys(wrong)
                    old_source = non_target["rows"]
                    failed = self.submit(non_target)
                    self.assertEqual((state["solved"], 1, True), (failed["solved"], failed["errors"], failed["failed"]))
                    self.assertIn("Сравните " + ("размеры" if column == "size" else "даты"), failed["feedback"])
                    returned = self.file_page(source + 1)
                    self.assertEqual(old_source, returned["rows"])
                    self.search(desktop, target[0], leave=False)
                    found = self.keys("F1")
                    self.assertTrue(found["hint"].startswith("Esc —"))
                    chosen = self.keys("Esc")
                    self.assertEqual(target, chosen["rows"][chosen["cursor"]])
                    self.assertEqual("name", self.active(chosen)["fieldPage"]["sort"])
                    result = self.submit(chosen)
                    self.assertEqual((state["solved"] + 1, 1), (result["solved"], result["errors"]))
                    self.assertIn(target, result["rows"])
