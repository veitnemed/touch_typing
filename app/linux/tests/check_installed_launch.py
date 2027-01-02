"""Check real desktop entries on a disposable Xvfb with dbus-run-session.

Run from the repository after "app/check.py release" has built the updater
test project. Arguments are the current tarball, baseline directory and proof
directory. No normal launch gets a command-line test flag or a QA engine.
"""
from contextlib import contextmanager
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tarfile
import tempfile
from time import monotonic, sleep
from xml.etree import ElementTree

from plan_upgrade import plan_profile
import cairo
from Xlib import X, XK, Xatom, display, error
from Xlib.ext import xtest
from Xlib.protocol.event import ClientMessage


NAME = "com.veitnemed.TouchTyping.desktop"
PRESET = "Сверка документов"
ROOT = Path(__file__).resolve().parents[3]


def wait_for(check, description):
    limit = monotonic() + 25
    while monotonic() < limit:
        value = check()
        if value:
            return value
        sleep(.08)
    raise AssertionError(description)


def installed_home(base):
    base.mkdir()
    for name in ("runtime", "config", "cache", "data", "Desktop"):
        (base / name).mkdir(mode=0o700)
    (base / "config/user-dirs.dirs").write_text('XDG_DESKTOP_DIR="$HOME/Desktop"\n')
    env = {key: os.environ[key] for key in ("DISPLAY", "XAUTHORITY", "DBUS_SESSION_BUS_ADDRESS", "PATH")}
    env.update(HOME=str(base), LANG="C.UTF-8", GDK_BACKEND="x11", GSK_RENDERER="cairo",
               GTK_A11Y="none", GSETTINGS_BACKEND="memory", NABIRASHKA_UPDATE_OFFLINE="1")
    env.update({"XDG_" + key: str(base / name) for key, name in [
        ("DATA_HOME", "data"), ("CONFIG_HOME", "config"), ("CACHE_HOME", "cache"), ("RUNTIME_DIR", "runtime")]})
    return env


def install(archive, home, env):
    with tempfile.TemporaryDirectory(dir=home) as source:
        with tarfile.open(archive, "r:gz") as bundle:
            bundle.extractall(source, filter="data")
        script = Path(source) / "touch-typing-linux-x64/install.sh"
        subprocess.run(["bash", script], env=env, cwd=home, check=True, timeout=40)
    menu, desktop = home / "data/applications" / NAME, home / "Desktop" / NAME
    assert menu.read_bytes() == desktop.read_bytes()
    installed, = (home / "data/touch-typing/releases").glob("linux.*")
    return installed / "touch_typing.py", menu, desktop


def find_window(server):
    for window in server.screen().root.query_tree().children:
        try:
            if window.get_attributes().map_state == X.IsViewable and window.get_wm_name() == "Nabirashka":
                return window
        except error.BadWindow:
            continue


def sample(window):
    geometry = window.get_geometry()
    w, h = geometry.width, geometry.height
    # GTK may choose an ARGB visual on a 24-bit Xvfb screen. Both
    # supported layouts use four bytes per pixel in a ZPixmap on amd64.
    assert w >= 900 and h >= 500 and geometry.depth in (24, 32), (w, h, geometry.depth)
    data = bytearray(window.get_image(0, 0, w, h, X.ZPixmap, 0xffffffff).data)
    assert len(data) == 4 * w * h
    return data[2::64], cairo.ImageSurface.create_for_data(data, cairo.FORMAT_RGB24, w, h)


def difference(a, b):
    return sum(abs(x - y) > 14 for x, y in zip(a, b, strict=True)) / len(a)


def picture(window, path, previous=None):
    # Wait for settled, non-empty frames. The header, cards and their text
    # remain in the actual captured window. Only compare a sparse sample.
    first = None
    def settled():
        nonlocal first
        pixels, surface = sample(window)
        ready = (first and len(first) == len(pixels) and difference(first, pixels) < .002 and
                 sum(v > 150 for v in pixels) > 100 and (previous is None or difference(previous, pixels) > .04))
        first = pixels
        if ready:
            surface.write_to_png(str(path))
            return pixels
    try:
        return wait_for(settled, f"window did not settle at {path.name}")
    except AssertionError:
        sample(window)[1].write_to_png(str(path.with_name("failed-" + path.name)))
        raise


