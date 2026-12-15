"""Real engine result scenarios rendered in isolated GTK/X11 windows."""
import os
import subprocess
from pathlib import Path
import gi
gi.require_version("Gtk", "4.0")
from gi.repository import Gtk
from selection_live import practice_result_widget
from test_preview2_native import QA
from test_field_live_x11 import FieldWindow


def labels(widget):
    out = []
    if isinstance(widget, Gtk.Label): out.append(widget.get_label())
    child = widget.get_first_child()
    while child:
        out.extend(labels(child)); child = child.get_next_sibling()
    return out

class Outcomes(FieldWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (960,600) if os.getenv('OUTCOME_SMALL') else (1672,941)
    def do_activate(self): QA.do_activate(self)
    def call(self, operation, **payload):
        if operation == 'selection-start': payload.update(seed=13, verifyClock=True)
        return super().call(operation, **payload)
    def capture(self, name, scale):
        for _ in range(8): yield
        factor=self.ui_scale.factor
        print('CAPTURE', name, scale, 'actual', round(factor,3), flush=True)
        size='small' if os.getenv('OUTCOME_SMALL') else 'large'
        self.capture_widget_png(Path(os.environ['TOUCH_TYPING_QA_OUTPUT']) / f'{name}-{size}-{scale}.png')
    def start_result(self, scenario):
        self.navigate('home'); self.open_reference_module('code'); self.live_practice_seconds=600
        self.navigate('selection-live',selection_id='diagnostics')
        for _ in range(12): yield
        self.focus_window(); view=self.selection
        if scenario == 'hint': yield from self.chord('F1')
        if scenario in ('demo', 'demo-only'): yield from self.chord('F7'); yield from self.chord('F7')
        if scenario in ('error', 'error-only'): yield from self.chord(',')
        if scenario not in ('empty', 'demo-only', 'error-only'):
            yield from self.chord('F8')
            self.call('selection-test-clock', milliseconds=1500)
        if scenario == 'cleanmulti':
            for key in (',', 'F8', 'LCtrl+Home', 'F8', ','):
                yield from self.chord(key)
                self.call('selection-test-clock', milliseconds=1500)
        if scenario == 'time':
            yield from self.physical('Enter', True)
            self.call('selection-test-clock', milliseconds=600000)
            yield from self.until(lambda: view.state['finished'])
            yield from self.physical('Enter', True)
            assert view.state['finished'], 'held Enter must not restart or extend'
            yield from self.physical('Enter', False)
        else:
            yield from self.chord('Esc'); yield from self.chord('Tab'); yield from self.chord('Enter')
        assert view.state['finished'] and view.state['practice']['done'], view.state
        return view
    def exercise(self):
        self.focus_window()
        if os.getenv('OUTCOME_SINGLE'):
            for scale in (100,125):
                self.ui_scale.set_percent(scale)
                self.navigate('home'); self.open_reference_module('chrome'); self.live_practice_seconds=0
                self.navigate('selection-live',selection_id='field-chrome-01')
                for _ in range(12): yield
                self.focus_window(); view=self.selection
                yield from self.walkthrough(view,'single-chrome',scale)
                assert view.state['finished'] and view.state['saved']
                assert view.state['accuracy'] == 100
                assert 'Точность 100%' in " ".join(labels(self.window))
                yield from self.capture('single-chrome',scale)
                old=view.state['session']
                yield from self.chord('Enter')
                assert view.state['session'] != old and not view.state['finished']
                print('PASS single chrome',scale,flush=True)
            return
        for scale in (100,125):
            self.ui_scale.set_percent(scale)
            for scenario in ('empty','demo-only','error-only','clean','cleanmulti','hint','demo','error','time'):
                if os.getenv('OUTCOME_ONLY') and os.getenv('OUTCOME_ONLY') != scenario: continue
                view=yield from self.start_result(scenario)
                p=view.state['practice']; controls=view.practice_result_controls
                text=' | '.join(labels(view.panel))
                assert 'Уверенно' not in text
                if scenario in ('empty','demo-only','error-only'):
                    assert p['solved']==0 and 'Пока нет выполненных шагов' in text and '0%' not in text
                else:
                    assert p['solved'] > 0 and 'Точность' in text, (scenario,p,text)
                if scenario == 'demo-only':
                    assert any(skill['demos'] for skill in p['skills']) and p['solved'] == 0
                    assert not p.get('takeaway') and not p.get('suggestion')
                    assert 'details' not in controls, 'A demonstration without an attempt has no result to explain'
                if scenario == 'cleanmulti':
                    assert p.get('takeaway') and p['takeaway']['reason']=='clean', p
                if scenario == 'demo':
                    assert p['suggestion'] and p['suggestion']['reason']=='demo', p
                    assert p['takeaway'] and p['takeaway']['text'] in text, (p,text)
                if scenario == 'hint':
                    assert p['suggestion'] and p['suggestion']['reason']=='hint', p
                    assert p['takeaway'] and p['takeaway']['text'] in text, (p,text)
                if scenario == 'error':
                    assert p['suggestion'] and p['suggestion']['reason']=='error', p
                    assert p['takeaway'] and p['takeaway']['text'] in text, (p,text)
                expected = controls['extend'] if p.get('canExtend') else controls['repeat']
                assert expected.has_focus(), self.window.get_focus()
                print('TAKEAWAY', scenario, repr(p.get('takeaway')), flush=True)
                yield from self.capture(scenario,scale)
                if 'details' in controls:
                    controls['details'].grab_focus(); yield from self.chord('Enter')
                    assert controls['details'].get_expanded()
                    yield from self.capture(scenario+'-details',scale)
                if controls.get('extend'):
                    before=view.state['session']
                    controls['extend'].grab_focus(); yield from self.chord('Enter')
                    assert view.state['session'] == before and not view.state['finished']
                self.navigate('selection-catalog')
                print('PASS',scenario,scale,flush=True)
        # Synthetic precision edge, isolated from the real scenario screenshots.
        synthetic, _ = practice_result_widget({'solved': 2500, 'errors': 1, 'accuracy': 99.96},
            repeat=lambda:None, catalog=lambda:None, extend=lambda:None, recommend=lambda _x:None,
            save=lambda:None, discard=lambda:None)
        precision = labels(synthetic)
        assert '< 100%' in precision and '100%' not in precision, precision
        print('PASS synthetic 99.96 precision edge',flush=True)
        print('PASS real GTK outcomes',flush=True)

if __name__ == '__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app=Outcomes(); status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
