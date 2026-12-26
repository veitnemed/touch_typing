"""Run the same desktop checks locally and in CI against an explicit build."""
import argparse
from contextlib import ExitStack
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[1]
TESTS = ROOT / "app/linux/tests"
ENGINE_SUITES = (
    "test_launcher", "test_linux_installer", "test_packaged_checks", "test_release_manifest", "test_publish_desktop", "test_windows_archive", "test_profile_upgrade", "test_training_plan", "test_course_continuity", "test_desktop_stage", "test_check_groups", "test_engine_menu_transport", "test_library_refresh", "test_active_keyboard_layout",
    "test_typing_session", "test_typing_geometry", "test_fresh_attempts", "test_typing_key_accuracy",
    "test_typing_accuracy_storage", "test_settings_commit", "test_paint_settings", "test_learning_journey", "test_typing_error_pause", "test_mixed_typing", "test_classic_cycles", "test_registered_keyboard",
    "test_curated_typing_practice", "test_typing_variety", "test_typing_course_modes", "test_dataclasses_course",
    "test_typing_input_outcome", "test_first_correct_input",
    "test_practice_exam_rules", "test_true_type", "test_code_practice", "test_typing_review",
    "test_typing_exams", "test_exam_material_variety", "test_exam_recovery",
    "test_shortcut_presets", "test_shortcut_review", "test_selection_live", "test_night_express",
    "test_field_assignments", "test_live_broadcast", "test_field_chrome_protocol", "test_web_documents", "test_web_dossier", "test_field_desktop", "test_live_tab_scope", "test_field_file_state", "test_field_folders", "test_field_terminal", "test_field_terminal_source_proof", "test_field_terminal_ids", "test_terminal_search_course", "test_field_powershell_input", "test_field_powershell_streams",
    "test_terminal_basics", "test_field_terminal_results", "test_shell_reuse", "test_field_previews", "test_live_visual_fields", "test_studio_symbols", "test_editor_workshop", "test_cell_notebook_workflow", "test_notebook_navigation", "test_editor_context_routes", "test_diagnostic_panel", "test_diagnostic_adaptation", "test_catalog_review", "test_catalog_search", "test_concurrent_evidence", "test_live_ownership", "test_repeat_ownership",
    "test_x11_physical_keyboard", "test_live_practice_flow", "test_live_clock", "test_live_adaptation", "test_terminal_adaptation", "test_live_skill_evidence", "test_live_source_search", "test_clipboard_credit", "test_precision_navigation", "test_document_selection", "test_journal_extract", "test_field_editor_navigation_evidence", "test_live_notebook_protocol",
    "test_signal_badges", "test_signal_files", "test_signal_shifts", "test_field_correspondence", "test_workday_change_draft", "test_signal_archive",
)
GTK_SUITES = (
    "test_diagnostic_route_x11", "test_catalog_review_x11",
    "test_app_update_gtk", "test_true_type_x11", "test_typing_records_gtk", "test_typing_cycles_native",
    "test_bilingual_pause_native", "test_paint_x11", "test_home_focus_x11", "test_mouse_restrictions_x11", "test_typing_progress_x11", "test_ui_scale_x11",
    "test_typing_error_pause_x11", "test_true_type_feedback_x11", "test_live_pause_focus_x11",
    "test_shortcut_presets_native", "test_live_transitions_native", "test_live_guide_layout_native", "test_typing_mixed_native",
    "test_code_practice_native", "test_typing_review_native", "test_typing_responsive_x11",
    "test_live_input_responsive_x11", "test_terminal_practical_native_x11", "test_terminal_powershell_native_x11",
    "test_exams_native", "test_desktop_289_x11", "test_exam_recovery_x11",
    "test_typing_save_retry_x11", "test_selection_live_x11", "test_night_express_x11", "test_broadcast_x11", "test_campaign_time_x11", "test_campaign_replay_x11", "test_night_folder_x11", "test_web_dossier_x11", "test_field_live_x11", "test_field_controls_x11", "test_field_selection_x11", "test_shell_input_x11", "test_shell_search_x11", "test_live_navigation_x11", "test_live_problems_x11", "test_shift_mail_x11", "test_field_basics_x11", "test_field_previews_x11", "test_f7_hud_x11", "test_workshop_x11", "test_workshop_layout_x11", "test_vscode_workbench_x11", "test_workshop_notebook_x11", "test_workshop_chart_x11",
    "test_signal_gtk_workday_x11", "test_signal_gtk_practice_x11", "test_practice_recall_x11", "test_aircheck_gtk_x11", "test_live_notebook_gtk_x11", "test_live_history_gtk_x11", "test_live_sites_gtk_x11", "test_live_save_guard_x11", "test_live_outcomes_x11",
    "test_signal_gtk_cue", "test_signal_gtk_notebook", "test_dashboard_x11", "test_exam_events_x11",
    "test_practice_catalog_x11", "test_menu_engine_recovery_x11", "test_mode_options_native", "test_typing_theme_x11",
    "test_arcade_catalog_native", "test_typing_visuals_x11", "test_workout_effects_x11",
    "test_shortcut_catalog_native", "test_shortcut_review_native", "test_theme_transition_x11",
    "test_update_focus_x11",
    # Keep the ten-minute wall-clock test on the lighter first shard.
    "test_practice_duration_x11", "test_route_lifetime_x11", "test_guide_x11", "test_catalog_return_x11",
    "test_number_phrases_x11", "test_dataclasses_reader_x11", "test_python_attributes_x11",
)


