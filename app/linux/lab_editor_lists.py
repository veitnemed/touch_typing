"""VS Code workbench controls drawn from the same session and picker state as keyboard input."""

EDITOR_CLOSE_CHOICES = ("Сохранить", "Не сохранять", "Отмена")


class EditorListsSurface:
    def editor_list_hotspot(self, action, path, index):
        if action.startswith("editor:"):
            if self.editor_surface_command and action != "editor:block":
                self.editor_surface_command(action[7:], path, index)
            return True
        if action.startswith("shell:") and self.terminal_command:
            self.terminal_command(action[6:], path)
            return True
        if action.startswith("picker:") and self.picker_command:
            self.picker_command(action[7:], index)
            return True
        return False

    def editor_hit(self, window, box, action, title, slot=-1):
        if window.get("active") and not self.scene.get("editorControlsLocked"):
            self._nb_hit(box, "editor:" + action, title, path=window["id"], cell=slot)

    def editor_close_prompt(self, window, x, y, width, height):
        dialog = window.get("editorClose")
        if not dialog:
            return
        panel = min(378, width - 18)
        left, top = x + (width - panel) / 2, y + max(6, (height - 118) / 2)
        self.fill("#101820aa", x, y, width, height)
        self.editor_hit(window, (x, y, width, height), "block", "Сохранение изменений")
        self.fill("#404750", left, top, panel, 118, 8)
        self.fill("#252a31", left + 1, top + 1, panel - 2, 116, 7)
        self.label("Сохранить изменения?", left + 14, top + 11, 15, "#eef2f6", bold=True, width=panel - 28)
        self.label(dialog["title"], left + 14, top + 34, 12, "#bfc7d1", width=panel - 28)
        gap, button = 6, (panel - 40) / 3
        for choice, title in enumerate(EDITOR_CLOSE_CHOICES):
            bx = left + 14 + choice * (button + gap)
            color = "#374d67" if choice == dialog["selected"] else "#191e24"
            self.fill(color, bx, top + 59, button, 28, 5)
            self.label(title, bx + 8, top + 65, 11, "#eef2f6", width=button - 16)
            self.editor_hit(window, (bx, top + 59, button, 28), "close-choice", title, choice)
        if not self.scene.get("examMode"):
            self.label("← →   выбрать     Enter   подтвердить     Esc   отменить", left + 14, top + 95,
                       10, "#bfc7d1", width=panel - 28)

    def editor_search_sidebar(self, window, x, y, width, height):
        focused = window.get("focus") == "project-search"
        query = window.get("input", "") if focused else window.get("projectSearchQuery", "")
        ink, muted = "#eef2f6", "#bfc7d1"
        self.fill("#556d89" if focused else "#404750", x + 8, y + 32, width - 16, 25, 4)
        self.fill("#191e24", x + 9, y + 33, width - 18, 23, 3)
        if focused and window.get("active"):
            self.field(query, window, x + 14, y + 36, width - 28, 11, ink, mono=False)
        if not query or not (focused and window.get("active")):
            self.label(query or "Искать в файлах", x + 14, y + 36, 11, ink if query else muted, width=width - 28)
        self.editor_hit(window, (x + 8, y + 32, width - 16, 25), "search", "Искать в файлах")
        results = window.get("searchResults", [])
        selected = window.get("optionIndex", 0) if window.get("focus") == "project-results" else -1
        status = f"Совпадений: {len(results)}" if query.strip() else "Введите запрос"
        self.label(status, x + 12, y + 66, 10, muted, width=width - 24)
        visible = max(0, int((height - 106) / 35))
        first = max(0, selected - visible + 1)
        for index in range(first, min(len(results), first + visible)):
            row = y + 83 + (index - first) * 35
            if index == selected:
                self.fill("#374d67", x + 5, row, width - 10, 33, 4)
            name, _, content = results[index].partition(" · ")
            self.label(name, x + 12, row + 3, 11, ink, width=width - 23)
            self.label(content, x + 12, row + 17, 10, muted, width=width - 23, mono=True)
            self.editor_hit(window, (x + 5, row, width - 10, 33), "search-result", results[index], index)

    def editor_terminal(self, window, x, y, width, height):
        border, muted, fg = "#353b43", "#a5acb5", "#e6e9ee"
        sessions = window.get("terminalTabs", [])
        self.fill("#191b1f", x, y, width, height)
        self.fill(border, x, y, width, 1)
        self.label("ТЕРМИНАЛ", x + 10, y + 7, 10, fg, bold=True)
        self.fill("#76a8dc", x + 10, y + 24, 60, 2)
        if width > 390:
            self.label("ВЫВОД      ПРОБЛЕМЫ", x + 85, y + 7, 9, muted)
        current = next((t["title"] for t in sessions if t["active"]), "")
        if current and width > 460:
            self.label(current, x + 220, y + 6, 11, fg, width=width * .65 - 219)
        rail_width = min(173, max(83, width * .26))
        left = x + width - rail_width
        self.fill("#25282e", left, y + 1, 1, height - 1)
        self.label("СЕАНСЫ", left + 9, y + 7, 9, muted, bold=True, width=rail_width - 39)
        self.label("+", x + width - 23, y + 1, 19, fg)
        active = window.get("active")
        if active:
            self._nb_hit((x+width-31, y+1, 30, 24), "shell:new", "Создать терминал")
        self.terminal(window, x, y + 27, max(1, width - rail_width), max(0, height - 27), embedded=True)
        self.fill("#202328", left + 1, y + 27, rail_width - 1, max(0, height - 27))
        count = max(1, int((height - 28) / 24))
        selected = next((i for i, tab in enumerate(sessions) if tab["active"]), 0)
        first = max(0, selected - count + 1)
        for i, tab in enumerate(sessions[first:first + count]):
            top = y + 28 + i * 24
            if top + 22 > y + height:
                break
            if tab["active"]:
                self.fill("#344558", left + 1, top, rail_width - 1, 23)
                self.fill("#89bcf0", left + 1, top, 2, 23)
            self.label("›_", left + 8, top + 3, 12, "#9dc9a8", mono=True)
            self.label(tab["title"], left + 26, top + 4, 11, fg, width=max(20, rail_width - 50))
            self.label("×", x + width - 19, top + 2, 14, muted)
            if active:
                self._nb_hit((left+2, top, rail_width-29, 24), "shell:select", "Переключиться на " + tab["title"], path=tab["id"])
                self._nb_hit((x+width-27, top, 26, 24), "shell:kill", "Закрыть " + tab["title"], path=tab["id"])

    def editor_picker(self, window, x, y, w, h, title):
        mode, focus = window.get("pickerMode", ""), window["focus"]
        titles = {"open-folders": "Открыть папку", "recent-projects": "Недавние проекты",
                  "open-editors": "Открытые редакторы", "terminal-list": "Выбор терминала"}
        if focus == "quick-open":
            title = titles.get(mode, title)
        if focus == "quick-open" and mode == "files" and window.get("input", "").lower().startswith("edt "):
            title = "Открытые редакторы"
        items = window.get("entries", []) if focus in ("palette", "quick-open", "symbols") else None
        selected = window.get("optionIndex", 0)
        pw = min(560, max(220, w * .72), w - 12)
        px, py = x + (w - pw) / 2, y + 6
        visible = min(7, len(items or ()), max(1, int((h - 96) / 26)))
        first = max(0, min(selected - visible + 1, len(items or ()) - visible))
        empty = items is not None and not items
        height = 54 + visible * 26 + (27 if empty else 0) + (21 if items is not None else 0)
        folder_dialog = focus == "quick-open" and mode == "open-folders"
        if folder_dialog:
            py = y + max(6, (h - height) / 2)
            self.fill("rgba(248,251,255,.80)" if self.light_theme else "rgba(3,8,16,.73)", x, y, w, h)
        self.fill("#131519", px - 1, py + 2, pw + 2, height + 2, 7)
        self.fill("#404750", px, py, pw, height, 7)
        self.fill("#252a31", px + 1, py + 1, pw - 2, height - 2, 6)
        if focus == "find" and window.get("input") and (
                window.get("status", "").startswith("Совпадение ") or window.get("status") == "Совпадений нет"):
            title += " · " + window["status"]
        self.label(title, px + 12, py + 5, 10, "#bfc7d1", width=pw - (85 if items else 24))
        if items:
            self.label(f"{selected+1} / {len(items)}", px + pw - 52, py + 5, 10, "#bfc7d1", width=45)
        self.fill("#556d89", px + 7, py + 20, pw - 14, 25, 4)
        self.fill("#191e24", px + 8, py + 21, pw - 16, 23, 3)
        self.field(window.get("input", ""), window, px + 13, py + 23, pw - 26, 13, "#edf0f5", mono=False)
        if not window.get("input"):
            hint = {"palette": "Введите название команды", "symbols": "Введите имя символа",
                    "quick-open": "Имя папки или путь" if folder_dialog else "Фильтр по имени или пути"}
            if focus in hint:
                self.label(hint[focus], px + 17, py + 25, 11, "#9ba6b2", width=pw-35)
        if items is not None and not self.scene.get("examMode"):
            keys = "↑ ↓   выбрать     Enter   открыть     Esc   отменить" if folder_dialog else "↑ ↓   выбрать     Enter   подтвердить"
            self.label(keys, px + 13, py + height - 20, 10, "#b4c1ce", width=pw-26)
        if empty:
            self.label("Совпадений нет. Измените запрос.", px + 13, py + 51, 12, "#bbc3cd", width=pw-26)
        for index in range(first, first + visible):
            entry = items[index]
            top = py + 49 + (index-first) * 26
            if index == selected:
                self.fill("#374d67", px + 5, top, pw - 10, 24, 4)
            name = entry["title"]
            inset = 35 if folder_dialog else 13
            if folder_dialog:
                self.chrome_mark("folder", px + 13, top + 5, 15, "#b1bdcb")
            self.label(name, px + inset, top + 3, 13, "#eef2f6", width=pw - inset - 13)
            kind = entry["kind"]
            if kind in ("file", "folder", "editor"):
                path = (entry.get("detail") or entry["path"].rsplit("/", 1)[0]).replace("/home/student", "~")
                offset = inset + 12 + self.text_width(name, 13)
                if pw - offset > 64:
                    self.label(path, px + offset, top + 5, 10, "#b1bdcb", width=pw - offset - 12)
            if window.get("active"):
                box = px + 5, top, pw - 10, 24
                self._nb_hit(box, "picker:select", name, cell=index)
                self._nb_hit(box, "picker:choose", "Открыть " + name, cell=index, clicks=2)
