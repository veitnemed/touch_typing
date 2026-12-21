"""Contract, real WASI exercises and isolated-progress tests for the course."""
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from course_data import CourseProgress, grade_answer, load_course, module_lessons, text_answer, validate_lesson
from course_runner import RUNTIME, run_code, runtime_ready

SOLUTIONS = {
    'intro_capture_fix': '''
from dataclasses import dataclass

@dataclass
class Sampling:
    N: int
    fs: int = 4

    def recorded_span(self):
        return (self.N - 1) / self.fs
''',
    'intro_capture_choose': '''
from dataclasses import dataclass

@dataclass
class AnglePlan:
    label: str
    n_nodes: int

    def nodes_count(self):
        return self.n_nodes


def first_plan(plans, min_nodes):
    for plan in plans:
        if plan.nodes_count() >= min_nodes:
            return plan
    return None
''',
    "labels": '''
from dataclasses import dataclass, field
@dataclass
class RunNotes:
    labels: list[str] = field(default_factory=list)
    def add_label(self, label):
        if label:
            self.labels.append(label)
''',
    "immutable_tags": '''
from dataclasses import dataclass, replace
@dataclass(frozen=True)
class Trial:
    seed: int
    labels: tuple[str, ...] = ()
def with_label(trial, label):
    return replace(trial, labels=trial.labels + (label,))
''',
    "sampling_validate": '''
from dataclasses import dataclass, replace
from math import isfinite
@dataclass(frozen=True)
class Sampling:
    fs: float
    n: int
    def __post_init__(self):
        if type(self.fs) not in (int, float) or not isfinite(self.fs) or self.fs <= 0:
            raise ValueError("fs")
        if type(self.n) is not int or self.n < 2:
            raise ValueError("n")
    @property
    def dt(self):
        return 1 / self.fs
    @property
    def duration(self):
        return (self.n - 1) / self.fs
    @property
    def times(self):
        return tuple(i / self.fs for i in range(self.n))
def swap_rate(cfg, fs):
    return replace(cfg, fs=fs)
''',
    "angle_grid": '''
from dataclasses import dataclass
from math import tau, isfinite
@dataclass(frozen=True)
class AngleGrid:
    dphi: float
    def __post_init__(self):
        if type(self.dphi) not in (int, float) or not isfinite(self.dphi) or not 0 < self.dphi <= tau:
            raise ValueError("dphi")
        if self.dphi < tau / 4097 or int(tau / self.dphi) > 4096:
            raise ValueError("too many angles")
    @property
    def angles(self):
        m = int(tau / self.dphi)
        return tuple(i * tau / m for i in range(m))
''',
    "legacy_bridge": '''
from dataclasses import dataclass
@dataclass(frozen=True)
class Settings:
    fs: float
    n: int
    seed: int = 7
def from_legacy(raw):
    if set(raw) - {"fs", "N", "main_seed"} or not {"fs", "N"} <= set(raw):
        raise ValueError("keys")
    return Settings(raw["fs"], raw["N"], raw.get("main_seed", 7))
def to_legacy(cfg):
    return dict(fs=cfg.fs, N=cfg.n, main_seed=cfg.seed)
''',
    "runtime_capstone": '''
from dataclasses import dataclass, replace
from math import isfinite
from random import Random
@dataclass(frozen=True)
class Settings:
    fs: float
    n: int
    seed: int = 7
    def __post_init__(self):
        if type(self.fs) not in (int, float) or not isfinite(self.fs) or self.fs <= 0:
            raise ValueError("fs")
        if type(self.n) is not int or self.n < 2:
            raise ValueError("n")
def from_legacy(raw):
    if set(raw) - {"fs", "N", "main_seed"} or not {"fs", "N"} <= set(raw):
        raise ValueError("keys")
    return Settings(raw["fs"], raw["N"], raw.get("main_seed", 7))
class RunState:
    def __init__(self, settings):
        self.settings = settings
        self.reset()
    def sample(self):
        return [(i / self.settings.fs, self.generator.random()) for i in range(self.settings.n)]
    def change_rate(self, fs):
        self.settings = replace(self.settings, fs=fs)
    def reset(self):
        self.generator = Random(self.settings.seed)
''',
}
MISCONCEPTIONS = {
    "intro_capture_fix": ("/ self.fs", "/ 4"),
    "intro_capture_choose": ("for plan in plans:", "for plan in sorted(plans, key=lambda x: x.nodes_count()):"),
    "labels": ("if label:", "if True:"),
    "immutable_tags": ("(label,)", "('wrong',)"),
    "sampling_validate": ("(self.n - 1)", "self.n"),
    "angle_grid": ("i * tau / m", "i * self.dphi"),
    "legacy_bridge": ("raw.get(\"main_seed\", 7)", "raw.get(\"main_seed\", 9)"),
    "runtime_capstone": ("self.settings = replace(self.settings, fs=fs)", "self.settings = replace(self.settings, fs=fs)\n        self.reset()"),
}

