"""Walk every Live catalog with key input and public AT-SPI labels, outside the client."""
import csv
import os
from pathlib import Path
import re
import sys
from tempfile import TemporaryDirectory
from time import monotonic, sleep

import pyatspi
from Xlib import display
from check_installed_launch import installed_home, install, launch, picture, press, sample, wait_for
from check_public_handoff import accessible, name_present


def current():
    return [n for n, active in accessible() if active]


def page():
    return [n for n, active in accessible()]


def home():
    return [n for n in page() if n.endswith("Открыть практику.") and
            re.search(r"(Тренировки 0/1[01]|С нуля 0/10)", n)]


def buttons(pattern):
    # GtkFlowBoxChild also reports the accessible name of its child button.
    accessible()
    result = []

    def visit(node):
        if node is None:
            return
        if pattern.match(node.name or "") and node.getRole() == pyatspi.ROLE_PUSH_BUTTON:
            result.append(node.name)
        for index in range(node.childCount):
            visit(node[index])

    visit(pyatspi.Registry.getDesktop(0))
    return result


def walk(server, window, out):
    start = monotonic()
    count = 0

    def key(k):
        nonlocal count
        press(server, k)
        count += 1

    def reach(name):
        for n in range(42):
            if name in current():
                return n
            key("Tab")
        raise AssertionError(("unreachable", name[:90], current()))

    def visit(group, item, idx, card, output):
        nonlocal visited, count
        turns = reach(card)
        assert (window.get_geometry().width, window.get_geometry().height) == (960, 600)
        step = count
        key("Return")
        wait_for(lambda: not name_present("Одно задание"), "still in catalog")
        if idx == 1 or (group == "VS Code" and item == "Тренировка" and idx == 11):
            picture(window, out / f"group-{visited + 1}-start.png")
        key("F1")
        key("F7")
        wait_for(lambda: name_present("Пропустить"), "F7 preview missing")
        key("F7")
        wait_for(lambda: not name_present("Пропустить"), "F7 kept playing")
        if group == "VS Code" and item == "Тренировка" and idx == 1:
            # Night Express draws its pause controls on a canvas. Check the
            # actual frame, selection change and exact keyboard return.
            key("Escape")
            def snapshot(name):
                # The dark pause screen has only a title and four controls.
                # The ordinary sparse brightness guard misses their labels.
                # Inspect the full BGRx frame for the selected fill instead.
                _, surface = sample(window)
                surface.write_to_png(str(out / ("pause-" + name + ".png")))
                data = bytes(surface.get_data())
                fill = bytes.fromhex("684724")
                offsets = [m.start() for m in re.finditer(re.escape(fill), data) if not m.start() % 4]
                assert len(offsets) > 1500, (name, len(offsets))
                xs = [offset % surface.get_stride() // 4 for offset in offsets]
                return data, (min(xs), max(xs))

            first, left = snapshot("first")
            key("Tab")
            second, right = snapshot("second")
            assert first != second and left[1] < right[0], (left, right)
            press(server, "Shift_L", "Tab")
            count += 1
            third, back = snapshot("restored")
            assert first == third and back == left, "selected pause action changed"
            print("CANVAS", left, right, back, flush=True)
        else:
            for _ in range(3):
                key("F9" if group == "terminal" else "Escape")
                if name_present("В каталог"):
                    break
                assert not name_present("Одно задание"), "returned before confirming pause"
            assert name_present("В каталог") and name_present("Продолжить"), page()[:14]
        key("Escape")
        wait_for(lambda: card in current(), "did not return to " + card[:60])
        visited += 1
        output.writerow([group, item, idx, card.split(". ")[1], turns, count - step, True])
        print("VISIT", visited, group, item, card[:62], flush=True)

    for k in ("Tab", "Tab", "Return"):
        key(k)
    modules = wait_for(lambda: home() or None, "missing catalog")
    print("MODULES", modules, flush=True)
    assert len(set(modules)) == len(modules) == 6
    visited = 0
    with (out / "installed.csv").open("w", encoding="utf-8", newline="") as report:
        output = csv.writer(report, lineterminator="\n")
        output.writerow(["module", "section", "number", "title", "tabs", "actions", "returned"])
        for module in modules:
            reach(module)
            key("Return")
            wait_for(lambda: name_present("Одно задание"), "no lesson choice")
            reach("Одно задание")
            key("Return")
            group = module.split(". ")[0]
            sections = [("Тренировка", 10)]
            if "С нуля 0/10" in module:
                group = "terminal"
                sections = [("Урок", 10), ("Миссия", 10)]
            elif "Навыки 0/6" in module:
                sections = [("Тренировка", 11), ("Урок", 6)]
            for item, amount in sections:
                if item == "Миссия":
                    reach("Практика")
                    key("Return")
                pattern = re.compile(r"^" + item + r" (\d+)\. ")
                cards = buttons(pattern)
                numbers = [int(pattern.match(n)[1]) for n in cards]
                print("CATALOG", group, item, numbers, flush=True)
                assert numbers == list(range(1, amount + 1)), cards[:1]
                for idx, card in enumerate(cards, 1):
                    visit(group, item, idx, card, output)
                    report.flush()
            key("Escape")
            wait_for(lambda: module in current(), "module did not retain focus")
        assert home() == modules
        assert visited == 77
        key("Escape")
        print("PASS installed cards", visited, count, round(monotonic() - start, 2), flush=True)
    return modules


def compact(server, window):
    window.configure(width=960, height=600)
    server.sync()
    wait_for(lambda: (window.get_geometry().width, window.get_geometry().height) == (960, 600),
             "compact window missing")
    sleep(.6)
    assert (window.get_geometry().width, window.get_geometry().height) == (960, 600)


def main(archive, out):
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    server = display.Display()
    try:
        with TemporaryDirectory(prefix="Учебный каталог ") as root:
            folder = Path(root) / "profile"
            env = installed_home(folder)
            env["GTK_A11Y"] = "atspi"
            app, menu, desktop = install(archive, folder, env)
            assert (app.parent / "BUILD_SHA").read_bytes() == (out / "SOURCE-SHA.txt").read_bytes()
            with launch(server, menu, env, app) as window:
                try:
                    compact(server, window)
                    modules = walk(server, window, out)
                except Exception:
                    print("FAILED", current(), [(n[:110], f) for n, f in accessible()][:20], flush=True)
                    sample(window)[1].write_to_png(str(out / "interrupted.png"))
                    raise
            with launch(server, desktop, env, app) as reopened:
                compact(server, reopened)
                for k in ("Tab", "Tab", "Return"):
                    press(server, k)
                wait_for(lambda: home() == modules, "preview changed a completion count")
                picture(reopened, out / "reopened.png")
                print("PASS no completion credits after 77 previews and restart", flush=True)
    finally:
        server.close()


if __name__ == "__main__":
    main(*map(Path, sys.argv[1:]))
