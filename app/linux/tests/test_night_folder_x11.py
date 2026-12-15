"""Real catalog evidence, keyboard reading and return to selected chapter."""

import os
import subprocess
from pathlib import Path

from test_campaign_time_x11 import CampaignTime
from test_field_assignments import guided
from test_preview2_native import QA


class NightFolder(CampaignTime):
    def shot(self, name):
        for _ in range(8):
            yield
        self.capture_widget_png(Path(os.environ["TOUCH_TYPING_QA_OUTPUT"]) / (name + ".png"))

    def labels(self, root):
        found = []

        def visit(w):
            if hasattr(w, "get_label"):
                value = w.get_label()
                if isinstance(value, str):
                    found.append(value)
            child = w.get_first_child()
            while child:
                visit(child)
                child = child.get_next_sibling()

        visit(root)
        return found

    def assert_entry(self, page, index):
        values = self.labels(page.folder_content)
        item = page.folder_entries[index][1]
        if item is None:
            assert all(p.strip() in values for p in page.correction.split("\n") if p.strip()), values
        else:
            for field in ("title", "tag", "voice", "report", "proof"):
                value = (item.get(field) or "").strip()
                if value:
                    assert value in values, (field, value, values)
            assert ("Передано" in values) == bool(item.get("sent"))
            assert any("Убрали из выпуска" in v for v in values) == bool(item.get("held"))

    def exercise(self):
        self.ui_scale.set_percent(int(os.getenv("NIGHT_FOLDER_SCALE", "100")))
        self.focus_window()
        # This navigation replaces the page; observe the new focus and content,
        # not the typing widget's acknowledgement of every key release.
        yield from QA.chord(self, "LAlt+1")
        yield from self.until(lambda: self.mode == "home" and self.broadcast_button.get_mapped())
        if os.getenv("NIGHT_FOLDER_STAGE", "first") == "first":
            assert "Второе включение · Глава 1 из 5  →" in self.labels(self.broadcast_button)
        yield from self.tab_to_card(self.broadcast_button)
        yield from self.until(lambda: self.mode == "broadcast" and self.broadcast_page.action.get_mapped())
        page = self.broadcast_page
        folder = page.serial.get("folder") or {}
        items = folder.get("items") or []
        correction = folder.get("correction") or ""
        print("CATALOG", len(items), bool(correction), "scale", self.ui_scale.factor, flush=True)
        yield from self.shot("map")
        stage = os.getenv("NIGHT_FOLDER_STAGE", "first")
        assert stage in ("empty", "first", "partial", "final")
        if stage == "first":
            assert not items and not page.folder_button
            yield from self.activate(page.action)
            yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
            view = self.selection
            for _ in range(80):
                if view.state["story"]["collected"] >= 1:
                    break
                strokes = guided(view.state)
                assert strokes, (view.state.get("task"), view.state.get("hint"))
                yield from self.sequence(*strokes)
            else:
                raise AssertionError("first material was not collected")
            yield from self.pause_from_current(view)
            actions = view.pause_actions()
            for _ in range((len(actions) - 1 - view.pause_selection) % len(actions)):
                yield from QA.chord(self, "Right")
            yield from QA.chord(self, "Enter")
            yield from self.until(lambda: self.mode == "broadcast")
            page = self.broadcast_page
            folder = page.serial.get("folder") or {}
            items = folder.get("items") or []
            correction = folder.get("correction") or ""
            assert len(items) == 1 and not correction
            yield from self.shot("first-material-map")
        if stage == "empty":
            assert not items and not page.folder_button
            print("PASS empty folder absent", flush=True)
            return
        assert items and page.folder_button and len(page.folder_entries) == len(items) + bool(correction)
        assert bool(correction) == (stage == "final")
        if stage == "final":
            other = next(
                c for c in page.serial["chapters"] if c.get("available") and c["id"] != page.selected["id"]
            )
            yield from self.tab_to_card(page.rows[other["id"]])
            yield from self.until(lambda: page.selected["id"] == other["id"])
        selected = page.selected["id"]
        yield from self.activate(page.folder_button)
        yield from self.until(lambda: page.stack.get_visible_child_name() == "folder")
        assert page.folder_entries[0][0].has_focus()
        assert (page.folder_entries[0][1] is None) == bool(correction)
        self.assert_entry(page, 0)
        yield from self.shot("folder-first")
        if len(page.folder_entries) > 1:
            yield from QA.chord(self, "Down")
            assert page.folder_index == 1 and page.folder_entries[1][0].has_focus()
            self.assert_entry(page, 1)
            yield from self.shot("folder-second")
            adjustment = page.folder_scroll.get_vadjustment()
            for _ in range(8):
                yield
            if adjustment.get_upper() > adjustment.get_page_size() + 1:
                yield from QA.chord(self, "PageDown")
                assert adjustment.get_value() > 0, (adjustment.get_upper(), adjustment.get_page_size())
                yield from self.shot("folder-scrolled")
                yield from QA.chord(self, "PageUp")
                assert adjustment.get_value() == 0
            for _ in range(len(page.folder_entries) - 2):
                yield from QA.chord(self, "Down")
            assert page.folder_index == len(page.folder_entries) - 1
            self.assert_entry(page, page.folder_index)
            yield from self.shot("folder-last")
        yield from QA.chord(self, "Esc")
        assert page.stack.get_visible_child_name() == "map" and page.folder_button.has_focus()
        assert page.selected["id"] == selected
        yield from self.shot("map-return")
        yield from QA.chord(self, "Enter")
        assert page.stack.get_visible_child_name() == "folder"
        assert page.folder_entries[page.folder_index][0].has_focus()
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: page.stack.get_visible_child_name() != "folder")
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "home" and self.broadcast_button.has_focus())
        labels = self.labels(self.broadcast_button)
        if stage == "first":
            assert "Второе включение · Глава 1 из 5  →" in labels, labels
            assert "Чикаго, 1984 · Вымышленная история · Собрано 1/6" in labels, labels
        yield from self.shot("home-with-progress")
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "broadcast" and self.broadcast_page.action.get_mapped())
        assert self.broadcast_page.serial["folder"] == folder
        assert self.broadcast_page.selected["id"] == self.broadcast_page.serial["current"]
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "home" and self.broadcast_button.has_focus())
        if os.getenv("NIGHT_FOLDER_ARCHIVE"):
            yield from self.activate(self.aircheck_button)
            player = self.aircheck_window
            yield from self.until(lambda: player.get_mapped() and player.archive)
            assert player.view_name == "chronicle"
            player.close()
            for _ in range(8):
                yield
            assert player.closed and self.mode == "home"
            yield from self.shot("archive-return-home")
        print("PASS folder", len(items), bool(correction), "keyboard and return", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = NightFolder()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