def dependency(executable, setting=None):
    path = (os.environ.get(setting) if setting else None) or shutil.which(executable)
    if not path:
        raise RuntimeError(f"Для этой проверки нужен {executable}.")
    return path


def require_linux_bundle(bundle):
    # Use the checkout as the list of expected files only. A partial bundle must
    # fail before the test interpreter can import a missing module from source.
    manifest = "runtime-files.txt"
    expected = (ROOT / "app/linux" / manifest).read_text(encoding="utf-8").splitlines()
    packed = bundle / manifest
    if (packed.is_symlink() or not packed.is_file() or
            packed.read_text(encoding="utf-8").splitlines() != expected):
        raise ValueError(f"Список {packed} отсутствует или не совпадает с проверяемой версией.")
    for row in expected:
        mode, name = row.split(maxsplit=1)
        target = bundle / name
        if target.is_symlink() or not target.is_file():
            raise ValueError(f"В сборке отсутствует обычный файл {target}.")
        if mode == "755" and not os.access(target, os.X_OK):
            raise ValueError(f"Файл {target} нельзя запустить.")


def test_environment(bundle):
    windows = platform.system() == "Windows"
    runtime = "TouchTyping.Engine.exe" if windows else "TouchTyping.Engine"
    engine = bundle / "engine" / runtime
    if not engine.is_file():
        raise ValueError(f"Не найден движок {engine}. Укажите распакованную сборку.")
    env = os.environ | {"TOUCH_TYPING_ENGINE": str(engine)}
    if windows:
        return env
    if engine.is_symlink() or engine.parent.is_symlink() or not os.access(engine, os.X_OK):
        raise ValueError(f"Нужен исполняемый файл движка в самой сборке {engine}.")
    require_linux_bundle(bundle)
    return env | {"PYTHONNOUSERSITE": "1", "PYTHONSAFEPATH": "1",
                  "PYTHONPATH": os.pathsep.join(map(str, (bundle, TESTS, ROOT)))}


