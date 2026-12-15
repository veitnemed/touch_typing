"""Open diagnostics via an ordinary installed copy, only on a disposable Xvfb."""
import json
import os
import shutil
from pathlib import Path
import sys
import tempfile
from time import monotonic, sleep

from Xlib import display
import pyatspi

from check_installed_launch import (installed_home, install, launch, press, picture, saved_exercise,
                                    saved_transitions, wait_for)
from check_public_handoff import accessible, name_present


def focused(node):
    if node is None:
        return None
    if node.getState().contains(pyatspi.STATE_FOCUSED):
        return node
    for index in range(node.childCount):
        result = focused(node[index])
        if result is not None:
            return result


def labels(item):
    return ([item.name] if item.name else []) + [label for i in range(item.childCount)
                                               if item[i] for label in labels(item[i])]


def reach(server, expected):
    for attempt in range(85):
        accessible()
        current = focused(pyatspi.Registry.getDesktop(0))
        choice = labels(current) if current else []
        role = current.getRoleName() if current else ""
        print("TAB", attempt, role, str(choice)[:110], flush=True)
        if current is not None and current.name == expected:
            return
        press(server, "Tab")
    raise AssertionError("cannot focus " + expected)


def status_rect(window, label):
    """Measure the actual GTK label against the client area, not an ancestor's name."""
    accessible()

    def find(node):
        if node is None:
            return
        if node.getRole() == pyatspi.ROLE_LABEL and label in (node.name or ""):
            return node
        for index in range(node.childCount):
            if (item := find(node[index])) is not None:
                return item

    target = find(pyatspi.Registry.getDesktop(0))
    assert target is not None, label
    x, y, width, height = target.queryComponent().getExtents(pyatspi.WINDOW_COORDS)
    bounds = window.get_geometry()
    print("BOUNDS", label, (x, y, width, height), bounds.width, bounds.height, flush=True)
    assert x >= 0 and y >= 0 and width > 0 and height > 0
    assert x + width <= bounds.width and y + height <= bounds.height


def run(archive, proof):
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Диагностика GNOME ") as root:
            home = Path(root) / "start"
            env = installed_home(home)
            env["GTK_A11Y"] = "atspi"
            app, menu, desktop = install(archive, home, env)
            assert (app.parent / "BUILD_SHA").read_text().strip() == (proof / "SOURCE-SHA.txt").read_text().strip()
            with launch(server, menu, env, app) as window:
                picture(window, proof / "start.png")
                for _ in range(4):
                    press(server, "Tab")
                press(server, "Return")
                wait_for(lambda: name_present("Диагностика"), "missing diagnostic section")
                picture(window, proof / "settings.png")
                try:
                    reach(server, "Диагностика")
                    press(server, "space")
                    reach(server, "Запустить автопроверку")
                    picture(window, proof / "button.png")
                    press(server, "Return")
                    sleep(.7)
                    picture(window, proof / "running.png")
                    checks = home / "data/TouchTypingStudio/checks"
                    report = wait_for(lambda: next(checks.glob("*/report.json"), None), "report missing")
                    assert len(list(checks.glob("*/report.json"))) == 1
                    status_rect(window, "Автопроверка выполняется")
                    press(server, "Alt_L", "0")
                    wait_for(lambda: name_present("ЕЩЁ В NABIRASHKA"), "home did not open")
                    # Keep training in the real profile while Settings checks
                    # the archive in independent, disposable profiles.
                    for _ in range(2):
                        press(server, "Shift_L", "Tab")
                    press(server, "Return")
                    home_frame = picture(window, proof / "live.png")
                    saved_exercise(server, window, env, proof, "during", home_frame, 0)
                    assert json.loads(report.read_text())["status"] == "running"
                    press(server, "Alt_L", "0")
                    for _ in range(2):
                        press(server, "Tab")
                    press(server, "Return")
                    wait_for(lambda: name_present("Диагностика"), "settings did not reopen")
                    reach(server, "Диагностика")
                    press(server, "space")
                    sleep(.4)
                    picture(window, proof / "returned.png")
                    returned = [label for label, _ in accessible() if "Автопроверка" in label]
                    print("RETURNED", returned[:3], flush=True)
                    status_rect(window, "Автопроверка выполняется")
                    t = monotonic()
                    prev = None
                    while monotonic() - t < 620:
                        summary = json.loads(report.read_text())
                        rows = [(r["name"], r["status"], r["seconds"]) for r in summary["checks"]]
                        if len(rows) != prev:
                            print("CHECKS", len(rows), rows[-1:] or summary["status"], flush=True)
                            prev = len(rows)
                        if summary["status"] != "running":
                            break
                        sleep(2)
                    (proof / "report.json").write_text(report.read_text())
                    sleep(1)
                    picture(window, proof / "ready.png")
                    print("END", summary["status"], summary.get("error"), rows, flush=True)
                    for row in summary["checks"]:
                        if row["status"] != "passed":
                            log = (report.parent / row["log"]).read_text(errors="replace")
                            print("FAILED", row["name"], log[:900], flush=True)
                            for line in log.splitlines():
                                if "Error" in line or 'File "' in line or "assert " in line or "TIMED" in line:
                                    print("DETAIL", line[:520], flush=True)
                    if summary["status"] != "passed":
                        failed_frame = report.parent / "failure-window.png"
                        if failed_frame.is_file():
                            shutil.copyfile(failed_frame, proof / failed_frame.name)
                        compositor = report.parent / "compositor.log"
                        if compositor.exists():
                            print("GNOME", compositor.read_text(errors="replace")[-1200:], flush=True)
                    status_rect(window, "Отчёт ")
                    assert summary["status"] == "passed"
                    assert returned, "running status should survive leaving settings"
                    wait_for(lambda: name_present("Проверки пройдены"), "the final result was sent to a removed panel")
                    assert name_present("Открыто занятий Live в профиле Ubuntu — 77")
                    assert len(list(checks.glob("*/report.json"))) == 1
                    course, = [item for item in summary["checks"] if item["name"] == "live-course"]
                    assert course["summary"]["cards"] == 77 and course["summary"]["desktop"] == "ubuntu"
                    timer, = [item for item in summary["checks"] if item["name"] == "native-180-seconds"]
                    result = timer["summary"]
                    print("TIMER", result, flush=True)
                    assert result["seconds"] == 180 and result["episodes"] > 0 and timer["seconds"] >= 180
                    assert result["record"] >= result["solved"] > 0
                    shutil.copyfile(report.parent / "lab-result.png", proof / "timed-result.png")
                    assert saved_transitions(env) == 1
                    print("PASS public course, isolated GNOME diagnostics, active status on return and final result", flush=True)
                except Exception:
                    picture(window, proof / "interrupted.png")
                    raise
    finally:
        server.close()


if __name__ == "__main__":
    run(*map(Path, sys.argv[1:]))
