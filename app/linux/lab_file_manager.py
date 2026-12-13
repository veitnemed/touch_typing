"""Render the simulated file manager and its action menus."""

import base64

from gi.repository import Gdk, GLib, Graphene, Pango
from lab_render import ink, win_shell_glyph
from lab_nautilus import NautilusSurface
from lab_explorer_ribbon import ExplorerRibbonSurface


class FileManagerSurface(NautilusSurface, ExplorerRibbonSurface):
    def field_win_context(self, window, menu, x, y, width, height, anchor_x, anchor_y, row_height):
        rows = menu.get("rows") or []
        if not rows:
            return
        required = 190
        for item in rows:
            required = max(required, 45 + self.text_width(str(item.get("label") or ""), 11) +
                           self.text_width(str(item.get("shortcut") or ""), 10) + 32)
        w = min(required, max(90, width - 12))
        offsets, total = [], 4
        separators = sum(1 for item in rows if item.get("separator"))
        item_h = max(18, min(25, int((height - 20 - separators * 8) / len(rows))))
        for item in rows:
            if item.get("separator"):
                total += 8
            offsets.append(total)
            total += item_h
        h = min(total + 4, max(35, height - 12))
        px = max(x + 6, min(x + width - w - 6, anchor_x))
        desired = anchor_y + row_height if anchor_y is not None else y + 42
        if anchor_y is not None and desired + h <= y + height - 6:
            py = desired
        elif anchor_y is not None and anchor_y - h >= y + 6:
            py = anchor_y - h
        else:
            py = max(y + 6, min(y + height - h - 6, desired))
            if anchor_y is not None and py < anchor_y + row_height and py + h > anchor_y:
                px = max(x + 6, min(x + width - w - 6, anchor_x + 220))
        selected = menu.get("index", 0)
        selected = selected if isinstance(selected, int) else 0
        scroll = min(max(0, total + 4 - h), max(0, offsets[selected] + item_h + 5 - h) if 0 <= selected < len(rows) else 0)
        self.fill("rgba(0,0,0,.2)", px + 3, py + 4, w, h)
        self.fill("#a6a6a6", px, py, w, h)
        self.fill("#f4f4f4", px + 1, py + 1, w - 2, h - 2)
        self._nb_hit((0, 0, self.get_width(), self.get_height()), "explorer:manager-dismiss", "Закрыть меню")
        self.snapshot.push_clip(self.rect(px + 1, py + 1, w - 2, h - 2))
        for i, item in enumerate(rows):
            yy = py + offsets[i] - scroll
            if yy + item_h <= py or yy >= py + h:
                continue
            if item.get("separator"):
                self.fill("#d0d0d0", px + 26, yy - 4, w - 32, 1)
            enabled = bool(item.get("enabled", True))
            if enabled and i == selected:
                self.fill("#d5eaf9", px + 2, yy, w - 4, item_h - 1)
            caption, shortcut = str(item.get("label") or ""), str(item.get("shortcut") or "")
            text_y = yy + max(1, (item_h - 15) / 2)
            if item.get("checked"):
                self.label("✓", px + 7, text_y, 11, "#202020")
            sw = self.text_width(shortcut, 10) if shortcut else 0
            self.label(caption, px + 28, text_y, 11, "#202020" if enabled else "#999999", width=max(1, w - 45 - sw))
            if shortcut:
                self.label(shortcut, px + w - sw - 11, text_y + 1, 10, "#777777", width=sw + 1)
            if enabled and yy >= py and yy + item_h <= py + h:
                self._nb_hit((px + 2, yy, w - 4, item_h - 1), "explorer:manager-option", caption, path=str(i))
        self.snapshot.pop()

    def field_file_properties(self, window, props, x, y, width, height, *, win10):
        """Display only metadata supplied by the field engine."""
        previous = self._field_gnome_paint
        self._field_gnome_paint = False
        try:
            self._field_file_properties_draw(window, props, x, y, width, height, win10=win10)
        finally:
            self._field_gnome_paint = previous

    def _field_file_properties_draw(self, window, props, x, y, width, height, *, win10):
        dark = not win10 and self._field_gnome_dark
        name = str(props.get("name") or "")
        count = props.get("count", 1)
        count = count if isinstance(count, int) else 1
        folder = bool(props.get("folder"))
        fg, muted = ("#ededed", "#aaaaad") if dark else ("#202020", "#626970")
        panel = "#282828" if dark else "#ffffff" if win10 else "#fafafa"
        block = "#39393b" if dark else "#eeeeee"
        w = min(450 if not win10 else 425, max(160, width - 24))
        compact = not win10 and height < 370
        font = 11 if height >= 390 else 10
        line_width = max(40, w - (124 if win10 else 54))
        fields = [("Тип", props.get("type")), ("Расположение" if win10 else "Родительская папка", props.get("location")),
                  ("Размер", props.get("size")), ("Изменён" if win10 else "Последнее изменение", props.get("modified"))]
        fields = [(label, str(value)) for label, value in fields if value is not None and str(value) != ""]
        if count > 1:
            fields.insert(0, ("Выбрано", str(count)))
        def layout(value, available, size, bold=False):
            result = self.text_layout(value, size, bold=bold)
            result.set_width(max(1, int(available * Pango.SCALE)))
            result.set_wrap(Pango.WrapMode.WORD_CHAR)
            return result
        title_layout = layout(name, w - 50, 13 if win10 else 15, True)
        if not win10:
            title_layout.set_alignment(Pango.Alignment.CENTER)
        title_h = title_layout.get_pixel_size()[1]
        lines = [(label, value, layout(value, line_width, font)) for label, value in fields]
        def property_row_height(item):
            return max(23 if win10 else 31 if compact else 40,
                       item.get_pixel_size()[1] + (8 if win10 else 17 if compact else 23))
        rows_h = sum(property_row_height(item) for _, _, item in lines)
        header_h = (67 if win10 else 83 if compact else 115) + title_h
        h = min(max(110, height - 24), header_h + rows_h + (46 if win10 else 22))
        px, py = x + (width - w) / 2, y + (height - h) / 2
        self.fill("rgba(0,0,0,.32)", x, y, width, height)
        self.fill("rgba(0,0,0,.2)", px + 3, py + 4, w, h, 0 if win10 else 14)
        self.fill(panel, px, py, w, h, 0 if win10 else 14)
        self._nb_hit((0, 0, self.get_width(), self.get_height()), "field-dialog:block", None)
        def paint_layout(value, xx, yy, color):
            point = Graphene.Point(); point.init(xx, yy)
            self.snapshot.save(); self.snapshot.translate(point)
            self.snapshot.append_layout(value, ink(self.foreground(color)))
            self.snapshot.restore()
        if win10:
            self.label("Свойства", px + 12, py + 9, 12, fg)
            self.label("Общие", px + 18, py + 36, 11, fg)
            self.fill("#dadada", px + 10, py + 59, w - 20, 1)
            self.field_win_file_icon(name, folder, px + 17, py + 72)
            paint_layout(title_layout, px + 42, py + 69, fg)
        else:
            if count == 1:
                self.label("★" if props.get("starred") else "☆", px + 15, py + 8, 18, muted, width=22)
                self._nb_hit((px + 8, py + 5, 33, 32), "explorer:manager-property-star", "Избранное")
            icon_size = 36 if compact else 56
            if not self.field_native_file_icon(name, folder, px + (w - icon_size) / 2, py + 38, icon_size):
                self.files_glyph("folder" if folder else "file", px + (w - 14) / 2, py + 48, False)
            paint_layout(title_layout, px + 25, py + 42 + icon_size, fg)
        self.chrome_mark("close", px + w - 31, py + 11, 14, muted, panel)
        self._nb_hit((px + w - 38, py + 5, 32, 30), "explorer:manager-dismiss", "Закрыть")
        yy = py + header_h
        self.snapshot.push_clip(self.rect(px + 8, yy, w - 16, max(0, h - header_h - (45 if win10 else 8))))
        for caption, _value, value_layout in lines:
            row_h = property_row_height(value_layout)
            if win10:
                self.label(caption + ":", px + 18, yy + 3, font, muted, width=96)
                paint_layout(value_layout, px + 110, yy + 3, fg)
            else:
                self.fill(block, px + 16, yy, w - 32, row_h - 5, 7)
                self.label(caption, px + 29, yy + 4, 10, muted, width=w - 58)
                paint_layout(value_layout, px + 29, yy + (15 if compact else 19), fg)
            yy += row_h
        self.snapshot.pop()
        if win10:
            self.fill("#dedede", px, py + h - 42, w, 1)
            bx, by = px + w - 92, py + h - 33
            self.fill("#0078d7", bx, by, 76, 25)
            self.fill("#f0f0f0", bx + 1, by + 1, 74, 23)
            self.label("ОК", bx + 29, by + 4, 11, fg)
            self._nb_hit((bx, by, 76, 25), "explorer:manager-dismiss", "Закрыть")

    @staticmethod
    def files_caption(window, win10):
        if window.get("focus") == "image-preview":
            return "Просмотр фотографий" if win10 else "Просмотр изображения"
        if (window.get("fileManager") or {}).get("recent"):
            return "Быстрый доступ" if win10 else "Недавние файлы"
        folder = window.get("folder", "/home/student")
        if folder == "/home/student":
            return "Student" if win10 else "Домашняя папка"
        if folder == "/home/student/.Trash":
            return "Корзина"
        return folder.rsplit("/", 1)[-1] or ("Учебный диск" if win10 else "Файловая система")

    def files(self, window, x, y, w, h, *, win10=False):
        if window.get("focus") == "image-preview" and window.get("imagePreview"):
            data = base64.b64decode(window["imagePreview"].split(",", 1)[1])
            texture = Gdk.Texture.new_from_bytes(GLib.Bytes.new(data))
            self.fill("#242427", x, y, w, h)
            scale = max(0, min((w - 20) / texture.get_width(), (h - 20) / texture.get_height()))
            iw, ih = texture.get_width() * scale, texture.get_height() * scale
            self.snapshot.append_texture(texture, self.rect(x + (w - iw) / 2, y + (h - ih) / 2, iw, ih))
            return
        page = window.get("fieldPage") or {}
        field_win = bool(win10 and self.scene.get("fieldMission") and window.get("fieldPage") is not None)
        file_menu = page.get("fileMenu") or {}
        ribbon_open = field_win and file_menu.get("kind") in ("win-home", "win-share", "win-view")
        if page and win10 and window.get("active") and not getattr(self, "_preview_rendering", False):
            self.field_grid_columns = 1
        tabs = page.get("tabs") or []
        if tabs and not win10:
            self.fill("#e8e5e2", x, y, w, 28)
            tab_width = min(170, max(55, w / len(tabs)))
            for i, tab in enumerate(tabs):
                tx = x + i * tab_width
                if tab.get("active"):
                    self.fill("#faf9f7", tx, y, tab_width - 2, 28)
                    self.fill("#c27143", tx, y + 26, tab_width - 2, 2)
                self.label(tab.get("title", ""), tx + 10, y + 6, 11, "#4d454a", width=tab_width - 20)
                if window.get("active") and self.explorer_command:
                    self._nb_hit((tx, y, tab_width - 2, 28), "explorer:manager-tab", "Открыть папку",
                                 path=str(tab.get("index", i)))
            y += 28
            h -= 28
        home = "/home/student"
        folder = window.get("folder", home)
        leaf = self.files_caption(window, win10)
        focus = window.get("focus")
        manager = window.get("fileManager") or {}
        recent = manager.get("recent", False)
        interactive = self.explorer_command and window.get("active") and focus != "file-name"

        def hit(box, action, label, path="", clicks=1):
            if interactive:
                self._nb_hit(box, "explorer:manager-" + action, label, path=path, clicks=clicks)

        search = focus in ("file-search", "file-results")
        query = window.get("input" if focus == "file-search" else "query", "")
        inline_search = win10 and w > 595 and not recent
        fg = "#232323"
        muted = "#5b6470" if win10 else "#5d5c59"
        edge = "#dedfe2" if win10 else "#ddd9d5"
        selected_bg = "#cce8ff" if win10 else "#f4e0d4"
        # Keep the collapsed ribbon and the location bar full-width, even above the sidebar.
        ribbon = (21 + (88 if ribbon_open else 0)) if win10 else 0
        bar = y + ribbon
        search_top = bar + (30 if win10 else 34)
        list_top = search_top + (32 if search and not inline_search else 0)
        side = 0 if field_win and not page.get("navigation", True) else min(155, w * .29)
        status_h = 18
        status_y = y + h - status_h
        self.fill("#ffffff", x, y, w, h)
        self.fill("#fcfcfc" if win10 else "#f5f3f1", x, y, w, list_top - y)
        if win10:
            self.fill("#0067b8", x, y, 47, 21)
            self.label("Файл", x + 9, y + 3, 10, "#ffffff")
            for offset, caption in ((56, "Главная"), (118, "Поделиться"), (199, "Вид")):
                self.label(caption, x + offset, y + 3, 10, fg)
            self.fill(edge, x + 47, bar - 1, w - 47, 1)
        for offset, glyph, available, command, caption in (
            (8, "←", window.get("folderCanBack"), "back", "Назад"),
            (26, "→", window.get("folderCanForward"), "forward", "Вперёд"),
            (44, "↑" if win10 else "⌃", manager.get("canGoUp"), "up", "На уровень выше")
        ):
            self.label(glyph, x + offset, bar + 4, 14, fg if available else "#939393")
            if available:
                hit((x + offset - 2, bar + 3, 18, 23), command, caption)
        if recent:
            location = leaf
        elif win10:
            location = (window.get("windowsPath") or folder).replace("\\", "   ›   ")
        elif folder == home or folder.startswith(home + "/"):
            location = "Домашняя папка" + folder[len(home):].replace("/", "   ›   ")
        else:
            location = "Файловая система" + (("   ›   " + folder.strip("/").replace("/", "   ›   ")) if folder != "/" else "")
        address_x = x + 62
        address_right = x + w - (max(167, min(208, int(w * .27))) if inline_search else 37 if not recent else 9)
        self.fill(edge, address_x, bar + 3, address_right - address_x, 23, 0 if win10 else 4)
        self.fill("#ffffff", address_x + 1, bar + 4, address_right - address_x - 2, 21, 0 if win10 else 3)
        self.files_glyph("folder" if win10 else "home", address_x + 6, bar + 9, win10)
        if page and focus != "file-address":
            hit((address_x, bar + 3, address_right - address_x, 23), "address", "Адрес папки · Ctrl+L")
        if focus == "file-address" and window.get("active"):
            self.field(window.get("input", ""), window, address_x + 25, bar + 6,
                       address_right - address_x - 31, 11, fg, mono=False,
                       selection_color="#9bc8fa", caret_color="#151515", scroll_key=("file-address", window.get("id")))
        else:
            if field_win and page.get("breadcrumbs"):
                self.field_breadcrumbs(page["breadcrumbs"], address_x + 25, bar + 3,
                                       address_right - address_x - 31, 23, 11, fg, interactive, "windows")
            else:
                self.label(location, address_x + 25, bar + 6, 11, fg, width=address_right - address_x - 31)
        if inline_search or search:
            fx = address_right + 7 if inline_search else x + 9
            fy = bar + 3 if inline_search else search_top + 1
            field_w = x + w - fx - 9
            self.fill(("#0067b8" if win10 else "#a34f23") if focus == "file-search" else edge,
                      fx, fy, field_w, 23 if inline_search else 25, 0 if win10 else 5)
            self.fill("#ffffff", fx + 1, fy + 1, field_w - 2, 21 if inline_search else 23, 0 if win10 else 4)
            if search:
                prefix = 56 if inline_search else 108
                self.label("Поиск" if inline_search else "Поиск по имени", fx + 8, fy + 4, 10, muted, width=prefix - 12)
                self.field(query, window, fx + prefix, fy + 3, field_w - prefix - 10, 12, fg,
                           focused=focus == "file-search", mono=False, selection_color="#9bc8fa", caret_color="#151515")
            else:
                self.label("Поиск: " + leaf, fx + 8, fy + 4, 10, muted, width=field_w - 16)
            if focus != "file-search":
                hit((fx, fy, field_w, 24), "search", "Поиск по имени")
        if not inline_search and not recent:
            sx = x + w - 33
            self.fill(edge, sx, bar + 3, 25, 23, 4)
            self.fill("#ffffff", sx+1, bar + 4, 23, 21, 3)
            self.chrome_mark("search", sx + 6, bar + 7, 13, muted, "#ffffff")
            hit((sx, bar + 3, 25, 23), "search", "Поиск по имени")

        self.fill("#fafafa" if win10 else "#f5f3f1", x, list_top, side, status_y - list_top)
        self.fill(edge, x + side, list_top, 1, status_y - list_top)
        self.fill(edge, x, list_top, w, 1)
        for i, place in enumerate(manager.get("places", ()) if side else ()):
            ty = list_top + 5 + i * 22 + (6 if win10 and i >= 5 else 0)
            if ty + 21 > status_y:
                break
            if win10 and i == 5:
                self.fill(edge, x + 8, ty - 3, side - 16, 1)
            path, name, icon = place["path"], place["title"], place["kind"]
            # A pinned parent is not the current folder. Highlighting project while
            # showing project/logs misleads the "Выберите project" exercise.
            current = path and (folder == path or (not win10 and path not in ("/", home) and folder.startswith(path + "/")))
            if current:
                self.fill("#e7e7e7" if win10 else selected_bg, x + 5, ty - 1, side - 10, 20, 0 if win10 else 4)
            self.files_glyph(icon, x + 11, ty + 3, win10)
            self.label(name, x + 30, ty + 1, 11, fg, width=side - 35)
            hit((x + 5, ty - 1, side - 10, 21), "place", "Открыть " + name, path)

        entries = window.get("entries", [])
        selected = window.get("item", -1)
        if page and isinstance(page.get("cursor"), int):
            selected = page["cursor"]
        anchor = page.get("anchor", -1)
        anchor = anchor if isinstance(anchor, int) else -1
        selection_set = ({i for i in page["selected"] if isinstance(i, int) and 0 <= i < len(entries)}
                         if isinstance(page.get("selected"), list) else None)
        start = list_top + 25
        columns = []
        if page:
            # Keep the name useful in narrow windows; drop secondary columns
            # progressively rather than squeezing all of them to unreadable widths.
            list_width = max(1, w - side - 8)
            widths = {"modified": 135, "type": 145, "size": 78}
            priorities = ("modified", "size", "type") if win10 else ("size", "modified", "type")
            selected_columns, used = set(), 0
            minimum_name = min(170, max(95, list_width * .46))
            for key in priorities:
                if list_width - used - widths[key] >= minimum_name:
                    selected_columns.add(key)
                    used += widths[key]
            kind_x = x + side + list_width - used
            order = ("modified", "type", "size") if win10 else ("size", "type", "modified")
            captions = {"modified": "Дата изменения" if win10 else "Изменён", "type": "Тип", "size": "Размер"}
            left = kind_x
            for key in order:
                if key in selected_columns:
                    columns.append((key, left, widths[key]))
                    left += widths[key]
            sort = page.get("sort", "name")
            arrow = " ↓" if page.get("descending") else " ↑"
            self.label("Имя" + (arrow if sort == "name" else ""), x + side + 11, list_top + 5, 10, muted, width=max(1, kind_x - x - side - 21))
            hit((x + side + 4, list_top, max(1, kind_x - x - side - 5), 22), "sort", "Сортировать по имени", "name")
            for key, left, width in columns:
                self.fill(edge, left, list_top + 3, 1, 17)
                self.label(captions[key] + (arrow if sort == key else ""), left + 7, list_top + 5, 10, muted, width=width - 13)
                if key in ("size", "modified"):
                    hit((left, list_top, width, 22), "sort", "Сортировать: " + captions[key], key)
        else:
            kind_x = x + side + (w - side) * (.59 if search or recent else .72)
            self.label("Имя", x + side + 11, list_top + 5, 10, muted, width=kind_x - x - side - 21)
            self.label("Папка" if search or recent else "Тип", kind_x + 7, list_top + 5, 10, muted, width=x + w - kind_x - 13)
            self.fill(edge, kind_x, list_top + 3, 1, 17)
        self.fill(edge, x + side + 1, start - 3, w - side - 1, 1)
        row = 22 if win10 else 25
        visible = max(0, int((status_y - start) / row))
        first = self.field_files_viewport(window, (x + side, start, w - side, max(0, status_y - start)),
                                          len(entries), visible, selected, 1) if page else max(0, selected - visible + 1)
        selected_row_y = None
        for i, entry in enumerate(entries[first:first + visible], first):
            ty = start + (i - first) * row
            if i == selected:
                selected_row_y = ty
            is_folder = entry.get("kind") == "folder"
            name = entry.get("title", "")
            extension = name.rsplit(".", 1)[-1].lower() if "." in name.strip(".") else ""
            selected_row = (i in selection_set if selection_set is not None else
                            (selected >= 0 and min(selected, anchor) <= i <= max(selected, anchor)
                             if page and anchor >= 0 else i == selected))
            list_focused = bool(window.get("active")) and (focus or "body") in ("body", "file-results")
            if selected_row:
                self.fill(selected_bg if list_focused else "#e7e7e7", x + side + 4, ty,
                          w - side - 8, row - 1, 0 if win10 else 4)
            elif not win10 and (i - first) % 2:
                self.fill("#faf9f8", x + side + 1, ty, w - side - 1, row - 1)
            if list_focused and i == selected:
                outline = "#7db4da" if win10 else "#a1a1a1"
                self.fill(outline, x + side + 4, ty, w - side - 8, 1)
                self.fill(outline, x + side + 4, ty + row - 2, w - side - 8, 1)
                self.fill(outline, x + side + 4, ty, 1, row - 1)
                self.fill(outline, x + w - 5, ty, 1, row - 1)
            icon_x, icon_y = x + side + 11, ty + (row - 16) / 2
            if page:
                if win10:
                    self.field_win_file_icon(name, is_folder, icon_x, icon_y)
                elif not self.field_native_file_icon(name, is_folder, icon_x, icon_y):
                    self.files_glyph("folder" if is_folder else "picture" if extension == "png" else "file",
                                     icon_x, icon_y + 2, False)
            else:
                self.files_glyph("folder" if is_folder else "picture" if extension == "png" else "file",
                                 icon_x, icon_y + 2, win10)
            if i == selected and window.get("focus") == "file-name":
                self.fill("#ffffff", x + side + 28, ty+1, kind_x - x - side - 35, row-3, 2)
                self.field(window.get("input", ""), window, x + side + 31, ty + (row - 15) / 2,
                           kind_x - x - side - 39, 11, fg, mono=False, selection_color="#9bc8fa",
                           caret_color="#151515")
            else:
                display_name = name
                if field_win and not page.get("extensions", True) and not is_folder and extension:
                    display_name = name.rsplit(".", 1)[0]
                self.label(display_name, x + side + 31, ty + (row - 15) / 2, 11, fg, width=kind_x - x - side - 39)
            kind = ("Папка с файлами" if win10 else "Папка") if is_folder else {
                "py": "Файл Python", "txt": "Текстовый документ", "md": "Документ Markdown",
                "csv": "Таблица CSV", "json": "Файл JSON", "png": "Изображение PNG",
            }.get(extension, ("Файл " + extension.upper()) if extension else "Файл")
            if page and not is_folder:
                kind = {"pdf": "Документ PDF", "doc": "Документ Word", "docx": "Документ Word",
                        "xls": "Книга Excel", "xlsx": "Книга Excel", "jpg": "Изображение JPEG",
                        "jpeg": "Изображение JPEG", "svg": "Изображение SVG"}.get(extension, kind)
            if search and not page:
                relative = entry.get("path", "").removeprefix(folder.rstrip("/") + "/")
                kind = relative.rpartition("/")[0] or "Здесь"
            elif recent and not page:
                kind = entry.get("detail") or kind
            if page:
                modified, separator, size = str(entry.get("detail") or "").partition(" · ")
                # Older projections can provide the same metadata in page rows.
                data = (page.get("rows") or [])
                labels = [str(value).casefold() for value in (page.get("columns") or [])]
                values = data[i] if i < len(data) else []
                if not modified:
                    modified = next((str(values[j]) for j, caption in enumerate(labels)
                                     if j < len(values) and ("измен" in caption or "дата" in caption)), "")
                if not separator:
                    size = next((str(values[j]) for j, caption in enumerate(labels)
                                 if j < len(values) and "размер" in caption), "")
                details = {"modified": modified, "size": "" if is_folder else size, "type": kind}
                for key, left, width in columns:
                    self.label(details[key], left + 7, ty + (row - 14) / 2, 10, muted, width=width - 13)
            else:
                self.label(kind, kind_x + 7, ty + (row - 14) / 2, 10, muted, width=x + w - kind_x - 13)
            row_box = (x + side + 4, ty, w - side - 8, row - 1)
            hit(row_box, "select", "Выбрать " + name, entry["path"])
            hit(row_box, "open", "Открыть " + name + " · двойной щелчок", entry["path"], clicks=2)
        if not entries and status_y - start >= 23:
            empty = ("Открытые в этом занятии файлы появятся здесь" if recent else "Папка пуста" if not search
                     else "Нет совпадений" if query.strip() else "Введите часть имени файла")
            self.label(empty, x + side + 11, start + 7, 11, muted, width=w - side - 21)

        self.fill("#f8f8f8" if win10 else "#f7f5f3", x, status_y, w, status_h)
        self.fill(edge, x, status_y, w, 1)
        status = f"Найдено: {len(entries)}   |   В папке: {leaf}" if search else f"Объектов: {len(entries)}"
        if 0 <= selected < len(entries) and (selection_set is None or selection_set):
            selected_count = (len(selection_set) if selection_set is not None else
                              (min(len(entries) - 1, max(selected, anchor)) - max(0, min(selected, anchor)) + 1
                               if page and anchor >= 0 else 1))
            status += (f"   |   Выбрано: {selected_count}" if selected_count > 1 else
                       "   |   Выбран: " + entries[selected].get("title", ""))
        if focus == "file-name" or window.get("status", "").startswith(("Создана копия:", "К копированию:", "Перемещён:")):
            status = window.get("status") or status
        self.label(status, x + 10, status_y + 2, 10, muted, width=w - 20)
        if field_win:
            self.field_win_ribbon(window, page, x, y, w, h)
            if window.get("active") and page.get("properties"):
                self.field_file_properties(window, page["properties"], x, y, w, h, win10=True)
            elif window.get("active") and (page.get("fileMenu") or {}).get("kind") == "win-context":
                self.field_win_context(window, page["fileMenu"], x, y, w, h,
                                       x + side + 10, selected_row_y, row)

    def field_breadcrumbs(self, crumbs, x, y, width, height, size, color, interactive, style):
        """Keep whole trailing path segments and route each parent to its path."""
        if width <= 0:
            return
        items = [item for item in crumbs if isinstance(item, dict)]
        lengths = [max(18, self.text_layout(str(item.get("label") or ""), size,
                                           bold=style == "ubuntu").get_pixel_size()[0] + 16)
                   for item in items]
        separator = 15 if style == "windows" else 19
        first, used = 0, sum(lengths) + separator * max(0, len(items) - 1)
        if used > width:
            while first < len(items) - 1 and used > width - 15:
                used -= lengths[first] + separator
                first += 1
        cursor = x
        if first:
            self.label("…", cursor, y + (height - 16) / 2, size, color, width=14)
            cursor += 15
        self.snapshot.push_clip(self.rect(x, y, width, height))
        for i in range(first, len(items)):
            item, segment_w = items[i], lengths[i]
            segment_w = min(segment_w, x + width - cursor)
            if segment_w <= 0:
                break
            caption = str(item.get("label") or "")
            active = bool(item.get("active")) or i == len(items) - 1
            tone = "#8b8b8b" if style == "ubuntu" and not active else color
            self.label(caption, cursor + 4, y + (height - 16) / 2, size, tone,
                       bold=style == "ubuntu", width=segment_w - 8)
            if interactive and not active and item.get("path"):
                self._nb_hit((cursor, y, segment_w, height), "explorer:manager-breadcrumb",
                             "Открыть " + caption, path=str(item["path"]))
            elif interactive and active:
                self._nb_hit((cursor, y, segment_w, height), "field-dialog:block", None)
            cursor += segment_w
            if i + 1 < len(items):
                self.label("›" if style == "windows" else "/", cursor + 3,
                           y + (height - 17) / 2, size, "#8b8b8b" if style == "ubuntu" else color,
                           width=separator - 3)
                cursor += separator
        self.snapshot.pop()

    def field_win_file_icon(self, name, folder, x, y):
        if folder:
            self.files_glyph("folder", x, y + 2, True)
            return
        extension = name.rsplit(".", 1)[-1].lower() if "." in name else ""
        tone = {"pdf": "#d85d55", "doc": "#3678c4", "docx": "#3678c4", "xls": "#3e956a",
                "xlsx": "#3e956a", "csv": "#3e956a", "png": "#60a188", "jpg": "#60a188"}.get(extension, "#6e91b5")
        self.fill("#a6b8c8", x + 2, y + 1, 11, 14, 1)
        self.fill("#ffffff", x + 3, y + 2, 9, 12)
        self.fill(tone, x + 3, y + 8, 9, 5)
        self.fill("#ffffff", x + 5, y + 10, 5, 1)

    def files_glyph(self, kind, x, y, win10):
        icon = "#337aae" if win10 else "#67645f"
        if win10 and kind in ("download","desktop"):
            self.snapshot.append_texture(win_shell_glyph(kind),self.rect(x-1,y-1,15,15))
        elif kind == "folder":
            self.fill("#dcae47" if win10 else "#967568", x + 1, y, 6, 4, 1.5)
            self.fill("#f3ca5e" if win10 else "#af8a79", x, y + 3, 14, 9, 1.5)
            self.fill("#ffe391" if win10 else "#ccaa9a", x + 1, y + 4, 12, 1)
        elif kind in ("file", "picture"):
            self.fill(icon, x + 2, y, 10, 12, 1.5)
            self.fill("#ffffff", x + 3, y + 1, 8, 10)
            if kind == "picture":
                self.fill("#7bb29b", x + 4, y + 5, 6, 5)
                self.fill("#cb933f", x + 8, y + 3, 2, 2, 1)
            else:
                self.fill(icon, x + 4, y + 4, 5, 1)
                self.fill(icon, x + 4, y + 7, 5, 1)
        elif kind == "download":
            self.chrome_mark("download", x, y-1, 14, icon)
        else:
            self.label({"home": "⌂", "desktop": "▣", "star": "★",
                        "clock": "◷", "bin": "▤"}[kind], x, y - 3, 13, icon)