REVIEWED_PATH = Path(__file__).with_name("fixtures") / "dataclasses_course_qa.json"
REVIEWED = json.loads(REVIEWED_PATH.read_text(encoding="utf-8")) if REVIEWED_PATH.is_file() else {}
SOLUTIONS.update({key: lesson["reference"] for key, lesson in REVIEWED.items()})


def all_steps():
    return [step for module in load_course()["modules"] for lesson in module_lessons(module) for step in lesson["steps"]]


class CourseDataTest(unittest.TestCase):
    def test_curriculum_and_every_objective_type(self):
        course = load_course()
        steps = all_steps()
        lessons = [lesson for module in course["modules"] for lesson in module_lessons(module)]
        self.assertEqual(len(lessons[0]["steps"]), 28)
        if REVIEWED:
            self.assertEqual(len(course["modules"]), 5)
            self.assertEqual(len(lessons), 10)
            self.assertEqual(set(REVIEWED), {step["id"] for step in steps if step["kind"] == "code"})
            self.assertNotIn("review_note", course)
        else:
            self.assertEqual(len(lessons), 4)
            self.assertEqual(len(steps), 36)
        self.assertGreaterEqual(sum(lesson["minutes"] for lesson in lessons), 180)
        for step in steps:
            with self.subTest(step=step["id"]):
                self.assertFalse({"reference", "misconceptions", "review"} & step.keys())
                kind = step["kind"]
                if kind in {"single", "multiple"}:
                    self.assertTrue(grade_answer(step, step["correct"]))
                    self.assertFalse(grade_answer(step, []))
                elif kind == "match":
                    expected = [choice[1] for choice in step["pairs"]]
                    self.assertTrue(grade_answer(step, expected))
                    self.assertFalse(grade_answer(step, expected[::-1]))
                elif kind == "output":
                    self.assertTrue(grade_answer(step, step["expected"] + "\n"))
                    self.assertFalse(grade_answer(step, "wrong"))
                elif kind == "code":
                    self.assertIn(step["id"], SOLUTIONS)
                    self.assertGreaterEqual(len(step["checks"]), 3)

    def test_configuration_first_order_still_preserves_original_assessments(self):
        intro = module_lessons(load_course()["modules"][0])[0]["steps"]
        ids = [row["id"] for row in intro]
        self.assertEqual(ids[:8], [
            "config_first_start", "config_first_same_output", "config_first_source",
            "config_first_limits", "config_first_functions", "config_first_edition",
            "config_first_plain", "config_first_decision",
        ])
        self.assertEqual(ids[9:11], ["config_first_pair", "config_first_generated"])
        self.assertEqual(ids[20:21] + ids[24:27], [
            "config_first_book", "config_first_dictionary", "intro_capture_fix", "intro_capture_choose",
        ])
        self.assertNotIn("fs", json.dumps(intro[:21], ensure_ascii=False))
        self.assertGreater(ids.index("intro_two_runs"), ids.index("config_first_plain"))
        self.assertLess(ids.index("intro_self"), ids.index("intro_capture_fix"))
        self.assertTrue({"intro_q_self", "intro_capture_choose"} <= set(ids))

    def test_reader_blocks_validate_without_changing_the_lesson_identity(self):
        rich = [
            {"type": "h", "text": "Короткое объяснение"},
            {"type": "p", "text": "Разделяем **данные** и `round_index`."},
            {"type": "ul", "items": ["Передайте `count`.", "Оставьте исходник."]},
            {"type": "ol", "items": ["Настройте.", "Сравните."]},
            {"type": "note", "text": "Метод не меняет класс.", "label": "Проверьте", "tone": "tip"},
            {"type": "table", "caption": "Два варианта", "headers": ["Запись", "Результат"],
             "rows": [["`cfg.count`", "Явное поле"], ["`cfg['count']`", "Ключ словаря"]]},
            {"type": "code", "text": "print(2)"},
            {"type": "output", "text": "2"},
            {"type": "reveal", "text": "Контрольный результат: 2", "label": "Разбор"},
        ]
        lesson = {"id": "existing-lesson", "title": "Сравнение", "minutes": 5,
                  "steps": [{"id": "existing-step", "kind": "theory", "title": "Разбор", "blocks": rich}]}
        self.assertIs(validate_lesson(lesson), lesson)
        for block in (None, {}, {"type": "ol", "items": [""]}, {"type": "ul", "items": "одна строка"},
                      {"type": "note", "text": "Заметка", "tone": []},
                      {"type": "table", "headers": ["A", "B"], "rows": [["A"]]},
                      {"type": "table", "headers": ["A"], "rows": [["B"]]},
                      {"type": "table", "headers": ["A", "B"], "rows": [["A", "B"]], "caption": 1}):
            with self.subTest(block=block):
                malformed = dict(lesson, steps=[dict(lesson["steps"][0], blocks=[block])])
                with self.assertRaisesRegex(ValueError, "existing-step"):
                    validate_lesson(malformed)

    def test_progress_does_not_touch_typing_and_survives_reload(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp)
            (path / "progress.xml").write_text("<original/>")
            progress = CourseProgress(path / "dataclasses-course-v1.json")
            progress.current = "sampling_decl"
            progress.passed.update(["why", "typo"])
            progress.drafts["sampling_decl"] = "print('тест')"
            self.assertTrue(progress.save())
            reload = CourseProgress(progress.path)
            self.assertEqual(reload.current, progress.current)
            self.assertEqual(reload.passed, progress.passed)
            self.assertEqual(reload.drafts, progress.drafts)
            self.assertEqual((path / "progress.xml").read_text(), "<original/>")

    def test_missing_runtime_fails_closed(self):
        with tempfile.TemporaryDirectory() as temp:
            self.assertEqual(run_code("print(1)", runtime=temp)["status"], "unavailable")

    def test_avp_course_preserves_profiles_of_both_previews(self):
        with tempfile.TemporaryDirectory() as temp, patch.dict(os.environ, {"NABIRASHKA_DEV_PROFILE": temp}):
            path = Path(temp) / "TouchTypingStudio"
            path.mkdir()
            legacy_text = '{"schema":1,"current":"why","passed":["why"],"drafts":{"sampling_decl":"old draft"}}'
            legacy = [path / f for f in ("dataclasses-course-v1.json", "dataclasses-course-preview2.json")]
            for record in legacy:
                record.write_text(legacy_text, encoding="utf-8")
            newer = CourseProgress()
            self.assertNotIn(newer.path, legacy)
            self.assertEqual(newer.current, "")
            self.assertFalse(newer.passed)
            self.assertFalse(newer.drafts)
            newer.current = "new_intro"
            self.assertTrue(newer.save())
            self.assertEqual(CourseProgress().current, "new_intro")
            self.assertTrue(all(record.read_text(encoding="utf-8") == legacy_text for record in legacy))


