"""Exercise the Python scratchpad with a real GTK clipboard and XTest keyboard."""
import os
import subprocess

from test_code_practice_native import CodePracticeNative
from test_preview2_native import QA
from test_typing_mixed_native import out, ptr, x
from test_typing_visuals_x11 import Picture
from gi.repository import GdkX11, Gtk, Pango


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

    def assert_cue(self, label, symbol):
        view = self.code_view
        frame = self.state["code"]
        line, column = frame["rows"][0], frame["cursorColumn"]
        assert frame["cursorLine"] == 0 and line[column:column+1] == symbol
        assert view.cursor_column == column
        width, height = view.get_width(), view.get_height()
        pad = min(28, width * .035)
        stride = (height - 2 * pad) / 4
        font = Pango.FontDescription.from_string("DejaVu Sans Mono")
        font.set_absolute_size(min(36, max(17, min(width / 34, stride * .61))) * Pango.SCALE)
        # Independent raster check. The old rounded-cell formula was already
        # off by more than a character near this operator at 125% scale.
        layout = view.create_pango_layout(line)
        layout.set_font_description(font)
        cell = layout.index_to_pos(0).width / Pango.SCALE
        at = layout.index_to_pos(len(line[:column].encode())).x / Pango.SCALE
        expected = min(pad + 3 * cell + at, width - pad - 4 * cell)
        path = out / ("cue-" + label + ".png")
        self.capture_widget_png(path, view)
        shot = Picture(path)
        accent = tuple(bytes.fromhex(view.accent[1:]))
        top, bottom = round(pad), round(pad + stride)
        def columns(ink):
            return [x for x in range(round(pad + cell * 3), width)
                    if sum(shot.at(x, y)[:3] == ink for y in range(top, bottom)) >= 4]
        caret = columns(accent)
        assert caret and abs(caret[0] - expected) <= 2, (label, caret, expected)
        if symbol == " ":
            assert self.state["key"] == "Space" and "Пробел" in self.typing_detail.get_label()
            assert len(caret) >= cell * .8 and not columns((80, 56, 99))
            assert any(pixel[:3] == (33, 21, 40)
                       for pixel in shot.region(caret[0], top, caret[-1], bottom))
        else:
            fill = columns((80, 56, 99))
            assert fill and abs(fill[0] - expected) <= 3 and abs(fill[-1] - expected - cell) <= 3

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
        example = "len(data) + daily_count + extra_count +  2 * reserve_size"
        dialog.set_code(example)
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
        operator = example.rindex("+")
        for _ in range(len(example)):
            if self.workout != "typing" or self.state["finished"]:
                break
            pos = self.state["code"]["cursorColumn"] - operator
            if 0 <= pos < 4:
                yield from self.settle()
                self.assert_cue(str(pos), "+  2"[pos])
            yield from self.chord(self.expected())
        yield from self.settle()
        assert self.result_kind == "typing"
        yield from self.landmark("python-result")
        yield from QA.chord(self, "Esc")
        yield from self.settle()
        assert dialog.get_mapped() and dialog.code() == example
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
        assert self.python_editor.get_mapped() and self.python_editor.code() == example
        self.python_editor.close()
        print("PASS Python paste, formatting, restore, diagnostics, save, reload, Tab, finish, return and delete")


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = CustomPythonNative()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
