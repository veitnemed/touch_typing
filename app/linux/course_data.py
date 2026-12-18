"""State and assessment for the experimental dataclasses course."""
import json
import os
from pathlib import Path
from tempfile import NamedTemporaryFile

MAX_CODE = 16_384
KINDS = {"theory", "single", "multiple", "match", "output", "code"}
BLOCKS = {"h", "p", "note", "code", "output", "reveal", "ul", "ol", "table"}
NOTE_TONES = ("note", "tip", "warning")
DATA_PATH = Path(__file__).with_name("dataclasses_course.json")


def module_lessons(module):
    # Preview 1 used one lesson per module. Keep that content readable while
    # packing the revised lessons in their actual module groups.
    return module.get("lessons", [module])


def valid_block(block):
    if not isinstance(block, dict):
        return False

    def text(value):
        return isinstance(value, str) and bool(value.strip())

    def strings(values):
        return isinstance(values, list) and bool(values) and all(text(value) for value in values)

    kind = block.get("type")
    if not isinstance(kind, str) or kind not in BLOCKS:
        return False
    if kind in {"ul", "ol"}:
        return strings(block.get("items"))
    if kind == "table":
        headers, rows = block.get("headers"), block.get("rows")
        return (strings(headers) and 2 <= len(headers) <= 4 and isinstance(rows, list) and bool(rows)
                and all(strings(row) and len(row) == len(headers) for row in rows)
                and ("caption" not in block or text(block["caption"])))
    if not text(block.get("text")):
        return False
    if kind in {"note", "reveal"} and "label" in block and not text(block["label"]):
        return False
    return kind != "note" or block.get("tone", "note") in NOTE_TONES


def validate_lesson(lesson, used=None):
    used = set() if used is None else used
    if not isinstance(lesson.get("id"), str) or not lesson["id"] or not lesson.get("title"):
        raise ValueError("Урок без идентификатора или названия.")
    if type(lesson.get("minutes")) is not int or lesson["minutes"] < 1:
        raise ValueError(f"Не указана длительность урока {lesson['id']}.")
    if not isinstance(lesson.get("steps"), list) or not lesson["steps"]:
        raise ValueError(f"Нет шагов в уроке {lesson['id']}.")

    def texts(step, keys):
        return all(isinstance(step.get(k), str) and step[k].strip() for k in keys)

    for step in lesson["steps"]:
        key, kind = step.get("id"), step.get("kind")
        invalid = ValueError(f"Некорректный шаг урока {lesson['id']}: {key!r}.")
        if not isinstance(key, str) or not key or key in used or kind not in KINDS or not texts(step, ("title",)):
            raise invalid
        used.add(key)
        if kind == "theory":
            blocks = step.get("blocks")
            if not isinstance(blocks, list) or not blocks or not all(valid_block(block) for block in blocks):
                raise invalid
            continue
        if not texts(step, ("prompt", "explanation")):
            raise invalid
        if kind in {"single", "multiple"}:
            options, indices = step.get("choices", []), step.get("correct", [])
            if (not isinstance(options, list) or len(options) < 2 or not all(isinstance(c, str) and c.strip() for c in options)
                    or len(set(options)) != len(options) or not isinstance(indices, list) or not indices
                    or not all(type(i) is int and 0 <= i < len(options) for i in indices) or len(set(indices)) != len(indices)
                    or kind == "single" and len(indices) != 1):
                raise invalid
        elif kind == "match":
            pairs = step.get("pairs", [])
            if not all(isinstance(p, list) and len(p) == 2 and all(isinstance(x, str) and x.strip() for x in p) for p in pairs):
                raise invalid
            if len(pairs) < 2 or len(set(p[0] for p in pairs)) != len(pairs) or len(set(p[1] for p in pairs)) != len(pairs):
                raise invalid
        elif kind == "output" and not texts(step, ("snippet", "expected")):
            raise invalid
        elif kind == "code":
            checks = step.get("checks", [])
            if (not texts(step, ("signature", "sample", "hint")) or not isinstance(step.get("starter"), str)
                    or len(checks) < 3 or not all(texts(c, ("label", "expression")) and "expected" in c for c in checks)
                    or len(set(c["label"] for c in checks)) != len(checks)):
                raise invalid
    return lesson


def load_course(path=DATA_PATH):
    with open(path, encoding="utf-8") as file:
        data = json.load(file)
    if data["version"] != 1:
        raise ValueError("Неподдерживаемая версия курса.")
    keys, lessons = set(), set()
    for module in data["modules"]:
        items = module_lessons(module)
        if not items:
            raise ValueError("У модуля нет уроков.")
        for lesson in items:
            validate_lesson(lesson, keys)
            if lesson["id"] in lessons:
                raise ValueError(f"Повторяющийся урок: {lesson['id']}.")
            lessons.add(lesson["id"])
    return data


def progress_path():
    root = os.environ.get("NABIRASHKA_DEV_PROFILE") or os.environ.get("XDG_DATA_HOME")
    directory = Path(root) if root else Path.home() / ".local" / "share"
    # This edition changes which skills are assessed in the opening lesson.
    # Keep the older progress file untouched; the on-disk schema has not changed.
    return directory / "TouchTypingStudio" / "dataclasses-course-avp.v1.json"


class CourseProgress:
    def __init__(self, path=None):
        self.path = Path(path) if path is not None else progress_path()
        self.passed = set()
        self.drafts = {}
        self.current = ""
        self.error = ""
        try:
            if self.path.stat().st_size > 1_000_000:
                raise ValueError("Файл прогресса слишком велик.")
            data = json.loads(self.path.read_text(encoding="utf-8"))
            if not isinstance(data, dict) or data.get("schema") != 1:
                raise ValueError("Неподдерживаемая запись прогресса.")
            self.current = data.get("current", "") if isinstance(data.get("current"), str) else ""
            if isinstance(data.get("passed"), list):
                self.passed = {key for key in data["passed"] if isinstance(key, str)}
            if isinstance(data.get("drafts"), dict):
                self.drafts = {
                    key: draft for key, draft in data["drafts"].items()
                    if isinstance(draft, str) and len(draft.encode("utf-8")) <= MAX_CODE
                }
        except FileNotFoundError:
            pass
        except (OSError, UnicodeError, ValueError):
            self.error = "Не удалось прочитать сохранение этого курса."

    def save(self):
        temporary = None
        try:
            self.path.parent.mkdir(parents=True, exist_ok=True)
            data = {"schema": 1, "current": self.current, "passed": sorted(self.passed), "drafts": self.drafts}
            with NamedTemporaryFile("w", encoding="utf-8", dir=self.path.parent, delete=False) as file:
                temporary = Path(file.name)
                json.dump(data, file, ensure_ascii=False)
            temporary.replace(self.path)
            self.error = ""
        except (OSError, UnicodeError):
            self.error = "Не удалось сохранить прогресс этого курса."
        finally:
            if temporary is not None:
                try:
                    temporary.unlink(missing_ok=True)
                except OSError:
                    pass
        return not self.error


def text_answer(text):
    return text.replace("\r\n", "\n").replace("\r", "\n").rstrip("\n")


def grade_answer(step, answer):
    kind = step["kind"]
    if kind in {"single", "multiple"}:
        return set(answer) == set(step["correct"])
    if kind == "match":
        return list(answer) == [pair[1] for pair in step["pairs"]]
    if kind == "output":
        return text_answer(answer) == text_answer(step["expected"])
    raise ValueError("Здесь нужен другой способ проверки.")