RUNTIME_DIR = Path(os.environ.get("NABIRASHKA_TEST_COURSE_RUNTIME", RUNTIME))


@unittest.skipUnless(runtime_ready(RUNTIME_DIR), "Prepare the pinned course runtime first")
class RuntimeCourseTest(unittest.TestCase):
    def test_real_python_and_failure_modes(self):
        action = lambda src: run_code(src, runtime=RUNTIME_DIR)
        self.assertEqual(action("print(6 * 7)"), {"status": "ran", "output": "42\n"})
        # The guest receives no host file or environment capabilities;
        # use an ordinary, non-sensitive system marker, never read host secrets.
        result = action("from pathlib import Path\nimport os\nprint(Path('/etc/os-release').exists(), dict(os.environ))")
        self.assertEqual(result, {"status": "ran", "output": "False {}\n"})
        self.assertEqual(action("print(")["status"], "error")
        self.assertEqual(action("while True: pass")["status"], "timeout")
        self.assertEqual(action("print('x' * 16000)")["status"], "output_limit")

    def test_all_lesson_examples_are_real_python(self):
        examples, practice_samples = 0, 0
        for module in load_course()["modules"]:
            for lesson in module_lessons(module):
                witnessed = 0
                for step in lesson["steps"]:
                    if step["kind"] == "theory":
                        blocks = step["blocks"]
                        for pos, (program, output) in enumerate(zip(blocks, blocks[1:])):
                            if (program["type"], output["type"]) != ("code", "output"):
                                continue
                            with self.subTest(step=step["id"], program=program["text"][:40]):
                                source = program["text"]
                                if step["id"] == "piling52_legacy_baseline" and source.startswith("raw ="):
                                    definitions = blocks[pos - 1]
                                    self.assertEqual(definitions["fold"], "Исходный расчёт")
                                    self.assertIn("def legacy_compare", definitions["text"])
                                    self.assertNotIn("raw =", definitions["text"])
                                    source = definitions["text"] + "\n\n" + source
                                observed = run_code(source, runtime=RUNTIME_DIR)
                                self.assertEqual(observed["status"], "ran", observed)
                                self.assertEqual(text_answer(observed["output"]), text_answer(output["text"]))
                            witnessed += 1
                            examples += 1
                    elif step["kind"] == "code" and "sample_output" in step:
                        with self.subTest(step=step["id"]):
                            source = SOLUTIONS[step["id"]] + "\n" + step["sample"]
                            observed = run_code(source, runtime=RUNTIME_DIR)
                            self.assertEqual(observed["status"], "ran", observed)
                            self.assertEqual(text_answer(observed["output"]), text_answer(step["sample_output"]))
                        practice_samples += 1
                self.assertGreater(witnessed, 0, f"Нет исполняемого примера с выводом в {lesson['id']}")
        print(f"Verified Python examples: {examples} theory examples and {practice_samples} practice samples.", flush=True)

    def test_configuration_prediction_has_the_documented_output(self):
        step = next(s for s in all_steps() if s["id"] == "config_first_same_output")
        observed = run_code(step["snippet"], runtime=RUNTIME_DIR)
        self.assertEqual(observed["status"], "ran", observed)
        self.assertEqual(text_answer(observed["output"]), step["expected"])

    @unittest.skipUnless(REVIEWED, "requires the complete curriculum")
    def test_legacy_to_export_read_prepare_has_one_schema(self):
        source = "\n\n".join(SOLUTIONS[k] for k in (
            "piling51_read_inputs", "piling51_export_inputs", "piling52_prepare_axes",
        ))
        source += '''
def round_trip(source):
    before = dict(source) if isinstance(source, dict) else dict(vars(source))
    first = read_inputs(source)
    prepared = prepare(first)
    from random import Random
    generator = Random(first.main_seed)
    state = generator.getstate()
    row = export_inputs(Snapshot(first, prepared.time_vector, generator))
    second = read_inputs(row)
    assert first == second
    assert prepare(second) == prepared
    assert before == (source if isinstance(source, dict) else vars(source))
    assert generator.getstate() == state
    return [sorted(row), second.main_seed, second.dphi, len(prepared.time_vector), len(prepared.source_vector)]
'''
        keys = ["N", "dphi", "fs", "main_seed"]
        checks = [
            {"label": "Явный нулевой seed и дробный dphi переживают round-trip",
             "expression": "round_trip({'N':3, 'fs':4, 'dphi':0.125, 'main_seed':0})", "expected": [keys, 0, 0.125, 3, 50]},
            {"label": "Граничная сетка и default одинаковы для старого носителя",
             "expression": "round_trip(SimpleNamespace(N=1, fs=8, dphi=tau))", "expected": [keys, 42, 6.283185307179586, 1, 1]},
            {"label": "Неполный вход и полный отчёт не смешиваются",
             "expression": "[lesson_expect_error('KeyError', lambda: read_inputs({'N':3, 'fs':4})), lesson_expect_error('ValueError', lambda: read_inputs({'time_vector': (), 'source_vector': (), 'array': {}, 'single': {}}))]",
             "expected": [True, True]},
        ]
        result = run_code(source, checks, runtime=RUNTIME_DIR)
        self.assertEqual(result["status"], "accepted", result)

    def test_intro_explains_different_failure_modes(self):
        steps = {step["id"]: step for step in all_steps()}
        span = steps["intro_capture_fix"]
        plan = steps["intro_capture_choose"]
        cases = (
            (span, span["starter"], "error", "TypeError"),
            (span, SOLUTIONS[span["id"]].replace("self.N - 1", "self.N"), "failed", "два промежутка"),
            (plan, SOLUTIONS[plan["id"]].replace("plan.nodes_count() >=", "plan.n_nodes >="), "error", "AttributeError"),
        )
        for step, source, status, marker in cases:
            with self.subTest(step=step["id"], marker=marker):
                result = run_code(source, step["checks"], runtime=RUNTIME_DIR)
                self.assertEqual(result["status"], status, result)
                self.assertIn(marker, result["detail"])

    def test_reference_and_misconception_for_each_programming_step(self):
        for step in all_steps():
            if step["kind"] != "code":
                continue
            with self.subTest(step=step["id"]):
                key = step["id"]
                source = SOLUTIONS[key]
                correct = run_code(source, step["checks"], runtime=RUNTIME_DIR)
                self.assertEqual(correct["status"], "accepted", correct)
                if key in REVIEWED:
                    examples = REVIEWED[key]["misconceptions"]
                    self.assertTrue(examples, f"Нет ошибочного подхода для {key}")
                    wrong = run_code(examples[0]["source"], step["checks"], runtime=RUNTIME_DIR)
                    self.assertIn(wrong["status"], {"failed", "error"}, wrong)
                    marker = examples[0].get("detail", examples[0].get("failed_check", ""))
                    self.assertIn(marker, wrong["detail"])
                else:
                    old, new = MISCONCEPTIONS[key]
                    self.assertIn(old, source)
                    wrong = run_code(source.replace(old, new), step["checks"], runtime=RUNTIME_DIR)
                    self.assertEqual(wrong["status"], "failed", wrong)


if __name__ == "__main__":
    unittest.main(verbosity=2)
