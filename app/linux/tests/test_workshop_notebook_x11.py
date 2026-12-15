"""Physical GTK notebook input, pointer, output and F7 in the run-cells lesson."""
import copy, os, subprocess
from pathlib import Path
from test_field_live_x11 import FieldWindow
from test_preview2_native import QA, ptr, x, xt
from test_live_notebook_gtk_x11 import NotebookWindow
from gi.repository import GdkX11, Graphene
import ctypes as C

class WorkshopNotebook(FieldWindow):
    click_at = NotebookWindow.click_at
    drag = NotebookWindow.drag

    def call(self, operation, **payload):
        if operation == 'selection-start': payload.update(seed=13, verifyClock=True)
        if operation == 'selection-pointer': self.last_pointer = dict(payload)
        return super().call(operation, **payload)
    def shot(self, name):
        for _ in range(8): yield
        self.capture_widget_png(Path(os.environ['TOUCH_TYPING_QA_OUTPUT'])/(name+'.png'))
    def exercise(self):
        self.ui_scale.set_percent(int(os.getenv('NOTEBOOK_TEST_SCALE','100')))
        self.focus_window(); self.navigate('home')
        for _ in range(12): yield
        self.open_reference_module('code'); self.live_practice_seconds=600
        self.navigate('selection-live',selection_id='run-cells')
        yield from self.until(lambda:self.mode=='selection-live' and self.selection.state)
        view=self.selection; nb=view.state.get('notebook')
        assert nb and len(nb['cells'])==2, nb
        yield from self.shot('notebook-start')
        target = next(i for i, f in enumerate(view.state['files']) if f['name'] in view.state['task'])
        wrong = next(i for i in range(len(view.state['files'])) if i not in (target, view.state['active']))
        tab = list(view.tabs)[wrong]
        wrong_name = view.state['files'][wrong]['name']
        yield from self.click_at(tab, tab.get_width()/2, tab.get_height()/2, 1)
        assert self.last_pointer['action'] == 'tab' and self.last_pointer['cell'] == wrong
        assert self.last_pointer['cellId'] == wrong_name
        assert view.state['active'] == wrong and view.state['solved'] == 0, (wrong, view.state['active'], view.state['solved'],self.last_pointer)
        yield from self.shot('notebook-wrong-tab-click')
        before_click_demo = copy.deepcopy(view.state['notebook'])
        yield from self.chord('F7'); yield from self.until(lambda:view.demo_active)
        yield from self.chord('F7'); yield from self.until(lambda:not view.demo_active)
        assert view.state['notebook'] == before_click_demo and view.state['active'] == wrong
        tab = list(view.tabs)[target]
        target_name = view.state['files'][target]['name']
        yield from self.click_at(tab, tab.get_width()/2, tab.get_height()/2, 1)
        assert self.last_pointer['action'] == 'tab' and self.last_pointer['cellId'] == target_name
        assert view.state['solved'] == 1 and view.state['active'] == target
        yield from self.chord('LAlt+'+str(wrong+1))
        assert view.state['active'] == wrong
        yield from self.chord('LAlt+'+str(target+1))
        assert view.state['active'] == target and view.state['solved'] == 1
        print('TARGET',target,view.state['task'],flush=True)
        yield from self.shot('notebook-target')
        yield from self.chord('Enter')
        assert view.state['notebook']['editing'] and view.state.get('consumesEscape')
        original = view.state['notebook']['cells'][0]['source']
        yield from self.chord('LShift+1')
        assert view.state['notebook']['cells'][0]['source'] != original
        yield from self.shot('notebook-special-input')
        yield from self.chord('Backspace')
        assert view.state['notebook']['cells'][0]['source'] == original
        yield from self.chord('Tab')
        assert view.notebook_surface.has_focus() and view.state['notebook']['cells'][0]['source'] != original
        yield from self.chord('LCtrl+Z')
        assert view.state['notebook']['cells'][0]['source'] == original
        yield from self.chord('A')
        assert view.state['notebook']['cells'][0]['source'] != original
        yield from self.chord('LCtrl+Z')
        assert view.state['notebook']['cells'][0]['source'] == original
        before = copy.deepcopy(view.state['notebook'])
        yield from self.chord('F7'); yield from self.until(lambda:view.demo_active)
        assert view.editor_content.get_visible_child_name() == 'notebook-demo'
        yield from self.shot('notebook-f7')
        yield from self.chord('F7'); yield from self.until(lambda:not view.demo_active)
        assert view.editor_content.get_visible_child_name() == 'notebook' and view.state['notebook'] == before
        for _ in range(2):
            if not view.state['notebook']['editing']: break
            yield from self.chord('Esc')
        assert not view.state['paused'] and not view.state['notebook']['editing']
        yield from self.chord('RCtrl+Enter')
        print('AFTER RUN',view.state['solved'],view.state['task'],flush=True)
        assert view.state['solved'] == 2 and view.state['notebook']['cells'][0]['output']
        assert view.chart_panel.get_visible() and view.chart.get_mapped()
        yield from self.shot('notebook-first-output')
        yield from self.chord('Down')
        yield from self.chord('LShift+Enter')
        print('AFTER SECOND',view.state['solved'],view.state['task'],flush=True)
        assert view.state['notebook']['cells'][1]['output']
        yield from self.shot('notebook-second-output')
        surface = view.notebook_surface
        for _ in range(8): yield
        hit = next(p for p in surface._notebook_hits if p[1]=='edit' and p[3]==0)
        x0,y0,w,h = hit[0]
        yield from self.click_at(surface, x0+18, y0+12, 1)
        assert view.state['notebook']['editing'] and view.state['notebook']['selected']==0
        assert self.last_pointer['cellId'] == view.state['notebook']['cells'][0]['id']
        yield from self.drag(surface,x0+18,y0+12,x0+65,y0+12)
        assert view.state['notebook']['anchor'] != view.state['notebook']['caret']
        assert self.last_pointer['cellId'] == view.state['notebook']['cells'][0]['id']
        yield from self.shot('notebook-pointer-selection')
        yield from self.chord('LCtrl+C')
        copied = view.state.get('clipboard') or ''
        assert copied, view.state.get('clipboard')
        yield from self.chord('End')
        before_paste = view.state['notebook']['cells'][0]['source']
        yield from self.chord('LCtrl+V')
        assert view.state['notebook']['cells'][0]['source'] != before_paste
        yield from self.chord('LCtrl+Z')
        assert view.state['notebook']['cells'][0]['source'] == before_paste
        yield from self.chord('End')
        for _ in range(110): yield from self.chord('A')
        for _ in range(8): yield
        assert surface._notebook_view.horizontal > 0, surface._notebook_view
        long_source = view.state['notebook']['cells'][0]['source']
        assert 'a'*110 in long_source
        yield from self.shot('notebook-long-caret')
        long_state = copy.deepcopy(view.state['notebook'])
        scroll_before = (surface._notebook_view.vertical, surface._notebook_view.horizontal)
        yield from self.chord('F7'); yield from self.until(lambda:view.demo_active)
        yield from self.chord('F7'); yield from self.until(lambda:not view.demo_active)
        for _ in range(8): yield
        assert view.state['notebook'] == long_state
        assert abs(surface._notebook_view.vertical - scroll_before[0]) < 1 and abs(surface._notebook_view.horizontal - scroll_before[1]) < 1, (scroll_before, surface._notebook_view)
        yield from self.chord('LShift+Home')
        assert view.state['notebook']['caret'] != view.state['notebook']['anchor']
        yield from self.shot('notebook-long-selection')
        saved = copy.deepcopy(view.state['notebook']['cells'])
        other = (target + 1) % 4
        yield from self.chord('LAlt+'+str(other+1))
        assert view.state['active'] == other
        yield from self.chord('LAlt+'+str(target+1))
        assert view.state['active'] == target and view.state['notebook']['cells'] == saved
        yield from self.shot('notebook-return-to-tab')
        for index in range(len(view.state['files'])):
            tab = list(view.tabs)[index]
            name = view.state['files'][index]['name']
            yield from self.click_at(tab, tab.get_width()/2, tab.get_height()/2, 1)
            assert self.last_pointer['action'] == 'tab' and self.last_pointer['cellId'] == name
            assert view.state['active'] == index
        yield from self.chord('LAlt+'+str(target+1))
        assert view.state['active'] == target and view.state['notebook']['cells'] == saved
        # Force a long notebook with physical input, then exercise the actual
        # X11 wheel and confirm that it scrolls the viewport, not engine state.
        yield from self.chord('End')
        for _ in range(36): yield from self.chord('Enter')
        for _ in range(8): yield
        viewport = surface._notebook_view
        assert viewport.max_vertical > 0, viewport
        ok, point = surface.compute_point(self.window, Graphene.Point().init(surface.get_width()/2, surface.get_height()/2))
        assert ok
        sx, sy = self.window.get_surface_transform()
        rx, ry, child = C.c_int(), C.c_int(), C.c_ulong()
        assert x.XTranslateCoordinates(ptr,GdkX11.X11Surface.get_xid(self.window.get_surface()),
            x.XDefaultRootWindow(ptr),round(point.x-sx),round(point.y-sy),C.byref(rx),C.byref(ry),C.byref(child))
        xt.XTestFakeMotionEvent(ptr,-1,rx.value,ry.value,0); x.XFlush(ptr)
        for _ in range(5): yield
        for _ in range(3):
            xt.XTestFakeButtonEvent(ptr,5,1,0); xt.XTestFakeButtonEvent(ptr,5,0,0)
        x.XFlush(ptr)
        for _ in range(8): yield
        position = viewport.vertical
        assert position > 0, viewport
        for _ in range(3):
            xt.XTestFakeButtonEvent(ptr,4,1,0); xt.XTestFakeButtonEvent(ptr,4,0,0)
        x.XFlush(ptr)
        for _ in range(8): yield
        assert viewport.vertical < position, (position,viewport.vertical)
        yield from self.shot('notebook-wheel-scrolled')
        # Clearly labelled render-only stress for file names, not an engine run.
        actual = copy.deepcopy(view.state)
        synthetic = copy.deepcopy(actual)
        for i, f in enumerate(synthetic['files']):
            f['name'] = 'very_long_archive_sample_number_'+str(i)+'_experiment_series.ipynb'
        view.practice_poller.stop()
        view.render(synthetic)
        for _ in range(8): yield
        labels = [tab.get_label() for tab in view.tabs]
        assert len(set(labels)) == len(labels) and all(str(i) in label for i, label in enumerate(labels)), labels
        for tab, file in zip(view.tabs, synthetic['files']):
            assert tab.get_tooltip_text() == file['name']
            ok, bounds = tab.compute_bounds(self.window)
            assert ok and bounds.get_x() >= 0 and bounds.get_x()+bounds.get_width() <= self.window.get_width()+1
        yield from self.shot('synthetic-long-filenames')
        view.render(actual)
        view.practice_poller.start()
        assert view.state['notebook'] == actual['notebook']
        print('PASS notebook input, pointer, wheel, clipboard, tab retention, F7 and actual output',flush=True)

if __name__=='__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app=WorkshopNotebook(); status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
