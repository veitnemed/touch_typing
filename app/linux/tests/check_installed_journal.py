"""Drive the README by XTest, without inspecting the app's engine or state."""
import os
from pathlib import Path
import re
import sys
import tempfile
from time import sleep

import pyatspi
from Xlib import display
from check_settings_diagnostics import focused, labels

from check_installed_launch import installed_home, install, launch, press, picture, wait_for
from check_public_handoff import accessible, name_present


def snapshot(window, proof, name):
    picture(window, proof / f"{name}.png")
    items = [(text[:400], focused) for text, focused in accessible()]
    print("PAGE", name, "COUNT", len(items), "FOCUS", [s[:180] for s, selected in items if selected])
    print("TEXT", [s[:166] for s, _ in items if len(s)>3][:25], flush=True)


def reach(server, title):
    for n in range(25):
        accessible()
        node = focused(pyatspi.Registry.getDesktop(0))
        items = labels(node) if node is not None else []
        print("TAB", n, node.getRoleName() if node else "", repr(node.name) if node else "", items[:6], flush=True)
        if any(title in name for name in items):
            return
        press(server, "Tab")
    raise AssertionError("Could not reach " + title)


def enter(server, value):
    for char in value:
        if char == "_":
            press(server, "Shift_L", "minus")
        else:
            assert (char.isascii() and char.isalnum()) or char in ".-"
            press(server, {".": "period", "-": "minus"}.get(char, char))


def explore(server, window, proof):
    snapshot(window, proof, "00-dashboard")
    for key in ("Tab", "Tab", "Return"):
        press(server, key)
    snapshot(window, proof, "01-live")
    reach(server, "VS Code")
    press(server, "Return")
    wait_for(lambda: name_present("Одно задание"), "catalog did not open")
    reach(server, "Одно задание")
    press(server, "Return")
    press(server, "Control_L", "f")
    enter(server, "f3")
    press(server, "Return")
    snapshot(window, proof, "02-result")
    press(server, "Return")
    snapshot(window, proof, "03-instruction")
    task = wait_for(lambda: next((m for name, _ in accessible()
        if (m := re.search(r"из ([a-z0-9._-]+) в ([a-z0-9._-]+) 2 строки с «([a-z0-9_]+) · утверждено»", name))), None),
        "the active file and the task are missing")
    source, dest, ticket = task.groups()
    print("TASK", source, dest, ticket, flush=True)
    press(server, "Control_L", "p")
    enter(server, source)
    snapshot(window, proof, "04-sources")
    press(server, "Return")
    snapshot(window, proof, "05-document")
    press(server, "Control_L", "f")
    enter(server, ticket)
    snapshot(window, proof, "06-first")
    press(server, "F3")
    snapshot(window, proof, "07-second")
    press(server, "Escape")
    for _ in range(2):
        press(server, "Control_L", "l")
    snapshot(window, proof, "08-selection")
    print("PASS inspected journal, search and two selected lines", flush=True)


def main(archive, proof):
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Журнал заданий ") as root:
            home = Path(root) / "start"
            env = installed_home(home)
            env["GTK_A11Y"] = "atspi"
            app, menu, desktop = install(archive, home, env)
            assert (app.parent / "BUILD_SHA").read_text().strip() == (proof / "SOURCE-SHA.txt").read_text().strip()
            with launch(server, menu, env, app) as window:
                try:
                    explore(server, window, proof)
                except Exception:
                    snapshot(window, proof, "failure")
                    raise
    finally:
        server.close()


if __name__ == "__main__":
    main(*map(Path, sys.argv[1:]))