def press(server, *keys):
    codes = [server.keysym_to_keycode(XK.string_to_keysym(key)) for key in keys]
    assert all(codes)
    for key in codes:
        xtest.fake_input(server, X.KeyPress, key)
    for key in reversed(codes):
        xtest.fake_input(server, X.KeyRelease, key)
    server.sync()
    sleep(.12)


@contextmanager
def launch(server, shortcut, env, expected):
    assert not find_window(server)
    subprocess.run(["gio", "launch", shortcut], env=env, cwd=env["HOME"], check=True, timeout=10)
    window = wait_for(lambda: find_window(server), "no Nabirashka window from the desktop entry")
    pid = None
    try:
        pid = window.get_full_property(server.intern_atom("_NET_WM_PID"), Xatom.CARDINAL).value[0]
        argv = Path(f"/proc/{pid}/cmdline").read_bytes().split(b"\0")
        assert os.fsencode(expected) in argv and not any(b"--smoke" in arg for arg in argv), "wrong installed copy"
        window.set_input_focus(X.RevertToParent, X.CurrentTime)
        server.sync()
        yield window
    finally:
        window.send_event(ClientMessage(window=window, client_type=server.intern_atom("WM_PROTOCOLS"),
                          data=(32, [server.intern_atom("WM_DELETE_WINDOW"), X.CurrentTime, 0, 0, 0])))
        server.flush()
        wait_for(lambda: not find_window(server), "installed window did not close")
        if pid is not None:
            wait_for(lambda: not Path(f"/proc/{pid}/exe").exists(), "installed application did not exit")


def saved_transitions(env):
    path = Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml"
    if not path.is_file():
        return 0
    root = ElementTree.parse(path)
    return sum(int(row.get("Solved")) for row in root.findall("./LiveSkills/LiveSkillRecord")
               if row.get("Key") == "ubuntu/issue")


def saved_exercise(server, window, env, proof, prefix, live, previous):
    """Use the ordinary selector and physical keys. Only read the closed task's result."""
    assert saved_transitions(env) == previous
    for key in ("Tab", "Tab", "Return"):
        press(server, key)
    catalog = picture(window, proof / f"{prefix}-catalog.png", live)
    press(server, "Control_L", "f")
    for key in "ctrl+shift+m":
        if key == "+":
            press(server, "Shift_L", "equal")
        else:
            press(server, key)
    press(server, "Return")
    match = picture(window, proof / f"{prefix}-match.png", catalog)
    press(server, "Return")
    # GTK activates the focused card asynchronously. The filtered catalog
    # already differs from the full catalog, so wait for it to disappear
    # before sending F8 to the editor.
    start = picture(window, proof / f"{prefix}-open.png", match)
    assert difference(catalog, start) > .04
    press(server, "F8")
    found = picture(window, proof / f"{prefix}-found.png")
    press(server, "Escape")
    picture(window, proof / f"{prefix}-paused.png", found)
    press(server, "Tab")
    press(server, "Return")
    wait_for(lambda: saved_transitions(env) == previous + 1, "the saved transition count did not advance")
    picture(window, proof / f"{prefix}-saved.png", start)
    press(server, "Escape")
    picture(window, proof / f"{prefix}-return.png")
    print("PASS installed Live card, search, two Enters, F8, saved transition", prefix,
          previous, "->", previous + 1, flush=True)


def exercise(server, menu, env, entry, proof):
    with launch(server, menu, env, entry) as window:
        dashboard = picture(window, proof / "dashboard.png")
        press(server, "Tab")
        press(server, "Tab")
        press(server, "Return")
        live = picture(window, proof / "live-card.png", dashboard)
        press(server, "Alt_L", "0")
        returned = picture(window, proof / "dashboard-return.png", live)
        press(server, "Alt_L", "1")
        direct = picture(window, proof / "live-shortcut.png", returned)
        assert difference(returned, dashboard) < .035 and difference(direct, live) < .035
        print("PASS installed menu entry, Tab Tab Enter, Alt+0, Alt+1", flush=True)
        saved_exercise(server, window, env, proof, "clean", direct, 0)
    assert saved_transitions(env) == 1


