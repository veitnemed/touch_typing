"""Bound the paint field and protect lesson surfaces in both palettes."""
import random
import unittest
import cairo

from paint import PaintField


class PaintTests(unittest.TestCase):
    def field(self, light=False):
        field = PaintField(random.Random(41))
        field.set_light(light)
        return field

    def test_long_session_uses_one_fixed_raster_and_seven_live_marks(self):
        field = self.field()
        surface, frame = field.surface, field.frame
        for i in range(5000):
            self.assertTrue(field.stroke(i * 5000))
            self.assertLessEqual(len(field.active), PaintField.ACTIVE_LIMIT)
        self.assertIs(field.surface, surface)
        self.assertIs(field.frame, frame)
        self.assertEqual(len(surface.get_data()) + len(frame.get_data()), 720 * 480 * 4 * 2)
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
        field.settle(31_000_000)
        self.assertFalse(field.active)
        self.assertTrue(any(field.surface.get_data()))

    def test_reduced_motion_is_immediately_static_and_a_new_theme_is_clean(self):
        field = self.field()
        field.stroke(1, moving=False)
        self.assertEqual((len(field.active), field.serial), (0, 1))
        first = bytes(field.surface.get_data())
        field.settle(10_000_000)
        self.assertEqual(bytes(field.surface.get_data()), first)
        field.set_light(True)
        self.assertEqual(field.serial, 0)
        self.assertFalse(any(field.surface.get_data()))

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
            field.draw(ctx, 720, 480, 1_000_000, protected=((100, 150, 500, 60),))
            after = bytes(canvas.get_data())
            self.assertNotEqual(before, after)
            stride = canvas.get_stride()
            for y in range(150, 210):
                self.assertEqual(before[y * stride + 400:y * stride + 2400],
                                 after[y * stride + 400:y * stride + 2400])


if __name__ == "__main__":
    unittest.main()
