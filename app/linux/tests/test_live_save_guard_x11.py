"""Real GTK/XTest and real profile write failures; use a disposable X11 profile."""
import os
import subprocess
from pathlib import Path
import gi
gi.require_version("Gtk", "4.0")
from gi.repository import GdkX11, Gtk
from test_preview2_native import QA, codes, ptr, x, xt
from test_field_live_x11 import FieldWindow
from test_selection_live import source_gestures


class SaveGuard(FieldWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (960,600)

    def do_activate(self): QA.do_activate(self)

    def snap(self, name, scale, widget=None):
        for _ in range(5): yield
        self.capture_widget_png(Path(os.environ['TOUCH_TYPING_QA_OUTPUT']) / f'{name}-{scale}.png', widget)

    def block_profile(self):
        path = Path(os.environ['TOUCH_TYPING_QA_DATA_ROOT']) / 'TouchTypingStudio-QA' / 'progress.xml'
        path.parent.mkdir(parents=True, exist_ok=True)
        if path.is_file(): path.unlink()
        path.mkdir()
        return path

    def assert_kept(self, view, session):
        assert self.selection is view and self.mode == 'selection-live'
        assert view.state['session'] == session and self.live_save_blocked()
        assert view.state.get('saveError') or (view.state.get('practice') or {}).get('saveError')

    def cancel_guard(self, view, session):
        for _ in range(5): yield
        assert self.live_save_dialog and self.live_save_dialog.get_mapped()
        surface = self.live_save_dialog.get_surface()
        x.XSetInputFocus(ptr, GdkX11.X11Surface.get_xid(surface), 1, 0)
        xt.XTestFakeKeyEvent(ptr, codes["Esc"], 1, 0)
        xt.XTestFakeKeyEvent(ptr, codes["Esc"], 0, 0)
        x.XFlush(ptr)
        for _ in range(8): yield
        assert self.live_save_dialog is None
        self.focus_window()
        for _ in range(5): yield
        self.assert_kept(view,session)

    def exercise(self):
        self.focus_window()
        for scale in (100,125):
            self.ui_scale.set_percent(scale)
            self.navigate('home'); self.open_reference_module('code')
            self.live_practice_seconds=600
            self.navigate('selection-live',selection_id='selection-tabs')
            for _ in range(15): yield
            self.focus_window(); view=self.selection
            assert not view.demo_active
            for gesture in source_gestures(view.state): yield from self.chord(gesture)
            yield from self.chord('LCtrl+Tab'); yield from self.chord('RCtrl+V')
            assert view.state['solved'] > 0
            blocked=self.block_profile()
            yield from self.chord('Esc')
            assert view.state['paused']
            yield from self.chord('Tab'); yield from self.chord('Enter')
            assert view.state['finished'] and view.state['practice']['saveError'], view.state
            session=view.state['session']; self.assert_kept(view,session)
            controls=view.practice_result_controls
            assert controls['save'].has_focus(), self.window.get_focus()
            assert not controls['repeat'].get_sensitive() and not controls['catalog'].get_sensitive()
            yield from self.snap('editor-save-error',scale)
            yield from self.chord('Tab')
            assert controls['discard'].has_focus()
            yield from self.chord('Tab')
            if controls.get('details') and controls['details'].has_focus(): yield from self.chord('Tab')
            assert controls['save'].has_focus()
            # Actual focus loss and return retain the pending result and clear held keys.
            popup=Gtk.Window(title='QA focus loss'); popup.present()
            for _ in range(8): yield
            x.XSetInputFocus(ptr,GdkX11.X11Surface.get_xid(popup.get_surface()),1,0); x.XFlush(ptr)
            for _ in range(8): yield
            self.assert_kept(view,session)
            popup.destroy(); self.focus_window()
            for _ in range(8): yield
            self.assert_kept(view,session)
            # Escape, home, changing lesson, and ordinary window close cannot discard.
            yield from self.chord('Esc')
            yield from self.cancel_guard(view,session)
            self.navigate('home')
            dialog=self.live_save_dialog
            assert dialog
            x.XSetInputFocus(ptr,GdkX11.X11Surface.get_xid(dialog.get_surface()),1,0); x.XFlush(ptr)
            for _ in range(5): yield
            assert dialog.get_widget_for_response(Gtk.ResponseType.CANCEL).has_focus()
            xt.XTestFakeKeyEvent(ptr,codes['Enter'],1,0); xt.XTestFakeKeyEvent(ptr,codes['Enter'],0,0); x.XFlush(ptr)
            for _ in range(8): yield
            assert self.live_save_dialog is None
            self.focus_window(); self.assert_kept(view,session)
            self.navigate('selection-live',selection_id='night-express'); yield from self.cancel_guard(view,session)
            self.window.close()
            assert self.window.get_mapped() and self.live_save_dialog
            x.XSetInputFocus(ptr, GdkX11.X11Surface.get_xid(self.live_save_dialog.get_surface()), 1, 0); x.XFlush(ptr)
            for _ in range(8): yield
            yield from self.snap('save-guard-dialog',scale,self.live_save_dialog)
            yield from self.cancel_guard(view,session)
            # Failed Enter repeats the write, never restarts the session.
            controls['save'].grab_focus(); yield from self.chord('Enter')
            self.assert_kept(view,session)
            blocked.rmdir()
            controls['save'].grab_focus(); yield from self.chord('Enter')
            for _ in range(10): yield
            assert not self.live_save_blocked() and view.state['session']==session
            assert blocked.is_file(), blocked
            yield from self.snap('editor-saved',scale)
            self.navigate('selection-catalog')
            assert self.selection is None
            print('PASS editor',scale,flush=True)

            # The Night Express host also keeps a pending practice delta.
            self.open_reference_module('code'); self.live_practice_seconds=600
            self.navigate('selection-live',selection_id='night-express')
            for _ in range(10): yield
            self.focus_window(); view=self.selection
            yield from self.chord('LCtrl+Enter')
            assert view.state['solved'] > 0
            blocked=self.block_profile()
            yield from self.chord('Esc'); yield from self.chord('Tab'); yield from self.chord('Enter')
            assert view.state['practice']['saveError'], view.state
            for _ in range(5): yield
            session=view.state['session']; self.assert_kept(view,session)
            assert view.practice_result_controls['save'].has_focus()
            yield from self.snap('express-save-error',scale)
            # Choosing the labelled exit still requires a separate confirmation.
            view.practice_result_controls['discard'].emit('clicked')
            yield from self.cancel_guard(view,session)
            view.practice_result_controls['discard'].emit('clicked')
            assert self.live_save_dialog
            dialog = self.live_save_dialog
            surface = dialog.get_surface()
            x.XSetInputFocus(ptr, GdkX11.X11Surface.get_xid(surface), 1, 0)
            dialog.get_widget_for_response(Gtk.ResponseType.ACCEPT).grab_focus()
            xt.XTestFakeKeyEvent(ptr, codes["Enter"], 1, 0)
            xt.XTestFakeKeyEvent(ptr, codes["Enter"], 0, 0)
            x.XFlush(ptr)
            for _ in range(10): yield
            self.focus_window()
            for _ in range(10): yield
            assert self.selection is None and self.mode=='selection-catalog'
            assert blocked.is_dir()
            blocked.rmdir()
            print('PASS express explicit discard',scale,flush=True)

            # Single-assignment error uses the same retry and discard affordances.
            self.open_reference_module('terminal'); self.live_practice_seconds=0
            self.navigate('selection-live',selection_id='field-basics-01')
            for _ in range(10): yield
            self.focus_window(); view=self.selection
            blocked=self.block_profile()
            while not view.state['finished']:
                coach=view.state['coach']
                if not coach['command']:
                    yield from self.chord('F1')
                    coach=view.state['coach']
                assert coach['command'], coach
                yield from self.text_line(view,coach['command'])
            assert view.state['saveError'], view.state
            for _ in range(8): yield
            session=view.state['session']; self.assert_kept(view,session)
            assert view.practice_result_controls['save'].has_focus(), self.window.get_focus()
            yield from self.snap('single-save-error',scale)
            yield from self.chord('Esc'); yield from self.cancel_guard(view,session)
            blocked.rmdir()
            view.practice_result_controls['save'].grab_focus(); yield from self.chord('Enter')
            for _ in range(10): yield
            assert not self.live_save_blocked() and view.state['session']==session and blocked.is_file()
            self.navigate('selection-catalog')
            print('PASS single assignment',scale,flush=True)
        print('PASS real write protection',flush=True)

if __name__ == '__main__':
    subprocess.run(['setxkbmap','-layout','us,ru','-option',''],check=True)
    app=SaveGuard(); status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
