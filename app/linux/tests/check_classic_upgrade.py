"""Keep an ordinary second cycle over an Ubuntu upgrade and the old desktop launcher.

The default path exercises the installer with a local release response in CI.
--published drives the actual Updates card and GitHub channel after publication.
"""
import argparse
import hashlib
import os
from pathlib import Path
import re
import subprocess
import tempfile
from xml.etree import ElementTree

from Xlib import display

from check_installed_classic import run
from check_installed_launch import ROOT, find_window, install, installed_home, picture, press, wait_for
from check_public_handoff import apply_update, close_home, verify_update, window_for


def version(path):
    match = re.fullmatch(r"touch-typing-v(\d+\.\d+\.\d+)-linux-x64\.tar\.gz", path.name)
    assert match, path
    return match[1]


def check(older, current, proof, published):
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    source = (proof / "SOURCE-SHA.txt").read_text().strip()
    assert re.fullmatch("[0-9a-f]{40}", source)
    pins = dict(row.split()[::-1] for row in (ROOT / ".github/desktop-baselines.sha256").read_text().splitlines())
    with older.open("rb") as archive:
        assert hashlib.file_digest(archive, "sha256").hexdigest() == pins[older.name]
    previous, target = version(older), version(current)
    old = tuple(map(int, previous.split(".")))
    assert (3, 3, 15) <= old < tuple(map(int, target.split(".")))
    with tempfile.TemporaryDirectory(prefix="Продолжение после обновления ") as root:
        home = Path(root) / "start"
        env = installed_home(home)
        env["GTK_A11Y"] = "atspi"
        if published:
            del env["NABIRASHKA_UPDATE_OFFLINE"]
        starter, menu, desktop = install(older, home, env)
        assert (starter.parent / "VERSION").read_text().strip() == previous
        original = menu.read_bytes()
        updates = home / "data/nabirashka/updates"
        server = display.Display()

        def upgrade():
            pointer = updates / "current.json"
            assert not pointer.exists()
            if published:
                subprocess.run(["gio", "launch", menu], env=env, cwd=home, check=True, timeout=10)
                window, pid = wait_for(lambda: window_for(server, starter), "old menu did not launch")
                picture(window, proof / "update-home.png")
                for _ in range(6):
                    press(server, "Tab")
                press(server, "Return")
                updated, window, child = apply_update(server, window, pid, old, pointer, target, current, proof)
                close_home(server, window, child)
            else:
                result = subprocess.run(
                    ["dotnet", "run", "--project", "app/linux/tests/AppUpdateTests.csproj",
                     "-c", "Release", "--no-build", "--", "--stage-linux-upgrade",
                     current, previous, target, updates],
                    cwd=ROOT, stdout=subprocess.PIPE, text=True, timeout=90, check=True)
                updated = Path(result.stdout.splitlines()[-1])
                assert updated == verify_update(pointer, target, current, source)
            assert menu.read_bytes() == desktop.read_bytes() == original
            print("PASS upgrade with original shortcuts", previous, target,
                  "GitHub" if published else "offline fixture", flush=True)
            return updated

        try:
            run(server, starter, menu, desktop, env, proof, upgrade=upgrade)
            assert menu.read_bytes() == desktop.read_bytes() == original
            result = ElementTree.parse(home / "data/TouchTypingStudio/progress.xml")
            assert len(result.findall("Results/TypingResult")) == 1
            assert not result.findtext("ClassicTypingDraft")
        except Exception:
            if (window := find_window(server)) is not None:
                picture(window, proof / "interrupted.png")
            raise
        finally:
            server.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("older", type=Path)
    parser.add_argument("current", type=Path)
    parser.add_argument("proof", type=Path)
    parser.add_argument("--published", action="store_true")
    args = parser.parse_args()
    check(args.older.resolve(), args.current.resolve(), args.proof.resolve(), args.published)
