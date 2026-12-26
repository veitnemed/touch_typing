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
    yield from app.chord("Alt+2")
    yield from app.activate_button(app.typing_catalog_tabs["free"])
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
        match = re.search("«(.*?)»", state()["task"], re.DOTALL)
        assert match is not None, state()["task"]
        return match.group(1)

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
        assert state()["task"] in view.mixed_instruction.get_label(), view.mixed_instruction.get_label()
        for widget in (view.mixed_goal, view.mixed_phase, view.mixed_instruction, view.editor):
            visible(widget)
        assert not view.task.get_visible(), "do not duplicate the large mixed goal in bottom bar"

    def type_text(value):
        layout = None
        for char in value:
            if char.isalpha():
                wanted = "RU" if char.lower() in RU else "EN"
                if wanted != layout:
                    yield from app.os_layout(wanted)
                    layout = wanted
            if char == " ":
                label = "Space"
            elif char == "\n":
                label = "Enter"
            elif char in "!?":
                label = "LShift+" + ("1" if char == "!" else ("7" if layout == "RU" else "/"))
            else:
                key = RU.get(char.lower(), char.upper()) if layout == "RU" else char.upper()
                label = ("LShift+" if char.isupper() else "") + key
            yield from app.chord(label)

    def caret_to(position):
        for _ in range(len(doc()["text"]) + 4):
            if target()["stage"] != 1 or doc()["caret"] == position:
                return
            yield from app.chord("Right" if doc()["caret"] < position else "Left")
        raise AssertionError(("caret target unreachable", doc(), position))

    def capture(name):
        # Wait for the next layout and paint, then check actual widget geometry.
        for _ in range(7):
            yield
        stage_display()
        verify_document()
        yield from app.landmark(name)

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
    image100 = (out / "navigation-switch-typing-1440-100.png").read_bytes()
    image125 = (out / "navigation-switch-typing-1440-125.png").read_bytes()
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
    for _ in range(20):
        assert not state()["finished"] and target()["stage"] == 0
        before = state()["solved"]
        initial = fragment()
        assert doc()["text"] == ""
        assert initial and any(c.isupper() for c in initial)
        language = "RU" if any(c.lower() in RU for c in initial) else "EN"
        witnessed.add(language)
        if before == 0:
            errors = state()["errors"]
            yield from app.os_layout("EN")
            assert native_focus() == xid and app.window.get_focus() is view.editor, "focus lost during XKB switch"
            yield from app.chord("X")  # lower-case wrong first symbol
            assert state()["errors"] == errors and doc()["text"] == ""
        yield from type_text(initial)
        assert target()["stage"] == 1 and state()["solved"] == before
        verify_document(initial)
        assert focus_tag.get_property("background-set")
        a, b = target()["start"], target()["end"]
        assert 0 <= a < len(initial)
        assert view.buffer.get_iter_at_offset(a).has_tag(focus_tag)
        kind = target()["kind"]
        if "target" not in witnessed:
            yield from capture("navigation-switch-reaction-720")
            witnessed.add("target")
        if target()["exam"] and "exam" not in witnessed:
            assert not state()["hint"]
            yield from app.chord("Esc")
            assert state()["paused"]
            yield from app.landmark("navigation-switch-exam-pause-720")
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
        if "continuation" not in witnessed:
            yield from capture("navigation-switch-continuation-720")
            witnessed.add("continuation")
        if doc()["caret"] != len(expected) or doc()["anchor"] != len(expected):
            yield from app.chord("LCtrl+End")
            assert doc()["anchor"] == doc()["caret"] == len(expected), doc()
        # Verify the same document is being extended before the final
        # keystroke (which automatically replaces it with the next exercise).
        yield from type_text(tail[:-1])
        verify_document(expected + tail[:-1])
        yield from type_text(tail[-1:])
        assert state()["solved"] == before + 1, state()
        if before == 0 and not state()["finished"]:
            yield from capture("navigation-switch-next-document-720")
        witnessed.add(kind)

    assert state()["finished"] and state()["solved"] == 20
    assert {"EN","RU","cursor","selection","text","partial","exam"} <= witnessed, witnessed
    report = state()["report"]["navigation"]
    assert report["switches"] == 40 and report["typedCharacters"] > 0
    assert report["edits"] > 0 and report["typingErrors"] == 0
    yield from app.landmark("navigation-switch-result-720")
    yield from app.chord("Esc")
    assert app.mode == "typing" and app.selection is None
    yield from ExamWindow.resize_window(app, *app.window_size)
    yield from app.os_layout("EN")
    print("PASS native navigation-switch: real Shift, RU/EN, three stages, target/selection, edits, 20 goals, actual 125%, compact", flush=True)
