"""Exercise the Python scratchpad with a real GTK clipboard and XTest keyboard."""
import os
import subprocess

from test_code_practice_native import CodePracticeNative
from test_preview2_native import QA
from test_typing_mixed_native import out, ptr, x
from gi.repository import GdkX11, Gtk


class CustomPythonNative(CodePracticeNative):
    def focus_editor(self):
        dialog = self.python_editor
        assert dialog.get_mapped()
        x.XSetInputFocus(ptr, GdkX11.X11Surface.get_xid(dialog.get_surface()), 1, 0)
        x.XFlush(ptr)
        dialog.editor.grab_focus()

    def settle(self):
        for _ in range(12):
            yield

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        self.ui_scale.set_percent(int(os.environ.get("SELECTION_SCALE", "100")))
        Gtk.Settings.get_default().set_property("gtk-enable-animations", False)
        if self.mode != "typing":
            yield from self.chord("Alt+2")
        if self.typing_section != "free":
            assert self.typing_catalog_tabs["free"].grab_focus()
            yield from self.chord("Enter")
        assert self.custom_python_card.grab_focus()
        yield from self.landmark("python-card")
        yield from self.chord("Enter")
        yield from self.settle()
        dialog = self.python_editor
        self.focus_editor()
        assert not dialog.start.get_sensitive()
        source = "def total(items):\nvalues = [s.strip() for s in items]\nreturn len(values)"
        dialog.editor.get_clipboard().set(source)
        yield from QA.chord(self, "Ctrl+V")
        yield from self.settle()
        assert dialog.original == source and not dialog.issues, dialog.status.get_label()
        assert dialog.start.get_sensitive() and dialog.code().endswith("\n    return len(values)")
        self.capture_widget_png(out / "python-paste.png", dialog)
        dialog.undo_format.emit("clicked")
        assert dialog.code() == source and not dialog.start.get_sensitive()
        dialog.format_button.emit("clicked")
        clean = dialog.code()
        dialog.name.set_text("Список заказов")
        yield from QA.chord(self, "Ctrl+S")
        assert dialog.loaded == clean and dialog.selected
        dialog.set_code(clean.replace("items]", "items)").replace("len(values)", "len(values]"))
        yield from QA.chord(self, "Ctrl+Enter")
        assert not self.workout and not dialog.start.get_sensitive()
        assert len(dialog.issues) >= 2 and dialog.buffer.get_has_selection(), dialog.issues
        dialog.next_issue.emit("clicked")
        assert dialog.index == 1
        yield from self.settle()
        self.capture_widget_png(out / "python-errors.png", dialog)
        dialog.library.set_selected(0)
        assert dialog.confirmation
        dialog.confirm.emit("clicked")
        assert not dialog.code()
        dialog.library.set_selected(1)
        assert dialog.code() == clean and not dialog.issues
        dialog.set_code("len(data)")
        yield from self.settle()
        yield from QA.chord(self, "Ctrl+Enter")
        yield from self.settle()
        self.focus_window()
        assert self.workout == "typing" and self.state["mode"] == "CodeCustom"
        assert self.code_view.get_mapped() and not dialog.get_mapped()
        yield from self.chord("L")
        yield from self.chord("E")
        assert self.state["code"]["suggestions"][0]["name"] == "len"
        yield from self.landmark("python-trainer")
        yield from self.chord("Tab")
        assert self.state["code"]["column"] == 3
        for _ in range(10):
            if self.workout != "typing" or self.state["finished"]:
                break
            yield from self.chord(self.expected())
        yield from self.settle()
        yield from self.landmark("python-result")
        yield from QA.chord(self, "Esc")
        yield from self.settle()
        assert dialog.get_mapped() and dialog.code() == "len(data)"
        self.focus_editor()
        dialog.delete.emit("clicked")
        assert dialog.confirmation
        dialog.confirm.emit("clicked")
        assert not dialog.entries
        yield from QA.chord(self, "Esc")
        yield from self.settle()
        assert not dialog.get_visible()
        self.focus_window()
        assert self.custom_python_card.grab_focus()
        yield from self.chord("Enter")
        yield from self.settle()
        assert self.python_editor.get_mapped() and self.python_editor.code() == "len(data)"
        self.python_editor.close()
        print("PASS Python paste, formatting, restore, diagnostics, save, reload, Tab, finish, return and delete")


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = CustomPythonNative()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
