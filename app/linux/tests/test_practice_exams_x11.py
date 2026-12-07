"""Check actual GTK controls, physical answers, and failure/restart in non-Live exams."""

import time

from test_preview2_native import QA
from test_typing_mixed_native import NativeMixed, out
from gi.repository import Gtk


class ExamWindow(NativeMixed):
    def activate(self, control):
        assert control.get_mapped() and control.grab_focus()
        yield from self.chord("Space")

    def miss_step(self, key, hints_used):
        for errors in range(1, 4):
            yield from self.chord(key)
            assert self.state["examStepErrors"] == errors, self.state
            assert self.state["examHintsUsed"] == hints_used + (errors == 3), self.state
            if self.workout == "typing":
                assert self.state["errorPause"] is None

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        yield from self.chord("Alt+6")
        assert self.mode == "shortcut-presets"
        self.navigate("shortcuts")
        self.set_group("edit-copy")
        assert self.skill_id == "edit-copy"
        yield from self.activate(self.shortcut_exam_toggle)
        yield from self.activate(self.start_button)
        assert self.workout == "shortcuts" and self.state["examMode"]
        if hasattr(self, "practice_restart"):
            yield from self.miss_step("Q", 0)
            assert self.state["examHintsUsed"] == 1
            yield from self.chord("Esc")
            assert self.practice_restart.grab_focus()
            yield from QA.chord(self, "Space")
            assert self.workout == "shortcuts" and not self.paused and self.state["examMode"]
            assert self.state["examHintsUsed"] == self.state["solved"] == 0
        for hints_used in range(3):
            assert self.tiles.get_first_child().get_label() == "Нажмите по памяти"
            assert self.state["guide"] is None
            yield from self.miss_step("Q", hints_used)
            if hints_used < 2:
                prompt = self.tiles.get_first_child()
                label = prompt.get_child() if isinstance(prompt, Gtk.Overlay) else prompt
                assert label.get_label() != "Нажмите по памяти"
                chord = "+".join(key["key"] for key in self.state["guide"]["steps"][0])
                yield from self.chord(chord)
                assert self.state["solved"] == hints_used + 1
        assert self.result_kind == "shortcuts" and self.state["examFailed"]
        assert self.result_default.get_label() == "Начать сначала"
        yield from self.landmark("shortcut-exam-failed")
        yield from self.activate(self.result_default)
        assert self.workout == "shortcuts" and self.state["examHintsUsed"] == self.state["solved"] == 0

        yield from self.chord("Esc")
        assert self.practice_finish.get_mapped() and self.practice_finish.grab_focus()
        yield from QA.chord(self, "Enter")
        assert self.result_kind == "shortcuts"
        yield from self.chord("Alt+2")
        yield from self.activate(self.typing_catalog_tabs["exams"])
        yield from self.activate(self.typing_catalog_tabs["EN"])
        yield from self.activate(self.typing_rows["exam:en-letters"])
        assert self.workout == "typing" and self.state["examTimed"]
        assert self.typing_tag.get_label() == "Экзамен  /  Буквы · EN"
        assert self.state["key"] == "" and not self.guide.board.get_mapped()
        budget = self.state["examRemainingSeconds"]
        errors_allowed = self.state["errorLimit"]
        yield from self.chord("1")
        assert self.state["errors"] == 1 and self.state["examErrorsRemaining"] == errors_allowed - 1
        assert self.state["waitingForInput"] and self.state["examRemainingSeconds"] == budget
        char = self.state["after"][0]
        yield from self.chord("Space" if char == " " else char.upper())
        assert self.state["progressDone"] == 1 and not self.state["waitingForInput"]
        deadline = time.monotonic() + 2.5
        while self.state["examRemainingSeconds"] == budget:
            assert time.monotonic() < deadline, self.state
            yield
        assert self.typing_timer.get_label() == self.clock_text(self.state["examRemainingSeconds"])
        yield from self.landmark("typing-exam-countdown")
        for miss in range(2, errors_allowed + 2):
            yield from self.chord("1")
            assert self.state["examHintsUsed"] == 0 and not self.state["examHint"]
            if miss <= errors_allowed:
                assert self.workout == "typing" and self.state["examErrorsRemaining"] == errors_allowed - miss
        assert self.result_kind == "typing" and self.state["examFailed"]
        assert self.state["examFailureReason"] == "errors"
        assert self.result_default.get_label() == "Начать сначала"
        yield from self.landmark("typing-exam-failed")
        yield from self.activate(self.result_default)
        assert self.workout == "typing" and self.state["examHintsUsed"] == self.state["progressDone"] == 0
        print("PASS GTK: shortcut hint limits and timed typing exams with no hints, bounded errors and clean retry.", flush=True)


if __name__ == "__main__":
    app = ExamWindow()
    app.run([])
    raise SystemExit(bool(app.smoke_failure))
