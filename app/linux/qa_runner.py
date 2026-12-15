#!/usr/bin/python3
"""Run isolated engine and GNOME UI regressions and retain a reviewable report."""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parent


# Stages started by the Settings button (check.sh --timed). An unfinished
# run or a report from a different command must not produce a success banner.
SETTINGS_CHECKS = frozenset((
    "live-course", "missions", "bash-practical-journal", "powershell-practical-journal",
    "source-handoffs", "editor-course", "protocol", "live-entry-preferences",
    "live-capture-generation", "native-live-options", "native-small", "ui-controls",
    "capture-denied", "legacy-window", "layout-picker", "native-180-seconds",
))


def diagnostic_result(path, success):
    """Explain the result of the timed Settings check in the current page."""
    try:
        report = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return "Не удалось прочитать отчёт. Проверьте папку " + str(path.parent)
    if not isinstance(report, dict):
        return "Не удалось распознать отчёт. " + str(path)
    if report.get("status") == "blocked":
        missing = report.get("missing")
        names = ", ".join(str(name) for name in missing) if isinstance(missing, list) else ""
        return f"Для проверки окна GNOME нужны {names or 'компоненты рабочего стола'}. Отчёт {path}"
    incomplete = "Автопроверка не завершилась успешно. Отчёт " + str(path)
    checks = report.get("checks")
    if not isinstance(checks, list) or not all(isinstance(row, dict) and isinstance(row.get("name"), str)
                                                for row in checks):
        return incomplete
    by_name = {row["name"]: row for row in checks}
    course = by_name.get("live-course", {})
    if course.get("status") == "failed":
        return "Не удалось открыть все занятия Live и их подсказки. Отчёт " + str(path)
    if by_name.get("native-180-seconds", {}).get("status") == "failed":
        return "Не удалось завершить трёхминутное занятие в окне GNOME. Отчёт " + str(path)
    summary = course.get("summary")
    if (not success or report.get("status") != "passed" or not SETTINGS_CHECKS.issubset(by_name)
            or len(by_name) != len(checks) or not all(row.get("status") == "passed" for row in checks)
            or not isinstance(summary, dict) or summary.get("desktop") != "ubuntu"):
        return incomplete
    cards = summary.get("cards")
    if type(cards) is not int or cards <= 0 or summary.get("tested") != ["start", "first-hint", "leave"]:
        return incomplete
    return f"Проверки пройдены. Открыто занятий Live в профиле Ubuntu — {cards}. Отчёт {path}"


