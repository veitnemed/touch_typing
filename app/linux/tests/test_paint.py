"""Bound the paint field and protect lesson surfaces in both palettes."""
import random
import math
from dataclasses import replace
import unittest
import cairo

from paint import PaintField, typing_paint_action


class PaintTests(unittest.TestCase):
    def test_only_accepted_transitions_create_paint_actions(self):
        before = dict(errors=0, progressDone=0, trueType=False, trueTypeInput="")
        state = lambda **changes: {**before, "correct": True, **changes}
        self.assertIsNone(typing_paint_action(before, state(), "x"))
        self.assertEqual(typing_paint_action(before, state(errors=1, correct=False), "x"), "error")
        self.assertEqual(typing_paint_action(before, state(inputOutcome={"kind": "miss"}), "x"), "error")
        self.assertIsNone(typing_paint_action(before, state(errors=1, inputOutcome={"kind": "skip"}), "x"))
        self.assertEqual(typing_paint_action(before, state(progressDone=1), "x"), "ink")
        self.assertEqual(typing_paint_action(before, state(progressDone=1), " "), "erase")
        self.assertEqual(typing_paint_action(before, state(errors=1, correct=False), " "), "error")
        self.assertIsNone(typing_paint_action(before, state(progressDone=1), "\b"))
        self.assertIsNone(typing_paint_action(before, state(progressDone=1, correct=False), "x"))
        pending = {**before, "errors": 1, "trueType": True, "trueTypeInput": "x"}
        self.assertIsNone(typing_paint_action(pending, {**pending, "errors": 2}, "y"))
        self.assertEqual(typing_paint_action(pending, {**pending, "progressDone": 1, "correct": True}, "z"), "ink")

    @staticmethod
    def render(field, now):
        canvas = cairo.ImageSurface(cairo.FORMAT_ARGB32, field.WIDTH, field.HEIGHT)
        field.draw(cairo.Context(canvas), field.WIDTH, field.HEIGHT, now)
        return bytes(canvas.get_data())

    def field(self, light=False):
        field = PaintField(random.Random(41))
        field.set_light(light)
        return field

    def test_long_session_uses_fixed_rasters_and_seven_live_marks(self):
        field = self.field()
        surfaces, frame = field.surfaces, field.frame
        for i in range(5000):
            self.assertTrue(field.stroke(i * 5000))
            self.assertLessEqual(len(field.active), PaintField.ACTIVE_LIMIT)
        self.assertIs(field.surfaces, surfaces)
        self.assertIs(field.frame, frame)
        self.assertEqual(sum(len(s.get_data()) for s in (*surfaces, frame)), 720 * 480 * 4 * 3)
        self.assertEqual(field.serial, 5000)
        self.assertGreater(len({(m.x, m.y, m.radius, m.angle, m.ink) for m in field.active}), 1)

    def test_settle_pause_and_resume_preserve_each_marks_age(self):
        field = self.field()
        field.stroke(100)
        mark = field.active[0]
        field.set_paused(True, 100_000)
        self.assertFalse(field.stroke(20_000_000))
        field.settle(20_000_000)
        self.assertEqual(field.active[0], mark)
        field.set_paused(False, 30_000_000)
        field.settle(30_000_001)
        self.assertEqual(len(field.active), 1)
        field.settle(31_300_000)
        self.assertFalse(field.active)
        self.assertTrue(any(field.surface.get_data()))

    def test_reduced_motion_is_static_and_both_palettes_keep_the_same_painting(self):
        field = self.field()
        field.stroke(1, moving=False)
        self.assertEqual((len(field.active), field.serial), (0, 1))
        first = bytes(field.surface.get_data())
        field.settle(10_000_000)
        self.assertEqual(bytes(field.surface.get_data()), first)
        field.stroke(11_000_000)
        wet = tuple(field.active)
        field.set_light(True)
        day = bytes(field.surface.get_data())
        self.assertEqual((field.serial, tuple(field.active)), (2, wet))
        self.assertTrue(any(day))
        self.assertNotEqual(first, day)
        self.assertEqual(first[3::4], day[3::4], "Paint coverage must be identical across palettes")
        field.set_light(False)
        self.assertEqual(bytes(field.surface.get_data()), first)
        self.assertEqual(tuple(field.active), wet)
        field.reset()
        self.assertEqual(field.serial, 0)
        self.assertTrue(all(not any(s.get_data()) for s in field.surfaces))

    def test_text_protected_regions_are_identical_to_the_clean_background(self):
        for light in (False, True):
            field = self.field(light)
            for i in range(150):
                field.stroke(i, moving=False)
            canvas = cairo.ImageSurface(cairo.FORMAT_ARGB32, 720, 480)
            ctx = cairo.Context(canvas)
            base = .97 if light else 0
            ctx.set_source_rgb(base, base, base)
            ctx.paint()
            before = bytes(canvas.get_data())
            for inner in ((), ((200, 160, 100, 20),), ((450, 180, 160, 40),), ((100, 150, 500, 60),)):
                with self.subTest(light=light, overlapping=inner):
                    ctx.set_source_rgb(base, base, base)
                    ctx.paint()
                    guards = ((100, 150, 500, 60), *inner)
                    field.draw(ctx, 720, 480, 1_000_000, protected=guards)
                    after = bytes(canvas.get_data())
                    self.assertNotEqual(before, after)
                    stride = canvas.get_stride()
                    for x, top, width, height in guards:
                        for y in range(top, top + height):
                            self.assertEqual(before[y * stride + x * 4:y * stride + (x + width) * 4],
                                             after[y * stride + x * 4:y * stride + (x + width) * 4])

    def test_three_motions_fade_in_gently_and_reach_the_same_settled_coverage(self):
        shapes = []
        for light in (False, True):
            for variant in range(3):
                field = self.field(light)
                field.stroke(0)
                field.active[0] = replace(field.active[0], seed=(variant + .2) * math.tau / 3)
                frames = [self.render(field, int(field.SETTLE_US * p))
                          for p in (0, .05, .2, .5, .99, 1)]
                mass = [sum(frame[3::4]) for frame in frames]
                self.assertEqual(mass[0], 0)
                self.assertTrue(all(a <= b for a, b in zip(mass[:4], mass[1:5])), mass)
                self.assertGreater(mass[4], mass[3])
                self.assertLess(abs(mass[5] - mass[4]), mass[4] * .015)
                self.assertLess(mass[1], mass[3] * .025, "onset must not flash a full imprint")
                if not light:
                    shapes.append(frames[3])
        self.assertEqual(len(set(shapes)), 3)

    def test_fast_typing_does_not_finish_the_oldest_mark_abruptly(self):
        for light in (False, True):
            field = self.field(light)
            for i in range(field.ACTIVE_LIMIT):
                field.stroke(i * 30_000)
            now = field.ACTIVE_LIMIT * 30_000
            before = self.render(field, now)
            field.stroke(now)
            after = self.render(field, now)
            self.assertLessEqual(max(abs(a - b) for a, b in zip(before, after)), 2)
            self.assertEqual(len(field.active), field.ACTIVE_LIMIT)

    @staticmethod
    def red_pixels(frame):
        return sum(red > green * 1.7 and red > blue * 1.4 and alpha > 16
                   for blue, green, red, alpha in zip(frame[0::4], frame[1::4], frame[2::4], frame[3::4]))

    def test_only_error_uses_red_pigment_in_both_themes(self):
        for light in (False, True):
            with self.subTest(light=light):
                correct = self.field(light)
                for i in range(4):
                    correct.stroke(i * 2_000_000, kind="ink")
                    self.assertEqual(self.red_pixels(self.render(correct, i * 2_000_000 + correct.SETTLE_US)), 0)
                error = self.field(light)
                error.stroke(0, kind="error")
                self.assertGreater(self.red_pixels(self.render(error, error.SETTLE_US)), 100)

    def test_space_sweeps_a_random_painted_patch_without_wiping_the_rest(self):
        for light in (False, True):
            with self.subTest(light=light):
                field = self.field(light)
                for i in range(45):
                    field.stroke(i, moving=False)
                # The last native frame is the visible, control-clipped field.
                # Use it to target actual pigment instead of a random blank.
                ctx = cairo.Context(field.frame)
                field.draw(ctx, field.WIDTH, field.HEIGHT, 1_000_000)
                before = self.render(field, 1_000_000)
                self.assertTrue(field.stroke(2_000_000, kind="erase"))
                self.assertEqual(field.active[0].kind, "erase")
                self.assertEqual(self.render(field, 2_000_000), before)
                middle = self.render(field, 2_000_000 + field.SETTLE_US // 2)
                final = self.render(field, 2_000_000 + field.SETTLE_US)
                opacity = lambda frame: sum(frame[3::4])
                self.assertLess(opacity(final), opacity(before) - 2000)
                self.assertLess(opacity(middle), opacity(before))
                self.assertEqual(final[:4], before[:4], "far corners must remain untouched")
                self.assertEqual(self.red_pixels(final), 0)
                self.assertEqual(bytes(field.surfaces[0].get_data())[3::4],
                                 bytes(field.surfaces[1].get_data())[3::4])

    def test_wipe_clears_older_wet_paint_and_pauses_in_place(self):
        field = self.field()
        field.stroke(0, kind="error")
        painted = self.render(field, field.SETTLE_US - 1)
        field.frame.flush()
        field.stroke(120_000, kind="erase")
        self.assertEqual([mark.kind for mark in field.active], ["error", "erase"])
        before = self.render(field, 300_000)
        field.set_paused(True, 300_000)
        self.assertEqual(self.render(field, 20_000_000), before)
        field.set_paused(False, 20_000_000)
        self.assertEqual(self.render(field, 20_000_000), before)
        field.settle(22_000_000)
        self.assertFalse(field.active)
        self.assertLess(sum(field.surface.get_data()[3::4]), sum(painted[3::4]))

    def test_sparse_settled_pigment_is_found_and_blank_space_has_a_brief_blue_edge(self):
        field = self.field()
        field.stroke(0, moving=False)
        field.draw(cairo.Context(field.frame), field.WIDTH, field.HEIGHT, 1_000_000)
        x, y = field._erase_center(())
        pixels = field.frame.get_data()
        self.assertGreater(pixels[int(y * field.HEIGHT) * field.frame.get_stride() +
                                  int(x * field.WIDTH) * 4 + 3], 16)
        blank = self.field()
        blank.stroke(0, kind="erase")
        self.assertEqual(self.render(blank, 0), bytes(len(blank.frame.get_data())))
        visible = self.render(blank, blank.SETTLE_US // 2)
        self.assertGreater(sum(visible[3::4]), 0, "Space remains visible on a clean canvas")
        self.assertEqual(self.red_pixels(visible), 0)
        self.assertFalse(any(self.render(blank, blank.SETTLE_US)), "The blue edge must not become permanent paint")

    def test_narrow_visible_strip_has_a_valid_fallback_center(self):
        field = self.field()
        guard = ((0, 48, field.WIDTH, field.HEIGHT - 48),)
        field.stroke(0, protected=guard)
        mark = field.active[0]
        self.assertTrue(field._allowed(mark.x * field.WIDTH, mark.y * field.HEIGHT, guard))
        self.assertLess(mark.y * field.HEIGHT, 33)


if __name__ == "__main__":
    unittest.main()
