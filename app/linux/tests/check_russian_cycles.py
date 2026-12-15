"""Resume the introductory Russian lesson from the ordinary Ubuntu shortcuts.

Use an isolated Xvfb server only. Test data and screenshots are from the
first four-letter exercise and a new temporary profile.
"""
from hashlib import sha256
import json
import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
from time import monotonic, sleep
from xml.etree import ElementTree

from Xlib import X, XK, display
from Xlib.ext import xtest

from check_installed_classic import catalog, close_studio, stream, two_cycles
from check_installed_launch import install, installed_home, launch, picture, press, wait_for
from check_public_handoff import accessible, name_present, window_for


def visible_tape(window):
    # At this size GTK scales the widgets, so the logical AT-SPI extents
    # differ from X11 pixels. Compare both interiors in the settled frame,
    # excluding translucent borders over the animated background.
    bounds = window.get_geometry()
    assert (bounds.width, bounds.height) == (960, 600)
    regions = {"line": (26, 247, 909, 65), "bar": (113, 328, 735, 7)}
    print("REGIONS", regions, flush=True)
    digest = sha256()
    for kind, rect in regions.items():
        data = window.get_image(*rect, X.ZPixmap, 0xffffffff).data
        assert len(data) == 4 * rect[2] * rect[3]
        bright = sum(channel > 175 for channel in data[2::4])
        if kind == "line":
            assert bright > 2000, "missing text or cursor"
        else:
            assert 1400 < bright < 3100, "missing or misplaced progress bar"
        digest.update(str(rect).encode())
        digest.update(data)
    return digest.hexdigest()


def compact(server, window):
    window.configure(width=960, height=600)
    server.sync()
    wait_for(lambda: (window.get_geometry().width, window.get_geometry().height) == (960, 600),
             "compact window missing")
    sleep(.6)


def key(server, char):
    physical = {"в": "d", "а": "f", "о": "j", "л": "k", " ": "space"}
    code = server.keysym_to_keycode(XK.string_to_keysym(physical[char]))
    assert code
    for event in (X.KeyPress, X.KeyRelease):
        xtest.fake_input(server, event, code)
    server.sync()
    sleep(.023)


def position(done, total):
    def at_position():
        status = stream()
        return status if status and status[:2] == (done, total) else None
    return wait_for(at_position, f"did not reach {done} of {total}")


def wrong(server, window, out, before):
    char = "а" if before[2] != "а" else "о"
    start = monotonic()
    key(server, char)
    wait_for(lambda: name_present("Пауза после ошибки"), "the error countdown did not appear")
    sleep(.25)
    assert stream() == before, "wrong key advanced the cursor"
    key(server, before[2])
    sleep(.2)
    assert stream() == before, "an early key during the countdown advanced the cursor"
    wait_for(lambda: name_present("Введите выделенный символ"), "correction prompt missing")
    elapsed = monotonic() - start
    assert elapsed >= 2.8 and stream() == before
    picture(window, out / f"correction-{before[3]}.png")
    print("MISS", before, char, round(elapsed, 2), flush=True)


