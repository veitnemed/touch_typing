"""Visual and keyboard checks for the seven Live VS Code workspaces."""
import os, subprocess
from pathlib import Path
from test_field_live_x11 import FieldWindow
from test_editor_workshop import gestures
from test_selection_live import source_gestures
from test_preview2_native import QA

class Workbench(FieldWindow):
    def call(self, operation, **payload):
        if operation == 'selection-start': payload.update(seed=417 if payload.get('id')=='night-express' else 13, verifyClock=True)
        return super().call(operation, **payload)
    def shot(self, name):
        for _ in range(7): yield
        self.capture_widget_png(Path(os.environ['TOUCH_TYPING_QA_OUTPUT']) / (name+'.png'))
    def exercise(self):
        self.ui_scale.set_percent(int(os.getenv('WORKBENCH_TEST_SCALE','100')))
        self.focus_window(); self.navigate('home')
        for _ in range(12): yield
        self.open_reference_module('code'); self.live_practice_seconds=600
        for lesson in ('selection-tabs','definitions','comments','diagnostics','quick-open','run-cells','night-express'):
            self.navigate('selection-live',selection_id=lesson)
            yield from self.until(lambda:self.mode=='selection-live' and self.selection.state)
            view=self.selection
            yield from self.shot(lesson+'-start')
            yield from QA.chord(self,'F7'); yield from self.until(lambda:view.demo_active)
            yield from self.shot(lesson+'-f7')
            yield from QA.chord(self,'F7'); yield from self.until(lambda:not view.demo_active)
            if lesson!='night-express':
                assert view.input_widget().has_focus()
                if lesson == 'run-cells':
                    assert view.editor_content.get_visible_child_name() == 'notebook'
                    assert view.notebook_surface._notebook_view
                focus_tag = view.buffer.get_tag_table().lookup('exercise-focus')
                assert not focus_tag.get_property('background-set') and focus_tag.get_property('underline-set')
                assert not view.preview.get_visible() and not view.side_panel.get_visible()
                if lesson=='run-cells':
                    assert not view.chart_panel.get_visible()
                    target = int(list(gestures(view.state,'ubuntu'))[-1][-1])-1
                    other = next(i for i in range(4) if i not in (target, view.state['active']))
                    yield from self.chord('LAlt+'+str(other+1))
                    assert view.state['wrong'] and view.feedback.get_mapped()
                    yield from self.shot(lesson+'-error')
                keys = source_gestures(view.state) if lesson=='selection-tabs' else gestures(view.state,'ubuntu')
                for key in keys: yield from self.chord(key)
                yield from self.shot(lesson+'-answer')
                if lesson=='run-cells':
                    for key in gestures(view.state,'ubuntu'): yield from self.chord(key)
                    yield from self.until(lambda:view.chart.get_mapped())
                    assert view.state['chart'] and view.chart_panel.get_visible()
                    yield from self.shot(lesson+'-output')
            if lesson == 'night-express' and os.getenv('WORKBENCH_LONG_LINE') == '1':
                yield from self.chord('Enter')
                assert view.state['notebook']['editing']
                for _ in range(110): yield from self.chord('A')
                for _ in range(8): yield
                nb = view.state['notebook']
                assert 'a' * 110 in nb['cells'][nb['selected']]['source']
                geom = view.canvas.notebook_geometry
                x, y = geom['caret']
                assert geom['text_viewport'][0] <= x <= geom['text_viewport'][1], geom
                assert geom['viewport'][0] <= y <= geom['viewport'][1], geom
                assert view.notebook_hscroll > 0, view.notebook_hscroll
                yield from self.shot(lesson+'-long-caret')
                yield from self.chord('LShift+Home')
                assert view.state['notebook']['caret'] != view.state['notebook']['anchor']
                yield from self.shot(lesson+'-long-selection')
                yield from self.chord('Esc')
                yield from self.chord('Esc')
            for _ in range(3):
                if view.state.get('paused'): break
                yield from self.chord('Esc')
            yield from self.until(lambda:view.state.get('paused'))
            yield from self.shot(lesson+'-pause')
            yield from self.chord('Enter')
            yield from self.until(lambda:not view.state.get('paused'))
            yield from self.shot(lesson+'-return')
            print('PASS workspace',lesson,flush=True)
        print('PASS workbench scale',os.getenv('WORKBENCH_TEST_SCALE'),'fitted',self.ui_scale.factor,flush=True)

if __name__=='__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app=Workbench(); status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
