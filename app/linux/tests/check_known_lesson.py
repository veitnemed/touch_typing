"""Enter two known passages from the exercise editor of a clean Ubuntu install."""

import os
from pathlib import Path
import sys
import tempfile
from time import sleep

from Xlib import X, XK, display
from Xlib.ext import xtest

from check_installed_classic import reach, stream
from check_installed_launch import installed_home, install, launch, picture, press, wait_for
from check_public_handoff import accessible, name_present

PARTS = ("desk line " * 39 + "first page", "next part " * 49 + "final page")


def write(server, text):
    for char in text:
        key = {" ": "space", "\n": "Return"}.get(char, char)
        code = server.keysym_to_keycode(XK.string_to_keysym(key))
        assert code
        xtest.fake_input(server, X.KeyPress, code)
        xtest.fake_input(server, X.KeyRelease, code)
        server.sync()
        sleep(.005)


def check(server, app, menu, desktop, env, proof):
    assert list(map(len, PARTS)) == [400, 500]
    with launch(server, menu, env, app) as window:
        def snap(name):
            picture(window, proof / f"{name}.png")
            print("PAGE", name, [s[:95] for s, active in accessible() if active], flush=True)
        try:
            snap("01-home")
            reach(server, "Редактор упражнений")
            press(server, "Return")
            snap("02-editor")
            reach(server, "Тексты и символы")
            press(server, "Return")
            snap("03-new")
            reach(server, "Название набора печати")
            write(server, "source")
            reach(server, "Содержимое набора печати")
            write(server, "\n\n".join(PARTS))
            snap("04-text")
            press(server, "Control_L", "Tab")
            reach(server, "Сохранить набор")
            press(server, "Return")
            snap("05-saved")
            assert name_present("Начать печать")
            reach(server, "Начать печать", back=True)
            press(server, "Return")
            snap("06-launch")
            print("ACTIVE", stream(), flush=True)
            press(server, "Escape")
            snap("07-abort")
            press(server, "Escape")
            snap("08-return")
            press(server, "Alt_L", "2")
            snap("09-catalog")
            print("AFTER", [s[:65] for s, active in accessible()][:25], flush=True)
            reach(server, "Параметры занятия", back=True)
            press(server, "space")
            snap("10-options")
            reach(server, "Объём занятия · 1 цикл")
            for key in ("space", "Down", "Return"):
                press(server, key)
            snap("11-two")
            print("TITLE", [s for s, active in accessible() if "source" in s or "цикл" in s], flush=True)
            press(server, "F5")
            snap("12-start")
            print("READY", stream(), flush=True)
            press(server, "Escape")
            press(server, "Escape")
            snap("13-back")
        except Exception:
            snap("failed")
            print("LABELS", [s[:60] for s, active in accessible()][:46], flush=True)
            raise


def main(archive, proof):
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    proof = Path(proof)
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Свой текст ") as root:
            home = Path(root) / "start"
            env = installed_home(home)
            env["GTK_A11Y"] = "atspi"
            app, menu, desktop = install(archive, home, env)
            assert (app.parent / "BUILD_SHA").read_text().strip() == (proof / "SOURCE-SHA.txt").read_text().strip()
            check(server, app, menu, desktop, env, proof)
    finally:
        server.close()


if __name__ == "__main__":
    main(*sys.argv[1:])
