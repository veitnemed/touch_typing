"""Run only in an isolated Ubuntu Xvfb. Check actual release discovery and restart with keys."""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tarfile
import tempfile
from time import monotonic, sleep
from xml.etree import ElementTree

from gi.repository import GLib
import pyatspi
from Xlib import X, Xatom, display, error
from Xlib.protocol.event import ClientMessage
from check_installed_launch import installed_home, install, launch, press, picture, find_window, wait_for


def accessible():
    context = GLib.MainContext.default()
    for _ in range(80):
        if not context.pending():
            break
        context.iteration(False)
    def nodes(root):
        if root is None:
            return
        yield root
        try:
            for i in range(root.childCount):
                yield from nodes(root[i])
        except (GLib.Error, RuntimeError, IndexError):
            return
    result = []
    for it in nodes(pyatspi.Registry.getDesktop(0)):
        try:
            if it.name:
                result.append((it.name, it.getState().contains(pyatspi.STATE_FOCUSED)))
        except (GLib.Error, RuntimeError):
            continue
    return result


def name_present(name):
    return any(name in n for n, focused in accessible())


def focus(server, label):
    for _ in range(16):
        names = [n for n, focused in accessible() if focused]
        print("FOCUS", [n[:80] for n in names], flush=True)
        if label in names:
            return
        press(server, "Tab")
    raise AssertionError("could not reach " + label)


def window_for(server, expected):
    window = find_window(server)
    if not window:
        return None
    try:
        prop = window.get_full_property(server.intern_atom("_NET_WM_PID"), Xatom.CARDINAL)
        if not prop:
            return None
        pid = prop.value[0]
        argv = Path(f"/proc/{pid}/cmdline").read_bytes().split(b"\0")
        if os.fsencode(expected) not in argv:
            return None
        assert not any(b"--smoke" in arg for arg in argv)
        window.set_input_focus(X.RevertToParent, X.CurrentTime)
        server.sync()
        return window, pid
    except (error.BadWindow, FileNotFoundError):
        return None


def verify_update(current, target, published, source):
    pointer = json.loads(current.read_text())
    assert pointer["version"] == target and re.fullmatch("[a-f0-9]{32}", pointer["build"])
    root = current.parent / "versions" / pointer["build"] / "app"
    assert root.resolve().is_relative_to(current.parent.resolve())
    assert (root / "BUILD_SHA").read_text().strip() == source
    assert (root / "VERSION").read_text().strip() == target
    expected = set()
    with tarfile.open(published, "r:gz") as bundle:
        for file in bundle:
            if file.isdir():
                continue
            assert file.isfile()
            rel = Path(file.name).relative_to("touch-typing-linux-x64")
            assert ".." not in rel.parts and rel not in expected
            path = root / rel
            assert path.resolve().is_relative_to(root) and not path.is_symlink()
            with path.open("rb") as actual, bundle.extractfile(file) as public:
                assert hashlib.file_digest(actual, "sha256").digest() == hashlib.file_digest(public, "sha256").digest(), rel
            expected.add(rel)
    assert {f.relative_to(root) for f in root.rglob("*") if f.is_file()} == expected
    print("PASS every installed file matches the published Ubuntu package", len(expected), target, source, flush=True)
    return root / "touch_typing.py"


def saved(env):
    path = Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml"
    item, = ElementTree.parse(path).findall("Results/TypingResult")
    assert item.findtext("Activity") == "TypingPractice" and int(item.findtext("Errors")) > 0
    return tuple(item.findtext(k) for k in ("Activity", "Task", "Date", "Errors", "Completed"))


