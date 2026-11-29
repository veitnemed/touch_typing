"""The ordinary GTK card, actual input, a live log file and exact recovery."""
import ctypes as C
import json
from test_live_course_cards_x11 import CourseCards
from test_preview2_native import out, ptr, x, xt
from test_terminal_practical import log, terminal
from gi.repository import GdkX11, Graphene


class PracticalJournal(CourseCards):
    def wheel_up(self, desktop):
        ok, pixel = desktop.compute_point(self.window, Graphene.Point().init(120, 80))
        assert ok
        xid = GdkX11.X11Surface.get_xid(self.window.get_surface())
        x.XDefaultRootWindow.argtypes = [C.c_void_p]
        x.XDefaultRootWindow.restype = C.c_ulong
        x.XTranslateCoordinates.argtypes = [C.c_void_p, C.c_ulong, C.c_ulong, C.c_int, C.c_int,
                                            C.POINTER(C.c_int), C.POINTER(C.c_int), C.POINTER(C.c_ulong)]
        xt.XTestFakeMotionEvent.argtypes = [C.c_void_p, C.c_int, C.c_int, C.c_int, C.c_ulong]
        xt.XTestFakeButtonEvent.argtypes = [C.c_void_p, C.c_uint, C.c_int, C.c_ulong]
        sx, sy, child = C.c_int(), C.c_int(), C.c_ulong()
        assert x.XTranslateCoordinates(ptr, xid, x.XDefaultRootWindow(ptr), round(pixel.x), round(pixel.y),
                                       C.byref(sx), C.byref(sy), C.byref(child))
        xt.XTestFakeMotionEvent(ptr, -1, sx.value, sy.value, 0)
        xt.XTestFakeButtonEvent(ptr, 4, 1, 0)
        xt.XTestFakeButtonEvent(ptr, 4, 0, 0)
        x.XFlush(ptr)
        for _ in range(12):
            yield

    def run_command(self, value):
        yield from self.typed({"id": "type-code", "text": value})
        yield from self.chord("Enter")

    def rendered_frame(self, name):
        for _ in range(12):
            yield
        self.capture_widget_png(out / name)

    def exercise(self):
        self.navigate("home")
        for _ in range(24):
            yield
        self.focus_window()
        lesson = yield from self.selected_journal(False)
        assert lesson and lesson.window_only_keys and lesson.state["mission"] == "terminal-practical-incident"
        assert lesson.state["actionLimit"] == 0 and lesson.state["scenarioLength"] == 4
        assert lesson.gesture_tokens == ("grep ERROR app.log",), lesson.gesture_tokens
        initial = log(lesson.state)
        yield from self.rendered_frame("terminal-practical-01-start.png")
        assert lesson.theory_rail.get_mapped() and lesson.theory_button.get_mapped()
        assert lesson.stage.get_allocation().x + lesson.stage.get_width() <= lesson.theory_rail.get_allocation().x
        assert lesson.theory_shell.get_label().endswith("Bash") and "grep" in lesson.theory_why.get_label()
        yield from self.run_command("ls -la / / / / / / / / / / /")
        for _ in range(12):
            yield
        desktop = lesson.desktop
        scroll_key, _, limit, _, focused = desktop._terminal_view
        assert focused and limit > 0, desktop._terminal_view
        yield from self.wheel_up(desktop)
        assert desktop._terminal_scroll[scroll_key][1] > 0
        yield from self.chord("Shift+PageUp")
        assert desktop._terminal_scroll[scroll_key][1] >= 3
        yield from self.rendered_frame("terminal-practical-scrollback.png")
        for _ in range(8):
            if desktop._terminal_scroll[scroll_key][1] == 0:
                break
            yield from self.chord("Shift+PageDown")
        assert desktop._terminal_scroll[scroll_key][1] == 0
        assert lesson.state["solved"] == 0
        yield from self.typed({"id": "type-code", "text": "grep"})
        yield from self.chord("F2")
        assert not lesson.theory_rail.get_mapped() and self.window.get_focus() is lesson.desktop
        assert lesson.state["scene"]["terminalInput"] == "grep" and lesson.state["solved"] == 0
        yield from self.run_command(" ERROR app.log")
        assert lesson.state["solved"] == 1 and log(lesson.state) == initial
        assert not lesson.theory_rail.get_mapped()  # explicit collapse survives the next command
        yield from self.chord("F2")
        assert lesson.theory_rail.get_mapped() and "-f" in lesson.theory_why.get_label()
        yield from self.rendered_frame("terminal-practical-follow-theory.png")
        old_id = terminal(lesson.state)["output"][-1].split()[1]
        yield from self.run_command("tail -f app.log")
        assert lesson.state["solved"] == 2 and terminal(lesson.state)["followingLog"]
        assert not lesson.theory_rail.get_mapped() and not lesson.theory_button.get_mapped()
        for _ in range(300):
            if log(lesson.state) != initial:
                break
            yield
        assert log(lesson.state) != initial
        yield from self.chord("F8")
        expected = log(lesson.state)
        assert lesson.state["paused"] and terminal(lesson.state)["followingLog"]
        yield from self.chord("Space")
        assert lesson.state["solved"] == 2 and terminal(lesson.state)["followingLog"]
        assert log(lesson.state).startswith(expected)
        for _ in range(300):
            if terminal(lesson.state)["logIncidentArrived"]:
                break
            yield
        assert terminal(lesson.state)["logIncidentArrived"]
        fresh = next(line for line in log(lesson.state).splitlines()[len(initial.splitlines()):] if line.startswith("ERROR "))
        yield from self.rendered_frame("terminal-practical-02-live-log.png")
        yield from self.video_hold("После паузы в журнал поступила новая ошибка")
        yield from self.chord("Ctrl+C")
        assert lesson.state["solved"] == 3 and not terminal(lesson.state)["followingLog"]
        assert terminal(lesson.state)["output"][-1] == "^C" and lesson.gesture_tokens == ("grep [ID] app.log",)
        yield from self.rendered_frame("terminal-practical-03-interrupted.png")
        yield from self.video_hold("Ctrl+C остановил просмотр, приглашение вернулось")
        yield from self.run_command(f"grep {old_id} app.log")
        assert lesson.state["solved"] == 3 and "новой строки ERROR" in lesson.state["status"]
        new_id = fresh.split()[1]
        assert lesson.theory_rail.get_mapped() and new_id not in lesson.theory_why.get_label() + lesson.theory_observe.get_label()
        yield from self.run_command(f"grep {new_id} app.log")
        assert lesson.state["solved"] == 4 and lesson.state["finished"]
        assert terminal(lesson.state)["output"][-2:] == [f"INFO {new_id} started", fresh]
        yield from self.rendered_frame("terminal-practical-04-result.png")
        (out / "terminal-practical-witness.json").write_text(json.dumps(dict(
            old_id=old_id, new_id=new_id, result=terminal(lesson.state)["output"][-2:], solved=4,
            real_entry="Live → Терминал → Настроить → Найти новый сбой", backend="GTK X11"), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        yield from self.video_hold("Разобран реальный ID новой ошибки, без серии пустых команд")
        print(f"PASS real GTK selected Terminal: native keys, live append, pause, Ctrl+C, {new_id}, 4/4", flush=True)


if __name__ == "__main__":
    app = PracticalJournal()
    code = app.run([])
    raise SystemExit(1 if app.smoke_failure else code)
