"""Nautilus rendering and its field mission interactions."""

import re

from gi.repository import Gio, GLib, Graphene, Gtk
from lab_render import ink

# Size and modification time are task data, including on selected rows.
FILE_DETAIL = "#545456"
FILE_FOCUS = "#68686a"


def file_readout(window):
    """Announce the visible Files control. Do not read goal, hints or clipboard."""
    page = window.get("fieldPage") or {}
    controls = {"location": "Меню папки", "search": "Поиск", "layout": "Вид списка или сетки",
                "view": "Параметры вида"}
    confirm = page.get("confirmation") or {}
    if confirm.get("kind") == "delete":
        choice = "Отмена" if confirm.get("cancel") else "В корзину"
        return f'Переместить в корзину? {confirm["name"]}. Выбрано «{choice}».'
    if props := page.get("properties"):
        return "Свойства. " + " · ".join(props[k] for k in ("name", "type", "size", "location", "modified")
                                         if props.get(k))
    if menu := page.get("fileMenu"):
        title = {"main": "Главное меню", "folder": "Меню папки", "view": controls["view"],
                 "context": "Контекстное меню"}.get(menu.get("kind"), "Меню")
        options, index = menu.get("rows") or [], menu.get("index", -1)
        if not 0 <= index < len(options):
            return title
        current = options[index]
        state = " · отмечено" if current.get("checked") else ""
        return f'{title}. {current["label"]}{state}'
    if control := controls.get(page.get("fileToolbar")):
        return "Панель инструментов. " + control
    focus = window.get("focus")
    field = {"file-address": "Адрес папки", "file-search": "Поиск",
             "file-name": "Имя новой папки" if page.get("field") == "folder" else "Имя файла"}.get(focus)
    if field:
        value = window.get("input") or ""
        no_hits = focus == "file-search" and value and not window.get("entries")
        return f"{field}. {value or 'Пустое поле'}" + (". Нет совпадений" if no_hits else "")
    entries = window.get("entries") or []
    if not entries:
        return "Нет совпадений" if focus == "file-results" else "Папка пуста"
    index = page.get("cursor", window.get("item", -1))
    if not isinstance(index, int) or not 0 <= index < len(entries):
        return f"Объектов в папке — {len(entries)}"
    item = entries[index]
    detail = [f'Строка {index + 1} из {len(entries)}. {item["title"]}']
    if not page.get("grid") and item.get("detail"):
        detail.append(item["detail"])
    if page.get("sort") and not page.get("grid"):
        order = {"name": "по имени", "modified": "по дате", "size": "по размеру",
                 "type": "по типу"}.get(page["sort"])
        if order:
            detail.append("Сортировка " + order + (", по убыванию" if page.get("descending") else ", по возрастанию"))
    if isinstance(page.get("selected"), list):
        selected = page["selected"]
        if index not in selected:
            detail.append("Текущая строка не выделена")
        if len(selected) > 1:
            detail.append(f"Выделено объектов — {len(selected)}")
    return " · ".join(detail)


