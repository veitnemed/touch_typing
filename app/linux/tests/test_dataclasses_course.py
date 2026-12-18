"""Contract, real WASI exercises and isolated-progress tests for the course."""
import os
from pathlib import Path
import tempfile
import unittest

from course_data import CourseProgress, grade_answer, load_course
from course_runner import RUNTIME, run_code, runtime_ready

SOLUTIONS = {
    "read_frequency": '''
def read_frequency(cfg):
    return cfg["fs"] if isinstance(cfg, dict) else cfg.fs
''',
    "sampling_decl": '''
from dataclasses import dataclass
@dataclass
class Sampling:
    fs: float
    n: int
    seed: int = 7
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
    "read_frequency": ("return cfg", "return 4 # cfg"),
    "sampling_decl": ("seed: int = 7", "seed: int = 8"),
    "labels": ("if label:", "if True:"),
    "immutable_tags": ("(label,)", "('wrong',)"),
    "sampling_validate": ("(self.n - 1)", "self.n"),
    "angle_grid": ("i * tau / m", "i * self.dphi"),
    "legacy_bridge": ("raw.get(\"main_seed\", 7)", "raw.get(\"main_seed\", 9)"),
    "runtime_capstone": ("self.settings = replace(self.settings, fs=fs)", "self.settings = replace(self.settings, fs=fs)\n        self.reset()"),
}


def all_steps():
    return [step for module in load_course()["modules"] for step in module["steps"]]


class CourseDataTest(unittest.TestCase):
    def test_curriculum_and_every_objective_type(self):
        course = load_course()
        steps = all_steps()
        self.assertEqual(len(course["modules"]), 4)
        self.assertEqual(len(steps), 32)
        self.assertEqual(sum(m["minutes"] for m in course["modules"]), 194)
        for step in steps:
            with self.subTest(step=step["id"]):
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

    def test_reference_and_misconception_for_each_programming_step(self):
        for step in all_steps():
            if step["kind"] != "code":
                continue
            with self.subTest(step=step["id"]):
                key = step["id"]
                source = SOLUTIONS[key]
                correct = run_code(source, step["checks"], runtime=RUNTIME_DIR)
                self.assertEqual(correct["status"], "accepted", correct)
                old, new = MISCONCEPTIONS[key]
                self.assertIn(old, source)
                wrong = run_code(source.replace(old, new), step["checks"], runtime=RUNTIME_DIR)
                self.assertEqual(wrong["status"], "failed", wrong)


if __name__ == "__main__":
    unittest.main(verbosity=2)
