"""The optional five-chapter Live story, projected from the catalog."""
from pathlib import Path
from gi.repository import Gdk, GLib, Gtk
from platform_linux import ROOT
from selection_live import MissionMark
from studio_widgets import add, bind_name, box, button, clear, expand, row, scroll, text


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
        top.append(back)
        folder = serial.get('folder') or {}
        self.folder_items = [v for v in (folder.get('items') or []) if isinstance(v, dict)]
        self.correction = str(folder.get('correction') or '').strip()
        self.folder_button = None
        if self.folder_items:
            self.folder_button = button('Папка смены  →', self.open_folder, 'broadcast-folder-entry')
            top.append(self.folder_button)
        page.append(top)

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
        dateline = text(f"{serial.get('dateline') or ''}  ·  Вымышленная история", 'broadcast-date')
        self.dateline = dateline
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
        self.stack = Gtk.Stack()
        self.stack.set_transition_type(Gtk.StackTransitionType.NONE)
        self.stack.add_named(scroll(page), 'map')
        if self.folder_items:
            self.build_folder()
        self.append(expand(self.stack, True))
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

    def build_folder(self):
        page = box(Gtk.Orientation.VERTICAL, 0, 'shift-folder')
        page.set_halign(Gtk.Align.CENTER)
        page.set_hexpand(True)
        page.set_size_request(700, -1)
        nav = row(12, 'shift-folder-nav')
        nav.append(button('‹  К истории', self.close_folder, 'reference-quiet'))
        nav.append(text('Папка смены', 'shift-folder-name'))
        nav.append(text('Вымышленная история', 'broadcast-date'))
        page.append(nav)
        columns = row(0, 'shift-folder-columns')
        self.folder_list = box(Gtk.Orientation.VERTICAL, 2, 'shift-folder-list')
        self.folder_list.set_size_request(190, -1)
        self.folder_entries = []
        if self.correction:
            self.add_folder_entry('Утреннее опровержение', None)
        for item in self.folder_items:
            self.add_folder_entry(str(item.get('title') or 'Материал'), item)
        self.folder_content = box(Gtk.Orientation.VERTICAL, 0, 'shift-folder-content')
        self.folder_scroll = scroll(self.folder_content)
        self.folder_scroll.set_hexpand(True); self.folder_scroll.set_vexpand(True)
        columns.append(self.folder_list); columns.append(self.folder_scroll)
        page.append(expand(columns, True))
        self.stack.add_named(page, 'folder')
        self.folder_index = 0
        self.show_folder_entry(0)

    def add_folder_entry(self, label, item):
        index = len(self.folder_entries)
        control = button(label, lambda: self.show_folder_entry(index), 'shift-folder-item')
        control.set_halign(Gtk.Align.FILL)
        control.get_child().set_wrap(True)
        control.get_child().set_xalign(0)
        self.folder_list.append(control)
        self.folder_entries.append((control, item))
        keys = Gtk.EventControllerKey()
        keys.connect('key-pressed', self.folder_keys, index)
        control.add_controller(keys)

    def folder_keys(self, controller, keyval, keycode, state, index):
        if keyval in (Gdk.KEY_Page_Down, Gdk.KEY_Page_Up):
            adjustment = self.folder_scroll.get_vadjustment()
            direction = 1 if keyval == Gdk.KEY_Page_Down else -1
            adjustment.set_value(max(adjustment.get_lower(), min(
                adjustment.get_upper() - adjustment.get_page_size(),
                adjustment.get_value() + direction * adjustment.get_page_size() * .8)))
            return True
        if keyval in (Gdk.KEY_Up, Gdk.KEY_Down):
            index = max(0, min(len(self.folder_entries)-1, index + (1 if keyval == Gdk.KEY_Down else -1)))
            self.show_folder_entry(index)
            self.folder_entries[index][0].grab_focus()
            return True
        return False

    def open_folder(self):
        self.stack.set_visible_child_name('folder')
        self.folder_entries[self.folder_index][0].grab_focus()

    def close_folder(self):
        self.stack.set_visible_child_name('map')
        if self.folder_button and self.folder_button.get_mapped(): self.folder_button.grab_focus()

    def show_folder_entry(self, index):
        self.folder_index = index
        for i, (control, _) in enumerate(self.folder_entries):
            if i == index: control.add_css_class('shift-folder-current')
            else: control.remove_css_class('shift-folder-current')
            control.update_property([Gtk.AccessibleProperty.DESCRIPTION],
                                    ['Выбранный материал' if i == index else 'Материал'])
        clear(self.folder_content)
        _, item = self.folder_entries[index]
        if item is None:
            self.folder_content.append(text('Утреннее опровержение', 'shift-folder-title', wrap=True))
            for paragraph in self.correction.split('\n'):
                if paragraph.strip(): self.folder_content.append(text(paragraph.strip(), 'shift-folder-paragraph', wrap=True))
        else:
            tag = str(item.get('tag') or '')
            if tag: self.folder_content.append(text(tag, 'shift-folder-kicker'))
            self.folder_content.append(text(str(item.get('title') or ''), 'shift-folder-title', wrap=True))
            report = str(item.get('report') or '').strip()
            voice = str(item.get('voice') or '').strip()
            call = str(item.get('call') or '').strip()
            if report: self.folder_section('В эфире · 21:00', report, 'shift-folder-report')
            if voice: self.folder_section('Звонок' + (' · ' + call if call else ''), voice, 'shift-folder-voice')
            document = str(item.get('document') or '').strip()
            proof = str(item.get('proof') or '').strip()
            if document or proof: self.folder_section(document or 'Документ', proof, 'shift-folder-proof')
            held = str(item.get('held') or '').strip()
            if held: self.folder_content.append(text('Убрали из выпуска · ' + held, 'shift-folder-meta', wrap=True))
            caption = str(item.get('caption') or '').strip()
            if caption: self.folder_content.append(text('Файл · ' + caption, 'shift-folder-meta', wrap=True))
            if item.get('sent'): self.folder_content.append(text('Передано', 'shift-folder-meta', wrap=True))
        self.folder_scroll.get_vadjustment().set_value(0)

    def folder_section(self, label, value, style):
        group = box(Gtk.Orientation.VERTICAL, 5, 'shift-folder-section', style)
        group.append(text(label, 'shift-folder-label', wrap=True))
        if value: group.append(text(value, 'shift-folder-paragraph', wrap=True))
        self.folder_content.append(group)
