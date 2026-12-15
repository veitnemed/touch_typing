"""Read the Files exercise as delivered in the installed Ubuntu app."""
import os
from pathlib import Path
import re
import sys
import tempfile
from xml.etree import ElementTree

from Xlib import display

from check_installed_journal import enter, reach, snapshot
from check_installed_launch import installed_home, install, launch, press, wait_for
from check_public_handoff import accessible, name_present


def open_file_practice(server, window, proof):
    snapshot(window, proof, "00-home")
    for key in ("Tab", "Tab", "Return"):
        press(server, key)
    wait_for(lambda: name_present("Ubuntu. Тренировки 0/10"), "Live card missing")
    assert reach(server, "Ubuntu. Тренировки 0/10") == 0
    press(server, "Return")
    wait_for(lambda: name_present("Одно задание"), "catalog did not open")
    reach(server, "Одно задание")
    press(server, "Return")
    reach(server, "Отбор файла по размеру")
    snapshot(window, proof, "01-lesson")
    press(server, "Return")
    snapshot(window, proof, "02-job")


def focused(pattern, *, description=False):
    def find():
        return next((m for label, selected in accessible(descriptions=description)
                     if selected and (m := re.search(pattern, label))), None)
    return wait_for(find, "missing focused text " + pattern)


def tab(server, name):
    number = focused(r"(\d+) — " + re.escape(name) + r"(?= · | \(открыта\)|$)", description=True)[1]
    press(server, "Alt_L", number)
    focused(re.escape(name) + " — Файлы")
    focused(re.escape(name) + r" \(открыта\)", description=True)


def row(index=None):
    position = str(index) if index else r"\d+"
    return focused(r"Строка (" + position + r") из (\d+)\. (.+?) · (\d{4}-\d\d-\d\d \d\d:\d\d) · "
                   r"(\d+) КБ · Сортировка (.+)$")


def entries(server):
    press(server, "Home")
    current = row(1)
    yield current
    for i in range(2, 1 + int(current[2])):
        press(server, "Down")
        yield row(i)


def sort_size(server, window, proof, smallest):
    before = list(entries(server))
    assert len(before) == 9
    assert all(r[6] == "по имени, по возрастанию" for r in before)
    expected = (min if smallest else max)(before, key=lambda r: int(r[5]))
    press(server, "Home")
    assert row(1)[3] == before[0][3]
    snapshot(window, proof, "03-unsorted")
    for key, label in (("F10", "Меню папки. Создать папку…"), ("Escape", "Панель инструментов. Меню папки"),
                       ("Tab", "Поиск"), ("Tab", "Вид списка или сетки"), ("Tab", "Параметры вида"),
                       ("space", "А-Я · отмечено"), ("Down", "Я-А"), ("Down", "Последнее изменение"),
                       ("Down", "Первое изменение"), ("Down", "Размер")):
        press(server, key)
        focused(re.escape(label) + "$")
    snapshot(window, proof, "04-menu")
    press(server, "Return")
    press(server, "Tab")
    assert row()[3] == before[0][3], "sorting lost the current file"
    after = list(entries(server))
    assert all(r[6] == "по размеру, по убыванию" for r in after)
    assert sorted(r.group(3, 4, 5) for r in after) == sorted(r.group(3, 4, 5) for r in before)
    assert [int(r[5]) for r in after] == sorted((int(r[5]) for r in before), reverse=True)
    press(server, "End" if smallest else "Home")
    chosen = row(len(after) if smallest else 1)
    assert chosen[3] == expected[3]
    print("SELECTED", chosen.group(1, 2, 3, 4, 5, 6), flush=True)
    snapshot(window, proof, "05-choice")
    return chosen[3]


def explore(server, window, proof):
    open_file_practice(server, window, proof)
    task = focused(r"(Переместите|Скопируйте) из «(.+?)» в (\S+) самый (маленький|большой) файл\.",
                   description=True)
    action, source, target, size = task.groups()
    tab(server, source)
    filename = sort_size(server, window, proof, size == "маленький")
    press(server, "Control_L", "x" if action == "Переместите" else "c")
    tab(server, target)
    press(server, "Control_L", "v")
    snapshot(window, proof, "06-paste")
    rename = focused(r"В папке (\S+) переименуйте (\S+) в ([a-z0-9.-]+)\.", description=True)
    assert rename.group(1, 2) == (target, filename)
    press(server, "F2")
    snapshot(window, proof, "07-rename")
    focused("Имя файла")
    press(server, "Control_L", "a")
    enter(server, rename[3])
    focused(re.escape(rename[3]))
    press(server, "Return")
    snapshot(window, proof, "08-renamed")
    extra = focused(r"Скопируйте из «(.+?)» в (\S+) ([a-z0-9.-]+)\.", description=True)
    assert extra[2] == target
    tab(server, extra[1])
    assert any(entry[3] == extra[3] for entry in entries(server))
    snapshot(window, proof, "09-enclosure")
    press(server, "Control_L", "c")
    tab(server, target)
    press(server, "Control_L", "v")
    snapshot(window, proof, "10-done")
    focused("Готово · ")
    focused("Точность 100%", description=True)
    press(server, "Escape")
    snapshot(window, proof, "11-return")
    focused("Тренировка 8. Отбор файла по размеру.")


def record(env):
    xml = ElementTree.parse(Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml")
    best, = [item.find("Best") for item in xml.findall("./EditorLessonBests/EditorLessonRecord")
             if item.findtext("Lesson") == "field-ubuntu-08"]
    assert (best.findtext("Correct"), best.findtext("Errors")) == ("3", "0")
    return best.findtext("Seconds")


def main(archive, proof):
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    server = display.Display()
    try:
        with tempfile.TemporaryDirectory(prefix="Сортировка ") as root:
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
                snapshot(reopened, proof, "12-reopened")
                assert reach(server, "Ubuntu. Тренировки 1/10") == 0
                assert record(env) == previous
            print("PASS visible files, sorting, keyboard copy, rename and reopen", flush=True)
    finally:
        server.close()


if __name__ == "__main__":
    main(*map(Path, sys.argv[1:]))
