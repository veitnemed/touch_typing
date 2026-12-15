"""Read the Files exercise as delivered in the installed Ubuntu app."""
import os
from pathlib import Path
import re
import sys
import tempfile
from xml.etree import ElementTree

from Xlib import display

from check_installed_journal import enter, reach, snapshot
from check_installed_launch import installed_home, install, launch, press, picture, wait_for
from check_public_handoff import accessible, name_present


def open_file_practice(server, window, proof):
    snapshot(window, proof, "00-home")
    for key in ("Tab", "Tab", "Return"):
        press(server, key)
    wait_for(lambda: name_present("Ubuntu. Тренировки 0/10"), "Live card missing")
    assert reach(server, "Ubuntu. Тренировки 0/10") == 0
    press(server, "Return")
    wait_for(lambda: name_present("Одно задание"), "catalog did not open")
    reach(server, "Одно задание")
    press(server, "Return")
    reach(server, "Отбор файла по размеру")
    snapshot(window, proof, "01-lesson")
    press(server, "Return")
    snapshot(window, proof, "02-job")


def explore(server, window, proof):
    open_file_practice(server, window, proof)
    print("VISIBLE", [s[:150] for s, _ in accessible()][:24], flush=True)
    for i, keys in enumerate(("Alt_L+2", "Home", "F10", "Escape", "Tab", "Tab", "Tab", "space",
                              "Down", "Down", "Down", "Down", "Return", "Tab", "Home", "End"), 3):
        press(server, *keys.split("+"))
        snapshot(window, proof, f"{i:02}-{keys}")
    for key in ("Escape", "Left", "Return"):
        press(server, key)
    snapshot(window, proof, "20-back")


def main(archive, proof):
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Сортировка ") as root:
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