def presets(entry, env, save=False):
    command = {"command": "shortcut-presets"}
    if save:
        command = dict(command="shortcut-preset-save", id="", title=PRESET,
                       items=[dict(id="edit-copy", weight=2), dict(id="edit-paste", weight=1)])
    result = subprocess.run([entry.parent / "engine/TouchTyping.Engine"], input=json.dumps(command) + "\n",
                            capture_output=True, env=env, cwd=env["HOME"], text=True, check=True, timeout=10)
    response = json.loads(result.stdout)
    assert response["ok"] and not response.get("storageError")
    if save:
        return response["value"]["selectedId"]
    return next(p["id"] for p in response["value"]["presets"] if p["title"] == PRESET)


def main(current, baselines, proof):
    if not (os.environ.get("DISPLAY") and os.environ.get("DBUS_SESSION_BUS_ADDRESS") and
            Path(os.environ.get("XAUTHORITY", "")).parent.name.startswith("xvfb-run.")):
        raise SystemExit("Use xvfb-run and dbus-run-session on an isolated display.")
    # The old package has already been checked by the compatibility suite.
    pins = dict(line.split()[::-1] for line in (ROOT / ".github/desktop-baselines.sha256").read_text().splitlines())
    candidates = list(baselines.glob("touch-typing-v*-linux-x64.tar.gz"))
    def version(path):
        return path.name.removeprefix("touch-typing-v").removesuffix("-linux-x64.tar.gz")
    old = max(candidates, key=lambda p: tuple(map(int, version(p).split("."))))
    with old.open("rb") as f:
        assert hashlib.file_digest(f, "sha256").hexdigest() == pins[old.name]
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Проверка ярлыка 100% ") as root:
            clean = Path(root) / "clean"
            env = installed_home(clean)
            fresh, menu, _ = install(current, clean, env)
            assert (fresh.parent / "BUILD_SHA").read_text().strip() == (proof / "SOURCE-SHA.txt").read_text().strip()
            exercise(server, menu, env, fresh, proof)
            previous = Path(root) / "upgrade"
            env = installed_home(previous)
            starter, menu, desktop = install(old, previous, env)
            original = menu.read_bytes()
            preset = presets(starter, env, save=True)
            if version(old) == '3.4.14':
                plan_profile(starter.parent, env, seed=True)
            prior = 0
            with launch(server, desktop, env, starter) as window:
                start = picture(window, proof / "previous.png")
                # 3.3.7 was the first public build to focus the initial
                # destination card on entry to Live.
                if tuple(map(int, version(old).split("."))) >= (3, 3, 7):
                    press(server, "Alt_L", "1")
                    live = picture(window, proof / "previous-live.png", start)
                    saved_exercise(server, window, env, proof, "previous", live, 0)
                    prior = 1
            assert saved_transitions(env) == prior
            target = previous / "data/nabirashka/updates"
            result = subprocess.run(["dotnet", "run", "--project", "app/linux/tests/AppUpdateTests.csproj",
                                     "-c", "Release", "--no-build", "--", "--stage-linux-upgrade",
                                     current, version(old), version(current), target],
                                    cwd=ROOT, stdout=subprocess.PIPE, text=True, timeout=90, check=True)
            updated = Path(result.stdout.splitlines()[-1])
            assert updated.is_relative_to(target) and updated.is_file()
            assert (updated.parent / "BUILD_SHA").read_bytes() == (fresh.parent / "BUILD_SHA").read_bytes()
            for visit, icon in enumerate((desktop, menu), 1):
                with launch(server, icon, env, updated) as window:
                    start = picture(window, proof / f"upgraded-{visit}.png")
                    press(server, "Alt_L", "6")
                    summary = picture(window, proof / f"presets-{visit}.png", start)
                    assert saved_transitions(env) == prior
                    if visit == 1:
                        press(server, "Alt_L", "1")
                        live = picture(window, proof / "updated-live.png", summary)
                        saved_exercise(server, window, env, proof, "updated", live, prior)
                        prior += 1
                assert saved_transitions(env) == prior
                assert menu.read_bytes() == desktop.read_bytes() == original
                assert presets(updated, env) == preset
                if version(old) == '3.4.14':
                    plan_profile(updated.parent, env, remove=visit == 2)
            print("PASS old desktop and menu, installed handoff, relaunch, preserved preset",
                  version(old), "->", version(current), flush=True)
    finally:
        server.close()


if __name__ == "__main__":
    main(*map(Path, sys.argv[1:]))
