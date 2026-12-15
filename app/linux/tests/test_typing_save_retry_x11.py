"""Verify retry and explicit discard on the GTK typing screen with real input."""
import os
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET

from test_typing_mixed_native import NativeMixed


class SaveRetryWindow(NativeMixed):
    def exercise(self):
        profile = Path(os.environ["XDG_DATA_HOME"]) / "TouchTypingStudio"
        profile.mkdir(parents=True, exist_ok=True)
        progress = profile / "progress.xml"
        obstruction = profile / "progress.xml.writing"
        accuracy = profile / "typing-key-accuracy.v1.json"

        def result_count():
            return sum(item.findtext("Activity") == "TypingPractice" and item.findtext("Task") == "WordsEN"
                       for item in ET.parse(progress).findall("./Results/TypingResult")) if progress.exists() else 0

        self.focus_window()
        yield from self.choose("WordsEN", layout="EN")
        accuracy.write_text('{"version":2,"keys":[]}', encoding="utf-8")
        yield from self.chord(self.state["after"][0].upper())
        assert self.state["progressDone"] == 1
        attempt = self.state["id"]
        counts = result_count()
        # A recoverable XML error must keep the attempt open. A separate
        # accuracy warning must not prevent successful retry of the result.
        obstruction.mkdir()
        try:
            yield from self.chord("F10")
            panel, _, retry, _ = self.typing_save_panel
            assert panel.get_mapped() and self.window.get_focus() is retry
            assert self.paused and self.state["id"] == attempt and self.state["progressDone"] == 1
            assert result_count() == counts and not self.result_kind
        finally:
            obstruction.rmdir()
        yield from self.chord("Space")
        assert self.result_kind == "typing" and self.typing_save_panel is None
        assert result_count() == counts + 1
        assert "точность клавиш" in self.banner.get_label()
        accuracy.unlink()

        yield from self.choose("WordsEN", layout="EN")
        yield from self.chord(self.state["after"][0].upper())
        obstruction.mkdir()
        try:
            self.finish_button.grab_focus()
            yield from self.chord("Enter")
            _, _, retry, discard = self.typing_save_panel
            assert self.window.get_focus() is retry
            yield from self.chord("Tab")
            assert self.window.get_focus() is discard
            yield from self.chord("Space")
            assert self.mode == "typing" and not self.workout and not self.result_kind
        finally:
            obstruction.rmdir()
        assert result_count() == counts + 1
        print("PASS GTK retains a failed save, retries the same attempt, and explicitly discards without saving", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = SaveRetryWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
