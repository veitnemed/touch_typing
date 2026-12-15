"""Exercise one additional chapter in a disposable source copy.

Usage from repository root (Linux, dotnet SDK and GTK dependencies installed):
PYTHONPATH=app/linux TOUCH_TYPING_ENGINE=/path/to/TouchTyping.Engine \
    python3 app/linux/tests/measure_chapter_extension.py

The existing engine earns all prior results through the public input protocol.
Only the temporary engine has a sixth chapter. No private profile is opened.
"""
from pathlib import Path
import json
import os
import shutil
import subprocess
import tempfile
from time import monotonic
from unittest.mock import patch

from platform_linux import EngineError
from test_live_broadcast import NightShift

ROOT = Path(__file__).resolve().parents[3]
PROJECT = Path("app/linux/engine/TouchTyping.Engine.csproj")
EXTRA = '''[Call, Copies, Line, Captions, Handoff,
        new(6, "Повторная сверка", 23*60+8, FieldCatalog.CopyWork,
            "Отбор версий и копирование", "Сверьте подписанные экземпляры.",
            "Контрольная сверка завершена", "Проверка завершена.")];'''


def build_copy(destination):
    project = destination / PROJECT
    project.parent.mkdir(parents=True)
    shutil.copy(ROOT / "VERSION", destination)
    for path in (ROOT / PROJECT.parent).iterdir():
        if path.suffix in {".cs", ".csproj", ".json"}:
            shutil.copy(path, project.parent)
    for path in (ROOT / "app").glob("*.cs"):
        shutil.copy(path, destination / "app")
    chapters = project.with_name("Broadcast.cs")
    original = chapters.read_text()
    anchor = "[Call, Copies, Line, Captions, Handoff];"
    if original.count(anchor) != 1:
        raise ValueError("update the disposable example for the current chapter list")
    chapters.write_text(original.replace(anchor, EXTRA))
    badges = project.with_name("live-badges.json")
    icons = json.loads(badges.read_text())
    if "field-night-06" in icons:
        raise ValueError("the sixth slot is no longer disposable")
    icons["field-night-06"] = icons["field-night-02"]
    badges.write_text(json.dumps(icons, ensure_ascii=False))
    target = destination / "bin"
    subprocess.run(["dotnet", "build", project, "-c", "Release", "-o", target, "--verbosity", "quiet"],
                   cwd=destination, check=True)
    return target / "TouchTyping.Engine"


def demonstrate(test, extended):
    test.setUp()
    start = monotonic()
    test.assertEqual(5, len(test.serial()["chapters"]))
    for n in range(1, 6):
        for slot in range(6):
            result = test.complete(test.start_chapter(n, seed=131+n*10+slot))
            test.assertEqual(slot + 1, result["story"]["collected"])
    original = test.serial()
    test.assertTrue(original["finished"] and original["folder"]["correction"])
    test.engine.close()
    saved = test.path.read_bytes()
    prior = monotonic() - start
    with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(extended)):
        # A fresh profile cannot open the extension before its prerequisites.
        with tempfile.TemporaryDirectory() as fresh, patch.dict(
                os.environ, TOUCH_TYPING_QA_DATA_ROOT=fresh, NABIRASHKA_DEV_PROFILE=fresh):
            test.engine = test.open()
            with test.assertRaises(EngineError):
                test.start_chapter(6)
            test.assertFalse(test.serial()["chapters"][-1]["available"])
            test.engine.close()
        start = monotonic()
        test.engine = test.open()
        upgraded = test.serial()
        test.assertEqual(saved, test.path.read_bytes())
        test.assertEqual("field-night-06", upgraded["current"])
        test.assertFalse(upgraded["finished"])
        test.assertEqual(original["chapters"], upgraded["chapters"][:5])
        test.assertEqual(original["folder"], upgraded["folder"])
        test.assertEqual(original["lead"], upgraded["lead"])
        test.assertIn("Глава 6 из 6", upgraded["entry"]["title"])
        test.assertTrue(upgraded["chapters"][-1]["available"] and upgraded["chapters"][-1]["icon"])
        steps = 0
        for slot in range(6):
            initial = test.start_chapter(6, seed=827+slot)
            test.assertEqual("ubuntu", initial["app"])
            test.assertIn("курьер", initial["story"]["line"].casefold())
            test.assertEqual(slot, initial["story"]["collected"])
            result = test.complete(initial)
            steps += result["total"]
            receipt = result["story"]["receipt"]
            test.assertIn("копия в папке смены" if slot < 5 else "Контрольная сверка", receipt)
            test.assertEqual(receipt, test.serial()["chapters"][-1]["receipt"])
            if slot == 2:
                test.engine.close()
                test.engine = test.open()
        updated = test.serial(engine=test.open())
        test.assertTrue(updated["finished"])
        test.assertEqual(original["folder"], updated["folder"])
        test.assertIn("Пройдено 6/6", updated["entry"]["title"])
        test.complete(test.start_chapter(2, seed=951))
        test.assertEqual(updated, test.serial())
        print(f"PASS original=30 prior_s={prior:.3f} appended=6 steps={steps} extension_s={monotonic()-start:.3f}"
              " locked_before=1 reopened_at=3 retained=30 files=2")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as directory:
        started = monotonic()
        engine = build_copy(Path(directory))
        print(f"Disposable engine build_s={monotonic()-started:.3f}")
        case = NightShift()
        try:
            demonstrate(case, engine)
        finally:
            case.doCleanups()
