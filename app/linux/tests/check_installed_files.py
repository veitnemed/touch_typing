"""Choose six files from the installed Ubuntu course using only XTest keys and focused AT-SPI text."""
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
    press(server, "Control_L", "f")
    enter(server, "f10")
    press(server, "Return")
    focused(r"Тренировка 8\. Отбор файла по размеру\..+большой.+маленький.+F10")
    snapshot(window, proof, "01-search")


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


def sort_file(server, window, proof, goal):
    size = goal in ("маленький", "большой")
    minimum = goal in ("маленький", "ранний")
    descending = size or not minimum

    def value(entry):
        return int(entry[5]) if size else entry[4]

    before = list(entries(server))
    assert len(before) == (9 if size else 7)
    assert all(r[6] == "по имени, по возрастанию" for r in before)
    expected = (min if minimum else max)(before, key=value)
    press(server, "Home")
    assert row(1)[3] == before[0][3]
    snapshot(window, proof, "03-unsorted")
    for key, label in (("F10", "Меню папки. Создать папку…"), ("Escape", "Панель инструментов. Меню папки"),
                       ("Tab", "Поиск"), ("Tab", "Вид списка или сетки"), ("Tab", "Параметры вида"),
                       ("space", "А-Я · отмечено")):
        press(server, key)
        focused(re.escape(label) + "$")
    target = "Размер" if size else "Первое изменение" if minimum else "Последнее изменение"
    for label in ("Я-А", "Последнее изменение", "Первое изменение", "Размер"):
        press(server, "Down")
        focused(re.escape(label) + "$")
        if label == target:
            break
    snapshot(window, proof, "04-menu")
    press(server, "Return")
    press(server, "Tab")
    assert row()[3] == before[0][3], "sorting lost the current file"
    after = list(entries(server))
    order = ("по размеру" if size else "по дате") + (", по убыванию" if descending else ", по возрастанию")
    assert all(r[6] == order for r in after)
    assert sorted(r.group(3, 4, 5) for r in after) == sorted(r.group(3, 4, 5) for r in before)
    assert list(map(value, after)) == sorted(map(value, before), reverse=descending)
    last = minimum and descending
    press(server, "End" if last else "Home")
    chosen = row(len(after) if last else 1)
    assert chosen[3] == expected[3]
    print("SELECTED", chosen.group(1, 2, 3, 4, 5, 6), flush=True)
    snapshot(window, proof, "05-choice")
    return chosen[3]


def transfer(server, target, *, move=False):
    press(server, "Control_L", "x" if move else "c")
    tab(server, target)
    press(server, "Control_L", "v")


def enclosure(server, window, proof):
    extra = focused(r"Скопируйте из «(.+?)» в (\S+) ([a-z0-9.-]+)\.", description=True)
    tab(server, extra[1])
    chosen = next((entry for entry in entries(server) if entry[3] == extra[3]), None)
    assert chosen, extra[3]
    snapshot(window, proof, "09-enclosure")
    transfer(server, extra[2])
    return extra[2]


def attached_folder(server, window, proof):
    address = focused(r"Откройте в новой вкладке папку «(.+?)» по адресу (/[a-z0-9/-]+)", description=True)
    press(server, "Control_L", "t")
    press(server, "Control_L", "l")
    focused("Адрес папки")
    press(server, "Control_L", "a")
    for part in address[2].split("/")[1:]:
        press(server, "slash")
        enter(server, part)
    focused(re.escape(address[2]))
    snapshot(window, proof, "08-address")
    press(server, "Return")
    return enclosure(server, window, proof)


def exercise(server, window, proof, size):
    first = focused("Откройте в новой вкладке|самый ", description=True)[0]
    snapshot(window, proof, "02-job")
    attachment = attached_folder(server, window, proof) if first.startswith("Откройте") else None
    task = focused(r"(Переместите|Скопируйте) из «(.+?)» в (\S+) самый (маленький|большой|ранний|свежий) файл\.",
                   description=True)
    action, source, target, goal = task.groups()
    assert size == (goal in ("маленький", "большой"))
    tab(server, source)
    filename = sort_file(server, window, proof, goal)
    transfer(server, target, move=action == "Переместите")
    snapshot(window, proof, "06-paste")
    if size:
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
        attachment = enclosure(server, window, proof)
    elif not attachment:
        attachment = attached_folder(server, window, proof)
    assert attachment == target
    snapshot(window, proof, "10-done")
    focused("Готово · ")
    focused("Точность 100%", description=True)
    press(server, "Escape")
    snapshot(window, proof, "11-return")
    return source, (action, goal)


def explore(server, window, proof):
    open_file_practice(server, window, proof)
    for index, title in ((8, "размеру"), (9, "дате")):
        lesson = f"Тренировка {index}. Отбор файла по {title}."
        reach(server, lesson)
        if index == 9:
            focused(r"Тренировка 9\. Отбор файла по дате\..+ранний.+свежий.+F10")
        sources, requests = set(), set()
        for attempt in range(3):
            folder = proof / f"{index}-{attempt}"
            folder.mkdir()
            snapshot(window, folder, "01-lesson")
            press(server, "Return")
            source, request = exercise(server, window, folder, index == 8)
            sources.add(source)
            requests.add(request)
            focused(re.escape(lesson))
        assert len(sources) == 3, sources
        expected = ({("Скопируйте", "большой"), ("Переместите", "большой"), ("Переместите", "маленький")}
                    if index == 8 else {("Скопируйте", "ранний"), ("Скопируйте", "свежий")})
        assert requests == expected, requests
        print("PASS all three file assignments", title, sorted(sources), flush=True)


def record(env):
    xml = ElementTree.parse(Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml")
    results = []
    for i in (8, 9):
        best, = [item.find("Best") for item in xml.findall("./EditorLessonBests/EditorLessonRecord")
                 if item.findtext("Lesson") == f"field-ubuntu-{i:02}"]
        assert (best.findtext("Correct"), best.findtext("Errors")) == ("3", "0")
        results.append(best.findtext("Seconds"))
    return results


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
                assert reach(server, "Ubuntu. Тренировки 2/10") == 0
                assert record(env) == previous
            print("PASS visible files, sorting, keyboard copy, rename and reopen", flush=True)
    finally:
        server.close()


if __name__ == "__main__":
    main(*map(Path, sys.argv[1:]))
