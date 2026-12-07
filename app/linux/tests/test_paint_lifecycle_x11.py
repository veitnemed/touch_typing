"""Exercise paint's real GTK frame clock without lesson polling or new input.

Run under Xvfb with ``GSK_RENDERER=cairo``. In particular, pausing a wet
mark must not leave it dependent on another keystroke to resume animation.
"""
import random
import time
import unittest
import ctypes

import cairo
import gi

gi.require_version("Gtk", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("GdkX11", "4.0")
from gi.repository import GdkX11, GLib, Gtk

from visuals import ArcadeFeedback


def pump(milliseconds):
    deadline = time.monotonic() + milliseconds / 1000
    context = GLib.MainContext.default()
    while time.monotonic() < deadline:
        while context.pending():
            context.iteration(False)
        time.sleep(.002)


class CountedPaint(ArcadeFeedback):
    def __init__(self):
        super().__init__(desk=True)
        self.snapshots = 0

    def do_snapshot(self, snapshot):
        self.snapshots += 1
        return super().do_snapshot(snapshot)


class PaintLifecycle(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        Gtk.init()
        cls.x11 = ctypes.CDLL("libX11.so.6")
        cls.x11.XOpenDisplay.restype = ctypes.c_void_p
        cls.x11.XSetInputFocus.argtypes = ctypes.c_void_p, ctypes.c_ulong, ctypes.c_int, ctypes.c_ulong
        cls.x11.XSync.argtypes = ctypes.c_void_p, ctypes.c_int
        cls.x11.XCloseDisplay.argtypes = (ctypes.c_void_p,)
        cls.display = cls.x11.XOpenDisplay(None)

    @classmethod
    def tearDownClass(cls):
        if cls.display:
            cls.x11.XCloseDisplay(cls.display)

    def focus(self, window):
        # Bare Xvfb has no window manager to honor an application request for focus.
        self.assertTrue(self.display)
        xid = GdkX11.X11Surface.get_xid(window.get_surface())
        self.x11.XSetInputFocus(self.display, xid, 1, 0)
        self.x11.XSync(self.display, 0)
        pump(50)
        self.assertTrue(window.is_active())

    def setUp(self):
        self.settings = Gtk.Settings.get_default()
        self.previous_motion = self.settings.get_property("gtk-enable-animations")
        self.settings.set_property("gtk-enable-animations", True)
        self.stage = CountedPaint()
        self.stage.paint_field.random = random.Random(37)
        self.window = Gtk.Window(child=self.stage)
        self.window.set_default_size(720, 480)
        self.window.present()
        pump(150)
        self.focus(self.window)
        # A nonempty sample renders the desk, but observe() is deliberately
        # never called: model polling must not hide a missing frame callback.
        self.stage.sample = (1, 0, 0)
        self.stage.set_paint(True)
        pump(40)

    def tearDown(self):
        self.window.destroy()
        pump(20)
        self.settings.set_property("gtk-enable-animations", self.previous_motion)

    def field_picture(self):
        field = self.stage.paint_field
        surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, field.WIDTH, field.HEIGHT)
        field.draw(cairo.Context(surface), field.WIDTH, field.HEIGHT, GLib.get_monotonic_time())
        return bytes(surface.get_data())

    def assert_empty(self):
        field = self.stage.paint_field
        self.assertFalse(field.active)
        self.assertEqual(field.serial, 0)
        self.assertIsNone(field.paused_at)
        self.assertTrue(all(not any(surface.get_data()) for surface in field.surfaces))

    def assert_native_frames(self, previous):
        deadline = time.monotonic() + .6
        while self.stage.snapshots - previous < 3 and time.monotonic() < deadline:
            pump(20)
        self.assertGreaterEqual(self.stage.snapshots - previous, 3,
                                "Animation must produce native frames without another key or model poll")

    def test_wet_paint_resumes_without_another_key_or_model_poll(self):
        self.stage.paint_stroke()
        pump(70)
        self.assertEqual(len(self.stage.paint_field.active), 1)
        self.stage.pause_paint(True)
        pump(70)  # Drain the final queued frame and its removed callback.
        frozen = self.field_picture()
        paused_frames = self.stage.snapshots
        pump(160)
        self.assertEqual(self.stage.snapshots, paused_frames)
        self.assertTrue(self.field_picture() == frozen, "Paused pigment must not change")
        self.assertEqual(self.stage.tick_id, 0)

        self.stage.pause_paint(False)
        resumed_frames = self.stage.snapshots
        self.assert_native_frames(resumed_frames)
        pump(160)  # The intentionally soft entrance may initially quantize to transparent pixels.
        self.assertTrue(self.field_picture() != frozen, "Resumed pigment must change visibly")
        self.assertEqual(self.stage.paint_field.serial, 1)
        pump(1300)
        self.assertFalse(self.stage.paint_field.active)
        self.assertEqual(self.stage.tick_id, 0)
        self.assertTrue(any(self.stage.paint_field.surface.get_data()))

    def test_disable_while_wet_or_paused_clears_and_cannot_revive_old_paint(self):
        for paused in (False, True):
            with self.subTest(paused=paused):
                self.stage.set_paint(True)
                self.stage.paint_stroke()
                pump(40)
                if paused:
                    self.stage.pause_paint(True)
                self.stage.set_paint(False)
                pump(70)
                self.assert_empty()
                self.assertEqual(self.stage.tick_id, 0)
                self.stage.pause_paint(False)
                self.stage.paint_stroke()
                pump(50)
                self.assert_empty()
                self.assertEqual(self.stage.tick_id, 0)

    def test_unmap_cleans_up_a_paused_mark_and_remap_can_animate(self):
        self.stage.paint_stroke()
        pump(40)
        self.stage.pause_paint(True)
        self.window.set_visible(False)
        pump(70)
        self.assert_empty()
        self.assertEqual(self.stage.tick_id, 0)
        self.window.present()
        pump(70)
        self.focus(self.window)
        self.stage.sample = (1, 0, 0)
        self.stage.paint_stroke()
        frames = self.stage.snapshots
        self.assert_native_frames(frames)
        self.assertEqual(self.stage.paint_field.serial, 1)

    def test_native_theme_round_trip_preserves_wet_geometry_while_paused(self):
        self.stage.paint_stroke()
        pump(180)
        self.stage.pause_paint(True)
        pump(70)
        field = self.stage.paint_field
        wet = tuple(field.active)
        night = bytes(field.frame.get_data())
        self.assertTrue(any(night))
        self.stage.light = True
        self.stage.queue_draw()
        pump(70)
        day = bytes(field.frame.get_data())
        self.assertTrue(field.light)
        self.assertTrue(day != night, "The two themes must use different pigment colors")
        self.assertTrue(day[3::4] == night[3::4], "Changing language must preserve mark coverage")
        self.assertEqual(tuple(field.active), wet)
        self.stage.light = False
        self.stage.queue_draw()
        pump(70)
        self.assertTrue(bytes(field.frame.get_data()) == night, "A palette round trip must restore identical pixels")
        self.assertEqual(tuple(field.active), wet)
        self.assertEqual(field.serial, 1)

    def test_resize_updates_the_mask_without_resetting_the_painting(self):
        self.window.set_child(None)
        overlay = Gtk.Overlay(child=self.stage)
        guard = Gtk.Box(halign=Gtk.Align.CENTER, valign=Gtk.Align.CENTER)
        guard.set_size_request(240, 90)
        overlay.add_overlay(guard)
        self.window.set_child(overlay)
        pump(100)
        self.stage.sample = (1, 0, 0)
        self.stage.paint_guards = (guard,)
        self.settings.set_property("gtk-enable-animations", False)
        for _ in range(80):
            self.stage.paint_stroke()
        pump(70)
        field = self.stage.paint_field
        surfaces = field.surfaces
        for width, height in ((500, 300), (900, 600), (720, 480)):
            with self.subTest(width=width, height=height):
                self.window.set_default_size(width, height)
                pump(100)
                self.assertEqual((self.stage.get_width(), self.stage.get_height()), (width, height))
                valid, area = guard.compute_bounds(self.stage)
                self.assertTrue(valid)
                left = int(area.get_x() * field.WIDTH / width)
                top = int(area.get_y() * field.HEIGHT / height)
                right = int((area.get_x() + area.get_width()) * field.WIDTH / width)
                bottom = int((area.get_y() + area.get_height()) * field.HEIGHT / height)
                pixels = bytes(field.frame.get_data())
                stride = field.frame.get_stride()
                for y in range(top, bottom):
                    self.assertFalse(any(pixels[y * stride + left * 4:y * stride + right * 4]),
                                     "A resized protected widget must not retain old paint underneath")
                self.assertTrue(any(pixels))
                self.assertIs(field.surfaces, surfaces)
                self.assertEqual(field.serial, 80)

    def test_opted_in_paint_keeps_animating_when_desktop_disables_other_motion(self):
        self.settings.set_property("gtk-enable-animations", False)
        self.stage.paint_stroke()
        self.assertEqual(len(self.stage.paint_field.active), 1)
        frames = self.stage.snapshots
        self.assert_native_frames(frames)
        early = self.field_picture()
        pump(180)
        self.assertNotEqual(self.field_picture(), early,
                            "The enabled Paint effect must visibly develop under this desktop setting")
        self.settings.set_property("gtk-enable-animations", True)
        self.stage.paint_stroke()
        frames = self.stage.snapshots
        self.assert_native_frames(frames)
        self.settings.set_property("gtk-enable-animations", False)
        pump(1300)
        self.assertFalse(self.stage.paint_field.active)
        self.assertEqual(self.stage.tick_id, 0)
        static = self.field_picture()
        pump(100)
        self.assertEqual(self.field_picture(), static, "Finished paint must remain stable")

    def test_focus_loss_freezes_animation_without_erasing_wet_paint(self):
        if not hasattr(self.stage, "motion_focus"):
            self.skipTest("The packaged GTK version predates focus-aware paint")
        self.stage.paint_stroke()
        pump(160)
        other = Gtk.Window()
        self.addCleanup(other.destroy)
        other.present()
        pump(50)
        self.focus(other)
        frozen = self.field_picture()
        self.assertFalse(self.stage.tick_id)
        self.stage.paint_stroke()
        pump(120)
        self.assertEqual(self.field_picture(), frozen)
        self.assertEqual(self.stage.paint_field.serial, 1)
        self.focus(self.window)
        self.assertIsNone(self.stage.paint_field.paused_at)
        self.assert_native_frames(self.stage.snapshots)
        self.assertNotEqual(self.field_picture(), frozen)


if __name__ == "__main__":
    unittest.main(verbosity=2)
