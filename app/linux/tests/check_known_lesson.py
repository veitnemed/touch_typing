"""Compare the entire saved plan with two known passages from the Ubuntu editor."""

import sys
from time import monotonic, sleep

from Xlib import X, XK
from Xlib.ext import xtest

from check_installed_classic import main, reach, stream
from check_installed_launch import picture, press, wait_for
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


def check_editor(window):
    """Require the editor to fit after a resize, even with a visible warning."""
    import pyatspi

    size = window.get_geometry()
    assert (size.width, size.height) == (960, 600)
    names = {"← К печати", "Найти в библиотеке", "Название набора печати", "Текст или код",
             "Содержимое набора печати", "Сохранить набор", "Начать печать", "Объём и таймер",
             "True Type", "Удалить"}
    boxes = {}

    def inspect(node):
        if node is None:
            return
        if node.name in names:
            rect = node.queryComponent().getExtents(pyatspi.WINDOW_COORDS)
            if rect.width > 0 and rect.height > 0:
                boxes.setdefault(node.name, tuple(rect))
        for i in range(node.childCount):
            inspect(node[i])

    previous = {}
    changed = monotonic()

    def settled():
        # The shell checks compact height every 200 ms. Include at least two
        # such cycles before comparing the final client rectangles.
        nonlocal changed
        boxes.clear()
        accessible()
        inspect(pyatspi.Registry.getDesktop(0))
        same = boxes == previous and boxes.keys() == names
        previous.clear()
        previous.update(boxes)
        if not same:
            changed = monotonic()
            print("ALLOCATE", boxes, flush=True)
        return same and monotonic() - changed >= .5

    try:
        wait_for(settled, "editor layout did not settle")
    finally:
        print("EDITOR", boxes, flush=True)
    assert boxes.keys() == names, names - boxes.keys()
    for name, (x, y, w, h) in boxes.items():
        # AT-SPI can report logical coordinates from inside the scaled GTK
        # child. Its coordinate system does not include X11 frame offsets.
        assert 0 <= x < x + w <= size.width, (name, x, w)
        assert 0 <= y < y + h <= size.height, (name, y, h)

    # Check the actual unscaled window as well. The panels must end before
    # the outer gutters on both sides and below the last row of buttons.
    # In the old layout the form filled the right gutter, and the focused
    # save button reached the bottom edge after a warning.
    def pixels(x, y, width, height):
        data = window.get_image(x, y, width, height, X.ZPixmap, 0xffffffff).data
        return set(zip(data[0::4], data[1::4], data[2::4]))

    background = pixels(12, 196, 3, 3)
    assert len(background) == 1
    for edge in ((10, 240, 5, 346), (944, 240, 5, 346), (15, 587, 930, 5)):
        colors = pixels(*edge)
        assert colors == background, ("clipped editor", edge, len(colors))
    assert len(pixels(300, 270, 575, 280)) > 100, "missing editor contents"


def known_cycles(server, window, proof):
    def snap(name):
        picture(window, proof / f"{name}.png")
        print("PAGE", name, [s[:95] for s, active in accessible() if active], flush=True)

    def focus(label):
        wait_for(lambda: any(n == label and active for n, active in accessible()), "expected focus on " + label)

    assert list(map(len, PARTS)) == [400, 500]
    snap("01-home")
    reach(server, "Редактор упражнений")
    press(server, "Return")
    reach(server, "Тексты и символы")
    press(server, "Return")
    snap("02-new")
    reach(server, "Название набора печати")
    write(server, "source")
    reach(server, "Содержимое набора печати")
    write(server, "\n\n".join(PARTS))
    snap("02-text")
    assert any("Ctrl+S" in n and "Ctrl+Tab" in n and active for n, active in accessible(descriptions=True))
    press(server, "Control_L", "s")
    snap("02-saved")
    focus("Начать печать")
    size = window.get_geometry()
    window.configure(width=960, height=600)
    server.sync()
    wait_for(lambda: window.get_geometry().width == 960, "compact editor missing")
    snap("02-resize")
    check_editor(window)
    snap("02-compact")
    # A pending change must not silently launch an older copy of the set.
    press(server, "Shift_L", "Tab")
    focus("Сохранить набор")
    press(server, "Shift_L", "Tab")
    focus("Содержимое набора печати")
    press(server, "Control_L", "End")
    write(server, "x")
    press(server, "Control_L", "Tab")
    focus("Сохранить набор")
    press(server, "Tab")
    focus("Начать печать")
    press(server, "Return")
    focus("Сохранить набор")
    check_editor(window)
    snap("02-edited")
    assert name_present("Набор изменён")
    press(server, "Shift_L", "Tab")
    focus("Содержимое набора печати")
    press(server, "Control_L", "End")
    press(server, "BackSpace")
    press(server, "Control_L", "s")
    focus("Начать печать")
    window.configure(width=size.width, height=size.height)
    server.sync()
    wait_for(lambda: window.get_geometry().width == size.width, "editor width did not return")
    print("PASS unsaved changes block stale text, Ctrl+S restores the start action", flush=True)
    press(server, "Tab")
    focus("Объём и таймер")
    press(server, "Return")
    snap("03-options")
    focus("Объём занятия · 1 цикл")
    for key in ("space", "Down", "Return"):
        press(server, key)
    snap("03-two")
    assert any("source" in n and "2 цикла" in n and "F5" in n for n, active in accessible())
    press(server, "F5")
    snap("04-start")
    done, total, first, cycle = wait_for(stream, "No next character")
    assert (done, total, cycle) == (0, 900, "1") and first in {"d", "n"}
    return PARTS if first == PARTS[0][0] else PARTS[::-1]


if __name__ == "__main__":
    main(*sys.argv[1:], start=known_cycles)
