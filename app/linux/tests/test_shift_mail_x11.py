"""Exercise real workday correspondence and capture the browser viewport."""
import json
import copy
import os
import re
import subprocess
from pathlib import Path
from test_field_live_x11 import FieldWindow
from test_field_assignments import guided, workspace_page_keys

class MailAudit(FieldWindow):
    def reach(self, view, title):
        state = view.state
        target, = [index for index, tab in enumerate(state['tabs']) if tab['title'] == title]
        active = next(window for window in state['scene']['windows'] if window['active'])
        local = [tab['title'] for tab in active['tabs']]
        if title in local:
            distance = (local.index(title) - active['activeTab']) % len(local)
            yield from self.sequence(*(['LCtrl+PageDown'] * distance))
        else:
            yield from self.sequence(*workspace_page_keys(state, target))
        assert view.state['active'] == target, (title, view.state['task'])

    def reject_version(self, view, profile, lesson, scale, output):
        before_state = view.state
        before = next(w['fieldPage']['mail'] for w in before_state['scene']['windows'] if (w.get('fieldPage') or {}).get('mail'))
        if before.get('pending'):
            yield from self.chord('Enter')
            before_state = view.state
            before = next(w['fieldPage']['mail'] for w in before_state['scene']['windows'] if (w.get('fieldPage') or {}).get('mail'))
        saved = list(before['attachments'])
        match = re.search(r'серии ([a-z-]+) №(\d+)', before_state['task'])
        assert match, before_state['task']
        for _ in range(25):
            active = next(w for w in view.state['scene']['windows'] if w['active'])
            if (active.get('fieldPage') or {}).get('title') == 'Вложения': break
            yield from self.sequence(*guided(view.state))
        else: raise AssertionError(('attachments not reached', view.state.get('hint')))
        rows = [row[0] for row in view.state['rows'] if re.search(rf'{re.escape(match[1])}-{match[2]}-v\d+\.', row[0])]
        assert len(rows) >= 2, rows
        wrong = min(rows, key=lambda name: int(re.search(r'-v(\d+)\.', name)[1]))
        yield from self.sequence('LCtrl+E' if profile == 'windows' else 'LCtrl+F', 'LCtrl+A', 'Query:'+wrong, 'Esc', 'LCtrl+C')
        mail_title = next(tab['title'] for tab in view.state['tabs'] if 'Письмо' in tab.get('title',''))
        yield from self.reach(view, mail_title)
        yield from self.chord('LCtrl+V')
        staged = next(w['fieldPage']['mail'] for w in view.state['scene']['windows'] if w.get('active'))
        assert staged['pending'] and wrong in staged['attachments'] and not staged['ready']
        self.capture_widget_png(output / f'{profile}-{lesson}-wrong-pending-{scale}.png')
        yield from self.chord('LCtrl+Enter')
        rejected = next(w['fieldPage']['mail'] for w in view.state['scene']['windows'] if w.get('active'))
        assert rejected['attachments'] == saved and not rejected['pending']
        assert view.state['errors'] == before_state['errors'] + 1 and view.state['solved'] == before_state['solved']
        self.capture_widget_png(output / f'{profile}-{lesson}-wrong-rejected-{scale}.png')
        print('REJECTED WRONG ATTACHMENT',profile,lesson,wrong,flush=True)
        yield from self.reach(view, 'Вложения')

    def exercise(self):
        output = Path(os.environ['TOUCH_TYPING_QA_OUTPUT'])
        scale = int(os.getenv('MAIL_SCALE', '100'))
        self.ui_scale.set_percent(scale)
        self.desktop_theme(scale >= 125)
        ids = os.getenv('MAIL_IDS', 'workday-05,workday-08').split(',')
        for profile in os.getenv('MAIL_PROFILES', 'ubuntu,windows').split(','):
            self.focus_window()
            self.navigate('home')
            for _ in range(10): yield
            yield from self.activate(self.live_os_choices[profile])
            yield from self.until(lambda: self.lab_desktop_profile() == profile)
            for lesson in ids:
                self.navigate('home')
                self.open_reference_module(lesson.split('-')[0])
                self.live_practice_seconds = 0
                self.navigate('selection-live', selection_id='field-'+lesson)
                for _ in range(20): yield
                view = self.selection
                self.focus_window()
                seen = set(); previous = None; rejected = False; edit_geometry = None
                for _ in range(200):
                    state = view.state
                    if (os.getenv('MAIL_REJECT') == '1' and not rejected and lesson == 'workday-04'
                            and 'В «Вложениях»' in state.get('task', '')):
                        yield from self.reject_version(view, profile, lesson, scale, output)
                        rejected = True
                        state = view.state
                    for win in (state.get('scene') or {}).get('windows', []):
                        mail = (win.get('fieldPage') or {}).get('mail') or {}
                        if not win.get('active') or not mail: continue
                        info = {key:mail.get(key) for key in ('to','role','address','subject','context','lines','attachments','pendingLine','pendingFile','editLine','start','end','ready','sent')}
                        assert not mail.get('context') or mail['context'] not in mail.get('lines', [])
                        if mail.get('editLine', -1) >= 0:
                            geo = getattr(view.canvas.desktop, '_mail_geometry', {})
                            placement = (geo.get('contentY'), geo.get('viewport'), geo.get('scroll'))
                            if edit_geometry is None: edit_geometry = placement
                            assert placement == edit_geometry, (edit_geometry, placement, mail)
                            print('MAIL EDIT GEOMETRY', profile, lesson, placement, mail.get('start'), mail.get('end'), flush=True)
                        marker = json.dumps(info,ensure_ascii=False,sort_keys=True)
                        if marker != previous:
                            print('MAIL',profile,lesson,scale,'fitted',self.ui_scale.factor,marker,flush=True)
                            previous = marker
                        tags = []
                        if not mail.get('lines') and not mail.get('attachments'): tags.append('initial')
                        if mail.get('pendingLine',-1) >= 0: tags.append('pending-line')
                        if mail.get('pendingFile',-1) >= 0: tags.append('pending-file')
                        if mail.get('attachments') and mail.get('pendingFile',-1) < 0: tags.append('accepted-file')
                        if mail.get('editLine',-1) >= 0: tags.append('selection' if mail.get('start') != mail.get('end') else 'caret')
                        if (os.getenv('MAIL_LONG_URL') == '1' and mail.get('editLine', -1) >= 0 and 'long-url-tested' not in seen):
                            # Supplemental rendering stress test only: the real engine
                            # permits replacement from a validated source, not typing.
                            original = view.state
                            placement_before = (view.canvas.desktop._mail_geometry['contentY'], view.canvas.desktop._mail_geometry['viewport'], view.canvas.desktop._mail_geometry['scroll'])
                            example = copy.deepcopy(original)
                            fake = next(w['fieldPage']['mail'] for w in example['scene']['windows'] if w.get('active'))
                            long_line = 'https://guide.test/' + 'a' * 200
                            fake['lines'][fake['editLine']] = long_line
                            fake['start'] = fake['end'] = len(long_line)
                            view.render(example)
                            for _ in range(8): yield
                            assert (view.canvas.desktop._mail_geometry['contentY'], view.canvas.desktop._mail_geometry['viewport'], view.canvas.desktop._mail_geometry['scroll']) == placement_before
                            self.capture_widget_png(output / f'{profile}-{lesson}-synthetic-long-caret-{scale}.png')
                            selected_example = copy.deepcopy(example)
                            selected_mail = next(w['fieldPage']['mail'] for w in selected_example['scene']['windows'] if w.get('active'))
                            selected_mail['start'], selected_mail['end'] = 0, len(long_line)
                            view.render(selected_example)
                            for _ in range(8): yield
                            self.capture_widget_png(output / f'{profile}-{lesson}-synthetic-long-selection-{scale}.png')
                            view.render(original)
                            for _ in range(8): yield
                            print('SYNTHETIC LONG URL RENDER',profile,lesson,scale,len(long_line),flush=True)
                            seen.add('long-url-tested')
                        if mail.get('ready'): tags.append('ready')
                        if mail.get('ready') and lesson == 'workday-04' and 'return-tested' not in seen:
                            before_return = json.dumps(info, ensure_ascii=False, sort_keys=True)
                            yield from self.sequence('LCtrl+W', 'LCtrl+LShift+T')
                            restored = next(((w.get('fieldPage') or {}).get('mail') for w in view.state['scene']['windows'] if w.get('active')), {})
                            assert json.dumps({key:restored.get(key) for key in info},ensure_ascii=False,sort_keys=True) == before_return
                            self.capture_widget_png(output / f'{profile}-{lesson}-draft-restored-{scale}.png')
                            print('MAIL RESTORED',profile,lesson,scale,flush=True)
                            seen.add('return-tested')
                        if mail.get('ready') and 'scroll-tested' not in seen:
                            surface = view.canvas.desktop
                            geometry = getattr(surface, '_mail_geometry', {})
                            if geometry.get('maxScroll', 0) > 0:
                                original = json.dumps(info, ensure_ascii=False, sort_keys=True)
                                for _ in range(20):
                                    if surface._mail_geometry['scroll'] <= 0: break
                                    yield from self.chord('PageUp')
                                    for _ in range(4): yield
                                assert surface._mail_geometry['scroll'] == 0, surface._mail_geometry
                                self.capture_widget_png(output / f'{profile}-{lesson}-scroll-top-{scale}.png')
                                after = next(((w.get('fieldPage') or {}).get('mail') for w in view.state['scene']['windows'] if w.get('active')), {})
                                assert json.dumps({key:after.get(key) for key in info}, ensure_ascii=False, sort_keys=True) == original
                                for _ in range(20):
                                    if surface._mail_geometry['scroll'] >= surface._mail_geometry['maxScroll']: break
                                    yield from self.chord('PageDown')
                                    for _ in range(4): yield
                                assert surface._mail_geometry['scroll'] == surface._mail_geometry['maxScroll'], surface._mail_geometry
                                print('MAIL SCROLL',profile,lesson,scale,geometry['maxScroll'],flush=True)
                            seen.add('scroll-tested')
                        for tag in tags:
                            if tag not in seen:
                                self.capture_widget_png(output / f'{profile}-{lesson}-{tag}-{scale}.png')
                                seen.add(tag)
                    if state.get('finished'): break
                    strokes = guided(state)
                    if not strokes: raise AssertionError((lesson,state.get('task'), state.get('hint')))
                    yield from self.sequence(*strokes)
                    assert not view.state.get('failed'), (lesson,view.state.get('task'),view.state.get('feedback'))
                assert view.state.get('finished'), (profile,lesson,view.state.get('task'),seen)
                print('PASS MAIL',profile,lesson,scale,sorted(seen),flush=True)
        print('PASS shift correspondence X11',flush=True)

if __name__ == '__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app=MailAudit(); status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