def run(server, env, app, menu, desktop, proof, target, published):
    initial = menu.read_bytes()
    assert not find_window(server)
    subprocess.run(["gio", "launch", menu], env=env, cwd=env["HOME"], timeout=10, check=True)
    window, pid = wait_for(lambda: window_for(server, app), "old menu did not launch")
    current = Path(env["XDG_DATA_HOME"]) / "nabirashka/updates/current.json"
    assert not current.exists()
    picture(window, proof/"01-first.png")
    for key in ("Return", "F5", "x", "q", "z", "Escape", "F10"):
        press(server, key)
    picture(window, proof/"02-old-typing.png")
    press(server, "Escape")
    press(server, "Alt_L", "0")
    original = saved(env)
    print("SAVED first", original[:2], flush=True)
    picture(window, proof/"03-dashboard.png")
    for _ in range(6):
        press(server, "Tab")
    press(server, "Return")
    try:
        wait_for(lambda: name_present("Доступна версия " + target), "release not found in the updates card")
        focus(server, "Обновить")
        picture(window, proof/"04-available.png")
        press(server, "Return")
        end = monotonic() + 150
        while not current.is_file() and monotonic() < end:
            if name_present("Обновление не завершено"):
                raise AssertionError("update reported an error")
            sleep(.35)
        assert current.is_file()
        wait_for(lambda: name_present("Версия " + target + " готова"), "new copy was not offered")
        updated = verify_update(current, target, published, (proof/"SOURCE-SHA.txt").read_text().strip())
        focus(server, "Перезапустить")
        picture(window, proof/"05-ready.png")
        press(server, "Return")
        window, child = wait_for(lambda: window_for(server, updated), "the update did not restart")
        assert child != pid
        picture(window, proof/"06-restart.png")
        assert saved(env) == original
        print("PASS restarted the new app and preserved the typing record", flush=True)
        for _ in range(3):
            press(server, "Tab")
        press(server, "Return")
        wait_for(lambda: name_present("Частые ошибки"), "the saved typing mistake is missing from progress")
        picture(window, proof/"07-progress.png")
    except Exception:
        if (visible := find_window(server)) is not None:
            picture(visible, proof/"interrupted.png")
            print("Labels", [name[:80] for name, _ in accessible() if any(k in name.lower() for k in
                  ("верс", "обнов", "прове", "загру", "запуст", "доступ", "готов", "подключ", "ошиб"))][:18])
        raise
    window.send_event(ClientMessage(window=window, client_type=server.intern_atom("WM_PROTOCOLS"),
                      data=(32, [server.intern_atom("WM_DELETE_WINDOW"), X.CurrentTime, 0, 0, 0])))
    server.flush()
    wait_for(lambda: not find_window(server) and not Path(f"/proc/{child}/exe").exists(), "restart did not exit")
    assert desktop.read_bytes() == menu.read_bytes() == initial
    with launch(server, desktop, env, updated) as reopened:
        picture(reopened, proof/"08-reopen.png")
        assert saved(env) == original
        try:
            wait_for(lambda: name_present("Установлена последняя версия") and name_present("Версия " + target),
                     "the original shortcut should now launch the latest version")
            for _ in range(6):
                press(server, "Tab")
            press(server, "Return")
            wait_for(lambda: name_present("Установлена актуальная версия"),
                     "expected the installed target to be current")
            picture(reopened, proof/"09-current.png")
        except Exception:
            print("Reopen", [n[:80] for n, _ in accessible() if any(k in n.lower() for k in
                  ("верс", "обнов", "прове", "загру", "запуст", "доступ", "готов", "подключ", "ошиб", "nabirashka"))][:18])
            picture(reopened, proof/"interrupted-end.png")
            raise
    print("PASS current release reached through the original desktop shortcut, saved result unchanged", flush=True)


def main(older, published, target, proof):
    if not (os.environ.get("DISPLAY") and os.environ.get("DBUS_SESSION_BUS_ADDRESS") and
            Path(os.environ.get("XAUTHORITY", "")).parent.name.startswith("xvfb-run.")):
        raise SystemExit("Use xvfb-run and dbus-run-session on an isolated display.")
    assert re.fullmatch(r"\d+\.\d+\.\d+", target)
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Обновление профиля ") as root:
            home = Path(root) / "testing"
            env = installed_home(home)
            env.pop("NABIRASHKA_UPDATE_OFFLINE")
            env["GTK_A11Y"] = "atspi"
            app, menu, desktop = install(Path(older), home, env)
            run(server, env, app, menu, desktop, Path(proof), target, Path(published))
    finally:
        server.close()


if __name__ == "__main__":
    main(*sys.argv[1:])
