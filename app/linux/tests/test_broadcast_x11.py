"""Exercise the optional story entry through the real GTK interface."""
import copy
import os
import subprocess
from test_field_live_x11 import FieldWindow
from test_field_assignments import guided
from test_preview2_native import QA, x, ptr
from gi.repository import GdkX11

class BroadcastTest(FieldWindow):
    def call(self, operation, **payload):
        if operation == 'selection-start': payload['verifyClock'] = True
        return super().call(operation, **payload)

    def play_chapters(self, view, scale, entire_story):
        for index in range(1, 6 if entire_story else 2):
            last = -1
            previous = ""
            for _ in range(460):
                state = view.state
                story = state["story"]
                assert story["index"] == index
                if story["collected"] != last:
                    last = story["collected"]
                    print("STORY PROGRESS", index, last, story["receipt"], flush=True)
                    yield from self.proof(f"broadcast-{index}-progress-{last}", scale)
                if story["complete"]:
                    status = view.canvas.status.get_label()
                    assert "Глава пройдена" in status, status
                    break
                assert not state["finished"] and not state["paused"]
                if state["app"] == "terminal":
                    line = state.get("hint", "")
                    if "  ↵" not in line:
                        yield from self.chord("F1")
                        line = view.state.get("hint", "")
                    assert "  ↵" in line and previous != line, (line, state["task"], state["feedback"])
                    previous = line
                    yield from self.text_line(view, line.split("  ↵", 1)[0])
                else:
                    strokes = guided(state)
                    assert strokes, (state["task"], state["hint"])
                    yield from self.sequence(*strokes)
                assert not view.state["failed"], (view.state["task"], view.state["feedback"])
            else:
                raise AssertionError(("chapter did not complete", view.state["story"]))
            yield from self.chord("F9" if state["app"] == "terminal" else "Esc")
            assert view.state["paused"]
            yield from self.chord("Right")
            yield from self.chord("Enter")
            yield from self.until(lambda: view.state.get("finished") and view.practice_result_controls)
            back = view.practice_result_controls["catalog"]
            assert back.has_css_class("live-practice-primary")
            yield from self.proof(f"broadcast-{index}-result", scale)
            assert back.grab_focus()
            yield from QA.chord(self, "Enter")
            yield from self.until(lambda: self.mode == "broadcast" and self.broadcast_page.action.get_mapped())
            current = self.broadcast_page.selected
            assert current["index"] == min(index + 1, 5)
            assert self.broadcast_page.serial["finished"] == (index == 5)
            yield from self.proof(f"broadcast-{index}-returned", scale)
            if index < 5 and entire_story:
                assert self.broadcast_page.action.has_focus()
                yield from QA.chord(self, "Enter")
                yield from self.until(lambda: self.mode == "selection-live" and self.selection.state)
                view = self.selection
        print("PASS broadcast six materials each, chapters", index, flush=True)

    def exercise(self):
        scale = int(os.getenv('C1_SCALE', '100'))
        self.ui_scale.set_percent(scale)
        self.focus_window(); self.navigate('home')
        for _ in range(20): yield
        desktop = os.getenv("C1_DESKTOP", "ubuntu")
        if self.lab_desktop_profile() != desktop:
            yield from self.activate(self.live_os_choices[desktop])
            yield from self.until(lambda: self.lab_desktop_profile() == desktop)
        assert self.broadcast_button.get_mapped() and self.aircheck_button.get_mapped()
        yield from self.proof('broadcast-home', scale)
        yield from self.activate(self.broadcast_button)
        yield from self.until(lambda:self.mode == 'broadcast' and self.broadcast_page.action.get_mapped())
        for _ in range(10): yield
        page = self.broadcast_page
        print('BROADCAST SCALE',scale,'fitted',self.ui_scale.factor,flush=True)
        assert len(page.rows) == 5
        assert page.dateline.get_label() == "Чикаго, 18 октября 1984  ·  Вымышленная история"
        assert page.selected and page.action.get_sensitive()
        yield from self.proof('broadcast-story', scale)
        if 0 < sum(c['complete'] for c in page.serial['chapters']) < 5:
            current = page.selected['id']
            previous = next(c for c in page.serial['chapters'] if c.get('complete'))
            yield from self.activate(page.rows[previous['id']])
            assert page.selected['id'] == previous['id'] and page.action.get_label() == 'Повторить главу'
            yield from self.proof('broadcast-previous-selected', scale)
            yield from self.activate(page.rows[current])
            assert page.selected['id'] == current and page.action.get_sensitive()
        ident = page.selected['id']
        assert page.action.grab_focus()
        yield from QA.chord(self, 'Enter')
        yield from self.until(lambda:self.mode == 'selection-live' and self.selection.state)
        assert self.selection.mission_id == ident and self.selection.state.get('story')
        print('STORY LIVE', self.selection.state['story'], flush=True)
        yield from self.proof('broadcast-live',scale)
        original = copy.deepcopy(self.selection.state)
        yield from QA.chord(self, 'F7')
        yield from self.until(lambda:self.selection.demo_active and self.selection.demo_panel.get_mapped())
        assert self.selection.state['session'] == original['session'] and self.selection.state['solved'] == original['solved']
        yield from self.proof('broadcast-f7', scale)
        yield from QA.chord(self, 'F7')
        yield from self.until(lambda:not self.selection.demo_active)
        assert self.selection.state['session'] == original['session'] and self.selection.state['story'] == original['story']
        if os.getenv('C1_TIMER') == '1':
            view = self.selection
            session = view.state['session']
            for _ in range(10):
                if view.state['practice']['running']: break
                yield from self.sequence(*guided(view.state))
            assert view.state['practice']['running'], view.state['practice']
            clocked = view.send('selection-test-clock', milliseconds=600000)
            print('CLOCK RESULT', bool(clocked), view.state.get('finished'), view.state.get('practice'), flush=True)
            yield from self.until(lambda:view.state.get('finished') and view.practice_result_controls)
            extend = view.practice_result_controls.get('extend')
            assert extend and extend.get_label() == 'Ещё 10 минут' and extend.has_css_class('live-practice-primary')
            yield from self.proof('broadcast-timed-result', scale)
            assert extend.grab_focus()
            yield from QA.chord(self, 'Enter')
            yield from self.until(lambda:not view.state.get('finished'))
            assert view.state['session'] == session and view.state['practice']['remaining'] > 0
            print('PASS broadcast timer extension', flush=True)
            return
        if os.getenv('C1_REPEAT_EARLY') == '1':
            view = self.selection
            assert view.state['story']['complete'] and view.story_was_complete
            session = view.state['session']
            yield from QA.chord(self, 'Esc')
            assert view.state.get('paused')
            yield from QA.chord(self, 'Right')
            yield from QA.chord(self, 'Enter')
            yield from self.until(lambda:view.state.get('finished') and view.practice_result_controls)
            extend = view.practice_result_controls.get('extend')
            assert extend and extend.has_css_class('live-practice-primary')
            yield from self.proof('broadcast-repeat-early-result',scale)
            assert extend.grab_focus()
            yield from QA.chord(self, 'Enter')
            yield from self.until(lambda:not view.state.get('finished'))
            assert view.state['session'] == session and view.state['story']['complete']
            print('PASS completed chapter resumes its current practice', flush=True)
            return
        if os.getenv('C1_FIRST') == '1':
            view = self.selection
            initial_count = (view.state.get('story') or {}).get('collected', 0)
            scenes = set()
            for _ in range(120):
                state = view.state
                active = next((w for w in (state.get('scene') or {}).get('windows', ()) if w.get('active')), {})
                signature = (active.get('app'), active.get('url'), active.get('focus'))
                if signature not in scenes and len(scenes) < 6:
                    scenes.add(signature)
                    yield from self.proof('broadcast-place-'+str(len(scenes)), scale)
                if (state.get('story') or {}).get('collected', 0) > initial_count:
                    print('FIRST MATERIAL', ident, state['story'], flush=True)
                    if state['story'].get('complete'):
                        assert 'Глава пройдена' in view.canvas.status.get_label()
                    yield from self.proof('broadcast-first-material', scale)
                    break
                hint = state.get('hint') or ''
                if state.get('app') == 'terminal' and '  ↵' in hint:
                    yield from self.text_line(view, hint.split('  ↵', 1)[0])
                else:
                    strokes = guided(state)
                    assert strokes, (state.get('task'), hint)
                    yield from self.sequence(*strokes)
                assert not view.state.get('failed'), (state.get('task'), view.state.get('feedback'))
            else: raise AssertionError(('first material incomplete', ident, view.state.get('task')))
            if os.getenv('C1_EARLY') == '1':
                session = view.state['session']
                count = view.state['story']['collected']
                yield from QA.chord(self, 'Esc')
                assert view.state.get('paused')
                yield from QA.chord(self, 'Right')
                yield from QA.chord(self, 'Enter')
                yield from self.until(lambda:view.state.get('finished') and view.practice_result_controls)
                extend = view.practice_result_controls.get('extend')
                assert extend and extend.has_css_class('live-practice-primary')
                yield from self.proof('broadcast-early-result',scale)
                assert extend.grab_focus()
                yield from QA.chord(self, 'Enter')
                yield from self.until(lambda:not view.state.get('finished'))
                assert view.state['session'] == session and view.state['story']['collected'] == count
                yield from self.proof('broadcast-early-resumed',scale)
                yield from QA.chord(self, 'Esc')
                assert view.state.get('paused')
                yield from QA.chord(self, 'Left')
                yield from QA.chord(self, 'Enter')
            else:
                self.navigate('broadcast')
            yield from self.until(lambda:self.mode == 'broadcast')
            expected = (view.state.get('story') or {}).get('nextId') if (view.state.get('story') or {}).get('complete') else ident
            assert self.broadcast_page.selected['id'] == (expected or ident)
            yield from self.proof('broadcast-returned', scale)
            print('PASS broadcast first material', ident, flush=True)
            return
        if os.getenv("C1_FULL") in ("1", "all"):
            yield from self.play_chapters(self.selection, scale, os.getenv("C1_FULL") == "all")
            return
        yield from self.chord('Esc')
        assert self.selection.state.get('paused')
        yield from self.proof('broadcast-pause',scale)
        before = copy.deepcopy(self.selection.state)
        actions = self.selection.pause_actions()
        names = [name for name, _ in actions]
        assert names[-1] == 'К истории' and 'Архив · 1987' in names
        for _ in range(names.index('Архив · 1987')): yield from QA.chord(self, 'Right')
        yield from QA.chord(self, 'Enter')
        archive = self.aircheck_window
        yield from self.until(lambda: archive.get_mapped())
        x.XSetInputFocus(ptr, GdkX11.X11Surface.get_xid(archive.get_surface()), 1, 0)
        x.XFlush(ptr)
        for _ in range(10): yield
        yield from QA.chord(self, 'Esc')
        for _ in range(12): yield
        assert archive.closed
        self.focus_window()
        assert self.selection.state.get('paused')
        for key in ('session', 'solved', 'input', 'hint', 'story', 'practice'):
            assert self.selection.state.get(key) == before.get(key), key
        yield from QA.chord(self, 'Right')
        yield from QA.chord(self, 'Enter')
        yield from self.until(lambda:self.mode == 'broadcast')
        assert self.broadcast_page.action.get_mapped()
        yield from QA.chord(self, 'Esc')
        yield from self.until(lambda:self.mode == 'home')
        for _ in range(10): yield
        assert self.broadcast_button.has_focus()
        print('PASS broadcast GTK X11',flush=True)

if __name__ == '__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app=BroadcastTest(); status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
