"""Real GTK paint frames, daylight outlines and paint through guide gaps."""
import random

from gi.repository import GLib
from test_paint_x11 import PaintWindow
from test_typing_mixed_native import out
from test_typing_visuals_x11 import Picture


class PaintVisuals(PaintWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (1600, 900)

    def bounds(self, widget):
        valid, area = widget.compute_bounds(self.window)
        assert valid
        return (round(area.get_x()), round(area.get_y()),
                round(area.get_width()), round(area.get_height()))

    def exercise(self):
        self.focus_window()
        self.library = self.call('settings', typingVisualEffects=False, typingPaint=True,
                                 keys=True, hands=True)
        for language in ('RU', 'EN'):
            yield from self.os_layout(language)
            self.navigate('typing')
            yield from self.activate_button(self.typing_catalog_tabs['course'])
            yield from self.activate_button(self.typing_catalog_tabs[language])
            lesson = 'lesson:reading-' + language.lower() + '-words'
            yield from self.activate_button(self.true_type_buttons[lesson])
            stage = self.typing_arcade
            assert stage.paint_enabled and not stage.enabled
            assert self.guide.board.get_mapped() and all(h.get_mapped() for h in self.guide.hands.values())
            assert self.guide not in stage.paint_guards
            stage.paint_field.random = random.Random(17)
            yield from self.delay(120)
            clean_path = out / ('paint-266-' + language.lower() + '-clean.png')
            self.capture_widget_png(clean_path)
            clean = Picture(clean_path)
            yield from self.chord(self.state['key'])
            birth = stage.paint_field.active[-1].born
            for index, milliseconds in enumerate((70, 180, 370, 650, 1020)):
                while GLib.get_monotonic_time() < birth + milliseconds * 1000:
                    yield
                self.screenshot('paint-266-' + language.lower() + '-frame-' + str(index))
            assert not stage.paint_field.active
            for _ in range(99):
                yield from self.chord(self.state['key'])
            yield from self.delay(1050)
            path = out / ('paint-266-' + language.lower() + '-scene.png')
            self.capture_widget_png(path)
            painted = Picture(path)
            gx, gy, gw, gh = self.bounds(self.guide)
            protected = [self.bounds(self.guide.board), self.bounds(self.guide.label),
                         *(self.bounds(h) for h in self.guide.hands.values())]
            changed = 0
            for y in range(max(gy, 0), min(gy + gh, painted.height)):
                for x in range(max(gx, 0), min(gx + gw, painted.width)):
                    if any(px <= x < px + pw and py <= y < py + ph for px, py, pw, ph in protected):
                        continue
                    changed += max(abs(a - b) for a, b in zip(clean.at(x, y)[:3], painted.at(x, y)[:3])) > 5
            assert changed > 500, ('guide background still cut out', language, changed)
            if language == 'RU':
                bx, by, bw, bh = self.bounds(self.guide.board)
                white = max(sum(min(painted.at(x, y)[:3]) > 245 for x in range(bx + 15, bx + bw - 15))
                            for y in range(by, by + 7))
                assert white > (bw - 30) * .8, ('missing single white deck border', white, bw)
                yield from self.click_card(self.typing_paint_toggle)
                assert not self.guide.has_css_class('paint-outline')
                yield from self.delay(100)
                self.screenshot('paint-266-ru-off')
                yield from self.click_card(self.typing_paint_toggle)
                assert self.guide.has_css_class('paint-outline')
            print('PASS paint guide gaps', language, changed, 'actual scene', painted.width, painted.height, flush=True)
            yield from self.activate_button(self.finish_button)
        print('PASS smooth native paint frames and daylight guide outlines', flush=True)


if __name__ == '__main__':
    import subprocess
    subprocess.run(['setxkbmap', '-layout', 'us,ru', '-option', ''], check=True)
    app = PaintVisuals()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
