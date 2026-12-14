"""Render terminal content and handle its scroll viewport."""

import re

from gi.repository import Graphene, Pango

from lab_render import ink


class TerminalSurface:
    def terminal_rows(self, output, width, size=13, family=None):
        original, columns, cached = self._terminal_wrap
        metrics = (width, size, family)
        if output == original and metrics == columns:
            return cached
        rows = []
        for line in output:
            line = line.expandtabs(8)
            layout = self.text_layout(line, size, mono=family is None, family=family or "Noto Sans")
            layout.set_width(width * Pango.SCALE)
            layout.set_wrap(Pango.WrapMode.CHAR)
            encoded = line.encode("utf-8")
            rows.extend(encoded[row.start_index:row.start_index + row.length].decode("utf-8")
                        for row in layout.get_lines_readonly())
        self._terminal_wrap = output, metrics, rows
        return rows

    def field_terminal_window(self, window, width, height):
        model = self.scene.get("terminalWindow") or {}
        powershell = (self.scene.get("terminal") or {}).get("shell") == "powershell"
        maximized = model.get("maximized", True)
        if maximized:
            x, y, w, h = 0, 0, width, height
        else:
            dx, dy, dw, dh = self.field_terminal_desktop(width, height, powershell)
            w, h = max(90, dw * .78), max(70, dh * .78)
            x, y = dx + (dw - w) / 2, dy + (dh - h) / 2
            self.fill("rgba(0,0,0,.35)", x + 5, y + 6, w, h, 5)
            self.fill("#6686a1" if powershell else "#57545a", x - 1, y - 1, w + 2, h + 2)
        header = 30 if powershell else 46
        self.fill("#f3f3f3" if powershell else "#3b0029", x, y, w, header)
        title = str(model.get("title") or ("Windows PowerShell" if powershell else "Терминал"))
        if powershell:
            self.label(title, x + 12, y + 7, 12, "#222222", width=max(1, w - 158))
        else:
            tw = self.text_width(title, 13)
            self.label(title, x + max(12, (w - tw) / 2), y + 14, 13, "#ffffff", bold=True, width=max(1, w - 190))
        menu_x = x + w - (162 if powershell else 151)
        for dy in (0, 5, 10):
            self.fill("#343434" if powershell else "#ffffff", menu_x + 10, y + (9 if powershell else 15) + dy, 13, 1.5)
        if self.terminal_command:
            self._nb_hit((menu_x, y + 3, 32, header - 6), "shell:menu", "Меню терминала", path="")
        for i, (action, symbol, hint) in enumerate((("minimize", "−", "Свернуть"), ("maximize", "□", "Развернуть"), ("close", "×", "Закрыть"))):
            bx = x + w - (122 if powershell else 112) + i * (40 if powershell else 36)
            if not powershell:
                self.fill("#5d2448", bx + 4, y + 11, 24, 24, 12)
            self.label(symbol, bx + (11 if not powershell else 12), y + (12 if not powershell else 5), 14,
                       "#ffffff" if not powershell else "#2c2c2c")
            if self.terminal_command:
                self._nb_hit((bx, y + 3, 34, header - 6), "shell:" + action, hint, path="")
        self.terminal(window, x, y + header, w, max(0, h - header), field_window=True)
        if model.get("menu"):
            self.field_terminal_menu(model, x, y, w, h, header, menu_x, powershell)

    def field_terminal_menu(self, model, x, y, w, h, header, menu_x, powershell):
        rows = model.get("rows") or []
        panel_w = min(265, max(90, w - 12))
        px = max(x + 6, min(x + w - panel_w - 6, menu_x + 30 - panel_w))
        py = y + header - 2
        header_height = 0
        offsets, total = [], 7 + header_height
        for row in rows:
            if row.get("separator"):
                total += 10
            offsets.append(total)
            total += 32 if str(row.get("label") or "").strip() else 0
        panel_h = min(total + 7, max(24, y + h - py - 6))
        index = model.get("index", 0)
        index = index if isinstance(index, int) else 0
        scroll = min(max(0, total + 7 - panel_h), max(0, (offsets[index] + 39 - panel_h) if 0 <= index < len(offsets) else 0))
        self.fill("#d0d0d0" if powershell else "#4a3b46", px, py, panel_w, panel_h, 5)
        self.fill("#ffffff" if powershell else "#302c30", px + 1, py + 1, panel_w - 2, panel_h - 2, 4)
        if self.terminal_command:
            self._nb_hit((x, y, w, h), "shell:dismiss", "Закрыть меню", path="")
        self.snapshot.push_clip(self.rect(px + 1, py + 1, panel_w - 2, panel_h - 2))
        clip_top = py + 3 + header_height
        self.snapshot.push_clip(self.rect(px + 1, clip_top, panel_w - 2, max(0, panel_h - 4 - header_height)))
        for i, row in enumerate(rows):
            ry = py + offsets[i] - scroll
            if not str(row.get("label") or "").strip():
                if row.get("separator"):
                    self.fill("#dddddd" if powershell else "#555055", px + 8, ry - 5, panel_w - 16, 1)
                continue
            if ry + 32 <= clip_top or ry >= py + panel_h:
                continue
            if row.get("separator"):
                self.fill("#dddddd" if powershell else "#555055", px + 8, ry - 5, panel_w - 16, 1)
            enabled = bool(row.get("enabled", True))
            if i == index and enabled:
                self.fill("#e8e8e8" if powershell else "#4c474c", px + 5, ry, panel_w - 10, 30, 5)
            color = ("#222222" if powershell else "#f1edf0") if enabled else ("#999999" if powershell else "#827d82")
            label, shortcut = str(row.get("label") or ""), str(row.get("shortcut") or "")
            self.label(label, px + 15, ry + 8, 12, color, width=max(1, panel_w - 110))
            sw = min(85, self.text_width(shortcut, 11))
            self.label(shortcut, px + panel_w - sw - 13, ry + 9, 11, color, width=sw + 1)
            if enabled and self.terminal_command and ry >= clip_top and ry + 32 <= py + panel_h:
                self._nb_hit((px + 5, ry, panel_w - 10, 30), "shell:option", label, path=str(i))
        self.snapshot.pop()
        self.snapshot.pop()

    def scroll_terminal(self, delta):
        key, _, limit, _, _ = self._terminal_view
        stamp, offset = self._terminal_scroll[key]
        self._terminal_scroll[key] = (stamp, min(limit, max(0, offset + delta)))
        self.queue_draw()

    def terminal_wheel(self, dy):
        if self.scene.get("fieldMission") and (self.scene.get("terminalWindow") or {}).get("menu"):
            return False
        if not dy or not self._terminal_view or not self.notebook_interaction_clear():
            return False
        _, (x, y, w, h), limit, _, _ = self._terminal_view
        if not limit or not self._notebook_pointer_pos:
            return False
        px, py = self._notebook_pointer_pos
        if not (x <= px < x + w and y <= py < y + h):
            return False
        step = max(1, round(abs(dy) * 3))
        self.scroll_terminal(step if dy < 0 else -step)
        return True

    def terminal_viewport_key(self, key, shift):
        if self.scene.get("fieldMission") and self.presentation_app == "terminal":
            # The Live engine owns Shift+PageUp/PageDown and historyOffset.
            return False
        if not shift or key not in ("PageUp", "PageDown") or not self._terminal_view or not self.notebook_interaction_clear():
            return False
        _, _, _, page, focused = self._terminal_view
        if not focused:
            return False
        self.scroll_terminal(page if key == "PageUp" else -page)
        return True

    def terminal(self, window, x, y, w, h, embedded=False, field_window=False):
        self._terminal_completion_cells = []
        self._terminal_completion_baseline = None
        terminal = self.scene.get("terminal", {})
        powershell = terminal.get("shell") == "powershell"
        background = "#181818" if embedded else "#012456" if powershell else "#300a24" if field_window else "#291726"
        self.fill(background, x, y, w, h)
        if w < 60 or h < 28:
            return
        value = self.scene.get("terminalInput", "")
        key = (window.get("id"), window.get("activeTerminalId"))
        active = window.get("active") and self.notebook_interaction_clear()
        focused = (active and not (field_window and self.scene.get("_fieldFinished"))
                   and (not embedded or window.get("focus") in ("terminal", "reverse-search")))
        stamp = (terminal.get("lastCommand"), terminal.get("cwd"), value)
        if field_window:
            stamp += (self.scene.get("historyOffset", 0), (self.scene.get("terminalWindow") or {}).get("zoom", 0))
        previous, offset = self._terminal_scroll.get(key, (stamp, 0))
        if not active or previous != stamp:
            offset = 0
        completion = window.get("terminalCompletion") if focused and not offset else None
        options = completion.get("options", []) if completion is not None else []
        selected = completion.get("index", -1) if completion is not None else -1
        zoom = (self.scene.get("terminalWindow") or {}).get("zoom", 0) if field_window else 0
        zoom = max(-1, min(1, zoom)) if isinstance(zoom, int) else 0
        font_size = (14 if field_window else 13) + 2 * zoom
        family = "Ubuntu Sans Mono,Ubuntu Mono,monospace" if field_window and not powershell else "Consolas,monospace" if field_window else None
        row_height, left = (font_size + 7 if field_window else 20), x + (8 if field_window else 16)
        capacity = max(0, int((h - 16 if field_window else h - 30) / row_height) - (1 if field_window else 0))
        width = max(1, int(w - (20 if field_window else 36)))
        # PSReadLine lays alternatives out in columns, not a second list of
        # command output. Keep a complete selected cell within the viewport.
        ps_menu = bool(field_window and powershell and completion is not None and options)
        menu_columns, menu_cell_width = 1, width
        if ps_menu:
            longest = max(self.text_layout(str(option), font_size, family=family).get_pixel_size()[0]
                          for option in options)
            menu_cell_width = min(width, max(72, longest + 18))
            menu_columns = max(1, min(len(options), int(width // menu_cell_width)))
            wanted_rows = (len(options) + menu_columns - 1) // menu_columns
            shelf = min(3, wanted_rows, max(0, capacity - 1))
        else:
            shelf = min(3, max(1, len(options)), max(0, capacity - 1)) if completion is not None else 0
        visible = capacity - shelf
        raw_output = tuple(terminal.get("output", []))
        history_offset = self.scene.get("historyOffset", 0)
        history_mode = isinstance(history_offset, int) and history_offset > 0 and bool(raw_output)
        if history_mode and not field_window:
            raw_end = max(1, len(raw_output) - history_offset)
            history_rows = self.terminal_rows(raw_output[:raw_end], width)
            first = 0 if raw_end == 1 else max(0, len(history_rows) - visible)
            for index, line in enumerate(history_rows[first:first + visible]):
                self.label(line, left, y + 8 + index * row_height, 13,
                           "#e7effb" if powershell else "#dccfdc", width=width, mono=True)
            return
        if history_mode:
            raw_output = raw_output[:max(1, len(raw_output) - history_offset)]
        output = self.terminal_rows(raw_output, width, font_size, family)
        limit = max(0, len(output) - visible)
        offset = min(limit, offset)
        if active:
            self._terminal_view = (key, (x, y, w, h), limit, max(1, visible), focused)
            if key not in self._terminal_scroll and len(self._terminal_scroll) >= 32:
                self._terminal_scroll.pop(next(iter(self._terminal_scroll)))
            self._terminal_scroll[key] = (stamp, offset)
        end = len(output) - offset
        recent = output[max(0, end - visible):end]
        def draw_line(line, yy):
            if field_window and line.startswith("Тренажёр: "):
                if line.startswith("Тренажёр: │ "):
                    line = line[len("Тренажёр: "):]
                self.label(line, left, yy, font_size, "#f1c77c", width=width,
                           mono=family is None, family=family or "Noto Sans")
                return
            foreground = "#e7effb" if powershell else "#f2eaf0" if field_window else "#dccfdc"
            match = re.match(r"^([^\s@:]+@[^\s:]+:)([^$#]*)([$#] ?)", line) if field_window and not powershell else None
            if not match:
                self.label(line, left, yy, font_size, foreground, width=width, mono=family is None, family=family or "Noto Sans")
                return
            dx = 0
            for part, color in ((match.group(1), "#8ae234"), (match.group(2), "#729fcf"),
                                (match.group(3), foreground), (line[match.end():], foreground)):
                self.label(part, left + dx, yy, font_size, color, width=max(1, width - dx), family=family)
                dx += self.text_layout(part, font_size, family=family).get_size()[0] / Pango.SCALE
        for index, line in enumerate(recent):
            draw_line(line, y + 8 + index * row_height)
        if limit:
            track = max(1, h - 18)
            thumb = min(track, max(14, track * visible / len(output)))
            thumb_y = y + 9 + (track - thumb) * (1 - offset / limit)
            self.fill("#566272", x + w - 8, y + 9, 3, track, 1)
            self.fill("#a9bacb", x + w - 8, thumb_y, 3, thumb, 1)
        baseline = y + 8 + len(recent) * row_height
        if history_mode:
            return
        if offset:
            if not field_window:
                self.label(f"История вывода · До конца: {offset}", left, baseline, 11, "#a9bacb", width=width)
            return
        if terminal.get("followingLog"):
            status = ("Новая ошибка получена · просмотр продолжается" if terminal.get("logIncidentArrived")
                      else "Просмотр открыт · ожидаются новые записи")
            self.label(status, left, baseline, 12, "#f1c77c", width=width)
            return
        prefix = terminal.get("prompt") or ("student@ubuntu:" + terminal.get("cwd", "~").replace("/home/student", "~", 1) + "$ ")
        if window.get("focus") == "reverse-search":
            prefix = "Поиск «"
            query = window.get("query", "")
            value = query + "»  ›  " + (value if query and value else
                                         "Нет совпадений" if query else "Введите фрагмент команды")
        shift = self.units(prefix)
        field = dict(window, cursor=shift + window.get("cursor", 0), anchor=shift + window.get("anchor", 0))
        scroll_key = ("terminal", *key)
        if field_window and not value and window.get("focus") != "reverse-search":
            # A submitted or cleared command starts a new input line. Its
            # viewport must not inherit the previous long command's offset.
            self.field_scroll.pop(scroll_key, None)
        self.field(prefix + value, field, left, baseline, width, font_size, "#f2eaf0" if field_window else "#e5efe4",
                   mono=family is None, family=family or "Noto Sans", focused=focused,
                   scroll_key=scroll_key, caret_style="block" if field_window else "line", caret_background=background)
        if (field_window and not powershell and window.get("focus") != "reverse-search"
                and not self.field_scroll.get(("terminal", *key), 0)):
            prompt_width = self.text_layout(prefix, font_size, family=family).get_size()[0] / Pango.SCALE
            self.fill(background, left, baseline, min(width, prompt_width), font_size * 1.5)
            draw_line(prefix, baseline)
        if not shelf:
            self._terminal_completion_cells = []
            return
        if ps_menu:
            self._terminal_completion_baseline = baseline
            selected = max(0, min(len(options) - 1, selected if isinstance(selected, int) else 0))
            slots = max(1, shelf * menu_columns)
            total_rows = (len(options) + menu_columns - 1) // menu_columns
            first_row = max(0, min(total_rows - shelf, selected // menu_columns - shelf + 1))
            first = first_row * menu_columns
            self._terminal_completion_cells = []
            for local, option in enumerate(options[first:first + slots]):
                index = first + local
                row, column = divmod(local, menu_columns)
                xx, yy = left + column * menu_cell_width, baseline + (row + 1) * row_height
                cell_width = min(menu_cell_width, width - column * menu_cell_width)
                if cell_width <= 0:
                    continue
                if index == selected:
                    self.fill("#f0f3f6", xx, yy, cell_width, row_height)
                layout = self.text_layout(str(option), font_size, family=family)
                layout.set_width(max(1, int((cell_width - 8) * Pango.SCALE)))
                layout.set_ellipsize(Pango.EllipsizeMode.MIDDLE)
                point = Graphene.Point(); point.init(xx + 4, yy + 1)
                self.snapshot.save(); self.snapshot.translate(point)
                self.snapshot.append_layout(layout, ink(self.foreground("#121820" if index == selected else "#edf2fa")))
                self.snapshot.restore()
                self._terminal_completion_cells.append((index, xx, yy, cell_width, row_height, str(option)))
            return
        self._terminal_completion_cells = []
        first = max(0, selected - shelf + 1)
        options = options or ["Нет вариантов дополнения"]
        panel_width = min(width, 380)
        for row, option in enumerate(options[first:first + shelf]):
            top = baseline + (row + 1) * row_height
            if row + first == selected:
                self.fill("#303c47", left - 4, top, panel_width + 4, row_height, 3)
            suffix = f"  ·  {len(options)} вариантов" if row == shelf - 1 and len(options) > shelf else ""
            self.label(option + suffix, left + 1, top + 1, 12, "#c8d3de", width=panel_width - 3, mono=True)