class NautilusSurface:
    def field_gnome_files(self, window, x, y, w, h):
        """Nautilus-style field workspace, drawn from the actual window state."""
        page = window.get("fieldPage") or {}
        manager = window.get("fileManager") or {}
        focus = window.get("focus") or "body"
        active = bool(window.get("active"))
        folder = window.get("folder") or "/home/student"
        entries = window.get("entries") or []
        tabs = page.get("tabs") or []
        selected = page.get("cursor", window.get("item", -1))
        selected = selected if isinstance(selected, int) else -1
        anchor = page.get("anchor", -1)
        anchor = anchor if isinstance(anchor, int) else -1
        starred = set(page.get("starred") or ())
        selection_set = ({i for i in page["selected"] if isinstance(i, int) and 0 <= i < len(entries)}
                         if isinstance(page.get("selected"), list) else None)
        zoom = page.get("zoom", 0)
        zoom = max(-1, min(1, zoom)) if isinstance(zoom, int) else 0
        sidebar = min(240, max(148, w * .185))
        head = 47
        tabs_h = 40 if len(tabs) > 1 else 0
        compact = w < 700 or h < 450
        row_h = (44 if compact else 52) + zoom * 8
        col_h = 35
        ink, muted, edge = "#303137", FILE_DETAIL, "#d8d8d8"
        self.fill("#ffffff", x, y, w, h)
        self.fill("#ebebeb", x, y, sidebar, h)
        self.fill(edge, x + sidebar, y, 1, h)

        toolbar = page.get("fileToolbar") if active and not page.get("fileMenu") else None
        main_width = w - sidebar
        reserve = 207 if main_width >= 620 else 142

        def hit(bounds, action, title, path="", clicks=1):
            # Follow the same targets for mouse and keyboard, including when
            # only the left search button fits in the compact header.
            if toolbar:
                left, top, width, height = bounds
                control = None
                if action == "menu" and path in ("folder", "view"):
                    control = "location" if path == "folder" else "view"
                elif action == "search" and (reserve < 200 or left > x + sidebar):
                    control = "search"
                elif action == "view":
                    control = "layout"
                if toolbar == control:
                    color = "#78aeed" if self._field_gnome_dark else "#2166a5"
                    for dx in (0, width - 2):
                        self.fill(color, left + dx, top, 2, height)
                    for dy in (0, height - 2):
                        self.fill(color, left, top + dy, width, 2)
            if active and self.explorer_command:
                self._nb_hit(bounds, "explorer:manager-" + action, title, path=path, clicks=clicks)

        # Nautilus combines the app title, navigation and window controls in
        # one headerbar instead of drawing a second window title above it.
        self.chrome_mark("search", x + 17, y + 15, 16, "#303137", "#ebebeb")
        hit((x + 8, y + 6, 32, 32), "search", "Поиск · Ctrl+F")
        self.label("Файлы", x + max(45, (sidebar - 43) / 2), y + 14, 13, ink, bold=True, width=70)
        for dy in (0, 4, 8):
            self.fill("#36363a", x + sidebar - 29, y + 17 + dy, 13, 1.5)
        hit((x + sidebar - 38, y + 7, 33, 33), "menu", "Главное меню", "main")
        narrow_header = main_width < 420
        for i, (action, glyph) in enumerate((("back", "back"), ("forward", "forward"))):
            bx = x + sidebar + 9 + i * (25 if narrow_header else 36)
            available = window.get("folderCanBack" if i == 0 else "folderCanForward", False)
            self.chrome_mark(glyph, bx, y + 15, 16, "#646568" if available else "#bfc0c1", "#ffffff")
            if available:
                hit((bx - 6, y + 6, 30, 34), action, "Назад" if i == 0 else "Вперёд")
        address_x = x + sidebar + (58 if narrow_header else 86)
        address_w = max(20, x + w - reserve - address_x)
        editing_location = active and focus in ("file-address", "file-search")
        searching_results = focus == "file-results"
        if editing_location:
            self.fill("#ea8d74", address_x, y + 7, address_w, 34, 9)
            self.fill("#ededed", address_x + 2, y + 9, address_w - 4, 30, 7)
        else:
            self.fill("#ededed", address_x, y + 7, address_w, 34, 9)
        if editing_location or searching_results:
            if focus in ("file-search", "file-results"):
                self.chrome_mark("search", address_x + 11, y + 16, 14, "#777779", "#ededed")
            indent = 34 if focus in ("file-search", "file-results") else 9
            if searching_results:
                self.label(window.get("query", ""), address_x + indent, y + 14, 13, ink, width=address_w - indent - 25)
            else:
                self.field(window.get("input", ""), window, address_x + indent, y + 15, address_w - indent - 25,
                           13, ink, mono=False, selection_color="#e5b6a9", caret_color="#252525",
                           scroll_key=(focus, window.get("id")))
            self.fill("#88898b", address_x + address_w - 20, y + 16, 13, 13, 7)
            self.label("×", address_x + address_w - 17, y + 15, 11, "#ffffff")
            action = "search-clear" if focus in ("file-search", "file-results") else "address-cancel"
            hit((address_x + address_w - 26, y + 7, 26, 34), action,
                "Очистить поиск" if action == "search-clear" else "Закрыть ввод адреса")
        else:
            self.chrome_mark("home", address_x + 11, y + 16, 14, "#8b8b8b", "#ededed")
            if folder.startswith("/home/student"):
                tail = folder[len("/home/student"):].strip("/")
                location = "Домашняя папка" + ("   /   " + tail.replace("/", "   /   ") if tail else "")
            else:
                current = next((place.get("title") for place in manager.get("places", ()) if place.get("path") == folder), None)
                location = current or folder
            hit((address_x, y + 7, max(1, address_w - 30), 34), "address", "Адрес папки · Ctrl+L")
            if page.get("breadcrumbs"):
                self.field_breadcrumbs(page["breadcrumbs"], address_x + 33, y + 7, address_w - 62,
                                       34, 13, "#4a4b4d", active and bool(self.explorer_command), "ubuntu")
            else:
                self.label(location, address_x + 33, y + 13, 13, "#4a4b4d", bold=True, width=max(1, address_w - 62))
            if address_w >= 60 or toolbar == "location":
                for dy in (0, 5, 10):
                    self.fill("#4d4d4f", address_x + address_w - 17, y + 17 + dy, 3, 3, 2)
                hit((address_x + address_w - 30, y + 7, 29, 34), "menu", "Меню папки", "folder")
        # Search and view controls stay at the right edge on small windows.
        if reserve >= 200:
            if not self.field_gnome_symbolic("folder-search", x + w - 189, y + 15, 16):
                self.chrome_mark("folder", x + w - 189, y + 15, 16, "#444548", "#ffffff")
                self.chrome_mark("search", x + w - 181, y + 23, 8, "#444548", "#ffffff")
            hit((x + w - 197, y + 7, 32, 33), "search", "Поиск · Ctrl+F")
            if page.get("grid"):
                for ry in (0, 5, 10):
                    self.fill("#444548", x + w - 157, y + 16 + ry, 3, 3, 1)
                    self.fill("#444548", x + w - 152, y + 16 + ry, 9, 2, 1)
            else:
                for rx, ry in ((0, 0), (7, 0), (0, 7), (7, 7)):
                    self.fill("#444548", x + w - 157 + rx, y + 16 + ry, 5, 5, 1)
            hit((x + w - 164, y + 7, 30, 33), "view", "Вид списка или сетки")
            self.label("⌄", x + w - 135, y + 11, 16, ink)
            hit((x + w - 137, y + 7, 26, 33), "menu", "Параметры вида", "view")
        else:
            if page.get("grid"):
                for ry in (0, 5, 10):
                    self.fill("#444548", x + w - 129, y + 16 + ry, 3, 3, 1)
                    self.fill("#444548", x + w - 124, y + 16 + ry, 8, 2, 1)
            else:
                for rx, ry in ((0, 0), (7, 0), (0, 7), (7, 7)):
                    self.fill("#444548", x + w - 129 + rx, y + 16 + ry, 5, 5, 1)
            hit((x + w - 135, y + 7, 26, 33), "view", "Вид списка или сетки")
            self.chrome_mark("down", x + w - 106, y + 17, 12, ink, "#ffffff")
            hit((x + w - 109, y + 7, 21, 33), "menu", "Параметры вида", "view")
        for i, (symbol, action, title) in enumerate((("−", "minimize", "Свернуть"),
                                                     ("□", "maximize", "Развернуть"),
                                                     ("×", "close", "Закрыть"))):
            cx = x + w - 87 + i * 29
            self.fill("#ececec", cx, y + 12, 23, 23, 12)
            self.label(symbol, cx + 6, y + 13, 13, "#4e4f51", width=17)
            if active and self.explorer_command:
                self._nb_hit((cx, y + 9, 25, 30), "explorer:gnome-" + action, title, path=window.get("id", ""))
        self.fill(edge, x, y + head, w, 1)

        places = manager.get("places") or []
        for i, place in enumerate(places):
            py = y + head + 11 + i * 38
            if py + 30 > y + h:
                break
            if i == 5:
                self.fill("#d4d4d4", x + 8, py - 7, sidebar - 16, 1)
            path, name, kind = place.get("path", ""), place.get("title", ""), place.get("kind", "")
            if path and path == folder:
                self.fill("#d9d9d9", x + 8, py - 2, sidebar - 16, 30, 6)
            if not self.field_gnome_symbolic(kind, x + 20, py + 5, 16):
                fallback = kind if kind in ("home", "desktop", "star", "clock", "bin", "download", "folder") else "folder"
                self.files_glyph(fallback, x + 20, py + 6, False)
            self.label(name, x + 45, py + 5, 12, ink, width=sidebar - 55)
            hit((x + 8, py - 2, sidebar - 16, 30), "place", "Открыть " + name, path)

        content_x, content_w = x + sidebar + 1, w - sidebar - 1
        if tabs_h:
            tab_w = content_w / len(tabs)
            for i, tab in enumerate(tabs):
                if tab.get("active"):
                    self.fill("#ececec", content_x + i * tab_w + 3, y + head + 4, tab_w - 6, tabs_h - 8, 8)
            for i in range(1, len(tabs)):
                if tab_w > 50:
                    self.fill("#dedede", content_x + i * tab_w, y + head + 8, 1, tabs_h - 16)
            for i, tab in enumerate(tabs):
                tx = content_x + i * tab_w
                title = tab.get("title", "")
                if tab.get("active") and focus in ("file-search", "file-results"):
                    query = window.get("input", "") if focus == "file-search" else window.get("query", "")
                    title = "Поиск «" + query + "»" if query else "Поиск"
                tw = self.text_width(title, 12)
                self.label(title, tx + max(12, (tab_w - tw) / 2), y + head + 12, 12, ink, width=max(1, tab_w - 30))
                hit((tx, y + head, tab_w, tabs_h), "tab", "Открыть вкладку " + title, str(tab.get("index", i)))
                if tab.get("active") and tab_w > 90:
                    self.label("×", tx + tab_w - 22, y + head + 10, 14, "#414246")
                    hit((tx + tab_w - 32, y + head + 4, 28, tabs_h - 8), "close-tab", "Закрыть вкладку", str(tab.get("index", i)))
        column_y = y + head + tabs_h
        grid = bool(page.get("grid"))
        start = column_y + (10 if grid else col_h)
        star_x = x + w - 53
        date_w = 165 if content_w >= 540 else 0
        size_w = 80 if content_w >= 350 else 0
        date_x = star_x - date_w
        size_x = date_x - size_w
        name_x = content_x + 30
        name_right = size_x if size_w else date_x if date_w else star_x
        if not grid:
            sort = page.get("sort", "name")
            arrow = "  ⌄" if page.get("descending") else "  ⌃"
            columns = (("name", "Имя", name_x, max(1, name_right - name_x), 8, "по имени"),
                       ("size", "Размер", size_x, size_w, 6, "по размеру"),
                       ("modified", "Последнее изменение", date_x, date_w, 8, "по дате"))
            for key, title, left, width, margin, order in columns:
                if not width:
                    continue
                self.label(title + (arrow if sort == key else ""), left, column_y + 10, 10,
                           ink if sort == key else muted, bold=True, width=max(1, width - margin))
                hit((left - 4, column_y + 2, width, col_h - 4), "sort", "Сортировать " + order, key)
        line_x = content_x + 22
        line_w = max(1, content_w - 44)
        # The count is sent to the engine so Up/Down follow visible columns.
        grid_step = 100 + zoom * 20
        grid_columns = max(1, int(line_w // grid_step)) if grid else 1
        if active and not getattr(self, "_preview_rendering", False):
            self.field_grid_columns = grid_columns
        unit_h = 92 + zoom * 16 if grid else row_h
        visible = max(0, int((y + h - start - 5) / unit_h))
        total_units = (len(entries) + grid_columns - 1) // grid_columns
        selected_unit = selected // grid_columns if selected >= 0 else -1
        first_unit = self.field_files_viewport(window, (content_x, start, content_w, max(0, y + h - start)),
                                               total_units, visible, selected_unit, grid_columns)
        first = first_unit * grid_columns
        visible_entries = visible * grid_columns
        selected_row_y = None
        selected_row_x = line_x
        for i in range(first, min(len(entries), first + visible_entries)):
            entry = entries[i]
            unit = i - first
            row_y = start + (unit // grid_columns) * unit_h
            chosen = (i in selection_set if selection_set is not None else
                      selected >= 0 and (min(selected, anchor) <= i <= max(selected, anchor) if anchor >= 0 else i == selected))
            if i == selected:
                selected_row_y = row_y
            if grid:
                cell_w = line_w / grid_columns
                cell_x = line_x + (unit % grid_columns) * cell_w
                if i == selected:
                    selected_row_x = cell_x
                cursor_focused = i == selected and active and not page.get("fileToolbar") and focus in ("body", "file-results")
                if cursor_focused:
                    self.fill(FILE_FOCUS, cell_x + 3, row_y + 2, cell_w - 6, unit_h - 5, 9)
                    self.fill("#e4e4e4" if chosen else "#ffffff", cell_x + 5, row_y + 4, cell_w - 10, unit_h - 9, 7)
                elif chosen:
                    self.fill("#e4e4e4", cell_x + 3, row_y + 2, cell_w - 6, unit_h - 5, 9)
                name, path = entry.get("title", ""), entry.get("path", "")
                is_folder = entry.get("kind") == "folder"
                icon_size = 48 + zoom * 10
                ix = cell_x + (cell_w - icon_size) / 2
                if not self.field_native_file_icon(name, is_folder, ix, row_y + 9, icon_size):
                    self.files_glyph("folder" if is_folder else "file", ix + 17, row_y + 26, False)
                name_width = self.text_width(name, 13)
                self.label(name, cell_x + max(7, (cell_w - name_width) / 2), row_y + icon_size + 17, 13, ink, width=cell_w - 14)
                hit((cell_x + 3, row_y + 2, cell_w - 6, unit_h - 5), "select", "Выбрать " + name, path)
                hit((cell_x + 3, row_y + 2, cell_w - 6, unit_h - 5), "open", "Открыть " + name, path, clicks=2)
                continue
            cursor_focused = i == selected and active and not page.get("fileToolbar") and focus in ("body", "file-results")
            if cursor_focused:
                self.fill(FILE_FOCUS, line_x, row_y + 4, line_w, row_h - 8, 9)
                self.fill("#e4e4e4" if chosen else "#ffffff", line_x + 2, row_y + 6, line_w - 4, row_h - 12, 7)
            elif chosen:
                self.fill("#e4e4e4", line_x, row_y + 4, line_w, row_h - 8, 9)
            name, path = entry.get("title", ""), entry.get("path", "")
            is_folder = entry.get("kind") == "folder"
            icon_size = (27 if compact else 32) + zoom * 4
            if not self.field_native_file_icon(name, is_folder, line_x + 10, row_y + (row_h - icon_size) / 2, icon_size):
                self.files_glyph("folder" if is_folder else "file", line_x + 15, row_y + (row_h - 12) / 2, False)
            tx = line_x + 44
            self.label(name, tx, row_y + (row_h - 17) / 2, 13, ink, width=max(1, name_right - tx - 12))
            modified, _sep, size = str(entry.get("detail") or "").partition(" · ")
            if size_w and not is_folder:
                self.label(size, size_x, row_y + (row_h - 16) / 2, 12, muted, width=size_w - 6)
            if date_w:
                self.label(modified, date_x, row_y + (row_h - 16) / 2, 12, muted, width=date_w - 8)
            row_bounds = (line_x, row_y + 3, line_w, row_h - 6)
            hit(row_bounds, "select", "Выбрать " + name, path)
            hit(row_bounds, "open", "Открыть " + name, path, clicks=2)
            if path in starred:
                self.label("★", star_x, row_y + (row_h - 20) / 2, 17, "#8b8b8b", width=22)
            else:
                self.chrome_mark("star", star_x, row_y + (row_h - 16) / 2, 16, "#d1d1d1", "#e4e4e4" if chosen else "#ffffff")
            hit((star_x - 5, row_y + 5, 26, row_h - 10), "star", "Избранное: " + name, path)
        if not entries:
            message = "Нет совпадений" if focus in ("file-search", "file-results") else "Папка пуста"
            self.label(message, line_x + 8, start + 18, 12, muted, width=line_w - 16)
        elif (selection_set if selection_set is not None else 0 <= selected < len(entries)):
            first_chosen = max(0, min(selected, anchor)) if anchor >= 0 else selected
            last_chosen = min(len(entries) - 1, max(selected, anchor)) if anchor >= 0 else selected
            indices = sorted(selection_set) if selection_set is not None else list(range(first_chosen, last_chosen + 1))
            amount = len(indices)
            ending = "объект" if amount % 10 == 1 and amount % 100 != 11 else (
                "объекта" if 2 <= amount % 10 <= 4 and not 12 <= amount % 100 <= 14 else "объектов")
            verb = "Выделен" if ending == "объект" else "Выделено"
            caption = f"{verb} {amount} {ending}"
            sizes = []
            for index in indices:
                entry = entries[index]
                match = re.search(r"·\s*([0-9]+(?:[.,][0-9]+)?)\s*(байт|КБ|МБ|ГБ)$", str(entry.get("detail") or ""), re.I)
                if not match:
                    break
                sizes.append((float(match.group(1).replace(",", ".")), match.group(2)))
            if sizes and len(sizes) == amount and len({unit.casefold() for _, unit in sizes}) == 1:
                total = sum(value for value, _ in sizes)
                caption += f"  ({total:g} {sizes[0][1]})"
            bubble_w = min(content_w - 18, self.text_width(caption, 11) + 22)
            self.fill("#ebebeb", x + w - bubble_w - 9, y + h - 30, bubble_w, 24, 11)
            self.label(caption, x + w - bubble_w + 2, y + h - 25, 11, "#4f5053", width=bubble_w - 18)

        if total_units > visible and visible:
            track = max(1, y + h - start - 12)
            thumb = max(22, track * visible / total_units)
            offset = (track - thumb) * first_unit / max(1, total_units - visible)
            self.fill("#c8c8c8", x + w - 5, start + 3 + offset, 3, min(track, thumb), 2)
        if active and page.get("properties"):
            self.field_file_properties(window, page["properties"], x, y, w, h, win10=False)
        elif active and page.get("fileMenu") and (page["fileMenu"].get("kind") in ("main", "folder", "view", "context")):
            self.field_gnome_file_menu(window, page, x, y, w, h, sidebar, address_x, address_w,
                                       selected_row_x, selected_row_y, unit_h)
        elif active and page.get("field") in ("folder", "rename"):
            self.field_gnome_name_dialog(window, page, x, y, w, h, line_x, line_w, selected_row_y, row_h)

    def field_files_viewport(self, window, bounds, total, visible, selected, columns):
        maximum = max(0, total - visible)
        default = max(0, min(maximum, selected - visible + 1)) if selected >= 0 else 0
        if not window.get("active") or getattr(self, "_preview_rendering", False):
            return default
        identity = window.get("id", "files")
        signature = (window.get("folder"), total, visible, selected, columns,
                     tuple(entry.get("path") for entry in window.get("entries", ())))
        old_signature, first = self._field_files_scroll.get(identity, (None, default))
        if old_signature != signature:
            if old_signature and old_signature[0] != signature[0]:
                first = default
            first = max(0, min(maximum, first))
            if selected >= 0 and visible:
                first = min(first, selected)
                first = max(first, selected - visible + 1)
        first = max(0, min(maximum, first))
        self._field_files_scroll[identity] = (signature, first)
        self._field_files_view = (identity, bounds, maximum, signature)
        return first

    def field_files_wheel(self, dy):
        if not dy or not self._field_files_view or not self.notebook_interaction_clear():
            return False
        identity, (x, y, w, h), maximum, signature = self._field_files_view
        point = self._notebook_pointer_pos
        active = next((window for window in self.scene.get("windows", ()) if window.get("active")), {})
        if (active.get("id", "files") != identity or not point or not (x <= point[0] < x + w and y <= point[1] < y + h) or not maximum or
                (active.get("fieldPage") or {}).get("field") in ("folder", "rename", "confirm")):
            return False
        old_signature, first = self._field_files_scroll.get(identity, (signature, 0))
        step = max(1, round(abs(dy) * 3))
        self._field_files_scroll[identity] = (old_signature, max(0, min(maximum, first + (step if dy > 0 else -step))))
        self.queue_draw()
        return True

    def field_gnome_file_menu(self, window, page, x, y, w, h, sidebar, address_x, address_w,
                              selected_x=None, selected_y=None, selected_h=0):
        """The three Nautilus menus are projected by the engine, not invented here."""
        menu = page.get("fileMenu") or {}
        kind = menu.get("kind", "main")
        rows = menu.get("rows") or []
        if not rows:
            return
        default_w = {"main": 225, "folder": 230, "view": 285, "context": 270}.get(kind, 225)
        required_w = default_w
        for i, item in enumerate(rows):
            caption = str(item.get("label") or "")
            shortcut = str(item.get("shortcut") or "")
            caption_w = self.text_layout(caption, 12, bold=kind == "view" and caption.casefold() == "сортировать").get_pixel_size()[0]
            offset = 40 if kind == "view" or item.get("radio") or item.get("checked") else 19
            tail = 80 if kind == "view" and i == 0 else (self.text_width(shortcut, 11) + 25 if shortcut else 14)
            required_w = max(required_w, offset + caption_w + tail)
        panel_w = min(required_w, max(80, w - 16))
        if kind == "context":
            wanted_x = selected_x if selected_x is not None else x + sidebar + 20
        elif kind == "main":
            wanted_x = x + sidebar - 134
        elif kind == "folder":
            wanted_x = address_x + address_w - 130
        else:
            wanted_x = x + w - panel_w - 8
        px = max(x + 8, min(x + w - panel_w - 8, wanted_x))
        positions, cursor = [], 7
        separators = sum(1 for item in rows if item.get("separator"))
        context_row_h = max(21, min(32, int((h - 30 - separators * 12) / len(rows)))) if kind == "context" else 32
        for i, item in enumerate(rows):
            if item.get("separator"):
                cursor += 12
            height = 49 if kind == "view" and i == 0 else context_row_h
            positions.append((cursor, height))
            cursor += height
        natural_h = cursor + 7
        if kind == "context":
            desired_y = (selected_y + selected_h) if selected_y is not None else y + 46
            panel_h = min(natural_h, max(32, h - 16))
            if selected_y is not None and desired_y + panel_h <= y + h - 8:
                py = desired_y
            elif selected_y is not None and selected_y - panel_h >= y + 8:
                py = selected_y - panel_h
            else:
                py = max(y + 8, min(y + h - panel_h - 8, desired_y))
                if selected_y is not None and py < selected_y + selected_h and py + panel_h > selected_y:
                    px = max(x + 8, min(x + w - panel_w - 8, wanted_x + 220))
        else:
            py = y + 46
            panel_h = min(natural_h, max(32, y + h - py - 8))
        selected = menu.get("index", 0)
        selected = selected if isinstance(selected, int) else 0
        scroll = 0
        if 0 <= selected < len(positions):
            row_y, row_h = positions[selected]
            scroll = min(max(0, natural_h - panel_h), max(0, row_y + row_h + 7 - panel_h))
        self.fill("#d4d4d4", px, py, panel_w, panel_h, 2)
        self.fill("#fafafa", px + 1, py + 1, panel_w - 2, panel_h - 2, 1)
        if window.get("active") and self.explorer_command:
            bounds = (0, 0, self.get_width(), self.get_height()) if kind == "context" else (x, y, w, h)
            self._nb_hit(bounds, "explorer:manager-dismiss", "Закрыть меню")
        self.snapshot.push_clip(self.rect(px + 1, py + 1, panel_w - 2, panel_h - 2))
        for i, item in enumerate(rows):
            row_off, row_h = positions[i]
            ry = py + row_off - scroll
            if ry + row_h < py or ry > py + panel_h:
                continue
            if item.get("separator"):
                self.fill("#dbdbdb", px + 7, ry - 6, panel_w - 14, 1)
            enabled = bool(item.get("enabled", True))
            caption = str(item.get("label") or "")
            shortcut = str(item.get("shortcut") or "")
            color = "#414144" if enabled else "#a4a4a5"
            if i == selected and enabled and not (kind == "view" and i == 0):
                self.fill("#e9e9e9", px + 7, ry, panel_w - 14, row_h, 8)
            if kind == "view" and i == 0:
                self.label(caption, px + 40, ry + 13, 12, color, width=max(1, panel_w - 120))
                zoom = page.get("zoom", 0)
                zoom = zoom if isinstance(zoom, int) else 0
                for sign, value, bx in (("−", "-1", px + panel_w - 73), ("+", "+1", px + panel_w - 38)):
                    available = zoom > -1 if value == "-1" else zoom < 1
                    self.fill("#e5e5e5" if available else "#efefef", bx, ry + 9, 28, 28, 6)
                    self.label(sign, bx + 8, ry + 8, 18, "#333336" if available else "#aaaaaa")
                    if available and py <= ry + 9 and ry + 37 <= py + panel_h:
                        self._nb_hit((bx, ry + 9, 28, 28), "explorer:manager-zoom", "Размер значков", path=value)
                continue
            is_radio = bool(item.get("radio"))
            is_checked = bool(item.get("checked"))
            mark_y = ry + (row_h - 16) / 2 if kind == "context" else ry + 8
            if is_radio:
                self.fill("#bebec0", px + 16, mark_y, 16, 16, 8)
                self.fill("#fafafa", px + 17, mark_y + 1, 14, 14, 7)
                if is_checked:
                    self.fill("#333336", px + 21, mark_y + 5, 6, 6, 3)
            elif is_checked:
                self.label("✓", px + 16, mark_y - 2, 14, "#424244")
            offset = 40 if kind == "view" or is_radio or is_checked else 19
            bold = kind == "view" and caption.casefold() == "сортировать"
            sw = min(90, self.text_width(shortcut, 11)) if shortcut else 0
            text_y = ry + (row_h - 16) / 2 if kind == "context" else ry + 8
            self.label(caption, px + offset, text_y, 12, color, bold=bold,
                       width=max(1, panel_w - offset - (sw + 23 if shortcut else 12)))
            if shortcut:
                self.label(shortcut, px + panel_w - sw - 15, text_y + 1, 11, "#99999b", width=sw + 1)
            if enabled and py <= ry and ry + row_h <= py + panel_h:
                self._nb_hit((px + 7, ry, panel_w - 14, row_h), "explorer:manager-option", caption, path=str(i))
        self.snapshot.pop()

    def field_gnome_name_dialog(self, window, page, x, y, w, h, line_x, line_w, selected_y, row_h):
        folder = page.get("field") == "folder"
        if folder:
            self.fill("rgba(0,0,0,.18)", x, y, w, h)
            panel_w, panel_h = min(450, w - 36), min(220, h - 36)
            px, py = x + (w - panel_w) / 2, y + (h - panel_h) / 2
            self.fill("rgba(0,0,0,.15)", px - 2, py - 1, panel_w + 4, panel_h + 5, 15)
            self.fill("#fafafa", px, py, panel_w, panel_h, 14)
            title = "Создать папку"
            tw = self.text_width(title, 13)
            self.label(title, px + (panel_w - tw) / 2, py + 16, 13, "#343437", bold=True)
            self.fill("#e7e7e7", px + panel_w - 35, py + 11, 24, 24, 12)
            self.label("×", px + panel_w - 28, py + 10, 15, "#424244")
            input_x, input_y, input_w, input_h = px + 14, py + 70, panel_w - 28, 54
            self.fill("#e88d73", input_x, input_y, input_w, input_h, 12)
            input_surface = "#39393b" if self._field_gnome_paint and self._field_gnome_dark else "#ffffff"
            self.fill(input_surface, input_x + 2, input_y + 2, input_w - 4, input_h - 4, 10)
            self.label("Имя папки", input_x + 14, input_y + 9, 10, "#9b9b9d")
            self.field(window.get("input", ""), window, input_x + 14, input_y + 27, input_w - 28,
                       13, "#303137", mono=False, selection_color="#e5b6a9", caret_color="#252525")
            button_w = 120
            bx, by = px + (panel_w - button_w) / 2, py + panel_h - 67
            self.fill("#e79c84", bx, by, button_w, 43, 22)
            self.label("Создать", bx + 30, by + 13, 13, "#ffffff", bold=True, width=button_w - 40)
        else:
            panel_w, panel_h = min(312, w - 36), 182
            px = min(x + w - panel_w - 12, max(x + 12, line_x + line_w * .2))
            desired = (selected_y + row_h) if selected_y is not None else y + (h - panel_h) / 2
            py = min(y + h - panel_h - 8, max(y + 55, desired))
            self.fill("#d8d8d8", px, py, panel_w, panel_h)
            self.fill("#fafafa", px + 1, py + 1, panel_w - 2, panel_h - 2)
            title = "Переименовать файл"
            tw = self.text_width(title, 17)
            self.label(title, px + max(12, (panel_w - tw) / 2), py + 38, 17, "#343437", bold=True, width=panel_w - 24)
            input_x, input_y, input_w, input_h = px + 27, py + 76, panel_w - 54, 34
            self.fill("#e88d73", input_x, input_y, input_w, input_h, 8)
            self.fill("#ededed", input_x + 2, input_y + 2, input_w - 4, input_h - 4, 6)
            self.field(window.get("input", ""), window, input_x + 9, input_y + 9, input_w - 18,
                       13, "#303137", mono=False, selection_color="#e5b6a9", caret_color="#252525")
            button_w = 146
            bx, by = px + panel_w - button_w - 27, py + 122
            self.fill("#e79c84", bx, by, button_w, 34, 8)
            self.label("Переименовать", bx + 16, by + 9, 12, "#ffffff", bold=True, width=button_w - 25)
        if window.get("active") and self.explorer_command:
            self._nb_hit((x, y, w, h), "field-dialog:block" if folder else "explorer:manager-name-cancel", "")
            self._nb_hit((bx, by, button_w, 43 if folder else 34), "explorer:manager-name-ok", "Подтвердить", path="")
            if folder:
                self._nb_hit((px + panel_w - 35, py + 11, 24, 24), "explorer:manager-name-cancel", "Отмена", path="")

    def field_gnome_symbolic(self, kind, x, y, size, color="#303137"):
        names = {"home": "user-home-symbolic", "star": "starred-symbolic", "desktop": "user-desktop-symbolic",
                 "network": "network-workgroup-symbolic", "bin": "user-trash-symbolic", "trash": "user-trash-symbolic",
                 "disk": "drive-harddisk-symbolic", "drive": "drive-harddisk-symbolic",
                 "wifi": "network-wireless-signal-excellent-symbolic", "audio": "audio-volume-high-symbolic",
                 "battery": "battery-good-symbolic", "folder-search": "nautilus-folder-search-symbolic"}
        name = names.get(kind)
        if not name:
            return False
        key = ("field-symbolic", name, size)
        if key not in self.icons:
            theme = Gtk.IconTheme.get_for_display(self.get_display())
            self.icons[key] = (theme.lookup_icon(name, None, size, 1, Gtk.TextDirection.LTR, Gtk.IconLookupFlags(0))
                               if theme.has_icon(name) else None)
        paintable = self.icons[key]
        if not paintable:
            return False
        point = Graphene.Point(); point.init(x, y)
        self.snapshot.save(); self.snapshot.translate(point)
        if isinstance(paintable, Gtk.SymbolicPaintable):
            palette = [ink(self.foreground(color)), ink("#b54435"), ink("#c88827"), ink("#38805b")]
            paintable.snapshot_symbolic(self.snapshot, size, size, palette)
        else:
            paintable.snapshot(self.snapshot, size, size)
        self.snapshot.restore()
        return True

    def field_native_file_icon(self, name, folder, x, y, size=16):
        """Use the user's current GNOME icon theme, with the old vector fallback."""
        cache_key = ("field-file", size, "folder" if folder else name.rsplit(".", 1)[-1].lower())
        if cache_key not in self.icons:
            theme = Gtk.IconTheme.get_for_display(self.get_display())
            try:
                if folder:
                    icon = Gio.ThemedIcon.new("folder")
                else:
                    content_type, _uncertain = Gio.content_type_guess(name, None)
                    icon = Gio.content_type_get_icon(content_type)
                names = icon.get_names() if isinstance(icon, Gio.ThemedIcon) else []
                self.icons[cache_key] = (theme.lookup_by_gicon(icon, size, 1, Gtk.TextDirection.LTR,
                                                              Gtk.IconLookupFlags(0))
                                         if not names or any(theme.has_icon(item) for item in names) else None)
            except (TypeError, ValueError, GLib.Error):
                self.icons[cache_key] = None
        paintable = self.icons[cache_key]
        if not paintable:
            return False
        point = Graphene.Point()
        point.init(x, y)
        self.snapshot.save()
        self.snapshot.translate(point)
        paintable.snapshot(self.snapshot, size, size)
        self.snapshot.restore()
        return True
