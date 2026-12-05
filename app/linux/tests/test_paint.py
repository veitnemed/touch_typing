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
        field.settle(31_000_000)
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


if __name__ == "__main__":
    unittest.main()
