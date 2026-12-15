"""Windows Explorer field mission ribbon."""


class ExplorerRibbonSurface:
    def field_win_ribbon(self, window, page, x, y, w, h):
        """Project Explorer's ribbon directly from the engine's menu rows."""
        menu = page.get("fileMenu") or {}
        kind = menu.get("kind", "")
        is_open = kind in ("win-file", "win-home", "win-share", "win-view")
        interactive = bool(window.get("active") and self.explorer_command)
        if is_open and interactive:
            self._nb_hit((x, y, w, h), "explorer:manager-dismiss", "Закрыть ленту", path="")
        tabs = (("win-file", "Файл", 0, 47), ("win-home", "Главная", 47, 62),
                ("win-share", "Поделиться", 109, 81), ("win-view", "Вид", 190, 47))
        for name, caption, offset, tw in tabs:
            if offset >= w:
                continue
            tw = min(tw, w - offset)
            active = kind == name
            self.fill("#0067b8" if name == "win-file" else "#ffffff" if active else "#fcfcfc", x + offset, y, tw, 21)
            if active and name != "win-file":
                self.fill("#c8d6e0", x + offset, y, tw, 1)
                self.fill("#c8d6e0", x + offset, y, 1, 21)
                self.fill("#c8d6e0", x + offset + tw - 1, y, 1, 21)
            self.label(caption, x + offset + 8, y + 3, 10, "#ffffff" if name == "win-file" else "#232323", width=max(1, tw - 12))
            if interactive:
                self._nb_hit((x + offset, y, tw, 21), "explorer:manager-menu", caption, path=name)
        if not is_open:
            return
        rows = menu.get("rows") or []
        selected = menu.get("index", 0)
        selected = selected if isinstance(selected, int) else 0
        if kind == "win-file":
            panel_w = min(320, max(1, w - 4))
            natural_h = 8 + sum(29 + (8 if item.get("separator") else 0) for item in rows)
            panel_h = min(max(1, h - 24), natural_h + 5)
            offsets, pos = [], 5
            for item in rows:
                if item.get("separator"):
                    pos += 8
                offsets.append(pos)
                pos += 29
            scroll = min(max(0, natural_h + 5 - panel_h), max(0, offsets[selected] + 34 - panel_h) if 0 <= selected < len(rows) else 0)
            py = y + 21
            self.fill("#b9c9d6", x, py, panel_w, panel_h)
            self.fill("#ffffff", x + 1, py + 1, panel_w - 2, panel_h - 2)
            self.snapshot.push_clip(self.rect(x + 1, py + 1, panel_w - 2, panel_h - 2))
            for i, item in enumerate(rows):
                yy = py + offsets[i] - scroll
                if yy + 29 <= py or yy >= py + panel_h:
                    continue
                if item.get("separator"):
                    self.fill("#dedfe2", x + 8, yy - 4, panel_w - 16, 1)
                enabled = bool(item.get("enabled", True))
                if i == selected and enabled:
                    self.fill("#cce8ff", x + 2, yy, panel_w - 4, 28)
                caption = str(item.get("label") or "")
                self.label(caption, x + 14, yy + 7, 11, "#232323" if enabled else "#a4a4a4", width=max(1, panel_w - 28))
                if enabled and interactive and yy >= py and yy + 29 <= py + panel_h:
                    self._nb_hit((x + 2, yy, panel_w - 4, 28), "explorer:manager-option", caption, path=str(i))
            self.snapshot.pop()
            return

        py, panel_h = y + 21, 88
        self.fill("#f5f6f7", x, py, w, panel_h)
        self.fill("#d2d7db", x, py + panel_h - 1, w, 1)
        # Groups start at separators; three small commands per column match
        # the compact Windows ribbon and let narrow snapped windows page it.
        cells, col, line = [], 0, 0
        for i, item in enumerate(rows):
            separated = bool(item.get("separator"))
            if separated and line:
                col += 1
                line = 0
            cells.append((i, col, line, separated))
            line += 1
            if line == 3:
                col += 1
                line = 0
        cell_h = 25
        panel_w = max(1, w - 32)
        cell_w = min(180, max(105, panel_w / 2))
        selected_col = next((c for i, c, _r, _s in cells if i == selected), 0)
        visible_cols = max(1, int(panel_w // cell_w))
        total_cols = col + (1 if line else 0)
        starts = sorted({0} | {column for _i, column, _row, separated in cells if separated})
        starts = [start for start in starts if start < total_cols] or [0]
        selected_group = max((i for i, start in enumerate(starts) if start <= selected_col), default=0)
        selected_end = starts[selected_group + 1] if selected_group + 1 < len(starts) else total_cols
        auto_first = selected_group
        while auto_first and selected_end - starts[auto_first - 1] <= visible_cols:
            auto_first -= 1
        maximum = len(starts) - 1
        key = (window.get("id", ""), kind)
        previous, manual = self._field_win_ribbon_pages.get(key, (None, auto_first))
        first_group = max(0, min(maximum, manual if previous == selected else auto_first))
        first_col = starts[first_group]
        end_group = first_group + 1
        while end_group < len(starts):
            group_end = starts[end_group + 1] if end_group + 1 < len(starts) else total_cols
            if group_end - first_col > visible_cols:
                break
            end_group += 1
        end_col = starts[end_group] if end_group < len(starts) else total_cols
        if interactive and not getattr(self, "_preview_rendering", False):
            if key not in self._field_win_ribbon_pages and len(self._field_win_ribbon_pages) >= 32:
                self._field_win_ribbon_pages.pop(next(iter(self._field_win_ribbon_pages)))
            self._field_win_ribbon_pages[key] = (selected, first_group)
            self._field_win_ribbon_view = (key, selected, first_group, maximum, (x, py, w, panel_h))
        self.snapshot.push_clip(self.rect(x + 16, py + 3, panel_w, panel_h - 6))
        for i, column, row, separated in cells:
            if not first_col <= column < end_col:
                continue
            xx, yy = x + 16 + (column - first_col) * cell_w, py + 5 + row * cell_h
            if xx + cell_w <= x + 16 or xx >= x + w - 16:
                continue
            item = rows[i]
            enabled = bool(item.get("enabled", True))
            if separated and row == 0 and column > first_col:
                self.fill("#d3d8dc", xx - 4, py + 7, 1, panel_h - 15)
            if i == selected and enabled:
                self.fill("#d8ebfa", xx, yy, cell_w - 5, 23)
                self.fill("#a8c9e2", xx, yy, cell_w - 5, 1)
            caption = str(item.get("label") or "")
            icon = "#488ebd" if enabled else "#b3c0c9"
            checkbox = caption in ("Область навигации", "Расширения имён файлов", "Скрытые элементы")
            if item.get("checked") or item.get("radio") or checkbox:
                self.fill("#a0afba", xx + 4, yy + 5, 14, 14)
                self.fill("#ffffff", xx + 5, yy + 6, 12, 12)
                if item.get("checked"):
                    self.label("✓", xx + 5, yy + 3, 12, "#206aa2")
            else:
                self.field_win_ribbon_icon(caption, xx + 4, yy + 4, icon)
            self.label(caption, xx + 24, yy + 5, 10, "#232323" if enabled else "#a1a1a1", width=cell_w - 30)
            if enabled and interactive and xx >= x + 16 and xx + cell_w - 5 <= x + w - 16:
                self._nb_hit((xx, yy, cell_w - 5, 23), "explorer:manager-option", caption, path=str(i))
        self.snapshot.pop()
        if first_group:
            self.fill("#e1ebf3", x, py + 4, 15, panel_h - 8)
            self.chrome_mark("back", x + 2, py + 34, 11, "#24618e", "#e1ebf3")
            if interactive:
                self._nb_hit((x, py + 4, 16, panel_h - 8), "field-ribbon:previous", "Предыдущие команды")
        if end_group < len(starts):
            self.fill("#e1ebf3", x + w - 15, py + 4, 15, panel_h - 8)
            self.chrome_mark("forward", x + w - 13, py + 34, 11, "#24618e", "#e1ebf3")
            if interactive:
                self._nb_hit((x + w - 16, py + 4, 16, panel_h - 8), "field-ribbon:next", "Следующие команды")

    def field_win_ribbon_scroll(self, direction):
        view = self._field_win_ribbon_view
        if not view:
            return False
        key, selected, first, maximum, _bounds = view
        self._field_win_ribbon_pages[key] = (selected, max(0, min(maximum, first + direction)))
        self.queue_draw()
        return True

    def field_win_ribbon_wheel(self, dx, dy):
        view, point = self._field_win_ribbon_view, self._notebook_pointer_pos
        if not view or not point or not (dx or dy) or not self.notebook_interaction_clear():
            return False
        x, y, w, h = view[4]
        if not (x <= point[0] < x + w and y <= point[1] < y + h):
            return False
        return self.field_win_ribbon_scroll(1 if (dx or dy) > 0 else -1)

    def field_win_ribbon_icon(self, caption, x, y, color):
        name = caption.casefold()
        if "папку" in name:
            self.fill("#ddad4a" if color == "#488ebd" else color, x + 1, y + 3, 7, 4, 1)
            self.fill("#f1cb65" if color == "#488ebd" else color, x, y + 6, 16, 10, 1)
        elif "удалить" in name:
            self.label("×", x + 1, y - 3, 20, "#c84d46" if color == "#488ebd" else color)
        elif "вырезать" in name:
            for cy in (4, 12):
                self.fill(color, x + 1, y + cy - 2, 5, 5, 3)
                self.fill("#f5f6f7", x + 2, y + cy - 1, 3, 3, 2)
            for i in range(8):
                self.fill(color, x + 6 + i, y + 5 + i * .65, 2, 2)
                self.fill(color, x + 6 + i, y + 11 - i * .65, 2, 2)
        elif "вставить" in name:
            self.fill(color, x + 2, y + 2, 12, 14, 1)
            self.fill("#f5f6f7", x + 4, y + 5, 8, 9)
            self.fill(color, x + 5, y, 6, 4, 1)
        elif "копировать" in name:
            self.fill(color, x + 1, y + 1, 11, 12)
            self.fill("#f5f6f7", x + 2, y + 2, 9, 10)
            self.fill(color, x + 5, y + 4, 11, 12)
            self.fill("#f5f6f7", x + 6, y + 5, 9, 10)
        elif "сортиров" in name or name.startswith("по "):
            for i, size in enumerate((13, 10, 7)):
                self.fill(color, x + 1, y + 3 + i * 4, size, 2)
        else:
            self.fill(color, x + 1, y + 1, 13, 14, 1)
            self.fill("#f5f6f7", x + 3, y + 3, 9, 10)
            self.fill(color, x + 4, y + 6, 7, 1)
            self.fill(color, x + 4, y + 9, 5, 1)