def check_engine(bundle):
    env = test_environment(bundle)
    if platform.system() == "Windows":
        dotnet = dependency("dotnet", "TOUCH_TYPING_DOTNET")
        for regression in ("SharedRegression", "TypingLatencyTests", "TypingReviewTests"):
            subprocess.run([dotnet, "run", "--project", str(TESTS / (regression + ".csproj")), "-c", "Release"],
                           cwd=ROOT, env=env, check=True)
        return
    with ExitStack() as cleanup:
        if not env.get("TOUCH_TYPING_BASELINE_DIR"):
            root = cleanup.enter_context(tempfile.TemporaryDirectory(prefix="nabirashka-baselines-"))
            version = (ROOT / "VERSION").read_text(encoding="utf-8-sig").strip().partition("-")[0]
            subprocess.run([sys.executable, ".github/fetch_desktop_baselines.py", "linux", root, "--before", version],
                           cwd=ROOT, check=True)
            env["TOUCH_TYPING_BASELINE_DIR"] = root
        subprocess.run([sys.executable, "-B", "-m", "run_engine_suites", *ENGINE_SUITES],
                       cwd=ROOT, env=env, check=True)


def gtk_partition(part):
    # Reuse the local list, ordering and launch flags. Each suite is assigned
    # exactly once. Fail on an invalid or empty partition instead of silently
    # declaring a partial run successful.
    index, count = map(int, part.split("/"))
    if not 1 <= index <= count <= len(GTK_SUITES):
        raise ValueError(f"Invalid GTK partition {part}")
    return GTK_SUITES[index-1::count]


def check_ui(bundle, output, windows_group="all", gtk_part="1/1"):
    if platform.system() == "Windows":
        apps = list(bundle.glob("Nabirashka-*.exe"))
        if len(apps) != 1:
            raise ValueError(f"В папке {bundle} должен быть один файл Nabirashka-*.exe.")
        if os.environ.get("GITHUB_ACTIONS") != "true":
            raise RuntimeError("Нативные проверки Windows требуют отдельного рабочего стола GitHub Actions.")
        powershell = shutil.which("pwsh") or dependency("powershell")
        application = ("-Application", str(apps[0]))
        checks = (
            ("Test-SelectionTraining.ps1", "selection", application),
            ("Test-OrdinaryWpfLaunch.ps1", "ordinary", application),
            ("Test-TypingReview.ps1", "typing-review", (*application, "-VerifySaveRetry")),
            ("Test-MenuEngineTransport.ps1", "transport", ()),
        )
        if windows_group != "all":
            checks = tuple(check for check in checks if (check[1] == "selection") == (windows_group == "editor"))
        if any((output / proof).exists() for _, proof, _ in checks):
            output = Path(tempfile.mkdtemp(prefix="run-", dir=output))
        if windows_group != "editor":
            course = bundle / "course"
            subprocess.run([str(course / "python/python.exe"), "-IB", "-X", "utf8",
                            str(ROOT / "app/windows/test_course_reader.py"), str(course)],
                           check=True, timeout=480)
        failed = []
        for script, proof, options in checks:
            test_env = os.environ | {"TOUCH_TYPING_QA_LEGACY_LIVE": "0"}
            if proof == "ordinary":
                test_env.update(TOUCH_TYPING_QA_LEGACY_LIVE="1",
                                NABIRASHKA_DEV_PROFILE=str(output / proof / "profile"))
            result = subprocess.run([powershell, "-NoProfile", "-NonInteractive", "-File",
                                     str(ROOT / "app/windows" / script), *options, "-OutputDirectory", str(output / proof)],
                                    cwd=ROOT, env=test_env)
            if result.returncode:
                failed.append(f"{script} ({result.returncode})")
        if failed:
            raise RuntimeError("Не прошли проверки Windows: " + ", ".join(failed))
        return
    # This isolated demonstration branch records a single native real-time
    # video. It never substitutes for release validation on any other branch.
    if os.environ.get("GITHUB_REF_NAME") == "codex/nav356-continuous-video-proof" and gtk_part == "1/3":
        check_gtk(bundle, output, ("navigation_human_demo",), gtk_part)
        return
    check_gtk(bundle, output, gtk_partition(gtk_part), gtk_part)


