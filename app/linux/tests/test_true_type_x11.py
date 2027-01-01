"""Drive a True Type lesson, correction and return through the ordinary GTK window."""
import os
import sys
import subprocess
import tempfile
from unittest.mock import patch

from test_typing_mixed_native import DEV, NativeMixed, out, ptr, x, xkb_group
from test_typing_visuals_x11 import Picture
from test_preview2_native import QA
from gi.repository import Gtk
from app_update import package_version


class TrueTypeWindow(NativeMixed):
    def __init__(self):
        super().__init__()
        # The catalog geometry below measures the four-column layout.
        self.window_size = (1440, 900)

    def activate_button(self, button):
        assert button.grab_focus()
        yield from self.chord("Enter")

    @staticmethod
    def until(predicate, description):
        for _ in range(160):
            if predicate():
                return
            yield
        raise AssertionError(description)

    def header_layout(self):
        sections = self.typing_catalog_tabs["course"].get_parent()
        language = self.course_languages
        bounds = []
        for control in (sections, language):
            ok, rect = control.compute_bounds(self.typing_prep)
            assert ok
            bounds.append(rect)
        section, lang = bounds
        assert lang.get_y() >= section.get_y() + section.get_height()
        center = lambda r: r.get_x() + r.get_width() / 2
        assert abs(center(section) - center(lang)) < 2
        assert abs(center(lang) - self.typing_prep.get_width() / 2) < 2

    def reading_catalog_layout(self, language):
        tiers = ("words", "sentences", "marks", "longwords")
        cards = [self.typing_rows[f"lesson:reading-{language.lower()}-{tier}"]
                 for tier in tiers]
        grid = cards[0].get_parent().get_parent()
        for card in cards:
            tile = card.get_parent()
            assert tile.get_parent() is grid
            pins = [c for c in tile if c.has_css_class("card-pin")]
            assert len(pins) == 1 and pins[0].get_mapped() and pins[0].get_width() > 0
        assert grid.get_parent() is self.practice_readings
        section = self.practice_readings.get_parent()
        assert section.has_css_class("reading-course-section")
        assert section.get_first_child().get_label() == "Связный текст"
        assert section.get_prev_sibling() is None
        assert len(list(grid)) == len(tiers)
        assert all(card.has_css_class("reading-course-card") for card in cards)
        bounds = [card.compute_bounds(grid)[1] for card in cards]
        assert len({rect.get_y() for rect in bounds}) == 1
        assert max(rect.get_width() for rect in bounds) - min(rect.get_width() for rect in bounds) <= 1
        for card, tier in zip(cards, tiers, strict=True):
            face = card.get_child()
            title = face.get_first_child()
            assert title.has_css_class("catalog-key-title")
            preview = title.get_next_sibling()
            assert preview.has_css_class("reading-preview") and preview.get_label()
            ink = preview.get_style_context().get_color()
            assert tuple(round(part * 255) for part in (ink.red, ink.green, ink.blue)) == (249, 233, 239)
            overlay = card.get_parent()
            chip = self.true_type_buttons[f"lesson:reading-{language.lower()}-{tier}"]
            chip_bounds = chip.compute_bounds(overlay)[1]
            assert abs(chip_bounds.get_x() + chip_bounds.get_width() / 2 - overlay.get_width() / 2) < 2
            # The decorative rail must leave both mouse targets intact.
            y = chip_bounds.get_y() + chip_bounds.get_height() / 2
            for x, expected in ((overlay.get_width() * .12, card), (overlay.get_width() * .5, chip)):
                target = overlay.pick(x, y, Gtk.PickFlags.DEFAULT)
                assert target is expected or target is not None and target.is_ancestor(expected), (x, y, target)

    def collage_frames(self, name):
        from test_exams_native import ExamWindow
        for w, h in ((1140, 710), (720, 600)):
            yield from ExamWindow.resize_window(self, w, h)
            for _ in range(25):
                yield
            yield from self.landmark(f"collage-{name}-{w}")
            if name == "plan":
                assert self.plan_grid.get_max_children_per_line() == (2 if w == 720 else 3)
        yield from ExamWindow.resize_window(self, *self.window_size)
        for _ in range(6):
            yield

    def check_names_only(self):
        assert self.state["namesOnly"] and self.workout == "shortcuts"
        assert self.tiles.get_last_child().get_label() == self.state["skill"]["title"] != ""
        assert self.tiles.get_first_child().has_css_class("recall-category")
        assert self.tiles.get_first_child().get_tooltip_text() == self.state["skill"]["category"]
        assert self.command_instruction.get_label() == f'Названия команд · {self.state["skill"]["category"]}'
        assert self.tiles.get_last_child().has_css_class("recall-title")
        assert not self.state["recallHint"]
        assert not self.state["inputKeys"] and not self.state["guide"]
        assert self.command_strip.get_visible() and not self.guide.get_visible()
        assert not any(toggle.get_visible() for toggle in self.hint_buttons.values())
        assert not self.detail.get_visible() and not self.scene_box.get_visible()

    def recall_commands(self):
        yield from self.chord("Alt+6")
        yield from self.activate_button(self.command_library_tab)
        for skill, title, keys in (("edit-undo", "Отменить последнее изменение", ["LCtrl+Z"]),
                                   ("code-open-folder", "Открыть папку проекта", ["RCtrl+K", "RCtrl+O"])):
            self.set_group(skill)
            for _ in range(8): yield
            if len(keys) == 1:
                yield from self.click_card(self.names_command_button)
            else:
                yield from self.activate_button(self.names_command_button)
            self.check_names_only()
            assert self.tiles.get_last_child().get_label() == title
            if len(keys) == 1:
                yield from self.collage_frames("recall-0")
            for tries in (1, 2, 3):
                yield from self.chord("RCtrl+X")
                assert self.state["solved"] == 0 and self.state["score"]["count"] == tries, self.state
                if tries < 3:
                    self.check_names_only()
                else:
                    assert self.state["recallHint"] == ("Ctrl+Z" if len(keys) == 1 else "Ctrl+K → Ctrl+O")
                    assert self.command_instruction.get_label() == title
                if len(keys) == 1:
                    yield from self.collage_frames(f"recall-{tries}")
            for i, key in enumerate(keys):
                yield from self.chord(key)
                if i + 1 == len(keys):
                    self.check_names_only()
                    if len(keys) == 1:
                        yield from self.collage_frames("recall-correct")
                else:
                    assert self.state["recallHint"] == "Ctrl+K → Ctrl+O"
                assert self.state["solved"] == int(i + 1 == len(keys)), self.state
                if i + 1 < len(keys):
                    assert self.state["step"] == 1
                    yield from self.landmark("names-next-part")
            yield from self.chord("F10")
            assert self.result_kind == "shortcuts"
            yield from self.landmark("names-result-" + skill)
            yield from self.activate_button(self.result_again)
            self.check_names_only()
            assert self.state["solved"] == 0 and self.state["skill"]["id"] == skill
            # Real XKB RU plus the opposite Ctrl side, with the same authored gesture.
            yield from self.os_layout("RU")
            opposite = ["RCtrl+Z"] if len(keys) == 1 else ["LCtrl+K", "LCtrl+O"]
            for i, key in enumerate(opposite):
                yield from self.chord(key)
                assert self.state["solved"] == int(i + 1 == len(opposite)), self.state
            yield from self.os_layout("EN")
            yield from self.chord("F10")
            yield from self.chord("Esc")
            assert self.mode == "shortcuts" and not self.workout
            if len(keys) == 1:
                self.set_group(skill)
                yield from self.activate_button(self.start_button)
                assert not self.state["namesOnly"] and self.command_strip.get_visible()
                assert self.state["guide"] and self.tiles.get_first_child()
                yield from self.collage_frames("ordinary-undo")
                yield from self.chord("F10")
                yield from self.chord("Esc")
        print("PASS GTK names: pointer, keyboard, wrong, both Ctrl sides, EN/RU, two strokes, result, retry", flush=True)

    def strict_ctrl_preset(self):
        saved = self.call("shortcut-save", title="Перейти к первому окну", group="Работа", keys="RCtrl+1")
        own = next(row["skill"]["id"] for row in saved["skills"] if row["editable"]
                   and row["skill"]["keys"] == "RCtrl+1")
        preset = self.call("shortcut-preset-save", title="Рабочие команды",
                           items=[dict(id=own, weight=1, customTitle="1-ое окно",
                                       customCategory="VS Code")])["selectedId"]
        self.navigate("shortcut-presets")
        for names in (True, False):
            start = self.preset_cards[preset][0]
            yield from self.activate_button(start.get_next_sibling() if names else start)
            assert self.state["preset"] == preset and self.state["namesOnly"] == names
            assert self.state["skill"]["title"] == "1-ое окно"
            if names:
                self.check_names_only()
                for attempt in range(3):
                    yield from self.chord("LCtrl+1")
                    assert self.state["solved"] == 0 and self.state["score"]["count"] == attempt + 1
                    assert self.feedback.get_label() == "Неверная сторона клавиши Ctrl."
                    assert self.state["recallHint"] == ("RCtrl+1" if attempt == 2 else "")
                cap = self.tiles.get_first_child()
                assert cap.get_child().get_text() == "Ctrl"
                assert cap.get_child().has_css_class("cap-right") and cap.get_child().has_css_class("modifier-cap")
                yield from self.collage_frames("strict-right-ctrl")
                yield from self.chord("RCtrl+2")
                assert self.state["solved"] == 0 and self.feedback.get_label() == "Попробуйте ещё раз"
                yield from self.chord("RCtrl+LShift+1")
                assert self.state["solved"] == 0
                yield from self.os_layout("RU")
            else:
                cap = self.tiles.get_first_child()
                assert cap.get_child().get_text() == "Ctrl"
                assert cap.get_child().has_css_class("cap-right") and cap.get_child().has_css_class("modifier-cap")
                yield from self.chord("LCtrl+1")
                assert self.state["solved"] == 0
                yield from self.os_layout("EN")
            yield from self.chord("RCtrl+1")
            assert self.state["solved"] == self.state["score"]["correct"] == 1
            yield from self.chord("F10")
            assert self.result_kind == "shortcuts"
            yield from self.chord("Esc")
            if self.mode != "shortcut-presets":
                self.navigate("shortcut-presets")
        # Simulate the device capability, then send native X11 events as keyd would.
        with patch.object(self.physical_keyboard, "merged_modifiers", return_value={"Ctrl", "Shift"}):
            for names in (True, False):
                start = self.preset_cards[preset][0]
                yield from self.activate_button(start.get_next_sibling() if names else start)
                assert self.state["namesOnly"] == names
                yield from self.chord("LCtrl+2")
                assert self.state["solved"] == 0
                yield from self.chord("LCtrl+1")
                assert self.state["solved"] == 1
                if not names:
                    yield from self.collage_frames("merged-ctrl")
                yield from self.chord("F10")
                assert self.result_kind == "shortcuts"
                yield from self.chord("Esc")
                if self.mode != "shortcut-presets":
                    self.navigate("shortcut-presets")
        entry, = next(p["items"] for p in self.call("shortcut-presets")["presets"] if p["id"] == preset)
        assert entry["keys"] == "RCtrl+1" and entry["customTitle"] == "1-ое окно"
        self.call("shortcut-preset-delete", id=preset)
        self.call("shortcut-delete", id=own)
        self.navigate("shortcut-presets")
        print("PASS native saved RCtrl+1: wrong hand, hint, wrong digit, extra modifier, two modes and layouts", flush=True)

    def named_category_previews(self):
        yield from self.chord("Alt+6")
        yield from self.activate_button(self.command_library_tab)
        for skill, category, key in (("code-symbol", "VS Code", "RCtrl+T"),
                                     ("tab-new", "Chrome", "RCtrl+T")):
            self.set_group(skill)
            yield from self.activate_button(self.names_command_button)
            self.check_names_only()
            assert self.state["skill"]["category"] == category
            yield from self.collage_frames("category-" + category.replace(" ", "-"))
            yield from self.chord(key)
            assert self.state["solved"] == 1
            yield from self.chord("F10")
            yield from self.chord("Esc")
            assert self.mode == "shortcuts"

    def native_navigation_modes(self):
        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.navigation_language_buttons["EN"])
        for mode in ("ShortsArrows", "NavigationFlow"):
            yield from self.choose(mode, layout="EN")
            assert self.state.get("logicalNavigation")
            editing = mode == "NavigationFlow"
            editor = self.navigation_editor
            assert editor.get_mapped() == editing
            assert self.typing_tape_frame.get_mapped() != editing
            if editing:
                assert not self.typing_status_area.get_mapped()
                assert not self.typing_detail.get_label() and not self.guide.label.get_label()
                assert editor.frame["stage"] == 1
                assert editor.frame["fragment"] == ""
                if self.library["showKeys"]:
                    assert editor.caps() == ("Ctrl", "L →")
                    yield from self.chord("F4")
                    assert not editor.caps()
                    yield from self.chord("F4")
                    assert editor.caps() == ("Ctrl", "L →")
            yield from self.landmark("navigation-" + mode + "-start")
            missing = {"Left", "Right", "Up", "Down", "Home", "End"}
            captured_arrow = captured_text = False
            seen = set()
            for _ in range(55):
                old = self.state
                command = old["expectedKind"] == "command"
                key = old["expected"] if command else old["key"]
                if editing:
                    frame = old["navigation"]
                    assert frame == editor.frame
                    assert 2 <= len(frame["lines"]) <= 4 and bool(frame["fragment"]) != command
                    assert key != "Backspace"
                    if command:
                        if self.library["showKeys"]:
                            letter, symbol, _ = editor.MOTIONS[key.removeprefix("Shift+")]
                            modifiers = ("Ctrl", "Shift") if key.startswith("Shift+") else ("Ctrl",)
                            assert editor.caps() == (*modifiers, letter + " " + symbol)
                    elif not captured_text and frame["fragment"][0].isupper():
                        if self.library["showKeys"]:
                            assert editor.caps() == ("Shift", frame["fragment"][0])
                        yield from self.landmark("navigation-text-insertion")
                        captured_text = True
                if key in ("Left", "Right", "Up", "Down") and not captured_arrow:
                    yield from self.landmark("navigation-" + mode + "-arrow")
                    captured_arrow = True
                if command:
                    yield from self.chord(key)
                else:
                    yield from self.type_guided_character()
                assert self.state["progressDone"] == old["progressDone"] + 1
                missing.discard(key)
                if editing:
                    following = self.state["navigation"]
                    if command and following["lines"] == frame["lines"]:
                        if key in ("Shift+Left", "Shift+Right"):
                            delta = 1 if key == "Shift+Right" else -1
                            assert following["column"] == frame["column"] + delta
                        else:
                            assert (following["row"], following["column"]) == (frame["targetRow"], frame["targetColumn"])
                        seen.add(key.removeprefix("Shift+"))
                    if not command:
                        lines, r, c = editor.preview(frame)
                        line = lines[r]
                        assert following["lines"][r] == line[:c] + frame["fragment"][0] + line[c:]
                if not missing and (not editing or captured_text and self.state["navigationStats"]["toMotionCount"]):
                    break
            assert not missing and (not editing or captured_text), (mode, missing, captured_text)
            if editing:
                assert seen == set(editor.MOTIONS)
                stats = self.state["navigationStats"]
                assert stats["accuracy"] == 100 and stats["toTextCount"] and stats["toMotionCount"]
            yield from self.chord("F10")
            assert self.result_kind == "typing"
            if editing:
                assert not editor.tick_id
                yield from self.landmark("navigation-flow-result")
            yield from self.chord("Alt+2")
        print("PASS GTK short words, all six movements and inline typing in the navigation editor", flush=True)

    def native_navigation_editor(self):
        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.os_layout("EN")
        yield from self.activate_button(self.navigation_language_buttons["EN"])
        assert self.practice_layout() == "EN" and self.navigation_language_buttons["EN"].get_active()
        for _ in range(7): yield
        from test_exams_native import ExamWindow
        card = self.navigation_text_card
        assert card.has_css_class("typing-course-card")
        viewport = card.get_ancestor(Gtk.Viewport)
        def card_visible():
            container = viewport or self.window
            ok, rect = card.compute_bounds(container)
            return ok and rect.get_y() >= 0 and rect.get_y() + rect.get_height() <= container.get_height()
        assert card.grab_focus()
        yield from self.until(card_visible, "navigation card not scrolled into the visible viewport")
        yield from self.landmark("navigation-course-catalog")
        yield from self.activate_button(self.navigation_settings_button)
        def settings_window():
            windows = Gtk.Window.get_toplevels()
            return next((windows.get_item(i) for i in range(windows.get_n_items())
                         if windows.get_item(i).get_title() == "Навигационный слой" and windows.get_item(i).get_mapped()), None)
        yield from self.until(lambda: settings_window() is not None, "navigation settings not mapped")
        dialog = settings_window()
        for _ in range(7):
            yield
        self.capture_widget_png(out / "navigation-course-settings.png", dialog)
        dialog.close()
        yield from self.activate_button(self.navigation_pin_button)
        self.navigate("plan")
        yield from self.landmark("navigation-course-plan")
        pin = next(i for i, item in enumerate(self.call("training-plan")["pins"]) if item["kind"] == "navigation")
        yield from self.activate_button(self.plan_actions[pin]["start"])
        assert self.selection and self.plan_pin
        assert self.plan_pin["layout"] == "EN"
        assert self.selection.state["navigationTarget"]["sessionLayout"] == "EN"
        yield from self.chord("Esc")
        assert self.selection.state["paused"]
        yield from self.chord("Esc")
        assert self.mode == "plan" and self.selection is None
        self.call("training-plan", action="remove", key=self.call("training-plan")["pins"][pin]["key"])
        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.navigation_text_card)
        view = self.selection
        assert view and view.state["lessonId"] == "navigation-text"
        assert view.editor.get_mapped()
        focus = view.buffer.get_tag_table().lookup("navigation-target")
        assert focus is not None and focus.get_property("background-set")
        assert view.buffer.get_iter_at_offset(view.state["navigationTarget"]["start"]).has_tag(focus)
        yield from self.landmark("navigation-course-cursor")
        yield from ExamWindow.resize_window(self, 720, 600)
        yield from self.landmark("navigation-course-cursor-720")
        self.ui_scale.set_percent(125)
        yield from self.landmark("navigation-course-cursor-720-125")
        self.ui_scale.set_percent(100)
        yield from ExamWindow.resize_window(self, *self.window_size)
        # Reach the first selection task by any native arrow path. State is
        # only observed; text and cursor are not injected.
        for _ in range(160):
            if view.state["solved"] == 8: break
            target = view.state["navigationTarget"]
            before = view.state["solved"]
            file = view.state["files"][0]
            key = "Right" if file["caret"] < target["start"] else "Left"
            yield from self.chord(key)
            assert "Движений:" in view.practice_status.get_label()
            assert view.state["solved"] == before or view.state["solved"] == before + 1
        assert view.state["solved"] == 8
        target = view.state["navigationTarget"]
        assert target["kind"] == "selection"
        yield from self.chord("LShift+Right")
        file = view.state["files"][0]
        assert abs(file["anchor"] - file["caret"]) == 1
        # The existing Live editor paints the engine selection via a GTK
        # text tag, deliberately not via the desktop primary clipboard.
        buffer = view.editor.get_buffer()
        selection_tag = buffer.get_tag_table().lookup("exercise-selection")
        assert selection_tag is not None
        a, b = sorted((file["anchor"], file["caret"]))
        assert buffer.get_iter_at_mark(buffer.get_insert()).get_offset() == file["caret"]
        assert all(buffer.get_iter_at_offset(i).has_tag(selection_tag) == (a <= i < b)
                   for i in range(len(file["text"])))
        assert not buffer.get_has_selection(), "exercise selection must stay out of PRIMARY"
        yield from self.landmark("navigation-course-selection")
        yield from self.chord("LShift+Right")
        assert view.state["solved"] == 9
        yield from self.chord("Esc")
        assert view.state["paused"]
        yield from self.landmark("navigation-course-pause")
        yield from self.chord("Enter")
        assert not view.state["paused"]

        # Complete every remaining goal with real keyboard input, including
        # edits in the actual GTK editor and the unguided final block.
        exam_pause_checked = False
        while not view.state["finished"]:
            state = view.state
            goal = state["navigationTarget"]
            before = state["solved"]
            a, b = goal["start"], goal["end"]
            file = state["files"][0]
            if goal["exam"]:
                assert not state["hint"], state
                assert "Экзамен без подсказок" in view.practice_status.get_label()
                if not exam_pause_checked:
                    yield from self.chord("Esc")
                    assert view.state["paused"]
                    def captions(widget):
                        if isinstance(widget, Gtk.Label):
                            yield widget.get_label()
                        child = widget.get_first_child()
                        while child:
                            yield from captions(child)
                            child = child.get_next_sibling()
                    pause_texts = " ".join(captions(view.panel))
                    assert "Экзамен без подсказок" in pause_texts
                    assert not any(token in pause_texts for token in ("F1", "F7", "Архив"))
                    yield from self.landmark("navigation-course-exam-pause")
                    yield from self.chord("Enter")
                    assert not view.state["paused"]
                    assert "Экзамен без подсказок" in view.practice_status.get_label()
                    exam_pause_checked = True
            if goal["kind"] == "cursor":
                for _ in range(len(file["text"]) + 1):
                    if view.state["solved"] != before:
                        break
                    at = view.state["files"][0]["caret"]
                    yield from self.chord("Right" if at < a else "Left")
                assert view.state["solved"] == before + 1
                continue
            for _ in range(len(file["text"]) + 1):
                at = view.state["files"][0]["caret"]
                if at == a:
                    break
                yield from self.chord("Right" if at < a else "Left")
            assert view.state["files"][0]["caret"] == a
            for _ in range(b - a):
                yield from self.chord("LShift+Right")
            if goal["kind"] == "selection":
                assert view.state["solved"] == before + 1
                continue
            assert view.state["solved"] == before
            replacement = goal["replacementText"] or ""
            if replacement:
                for char in replacement:
                    yield from self.chord(char.upper())
            else:
                yield from self.chord("Backspace")
            expected = file["text"][:a] + replacement + file["text"][b:]
            assert view.state["files"][0]["text"] == expected
            actual = buffer.get_text(buffer.get_start_iter(), buffer.get_end_iter(), True)
            assert actual == expected
            if before == 13:
                yield from self.landmark("navigation-course-edit")
            yield from self.chord("Enter")
            assert view.state["solved"] == before + 1
        assert view.state["solved"] == 20 and exam_pause_checked
        assert view.state["report"]["navigation"]["edits"] == 5
        assert view.state["report"]["navigation"]["editAccuracy"] == 100
        yield from self.landmark("navigation-course-result")
        yield from self.chord("Esc")
        assert self.mode == "typing" and self.selection is None
        print("PASS native navigation course: 20 goals, caret, painted GTK selection, edit and exam", flush=True)

    def rename_command(self):
        name = "Отменить последнее изменение в текущем документе и вернуться к исходному тексту"
        yield from self.chord("Alt+6")
        yield from self.activate_button(self.command_library_tab)
        self.set_group("edit-undo")
        for _ in range(6): yield
        if os.getenv("QA_SET_TITLE"):
            yield from self.activate_button(self.command_edit)
            assert self.edit_id == "edit-undo" and not self.edit_keys.get_sensitive()
            self.edit_title.set_text(name)
            yield from self.activate_button(self.save_action_title)
            assert self.edit_title.get_text() == name and self.reset_action_title.get_mapped()
            yield from self.landmark("names-editor")
            return
        yield from self.activate_button(self.names_command_button)
        self.check_names_only()
        assert self.tiles.get_last_child().get_label() == name
        yield from self.collage_frames("recall-long")
        yield from self.chord("RCtrl+Z")
        assert self.state["solved"] == 1
        yield from self.chord("F10")
        yield from self.chord("Esc")
        self.set_group("edit-undo")
        yield from self.activate_button(self.command_edit)
        yield from self.activate_button(self.reset_action_title)
        assert self.edit_title.get_text() == "Отменить последнее изменение"
        print("PASS GTK title after relaunch, unchanged shortcut, reset", flush=True)

    def exercise(self):
        self.focus_window()
        if os.getenv("QA_TITLE_PROFILE"):
            yield from self.os_layout("EN")
            yield from self.rename_command()
            return
        yield from self.os_layout("EN")
        yield from self.recall_commands()
        yield from self.strict_ctrl_preset()
        yield from self.named_category_previews()
        yield from self.os_layout("RU")
        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["RU"])
        for _ in range(8): yield
        self.header_layout()
        modes = set(self.typing_rows) - set(self.typing_exams) - {"CodeAssist", "ShortsArrows", "NavigationFlow"}
        assert modes == set(self.true_type_buttons)
        yield from self.landmark("263-course")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.practice_language_buttons["RU"])
        mode = "lesson:reading-ru-words"
        if hasattr(self, "build_plan"):
            for _ in range(2):
                yield from self.activate_button(self.pin_buttons[mode])
            pin, = self.call("training-plan")["pins"]
            assert pin["mode"] == mode and not pin["trueType"] and pin["layout"] == "RU"
            yield from self.landmark("plan-catalog")
            yield from self.collage_frames("catalog")
            yield from self.activate_button(self.practice_language_buttons["EN"])
            yield from self.collage_frames("catalog-en")
            yield from self.activate_button(self.pin_buttons["Project"])
            yield from self.chord("Alt+6")
            start, _ = self.preset_cards["vscode"]
            yield from self.activate_button(start.get_parent().get_last_child())
            assert len(self.call("training-plan")["pins"]) == 3
            assert self.navigation_menu.grab_focus()
            yield from self.chord("Space")
            # The popover owns a separate surface, outside the window event counter.
            assert self.navigation_menu.get_popover().get_mapped()
            assert self.navigation["plan"].grab_focus()
            yield from QA.chord(self, "Enter")
            assert self.mode == "plan"
            yield from self.landmark("plan-three")
            yield from self.collage_frames("plan")
            assert len(self.plan_actions) == 3
            yield from self.activate_button(self.plan_actions[2]["names"])
            assert self.workout == "shortcuts" and self.state["preset"] == "vscode"
            self.check_names_only()
            yield from self.landmark("collage-names")
            yield from self.click_card(self.finish_button)
            yield from self.until(lambda: self.result_kind == "shortcuts", "shortcut result")
            back = self.result_again.get_prev_sibling()
            assert back.get_label() == "К плану"
            yield from self.click_card(back)
            yield from self.until(lambda: self.mode == "plan" and not self.workout, "Names did not return to plan")
            yield from self.activate_button(self.plan_actions[0]["down"])
            assert self.call("training-plan")["pins"][1]["key"] == pin["key"]
            yield from self.activate_button(self.plan_actions[1]["true"])
            assert self.workout == "typing" and self.state["mode"] == mode and self.state["trueType"]
            yield from self.click_card(self.finish_button)
            yield from self.until(lambda: self.mode == "plan" and not self.workout, "Finish did not return to plan")
            for count in (3, 2, 1):
                assert len(self.plan_actions) == count
                yield from self.activate_button(self.plan_actions[0]["remove"])
            assert not self.call("training-plan")["pins"]
            yield from self.activate_button(self.page.get_first_child().get_next_sibling().get_first_child())
            yield from self.activate_button(self.practice_language_buttons["RU"])
            print("PASS GTK plan: pin twice, launch True Type, return and remove", flush=True)
        yield from self.activate_button(self.true_type_buttons[mode])
        assert self.workout == "typing" and self.state["trueType"] and not self.state["isExam"]
        assert not self.typing_pause_menu.get_visible()
        yield from self.landmark("263-true-idle")
        for _ in range(3):
            yield from self.chord(self.state["key"])
        wrong = "Q" if self.state["key"] != "Q" else "W"
        yield from self.chord(wrong)
        assert self.state["trueTypeInput"] != self.state["trueTypeTarget"]
        assert self.typing_text.typed_tail == self.state["trueTypeInput"]
        assert not self.paused and not self.state["errorPause"]
        yield from self.chord(self.state["key"])
        yield from self.landmark("263-true-miss")
        image_path = out / "263-red-glyph.png"
        self.capture_widget_png(image_path, self.typing_text)
        image = Picture(image_path)
        error_pixels = (rgb for rgb in image.region(0, 0, image.width // 3, image.height)
                        if rgb[0] > 120 and rgb[0] - rgb[1] > 80 and rgb[0] - rgb[2] > 65)
        assert sum(1 for _ in error_pixels) >= 15, "missing red input glyph before the cursor"
        for _ in range(9):
            yield from self.chord(self.state["key"])
        tail = self.state["trueTypeInput"]
        assert len(tail) == 11 and self.state["trueTypeBlocked"]
        assert self.typing_text.blocked and "Backspace" in self.typing_detail.get_label()
        yield from self.chord(wrong)
        assert self.state["trueTypeInput"] == tail
        for _ in range(11):
            yield from self.chord("Backspace")
        assert not self.state["trueTypeInput"] and not self.state["trueTypeBlocked"]
        for _ in range(3):
            yield from self.chord(self.state["key"])
        yield from self.landmark("263-true-corrected")

        yield from self.chord("Esc")
        assert self.paused
        yield from self.collage_frames("pause")
        assert self.window.get_focus() is self.practice_resume
        yield from self.chord("Enter")
        assert not self.paused and self.workout == "typing"
        yield from self.chord("Esc")
        assert self.paused and self.window.get_focus() is self.practice_resume
        for key, expected in (("Right", self.practice_restart), ("Down", self.practice_finish)):
            yield from self.chord(key)
            assert self.window.get_focus() is expected
            yield from self.collage_frames("pause-" + key)
        yield from self.chord("Enter")
        assert self.mode == "typing" and not self.workout and not self.result_kind
        assert self.typing_section == "free"
        yield from self.until(lambda: self.window.get_focus() is self.true_type_buttons[mode],
                              "paused Finish did not restore the initiating True Type button")
        yield from self.chord("Enter")
        yield from self.chord(self.state["key"])
        yield from self.chord("F10")
        assert self.result_kind == "typing"
        yield from self.collage_frames("result")
        from test_exams_native import ExamWindow
        yield from ExamWindow.resize_window(self, 720, 600)
        yield from self.activate_button(self.result_again)
        assert self.workout == "typing" and self.state["trueType"] and self.state["progressDone"] == 0
        yield from self.click_card(self.finish_button)
        assert self.mode == "typing" and not self.workout and not self.result_kind
        yield from self.until(lambda: self.window.get_focus() is self.true_type_buttons[mode],
                              "native Finish did not restore the initiating True Type button")
        yield from self.until(lambda: self.page.has_css_class("narrow-cards"), "narrow catalog not restored")
        yield from self.landmark("collage-return-720")
        yield from ExamWindow.resize_window(self, *self.window_size)
        # All six long-form cards launch both input styles. Each F10
        # summary's primary action restores the selected card or its chip.
        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        arcade_catalog = tuple(map(int, package_version().partition("-")[0].split("."))) >= (2, 7, 1)
        for lang in ("RU", "EN"):
            yield from self.os_layout(lang)
            yield from self.activate_button(self.practice_language_buttons[lang])
            if arcade_catalog:
                for _ in range(4):
                    yield
                self.reading_catalog_layout(lang)
            for tier in ("words", "sentences", "marks"):
                lesson = "lesson:reading-" + lang.lower() + "-" + tier
                for editable in (False, True):
                    cards = self.true_type_buttons if editable else self.typing_rows
                    if arcade_catalog and tier == "sentences":
                        assert cards[lesson].grab_focus()
                        if lang == "EN" and editable:
                            title = self.typing_rows[lesson].get_child().get_first_child()
                            shot = out / "arcade-reading-keycaps.png"
                            self.capture_widget_png(shot, title)
                            painted = Picture(shot)
                            counts = {(255, 180, 203): 0, (255, 208, 152): 0}
                            for pixel in painted.region(0, 0, painted.width, painted.height):
                                if pixel[:3] in counts:
                                    counts[pixel[:3]] += 1
                            assert min(counts.values()) > 100, counts
                        yield from self.click_card(cards[lesson])
                    else:
                        yield from self.activate_button(cards[lesson])
                    assert self.state["progressTotal"] >= 600 and self.state["trueType"] == editable
                    assert self.state["source"] and self.state["wantedLayout"] == lang
                    if lang == "RU" and tier == "sentences" and editable:
                        if not self.guide.board.get_mapped():
                            yield from self.chord("F4")
                        yield from self.landmark("263-reading-lesson")
                    yield from self.chord("F10")
                    assert self.result_kind == "typing" and self.window.get_focus() is self.result_default
                    yield from self.chord("Enter")
                    cards = self.true_type_buttons if editable else self.typing_rows
                    assert self.typing_section == "free"
                    yield from self.until(lambda: self.window.get_focus() is cards[lesson],
                                          "lesson result did not restore the initiating card")
                if tier == "sentences":
                    yield from self.landmark("263-reading-shelf-" + lang.lower())

        # A third XKB group has no RU / EN mapping. Backspace still edits
        # the pending text without recording an unsupported character.
        yield from self.chord("Alt+2")
        yield from self.activate_button(self.typing_catalog_tabs["free"])
        yield from self.activate_button(self.true_type_buttons["Bilingual"])
        yield from self.type_guided_character()
        yield from self.chord("1")
        assert self.state["trueTypeInput"] == "1"
        assert x.XkbLockGroup(ptr, DEV, 2)
        x.XSync(ptr, False)
        assert xkb_group() == 2
        yield from self.chord("Backspace")
        assert self.bilingual_input_layout is None and self.state["trueTypeInput"] == ""
        yield from self.os_layout("EN")
        yield from self.click_card(self.finish_button)

        # Enter a saved text through the editor, then return to the same set.
        catalog = self.call("typing-save-set", title="Новый текст", content="one small boat")
        selected = catalog["typing"]["sets"][-1]["id"]
        self.navigate("editor", editor_section="text")
        index = next(i for i, item in enumerate(self.text_sets) if item and item["id"] == selected)
        self.text_choice.set_selected(index)
        yield from self.activate_button(self.start_text_button)
        assert self.workout == "typing" and self.state["mode"] == selected
        yield from self.click_card(self.finish_button)
        yield from self.until(lambda: self.mode == "editor" and "set:" + self.set_id == selected,
                              "native Finish did not return to the initiating editor text set")
        yield from self.until(lambda: self.window.get_focus() is self.start_text_button,
                              "editor Finish did not restore the initiating start button")
        yield from self.activate_button(self.start_text_true_type_button)
        assert self.workout == "typing" and self.state["mode"] == selected and self.state["trueType"]
        yield from self.click_card(self.finish_button)
        yield from self.until(lambda: self.mode == "editor" and self.window.get_focus() is self.start_text_true_type_button,
                              "editor Finish did not restore the initiating True Type button")
        print("PASS centered two-row controls, True Type cards, real red glyph, bounded input, editing, retry and finish origins",
              flush=True)

        yield from self.native_navigation_modes()
        yield from self.native_navigation_editor()
        from navigation_switch_native import exercise_navigation_switch
        yield from exercise_navigation_switch(self)



if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru,gr", "-option", ""], check=True)
    if not os.getenv("QA_TITLE_PROFILE"):
        with tempfile.TemporaryDirectory() as profile:
            for write in ("1", ""):
                env = dict(os.environ, QA_TITLE_PROFILE="1", QA_SET_TITLE=write, XDG_DATA_HOME=profile,
                           NABIRASHKA_DEV_PROFILE=profile)
                subprocess.run([sys.executable, __file__], env=env, check=True)
    app = TrueTypeWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
