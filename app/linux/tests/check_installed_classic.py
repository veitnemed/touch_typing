"""Drive the first two-cycle exercise on a newly installed Ubuntu desktop."""

import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
from time import monotonic, sleep
from xml.etree import ElementTree

import cairo
import pyatspi
from Xlib import X, XK, display, error
from Xlib.ext import xtest
from Xlib.protocol.event import ClientMessage

from check_installed_launch import find_window, installed_home, install, launch, picture, press, wait_for
from check_public_handoff import accessible, focused, labels, name_present, window_for


def reach(server, caption, back=False):
    for i in range(30):
        accessible()
        control = focused(pyatspi.Registry.getDesktop(0))
        names = labels(control) if control is not None else []
        print("TAB", i, [s[:78] for s in names[:4]], flush=True)
        if control is not None and (control.name == caption or
                                    caption == "Параметры занятия" and control.name.startswith(caption)):
            return
        press(server, *("Shift_L", "Tab") if back else ("Tab",))
    raise AssertionError("Cannot reach " + caption)


def catalog(server, window, proof, number):
    picture(window, proof / f"{number}-home.png")
    press(server, "Return")
    wait_for(lambda: name_present("Курс") and name_present("Практика"), "typing catalog missing")
    picture(window, proof / f"{number}-catalog.png")


def two_cycles(server, window, proof):
    catalog(server, window, proof, "01")
    reach(server, "Параметры занятия", back=True)
    press(server, "space")
    picture(window, proof / "02-open.png")
    reach(server, "Объём занятия · 1 цикл")
    for key in ("space", "Down", "Return"):
        press(server, key)
    picture(window, proof / "03-two.png")
    wait_for(lambda: name_present("2 цикла"), "Could not select two cycles")
    press(server, "F5")
    picture(window, proof / "04-start.png")


def stream():
    names = [item for item, _ in accessible()]
    counter = next((s for s in names if re.fullmatch(r"\d{1,4}/\d{3,4}", s)), None)
    key = next((s for s in names if s.startswith("Следующий символ — ") or s == "Следующая клавиша — пробел"), None)
    if not counter or not key:
        return
    done, total = map(int, counter.split("/"))
    cycle = next((s[5] for s in names if s.startswith("Цикл ") and "/2" in s), None)
    return done, total, " " if key.endswith("пробел") else key[-1], cycle


def visible_tape(window):
    # Hash the actual GTK rectangles. Between the line and the progress
    # bar the decorative animation may still be running on the first visit.
    accessible()
    bounds = window.get_geometry()
    regions = {}

    def visit(node):
        if node is None:
            return
        role = node.getRole()
        if role == pyatspi.ROLE_LABEL and (node.name or "").startswith(("Следующий символ — ", "Следующая клавиша — ")):
            kind = "line"
        elif role == pyatspi.ROLE_PROGRESS_BAR:
            kind = "bar"
        else:
            for index in range(node.childCount):
                visit(node[index])
            return
        x, y, width, height = node.queryComponent().getExtents(pyatspi.WINDOW_COORDS)
        if width <= 0 or height <= 0:
            return
        # GTK reports coordinates inside the uniform window frame. X11
        # includes that frame. Both widgets are centred on the same axis.
        inset = (bounds.width - width) // 2 - x
        assert 0 <= inset <= 16
        x, y = x + inset, y + inset
        assert 0 <= x < x + width <= bounds.width and 0 <= y < y + height <= bounds.height
        assert width >= bounds.width // 2 and kind not in regions
        regions[kind] = (x, y, width, height)

    visit(pyatspi.Registry.getDesktop(0))
    print("REGIONS", regions, flush=True)
    assert set(regions) == {"line", "bar"}
    digest = hashlib.sha256()
    for kind in ("line", "bar"):
        rect = regions[kind]
        data = window.get_image(*rect, X.ZPixmap, 0xffffffff).data
        assert sum(value > 175 for value in data[2::4]) > 100, kind
        digest.update(str(rect).encode())
        digest.update(data)
    return digest.hexdigest()


