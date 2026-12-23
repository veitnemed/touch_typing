"""Check the latest public release, keyboard restart and the original shortcuts.

Run only on a disposable Ubuntu Xvfb after checking both public downloads against
their release digests. Arguments are the previous tarball, current tarball,
current version without v, and a fresh directory containing SOURCE-SHA.txt.
This test contacts the real release channel. It is intentionally independent
of offline pre-publication acceptance.
"""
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
from check_installed_launch import (installed_home, install, launch, press, picture, find_window, wait_for,
                                    saved_exercise, saved_transitions)
from check_installed_tour import saved as saved_commands


def accessible(*, descriptions=False):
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
            text = it.description if descriptions else it.name
            if text:
                result.append((text, it.getState().contains(pyatspi.STATE_FOCUSED)))
        except (GLib.Error, RuntimeError):
            continue
    return result


def name_present(name):
    return any(name in n for n, focused in accessible())


def focus(server, label):
    for tabs in range(16):
        names = [n for n, focused in accessible() if focused]
        print("FOCUS", [n[:80] for n in names], flush=True)
        if label in names:
            return tabs
        press(server, "Tab")
    raise AssertionError("could not reach " + label)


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


def legacy_card(server, caption):
    # The old, composite button can have an empty name. Inspect the visible
    # labels under the focused control before pressing Enter on the card.
    for i in range(24):
        accessible()
        item = focused(pyatspi.Registry.getDesktop(0))
        names = labels(item) if item is not None else []
        print("LEGACY", i, item.getRoleName() if item else "", names[:4], flush=True)
        if caption in names and item.getRole() == pyatspi.ROLE_PUSH_BUTTON:
            return
        press(server, "Tab")
    raise AssertionError("Legacy card not reachable: " + caption)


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


def apply_update(server, window, pid, old, current, target, published, proof):
    wait_for(lambda: name_present("Доступна версия " + target) and name_present("Обновить"), "release not found in the updates card")
    focus(server, "Обновить")
    picture(window, proof / "04-available.png")
    press(server, "Return")
    end = monotonic() + 150
    while not current.is_file() and monotonic() < end:
        if name_present("Обновление не завершено"):
            raise AssertionError("update reported an error")
        sleep(.35)
    assert current.is_file()
    wait_for(lambda: name_present("Версия " + target + " готова"), "new copy was not offered")
    updated = verify_update(current, target, published, (proof / "SOURCE-SHA.txt").read_text().strip())
    tabs = focus(server, "Перезапустить")
    print("Restart button reached after", tabs, "Tab presses", flush=True)
    if old >= (3, 3, 11):
        assert tabs == 0, "focus was lost during the download"
    picture(window, proof / "05-ready.png")
    press(server, "Return")
    window, child = wait_for(lambda: window_for(server, updated), "the update did not restart")
    assert child != pid
    picture(window, proof / "06-restart.png")
    return updated, window, child


def close_home(server, window, child):
    window.send_event(ClientMessage(window=window, client_type=server.intern_atom("WM_PROTOCOLS"),
                      data=(32, [server.intern_atom("WM_DELETE_WINDOW"), X.CurrentTime, 0, 0, 0])))
    server.flush()
    wait_for(lambda: not find_window(server) and not Path(f"/proc/{child}/exe").exists(), "restart did not exit")


def saved(env):
    path = Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml"
    item, = ElementTree.parse(path).findall("Results/TypingResult")
    assert item.findtext("Activity") == "TypingPractice" and int(item.findtext("Errors")) > 0
    assert item.findtext("Completed") == "false"
    return tuple(item.findtext(k) for k in ("Activity", "Task", "Date", "Errors", "Completed",
                                            "Count", "Language", "PracticeAttemptId", "ErrorEvidence",
                                            "TimingEvidence", "ConfusionEvidence", "Weak", "FirstMs"))