def run(server, archive, out, home):
    env = installed_home(home)
    env["GTK_A11Y"] = "atspi"
    app, menu, desktop = install(archive, home, env)
    assert (app.parent / "BUILD_SHA").read_bytes() == (out / "SOURCE-SHA.txt").read_bytes()
    path = home / "data/TouchTypingStudio/progress.xml"
    assert not path.exists()
    subprocess.run(["gio", "launch", menu], env=env, cwd=home, check=True, timeout=10)
    window, pid = wait_for(lambda: window_for(server, app), "original launcher failed")
    compact(server, window)
    press(server, "Tab")
    press(server, "Shift_L", "Tab")
    two_cycles(server, window, out)
    done, total, first, cycle = wait_for(stream, "Russian course missing")
    print("START", first, total, cycle, flush=True)
    assert done == 0 and cycle == "1" and first in "ваол " and 700 <= total <= 1100
    entered = ""
    while True:
        state = position(len(entered), total)
        if state[3] == "2":
            break
        if len(entered) == 3:
            wrong(server, window, out, state)
        key(server, state[2])
        entered += state[2]
    cut = len(entered)
    assert 350 <= cut <= 550
    picture(window, out / "boundary.png")
    for i in range(7):
        state = position(len(entered), total)
        if i == 3:
            wrong(server, window, out, state)
        key(server, state[2])
        entered += state[2]
    before = position(cut + 7, total)
    sleep(.6)
    picture(window, out / "before.png")
    tape = visible_tape(window)
    close_studio(server, window)
    wait_for(lambda: not Path(f"/proc/{pid}/exe").exists(), "old process did not exit")
    saved = ElementTree.parse(path)
    assert not saved.findall("Results/TypingResult")
    draft = saved.findtext("ClassicTypingDraft")
    checkpoint = json.loads(draft)
    print("SOURCE", checkpoint["mode"], checkpoint["title"], flush=True)
    assert checkpoint["mode"] == "lesson:stamina-ru-1"
    assert checkpoint["cycles"] == checkpoint["cycle"] == 2
    first, second = map("".join, checkpoint["plan"]["cycles"])
    assert len(first) == cut and len(first + second) == checkpoint["total"] == total
    assert entered == first + second[:7] and len(entered) == checkpoint["done"]
    attempts = checkpoint["plan"]["attempts"]
    assert [part["target"] for part in attempts] == checkpoint["plan"]["cycles"][0] + [second]
    for part in (attempts[0], attempts[-1]):
        assert [(m["position"], m["count"]) for m in part["mistakes"]] == [(3, 1)]
    assert sum(r["errors"] for r in attempts[:-1]) == attempts[-1]["errors"] == 1
    assert attempts[-1]["position"] == 7 and before[2] == second[7]
    print("SAVED", cut, total, len(entered), "errors", [r["errors"] for r in attempts], flush=True)

    with launch(server, desktop, env, app) as window:
        compact(server, window)
        catalog(server, window, out, "resume")
        assert any(focus and name == f"Продолжить · {cut + 7}/{total}" for name, focus in accessible())
        press(server, "Return")
        assert position(cut + 7, total) == before
        picture(window, out / "continued.png")
        assert visible_tape(window) == tape
        assert ElementTree.parse(path).findtext("ClassicTypingDraft") == draft
        for index, char in enumerate(second[7:], cut + 7):
            assert position(index, total)[2:] == (char, "2")
            key(server, char)
        wait_for(lambda: name_present("Результат"), "final result missing")
        picture(window, out / "completed.png")

    def final():
        xml = ElementTree.parse(path)
        assert not xml.findtext("ClassicTypingDraft")
        row, = xml.findall("Results/TypingResult")
        assert row.findtext("Activity") == "TypingPractice"
        assert row.findtext("Completed") == "true" and row.findtext("PracticeAttemptId") == checkpoint["id"]
        assert int(row.findtext("Count")) == total and row.findtext("Errors") == "2"
        return ElementTree.tostring(row)

    previous = final()
    with launch(server, menu, env, app) as window:
        compact(server, window)
        catalog(server, window, out, "final")
        assert not name_present("Продолжить ·")
    assert final() == previous
    report = dict(mode=checkpoint["mode"], cycles=[cut, len(second)], done=cut + 7, position=7, total=total,
                  remaining=len(second) - 7, errors=[1, 1], resultErrors=2, results=1, tapeSha256=tape,
                  textSha256=sha256((first + second).encode()).hexdigest(),
                  remainingSha256=sha256(second[7:].encode()).hexdigest())
    (out / "russian.json").write_text(json.dumps(report, indent=2) + "\n")
    (out / "passages.txt").write_text(first + "\n" + second, encoding="utf-8")
    print("PASS two Russian cycles, both errors and one result through the compact launchers", report, flush=True)


if __name__ == "__main__":
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    subprocess.run(["setxkbmap", "-layout", "ru,us", "-option", ""], check=True)
    server = display.Display()
    try:
        with TemporaryDirectory(prefix="Два цикла с ошибками ") as root:
            run(server, *map(Path, sys.argv[1:]), Path(root) / "profile")
    finally:
        server.close()
