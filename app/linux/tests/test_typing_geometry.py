"""Exercise Pango cell boundaries and completion placement without a window."""
from itertools import product
import unittest

import gi
gi.require_version("Gdk", "4.0")
gi.require_version("Gtk", "4.0")
gi.require_version("Gsk", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("Pango", "1.0")
gi.require_version("PangoCairo", "1.0")
from gi.repository import Pango, PangoCairo
from visuals import CodePracticeView, PracticeLine
from typing_keyboard import _GuideFit, typing_area_width


class TypingGeometry(unittest.TestCase):
    def test_a_shrinking_window_caps_the_last_board_minimum(self):
        # A 960x600 window excludes the outer frame before fitting the scale.
        self.assertEqual(997, typing_area_width(1025, 952, 525 / 550))
        for viewport, scale in product((952, 1016, 1632), (.95, 1, 1.25)):
            width = typing_area_width(1850, viewport, scale)
            self.assertLessEqual(width * scale, viewport)
            self.assertLess(viewport - width * scale, scale)
        self.assertEqual(960, typing_area_width(960, 1632, 1.25))
        self.assertEqual(960, typing_area_width(960, 0, 1))

    def test_guide_uses_uniform_scale_only_if_the_grid_minimum_would_push_out_text(self):
        class Row:
            def get_first_child(self): return self
            def measure(self, orientation, size): return self.minimum, 1100, -1, -1
            def allocate(self, w, h, baseline, transform):
                self.size = (w, h)
                self.transform = transform

        row = Row()
        for row.minimum, viewport in product((666, 836, 981, 1024), (906, 955, 997, 1317)):
            _GuideFit.do_allocate(None, row, viewport, 196, -1)
            self.assertEqual(row.size, (max(viewport, row.minimum), 196))
            if viewport >= row.minimum:
                self.assertIsNone(row.transform)
            else:
                xx, yx, xy, yy, dx, dy = row.transform.to_2d()
                self.assertAlmostEqual(xx * row.minimum, viewport, places=3)
                self.assertEqual(xx, yy)
                self.assertEqual((yx, xy, dx, dy), (0, 0, 0, 0))

    def test_completion_keeps_selected_variant_and_current_line_visible(self):
        for height, stride, row, selected in product((124, 144, 195, 268, 295), (24, 28, 34), range(4), range(7)):
            pad = 8 if height < 195 else 28
            step = (height - 2 * pad) / 4
            top = pad + row * step
            with self.subTest(height=height, stride=stride, row=row, selected=selected):
                first, size, y = CodePracticeView.suggestion_window(top, step, height, stride, 7, selected)
                self.assertLessEqual(first, selected)
                self.assertLess(selected, first + size)
                self.assertLessEqual(first + size, 7)
                self.assertLessEqual(size, 4)
                bottom = y + size * stride + 8
                self.assertGreaterEqual(y, 4)
                self.assertLessEqual(bottom, height - 4)
                self.assertTrue(bottom <= top or y >= top + step)

    def test_short_completion_list_uses_no_empty_rows(self):
        self.assertEqual(CodePracticeView.suggestion_window(28, 60, 296, 24, 2, 1), (0, 2, 88))
        self.assertEqual(CodePracticeView.suggestion_window(5, 12, 22, 24, 2, 0), (0, 0, 0))

    def test_cyrillic_and_latin_edges_end_on_complete_cell_boundaries(self):
        layout = Pango.Layout.new(PangoCairo.FontMap.get_default().create_context())
        font = Pango.FontDescription.from_string(PracticeLine.TEXT_FONT)
        for size in (35, 42, 49):
            font.set_absolute_size(size * Pango.SCALE)
            layout.set_font_description(font)
            text = ("яркий " + PracticeLine.WORD_GAP + "June 2026 · ") * 7
            layout.set_text(text, -1)
            for width, start in product((479, 906, 954, 1317), (28, 40)):
                caret = layout.get_cursor_pos(len(text[:start].encode()))[0]
                origin = width / 3 - caret.x / Pango.SCALE
                left, right = PracticeLine.visible_run(layout, origin, width)
                self.assertLess(left, width / 3)
                self.assertGreater(right, width / 3)
                self.assertGreaterEqual(left, 4)
                self.assertLessEqual(right, width - 4)
                for index in range(len(text)):
                    cell = layout.index_to_pos(len(text[:index].encode()))
                    a = origin + cell.x / Pango.SCALE
                    b = a + cell.width / Pango.SCALE
                    for edge in (left, right):
                        self.assertFalse(a + .01 < edge < b - .01, (width, edge, a, b))
