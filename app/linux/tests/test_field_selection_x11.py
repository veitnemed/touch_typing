"""Exercise sort order, undo and independent keyboard focus in real GTK windows."""
import os
import re
import subprocess

from test_field_assignments import guided, labels
from test_field_controls_x11 import ControlWindow, QA
from test_preview2_native import x, xt, ptr


class FileSelectionWindow(ControlWindow):
    @property
    def live(self):
        return self.selection.state

    def launch(self, desktop, number):
        yield from self.tab_to_card(self.home_cards[desktop])
        yield from self.until(lambda: self.mode == 'selection-catalog')
        yield from self.tab_to_card(self.selection_training_cards[f'field-{desktop}-{number:02}'])
        yield from self.until(lambda: self.mode == 'selection-live')
        yield from self.until(lambda: self.selection.canvas.desktop.get_mapped())
        assert self.live['solved'] == 0

    def leave(self):
        yield from self.sequence('Esc', 'Left')
        yield from QA.chord(self, 'Enter')
        yield from self.until(lambda: self.mode == 'selection-catalog')
        yield from QA.chord(self, 'Esc')
        yield from self.until(lambda: self.mode == 'home')

    def find(self, profile, query):
        key='LCtrl+E' if profile == 'windows' else 'LCtrl+F'
        yield from self.sequence(key, 'LCtrl+A', *labels(query), 'Esc')

    def sort_moves(self, desktop, scale):
        yield from self.launch(desktop, 2)
        asset=self.live['task'].rstrip('.').split()[-1]
        yield from self.file_page(3)
        yield from self.find(desktop, asset)
        yield from self.chord('LCtrl+C')
        yield from self.file_page(1)
        yield from self.chord('LCtrl+V')
        assert self.live['solved']==1,self.live['feedback']
        yield from self.hit('explorer:manager-sort','size')
        assert self.field_page['sort']=='size' and not self.field_page['descending']
        yield from self.proof(f'{desktop}-sorted-before-paste',scale)
        target=self.live['task']
        ticket=re.search(r'номером (\d+)',target)[1]
        count=int(re.search(r'все (\d+)',target)[1])
        yield from self.file_page(2)
        yield from self.find(desktop,ticket)
        yield from self.sequence(*(['LShift+Down']*(count-1)))
        yield from self.chord('LCtrl+X')
        yield from self.file_page(1)
        yield from self.chord('LCtrl+V')
        assert self.live['solved']==2,self.live['feedback']
        assert self.field_page['sort']=='size' and not self.field_page['descending']
        print('SORT_AFTER', desktop, self.live['rows'], flush=True)
        sizes = [int(row[2].split()[0]) for row in self.live['rows']]
        assert sizes == sorted(sizes), sizes
        yield from self.proof(f'{desktop}-sorted-after-paste',scale)
        if desktop == 'ubuntu' and os.getenv('GSETTINGS_BACKEND') == 'memory':
            surface = self.selection.canvas.desktop
            schema = surface._gnome_settings.get("org.gnome.desktop.interface")
            if os.getenv("GITHUB_ACTIONS"):
                assert schema and schema[0].has_key("color-scheme")
            if schema and schema[0].has_key("color-scheme"):
                for dark, theme in ((False, 'light'), (True, 'dark')):
                    self.desktop_theme(dark)
                    yield from self.until(lambda: surface._field_gnome_dark is dark)
                    assert self.field_page['sort'] == 'size' and self.live['solved'] == 2
                    assert sizes == [int(row[2].split()[0]) for row in self.live['rows']]
                    yield from self.proof(f'ubuntu-selection-{theme}', scale)
                    print('Selected files', theme, scale, sizes, flush=True)
                self.desktop_theme(scale >= 125)
        yield from self.sequence('LCtrl+Z')
        print('SORT_UNDO', desktop, self.live['rows'], flush=True)
        assert len(self.live['rows']) == 1 and self.field_page['sort'] == 'size'
        yield from self.proof(f'{desktop}-sorted-after-undo',scale)
        yield from self.leave()

    def group_copy(self, desktop, scale):
        yield from self.launch(desktop,5)
        for _ in range(40):
            if self.live['solved']==2: break
            yield from self.sequence(*guided(self.live))
        assert self.live['solved']==2,self.live['feedback']
        target=self.live['task']
        ticket=re.search(r'номером (\d+)',target)[1]
        count=int(re.search(r'все (\d+)',target)[1])
        yield from self.file_page(2)
        yield from self.find(desktop,ticket)
        yield from self.sequence(*(['LShift+Down']*(count-1)))
        assert len(self.field_page['selected']) == count, self.field_page['selected']
        chosen = [self.mission_window['entries'][i]['path'] for i in self.field_page['selected']]
        print('SELECTED_BEFORE', desktop, chosen, flush=True)
        print('FITTED SCALE', desktop, scale, self.ui_scale.factor, flush=True)
        yield from self.proof(f'{desktop}-source-before-copy',scale)
        yield from self.chord('LCtrl+C')
        yield from self.file_page(1)
        yield from self.chord('LCtrl+V')
        yield from self.file_page(2)
        assert self.live['solved']==3, self.live['feedback']
        print('SELECTED_AFTER', desktop, self.field_page['selected'], flush=True)
        assert [self.mission_window['entries'][i]['path'] for i in self.field_page['selected']] == chosen
        yield from self.proof(f'{desktop}-source-after-copy',scale)
        previous_cursor = self.field_page['cursor']
        yield from self.chord('LCtrl+Down')
        assert self.field_page['cursor'] != previous_cursor, self.field_page
        assert [self.mission_window['entries'][i]['path'] for i in self.field_page['selected']] == chosen
        yield from self.proof(f'{desktop}-cursor-outside-selection',scale)
        print('CURSOR', desktop, self.field_page['cursor'], self.field_page['selected'], flush=True)
        yield from self.chord('LCtrl+L')
        assert self.mission_window['focus'] == 'file-address', self.mission_window['focus']
        assert [self.mission_window['entries'][i]['path'] for i in self.field_page['selected']] == chosen
        yield from self.proof(f'{desktop}-address-focus-selection',scale)
        yield from self.chord('Esc')
        assert [self.mission_window['entries'][i]['path'] for i in self.field_page['selected']] == chosen
        surface = self.selection.canvas.desktop
        viewport = surface._field_files_view
        if viewport and viewport[2] and surface._field_files_scroll[viewport[0]][1] > 0:
            path = self.mission_window['entries'][self.field_page['cursor']]['path']
            yield from self.hit('explorer:manager-select', path)
            before = surface._field_files_scroll[viewport[0]][1]
            assert xt.XTestFakeButtonEvent(ptr, 4, 1, 0)
            assert xt.XTestFakeButtonEvent(ptr, 4, 0, 0)
            x.XSync(ptr, False)
            for _ in range(8): yield
            after = surface._field_files_scroll[viewport[0]][1]
            assert after < before, (desktop, before, after)
            print('WHEEL', desktop, before, after, flush=True)
            yield from self.proof(f'{desktop}-wheel', scale)
        yield from self.leave()

    def exercise(self):
        self.focus_window()
        for desktop in ('ubuntu','windows'):
            scale=int(os.getenv('FIELD_SCALE','125'))
            self.ui_scale.set_percent(scale)
            print('SELECTED SCALE', desktop, scale, flush=True)
            self.desktop_theme(scale>=125)
            yield from self.os_layout('EN')
            yield from QA.chord(self,'LAlt+1')
            yield from self.until(lambda: self.mode=='home')
            yield from self.activate(self.live_os_choices[desktop])
            yield from self.until(lambda: self.lab_desktop_profile()==desktop and desktop in self.home_cards)
            yield from self.sort_moves(desktop,scale)
            print('GTK sort confirmed',desktop,scale,flush=True)
            yield from self.group_copy(desktop,scale)
            print('GTK selection confirmed',desktop,scale,flush=True)


if __name__ == '__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app = FileSelectionWindow()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
