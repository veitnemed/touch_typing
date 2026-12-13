"""Capture the real lesson prompts and F7 overlay with X11 key delivery."""
import os
import ctypes as C
import subprocess

from test_field_basics_x11 import BasicsWindow, QA
from test_preview2_native import x, xt, ptr
from gi.repository import GdkX11, Graphene


class TerminalAuditWindow(BasicsWindow):
    full_catalog = os.getenv('TERMINAL_ALL_OVERLAYS')=='1'

    def click_widget(self, widget):
        ok, point = widget.compute_point(self.window, Graphene.Point().init(widget.get_width()/2, widget.get_height()/2))
        assert ok
        sx, sy = self.window.get_surface_transform()
        scale = self.window.get_surface().get_scale_factor()
        rx, ry, child = C.c_int(), C.c_int(), C.c_ulong()
        assert x.XTranslateCoordinates(ptr, GdkX11.X11Surface.get_xid(self.window.get_surface()),
                    x.XDefaultRootWindow(ptr), round((point.x+sx)*scale), round((point.y+sy)*scale), C.byref(rx), C.byref(ry), C.byref(child))
        assert xt.XTestFakeMotionEvent(ptr, -1, rx.value, ry.value, 0)
        assert xt.XTestFakeButtonEvent(ptr, 1, 1, 0)
        assert xt.XTestFakeButtonEvent(ptr, 1, 0, 0)
        x.XSync(ptr, False)
        for _ in range(10): yield

    def enter_group(self, desktop, group):
        yield from self.tab_to_card(self.home_cards['terminal'])
        yield from self.until(lambda:self.mode=='selection-catalog')
        yield from self.choose_one_assignment()
        yield from self.activate(self.terminal_course_choices[group])
        marker='field-basics-01' if group=='basics' else 'field-terminal-01'
        yield from self.until(lambda: marker in self.selection_training_cards)

    def open(self,group,number):
        key=f"field-{'basics' if group=='basics' else 'terminal'}-{number:02}"
        yield from self.tab_to_card(self.selection_training_cards[key])
        yield from self.until(lambda:self.mode=='selection-live' and self.selection.state['lessonId']==key)
        yield from self.until(lambda:self.selection.canvas.get_mapped())

    def catalog(self):
        if self.selection.state.get('input'):
            yield from self.click_widget(self.selection.canvas.pause_button)
            yield from self.chord('Left')
        else:
            yield from self.sequence('Esc','Left')
        yield from QA.chord(self,'Enter')
        yield from self.until(lambda:self.mode=='selection-catalog')

    def capture_overlay(self,group,number,desktop,scale):
        view=self.selection
        proof=self.mode
        yield from self.chord('F7')
        yield from self.until(lambda:view.demo_active and view.demo_panel.get_mapped())
        self.inside(view.demo_panel)
        assert view.state['solved']==0 and not view.state['input']
        assert view.demo_state['session']!=view.state['session']
        yield from self.proof(f'{desktop}-{group}-{number:02}-f7',scale)
        yield from self.chord('F7')
        yield from self.until(lambda:not view.demo_active)
        assert self.mode==proof and view.state['solved']==0 and not view.state['input']

    def basic_copy(self, desktop, scale):
        view=self.selection
        for _ in range(4):
            if not view.state['coach']['command']:
                yield from self.chord('F1')
            yield from self.text_line(view,view.state['coach']['command'])
        assert view.state['solved']==4
        yield from self.chord('F1')
        expected = 'copies'
        assert expected in view.state['task'] and expected in view.state['coach']['help']
        assert 'mkdir copies'==view.state['coach']['command']
        yield from self.proof(f'{desktop}-basic-folder-instruction',scale)

    def practice_hint(self,desktop,scale):
        view=self.selection
        assert view.canvas.pause_button.get_label() == 'Пауза · F9'
        yield from self.chord('Esc')
        assert view.state['paused'] and not view.state['input']
        yield from self.chord('Enter')
        assert not view.state['paused']
        yield from self.chord('F1')
        advice=view.state['hint']
        assert advice.startswith(('cat origin.txt','Get-Content origin.txt'))
        assert view.canvas.feedback.get_mapped() and advice in view.canvas.feedback.get_label()
        yield from self.text_line(view, advice.split('  ↵',1)[0])
        assert not view.state['solved'] and 'track=' not in view.state['hint']
        history = list(view.state['scene']['terminal']['output'])
        yield from self.chord('LCtrl+F1')
        assert 'track=' not in view.state['hint']
        yield from self.chord('F1')
        label = view.canvas.feedback
        assert 'track=' in view.state['hint'] and label.get_mapped() and 'track=' in label.get_label(), (view.state['hint'], label.get_label())
        yield from self.proof(f'{desktop}-practice-answer',scale)
        yield from self.chord('F1')
        assert not label.get_mapped() or 'track=' not in label.get_label()
        yield from self.chord('F10')
        controls = view.state['scene']['terminalWindow']
        assert controls['menu']
        yield from self.chord('F9')
        assert not view.state['paused'] and view.state['scene']['terminalWindow']['menu']
        yield from self.proof(f'{desktop}-f9-preserves-menu',scale)
        assert any('Подсказка' in row.get('label', '') for row in controls['rows'])
        target = next(i for i, row in enumerate(controls['rows']) if 'Подсказка' in row.get('label', ''))
        for _ in range(len(controls['rows'])):
            if view.state['scene']['terminalWindow']['index'] == target: break
            yield from self.chord('Down')
        assert view.state['scene']['terminalWindow']['index'] == target
        yield from self.chord('Enter')
        assert label.get_mapped() and 'track=' in label.get_label()
        yield from self.chord('F1')
        assert not label.get_mapped() or 'track=' not in label.get_label()
        yield from self.chord('F1')
        assert label.get_mapped() and 'track=' in label.get_label()
        yield from self.sequence('G','R','E','P')
        assert view.state['input'] == 'grep'
        yield from self.chord('Esc')
        assert not view.state['paused'] and not view.state['input']
        yield from self.sequence('G','R','E','P')
        assert view.state['input'] == 'grep'
        for modifier in ('LCtrl', 'LShift', 'LAlt'):
            yield from self.chord(modifier + '+F9')
            assert not view.state['paused'] and view.state['input'] == 'grep', modifier
        before = (view.state['input'], view.state.get('caret'), view.state['solved'], list(view.state['scene']['terminal']['output']))
        yield from self.physical('F9', True)
        yield from self.physical('F9', True)
        yield from self.physical('F9', False)
        assert view.state['paused'] and view.state['input'] == 'grep'
        yield from self.proof(f'{desktop}-f9-pause-draft',scale)
        yield from self.chord('LCtrl+F1')
        assert view.state['paused']
        yield from self.chord('F1')
        assert not view.state['paused'] and label.get_mapped() and 'track=' in label.get_label()
        assert (view.state['input'], view.state.get('caret'), view.state['solved'], list(view.state['scene']['terminal']['output'])) == before
        yield from self.proof(f'{desktop}-paused-f1-draft',scale)
        yield from self.os_layout('RU')
        yield from self.chord('Q')
        print('NATIVE RUSSIAN', desktop, view.state['input'], flush=True)
        yield from self.proof(f'{desktop}-russian-text',scale)
        assert view.state['input'] == 'grepй'
        assert view.state['scene']['layout'] == 'RU'
        yield from self.chord('Backspace')
        yield from self.os_layout('EN')
        assert view.state['input'] == 'grep'
        yield from self.chord('F9')
        assert view.state['paused']
        yield from self.chord('F7')
        yield from self.until(lambda:view.demo_active and view.demo_panel.get_mapped())
        assert not view.state['paused']
        yield from self.proof(f'{desktop}-paused-f7',scale)
        yield from self.chord('F7')
        yield from self.until(lambda:not view.demo_active)
        assert (view.state['input'], view.state.get('caret'), view.state['solved'], list(view.state['scene']['terminal']['output'])) == before
        yield from self.chord('Up')
        assert view.state['input'] == advice.split('  ↵',1)[0]
        yield from self.chord('Down')
        assert view.state['input'] == 'grep'
        assert list(view.state['scene']['terminal']['output']) == history
        yield from self.chord('F1')
        assert not label.get_mapped() or 'track=' not in label.get_label()
        yield from self.chord('F9')
        assert view.state['paused']
        yield from self.physical('F1', True)
        yield from self.physical('F1', True)
        yield from self.physical('F1', False)
        assert not view.state['paused'] and label.get_mapped() and 'track=' in label.get_label()
        assert (view.state['input'], view.state.get('caret'), view.state['solved'], list(view.state['scene']['terminal']['output'])) == before
        print('HINT DRAFT HISTORY PAUSE',desktop,scale,'PASS',flush=True)
        yield from self.sequence('Backspace','Backspace','Backspace','Backspace', 'N','O','N','E','S','U','C','H','Enter')
        error = view.state.get('feedback') or ''
        output = view.state['scene']['terminal']['output']
        print('ERROR', desktop, 'feedback=',repr(error), 'output=',repr(output[-4:]), 'hud=',repr(label.get_label()),flush=True)
        assert error and sum(error.strip() == str(line).strip() for line in output) == 1
        assert sum(str(line).endswith('nonesuch') for line in output) == 1
        assert error not in label.get_label(), (error,label.get_label())
        yield from self.proof(f'{desktop}-command-error-once',scale)

    def wrong_source(self, desktop, scale):
        view = self.selection
        if desktop == 'windows':
            commands = ["Get-Content scanner.log | Select-String -SimpleMatch 'SEAL OPEN' | Set-Content hold/selection.txt",
                        "Remove-Item sorting/C-565.txt", "Copy-Item vault/C-565.txt hold/C-565.txt"]
        else:
            commands = ["grep -F 'SEAL OPEN' scanner.log > hold/selection.txt",
                        "rm sorting/C-565.txt", "cp vault/C-565.txt hold/C-565.txt"]
        for command in commands:
            yield from self.text_line(view, command)
        state = view.state
        message = state.get('feedback') or ''
        output = state['scene']['terminal']['output']
        assert state['solved'] == 1 and state['errors'] == 1, (state['solved'], state['errors'], message)
        assert message and sum(str(row).strip() == message.strip() for row in output) == 1
        assert message not in view.canvas.feedback.get_label()
        yield from self.proof(f'{desktop}-wrong-source', scale)
        yield from self.chord('F1')
        assert view.canvas.feedback.get_mapped() and view.state['hint'] in view.canvas.feedback.get_label()
        assert message not in view.canvas.feedback.get_label()
        yield from self.proof(f'{desktop}-wrong-source-hint', scale)
        print('WRONG SOURCE EXPLANATION AND HINT', desktop, 'PASS', flush=True)

    def reuse_from_history(self, desktop, scale):
        view = self.selection
        start = view.state['coach']['command']
        assert 'counter.log' in start, start
        yield from self.text_line(view, start)
        history = list(view.state['history'])
        yield from self.chord('F7')
        yield from self.until(lambda: view.demo_active and view.demo.index >= 1)
        assert view.demo.steps[1]['keys'] == '↑'
        assert view.demo_state['input'] == start and not view.state['input']
        yield from self.proof(f'{desktop}-previous-command', scale)
        yield from self.until(lambda: view.demo_active and view.demo.index >= 2)
        yield from self.proof(f'{desktop}-edit-count', scale)
        yield from self.chord('F7')
        yield from self.until(lambda: not view.demo_active)
        assert view.state['history'] == history and view.state['solved'] == 1
        if desktop == 'windows':
            yield from self.sequence('LShift+G', 'E', 'T', '-', 'LShift+C', 'O', 'Tab')
            assert view.state['input'] == 'Get-Command', view.state['input']
            yield from self.chord('Tab')
            assert view.state['input'] == 'Get-Content'
            yield from self.proof('windows-tab-cycle', scale)
            yield from self.chord('LCtrl+Z')
            assert view.state['input'] == 'Get-Command'
            yield from self.chord('LCtrl+Y')
            assert view.state['input'] == 'Get-Content'
            yield from self.chord('F8')
            assert view.state['input'] == start and view.state['caret'] == len('Get-Content')
            yield from self.proof('windows-f8-prefix', scale)
            yield from self.chord('LShift+F8')
            assert view.state['input'] == 'Get-Content'
            yield from self.chord('Esc')
            assert not view.state['input'] and not view.state['paused']
            assert view.state['history'] == history and view.state['solved'] == 1
        yield from self.chord('Up')
        assert view.state['input'] == start
        if desktop == 'windows':
            yield from self.chord('Backspace')
        else:
            yield from self.sequence('LAlt+B', 'LAlt+B', 'LAlt+B')
            assert view.state['caret'] == 8
            yield from self.chord('Delete')
        yield from self.sequence('5', 'Enter')
        assert view.state['solved'] == 2 and view.state['errors'] == 0
        assert 'BOX ISSUED' in view.state['history'][-4]
        yield from self.proof(f'{desktop}-expanded-log', scale)

    def exercise(self):
        self.focus_window()
        scale=int(os.getenv('TERMINAL_SCALE','100'))
        self.ui_scale.set_percent(scale)
        print('SELECTED SCALE', scale, flush=True)
        for desktop in ('ubuntu','windows'):
            yield from self.os_layout('EN')
            yield from QA.chord(self,'LAlt+1')
            yield from self.until(lambda:self.mode=='home')
            yield from self.activate(self.live_os_choices[desktop])
            yield from self.until(lambda:self.lab_desktop_profile()==desktop)
            groups = [('practice', (9,))] if os.getenv('SHELL_PAUSE_ONLY') == '1' else [('basics', (4, 9)), ('practice', (3, 9))]
            for group, picks in groups:
                yield from self.enter_group(desktop,group)
                for number in range(1, 11) if self.full_catalog else picks:
                    yield from self.open(group,number)
                    print('FITTED SCALE', desktop, group, scale, self.ui_scale.factor, flush=True)
                    yield from self.capture_overlay(group,number,desktop,scale)
                    if number in picks:
                        if number == 3: yield from self.wrong_source(desktop,scale)
                        elif group == 'basics' and number == 9: yield from self.reuse_from_history(desktop, scale)
                        elif group=='basics': yield from self.basic_copy(desktop,scale)
                        else: yield from self.practice_hint(desktop,scale)
                    yield from self.catalog()
                    print('GTK terminal',desktop,group,number,scale,flush=True)
                yield from QA.chord(self,'Esc')
                yield from self.until(lambda:self.mode=='home')
        if os.getenv('SHELL_PAUSE_ONLY') == '1':
            self.navigate('home'); self.open_reference_module('workday')
            self.live_practice_seconds = 0
            self.navigate('selection-live', selection_id='field-workday-01')
            for _ in range(20): yield
            view = self.selection
            assert view.state.get('app') != 'terminal' and 'Esc' in view.canvas.pause_button.get_label()
            yield from self.chord('F9')
            assert not view.state['paused']
            print('NON-TERMINAL F9 remains unmodified',flush=True)
        print('PASS terminal overlay returns unchanged to each supported exercise',flush=True)


if __name__=='__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app=TerminalAuditWindow()
    status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
