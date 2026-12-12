"""Seven original, quiet vignettes for the typing exam journey."""
import math

import cairo
from gi.repository import Gtk
from practice_widgets import ReferenceCanvas


# Ink, atmosphere and light change gently from dusk through to dawn.
COLORS = (
    ((.34, .27, .39), (.71, .48, .43), (.99, .75, .48)),
    ((.24, .28, .42), (.47, .43, .58), (.84, .83, .91)),
    ((.24, .25, .39), (.48, .40, .52), (.88, .77, .77)),
    ((.25, .24, .41), (.43, .36, .55), (.79, .78, .96)),
    ((.28, .26, .40), (.54, .40, .53), (1.0, .78, .56)),
    ((.30, .27, .42), (.56, .42, .53), (.98, .75, .61)),
    ((.43, .30, .40), (.77, .47, .48), (1.0, .79, .51)),
)


class ExamArt(ReferenceCanvas):
    """Decorative cached art; its card supplies the accessible name and focus."""
    def __init__(self, stage):
        self.stage = max(1, min(7, int(stage)))
        super().__init__(self.draw, 128)
        self.set_halign(Gtk.Align.END)
        self.set_valign(Gtk.Align.CENTER)

    def do_measure(self, orientation, _constraint):
        return (78, 128, -1, -1) if orientation == Gtk.Orientation.HORIZONTAL else (70, 70, -1, -1)

    def draw(self, _widget, cr, width, height):
        # Preserve the vignette's proportions when a narrow card lends it less width.
        scale = min(width / 128, height / 70)
        cr.save(); cr.translate(width - 128 * scale, (height - 70 * scale) / 2); cr.scale(scale, scale)
        ink, atmosphere, light = COLORS[self.stage - 1]
        cr.push_group()
        # A soft pool of colour integrates the vignette with the card surface.
        haze = cairo.RadialGradient(70, 38, 0, 70, 38, 67)
        haze.add_color_stop_rgba(0, *atmosphere, .46)
        haze.add_color_stop_rgba(1, *atmosphere, 0)
        cr.set_source(haze); cr.paint()

        def poly(points, color, alpha=1):
            cr.set_source_rgba(*color, alpha); cr.move_to(*points[0])
            for point in points[1:]: cr.line_to(*point)
            cr.close_path(); cr.fill()
        def line(points, color, alpha=1, thickness=1.5):
            cr.set_source_rgba(*color, alpha); cr.set_line_width(thickness)
            cr.set_line_cap(cairo.LINE_CAP_ROUND); cr.set_line_join(cairo.LINE_JOIN_ROUND)
            cr.move_to(*points[0])
            for point in points[1:]: cr.line_to(*point)
            cr.stroke()
        def circle(x, y, radius, color, alpha=1):
            cr.set_source_rgba(*color, alpha); cr.arc(x, y, radius, 0, math.tau); cr.fill()
        def box(x, y, w, h, color, alpha=1):
            cr.set_source_rgba(*color, alpha); cr.rectangle(x, y, w, h); cr.fill()

        dark = (.16, .16, .23)
        pale = (.88, .82, .83)
        if self.stage == 1:  # A warm house and a jetty: the departure.
            circle(87, 30, 18, light, .10)
            poly(((13, 61), (37, 51), (75, 53), (111, 63), (128, 70), (0, 70)), ink, .78)
            poly(((65, 36), (84, 23), (105, 37)), dark, .95)
            box(69, 36, 32, 23, pale, .75)
            box(81, 41, 9, 10, light, .96); box(94, 44, 5, 15, dark, .75)
            line(((14, 58), (61, 58)), pale, .55, 2)
            for x in (23, 38, 53): line(((x, 59), (x, 68)), pale, .38, 1.4)
        elif self.stage == 2:  # A yacht crossing the dark water.
            circle(91, 13, 4, light, .75)
            line(((15, 58), (113, 58)), atmosphere, .66, 1.4)
            poly(((28, 54), (101, 54), (91, 63), (41, 63)), dark, .95)
            line(((65, 13), (65, 53)), pale, .95, 1.7)
            poly(((61, 17), (61, 50), (31, 50)), pale, .92)
            poly(((70, 20), (70, 50), (94, 50)), light, .74)
            line(((42, 67), (88, 67)), light, .35, 1)
        elif self.stage == 3:  # A single arched bridge over the inlet.
            circle(101, 13, 4, light, .68)
            poly(((8, 41), (120, 41), (120, 53), (8, 53)), pale, .75)
            cr.set_source_rgba(*dark, .94); cr.move_to(40, 53)
            cr.curve_to(42, 40, 86, 40, 88, 53); cr.close_path(); cr.fill()
            line(((8, 40), (120, 40)), light, .76, 2)
            for x in (20, 42, 86, 108): line(((x, 33), (x, 40)), pale, .7, 1.3)
            line(((16, 63), (112, 63)), atmosphere, .65, 1)
        elif self.stage == 4:  # Observatory and a falling star.
            poly(((7, 65), (34, 55), (55, 58), (83, 49), (119, 62), (128, 70), (0, 70)), ink, .86)
            box(45, 37, 38, 21, pale, .74)
            cr.set_source_rgba(*pale, .87); cr.arc(64, 37, 19, math.pi, 0); cr.close_path(); cr.fill()
            line(((64, 19), (64, 37)), dark, .8, 2)
            box(60, 45, 8, 13, dark, .75)
            line(((86, 9), (111, 3)), light, .85, 1.8); circle(85, 9, 2, light, .9)
            for x, y in ((18, 15), (33, 7), (112, 25)): circle(x, y, 1, pale, .75)
        elif self.stage == 5:  # The only lighthouse, standing on rock.
            circle(79, 24, 21, light, .10)
            poly(((29, 70), (43, 53), (58, 50), (71, 54), (94, 47), (116, 65), (128, 70)), ink, .95)
            poly(((61, 54), (65, 19), (76, 19), (80, 54)), pale, .93)
            box(63, 16, 15, 4, dark, .95); box(66, 12, 9, 5, light, 1)
            poly(((64, 12), (70.5, 7), (77, 12)), dark, .95)
            box(69, 35, 4, 8, dark, .8)
            poly(((62, 16), (39, 11), (39, 22)), light, .16)
        elif self.stage == 6:  # A fast train along the coast.
            line(((9, 57), (119, 57)), pale, .44, 1.2)
            poly(((14, 50), (24, 36), (91, 36), (108, 40), (117, 50), (117, 54), (14, 54)), pale, .86)
            poly(((25, 39), (46, 39), (46, 45), (20, 45)), dark, .82)
            for x in (51, 65, 79, 93): box(x, 39, 9, 6, dark, .77)
            line(((17, 51), (110, 51)), light, .75, 1.4)
            for x in (34, 59, 85, 105): circle(x, 56, 2.5, dark, .9)
            line(((4, 62), (38, 62)), atmosphere, .6, 1)
        else:  # Golden sunrise with a hot-air balloon.
            circle(61, 52, 16, light, .80)
            poly(((0, 60), (25, 54), (50, 59), (82, 54), (109, 57), (128, 54), (128, 70), (0, 70)), ink, .73)
            circle(94, 22, 12, light, .90)
            poly(((83, 24), (105, 24), (99, 35), (89, 35)), light, .90)
            line(((89, 35), (91, 41), (97, 41), (99, 35)), pale, .8, 1)
            box(91, 41, 6, 3, dark, .9)
            line(((26, 64), (73, 64)), light, .35, 1)

        # Feather both horizontal edges; there is no framed rectangle around art.
        pattern = cr.pop_group()
        cr.set_source(pattern)
        mask = cairo.LinearGradient(0, 0, 128, 0)
        for stop, alpha in ((0, 0), (.14, .9), (.48, 1), (.88, .96), (1, 0)):
            mask.add_color_stop_rgba(stop, 1, 1, 1, alpha)
        cr.push_group()
        cr.mask(mask)
        horizontal = cr.pop_group()
        cr.set_source(horizontal)
        vertical = cairo.LinearGradient(0, 0, 0, 70)
        for stop, alpha in ((0, 0), (.14, .94), (.80, 1), (1, 0)):
            vertical.add_color_stop_rgba(stop, 1, 1, 1, alpha)
        cr.mask(vertical)
        cr.restore()