def main():
    parser = argparse.ArgumentParser(description="Автоматическая проверка учебного тренажёра")
    parser.add_argument("--output", type=Path, default=Path.cwd() / "typing-check-results")
    parser.add_argument("--timed", action="store_true", help="Дополнительно пройти настоящий подход на 180 секунд")
    parser.add_argument("--full", action="store_true", help="Запустить C# стресс-тесты из исходников, требуется SDK .NET 10")
    parser.add_argument("--terminal-only", action="store_true", help="Проверить ввод в окно терминала на 1366×768")
    parser.add_argument("--gallery", action="store_true", help="Снимки открытых рабочих областей GTK")
    parser.add_argument("--reference-home", action="store_true", help="Снимок главной 1006×863 для сверки с эталоном")
    parser.add_argument("--reference-terminal", action="store_true", help="Снимки реальной правки терминала с клавиатуры")
    parser.add_argument("--source-note", action="store_true", help="Пройти оконное поручение: методика → заметка")
    parser.add_argument("--save-retry", action="store_true", help="Включить проверку закрытия при ошибке сохранения")
    parser.add_argument("--soft-limit", action="store_true", help="Проверить выбор при достижении лимита в окне GTK")
    parser.add_argument("--selection-render", action="store_true", help="Проверить отображение выбранного переноса строки в GTK")
    parser.add_argument("--daily-use", action="store_true", help="Пройти сценарии VS Code и GNOME и сохранить реальные кадры")
    parser.add_argument("--gnome-profile", action="store_true", help="Проверить учебные рабочие столы, окна и клавиши профиля GNOME")
    parser.add_argument("--debug-day", action="store_true", help="Пройти обе миссии отладки с реальным снимком учебного терминала")
    parser.add_argument("--system-typing-native", action="store_true", help="Проверить реальный захват Win/Super в «Горячих клавишах»")
    parser.add_argument("--layout-picker", action="store_true", help="Проверить переключение раскладки в занятии под GNOME")
    parser.add_argument("--field-live", action="store_true", help="Проверить окна Live и возврат системных клавиш в GNOME")
    parser.add_argument("--selection-keypad", action="store_true", help="Проверить переключение вкладок VS Code с цифрового блока")
    parser.add_argument("--seed", type=int, default=7)
    parser.add_argument("--inside", action="store_true", help=argparse.SUPPRESS)
    args = parser.parse_args()
    args.output = args.output.resolve()
    args.output.mkdir(parents=True, exist_ok=True)
    if not args.inside:
        required = [name for name in ("dbus-run-session", "gnome-shell", "gsettings") if not shutil.which(name)]
        if required:
            report = {"status": "blocked", "missing": required, "checks": [],
                      "message": "Для проверки настоящего окна нужен GNOME с поддержкой headless Wayland."}
            (args.output / "report.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
            print(report["message"], "Отсутствуют", ", ".join(required), flush=True)
            return 2
        with tempfile.TemporaryDirectory(prefix="typing-qa-") as temporary:
            isolated = Path(temporary)
            environment = dict(os.environ, NABIRASHKA_UPDATE_OFFLINE="1")
            environment.pop("TOUCH_TYPING_QA_DATA_ROOT", None)
            for name in ("DISPLAY", "WAYLAND_DISPLAY", "SESSION_MANAGER", "DBUS_SESSION_BUS_ADDRESS"):
                environment.pop(name, None)
            for variable, folder in (("XDG_RUNTIME_DIR", "runtime"), ("XDG_DATA_HOME", "data"),
                                     ("XDG_CONFIG_HOME", "config"), ("XDG_CACHE_HOME", "cache")):
                directory = isolated / folder
                directory.mkdir(mode=0o700)
                environment[variable] = str(directory)
            # Keep GVFS metadata daemons from recreating files in the temporary
            # profile while the isolated D-Bus session is shutting down.
            environment.update(GIO_USE_VFS="local", GSETTINGS_BACKEND="keyfile", GDK_BACKEND="wayland", GTK_A11Y="none",
                               XDG_CURRENT_DESKTOP="GNOME",
                               GSK_RENDERER="cairo", PYTHONDONTWRITEBYTECODE="1")
            command = ["dbus-run-session", "--", sys.executable, str(Path(__file__).resolve()),
                       "--inside", "--output", str(args.output), "--seed", str(args.seed)]
            if args.timed: command.append("--timed")
            if args.terminal_only: command.append("--terminal-only")
            if args.save_retry: command.append("--save-retry")
            if args.gallery: command.append("--gallery")
            if args.reference_home: command.append("--reference-home")
            if args.reference_terminal: command.append("--reference-terminal")
            if args.source_note: command.append("--source-note")
            if args.soft_limit: command.append("--soft-limit")
            if args.selection_render: command.append("--selection-render")
            if args.daily_use: command.append("--daily-use")
            if args.gnome_profile: command.append("--gnome-profile")
            if args.debug_day: command.append("--debug-day")
            if args.full: command.append("--full")
            if args.system_typing_native: command.append("--system-typing-native")
            if args.layout_picker: command.append("--layout-picker")
            if args.field_live: command.append("--field-live")
            if args.selection_keypad: command.append("--selection-keypad")
            return subprocess.run(command, env=environment).returncode
    return run_checks(args)


def run_checks(args):
    tests = ROOT / ("tests" if (ROOT / "tests" / "test_practice.py").exists() else "qa")
    environment = dict(os.environ, NABIRASHKA_UPDATE_OFFLINE="1")
    if not (args.system_typing_native or args.layout_picker or args.selection_keypad or args.field_live):
        environment.update(TOUCH_TYPING_QA_LEGACY_LIVE="1", NABIRASHKA_DEV_PROFILE=environment["XDG_DATA_HOME"])
    environment.update(PYTHONPATH=os.pathsep.join((str(ROOT), str(tests))), WAYLAND_DISPLAY="training-qa",
                       TOUCH_TYPING_QA_OUTPUT=str(args.output), TOUCH_TYPING_QA_SEED=str(args.seed))
    report = {"status": "running", "started": datetime.now(timezone.utc).isoformat(), "seed": args.seed,
              "isolated": True, "platform": "linux", "windowsNative": "requires Test-Live-UI.ps1 on Windows", "checks": [], "coverage": ["physical EN/RU keys", "current Ubuntu course starts and first hints", "archived Live missions and workday regression tests", "selection pixels and caret", "untimed and count-limited sessions",
              "forms and confirmations", "held modifiers", "capture lifecycle", "single left Windows key",
              "connected scenarios", "shortcut-only Chrome and VS Code", "F11 versus Print",
              "Space resumes and Enter stays in the scene", "independent wrong-key highlight"]}
    if args.terminal_only:
        report["coverage"] = ["native terminal RU/EN", "caret, deletion, history, focus and frame bounds"]
    def save():
        temporary = args.output / "report.json.tmp"
        temporary.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
        temporary.replace(args.output / "report.json")
    def check(name, command, timeout=180):
        start = time.monotonic()
        destination = args.output / (name + ".log")
        print("Проверка " + name, flush=True)
        try:
            with destination.open("w", encoding="utf-8") as output:
                # UI checks may save drafts and lesson preferences. Give each
                # command a fresh profile even if a preceding test failed.
                with tempfile.TemporaryDirectory(prefix="typing-check-") as profile:
                    child = dict(environment, XDG_DATA_HOME=profile)
                    if "NABIRASHKA_DEV_PROFILE" in child:
                        child["NABIRASHKA_DEV_PROFILE"] = profile
                    completed = subprocess.run(command, env=child, stdout=output,
                                               stderr=subprocess.STDOUT, timeout=timeout)
            code = completed.returncode
            if code == 0 and "Traceback (most recent call last)" in destination.read_text(errors="replace"):
                code = 1
        except subprocess.TimeoutExpired:
            code = 124
        entry = {"name": name, "status": "passed" if code == 0 else "failed", "exitCode": code,
                 "seconds": round(time.monotonic() - start, 2), "log": destination.name}
        if destination.exists():
            for line in destination.read_text(encoding="utf-8", errors="replace").splitlines():
                if line.startswith("{"):
                    try:
                        entry["summary"] = json.loads(line)
                    except json.JSONDecodeError:
                        pass
        report["checks"].append(entry)
        save()
        print(entry["status"] + " " + name, flush=True)
        return code == 0
    save()
    shell = None
    shell_output = None
    try:
        if args.full:
            dotnet = os.environ.get("TOUCH_TYPING_DOTNET") or shutil.which("dotnet")
            projects = ("SharedRegression", "LabRegression", "LabStressTests", "TerminalRegression")
            if not dotnet or not all((tests / (name + ".csproj")).exists() for name in projects):
                raise RuntimeError("Полная проверка требует исходники и SDK .NET 10.")
            for name in projects:
                check(name, [dotnet, "run", "--project", str(tests / (name + ".csproj"))], timeout=300)
        if not (args.terminal_only or args.system_typing_native or args.layout_picker or args.selection_keypad or args.field_live):
            check("live-course", [sys.executable, str(tests / "check_current_course.py")])
            check("missions", [sys.executable, str(tests / "test_live_missions.py")], timeout=300)
            check("bash-practical-journal", [sys.executable, str(tests / "test_terminal_practical.py")])
            check("powershell-practical-journal", [sys.executable, str(tests / "test_terminal_powershell.py")])
            check("source-handoffs", [sys.executable, str(tests / "test_source_handoff.py")])
            check("editor-course", [sys.executable, str(tests / "test_editor_course.py")])
            check("protocol", [sys.executable, str(tests / "test_practice.py")])
            check("live-entry-preferences", [sys.executable, str(tests / "test_live_entry_preferences.py")])
            check("live-capture-generation", [sys.executable, str(tests / "test_live_capture_generation.py")])
        input_sources = "org.gnome.desktop.input-sources"
        layouts = "[('xkb', 'us'), ('xkb', 'ru')]"
        keyboard_settings = (
            (input_sources, "sources", layouts),
            (input_sources, "mru-sources", layouts),
            (input_sources, "per-window", "false"),
            ("org.gnome.desktop.wm.keybindings", "switch-input-source", "['<Super>space']"),
            ("org.gnome.desktop.wm.keybindings", "switch-input-source-backward", "['<Shift><Super>space']"),
        )
        for schema, key, value in keyboard_settings:
            subprocess.run(["gsettings", "set", schema, key, value], env=environment, check=True)
        shell_output = (args.output / "compositor.log").open("w", encoding="utf-8")
        shell = subprocess.Popen(["gnome-shell", "--headless", "--virtual-monitor", "1440x960",
                                  "--wayland-display=training-qa", "--no-x11"], env=environment,
                                 stdout=shell_output, stderr=subprocess.STDOUT)
        socket = Path(environment["XDG_RUNTIME_DIR"]) / "training-qa"
        deadline = time.monotonic() + 25
        while not socket.exists():
            if shell.poll() is not None or time.monotonic() >= deadline:
                raise RuntimeError("Тестовый GNOME не запустился. См. compositor.log.")
            time.sleep(.1)
        time.sleep(1)
        scenarios = [
            ("system-typing-native", "native-system-shortcut", "GTK Wayland system shortcut capture, revocation and resume"),
            ("layout-picker", "layout-picker", "GTK Wayland mixed typing layout picker and focus restoration"),
            ("field-live", "field-live", "GTK Wayland Live desktop, switcher, focus, release and pause"),
            ("selection-keypad", "selection-keypad", "GTK Wayland VS Code navigation with and without Num Lock"),
        ]
        for flag, name, coverage in scenarios:
            if not getattr(args, flag.replace("-", "_")):
                continue
            report["coverage"] = [coverage]
            ok = check(name, [sys.executable, str(tests / "test_lab_window.py"), "--" + flag])
            report["status"] = "passed" if ok else "failed"
            return 0 if ok else 1
        if args.reference_home:
            report["coverage"].append("GTK 1006x863 home reference capture")
            with tempfile.TemporaryDirectory(prefix="typing-reference-home-") as folder:
                previous = environment["XDG_DATA_HOME"]
                environment["XDG_DATA_HOME"] = folder
                try:
                    check("native-reference-home", [sys.executable, str(tests / "capture_home_reference.py")])
                finally:
                    environment["XDG_DATA_HOME"] = previous
        if args.gallery:
            report["coverage"].append("GTK screenshots of all practice environments")
            with tempfile.TemporaryDirectory(prefix="typing-gallery-") as folder:
                previous = environment["XDG_DATA_HOME"]
                environment["XDG_DATA_HOME"] = folder
                try:
                    check("native-gallery", [sys.executable, str(tests / "test_lab_window.py"), "--gallery"])
                finally:
                    environment["XDG_DATA_HOME"] = previous
        if args.terminal_only:
            check("native-terminal", [sys.executable, str(tests / "test_lab_window.py"), "--terminal-only"])
            if args.save_retry:
                report["coverage"].append("native GTK close retry after profile write failure")
                check("native-save-retry", [sys.executable, str(tests / "test_ui_controls.py"), "--small"])
        else:
            report["coverage"].append("GTK Live options keep the real GNOME shortcut capture")
            with tempfile.TemporaryDirectory(prefix="typing-live-options-") as folder:
                previous = environment["XDG_DATA_HOME"]
                environment["XDG_DATA_HOME"] = folder
                try:
                    check("native-live-options", [sys.executable, str(tests / "test_live_options_wayland.py")])
                finally:
                    environment["XDG_DATA_HOME"] = previous
            check("native-small", [sys.executable, str(tests / "test_lab_window.py"), "--small"])
            check("ui-controls", [sys.executable, str(tests / "test_ui_controls.py"), "--small"])
            check("capture-denied", [sys.executable, str(tests / "test_ui_controls.py"), "--small", "--deny-capture"])
            check("legacy-window", [sys.executable, str(tests / "test_wayland_window.py")])
            check("layout-picker", [sys.executable, str(tests / "test_lab_window.py"), "--layout-picker"])
            if args.timed:
                check("native-180-seconds", [sys.executable, str(tests / "test_lab_window.py"), "--timed"], timeout=300)
        if args.soft_limit:
            report["coverage"].append("GTK keeps the same lesson at the action cap, isolates keys, and saves one result")
            with tempfile.TemporaryDirectory(prefix="typing-soft-limit-") as folder:
                previous = environment["XDG_DATA_HOME"]
                environment["XDG_DATA_HOME"] = folder
                try:
                    check("native-soft-limit", [sys.executable, str(tests / "test_lab_window.py"), "--soft-limit"])
                finally:
                    environment["XDG_DATA_HOME"] = previous
        if args.daily_use:
            report["coverage"].append("Interactive symbol navigation, rename cancellation and GNOME restoration in live GTK")
            with tempfile.TemporaryDirectory(prefix="typing-daily-use-") as folder:
                previous = environment["XDG_DATA_HOME"]
                environment["XDG_DATA_HOME"] = folder
                try:
                    check("native-daily-use", [sys.executable, str(tests / "test_lab_window.py"), "--daily-use"])
                finally:
                    environment["XDG_DATA_HOME"] = previous
        if args.gnome_profile:
            report["coverage"].append("GTK GNOME workspaces, same-app selection, MateBook feedback; default and memory-only custom profile")
            for mode in ("gnome-profile", "gnome-profile-custom"):
                with tempfile.TemporaryDirectory(prefix="typing-" + mode + "-") as folder:
                    previous = (environment["XDG_DATA_HOME"], environment["GSETTINGS_BACKEND"])
                    environment["XDG_DATA_HOME"] = folder
                    if mode.endswith("-custom"):
                        environment["GSETTINGS_BACKEND"] = "memory"
                    try:
                        check("native-" + mode, [sys.executable, str(tests / "test_lab_window.py"), "--" + mode])
                    finally:
                        environment["XDG_DATA_HOME"], environment["GSETTINGS_BACKEND"] = previous
        if args.debug_day:
            report["coverage"].append("two native debug missions with scoped terminal screenshot and verified report")
            with tempfile.TemporaryDirectory(prefix="typing-debug-day-") as folder:
                previous = environment["XDG_DATA_HOME"]
                environment["XDG_DATA_HOME"] = folder
                try:
                    check("native-debug-day", [sys.executable, str(tests / "test_lab_window.py"), "--debug-day"], timeout=360)
                finally:
                    environment["XDG_DATA_HOME"] = previous
        if args.selection_render:
            report["coverage"].append("GTK editor row selection geometry with Cyrillic, emoji, LF and CRLF")
            check("native-selection-render", [sys.executable, str(tests / "test_native_selection_render.py"),
                                              str(args.output / "selection-render")])
        if args.reference_terminal:
            report["coverage"].append("GTK terminal native abcde, Home, Right, Right, Delete")
            with tempfile.TemporaryDirectory(prefix="typing-reference-terminal-") as folder:
                previous = environment["XDG_DATA_HOME"]
                environment["XDG_DATA_HOME"] = folder
                try:
                    check("native-reference-terminal", [sys.executable, str(tests / "record_terminal_window.py")])
                finally:
                    environment["XDG_DATA_HOME"] = previous
        if args.source_note:
            report["coverage"].append("native GTK Workday source-note: browser, clipboard, editor, files and terminal")
            with tempfile.TemporaryDirectory(prefix="typing-source-note-") as folder:
                previous = environment["XDG_DATA_HOME"]
                environment["XDG_DATA_HOME"] = folder
                try:
                    check("native-source-note", [sys.executable, str(tests / "test_source_note_window.py")], timeout=360)
                finally:
                    environment["XDG_DATA_HOME"] = previous
        report["status"] = "passed" if all(c["status"] == "passed" for c in report["checks"]) else "failed"
    except Exception as error:
        report["status"] = "failed"
        report["error"] = str(error)
        print(str(error), file=sys.stderr, flush=True)
    finally:
        if shell:
            shell.terminate()
            try:shell.wait(timeout=10)
            except subprocess.TimeoutExpired:
                shell.kill()
                shell.wait()
        if shell_output: shell_output.close()
        report["finished"] = datetime.now(timezone.utc).isoformat()
        save()
    print("Отчёт " + str(args.output / "report.json"), flush=True)
    return 0 if report["status"] == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
