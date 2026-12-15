"""Drive the README by XTest, without inspecting the app's engine or state."""
import os
from pathlib import Path
import re
import sys
import tempfile
from xml.etree import ElementTree

from Xlib import display

from check_installed_launch import installed_home, install, launch, press, picture, wait_for
from check_public_handoff import accessible, name_present


def snapshot(window, proof, name):
    picture(window, proof / f"{name}.png")
    print("PAGE", name, "FOCUS", [s[:280] for s, selected in accessible() if selected], flush=True)
    print("DESCR", name, [s[:240] for s, selected in accessible(descriptions=True) if selected], flush=True)


def reach(server, title):
    for n in range(25):
        names = [label for label, selected in accessible() if selected]
        print("TAB", n, [label[:100] for label in names], flush=True)
        if any(title in name for name in names):
            return n
        press(server, "Tab")
    raise AssertionError("Could not reach " + title)


def enter(server, value):
    for char in value:
        if char == "_":
            press(server, "Shift_L", "minus")
        else:
            assert (char.isascii() and char.isalnum()) or char in ".-"
            press(server, {".": "period", "-": "minus"}.get(char, char))


def explore(server, window, proof):
    snapshot(window, proof, "00-dashboard")
    for key in ("Tab", "Tab", "Return"):
        press(server, key)
    snapshot(window, proof, "01-live")
    assert reach(server, "VS Code. Тренировки 0/11 · Навыки 0/6.") == 2
    press(server, "Return")
    wait_for(lambda: name_present("Одно задание"), "catalog did not open")
    reach(server, "Одно задание")
    press(server, "Return")
    press(server, "Control_L", "f")
    enter(server, "f3")
    press(server, "Return")
    snapshot(window, proof, "02-result")
    assert any(focused and "Тренировка 11. Выписка из двух журналов." in label and ".." not in label
               for label, focused in accessible())
    press(server, "Return")
    snapshot(window, proof, "03-instruction")
    seen = []
    moved = 0
    for step in (1, 2):
        task = wait_for(lambda: next((m for name, focused in accessible(descriptions=True)
            if focused and (m := re.search(r"из ([a-z0-9._-]+) в ([a-z0-9._-]+) 2 строки с «([a-z0-9_]+) · утверждено»", name))
            and m[1] not in seen), None), "the next journal is missing")
        source, dest, ticket = task.groups()
        print("TASK", source, dest, ticket, flush=True)
        seen.append(source)
        press(server, "Control_L", "p")
        enter(server, source)
        snapshot(window, proof, f"{step}-sources")
        press(server, "Return")
        snapshot(window, proof, f"{step}-document")
        press(server, "Control_L", "f")
        enter(server, ticket)
        snapshot(window, proof, f"{step}-first")

        def match():
            return next((name for name, focused in accessible()
                         if focused and source in name and f"Поиск «{ticket}»" in name
                         and ticket + " · " in name), None)

        selected = wait_for(match, "screen reader cannot distinguish journal matches")
        assert "Совпадение 1 из 2" in selected, selected
        if step == 1:
            enter(server, "x")
            snapshot(window, proof, "miss")
            message = f"Поиск «{ticket}x». Совпадений нет."
            assert any(focused and name.endswith(message) for name, focused in accessible())
            window.configure(width=960, height=600)
            server.sync()
            wait_for(lambda: window.get_geometry().width == 960 and window.get_geometry().height == 600,
                     "the installed editor did not fit the small window")
            snapshot(window, proof, "miss-small")
            press(server, "BackSpace")
            wait_for(lambda: match() == selected, "correcting the query did not restore the first match")
            snapshot(window, proof, "restored-small")
        if "· архив" in selected:
            moved += 1
            press(server, "F3")
            snapshot(window, proof, f"{step}-second")
            selected = wait_for(lambda: (s if (s := match()) and "· утверждено" in s else None),
                                "next match is not the approved document")
            assert "Совпадение 2 из 2" in selected, selected
        assert ticket + " · утверждено" in selected and "· архив" not in selected
        press(server, "Escape")
        for _ in range(2):
            press(server, "Control_L", "l")
        snapshot(window, proof, f"{step}-selection")
        approved = next(name for name, focused in accessible()
                        if focused and source in name and "Выделены строки" in name)
        assert ticket + " · утверждено" in approved and "· архив" not in approved, approved
        for keys in ("Control_L+c", "Alt_L+1", "Control_L+End", "Control_L+v"):
            press(server, *keys.split("+"))
        snapshot(window, proof, f"{step}-paste")
        print("APPROVED", approved, flush=True)
    assert moved == 1, "one journal must put its archived entry first"
    press(server, "Control_L", "s")
    snapshot(window, proof, "30-saved")
    assert any(focused and dest in label and "Готово · Выписка" in label
               and "Пустая строка" not in label for label, focused in accessible())
    assert any(focused and "Точность 100%" in label and "Esc — к тренировкам" in label
               for label, focused in accessible(descriptions=True))
    press(server, "Escape")
    snapshot(window, proof, "31-catalog")
    assert any(focused and "Тренировка 11. Выписка из двух журналов." in label
               for label, focused in accessible())


def record(env):
    xml = ElementTree.parse(Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml")
    journal, = [row.find("Best") for row in xml.findall("./EditorLessonBests/EditorLessonRecord")
                if row.findtext("Lesson") == "field-code-11"]
    assert (journal.findtext("Correct"), journal.findtext("Errors")) == ("3", "0")
    return journal.findtext("Seconds")


def main(archive, proof):
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Журнал заданий ") as root:
            home = Path(root) / "start"
            env = installed_home(home)
            env["GTK_A11Y"] = "atspi"
            app, menu, desktop = install(archive, home, env)
            assert (app.parent / "BUILD_SHA").read_text().strip() == (proof / "SOURCE-SHA.txt").read_text().strip()
            with launch(server, menu, env, app) as window:
                try:
                    explore(server, window, proof)
                except Exception:
                    snapshot(window, proof, "failure")
                    raise
            previous = record(env)
            with launch(server, desktop, env, app) as reopened:
                for key in ("Tab", "Tab", "Return"):
                    press(server, key)
                snapshot(reopened, proof, "32-reopened")
                assert reach(server, "VS Code. Тренировки 1/11 · Навыки 0/6.") == 2
                assert record(env) == previous
            print("PASS two journals, accessible search, approved blocks, save and reopen", flush=True)
    finally:
        server.close()


if __name__ == "__main__":
    main(*map(Path, sys.argv[1:]))
