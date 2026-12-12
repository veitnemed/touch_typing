"""Render the simulated file manager and its action menus."""

import base64

from gi.repository import Gdk, GLib
from lab_render import win_shell_glyph


class FileManagerSurface:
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
        ribbon = 21 if win10 else 0
        bar = y + ribbon
        search_top = bar + (30 if win10 else 34)
        list_top = search_top + (32 if search and not inline_search else 0)
        side = min(155, w * .29)
        status_h = 18
        status_y = y + h - status_h
        self.fill("#ffffff", x, y, w, h)
        self.fill("#fcfcfc" if win10 else "#f5f3f1", x, y, w, list_top - y)
        if win10:
            self.fill("#0067b8", x, y, 47, ribbon)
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
        for i, place in enumerate(manager.get("places", ())):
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
        start = list_top + 25
        kind_x = x + side + (w - side) * (.59 if search or recent else .72)
        self.label("Имя", x + side + 11, list_top + 5, 10, muted, width=kind_x - x - side - 21)
        self.label("Папка" if search or recent else "Тип", kind_x + 7, list_top + 5, 10, muted, width=x + w - kind_x - 13)
        self.fill(edge, kind_x, list_top + 3, 1, 17)
        self.fill(edge, x + side + 1, start - 3, w - side - 1, 1)
        row = 22 if win10 else 25
        visible = max(0, int((status_y - start) / row))
        first = max(0, selected - visible + 1)
        for i, entry in enumerate(entries[first:first + visible], first):
            ty = start + (i - first) * row
            is_folder = entry.get("kind") == "folder"
            name = entry.get("title", "")
            extension = name.rsplit(".", 1)[-1].lower() if "." in name.strip(".") else ""
            if i == selected:
                row_focused = bool(window.get("active")) and focus not in ("file-search","file-name")
                if win10 and row_focused:
                    self.fill("#7db4da",x+side+4,ty,w-side-8,row-1)
                    self.fill(selected_bg,x+side+5,ty+1,w-side-10,row-3)
                else:
                    self.fill("#e7e7e7" if win10 else selected_bg,x+side+4,ty,w-side-8,row-1,0 if win10 else 4)
            elif not win10 and (i - first) % 2:
                self.fill("#faf9f8", x + side + 1, ty, w - side - 1, row - 1)
            self.files_glyph("folder" if is_folder else "picture" if extension == "png" else "file",
                             x + side + 11, ty + (row - 12) / 2, win10)
            if i == selected and window.get("focus") == "file-name":
                self.fill("#ffffff", x + side + 28, ty+1, kind_x - x - side - 35, row-3, 2)
                self.field(window.get("input", ""), window, x + side + 31, ty + (row - 15) / 2,
                           kind_x - x - side - 39, 11, fg, mono=False, selection_color="#9bc8fa",
                           caret_color="#151515")
            else:
                self.label(name, x + side + 31, ty + (row - 15) / 2, 11, fg, width=kind_x - x - side - 39)
            kind = ("Папка с файлами" if win10 else "Папка") if is_folder else {
                "py": "Файл Python", "txt": "Текстовый документ", "md": "Документ Markdown",
                "csv": "Таблица CSV", "json": "Файл JSON", "png": "Изображение PNG",
            }.get(extension, ("Файл " + extension.upper()) if extension else "Файл")
            if search:
                relative = entry.get("path", "").removeprefix(folder.rstrip("/") + "/")
                kind = relative.rpartition("/")[0] or "Здесь"
            elif recent:
                kind = entry.get("detail") or kind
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
        if 0 <= selected < len(entries):
            status += "   |   Выбран: " + entries[selected].get("title", "")
        if focus == "file-name" or window.get("status", "").startswith(("Создана копия:", "К копированию:", "Перемещён:")):
            status = window.get("status") or status
        self.label(status, x + 10, status_y + 2, 10, muted, width=w - 20)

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
