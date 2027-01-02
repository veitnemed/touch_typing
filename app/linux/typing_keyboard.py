"""GTK keyboard guidance shared by lessons, exercise editing, and progress."""

from gi.repository import Gdk, Gsk, Gtk, Pango

from platform_linux import key_label
from studio_widgets import ViewSignals, add, bind_name, box, row, text
from visuals import HandView


def typing_area_width(body_width, viewport, factor):
    """A child can still report the previous board's minimum after resizing."""
    if viewport <= 0 or factor <= 0:
        return body_width
    return min(body_width, int(viewport / factor))


def needs_fn(key, profile):
    return (profile.get("keyboardProfile") == "matebook-d16" and
            profile.get("fnMode") == "hotkeys" and key.startswith("F") and key[1:].isdigit() and
            1 <= int(key[1:]) <= 12)


def physical_key_hint(key, profile):
    return ("Fn + " if needs_fn(key, profile) else "") + key_label(key)


class KeyboardView(Gtk.Box):
    def __init__(self, rows, function_row=True, matebook_deck=(), *, monochrome=False, deck_is_matebook=True):
        super().__init__(orientation=Gtk.Orientation.HORIZONTAL, spacing=5)
        self.add_css_class("keyboard")
        self.cells, self.aux_caps, self.aux_groups = {}, {}, {}
        self._painted = {}
        self.function_row = function_row
        self.monochrome = monochrome
        self.fixed_deck = bool(matebook_deck)
        self.matebook = self.fixed_deck and deck_is_matebook
        if self.fixed_deck:
            if self.matebook:
                self.add_css_class("matebook-deck")
            grid = Gtk.Grid(column_homogeneous=True, row_homogeneous=True)
            grid.set_hexpand(True)
            self.append(grid)
            main_caps = {cap["key"]: cap for line in rows for cap in line}
            for position in matebook_deck:
                key, label = position["key"], position["label"]
                cap = main_caps.get(key, {"en": label, "ru": label})
                cell = text("", "cap")
                if len(key) > 1:
                    cell.add_css_class("special")
                if position["row"] == 0 or position.get("alias") or position["height"] == 2:
                    cell.add_css_class("small-legend")
                if position["height"] == 2:
                    cell.add_css_class("half-height")
                if cap.get("anchor"):
                    cell.add_css_class("anchor")
                cell.set_xalign(.5)
                cell.set_justify(Gtk.Justification.CENTER)
                cell.set_ellipsize(Pango.EllipsizeMode.END)
                grid.attach(cell, position["column"], position["row"], position["width"], position["height"])
                self.cells[key] = cell, cap
                if position["group"] == "pad":
                    self.aux_caps[key] = position
            return
        main = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=1)
        main.set_hexpand(True)
        self.append(main)
        functions = [{"key": k, "units": 1, "en": k, "ru": k} for k in
                     ("Esc", *[f"F{i}" for i in range(1, 13)], "Print")]
        def extra(key, label):
            return {"key": key, "units": 1.25, "en": label, "ru": label}
        for items in ([functions] if function_row else []) + list(rows):
            caps = []
            for cap in items:
                if not function_row and cap["key"] in ("Up", "Down", "Left", "Right"):
                    continue
                caps.append(cap)
                if cap["key"] == "RAlt":
                    if not function_row:
                        caps.append(extra("Menu", "Menu"))
            line = Gtk.Grid(column_homogeneous=True)
            units = sum(item["units"] for item in caps)
            start, used = 0, 0
            for item in caps:
                key = item["key"]
                special = len(key) > 1
                cell = text("", "cap")
                if special:
                    cell.add_css_class("special")
                if key in ("LSuper", "RSuper"):
                    cell.add_css_class("windows-key")
                if item.get("anchor"):
                    cell.add_css_class("anchor")
                cell.set_xalign(.5)
                cell.set_ellipsize(Pango.EllipsizeMode.END)
                used += item["units"]
                end = round(60 * used / units)
                line.attach(cell, start, 0, end - start, 1)
                start = end
                self.cells[key] = (cell, item)
            main.append(line)

    def prepare_auxiliary(self, caps):
        if self.fixed_deck or not self.function_row or self.aux_caps:
            return
        for cap in caps:
            group = cap["group"]
            if group not in self.aux_groups:
                grid = Gtk.Grid(column_homogeneous=True, row_homogeneous=True, column_spacing=1, row_spacing=1)
                self.aux_groups[group] = grid
                self.append(grid)
            cell = text("", "cap", "special", "aux-cap")
            cell.set_xalign(.5)
            cell.set_size_request(30, -1)
            cell.set_ellipsize(Pango.EllipsizeMode.END)
            self.aux_groups[group].attach(cell, cap["column"], cap["row"], cap["width"], cap["height"])
            self.aux_caps[cap["key"]] = cap
            self.cells[cap["key"]] = (cell, {"en": cap["label"], "ru": cap["label"]})

    def paint(self, layout, keys=(), held=(), miss=None, finger_map=None, profile=None):
        finger_map = finger_map or {}
        profile = profile or {}
        matebook = profile.get("keyboardProfile") == "matebook-d16"
        if self.monochrome or profile.get("monochromeKeyboard"):
            self.add_css_class("monochrome")
        else:
            self.remove_css_class("monochrome")
        self.prepare_auxiliary(profile.get("keyboardAux", ()))
        held, targets = set(held), set(keys)
        activity = held | {miss}
        # On the MateBook the printed alternative for Home etc. is in the
        # number block. If a dedicated Home actually arrives it remains visible.
        nav = {"Home", "End", "PageUp", "PageDown", "Insert"}
        pad_aliases = {cap["key"]: cap.get("alias") for cap in self.aux_caps.values() if cap["group"] == "pad"}
        aliases = {pad: alias for pad, alias in pad_aliases.items() if matebook and alias in nav and alias in targets}
        visible = (targets - set(aliases.values())) | set(aliases) | activity
        for group, grid in self.aux_groups.items():
            grid.set_visible(any(k in self.aux_caps and self.aux_caps[k]["group"] == group for k in visible))
        language = "ru" if layout == "RU" else "en"
        shifted = bool(held & {"LShift", "RShift"})
        base = (language, shifted, matebook, profile.get("fnMode"))
        for key, (cell, cap) in self.cells.items():
            same_key = ("F11", "Print") if key == "F11" and matebook else (key,)
            finger = next((finger_map[item] for item in (*same_key, aliases.get(key)) if item in finger_map),
                          cap.get("finger", ""))
            target = key in aliases or key in targets or len(same_key) == 2 and "Print" in targets
            down = key in held or len(same_key) == 2 and "Print" in held
            # This cache belongs to one fixed set of GTK cells. A layout or
            # Shift change repaints every caption, a normal stroke only the
            # previous and next keys. Progress overlays own separate styles.
            appearance = (base, finger, aliases.get(key), target, down, miss in same_key)
            if self._painted.get(key) == appearance:
                continue
            self._painted[key] = appearance
            if key == "Print":
                cell.set_visible(not matebook)
            color_class = f"finger-{finger}" if isinstance(finger, int) and 0 <= finger <= 9 else "finger-unassigned"
            for style in cell.get_css_classes():
                if style.startswith("finger-") and style != color_class:
                    cell.remove_css_class(style)
            cell.add_css_class(color_class)
            caption = cap[language]
            if shifted:
                caption = cap.get(language + "Shift") or caption
            label = {"LSuper": "⊞", "RSuper": "⊞", "Space": "Пробел", "Print": "PrtSc",
                     "CapsLock": "Caps Lock"}.get(key, caption)
            if self.matebook and key in ("F11", "F12"):
                secondary = "PrtSc" if key == "F11" else "Ins"
                label = f"{key}\n{secondary}" if profile.get("fnMode") == "functions" else f"{secondary}\n{key}"
            alias = pad_aliases.get(key)
            if self.matebook and alias:
                short = {"PageUp": "PgUp", "PageDown": "PgDn", "Insert": "Ins", "Delete": "Del",
                         "Up": "↑", "Down": "↓", "Left": "←", "Right": "→"}.get(alias, alias)
                label += "\n" + short
            cell.set_label(label)
            if key in aliases:
                cell.set_tooltip_text(f"{key_label(key)} · {aliases[key]} на цифровом блоке")
            elif needs_fn(key, profile):
                cell.set_tooltip_text(physical_key_hint(key, profile) +
                                      (" · полноэкранный режим" if key == "F11" else ""))
            elif key == "Print" and profile.get("keyboardProfile") == "matebook-d16" and profile.get("fnMode") == "hotkeys":
                cell.set_tooltip_text("PrtSc · снимок экрана без Fn")
            else:
                cell.set_tooltip_text(key_label(key))
            for name, enabled in (("target", target), ("held", down), ("miss", miss in same_key)):
                if enabled:
                    cell.add_css_class(name)
                else:
                    cell.remove_css_class(name)


