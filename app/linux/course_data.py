"""State and assessment for the experimental dataclasses course."""
import json
import os
from pathlib import Path
from tempfile import NamedTemporaryFile

MAX_CODE = 16_384
KINDS = {"theory", "single", "multiple", "match", "output", "code"}
DATA_PATH = Path(__file__).with_name("dataclasses_course.json")


def load_course(path=DATA_PATH):
    with open(path, encoding="utf-8") as file:
        data = json.load(file)
    if data["version"] != 1:
        raise ValueError("Неподдерживаемая версия курса.")
    keys = set()
    for module in data["modules"]:
        if not module["steps"]:
            raise ValueError("У модуля нет шагов.")
        for step in module["steps"]:
            if step["id"] in keys or step["kind"] not in KINDS:
                raise ValueError("Не удалось прочитать шаг курса.")
            keys.add(step["id"])
    return data


def progress_path():
    root = os.environ.get("NABIRASHKA_DEV_PROFILE") or os.environ.get("XDG_DATA_HOME")
    directory = Path(root) if root else Path.home() / ".local" / "share"
    return directory / "TouchTypingStudio" / "dataclasses-course-v1.json"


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
