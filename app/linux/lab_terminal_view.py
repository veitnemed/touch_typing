"""Render terminal content and handle its scroll viewport."""

from gi.repository import Pango


class TerminalSurface:
    def terminal_rows(self, output, width):
        original, columns, cached = self._terminal_wrap
        if output == original and width == columns:
            return cached
        rows = []
        for line in output:
            line = line.expandtabs(8)
            layout = self.text_layout(line, 13, mono=True)
            layout.set_width(width * Pango.SCALE)
            layout.set_wrap(Pango.WrapMode.CHAR)
            encoded = line.encode("utf-8")
            rows.extend(encoded[row.start_index:row.start_index + row.length].decode("utf-8")
                        for row in layout.get_lines_readonly())
        self._terminal_wrap = output, width, rows
        return rows

    def scroll_terminal(self, delta):
        key, _, limit, _, _ = self._terminal_view
        stamp, offset = self._terminal_scroll[key]
        self._terminal_scroll[key] = (stamp, min(limit, max(0, offset + delta)))
        self.queue_draw()

    def terminal_wheel(self, dy):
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
        if not shift or key not in ("PageUp", "PageDown") or not self._terminal_view or not self.notebook_interaction_clear():
            return False
        _, _, _, page, focused = self._terminal_view
        if not focused:
            return False
        self.scroll_terminal(page if key == "PageUp" else -page)
        return True

    def terminal(self, window, x, y, w, h, embedded=False):
        terminal = self.scene.get("terminal", {})
        powershell = terminal.get("shell") == "powershell"
        self.fill("#181818" if embedded else "#012456" if powershell else "#291726", x, y, w, h)
        if w < 60 or h < 28:
            return
        value = self.scene.get("terminalInput", "")
        key = (window.get("id"), window.get("activeTerminalId"))
        active = window.get("active") and self.notebook_interaction_clear()
        focused = active and (not embedded or window.get("focus") in ("terminal", "reverse-search"))
        stamp = (terminal.get("lastCommand"), terminal.get("cwd"), value)
        previous, offset = self._terminal_scroll.get(key, (stamp, 0))
        if not active or previous != stamp:
            offset = 0
        completion = window.get("terminalCompletion") if focused and not offset else None
        options = completion.get("options", []) if completion is not None else []
        selected = completion.get("index", -1) if completion is not None else -1
        row_height, left = 20, x + 16
        capacity = max(0, int((h - 30) / row_height))
        shelf = min(3, max(1, len(options)), max(0, capacity - 1)) if completion is not None else 0
        visible = capacity - shelf
        width = int(w - 36)
        output = self.terminal_rows(tuple(terminal.get("output", [])), width)
        limit = max(0, len(output) - visible)
        offset = min(limit, offset)
        if active:
            self._terminal_view = (key, (x, y, w, h), limit, max(1, visible), focused)
            if key not in self._terminal_scroll and len(self._terminal_scroll) >= 32:
                self._terminal_scroll.pop(next(iter(self._terminal_scroll)))
            self._terminal_scroll[key] = (stamp, offset)
        end = len(output) - offset
        recent = output[max(0, end - visible):end]
        for index, line in enumerate(recent):
            self.label(line, left, y + 8 + index * row_height, 13,
                       "#e7effb" if powershell else "#dccfdc", width=width, mono=True)
        if limit:
            track = max(1, h - 18)
            thumb = min(track, max(14, track * visible / len(output)))
            thumb_y = y + 9 + (track - thumb) * (1 - offset / limit)
            self.fill("#566272", x + w - 8, y + 9, 3, track, 1)
            self.fill("#a9bacb", x + w - 8, thumb_y, 3, thumb, 1)
        baseline = y + 8 + len(recent) * row_height
        if offset:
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
        self.field(prefix + value, field, left, baseline, width, 13, "#e5efe4",
                   focused=focused, scroll_key=("terminal", *key))
        if not shelf:
            return
        first = max(0, selected - shelf + 1)
        options = options or ["Нет вариантов дополнения"]
        panel_width = min(width, 380)
        for row, option in enumerate(options[first:first + shelf]):
            top = baseline + (row + 1) * row_height
            if row + first == selected:
                self.fill("#303c47", left - 4, top, panel_width + 4, row_height, 3)
            suffix = f"  ·  {len(options)} вариантов" if row == shelf - 1 and len(options) > shelf else ""
            self.label(option + suffix, left + 1, top + 1, 12, "#c8d3de", width=panel_width - 3, mono=True)
