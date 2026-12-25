"""Exercise the command catalog, its editor and both practice surfaces in GTK."""
import os

import gi
gi.require_version("Gtk", "4.0")
from gi.repository import Gtk

from app_update import newer, package_version
from test_journey_native import JourneyWindow
from test_typing_cycles_native import out


def button_named(root, title, control_type=Gtk.Button):
    if isinstance(root, control_type) and root.get_label() == title:
        return root
    child = root.get_first_child()
    while child:
        found = button_named(child, title, control_type)
        if found:
            return found
        child = child.get_next_sibling()
    return None


class ShortcutCatalogWindow(JourneyWindow):
    def exercise(self):
        self.focus_window()
        repeats = int(os.environ.get("TT_CATALOG_REPEATS", "10"))
        updated_theme = not newer("2.8.0", package_version())
        for index in range(repeats):
            yield from self.chord("Alt+6")
            yield from self.activate_button(self.command_library_tab)
            assert self.mode == "shortcuts" and self.navigation["shortcuts"].has_css_class("active")
            assert self.preparation.get_mapped() and not self.hero.get_mapped()
            if updated_theme:
                assert button_named(self.preparation, "Экзамен", Gtk.CheckButton) is None
                ink = self.start_button.get_style_context().get_color()
                assert ink.red > ink.green, ink.to_string()
            self.group_picker.set_selected(0)
            self.command_search.set_text("Win + 3")
            for _ in range(22): yield
            assert [entry["skill"]["id"] for entry in self.entries] == ["dock-3"], self.entries
            self.command_search.set_text("no such command")
            for _ in range(22): yield
            assert self.command_empty.get_mapped() and not self.start_button.get_sensitive()
            self.command_search.set_text("")
            self.set_group("edit-copy")
            if index == 0:
                yield from self.landmark("hotkey-catalog-compact")
            yield from self.activate_button(self.start_button)
            assert self.state["waitingForInput"] and self.workout == "shortcuts"
            assert not self.state["examMode"]
            assert self.page.has_css_class("hotkey-theme")
            if not self.guide.board.get_mapped():
                yield from self.chord("F4")
            assert self.guide.board.get_mapped() and self.guide.board.has_css_class("monochrome")
            assert self.guide.board.cells["RCtrl"][0].has_css_class("target")
            yield from self.chord("RCtrl+J")
            assert self.state.get("highlightMistakeKey") == "J", self.state
            assert self.guide.board.cells["J"][0].has_css_class("miss")
            if index == 0:
                self.capture_widget_png(out / "wrong-physical-key.png")
            self.hint_buttons["mistakes"].set_active(False)
            assert not self.guide.board.cells["J"][0].has_css_class("miss")
            self.hint_buttons["mistakes"].set_active(True)
            yield from self.chord("LCtrl+C")
            assert self.state["solved"] == 0 and self.state["score"]["count"] == 2
            assert self.guide.board.cells["LCtrl"][0].has_css_class("miss")
            yield from self.chord("RCtrl+C")
            assert self.state["solved"] == 1 and self.state["verifiedScene"]["clipboard"]
            yield from self.chord("Esc")
            assert self.paused and self.practice_pause_layer.get_mapped()
            yield from self.chord("Esc")
            assert not self.workout and self.mode == "shortcuts"

            yield from self.activate_button(button_named(self.preparation, "+ Добавить команду"))
            assert self.mode == "editor" and self.edit_keys.get_sensitive()
            self.edit_title.set_text("Личная команда " + str(index))
            self.edit_category.set_selected(1)
            self.edit_keys.set_text("Ctrl+Shift+Y")
            yield from self.activate_button(button_named(self.editor_actions, "Сохранить сочетание"))
            own_id = self.edit_id
            assert own_id.startswith("own/")
            yield from self.activate_button(button_named(self.page, "← К командам"))
            assert self.skill_id == own_id
            yield from self.activate_button(self.command_edit)
            yield from self.activate_button(button_named(self.editor_actions, "Удалить"))
            dialog = next(w for w in Gtk.Window.list_toplevels() if isinstance(w, Gtk.MessageDialog) and w.is_visible())
            dialog.response(Gtk.ResponseType.OK)
            assert all(i["skill"]["id"] != own_id for i in self.library["skills"])
            self.focus_window()
            for _ in range(6): yield
            yield from self.activate_button(button_named(self.page, "← К командам"))
            assert self.mode == "shortcuts" and self.preparation.get_mapped()

            tabs = self.command_library_tab.get_parent()
            assert [tab.get_label() for tab in tabs] == ["Наборы", "Команды"]
            yield from self.chord("Alt+2")
            yield from self.activate_button(self.typing_catalog_tabs["free"])
            assert self.RETIRED_TYPING_MODES.isdisjoint(self.typing_rows)
            assert self.typing_prep.has_css_class("practice-theme")
            yield from self.activate_button(self.practice_language_buttons["EN"])
            mode = "lesson:reading-en-words"
            yield from self.activate_button(self.typing_rows[mode])
            assert self.workout == "typing" and self.state["mode"] == mode
            yield from self.chord("F10")
            yield from self.chord("Esc")
            assert self.mode == "typing" and self.navigation["typing"].has_css_class("active")
            print(f"PASS catalog, search, physical copy, pause, create/delete and separate typing {index+1}/{repeats}", flush=True)
        yield from self.chord("Alt+6")
        yield from self.activate_button(self.command_library_tab)
        self.group_picker.set_selected(0)
        for _ in range(8): yield
        self.capture_widget_png(out / "hotkey-library.png")
        assert not self.window.has_css_class("reference-light")


if __name__ == "__main__":
    app = ShortcutCatalogWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