class _GuideFit(Gtk.LayoutManager):
    """Keep the keys and both hands inside the line's allocation during resize."""

    def do_measure(self, widget, orientation, for_size):
        # Quarter-key grids have their own intrinsic minimum, independent
        # of the preferred width that reflow() requests. Do not let it
        # widen the surrounding text, clock and controls.
        measure = widget.get_first_child().measure(orientation, -1)
        if orientation == Gtk.Orientation.HORIZONTAL:
            return min(300, measure[0]), measure[1], -1, -1
        return measure

    def do_allocate(self, widget, width, height, baseline):
        child = widget.get_first_child()
        minimum = child.measure(Gtk.Orientation.HORIZONTAL, -1)[0]
        if 0 < width < minimum:
            factor = width / minimum
            child.allocate(minimum, height, -1, Gsk.Transform.new().scale(factor, factor))
        else:
            child.allocate(width, height, -1, None)


class LessonGuide(Gtk.Box):
    def __init__(self, rows, function_row=True, *, monochrome=False, fit_viewport=False):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=4)
        self.add_css_class("lesson-guide")
        self.rows, self.function_row = rows, function_row
        self.monochrome = monochrome
        self.board = KeyboardView(rows, function_row, monochrome=monochrome)
        self.board.add_css_class("key-deck")
        self.board.set_hexpand(False)
        self.board.set_valign(Gtk.Align.CENTER)
        self.hands = {side: HandView(side) for side in ("left", "right")}
        self.panel = row(24)
        self.panel.set_halign(Gtk.Align.CENTER)
        add(self.panel, self.hands["left"], self.board, self.hands["right"])
        self.label = text("", "dim", "finger-caption")
        self.label.set_ellipsize(Pango.EllipsizeMode.END)
        self.label.set_xalign(.5)
        if fit_viewport:
            viewport = Gtk.Box()
            viewport.append(self.panel)
            viewport.set_layout_manager(_GuideFit())
            self.append(viewport)
        else:
            self.append(self.panel)
        self.append(self.label)
        self.guide_width = 0
        self.compact = False
        self.show_keys = self.show_hands = True
        self.matebook_deck = ()
        self.deck_profile = None
        self.reflow(1140)

    def set_paint_outline(self, enabled):
        if enabled:
            self.add_css_class("paint-outline")
        else:
            self.remove_css_class("paint-outline")
        for hand in self.hands.values():
            hand.queue_draw()

    def set_functions(self, show):
        if show == self.function_row and getattr(self.board, "deck_profile", None) == self.deck_profile:
            return
        self.function_row = show
        self.panel.remove(self.board)
        self.board = KeyboardView(self.rows, show, self.matebook_deck, monochrome=self.monochrome,
                                  deck_is_matebook=self.deck_profile == "matebook-d16")
        self.board.deck_profile = self.deck_profile
        self.board.add_css_class("key-deck")
        self.board.set_hexpand(False)
        self.board.set_valign(Gtk.Align.CENTER)
        self.panel.insert_child_after(self.board, self.hands["left"])
        width, self.guide_width = self.guide_width, 0
        self.reflow(width, self.compact)

    def reflow(self, width, compact=False):
        width = max(400 if compact else 606, width)
        if width == self.guide_width and compact == self.compact:
            return
        self.guide_width, self.compact = width, compact
        hand_width = (max(64, min(94, round(width * .123))) if compact
                      else max(88, min(158, round(width * .115))))
        gap = 8 if compact else 12 if width < 1040 else 22
        # Reserve space only for visible fingers; both aids may be enabled
        # independently and the keyboard keeps its familiar color mapping.
        side_room = 2 * (hand_width + gap) if self.show_hands else 0
        board_width = width - side_room - (12 if compact else 66)
        self.board.set_size_request(max(300 if compact else 390, min(790, board_width)), -1)
        self.panel.set_spacing(gap)
        for picture in self.hands.values():
            picture.set_size_request(hand_width, round(hand_width * 1.09))

    def paint(self, profile, layout, targets=(), held=(), miss=None, notes="", chosen=()):
        selected = profile.get("keyboardProfile", "matebook-d16")
        entry = next((item for item in profile.get("keyboardProfiles", ()) if item["id"] == selected), None)
        self.matebook_deck = entry["deck"] if entry else profile.get("matebookDeck", ()) if selected == "matebook-d16" else ()
        self.deck_profile = selected if self.matebook_deck else None
        self.set_functions(self.function_row)
        if (self.show_keys, self.show_hands) != (profile["showKeys"], profile["showHands"]):
            self.show_keys, self.show_hands = profile["showKeys"], profile["showHands"]
            width, self.guide_width = self.guide_width, 0
            self.reflow(width, self.compact)
        self.board.paint(layout, targets, held, miss, targets if isinstance(targets, dict) else None, profile)
        self.board.set_visible(self.show_keys)
        for picture in self.hands.values():
            picture.set_visible(profile["showHands"])
            picture.highlight(chosen)
        self.label.set_label(notes)
        self.label.set_tooltip_text(notes or None)
        self.label.set_visible(bool(notes) and profile["showHands"])

        self.set_visible(profile["showKeys"] or profile["showHands"])


