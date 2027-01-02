"""Exercise Pango cell boundaries and completion placement without a window."""
from itertools import product
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest

import gi
gi.require_version("Gdk", "4.0")
gi.require_version("Gtk", "4.0")
gi.require_version("Gsk", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("Pango", "1.0")
gi.require_version("PangoCairo", "1.0")
from gi.repository import Pango, PangoCairo
from visuals import CodePracticeView, CodeRowLayout, PracticeLine
from typing_keyboard import _GuideFit, typing_area_width, frequent_mistakes
from ui_scale import UiScale, scale_status


class ProgressSelection(unittest.TestCase):
    def test_skip_empty_unavailable_pre_upgrade_and_perfect_results(self):
        for stats in (None, {}, {"A": {"legacyAttempts": 30, "legacyCorrect": 1}},
                      {"A": {"correct": 3, "attempts": 3}}, {"A": {"correct": 3, "attempts": 2}},
                      {"A": {"correct": -1, "attempts": 4}}):
            self.assertEqual([], frequent_mistakes(stats, str.lower, False))

    def test_history_ranks_expected_symbols_without_coloring_a_key_as_inaccurate(self):
        from typing_keyboard import TypingProgressView
        history = {"D": {"historyMisses": 2}, "Space": {"historyMisses": 5}}
        target = {"D": "d", "Space": " "}.get
        self.assertIsNone(TypingProgressView.percentage(history["D"]))
        self.assertEqual([("D", "d", 2)], frequent_mistakes(history, target, True))
        self.assertEqual([("Space", "Пробел", 5), ("D", "d", 2)], frequent_mistakes(history, target, False))

    def test_smoothed_miss_rate_then_physical_key(self):
        stats = {key: {"attempts": n, "correct": n - misses} for key, n, misses in
                 (("S", 5, 3), ("A", 5, 3), ("F", 60, 3), ("D", 99, 4), ("H", 2, 2))}
        for order in (stats, dict(reversed(list(stats.items())))):
            self.assertEqual([("A", "a", 3), ("S", "s", 3), ("H", "h", 2)],
                             frequent_mistakes(order, str.lower, True))

    def test_green_keys_favor_recurring_misses_and_shrink_one_offs(self):
        stats = {key: {"correct": n-m, "attempts": n} for key, n, m in
                 (("A", 20000, 100), ("S", 400, 12), ("D", 500, 25), ("G", 100, 0), ("H", 20, 1))}
        self.assertEqual(frequent_mistakes(stats, str.lower, True),
                         [("D", "d", 25), ("S", "s", 12), ("H", "h", 1)])
        stats["G"].update(attempts=103, correct=101, recentAttempts=3, recentMisses=2)
        stats["1"] = dict(attempts=3, correct=0, recentAttempts=3, recentMisses=3)
        self.assertEqual(frequent_mistakes(stats, str.lower, True), [("G", "g", 2)])
        self.assertEqual(frequent_mistakes(stats, str.lower, False), [("1", "1", 3), ("G", "g", 2)])

    def test_filter_before_ranking_follows_the_current_layout_and_layer(self):
        stats = {key: {"attempts": n, "correct": 0} for key, n in
                 (("NumPad1", 100), ("Space", 90), ("1", 80), ("A", 40), ("S", 30), ("D", 5))}
        target = {"1": "1", "Space": " ", "A": "ф", "S": "ы", "D": "в"}.get
        self.assertEqual([("A", "ф", 40), ("S", "ы", 30), ("D", "в", 5)],
                         frequent_mistakes(stats, target, True))
        self.assertEqual([("Space", "Пробел", 90), ("1", "1", 80), ("A", "ф", 40)],
                         frequent_mistakes(stats, target, False))
        target = {"1": "!", "A": "Ф"}.get
        self.assertEqual([("1", "!", 80), ("A", "Ф", 40)], frequent_mistakes(stats, target, False))
        self.assertEqual([("A", "Ф", 40)], frequent_mistakes(stats, target, True))

    def test_actual_scale_and_retry_without_geometry_change(self):
        self.assertEqual("В окне 100%", scale_status(0, 1))
        self.assertEqual("В окне 125%", scale_status(125, 1.25))
        self.assertIn("95% · ограничено размером окна", scale_status(125, .9491))
        changes = []
        with TemporaryDirectory() as root:
            dest = Path(root) / "interface-scale"
            dest.mkdir()
            scale = SimpleNamespace(path=dest, percent=60, save_error=False,
                                    queue_resize=lambda: changes.append(scale.percent))
            UiScale.set_percent(scale, 70)
            self.assertTrue(scale.save_error)
            self.assertIn("Не удалось сохранить", scale_status(70, .7, scale.save_error))
            self.assertEqual([dest], list(Path(root).iterdir()))
            UiScale.set_percent(scale, 73)
            self.assertTrue(scale.save_error)
            dest.rmdir()
            UiScale.set_percent(scale, 70)
            self.assertFalse(scale.save_error)
            self.assertEqual("70\n", dest.read_text())
            self.assertEqual([70], changes)



class TypingGeometry(unittest.TestCase):
    def test_code_stops_follow_shaped_text_including_tabs_and_multibyte_comments(self):
        context = PangoCairo.FontMap.get_default().create_context()
        font = Pango.FontDescription.from_string("DejaVu Sans Mono")
        for rounded, size, source in product((False, True), (17.25, 31.875, 36),
                                              ("", "x = " * 33, "  тест\t=\t'проверка'   ", "\t" + "x" * 130 + " ")):
            context.set_round_glyph_positions(rounded)
            layout = Pango.Layout.new(context)
            font.set_absolute_size(size * Pango.SCALE)
            layout.set_font_description(font)
            row = CodeRowLayout(layout, source)
            row.color(0, len(source), "#ffffff")
            layout.set_attributes(row.attrs)
            for i in range(len(source) + 1):
                byte = len(source[:i].expandtabs(4).encode())
                self.assertEqual(row.byte(i), byte)
                self.assertAlmostEqual(row.x(i), layout.index_to_pos(byte).x / Pango.SCALE, places=4)
            self.assertEqual(row.x(-1), 0)
            self.assertEqual(row.x(len(source) + 1), layout.get_size()[0] / Pango.SCALE)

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
