"""Editor and draft widgets for a single hotkey preset."""

from uuid import uuid4

from gi.repository import Gtk, Pango
from platform_linux import chord_label
from practice_widgets import ReferenceGlyph, dropdown
from studio_widgets import add, bind_name, box, button, catalog_heading, clear, expand, row, scroll, text

def category_glyph(category, size=21):
    glyph = ReferenceGlyph({"VS Code": "code", "Chrome": "chrome", "Windows": "windows",
                            "Терминал": "terminal"}.get(category, "practice"), size)
    glyph.set_tooltip_text(category or "Общие")
    return glyph


def shortcut_group_order(groups, order):
    groups = dict.fromkeys(groups)
    return [group for group in order if group in groups] + [group for group in groups if group not in order]


class ShortcutPresetEditor:
    def __init__(self, host):
        self.host = host
        self.page = host.page
        self.preset_edit = host.preset_edit
        self.preset_draft = host.preset_draft

    def build(self):
        self.page.add_css_class("preset-page")
        self.page.add_css_class("preset-editor")
        self.page.set_spacing(9)
        back = button("← К наборам", lambda: self.host.navigate("shortcut-presets"), "reference-quiet")
        heading = catalog_heading("Настройка набора" if self.preset_edit else "Новый набор", back=back)
        self.page.append(heading)
        catalog = self.host.call("shortcut-presets") if self.host.ensure_menu_engine() else None
        if catalog is None:
            return
        rules = self.host.library["shortcutPresetRules"]
        capacity, frequencies = rules["capacity"], rules["frequencies"]
        preset = next((entry for entry in catalog["presets"] if entry["id"] == self.preset_edit), None)
        if self.preset_edit and preset is None:
            self.page.append(text("Этот набор был удалён.", "muted"))
            return
        original = {item["id"]: item for item in preset["items"]} if preset else {}
        title, self.preset_items, recorded, custom_titles, categories = self.preset_draft or (
            preset["title"] if preset else "", {item_id: item["weight"] for item_id, item in original.items()}, {},
            {item_id: item["customTitle"] for item_id, item in original.items() if item.get("customTitle")},
            {item_id: item["customCategory"] for item_id, item in original.items() if item.get("customCategory")})
        skills = {entry["skill"]["id"]: entry["skill"] for entry in self.host.visible_skills()}
        skills.update((item_id, dict(item, title=chord_label(item["keys"]), group="Записанные сочетания"))
                      for item_id, item in recorded.items())
        self.preset_title = bind_name(Gtk.Entry(), "Название набора")
        self.preset_title.set_max_length(80)
        self.preset_title.set_placeholder_text("Например, Навигация по коду")
        self.preset_title.set_text(title)
        builtin = bool(preset and preset["builtin"])
        self.preset_title.set_editable(not builtin)
        actions = row(8)
        save = button("Сохранить набор", lambda: apply(
            "shortcut-preset-save", title=self.preset_title.get_text(), frequencyLevels=len(frequencies),
            items=[{"id": item_id, "weight": weight, "customTitle": custom_titles.get(item_id),
                    "customCategory": categories.get(item_id)}
                   for item_id, weight in self.preset_items.items()],
            recorded=[dict(recorded[item_id], title=custom_titles.get(item_id, ""),
                           category=categories.get(item_id, "")) for item_id in self.preset_items if item_id in recorded]), "reference-primary")
        self.preset_save = save
        self.preset_title.connect("changed", lambda *_: update_save())
        save.set_sensitive(bool(self.preset_title.get_text().strip()))
        save.set_tooltip_text("Сохранить набор · Ctrl+S")
        save.set_valign(Gtk.Align.CENTER)
        hint = text("Ctrl+S", "preset-keys")
        heading.get_first_child().set_end_widget(add(row(7), hint, save))
        self.page.append(add(row(12), text("Название", "journey-caption"), expand(self.preset_title), actions))

        def apply(operation, **payload):
            if not self.host.ensure_menu_engine():
                return
            response = self.host.call(operation, id=self.preset_edit, **payload)
            if response is not None and not self.host.engine.storage_error:
                selected_id = response.get("selectedId") or self.preset_edit
                self.host.navigate("shortcut-presets", preset_edit=selected_id)

        if builtin and preset["modified"]:
            actions.append(button("Сбросить", lambda: self.host.confirm_action("Восстановить исходный состав и частоту?",
                           "Восстановить", lambda: apply("shortcut-preset-reset")), "reference-quiet"))
        elif preset and not builtin:
            actions.append(button("Удалить набор", lambda: self.host.confirm_action("Удалить этот набор?",
                           "Удалить", lambda: apply("shortcut-preset-delete")), "reference-quiet"))

        self.preset_search = bind_name(Gtk.SearchEntry(), "Поиск команды для добавления")
        self.preset_search.set_property("placeholder-text", "Название или сочетание")
        self.preset_members = box(gap=4)
        self.preset_choices = box(gap=4)
        for area in (self.preset_members, self.preset_choices):
            area.set_valign(Gtk.Align.START)
        member_scroll, choice_scroll = (expand(scroll(area, 128), True) for area in (self.preset_members, self.preset_choices))
        for scroller in (member_scroll, choice_scroll):
            scroller.set_overlay_scrolling(False)
        selected_heading = text("", "journey-name")
        create = button("Создать сочетание", lambda: self.host.navigate(
            "editor", command_editor="", preset_edit=self.preset_edit,
            preset_draft=(self.preset_title.get_text(), self.preset_items, recorded, custom_titles, categories)), "reference-quiet")
        capture_note = self.capture_note = text("", "journey-caption", wrap=True)
        capture_note.set_visible(False)

        action_name = self.action_name = bind_name(Gtk.Entry(), "Название действия в этом наборе")
        action_name.set_max_length(rules.get("nameLimit", 80))
        action_name.set_placeholder_text("Название действия (обязательно)")
        choices = ["Выберите категорию", *rules.get("categories", ["VS Code", "Chrome", "Windows"])]
        choices += sorted({skill.get("category", skill.get("group", "")) for skill in skills.values()} - set(choices) - {"", "Записанные сочетания"})
        choices += sorted(set(categories.values()) - set(choices))
        category_picker = self.category_picker = bind_name(dropdown(choices), "Категория команды")
        action_keys = self.action_keys = text("", "preset-keys")
        action_keys.set_ellipsize(Pango.EllipsizeMode.END)
        action_field = add(box(gap=4), action_keys, add(row(7), expand(action_name), category_picker))
        member_labels = {}
        selected = next(iter(self.preset_items), None)
        loading_action = False

        def skill_for(item_id):
            return original.get(item_id) or skills.get(item_id) or {"title": item_id, "available": False}

        def action_title(skill):
            title, keys = skill["title"], skill.get("keys", "")
            return "" if not skill.get("builtIn") and title in (keys, chord_label(keys)) else title

        def member_title(item_id, skill):
            return custom_titles.get(item_id) or action_title(skill) or "Укажите название действия"

        def member_category(item_id, skill):
            return categories.get(item_id) or ("" if item_id in recorded else skill.get("category", skill.get("group", "Общие")))

        def update_save():
            missing = any(not member_title(item_id, skill_for(item_id)) or
                          member_title(item_id, skill_for(item_id)) == "Укажите название действия" or
                          not member_category(item_id, skill_for(item_id))
                          for item_id in self.preset_items if skill_for(item_id).get("available", True))
            save.set_sensitive(bool(self.preset_title.get_text().strip()) and not missing)
            save.set_tooltip_text("Заполните названия и категории команд" if missing else "Сохранить набор · Ctrl+S")

        def select_action(item_id, focus=False):
            nonlocal selected, loading_action
            selected = item_id
            for key, (name, _keys, _icon) in member_labels.items():
                if selected == key:
                    name.add_css_class("preset-selected")
                else:
                    name.remove_css_class("preset-selected")
            action_field.set_visible(item_id is not None)
            if item_id is None:
                return
            skill = skill_for(item_id)
            binding = chord_label(skill.get("keys", "")) or "Ввод текста"
            action_keys.set_label("Название действия · " + binding)
            action_keys.set_tooltip_text(binding)
            loading_action = True
            action_name.set_text(custom_titles.get(item_id) or action_title(skill))
            category = member_category(item_id, skill)
            if category and category not in choices:
                choices.append(category)
                category_picker.set_model(Gtk.StringList.new(choices))
            category_picker.set_selected(choices.index(category) if category else 0)
            loading_action = False
            if focus:
                action_name.grab_focus()

        def rename_action(entry):
            if loading_action or selected is None:
                return
            skill = skill_for(selected)
            value = entry.get_text().strip()
            if value and value != action_title(skill):
                custom_titles[selected] = value
            else:
                custom_titles.pop(selected, None)
            label, detail, _icon = member_labels[selected]
            caption = member_title(selected, skill)
            label.set_label(caption)
            label.set_tooltip_text(caption)
            detail.set_visible(detail.get_label() != caption)
            update_save()

        def change_category(control, *_):
            if loading_action or selected is None:
                return
            index = control.get_selected()
            if index >= len(choices):
                return
            if index:
                categories[selected] = choices[index]
            else:
                categories.pop(selected, None)
            label, detail, icon = member_labels[selected]
            parent = icon.get_parent()
            after = category_glyph(member_category(selected, skill_for(selected)))
            parent.remove(icon)
            parent.prepend(after)
            member_labels[selected] = (label, detail, after)
            update_save()

        action_name.connect("changed", rename_action)
        category_picker.connect("notify::selected", change_category)

        def capture_stopped():
            capture.set_label("Записать с клавиатуры")
            hint.set_visible(True)
            capture.set_sensitive(len(self.preset_items) < capacity)
            if capture_note.get_label().startswith("Нажимайте"):
                capture_note.set_visible(False)
            else:
                capture_note.set_label(capture_note.get_label().removesuffix(" Можно записать следующее."))

        def record_chord(keys):
            if not self.host.ensure_menu_engine():
                return
            if None in keys:
                capture_note.set_label("Клавиша не распознана. Попробуйте ещё раз или откройте редактор сочетаний.")
                return
            response = self.host.call("shortcut-preset-inspect", keys="+".join(keys), preset=self.preset_edit,
                                 title=self.preset_title.get_text())
            if not response:
                capture_note.set_label("Отпускайте все клавиши после каждого сочетания и попробуйте ещё раз.")
                return
            canonical = response["keys"]
            item_id = "recorded/" + uuid4().hex
            recorded[item_id] = {"id": item_id, "keys": canonical}
            skills[item_id] = dict(recorded[item_id], title=chord_label(canonical), group="Записанные сочетания")
            if response["title"]:
                custom_titles[item_id] = response["title"]
            self.preset_items[item_id] = 1
            capture_note.set_label("Добавлено «" + chord_label(canonical) + "». Укажите название и категорию.")
            fill_members()
            fill_choices()
            select_action(item_id)
            if len(self.preset_items) >= capacity:
                self.host.end_preset_capture()
                capture_note.set_label(f"В наборе уже {capacity} команд.")

        def toggle_capture():
            if self.host.preset_capture:
                self.host.end_preset_capture()
                return
            self.host.physical_keyboard.clear()
            self.host.preset_capture = (set(), [], record_chord, capture_stopped)
            capture.set_label("Готово")
            hint.set_visible(False)
            capture_note.set_label("Нажимайте сочетания по очереди, отпуская все клавиши. Esc — закончить.")
            capture_note.set_visible(True)
            capture.grab_focus()

        capture = button("Записать с клавиатуры", toggle_capture, "reference-primary")
        capture.connect("notify::has-focus", lambda widget, *_: None if widget.has_focus() else self.host.end_preset_capture())
        record_actions = add(row(7), expand(capture), expand(create))
        record_actions.set_homogeneous(True)
        sidebar = add(box(gap=8), text("Добавить команды", "journey-name"),
                      record_actions, capture_note, self.preset_search, choice_scroll)
        frequency_heading = text("Частота", "journey-caption")
        frequency_heading.set_xalign(.5)
        frequency_heading.set_tooltip_text("  ·  ".join(f"{i} — {label}" for i, label in enumerate(frequencies, 1)))
        frequency_column = Gtk.SizeGroup(mode=Gtk.SizeGroupMode.HORIZONTAL)
        frequency_column.add_widget(frequency_heading)
        remove_spacer = Gtk.Box()
        remove_spacer.add_css_class("preset-remove-spacer")
        member_heading = add(row(8), expand(selected_heading), frequency_heading, remove_spacer)
        member_heading.set_margin_end(8)
        members = add(box(gap=8), member_heading, member_scroll, action_field)
        for panel in (members, sidebar):
            panel.add_css_class("preset-card")
            panel.set_size_request(300, -1)
        self.page.append(expand(add(row(12), expand(members), expand(sidebar)), True))
        self.page.set_vexpand(True)

        def fill_choices(*from_search):
            clear(self.preset_choices)
            query = self.host.normalize_shortcut_query(self.preset_search.get_text())
            create.set_sensitive(len(self.preset_items) < capacity)
            capture.set_sensitive(bool(self.host.preset_capture) or len(self.preset_items) < capacity)
            groups = {}
            for item_id, skill in skills.items():
                if query in self.host.normalize_shortcut_query(" ".join((skill["title"], skill["keys"], skill["group"]))):
                    groups.setdefault(skill["group"], []).append((item_id, skill))
            for group in shortcut_group_order(groups, rules["groupOrder"]):
                heading = text(group, "preset-choice-heading")
                heading.set_ellipsize(Pango.EllipsizeMode.END)
                self.preset_choices.append(heading)
                for item_id, skill in groups[group]:
                    chosen = item_id in self.preset_items
                    action = button("✓" if chosen else "+", lambda i=item_id: add_member(i), "reference-quiet")
                    action.add_css_class("preset-choice-toggle")
                    action.set_tooltip_text("Уже в наборе" if chosen else "Добавить в набор")
                    action.set_sensitive(not chosen and len(self.preset_items) < capacity)
                    bind_name(action, ("Уже в наборе · " if chosen else "Добавить · ") + skill["title"])
                    self.preset_choices.append(item_line(skill, action))
            if not groups:
                self.preset_choices.append(text("Совпадений нет", "journey-caption"))
            if from_search:
                choice_scroll.get_vadjustment().set_value(0)

        def item_line(skill, *actions, member_id=None):
            caption = skill["title"] if member_id is None else member_title(member_id, skill)
            name = text(caption, "command-name")
            name.set_wrap(True)
            name.set_wrap_mode(Pango.WrapMode.WORD_CHAR)
            name.set_lines(2)
            name.set_ellipsize(Pango.EllipsizeMode.END)
            name.set_tooltip_text(caption)
            binding = chord_label(skill.get("keys", "")) or "Ввод текста"
            if not skill.get("available", True):
                binding += "  ·  Сейчас недоступно"
            details = add(box(gap=2), name)
            subtitle = text(binding, "preset-keys")
            subtitle.set_ellipsize(Pango.EllipsizeMode.END)
            subtitle.set_tooltip_text(binding)
            subtitle.set_visible(binding != caption)
            details.append(subtitle)
            icon = category_glyph(member_category(member_id, skill) if member_id is not None else skill.get("category", skill.get("group")))
            if member_id is not None:
                member_labels[member_id] = (name, subtitle, icon)
                edit = button("", lambda: select_action(member_id, focus=True), "reference-quiet")
                edit.set_child(ReferenceGlyph("edit", 17))
                edit.add_css_class("preset-rename")
                if member_id == selected:
                    name.add_css_class("preset-selected")
                edit.set_tooltip_text("Изменить название действия")
                bind_name(edit, "Изменить название «" + caption + "»")
                return add(row(8, "preset-command"), icon, expand(details), edit, *actions)
            return add(row(8, "preset-command"), icon, expand(details), *actions)

        def add_member(item_id):
            if len(self.preset_items) >= capacity:
                return
            self.preset_items[item_id] = 1
            fill_members()
            fill_choices()
            select_action(item_id)
            self.preset_search.grab_focus()

        def remove_member(item_id):
            del self.preset_items[item_id]
            custom_titles.pop(item_id, None)
            categories.pop(item_id, None)
            fill_members()
            fill_choices()
            if selected == item_id:
                select_action(next(iter(self.preset_items), None))
            self.preset_search.grab_focus()

        def fill_members():
            clear(self.preset_members)
            member_labels.clear()
            selected_heading.set_label(f"Состав набора · {len(self.preset_items)}")
            frequency_heading.set_visible(bool(self.preset_items))
            for item_id, weight in self.preset_items.items():
                skill = skill_for(item_id)
                spin = Gtk.SpinButton.new_with_range(1, len(frequencies), 1)
                spin.set_numeric(True)
                spin.set_alignment(.5)
                spin.set_width_chars(2)
                spin.set_max_width_chars(2)
                spin.set_valign(Gtk.Align.CENTER)
                spin.add_css_class("preset-frequency")
                spin.set_value(weight)

                def set_frequency(control, i=item_id, title=skill["title"]):
                    value = control.get_value_as_int()
                    self.preset_items[i] = value
                    frequency = frequencies[value - 1]
                    control.set_tooltip_text(f"{value} · {frequency}")
                    bind_name(control, f"Частота для «{title}». {frequency}")

                set_frequency(spin)
                spin.connect("value-changed", set_frequency)
                frequency_column.add_widget(spin)
                remove = button("", lambda i=item_id: remove_member(i), "preset-member-remove")
                cross = Gtk.Image.new_from_icon_name("window-close-symbolic")
                cross.set_pixel_size(12)
                remove.set_child(cross)
                remove.set_halign(Gtk.Align.CENTER)
                remove.set_valign(Gtk.Align.CENTER)
                bind_name(remove, "Убрать «" + skill["title"] + "» из набора")
                self.preset_members.append(item_line(skill, spin, remove, member_id=item_id))
            update_save()

        self.preset_search.connect("changed", fill_choices)
        fill_members()
        fill_choices()
        select_action(selected)
        (self.preset_search if builtin else self.preset_title).grab_focus()
