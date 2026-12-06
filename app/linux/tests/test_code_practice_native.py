"""Verify the live four-line code viewport with physical input in an isolated GTK window."""
import os

from gi.repository import Gtk, Pango
from test_typing_mixed_native import NativeMixed, out
from test_typing_visuals_x11 import Picture
from visuals import CodePracticeView


class CodePracticeNative(NativeMixed):
    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.environ.get("NABIRASHKA_SMALL") == "1" else (1440, 900)

    def start_card(self, mode):
        if self.mode != "typing":
            yield from self.chord("Alt+2")
        if self.typing_section != "free":
            assert self.typing_catalog_tabs["free"].grab_focus()
            yield from self.chord("Enter")
        if mode in self.typing_rows:
            assert self.typing_rows[mode].grab_focus()
            yield from self.chord("Enter")
        else:
            self.typing_pick.set_selected(self.typing_indexes[mode])
            yield from self.chord("F5")
        for _ in range(10):
            yield
        assert self.state["mode"] == mode and self.workout == "typing"
        assert self.code_heading.get_mapped() and self.code_view.get_mapped()
        assert self.code_splash_toggle.get_mapped()
        assert not self.typing_tape_frame.get_mapped() and not self.typing_paint_toggle.get_mapped()

    def expected(self):
        key, modifier = self.state["key"], self.state["modifier"]
        assert key, self.state
        return modifier + "+" + key if modifier else key

    def type_to_enter(self):
        for _ in range(150):
            key = self.expected()
            if key == "Enter":
                return
            yield from self.chord(key)
        raise AssertionError("The correct physical keys did not reach the end of the line")

    def wait_for_splash(self):
        for _ in range(42):
            if not self.code_view.tick_id:
                return
            yield
        raise AssertionError("The code splash did not settle")

    def assert_accent(self, screenshot):
        self.capture_widget_png(out / screenshot)
        picture = Picture(out / screenshot)
        accent = CodePracticeView.progress_color(self.state["progressFraction"])
        expected = tuple(bytes.fromhex(accent[1:]))
        for canvas in (self.code_view, self.typing_progress):
            ok, rect = canvas.compute_bounds(self.window)
            assert ok and rect.get_height() > 0
            x0, y0 = int(rect.get_x()), int(rect.get_y())
            region = picture.region(x0, y0, x0 + int(rect.get_width()), y0 + int(rect.get_height()))
            assert any(pixel[:3] == expected for pixel in region), (expected, canvas.get_css_classes())
        return accent

    def assert_typed_keyword(self):
        view = self.code_view
        assert self.state["code"]["rows"][0].startswith("def ") and self.state["code"]["column"] == 0
        width, height = view.get_width(), view.get_height()
        pad = min(28, width * .035)
        stride = (height - 2 * pad) / 4
        font = Pango.FontDescription.from_string("DejaVu Sans Mono")
        font.set_absolute_size(min(36, max(17, min(width / 34, stride * .61))) * Pango.SCALE)
        probe = view.create_pango_layout("M")
        probe.set_font_description(font)
        cell = probe.get_pixel_size()[0]
        gutter = cell * max(3, len(str(view.line + 4)) + 1)
        x = int(pad + gutter)
        top = int(pad)
        bottom = top + int(stride)
        muted = tuple(bytes.fromhex(view.PENDING[1:]))
        partial = ()
        for pressed in ("DE", "F"):
            for key in pressed:
                yield from self.chord(key)
            name = "06-partial-keyword.png" if len(pressed) == 2 else "07-accepted-keyword.png"
            accent = tuple(bytes.fromhex(self.assert_accent(name)[1:]))
            self.capture_widget_png(out / ("viewport-" + name), view)
            picture = Picture(out / ("viewport-" + name))
            assert any(pixel[:3] == accent for pixel in picture.region(x + 2, top, x + 2 * cell - 1, bottom))
            right = list(picture.region(x + int(2.35 * cell), top, x + int(2.9 * cell), bottom))
            if len(pressed) == 2:
                partial = tuple(i for i, pixel in enumerate(right) if pixel[:3] == muted)
                assert partial
            else:
                # The caret can share the accent inside this crop. Compare the
                # same glyph pixels from before and after the final keystroke.
                assert any(right[i][:3] == accent for i in partial)

    @staticmethod
    def code_chord(character):
        labels = {"": "Enter", " ": "Space", "\t": "Tab"}
        if character in labels:
            return labels[character]
        plain = "1234567890-=[]\\;,./'`"
        shifted = '!@#$%^&*()_+{}|:<>?"~'
        if character in shifted:
            return "Shift+" + plain[shifted.index(character)]
        if character.isupper():
            return "Shift+" + character
        return character.upper()

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        Gtk.Settings.get_default().set_property("gtk-enable-animations", False)
        assert tuple(CodePracticeView.progress_color(progress) for progress in (0, .5, 1)) == (
            "#ba87e9", "#d485ea", "#f192c7")
        yield from self.start_card("Project")
        view = self.code_view
        assert self.library["typingCodeSplash"] and self.code_splash_toggle.get_active()
        initial = self.state["code"]
        assert len(initial["rows"]) == 4 and len(view.rows) == 4 and initial["column"] == 0
        assert not initial["assisted"]
        yield from self.chord("Enter")
        assert self.state["progressDone"] == 0 and self.state["waitingForInput"]
        assert self.state["code"]["line"] == initial["line"] and not view.tick_id
        yield from self.type_to_enter()
        previous_accent = self.assert_accent("01-code-before-enter.png")
        yield from self.chord("Enter")
        assert view.line == initial["line"] + 1 and view.tick_id and view.outgoing[0] == initial["rows"][0], view.rows
        assert view.rows[:3] == tuple(initial["rows"][1:])
        self.capture_widget_png(out / "02-code-plum-splash.png")
        yield from self.wait_for_splash()
        assert not view.tick_id and view.slide == 0 and not view.outgoing and len(view.rows) == 4

        yield from self.type_to_enter()
        for _ in range(4):
            # Randomly picked Python snippets can have a blank second row.
            if view.accent != previous_accent:
                break
            yield from self.chord("Enter")
            yield from self.wait_for_splash()
            yield from self.type_to_enter()
        assert self.assert_accent("03-code-next-line.png") != previous_accent
        yield from self.chord("Enter")
        yield from self.chord("Esc")
        assert self.paused and not view.outgoing and not view.tick_id
        yield from self.chord("Space")
        assert not self.paused and not view.outgoing
        yield from self.type_to_enter()
        yield from self.chord("Enter")
        assert view.tick_id
        yield from self.chord("F6")
        assert not self.code_splash_toggle.get_active() and not self.library["typingCodeSplash"]
        assert not view.tick_id and not view.outgoing and view.slide == 0
        assert self.window.get_focus() is self.typing_hero
        yield from self.chord("F10")
        assert self.result_kind == "typing"
        yield from self.chord("Esc")
        assert self.typing_section == "free"
        assert "CodeAssist" not in self.true_type_buttons

        yield from self.start_card("project:Поиск и изменение задач")
        yield from self.assert_typed_keyword()
        yield from self.chord("F10")
        yield from self.chord("Esc")

        yield from self.start_card("CodeAssist")
        view = self.code_view
        assert self.state["code"]["assisted"] and not self.state["isExam"]
        assert not self.typing_exam_toggle.get_visible()
        assert not self.code_splash_toggle.get_active()
        crossed = False
        moved_without_closer = False
        moved = False
        captured_pair = False
        for _ in range(400):
            code = self.state["code"]
            if code.get("dedent", 0):
                assert "Начните строку" in self.typing_detail.get_label()
                assert self.expected() != "Backspace"
                yield from self.chord(self.expected())
                updated = self.state["code"]
                assert updated["line"] > code["line"] or updated["column"] > code["column"]
                continue
            key = self.expected()
            if code["column"] in code["closing"]:
                assert "уже вставлен" in self.typing_detail.get_label()
                if not crossed:
                    yield from self.chord("Right")
                    assert self.state["code"]["column"] == code["column"] + 1
                    crossed = True
                else:
                    next_column = code["column"]
                    while next_column in code["closing"]:
                        next_column += 1
                    yield from self.chord(self.code_chord(code["rows"][0][next_column:next_column + 1]))
                    new_code = self.state["code"]
                    moved_without_closer = new_code["line"] > code["line"] or new_code["column"] > next_column
            else:
                yield from self.chord(key)
                updated = self.state["code"]
                moved |= updated["line"] > code["line"]
                if not captured_pair and updated["line"] == code["line"] and set(updated["closing"]) - set(code["closing"]):
                    assert view.pair_tick_id and view.pair_trails
                    assert view.pair_trails[-1][0] == updated["column"] - 1
                    last_trail = view.pair_trails[-1]
                    yield
                    assert view.pair_trails[-1] == last_trail
                    self.capture_widget_png(out / "05-code-autocomplete-arc.png")
                    yield from self.chord("Esc")
                    assert self.paused and not view.pair_tick_id and not view.pair_trails and view.closing
                    yield from self.chord("Space")
                    assert not self.paused and not view.pair_tick_id and view.closing
                    captured_pair = True
            if crossed and moved_without_closer and moved:
                break
        assert crossed and moved_without_closer and moved and self.state["errors"] == 0
        assert captured_pair
        assert not self.code_view.tick_id and not self.code_view.outgoing
        self.capture_widget_png(out / "04-code-assisted.png")
        yield from self.chord("F10")
        yield from self.chord("Esc")
        yield from self.start_card_for_text()
        print("PASS GTK code rows, synchronized progress and syntax, local motion switch with OS motion off, pause, automatic closers and plain text restoration.",
              flush=True)

    def start_card_for_text(self):
        assert self.practice_language_buttons["EN"].grab_focus()
        yield from self.chord("Enter")
        assert self.typing_rows["lesson:reading-en-words"].grab_focus()
        yield from self.chord("Enter")
        assert self.state["code"] is None and self.typing_tape_frame.get_mapped()
        assert not self.code_view.get_mapped() and self.typing_paint_toggle.get_mapped()
        assert not self.code_splash_toggle.get_mapped()


if __name__ == "__main__":
    app = CodePracticeNative()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
