"""Complete two different VS Code lessons on either side of an actual Ubuntu update."""
from hashlib import sha256
import json
import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory

from Xlib import display

from check_installed_journal import explore, reach, score, snapshot, workbook
from check_installed_launch import install, installed_home, launch, press, wait_for
from check_public_handoff import apply_update, close_home, window_for


def card(server, window, proof, count, name):
    for key in ("Tab", "Tab", "Return"):
        press(server, key)
    assert reach(server, f"VS Code. Тренировки {count}/11 · Навыки 0/6.") == 2
    snapshot(window, proof, name)


def run(older, published, proof, server, home):
    env = installed_home(home)
    env["GTK_A11Y"] = "atspi"
    del env["NABIRASHKA_UPDATE_OFFLINE"]
    app, menu, desktop = install(older, home, env)
    assert (app.parent / "VERSION").read_text().strip() == "3.3.15"
    original = menu.read_bytes()
    pointer = home / "data/nabirashka/updates/current.json"
    with launch(server, menu, env, app) as window:
        explore(server, window, proof)
    first = score(env, "field-code-11", 3)
    with launch(server, desktop, env, app) as window:
        card(server, window, proof, 1, "before-update")
    assert score(env, "field-code-11", 3) == first and not pointer.exists()
    print("PASS old release saved a journal record and reopened at 1/11", flush=True)

    subprocess.run(["gio", "launch", menu], env=env, cwd=home, check=True, timeout=10)
    window, pid = wait_for(lambda: window_for(server, app), "original launcher failed")
    reach(server, "Обновления")
    press(server, "Return")
    updated, window, child = apply_update(server, window, pid, (3, 3, 15), pointer, "3.4.0", published, proof)
    close_home(server, window, child)
    assert menu.read_bytes() == desktop.read_bytes() == original
    assert score(env, "field-code-11", 3) == first

    with launch(server, desktop, env, updated) as window:
        card(server, window, proof, 1, "after-update")
        assert score(env, "field-code-11", 3) == first
        workbook(server, window, proof)
    second = score(env, "field-code-02", 7)
    with launch(server, menu, env, updated) as window:
        card(server, window, proof, 2, "both-after-update")
    assert menu.read_bytes() == desktop.read_bytes() == original
    current = score(env, "field-code-11", 3)
    assert first == current and score(env, "field-code-02", 7) == second
    results = dict(previous="3.3.15", target="3.4.0", originalLaunchers=True,
                   completed=[1, 1, 2], catalog=11, correct=[3, 7], errors=[0, 0],
                   journalBefore=sha256(first).hexdigest(), journalAfter=sha256(current).hexdigest(),
                   workbook=sha256(second).hexdigest())
    (proof / "records.json").write_text(json.dumps(results, indent=2) + "\n")
    print("PASS original journal best unchanged after upgrade, workbook and relaunch at 2/11", flush=True)


if __name__ == "__main__":
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    server = display.Display()
    try:
        with TemporaryDirectory(prefix="Два задания ") as root:
            run(*map(Path, sys.argv[1:]), server, Path(root) / "profile")
    finally:
        server.close()
