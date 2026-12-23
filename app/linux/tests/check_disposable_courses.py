"""Open two sample cards via a regular packaged GTK client and a temporary engine.

Run only inside a disposable Xvfb display. The two examples never enter the
release, its installed profile or the official count of lessons.
"""
import argparse
import os
from pathlib import Path
import subprocess
import tempfile

from disposable_engine import build_copy


def extend(folder):
    from measure_editor_extension import append_trainer
    from measure_typing_extension import append_mode
    append_trainer(folder)
    append_mode(folder)


def check_records(program):
    import measure_editor_extension as editor
    import measure_typing_extension as typing
    for operation, case in ((editor.trial, editor.SkillEvidence()), (typing.trial, typing.ModeRecords())):
        try:
            operation(case, program)
        finally:
            case.doCleanups()


def run_window():
    from catalog_expectations import CODE_CARDS
    from measure_editor_extension import ABILITY, EXTRA as EDITOR
    from measure_typing_extension import EXTRA as MODE
    from test_catalog_review_x11 import ReviewRoute, QA
    from test_editor_workshop import navigate_mark, marked_document
    from test_practice_catalog_x11 import PracticeCatalogWindow

    class SampleCards(ReviewRoute):
        def exercise(self):
            self.focus_window()
            yield from self.os_layout("EN")
            assert self.mode == "dashboard" and self.smoke is None
            yield from self.tab_to_card(self.dashboard_cards["home"])
            yield from self.until(lambda: self.mode == "home" and self.home_cards["code"].get_mapped())
            yield from self.tab_to_card(self.home_cards["code"])
            yield from self.until(lambda: self.mode == "selection-catalog")
            assert self.lab_desktop_profile() == "ubuntu"
            cards = [k for k, c in self.selection_training_cards.items() if c.is_sensitive()]
            assert cards == CODE_CARDS + [EDITOR], cards
            yield from self.search_for(ABILITY, [EDITOR], paste=True)
            yield from self.proof("extension-search", 100)
            yield from QA.chord(self, "Enter")
            assert self.selection_training_cards[EDITOR].has_focus()
            yield from QA.chord(self, "Enter")
            yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
            view = self.selection
            assert view.state["lessonId"] == EDITOR and not view.state["solved"]
            yield from self.proof("extension-workspace", 100)
            for key in navigate_mark(view.state):
                yield from self.chord(key)
            _, document = marked_document(view.state)
            lines = document["text"][document["focusStart"]:document["focusEnd"]].splitlines()
            for _ in lines:
                yield from self.chord("LCtrl+L")
            assert view.state["solved"] == 1
            yield from self.chord("RCtrl+/")
            assert view.state["solved"] == 2 and not view.state["errors"]
            yield from self.finish(view)
            skills = {r["id"]: r for r in view.state["practice"]["skills"]}
            assert skills["change-example"]["title"] == ABILITY and skills["change-example"]["solved"] == 1
            yield from self.proof("extension-summary", 100)
            yield from self.tab_to_card(view.practice_result_controls["catalog"])
            yield from self.until(lambda: self.mode == "selection-catalog")
            yield from QA.chord(self, "Alt+0")
            yield from self.until(lambda: self.mode == "dashboard")
            yield from self.tab_to_card(self.dashboard_cards["typing"])
            yield from self.until(lambda: self.mode == "typing")
            tab = self.typing_catalog_tabs["free"]
            if self.typing_catalog_tabs["course"].has_focus():
                yield from self.tab_to_card(tab)
            else:
                # If the course already selected its first exercise, go back
                # to the tabs instead of traversing the entire course.
                for _ in range(16):
                    if tab.has_focus():
                        break
                    yield from QA.chord(self, "LShift+Tab")
                assert tab.has_focus()
                yield from QA.chord(self, "Enter")
            yield from self.until(lambda: self.typing_section == "free" and MODE in self.typing_rows)
            assert all(self.typing_rows[m].get_mapped() for m in (*PracticeCatalogWindow.SHARED, MODE))
            # Practice tiles also have a focusable pin. Traverse one real
            # focus cycle and fail on a loop, including a stuck Tab key.
            visited = set()
            while not self.typing_rows[MODE].has_focus():
                focus = self.window.get_focus()
                assert focus is not None and focus not in visited, (
                    f"{MODE} unreachable after {len(visited)} distinct Tab stops")
                visited.add(focus)
                yield from QA.chord(self, "Tab")
            print(f"Reached {MODE} after {len(visited)} distinct Tab stops", flush=True)
            yield from QA.chord(self, "Enter")
            yield from self.until(lambda: self.workout == "typing" and self.state["mode"] == MODE)
            for _ in range(12):
                yield from PracticeCatalogWindow.enter_next_key(self)
            assert self.state["progressDone"] == 12 and not self.state["errors"]
            yield from self.proof("extension-typing", 100)
            print("PASS additional editor card and typing mode from dashboard via keyboard", flush=True)

    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = SampleCards()
    status = app.run([])
    return 1 if app.smoke_failure else status


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--engine-only", action="store_true")
    parser.add_argument("proof", type=Path)
    args = parser.parse_args()
    args.proof.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        for key in ("XDG_DATA_HOME", "XDG_RUNTIME_DIR", "XDG_CONFIG_HOME", "TOUCH_TYPING_QA_DATA_ROOT"):
            path = root / key
            path.mkdir(mode=0o700)
            os.environ[key] = str(path)
        os.environ.update(TOUCH_TYPING_QA_OUTPUT=str(args.proof.resolve()), GDK_BACKEND="x11",
                          GSK_RENDERER="cairo", GTK_A11Y="none", GSETTINGS_BACKEND="memory",
                          NABIRASHKA_UPDATE_OFFLINE="1", TOUCH_TYPING_QA_LEGACY_LIVE="0", REVIEW_VISIT="first")
        program = build_copy(root / "source", extend)
        check_records(program)
        if args.engine_only:
            return 0
        os.environ["TOUCH_TYPING_ENGINE"] = str(program)
        return run_window()


if __name__ == "__main__":
    raise SystemExit(main())
