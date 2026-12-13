"""Field mission pages rendered inside the browser workbench."""

from functools import partial
from urllib.parse import urlsplit


class FieldPagesSurface:
    def field_mail(self, window, x, top, width, bottom, page):
        """A mail draft, populated exclusively from the current mail model."""
        label = partial(self.label, family=self.chrome_font)
        mail = page.get("mail") or {}
        height = max(0, bottom - top)
        self.fill("#f6f8fc", x, top, width, height)
        self.fill("#f6f8fc", x, top, width, 54)
        self.fill("#d94c3e", x + 20, top + 18, 19, 16, 3)
        label("М", x + 23, top + 18, 12, "#ffffff", bold=True)
        label("Почта", x + 50, top + 16, 19, "#3c4043", width=100)
        sidebar = 190 if width >= 1000 else 0
        if sidebar:
            for i, caption in enumerate(("Входящие", "Помеченные", "Отправленные", "Черновики")):
                yy = top + 77 + i * 33
                if i == 3:
                    self.fill("#d3e3fd", x, yy - 3, sidebar - 8, 29, 0)
                label(caption, x + 27, yy + 3, 12, "#202124" if i == 3 else "#5f6368", bold=i == 3, width=sidebar - 38)
        left = x + sidebar + (16 if sidebar else 12)
        cw = max(1, width - (left - x) - 16)
        cy = top + 64
        ch = max(0, bottom - cy - 10)
        if ch < 105:
            return
        self.fill("#ffffff", left, cy, cw, ch, 10)
        self.fill("#f2f6fc", left, cy, cw, 38, 10)
        self.fill("#f2f6fc", left, cy + 25, cw, 13)
        label("Новое сообщение", left + 18, cy + 11, 13, "#202124", bold=True, width=max(1, cw - 150))
        if mail.get("sent"):
            label("Отправлено", left + cw - 105, cy + 11, 12, "#188038", width=90)
        pad = 18
        inner = max(1, cw - pad * 2)
        recipient = str(mail.get("to") or "")
        address = str(mail.get("address") or "")
        if address and address != recipient:
            recipient = (recipient + "  <" + address + ">") if recipient else address
        for i, (caption, value) in enumerate((("Кому", recipient), ("Тема", str(mail.get("subject") or "")))):
            yy = cy + 45 + i * 34
            label(caption, left + pad, yy + 7, 12, "#5f6368", width=55)
            label(value, left + pad + 58, yy + 7, 13, "#202124", width=max(1, inner - 58))
            self.fill("#e8eaed", left + pad, yy + 32, inner, 1)
        footer = cy + ch - 48
        content_y = cy + 119
        self.snapshot.push_clip(self.rect(left + pad, content_y, inner, max(0, footer - content_y - 4)))
        lines = mail.get("lines") or []
        attachments = mail.get("attachments") or []
        edit_line = mail.get("editLine", -1)
        edit_line = edit_line if isinstance(edit_line, int) else -1
        viewport = max(0, footer - content_y - 4)
        # Follow the edited line, then expose attachments once editing ends.
        target_bottom = ((edit_line + 1) * 22 if 0 <= edit_line < len(lines)
                         else len(lines) * 22 + (13 + len(attachments) * 38 if attachments else 0))
        scroll = max(0, target_bottom + 8 - viewport)
        yy = content_y + 4 - scroll
        for index, line in enumerate(lines):
            line = str(line)
            color = "#0b57d0" if line.startswith(("https://", "http://")) else "#202124"
            if index == edit_line and window.get("active"):
                start = max(0, min(len(line), int(mail.get("start", 0))))
                end = max(0, min(len(line), int(mail.get("end", start))))
                self.field(line, {"cursor": end, "anchor": start}, left + pad, yy, inner, 13, color,
                           focused=True, mono=False, family=self.chrome_font, selection_color="#a7c6fa", caret_color="#1f334c")
            else:
                label(line, left + pad, yy, 13, color, width=inner)
            yy += 22
        if attachments:
            yy += 13
            for attachment in attachments:
                name = str(attachment)
                self.fill("#f1f3f4", left + pad, yy, min(inner, 350), 32, 6)
                self.fill("#d2e3fc", left + pad + 8, yy + 6, 20, 20, 3)
                label("▤", left + pad + 12, yy + 7, 12, "#1a73e8")
                label(name, left + pad + 38, yy + 8, 12, "#3c4043", width=max(1, min(inner, 350) - 45))
                yy += 38
        self.snapshot.pop()
        self.fill("#edf0f3", left + pad, footer - 2, inner, 1)
        can_send = bool(mail.get("ready")) and not mail.get("sent")
        self.fill("#0b57d0" if can_send else "#e4e9ef", left + pad, footer + 5, 116, 34, 17)
        label("Отправить", left + pad + 18, footer + 13, 12, "#ffffff" if can_send else "#7b8490", bold=True)
        if can_send and window.get("active") and self.field_page_command:
            self._nb_hit((left + pad, footer + 5, 116, 34), "field-page:send", "Отправить", cell=0)
        if mail.get("pending") and not mail.get("sent"):
            bx = left + pad + 128
            self.fill("#e8f0fe", bx, footer + 5, 116, 34, 17)
            label("Добавить ↵", bx + 14, footer + 13, 12, "#0b57d0", bold=True)
            if window.get("active") and self.field_page_command:
                self._nb_hit((bx, footer + 5, 116, 34), "field-page:accept", "Добавить", cell=0)

    def field_review(self, window, x, top, width, bottom, page):
        """An order/review form whose choices and actions come from the scene."""
        label = partial(self.label, family=self.chrome_font)
        self.fill("#f5f7fa", x, top, width, max(0, bottom - top))
        self.fill("#ffffff", x, top, width, 52)
        title = str(page.get("title") or page.get("heading") or "Подборка")
        label(title, x + 24, top + 16, 16, "#243b53", bold=True, width=max(1, width - 48))
        left = x + max(16, (width - 1000) / 2)
        cw = max(1, width - 2 * (left - x))
        cy = top + 70
        ch = max(0, bottom - cy - 12)
        if ch < 90:
            return
        self.fill("#ffffff", left, cy, cw, ch, 8)
        pad = 24 if cw >= 480 else 14
        label(str(page.get("heading") or title), left + pad, cy + 20, 19, "#20354b", bold=True, width=max(1, cw - 2 * pad))
        self.fill("#e8edf2", left + pad, cy + 55, cw - 2 * pad, 1)
        rows = page.get("rows") or []
        cursor = page.get("cursor", -1)
        cursor = cursor if isinstance(cursor, int) else -1
        footer = cy + ch - 58
        columns = 2 if cw >= 620 else 1
        pitch = 78
        visible_lines = max(0, int((footer - cy - 69) / pitch))
        total_lines = (len(rows) + columns - 1) // columns
        cursor_line = cursor // columns if cursor >= 0 else 0
        first_line = max(0, min(max(0, total_lines - visible_lines), cursor_line - visible_lines + 1)) if visible_lines else 0
        first, visible = first_line * columns, visible_lines * columns
        col_width = (cw - 2 * pad - (16 if columns == 2 else 0)) / columns
        for i in range(first, min(len(rows), first + visible)):
            yy = cy + 66 + ((i - first) // columns) * pitch
            xx = left + pad + ((i - first) % columns) * (col_width + 16)
            values = rows[i] if isinstance(rows[i], list) else [rows[i]]
            label(str(values[0]) if values else "", xx + 2, yy, 12, "#62758a", width=max(1, col_width - 4))
            self.fill("#f5f7fa", xx, yy + 21, col_width, 42, 6)
            if i == cursor:
                self.fill("#e8f1fb", xx, yy + 21, col_width, 42, 6)
            label("  ·  ".join(str(v) for v in values[1:] if str(v) not in ("", "—")) or "—", xx + 12, yy + 33, 14, "#263b50", width=max(1, col_width - 24))
            if window.get("active") and self.field_page_command:
                self._nb_hit((xx, yy + 21, col_width, 42), "field-page:select", "Выбрать", cell=i)
        self.fill("#e8edf2", left + pad, footer, cw - 2 * pad, 1)
        bx = left + pad
        for available, action, caption in ((page.get("canAccept"), "accept", "Добавить"), (page.get("canSubmit"), "submit", "Оформить")):
            if available:
                self.fill("#2765a5", bx, footer + 10, 112, 36, 7)
                label(caption, bx + 16, footer + 20, 12, "#ffffff", bold=True, width=90)
                if window.get("active") and self.field_page_command:
                    self._nb_hit((bx, footer + 10, 112, 36), "field-page:" + action, caption, cell=0)
                bx += 122

    def field_site(self, window, x, top, width, bottom):
        """Render the real session data inside the existing Chrome workbench."""
        page = window.get("fieldPage") or {}
        label = partial(self.label, family=self.chrome_font)
        role = page.get("role") or ("detail" if page.get("detail") else "mail" if page.get("kind") == "workday" else "list")
        if page.get("detail"):
            role = "detail"
        if role == "mail":
            self.field_mail(window, x, top, width, bottom, page)
            return
        if role == "review":
            self.field_review(window, x, top, width, bottom, page)
            return
        domain = urlsplit(window.get("url", "")).hostname or "Рабочая страница"
        colors = ("#3f6f9c", "#8a657d", "#568675", "#947048", "#626e9d", "#9a695c")
        accent = colors[sum(ord(char) for char in domain) % len(colors)]
        self.fill("#f4f6f9", x, top, width, max(0, bottom - top))
        self.fill("#ffffff", x, top, width, 42)
        self.fill(accent, x + 20, top + 10, 22, 22, 5)
        label(domain[:1].upper(), x + 26, top + 12, 12, "#ffffff", bold=True, width=15)
        label(domain, x + 51, top + 13, 12, "#33465d", bold=True, width=max(40, width - 220))
        heading = str(page.get("heading") or "")
        tabs = window.get("tabs") or []
        active_tab = window.get("activeTab", 0)
        active_title = tabs[active_tab].get("title", "") if isinstance(active_tab, int) and 0 <= active_tab < len(tabs) else ""
        title = str(page.get("title") or active_title)
        rows = page.get("rows") or []
        cols = page.get("columns") or []
        page_x = x + max(20, (width - 1040) / 2)
        page_w = width - 2 * (page_x - x)
        page_y = top + 57
        if page_y >= bottom - 30:
            return
        cap = max(0, bottom - page_y - 10)
        if role == "mail":
            desired = 185 + len(rows) * 38
        elif role == "detail":
            desired = 178
        else:
            desired = 112 + len(rows) * 40
        page_h = min(cap, max(175, desired))
        self.fill("#ffffff", page_x, page_y, page_w, page_h, 6)
        left = page_x + 26
        usable = max(1, page_w - 52)
        fg, muted = "#263b50", "#718397"
        cursor = page.get("cursor", -1)
        anchor = page.get("anchor", -1)
        cursor = cursor if isinstance(cursor, int) else -1
        anchor = anchor if isinstance(anchor, int) else -1

        def selected(i):
            return cursor >= 0 and (min(cursor, anchor) <= i <= max(cursor, anchor) if anchor >= 0 else i == cursor)

        def hits(i, y, height):
            if window.get("active") and self.field_page_command:
                self._nb_hit((left, y, usable, height), "field-page:select", "Выбрать запись", cell=i)
                self._nb_hit((left, y, usable, height), "field-page:open", "Открыть запись", cell=i, clicks=2)

        def scroll_start(y, pitch):
            visible = max(0, int((page_y + page_h - y - 10) / pitch))
            first = max(0, cursor - visible + 1) if cursor >= 0 and visible else 0
            return first, visible

        if role == "mail":
            label("Новое сообщение", left, page_y + 15, 17, fg, bold=True, width=usable - 125)
            status = "Отправлено" if page.get("submitted") else "Черновик"
            label(status, left + max(0, usable - 112), page_y + 19, 11, accent, width=112)
            self.fill("#e8edf2", left, page_y + 45, usable, 1)
            label("Кому", left, page_y + 56, 12, muted, width=68)
            label(title, left + 76, page_y + 55, 13, fg, width=usable - 80)
            self.fill("#edf0f3", left, page_y + 79, usable, 1)
            label("Тема", left, page_y + 90, 12, muted, width=68)
            label(heading, left + 76, page_y + 89, 14, fg, bold=True, width=usable - 80)
            self.fill("#e8edf2", left, page_y + 115, usable, 1)
            label("Вложения и материалы", left, page_y + 128, 12, muted, bold=True, width=usable)
            row_y, pitch = page_y + 153, 38
        elif role == "detail" and rows:
            label("‹  Назад", left, page_y + 12, 12, accent, width=80)
            if window.get("active") and self.field_page_command:
                self._nb_hit((left - 4, page_y + 5, 85, 29), "field-page:back", "Назад", cell=0)
            label(heading, left, page_y + 41, 18, fg, bold=True, width=usable)
            self.fill("#e8edf2", left, page_y + 72, usable, 1)
            values = rows[0] if isinstance(rows[0], list) else [rows[0]]
            parts = {part.strip().casefold() for part in heading.split("·")}
            fields = [(cols[i] if i < len(cols) else "Данные", str(value))
                      for i, value in enumerate(values) if str(value).strip().casefold() not in parts]
            col_width = usable / max(1, len(fields))
            for i, (caption, value) in enumerate(fields):
                label(caption, left + i*col_width, page_y + 89, 12, muted, width=col_width - 12)
                label(value, left + i*col_width, page_y + 111, 15, fg, bold=True, width=col_width - 12)
            return
        else:
            label(heading, left, page_y + 16, 18, fg, bold=True, width=usable)
            if role == "review":
                subtitle = "Подборка"
            else:
                n = len(rows)
                noun = "запись" if n % 10 == 1 and n % 100 != 11 else (
                    "записи" if 2 <= n % 10 <= 4 and not 12 <= n % 100 <= 14 else "записей")
                subtitle = f"{n} {noun}"
            label(subtitle, left, page_y + 47, 11, muted)
            self.fill("#e8edf2", left, page_y + 69, usable, 1)
            row_y, pitch = page_y + 80, 40

        ordered = list(range(len(cols)))
        if role == "list" and len(ordered) >= 3 and str(cols[0]).casefold() in ("код", "номер", "id"):
            ordered = [1, 2, 0] + ordered[3:]
        if role == "list" and ordered:
            col_width = usable / len(ordered)
            for col, index in enumerate(ordered):
                label(str(cols[index]), left + col*col_width + 9, row_y - 2, 10, muted,
                      width=max(1, col_width - 18))
            row_y += 20
        first, visible = scroll_start(row_y, pitch)
        for i in range(first, min(len(rows), first + visible)):
            y = row_y + (i-first)*pitch
            values = rows[i] if isinstance(rows[i], list) else [rows[i]]
            if selected(i):
                self.fill("#e8f1fb", left, y, usable, pitch - 2, 4)
                self.fill(accent, left, y, 3, pitch - 2)
            elif i < len(rows) - 1:
                self.fill("#edf0f3", left, y + pitch - 2, usable, 1)
            if role in ("mail", "review"):
                # The engine owns every label, value and status in this list.
                parts = (values + ["", "", ""])[:3]
                name_w = usable * .30
                value_w = usable * .45
                label(str(parts[0]), left + 9, y + 10, 13, fg, width=max(1, name_w - 18))
                label(str(parts[1]), left + name_w, y + 10, 13, fg, bold=str(parts[1]) not in ("", "—"), width=max(1, value_w - 12))
                label(str(parts[2]), left + name_w + value_w, y + 11, 11, muted, width=max(1, usable - name_w - value_w - 9))
            else:
                order = ordered if ordered else list(range(len(values)))
                col_width = usable / max(1, len(order))
                for col, index in enumerate(order):
                    value = str(values[index]) if index < len(values) else ""
                    secondary = len(order) > 1 and col == len(order) - 1 and order[0] != 0
                    label(value, left + col*col_width + 9, y + 10, 12 if secondary else 14,
                          muted if secondary else fg, bold=col == 0, width=max(1, col_width - 18))
            hits(i, y, pitch - 2)
