"""Open all dashboard cards in the installed GTK app, with an isolated Xvfb and profile."""
import os
from pathlib import Path
import sys
import tempfile
from time import sleep
from xml.etree import ElementTree

from Xlib import display
from check_installed_launch import installed_home, install, launch, press, picture, difference


def saved(env):
    path = Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml"
    root = ElementTree.parse(path)
    typing, = root.findall("Results/TypingResult")
    assert typing.findtext("Activity") == "TypingPractice" and int(typing.findtext("Errors")) > 0
    assert typing.findtext("Completed") == "false"
    attempts = root.findall("ShortcutHistory/ShortcutAttempt")
    actual = [(a.findtext("Skill"), a.findtext("Correct"), a.findtext("MistakeKey")) for a in attempts]
    print("SAVED", actual, flush=True)
    assert actual == [("edit-copy", "false", "LCtrl"), ("edit-copy", "true", None), ("edit-copy", "true", None)]
    first, repeat, review = [a.findtext("Session") for a in attempts]
    assert first and review and first == repeat and first != review
    return first, review, typing.findtext("Task")


def explore(server, menu, desktop, env, app, proof):
    with launch(server, menu, env, app) as window:
        dashboard = picture(window, proof / "00-dashboard.png")
        pages = []

        def visit(label, *sequence, home=False, card=False):
            for gesture in sequence:
                press(server, *gesture.split("+"))
            pixels = picture(window, proof / f"{label}.png", dashboard if not home else None)
            if home:
                assert difference(pixels, dashboard) < .035, label
            elif card:
                assert all(difference(pixels, earlier) > .04 for earlier in pages), label
                pages.append(pixels)
            print("CAPTURE", label, " ".join(sequence), flush=True)

        visit("01-type", "Return", card=True)
        visit("02-exercise", "F5")
        # The first English lesson draws its opening letter from df/jk.
        # An idle miss must not start a result. Reach the opening letter,
        # then force a real miss before interrupting the exercise.
        visit("03-pause", "x", "d", "f", "j", "k", "z", "Escape")
        visit("04-result", "F10")
        visit("05-return", "Escape", "Alt_L+0", home=True)
        visit("06-hotkeys", "Tab", "Return", card=True)
        # Open the first command, not a shuffled preset.
        visit("07-commands", "Shift_L+Tab", "Shift_L+Tab", "Shift_L+Tab", "Return")
        visit("07-copy", "F5")
        visit("08-01-left", "Control_L+c")
        visit("08-02-right", "Control_R+c")
        visit("08-keys-result", "F10")
        visit("08-review", "Return")
        visit("08-review-result", "Control_R+c", "F10")
        visit("09-keys-return", "Escape", "Alt_L+0", home=True)
        for i, name in enumerate(("live", "progress", "settings", "editor", "updates")):
            visit(f"{10+i*2}-{name}", "Tab", "Return", card=True)
            visit(f"{11+i*2}-home", "Alt_L+0", home=True)
        assert len(pages) == 7
    records = saved(env)
    with launch(server, desktop, env, app) as window:
        start = picture(window, proof / "20-reopened.png")
        press(server, "Alt_L", "0")
        for _ in range(3):
            press(server, "Tab")
        press(server, "Return")
        history = picture(window, proof / "21-progress.png", start)
        drift = difference(history, pages[3])
        assert drift < .035, ("Progress changed on relaunch", drift)
        # The old layout sometimes settled for two frames, then jumped when
        # the next 200 ms timer callback first applied the short-window style.
        sleep(.25)
        later = picture(window, proof / "22-progress-later.png", start)
        drift = difference(later, history)
        assert drift < .005, ("Progress jumped after first paint", drift)
        print("PASS stable Progress after another timer interval", drift, flush=True)
    assert saved(env) == records
    print("PASS seven dashboard cards, interrupted typing, modifier correction, review, relaunch and progress")


def main(archive, proof):
    if not (os.environ.get("DISPLAY") and os.environ.get("DBUS_SESSION_BUS_ADDRESS") and
            Path(os.environ.get("XAUTHORITY", "")).parent.name.startswith("xvfb-run.")):
        raise SystemExit("Use xvfb-run and dbus-run-session on an isolated display.")
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Проба первого запуска ") as root:
            home = Path(root) / "settings"
            env = installed_home(home)
            app, menu, desktop = install(archive, home, env)
            assert (app.parent / "BUILD_SHA").read_text().strip() == (proof / "SOURCE-SHA.txt").read_text().strip()
            explore(server, menu, desktop, env, app, proof)
    finally:
        server.close()


if __name__ == "__main__":
    main(*map(Path, sys.argv[1:]))