def run(server, env, app, menu, desktop, proof, target, published):
    old = tuple(map(int, (app.parent / "VERSION").read_text().strip().split(".")))
    assert old < tuple(map(int, target.split(".")))
    commands = old >= (3, 3, 9)
    live = old >= (3, 3, 7)
    initial = menu.read_bytes()
    assert not find_window(server)
    subprocess.run(["gio", "launch", menu], env=env, cwd=env["HOME"], timeout=10, check=True)
    window, pid = wait_for(lambda: window_for(server, app), "old menu did not launch")
    current = Path(env["XDG_DATA_HOME"]) / "nabirashka/updates/current.json"
    assert not current.exists()
    picture(window, proof / "01-first.png")
    if old < (3, 2, 2):
        # The first check adds a button in the old title bar. Only inspect
        # keyboard focus once the changing dashboard has settled.
        wait_for(lambda: name_present("Доступна версия " + target) or name_present("Обновление"),
                 "old update indicator did not appear")
        picture(window, proof / "01-indicator.png")
    if old < (2, 8, 0):
        press(server, "Alt_L", "2")
    else:
        if old < (3, 2, 2):
            legacy_card(server, "Печать")
            picture(window, proof / "01-card.png")
        press(server, "Return")
    try:
        if old < (3, 2, 2):
            wait_for(lambda: name_present("Курс") and name_present("Практика"), "typing catalog missing")
            picture(window, proof / "01-catalog.png")
        press(server, "F5")
        if old < (3, 2, 2):
            picture(window, proof / "01-input.png")
        keys = ("x", "d", "f", "j", "k", "z") if old >= (3, 5, 2) else ("x", "q", "z")
        for key in (*keys, "Escape"):
            press(server, key)
        if old < (3, 2, 2):
            picture(window, proof / "01-pause.png")
        press(server, "F10")
        wait_for(lambda: (Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml").is_file(),
                 "no training result on disk")
    except Exception:
        picture(window, proof / "01-stuck.png")
        print("Typing", [n[:88] for n, _ in accessible()][:18], flush=True)
        raise
    picture(window, proof / "02-old-typing.png")
    press(server, "Escape")
    press(server, "Alt_L", "0")
    original = saved(env)
    print("SAVED first", original[:2], flush=True)
    dashboard = picture(window, proof / "03-dashboard.png")
    if commands:
        # Start the first command, make a side error, correct and review it.
        for chord in ("Tab", "Return", "Shift_L+Tab", "Shift_L+Tab", "Shift_L+Tab", "Return",
                      "F5", "Control_L+c", "Control_R+c", "F10", "Return", "Control_R+c", "F10"):
            press(server, *chord.split("+"))
        picture(window, proof / "03-commands.png")
        press(server, "Escape")
        press(server, "Alt_L", "0")
        review = saved_commands(env)
    if live:
        for _ in range(1 if commands else 2):
            press(server, "Tab")
        press(server, "Return")
        home = picture(window, proof / "03-live.png", dashboard)
        saved_exercise(server, window, env, proof, "03-old", home, 0)
        press(server, "Alt_L", "0")
    if old < (2, 8, 0):
        wait_for(lambda: name_present("Обновление"), "update indicator missing")
        legacy_card(server, "Обновление")
    elif old < (3, 2, 2):
        legacy_card(server, "Обновления")
        picture(window, proof / "03-updates.png")
    else:
        for _ in range(4 if live else 6):
            press(server, "Tab")
    press(server, "Return")
    try:
        updated, window, child = apply_update(server, window, pid, old, current, target, published, proof)
        assert saved(env) == original
        print("PASS restarted the new app and preserved the typing record", flush=True)
        for _ in range(3):
            press(server, "Tab")
        press(server, "Return")
        if old == (2, 6, 0):
            # 2.6.0 did not store denominators for individual keys. Compare
            # the actual course error to the unscored suggestion.
            evidence, = json.loads(original[8])
            assert evidence["layout"] == "EN" and evidence["kind"] == "text"
            expected = f'{evidence["value"]} ×{evidence["count"]}'
            wait_for(lambda: name_present("Ошибки из истории") and name_present(expected),
                     "the saved typing error was not offered for practice")
            assert name_present("Точность по клавишам появится после новых нажатий")
            history = picture(window, proof / "07-progress.png")
            legacy_card(server, "Добавить " + evidence["value"])
            press(server, "Return")
            assert focus(server, "Начать тренировку") == 0
            picture(window, proof / "07-selected.png")
            print("PASS 2.6.0 error suggested without an invented key accuracy", expected, flush=True)
        else:
            wait_for(lambda: name_present("Частые ошибки"), "the saved typing mistake is missing from progress")
            history = picture(window, proof / "07-progress.png")
        if commands:
            assert saved_commands(env) == review
        if live:
            assert saved_transitions(env) == 1
            press(server, "Alt_L", "0")
            press(server, "Shift_L", "Tab")
            press(server, "Return")
            home = picture(window, proof / "07-live.png", history)
            saved_exercise(server, window, env, proof, "07-new", home, 1)
    except Exception:
        if (visible := find_window(server)) is not None:
            picture(visible, proof / "interrupted.png")
            print("Labels", [name[:80] for name, _ in accessible() if any(k in name.lower() for k in
                  ("верс", "обнов", "прове", "загру", "запуст", "доступ", "готов", "подключ", "ошиб"))][:18])
        raise
    close_home(server, window, child)
    assert desktop.read_bytes() == menu.read_bytes() == initial
    with launch(server, desktop, env, updated) as reopened:
        picture(reopened, proof / "08-reopen.png")
        assert saved(env) == original
        if commands:
            assert saved_commands(env) == review
        if live:
            assert saved_transitions(env) == 2
        try:
            wait_for(lambda: name_present("Установлена последняя версия") and name_present("Версия " + target),
                     "the original shortcut should now launch the latest version")
            for _ in range(6):
                press(server, "Tab")
            press(server, "Return")
            wait_for(lambda: name_present("Установлена актуальная версия"),
                     "expected the installed target to be current")
            picture(reopened, proof / "09-current.png")
        except Exception:
            print("Reopen", [n[:80] for n, _ in accessible() if any(k in n.lower() for k in
                  ("верс", "обнов", "прове", "загру", "запуст", "доступ", "готов", "подключ", "ошиб", "nabirashka"))][:18])
            picture(reopened, proof / "interrupted-end.png")
            raise
    print("PASS current release reached through the original desktop shortcut, saved result unchanged", flush=True)


def main(older, published, target, proof):
    if not (os.environ.get("DISPLAY") and os.environ.get("DBUS_SESSION_BUS_ADDRESS") and
            Path(os.environ.get("XAUTHORITY", "")).parent.name.startswith("xvfb-run.")):
        raise SystemExit("Use xvfb-run and dbus-run-session on an isolated display.")
    assert re.fullmatch(r"\d+\.\d+\.\d+", target)
    older, published, proof = Path(older), Path(published), Path(proof)
    assert older.is_file() and published.is_file() and older != published
    assert published.name == f"touch-typing-v{target}-linux-x64.tar.gz"
    assert re.fullmatch("[a-f0-9]{40}", (proof / "SOURCE-SHA.txt").read_text().strip())
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Обновление профиля ") as root:
            home = Path(root) / "testing"
            env = installed_home(home)
            env.pop("NABIRASHKA_UPDATE_OFFLINE")
            env["GTK_A11Y"] = "atspi"
            app, menu, desktop = install(older, home, env)
            run(server, env, app, menu, desktop, proof, target, published)
    finally:
        server.close()


if __name__ == "__main__":
    main(*sys.argv[1:])
