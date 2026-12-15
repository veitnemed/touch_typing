"""Exercise the shared shell transform in a compact native window."""

import math
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import time

import gi

gi.require_version("Gtk", "4.0")
gi.require_version("Gsk", "4.0")
from gi.repository import GLib, Gtk

from ui_scale import UiScale, fitted_scale


def wait_for(predicate):
    deadline = time.monotonic() + 3
    while time.monotonic() < deadline:
        GLib.MainContext.default().iteration(False)
        if predicate():
            return
        time.sleep(.005)
    raise AssertionError("The shell did not reallocate")


def bounds(widget, window):
    valid, rectangle = widget.compute_bounds(window)
    assert valid
    return rectangle


def main():
    assert fitted_scale(0, 1920, 1080) == 1
    assert fitted_scale(125, 1920, 1080) == 1.25
    assert fitted_scale(125, 768, 512) == .8
    assert fitted_scale(60, 1920, 1080) == .6

    # A narrow cross-axis request is common during GTK's early layout passes.
    # The child must be measured at its minimum even while the wrapper offers
    # a smaller size so it can later fit the whole window by scaling down.
    class Measured(Gtk.Widget):
        def __init__(self):
            super().__init__()
            self.constraints = []

        def do_get_request_mode(self):
            return Gtk.SizeRequestMode.HEIGHT_FOR_WIDTH

        def do_measure(self, orientation, for_size):
            self.constraints.append((orientation, for_size))
            if orientation == Gtk.Orientation.HORIZONTAL:
                return 774, 900, -1, -1
            return 500, 700, -1, -1

    for percent in (100, 125):
        for size, expected in ((440, 774), (1200, math.ceil(1200 / (percent / 100))), (-1, -1)):
            child = Measured()
            child.set_visible(True)
            wrapper = UiScale(child, persistent=False)
            wrapper.set_percent(percent)
            wrapper.get_layout_manager().do_measure(wrapper, Gtk.Orientation.VERTICAL, size)
            assert child.constraints[-1] == (Gtk.Orientation.VERTICAL, expected), child.constraints

    with TemporaryDirectory() as sandbox:
        os.environ["XDG_CONFIG_HOME"] = sandbox
        config = Path(sandbox) / "TouchTypingStudio" / "interface-scale"
        config.parent.mkdir()
        config.write_text("invalid\n", encoding="utf-8")
        body = Gtk.Box(orientation=Gtk.Orientation.VERTICAL)
        spacer = Gtk.Box(vexpand=True)
        button = Gtk.Button(label="Bottom control", height_request=50)
        body.append(spacer)
        body.append(button)
        scale = UiScale(body)
        assert scale.percent == 0
        header = Gtk.Label(label="Title", height_request=50)
        window = Gtk.Window(default_width=700, default_height=400)
        window.set_titlebar(scale.mirror(header))
        window.set_child(scale)
        window.present()
        wait_for(lambda: window.get_width() > 0 and scale.factor < .9 and button.get_height() > 0)
        original_size = bounds(button, window).get_height()
        scale.set_percent(60)
        wait_for(lambda: math.isclose(scale.factor, .6) and bounds(button, window).get_height() < original_size)
        assert config.read_text(encoding="utf-8").strip() == "60"
        assert UiScale(Gtk.Box()).percent == 60
        scale.set_percent(61)
        assert scale.percent == 60
        wait_for(lambda: math.isclose(bounds(header, window).get_height() / header.get_height(), .6, abs_tol=.01))
        rect = bounds(button, window)
        x, y = rect.get_x() + rect.get_width() / 2, rect.get_y() + rect.get_height() / 2
        match = window.pick(x, y, Gtk.PickFlags.DEFAULT)
        assert match is button or match.is_ancestor(button), (match, rect)
        config.unlink()
        config.mkdir()
        scale.set_percent(70)
        wait_for(lambda: scale.factor > .6)
        assert scale.percent == 70 and scale.save_error and list(config.parent.iterdir()) == [config]
        config.rmdir()
        scale.set_percent(70)
        assert not scale.save_error and UiScale(Gtk.Box()).percent == 70
        assert list(config.parent.iterdir()) == [config]
        window.destroy()
    print("PASS GTK: compact window, one scale for layout and pointer selection, and persisted preference.")


if __name__ == "__main__":
    main()