def frequent_mistakes(accuracy, target, words_only):
    """Filter first, so symbol errors cannot hide a word drill."""
    ranked = []
    for key, sample in (accuracy or {}).items():
        value = target(key)
        if not value or words_only and not value.isalpha():
            continue
        recent = sample.get("recentMisses", 0) > 0
        attempts = sample.get("recentAttempts" if recent else "attempts", 0)
        misses = (sample["recentMisses"] if recent else attempts - sample.get("correct", 0)
                  if attempts else sample.get("historyMisses", 0))
        if misses <= 0 or attempts and misses > attempts:
            continue
        score = sample.get("focusScore", misses / (attempts + 40))
        ranked.append((not recent, -score, -misses, attempts, key, "Пробел" if value == " " else value))
    ranked.sort()
    return [(key, caption, -negative) for older, _, negative, _, key, caption in ranked[:3]
            if older == ranked[0][0]]


def session_span(count):
    return ("за последнее занятие" if count == 1 else f"за {count} занятия" if 2 <= count <= 4
            else f"за {count} занятий" if count else "за всё время")


class TypingProgressView(Gtk.Box):
    def __init__(self, profile, width, start_review=None, selections=None, words_only=True):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=12)
        self.add_css_class("progress-card")
        self.set_halign(Gtk.Align.CENTER)
        self.profile = {**profile, "showKeys": True, "showHands": False}
        self.bands = profile["typing"]["accuracyBands"]
        self.guide = LessonGuide(profile["keyboard"], function_row=False, fit_viewport=True)
        self.guide.add_css_class("progress-guide")
        self.guide.paint(self.profile, "EN")
        self.guide.reflow(width)
        board = self.guide.board
        board.add_css_class("progress-keyboard")
        board.set_focusable(True)
        board.set_accessible_role(Gtk.AccessibleRole.GROUP)
        self.keys = board.cells
        self.details = text("", "progress-key-details", wrap=True)
        self.details.set_xalign(.5)
        self.details.set_justify(Gtk.Justification.CENTER)
        self.accuracy = {}
        self.selected = None
        self.layout, self.layer = "EN", "base"
        self.selected_keys = selections if selections is not None else {}
        self.suggestions = []
        self.start_review = start_review
        self.view_signals = ViewSignals()
        for key, (cell, _) in self.keys.items():
            clicked = Gtk.GestureClick(button=1)
            self.view_signals.connect(clicked, "pressed", self.key_clicked, key)
            cell.add_controller(clicked)
        keyboard = Gtk.EventControllerKey()
        self.view_signals.connect(keyboard, "key-pressed", self.browse_keys)
        board.add_controller(keyboard)
        self.legend = legend = row(15, "progress-legend")
        legend.set_halign(Gtk.Align.CENTER)
        self.band_labels = {}
        for band in self.bands:
            marker = box(Gtk.Orientation.VERTICAL, 0, "progress-swatch", "accuracy-" + band["id"])
            marker.set_valign(Gtk.Align.CENTER)
            if band["id"] == "strong":
                self.green_min = profile["typing"]["greenMinimum"]
                values = range(self.green_min, profile["typing"]["greenMaximum"] + 1)
                self.threshold = Gtk.DropDown.new_from_strings([f"от {v}%" if v < 100 else "100%" for v in values])
                self.threshold.set_selected(band["minimum"] - self.green_min)
                self.threshold.set_tooltip_text("Порог зелёного цвета для всех раскладок")
                bind_name(self.threshold, "Порог зелёного цвета")
                legend.append(add(row(6), marker, self.threshold))
            else:
                label = self.band_labels[band["id"]] = text(band["title"])
                legend.append(add(row(6), marker, label))
        practice = box(Gtk.Orientation.VERTICAL, 8, "progress-practice")
        self.heading = text("Работа над ошибками", "progress-practice-heading")
        self.heading.set_xalign(.5)
        self.add_mistakes = self.view_signals.button("", self.add_frequent, "reference-quiet")
        self.selection_note = text("Нажмите буквы на схеме или используйте стрелки и пробел", "progress-selection-note", wrap=True)
        self.selection_note.set_xalign(.5)
        self.words_only = Gtk.CheckButton(label="Только слова в нижнем регистре")
        self.words_only.set_halign(Gtk.Align.CENTER)
        self.words_only.set_active(words_only)
        self.view_signals.connect(self.words_only, "toggled", lambda *_: self.update_selection())
        self.start_button = self.view_signals.button("Начать тренировку", self.begin_review, "reference-primary")
        self.start_button.set_halign(Gtk.Align.CENTER)
        self.start_button.set_sensitive(False)
        controls = row(12, "progress-practice-controls")
        controls.set_halign(Gtk.Align.CENTER)
        add(controls, self.heading, self.words_only, self.add_mistakes, self.start_button)
        add(practice, controls, self.selection_note)
        add(self, practice, self.guide, self.details, legend)

    def apply_bands(self, bands):
        self.bands = bands
        for band in bands:
            if band["id"] in self.band_labels:
                self.band_labels[band["id"]].set_label(band["title"])
        self.threshold.set_selected(bands[-1]["minimum"] - self.green_min)
        self.paint(self.layout, self.accuracy, self.layer)

    def chosen(self):
        return self.selected_keys.setdefault((self.layout, self.layer), set())

    def target(self, key):
        if key == "Space" and self.layer == "base":
            return " "
        if key not in self.keys or key.startswith("Num") or key in ("Up", "Down", "Left", "Right"):
            return ""
        cap = self.keys[key][1]
        field = self.layout.lower() + ("Shift" if self.layer == "symbols" else "")
        value = cap.get(field, "")
        return value if len(value) == 1 else ""

    def add_frequent(self):
        self.chosen().update(key for key, _, _ in self.suggestions)
        self.update_selection()
        (self.start_button if self.start_button.get_sensitive() else self.guide.board).grab_focus()

    def update_selection(self):
        selected = self.chosen()
        selected.intersection_update(key for key in self.keys if self.target(key))
        words = self.words_only.get_active()
        self.suggestions = frequent_mistakes(self.accuracy, self.target, words)
        self.history_only = any(record.get("historyMisses") for record in (self.accuracy or {}).values())
        suggested = [key for key, _, _ in self.suggestions]
        recent = any(self.accuracy[key].get("recentMisses") for key in suggested)
        sessions = self.accuracy[suggested[0]]["recentSessions"] if recent else 0
        heading = "Ошибки из истории" if self.history_only else "Частые ошибки " + session_span(sessions)
        self.heading.set_visible(not self.suggestions)
        self.add_mistakes.set_visible(bool(suggested and (selected or self.history_only)))
        names = ", ".join(caption for _, caption, _ in self.suggestions)
        counts = "recentAttempts" if recent else "attempts"
        summary = "   ·   ".join(f"{caption} ×{misses}" if self.history_only else
                               f"{caption}  {misses} из {self.accuracy[key][counts]}"
                               for key, caption, misses in self.suggestions)
        if self.suggestions:
            self.add_mistakes.set_label("Добавить " + names)
            self.add_mistakes.set_sensitive(any(key not in selected for key in suggested))
            self.add_mistakes.set_tooltip_text(heading + " — " + summary)
            bind_name(self.add_mistakes, "Добавить клавиши. " + heading + ". " + summary)
        invalid_words = words and any(not self.target(key).isalpha() for key in selected)
        auto = not selected and suggested and not self.history_only
        self.start_button.set_label("Отработать " + names if auto else "Начать тренировку")
        self.start_button.set_sensitive(bool(self.start_review and (selected or auto) and not invalid_words))
        note = ("Для режима слов выберите только буквы" if invalid_words else
                f"Выбрано клавиш: {len(selected)} · нажмите ещё раз, чтобы убрать" if selected else
                heading + "   ·   " + summary if summary else
                "Выберите клавиши на схеме · стрелки и пробел")
        self.selection_note.set_label(note)
        for key, (cell, _) in self.keys.items():
            if auto and key in suggested:
                cell.add_css_class("progress-key-focus")
            else:
                cell.remove_css_class("progress-key-focus")
            if self.target(key):
                cell.add_css_class("progress-key-available")
            else:
                cell.remove_css_class("progress-key-available")
            if key in selected:
                cell.add_css_class("progress-key-chosen")
            else:
                cell.remove_css_class("progress-key-chosen")

    def begin_review(self):
        if self.start_review and self.start_button.get_sensitive():
            keys = sorted(self.chosen()) or [key for key, _, _ in self.suggestions]
            self.start_review(self.layout, self.layer, keys, self.words_only.get_active())

    def band(self, percent):
        value = -1 if percent is None else percent
        return next(band["id"] for band in reversed(self.bands) if value >= band["minimum"])

    @staticmethod
    def percentage(record):
        attempts = record.get("attempts") or 0
        return record["correct"] * 100 // attempts if attempts else None

    def key_clicked(self, _gesture, _count, _x, _y, key):
        self.guide.board.grab_focus()
        self.select_key(key)
        self.toggle_key(key)

    def toggle_key(self, key):
        if not self.target(key):
            return
        selected = self.chosen()
        selected.remove(key) if key in selected else selected.add(key)
        self.update_selection()

    def browse_keys(self, _controller, keyval, _keycode, modifiers):
        if modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK):
            return False
        if keyval in (Gdk.KEY_Return, Gdk.KEY_KP_Enter, Gdk.KEY_space) and self.selected:
            self.toggle_key(self.selected)
            return True
        if keyval not in (Gdk.KEY_Left, Gdk.KEY_Right, Gdk.KEY_Home, Gdk.KEY_End):
            return False
        names = [name for name, (cell, _) in self.keys.items() if cell.get_mapped()]
        if not names:
            return False
        if keyval == Gdk.KEY_Home:
            index = 0
        elif keyval == Gdk.KEY_End:
            index = len(names) - 1
        elif self.selected not in names:
            known_keys = self.accuracy or {}
            index = next((index for index, name in enumerate(names) if name in known_keys), 0)
        else:
            index = (names.index(self.selected) + (-1 if keyval == Gdk.KEY_Left else 1)) % len(names)
        self.select_key(names[index])
        return True

    def select_key(self, key):
        if self.selected in self.keys:
            self.keys[self.selected][0].remove_css_class("progress-key-selected")
        self.selected = key
        if key in self.keys:
            cell = self.keys[key][0]
            cell.add_css_class("progress-key-selected")
        if self.accuracy is None:
            self.details.set_label("Не удалось загрузить статистику. Выберите раскладку, чтобы повторить.")
        elif key in self.keys:
            self.details.set_label(self.keys[key][0].get_tooltip_text())
        elif self.history_only:
            self.details.set_label("В истории есть ошибки. Точность по клавишам появится после новых нажатий.")
        else:
            self.details.set_label("Цвет и число на клавише — за всё время. Выбрать вручную можно стрелками и пробелом." if self.accuracy else
                                   "Точность появится после первых нажатий в разделе «Печать». Клавиши уже можно выбрать для тренировки.")
        bind_name(self.guide.board, "Клавиатура · " + self.details.get_label())

    def paint(self, layout, accuracy, layer="base"):
        self.layout, self.layer = layout, layer
        self.accuracy = accuracy
        # Repaint original legends before writing the current layer's counts.
        self.guide.board._painted.clear()
        for cell, _ in self.keys.values():
            if getattr(cell, "_attempt_count", False):
                cell.remove_css_class("small-legend")
                cell._attempt_count = False
        self.guide.paint(self.profile, layout, held=("LShift",) if layer == "symbols" else ())
        for key, (cell, _) in self.keys.items():
            sample = accuracy.get(key, {}) if accuracy is not None else {}
            percent = self.percentage(sample)
            for band in self.bands:
                cell.remove_css_class("accuracy-" + band["id"])
            attempts = sample.get("attempts", 0)
            cell.add_css_class("accuracy-" + self.band(percent if attempts >= 10 else None))
            detail = ("нет данных" if percent is None else
                      f"{percent}% · {sample['correct']} из {sample['attempts']} верно")
            caption = " ".join(cell.get_label().splitlines())
            if attempts:
                cell._attempt_count = not cell.has_css_class("small-legend")
                cell.set_label(cell.get_label().splitlines()[0] + "\n" + str(attempts))
                cell.add_css_class("small-legend")
            selectable = "можно выбрать для тренировки" if self.target(key) else "нельзя выбрать для тренировки"
            label = f"{caption} · {detail}"
            if sample.get("historyMisses"):
                label = f"{caption} · ошибок в истории: {sample['historyMisses']} · точность неизвестна"
            if sample.get("recentAttempts"):
                label += (f" · {session_span(sample['recentSessions'])} "
                          f"{sample['recentAttempts'] - sample['recentMisses']} из {sample['recentAttempts']} верно")
            if sample.get("legacyAttempts"):
                label += f" · до обновления {sample['legacyCorrect']} из {sample['legacyAttempts']}"
            cell.set_tooltip_text(label)
            bind_name(cell, label + " · " + selectable)
        self.update_selection()
        self.select_key(self.selected)
