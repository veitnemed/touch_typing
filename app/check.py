"""Run the same desktop checks locally and in CI against an explicit build."""
import argparse
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
TESTS = ROOT / "app/linux/tests"
ENGINE_SUITES = (
    "test_launcher", "test_engine_menu_transport", "test_active_keyboard_layout",
    "test_typing_session", "test_fresh_attempts", "test_typing_key_accuracy",
    "test_typing_accuracy_storage", "test_typing_error_pause", "test_mixed_typing",
    "test_curated_typing_practice", "test_typing_input_outcome", "test_first_correct_input",
    "test_practice_exam_rules", "test_true_type", "test_code_practice", "test_typing_review",
    "test_shortcut_presets", "test_shortcut_review",
)
GTK_SUITES = (
    "test_app_update_gtk", "test_home_focus_x11", "test_typing_progress_x11",
    "test_typing_error_pause_x11", "test_true_type_feedback_x11", "test_live_pause_focus_x11",
    "test_shortcut_presets_native", "test_live_transitions_native", "test_live_guide_layout_native", "test_typing_mixed_native",
    "test_code_practice_native", "test_typing_review_native", "test_typing_responsive_x11",
)


def dependency(executable, setting=None):
    path = (os.environ.get(setting) if setting else None) or shutil.which(executable)
    if not path:
        raise RuntimeError(f"Для этой проверки нужен {executable}.")
    return path


def test_environment(bundle):
    runtime = "TouchTyping.Engine.exe" if platform.system() == "Windows" else "TouchTyping.Engine"
    engine = bundle / "engine" / runtime
    if not engine.is_file():
        raise ValueError(f"Не найден движок {engine}. Укажите распакованную сборку.")
    return os.environ | {"TOUCH_TYPING_ENGINE": str(engine),
        "PYTHONPATH": os.pathsep.join(map(str, (ROOT, bundle, ROOT / "app/linux", TESTS)))}


def check_engine(bundle):
    env = test_environment(bundle)
    if platform.system() == "Windows":
        dotnet = dependency("dotnet", "TOUCH_TYPING_DOTNET")
        for regression in ("SharedRegression", "TypingLatencyTests", "TypingReviewTests"):
            subprocess.run([dotnet, "run", "--project", str(TESTS / (regression + ".csproj")), "-c", "Release"],
                           cwd=ROOT, env=env, check=True)
        return
    if not env.get("TOUCH_TYPING_BASELINE_DIR"):
        with tempfile.TemporaryDirectory(prefix="nabirashka-baselines-") as root:
            subprocess.run([sys.executable, ".github/fetch_desktop_baselines.py", "linux", root], cwd=ROOT, check=True)
            env["TOUCH_TYPING_BASELINE_DIR"] = root
            subprocess.run([sys.executable, "-B", "-m", "unittest", "-q", *ENGINE_SUITES], cwd=ROOT, env=env, check=True)
        return
    subprocess.run([sys.executable, "-B", "-m", "unittest", "-q", *ENGINE_SUITES], cwd=ROOT, env=env, check=True)


def check_ui(bundle, output):
    if platform.system() == "Windows":
        apps = list(bundle.glob("Nabirashka-*.exe"))
        if len(apps) != 1:
            raise ValueError(f"В папке {bundle} должен быть один файл Nabirashka-*.exe.")
        powershell = shutil.which("pwsh") or dependency("powershell")
        application = ("-Application", str(apps[0]))
        checks = (
            ("Test-OrdinaryWpfLaunch.ps1", "ordinary", application),
            ("Test-TypingReview.ps1", "typing-review", application),
            ("Test-MenuEngineTransport.ps1", "transport", ()),
        )
        for script, proof, options in checks:
            subprocess.run([powershell, "-NoProfile", "-NonInteractive", "-File", str(ROOT / "app/windows" / script),
                            *options, "-OutputDirectory", str(output / proof)], cwd=ROOT, check=True)
        return
    env = test_environment(bundle) | {"GDK_BACKEND": "x11", "GSK_RENDERER": "cairo", "GTK_A11Y": "none",
                                      "GSETTINGS_BACKEND": "memory", "NABIRASHKA_UPDATE_OFFLINE": "1"}
    xvfb = dependency("xvfb-run")
    for suite in GTK_SUITES:
        with tempfile.TemporaryDirectory(prefix="nabirashka-native-") as profile:
            data, runtime = Path(profile) / "data", Path(profile) / "runtime"
            data.mkdir(mode=0o700)
            runtime.mkdir(mode=0o700)
            proof = output / suite
            proof.mkdir(parents=True, exist_ok=True)
            run_env = env | {"TOUCH_TYPING_QA_DATA_ROOT": str(Path(profile) / "qa"), "XDG_DATA_HOME": str(data),
                             "XDG_RUNTIME_DIR": str(runtime), "TOUCH_TYPING_QA_OUTPUT": str(proof)}
            subprocess.run([xvfb, "-a", "-s", "-screen 0 1280x720x24 -nolisten tcp", "dbus-run-session", "--",
                            "/usr/bin/python3", "-B", str(TESTS / (suite + ".py"))], env=run_env,
                           cwd=ROOT, timeout=150, check=True)


def check_release(archive, baselines):
    version = (ROOT / "VERSION").read_text(encoding="utf-8-sig").strip()
    dotnet = dependency("dotnet", "TOUCH_TYPING_DOTNET")
    subprocess.run([dotnet, "run", "--project", str(TESTS / "AppUpdateTests.csproj"), "-c", "Release", "--",
                    "--verify-package", str(archive), version, *map(str, baselines)], cwd=ROOT, check=True)


def main():
    parser = argparse.ArgumentParser(description="Проверки собранной Набирашки")
    commands = parser.add_subparsers(dest="command", required=True)
    for name in ("engine", "ui"):
        commands.add_parser(name).add_argument("bundle", type=Path)
    commands.choices["ui"].add_argument("--output", type=Path, default=Path("typing-check-results"))
    release = commands.add_parser("release")
    release.add_argument("archive", type=Path)
    release.add_argument("baselines", type=Path, nargs="+")
    args = parser.parse_args()
    if args.command == "engine":
        check_engine(args.bundle.resolve())
    elif args.command == "ui":
        check_ui(args.bundle.resolve(), args.output.resolve())
    else:
        check_release(args.archive.resolve(), [archive.resolve() for archive in args.baselines])


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        raise SystemExit(str(error)) from error