def check_gtk(bundle, output, suites, gtk_part):
    env = test_environment(bundle) | {"GDK_BACKEND": "x11", "GSK_RENDERER": "cairo", "GTK_A11Y": "none",
                                      "GSETTINGS_BACKEND": "memory", "NABIRASHKA_UPDATE_OFFLINE": "1"}
    xvfb = dependency("xvfb-run")
    for suite in suites:
        print(f'GTK {gtk_part} starting {suite}', flush=True)
        started = time.monotonic()
        with tempfile.TemporaryDirectory(prefix="nabirashka-native-") as profile:
            data, runtime = Path(profile) / "data", Path(profile) / "runtime"
            data.mkdir(mode=0o700)
            runtime.mkdir(mode=0o700)
            (Path(profile) / "qa").mkdir(mode=0o700)
            proof = output / suite
            proof.mkdir(parents=True, exist_ok=True)
            run_env = env | {"TOUCH_TYPING_QA_DATA_ROOT": str(Path(profile) / "qa"), "XDG_DATA_HOME": str(data),
                             "XDG_RUNTIME_DIR": str(runtime), "TOUCH_TYPING_QA_OUTPUT": str(proof)}
            # Keep regression coverage of the dormant scenarios separate from the public Live catalog.
            archived = (suite.startswith(("test_live_", "test_terminal_")) and suite not in ("test_live_navigation_x11", "test_live_problems_x11", "test_live_notebook_gtk_x11", "test_live_history_gtk_x11", "test_live_sites_gtk_x11", "test_live_save_guard_x11", "test_live_outcomes_x11")) or suite in (
                "test_exams_native", "test_menu_engine_recovery_x11", "test_mode_options_native", "test_workout_effects_x11",
                "test_practice_focus_x11", "test_layout_switch_focus_x11", "test_arcade_surfaces_x11")
            run_env["TOUCH_TYPING_QA_LEGACY_LIVE"] = "1" if archived else "0"
            if archived:
                run_env["NABIRASHKA_DEV_PROFILE"] = str(data)
            if suite == "test_shortcut_catalog_native":
                run_env.setdefault("TT_CATALOG_REPEATS", "2")
            large = ("test_course_route_x11", "test_catalog_review_x11", "test_diagnostic_route_x11", "test_practice_duration_x11", "test_desktop_289_x11", "test_exam_recovery_x11", "test_selection_live_x11", "test_night_express_x11", "test_broadcast_x11", "test_campaign_time_x11", "test_campaign_replay_x11", "test_night_folder_x11", "test_web_dossier_x11", "test_field_live_x11", "test_field_controls_x11", "test_field_selection_x11", "test_shell_input_x11", "test_shell_search_x11", "test_live_navigation_x11", "test_live_problems_x11", "test_shift_mail_x11", "test_field_basics_x11", "test_field_previews_x11", "test_f7_hud_x11",
                     "test_workshop_x11", "test_workshop_layout_x11", "test_vscode_workbench_x11", "test_workshop_notebook_x11", "test_workshop_chart_x11", "test_signal_gtk_workday_x11", "test_signal_gtk_practice_x11", "test_practice_recall_x11", "test_aircheck_gtk_x11", "test_live_notebook_gtk_x11", "test_live_history_gtk_x11", "test_live_sites_gtk_x11", "test_live_save_guard_x11", "test_live_outcomes_x11",
                     "test_dashboard_x11", "test_exam_events_x11", "test_workout_effects_x11", "test_true_type_x11")
            size = ("1440x900x24" if suite == "navigation_human_demo" else
                    "1920x1080x24" if suite in large else "1280x720x24")
            subprocess.run([xvfb, "-a", "-s", f"-screen 0 {size} -nolisten tcp", "dbus-run-session", "--",
                            "/usr/bin/python3", "-B", str(TESTS / (suite + ".py"))], env=run_env,
                           cwd=ROOT, timeout={"test_practice_duration_x11": 720, "test_course_route_x11": 240,
                                              "test_field_selection_x11": 240,
                                              # Both complete EN/RU navigation sessions and migrated-profile replay.
                                              "test_true_type_x11": 360}.get(suite, 150), check=True)
            print(f'GTK {gtk_part} passed {suite} in {time.monotonic() - started:.1f} s', flush=True)


