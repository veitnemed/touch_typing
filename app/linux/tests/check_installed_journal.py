"""Drive the journal and the original notebook by XTest, without inspecting the app's engine or state."""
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


def workbook(server, window, proof):
    """Continue from the existing VS Code card, after saving an extract."""
    press(server, "Return")
    wait_for(lambda: name_present("Одно задание"), "catalog did not open")
    reach(server, "Одно задание")
    press(server, "Return")
    reach(server, "Строки для сводки")
    snapshot(window, proof, "33-summary-card")
    press(server, "Return")

    def current(descriptions=False):
        return next((s for s, focused in accessible(descriptions=descriptions) if focused), "")

    def use(*chords):
        for chord in chords:
            press(server, *chord.split("+"))

    def focus(cell, editing=False):
        label = current()
        mode = "редактирование" if editing else "выбор ячейки"
        assert f"check.ipynb — Visual Studio Code. Блокнот · ячейка {cell} из 7 · {mode}." in label, label
        return label

    def printed(cell, value, *, changed=False):
        label = focus(cell, editing=changed)
        kind = "Предыдущий вывод" if changed else "Вывод"
        assert f". {kind}: {value} Блокнот:" in label, label

    def copy(cell):
        prompt = current(True)
        task = re.search(r"Перенесите из (\w+\.py) в check\.ipynb (строку|2 строки с) «([^»]+)»", prompt)
        assert task, prompt
        source, count, wanted = task.groups()
        use("Control_L+p")
        enter(server, source)
        use("Return", "Control_L+f")
        enter(server, wanted.partition(" ")[0])
        snapshot(window, proof, f"34-{cell}-find")
        assert source in current() and wanted in current(), current()
        use("Escape", "Control_L+l")
        if count.startswith("2"):
            use("Control_L+l")
        snapshot(window, proof, f"35-{cell}-lines")
        selection = current()
        if count.startswith("2"):
            match = re.search(r"Выделены строки \d+–\d+\. (.+) · (.+)$", selection)
            assert match and match[1] == wanted, selection
            block = "\n".join(match.groups())
        else:
            assert f"Выделено «{wanted}»" in selection, selection
            block = wanted
        use("Control_L+c", "Alt_L+1")
        snapshot(window, proof, f"36-{cell}-notebook")
        focus(cell)
        use("Return", "Control_L+v")
        snapshot(window, proof, f"37-{cell}-paste")
        assert block in focus(cell, editing=True), current()
        use("Escape")
        snapshot(window, proof, f"38-{cell}-selection")
        assert block in focus(cell), current()
        use("Shift_L+Return")
        snapshot(window, proof, f"39-{cell}-run")
        focus(cell + 1)
        return block

    wait_for(lambda: "panels.py" in current(True), "first source missing")
    snapshot(window, proof, "34-begin")
    pieces = copy(1)
    boxes = copy(2)
    use("Control_L+Return")
    snapshot(window, proof, "40-quantity")
    expected = int(pieces.split()[-1]) * int(boxes.split()[-1])
    printed(3, expected)
    use("Return", "Control_L+End", "space")
    snapshot(window, proof, "40b-changed")
    printed(3, expected, changed=True)
    use("Control_L+z", "Escape")
    snapshot(window, proof, "40c-back")
    printed(3, expected)
    use("Down")
    venue = copy(4)
    place, time = re.findall(r"= '([^']+)'", venue)
    use("Control_L+Return")
    snapshot(window, proof, "41-venue")
    printed(5, f"{place} {time}")
    use("Down")
    details = copy(6)
    unit = re.search(r"unit = '([^']+)'", details)[1]
    use("Control_L+Return")
    snapshot(window, proof, "42-total")
    assert current().endswith(f"Готово · {place} · {time} · {unit}: {expected}"), current()
    assert "Точность 100%" in current(True) and "Esc — к тренировкам" in current(True), current(True)
    use("Escape")
    snapshot(window, proof, "43-return")
    assert "Строки для сводки" in current(), current()


def score(env, lesson, correct):
    xml = ElementTree.parse(Path(env["XDG_DATA_HOME"]) / "TouchTypingStudio/progress.xml")
    journal, = [row.find("Best") for row in xml.findall("./EditorLessonBests/EditorLessonRecord")
                if row.findtext("Lesson") == lesson]
    assert (journal.findtext("Correct"), journal.findtext("Errors")) == (str(correct), "0")
    return ElementTree.tostring(journal)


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
            previous = score(env, "field-code-11", 3)
            with launch(server, desktop, env, app) as reopened:
                for key in ("Tab", "Tab", "Return"):
                    press(server, key)
                snapshot(reopened, proof, "32-reopened")
                assert reach(server, "VS Code. Тренировки 1/11 · Навыки 0/6.") == 2
                assert score(env, "field-code-11", 3) == previous
                try:
                    workbook(server, reopened, proof)
                except Exception:
                    snapshot(reopened, proof, "failed-book")
                    raise
            print("PASS two journals, accessible search, approved blocks, save and reopen", flush=True)
            summary = score(env, "field-code-02", 7)
            with launch(server, menu, env, app) as returned:
                for key in ("Tab", "Tab", "Return"):
                    press(server, key)
                snapshot(returned, proof, "44-both")
                assert reach(server, "VS Code. Тренировки 2/11 · Навыки 0/6.") == 2
            assert score(env, "field-code-11", 3) == previous
            assert score(env, "field-code-02", 7) == summary
            print("PASS original notebook and new journal coexist after reopening", flush=True)
    finally:
        server.close()


if __name__ == "__main__":
    main(*map(Path, sys.argv[1:]))
