"""Exercise the mission catalog with real key transitions on a disposable X11 desktop."""
import os
import re
import subprocess

from catalog_expectations import CODE_CARDS, assignment_count
from test_selection_live_x11 import EditorWindow, QA
from test_field_assignments import RU_KEYS, file_page_keys, guided
from test_field_terminal import FieldTerminalTests, SHIFTED_KEYS
from test_preview2_native import xt, x, ptr
from gi.repository import Gio
from practice_widgets import inside_widget


class FieldWindow(EditorWindow):
    full = os.getenv("FIELD_FULL", "")
    compact = os.getenv("FIELD_SMALL") == "1"
    production = os.getenv("FIELD_PRODUCTION") == "1"

    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if self.compact else (1672, 941)

    @staticmethod
    def desktop_theme(dark):
        # Never change even a single GSettings key in a developer's real session.
        if os.environ.get("GSETTINGS_BACKEND") != "memory":
            return
        source = Gio.SettingsSchemaSource.get_default()
        if not source:
            return

        def apply(name, prefs):
            schema = source.lookup(name, True)
            if schema:
                settings = Gio.Settings.new_full(schema, None, None)
                for key, value in prefs.items():
                    if schema.has_key(key):
                        settings[key] = value

        apply("org.gnome.desktop.interface", {
            "color-scheme": "prefer-dark" if dark else "default",
            "gtk-theme": "Yaru-sage-dark" if dark else "Yaru",
        })
        apply("org.gnome.shell.extensions.dash-to-dock", {
            "dock-position": "BOTTOM" if dark else "LEFT",
            "extend-height": not dark, "dash-max-icon-size": 48,
        })

    def do_activate(self):
        self.desktop_theme(os.getenv("FIELD_SAGE") == "1")
        if self.production:
            super().do_activate()
        else:
            QA.do_activate(self)

    def call(self, operation, **payload):
        if not self.production and operation == "selection-start":
            payload["seed"] = 13
        return super().call(operation, **payload)

    def sequence(self, *strokes):
        for label in strokes:
            if label.startswith("Query:"):
                layout = "EN"
                try:
                    for char in label[6:].lower():
                        locale = "RU" if char in RU_KEYS else "EN"
                        if locale != layout and char != " ":
                            yield from self.os_layout(locale)
                            layout = locale
                        key = ("Space" if char == " " else "LShift+" + SHIFTED_KEYS[char]
                               if char in SHIFTED_KEYS else RU_KEYS.get(char, char.upper()))
                        yield from self.chord(key)
                finally:
                    if layout != "EN":
                        yield from self.os_layout("EN")
            elif label.startswith("LAlt+TabTab"):
                yield from self.physical("LAlt", True)
                try:
                    for _ in range(label.count("Tab")):
                        yield from self.chord("Tab")
                finally:
                    yield from self.physical("LAlt", False)
            else:
                yield from self.chord(label)

    def file_page(self, number):
        state = self.selection.state
        yield from self.sequence(*file_page_keys(state, number))
        assert self.selection.state["active"] == number - 1, self.selection.state["task"]

    def enter_without_submit(self, view, text):
        # Queue real key transitions in small groups to include fast typing
        # and avoid tying a long PowerShell command to the X11 refresh rate.
        for start in range(0, len(text), 12):
            segment = text[start:start+12]
            for char in segment:
                key = "Space" if char == " " else SHIFTED_KEYS.get(char, char.upper())
                chord = ("LShift+" if char.isupper() or char in SHIFTED_KEYS else "") + key
                keys = self.chord_codes(chord)
                for code in keys:
                    xt.XTestFakeKeyEvent(ptr, code, 1, 0)
                for code in reversed(keys):
                    xt.XTestFakeKeyEvent(ptr, code, 0, 0)
            x.XFlush(ptr)
            yield from self.until(lambda: len(view.state["input"]) >= start + len(segment))
            assert view.state["input"] == text[:start+len(segment)], (view.state["input"], text)

    def text_line(self, view, text):
        # Also used unbound by the archive and practice fixtures on EditorWindow.
        yield from FieldWindow.enter_without_submit(self, view, text)
        yield from self.chord("Enter")
        assert not view.state["failed"], (text, view.state["feedback"])

    @staticmethod
    def planned_commands(number, windows):
        # The optional full UI sweep uses the protocol test's solver on a
        # separate fixture with the same seed. No state is injected into GTK.
        case = FieldTerminalTests()
        commands = []
        try:
            case.setUp()
            submit = case.command
            def record(line):
                commands.append(line)
                return submit(line)
            case.command = record
            case.begin(number, windows)
            case.routes()[number-1]()
            assert case.current["finished"]
        finally:
            case.doCleanups()
        return commands

    def terminal(self, view, scale, name):
        windows = view.state["windows"]
        number = int(name[-2:])
        if number == 1:
            # Read the actual intake list so the route also works with a
            # random production deal. A test box has the same item count.
            read = "Get-Content" if windows else "cat"
            yield from self.text_line(view, f"{read} intake.tsv")
            rows = [match.groups() for row in view.state["history"]
                    if (match := re.fullmatch(r"([A-Z]-\d+)\s+(\d+)\s+(\w+)\s+(\w+)", row))]
            chosen, = [name for name, count, owner, status in rows
                       if (count, owner, status) == ("25", "DESK", "RECEIVED")]
            assert any(row[1:] == ("25", "STORE", "TEST") for row in rows)
            assert view.state["solved"] == 0
            yield from self.proof(name+"-source", scale)
            yield from self.chord("LShift+PageUp")
            assert view.state["historyOffset"] > 0
            yield from self.chord("LShift+PageDown")
            assert view.state["historyOffset"] == 0
            if windows:
                lines = [
                    "New-Item -ItemType Directory -Path review",
                    "Get-Content intake.tsv | Select-String -SimpleMatch 'RECEIVED' | Set-Content review/intake.txt",
                    f"Copy-Item inventory/{chosen}.txt review/first.txt",
                    "Copy-Item desk/format.txt review/format.txt",
                    "Get-Content review/intake.txt | Set-Content review/bounds.txt",
                    "Get-Content review/format.txt | Add-Content review/bounds.txt",
                ]
            else:
                lines = [
                    "mkdir review",
                    "grep -F RECEIVED intake.tsv > review/intake.txt",
                    f"cp inventory/{chosen}.txt review/first.txt",
                    "cp desk/format.txt review/format.txt",
                    "cat review/intake.txt review/format.txt > review/bounds.txt",
                ]
        else:
            assert not self.production
            lines = self.planned_commands(number, windows)
        for index, line in enumerate(lines):
            yield from self.text_line(view, line)
            if view.state["following"]:
                yield from self.until(lambda: any(line.startswith("23:04 READY") for line in view.state["history"]))
                yield from self.chord("LCtrl+C")
                assert not view.state["following"] and view.state["solved"] == 3
            if number > 1 and index == 0:
                yield from self.proof(name+"-source", scale)
        assert view.state["finished"] and view.state["saved"], (name, view.state["history"])

    def walkthrough(self, view, name, scale):
        witnessed = set()
        for _ in range(125):
            state = view.state
            if state["finished"]:
                assert state["saved"], state["saveError"]
                assert state["solved"] == state["total"]
                return
            active = state["active"]
            category = state["tabs"][active]["kind"]
            window = next(w for w in state["scene"]["windows"] if w["active"])
            page = window.get("fieldPage") or {}
            if page.get("canAccept") and "draft" not in witnessed:
                witnessed.add("draft")
                yield from self.proof(name+"-draft", scale)
            if page.get("mail") and "Ctrl+Enter" in state["hint"] and "send" not in witnessed:
                witnessed.add("send")
                yield from self.proof(name+"-send", scale)
            if state["detail"] and "detail" not in witnessed:
                witnessed.add("detail")
                yield from self.proof(name+"-detail", scale)
            if state["field"] == "address" and "address" not in witnessed:
                witnessed.add("address")
                yield from self.proof(name+"-address", scale)
            if state["notebook"] and state["solved"] and "notebook" not in witnessed:
                witnessed.add("notebook")
                yield from self.proof(name+"-notebook", scale)
            if active and state["cursor"] >= 1 and not state["field"] and category not in witnessed:
                witnessed.add(category)
                yield from self.proof(name + "-source-" + category, scale)
            if state["field"] in ("rename", "folder", "confirm") and state["field"] not in witnessed:
                witnessed.add(state["field"])
                yield from self.proof(name + "-" + state["field"], scale)
            seq = guided(state)
            yield from self.sequence(*seq)
            assert self.selection is view and not view.state["paused"], (state["task"], seq, self.mode)
            assert not view.state["failed"], (seq, view.state["task"], view.state["feedback"])
        raise AssertionError((name, view.state["task"], view.state["hint"]))

    def exercise(self):
        self.focus_window()
        for desktop, scale in (("ubuntu", 100), ("windows", 125)):
            if os.environ.get("FIELD_DESKTOP", desktop) != desktop:
                continue
            self.ui_scale.set_percent(scale)
            yield from self.os_layout("EN")
            yield from QA.chord(self, "LAlt+1")
            yield from self.until(lambda: self.mode == "home")
            yield from self.activate(self.live_os_choices[desktop])
            yield from self.until(lambda: self.lab_desktop_profile() == desktop)
            yield from self.proof("00-home", scale)
            assert len(self.home_cards) == 6 and all(item.is_sensitive() for item in self.home_cards.values())
            default = {desktop: 2 if desktop == "ubuntu" else 6, "chrome": 1 if scale == 100 else 4,
                       "code": 7, "workday": 7, "circle": 1, "terminal": 1}
            for module, sample in default.items():
                if self.full and self.full != module:
                    continue
                yield from self.tab_to_card(self.home_cards[module])
                yield from self.until(lambda: self.mode == "selection-catalog")
                yield from self.choose_one_assignment()
                assert self.selection_module == module
                if module == "terminal" and "field-terminal-01" not in self.selection_training_cards:
                    if desktop == "ubuntu":
                        # A newly mapped page can still be waiting for its first
                        # allocation. Observe the frame and actual X11 deliveries.
                        search = self.catalog_search
                        yield from self.until(lambda: search.entry.get_mapped() and search.entry.get_width() > 0)
                        yield from self.chord("LCtrl+F")
                        assert inside_widget(self.window.get_focus(), search.entry), self.last_event
                        for key in "GREP":
                            yield from self.chord(key)
                        assert search.entry.get_text().casefold() == "grep", (self.last_event, search.entry.get_text())
                        matches = [k for k, c in self.selection_training_cards.items() if c.get_mapped()]
                        assert matches == ["field-basics-07", "field-basics-10"], matches
                        yield from self.proof("terminal-filter", scale)
                    yield from self.activate(self.terminal_course_choices["practice"])
                    yield from self.until(lambda: "field-terminal-01" in self.selection_training_cards)
                    if desktop == "ubuntu":
                        assert self.catalog_search.first is None and "ничего" in self.catalog_search.summary.get_text()
                        yield from self.chord("Esc")
                        assert not search.entry.get_text()
                        assert all(c.get_mapped() for c in self.selection_training_cards.values())
                        assert self.live_practice_seconds == 0
                cards = self.selection_training_cards
                available = [k for k, c in cards.items() if c.is_sensitive()]
                if module == "code":
                    assert available == CODE_CARDS, available
                else:
                    assert len(available) == assignment_count(module), (module, available)
                yield from self.proof(module+"-catalog", scale)
                indices = range(2 if module == "code" else 1, assignment_count(module) + 1) if self.full else [sample]
                for number in indices:
                    name = f"field-{module}-{number:02}"
                    print("Walking", desktop, name, flush=True)
                    yield from self.tab_to_card(self.selection_training_cards[name])
                    yield from self.until(lambda: self.mode == "selection-live")
                    view = self.selection
                    assert view.state["lessonId"] == name and view.state["windows"] == (desktop == "windows")
                    assert not self.reference_title_handle.get_visible()
                    yield from self.until(lambda: view.canvas.get_mapped() and view.canvas.get_width() > 0
                                          and view.canvas.get_height() > 0)
                    ok, rect = view.canvas.compute_bounds(self.window)
                    assert ok and rect.get_height() > 0 and rect.get_width() > 0
                    tolerance = self.ui_scale.factor
                    assert rect.get_y()+rect.get_height() <= self.window.get_height()+tolerance
                    assert rect.get_x()+rect.get_width() <= self.window.get_width()+tolerance
                    yield from self.proof(name+"-start", scale)
                    if module == "terminal":
                        yield from self.terminal(view, scale, name)
                    else:
                        if module == "chrome" and number == 1:
                            yield from self.sequence("LCtrl+2", "LCtrl+F", "S")
                            assert view.state["field"] == "find"
                            yield from self.proof("chrome-find", scale)
                            yield from self.chord("Esc")
                            assert not view.state["paused"] and not view.state["field"]
                            yield from self.sequence("Esc", "Tab", "Enter")
                            assert not view.state["paused"] and view.state["active"] == 0
                        yield from self.walkthrough(view, name, scale)
                    yield from self.proof(name+"-finish", scale)
                    yield from self.check_completed_walkthrough(view, view.demo_button)
                    # The taller preview must not leave a blank strip under the result.
                    canvas = view.canvas
                    ok, bar = canvas.hud.compute_bounds(canvas)
                    assert ok and abs(canvas.get_height() - bar.get_y() - bar.get_height()) <= 2, (
                        name, scale, canvas.get_height(), bar.get_y(), bar.get_height())
                    before = view.state["session"]
                    yield from self.chord("Enter")
                    assert view.state["session"] != before and not view.state["solved"]
                    yield from self.sequence("Esc", "Left")
                    yield from QA.chord(self, "Enter")
                    yield from self.until(lambda: self.mode == "selection-catalog")
                    assert self.mode == "selection-catalog" and self.selection_module == module
                    section = next(c for c in self.selection_catalog["classes"] if c["id"] == module)
                    assert next(m for m in section["assignments"] if m["id"] == name)["best"]
                yield from QA.chord(self, "Esc")
                yield from self.until(lambda: self.mode == "home")
            yield from QA.chord(self, "LAlt+2")
        print("PASS Live assignments, desktop profile, keyboard delivery, score, restart and return", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = FieldWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
