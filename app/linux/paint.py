"""Bounded, optional paint field for the GTK lesson background."""
from collections import deque
from dataclasses import dataclass, replace
import math
import random

import cairo


def typing_paint_action(before, after, typed):
    """Return a mark only for a newly accepted typing transition."""
    outcome = after.get("inputOutcome")
    miss = outcome["kind"] == "miss" if outcome else after["errors"] > before["errors"]
    if miss:
        # A True Type typo creates one red warning for the incorrect fragment;
        # further keys inside that same fragment do not re-trigger it.
        return None if after.get("trueType") and before.get("trueTypeInput") else "error"
    if (after["progressDone"] > before["progressDone"] and after.get("correct", False)
            and typed != "\b"):
        return "erase" if typed == " " else "ink"
    return None


def command_paint_action(done, errors, previous_done, previous_errors, *, space=False):
    """Classify a committed shortcut or Live action, excluding UI interactions."""
    if errors > previous_errors:
        return "error"
    if done > previous_done:
        return "erase" if space else "ink"
    return None


@dataclass(frozen=True)
class PaintMark:
    x: float
    y: float
    radius: float
    angle: float
    ink: int
    seed: float
    born: int
    kind: str = "ink"


class PaintField:
    WIDTH, HEIGHT = 720, 480
    SETTLE_US = 1_260_000
    ACTIVE_LIMIT = 7
    # Ordinary ink has no red; only an error mark may use the red pair below.
    NIGHT = ((.27, .66, .64), (.35, .50, .78), (.61, .46, .71), (.70, .58, .34))
    DAY = ((.16, .51, .48), (.25, .42, .65), (.52, .35, .63), (.48, .53, .27))
    ERROR_NIGHT = (.94, .16, .27)
    ERROR_DAY = (.76, .07, .19)

    def __init__(self, random_source=None):
        self.random = random_source or random.Random()
        self.active = deque()
        self.paused_at = None
        self.light = False
        self.serial = 0
        self.reset()

    def reset(self):
        self.active.clear()
        self.paused_at = None
        self.serial = 0
        self.surfaces = tuple(cairo.ImageSurface(cairo.FORMAT_ARGB32, self.WIDTH, self.HEIGHT) for _ in range(2))
        self.frame = cairo.ImageSurface(cairo.FORMAT_ARGB32, self.WIDTH, self.HEIGHT)

    @property
    def surface(self):
        return self.surfaces[int(self.light)]

    def set_light(self, light):
        self.light = bool(light)

    def set_paused(self, paused, now):
        if paused and self.paused_at is None:
            self.paused_at = now
        elif not paused and self.paused_at is not None:
            offset = max(0, now - self.paused_at)
            self.active = deque(replace(mark, born=mark.born + offset) for mark in self.active)
            self.paused_at = None

    def stroke(self, now, moving=True, kind="ink", protected=()):
        if kind not in ("ink", "error", "erase"):
            raise ValueError(f"Unknown paint action: {kind}")
        if self.paused_at is not None:
            return False
        self.settle(now)
        while len(self.active) >= self.ACTIVE_LIMIT:
            old = self.active.popleft()
            # Fast typing must not snap the oldest wet mark to its final size.
            self._bake(old, min(1, max(0, (now - old.born) / self.SETTLE_US)))
        r = self.random
        x, y = self._erase_center(protected) if kind == "erase" else self._ink_center(protected)
        mark = PaintMark(x, y, r.uniform(62, 94) if kind == "erase" else r.uniform(28, 66),
                         r.uniform(0, math.tau), r.randrange(4), r.uniform(0, math.tau), now, kind)
        self.serial += 1
        if moving:
            self.active.append(mark)
        else:
            self._bake(mark)
        return True

    @staticmethod
    def _allowed(x, y, protected):
        return all(not (left - 15 <= x <= left + width + 15 and
                        top - 15 <= y <= top + height + 15)
                   for left, top, width, height in protected)

    def _ink_center(self, protected):
        """Choose visible canvas according to this window's actual layout."""
        r = self.random
        for _ in range(120):
            x, y = r.uniform(.07, .93) * self.WIDTH, r.uniform(.08, .9) * self.HEIGHT
            if self._allowed(x, y, protected):
                return x / self.WIDTH, y / self.HEIGHT
        # A tiny window may leave only a narrow strip around instructional
        # controls. Search it deterministically before using an edge fallback.
        for y in range(8, self.HEIGHT - 8, 8):
            for x in range(8, self.WIDTH - 8, 8):
                if self._allowed(x, y, protected):
                    return x / self.WIDTH, y / self.HEIGHT
        return .02, .02

    def _erase_center(self, protected):
        """Aim a random wipe at visible pigment, falling back to recent wet paint."""
        self.frame.flush()
        pixels = self.frame.get_data()
        stride = self.frame.get_stride()
        chosen = None
        weight = 0
        for y in range(self.random.randrange(6), self.HEIGHT, 6):
            for x in range(self.random.randrange(6), self.WIDTH, 6):
                alpha = pixels[y * stride + x * 4 + 3]
                if alpha > 16 and self._allowed(x, y, protected):
                    weight += alpha
                    if self.random.randrange(weight) < alpha:
                        chosen = x / self.WIDTH, y / self.HEIGHT
        if chosen:
            return chosen
        wet = [mark for mark in self.active if mark.kind != "erase" and
               self._allowed(mark.x * self.WIDTH, mark.y * self.HEIGHT, protected)]
        if wet:
            mark = self.random.choice(wet)
            return mark.x, mark.y
        return self._ink_center(protected)

    def settle(self, now):
        if self.paused_at is not None:
            return
        while self.active and now - self.active[0].born >= self.SETTLE_US:
            self._bake(self.active.popleft())

    def _bake(self, mark, progress=1):
        # Both fixed rasters retain the same stroke geometry. A language switch
        # chooses its palette without erasing any part of the current painting.
        for light, surface in enumerate(self.surfaces):
            ctx = cairo.Context(surface)
            # New strokes gently lift old pigment, bounding contrast as well as memory.
            if mark.kind != "erase":
                ctx.set_operator(cairo.OPERATOR_DEST_IN)
                ctx.set_source_rgba(1, 1, 1, .965)
                ctx.paint()
            ctx.set_operator(cairo.OPERATOR_OVER)
            self._mark(ctx, mark, progress, bool(light), shimmer=False)

    @staticmethod
    def _smooth(value):
        value = min(1, max(0, value))
        return value * value * (3 - 2 * value)

    def _erase(self, ctx, mark, progress, light, shimmer):
        # A soft, wandering sweep clears existing wet and settled pigment in
        # event order. Its temporary blue edge vanishes before the hole settles.
        reveal = self._smooth(progress)
        ctx.translate(mark.x * self.WIDTH, mark.y * self.HEIGHT)
        ctx.rotate(mark.angle)
        # First lobe starts at the sampled painted point; the two later lobes
        # travel outwards. Clearing therefore begins early instead of popping
        # when a late, wider shape finally reaches the pigment.
        for index, (dx, dy, size) in enumerate(((0, 0, .82), (-.48, -.10, .72), (.49, -.09, .69))):
            part = self._smooth((progress - index * .11) / .64)
            if part == 0:
                continue
            cx = mark.radius * (dx - (1 - reveal) * .22 * (index != 0))
            cy = mark.radius * dy
            radius = mark.radius * size * (.30 + .70 * part)
            gradient = cairo.RadialGradient(cx, cy, 0, cx, cy, radius)
            gradient.add_color_stop_rgba(0, 0, 0, 0, part)
            gradient.add_color_stop_rgba(.58, 0, 0, 0, part)
            gradient.add_color_stop_rgba(1, 0, 0, 0, 0)
            ctx.set_operator(cairo.OPERATOR_DEST_OUT)
            ctx.set_source(gradient)
            ctx.arc(cx, cy, radius, 0, math.tau)
            ctx.fill()
            if shimmer and progress < 1:
                ctx.set_operator(cairo.OPERATOR_OVER)
                cyan = (.20, .58, .63) if light else (.62, .88, .91)
                ctx.set_source_rgba(*cyan, .24 * math.sin(math.pi * progress) * part)
                ctx.set_line_width(2.5)
                ctx.arc(cx, cy, radius * .76, -.62, 1.76)
                ctx.stroke()
        ctx.set_operator(cairo.OPERATOR_OVER)

    def _mark(self, ctx, mark, progress, light=None, shimmer=True):
        ctx.save()
        light = self.light if light is None else light
        if mark.kind == "erase":
            self._erase(ctx, mark, progress, light, shimmer)
            ctx.restore()
            return
        # The first frames are visible but gentle; the shape keeps travelling
        # after the color arrives. Three motions avoid identical stamps.
        ease = self._smooth(progress)
        arrival = self._smooth(progress / .34)
        growth = self._smooth(progress)
        variant = int(mark.seed * 3 / math.tau) % 3
        drift = (1 - ease) * 22 if variant == 1 else 0
        ctx.translate(mark.x * self.WIDTH + math.cos(mark.seed) * drift,
                      mark.y * self.HEIGHT + 14 * ease + math.sin(mark.seed) * drift)
        ctx.rotate(mark.angle + (.24 * (1 - ease) if variant == 2 else 0))
        if variant == 1:
            ctx.scale(.30 + .70 * growth, .66 * (.63 + .37 * growth))
        elif variant == 2:
            ctx.scale(.82 + .18 * growth, .66 * (.19 + .81 * growth))
        else:
            scale = .28 + .72 * growth
            ctx.scale(scale, scale * .66)
        red, green, blue = ((self.ERROR_DAY if light else self.ERROR_NIGHT) if mark.kind == "error"
                            else (self.DAY if light else self.NIGHT)[mark.ink])
        # Several translucent lobes merge into an irregular wet brush imprint.
        for i in range(5):
            angle = mark.seed + i * math.tau / 5
            distance = mark.radius * (.16 + .07 * math.sin(mark.seed + i))
            radius = mark.radius * (.61 + .13 * math.cos(mark.seed + i * 2))
            ctx.arc(math.cos(angle) * distance, math.sin(angle) * distance, radius, 0, math.tau)
            opacity = .14 if mark.kind == "error" else .11
            ctx.set_source_rgba(red, green, blue, opacity * arrival)
            ctx.fill()
        ctx.restore()

    def draw(self, ctx, width, height, now, protected=()):
        """Paint around text/control bounds. Coordinates match the host widget."""
        self.settle(now)
        ctx.save()
        # Exclude interactive and instructional surfaces from every mark.
        ctx.rectangle(0, 0, width, height)
        ctx.clip()
        ctx.set_fill_rule(cairo.FILL_RULE_EVEN_ODD)
        for x, y, w, h in protected:
            # Intersect complements one at a time. Nested controls and a label
            # inside its toolbar must stay excluded instead of XORing each other.
            ctx.new_path()
            ctx.rectangle(0, 0, width, height)
            ctx.rectangle(x - 9, y - 7, w + 18, h + 14)
            ctx.clip()
        ctx.scale(width / self.WIDTH, height / self.HEIGHT)
        ctx.set_source_surface(self.surface)
        ctx.paint()
        stamp_now = self.paused_at if self.paused_at is not None else now
        for mark in self.active:
            progress = min(1, max(0, (stamp_now - mark.born) / self.SETTLE_US))
            self._mark(ctx, mark, progress)
        ctx.restore()
