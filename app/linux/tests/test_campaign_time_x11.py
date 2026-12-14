"""Capture the real campaign context and its clock across all five chapters."""
import copy
import json
import os
import subprocess
import time
from pathlib import Path
from test_field_live_x11 import FieldWindow
from test_field_controls_x11 import ControlWindow
from test_field_assignments import guided
from test_preview2_native import QA

class CampaignTime(FieldWindow):
    hit = ControlWindow.hit

    def capture(self, name):
        for _ in range(8): yield
        self.capture_widget_png(Path(os.environ['TOUCH_TYPING_QA_OUTPUT']) / (name + '.png'))

    def check_clock(self, view, state, *, demo=False):
        story = state.get('story') or view.state.get('story') or {}
        desktop = view.canvas.desktop
        assert story and desktop.scene.get('_campaignClock')
        assert desktop.scene.get('_campaignTime') == story.get('time')
        assert desktop.scene.get('_campaignDate') == (story.get('date') or '')
        clock, day = desktop.campaign_clock()
        assert clock == story.get('time')
        if os.getenv('TIME_REQUIRE_DATE', '1') == '1':
            assert day and day.isoformat() == story.get('date') == '1984-10-18'
        else:
            assert day is None
        shell = desktop.system_shell_visible()
        if not demo:
            status = view.canvas.status.get_label()
            document_clock = view.canvas.story_time_in_document(clock)
            assert bool(clock and clock in status) == bool(clock and not shell and not document_clock), (shell, document_clock, clock, status)
            if (state.get('practice') or {}).get('duration'):
                assert 'Осталось ' in status, status
        print('CLOCK', 'demo' if demo else 'live', story.get('time'),
              story.get('date'), 'shell', shell, flush=True)

    def pause_from_current(self, view):
        for attempt in range(5):
            if view.state.get('paused'):
                return
            key = 'F9' if view.state.get('app') == 'terminal' else 'Esc'
            if attempt and key == 'F9':
                yield from QA.chord(self, 'Esc')
            yield from QA.chord(self, key)
        assert view.state.get('paused'), (view.state.get('field'), view.state.get('task'))

    def exercise(self):
        scale = int(os.getenv('TIME_SCALE', '125'))
        profile = os.getenv('TIME_PROFILE', 'ubuntu')
        self.ui_scale.set_percent(scale)
        self.focus_window(); self.navigate('home')
        for _ in range(12): yield
        if self.lab_desktop_profile() != profile:
            yield from self.activate(self.live_os_choices[profile])
            yield from self.until(lambda:self.lab_desktop_profile() == profile)
        yield from self.capture('00-home')
        yield from self.activate(self.broadcast_button)
        yield from self.until(lambda:self.mode == 'broadcast' and self.broadcast_page.action.get_mapped())
        page = self.broadcast_page
        print('CATALOG',profile,scale,'fitted',self.ui_scale.factor,json.dumps(page.serial,ensure_ascii=False),flush=True)
        yield from self.capture('01-poster')
        chapters = [str(c['id']) for c in page.serial['chapters'] if c.get('available')]
        assert chapters, chapters
        if os.getenv('TIME_REQUIRE_ALL') == '1':
            assert len(chapters) == 5, chapters
        for index, ident in enumerate(chapters, 1):
            page = self.broadcast_page
            for _ in range(20): yield
            # Wait for GTK's keyboard activation animation before checking
            # selection; returning from pause can make that callback deferred.
            yield from self.tab_to_card(page.rows[ident])
            yield from self.until(lambda:page.selected['id'] == ident)
            yield from self.activate(page.action)
            yield from self.until(lambda:self.mode == 'selection-live' and self.selection.state)
            view = self.selection
            state = view.state
            story = state.get('story') or {}
            scene = state.get('scene') or {}
            print('CHAPTER',index,'app',state.get('app'),'story',json.dumps(story,ensure_ascii=False),
                  'scene-clock',scene.get('clock'),'desktop',scene.get('desktopStyle'),
                  'presentation',scene.get('presentationApp'),'hud',view.canvas.status.get_label(),flush=True)
            if not os.getenv('TIME_BASELINE'):
                self.check_clock(view, state)
            yield from self.capture(f'{index:02}-start')
            if index == 1 and not os.getenv('TIME_BASELINE') and view.canvas.story_time_in_document(story.get('time')):
                yield from QA.chord(self, 'LCtrl+F')
                active = next((w for w in (view.state.get('scene') or {}).get('windows', ()) if w.get('active')), {})
                if active.get('focus') == 'find':
                    self.check_clock(view, view.state)
                    yield from self.capture(f'{index:02}-find')
                    yield from QA.chord(self, 'Esc')
                    self.check_clock(view, view.state)
                yield from QA.chord(self, 'LAlt+F')
                active = next((w for w in (view.state.get('scene') or {}).get('windows', ()) if w.get('active')), {})
                if active.get('chromeMenu'):
                    self.check_clock(view, view.state)
                    yield from self.capture(f'{index:02}-browser-menu')
                    yield from QA.chord(self, 'Esc')
                    self.check_clock(view, view.state)
                state = view.state
            if state.get('app') == 'terminal' and not os.getenv('TIME_BASELINE'):
                maximized = bool((view.state.get('scene', {}).get('terminalWindow') or {}).get('maximized'))
                yield from self.hit('shell:maximize')
                yield from self.until(lambda:bool((view.state.get('scene', {}).get('terminalWindow') or {}).get('maximized')) != maximized)
                self.check_clock(view, view.state)
                yield from self.capture(f'{index:02}-terminal-resized')
                yield from self.hit('shell:maximize')
                yield from self.until(lambda:bool((view.state.get('scene', {}).get('terminalWindow') or {}).get('maximized')) == maximized)
                self.check_clock(view, view.state)
                state = view.state
            before = copy.deepcopy(state)
            yield from QA.chord(self, 'F7')
            yield from self.until(lambda:view.demo_active)
            last = -1; deadline = time.monotonic() + 10
            while view.demo_active and view.demo.index < 2:
                assert time.monotonic() < deadline
                if view.demo.index != last:
                    last = view.demo.index
                    print('DEMO',index,last,'story',json.dumps((view.demo.state or {}).get('story'),ensure_ascii=False),flush=True)
                    if not os.getenv('TIME_BASELINE'):
                        self.check_clock(view, view.demo.state or {}, demo=True)
                    yield from self.capture(f'{index:02}-f7-{last}')
                yield
            if view.demo_active:
                yield from QA.chord(self, 'F7')
                yield from self.until(lambda:not view.demo_active)
            for k in ('session','story','solved','scene'):
                assert view.state.get(k) == before.get(k),k
            yield from self.pause_from_current(view)
            yield from self.capture(f'{index:02}-pause')
            yield from QA.chord(self,'Enter')
            yield from self.until(lambda:not view.state.get('paused'))
            strokes = list(guided(view.state))
            if strokes:
                yield from self.sequence(*strokes)
                if not os.getenv('TIME_BASELINE'):
                    self.check_clock(view, view.state)
                yield from self.capture(f'{index:02}-action')
            yield from self.pause_from_current(view)
            actions = view.pause_actions()
            for _ in range(len(actions)-1): yield from QA.chord(self,'Right')
            assert actions[-1][0] == 'К истории'
            yield from QA.chord(self,'Enter')
            yield from self.until(lambda:self.mode == 'broadcast')
            yield from self.capture(f'{index:02}-return')
        # The ordinary Live session must keep the system clock behavior.
        self.navigate('home')
        self.open_reference_module('workday')
        self.live_practice_seconds = 0
        self.navigate('selection-live', selection_id='field-workday-01')
        yield from self.until(lambda:self.mode == 'selection-live' and self.selection.state)
        assert not self.selection.state.get('story')
        assert not self.selection.canvas.desktop.scene.get('_campaignClock')
        assert self.selection.canvas.desktop.campaign_clock() is None
        yield from self.capture('99-ordinary-live')
        print('PASS campaign times and ordinary Live',profile,scale,flush=True)

if __name__ == '__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app=CampaignTime(); status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