def next_char(server, done, total, until_second=False, *, text=None):
    deadline = monotonic() + 6
    while monotonic() < deadline:
        state = stream()
        if state and state[:2] == (done, total):
            if until_second and state[3] == '2':
                return None
            char = state[2]
            if text is None:
                assert char in "dfjk ", state
            else:
                assert text[done] == char, (state, text[done])
            code = server.keysym_to_keycode(XK.string_to_keysym("space" if char == " " else char))
            assert code
            xtest.fake_input(server, X.KeyPress, code)
            xtest.fake_input(server, X.KeyRelease, code)
            server.sync()
            sleep(.023)
            return char
        sleep(.012)
    raise AssertionError((done, total, stream()))


def focus_modal(server, window):
    def modal():
        for child in server.screen().root.query_tree().children:
            try:
                if child.get_attributes().map_state == X.IsViewable and child.get_wm_transient_for() == window:
                    return child
            except error.BadWindow:
                continue
    dialog = wait_for(modal, "no modal")
    dialog.set_input_focus(X.RevertToParent, X.CurrentTime)
    server.sync()
    return dialog


def dialog_picture(dialog, path):
    # Capture just the separate GTK window, not the root display.
    rect = dialog.get_geometry()
    width, height = rect.width, rect.height
    assert 200 <= width <= 1024 and 80 <= height <= 710
    pixels = bytearray(dialog.get_image(0, 0, width, height, X.ZPixmap, 0xffffffff).data)
    assert len(pixels) == width * height * 4
    assert sum(v > 160 for v in pixels[2::4]) > 100
    surface = cairo.ImageSurface.create_for_data(pixels, cairo.FORMAT_RGB24, width, height)
    surface.write_to_png(str(path))


def ask_close(server, window):
    window.send_event(ClientMessage(window=window, client_type=server.intern_atom("WM_PROTOCOLS"),
                      data=(32, [server.intern_atom("WM_DELETE_WINDOW"), X.CurrentTime, 0, 0, 0])))
    server.flush()
    wait_for(lambda: name_present("Закрыть тренажёр?"), "Exit dialog missing")
    dialog = focus_modal(server, window)
    wait_for(lambda: any(n == "Остаться" and active for n, active in accessible()), "unsafe close default")
    assert name_present("Сохранить и закрыть") and name_present("Закрыть без сохранения")
    return dialog


def close_studio(server, window, choice="Сохранить и закрыть", proof=None):
    dialog = ask_close(server, window)
    if proof is not None:
        dialog_picture(dialog, proof / "05-stay.png")
        press(server, "Return")
        wait_for(lambda: not name_present("Закрыть тренажёр?"), "Stay did not dismiss the question")
        assert find_window(server) == window
        window.set_input_focus(X.RevertToParent, X.CurrentTime)
        server.sync()
        dialog = ask_close(server, window)
        print("PASS Enter on Stay leaves the lesson open", flush=True)
    reach(server, choice)
    if proof is not None:
        dialog_picture(dialog, proof / "05-save.png")
    press(server, "Return")
    wait_for(lambda: not find_window(server), "app remained open")


def new_attempt(server, app, desktop, env, proof, action, prefix):
    subprocess.run(["gio", "launch", desktop], env=env, cwd=env["HOME"], check=True, timeout=10)
    window, pid = wait_for(lambda: window_for(server, app), "desktop did not launch")
    catalog(server, window, proof, prefix)
    assert not name_present("Продолжить ·")
    press(server, "F5")
    done, total, _, cycle = wait_for(stream, "first exercise missing")
    assert done == 0 and cycle == "1"
    next_char(server, 0, total)
    wait_for(lambda: (stream() or ())[:2] == (1, total), "first key lost")
    close_studio(server, window, action)
    wait_for(lambda: not Path(f"/proc/{pid}/exe").exists(), "app did not exit")
    return total