def check_release(archive, baselines, baseline_dir):
    if not archive.is_file():
        raise ValueError(f"Файл архива не найден: {archive}")
    version = (ROOT / "VERSION").read_text(encoding="utf-8-sig").strip()
    dotnet = dependency("dotnet", "TOUCH_TYPING_DOTNET")
    command = [dotnet, "run", "--project", str(TESTS / "AppUpdateTests.csproj"), "-c", "Release"]
    subprocess.run(command, cwd=ROOT, check=True)
    if "-beta." in version:
        print("Проверка обновления из стабильных выпусков применяется к стабильным архивам.")
        return
    if baseline_dir is not None:
        suffix = "-windows-x64.zip" if platform.system() == "Windows" else "-linux-x64.tar.gz"
        baseline_names = [line.split()[1] for line in (ROOT / ".github/desktop-baselines.sha256")
                          .read_text(encoding="utf-8").splitlines()]
        candidate = tuple(map(int, version.split(".")))
        for name in baseline_names:
            if not name.endswith(suffix):
                continue
            archived = name.removeprefix("touch-typing-v").removesuffix(suffix)
            if tuple(map(int, archived.split("."))) < candidate:
                baselines.append(baseline_dir / name)
    if not baselines:
        raise ValueError("Укажите хотя бы один прошлый стабильный архив или --baseline-dir.")
    subprocess.run([*command, "--no-build", "--", "--verify-package", str(archive), version, *map(str, baselines)],
                   cwd=ROOT, check=True)
    if (platform.system() == "Windows" and os.environ.get("WINDOWS_SUITE") == "desktop"
            and baseline_dir and version in ("3.5.0", "3.5.1", "3.5.2")):
        subprocess.run([sys.executable, "-B", TESTS / "plan_upgrade.py", baseline_dir, archive, version],
                       cwd=ROOT, check=True)


def main():
    parser = argparse.ArgumentParser(description="Проверки собранной Набирашки")
    commands = parser.add_subparsers(dest="command", required=True)
    for name in ("engine", "ui", "history"):
        commands.add_parser(name).add_argument("bundle", type=Path)
    history = commands.choices["history"]
    history.add_argument("--baseline-dir", type=Path, required=True)
    history.add_argument("--output", type=Path, required=True)
    commands.choices["ui"].add_argument("--output", type=Path, default=Path("typing-check-results"))
    commands.choices["ui"].add_argument("--gtk-part", default="1/1", metavar="INDEX/COUNT")
    commands.choices["ui"].add_argument("--windows-group", choices=("all", "editor", "desktop"), default="all")
    release = commands.add_parser("release")
    release.add_argument("archive", type=Path)
    release.add_argument("baselines", type=Path, nargs="*")
    release.add_argument("--baseline-dir", type=Path)
    args = parser.parse_args()
    if args.command == "engine":
        check_engine(args.bundle.resolve())
    elif args.command == "history":
        os.environ["TOUCH_TYPING_BASELINE_DIR"] = str(args.baseline_dir.resolve())
        check_gtk(args.bundle.resolve(), args.output.resolve(), ("test_previous_record_x11",), "history")
    elif args.command == "ui":
        check_ui(args.bundle.resolve(), args.output.resolve(), args.windows_group, args.gtk_part)
    else:
        check_release(args.archive.resolve(), [archive.resolve() for archive in args.baselines],
                      args.baseline_dir.resolve() if args.baseline_dir is not None else None)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        raise SystemExit(str(error)) from error
