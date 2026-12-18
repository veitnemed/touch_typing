"""Make an experimental course dataset from independently accepted educational episodes."""
import argparse
import json
from pathlib import Path

from course_data import validate_lesson

LAYOUT = (
    ("objects", "Параметры каждого прогона", ("avp_11", "avp_12")),
    ("derived", "Рабочие и производные данные", ("avp_21", "avp_22")),
    ("compare", "Равенство и ключи сравнения", ("avp_31", "avp_32")),
    ("variants", "Варианты конфигурации эксперимента", ("piling-4-1", "piling-4-2")),
    ("migration", "Миграция без подмены эксперимента", ("piling-5-1", "piling-5-2")),
)


def assemble(directory, partial=False):
    data = {"version": 1, "title": "От словаря к dataclass",
            "subtitle": "На примере конфигурации прогона акустического векторного приёмника", "modules": []}
    witnesses, used = {}, set()
    missing = []
    for module_id, title, ids in LAYOUT:
        lessons = []
        for number, key in enumerate(ids, 1):
            student = directory / (key + ".lesson.json")
            qa = directory / (key + ".qa.json")
            if not (student.is_file() and qa.is_file()):
                missing.append(key)
                continue
            lesson = json.loads(student.read_text(encoding="utf-8"))
            if lesson.get("id") != key:
                raise ValueError(f"{student} содержит другой ID")
            validate_lesson(lesson, used)
            lesson["number"] = number
            checked = json.loads(qa.read_text(encoding="utf-8"))
            if set(checked) != {step["id"] for step in lesson["steps"] if step["kind"] == "code"}:
                raise ValueError(f"Эталоны и практики не совпадают для {key}")
            witnesses.update(checked)
            lessons.append(lesson)
        if lessons:
            module_number = next(i for i, row in enumerate(LAYOUT, 1) if row[0] == module_id)
            data["modules"].append({"id": module_id, "number": module_number, "title": title, "lessons": lessons})
    if missing and not partial:
        raise ValueError("Не приняты уроки: " + ", ".join(missing))
    if missing:
        data["review_note"] = "Неполная сборка для внутренней проверки; не выпускать."
    return data, witnesses


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("accepted", type=Path)
    parser.add_argument("course", type=Path)
    parser.add_argument("witnesses", type=Path)
    parser.add_argument("--partial", action="store_true", help="Build a non-release internal preview.")
    args = parser.parse_args()
    student, witnesses = assemble(args.accepted, args.partial)
    for path, obj in ((args.course, student), (args.witnesses, witnesses)):
        path.write_text(json.dumps(obj, ensure_ascii=False, indent=2, allow_nan=False) + "\n", encoding="utf-8")
    lessons = [lesson for module in student["modules"] for lesson in module["lessons"]]
    print(f"{len(lessons)}/10 lessons, {sum(len(lesson['steps']) for lesson in lessons)} steps.")


if __name__ == "__main__":
    main()
