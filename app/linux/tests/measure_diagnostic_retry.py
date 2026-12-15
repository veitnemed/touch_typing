"""Compare the same keyboard path with and without a real wrong character."""
import csv
import sys
from diagnostic_gestures import correction, diagnostic_gestures, diagnostic_target
from test_diagnostic_panel import DiagnosticPanelTests


def attempt(seed, signal=False):
    case = DiagnosticPanelTests()
    case.setUp()
    try:
        first = case.start(seed=seed, duration=600)
        case.send('F8')
        if signal:
            refused = case.send('LShift+;')
            assert refused['errors'] == 1 and refused['solved'] == 1
        case.engine.call('selection-leave')
        case.engine = case.open()
        state = case.start(seed=seed, duration=600)
        assert state['scriptTitle'] == first['scriptTitle']
        titles, fixes = [], []
        for step in range(40):
            if step % 4 == 0: titles.append(state['scriptTitle'])
            if step % 2: fixes.append(correction(state['task']))
            state = case.send(*diagnostic_gestures(state))
            assert state['practice']['solved'] == step + 1 and state['practice']['errors'] == 0
        assert len(set(titles)) == 10 and fixes[:2] == [',', ',']
        return titles, fixes
    finally:
        case.doCleanups()


if __name__ == '__main__':
    writer = csv.writer(sys.stdout, lineterminator='\n')
    writer.writerow(['version','seed','ordinary_step','after_error_step','ordinary_project','next_project','distinct_projects'])
    for seed in (13, 417, 1176, 2026, *range(1,13)):
        clean, marks = attempt(seed)
        after, review = attempt(seed, True)
        assert sorted(clean) == sorted(after) and after[0] == clean[0]
        writer.writerow([sys.argv[1], seed, 2*marks.index(',',2)+2, 2*review.index(',',2)+2, clean[1], after[1], len(set(after))])
        sys.stdout.flush()
