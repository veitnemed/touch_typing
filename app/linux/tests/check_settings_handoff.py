"""Move an actual user-selected setting and typed text through the public Ubuntu updater."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
from xml.etree import ElementTree

from Xlib import display

from check_installed_classic import next_char, reach, stream
from check_installed_launch import install, installed_home, launch, picture, press, wait_for
from check_known_lesson import write
from check_public_handoff import apply_update, close_home, name_present, window_for


BODY = "desk line " * 39 + "first page"
OPTION = "Клавиатура в печати и сочетаниях"


def choose(server, label):
    reach(server, label)
    press(server, "Return")


def profile(path, completed=False):
    root = ElementTree.parse(path)
    assert root.findtext("ShowKeys") == "true"
    personal, = root.findall("PracticeSets/PracticeSet")
    assert personal.findtext("Name") == "retained"
    assert personal.findtext("Content") == BODY and personal.findtext("Id")
    assert not root.findtext("ClassicTypingDraft")
    results = root.findall("Results/TypingResult")
    if completed:
        row, = results
        assert [row.findtext(k) for k in ("Count", "Errors", "Completed")] == ["400", "0", "true"]
    else:
        assert not results
    return personal.findtext("Id")


def run(older, published, proof, server, home):
    env = installed_home(home)
    env["GTK_A11Y"] = "atspi"
    del env["NABIRASHKA_UPDATE_OFFLINE"]
    path = home / "data/TouchTypingStudio/progress.xml"
    app, menu, desktop = install(older, home, env)
    build = (app.parent / "VERSION").read_text().strip()
    assert build == "3.3.14" and len(BODY) == 400
    original = menu.read_bytes()
    current = home / "data/nabirashka/updates/current.json"
    assert not current.exists()
    with launch(server, menu, env, app) as window:
        choose(server, "Настройки")
        reach(server, OPTION)
        picture(window, proof / "01-disabled.png")
        assert not path.is_file() or ElementTree.parse(path).findtext("ShowKeys") != "true"
        press(server, "space")
        wait_for(lambda: path.is_file() and ElementTree.parse(path).findtext("ShowKeys") == "true",
                 "keyboard setting was not saved")
        picture(window, proof / "02-enabled.png")
        press(server, "Alt_L", "0")
        choose(server, "Редактор упражнений")
        choose(server, "Тексты и символы")
        reach(server, "Название набора печати")
        write(server, "retained")
        reach(server, "Содержимое набора печати")
        write(server, BODY)
        press(server, "Control_L", "Tab")
        choose(server, "Сохранить набор")
        wait_for(lambda: name_present("Начать печать"), "old editor did not save the set")
        picture(window, proof / "03-original.png")
    before = profile(path)
    print("PASS original setting and 400 typed characters saved in the old UI", flush=True)

    subprocess.run(["gio", "launch", menu], env=env, cwd=home, check=True, timeout=10)
    window, pid = wait_for(lambda: window_for(server, app), "old menu did not launch")
    choose(server, "Обновления")
    updated, window, child = apply_update(server, window, pid, (3, 3, 14), current, "3.4.0", published, proof)
    close_home(server, window, child)
    assert desktop.read_bytes() == menu.read_bytes() == original
    assert profile(path) == before
    with launch(server, desktop, env, updated) as window:
        choose(server, "Настройки")
        reach(server, OPTION)
        picture(window, proof / "07-restored.png")
        press(server, "Alt_L", "0")
        choose(server, "Редактор упражнений")
        choose(server, "Тексты и символы")
        reach(server, "Найти в библиотеке")
        press(server, "Tab")
        press(server, "Return")
        wait_for(lambda: name_present("Начать печать"), "personal set missing")
        picture(window, proof / "08-migrated.png")
        # Tab is literal in GtkTextView. Use the editor's keyboard route
        # to leave the field without modifying the restored text.
        reach(server, "Содержимое набора печати")
        press(server, "Control_L", "Tab")
        reach(server, "Сохранить набор")
        choose(server, "Начать печать")
        assert wait_for(stream, "migrated set did not start")[:3] == (0, 400, "d")
        picture(window, proof / "09-exercise.png")
        for index, character in enumerate(BODY):
            assert next_char(server, index, 400, text=BODY) == character
        wait_for(lambda: name_present("Результат"), "final result missing")
        picture(window, proof / "10-completed.png")
    with launch(server, menu, env, updated) as window:
        picture(window, proof / "11-reopened.png")
        assert profile(path, completed=True) == before
    assert profile(path, completed=True) == before
    report = dict(previous=build, target="3.4.0", showKeys=True, setIdentityPreserved=True,
                  originalLaunchers=True, textSha256=hashlib.sha256(BODY.encode()).hexdigest(),
                  completed=400, errors=0, results=1)
    (proof / "settings.json").write_text(json.dumps(report, indent=2) + "\n")
    print("PASS original shortcuts, keyboard setting and identical personal text after update and restart", flush=True)


if __name__ == "__main__":
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    server = display.Display()
    try:
        with TemporaryDirectory(prefix="Настройки и тексты ") as root:
            run(*map(Path, sys.argv[1:]), server, Path(root) / "profile")
    finally:
        server.close()
