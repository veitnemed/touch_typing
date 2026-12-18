"""Accept one authored lesson against the exact Python runtime, without hosting or running code natively.

Writes separate student and QA data only after every runnable example and required check agrees.
Usage from app/linux: python3 tests/verify_course_episode.py INPUT.json RUNTIME OUTPUT_DIR
"""
import argparse
import json
from pathlib import Path
import re

from course_data import grade_answer, text_answer, validate_lesson
from course_runner import run_code, runtime_ready


def verify(episode, runtime):
    validate_lesson(episode)
    counts = dict(theory_examples=0, question_programs=0, programs=0, checked_cases=0, misconceptions=0)
    witnesses = {}
    content = {key: episode[key] for key in ("id", "title", "minutes")}
    content["steps"] = []
    errors = []

    def expect_output(key, source, expected, count, exception=None):
        result = run_code(source, runtime=runtime)
        status = "error" if exception else "ran"
        if (result["status"] != status or text_answer(result.get("output", "")) != text_answer(expected)
                or exception and exception not in result.get("detail", "")):
            errors.append((key, result))
        else:
            counts[count] += 1

    for step in episode["steps"]:
        key, kind = step["id"], step["kind"]
        content["steps"].append({k: v for k, v in step.items() if k not in {
            "reference", "misconceptions", "review", "snippet_output", "snippet_exception",
        }})
        if kind == "theory":
            for source, output in zip(step["blocks"], step["blocks"][1:]):
                if (source["type"], output["type"]) == ("code", "output"):
                    expect_output(key, source["text"], output["text"], "theory_examples", output.get("exception"))
        elif kind == "output":
            assert grade_answer(step, step["expected"] + "\n")
            expect_output(key, step["snippet"], step["expected"], "question_programs", step.get("snippet_exception"))
        elif kind in {"single", "multiple"}:
            assert grade_answer(step, step["correct"])
            if "snippet_output" in step:
                expect_output(key, step["snippet"], step["snippet_output"], "question_programs", step.get("snippet_exception"))
        elif kind == "match":
            assert grade_answer(step, [p[1] for p in step["pairs"]])
        elif kind == "code":
            reference = step.get("reference")
            if not isinstance(reference, str) or not reference.strip():
                errors.append((key, "Не указан эталон."))
                continue
            result = run_code(reference, step["checks"], runtime=runtime)
            if result["status"] != "accepted":
                errors.append((key, result))
            else:
                counts["programs"] += 1
                counts["checked_cases"] += sum(row["passed"] for row in result["cases"])
            if "sample_output" in step:
                expect_output(key, reference + "\n" + step["sample"], step["sample_output"], "question_programs")
            for wrong in step.get("misconceptions", []):
                result = run_code(wrong["source"], step["checks"], runtime=runtime)
                expected_status = wrong.get("status")
                marker = wrong.get("detail", wrong.get("failed_check", ""))
                if (result["status"] not in {"failed", "error"} or expected_status and result["status"] != expected_status
                        or marker not in result.get("detail", "")):
                    errors.append((key + ": " + (wrong.get("name") or wrong["label"]), result))
                else:
                    counts["misconceptions"] += 1
            witnesses[key] = {"reference": reference, "misconceptions": step.get("misconceptions", [])}
    if errors:
        raise ValueError(json.dumps({"episode": episode["id"], "errors": errors}, ensure_ascii=False))
    return counts, content, witnesses


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path)
    parser.add_argument("runtime", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    episode = json.loads(args.input.read_text(encoding="utf-8"))
    if not re.fullmatch(r"[a-z0-9][a-z0-9_-]{0,59}", episode.get("id", "")):
        raise ValueError("ID эпизода не подходит для имени файла.")
    if not runtime_ready(args.runtime):
        raise SystemExit("Нет проверенного WASI для приёмки.")
    counts, content, witnesses = verify(episode, args.runtime)
    args.output.mkdir(parents=True, exist_ok=True)
    for name, payload in (("lesson", content), ("qa", witnesses)):
        path = args.output / f"{episode['id']}.{name}.json"
        path.write_text(json.dumps(payload, ensure_ascii=False, indent=2, allow_nan=False) + "\n", encoding="utf-8")
    print(json.dumps({"episode": episode["id"], **counts}, ensure_ascii=False))


if __name__ == "__main__":
    main()
