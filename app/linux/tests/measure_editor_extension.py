"""Trial of a seventh workshop and a new operation on a temporary profile.

Use the same environment as measure_chapter_extension.py. A second engine
has just one more card built on an existing interaction. The distributed
engine must still see the original results after a round trip.
"""
from pathlib import Path
import json
import os
import tempfile
from time import monotonic
from unittest.mock import patch

from disposable_engine import build_copy, replace
from test_editor_workshop import marked_document, navigate_mark
from test_live_skill_evidence import SkillEvidence

EXTRA = "editor-extra"
ABILITY = "Смена активного примера"


def append_trainer(folder):
    # Insert inside the registered Live workshop array, before the independent navigation lesson.
    end = "    ];\n\n    private static readonly EditorLesson NavigationLesson"
    extra = '''        Workshop("editor-extra", "Два блока", "Смените активный блок.", "Ctrl+L · Ctrl+/",
            "Готово", "Оба блока изменены",
            new(EditorExercise.Comments, "Проверка пробного блока", LiveSkillMap.Select,
                new("change-example", "Смена активного примера"))),
'''
    replace(folder / "EditorLessons.cs", end, extra + end)
    install_badge(folder)


def install_badge(folder):
    badges = folder / "live-badges.json"
    icons = json.loads(badges.read_text())
    assert EXTRA not in icons
    icons[EXTRA] = icons["comments"]
    badges.write_text(json.dumps(icons, ensure_ascii=False))


def lessons(case):
    menu = case.engine.call("lab-catalog", desktopProfile="ubuntu", skillsFor="code", menuOnly=True)
    return menu["selection"]["lessons"], menu["practiceSkills"]


def solve(case, lesson, *, practice=False):
    state = case.engine.call("selection-start", desktopProfile="ubuntu", id=lesson, seed=317,
                             verifyClock=True, practiceSeconds=600 if practice else 0)
    assert state["lessonId"] == lesson and not state["solved"]
    hands = 0
    for step in range(4 if practice else 20):
        if state["task"].startswith("Выделите"):
            combos = list(navigate_mark(state))
            _, active = marked_document(state)
            region = active["text"][active["focusStart"]:active["focusEnd"]]
            combos.extend(["LCtrl+L"] * len(region.splitlines()))
        else:
            combos = ["LCtrl+/"]
        for combo in combos:
            case.advance(200)
            state = case.tap(*combo.split("+"))
            hands += 1
        assert state["solved"] == step + 1 and not state["errors"], (lesson, step, state["task"])
    if practice:
        skills = case.skills()
        assert skills["select"]["solved"] == 2 and skills["change-example"]["solved"] == 2
        assert skills["change-example"]["title"] == ABILITY
    else:
        assert state["finished"] and state["report"]["saved"] and len(state["report"]["projects"]) == 5
    case.engine.call("selection-leave")
    return hands


def trial(case, path):
    case.setUp()
    steps = solve(case, "comments")
    original, skills = lessons(case)
    assert len(original) == 6 and original[3]["best"] and EXTRA not in skills
    case.engine.close()
    with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(path)):
        case.engine = case.open()
        current, expanded = lessons(case)
        assert current[:-1] == original and all(expanded[k] == v for k, v in skills.items())
        assert current[-1]["id"] == EXTRA and not current[-1]["best"]
        hits = [name for name, terms in expanded.items() if ABILITY in terms]
        assert hits == [EXTRA]
        steps += solve(case, EXTRA)
        steps += solve(case, EXTRA, practice=True)
        case.engine.close()
        case.engine = case.open()
        extended, _ = lessons(case)
        assert extended[:-1] == original and extended[-1]["best"]
        assert "ubuntu/change-example" in case.rows()
        case.engine.close()
    case.engine = case.open()
    assert lessons(case) == (original, skills)
    case.engine.call("settings", keys=False)
    case.engine.close()
    with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(path)):
        case.engine = case.open()
        assert lessons(case)[0] == extended
        assert "ubuntu/change-example" in case.rows()
    print(f"PASS original={len(original)} extended={len(extended)} solved=44 chords={steps}"
          " best=2 skills=2 after_rollback=preserved")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as directory:
        started = monotonic()
        program = build_copy(Path(directory), append_trainer)
        print(f"Disposable engine build_s={monotonic()-started:.3f}")
        case = SkillEvidence()
        try:
            trial(case, program)
        finally:
            case.doCleanups()
