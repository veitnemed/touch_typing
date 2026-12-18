"""Type basic Python annotations and attribute names with real X11 keys."""
import subprocess

from test_code_practice_native import CodePracticeNative
from test_preview2_native import codes, out


class NativePythonAttributes(CodePracticeNative):
    def exercise(self):
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        self.focus_window()
        yield from self.os_layout("RU")
        yield from self.chord("Alt+2")
        assert self.mode == "typing"
        self.typing_catalog_tabs["free"].grab_focus()
        yield from self.chord("Enter")
        picker = self.python_level_pickers["Project"]
        assert picker.get_mapped()
        assert picker.get_model().get_string(picker.get_selected()) == "Базовый"
        # RU is available in the catalog; this particular code exercise is EN.
        yield from self.os_layout("EN")
        yield from self.start_card("Project")
        assert self.state["level"] == 0 and not self.state["bilingual"]
        assert self.state["cycles"] == 1 and self.state["timeLimit"] == 0
        assert "fs: int" in self.state["after"] and "cfg.fs" in self.state["after"]
        total = self.state["progressTotal"]
        witnessed = set()
        for _ in range(total):
            if self.result_kind == "typing":
                break
            before = self.state["progressDone"]
            glyph = self.state["after"][0]
            current = self.state["code"]["rows"][0]
            column = self.state["code"]["column"]
            annotation = glyph == ":" and current[max(0, column - 2):].startswith("fs: int")
            attribute = glyph == "." and current[max(0, column - 3):].startswith("cfg.fs")
            if annotation:
                assert (self.state["key"], self.state["modifier"], self.state["wantedLayout"]) == (";", "LShift", "EN")
                yield from self.chord("LShift+;")
                assert self.last_event == {"code": codes[";"], "keysym": "colon", "text": ":", "group": 0}
                witnessed.add(glyph)
            elif attribute:
                assert (self.state["key"], self.state["modifier"], self.state["wantedLayout"]) == (".", "", "EN")
                yield from self.chord(".")
                assert self.last_event == {"code": codes["."], "keysym": "period", "text": ".", "group": 0}
                witnessed.add(glyph)
            else:
                yield from self.chord("Enter" if glyph == "\n" else self.code_chord(glyph))
            assert self.state["progressDone"] == before + 1 and self.state["errors"] == 0
            if (annotation or attribute) and not self.result_kind:
                self.capture_widget_png(out / ("python-annotation.png" if annotation else "python-attribute.png"))
        assert witnessed == {".", ":"}
        assert self.result_kind == "typing" and self.state["progressDone"] == total
        self.capture_widget_png(out / "python-attributes-result.png")
        print(f"PASS basic Python, RU→EN, Shift+semicolon (annotation) and period (attribute), {total} native inputs, no errors.",
              flush=True)


if __name__ == "__main__":
    app = NativePythonAttributes()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
