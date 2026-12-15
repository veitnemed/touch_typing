"""Scale the desktop's layout and pointer coordinates together."""

import math
import os
from pathlib import Path
from tempfile import NamedTemporaryFile

from gi.repository import Gsk, Gtk


PERCENTAGES = (0, *range(60, 126, 5))


def scale_status(percent, factor, save_error=False):
    requested = percent or 100
    actual = round(factor * 100)
    caption = f"В окне {actual}%"
    if actual < requested:
        caption += " · ограничено размером окна"
    if save_error:
        caption += "\nНе удалось сохранить масштаб. Он действует до закрытия окна."
    return caption


def fitted_scale(percent, width, height):
    requested = (percent or 100) / 100
    return max(0.35, min(requested, width / 960, height / 550))


class _ScaleLayout(Gtk.LayoutManager):
    def __init__(self, owner, primary):
        super().__init__()
        self.owner = owner
        self.primary = primary

    def do_get_request_mode(self, widget):
        return widget.get_first_child().get_request_mode()

    def do_measure(self, widget, orientation, for_size):
        scale = (self.owner.percent or 100) / 100 if self.primary else self.owner.factor
        size = -1 if for_size < 0 else math.ceil(for_size / scale)
        child = widget.get_first_child()
        if size >= 0:
            other_axis = (Gtk.Orientation.VERTICAL if orientation == Gtk.Orientation.HORIZONTAL
                          else Gtk.Orientation.HORIZONTAL)
            cross_minimum, _, _, _ = child.measure(other_axis, -1)
            size = max(size, cross_minimum)
        minimum, natural, _, _ = child.measure(orientation, size)
        floor = 0.35 if self.primary else scale
        return math.ceil(minimum * floor), math.ceil(natural * scale), -1, -1

    def do_allocate(self, widget, width, height, baseline):
        owner = self.owner
        if self.primary:
            factor = fitted_scale(owner.percent, width, height)
            if not math.isclose(factor, owner.factor, abs_tol=0.005):
                owner.factor = factor
                for mirror in owner.mirrors:
                    mirror.queue_resize()
        widget.get_first_child().allocate(math.ceil(width / owner.factor),
                                          math.ceil(height / owner.factor), -1,
                                          Gsk.Transform.new().scale(owner.factor, owner.factor))


class UiScale(Gtk.Box):
    def __init__(self, child, *, persistent=True):
        super().__init__()
        dev_profile = os.environ.get("NABIRASHKA_DEV_PROFILE")
        config = Path(dev_profile or os.environ.get("XDG_CONFIG_HOME") or (Path.home() / ".config"))
        self.path = config / "TouchTypingStudio" / "interface-scale" if persistent else None
        self.percent = 0
        self.save_error = False
        if self.path is not None:
            try:
                value = int(self.path.read_text(encoding="utf-8"))
                if value in PERCENTAGES:
                    self.percent = value
            except (OSError, ValueError):
                pass
        self.factor = (self.percent or 100) / 100
        self.mirrors = []
        self.append(child)
        self.set_layout_manager(_ScaleLayout(self, True))

    def mirror(self, child):
        box = Gtk.Box()
        box.append(child)
        box.set_layout_manager(_ScaleLayout(self, False))
        self.mirrors.append(box)
        return box

    def set_percent(self, percent):
        if percent not in PERCENTAGES or (self.percent == percent and not self.save_error):
            return
        self.save_error = False
        if self.percent != percent:
            self.percent = percent
            self.queue_resize()
        if self.path is None:
            return
        temporary = None
        try:
            self.path.parent.mkdir(parents=True, exist_ok=True)
            with NamedTemporaryFile(mode="w", encoding="utf-8", dir=self.path.parent, delete=False) as handle:
                temporary = Path(handle.name)
                handle.write(f"{percent}\n")
            temporary.replace(self.path)
        except OSError:
            self.save_error = True
            if temporary is not None:
                try:
                    temporary.unlink(missing_ok=True)
                except OSError:
                    pass
