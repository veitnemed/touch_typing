"""Bounded, optional paint field for the GTK lesson background."""
from collections import deque
from dataclasses import dataclass
import math
import random

import cairo


@dataclass(frozen=True)
class PaintMark:
    x: float
    y: float
    radius: float
    angle: float
    ink: int
    seed: float
    born: int


class PaintField:
    WIDTH, HEIGHT = 720, 480
    SETTLE_US = 920_000
    ACTIVE_LIMIT = 7
    # Red belongs to error feedback. Paint uses a restrained mineral palette.
    NIGHT = ((.27, .66, .64), (.35, .50, .78), (.61, .46, .71), (.70, .58, .34))
    DAY = ((.16, .51, .48), (.25, .42, .65), (.52, .35, .63), (.62, .46, .24))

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
            self.active = deque(PaintMark(m.x, m.y, m.radius, m.angle, m.ink, m.seed, m.born + offset)
                                for m in self.active)
            self.paused_at = None

    def stroke(self, now, moving=True):
        if self.paused_at is not None:
            return False
        self.settle(now)
        while len(self.active) >= self.ACTIVE_LIMIT:
            old = self.active.popleft()
            # Fast typing must not snap the oldest wet mark to its final size.
            self._bake(old, min(1, max(0, (now - old.born) / self.SETTLE_US)))
        r = self.random
        mark = PaintMark(r.uniform(.07, .93), r.uniform(.08, .9), r.uniform(28, 66),
                         r.uniform(0, math.tau), r.randrange(4), r.uniform(0, math.tau), now)
        self.serial += 1
        if moving:
            self.active.append(mark)
        else:
            self._bake(mark)
        return True

    def settle_all(self):
        while self.active:
            self._bake(self.active.popleft())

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
            ctx.set_operator(cairo.OPERATOR_DEST_IN)
            ctx.set_source_rgba(1, 1, 1, .965)
            ctx.paint()
            ctx.set_operator(cairo.OPERATOR_OVER)
            self._mark(ctx, mark, progress, bool(light))

    def _mark(self, ctx, mark, progress, light=None):
        ctx.save()
        # A smooth opacity envelope gives every mark a quiet, zero-velocity
        # entrance. Three related motions keep repeated input from stamping.
        ease = progress * progress * (3 - 2 * progress)
        growth = 1 - (1 - progress) ** 3
        variant = int(mark.seed * 3 / math.tau) % 3
        drift = (1 - ease) * 13 if variant == 1 else 0
        ctx.translate(mark.x * self.WIDTH + math.cos(mark.seed) * drift,
                      mark.y * self.HEIGHT + 9 * ease + math.sin(mark.seed) * drift)
        ctx.rotate(mark.angle + (.12 * (1 - ease) if variant == 2 else 0))
        if variant == 1:
            ctx.scale(.24 + .76 * growth, .66 * (.76 + .24 * growth))
        elif variant == 2:
            ctx.scale(.78 + .22 * growth, .66 * (.2 + .8 * growth))
        else:
            scale = .2 + .8 * growth
            ctx.scale(scale, scale * .66)
        light = self.light if light is None else light
        palette = self.DAY if light else self.NIGHT
        red, green, blue = palette[mark.ink]
        # Several translucent lobes merge into an irregular wet brush imprint.
        for i in range(5):
            angle = mark.seed + i * math.tau / 5
            distance = mark.radius * (.16 + .07 * math.sin(mark.seed + i))
            radius = mark.radius * (.61 + .13 * math.cos(mark.seed + i * 2))
            ctx.arc(math.cos(angle) * distance, math.sin(angle) * distance, radius, 0, math.tau)
            ctx.set_source_rgba(red, green, blue, .075 * ease)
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
