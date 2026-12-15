"""Exercise the real archive in a disposable GTK/X11 application."""
import os
import copy
import ctypes as C
import time
import subprocess
import tempfile
from pathlib import Path
import gi
gi.require_version("Graphene", "1.0")
gi.require_version("Gtk", "4.0")
from gi.repository import GdkX11, Graphene, Gtk
from test_preview2_native import QA, ptr, x, xt
from test_selection_live_x11 import EditorWindow
from test_field_live_x11 import FieldWindow
from test_selection_live import source_gestures


class AircheckQA(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (960, 600) if os.getenv("AIRCHECK_COMPACT") else (1672, 941)

    def do_activate(self):
        QA.do_activate(self)

    def chord(self, label):
        yield from QA.chord(self, label)

    def call(self, operation, **payload):
        if operation == "selection-start":
            payload.update(seed=13, verifyClock=True)
        return super().call(operation, **payload)

    def click_widget(self, widget):
        point = Graphene.Point().init(widget.get_width() / 2, widget.get_height() / 2)
        ok, point = widget.compute_point(self.window, point)
        assert ok
        sx, sy = self.window.get_surface_transform()
        rx, ry, child = C.c_int(), C.c_int(), C.c_ulong()
        x.XTranslateCoordinates(ptr, GdkX11.X11Surface.get_xid(self.window.get_surface()),
                                x.XDefaultRootWindow(ptr), round(point.x - sx), round(point.y - sy),
                                C.byref(rx), C.byref(ry), C.byref(child))
        xt.XTestFakeMotionEvent.argtypes = [C.c_void_p, C.c_int, C.c_int, C.c_int, C.c_ulong]
        xt.XTestFakeButtonEvent.argtypes = [C.c_void_p, C.c_uint, C.c_int, C.c_ulong]
        xt.XTestFakeMotionEvent(ptr, -1, rx.value, ry.value, 0)
        xt.XTestFakeButtonEvent(ptr, 1, 1, 0); xt.XTestFakeButtonEvent(ptr, 1, 0, 0)
        x.XFlush(ptr)
        for _ in range(10): yield

    def archive_tab_to(self, player, target):
        for _ in range(40):
            if target.has_focus():
                deadline = time.monotonic()+1
                while time.monotonic() < deadline:
                    ok, bounds = target.compute_bounds(player.article_scroll)
                    height = min(bounds.get_height(), 32) if isinstance(target, Gtk.Expander) else bounds.get_height()
                    if ok and bounds.get_y() >= 0 and bounds.get_y()+height <= player.article_scroll.get_height()+1: break
                    yield
                assert ok and bounds.get_y() >= 0 and bounds.get_y()+height <= player.article_scroll.get_height()+1, (target.get_label(), bounds.get_y(), height, player.article_scroll.get_height())
                return
            yield from self.chord("Tab")
        raise AssertionError(("source control not reachable", target))

    def tab_to_control(self, player, target, reverse=False):
        for _ in range(24):
            if target.has_focus():
                return
            yield from self.chord("LShift+Tab" if reverse else "Tab")
        raise AssertionError(("unreachable archive control", target, player.get_focus()))

    def first_enter(self, player):
        code, = self.chord_codes("Enter")
        xt.XTestFakeKeyEvent(ptr, code, 1, 0)
        x.XFlush(ptr)
        try:
            yield from self.until(lambda: player.exercise.get_expanded())
            # Wait past the X11 repeat delay. Repeats must never submit a hidden answer.
            deadline = time.monotonic() + .85
            while time.monotonic() < deadline:
                yield
            assert player.step == player.misses == 0 and player.graph.has_focus()
        finally:
            xt.XTestFakeKeyEvent(ptr, code, 0, 0)
            x.XFlush(ptr)
        for _ in range(5): yield
        assert not player.held_actions

    def archive_from_pause(self, view, kind, scale):
        assert view.state.get("paused")
        before = copy.deepcopy(view.state)
        self.capture_widget_png(Path(os.environ["TOUCH_TYPING_QA_OUTPUT"]) / f"pause-{kind}-{scale}.png")
        if kind == "editor":
            actions = view.panel.get_last_child()
            control = actions.get_first_child()
            while control and control.get_label() != "Архив · 1987": control = control.get_next_sibling()
            assert control is not None
            for _ in range(6):
                if control.has_focus(): break
                yield from self.chord("Tab")
            assert control.has_focus()
        else:
            labels = [label for label, _ in view.pause_actions()]
            archive_index = labels.index("Архив · 1987")
            assert labels[-1] == "В каталог" and archive_index == len(labels) - 2
            for _ in range(archive_index): yield from self.chord("Tab")
            assert view.pause_selection == archive_index
        yield from self.chord("Enter")
        player = self.aircheck_window
        for _ in range(15): yield
        assert player.get_mapped() and player.view_name == "chronicle"
        x.XSetInputFocus(ptr, GdkX11.X11Surface.get_xid(player.get_surface()), 1, 0)
        x.XFlush(ptr)
        for _ in range(5): yield
        self.capture_widget_png(Path(os.environ["TOUCH_TYPING_QA_OUTPUT"]) / f"pause-archive-{kind}-{scale}.png", player)
        advanced = self.call("selection-test-clock", milliseconds=5000)
        assert advanced and advanced.get("paused")
        assert (advanced.get("practice") or {}).get("remaining") == (before.get("practice") or {}).get("remaining"), kind
        yield from self.chord("Right")
        yield from self.chord("Esc")
        for _ in range(10): yield
        assert player.closed
        self.focus_window()
        for _ in range(10): yield
        assert self.selection is view and view.state.get("paused")
        for key in ("session", "solved", "errors", "input", "hint", "files", "find", "notebook", "history", "practice"):
            assert before.get(key) == view.state.get(key), (kind, key, before.get(key), view.state.get(key))
        if kind == "editor":
            assert control.has_focus()
            yield from self.chord("LShift+Tab")
            yield from self.chord("Tab")
            assert control.has_focus()
            for _ in range(6):
                focused = self.window.get_focus()
                if focused and getattr(focused, "get_label", lambda: None)() == "Продолжить": break
                yield from self.chord("LShift+Tab")
            assert self.window.get_focus().get_label() == "Продолжить"
            yield from self.chord("Enter")
        else:
            original = view.pause_selection
            yield from self.chord("LShift+Tab")
            assert view.pause_selection == (original - 1) % len(view.pause_actions())
            for _ in range(view.pause_selection): yield from self.chord("LShift+Tab")
            yield from self.chord("Enter")
        assert not view.state.get("paused")
        for key in ("session", "solved", "errors", "input", "files", "find", "notebook", "history", "hint"):
            assert view._qa_pre_pause.get(key) == view.state.get(key), (kind, key, view._qa_pre_pause.get(key), view.state.get(key))

    def exercise(self):
        output = Path(os.environ["TOUCH_TYPING_QA_OUTPUT"])
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            self.navigate("home")
            for _ in range(25): yield
            assert self.aircheck_button.get_visible()
            assert self.aircheck_button.get_child().get_last_child().get_text() == "Запись WGN · Найдите три кадра"
            self.capture_widget_png(output / f"air-home-{scale}.png")
            self.focus_window()
            cards = list(self.home_cards.values())
            cards[0].grab_focus()
            for card in cards[1:]:
                yield from self.chord("Tab")
                assert card.has_focus(), ("card focus order", card)
            yield from self.chord("Tab")
            story_entry = getattr(self, "broadcast_button", None)
            if story_entry and story_entry.get_mapped():
                assert story_entry.has_focus(), "story follows main cards in Tab order"
                yield from self.chord("Tab")
            assert self.aircheck_button.has_focus(), "archive follows the story entry in Tab order"
            yield from self.chord("Enter")
            player = self.aircheck_window
            player.set_default_size(*self.window_size)
            for _ in range(30): yield
            assert player.get_mapped() and player.archive, player.task.get_label()
            x.XSetInputFocus(ptr, GdkX11.X11Surface.get_xid(player.get_surface()), 1, 0)
            x.XFlush(ptr)
            for _ in range(10): yield
            print("ARCHIVE SIZE", self.window_size, "selected", scale, "actual", round(player.get_child().factor, 3), flush=True)
            assert player.frame == 0 and not player.playing and player.step == 0
            assert player.view_name == "chronicle" and player.entry_index == 0
            assert len(player.entries) == len(player.chapters) == 5
            assert player.chapters[0]["picture"].get_paintable()
            assert all(not chapter["picture"].get_visible() for chapter in player.chapters[1:])
            player.select_note(0)
            for _ in range(10): yield
            self.capture_widget_png(output / f"air-chronicle-first-{scale}.png", player)
            for index, chapter in enumerate(player.chapters):
                assert chapter["focus"].has_focus(), (index, player.get_focus())
                assert chapter["title"].get_label() == player.entries[index]["title"]
                assert chapter["body"].get_label() == player.entries[index]["body"]
                self.capture_widget_png(output / f"air-note-{chapter['item']['id']}-{scale}.png", player)
                yield from self.archive_tab_to(player, chapter["sources"])
                yield from self.chord("Enter")
                assert chapter["sources"].get_expanded()
                for reference in chapter["references"]:
                    for target in (reference["copy"], reference["frame"]):
                        if target: yield from self.archive_tab_to(player, target)
                if chapter["item"]["id"] == "names":
                    assert chapter["references"][-1]["copy"] is None
                if index == 0:
                    first, second = chapter["references"][:2]
                    yield from self.archive_tab_to(player, first["copy"])
                    yield from self.chord("Enter")
                    assert first["confirmation"].get_visible()
                    copied = []
                    board = player.get_display().get_clipboard()
                    board.read_text_async(None, lambda board, reply: copied.append(board.read_text_finish(reply)))
                    yield from self.until(lambda: bool(copied))
                    assert copied[0] == chapter["item"]["references"][0]["url"]
                    yield from self.archive_tab_to(player, second["frame"])
                    yield from self.chord("Enter")
                    assert player.view_name == "record" and player.frame == 783
                    self.capture_widget_png(output / f"air-reference-frame-{scale}.png", player)
                    yield from self.chord("Esc")
                    for _ in range(8): yield
                    assert player.view_name == "chronicle" and chapter["sources"].get_expanded()
                    assert second["frame"].has_focus()
                    self.capture_widget_png(output / f"air-source-return-{scale}.png", player)
                yield from self.archive_tab_to(player, chapter["sources"])
                yield from self.chord("Enter")
                assert not chapter["sources"].get_expanded()
                assert chapter["focus"].grab_focus()
                if index + 1 < len(player.chapters):
                    yield from self.chord("Right")
                    for _ in range(8): yield
                    yield from self.archive_tab_to(player, player.chapters[index+1]["focus"])
            # Return by actual arrows, then wait out any previous focus callback.
            for expected in range(len(player.chapters)-2, -1, -1):
                yield from self.chord("Left")
                assert player.chapters[expected]["focus"].has_focus(), expected
            until=time.monotonic()+.2
            while time.monotonic()<until: yield
            before=player.article_scroll.get_vadjustment().get_value()
            assert before < 80, ("first chapter was not revealed",before)
            # Page movement is continuous and independent of chapter navigation.
            yield from self.chord("PageDown")
            assert player.article_scroll.get_vadjustment().get_value() > before
            assert not player.chapters[0]["focus"].has_focus()
            yield from self.chord("PageUp")
            assert player.article_scroll.get_vadjustment().get_value() <= before + 1
            yield from self.chord("Down")
            moved=player.article_scroll.get_vadjustment().get_value()
            until=time.monotonic()+.12
            while time.monotonic()<until: yield
            assert moved > before and player.article_scroll.get_vadjustment().get_value() == moved
            yield from self.chord("Up")
            # Let the focus-reveal layout settle before an independent wheel gesture.
            until = time.monotonic() + .12
            while time.monotonic() < until: yield
            # A real X11 wheel event scrolls the same document.
            before_wheel = player.article_scroll.get_vadjustment().get_value()
            point = Graphene.Point().init(player.article_scroll.get_width()/2, player.article_scroll.get_height()/2)
            okay, point = player.article_scroll.compute_point(player, point)
            assert okay
            sx, sy = player.get_surface_transform()
            rx, ry, child = C.c_int(), C.c_int(), C.c_ulong()
            xid = GdkX11.X11Surface.get_xid(player.get_surface())
            root = x.XDefaultRootWindow(ptr)
            x.XRaiseWindow.argtypes = [C.c_void_p, C.c_ulong]
            x.XRaiseWindow(ptr, xid)
            x.XFlush(ptr)
            translated = x.XTranslateCoordinates(ptr, xid, root, round(point.x-sx), round(point.y-sy),
                                                 C.byref(rx), C.byref(ry), C.byref(child))
            assert translated
            xt.XTestFakeMotionEvent.argtypes=[C.c_void_p,C.c_int,C.c_int,C.c_int,C.c_ulong]
            xt.XTestFakeButtonEvent.argtypes=[C.c_void_p,C.c_uint,C.c_int,C.c_ulong]
            assert xt.XTestFakeMotionEvent(ptr,-1,rx.value,ry.value,0)
            x.XFlush(ptr)
            for _ in range(8): yield
            root_return, child_return = C.c_ulong(), C.c_ulong()
            root_x,root_y,win_x,win_y = C.c_int(),C.c_int(),C.c_int(),C.c_int()
            mask = C.c_uint()
            x.XQueryPointer.argtypes = [C.c_void_p,C.c_ulong,C.POINTER(C.c_ulong),C.POINTER(C.c_ulong),
                                        C.POINTER(C.c_int),C.POINTER(C.c_int),C.POINTER(C.c_int),C.POINTER(C.c_int),C.POINTER(C.c_uint)]
            assert x.XQueryPointer(ptr,root,C.byref(root_return),C.byref(child_return),C.byref(root_x),C.byref(root_y),C.byref(win_x),C.byref(win_y),C.byref(mask))
            print("WHEEL TARGET", hex(xid), hex(child_return.value), (rx.value,ry.value), (root_x.value,root_y.value), flush=True)
            assert child_return.value == xid, (hex(xid),hex(child_return.value))
            assert xt.XTestFakeButtonEvent(ptr,5,1,0); assert xt.XTestFakeButtonEvent(ptr,5,0,0); x.XFlush(ptr)
            deadline = time.monotonic()+1
            while player.article_scroll.get_vadjustment().get_value() <= before_wheel and time.monotonic()<deadline: yield
            after_wheel = player.article_scroll.get_vadjustment().get_value()
            print("WHEEL SCROLL", before, before_wheel, after_wheel, flush=True)
            assert after_wheel > before_wheel
            player.select_note(0)
            for _ in range(8): yield
            first=player.chapters[0]
            yield from self.archive_tab_to(player, first["open"])
            yield from self.chord("Enter")
            assert player.view_name == "record" and player.frame == 287 and player.step == 0
            assert player.graph.has_focus() and not player.exercise.get_expanded()
            assert "Esc" in player.chronicle_tab.get_label() and "Esc" not in player.close_button.get_label()
            self.capture_widget_png(output / f"air-record-linked-{scale}.png", player)
            yield from self.chord("Esc")
            for _ in range(8): yield
            assert player.view_name == "chronicle" and player.frame == 287 and first["open"].has_focus()
            yield from self.tab_to_control(player, player.record_tab, reverse=True)
            yield from self.chord("Enter")
            assert player.view_name == "record" and player.frame == 287
            assert "Esc" in player.close_button.get_label() and "Esc" not in player.chronicle_tab.get_label()
            assert player.record_about.get_visible() and player.graph.has_focus()
            yield from self.first_enter(player)
            for _ in range(10): yield
            assert not player.record_about.get_visible()
            assert "чёрного кадра" in player.feedback.get_label()
            self.capture_widget_png(output / f"air-start-{scale}.png", player)
            # Click the centre of the actual graph using XTest coordinates.
            point = Graphene.Point().init(player.graph.get_width() / 2, player.graph.get_height() / 2)
            okay, point = player.graph.compute_point(player, point)
            assert okay
            sx, sy = player.get_surface_transform()
            rx, ry, child = C.c_int(), C.c_int(), C.c_ulong()
            x.XTranslateCoordinates(ptr, GdkX11.X11Surface.get_xid(player.get_surface()),
                                    x.XDefaultRootWindow(ptr), round(point.x - sx), round(point.y - sy),
                                    C.byref(rx), C.byref(ry), C.byref(child))
            xt.XTestFakeMotionEvent.argtypes = [C.c_void_p, C.c_int, C.c_int, C.c_int, C.c_ulong]
            xt.XTestFakeButtonEvent.argtypes = [C.c_void_p, C.c_uint, C.c_int, C.c_ulong]
            xt.XTestFakeMotionEvent(ptr, -1, rx.value, ry.value, 0)
            xt.XTestFakeButtonEvent(ptr, 1, 1, 0); xt.XTestFakeButtonEvent(ptr, 1, 0, 0)
            x.XFlush(ptr)
            for _ in range(10): yield
            assert abs(player.frame - 497) <= 3, player.frame
            assert player.graph.has_focus()
            yield from self.chord("Home")
            yield from self.chord("Right")
            assert player.frame == 1
            yield from self.chord("LShift+Right")
            assert player.frame == 31
            yield from self.chord("Enter")
            assert player.step == 0 and "раньше" in player.feedback.get_label()
            yield from self.chord("End")
            yield from self.chord("Enter")
            assert player.step == 0 and "позже" in player.feedback.get_label()
            assert "графике" in player.feedback.get_label()
            self.capture_widget_png(output / f"air-help-{scale}.png", player)
            yield from self.chord("Home")
            assert player.frame == 0
            # Exercise the actual asynchronous worker without opening a host device.
            def missing_audio():
                raise OSError("test: no audio device")
            player.sound._backend = missing_audio
            yield from self.chord("Space")
            assert player.playing
            deadline = time.monotonic() + 3
            while not player.audio_warned and time.monotonic() < deadline: yield
            assert player.sound.failed and player.audio_warned
            assert player.audio_notice.get_visible() and "недоступен" in player.audio_notice.get_label()
            assert player.chronicle_tab.grab_focus()
            yield from self.chord("Space")
            assert player.view_name == "chronicle" and not player.playing
            stopped_frame = player.frame
            assert player.record_tab.grab_focus()
            yield from self.chord("Enter")
            assert player.view_name == "record" and player.frame == stopped_frame
            assert player.graph.has_focus()
            yield from self.chord("Space")
            assert player.playing
            self.focus_window()
            for _ in range(10): yield
            assert not player.playing, "focus loss must pause audio and video"
            x.XSetInputFocus(ptr, GdkX11.X11Surface.get_xid(player.get_surface()), 1, 0)
            x.XFlush(ptr)
            for _ in range(10): yield
            if os.getenv("AIRCHECK_FULL_PLAYBACK") and scale == 100:
                yield from self.chord("Home")
                yield from self.chord("Space")
                deadline = time.monotonic() + 40
                while player.playing and time.monotonic() < deadline:
                    yield
                assert not player.playing and player.frame == player.archive.count - 1
            for index, target in enumerate((149, 287, 783)):
                keys = (["Home"] + ["LShift+Right"] * 5 + ["Left"],
                        ["LShift+Right"] * 5 + ["Left"] * 12,
                        ["End"] + ["LShift+Left"] * 7 + ["Left"])[index]
                for key in keys:
                    yield from self.chord(key)
                assert player.frame == target and player.graph.has_focus(), (player.frame, target)
                assert player.step == index
                yield from self.chord("Enter")
                assert player.step == index + 1
                if index == 0:
                    yield from self.tab_to_control(player, player.chronicle_tab, reverse=True)
                    yield from self.chord("Enter")
                    assert player.view_name == "chronicle" and player.frame == target and player.step == 1
                    yield from self.tab_to_control(player, player.record_tab)
                    yield from self.chord("Enter")
                    assert player.view_name == "record" and player.frame == target and player.step == 1
                    assert player.graph.has_focus()
                for _ in range(4): yield
                self.capture_widget_png(output / f"air-mark-{index + 1}-{scale}.png", player)
            assert "496 кадров" in player.task.get_label() and "16,55" in player.task.get_label()
            assert player.archive.zip.fp is not None
            if scale == 125:
                x.XResizeWindow.argtypes = [C.c_void_p, C.c_ulong, C.c_uint, C.c_uint]
                player.unmaximize()
                assert x.XResizeWindow(ptr, xid, 960, 600)
                x.XSync(ptr, False)
                yield from self.until(lambda: 0 < player.get_width() <= 960 and 0 < player.get_height() <= 600)
                for _ in range(10): yield
                for control in (player.graph, player.reset_button, player.task, player.close_button):
                    ok, bounds = control.compute_bounds(player)
                    assert ok and 0 <= bounds.get_x() and 0 <= bounds.get_y(), (control, bounds)
                    assert bounds.get_x()+bounds.get_width() <= player.get_width()+1
                    assert bounds.get_y()+bounds.get_height() <= player.get_height()+1
                self.capture_widget_png(output / "air-result-compact.png", player)
                print("ARCHIVE COMPACT", player.get_width(), player.get_height(),
                      round(player.get_child().factor, 3), flush=True)
            yield from self.tab_to_control(player, player.reset_button)
            yield from self.chord("Enter")
            assert player.step == 0 and player.frame == 0 and not player.playing
            archive = player.archive
            yield from self.chord("Esc")
            for _ in range(5): yield
            assert player.closed and archive.zip.fp is None
            assert player.sound is None and player.picture.get_paintable() is None
            assert player.graph.plot is None and player.graph.cached_texture is None
            self.focus_window()
            yield from self.until(lambda: self.aircheck_button.has_focus())
            print("PASS archive entry, Enter, 149 / 287 / 783 by keyboard and return", scale, flush=True)
        # Damaged recording must not take the independent text away.
        from aircheck import AircheckWindow
        with tempfile.TemporaryDirectory(prefix="aircheck-corrupt-") as tmp:
            folder = Path(tmp)
            (folder / "wgn09.air").write_bytes(b"not an archive")
            original = Path(__file__).resolve().parents[2] / "assets" / "aircheck" / "chronicle.json"
            (folder / "chronicle.json").write_bytes(original.read_bytes())
            broken = AircheckWindow(self.window, folder / "wgn09.air")
            broken.present()
            for _ in range(12): yield
            assert broken.archive is None and len(broken.entries) == 5
            assert broken.chapters[0]["title"].get_label() == "Полминуты в воскресенье"
            assert broken.chapters[0]["open"] is None and not broken.chapters[0]["picture"].get_visible()
            assert broken.record_tab.grab_focus(); broken.show_view("record")
            assert broken.heading.get_label() == "Запись недоступна"
            assert broken.exercise.get_expanded() and not broken.graph.get_focusable()
            broken.close()
            for _ in range(6): yield
            (folder / "chronicle.json").write_text("{broken", encoding="utf-8")
            bad_text = AircheckWindow(self.window, folder / "wgn09.air")
            bad_text.present()
            for _ in range(12): yield
            assert not bad_text.entries and bad_text.empty_title.get_label() == "Хроника недоступна"
            assert bad_text.record_tab.get_sensitive()
            bad_text.close()
            for _ in range(6): yield
        self.focus_window()
        # Open the archive through real pause controls in each active Live host.
        for scale in (100, 125):
            self.ui_scale.set_percent(scale)
            self.navigate("home"); self.open_reference_module("code")
            self.live_practice_seconds = 600
            self.navigate("selection-live", selection_id="selection-tabs")
            view = self.selection
            for _ in range(20): yield
            self.focus_window()
            for key in source_gestures(view.state): yield from self.chord(key)
            yield from self.chord("F1")
            assert view.state.get("hint") and view.state["practice"]["running"]
            view._qa_pre_pause = copy.deepcopy(view.state)
            yield from self.chord("Esc")
            yield from self.archive_from_pause(view, "editor", scale)

            self.navigate("home"); self.open_reference_module("terminal")
            self.live_practice_seconds = 600
            self.navigate("selection-live", selection_id="field-terminal-02")
            view = self.selection
            for _ in range(20): yield
            self.focus_window()
            yield from FieldWindow.text_line(self, view, "grep -F 'WAIT ' dispatch.log > review/pending.txt")
            for key in ("T", "A", "I", "L"): yield from self.chord(key)
            yield from self.chord("F1")
            assert view.state.get("input") == "tail" and view.state["practice"]["running"]
            view._qa_pre_pause = copy.deepcopy(view.state)
            yield from self.click_widget(view.canvas.pause_button)
            yield from self.archive_from_pause(view, "terminal", scale)

            self.navigate("home"); self.open_reference_module("code")
            self.live_practice_seconds = 600
            self.navigate("selection-live", selection_id="night-express")
            view = self.selection
            for _ in range(20): yield
            self.focus_window()
            yield from self.chord("LCtrl+Enter")
            yield from self.chord("LAlt+2"); yield from self.chord("LCtrl+F")
            yield from self.chord("4"); yield from self.chord("1")
            yield from self.chord("F1")
            assert view.state["find"]["query"] == "41" and view.state["practice"]["running"]
            view._qa_pre_pause = copy.deepcopy(view.state)
            yield from self.click_widget(view.night_pause)
            yield from self.archive_from_pause(view, "express", scale)

        print("PASS archive preserves Live pauses, editor hints, terminal input, search and clock", flush=True)
        print("PASS chronicle, linked recording, seek, markers, playback, result and cleanup", flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = AircheckQA()
    result = app.run([])
    raise SystemExit(1 if app.smoke_failure else result)
