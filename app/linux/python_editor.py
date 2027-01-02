"""Local scratchpad for the assisted Python trainer. No interpreter is involved."""

from gi.repository import Gdk, GLib, Gtk, Pango
from platform_linux import EngineError
from studio_widgets import add, bind_name, box, button, expand, row, text


class PythonEditor(Gtk.Window):
    def __init__(self, studio):
        super().__init__(transient_for=studio.window, modal=True, title="Свой код · Python")
        self.studio = studio
        self.set_default_size(max(680, min(1120, studio.window.get_width() - 72)),
                              max(440, min(840, studio.window.get_height() - 76)))
        self.add_css_class("python-editor")
        self.add_css_class("arcade-window")
        if studio.window.has_css_class("reference-light"):
            self.add_css_class("reference-light")
        self.pending = 0
        self.names = []
        self.issues = []
        self.index = 0
        self.original = None
        self.confirmation = None
        self.loaded = ""
        self.locked = False
        self.set_decorated(False)
        content = box(gap=14)
        content.add_css_class("editor-form")
        self.set_child(content)
        heading = text("Свой код", "journey-section-title")
        self.name = bind_name(Gtk.Entry(placeholder_text="Название для сохранения", max_length=60),
                              "Название фрагмента")
        self.library = bind_name(Gtk.DropDown(), "Сохранённые фрагменты Python")
        self.library.set_size_request(166, -1)
        factory = Gtk.SignalListItemFactory()
        factory.connect("setup", lambda f, item: item.set_child(Gtk.Label(
            max_width_chars=22, ellipsize=Pango.EllipsizeMode.END, xalign=0)))
        factory.connect("bind", lambda f, item: item.get_child().set_label(item.get_item().get_string()))
        self.library.set_factory(factory)
        self.delete = button("Удалить", self.remove, "reference-quiet")
        self.save = button("Сохранить", self.store, "reference-quiet")
        self.save.set_tooltip_text("Сохранить на этом компьютере · Ctrl+S")
        self.undo_format = button("Вернуть оригинал", self.restore, "reference-quiet")
        self.format_button = button("Выровнять", self.format_code, "reference-quiet")
        self.undo_format.set_visible(False)
        content.append(add(row(10), expand(heading), self.undo_format, self.format_button))
        content.append(add(row(8), self.library, self.delete, expand(self.name), self.save))
        self.editor = bind_name(Gtk.TextView(monospace=True, wrap_mode=Gtk.WrapMode.NONE,
                                            left_margin=8, right_margin=8, top_margin=8, bottom_margin=8,
                                            pixels_above_lines=2, pixels_below_lines=2), "Исходный код Python")
        self.buffer = self.editor.get_buffer()
        rose = Gdk.RGBA()
        rose.parse("#a81c35" if self.has_css_class("reference-light") else "#ff99a6")
        self.mark = self.buffer.create_tag("problem", underline=Pango.Underline.ERROR, underline_rgba=rose, foreground_rgba=rose)
        self.scroller = Gtk.ScrolledWindow(vexpand=True, hexpand=True, child=self.editor)
        content.append(self.scroller)
        self.status = text("", "muted", wrap=True)
        self.status.set_lines(2)
        self.status.set_ellipsize(Pango.EllipsizeMode.END)
        self.next_issue = button("К ошибке", self.jump, "reference-quiet")
        self.next_issue.set_visible(False)
        self.confirm = button("", self.confirm_action, "reference-quiet")
        self.confirm.set_visible(False)
        content.append(add(row(8), expand(self.status), self.next_issue, self.confirm))
        self.start = button("Начать", self.practice, "reference-primary")
        self.start.set_tooltip_text("Начать тренировку · Ctrl+Enter")
        footer = add(row(8), button("Назад", self.close, "reference-quiet"),
                     expand(Gtk.Box()), self.start)
        content.append(footer)
        self.sync_library()
        self.library.connect("notify::selected", self.choose)
        self.buffer.connect("changed", self.edited)
        self.buffer.connect("paste-done", lambda *_: self.format_code())
        self.name.connect("changed", lambda *_: self.cancel_confirmation())
        self.connect("close-request", self.on_close)
        keys = Gtk.EventControllerKey()
        keys.set_propagation_phase(Gtk.PropagationPhase.CAPTURE)
        keys.connect("key-pressed", self.on_key)
        self.add_controller(keys)
        self.check()

    def on_close(self, *_):
        self.cancel_timeout()
        self.cancel_confirmation()
        self.set_visible(False)
        if getattr(self.studio, "typing_start_options", {}).get("mode") == "CodeCustom":
            self.studio.typing_start_options = {}
        card = getattr(self.studio, "custom_python_card", None)
        if card and card.get_mapped():
            card.grab_focus()
        return True

    def on_key(self, _, key, code, mods):
        if key == Gdk.KEY_Escape:
            if self.confirmation:
                self.cancel_confirmation()
                self.check()
            else:
                self.close()
            return True
        if mods & Gdk.ModifierType.CONTROL_MASK:
            if key in (Gdk.KEY_Return, Gdk.KEY_KP_Enter):
                self.practice()
                return True
            if Gdk.keyval_to_unicode(key) in (ord("s"), ord("ы")):
                self.store()
                return True
        return False

    def call(self, command, **options):
        try:
            result = self.studio.engine.call(command, **options)
        except EngineError as exc:
            self.message(str(exc), True)
            return None
        return result

    def sync_library(self, title=""):
        self.locked = True
        self.entries = self.studio.library["typing"].get("pythonSnippets", [])
        names = ["Новый фрагмент"] + [item["title"] for item in self.entries]
        if not self.library.get_model() or self.names != names:
            self.names = names
            self.library.set_model(Gtk.StringList.new(names))
        self.selected = names.index(title, 1) if title in names[1:] else 0
        self.library.set_selected(self.selected)
        self.delete.set_visible(self.selected != 0)
        self.locked = False

    def code(self):
        return self.buffer.get_text(*self.buffer.get_bounds(), True)

    def cancel_timeout(self):
        if self.pending:
            GLib.source_remove(self.pending)
            self.pending = 0

    def edited(self, *_):
        self.cancel_timeout()
        self.cancel_confirmation()
        self.next_issue.set_visible(False)
        self.start.set_sensitive(False)
        if self.original is not None and self.code() != self.proposal:
            self.original = None
            self.undo_format.set_visible(False)
        self.pending = GLib.timeout_add(160, self.after_edit)

    def after_edit(self):
        self.pending = 0
        self.check()
        return GLib.SOURCE_REMOVE

    def message(self, message, error=False):
        self.status.set_label(message)
        self.status.set_tooltip_text(message)
        (self.status.add_css_class if error else self.status.remove_css_class)("snippet-error")

    def set_code(self, code, original=None):
        self.original = None
        self.buffer.set_text(code)
        self.original = original
        self.proposal = code if original is not None else None
        self.undo_format.set_visible(original is not None)
        self.buffer.place_cursor(self.buffer.get_start_iter())
        self.editor.scroll_mark_onscreen(self.buffer.get_insert())
        self.editor.grab_focus()

    def format_code(self):
        self.check(formatting=True)

    def restore(self):
        if self.original is not None:
            self.set_code(self.original)
            self.check()

    def check(self, formatting=False):
        self.cancel_timeout()
        source = self.code()
        self.cancel_confirmation()
        self.start.set_sensitive(False)
        self.format_button.set_sensitive(bool(source.strip()))
        self.save.set_sensitive(bool(source.strip()))
        if not source.strip():
            self.issues = []
            self.message("Вставьте код из буфера обмена · Ctrl+V")
            self.next_issue.set_visible(False)
            return False
        if len(source) > 16000:
            self.issues = []
            self.buffer.remove_tag(self.mark, *self.buffer.get_bounds())
            self.message("Выберите фрагмент до 16 000 знаков.", True)
            self.next_issue.set_visible(False)
            self.save.set_sensitive(False)
            return False
        reply = self.call("typing-check-python", codeText=source)
        if not reply:
            return False
        self.issues = reply["issues"]
        if formatting and reply["changed"]:
            self.set_code(reply["formattedText"], source)
            self.cancel_timeout()
            self.issues = reply["formattedIssues"]
        self.buffer.remove_tag(self.mark, *self.buffer.get_bounds())
        self.index = 0
        for issue in self.issues:
            self.buffer.apply_tag(self.mark, *self.bounds(issue))
        self.next_issue.set_visible(bool(self.issues))
        if self.issues:
            self.describe()
            return False
        self.start.set_sensitive(True)
        self.message("Проверьте отступы перед стартом." if self.original is not None else "")
        return True

    def bounds(self, issue):
        _, start = self.buffer.get_iter_at_line(max(0, issue["line"] - 1))
        if issue["column"] > 1:
            start.forward_chars(issue["column"] - 1)
        end = start.copy()
        end.forward_chars(issue["length"])
        return start, end

    def describe(self):
        issue = self.issues[self.index]
        count = f'  ·  {self.index + 1}/{len(self.issues)}' if len(self.issues) > 1 else ""
        self.message(f'Строка {issue["line"]}, столбец {issue["column"]}{count}   {issue["message"]}', True)
        self.next_issue.set_label("К ошибке")

    def jump(self):
        if not self.issues:
            return
        if self.next_issue.get_label() == "Следующая":
            self.index = (self.index + 1) % len(self.issues)
            self.describe()
        start, end = self.bounds(self.issues[self.index])
        self.editor.grab_focus()
        self.buffer.select_range(start, end)
        self.editor.scroll_to_iter(start, 0.15, False, 0, 0)
        if len(self.issues) > 1:
            self.next_issue.set_label("Следующая")

    def ask(self, message, label, action):
        self.confirmation = action
        self.next_issue.set_visible(False)
        self.confirm.set_label(label)
        self.confirm.set_visible(True)
        self.message(message)

    def cancel_confirmation(self):
        self.confirmation = None
        self.confirm.set_visible(False)

    def confirm_action(self):
        action = self.confirmation
        self.cancel_confirmation()
        if action:
            action()

    def choose(self, *_):
        if self.locked:
            return
        index = self.library.get_selected()
        if index == self.selected or index > len(self.entries):
            return

        def load():
            item = self.entries[index - 1] if index else {"title": "", "codeText": ""}
            self.sync_library(item["title"])
            self.name.set_text(item["title"])
            self.loaded = item["codeText"]
            self.set_code(self.loaded)
            self.check()

        if self.code() != self.loaded or self.name.get_text() != (self.names[self.selected] if self.selected else ""):
            self.locked = True
            self.library.set_selected(self.selected)
            self.locked = False
            self.ask("Открыть без сохранения текущих изменений?", "Открыть", load)
        else:
            load()

    def store(self, overwrite=False):
        self.check()
        if not self.save.get_sensitive():
            return
        title = self.name.get_text().strip()
        if not title:
            self.message("Укажите название для сохранения.")
            self.name.grab_focus()
            return
        if not overwrite and any(entry["title"].casefold() == title.casefold() for entry in self.entries):
            self.ask(f'Заменить «{title}»?', "Заменить", lambda: self.store(True))
            return
        result = self.call("typing-save-python", title=title, codeText=self.code(), overwrite=overwrite)
        if result:
            self.studio.library = result
            self.loaded = self.code()
            self.sync_library(title)
            self.message("Сохранено на этом компьютере." if not self.issues else "Черновик сохранён.")
            if self.issues:
                self.next_issue.set_visible(True)

    def remove(self):
        title = self.entries[self.selected - 1]["title"]

        def delete():
            result = self.call("typing-delete-python", title=title)
            if result:
                self.studio.library = result
                self.sync_library()
                self.loaded = ""
                self.message("Удалено из списка. Текст остался в редакторе.")
        self.ask(f'Удалить «{title}» из сохранённых?', "Удалить", delete)

    def practice(self):
        if not self.check():
            self.jump()
            return
        self.studio.start_python_snippet(self.code())
