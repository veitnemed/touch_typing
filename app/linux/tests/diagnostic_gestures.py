"""One visible-prompt route through the diagnostics workshop."""
import re


def diagnostic_target(state):
    return re.search(r'«([^«»]+\.json)»', state['task'])[1]


def correction(task):
    if task.startswith('Замените ) на ]'):
        return ']'
    return { 'Вставьте запятую': ',', 'Вставьте двоеточие': 'LShift+;' }.get(task.partition(' перед ')[0])


def diagnostic_gestures(state, *, prefer_panel=False):
    task = state['task']
    filename = diagnostic_target(state)
    panel = state['problems']
    doc = state['files'][state['active']]
    sign = correction(task)
    if sign:
        if doc['name'] != filename or panel['focus'] == 'problems':
            yield from panel_route(panel, filename)
            if task.startswith('Вставьте'):
                yield 'Left'
        elif task.startswith('Вставьте'):
            if doc['caret'] != doc['anchor']:
                yield 'Left'
            elif doc['caret'] != doc['focusStart']:
                yield 'LCtrl+Home'
                yield 'F8'
        elif doc['anchor'] == doc['caret']:
            yield 'LShift+Right' if doc['caret'] == doc['focusStart'] else 'LShift+Left'
        yield sign
    elif prefer_panel or task.startswith('В панели') or panel['focus'] == 'problems':
        yield from panel_route(panel, filename)
    else:
        # A single remaining diagnostic is unambiguous. From its own file the
        # nearest marker follows the current caret, or is reached backwards.
        problem = next((row for row in panel['rows'] if row['kind'] == 'problem' and row['file'] == filename), None)
        if panel['errors'] == 1:
            yield 'F8'
        elif doc['name'] == filename and problem:
            offset = sum(len(row) for row in doc['text'].splitlines(keepends=True)[:problem['line'] - 1]) + problem['column'] - 1
            if doc['caret'] == offset:
                yield from panel_route(panel, filename)
            else:
                yield 'F8' if doc['caret'] < offset else 'LShift+F8'
        else:
            yield from panel_route(panel, filename)


def panel_route(panel, filename):
    rows = panel['rows']
    first = next((i for i, row in enumerate(rows) if row['id'] == panel['selected']), 0)
    group = next(i for i, row in enumerate(rows) if row['kind'] == 'file' and row['file'] == filename)
    if panel['focus'] != 'problems':
        yield 'LCtrl+LShift+M'
    if rows[group]['expanded']:
        yield from moves(group + 1 - first)
    else:
        yield from moves(group - first)
        yield 'Right'
        yield 'Down'
    yield 'Enter'


def moves(distance):
    for _ in range(abs(distance)):
        yield 'Down' if distance > 0 else 'Up'
