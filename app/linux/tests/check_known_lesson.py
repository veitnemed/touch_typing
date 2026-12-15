"""Compare the entire saved plan with two known passages from the Ubuntu editor."""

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
    # AT-SPI reports logical child allocations before Gtk's scale transform.
    # The text view also loses one scrollbar width with a long passage. Compare
    # siblings in that coordinate system, and measure visibility in X11 pixels.
    for name, (x, y, w, h) in boxes.items():
        assert x >= 0 and y >= 0 and w > 0 and h > 0, (name, x, y, w, h)
    buttons = [boxes[n] for n in ("Сохранить набор", "Начать печать", "Объём и таймер", "True Type", "Удалить")]
    x, y, w, h = boxes["Содержимое набора печати"]
    assert boxes["Найти в библиотеке"][0] < x
    assert max(boxes[n][1] + boxes[n][3] for n in ("Название набора печати", "Текст или код")) <= y
    assert all(y + h <= top and x <= left and left + width <= x + w for left, top, width, _ in buttons)
    assert all(left[0] + left[2] <= right[0] for left, right in zip(buttons, buttons[1:]))

    data = window.get_image(0, 0, size.width, size.height, X.ZPixmap, 0xffffffff).data
    assert len(data) == 4 * size.width * size.height

    def pixel(x, y):
        offset = 4 * (size.width * y + x)
        return data[offset:offset + 3]

    check_editor_pixels(pixel)


def check_editor_pixels(pixel):
    """Read the rendered 960×600 frame, with and without the warning banner."""
    background = pixel(12, 196)
    for x0, y0, w, h in ((10, 240, 5, 346), (944, 240, 5, 346), (15, 587, 930, 5)):
        assert all(pixel(x, y) == background for y in range(y0, y0 + h)
                   for x in range(x0, x0 + w)), ("clipped editor", x0, y0)
    assert len({pixel(x, y) for y in range(270, 550) for x in range(300, 875)}) > 100, "missing contents"

    def spans(y, start, end, surface):
        # Half-open horizontal intervals bounded by the surrounding colour.
        edges = [x for x in range(start, end)
                 if (pixel(x, y) == surface) != (pixel(x - 1, y) == surface)]
        assert len(edges) % 2 == 0, (y, edges)
        return list(zip(edges[::2], edges[1::2]))

    # Both panels, a field bounded on both sides, and five separate button
    # faces near the top and bottom of the action row inside the right panel.
    library, form = spans(420, 12, 948, background)
    assert 20 <= library[0] < library[1] < form[0] < form[1] <= 940
    start, end = form[0] + 4, form[1] - 4
    panel = pixel(start, 420)
    assert panel != background
    field, = spans(420, start, end, panel)
    assert start < field[0] < field[1] < end and field[1] - field[0] >= 500
    for y in (520, 545):
        assert spans(y, 12, 948, background) == [library, form]
        buttons = spans(y, start, end, panel)
        assert len(buttons) == 5 and all(start < l and r < end and r - l >= 60 for l, r in buttons), (y, buttons)
        print("VISIBLE", y, "field", field, "buttons", buttons, flush=True)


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


def edit_library(server, window, proof):
    """Replace the personal set while its original two-cycle lesson is saved."""
    reach(server, "Редактор упражнений")
    press(server, "Return")
    reach(server, "Тексты и символы")
    press(server, "Return")
    reach(server, "Найти в библиотеке")
    press(server, "Tab")
    press(server, "Return")
    wait_for(lambda: name_present("Начать печать"), "personal set did not open")
    picture(window, proof / "library-original.png")
    reach(server, "Содержимое набора печати")
    press(server, "Control_L", "a")
    replacement = "replacement set " * 25 + "today"
    write(server, replacement)
    press(server, "Control_L", "s")
    wait_for(lambda: any(name == "Начать печать" and active for name, active in accessible()),
             "edited personal set was not saved")
    picture(window, proof / "library-edited.png")
    return replacement


if __name__ == "__main__":
    from argparse import ArgumentParser

    parser = ArgumentParser()
    parser.add_argument("archive")
    parser.add_argument("proof")
    parser.add_argument("--edit-between-launches", action="store_true")
    args = parser.parse_args()
    main(args.archive, args.proof, start=known_cycles,
         edit_library=edit_library if args.edit_between_launches else None)