def retry_replacement(server, app, desktop, env, proof, path, saved):
    """Only in this temporary installation, simulate a failed atomic write."""
    assert path.resolve().is_relative_to(Path(env["HOME"]).resolve())
    # Closing an already resumed lesson without saving keeps the previous
    # position. It is distinct from both finishing it and discarding it.
    previous = json.loads(saved)
    subprocess.run(["gio", "launch", desktop], env=env, cwd=env["HOME"], check=True, timeout=10)
    window, pid = wait_for(lambda: window_for(server, app), "desktop did not launch")
    catalog(server, window, proof, "11-resume")
    press(server, "Return")
    total = previous["total"]
    wait_for(lambda: (stream() or ())[:2] == (1, total), "saved position missing")
    next_char(server, 1, total)
    wait_for(lambda: (stream() or ())[:2] == (2, total), "second position missing")
    dialog = ask_close(server, window)
    assert name_present(f"Без сохранения останется прежняя позиция (1/{total}).")
    reach(server, "Закрыть без сохранения")
    dialog_picture(dialog, proof / "11-original.png")
    press(server, "Return")
    wait_for(lambda: not find_window(server), "close without saving failed")
    wait_for(lambda: not Path(f"/proc/{pid}/exe").exists(), "application did not exit")
    assert ElementTree.parse(path).findtext("ClassicTypingDraft") == saved
    print("PASS closing an advanced lesson without saving kept the original position", flush=True)

    subprocess.run(["gio", "launch", desktop], env=env, cwd=env["HOME"], check=True, timeout=10)
    window, pid = wait_for(lambda: window_for(server, app), "desktop did not launch")
    catalog(server, window, proof, "11a")
    assert name_present(f'Продолжить · 1/{previous["total"]}')
    # F5 deliberately starts another attempt with the current lesson.
    press(server, "F5")
    done, total, _, cycle = wait_for(stream, "fresh exercise missing")
    assert done == 0 and cycle == "1"
    for i in range(2):
        next_char(server, i, total)
    wait_for(lambda: (stream() or ())[:2] == (2, total), "fresh position missing")
    dialog = ask_close(server, window)
    assert name_present(f'«Сохранить и закрыть» заменит занятие «{previous["title"]}» (1/{previous["total"]})')
    reach(server, "Сохранить и закрыть")
    assert name_present("«Закрыть без сохранения» оставит прежнюю позицию.")
    dialog_picture(dialog, proof / "11b-replace.png")
    blocked = path.with_suffix(".xml.writing")
    blocked.mkdir()
    try:
        press(server, "Return")
        wait_for(lambda: name_present("Не удалось сохранить занятие"), "retry panel missing")
        window.set_input_focus(X.RevertToParent, X.CurrentTime)
        server.sync()
        wait_for(lambda: any(n == "Повторить сохранение" and active for n, active in accessible()),
                 "retry action not focused")
        assert name_present("Выйти без сохранения")
        assert ElementTree.parse(path).findtext("ClassicTypingDraft") == saved
        picture(window, proof / "11c-retry.png")
    finally:
        blocked.rmdir()
    press(server, "space")
    wait_for(lambda: not find_window(server), "retry did not close application")
    wait_for(lambda: not Path(f"/proc/{pid}/exe").exists(), "app did not exit after retry")
    profile = ElementTree.parse(path)
    assert len(profile.findall("Results/TypingResult")) == 1
    raw = profile.findtext("ClassicTypingDraft")
    current = json.loads(raw)
    assert current["id"] != previous["id"] and current["total"] == total and current["done"] == 2
    print("PASS old lesson intact after failed write, new position saved after retry", flush=True)
    return raw, total


def reject(server, window, cancel, proof):
    press(server, "Tab")
    assert any(n.startswith("Отказаться") and focused for n, focused in accessible())
    press(server, "Return")
    wait_for(lambda: name_present("Отказаться от занятия?"), "confirmation missing")
    dialog = focus_modal(server, window)
    wait_for(lambda: any(n == "Отмена" and active for n, active in accessible()), "unsafe discard default")
    if cancel:
        dialog_picture(dialog, proof / "12-cancel.png")
    else:
        press(server, "Tab")
        assert any(name == "Отказаться" and focused for name, focused in accessible())
        dialog_picture(dialog, proof / "12-remove.png")
    press(server, "Return")
    wait_for(lambda: not name_present("Отказаться от занятия?"), "confirmation still open")
    window.set_input_focus(X.RevertToParent, X.CurrentTime)
    server.sync()


