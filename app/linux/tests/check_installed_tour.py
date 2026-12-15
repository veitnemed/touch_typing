"""Open all dashboard cards in the installed GTK app, with an isolated Xvfb and profile."""
import os
from pathlib import Path
import sys
import tempfile
from xml.etree import ElementTree

from Xlib import display
from check_installed_launch import installed_home, install, launch, press, picture


def explore(server, shortcut, env, app, proof):
    with launch(server, shortcut, env, app) as window:
        def visit(label, *sequence):
            for gesture in sequence:
                press(server, *gesture.split("+"))
            picture(window, proof / f"{label}.png")
            print("CAPTURE", label, " ".join(sequence), flush=True)

        visit("00-dashboard")
        visit("01-type", "Return")
        visit("02-exercise", "F5")
        visit("03-pause", "x", "q", "z", "Escape")
        visit("04-result", "F10")
        visit("05-return", "Escape", "Alt_L+0")
        visit("06-hotkeys", "Tab", "Return")
        for n in range(3):
            visit(f"06-step-{n+1}", "Shift_L+Tab")
        visit("07-commands", "Return")
        visit("07-copy", "F5")
        visit("08-01-left", "Control_L+c")
        visit("08-02-right", "Control_R+c")
        visit("08-keys-result", "F10")
        visit("09-keys-return", "Escape", "Alt_L+0")
        for i, name in enumerate(("live", "progress", "settings", "editor", "updates")):
            visit(f"{10+i*2}-{name}", "Tab", "Return")
            visit(f"{11+i*2}-home", "Alt_L+0")
    path = Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml"
    if path.exists():
        profile = ElementTree.parse(path)
        print("SAVED", [(node.tag, len(node)) for node in profile.getroot() if len(node)])
        for node in profile.findall("ShortcutHistory/*"):
            print("ATTEMPT", node.tag, *[node.findtext(k) for k in ("Skill","Correct","MistakeKey","Verification","FirstTry","InputMode")])
        for node in profile.findall("Results/*"):
            print("RESULT", node.tag, *[node.findtext(k) for k in ("Activity","Task","Errors","Completed")])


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
            assert (app.parent / "BUILD_SHA").read_bytes() == (proof / "SOURCE-SHA.txt").read_bytes()
            explore(server, menu, env, app, proof)
    finally:
        server.close()


if __name__ == "__main__":
    main(*map(Path, sys.argv[1:]))
