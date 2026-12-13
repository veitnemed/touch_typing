"""Field mission pages rendered inside the browser workbench."""

from functools import lru_cache, partial
from pathlib import Path
from urllib.parse import urlsplit

from gi.repository import Gdk, Graphene, Pango
from lab_render import ink


@lru_cache(maxsize=4)
def web_photo(name):
    if name not in ("cinema", "lake", "night"):
        return None
    root = Path(__file__).resolve().parent
    for folder in (root / "web", root / "assets" / "web", root.parent / "assets" / "web"):
        path = folder / (name + ".jpg")
        if path.is_file():
            try:
                return Gdk.Texture.new_from_filename(str(path))
            except Exception:
                return None
    return None


class FieldPagesSurface:
    def field_mail(self, window, x, top, width, bottom, page):
        """A mail draft, populated exclusively from the current mail model."""
        label = partial(self.label, family=self.chrome_font)
        mail = page.get("mail") or {}
        height = max(0, bottom - top)
        self.fill("#f6f8fc", x, top, width, height)
        # One compose header, with the width of a readable message. The
        # old second mail header and inert sidebar consumed the editor area.
        cw = min(1040, max(1, width - 24))
        left = x + (width - cw) / 2
        cy = top + 12
        ch = max(0, bottom - cy - 10)
        if ch < 105:
            return
        self.fill("#ffffff", left, cy, cw, ch, 10)
        self.fill("#f2f6fc", left, cy, cw, 32, 10)
        self.fill("#f2f6fc", left, cy + 22, cw, 10)
        label("Новое сообщение", left + 18, cy + 8, 13, "#202124", bold=True, width=max(1, cw - 150))
        if mail.get("sent"):
            label("Отправлено", left + cw - 105, cy + 8, 12, "#188038", width=90)
        pad = 18
        inner = max(1, cw - pad * 2)
        recipient = str(mail.get("to") or "")
        address = str(mail.get("address") or "")
        role = str(mail.get("role") or "")
        if role:
            recipient += (" · " if recipient else "") + role
        if address and address != recipient:
            recipient = (recipient + "  <" + address + ">") if recipient else address
        for i, (caption, value) in enumerate((("Кому", recipient), ("Тема", str(mail.get("subject") or "")))):
            yy = cy + 37 + i * 30
            label(caption, left + pad, yy + 7, 12, "#5f6368", width=55)
            label(value, left + pad + 58, yy + 7, 13, "#202124", width=max(1, inner - 58))
            self.fill("#e8eaed", left + pad, yy + 28, inner, 1)
        footer = cy + ch - 48
        content_y = cy + 103
        self.snapshot.push_clip(self.rect(left + pad, content_y, inner, max(0, footer - content_y - 4)))
        lines = mail.get("lines") or []
        attachments = mail.get("attachments") or []
        edit_line = mail.get("editLine", -1)
        edit_line = edit_line if isinstance(edit_line, int) else -1
        viewport = max(0, footer - content_y - 4)
        context = str(mail.get("context") or "").strip()
        intro = None
        intro_height = 0
        if context:
            intro = self.text_layout(context, 13, family=self.chrome_font)
            intro.set_width(max(1, int(inner * Pango.SCALE)))
            intro.set_wrap(Pango.WrapMode.WORD_CHAR)
            intro_height = intro.get_size()[1] / Pango.SCALE + 14
        file_columns = 2 if inner >= 600 else 1
        file_rows = (len(attachments) + file_columns - 1) // file_columns
        # Follow the edited line without changing its position as the caret or
        # selection changes; otherwise keep the latest attachment in view.
        target_bottom = intro_height + ((edit_line + 1) * 22 if 0 <= edit_line < len(lines)
                         else len(lines) * 22 + (9 + file_rows * 38 if attachments else 0))
        full_height = intro_height + len(lines) * 22 + (9 + file_rows * 38 if attachments else 0)
        maximum = max(0, full_height + 8 - viewport)
        key = (str(window.get("id") or ""), str(mail.get("address") or ""), str(mail.get("subject") or ""))
        stamp = (context, tuple(map(str, lines)), tuple(map(str, attachments)),
                 mail.get("pendingLine"), mail.get("pendingFile"), edit_line, inner, viewport)
        cache = getattr(self, "_mail_scroll", None)
        if cache is None:
            self._mail_scroll = cache = {}
        if key not in cache and len(cache) >= 64:
            cache.pop(next(iter(cache)))
        previous, scroll = cache.get(key, (None, 0))
        if previous != stamp:
            scroll = max(0, target_bottom + 8 - viewport)
        scroll = min(maximum, max(0, scroll))
        cache[key] = (stamp, scroll)
        if window.get("active"):
            self._mail_view = (key, maximum, viewport, edit_line)
            self._mail_geometry = {"scroll": scroll, "maxScroll": maximum, "viewport": viewport,
                                   "editLine": edit_line, "contentY": content_y}
        yy = content_y + 4 - scroll
        if intro is not None:
            self.snapshot.save()
            self.snapshot.translate(Graphene.Point().init(left + pad, yy))
            self.snapshot.append_layout(intro, ink(self.foreground("#202124")))
            self.snapshot.restore()
            yy += intro_height
        pending_line = mail.get("pendingLine", -1)
        pending_line = pending_line if isinstance(pending_line, int) else -1
        pending_file = mail.get("pendingFile", -1)
        pending_file = pending_file if isinstance(pending_file, int) else -1
        for index, line in enumerate(lines):
            line = str(line)
            if pending_line >= 0 and index >= pending_line:
                self.fill("#fff5dc", left + pad - 4, yy - 1, inner + 8, 21, 3)
                self.fill("#d9a441", left + pad - 4, yy + 2, 2, 15, 1)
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
            yy += 9
            file_width = min(350, (inner - (file_columns - 1) * 8) / file_columns)
            for index, attachment in enumerate(attachments):
                name = str(attachment)
                pending = pending_file >= 0 and index >= pending_file
                ax = left + pad + (index % file_columns) * (file_width + 8)
                ay = yy + (index // file_columns) * 38
                self.fill("#fff5dc" if pending else "#f1f3f4", ax, ay, file_width, 32, 6)
                if pending:
                    self.fill("#d9a441", ax, ay + 4, 2, 24, 1)
                self.fill("#d2e3fc", ax + 8, ay + 6, 20, 20, 3)
                label("▤", ax + 12, ay + 7, 12, "#1a73e8")
                label(name, ax + 38, ay + 8, 12, "#3c4043", width=max(1, file_width - 45))
        self.snapshot.pop()
        if maximum and viewport > 12:
            track = viewport - 8
            thumb = max(18, track * viewport / max(viewport, full_height + 8))
            thumb_y = content_y + 4 + (track - thumb) * scroll / maximum
            self.fill("#c8d0d9", left + cw - 7, thumb_y, 3, thumb, 2)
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

    def mail_viewport_key(self, key):
        if key not in ("PageUp", "PageDown"):
            return False
        view = getattr(self, "_mail_view", None)
        active = next((w for w in self.scene.get("windows", ()) if w.get("active")), {})
        mail = ((active.get("fieldPage") or {}).get("mail") or {})
        if not view or not mail:
            return False
        identity, maximum, viewport, edit_line = view
        current = (str(active.get("id") or ""), str(mail.get("address") or ""), str(mail.get("subject") or ""))
        if current != identity or not maximum or edit_line >= 0:
            return False
        stamp, scroll = self._mail_scroll[identity]
        distance = max(22, viewport * .8)
        self._mail_scroll[identity] = (stamp, min(maximum, max(0, scroll + (distance if key == "PageDown" else -distance))))
        self.queue_draw()
        return True

    def field_dossier(self, window, x, top, width, bottom, page):
        """A destination document: content, progress and actions belong to the scene."""
        doc = page["dossier"]
        kind = str(doc.get("kind") or "guide")
        # These are websites, not app panels: each family has its own paper,
        # ink and typographic character while sharing the same interaction rules.
        palettes = {
            "cinema": ("#fbf6ee", "#342924", "#75645a", "#a84f3a", "#e6d9cd", "#f6e5d7"),
            "trip": ("#f0f7f6", "#203b40", "#61777a", "#26777c", "#cfe0dd", "#d8efea"),
            "purchase": ("#faf7f0", "#37332d", "#746e61", "#9a6541", "#e6ddcf", "#f5e8d7"),
            "offers": ("#f4f7fa", "#293c4c", "#667a88", "#476e86", "#d8e2e8", "#e2eff5"),
            "expenses": ("#f5f8f2", "#303d34", "#68776b", "#4a7964", "#d9e3d8", "#e4f0e2"),
            "guide": ("#faf8f2", "#303935", "#69756c", "#477c6a", "#dde6dd", "#e5f1e7"),
            "reminder": ("#fcf7f2", "#49352f", "#806c61", "#a85e47", "#ebdcd3", "#f6e4da"),
            "event": ("#f8f6fb", "#383348", "#766e80", "#795f93", "#e2dce8", "#eee5f4"),
            "agenda": ("#faf8f1", "#3b392f", "#777362", "#90743c", "#e8e2d0", "#f4ecd5"),
            "handoff": ("#f3f8f6", "#2c3d38", "#697b73", "#51816d", "#d6e5dc", "#e2f0e6"),
            "night": ("#f8f3ec", "#272c3d", "#6e6970", "#a8553e", "#e1d8ce", "#f3e2d8"),
        }
        paper, fg, muted, accent, rule, highlight = palettes.get(kind, palettes["guide"])
        height = max(0, bottom - top)
        self.fill(paper, x, top, width, height)
        if width < 100 or height < 90:
            return
        label = partial(self.label, family=self.chrome_font)
        left = x + max(20, (width - 1040) / 2)
        content = max(1, width - 2 * (left - x))
        # A receipt is deliberately narrower than an editorial spread; the
        # surrounding quiet space makes short financial rows easier to scan.
        if kind in ("purchase", "expenses") and content > 760:
            left += (content - 760) / 2
            content = 760
        right = left + content
        brand = str(doc.get("brand") or "")
        issue = str(doc.get("issue") or "")
        mast = 38
        if kind == "night":
            self.fill("#292f43", x, top, width, mast)
            label(brand, left, top + 11, 13, "#fff8ef", bold=True, width=content * .65)
            label(issue, right - min(220, content * .3), top + 12, 12, "#e4d7cf", width=min(220, content * .3))
        else:
            label(brand, left, top + 11, 13, accent, bold=True, width=content * .65)
            label(issue, right - min(220, content * .3), top + 12, 12, muted, width=min(220, content * .3))
            self.fill(rule, left, top + mast - 1, content, 1)

        items = [item for item in (doc.get("items") or []) if isinstance(item, dict)]
        action = str(doc.get("action") or "") if not doc.get("done") else ""
        action_h = 40 if action else 0
        hero_y = top + mast + 10
        # When space is tight, the photo yields to the real document fields.
        image = str(doc.get("image") or "")
        texture = web_photo(image) if content >= 700 and height >= 350 else None
        photo_w = min(300, content * .33) if texture else 0
        split = kind in ("agenda", "handoff", "guide", "offers", "reminder") and len(items) <= 3 and content >= 760 and not texture
        intro_w = content * .32 if split else content - (photo_w + 24 if texture else 0)
        title = str(doc.get("title") or "")
        title_font = "DejaVu Serif" if kind in ("cinema", "guide", "night") else self.chrome_font
        title_layout = self.text_layout(title, 23, bold=True, family=title_font)
        title_layout.set_width(max(1, int(intro_w * Pango.SCALE)))
        title_layout.set_wrap(Pango.WrapMode.WORD_CHAR)
        title_height = title_layout.get_pixel_size()[1]
        point = Graphene.Point(); point.init(left, hero_y)
        self.snapshot.save(); self.snapshot.translate(point)
        self.snapshot.append_layout(title_layout, ink(self.foreground(fg))); self.snapshot.restore()
        note = str(doc.get("note") or "")
        note_y = hero_y + title_height + 5
        note_height = 0
        if note:
            layout = self.text_layout(note, 14, family=self.chrome_font)
            layout.set_width(max(1, int(intro_w * Pango.SCALE)))
            layout.set_wrap(Pango.WrapMode.WORD_CHAR)
            note_height = layout.get_pixel_size()[1]
            point = Graphene.Point(); point.init(left, note_y)
            self.snapshot.save(); self.snapshot.translate(point)
            self.snapshot.append_layout(layout, ink(self.foreground(muted))); self.snapshot.restore()
        natural_hero = title_height + (note_height + 5 if note else 0)
        if texture:
            photo_h = min(100, photo_w * texture.get_height() / max(1, texture.get_width()))
            px, py = right - photo_w, hero_y
            self.snapshot.push_clip(self.rect(px, py, photo_w, photo_h))
            ratio = max(photo_w / texture.get_width(), photo_h / texture.get_height())
            tw, th = texture.get_width() * ratio, texture.get_height() * ratio
            self.snapshot.append_texture(texture, self.rect(px + (photo_w-tw)/2, py + (photo_h-th)/2, tw, th))
            self.snapshot.pop()
            natural_hero = max(natural_hero, photo_h)
        if split:
            # Reader's introduction and working entries form two distinct
            # columns, like a small editorial service rather than a dashboard.
            shift = intro_w + 32
            left += shift
            content -= shift
            row_y = hero_y + 2
        else:
            row_y = hero_y + natural_hero + 12
        remaining = max(0, bottom - row_y - action_h - 8)
        pitch = min(52, remaining / max(1, len(items))) if items else 0
        label_width = min(174, max(110, content * .21))
        for item in items:
            state = str(item.get("state") or "empty")
            focused = bool(item.get("focused") and window.get("active"))
            # Keep keyboard focus distinct from an inserted, unaccepted value.
            if state == "pending":
                self.fill(highlight, left, row_y + 1, content, max(1, pitch - 3), 4)
            if state in ("ready", "pending"):
                self.fill(accent, left, row_y + 5, 3, max(1, pitch - 11), 1)
            if focused:
                self.fill(accent, left + label_width, row_y + pitch - 3, min(240, content - label_width - 10), 2, 1)
            name = str(item.get("label") or "")
            primary = str(item.get("primary") or "")
            detail = str(item.get("detail") or "")
            text_x = left + label_width
            text_w = max(1, content - label_width - 10)
            def wrapped(value, xx, yy, ww, size, color, bold=False):
                layout = self.text_layout(value, size, bold=bold, family=self.chrome_font)
                layout.set_width(max(1, int(ww * Pango.SCALE)))
                layout.set_wrap(Pango.WrapMode.WORD_CHAR)
                self.snapshot.push_clip(self.rect(xx, row_y + 1, ww, max(1, pitch - 5)))
                point = Graphene.Point(); point.init(xx, yy)
                self.snapshot.save(); self.snapshot.translate(point)
                self.snapshot.append_layout(layout, ink(self.foreground(color))); self.snapshot.restore()
                self.snapshot.pop()
            wrapped(name, left + 10, row_y + 7, label_width - 20, 13, muted, True)
            if primary:
                wrapped(primary, text_x, row_y + (4 if detail else 9), text_w, 15, fg, state == "pending")
            if detail and pitch >= 31:
                measure = self.text_layout(primary, 15, bold=state == "pending", family=self.chrome_font)
                measure.set_width(max(1, int(text_w * Pango.SCALE)))
                measure.set_wrap(Pango.WrapMode.WORD_CHAR)
                if measure.get_pixel_size()[1] <= 20:
                    label(detail, text_x, row_y + 23, 13, muted, width=text_w)
            self.fill(rule, left + 10, row_y + pitch - 1, content - 20, 1)
            row_y += pitch
        if action:
            by = min(bottom - 35, row_y + 6)
            bw = min(content, max(104, self.text_width(action, 13) + 32))
            self.fill(accent, left, by, bw, 30, 5)
            label(action, left + 16, by + 7, 13, "#ffffff", bold=True, width=bw - 30)
            if window.get("active") and self.field_page_command:
                mode = "accept" if any(item.get("state") == "pending" for item in items) else "submit"
                self._nb_hit((left, by, bw, 30), "field-page:" + mode, action, cell=0)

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

    def field_web(self, window, x, top, width, bottom, page):
        """Curated, offline documents; all content and actions come from the engine."""
        web = page["web"]
        family = web.get("family") if web.get("family") in ("cinema", "travel", "ledger", "guide", "journal") else "guide"
        palettes = {
            "cinema": ("#fbf7f1", "#fffdf9", "#322b28", "#665b53", "#914c3a", "#e9ddd2"),
            "travel": ("#f1f7f7", "#ffffff", "#20343b", "#53686e", "#226c75", "#cfe1e1"),
            "ledger": ("#f3f6fa", "#ffffff", "#22334a", "#52677e", "#315d8a", "#d8e2ed"),
            "guide": ("#faf8f3", "#fffefa", "#293438", "#596b6d", "#347267", "#e0e5df"),
            "journal": ("#f2f6f7", "#ffffff", "#203746", "#536c79", "#376d87", "#d5e2e7"),
        }
        bg, paper, fg, muted, accent, divider = palettes[family]
        height = max(0, bottom-top)
        if width < 100 or height < 60:
            return
        self.fill(bg, x, top, width, height)
        webfind = window.get("focus") == "find"
        selection = bool(web.get("selection")) and not webfind
        match = web.get("match") if (webfind or selection) and isinstance(web.get("match"), dict) else None
        cursor = page.get("cursor", -1)
        cursor = cursor if isinstance(cursor, int) else -1
        anchor = page.get("anchor", -1)
        anchor = anchor if isinstance(anchor, int) else -1
        detail = bool(page.get("detail"))
        items = web.get("items") or []
        links = web.get("links") or []
        body_focus = bool(window.get("active") and window.get("focus") == "body")
        side = max(20, (width-1040)/2)
        left, content_w = x+side, max(1, width-side*2)
        content_w = min(1040, content_w)
        # Browser find floats above a real page; reserve its narrow strip so
        # the current match never ends up underneath the find control.
        start = top + (46 if webfind else 0)
        view_h = max(1, bottom-start)
        doc_y = 0
        texts, shapes, hits, targets, photos = [], [], [], {}, []

        def utf8_offset(text, count):
            prefix = text.encode("utf-16-le")[:max(0,int(count))*2].decode("utf-16-le", "ignore")
            return len(prefix.encode("utf-8"))

        def layout_for(node, value, w, size=15, color=fg, bold=False, family_name=None, underline=False):
            value = str(value or "")
            layout = self.text_layout(value, size, bold=bold, family=family_name or self.chrome_font)
            layout.set_width(max(1, int(w*Pango.SCALE)))
            layout.set_wrap(Pango.WrapMode.WORD_CHAR)
            attrs = Pango.AttrList()
            if underline and value:
                attr = Pango.attr_underline_new(Pango.Underline.SINGLE)
                attr.start_index, attr.end_index = 0, len(value.encode("utf-8"))
                attrs.insert(attr)
            if match and match.get("node") == node and value:
                start_index = utf8_offset(value, match.get("start", 0))
                end_index = utf8_offset(value, int(match.get("start", 0))+int(match.get("length", 0)))
                if end_index > start_index:
                    mark = (Pango.attr_background_new(45232, 54227, 61937) if selection
                            else Pango.attr_background_new(65535, 56000, 30000))
                    mark.start_index, mark.end_index = start_index, end_index
                    attrs.insert(mark)
                    mark_fg = (Pango.attr_foreground_new(6500, 13000, 19000) if selection
                               else Pango.attr_foreground_new(12500, 10500, 6500))
                    mark_fg.start_index, mark_fg.end_index = start_index, end_index
                    attrs.insert(mark_fg)
            layout.set_attributes(attrs)
            return layout, max(1,layout.get_pixel_size()[1]), color

        def match_extent(layout, value, size):
            value = str(value or "")
            start = max(0,int(match.get("start",0)))
            length = max(0,int(match.get("length",0)))
            a = layout.index_to_pos(utf8_offset(value,start))
            b = layout.index_to_pos(utf8_offset(value,start+length))
            first = min(a.y,b.y)/Pango.SCALE
            last = max(a.y+max(a.height,size*Pango.SCALE),b.y+max(b.height,size*Pango.SCALE))/Pango.SCALE
            return first,max(size*1.5,last-first)

        def text(node, value, px, py, w, size=15, color=fg, bold=False, family_name=None, underline=False):
            layout, th, color = layout_for(node,value,w,size,color,bold,family_name,underline)
            texts.append((layout,px,py,color))
            if match and match.get("node") == node:
                offset,extent = match_extent(layout,value,size)
                targets[node] = (py+offset,extent)
            return th

        # A restrained masthead distinguishes the site, without false navigation.
        brand = str(web.get("brand") or "")
        shapes.append(("fill", x, doc_y, width, 54, paper, 0))
        shapes.append(("fill", x, doc_y+53, width, 1, divider, 0))
        if family == "cinema":
            shapes.append(("fill",left,doc_y+17,10,20,accent,0))
        elif family == "travel":
            shapes.append(("fill",left,doc_y+20,18,4,accent,2))
            shapes.append(("fill",left+4,doc_y+27,14,4,accent,2))
        else:
            shapes.append(("fill",left,doc_y+20,12,12,accent,2))
        text("brand",brand,left+28,doc_y+16,max(1,content_w-28),16,fg,True)
        doc_y += 54

        title = str(web.get("title") or "")
        intro = str(web.get("intro") or "")
        cover = web_photo(str(web.get("cover") or ""))
        # On compact windows, document content takes precedence over photography.
        show_photo = bool(cover and width >= 700 and view_h >= 315)
        photo_w = min(320, content_w*.34) if show_photo else 0
        photo_h = min(145, max(84, view_h*.29)) if show_photo else 0
        text_w = max(1,content_w-(photo_w+28 if show_photo else 0))
        hero_y = doc_y+(20 if detail else 26)
        serif = "DejaVu Serif" if family in ("cinema", "guide") else self.chrome_font
        duplicate_title = bool(detail and items and title and
                               str(items[0].get("name") or "").casefold() == title.casefold())
        if duplicate_title:
            title = ""
        title_h = text("title",title,left,hero_y,text_w,13 if detail else 24,
                       muted if detail else fg,not detail,serif if not detail else None) if title else 0
        intro_h = 0
        if intro:
            intro_h = text("intro",intro,left,hero_y+title_h+(9 if title_h else 0),text_w,14,muted)
        if show_photo:
            photos.append((cover,left+content_w-photo_w,hero_y,photo_w,photo_h))
        doc_y = hero_y + max(title_h+((9 if title_h else 0)+intro_h if intro_h else 0),photo_h)
        if detail:
            doc_y += 14 if title_h or intro_h else 0
        else:
            doc_y += 26
            shapes.append(("fill",left,doc_y-1,content_w,1,divider,0))
            doc_y += 14

        if not detail:
            # Families use different information hierarchies rather than
            # repainting one generic three-column table in different colours.
            if family == "ledger":
                columns = page.get("columns") or []
                if len(columns) >= 3:
                    header_y = doc_y
                    code_w = min(95,max(68,content_w*.14))
                    value_w = max(120,content_w*.25)
                    text("c1",str(columns[1]),left+14,header_y,max(1,content_w-value_w-code_w-30),12,muted,True)
                    text("c2",str(columns[2]),left+content_w-value_w-code_w,header_y,value_w-12,12,muted,True)
                    text("c0",str(columns[0]),left+content_w-code_w,header_y,code_w-12,12,muted,True)
                    doc_y += 27
            grid = 2 if family == "cinema" and content_w >= 720 else 1
            gap = 16 if grid == 2 else 0
            cell_w = (content_w-gap*(grid-1))/grid
            for group_start in range(0,len(items),grid):
                batch = []
                for local,item in enumerate(items[group_start:group_start+grid]):
                    position = group_start+local
                    try: index = int(item.get("index",position))
                    except (TypeError,ValueError): index = position
                    values = {k:str(item.get(k) or "") for k in ("name","value","note","code")}
                    key = f"i{index}."
                    cell_x = left+local*(cell_w+gap)
                    layout_specs = []
                    def prep(part,dx,dy,w,size,color,bold=False,underline=False):
                        layout,th,_ = layout_for(key+part,values[part],max(1,w),size,color,bold,underline=underline)
                        layout_specs.append((part,layout,dx,dy,th,color))
                        return th
                    if family == "cinema":
                        value_w = min(105,max(75,cell_w*.25))
                        name_x,name_w = 16,cell_w-value_w-40
                        nh = prep("name",name_x,13,name_w,16,fg,True,True)
                        vh = prep("value",cell_w-value_w-14,13,value_w,15,accent,True) if values["value"] else 0
                        ny = 18+max(nh,vh)
                        note_h = prep("note",name_x,ny,name_w,13,muted) if values["note"] else 0
                        ch = prep("code",cell_w-value_w-14,ny,value_w,12,muted) if values["code"] else 0
                        needed = max(88,ny+max(note_h,ch)+15)
                    elif family == "travel":
                        lane = min(115,max(88,cell_w*.18))
                        name_x,name_w = lane+16,cell_w-lane-115
                        vh = prep("value",14,12,lane-24,15,accent,True) if values["value"] else 0
                        nh = prep("name",name_x,11,name_w,15,fg,True,True)
                        second_y = 16+max(nh,vh)
                        note_h = prep("note",name_x,second_y,name_w,13,muted) if values["note"] else 0
                        code_h = prep("code",cell_w-90,second_y,76,12,muted) if values["code"] else 0
                        needed = max(66,second_y+max(note_h,code_h)+12)
                    elif family == "journal":
                        value_w = min(155,max(100,cell_w*.23))
                        name_x,name_w = 22,cell_w-value_w-45
                        nh = prep("name",name_x,11,name_w,15,fg,True,True)
                        vh = prep("value",cell_w-value_w-14,11,value_w,15,accent,True) if values["value"] else 0
                        second_y = 16+max(nh,vh)
                        note_h = prep("note",name_x,second_y,name_w,13,muted) if values["note"] else 0
                        code_h = prep("code",cell_w-value_w-14,second_y,value_w,12,muted) if values["code"] else 0
                        needed = max(66,second_y+max(note_h,code_h)+12)
                    elif family == "ledger":
                        code_w = min(95,max(68,cell_w*.14))
                        value_w = max(120,cell_w*.25)
                        name_x,name_w = 14,cell_w-value_w-code_w-30
                        nh = prep("name",name_x,12,name_w,15,fg,True,True)
                        vh = prep("value",cell_w-value_w-code_w,12,value_w-12,15,fg,True) if values["value"] else 0
                        ch = prep("code",cell_w-code_w,13,code_w-12,12,muted) if values["code"] else 0
                        second_y = 17+max(nh,vh,ch)
                        note_h = prep("note",name_x,second_y,name_w,13,muted) if values["note"] else 0
                        needed = max(62,second_y+note_h+12)
                    else:  # reference / guide: a reading list rather than a table
                        name_x,name_w = 16,cell_w-32
                        nh = prep("name",name_x,12,name_w,16,accent,True,True)
                        vy = 17+nh
                        vh = prep("value",name_x,vy,name_w,14,fg) if values["value"] else 0
                        ny = vy+(vh+4 if vh else 0)
                        note_h = prep("note",name_x,ny,name_w,14,muted) if values["note"] else 0
                        code_y = ny+(note_h+3 if note_h else 0)
                        ch = prep("code",name_x,code_y,name_w,12,muted) if values["code"] else 0
                        needed = max(70,code_y+ch+12)
                    batch.append((index,cell_x,values,layout_specs,name_x,name_w,needed))
                row_h = max((part[-1] for part in batch),default=0)
                for index,cell_x,values,layout_specs,name_x,name_w,_ in batch:
                    row_y = doc_y
                    selected = cursor >= 0 and min(cursor,anchor if anchor>=0 else cursor) <= index <= max(cursor,anchor if anchor>=0 else cursor)
                    shapes.append(("fill",cell_x,row_y,cell_w,row_h-1,paper,0))
                    if selected: shapes.append(("fill",cell_x,row_y,cell_w,row_h-1,"#eaf2fa",0))
                    if family == "journal": shapes.append(("fill",cell_x+8,row_y+12,3,row_h-24,accent,1))
                    if body_focus and cursor == index:
                        shapes.extend([("fill",cell_x,row_y,cell_w,2,"#2469a5",0),
                                       ("fill",cell_x,row_y+row_h-3,cell_w,2,"#2469a5",0),
                                       ("fill",cell_x,row_y,2,row_h-1,"#2469a5",0),
                                       ("fill",cell_x+cell_w-2,row_y,2,row_h-1,"#2469a5",0)])
                    name_box = None
                    for part,layout,dx,dy,th,color in layout_specs:
                        texts.append((layout,cell_x+dx,row_y+dy,color))
                        if part == "name": name_box = (cell_x+dx,row_y+dy,name_w,th)
                        node = f"i{index}.{part}"
                        if match and match.get("node") == node:
                            offset,extent = match_extent(layout,values[part],15)
                            targets[node] = (row_y+dy+offset,extent)
                    targets[f"item:{index}"] = (row_y,row_h)
                    hits.append((cell_x,row_y,cell_w,row_h-1,"select",index))
                    if name_box:
                        nx,ny,nw,nh = name_box
                        hits.append((nx,ny-3,nw,max(28,nh+6),"open",index))
                    if grid == 1: shapes.append(("fill",cell_x,row_y+row_h-1,cell_w,1,divider,0))
                doc_y += row_h+(gap if grid>1 else 0)
        else:
            item = items[0] if items else {}
            index = item.get("index",0)
            key = f"i{index}."
            name = str(item.get("name") or "")
            if name:
                name_node = "title" if duplicate_title and match and match.get("node") == "title" else key+"name"
                doc_y += text(name_node,name,left,doc_y,content_w,26,fg,True,serif)+16
            value, note, code = (str(item.get(n) or "") for n in ("value","note","code"))
            metadata = [(suffix,value_text) for suffix,value_text in (("value",value),("note",note),("code",code)) if value_text]
            if len(metadata)>1 and content_w >= 580:
                row_w = min(content_w,820)
                col_w = (row_w-24*(len(metadata)-1))/len(metadata)
                heights = []
                for col,(suffix,value_text) in enumerate(metadata):
                    heights.append(text(key+suffix,value_text,left+col*(col_w+24),doc_y,col_w,
                                        15,fg if suffix=="value" else muted,suffix=="value"))
                doc_y += max(heights,default=0)+15
            else:
                for suffix,value_text in metadata:
                    doc_y += text(key+suffix,value_text,left,doc_y,content_w,15,
                                  fg if suffix=="value" else muted,suffix=="value")+7
            paragraph = str(item.get("text") or "")
            if paragraph:
                doc_y += 10 + text(key+"text",paragraph,left,doc_y+10,min(content_w,760),16,fg)+24
            else:
                doc_y += 12
            for position, link in enumerate(links):
                if position == 1 or (position == 2 and links[1].get("copy")):
                    shapes.append(("fill",left,doc_y+1,min(content_w,760),1,divider,0))
                    doc_y += 14
                index_link = link.get("index",position)
                try: index_link = int(index_link)
                except (TypeError,ValueError): index_link = position
                caption = str(link.get("label") or "")
                if not caption: continue
                link_w = min(content_w,760)
                link_color = "#385f78" if link.get("copy") else "#185d94"
                link_h = text(f"l{index_link}",caption,left,doc_y,link_w,15,link_color,False,underline=True)
                # The ring belongs to the link, not an imaginary full-width button.
                measured = self.text_layout(caption,15,family=self.chrome_font).get_pixel_size()[0]
                focus_w = min(link_w+8,max(20,measured+8))
                focus_h = max(29,link_h+8)
                if body_focus and web.get("link",-1) == index_link:
                    shapes.extend([("fill",left-4,doc_y-4,focus_w,2,"#2469a5",0),
                                   ("fill",left-4,doc_y+focus_h-6,focus_w,2,"#2469a5",0),
                                   ("fill",left-4,doc_y-4,2,focus_h,"#2469a5",0),
                                   ("fill",left+focus_w-6,doc_y-4,2,focus_h,"#2469a5",0)])
                targets[f"link:{index_link}"] = (doc_y,link_h)
                hits.append((left-4,doc_y-4,focus_w,focus_h,"link",index_link))
                doc_y += max(34,link_h+14)
        doc_y += 20
        max_scroll = max(0,doc_y-view_h)
        tabs = window.get("tabs") or []
        active_tab = window.get("activeTab",0)
        tab = tabs[active_tab] if isinstance(active_tab,int) and 0 <= active_tab < len(tabs) else {}
        key = (str(window.get("id") or ""),str(tab.get("id") or active_tab),str(window.get("url") or ""),title)
        views = getattr(self,"_web_views",None)
        if views is None:
            views = self._web_views = {}
        if key not in views:
            if len(views)>=64: views.pop(next(iter(views)))
            views[key] = {"scroll":0, "stamp":None}
        view = views[key]
        stamp = (cursor,anchor,body_focus,web.get("link",-1),
                 (match.get("node"),match.get("start"),match.get("length")) if match else None,
                 view_h,content_w,detail,
                 tuple((str(item.get("id") or ""),str(item.get("name") or ""),
                        str(item.get("value") or ""),str(item.get("note") or ""),str(item.get("text") or ""))
                       for item in items), intro)
        scroll = min(max_scroll,max(0,view.get("scroll",0)))
        request = web.get("scroll") if isinstance(web.get("scroll"),dict) else None
        request_id = request.get("id") if request else None
        requested = request_id is not None and request_id != view.get("last_scroll")
        if requested:
            action = request.get("action")
            if action == "top": scroll = 0
            elif action == "bottom": scroll = max_scroll
            elif action in ("page-up", "page-down", "up", "down"):
                distance = view_h*.8 if action.startswith("page-") else 48
                scroll += (-distance if action in ("page-up", "up") else distance)
            scroll = min(max_scroll,max(0,scroll))
            view["last_scroll"] = request_id
            view["stamp"] = stamp
        elif view.get("stamp") != stamp:
            target = targets.get(match.get("node")) if match else None
            if match and str(match.get("node") or "").startswith("i"):
                match_item = str(match.get("node")).split(".",1)[0][1:]
                whole = targets.get(f"item:{match_item}")
                if whole and whole[1] <= view_h-16:
                    target = whole
            if target is None:
                target = targets.get(f"link:{web.get('link',-1)}") if detail and body_focus else targets.get(f"item:{cursor}") if body_focus else None
            if target:
                target_y,target_h = target
                if target_y-scroll < 8: scroll = max(0,target_y-8)
                if target_y+min(target_h,view_h-16)-scroll > view_h-8:
                    scroll = min(max_scroll,target_y+min(target_h,view_h-16)-view_h+8)
            view["stamp"] = stamp
        view["scroll"],view["max_scroll"] = scroll,max_scroll
        if window.get("active"):
            self._web_scroll_view = (key,(x,start,width,view_h))
            self._web_geometry = {"viewport": (start,bottom), "scroll": scroll,
                                  "maxScroll": max_scroll, "photo": bool(show_photo),
                                  "targets": {node:(start+yy-scroll,hh) for node,(yy,hh) in targets.items()}}
        self.snapshot.push_clip(self.rect(x,start,width,view_h))
        for kind,sx,sy,sw,sh,color,radius in shapes:
            self.fill(color,sx,start+sy-scroll,sw,sh,radius)
        for texture,px,py,pw,ph in photos:
            self.snapshot.push_clip(self.rect(px,start+py-scroll,pw,ph))
            factor = max(pw/texture.get_width(),ph/texture.get_height())
            tw,th = texture.get_width()*factor,texture.get_height()*factor
            self.snapshot.append_texture(texture,self.rect(px+(pw-tw)/2,start+py-scroll+(ph-th)/2,tw,th))
            self.snapshot.pop()
        for layout,tx,ty,color in texts:
            point = Graphene.Point().init(tx,start+ty-scroll)
            self.snapshot.save(); self.snapshot.translate(point)
            self.snapshot.append_layout(layout,ink(self.foreground(color)))
            self.snapshot.restore()
        self.snapshot.pop()
        if window.get("active") and self.field_page_command:
            for hx,hy,hw,hh,action,index in hits:
                yy = start+hy-scroll
                y1,y2 = max(start,yy),min(bottom,yy+hh)
                if y2>y1:
                    tip = {"select":"Выбрать", "open":"Открыть", "link":"Перейти"}[action]
                    if action == "link":
                        tip = next((str(link.get("label") or tip) for pos,link in enumerate(links)
                                    if link.get("index",pos) == index),tip)
                    self._nb_hit((hx,y1,hw,y2-y1),"field-page:"+action,tip,cell=index)
        if max_scroll>0:
            track=max(1,view_h-8); thumb=max(22,track*view_h/max(view_h,doc_y))
            sy=start+4+(track-thumb)*scroll/max_scroll
            self.fill("#c2d0d5",x+width-6,start+4,3,track,1)
            self.fill("#68818b",x+width-6,sy,3,thumb,1)

    def web_wheel(self, dx, dy):
        if not dy:
            return False
        view_info = getattr(self,"_web_scroll_view",None)
        if not view_info:
            return False
        key,bounds = view_info
        active = next((w for w in self.scene.get("windows",()) if w.get("active")),{})
        tabs = active.get("tabs") or []
        active_tab = active.get("activeTab",0)
        tab = tabs[active_tab] if isinstance(active_tab,int) and 0 <= active_tab < len(tabs) else {}
        if (str(active.get("id") or "") != key[0] or str(tab.get("id") or active_tab) != key[1]
                or str(active.get("url") or "") != key[2]
                or not isinstance((active.get("fieldPage") or {}).get("web"),dict)
                or active.get("tabSearch") or active.get("chromeMenu")):
            return False
        pointer = getattr(self,"_notebook_pointer_pos",None)
        if pointer and not (bounds[0] <= pointer[0] <= bounds[0]+bounds[2] and bounds[1] <= pointer[1] <= bounds[1]+bounds[3]):
            return False
        view = getattr(self,"_web_views",{}).get(key)
        if not view: return False
        view["scroll"] = max(0,min(view.get("max_scroll",0),view.get("scroll",0)+dy*70))
        self.queue_draw()
        return True

    def field_site(self, window, x, top, width, bottom):
        """Render the real session data inside the existing Chrome workbench."""
        page = window.get("fieldPage") or {}
        if isinstance(page.get("web"), dict):
            return self.field_web(window, x, top, width, bottom, page)
        label = partial(self.label, family=self.chrome_font)
        role = page.get("role") or ("detail" if page.get("detail") else "mail" if page.get("kind") == "workday" else "list")
        if page.get("detail"):
            role = "detail"
        if role == "mail":
            self.field_mail(window, x, top, width, bottom, page)
            return
        if role == "review":
            if page.get("kind") == "chrome" and isinstance(page.get("dossier"), dict):
                return self.field_dossier(window, x, top, width, bottom, page)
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