def run(server, app, menu, desktop, env, proof, *, start=two_cycles, upgrade=None, edit_library=None):
    path = Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml"
    assert not path.exists()
    subprocess.run(["gio", "launch", menu], env=env, cwd=env["HOME"], check=True, timeout=10)
    window, pid = wait_for(lambda: window_for(server, app), "menu did not launch")
    source = start(server, window, proof)
    done, total, _, cycle = wait_for(stream, "No next character")
    assert done == 0 and 700 <= total <= 1100
    entered = ""
    assert cycle == "1", cycle
    known = "".join(source) if source else None
    if source:
        assert len(known) == total
        print("KNOWN source", [len(part) for part in source], flush=True)
    for index in range(551):
        char = next_char(server, index, total, until_second=True, text=known)
        if char is None:
            break
        entered += char
        if index % 100 == 99:
            print("PROGRESS", len(entered), total, flush=True)
    print("PROGRESS boundary", len(entered), total, stream(), flush=True)
    assert 350 <= len(entered) <= 550 and stream()[3] == "2"
    picture(window, proof / "04-boundary.png")
    for _ in range(7):
        entered += next_char(server, len(entered), total, text=known)
    wait_for(lambda: (stream() or ())[:2] == (len(entered), total), "lost progress")
    before = stream()
    # The longest correct-key effect lasts 460 ms, including milestone sparks.
    sleep(.5)
    picture(window, proof / "05-before.png")
    tape = visible_tape(window)
    close_studio(server, window, proof=proof)
    wait_for(lambda: not Path(f"/proc/{pid}/exe").exists(), "app did not exit")
    saved = ElementTree.parse(path)
    draft = saved.findtext("ClassicTypingDraft")
    print("SAVED", len(entered), total, "draft", bool(draft),
          "rows", len(saved.findall("Results/TypingResult")), flush=True)
    assert draft and not saved.findall("Results/TypingResult")
    checkpoint = json.loads(draft)
    cycles = checkpoint["plan"]["cycles"]
    assert checkpoint["cycles"] == checkpoint["cycle"] == len(cycles) == 2
    first, second = map("".join, cycles)
    original = first + second
    if source:
        assert source == (first, second), "the draft changed the original passages or their order"
    assert len(original) == total == checkpoint["total"]
    assert original.startswith(entered)
    assert len(first) + 7 == len(entered) == checkpoint["done"]
    attempts = checkpoint["plan"]["attempts"]
    assert [part["target"] for part in attempts] == cycles[0] + cycles[1][:1]
    assert attempts[-1]["position"] == 7
    remaining = original[len(entered):]
    assert remaining.startswith(attempts[-1]["target"][7:])
    assert remaining[0] == before[2]
    print("SAVED fragment", len(first), len(second), attempts[-1]["position"], len(remaining), flush=True)
    if edit_library:
        assert source and not upgrade
        with launch(server, desktop, env, app) as editor:
            replacement = edit_library(server, editor, proof)
        updated = ElementTree.parse(path)
        assert replacement in [item.text for item in updated.iter()]
        assert updated.findtext("ClassicTypingDraft") == draft
        assert not updated.findall("Results/TypingResult")
        print("PASS changed personal set, pending lesson unchanged", flush=True)
    if upgrade:
        app = upgrade()
        transferred = ElementTree.parse(path)
        assert transferred.findtext("ClassicTypingDraft") == draft
        assert not transferred.findall("Results/TypingResult")
    with launch(server, desktop, env, app) as reopened:
        catalog(server, reopened, proof, "06")
        visible = [n[:120] for n, focus in accessible() if focus]
        print("REOPEN", visible, flush=True)
        assert f"Продолжить · {len(entered)}/{total}" in visible
        press(server, "Return")
        after = wait_for(stream, "Could not continue")
        picture(reopened, proof / "07-continued.png")
        assert after == before, (after, before)
        assert tape == visible_tape(reopened), "the displayed text, caret or progress changed"
        assert ElementTree.parse(path).findtext("ClassicTypingDraft") == draft
        actual = ""
        while len(entered) + len(actual) < total:
            char = next_char(server, len(entered) + len(actual), total, text=known)
            assert char == remaining[len(actual)], (len(actual), char)
            actual += char
        assert actual == remaining
        wait_for(lambda: name_present("Результат"), "final result did not appear automatically")
        picture(reopened, proof / "08-result.png")
    expected_id = checkpoint["id"]

    def completed():
        result = ElementTree.parse(path)
        assert not result.findtext("ClassicTypingDraft")
        if edit_library:
            assert replacement in [item.text for item in result.iter()]
        row, = result.findall("Results/TypingResult")
        assert row.findtext("Activity") == "TypingPractice" and row.findtext("Completed") == "true"
        assert row.findtext("PracticeAttemptId") == expected_id
        assert int(row.findtext("Count")) == total and int(row.findtext("Errors")) == 0
        return row.findtext("Date")

    stamp = completed()
    assert stamp
    with launch(server, desktop, env, app) as reopened:
        catalog(server, reopened, proof, "09")
        assert not name_present("Продолжить ·")
    assert completed() == stamp
    if not source and not upgrade:
        new_attempt(server, app, desktop, env, proof, "Закрыть без сохранения", "10")
        assert completed() == stamp
        new_total = new_attempt(server, app, desktop, env, proof, "Сохранить и закрыть", "11")
        other = ElementTree.parse(path).findtext("ClassicTypingDraft")
        assert other and json.loads(other)["id"] != expected_id
        assert json.loads(other)["total"] == new_total
        other, new_total = retry_replacement(server, app, desktop, env, proof, path, other)
        with launch(server, desktop, env, app) as reopened:
            catalog(server, reopened, proof, "12")
            assert name_present(f"Продолжить · 2/{new_total}")
            reject(server, reopened, cancel=True, proof=proof)
            assert ElementTree.parse(path).findtext("ClassicTypingDraft") == other
            assert name_present(f"Продолжить · 2/{new_total}")
            reject(server, reopened, cancel=False, proof=proof)
            wait_for(lambda: not name_present("Продолжить ·"), "stale card after removal")
            picture(reopened, proof / "13-forgotten.png")
        assert completed() == stamp
        print("PASS closing without saving, cancelling and confirming the separate removal", flush=True)
    report = dict(knownSource=bool(source), tapeSha256=tape,
                  cycles=[len(first), len(second)], done=len(entered), total=total, position=7,
                  remaining=len(remaining), textSha256=hashlib.sha256(original.encode()).hexdigest(),
                  remainingSha256=hashlib.sha256(actual.encode()).hexdigest(), results=1)
    if edit_library:
        report.update(libraryEditPreserved=True)
    elif upgrade:
        report.update(transferred=True)
    elif not source:
        report.update(replacementRetried=True, discardConfirmed=True)
    (proof / "comparison.json").write_text(json.dumps(report, indent=2) + "\n")
    print("PASS exact text, position, remaining input, original identity and one result", report, flush=True)


def main(archive, proof, *, start=two_cycles, edit_library=None):
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    proof = Path(proof)
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Два цикла ") as root:
            home = Path(root) / "start"
            env = installed_home(home)
            env["GTK_A11Y"] = "atspi"
            app, menu, desktop = install(archive, home, env)
            assert (app.parent / "BUILD_SHA").read_text().strip() == (proof / "SOURCE-SHA.txt").read_text().strip()
            try:
                run(server, app, menu, desktop, env, proof, start=start, edit_library=edit_library)
            except Exception:
                print("LABELS", [s[:75] for s, f in accessible()][:25], flush=True)
                if (window := find_window(server)) is not None:
                    picture(window, proof / "interrupted.png")
                raise
    finally:
        server.close()


if __name__ == "__main__":
    main(*sys.argv[1:])
