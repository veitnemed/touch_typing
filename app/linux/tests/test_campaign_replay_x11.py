"""P24: real campaign completion, return to its map, and repeat via XTest."""
import os
import subprocess
from pathlib import Path
from test_campaign_time_x11 import CampaignTime
from test_field_assignments import guided
from test_preview2_native import QA

class CampaignReplay(CampaignTime):
    def call(self, operation, **payload):
        if operation == 'selection-start': payload['verifyClock'] = True
        return super().call(operation, **payload)

    def shot(self, name):
        for _ in range(8): yield
        self.capture_widget_png(Path(os.environ['TOUCH_TYPING_QA_OUTPUT']) / (name + '.png'))

    def finish_early(self, view):
        yield from self.pause_from_current(view)
        names = [name for name, _ in view.pause_actions()]
        index = next(i for i, name in enumerate(names) if 'Завершить' in name)
        for _ in range(index): yield from QA.chord(self, 'Right')
        yield from QA.chord(self, 'Enter')
        yield from self.until(lambda:view.state.get('finished') and view.practice_result_controls)

    def labels(self, widget):
        found = []
        def visit(w):
            if hasattr(w, 'get_label'):
                value = w.get_label()
                if isinstance(value, str): found.append(value)
            child = w.get_first_child()
            while child:
                visit(child); child = child.get_next_sibling()
        visit(widget)
        return found

    def exercise(self):
        scale = int(os.getenv('P24_SCALE', '100'))
        profile = os.getenv('P24_PROFILE', 'ubuntu')
        chapter = int(os.getenv('P24_CHAPTER', '1'))
        self.ui_scale.set_percent(scale)
        self.focus_window(); self.navigate('home')
        for _ in range(12): yield
        if self.lab_desktop_profile() != profile:
            yield from self.activate(self.live_os_choices[profile])
            yield from self.until(lambda:self.lab_desktop_profile() == profile)
        yield from self.activate(self.broadcast_button)
        yield from self.until(lambda:self.mode == 'broadcast' and self.broadcast_page.action.get_mapped())
        page = self.broadcast_page; ident = f'field-night-{chapter:02}'
        yield from self.tab_to_card(page.rows[ident]); yield from self.until(lambda:page.selected['id'] == ident)
        yield from self.shot('map-before')
        yield from self.activate(page.action)
        yield from self.until(lambda:self.mode == 'selection-live' and self.selection.state)
        view = self.selection; story = view.state['story']
        if os.getenv('P24_FRESH') == '1':
            assert story['collected'] == 0 and not story['complete'] and story['replay'] is False, story
            assert '0/6 материалов' in view.canvas.status.get_label()
            yield from self.shot('fresh-start')
            yield from QA.chord(self, 'F7'); yield from self.until(lambda:view.demo_active)
            yield from self.shot('fresh-f7')
            print('PASS fresh chapter', flush=True)
            return
        assert 0 <= story['collected'] <= 5 and not story['complete'] and story['replay'] is False, story
        yield from self.shot('first-5-start')
        for _ in range(800):
            state = view.state
            if state['story']['complete']: break
            if state['app'] == 'terminal':
                hint = state.get('hint') or ''
                if '  ↵' not in hint:
                    yield from QA.chord(self, 'F1'); hint = view.state.get('hint') or ''
                assert '  ↵' in hint, (state['task'],hint)
                yield from self.text_line(view, hint.split('  ↵',1)[0])
            else:
                strokes = guided(state)
                assert strokes, (state.get('task'), state.get('hint'))
                yield from self.sequence(*strokes)
        else: raise AssertionError(('sixth material', view.state['task']))
        assert not view.state['story']['replay'] and 'Глава пройдена' in view.canvas.status.get_label()
        yield from self.shot('first-6-live')
        yield from self.finish_early(view)
        labels = self.labels(view.practice_result_card)
        assert 'Глава пройдена · 6/6' in labels and 'Тренировка остановлена' not in labels, labels
        assert view.practice_result_controls['catalog'].has_css_class('live-practice-primary')
        yield from self.shot('first-result')
        assert view.practice_result_controls['catalog'].grab_focus()
        yield from QA.chord(self, 'Enter')
        yield from self.until(lambda:self.mode == 'broadcast' and self.broadcast_page.action.get_mapped())
        yield from QA.chord(self, "Esc")
        yield from self.until(lambda: self.mode == "home" and self.broadcast_button.has_focus())
        labels = self.labels(self.broadcast_button)
        if chapter < 5:
            assert f"Второе включение · Глава {chapter+1} из 5  →" in labels, labels
            assert "Чикаго, 1984 · Вымышленная история · Собрано 0/6" in labels, labels
        yield from self.shot("home-next-chapter")
        yield from QA.chord(self, "Enter")
        yield from self.until(lambda: self.mode == "broadcast" and self.broadcast_page.action.get_mapped())
        page = self.broadcast_page
        assert page.selected["id"] == page.serial["current"]
        yield from self.tab_to_card(page.rows[ident]); yield from self.until(lambda:page.selected['id'] == ident)
        yield from self.shot('map-completed')
        yield from self.activate(page.action)
        yield from self.until(lambda:self.mode == 'selection-live' and self.selection.state)
        view = self.selection; state = view.state
        assert state['story']['replay'] is True and state['story']['complete'], state['story']
        status = view.canvas.status.get_label()
        assert 'Повтор главы' in status and 'Глава пройдена' not in status and '6/6' not in status, status
        yield from self.shot('replay-start')
        if os.getenv('P24_ERROR') == '1':
            previous_errors = view.state.get('errors', 0)
            assert view.state.get('app') == 'terminal'
            yield from self.sequence(*list('BADCOMMAND'), 'Enter')
            assert view.state.get('errors', 0) > previous_errors, (view.state.get('errors'), view.state.get('feedback'))
            assert 'Повтор главы' in view.canvas.status.get_label()
            yield from self.shot('replay-error')
        yield from QA.chord(self, 'F7'); yield from self.until(lambda:view.demo_active)
        assert (view.demo.state.get('story') or {}).get('replay') is True
        yield from self.shot('replay-f7')
        yield from QA.chord(self, 'F7'); yield from self.until(lambda:not view.demo_active)
        assert view.state['story']['replay'] is True
        yield from self.finish_early(view)
        labels = self.labels(view.practice_result_card)
        assert 'Повтор главы остановлен' in labels and not any('Глава пройдена' in s for s in labels), labels
        assert view.practice_result_controls['extend'].has_css_class('live-practice-primary')
        yield from self.shot('replay-result')
        assert view.practice_result_controls['extend'].grab_focus()
        yield from QA.chord(self, 'Enter'); yield from self.until(lambda:not view.state.get('finished'))
        assert view.state['story']['replay'] is True
        yield from self.shot('replay-resumed')
        if os.getenv('P24_TIMER') == '1':
            for _ in range(10):
                if view.state['practice']['running']: break
                strokes = guided(view.state)
                assert strokes, view.state.get('task')
                yield from self.sequence(*strokes)
            assert view.state['practice']['running']
            view.send('selection-test-clock', milliseconds=600000)
            yield from self.until(lambda:view.state.get('finished') and view.practice_result_controls)
            labels = self.labels(view.practice_result_card)
            assert 'Повтор завершён' in labels and not any('Глава пройдена' in x for x in labels), labels
            assert view.practice_result_controls['extend'].get_label() == 'Ещё 10 минут'
            yield from self.shot('replay-timed-result')
        print('PASS P24 chapter',chapter,profile,scale,'fitted',self.ui_scale.factor,flush=True)

if __name__ == '__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app = CampaignReplay(); status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
