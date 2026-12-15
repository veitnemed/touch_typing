"""Observe the installed GNOME Files on an isolated Ubuntu/Xvfb runner.

A separate desktop, a new DBus session and a fresh home are mandatory.
Only synthetic files are used. Nothing is read from an existing profile.
"""
import json
import os
from pathlib import Path
import subprocess
import sys
import time

from PIL import Image
from Xlib import X, display
import pyatspi


def call(*args):
    return subprocess.check_output(args, text=True, timeout=5).strip()


def walk(node, depth=0):
    if depth > 18:
        return
    try:
        state = node.getState()
        if state.contains(pyatspi.STATE_FOCUSED):
            yield node.getRoleName() + ": " + str(node.name)[:80]
        for child in node:
            if child:
                yield from walk(child, depth + 1)
    except (RuntimeError, LookupError, AttributeError):
        pass


def focus():
    return [name for app in pyatspi.Registry.getDesktop(0)
            if "nautilus" in (app.name or "").lower() or "files" in (app.name or "").lower()
            for name in walk(app)]


def main(proof):
    home = Path.home()
    assert Path.cwd().name.startswith("files-reference.") and home == Path.cwd() / "home"
    assert proof == Path.cwd() / "proof" and not (home / "Orders").exists()
    folder = home / "Orders"
    folder.mkdir()
    for i, n in enumerate([47, 8, 14, 30]):
        doc = folder / f"invoice-{i+1}.txt"
        doc.write_text("Sample receipt\n" * n)
        os.utime(doc, (1754000000 + i * 7200,) * 2)
    version = call("dpkg-query", "-W", "nautilus")
    print(version, flush=True)
    proc = subprocess.Popen(["nautilus", "--new-window", str(folder)])
    try:
        for _ in range(400):
            seen = subprocess.run(["xdotool", "search", "--onlyvisible", "--name", "Orders"],
                                  capture_output=True, text=True)
            if seen.stdout.strip():
                break
            time.sleep(.15)
        assert seen.stdout.strip(), "Orders never mapped"
        win = seen.stdout.splitlines()[-1]
        desktop = display.Display()
        root = desktop.screen().root
        rect = root.get_geometry()
        call("xdotool", "windowfocus", "--sync", win)
        time.sleep(1)
        frames = []

        def record(*keys):
            for key in keys:
                call("xdotool", "key", "--clearmodifiers", key)
                time.sleep(.16)
            time.sleep(.22)
            index = len(frames)
            try:
                where = focus()
            except Exception as err:
                where = [type(err).__name__]
            print(index, list(keys), where, flush=True)
            frame = f"step-{index:02}.png"
            bitmap = root.get_image(0, 0, rect.width, rect.height, X.ZPixmap, 0xffffffff)
            Image.frombytes("RGB", (rect.width, rect.height), bitmap.data, "raw", "BGRX").save(proof / frame)
            frames.append({"keys": keys, "focused": where, "image": frame})

        record("ctrl+1", "Home")
        record("F10")
        record("Escape")
        for _ in range(3):
            record("Tab")
        record("space")
        for _ in range(4):
            record("Down")
        record("Return")
        record("Tab")
        record("Home")
        record("Down")
        record("F10", "Escape", "Tab", "Tab", "Tab", "space")
        record("Home", "Down", "Down")
        record("Return")
        record("Tab", "Home")
        record("End")
        (proof / "focus.json").write_text(json.dumps(dict(version=version, frames=frames), indent=2) + "\n")
    finally:
        proc.terminate()
        proc.wait(timeout=8)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())
