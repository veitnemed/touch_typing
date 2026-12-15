"""Common GTK controls used by the desktop pages."""

from gi.repository import Gtk, Pango


def box(direction=Gtk.Orientation.VERTICAL, gap=8, *styles):
    widget = Gtk.Box(orientation=direction, spacing=gap)
    for style in styles:
        widget.add_css_class(style)
    return widget


def row(gap=8, *styles):
    return box(Gtk.Orientation.HORIZONTAL, gap, *styles)


def text(value="", *styles, wrap=False):
    widget = Gtk.Label(label=value, xalign=0)
    widget.set_wrap(wrap)
    widget.set_wrap_mode(Pango.WrapMode.WORD_CHAR)
    for style in styles:
        widget.add_css_class(style)
    return widget


class ViewSignals:
    """Own only the handlers belonging to one visit. Never keep a control alive."""
    def __init__(self):
        self._handlers = {}

    def connect(self, source, signal, callback, *data):
        handler = source.connect(signal, callback, *data)
        # Replaced tabs and buttons may disappear many times during a visit.
        # Drop their handles immediately, including during a long practice.
        self._handlers[handler] = source.weak_ref(self._forgotten, handler)
        return handler

    def _forgotten(self, handler):
        self._handlers.pop(handler, None)

    def button(self, name, callback, *styles):
        return button(name, callback, *styles, signals=self)

    def close(self):
        while self._handlers:
            handler, handle = self._handlers.popitem()
            source = handle()
            if source is not None:
                handle.unref()
                if source.handler_is_connected(handler):
                    source.disconnect(handler)


def button(name, callback, *styles, signals=None):
    # A placeholder label can keep naming a composite button after
    # set_child() replaces it, leaving its AT-SPI name empty.
    widget = Gtk.Button(label=name) if name else Gtk.Button()
    for style in styles:
        widget.add_css_class(style)
    if signals is None:
        widget.connect("clicked", lambda *_: callback())
    else:
        signals.connect(widget, "clicked", lambda *_: callback())
    return widget


def add(parent, *children):
    for child in children:
        parent.append(child)
    return parent


def expand(widget, vertical=False):
    widget.set_vexpand(True) if vertical else widget.set_hexpand(True)
    return widget


def expander_content(expander, child):
    # A collapsed GtkExpander unroots its child. GTK can still visit
    # that child during Tab navigation if it remains assigned to the expander.
    expander.connect("notify::expanded", lambda widget, _: widget.set_child(
        child if widget.get_expanded() else None))


def clear(parent):
    while child := parent.get_first_child():
        parent.remove(child)


def scroll(widget, height=0):
    scroller = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER)
    scroller.set_min_content_height(height)
    scroller.set_child(widget)
    return scroller


def catalog_heading(title, *controls, back=None):
    heading = box(Gtk.Orientation.VERTICAL, 8)
    label = text("> " + title + "_", "terminal-heading", wrap=True)
    label.set_xalign(.5)
    label.set_justify(Gtk.Justification.CENTER)
    bind_name(label, title)
    if back:
        title_bar = Gtk.CenterBox()
        title_bar.add_css_class("utility-heading")
        back.set_valign(Gtk.Align.CENTER)
        title_bar.set_start_widget(back)
        title_bar.set_center_widget(label)
        heading.append(title_bar)
    else:
        heading.append(label)
    if controls:
        actions = add(row(8), *controls)
        actions.set_halign(Gtk.Align.CENTER)
        heading.append(actions)
    return heading


def bind_name(widget, name):
    widget.update_property([Gtk.AccessibleProperty.LABEL], [name])
    return widget
