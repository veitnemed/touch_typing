"""Exercise mixed input through an actual GTK window on an isolated X11 display.

Uses production startup (no QA engine, plan injection, or GUI handlers called
directly). XTest sends key transitions and XKB changes the OS keyboard group.
The widget/state reads are observations, never a substitute for delivering keys.
Requires test_typing_cycles_native.py and x11-xkb-utils in the test environment.
"""
import ctypes as C
import json
import os
from pathlib import Path
import subprocess

import gi
gi.require_version("Gdk", "4.0")
gi.require_version("GdkX11", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("Gtk", "4.0")
from gi.repository import Gdk, GdkX11, Graphene, Gtk
from test_typing_cycles_native import TypingCycles, x, xt, ptr, out

# XkbUseCoreKbd; a new Xvfb with US/RU and the standard Mod2 NumLock mapping.
DEV = 0x0100
x.XkbLockGroup.argtypes = [C.c_void_p, C.c_uint, C.c_uint]
x.XkbLockModifiers.argtypes = [C.c_void_p, C.c_uint, C.c_uint, C.c_uint]
x.XSync.argtypes = [C.c_void_p, C.c_int]
x.XkbGetState.argtypes = [C.c_void_p, C.c_uint, C.c_void_p]
x.XDefaultRootWindow.argtypes = [C.c_void_p]
x.XDefaultRootWindow.restype = C.c_ulong
x.XTranslateCoordinates.argtypes = [C.c_void_p, C.c_ulong, C.c_ulong, C.c_int, C.c_int,
                                   C.POINTER(C.c_int), C.POINTER(C.c_int), C.POINTER(C.c_ulong)]
xt.XTestFakeMotionEvent.argtypes = [C.c_void_p, C.c_int, C.c_int, C.c_int, C.c_ulong]
xt.XTestFakeButtonEvent.argtypes = [C.c_void_p, C.c_uint, C.c_int, C.c_ulong]


def xkb_group():
    # Witness the server state independently of the GDK effective event group
    # and the production layout helper. The first byte in XkbStateRec is group.
    snapshot = (C.c_ubyte * 32)()
    assert x.XkbGetState(ptr, DEV, C.byref(snapshot)) == 0
    return snapshot[0]


class NativeMixed(TypingCycles):
    def __init__(self):
        super().__init__()
        self.last_event = None
        self.evidence = []

    def key_pressed(self, controller, keyval, keycode, modifiers):
        self.last_event = dict(code=keycode, keysym=Gdk.keyval_name(keyval),
                               text=chr(u) if (u := Gdk.keyval_to_unicode(keyval)) else "",
                               group=controller.get_group())
        return super().key_pressed(controller, keyval, keycode, modifiers)

    def chord(self, label):
        # GTK can defer queued XTest events while redrawing the keyboard.
        # Wait for actual press/release delivery before judging a native chord.
        keys = self.chord_codes(label)
        receipts = {(key, down): self.received.get((key, down), 0)
                    for key in keys for down in (True, False)}
        yield from super().chord(label)
        for _ in range(100):
            if all(self.received.get(event, 0) > prior for event, prior in receipts.items()):
                yield from self.wait_for_typing_reply()
                return
            yield
        raise AssertionError(("undelivered keyboard input", label, self.last_event))

    @staticmethod
    def os_layout(layout):
        group = 1 if layout == "RU" else 0
        assert x.XkbLockGroup(ptr, DEV, group)
        x.XSync(ptr, False)
        for _ in range(3):
            yield
        assert xkb_group() == group, ("XKB group did not switch", layout, group, xkb_group())

    def click_card(self, card):
        # A rebuilt lesson can be mapped before its final allocation has been
        # painted. Witness the native pointer hover at the current allocation,
        # then wait for GTK's actual clicked signal instead of counting sleeps.
        clicked = False
        def activated(_button):
            nonlocal clicked
            clicked = True
        handler = card.connect("clicked", activated)
        last_position = None
        hover_frames = 0
        try:
            for _ in range(120):
                assert card.get_mapped() and card.is_sensitive(), "pointer target is unavailable"
                center = Graphene.Point().init(card.get_width() / 2, card.get_height() / 2)
                ok, point = card.compute_point(self.window, center)
                assert ok, "card has no position in the application window"
                xid = GdkX11.X11Surface.get_xid(self.window.get_surface())
                xx, yy, child = C.c_int(), C.c_int(), C.c_ulong()
                assert x.XTranslateCoordinates(ptr, xid, x.XDefaultRootWindow(ptr), int(point.x), int(point.y),
                                               C.byref(xx), C.byref(yy), C.byref(child))
                assert xt.XTestFakeMotionEvent(ptr, -1, xx.value, yy.value, 0)
                x.XSync(ptr, False)
                yield
                picked = self.window.pick(point.x, point.y, Gtk.PickFlags.DEFAULT)
                target = picked is card or picked is not None and picked.is_ancestor(card)
                position = (xx.value, yy.value, card.get_width(), card.get_height())
                hovering = bool(card.get_state_flags() & Gtk.StateFlags.PRELIGHT)
                hover_frames = hover_frames + 1 if target and hovering and position == last_position else 0
                last_position = position
                if hover_frames >= 3:
                    break
            else:
                raise AssertionError(("pointer never reached stable button", card.get_label(), last_position,
                                      self.window.get_focus(), card.get_state_flags()))
            assert xt.XTestFakeButtonEvent(ptr, 1, 1, 0)
            assert xt.XTestFakeButtonEvent(ptr, 1, 0, 0)
            x.XSync(ptr, False)
            for _ in range(160):
                if clicked:
                    break
                yield
            assert clicked, ("native click was not activated", card.get_label(), last_position,
                             self.window.get_focus(), self.mode, self.workout)
            yield from self.wait_for_typing_reply()
        finally:
            if card.handler_is_connected(handler):
                card.disconnect(handler)

    def choose(self, mode, layout=None, pointer=False):
        if self.workout:
            yield from self.chord("F10")
            assert self.result_kind == "typing"
        if self.result_kind or self.mode != "typing":
            yield from self.chord("Alt+2")
        if self.typing_section != "free":
            self.typing_catalog_tabs["free"].grab_focus()
            yield from self.chord("Enter")
        b = self.typing_rows.get(mode)
        if layout:
            # Move focus with the *other* layout. Then switch OS group right
            # before activation, with no letter event to refresh the app's cache.
            yield from self.os_layout("RU" if layout == "EN" else "EN")
        # Find the real card via the keyboard chain, then use an actual activation
        # (Space or native mouse) rather than invoking its application handler.
        if b is None:
            assert not pointer and self.typing_pick.get_parent() is None
            self.typing_pick.set_selected(self.typing_indexes[mode])
        else:
            modes = self.typing_section_modes["free"]
            tab_stops = len(modes) + sum(mode in self.true_type_buttons for mode in modes) + 20
            for _ in range(tab_stops):
                if self.window.get_focus() is b:
                    break
                yield from self.chord("Tab")
            assert self.window.get_focus() is b, (mode, self.window.get_focus())
        old_layout = self.layout
        if layout:
            yield from self.os_layout(layout)
        self.last_event = None
        if pointer:
            yield from self.click_card(b)
        else:
            yield from self.chord("Space" if b else "F5")
        for _ in range(30):
            if self.workout == "typing":
                break
            yield
        assert self.workout == "typing" and self.state["mode"] == mode, (mode, self.state)
        assert self.state["progressDone"] == 0 and self.typing_progress.get_mapped()
        if layout:
            keyboard = self.window.get_display().get_default_seat().get_keyboard()
            get_index = getattr(keyboard, "get_active_layout_index", None)
            activation = "pointer" if pointer else "Space" if b else "F5"
            row = dict(case="start-layout", mode=mode, activation=activation,
                       wanted=layout, cached_before_switch=old_layout, xkb_group=xkb_group(),
                       gtk=".".join(str(v()) for v in (Gtk.get_major_version, Gtk.get_minor_version, Gtk.get_micro_version)),
                       gdk_active=get_index() if get_index else None, activation_key=self.last_event,
                       app_layout=self.layout, exercise_layout=self.state["wantedLayout"])
            print("GTK start layout: " + json.dumps(row, ensure_ascii=False), flush=True)
            keysym = "space" if activation == "Space" else activation
            assert self.last_event is None if pointer else self.last_event["keysym"] == keysym, row
            assert row["xkb_group"] == (layout == "RU"), row
            assert row["app_layout"] == row["exercise_layout"] == layout, row
            self.evidence.append(row)

    def check_aids(self, name):
        yield from self.landmark(name)
        code = self.code_view.get_mapped()
        anchor = self.code_view if code else self.typing_tape_frame
        width, height = self.window.get_width(), self.window.get_height()
        widgets = [anchor, self.guide.board, self.typing_controls]
        if self.library["showHands"]:
            widgets.extend(self.guide.hands.values())
        edges = []
        print("Typing width", name, "body", self.body.get_width(), "page", self.page.get_width(),
              "guide", self.guide.guide_width, "panel minimum",
              self.guide.panel.measure(Gtk.Orientation.HORIZONTAL, -1)[0], "panel viewport",
              self.guide.panel.get_parent().get_width(), "layout", self._layout_signature, flush=True)
        for widget in widgets:
            found, box = widget.compute_bounds(self.window)
            x, y = box.get_x(), box.get_y()
            right, bottom = x + box.get_width(), y + box.get_height()
            edges.append((round(x), round(y), round(right), round(bottom)))
            assert found and widget.get_mapped() and x < right and y < bottom
            assert -1 <= x and -1 <= y and right <= width + 1 and bottom <= height + 1, (
                name, width, height, edges, self.body.get_height(), self.ui_scale.factor)
        assert edges[0][3] < edges[1][1] and edges[1][3] < edges[2][1], edges
        assert self.window.get_focus() is self.typing_hero
        print("Typing aids", name, width, height, round(self.ui_scale.factor, 3), edges, flush=True)
        return edges

    def type_guided_character(self):
        # Plain text uses the displayed key and its sided Shift, not expectedKeys.
        before = self.state
        key = "+".join(filter(None, (before["modifier"], before["key"])))
        assert before["key"], before["expected"]
        yield from self.chord(key)
        assert self.state["progressDone"] == before["progressDone"] + 1, (key, before["expected"], self.last_event)

    def type_to_layout_change(self, bound):
        initial = self.state["wantedLayout"]
        for _ in range(bound):
            yield from self.type_guided_character()
            if self.state["wantedLayout"] != initial:
                return
        raise AssertionError(("No layout change", initial, bound))

    def type_unit(self):
        s = self.state
        value = s["expected"]
        if s["expectedKind"] == "command":
            assert self.typing_text.command == s["expectedDisplay"] == "⟦" + value + "⟧"
            label = "+".join(target["key"] for target in s["expectedTargets"])
        else:
            # Use exactly the physical position(s) shown. Let XKB produce text.
            label = "+".join(s["expectedKeys"])
        yield from self.chord(label)
        assert self.state["progressDone"] == s["progressDone"] + 1, (value, label, self.last_event, self.state)

    def russian_shared_keys(self):
        yield from self.choose("WordsDigits", layout="RU")
        # Follow one real on-screen Russian word. Do not touch XKB again
        # after activation; the user has not changed layout between letters,
        # the space and the following number.
        letters = ""
        for _ in range(15):
            unit = self.state["expected"]
            if self.state["expectedKeys"] == ["Space"]:
                break
            assert self.state["expectedKind"] == "text" and self.state["wantedLayout"] == "RU"
            assert len(unit) == 1 and ("а" <= unit.lower() <= "я" or unit.lower() == "ё"), unit
            yield from self.type_unit()
            letters += unit
        assert letters and self.state["expectedKeys"] == ["Space"] and xkb_group() == 1
        assert self.layout == "RU" and self.layout_chips["RU"].has_css_class("active")
        yield from self.landmark("09a-ru-before-space")
        before = self.state["progressDone"]
        yield from self.chord("Space")
        assert self.last_event["text"] == " ", self.last_event
        event = self.last_event.copy()
        assert self.state["progressDone"] == before + 1 and xkb_group() == 1, (event, self.state)
        assert self.layout == "RU" and self.layout_chips["RU"].has_css_class("active"), (letters, event, self.layout)
        assert not self.layout_chips["EN"].has_css_class("active")
        assert self.state["wantedLayout"] == "RU" and self.state["expected"].isdecimal()
        assert "Смените раскладку" not in self.typing_detail.get_label(), self.typing_detail.get_label()
        yield from self.landmark("09b-ru-after-space-no-layout-change")
        yield from self.type_unit()
        assert self.layout == "RU" and xkb_group() == 1
        row = dict(case="ru-word-space-digit", word=letters, before=before, after=before+1,
                   server_group=xkb_group(), activation_key=event, app_layout=self.layout)
        print("GTK shared key: " + json.dumps(row, ensure_ascii=False), flush=True)
        self.evidence.append(row)

    def exercise(self):
        self.focus_window()
        yield from self.os_layout("EN")
        assert self.mode == "dashboard"
        yield from self.chord("Alt+2")
        assert self.mode == "typing"
        self.typing_catalog_tabs["free"].grab_focus()
        yield from self.chord("Space")
        required = ("Bilingual", "BilingualDigits", "BilingualSymbols")
        assert all(key in self.typing_rows and self.typing_rows[key].get_visible() for key in required)
        assert self.RETIRED_TYPING_MODES.isdisjoint(self.typing_rows)
        yield from self.landmark("09-compact-mode-list")
        yield from self.russian_shared_keys()
        if os.environ.get("TOUCH_TYPING_QA_MIXED_BASE") == "1":
            (out / "mixed-native-base-results.json").write_text(json.dumps(self.evidence, ensure_ascii=False, indent=2))
            return

        # Start on EN and switch the real OS layout with the exercise.
        yield from self.choose("WordsDigits", layout="EN")
        assert not self.guide.board.get_mapped()
        yield from self.chord("F4")
        assert self.guide.board.get_mapped()
        witnessed = set()
        for i in range(60):
            target = self.state["wantedLayout"]
            assert self.state["expectedKind"] == "text"
            yield from self.os_layout(target)
            if target not in witnessed and target == "RU":
                done = self.state["progressDone"], self.state["errors"]
                hands = self.library["showHands"]
                first = yield from self.check_aids("11-mixed-cyrillic")
                yield from self.chord("F7")
                assert self.library["showHands"] != hands
                second = yield from self.check_aids("11-mixed-toggle-hands")
                assert first[0] == second[0], "showing hands must not move the text"
                yield from self.chord("F7")
                assert self.library["showHands"] == hands
                assert done == (self.state["progressDone"], self.state["errors"])
            witnessed.add(target)
            yield from self.type_unit()
            if i > 12 and witnessed == {"RU", "EN"}:
                break
        assert witnessed == {"RU", "EN"}
        self.evidence.append(dict(case="mixed-layout-alternation", actions=self.state["progressDone"],
                                  targets=sorted(witnessed), errors=self.state["errors"]))

        # NumLock off: keypad navigation is not a typed digit. Turn it on and
        # use the same key; report the GDK key symbols that were actually delivered.
        yield from self.choose("Digits")
        assert x.XkbLockModifiers(ptr, DEV, 1 << 4, 0)
        x.XSync(ptr, False)
        digit = self.state["expected"]
        yield from self.chord("NumPad" + digit)
        event_off = self.last_event.copy()
        assert self.state["progressDone"] == 0 and event_off["text"] != digit, event_off
        yield from self.chord("NumLock")
        yield from self.chord("NumPad" + digit)
        event_on = self.last_event.copy()
        assert self.state["progressDone"] == 1 and event_on["text"] == digit, event_on
        self.evidence.append(dict(case="numpad-numlock", expected=digit, off=event_off, on=event_on))

        for layout, sign, wrong in (("RU","№","#"),("EN","#","№")):
            yield from self.choose("TopRow", layout=layout)
            for _ in range(20):
                if self.state["expected"] == sign:
                    break
                yield from self.type_unit()
            s = self.state
            assert s["expected"] == sign and s["expectedKeys"][-1] == "3"
            # Same hardware position, opposite OS group produces actual wrong text.
            yield from self.os_layout("EN" if layout == "RU" else "RU")
            yield from self.chord("Shift+3")
            event_wrong = self.last_event.copy()
            assert self.state["progressDone"] == s["progressDone"] and event_wrong["text"] == wrong, (s, event_wrong)
            yield from self.os_layout(layout)
            yield from self.wait_for_error_recovery()
            yield from self.type_unit()
            assert self.last_event["text"] == sign
            self.evidence.append(dict(case="shift-3", layout=layout, wrong=event_wrong, right=self.last_event.copy()))
        # Cover switching the other way immediately before Space on older GDK:
        # the Space event itself may still report a single effective group 0.
        yield from self.choose("Bilingual", layout="RU", pointer=True)

        # On the same native RU layout the standalone shortcut trainer
        # highlights the physical V target and accepts only the required Ctrl.
        yield from self.chord("Esc")
        yield from self.chord("Esc")
        self.navigate("shortcuts")
        self.set_group("edit-paste")
        yield from self.chord("F5")
        cells = self.guide.board.cells
        assert "м" in cells["V"][0].get_label().lower() and "и" in cells["B"][0].get_label().lower()
        assert cells["V"][0].has_css_class("target") and cells["RCtrl"][0].has_css_class("target")
        assert not cells["B"][0].has_css_class("target")
        assert self.guide.board.has_css_class("monochrome")
        yield from self.chord("LCtrl+V")
        assert self.state["solved"] == 0 and self.state["score"]["count"] == 1
        yield from self.chord("RCtrl+B")
        assert self.state["solved"] == 0 and self.state["score"]["count"] == 2
        yield from self.landmark("12-ctrl-v-not-b-russian")
        mapped, board = self.guide.board.compute_bounds(self.window)
        assert mapped and board.get_y() + board.get_height() <= self.window.get_height(), board
        yield from self.chord("RCtrl+V")
        assert self.state["solved"] == 1
        self.evidence.append(dict(case="right-ctrl-v-russian", physical=self.last_event.copy(),
                                  after=self.state["solved"]))
        (out / "mixed-native-results.json").write_text(json.dumps(self.evidence, ensure_ascii=False, indent=2))
        print("PASS GTK/XTest: native mixed RU/EN, physical Ctrl+V, NumLock off/on, RU № and EN #.", flush=True)


if __name__ == "__main__":
    root = Path(os.environ["TOUCH_TYPING_QA_DATA_ROOT"]) / "mixed-ordinary-profile"
    root.mkdir(parents=True, exist_ok=False)
    os.environ["XDG_DATA_HOME"] = str(root)
    config = ["-rules", "base", "-model", "pc105"] if os.environ.get("TOUCH_TYPING_QA_MIXED_BASE") == "1" else []
    subprocess.run(["setxkbmap", *config, "-layout", "us,ru", "-option", ""], check=True)
    app = NativeMixed()
    code = app.run([])
    raise SystemExit(1 if app.smoke_failure else code)
