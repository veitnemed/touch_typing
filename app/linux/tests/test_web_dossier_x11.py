"""Exercise Chrome destination documents through real GTK/X11 input."""
import copy
import json
import os
import subprocess
from pathlib import Path
from test_field_controls_x11 import ControlWindow
from test_field_assignments import guided
from test_preview2_native import QA

class DossierAudit(ControlWindow):
    def exercise(self):
        output = Path(os.environ['TOUCH_TYPING_QA_OUTPUT'])
        scale = int(os.getenv('DOSSIER_SCALE', '125'))
        self.ui_scale.set_percent(scale)
        self.desktop_theme(scale >= 125)
        self.focus_window(); self.navigate('home')
        for _ in range(15): yield
        profile = os.getenv('DOSSIER_PROFILE','ubuntu')
        yield from self.activate(self.live_os_choices[profile])
        yield from self.until(lambda:self.lab_desktop_profile() == profile)
        for number in os.getenv('DOSSIER_IDS','01,02,05,09,10').split(','):
            self.navigate('home'); self.open_reference_module('chrome')
            for _ in range(10): yield
            self.live_practice_seconds = 0
            self.navigate('selection-live', selection_id='field-chrome-'+number)
            for _ in range(20): yield
            view = self.selection
            assert view and view.state
            self.focus_window()
            seen = set(); previous = ''; clicked = False; submitted = False; observed = set(); has_dossier = False
            for step in range(180):
                state = view.state
                for win in (state.get('scene') or {}).get('windows', []):
                    page = win.get('fieldPage') or {}
                    if not win.get('active') or page.get('role') != 'review' or page.get('kind') != 'chrome': continue
                    dossier = page.get('dossier')
                    has_dossier |= isinstance(dossier, dict)
                    if isinstance(dossier, dict):
                        observed.update(item.get('state') for item in dossier.get('items', []))
                    projection = dossier if isinstance(dossier, dict) else {'rows':page.get('rows'), 'canAccept':page.get('canAccept'), 'canSubmit':page.get('canSubmit')}
                    signature = json.dumps(projection,ensure_ascii=False,sort_keys=True)
                    if signature != previous:
                        print('DOSSIER',profile,number,scale,'fitted',self.ui_scale.factor,signature,flush=True)
                        self.capture_widget_png(output / f'{profile}-chrome-{number}-stage-{len(seen):02}-{scale}.png')
                        seen.add(signature); previous = signature
                if state.get('finished'): break
                if step == 0:
                    before = copy.deepcopy(state)
                    yield from QA.chord(self,'F7')
                    yield from self.until(lambda:view.demo_active)
                    yield from QA.chord(self,'F7')
                    yield from self.until(lambda:not view.demo_active)
                    assert all(view.state.get(k) == before.get(k) for k in ('session','solved','clipboard','tabs'))
                active = next((w for w in (view.state.get('scene') or {}).get('windows', []) if w.get('active')), {})
                document = (active.get('fieldPage') or {}).get('dossier') or {}
                if not clicked and document.get('action') and any(i.get('state') == 'pending' for i in document.get('items', [])):
                    before = copy.deepcopy(view.state)
                    yield from QA.chord(self, 'F7')
                    yield from self.until(lambda:view.demo_active)
                    self.capture_widget_png(output / f'{profile}-chrome-{number}-demo-{scale}.png')
                    yield from QA.chord(self, 'F7')
                    yield from self.until(lambda:not view.demo_active)
                    assert all(view.state.get(k) == before.get(k) for k in ('session','solved','clipboard','scene'))
                    yield from self.hit('field-page:accept')
                    clicked = True
                    continue
                if not submitted and document.get('action') and not any(i.get('state') == 'pending' for i in document.get('items', [])):
                    yield from self.hit('field-page:submit')
                    submitted = True
                    continue
                strokes = guided(view.state)
                assert strokes, (number,view.state.get('task'),view.state.get('hint'))
                yield from self.sequence(*strokes)
                assert not view.state.get('failed'), (number,view.state.get('task'),view.state.get('feedback'))
            assert view.state.get('finished'), (profile,number,view.state.get('task'))
            if not os.getenv('DOSSIER_BASELINE'):
                assert has_dossier and {'ready', 'pending', 'saved'} <= observed and clicked and submitted, (profile, number, observed, clicked, submitted)
            print('PASS DOSSIER',profile,number,scale,len(seen),flush=True)
        print('PASS Chrome destination documents X11',flush=True)
        if os.getenv('DOSSIER_NIGHT') == '1':
            yield from self.night_document(output, scale, profile)

    def night_document(self, output, scale, profile):
        self.navigate('home')
        for _ in range(15): yield
        yield from self.activate(self.broadcast_button)
        yield from self.until(lambda:self.mode == 'broadcast' and self.broadcast_page.action.get_mapped())
        assert self.broadcast_page.action.grab_focus()
        yield from QA.chord(self, 'Enter')
        yield from self.until(lambda:self.mode == 'selection-live' and self.selection.state)
        view = self.selection
        initial = view.state['story']['collected']
        before = copy.deepcopy(view.state)
        yield from QA.chord(self, 'F7')
        yield from self.until(lambda:view.demo_active)
        yield from QA.chord(self, 'F7')
        yield from self.until(lambda:not view.demo_active)
        assert all(view.state.get(k) == before.get(k) for k in ('session','solved','clipboard','scene'))
        seen=set(); states=set(); previous=''
        for _ in range(180):
            state=view.state
            for win in (state.get('scene') or {}).get('windows', []):
                page=win.get('fieldPage') or {}
                document=page.get('dossier')
                if not win.get('active') or not isinstance(document,dict) or document.get('kind') != 'night': continue
                signature=json.dumps(document,ensure_ascii=False,sort_keys=True)
                states.update(item.get('state') for item in document.get('items',[]))
                if signature != previous:
                    self.capture_widget_png(output / f'{profile}-night-stage-{len(seen):02}-{scale}.png')
                    seen.add(signature); previous=signature
                    print('NIGHT DOSSIER',profile,scale,signature,flush=True)
            if (state.get('story') or {}).get('collected',0) > initial: break
            hint=state.get('hint') or ''
            if state.get('app') == 'terminal' and '  ↵' in hint:
                yield from self.text_line(view,hint.split('  ↵',1)[0])
            else:
                strokes=guided(state)
                assert strokes, (state.get('task'),hint)
                yield from self.sequence(*strokes)
            assert not view.state.get('failed'), (state.get('task'),view.state.get('feedback'))
        else: raise AssertionError(('night did not finish',view.state.get('task')))
        assert {'ready','pending','saved'} <= states, states
        print('PASS night dossier',profile,scale,len(seen),flush=True)

if __name__ == '__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app=DossierAudit(); status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
