"""The optional five-chapter Live story, projected from the catalog."""
from pathlib import Path
from gi.repository import GLib, Gtk
from platform_linux import ROOT
from selection_live import MissionMark
from studio_widgets import add, bind_name, box, button, expand, row, scroll, text


def story_image():
    root = Path(__file__).resolve().parent
    for path in (root / 'web' / 'night.jpg', root.parent / 'assets' / 'web' / 'night.jpg',
                 ROOT / 'web' / 'night.jpg', ROOT.parent / 'assets' / 'web' / 'night.jpg'):
        if path.is_file(): return path
    return None


class BroadcastPage(Gtk.Box):
    def __init__(self, host, serial):
        super().__init__(orientation=Gtk.Orientation.VERTICAL)
        self.host, self.serial = host, serial
        chapters = [c for c in serial.get('chapters', ()) if isinstance(c, dict)]
        available = [c for c in chapters if c.get('available')]
        current = serial.get('current')
        self.selected = next((c for c in available if c.get('id') == current), available[-1] if available else None)
        compact = 0 < host.window.get_height() <= 800
        page = box(Gtk.Orientation.VERTICAL, 10 if compact else 14, 'broadcast-page')
        page.set_halign(Gtk.Align.CENTER); page.set_hexpand(True)
        page.set_size_request(760 if not compact else 700, -1)
        top = row(10, 'broadcast-nav')
        back = button('‹  К тренировкам', host.leave_broadcast, 'reference-quiet')
        top.append(back); page.append(top)

        image = story_image()
        hero = Gtk.Overlay(); hero.add_css_class('broadcast-hero')
        hero.set_size_request(-1, 164 if compact else 220)
        if image:
            picture = Gtk.Picture.new_for_filename(str(image))
            picture.set_content_fit(Gtk.ContentFit.COVER)
            picture.set_can_shrink(True)
            hero.set_child(picture)
        else:
            hero.set_child(box(Gtk.Orientation.VERTICAL, 0, 'broadcast-hero-fallback'))
        veil = box(Gtk.Orientation.VERTICAL, 5, 'broadcast-hero-copy')
        veil.set_halign(Gtk.Align.FILL); veil.set_valign(Gtk.Align.FILL)
        veil.set_hexpand(True); veil.set_vexpand(True)
        dateline = text(str(serial.get('dateline') or ''), 'broadcast-date')
        title = text(str(serial.get('title') or 'Второе включение'), 'broadcast-title', wrap=True)
        lead = text(str(serial.get('lead') or ''), 'broadcast-lead', wrap=True)
        lead.set_max_width_chars(55); lead.set_lines(2)
        self.action = button('', self.start, 'broadcast-action')
        self.action.set_halign(Gtk.Align.START)
        add(veil, dateline, title, lead, self.action)
        hero.add_overlay(veil); hero.set_measure_overlay(veil, False)
        page.append(hero)
        summary = str(serial.get('summary') or '').strip()
        if summary:
            line = text(summary, 'broadcast-summary', wrap=True)
            line.set_lines(2); page.append(line)
        listing = box(Gtk.Orientation.VERTICAL, 0, 'broadcast-chapters')
        self.rows = {}
        for chapter in chapters:
            available = bool(chapter.get('available'))
            index = chapter.get('index') or 0
            title = str(chapter.get('title') or '') if available else f'Глава {index}'
            card = button('', lambda c=chapter: self.select(c), 'broadcast-chapter')
            card.set_sensitive(available)
            icon = MissionMark(str(chapter.get('icon') or ''), 25) if chapter.get('icon') else text(f'{index:02}', 'broadcast-number')
            icon.set_size_request(34, 30)
            titles = box(Gtk.Orientation.VERTICAL, 1)
            titles.append(text(title, 'broadcast-chapter-title', wrap=True))
            description = str(chapter.get('receipt') or chapter.get('skill') or '') if available else ''
            if description:
                sub = text(description, 'broadcast-chapter-detail', wrap=True)
                sub.set_lines(2); titles.append(sub)
            trailing = str(chapter.get('time') or '') if available else ''
            if available and chapter.get('complete'):
                trailing += '  ·  ✓'
            elif available and chapter.get('collected') and chapter.get('required'):
                trailing += f"  ·  {chapter['collected']}/{chapter['required']}"
            card.set_child(add(row(10), icon, expand(titles), text(trailing, 'broadcast-chapter-time')))
            bind_name(card, f'{title}. {description}. {trailing}')
            self.rows[str(chapter.get('id') or '')] = card
            listing.append(card)
        page.append(listing)
        self.append(expand(scroll(page), True))
        self.refresh_selection()
        GLib.idle_add(self.focus_action)

    def focus_action(self):
        if self.action.get_mapped() and self.action.get_sensitive():
            self.action.grab_focus()
        return GLib.SOURCE_REMOVE

    def select(self, chapter):
        if chapter.get('available'):
            self.selected = chapter
            self.refresh_selection()

    def refresh_selection(self):
        ident = (self.selected or {}).get('id')
        for key, card in self.rows.items():
            if key == ident: card.add_css_class('broadcast-selected')
            else: card.remove_css_class('broadcast-selected')
        self.action.set_sensitive(bool(ident))
        complete = bool((self.selected or {}).get('complete'))
        collected = int((self.selected or {}).get('collected') or 0)
        self.action.set_label('Повторить главу' if complete else 'Продолжить главу' if collected else 'Начать главу')

    def start(self):
        if not self.selected: return
        self.host.live_practice_seconds = 600
        self.host.navigate('selection-live', selection_id=self.selected['id'])
