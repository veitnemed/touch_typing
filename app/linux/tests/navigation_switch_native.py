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
    # Exercise the visible selector even when saved practice and OS layouts differ.
    yield from app.activate_button(app.navigation_language_buttons[language])
    assert app.navigation_language_buttons[language].get_active()
    assert app.practice_language_buttons[language].get_active()
    assert app.practice_layout() == language
    yield from app.landmark("navigation-language-catalog-" + language)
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
        phase = {"typing": "ПРОДОЛЖЕНИЕ", "cursor": "НАВИГАЦИЯ",
                 "selection": "ВЫДЕЛЕНИЕ", "text": "ПРАВКА"}[target()["kind"]]
        assert view.mixed_phase.get_label().startswith(phase), view.mixed_phase.get_label()
        assert target()["sessionLayout"] == language
        assert view.nav_layout_hint.get_mapped()
        assert view.nav_caret_marker.get_mapped()
        assert not view.editor.get_cursor_visible(), "native caret doubles the steady practice caret"
        if target()["kind"] == "typing":
            assert target()["stage"] == 2 and target()["inputLayout"] == language
            at_end = doc()["caret"] == doc()["anchor"] == len(doc()["text"])
            if at_end and target()["typingRemaining"]:
                assert any(label.get_mapped() for label in view.nav_ghost_labels)
            elif target()["typingRemaining"]:
                assert view.mixed_instruction.get_mapped()
                assert "Конец текста" in view.mixed_instruction.get_label()
                # Far destinations need the line cue until the actual caret
                # moves there; nearby destinations also display the overlay.
        elif target()["kind"] == "cursor":
            assert target()["stage"] == 1
            if not view.nav_target_marker.get_mapped():
                assert "Строка" in view.mixed_instruction.get_label()
        for widget in (view.mixed_goal, view.mixed_phase, view.scroller, view.nav_caret_marker):
            visible(widget)
        assert view.editor.get_mapped()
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

    def motion(key):
        before = state()["errors"]
        yield from app.chord(key)
        assert state()["errors"] == before, ("invalid native movement", key, doc(), target(), state()["feedback"])

    def caret_to(position, stage=1):
        solved = state()["solved"]
        for _ in range(len(doc()["text"]) + 4):
            if state()["solved"] != solved or target()["stage"] != stage or doc()["caret"] == position:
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
            yield from motion(key)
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
        # A marker can be mapped again before GTK allocates its new size after zoom.
        marker = view.nav_caret_marker
        yield from app.until(lambda: marker.get_mapped() and marker.get_width() > 0 and marker.get_height() > 0,
                             "actual caret not allocated")
        stage_display()
        verify_document()
        yield from app.landmark(evidence(name))

    yield from ExamWindow.resize_window(app, 1440, 900)
    app.ui_scale.set_percent(100)
    for _ in range(15):
        yield
    assert abs(app.ui_scale.factor - 1) < .02, app.ui_scale.factor
    assert target()["kind"] == "cursor" and target()["stage"] == 1
    assert doc()["text"].count("\n") >= 8 and len(doc()["text"]) >= 160
    yield from capture("navigation-switch-ready-1440-100")
    assert view.nav_target_marker.get_mapped(), "initial target must be visible"
    app.ui_scale.set_percent(125)
    for _ in range(15):
        yield
    assert abs(app.ui_scale.factor - 1.25) < .02, app.ui_scale.factor
    yield from capture("navigation-switch-ready-1440-125")
    assert view.nav_target_marker.get_mapped(), "initial target missing at 125%"
    image100 = (out / (evidence("navigation-switch-ready-1440-100") + ".png")).read_bytes()
    image125 = (out / (evidence("navigation-switch-ready-1440-125") + ".png")).read_bytes()
    assert sha256(image100).digest() != sha256(image125).digest(), "real 125% render is identical"
    app.ui_scale.set_percent(100)
    yield from ExamWindow.resize_window(app, 720, 600)
    for _ in range(15):
        yield
    assert .73 <= app.ui_scale.factor <= .77, app.ui_scale.factor
    yield from capture("navigation-switch-ready-720")
    assert view.nav_target_marker.get_mapped(), "initial compact target missing"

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

    witnessed = {language}
    expected_document = doc()["text"]
    original_document = expected_document
    counts = {"text": 0, "selection": 0, "cursor": 0, "typing": 0}
    replacement_chars = 0
    appended_chars = 0
    initial_state = (doc()["text"], doc()["caret"], doc()["anchor"], state()["solved"], state()["errors"])
    yield from app.until(lambda: view.nav_layout_hint.has_css_class("switch-needed"), "initial layout mismatch missing")
    yield from app.chord("LSuper+Space")
    assert (doc()["text"], doc()["caret"], doc()["anchor"], state()["solved"], state()["errors"]) == initial_state
    yield from app.os_layout(language)
    yield from app.until(lambda: not view.nav_layout_hint.has_css_class("switch-needed"), "layout chip did not recover")
    assert app.selection is view and native_focus() == xid
    assert app.window.get_focus() is view.editor
    assert (doc()["text"], doc()["caret"], doc()["anchor"], state()["solved"], state()["errors"]) == initial_state

    for index in range(20):
        assert not state()["finished"] and target()["stage"] == 1
        before = state()["solved"]
        assert before == index and doc()["text"] == expected_document
        verify_document(expected_document)
        kind = target()["kind"]
        assert kind in ("cursor", "selection", "text"), target()
        counts[kind] += 1
        a, b = target()["start"], target()["end"]
        assert 0 <= a <= b <= len(expected_document)
        mark_a, mark_b = doc().get("focusStart", -1), doc().get("focusEnd", -1)
        if 0 <= mark_a < mark_b <= len(expected_document):
            assert view.buffer.get_iter_at_offset(mark_a).has_tag(focus_tag)
        else:
            assert kind == "cursor" and a == b
        current_line = expected_document.count("\n", 0, doc()["caret"])
        if expected_document.count("\n", 0, a) != current_line and "vertical-target" not in witnessed:
            yield from capture("navigation-switch-multiline-target-720")
            witnessed.add("vertical-target")
        if target()["exam"] and "exam" not in witnessed:
            assert not state()["hint"]
            yield from app.chord("Esc")
            assert state()["paused"]
            yield from app.landmark(evidence("navigation-switch-exam-pause-720"))
            yield from app.chord("Enter")
            assert not state()["paused"] and not state()["hint"]
            witnessed.add("exam")

        if kind == "text":
            original = expected_document[a:b]
            replacement = target()["replacementText"]
            assert original and replacement and original.casefold() != replacement.casefold()
            assert target()["targetText"] == original
            assert original in view.mixed_instruction.get_label()
            assert replacement in view.mixed_instruction.get_label()
        if index in (0, 6):
            assert kind == "cursor" and state()["task"] in view.mixed_instruction.get_label()
            direction, key = ("влево", "Home") if index == 0 else ("вправо", "End")
            assert direction in state()["task"]
            assert current_line == expected_document.count("\n", 0, a)
            yield from motion(key)
            assert doc()["caret"] == doc()["anchor"] == a and target()["stage"] == 2
        else:
            yield from caret_to(a)
        if kind == "cursor":
            if state()["solved"] == before and target()["stage"] == 1 and doc()["anchor"] != doc()["caret"]:
                yield from motion("Right" if doc()["caret"] < len(expected_document) else "Left")
                yield from caret_to(a)
            # A cursor target may immediately finish, or open a short append.
            assert state()["solved"] == before + 1 or target()["stage"] == 2
        else:
            assert state()["solved"] == before and target()["stage"] == 1 and doc()["caret"] == a
            assert b > a
            if doc()["anchor"] != a:
                # A previous completed selection can remain selected.
                # Collapse via actual navigation, then return to the start.
                yield from motion("Right" if doc()["caret"] < len(expected_document) else "Left")
                yield from caret_to(a)
                assert doc()["anchor"] == doc()["caret"] == a
            for selection_index in range(b-a):
                yield from motion("LShift+Right")
                if selection_index == 0 and b-a > 1 and "partial" not in witnessed:
                    file = doc()
                    assert file["anchor"] == a and file["caret"] == a + 1
                    assert view.buffer.get_iter_at_offset(a).has_tag(selection_tag)
                    assert view.buffer.get_iter_at_offset(a+1).has_tag(focus_tag)
                    yield from capture("navigation-switch-selection-partial-720")
                    witnessed.add("partial")
            if kind == "text":
                assert state()["solved"] == before and target()["stage"] == 1
                assert sorted((doc()["anchor"], doc()["caret"])) == [a,b]
                if "edit" not in witnessed:
                    yield from capture("navigation-switch-edit-selected-720")
                    # An invalid verification must not modify the document.
                    yield from app.chord("Enter")
                    assert state()["solved"] == before and state().get("wrong"), state()
                    assert doc()["text"] == expected_document
                    assert sorted((doc()["anchor"], doc()["caret"])) == [a,b]
                    yield from capture("navigation-switch-edit-wrong-720")
                    # Actual XKB change during a selected edit: same session,
                    # text, range, and physical input recovered without click.
                    selected = (doc()["text"], doc()["anchor"], doc()["caret"], state()["errors"])
                    yield from app.os_layout(opposite)
                    yield from app.until(lambda: view.nav_layout_hint.has_css_class("switch-needed"), "edit layout mismatch missing")
                    yield from app.chord("LSuper+Space")
                    yield from app.os_layout(language)
                    yield from app.until(lambda: not view.nav_layout_hint.has_css_class("switch-needed"), "edit layout did not recover")
                    assert (doc()["text"], doc()["anchor"], doc()["caret"], state()["errors"]) == selected
                    assert app.selection is view and app.window.get_focus() is view.editor
                yield from type_text(replacement)
                expected_document = expected_document[:a] + replacement + expected_document[b:]
                replacement_chars += len(replacement)
                verify_document(expected_document)
                if "edit" not in witnessed:
                    yield from capture("navigation-switch-edit-correct-720")
                yield from app.chord("Enter")
                witnessed.add("edit")

        if state()["solved"] == before:
            assert target()["stage"] == 2 and target()["kind"] == "typing", state()
            counts["typing"] += 1
            tail = target()["typingText"]
            assert tail and target()["typingRemaining"] == tail and len(tail) <= 32
            assert target()["typingDocument"] == expected_document + tail
            verify_document(expected_document)
            if "continuation" not in witnessed:
                yield from capture("navigation-switch-append-destination-720")
            if doc()["caret"] != len(expected_document) or doc()["anchor"] != len(expected_document):
                yield from caret_to(len(expected_document), stage=2)
                if doc()["anchor"] != doc()["caret"]:
                    yield from motion("End")
            assert doc()["anchor"] == doc()["caret"] == len(expected_document), doc()
            if "continuation" not in witnessed:
                yield from capture("navigation-switch-append-ready-720")
                witnessed.add("continuation")
            yield from type_text(tail[:-1])
            verify_document(expected_document + tail[:-1])
            yield from type_text(tail[-1:])
            expected_document += tail
            appended_chars += len(tail)

        assert state()["solved"] == before + 1, state()
        verify_document(expected_document)
        if before in (3, 11) and not state()["finished"]:
            yield from capture("navigation-switch-cumulative-" + str(before+1) + "-720")
        witnessed.add(kind)

    assert state()["finished"] and state()["solved"] == 20
    assert state()["report"]["projects"][-1]["code"] == expected_document
    yield from app.until(lambda: view.panel_scroll.get_mapped() and not view.workspace.get_mapped(),
                         "final result did not replace the editor")
    assert view.panel.get_first_child().get_label() == "Результат тренировки"
    assert {language,"cursor","selection","text","partial","exam","vertical-target","Up","Down","continuation"} <= witnessed, witnessed
    assert counts == {"text": 14, "selection": 3, "cursor": 3, "typing": 4}, counts
    assert expected_document != original_document
    assert expected_document.count("\n") >= 12 and len(expected_document) >= 180, expected_document
    report = state()["report"]["navigation"]
    assert report["switches"] == 8 and report["switchSamples"] == 8
    assert report["typedCharacters"] == replacement_chars + appended_chars, (report, replacement_chars, appended_chars)
    assert report["edits"] == counts["text"] and report["typingErrors"] == 0
    assert report["movementErrors"] == 0 and report["selectionErrors"] == 0
    yield from app.landmark(evidence("navigation-switch-result-720"))
    yield from app.chord("Esc")
    assert app.mode == "typing" and app.selection is None
    yield from ExamWindow.resize_window(app, *app.window_size)
    yield from app.os_layout("EN")
    print("PASS native navigation-switch: real Shift/Up/Down, 14 semantic replacements vs 4 short appends in 20 goals, ready/cumulative document, 125%, compact", flush=True)
