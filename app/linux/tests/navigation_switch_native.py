"""Native X11 exercise for the navigation-switch course, invoked by TrueTypeWindow.

All learner actions are real XTest chords. Engine state is read only as an
oracle for exact text/caret/selection and progression; no state is injected.
"""
import ctypes as C
import re
from hashlib import sha256

from test_exams_native import ExamWindow
from gi.repository import GdkX11
from test_typing_mixed_native import out, ptr, x

RU = dict(zip("йцукенгшщзхъфывапролджэячсмитьбюё", "QWERTYUIOP[]ASDFGHJKL;'ZXCVBNM,.`"))


def exercise_navigation_switch(app):
    for language in ("EN", "RU"):
        yield from exercise_single_language(app, language)


def exercise_single_language(app, language):
    yield from app.chord("Alt+2")
    yield from app.activate_button(app.typing_catalog_tabs["free"])
    app.select_typing_language(language)
    for _ in range(7):
        yield
    opposite = "RU" if language == "EN" else "EN"
    yield from app.os_layout(opposite)
    yield from app.activate_button(app.navigation_switch_card)
    view = app.selection
    assert view.state["lessonId"] == "navigation-switch"
    assert view.editor.get_mapped()
    focus_tag = view.buffer.get_tag_table().lookup("navigation-target")
    selection_tag = view.buffer.get_tag_table().lookup("exercise-selection")
    assert focus_tag is not None and selection_tag is not None

    def state():
        return view.state

    def doc():
        return state()["files"][0]

    def target():
        return state()["navigationTarget"]

    def fragment():
        return target()["replacementText"] if target()["stage"] == 1 else target()["typingText"]

    def verify_document(expected=None):
        file = doc()
        buffer = view.editor.get_buffer()
        actual = buffer.get_text(buffer.get_start_iter(), buffer.get_end_iter(), True)
        assert actual == file["text"], (actual, file["text"])
        if expected is not None:
            assert actual == expected, (actual, expected)
        assert buffer.get_iter_at_mark(buffer.get_insert()).get_offset() == file["caret"]
        assert not buffer.get_has_selection(), "trainer selection must stay out of PRIMARY"

    def visible(widget):
        ok, rect = widget.compute_bounds(app.window)
        assert (ok and widget.get_mapped() and rect.get_width() > 0 and rect.get_height() > 0
                and rect.get_x() >= -1 and rect.get_y() >= -1
                and rect.get_x() + rect.get_width() <= app.window.get_width() + 1
                and rect.get_y() + rect.get_height() <= app.window.get_height() + 1), (
                    widget.get_css_classes(), rect, app.window.get_width(), app.window.get_height())

    def stage_display():
        assert view.mixed_goal.get_mapped()
        phase = {0: "ПЕЧАТЬ", 2: "ПРОДОЛЖЕНИЕ"}.get(target()["stage"],
                    {"cursor": "НАВИГАЦИЯ", "selection": "ВЫДЕЛЕНИЕ", "text": "ПРАВКА"}.get(target()["kind"]))
        assert view.mixed_phase.get_label().startswith(phase), view.mixed_phase.get_label()
        assert target()["sessionLayout"] == language
        assert view.nav_layout_hint.get_mapped()
        assert view.nav_caret_marker.get_mapped()
        assert not view.editor.get_cursor_visible(), "native caret doubles the steady practice caret"
        if target()["stage"] in (0, 2):
            assert target()["inputLayout"] == language
            if target()["typingRemaining"]:
                assert any(label.get_mapped() for label in view.nav_ghost_labels)
            if doc()["caret"] != len(doc()["text"]) and target()["typingRemaining"]:
                assert view.nav_destination_marker.get_mapped(), "append destination must be visible"
        elif target()["kind"] == "cursor":
            assert view.nav_target_marker.get_mapped()
        for widget in (view.mixed_goal, view.mixed_phase, view.editor):
            visible(widget)
        assert not view.task.get_visible(), "do not duplicate the large mixed goal in bottom bar"

    def type_text(value):
        mapping = {" ": "Space", "\n": "Enter"}
        for row in app.library["keyboard"]:
            for cap in row:
                for suffix, prefix in (("", ""), ("Shift", "LShift+")):
                    character = cap[language.lower()+suffix]
                    if len(character) == 1 and character not in mapping:
                        mapping[character] = prefix + cap["key"]
        yield from app.os_layout(language)
        for char in value:
            if char.isalpha():
                assert ("RU" if char.lower() in RU else "EN") == language
            assert char in mapping, ("no real physical key", char, language, value)
            yield from app.chord(mapping[char])

    def caret_to(position, stage=1):
        for _ in range(len(doc()["text"]) + 4):
            if target()["stage"] != stage or doc()["caret"] == position:
                return
            file = doc()
            current = file["caret"]
            line = file["text"].count("\n", 0, current)
            wanted_line = file["text"].count("\n", 0, position)
            if line > wanted_line:
                key = "Up"
            elif line < wanted_line:
                key = "Down"
            else:
                key = "Right" if current < position else "Left"
            yield from app.chord(key)
            if key in ("Up", "Down") and doc()["text"] == file["text"]:
                if doc()["text"].count("\n", 0, doc()["caret"]) != line:
                    witnessed.add(key)
        raise AssertionError(("caret target unreachable", doc(), position))

    def evidence(name):
        return name if language == "EN" else name + "-RU"

    def capture(name):
        # Wait for the next layout and paint, then check actual widget geometry.
        for _ in range(7):
            yield
        stage_display()
        verify_document()
        yield from app.landmark(evidence(name))

    yield from ExamWindow.resize_window(app, 1440, 900)
    app.ui_scale.set_percent(100)
    for _ in range(15):
        yield
    assert abs(app.ui_scale.factor - 1) < .02, app.ui_scale.factor
    yield from capture("navigation-switch-typing-1440-100")
    app.ui_scale.set_percent(125)
    for _ in range(15):
        yield
    assert abs(app.ui_scale.factor - 1.25) < .02, app.ui_scale.factor
    yield from capture("navigation-switch-typing-1440-125")
    image100 = (out / (evidence("navigation-switch-typing-1440-100") + ".png")).read_bytes()
    image125 = (out / (evidence("navigation-switch-typing-1440-125") + ".png")).read_bytes()
    assert sha256(image100).digest() != sha256(image125).digest(), "real 125% render is identical"
    app.ui_scale.set_percent(100)
    yield from ExamWindow.resize_window(app, 720, 600)
    for _ in range(15):
        yield
    assert .73 <= app.ui_scale.factor <= .77, app.ui_scale.factor
    yield from capture("navigation-switch-typing-720")

    # The isolated Xvfb has no window manager to restore top-level input
    # focus after allocating/scaling the native window. Observe the actual
    # server focus, restore only that fixture boundary if needed, and then
    # require the application to have retained its own editor focus. Never
    # grab the internal editor here: that would mask a product regression.
    x.XGetInputFocus.argtypes = [C.c_void_p, C.POINTER(C.c_ulong), C.POINTER(C.c_int)]
    xid = GdkX11.X11Surface.get_xid(app.window.get_surface())

    def native_focus():
        focused, revert = C.c_ulong(), C.c_int()
        assert x.XGetInputFocus(ptr, C.byref(focused), C.byref(revert))
        return focused.value

    actual = native_focus()
    print(f"Mixed editor after compact resize: X focus={actual:#x}, expected={xid:#x}, "
          f"GTK active={app.window.is_active()}, editor={app.window.get_focus() is view.editor}", flush=True)
    if actual != xid:
        app.focus_window()
        x.XSync(ptr, False)
    yield from app.until(lambda: native_focus() == xid and app.window.is_active(),
                         "native fixture window did not receive X11 input focus")
    assert app.window.get_focus() is view.editor, ("mixed editor lost internal focus after resize", app.window.get_focus())
    assert not view.state["paused"], "mixed exercise unexpectedly paused after resize"

    witnessed = set()
    expected_document = ""
    for _ in range(20):
        assert not state()["finished"] and target()["stage"] == 0
        before = state()["solved"]
        initial = fragment()
        assert doc()["text"] == expected_document
        assert target()["typingDocument"] == expected_document + initial
        assert target()["typingRemaining"] == initial
        assert initial and any(c.isalpha() for c in initial)
        text_language = "RU" if any(c.lower() in RU for c in initial) else "EN"
        assert text_language == language
        witnessed.add(text_language)
        if before == 0:
            errors = state()["errors"]
            yield from app.os_layout(opposite)
            assert native_focus() == xid and app.window.get_focus() is view.editor, "focus lost during XKB switch"
            yield from app.chord("X")  # lower-case wrong first symbol
            assert state()["errors"] == errors and doc()["text"] == ""
            assert state().get("editorNotice") and not state().get("wrong")
            yield from app.until(lambda: view.nav_layout_hint.has_css_class("switch-needed"), "wrong OS layout not visible")
            # Native XKB change, no focus click: same engine state must survive.
            yield from app.chord("LSuper+Space")
            assert state()["errors"] == errors and doc()["text"] == ""
            yield from app.os_layout(language)
            yield from app.until(lambda: not view.nav_layout_hint.has_css_class("switch-needed"), "layout chip did not recover")
            assert app.selection is view and native_focus() == xid
            assert app.window.get_focus() is view.editor

        yield from type_text(initial)
        assert target()["stage"] == 1 and state()["solved"] == before
        added = initial
        initial = expected_document + added
        verify_document(initial)
        assert focus_tag.get_property("background-set")
        a, b = target()["start"], target()["end"]
        assert 0 <= a <= b <= len(initial)
        mark_a, mark_b = doc().get("focusStart", -1), doc().get("focusEnd", -1)
        if 0 <= mark_a < mark_b <= len(initial):
            assert view.buffer.get_iter_at_offset(mark_a).has_tag(focus_tag)
        else:
            assert target()["kind"] == "cursor" and a == b
            # Exact insertion points, including EOL, need a caret marker,
            # not a misleading highlight of an adjacent character.
            yield from app.until(lambda: view.nav_target_marker.get_mapped(), "exact cursor target hidden")
        current_line = initial.count("\n", 0, doc()["caret"])
        if initial.count("\n", 0, a) != current_line and "vertical-target" not in witnessed:
            yield from capture("navigation-switch-multiline-target-720")
            witnessed.add("vertical-target")
        kind = target()["kind"]
        if "target" not in witnessed:
            yield from capture("navigation-switch-reaction-720")
            witnessed.add("target")
        if target()["exam"] and "exam" not in witnessed:
            assert not state()["hint"]
            yield from app.chord("Esc")
            assert state()["paused"]
            yield from app.landmark(evidence("navigation-switch-exam-pause-720"))
            yield from app.chord("Enter")
            assert not state()["paused"] and not state()["hint"]
            witnessed.add("exam")

        expected = initial
        yield from caret_to(a)
        if kind == "cursor":
            assert target()["stage"] == 2, state()
            if "cursor" not in witnessed:
                yield from capture("navigation-switch-cursor-success-720")
        else:
            assert target()["stage"] == 1 and doc()["caret"] == a
            assert b > a
            for index in range(b-a):
                yield from app.chord("LShift+Right")
                if kind == "selection" and index == 0 and b-a > 1 and "partial" not in witnessed:
                    file = doc()
                    assert file["anchor"] == a and file["caret"] == a + 1
                    assert view.buffer.get_iter_at_offset(a).has_tag(selection_tag)
                    assert view.buffer.get_iter_at_offset(a+1).has_tag(focus_tag)
                    yield from capture("navigation-switch-selection-partial-720")
                    witnessed.add("partial")
            if kind == "text":
                assert target()["stage"] == 1
                replacement = fragment()
                original = initial[a:b]
                assert original and replacement and original.casefold() != replacement.casefold()
                assert original in view.mixed_instruction.get_label()
                assert replacement in view.mixed_instruction.get_label()
                if "edit" not in witnessed:
                    # Intentionally verify the unmodified text: the goal must
                    # stay active and display real corrective feedback.
                    yield from app.chord("Enter")
                    assert target()["stage"] == 1 and state().get("wrong"), state()
                    yield from capture("navigation-switch-edit-wrong-720")
                    # An Enter must not alter the text or the selected range.
                    assert doc()["text"] == initial
                    assert sorted((doc()["anchor"], doc()["caret"])) == [a,b]
                yield from type_text(replacement)
                expected = initial[:a] + replacement + initial[b:]
                verify_document(expected)
                if "edit" not in witnessed:
                    yield from capture("navigation-switch-edit-correct-720")
                yield from app.chord("Enter")
                witnessed.add("edit")
        assert target()["stage"] == 2 and state()["solved"] == before, state()
        verify_document(expected)
        tail = fragment()
        assert tail
        assert target()["typingDocument"] == expected + tail
        if "continuation" not in witnessed:
            yield from capture("navigation-switch-continuation-720")
            witnessed.add("continuation")
        if doc()["caret"] != len(expected) or doc()["anchor"] != len(expected):
            yield from caret_to(len(expected), stage=2)
            if doc()["anchor"] != doc()["caret"]:
                yield from app.chord("End")
            assert doc()["anchor"] == doc()["caret"] == len(expected), doc()
        # The same document remains intact across every completed goal,
        # including the phase/project boundary at goals 4, 8, 12 and 16.
        yield from type_text(tail[:-1])
        verify_document(expected + tail[:-1])
        yield from type_text(tail[-1:])
        assert state()["solved"] == before + 1, state()
        expected_document = expected + tail
        verify_document(expected_document)
        if before in (0, 3, 11) and not state()["finished"]:
            yield from capture("navigation-switch-cumulative-" + str(before+1) + "-720")
        witnessed.add(kind)

    assert state()["finished"] and state()["solved"] == 20
    assert state()["report"]["projects"][-1]["code"] == expected_document
    yield from app.until(lambda: view.panel_scroll.get_mapped() and not view.workspace.get_mapped(),
                         "final result did not replace the editor")
    assert view.panel.get_first_child().get_label() == "Результат тренировки"
    assert {language,"cursor","selection","text","partial","exam","vertical-target","Up","Down"} <= witnessed, witnessed
    assert expected_document.count("\n") >= 10 and len(expected_document) >= 400, expected_document
    report = state()["report"]["navigation"]
    assert report["switches"] == 40 and report["typedCharacters"] > 0
    assert report["edits"] > 0 and report["typingErrors"] == 0
    yield from app.landmark(evidence("navigation-switch-result-720"))
    yield from app.chord("Esc")
    assert app.mode == "typing" and app.selection is None
    yield from ExamWindow.resize_window(app, *app.window_size)
    yield from app.os_layout("EN")
    print("PASS native navigation-switch: real Shift/Up/Down, semantic edits, one cumulative text in 20 goals, actual 125%, compact", flush=True)
