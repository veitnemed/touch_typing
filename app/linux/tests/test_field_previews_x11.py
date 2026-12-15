"""Replay and interrupt lesson demonstrations with real X11 keyboard events."""
import os
from catalog_expectations import BOTH_PROFILES_COUNT, PUBLIC_COUNT, assignment_count
import subprocess
import time

from test_field_live_x11 import FieldWindow
from test_preview2_native import QA
from selection_live import MissionMark, display_shortcut
from gi.repository import Gtk
import cairo


class PreviewWindow(FieldWindow):
    @staticmethod
    def wait_seconds(seconds):
        deadline = time.monotonic() + seconds
        while time.monotonic() < deadline:
            yield

    def frame(self, view, index):
        yield from self.until(lambda: view.demo_active and view.demo.index >= index)
        yield from self.wait_seconds(.26)
        demo = view.demo
        assert demo.state["session"] != view.state["session"]
        assert demo.state["lessonId"] == view.state["lessonId"]
        assert not view.state["solved"] and not view.state["errors"]
        assert not demo.state.get("failed") and not demo.state.get("finished")
        assert demo.panel.get_mapped()
        self.inside(demo.action)
        self.inside(demo.skip_button)
        assert demo.action.get_label()
        if index:
            self.inside(demo.keys)
            assert demo.keys.get_label()

    def watch(self, name, scale, watch_all):
        view = self.selection
        start = view.state.copy()
        assert not view.demo_active
        yield from self.chord("F7")
        yield from self.frame(view, 0)
        if name == "field-code-02":
            assert len(view.demo.steps) > 10  # Final cell must not be clipped off the demo.
        yield from self.frame(view, 1)
        yield from self.proof(name+"-example", scale)
        if watch_all:
            deadline = time.monotonic()+22
            while view.demo_active:
                assert time.monotonic() < deadline, name
                assert not view.state["solved"] and view.state["waitingForInput"]
                yield
            assert not view.demo.panel.get_visible()
            yield from self.proof(name+"-ready", scale)
        else:
            yield from self.chord("F7")
        assert not view.demo_active and view.demo.timer == 0
        assert view.state["session"] == start["session"]
        assert view.state["seconds"] == 0 and view.state["waitingForInput"]
        assert view.state.get("files") == start.get("files")
        assert view.state.get("active") == start.get("active")
        assert view.state.get("clipboard") == start.get("clipboard")

        yield from self.chord("F7")
        yield from self.frame(view, 0)
        if name == "diagnostics":
            yield from self.chord("F8")
            assert view.state["solved"] == 1 and not view.demo_active
            yield from self.chord("F7")
            yield from self.frame_after_progress(view, ",")
        elif name == "night-express":
            yield from self.chord("LCtrl+Enter")
            assert view.state["solved"] == 1 and not view.demo_active
            yield from self.chord("F7")
            yield from self.frame_after_progress(view, "Alt + 2")
        elif name.startswith("field-chrome"):
            yield from self.chord("F7")
            yield from self.physical("LCtrl", True)
            try:
                yield from self.chord("F7")
                yield from self.frame(view, 0)
            finally:
                yield from self.physical("LCtrl", False)
            yield from self.chord("F7")
            assert not view.demo_active
            yield from self.chord("F7")

        yield from self.chord("Esc")
        assert view.state["paused"] and not view.demo_active and not view.demo.timer
        assert not view.demo.panel.get_visible()
        yield from self.chord("Enter")
        assert not view.state["paused"] and not view.demo_active
        yield from self.proof(name+"-yours", scale)
        yield from self.chord("Esc")
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "selection-catalog")

    def frame_after_progress(self, view, keys):
        yield from self.until(lambda: view.demo_active and len(view.demo.steps) >= 2)
        assert view.demo.steps[1]["keys"] == keys, view.demo.steps[1]["keys"]
        assert view.demo.steps[0]["state"]["solved"] == view.state["solved"] == 1

    def check_lesson_art(self, known):
        cards = [c for m in self.selection_catalog["classes"]
                 for c in m["assignments"] + m.get("terminalLessons", [])]
        cards.extend(self.selection_catalog["selection"]["lessons"])
        # Compare actual pixels, so a change of path syntax or a repeated
        # direction of travel cannot masquerade as a new icon.
        for item in cards:
            surface = cairo.ImageSurface(cairo.FORMAT_A8, 24, 24)
            mark = MissionMark(item["icon"])
            mark.draw_mark(mark, cairo.Context(surface), 24, 24)
            surface.flush()
            pixels = bytes(surface.get_data())
            assert sum(v > 64 for v in pixels) > 20, item["id"]
            assert known.setdefault(pixels, item["id"]) == item["id"], (known[pixels], item["id"])

    def assert_lesson_grid(self, module, scale):
        # A long description used to turn every card in the section into
        # a full-width banner, including at a width of more than 1600 px.
        width = self.window.get_width()
        groups = {}
        catalog = self.selection_catalog
        entries = [item for section in catalog["classes"]
                   for item in section["assignments"] + section.get("terminalLessons", [])]
        entries.extend(catalog["selection"]["lessons"])
        by_id = {item["id"]: item for item in entries}
        for ident, card in self.selection_training_cards.items():
            if card.is_sensitive():
                description = card.get_tooltip_text() or ""
                item = by_id[ident]
                assert item["title"] in description, (ident, description)
                shortcuts = display_shortcut(item.get("shortcuts"))
                assert shortcuts and shortcuts in description, (ident, description)
                # The whole card opens the lesson. Repeating an action label
                # or a shortcut strip on every tile hides the actual objective.
                pending = [card.get_child()]
                while pending:
                    widget = pending.pop()
                    if isinstance(widget, Gtk.Label):
                        label = widget.get_text()
                        assert not label.startswith(("Начать урок", "Начать задание")), (ident, label)
                        assert shortcuts != label, (ident, label)
                    child = widget.get_first_child()
                    while child is not None:
                        pending.append(child)
                        child = child.get_next_sibling()
            # Unavailable legacy entries live inside a collapsed expander.
            if not card.is_sensitive():
                continue
            group = "missions" if ident.startswith("field-") or ident == "night-express" else "editor"
            found, rect = card.compute_bounds(self.window)
            coords = rect.get_x(), rect.get_y(), rect.get_width(), rect.get_height()
            assert found and min(coords[2:]) > 0, (ident, coords)
            assert -.5 <= coords[0] and coords[0] + coords[2] <= width + .5, (ident, coords, width)
            groups.setdefault(group, []).append(coords)
        assert len(groups["missions"]) == assignment_count(module)
        if module == "code":
            assert len(groups["editor"]) == 6
        for group, cards in groups.items():
            top = min(y for _, y, _, _ in cards)
            first = sorted(c for c in cards if abs(c[1] - top) < 1)
            minimum = 3 if width >= 1600 and scale == 100 else 2 if width * 100 >= 1240 * scale else 1
            assert len(first) >= minimum, (module, group, width, scale, len(first), first)
            assert len(first) <= 3
            # Reserve enough width for the actual key labels, never overlap
            # cards in the same row, and keep their top/bottom edges aligned.
            for left, right in zip(first, first[1:]):
                assert left[0] + left[2] < right[0], (left, right)
                assert abs(left[2] - right[2]) < 3 and abs(left[3] - right[3]) < 3, (left, right)
            print("Grid", module, group, scale, width, len(first), flush=True)

    def exercise(self):
        self.focus_window()
        known_icons = {}
        for desktop, scale in (("ubuntu", 100), ("windows", 125)):
            if os.environ.get("FIELD_DESKTOP", desktop) != desktop:
                continue
            scale = int(os.getenv("FIELD_SCALE", scale))
            self.desktop_theme(scale == 125)
            self.ui_scale.set_percent(scale)
            yield from self.os_layout("EN")
            yield from QA.chord(self, "LAlt+1")
            yield from self.until(lambda: self.mode == "home")
            yield from self.activate(self.live_os_choices[desktop])
            yield from self.until(lambda: self.lab_desktop_profile() == desktop)
            yield from self.proof("Live", scale)
            for module, lessons in (
                (desktop, (f"field-{desktop}-02",)), ("chrome", ("field-chrome-01",)),
                ("code", ("field-code-02", "night-express", "selection-tabs", "diagnostics", "run-cells")),
                ("workday", ("field-workday-01",)), ("circle", ("field-circle-03",)),
                ("terminal", ("field-basics-01",))):
                yield from self.tab_to_card(self.home_cards[module])
                yield from self.until(lambda: self.mode == "selection-catalog")
                yield from self.choose_one_assignment()
                yield from self.proof(module+"-cards", scale)
                self.assert_lesson_grid(module, scale)
                if module == desktop:
                    self.check_lesson_art(known_icons)
                if module == "terminal":
                    yield from self.activate(self.terminal_course_choices["practice"])
                    yield from self.until(lambda: "field-terminal-01" in self.selection_training_cards)
                    yield from self.proof("terminal-practice", scale)
                    self.assert_lesson_grid(module, scale)
                    yield from self.activate(self.terminal_course_choices["basics"])
                    yield from self.until(lambda: "field-basics-01" in self.selection_training_cards)
                for name in lessons:
                    print("Preview", desktop, scale, name, flush=True)
                    yield from self.tab_to_card(self.selection_training_cards[name])
                    yield from self.until(lambda: self.mode == "selection-live")
                    yield from self.watch(name, scale, name == ("field-code-02" if desktop == "ubuntu" else "field-basics-01"))
                yield from QA.chord(self, "Esc")
                yield from self.until(lambda: self.mode == "home")
            yield from QA.chord(self, "LAlt+2")
        assert len(known_icons) == (PUBLIC_COUNT if os.environ.get("FIELD_DESKTOP") else BOTH_PROFILES_COUNT), len(known_icons)
        print("PASS Live demonstration, replay, shortcuts, no credit, manual handoff and pause.")


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = PreviewWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
