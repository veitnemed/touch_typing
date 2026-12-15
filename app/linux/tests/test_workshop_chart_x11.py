"""Real run-cells measurements in the live chart and saved project detail."""
import os, subprocess
from pathlib import Path
import gi
gi.require_version("Gtk", "4.0")
from gi.repository import Gtk
from test_field_live_x11 import FieldWindow
from test_selection_live_x11 import EditorWindow
from test_editor_workshop import gestures
from selection_live import WorkshopChart

class ChartAudit(FieldWindow):
    def call(self, operation, **payload):
        if operation=='selection-start': payload.update(seed=int(os.getenv('PLOT_SEED','0')),verifyClock=True)
        return EditorWindow.call(self, operation, **payload)
    def shot(self,name):
        for _ in range(8): yield
        self.capture_widget_png(Path(os.environ['TOUCH_TYPING_QA_OUTPUT'])/(name+'.png'))
    def exercise(self):
        self.ui_scale.set_percent(int(os.getenv('PLOT_SCALE','100')))
        self.focus_window(); self.navigate('home')
        for _ in range(12): yield
        self.open_reference_module('code'); self.live_practice_seconds=0
        self.navigate('selection-live',selection_id='run-cells')
        yield from self.until(lambda:self.mode=='selection-live' and self.selection.state)
        view=self.selection
        if not os.getenv('PLOT_BASELINE'):
            probe = WorkshopChart()
            for values in ([0,0,0],[-8,-2,0],[.1,.2,.3],[990,1000,995],[420,470,500,110]):
                probe.set_samples(values)
                assert probe.samples == values
                assert probe.axis_low <= min(values) <= max(values) <= probe.axis_high
            assert probe.axis_low == 0 and 500 <= probe.axis_high <= 600
            probe.set_samples([990,1000,995])
            assert (probe.axis_low,probe.axis_high)==(985,1005)
        yield from self.until(lambda:view.input_widget().get_mapped())
        self.focus_window(); view.input_widget().grab_focus()
        for _ in range(8): yield
        title=view.state['scriptTitle']; print('PROJECT',title,flush=True)
        for _ in range(20):
            if view.state.get('finished'): break
            before=view.state['solved']
            for key in gestures(view.state,'ubuntu'): yield from self.chord(key)
            assert view.state['solved']==before+1, (before,view.state.get('task'),view.state.get('feedback'))
            if view.state['solved']==2:
                values=view.state['chart']
                assert len(values)==5 and view.chart.get_mapped()
                print('LIVE SOURCE',values,'DISPLAY',view.chart.samples,flush=True)
                if not os.getenv('PLOT_BASELINE'):
                    assert view.chart.samples==values
                    assert not view.chart_caption.get_visible()
                    assert view.chart.axis_low <= min(values) <= max(values) <= view.chart.axis_high
                yield from self.shot('live-chart-5')
        yield from self.until(lambda:view.state.get('finished') and view.report_project_buttons)
        project=view.state['report']['projects'][0]
        yield from self.activate(view.report_project_buttons[0])
        yield from self.until(lambda:view.report_project_buttons[0].has_css_class('active'))
        details=view.report_preview.get_last_child()
        assert isinstance(details,Gtk.Expander)
        details.set_expanded(True)
        yield from self.until(lambda:details.get_child().get_mapped())
        charts=[child for child in details.get_child() if isinstance(child,WorkshopChart)]
        assert len(charts)==1
        chart=charts[0]; values=project['chart']
        print('RESULT SOURCE',values,'DISPLAY',chart.samples,flush=True)
        if not os.getenv('PLOT_BASELINE'):
            assert chart.samples==values
            assert chart.axis_low <= min(values) <= max(values) <= chart.axis_high
            captions = [child.get_label() for child in details.get_child() if isinstance(child,Gtk.Label)]
            assert any('10 точек' in caption for caption in captions), captions
            unit = project['output'].rsplit(' · ',1)[-1].partition(':')[0]
            assert any(unit in caption for caption in captions), (unit,captions)
        for _ in range(8): yield
        ok, bounds = chart.compute_bounds(view.panel)
        assert ok
        adjustment = view.panel_scroll.get_vadjustment()
        adjustment.set_value(min(adjustment.get_upper()-adjustment.get_page_size(),
                                 max(0, bounds.get_y()+bounds.get_height()-adjustment.get_page_size()+16)))
        yield from self.shot('result-chart-10')
        print('PASS chart',title,'scale',os.getenv('PLOT_SCALE'),'fitted',self.ui_scale.factor,flush=True)

if __name__=='__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app=ChartAudit(); status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
