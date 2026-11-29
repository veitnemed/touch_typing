"""Render deterministic editor and browser scene states in a real GTK window (no engine/input claims).

Run with the Linux GTK dependencies and a desktop display:
  PYTHONPATH=linux /usr/bin/python3 linux/tests/test_native_selection_render.py OUTPUT_DIR
"""
from pathlib import Path
import sys
import time
import traceback

import gi
gi.require_version("Gtk", "4.0")
gi.require_version("GdkPixbuf", "2.0")
gi.require_version("Graphene", "1.0")
gi.require_version("Pango", "1.0")
from gi.repository import GdkPixbuf, GLib, Graphene, Gtk, Pango

from lab_view import CODE_FOCUS, CODE_SELECTION, LIGHT_SURFACES, DesktopView


def verify(window, view, output):
    selection = bytes.fromhex(CODE_SELECTION[1:])
    caret_color = bytes.fromhex(CODE_FOCUS[1:])
    first = "е\u0301🙂"
    end = view.units(first)
    assert end == 4
    layout = view.text_layout(first, 14, mono=True)
    after_cluster = int(layout.get_cursor_pos(len("е\u0301".encode()))[0].x / Pango.SCALE)
    after_emoji = int(layout.get_cursor_pos(len(first.encode()))[0].x / Pango.SCALE)
    assert 0 < after_cluster < after_emoji
    origin = 35 + 43  # Activity rail + line-number gutter, sidebar disabled.
    def capture(name, anchor, cursor, separator="\n"):
        view.update({"windows": [{"id": "code-test", "app": "code", "active": True,
                     "sidebar": False, "focus": "body", "title": "notes.txt",
                     "body": first + separator + "Я", "bodyAnchor": anchor, "bodyCursor": cursor}]})
        return capture_frame(name, start=origin)

    def capture_frame(name, start=0):
        paintable = Gtk.WidgetPaintable.new(view)
        ctx = GLib.MainContext.default()
        deadline = time.monotonic() + 2
        while time.monotonic() < deadline:
            for _ in range(60):
                if not ctx.iteration(False):
                    break
            frame = Gtk.Snapshot()
            paintable.snapshot(frame, view.get_width(), view.get_height())
            node = frame.to_node()
            if node and view.get_mapped() and window.get_renderer():
                rect = Graphene.Rect()
                rect.init(0, 0, view.get_width(), view.get_height())
                path = output / (name + ".png")
                assert window.get_renderer().render_texture(node, rect).save_to_png(str(path))
                image = GdkPixbuf.Pixbuf.new_from_file(str(path))
                data = image.get_pixels()
                stride, channels = image.get_rowstride(), image.get_n_channels()
                def row(y, color, tolerance=0):
                    matches = []
                    for x in range(start, image.get_width()):
                        i = y * stride + x * channels
                        if all(abs(actual - expected) <= tolerance
                               for actual, expected in zip(data[i:i+3], color)):
                            matches.append(x)
                    return matches
                return row
            view.queue_draw()
            time.sleep(.015)
        raise AssertionError("No actual GTK rendered frame for " + name)
    before_emoji = capture("caret-after-combining-mark", 2, 2)
    assert any(abs(x - origin - after_cluster) <= 1 for x in before_emoji(73, caret_color, 25))
    assert before_emoji(73, selection) == []
    after_first = capture("caret-after-emoji", end, end)
    assert any(abs(x - origin - after_emoji) <= 1 for x in after_first(73, caret_color, 25))
    assert after_first(73, selection) == []
    newline = capture("selected-line-break", end, end + 1)
    first_row = newline(73, selection)
    assert first_row and abs(first_row[0] - origin - after_emoji) <= 1, first_row
    assert newline(95, selection) == [], "next glyph was not selected"
    backward = capture("selected-line-break-backward", end + 1, end)
    assert backward(73, selection) and backward(95, selection) == []
    across = capture("selected-across-lines", end + 2, 2)
    assert across(73, selection)[-1] == first_row[-1]
    assert across(95, selection)[0] == origin
    eof = capture("caret-at-file-end", end + 2, end + 2)
    assert eof(95, selection) == [], "EOF must not show a nonexistent line break"
    crlf = capture("selected-crlf", end, end + 2, "\r\n")
    assert crlf(73, selection) == first_row
    assert crlf(95, selection) == []
    assert any(abs(x - origin) <= 1 for x in crlf(95, caret_color, 25)), "CRLF advances two UTF-16 units"
    # Separate native browser state: if drawing aborts inside the body loop,
    # the shell/title alone can leave a nonempty render node. Require actual
    # text ink and selection coverage from the second body row as well.
    view.presentation_app = "chrome"
    browser_first, browser_second = "Русский абзац", "Вторая строка"
    word = "Вторая"
    browser_offset = view.units(browser_first) + 1
    browser = {"id": "chrome-test", "app": "chrome", "active": True, "focus": "body",
               "url": "https://docs.example.test/lesson", "body": browser_first + "\n" + browser_second, "activeTab": 0,
               "tabs": [{"title": "Учебная страница"}]}

    def chrome_frame(name, **change):
        view.update({"windows": [dict(browser, **change)]})
        return capture_frame(name)

    def changed_rows(before, after, tone, tolerance=0):
        return {y: sorted(set(after(y, tone, tolerance)) - set(before(y, tone, tolerance)))
                for y in range(view.get_height())}

    # Witness the actual text rows from painted frames so that a font,
    # header-density or DPI change does not swap first-line and second-line probes.
    document_ink = bytes((38, 51, 66))
    word_layout = view.text_layout(browser_second, 14, family=view.chrome_font)
    word_width = word_layout.get_cursor_pos(len(word.encode()))[0].x / Pango.SCALE
    for theme in ("dark", "light"):
        if theme == "light":
            window.add_css_class("reference-light")
        tone = "#35629b"
        selection = bytes.fromhex((LIGHT_SURFACES[tone] if theme == "light" else tone)[1:])
        empty = chrome_frame(f"chrome-empty-body-{theme}", body="")
        first = chrome_frame(f"chrome-single-line-{theme}", body=browser_first)
        ordinary = chrome_frame(f"chrome-multiline-body-{theme}")
        first_rows = [y for y, ink in changed_rows(empty, first, document_ink, 12).items() if len(ink) >= 4]
        second_rows = [y for y, ink in changed_rows(first, ordinary, document_ink, 12).items() if len(ink) >= 4]
        assert first_rows and second_rows and max(first_rows) < min(second_rows), (theme, first_rows, second_rows)

        selected = chrome_frame(f"chrome-second-line-selection-{theme}", bodyAnchor=browser_offset,
                                bodyCursor=browser_offset + view.units(word))
        added = {y: row for y, row in changed_rows(ordinary, selected, selection).items() if row}
        wid = max(added.values(), key=len, default=[])
        assert wid and min(added) > max(first_rows), ("Selection painted into the first paragraph", theme)
        assert set(added).intersection(second_rows), ("Selection missed the second paragraph", theme)
        left = min(64, view.get_width() * .07)
        assert abs(wid[0] - left) <= 2 and abs(wid[-1] + 1 - left - word_width) <= 2, (theme, wid, word_width)
    window.remove_css_class("reference-light")
    # Google, results, browser manager and a documentation page must use
    # different surfaces rather than repaint the same generic article shell.
    google = "https://www.google.com/"
    query = google + "search?q=python"
    def page_frame(name, address, body="", **state):
        return chrome_frame(name, url=address, body=body, bodyAnchor=0, bodyCursor=0, **state)

    def wide_rows(frame, tone, width):
        return [y for y in range(view.get_height()) if len(frame(y, bytes.fromhex(tone))) > width]

    home = page_frame("chrome-search-home", google)
    for color in ("4285f4", "ea4335", "fbbc05", "34a853"):
        hue = bytes.fromhex(color)
        assert sum(len(home(y, hue, 5)) for y in range(95, 190)) > 10, color
    docs = {"title": "Документация Python", "path": "https://docs.python.org/3/", "kind": "page"}
    repo = {"title": "Исходный репозиторий", "path": "https://github.com/veitnemed/touch_typing", "kind": "page"}
    first_result = page_frame("chrome-search-first-result", query, "python", entries=[docs, repo], item=0)
    second_result = page_frame("chrome-search-results", query, "python", entries=[docs, repo], item=1)
    first_focus = wide_rows(first_result, "e9f1fd", 300)
    second_focus = wide_rows(second_result, "e9f1fd", 300)
    assert first_focus and second_focus and max(first_focus) < min(second_focus), "Second result lost its keyboard focus"
    no_hits = page_frame("chrome-search-empty", query, "неизвестный запрос")
    assert not wide_rows(no_hits, "e9f1fd", 300)
    bookmarks = page_frame("chrome-bookmarks", "chrome://bookmarks", entries=[docs, repo], item=0)
    assert len(wide_rows(bookmarks, "dce7fc", 400)) > 12, "Bookmark manager header did not render"
    document = page_frame("chrome-python-document", docs["path"], "Наборы данных\nФайлы и кодировки")
    assert len(wide_rows(document, "285273", 400)) > 12, "Python site chrome did not render"
    page_frame("chrome-invalid-address", "https://[invalid")
    print(f"PASS real GTK editor and multi-line Chrome selection, combining mark and emoji offsets {after_cluster}/{after_emoji}px, "
          f"newline marker {len(first_row)}px; frames={output}", flush=True)


def main():
    output = Path(sys.argv[1]).resolve()
    output.mkdir(parents=True, exist_ok=True)
    app = Gtk.Application(application_id="com.touchtyping.SelectionRenderTest")
    status = 1
    def activate(application):
        nonlocal status
        window = Gtk.ApplicationWindow(application=application, default_width=640, default_height=360)
        view = DesktopView()
        view.presentation_app = "code"
        window.set_child(view)
        window.present()
        def run():
            nonlocal status
            try:
                verify(window, view, output)
                status = 0
            except Exception:
                traceback.print_exc()
            application.quit()
            return GLib.SOURCE_REMOVE
        GLib.timeout_add(100, run)
    app.connect("activate", activate)
    app.run([sys.argv[0]])
    return status


if __name__ == "__main__":
    sys.exit(main())
