"""Verify shortcut sets through the normal GTK menu with XTest key events."""
from collections import Counter

import gi

gi.require_version("Gtk", "4.0")
from gi.repository import Gtk

from app_update import newer, package_version
from test_shortcut_catalog_native import ShortcutCatalogWindow, button_named
from test_typing_visuals_x11 import Picture, contrast, out


class PresetsWindow(ShortcutCatalogWindow):
    def preset_card(self, start):
        row = start.get_parent()
        if hasattr(self, "build_plan"):
            names = start.get_next_sibling()
            assert names.get_label() == "Названия команд" and names.get_sensitive() == start.get_sensitive()
            pin = names.get_next_sibling()
            assert pin.get_label() == "+" and pin.get_sensitive() == start.get_sensitive()
            assert pin.get_next_sibling() is None
            return row.get_parent()
        return row

    @property
    def current_preset_editor(self):
        return getattr(self, "preset_editor", self)

    def set_series_length(self, current, target):
        self.navigation_menu.popup()
        yield from self.activate_button(self.utility_actions["settings"])
        assert self.mode == "settings"
        picker = self.shortcut_length_picker
        lengths = [int(picker.get_model().get_string(i)) for i in range(picker.get_model().get_n_items())]
        assert lengths == list(range(50, 201, 10))
        assert lengths[picker.get_selected()] == current
        picker.set_selected(lengths.index(target))
        assert self.call("shortcut-presets")["sessionLength"] == target
        yield from self.landmark(f"settings-series-{target}")
        yield from self.activate_button(button_named(self.page, "‹ Назад"))
        assert self.mode == "shortcut-presets"

    def visible_control(self, control):
        ok, bounds = control.compute_bounds(self.window)
        right, bottom = bounds.get_x() + bounds.get_width(), bounds.get_y() + bounds.get_height()
        assert ok and control.get_mapped() and bounds.get_width() > 0 and bounds.get_height() > 0
        assert min(bounds.get_x(), bounds.get_y()) >= -1
        assert right <= self.window.get_width() + 1 and bottom <= self.window.get_height() + 1, (
            control, right, bottom, self.window.get_width(), self.window.get_height())
        return tuple(round(n) for n in (bounds.get_x(), bounds.get_y(), right, bottom))

    def name_recordings(self, editor):
        # Every recorded chord gets an independent action name and category.
        for index, item_id in enumerate(editor.preset_items):
            if not item_id.startswith("recorded/"):
                continue
            member = editor.preset_members.get_first_child()
            for _ in range(index):
                member = member.get_next_sibling()
            rename = member.get_last_child().get_prev_sibling().get_prev_sibling()
            yield from self.activate_button(rename)
            editor.action_name.set_text(f"Записанное действие {index + 1}")
            editor.category_picker.set_selected(1 + index % 3)
            yield

    def recording_and_save(self):
        previous = set(self.preset_cards)
        yield from self.activate_button(button_named(self.page, "+ Новый набор"))
        editor = self.current_preset_editor
        assert not editor.preset_save.get_sensitive()
        yield from self.chord("RCtrl+S")
        assert self.mode == "shortcut-preset-editor" and not editor.preset_items
        title = "Длинное название набора для переключения вкладок и работы с несколькими файлами"
        editor.preset_title.set_text(title)
        yield from self.activate_button(button_named(self.page, "Записать с клавиатуры"))
        yield from self.chord("RCtrl+LShift+LAlt+U")
        assert self.preset_capture and len(editor.preset_items) == 1, editor.capture_note.get_label()
        yield from self.chord("RCtrl+S")
        assert self.preset_capture and len(editor.preset_items) == 2 and self.mode == "shortcut-preset-editor"
        yield from self.chord("RCtrl+S")
        assert self.preset_capture and len(editor.preset_items) == 3
        assert "Укажите название и категорию" in editor.capture_note.get_label()
        yield from self.landmark("05-record-duplicate")
        self.visible_control(editor.capture_note)
        self.visible_control(editor.action_keys)
        yield from self.chord("Esc")
        assert self.mode == "shortcut-preset-editor" and self.preset_capture is None
        assert not editor.preset_save.get_sensitive()
        yield from self.name_recordings(editor)
        yield from self.chord("RCtrl+S")
        assert self.mode == "shortcut-presets"
        new_id, = set(self.preset_cards) - previous
        start, edit = self.preset_cards[new_id]
        assert self.window.get_focus() is start
        card = self.preset_card(start)
        viewport = card.get_ancestor(Gtk.Viewport)
        adjustment = viewport.get_vadjustment()
        positions = []
        # Observe real allocations, including the GTK focus-scroll animation.
        for _ in range(45):
            ok, bounds = card.compute_bounds(viewport)
            bottom = round(bounds.get_y() + bounds.get_height())
            positions.append((round(adjustment.get_value()), bottom))
            if (ok and start.get_height() > 0 and 0 <= bounds.get_y() and
                    bottom <= viewport.get_height() and self.window.get_focus() is start):
                break
            yield
        print("Saved preset viewport", viewport.get_height(), "upper", adjustment.get_upper(),
              "positions", positions, "focused", self.window.get_focus() is start, flush=True)
        yield from self.landmark("06-long-preset")
        print("Saved preset bounds", self.visible_control(card), self.visible_control(start),
              self.visible_control(edit), flush=True)
        assert card.get_width() < self.window.get_width() * .6
        assert self.window.get_focus() is start
        yield from self.chord("Shift+Tab")
        assert self.window.get_focus() is edit
        yield from self.chord("Tab")
        assert self.window.get_focus() is start
        preset, = (p for p in self.call("shortcut-presets")["presets"] if p["id"] == new_id)
        assert preset["title"] == title and [i["keys"] for i in preset["items"]] == [
            "RCtrl+LAlt+LShift+U", "RCtrl+S", "RCtrl+S"], preset
        assert preset["canRecall"] and len({i["id"] for i in preset["items"]}) == 3
        yield from self.activate_button(edit)
        field = self.current_preset_editor.preset_title
        assert field.get_text() == title and field.grab_focus()
        yield from self.chord("Ctrl+A")
        assert field.get_selection_bounds() == (0, len(title))
        yield from self.landmark("07-reopen-preset")
        left, top, _, bottom = self.visible_control(field)
        picture = Picture(out / "07-reopen-preset.png")
        # Sample inside the selected text, avoiding the focus ring and caret.
        center = (top + bottom + picture.height - self.window.get_height()) // 2
        left += (picture.width - self.window.get_width()) // 2
        pixels = Counter(rgb[:3] for rgb in picture.region(left + 25, center - 5, left + 290, center + 6))
        background = pixels.most_common(1)[0][0]
        readable = sum(n for rgb, n in pixels.items() if contrast(rgb, background) >= 4.5)
        print("Selected preset title", background, "pixels with contrast >= 4.5", readable, flush=True)
        assert readable > 70, pixels.most_common(5)
        self.visible_control(self.current_preset_editor.preset_save)
        yield from self.activate_button(button_named(self.page, "Удалить набор"))
        self.confirm()
        assert set(self.preset_cards) == previous
        print("PASS shortcut capture owns Ctrl+S, distinct duplicate commands retained, Esc ends recording, Ctrl+S saves once", flush=True)

    def exercise(self):
        self.focus_window()
        updated_theme = not newer("2.8.0", package_version())
        yield from self.chord("Alt+6")
        assert self.mode == "shortcut-presets" and self.navigation["shortcuts"].has_css_class("active")
        assert len(self.preset_cards) == 8 and all(start.get_sensitive() for start, _ in self.preset_cards.values())
        editing = self.preset_cards["editing"][0]
        assert all(start.get_label() == "Начать" and edit.get_label() == "⚙"
                   for start, edit in self.preset_cards.values())
        assert self.preset_card(editing).has_css_class("shortcut-set-card")
        catalog = self.call("shortcut-presets")
        if hasattr(self, "build_plan"):
            title = next(item["title"] for item in catalog["presets"] if item["id"] == "editing")
            pin = editing.get_parent().get_last_child()
            assert pin.get_tooltip_text() == "Добавить в «Мой план» · " + title
            assert pin.get_focusable() and pin.get_mapped()
            for _ in range(2):
                yield from self.activate_button(pin)
            saved, = self.call("training-plan")["pins"]
            assert (saved["kind"], saved["mode"], saved["title"]) == ("preset", "editing", title)
            assert not self.call("training-plan", action="remove", key=saved["key"])["pins"]
        configurable_length = "sessionLength" in catalog
        if updated_theme:
            assert button_named(self.page, "Экзамен", Gtk.CheckButton) is None
            icons = {name: self.preset_card(start).get_first_child().get_first_child().get_center_widget()
                     for name, (start, _) in self.preset_cards.items()}
            assert len({icon.name for icon in icons.values()}) == len(icons)
            assert icons["browser"].name == "browser-tab" and icons["desktop"].name == "desktop-window"
            icon_colors = {icon.get_style_context().get_color().to_string() for icon in icons.values()}
            assert len(icon_colors) == 1, icon_colors
        yield from self.landmark("01-shortcut-presets")
        if configurable_length:
            assert catalog["sessionLength"] == 100
            yield from self.activate_button(self.preset_cards["editing"][0])
            assert self.state["limit"] == 100
            yield from self.chord("Esc")
            yield from self.chord("Esc")
            yield from self.set_series_length(100, 200)
            yield from self.activate_button(self.preset_cards["editing"][0])
            assert self.state["limit"] == 200
            yield from self.chord("Esc")
            yield from self.chord("Esc")
            yield from self.set_series_length(200, 50)
        yield from self.activate_button(self.preset_cards["editing"][1])
        assert self.current_preset_editor.preset_items == {"edit-copy": 1, "edit-paste": 1, "edit-cut": 1, "edit-undo": 1}
        cut = self.current_preset_editor.preset_members.get_first_child().get_next_sibling()
        paste = cut.get_next_sibling()
        frequency = paste.get_last_child().get_prev_sibling()
        if updated_theme:
            assert frequency.has_css_class("preset-frequency")
            assert frequency.get_alignment() == .5 and frequency.get_width_chars() == 2
            assert frequency.grab_focus()
            yield from self.chord("Up")
            assert frequency.get_value() == 2 and self.current_preset_editor.preset_items["edit-paste"] == 2
            yield from self.chord("Down")
            assert frequency.get_value() == 1
            for label in ("Сохранить набор", "Записать с клавиатуры"):
                ink = button_named(self.page, label).get_style_context().get_color()
                assert ink.red > ink.green, ink.to_string()
        max_frequency = 3 if configurable_length else 5
        if configurable_length:
            assert frequency.get_adjustment().get_upper() == 3
            assert frequency.get_tooltip_text() == "1 · Редко"
            yield from self.chord("Up")
            assert frequency.get_tooltip_text() == "2 · Часто"
            yield from self.chord("Up")
            yield from self.chord("Up")
            assert frequency.get_value() == 3 and frequency.get_tooltip_text() == "3 · Очень часто"
            remove = cut.get_last_child()
            assert remove.get_width() <= 30 and remove.get_height() <= 30
        frequency.set_value(max_frequency)
        yield from self.activate_button(cut.get_last_child())
        assert self.current_preset_editor.preset_items == {"edit-copy": 1, "edit-paste": max_frequency, "edit-undo": 1}
        yield from self.landmark("02-edit-shortcut-preset")
        save = self.visible_control(self.current_preset_editor.preset_save)
        search = self.visible_control(self.current_preset_editor.preset_search)
        assert save[3] < search[1]
        print("Preset controls", self.window.get_width(), self.window.get_height(), save, search, flush=True)
        if configurable_length:
            assert self.current_preset_editor.preset_members.get_first_child().get_last_child().get_width() <= 30
        yield from self.activate_button(self.current_preset_editor.preset_save)
        assert self.mode == "shortcut-presets"
        expected_length = 50 if configurable_length else 60
        yield from self.activate_button(self.preset_cards["editing"][0])
        assert self.state["limit"] == expected_length and not self.state["examMode"]
        seen = Counter()
        for _ in range(self.state["limit"]):
            assert self.state["preset"] == "editing"
            seen[self.state["skill"]["id"]] += 1
            keys = "+".join(key["key"] for key in self.state["guide"]["steps"][self.state["step"]])
            yield from self.chord(keys)
        assert self.result_kind == "shortcuts"
        assert set(seen) == {"edit-copy", "edit-paste", "edit-undo"} and sum(seen.values()) == expected_length, seen
        assert seen["edit-paste"] > max(seen["edit-copy"], seen["edit-undo"]) > 0, seen
        assert abs(seen["edit-copy"] - seen["edit-undo"]) <= 1, seen
        assert button_named(self.page, "К наборам")
        yield from self.chord("Enter")
        assert self.workout == "shortcuts" and self.state["preset"] == "editing"
        assert self.state["limit"] == expected_length
        yield from self.chord("Esc")
        assert self.paused
        yield from self.chord("Esc")
        assert self.mode == "shortcut-presets"
        record = next(entry["record"] for entry in self.call("shortcut-presets")["presets"] if entry["id"] == "editing")
        assert record["accuracy"] == 100 and record["seconds"] >= 0, record
        yield from self.landmark("03-shortcut-record")
        yield from self.activate_button(self.preset_cards["editing"][1])
        assert self.current_preset_editor.preset_items["edit-paste"] == max_frequency and "edit-cut" not in self.current_preset_editor.preset_items
        yield from self.activate_button(button_named(self.page, "Сбросить"))
        self.confirm()
        yield from self.activate_button(self.preset_cards["editing"][1])
        assert self.current_preset_editor.preset_items["edit-paste"] == 1 and "edit-cut" in self.current_preset_editor.preset_items
        yield from self.chord("Esc")
        yield from self.activate_button(button_named(self.page, "+ Новый набор"))
        if configurable_length:
            assert self.current_preset_editor.preset_members.get_first_child() is None
            headings = self.choice_headings()
            assert headings[:3] == ["Редактирование", "VS Code", "Вкладки"], headings
            assert "Терминал" in headings
            yield from self.landmark("04-empty-grouped-editor")
            self.visible_control(self.current_preset_editor.preset_save)
            add = self.current_preset_editor.preset_choices.get_first_child().get_next_sibling().get_last_child()
            assert add.get_label() == "+" and add.get_sensitive()
            self.visible_control(add)
        self.current_preset_editor.preset_title.set_text("Навигация и правки")
        for query, wanted, group in (("Ctrl+Z", "edit-undo", "Редактирование"), ("Ctrl+Alt+B", "code-sidebar", "VS Code")):
            self.current_preset_editor.preset_search.set_text(query)
            for _ in range(12):
                yield
            first = self.current_preset_editor.preset_choices.get_first_child()
            if configurable_length:
                assert self.choice_headings() == [group]
                first = first.get_next_sibling()
            yield from self.activate_button(first.get_last_child())
            assert wanted in self.current_preset_editor.preset_items
        yield from self.activate_button(button_named(self.page, "Записать с клавиатуры"))
        yield from self.chord("RCtrl+F8")
        yield from self.chord("RCtrl+F8")
        yield from self.chord("LAlt+F9")
        yield from self.chord("Esc")
        assert self.mode == "shortcut-preset-editor" and self.preset_capture is None
        draft = {item for item in self.current_preset_editor.preset_items if item.startswith("recorded/")}
        assert len(draft) == 3, self.current_preset_editor.preset_items
        yield from self.activate_button(button_named(self.page, "Записать с клавиатуры"))
        self.current_preset_editor.preset_title.grab_focus()
        yield
        assert self.preset_capture is None and draft <= self.current_preset_editor.preset_items.keys()
        yield from self.activate_button(button_named(self.page, "Создать сочетание"))
        assert self.mode == "editor"
        yield from self.activate_button(button_named(self.page, "← В набор"))
        assert self.current_preset_editor.preset_title.get_text() == "Навигация и правки"
        assert set(self.current_preset_editor.preset_items) == {"edit-undo", "code-sidebar"} | draft
        yield from self.activate_button(button_named(self.page, "Создать сочетание"))
        self.edit_title.set_text("Новое действие")
        self.edit_category.set_selected(1)
        self.edit_keys.set_text("RCtrl+J")
        yield from self.activate_button(button_named(self.page, "Создать и добавить"))
        assert self.mode == "shortcut-preset-editor"
        assert self.current_preset_editor.preset_title.get_text() == "Навигация и правки"
        new_id = next(item for item in self.current_preset_editor.preset_items if item.startswith("own/"))
        yield from self.name_recordings(self.current_preset_editor)
        yield from self.activate_button(self.current_preset_editor.preset_save)
        own = next(key for key in self.preset_cards if key not in (
            "editing", "vscode", "browser", "desktop", "terminal", "taskbar", "navigation", "digits"))
        yield from self.activate_button(self.preset_cards[own][1])
        ids = set(self.current_preset_editor.preset_items)
        assert {"edit-undo", "code-sidebar", new_id} <= ids and len(ids) == 6
        keys = {item["skill"]["keys"] for item in self.library["skills"] if item["skill"]["id"] in ids}
        assert {"RCtrl+F8", "LAlt+F9"} <= keys, keys
        yield from self.activate_button(button_named(self.page, "Удалить набор"))
        self.confirm()
        assert self.mode == "shortcut-presets" and own not in self.preset_cards
        yield from self.recording_and_save()
        yield from self.activate_button(self.preset_cards["taskbar"][0])
        for _ in range(35):
            if self.state["inputMode"] == "exact":
                break
            yield
        assert self.state["preset"] == "taskbar" and self.state["inputMode"] == "exact" and self.shortcut_x11_grab
        keys = "+".join(key["key"] for key in self.state["guide"]["steps"][0])
        yield from self.chord(keys)
        assert self.state["solved"] == 1
        yield from self.chord("Esc")
        assert self.paused and not self.shortcut_x11_grab
        yield from self.chord("Esc")
        assert self.mode == "shortcut-presets"
        assert not self.window.has_css_class("reference-light")
        print("PASS hotkey series, record, weighted drill, keyboard capture, pause return, reset and deletion", flush=True)

    def choice_headings(self):
        headings = []
        child = self.current_preset_editor.preset_choices.get_first_child()
        while child:
            if child.has_css_class("preset-choice-heading"):
                headings.append(child.get_label())
            child = child.get_next_sibling()
        return headings

    def confirm(self):
        dialog = next(window for window in Gtk.Window.list_toplevels()
                      if isinstance(window, Gtk.MessageDialog) and window.is_visible())
        dialog.response(Gtk.ResponseType.OK)
        self.focus_window()


if __name__ == "__main__":
    app = PresetsWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
