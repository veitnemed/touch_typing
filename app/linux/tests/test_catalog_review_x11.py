"""Two ordinary GTK launches, one disposable profile, real keyboard events."""
import os
from catalog_expectations import CODE_CARDS
import subprocess
import sys

from test_preview2_native import QA, codes
from test_field_editor_navigation_evidence import current_window
from test_selection_live_x11 import EditorWindow
from gi.repository import Gtk
from practice_widgets import inside_widget


class ReviewRoute(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (1640, 900) if os.environ["REVIEW_VISIT"] == "first" else (960, 600)

    def finish(self, view):
        for _ in range(3):
            if view.state.get("paused"):
                break
            yield from QA.chord(self, "Esc")
        assert view.state["paused"]
        yield from QA.chord(self, "Tab")
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: view.state["finished"] and view.state["practice"]["done"])
        assert not view.state["practice"]["saveError"]

    def verify_cards(self):
        enabled = [ident for ident, control in self.selection_training_cards.items() if control.is_sensitive()]
        assert enabled == CODE_CARDS, enabled

    def check_catalog_heading(self):
        entry = self.catalog_search.entry
        scroller = entry.get_ancestor(Gtk.ScrolledWindow)
        for control in (entry, *self.live_duration_controls.values()):
            found, bounds = control.compute_bounds(scroller)
            top, bottom = bounds.get_y(), bounds.get_y() + bounds.get_height()
            assert found and 0 <= top < bottom <= scroller.get_height(), (control, top, bottom)
        print("PASS visible query and duration", self.window.get_width(), scroller.get_vadjustment().get_value(),
              flush=True)

    def check_search_labels(self, expected):
        for ident, card in self.selection_training_cards.items():
            strips = [child for child in card.get_child() if child.has_css_class("workshop-card-keys")]
            assert len(strips) == int(ident in expected), (ident, expected, strips)
            if strips:
                assert strips[0].get_mapped() and strips[0].get_text()

    def search_for(self, query, expected, *, paste=False):
        search = self.catalog_search
        yield from self.until(lambda: search.entry.get_mapped() and search.entry.get_width() > 0)
        yield from self.chord("LCtrl+F")
        assert inside_widget(self.window.get_focus(), search.entry)
        if paste:
            self.window.get_clipboard().set(query)
            yield from self.chord("LCtrl+V")
            yield from self.until(lambda: search.entry.get_text() == query)
        else:
            for char in query:
                yield from self.chord("LShift+=" if char == "+" else char.upper())
        assert search.entry.get_text().casefold() == query.casefold(), search.entry.get_text()
        shown = [ident for ident, card in self.selection_training_cards.items()
                 if card.is_sensitive() and card.get_mapped()]
        assert shown == expected, (query, shown)
        self.check_search_labels(expected)
        assert search.summary.get_visible() and self.mode == "selection-catalog"
        if not expected:
            assert "ничего не найдено" in search.summary.get_label()
        if self.selection_review_card:
            assert not self.selection_review_card.get_visible()

    def filter_code(self, scale):
        yield from self.search_for("zzz", [])
        yield from QA.chord(self, "Enter")
        assert self.mode == "selection-catalog" and self.catalog_search.first is None
        yield from self.proof("code-filter-empty", scale)
        yield from QA.chord(self, "Esc")
        assert not self.catalog_search.entry.get_text() and not self.catalog_search.summary.get_visible()
        assert all(self.selection_training_cards[ident].get_mapped() for ident in CODE_CARDS)
        self.check_search_labels([])
        yield from self.search_for("Alt+4", ["run-cells"])
        yield from self.proof("code-cells-by-key", scale)
        yield from QA.chord(self, "Esc")
        for query in ("Ctrl+Alt+-", "Возврат к вызову"):
            expected = ["field-code-04", "definitions"]
            yield from self.search_for(query, expected, paste=True)
            for ident in expected:
                strip = self.selection_training_cards[ident].get_child().get_last_child().get_text()
                assert "Ctrl+Alt+−" in strip.replace(" ", ""), strip
                if query.startswith("Возврат"):
                    assert query in strip, strip
            if query.startswith("Возврат"):
                yield from self.proof("code-by-review-skill", scale)
            yield from QA.chord(self, "Esc")
        yield from self.search_for("f3", ["field-code-11"])
        yield from QA.chord(self, "Esc")
        self.check_search_labels([])
        yield from self.search_for("f3", ["field-code-11"])
        yield from QA.chord(self, "Down")
        assert self.selection_training_cards["field-code-11"].has_focus()
        yield from self.proof("code-filter-journal", scale)
        yield from self.search_for("ctrl+shift+m", ["diagnostics"])
        yield from self.search_for("f8", ["field-code-07", "diagnostics"])
        count = self.received.get((codes["Enter"], True), 0)
        yield from self.physical("Enter", True)
        try:
            yield from self.until(lambda: self.received[(codes["Enter"], True)] >= count + 2)
            assert self.mode == "selection-catalog" and self.selection_training_cards["field-code-07"].has_focus()
        finally:
            yield from self.physical("Enter", False)
        yield from self.proof("code-filter", scale)
        print("PASS catalog search, empty state, Ctrl+Shift+M, original #11 and held Enter", flush=True)

    def hold_across_tabs(self, view):
        # Use the tab handler while holding a real X11 key. An extra physical
        # digit can stop XKB repeat before the editor sees the switch.
        count = self.received.get((codes["Right"], True), 0)
        first = current_window(view.state)["url"]
        yield from self.physical("Right", True)
        try:
            yield from self.until(lambda: self.received[(codes["Right"], True)] >= count + 2)
            assert current_window(view.state)["bodyCursor"] >= 2
            view.select_tab(1)
            yield from self.until(lambda: current_window(view.state)["url"] != first)
            before = current_window(view.state)
            count = self.received[(codes["Right"], True)]
            yield from self.until(lambda: self.received[(codes["Right"], True)] >= count + 2)
        finally:
            yield from self.physical("Right", False)
        after = current_window(view.state)
        for key in ("url", "bodyCursor", "bodyAnchor", "body"):
            assert before.get(key) == after.get(key), key
        yield from self.chord("Right")
        assert current_window(view.state)["bodyCursor"] == before["bodyCursor"] + 1
        yield from self.chord("LAlt+1")
        assert current_window(view.state)["url"] == first
        assert not view.state["solved"] and not view.state["errors"]
        print("PASS held arrow repeated in the first document only, fresh press accepted", flush=True)

    def open_notebook(self, scale):
        yield from self.tab_to_card(self.selection_training_cards["run-cells"])
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        view = self.selection
        assert view.state["lessonId"] == "run-cells"
        target = next(i for i, file in enumerate(view.state["files"]) if file["name"] in view.state["task"])
        yield from self.chord("LAlt+" + str(target + 1))
        assert view.state["active"] == target and view.state["solved"] == 1
        yield from self.chord("Enter")
        book = view.state["notebook"]
        assert book["editing"] and book["selected"] == 0
        second = book["cells"][1]
        count = self.received.get((codes["Right"], True), 0)
        yield from self.physical("Right", True)
        try:
            yield from self.until(lambda: self.received[(codes["Right"], True)] >= count + 2)
            assert view.state["notebook"]["caret"] >= 2
            # As in the tab test, use the actual GTK hit handler while X11
            # keeps sending the physical repeat stream.
            view.notebook_pointer("edit", 1, offset=3, cell_id=second["id"])
            count = self.received[(codes["Right"], True)]
            yield from self.until(lambda: self.received[(codes["Right"], True)] >= count + 2)
        finally:
            yield from self.physical("Right", False)
        after = view.state["notebook"]
        assert (after["selected"], after["caret"], after["anchor"]) == (1, 3, 3)
        assert after["cells"] == book["cells"]
        yield from self.chord("Right")
        assert view.state["notebook"]["caret"] == 4
        yield from self.proof("notebook-navigation", scale)
        self.check_editor_status(view.info_overlay, view.editor_row, view.task, view.pause_button, scale)
        yield from self.chord("Esc")
        yield from self.chord("Up")
        yield from self.chord("LCtrl+Enter")
        assert view.state["solved"] == 2 and not view.state["errors"]
        assert view.state["notebook"]["cells"][0]["output"]
        yield from self.proof("notebook-executed", scale)
        print("PASS opened run-cells from card, stopped repeat in second cell and ran original data", flush=True)

    def exercise(self):
        first = os.environ["REVIEW_VISIT"] == "first"
        scale = 125 if first else 100
        self.ui_scale.set_percent(scale)
        self.focus_window()
        yield from self.os_layout("EN")
        assert self.mode == "dashboard" and self.smoke is None
        yield from self.tab_to_card(self.dashboard_cards["home"])
        yield from self.until(lambda: self.mode == "home" and self.home_cards["code"].get_mapped())
        yield from self.tab_to_card(self.home_cards["code"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        assert self.lab_desktop_profile() == "ubuntu"
        self.verify_cards()
        if first:
            assert self.selection_review_card is None
            yield from self.filter_code(scale)
            yield from self.tab_to_card(self.selection_training_cards["diagnostics"])
            yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
            view = self.selection
            assert self.catalog_search is None and view.state["lessonId"] == "diagnostics"
            for chord in (",", "F8", ",", "F8"):
                yield from self.chord(chord)
            assert (view.state["solved"], view.state["errors"]) == (3, 1)
            yield from self.finish(view)
            assert view.state["practice"]["suggestion"]["id"] == "field-code-07"
            yield from self.proof("result", scale)
            yield from self.tab_to_card(view.practice_result_controls["catalog"])
            yield from self.until(lambda: self.mode == "selection-catalog" and self.selection_review_card)
            yield from self.until(self.selection_review_card.get_mapped)
            yield from self.proof("code-catalog", scale)
            print("PASS result saved on the first launch", flush=True)
            return

        card = self.selection_review_card
        yield from self.until(lambda: card is not None and card.get_mapped())
        assert "Переход между ошибками" in card.get_child().get_label()
        yield from self.search_for("f8", ["field-code-07", "diagnostics"])
        yield from self.choose_one_assignment()
        yield from self.tab_to_card(self.live_duration_controls["ten"])
        assert not card.get_visible() and self.live_practice_seconds == 600
        yield from self.proof("code-filter", scale)
        self.check_catalog_heading()
        yield from QA.chord(self, "Esc")
        assert card.get_visible() and self.live_practice_seconds == 600
        yield from self.choose_one_assignment()
        assert not card.get_visible()
        # Tab forward over the regular cards and through the collapsed archive.
        # A FlowBoxChild is a container, not another stop before the real card.
        for ident, button in self.selection_training_cards.items():
            if button.is_sensitive():
                yield from QA.chord(self, "Tab")
                assert button.has_focus(), (ident, self.window.get_focus())
        yield from QA.chord(self, "Tab")
        archive = self.window.get_focus()
        assert isinstance(archive, Gtk.Expander) and archive.get_child() is None
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: archive.get_expanded() and archive.get_child())
        assert archive.get_child().get_root() is self.window
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: not archive.get_expanded() and archive.get_child() is None)
        yield from self.tab_to_card(self.live_duration_controls["ten"])
        assert card.get_visible() and self.live_practice_seconds == 600
        yield from self.proof("reopened", scale)
        self.check_catalog_heading()
        yield from self.tab_to_card(card)
        yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
        view = self.selection
        assert view.state["lessonId"] == "field-code-07" and not view.state.get("hint")
        assert not view.demo_active
        assert self.window.get_focus() is view.canvas.desktop, self.window.get_focus()
        yield from self.hold_across_tabs(view)
        for _ in range(4):
            yield from self.chord("F8")
            if view.state["solved"] == 1:
                break
        assert view.state["solved"] == 1 and not view.state["errors"]
        yield from self.proof("another-document", scale)
        fix = {"Вставьте запятую (,)": ",", "Вставьте двоеточие (:)": "LShift+;",
               "Вставьте закрывающую скобку «)»": "LShift+0"}
        yield from self.chord(fix[view.state["task"]])
        assert view.state["solved"] == 2 and view.state["scene"]["diagnosticProblemCount"] == 3
        yield from self.finish(view)
        skill = next(row for row in view.state["practice"]["skills"] if row["id"] == "issue")
        assert skill["independent"] == skill["returning"] == 1
        yield from self.proof("transferred", scale)
        yield from self.tab_to_card(view.practice_result_controls["catalog"])
        yield from self.until(lambda: self.mode == "selection-catalog")
        assert self.selection_review_card is None
        self.verify_cards()
        print("PASS restarted via dashboard and VS Code, selected review, fixed another file, returned to the complete course", flush=True)
        yield from self.open_notebook(scale)


if __name__ == "__main__":
    if "REVIEW_VISIT" not in os.environ:
        for visit in ("first", "second"):
            result = subprocess.run([sys.executable, "-B", __file__], env=dict(os.environ, REVIEW_VISIT=visit),
                                    stderr=subprocess.PIPE, text=True)
            sys.stderr.write(result.stderr)
            result.check_returncode()
            assert "Gtk-CRITICAL" not in result.stderr, "GTK focus error on the catalog route"
    else:
        subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
        app = ReviewRoute()
        status = app.run([])
        raise SystemExit(1 if app.smoke_failure else status)
