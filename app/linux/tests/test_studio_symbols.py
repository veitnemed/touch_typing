"""Exercise editor and navigation symbols without a display server."""
from itertools import product
from math import radians, tau
from types import SimpleNamespace
import unittest

import cairo
import gi
gi.require_version("Gdk", "4.0")
gi.require_version("Gtk", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("Pango", "1.0")
from lab_code_editor import CodeEditorSurface, editor_readout
from lab_render import CODE_BG, CODE_LINE_NO, CODE_ROW, CODE_STATUS, LIGHT_FOREGROUND, LIGHT_SURFACES
from gi.repository import Gdk
from practice_widgets import ReferenceGlyph, SECTION_SHORTCUTS, section_destination
from selection_live import ActivityMark, catalog_description, editor_caption, editor_position


def luminance(rgb):
    channels = (v / 255 for v in bytes.fromhex(rgb.lstrip("#")))
    linear = (v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4 for v in channels)
    return sum(v * k for v, k in zip(linear, (.2126, .7152, .0722)))


class EditorReadout(unittest.TestCase):
    def test_spoken_card_fields_have_one_separator_even_after_a_full_sentence(self):
        self.assertEqual("Урок 4. Поиск. Вернуть? F3.",
                         catalog_description("Урок 4", "", "Поиск. ", "Вернуть?", None, "F3"))
        self.assertEqual("Файл… Готово!", catalog_description("Файл…", "Готово!"))

    def test_utf16_cursor_counts_surrogate_pairs_and_windows_line_breaks(self):
        window = dict(body="🎨\r\nплан\r\n\r\n", bodyCursor=4)
        self.assertEqual("Строка 2. план", editor_readout(window))
        self.assertEqual("Строка 3. Пустая строка.", editor_readout(window | dict(bodyCursor=10)))
        self.assertEqual("Строка 4. Пустая строка.", editor_readout(window | dict(bodyCursor=100)))
        self.assertEqual("Строка 1. Пустая строка.", editor_readout({}))

    def test_selection_direction_and_trailing_newline_do_not_change_the_line_count(self):
        body = "🎨\nплан\nсводка\nданные"
        for anchor, cursor in [(3, 15), (15, 3), (3, 14), (14, 3)]:
            # The third line spans UTF-16 offsets 8..14, followed by a newline.
            window = dict(body=body, bodyAnchor=anchor, bodyCursor=cursor)
            self.assertEqual("Выделены строки 2–3. план · сводка", editor_readout(window))
        self.assertEqual("Строка 1. Выделено «🎨».",
                         editor_readout(dict(body=body, bodyAnchor=0, bodyCursor=2)))
        for newline in ("\n", "\r\n"):
            self.assertEqual("Строка 1. Выделен перенос строки.",
                             editor_readout(dict(body=newline, bodyAnchor=len(newline), bodyCursor=0)))

    def test_find_does_not_announce_a_previous_selection_after_a_miss(self):
        search = dict(body="case · архив\nCase · утверждено", focus="find", bodyCursor=4, bodyAnchor=0)
        self.assertEqual("Поиск в файле. Введите текст.", editor_readout(search))
        self.assertEqual("Поиск «caseX». Совпадений нет.",
                         editor_readout(search | dict(input="caseX", status="Совпадений нет")))
        self.assertEqual("Поиск «caseX». Совпадений нет.", editor_readout(search | dict(input="caseX")))
        # The engine may recognize another keyboard layout.
        self.assertEqual("Поиск «сфыу». Совпадение 2 из 2. Строка 2. Case · утверждено",
                         editor_readout(search | dict(input="сфыу", bodyAnchor=13, bodyCursor=17,
                                                       status="Совпадение 2 из 2")))

    def test_inline_find_uses_only_the_breadcrumb_row_at_each_width(self):
        for pane in (214, 306, 392, 504, 816):
            for status in ("Совпадений нет", "Совпадение 2 из 2"):
                with self.subTest(pane=pane, status=status):
                    labels, fields, boxes = [], [], []
                    surface = SimpleNamespace(
                        label=lambda text, x, y, size, color, width: labels.append((text, x, y, size, color, width)),
                        field=lambda value, win, x, y, width, *a, **kw: fields.append((value, x, y, width)),
                        fill=lambda color, x, y, w, h, radius: boxes.append((x, y, w, h)))
                    used = CodeEditorSurface.code_find_bar(surface, dict(input="case14", status=status), 90, 50, pane)
                    self.assertLessEqual(used, pane)
                    for x, y, w, h in boxes:
                        self.assertTrue(90 + pane - used <= x < x + w <= 90 + pane)
                        self.assertTrue(50 <= y < y + h < 50 + 29 - 2)
                    query, = fields
                    self.assertGreaterEqual(query[3], 70)
                    label, x, y, size, color, width = labels[-1]
                    self.assertEqual("Совпадений нет" if status.endswith("нет") else "2 из 2", label)
                    self.assertGreater(x, query[1] + query[3])
                    self.assertLessEqual(x + width, 90 + pane)
                    self.assertIn(color, LIGHT_FOREGROUND)

    def test_readout_follows_the_cursor_across_a_long_line(self):
        body = "x" * 400 + "номер-42" + "y" * 400
        label = editor_readout(dict(body=body, bodyCursor=403))
        self.assertIn("номер-42", label)
        self.assertEqual(2, label.count("…"))
        self.assertLessEqual(len(label), len("Строка 1. ") + 180)
        self.assertTrue(editor_readout(dict(body=body, bodyCursor=804)).endswith("yyyy"))


class PageSignalLifetime(unittest.TestCase):
    def test_close_disconnects_only_page_handlers_even_if_a_control_survives(self):
        from gi.repository import Gio
        from studio_widgets import ViewSignals
        target = Gio.SimpleAction.new("start", None)
        effects = []
        other = target.connect("activate", lambda *_: effects.append("other"))
        page = ViewSignals()
        page.connect(target, "activate", lambda _a, _p, tag: effects.append(tag), "page")
        target.activate(None)
        self.assertEqual(["other", "page"], effects)
        page.close()
        page.close()
        target.activate(None)
        self.assertEqual(["other", "page", "other"], effects)
        self.assertTrue(target.handler_is_connected(other))

    def test_replaced_controls_are_not_held_until_the_end_of_practice(self):
        import gc
        from gi.repository import Gio
        from studio_widgets import ViewSignals
        page = ViewSignals()
        target = Gio.SimpleAction.new("stay", None)
        handler = page.connect(target, "activate", lambda *_: None)
        for _ in range(500):
            disposable = Gio.SimpleAction.new("next", None)
            page.connect(disposable, "activate", lambda *_: None)
            del disposable
        gc.collect()
        self.assertEqual([handler], list(page._handlers))
        target.disconnect(handler)
        page.close()
        self.assertFalse(page._handlers)


class StudioSymbols(unittest.TestCase):
    def test_section_commands_need_only_alt_and_a_mapped_top_row_digit(self):
        mask = Gdk.ModifierType
        self.assertEqual({"0": "dashboard", "1": "home", "2": "typing", "3": "editor", "6": "shortcut-presets"},
                         SECTION_SHORTCUTS)
        bits = (mask.ALT_MASK, mask.CONTROL_MASK, mask.SHIFT_MASK, mask.SUPER_MASK,
                mask.META_MASK, mask.HYPER_MASK, mask.LOCK_MASK)
        for flags in product((False, True), repeat=len(bits)):
            modifiers = mask(0)
            for included, bit in zip(flags, bits):
                if included:
                    modifiers |= bit
            for key in (*"0123456789", "NumPad2", "F2"):
                match = flags[0] and not any(flags[1:-1])
                expected = SECTION_SHORTCUTS.get(key) if match else None
                self.assertEqual(expected, section_destination(key, modifiers), (key, flags))

    def test_status_counts_utf16_and_preserves_the_notebook_context(self):
        win = {"body": "привет\n🔍запись", "bodyCursor": 10, "url": "notes.py"}
        self.assertEqual("Стр 2, стлб 4   UTF-8   Python", editor_position(win))
        win.update(notebook={"cells": [{}, {}], "selected": 1}, focus="body")
        self.assertEqual("Ячейка 2/2  ·  Выбор ячеек", editor_position(win))
        win["notebook"]["editing"] = True
        self.assertTrue(editor_position(win).endswith("Редактирование"))
        win["focus"] = "find"
        self.assertTrue(editor_position(win).endswith("Фокус вне блокнота"))

    def test_timer_and_step_count_are_mutually_exclusive(self):
        state = {"solved": 3, "total": 12}
        self.assertEqual("3/12", editor_caption(state))
        state["practice"] = {"duration": 600, "remaining": 519}
        self.assertEqual("08:39", editor_caption(state))
        state["practice"]["remaining"] = 0
        self.assertEqual("00:00", editor_caption(state))
        self.assertEqual("", editor_caption({}))

    def test_distinct_shapes_fit_in_their_slots_at_both_scales(self):
        color = SimpleNamespace(red=1, green=1, blue=1, alpha=1)
        widget = SimpleNamespace(get_style_context=lambda: SimpleNamespace(get_color=lambda: color))
        for draw, names, size in (
                (ReferenceGlyph.draw, ("book", "edit", "gear", "refresh", "route"), 17),
                (ActivityMark.draw, ("files", "search", "branch", "run", "extensions"), 18)):
            for scale in (1, 1.25):
                extent = round(size * scale)
                seen = set()
                for name in names:
                    with self.subTest(name=name, scale=scale):
                        canvas = cairo.ImageSurface(cairo.FORMAT_A8, extent + 4, extent + 4)
                        cr = cairo.Context(canvas)
                        cr.translate(2, 2)
                        draw(SimpleNamespace(name=name), widget, cr, extent, extent)
                        canvas.flush()
                        pixels = bytes(canvas.get_data())
                        coverage = [(i % canvas.get_stride(), i // canvas.get_stride())
                                    for i, level in enumerate(pixels) if level > 40]
                        self.assertGreater(len(coverage), extent * 2)
                        self.assertTrue(all(2 <= x < extent + 2 and 2 <= y < extent + 2 for x, y in coverage))
                        self.assertNotIn(pixels, seen)
                        seen.add(pixels)

    def test_error_counter_has_a_cross_inside_its_ring(self):
        # Reproduce the snapshot operations in paint order. A later opaque
        # background disc used to erase both strokes in the middle of the ring.
        for size in (12, 15):
            with self.subTest(size=size):
                canvas = cairo.ImageSurface(cairo.FORMAT_A8, size, size)
                cr = cairo.Context(canvas)
                cr.set_operator(cairo.OPERATOR_SOURCE)
                def fill(color, x, y, w, h, radius):
                    cr.set_source_rgba(1, 1, 1, int(color == CODE_STATUS))
                    if w == h:
                        cr.arc(x + radius, y + radius, radius, 0, tau)
                    else:
                        cr.rectangle(x, y, w, h)
                    cr.fill()
                snapshot = SimpleNamespace(save=cr.save, restore=cr.restore,
                    translate=lambda p: cr.translate(p.x, p.y),
                    rotate=lambda degrees: cr.rotate(radians(degrees)))
                view = SimpleNamespace(snapshot=snapshot, foreground=lambda c: c, fill=fill)
                CodeEditorSurface.workbench_mark(view, "error", 0, 0, size, CODE_STATUS)
                canvas.flush()
                pixels = bytes(canvas.get_data())
                middle = (size // 2) * canvas.get_stride()
                self.assertGreater(pixels[middle + size // 2], 100)
                self.assertLess(pixels[middle + 2], 40)
                self.assertGreater(max(pixels[middle:middle + 2]), 100)

    def test_status_reserves_space_for_errors_before_a_long_branch(self):
        for width, expected in ((320, ["branch", "error", "warning"]), (136, ["branch", "error", "warning"]),
                                (100, ["error", "warning"]), (58, ["error"]), (24, [])):
            with self.subTest(width=width):
                marks, labels = [], []
                def label(value, x, y, size, color, width):
                    labels.append((x, x + width, value))
                def mark(name, x, y, size, color):
                    marks.append((x, x + size, name))
                view = SimpleNamespace(scene={"terminal": {"branch": "revision/" * 20},
                                              "diagnosticProblemCount": 123},
                                       workbench_mark=mark, label=label, text_width=lambda t, s: 7 * len(t))
                CodeEditorSurface.code_status_marks(view, 37, 160, width)
                self.assertEqual([key for _, _, key in marks], expected)
                if expected:
                    self.assertIn("123", [text for _, _, text in labels])
                boundary = 37
                for left, right, value in sorted(marks + labels):
                    self.assertGreaterEqual(left, boundary, value)
                    self.assertLessEqual(right, 37 + width, value)
                    boundary = right

    def test_file_sizes_dates_and_focus_on_light_and_dark_selections(self):
        from lab_nautilus import FILE_DETAIL, FILE_FOCUS
        from lab_view import _GNOME_DARK_FOREGROUND, _GNOME_DARK_SURFACES
        for detail, minimum, tones in ((FILE_DETAIL, 4.5, _GNOME_DARK_FOREGROUND),
                                       (FILE_FOCUS, 3, _GNOME_DARK_SURFACES)):
            for background in ("#ffffff", "#e4e4e4"):
                for fg, bg in ((detail, background), (tones[detail], _GNOME_DARK_SURFACES[background])):
                    high, low = sorted((luminance(fg), luminance(bg)), reverse=True)
                    self.assertGreaterEqual((high + .05) / (low + .05), minimum, (fg, bg))

    def test_line_numbers_and_status_contrast_against_editor_backgrounds(self):
        for ink in (CODE_LINE_NO, CODE_STATUS):
            for background in (CODE_BG, CODE_ROW):
                for fg, bg in ((ink, background), (LIGHT_FOREGROUND[ink], LIGHT_SURFACES[background])):
                    high, low = sorted((luminance(fg), luminance(bg)), reverse=True)
                    self.assertGreaterEqual((high + .05) / (low + .05), 4.5, (fg, bg))
