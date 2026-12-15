"""Check the public Ubuntu catalog in a separate, unseeded engine profile."""
from contextlib import closing
import json
import os
from pathlib import Path
import tempfile

from catalog_expectations import CODE_CARDS, PUBLIC_COUNT
from platform_linux import Engine


def check_course(engine):
    catalog = engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
    if catalog["legacyTraining"]:
        raise RuntimeError("The active course opened in compatibility mode")
    classes = {item["id"]: item for item in catalog["classes"]}
    visited = set()
    for group in ("ubuntu", "chrome", "code", "basics", "terminal", "workday", "circle"):
        course = classes["terminal" if group == "basics" else group]
        items = list(course["terminalLessons" if group == "basics" else "assignments"])
        if group == "code":
            items.extend(catalog["selection"]["lessons"])
        expected = CODE_CARDS if group == "code" else [f"field-{group}-{n:02}" for n in range(1, 11)]
        public = [row["id"] for row in items if row["available"]]
        if public != expected:
            raise RuntimeError(f"Unexpected public cards for {group}: {public}")
        for lesson in public:
            state = engine.call("selection-start", desktopProfile="ubuntu", id=lesson, practiceSeconds=0)
            if state.get("lessonId") != lesson or not state.get("task") or state.get("solved") != 0:
                raise RuntimeError(f"Could not start {lesson}")
            engine.call("selection-key", key="F1", pressed=True, repeat=False)
            hint = engine.call("selection-key", key="F1", pressed=False, repeat=False)
            if not hint.get("hint") or hint.get("solved") or hint.get("errors"):
                raise RuntimeError(f"First hint unavailable for {lesson}")
            engine.call("selection-leave")
            visited.add(lesson)
    if len(visited) != PUBLIC_COUNT:
        raise RuntimeError(f"Expected {PUBLIC_COUNT} different lessons, found {len(visited)}")
    return dict(desktop="ubuntu", cards=len(visited), tested=["start", "first-hint", "leave"])


def main():
    # The archive tests use a different mode in the parent runner. This
    # separate process must never share their data or the student's profile.
    for name in ("NABIRASHKA_DEV_PROFILE", "TOUCH_TYPING_QA_DATA_ROOT", "TOUCH_TYPING_QA_SEED"):
        os.environ.pop(name, None)
    with tempfile.TemporaryDirectory(prefix="typing-current-") as folder:
        os.environ.update(XDG_DATA_HOME=str(Path(folder).resolve()), TOUCH_TYPING_QA_LEGACY_LIVE="0")
        with closing(Engine()) as engine:
            print(json.dumps(check_course(engine)))


if __name__ == "__main__":
    main()
