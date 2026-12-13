"""Render browser chrome, tabs, menus and training pages."""

from functools import partial
from math import atan2, degrees, hypot
from urllib.parse import urlsplit, unquote

from gi.repository import Graphene, Pango
from lab_render import ink
from lab_field_pages import FieldPagesSurface


class BrowserSurface(FieldPagesSurface):
    def chrome_mark(self, kind, x, y, size, color, background="#3d3d3d"):
        """Small vector browser marks; no missing-glyph squares on either theme."""
        color = self.foreground(color)
        s, pen = size / 16, size * 1.5 / 16
        paths = {
            "back": (((8, 3), (3, 8), (8, 13)), ((3, 8), (13, 8))),
            "forward": (((8, 3), (13, 8), (8, 13)), ((13, 8), (3, 8))),
            "down": (((4, 6), (8, 10), (12, 6)),),
            "home": (((2, 8), (8, 3), (14, 8)), ((4, 7), (4, 14), (12, 14), (12, 7)),
                     ((7, 14), (7, 10), (9, 10), (9, 14))),
            "min": (((3, 12), (13, 12)),),
            "max": (((3, 3), (13, 3), (13, 13), (3, 13), (3, 3)),),
            "restore": (((7,2),(14,2),(14,9),(11,9)), ((3,6),(11,6),(11,14),(3,14),(3,6))),
            "close": (((4, 4), (12, 12)), ((12, 4), (4, 12))),
            "plus": (((3, 8), (13, 8)), ((8, 3), (8, 13))),
            "download": (((8, 2), (8, 10)), ((4, 7), (8, 11), (12, 7)), ((3, 13), (13, 13))),
            "search": (((10.5, 10.5), (14, 14)),),
            "refresh": (((11, 2), (14, 5), (10, 5)),),
            "history": (((8, 4.5), (8, 8), (11, 9.5)), ((1, 3), (1, 7), (5, 7))),
            "sliders": (((2, 5), (14, 5)), ((2, 11), (14, 11))),
            "folder": (((2, 5), (2, 13), (14, 13), (14, 5), (8, 5), (6, 3), (2, 3), (2, 5)),),
            "star": (((8, 1.5), (10, 6), (15, 6), (11, 9), (12.5, 14), (8, 11.3),
                      (3.5, 14), (5, 9), (1, 6), (6, 6), (8, 1.5)),),
        }
        def disk(cx, cy, radius, ink_color):
            r = radius * s
            self.fill(ink_color, x+cx*s-r, y+cy*s-r, 2*r, 2*r, r)
        def ring(cx, cy, radius):
            disk(cx, cy, radius, color)
            disk(cx, cy, radius-1.5, background)
        if kind == "search":
            ring(6.5, 6.5, 5)
        elif kind in ("globe", "history", "refresh", "chrome"):
            ring(8, 8, 6.3)
            if kind == "refresh":
                self.fill(background, x+10.6*s, y+s, 5.4*s, 4.7*s)
            elif kind == "history":
                self.fill(background, x, y+s, 5*s, 6*s)
            elif kind == "chrome":
                ring(8, 8, 3.7)
                paths[kind] = (((4.5, 4.5), (10, 4.5)), ((10.5, 7.5), (8.4, 12)), ((6.5, 10.1), (3.5, 5.6)))
            else:
                paths["globe"] = (((2.5, 8), (13.5, 8)), ((8, 2), (6, 6), (6, 10), (8, 14)),
                                  ((8, 2), (10, 6), (10, 10), (8, 14)))
        elif kind == "more":
            for cy in (3.8, 8, 12.2):
                disk(8, cy, 1.15, color)
        elif kind == "apps":
            for ox in (2, 9):
                for oy in (2, 9):
                    self.fill(color, x+ox*s, y+oy*s, 5*s, 5*s, s)
                    self.fill(background, x+(ox+1.3)*s, y+(oy+1.3)*s, 2.4*s, 2.4*s, .35*s)
        for path in paths.get(kind, ()):
            for (x1, y1), (x2, y2) in zip(path, path[1:]):
                point = Graphene.Point().init(x+x1*s, y+y1*s)
                self.snapshot.save()
                self.snapshot.translate(point)
                self.snapshot.rotate(degrees(atan2(y2-y1, x2-x1)))
                self.fill(color, -pen/2, -pen/2, hypot(x2-x1, y2-y1)*s+pen, pen, pen/2)
                self.snapshot.restore()
        if kind == "sliders":
            for cx, cy in ((6, 5), (11, 11)):
                disk(cx, cy, 2.3, color)
                disk(cx, cy, 1, background)

    def chrome_site_mark(self, url, x, y, size, color, background):
        icon = {"chrome://history": "history", "chrome://bookmarks": "star",
                "chrome://downloads": "download"}.get(url, "globe")
        self.chrome_mark(icon, x, y, size, color, background)

    def chrome_density(self, width):
        # Match the larger Chrome reference without zooming compact lessons or
        # stacking another 25% on top of an already scaled host monitor.
        native = self.get_native()
        surface = native.get_surface() if native else None
        get_scale = getattr(surface, "get_scale", None)
        device = max(1, get_scale() if get_scale else self.get_scale_factor())
        reference = 1+.25*max(0,min(1,(width-1100)/740))
        return min(reference,max(1,1.25/device))

    def chrome_surface_hotspot(self, action, owner, slot):
        if not action.startswith("browser-surface:") or self.chrome_surface_command is None:
            return False
        self.chrome_surface_command(action.split(":", 1)[1], owner, slot)
        return True

    def chrome_surface_hit(self, window, box, action, label, slot=-1):
        if (self.chrome_surface_command and window.get("active") and window.get("id")
                and window.get("focus") != "tab-search"):
            self._nb_hit(box, "browser-surface:" + action, label, cell=slot, path=window["id"])

    def chrome_top(self, window, x, y, w):
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        unit = .81 if w < 710 else self.chrome_density(w)
        tabs_h, nav_h, books_h = 40*unit, 42*unit, 38*unit
        strap = "#3d3d3d"
        hit = partial(self.chrome_surface_hit, window)
        self.fill("#272727", x, y, w, tabs_h)
        if w >= 240:
            self.fill("#646464", x+6*unit, y+7*unit, 28*unit, 28*unit, 10*unit)
            self.chrome_mark("down", x+12*unit, y+13*unit, 16*unit, "#e2e2e2", "#646464")
            if window.get("active") and self.browser_tab_command:
                self._nb_hit((x+6*unit, y+7*unit, 28*unit, 28*unit), "browser-tabs:open",
                             "Поиск открытых вкладок · Ctrl+Shift+A")
        tabs = window.get("tabs", [])
        left, controls = (40*unit if w >= 240 else 4), 100*unit
        avail = max(42, w-left-controls-25*unit)
        count = min(len(tabs), max(1, int(avail/(52*unit))))
        active = max(0, min(len(tabs)-1, window.get("activeTab", 0)))
        start = min(max(0, active-count+1), max(0, len(tabs)-count))
        tw = min(235*unit, avail/max(1, count))
        for i in range(start, start+count):
            tab, current = tabs[i], i == active
            position = x+left+(i-start)*tw
            tone = strap if current else "#282828"
            # The separately drawn close glyph is not a tab selection target.
            hit((position+2*unit, y+6*unit, max(1,tw-27*unit), tabs_h-6*unit), "tab",
                "Открыть вкладку: " + (tab.get("title") or "Новая вкладка"), i)
            if current:
                self.fill(tone, position, y+6*unit, tw, tabs_h-6*unit, 11*unit)
                self.fill(tone, position, y+tabs_h-10*unit, tw, 10*unit)
            else:
                self.fill(tone, position, y+7*unit, tw-1, tabs_h-9*unit, 7*unit)
                if i+1 != active:
                    self.fill("#202020", position+tw-2, y+12*unit, 1, 15*unit)
            if tw >= 68*unit:
                self.chrome_site_mark(tab.get("url",""), position+9*unit, y+13*unit, 16*unit,
                                      "#b7babc", tone)
                label(tab.get("title","Новая вкладка"), position+31*unit, y+12*unit,
                      14*unit, "#f2f2f2" if current else "#bcbcbc", width=tw-55*unit)
            else:
                self.chrome_site_mark(tab.get("url",""), position+6*unit, y+13*unit, 15*unit,
                                      "#b7babc", tone)
            if len(tabs) > 1:
                hit((position+tw-24*unit, y+6*unit, 23*unit, tabs_h-7*unit), "close-tab",
                    "Закрыть вкладку: " + (tab.get("title") or "Новая вкладка"), i)
                self.chrome_mark("close", position+tw-19*unit, y+14*unit, 12*unit,
                                 "#e7e7e7" if current else "#bcbcbe", tone)
        plus = x+left+tw*count+4*unit
        if plus+28*unit <= x+w-controls+8*unit:
            self.fill("#646464", plus, y+7*unit, 28*unit, 28*unit, 14*unit)
            hit((plus,y+7*unit,28*unit,28*unit), "new-tab", "Новая вкладка · Ctrl+T")
            self.chrome_mark("plus", plus+6*unit, y+13*unit, 16*unit, "#e2e2e2", "#646464")
        win10 = self.scene.get("desktopStyle") == "win10"
        for i, icon in enumerate(("min","restore" if win10 and window.get("state")=="maximized" else "max","close")):
            cx = x+w-(90-32*i)*unit
            if win10:
                self.caption_mark(icon,cx,y+13*unit,16*unit,"#e1e1e1")
            else:
                self.chrome_mark(icon, cx, y+13*unit, 16*unit, "#e1e1e1", "#272727")
            if win10:
                self.win10_caption_hit(window,i,(cx-8*unit,y,32*unit,tabs_h))
        nav_y = y+tabs_h
        self.fill(strap, x, nav_y, w, nav_h)
        steps = ("back","forward","refresh","home") if w>=460 else ("back","forward","refresh") if w>=300 else ("back","refresh")
        nav_labels = {"back":"Назад · Alt+←", "forward":"Вперёд · Alt+→", "refresh":"Обновить · Ctrl+R","home":"Учебная начальная страница"}
        for i, icon in enumerate(steps):
            enabled = window.get("canGoBack",False) if icon=="back" else window.get("canGoForward",False) if icon=="forward" else True
            self.chrome_mark(icon, x+(16+i*35)*unit, nav_y+13*unit, 16*unit, "#c4c7c5" if enabled else "#757773", strap)
            if enabled and icon in nav_labels:
                hit((x+(7+i*35)*unit,nav_y+4*unit,33*unit,34*unit), icon, nav_labels[icon])
        roomy = w >= 840
        ox, right = x+(19+35*len(steps))*unit, (145 if roomy else 52)*unit
        ow = max(26, x+w-right-ox)
        # Do not intercept the separate site-info or bookmark icons.
        margin_l,margin_r = ((35*unit,32*unit) if ow >= 90*unit else (2*unit,2*unit))
        hit((ox+margin_l,nav_y+5*unit,max(0,ow-margin_l-margin_r),35*unit), "address", "Адрес страницы · Ctrl+L")
        editing = window.get("focus") == "url" and window.get("active", True)
        address = window.get("input","") if editing else window.get("url","")
        if not editing and window.get("fieldPage") is not None:
            address = unquote(address)
        dark = "#292b28" if editing else "#32332f"
        if editing:
            self.fill("#a7c6fa", ox, nav_y+5*unit, ow, 35*unit, 18*unit)
        self.fill(dark, ox+(1.5*unit if editing else 0), nav_y+(6.5 if editing else 5)*unit,
                  ow-(3*unit if editing else 0), (32 if editing else 35)*unit, 17*unit)
        internal = window.get("url","").startswith("chrome://") and not editing and ow >= 230*unit
        if internal:
            self.fill("#20211f", ox+4*unit, nav_y+10*unit, 86*unit, 25*unit, 13*unit)
            self.chrome_mark("chrome", ox+9*unit, nav_y+13*unit, 18*unit, "#f5f5f5","#20211f")
            label("Chrome", ox+29*unit, nav_y+11*unit, 14*unit, "#f5f5f5", width=58*unit)
        elif ow>=90*unit:
            self.fill("#20211f", ox+5*unit, nav_y+10*unit, 25*unit, 25*unit, 13*unit)
            self.chrome_mark("sliders", ox+10*unit, nav_y+14*unit, 15*unit, "#dededc","#20211f")
        text_indent = (99 if internal else 38 if ow>=90*unit else 7)*unit
        address_width = max(1, ow-text_indent-(32 if ow>=90*unit else 6)*unit)
        visible = address[8:] if not editing and address.startswith("https://") else address
        if editing:
            field(visible, window, ox+text_indent, nav_y+13*unit, address_width, 14*unit, "#f3f3f3",
                  focused=True, scroll_key=("address",window.get("id")), selection_color="#415c84", caret_color="#e4e4e4")
        else:
            label(visible, ox+text_indent,nav_y+12*unit,14*unit,"#f3f3f3",width=address_width)
        if ow>=90*unit:
            hit((ox+ow-31*unit,nav_y+5*unit,29*unit,34*unit),"bookmark","Сохранить в закладки · Ctrl+D")
            saved = ((window.get("fieldPage") or {}).get("bookmarked", False) or
                     window.get("url") in window.get("savedBookmarks",[]))
            if saved:
                label("★", ox+ow-24*unit, nav_y+9*unit, 17*unit, "#a7c6fa", width=19*unit)
            else:
                self.chrome_mark("star", ox+ow-24*unit, nav_y+14*unit, 16*unit, "#c4c7c5", dark)
        hit((x+w-(136 if roomy else 47)*unit,nav_y+4*unit,26*unit,34*unit),"downloads","Загрузки · Ctrl+J")
        self.chrome_mark("download", x+w-(131 if roomy else 42)*unit, nav_y+12*unit, 18*unit,"#c4c7c5",strap)
        if roomy:
            self.fill("#32332f", x+w-104*unit, nav_y+5*unit, 70*unit, 34*unit, 17*unit)
            label("Учебный", x+w-96*unit, nav_y+13*unit, 12*unit, "#e2e2e2", width=58*unit)
        self.chrome_mark("more", x+w-24*unit, nav_y+12*unit, 16*unit, "#c4c7c5",strap)
        hit((x+w-28*unit,nav_y+4*unit,27*unit,34*unit), "menu", "Меню браузера · Alt+F")
        top = nav_y+nav_h
        if window.get("bookmarks"):
            self.fill(strap, x, top, w, books_h)
            entry_titles = {item["path"]:item["title"] for item in window.get("entries",[]) if item.get("path")}
            titles = {tab.get("url"):tab.get("title") for tab in tabs}
            titles.update(entry_titles)
            px = x+12*unit
            for index, bookmark in enumerate(window.get("savedBookmarks", [])):
                if px >= x+w-164*unit:
                    break
                caption = titles.get(bookmark) or self.browser_short_address(bookmark)
                bw = min(212*unit, self.text_layout(caption, 13*unit, family=self.chrome_font).get_pixel_size()[0]+28*unit,
                         x+w-148*unit-px)
                self.chrome_site_mark(bookmark,px,top+11*unit,15*unit,"#c4c7c5",strap)
                label(caption,px+21*unit,top+10*unit,13*unit,"#eeeeee",width=max(1,bw-21*unit))
                hit((px-3,top+4*unit,bw+5*unit,books_h-8*unit), "saved-bookmark", "Открыть закладку: " + caption, index)
                px += bw+8*unit
            if w>=345:
                self.fill("#686868",x+w-151*unit,top+10*unit,1,16*unit)
                self.chrome_mark("folder",x+w-135*unit,top+10*unit,17*unit,"#c4c7c5",strap)
                label("Все закладки",x+w-112*unit,top+9*unit,13*unit,"#eeeeee",width=108*unit)
                hit((x+w-148*unit,top+4*unit,147*unit,books_h-8*unit), "bookmark-manager", "Все закладки")
            top += books_h
        self.fill("#222326",x,top-1,w,1)
        return top-y

    def chrome(self, window, x, y, w, h):
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        body_top = self.chrome_top(window, x, y, w)
        self.fill("#f8f9fb", x, y + body_top, w, max(1, h - body_top))
        tabs = window.get("tabs", [])
        tab = tabs[window["activeTab"]] if tabs else {}
        body = window.get("body", "") or tab.get("body", "")
        scale = window.get("zoom", 100) / 100
        url = window.get("url", "")
        top = y + body_top
        status = window.get("status", "")
        show_status = not self.scene.get("examMode") and bool(status) and status != "Готово"
        bottom = y + h - (24 if show_status else 0 if url == "chrome://history" else 8)
        entries = window.get("entries", [])
        search_home = url in ("https://www.google.com/","about:blank")
        if window.get("fieldPage") is not None:
            self.field_site(window, x, top, w, bottom)
        elif search_home or url.startswith("https://www.google.com/search?q="):
            self.browser_search_page(window, x, top, w, bottom, search_home, body, entries, scale)
        elif window.get("sourceReview"):
            self.chrome_source_review(window, x, top, w, bottom)
        elif url == "chrome://history":
            self.chrome_history(window, x, top, w, bottom, entries)
        elif url in ("chrome://bookmarks", "chrome://downloads"):
            self.browser_manager(window, x, top, w, bottom, url, entries, scale)
        else:
            self.browser_document(window, x, top, w, bottom, url,
                                  tab.get("title", "Новая вкладка"), body, entries, scale)
        if window.get("zoom", 100) != 100:
            self.fill("#303134", x + w - 160, y + body_top + 2, 150, 25, 5)
            label("Масштаб  " + str(window["zoom"]) + "%", x + w - 147, y + body_top + 8, 10)
        if window.get("focus") == "find":
            web = (window.get("fieldPage") or {}).get("web")
            box_width = min(375 if isinstance(web, dict) else 290, w - 20)
            left = x+w-box_width-10
            find_y = top + 3
            self.fill("#303134", left, find_y, box_width, 38, 6)
            self.chrome_mark("search", left+8, find_y+11, 14, "#c4c7c5", "#303134")
            reserve = 147 if isinstance(web, dict) else 42
            field(window.get("input", ""), window, left+29, find_y+10, max(1,box_width-reserve),
                  13, "#f3f3f3", scroll_key=("find", window.get("id")))
            if isinstance(web, dict):
                current, count = web.get("current",0), web.get("count",0)
                label(f"{current}/{count}",left+box_width-115,find_y+11,12,"#c4c7c5",width=43)
                for i,(caption,action,title) in enumerate((("↑","find-prev","Предыдущее совпадение"),
                                                           ("↓","find-next","Следующее совпадение"),
                                                           ("×","find-close","Закрыть поиск"))):
                    bx=left+box_width-66+i*22
                    label(caption,bx+4,find_y+8,16,"#e2e2e2",width=18)
                    self.chrome_surface_hit(window,(bx,find_y+3,22,32),action,title)
        elif url not in ("chrome://bookmarks", "chrome://history", "chrome://downloads") and window.get("focus") in ("downloads", "history", "bookmarks"):
            self.fill("#303134", x + max(10, w - 300), y + 64, min(290, w - 20), 38, 5)
            label({"find": "Поиск", "downloads": "Загрузки", "history": "История", "bookmarks": "Закладки"}.get(window["focus"], "")
                       + "  " + window.get("input", ""), x + max(20, w - 290), y + 74, 11, width=min(270, w - 40))
        if show_status:
            self.fill("#32332f", x, y + h - 24, w, 24)
            label(status, x + 9, y + h - 19, 11, "#e2e2e2", width=w - 18)
        if window.get("tabSearch"):
            self.chrome_tab_search(window, x, y + min(body_top, 42), w, y + h)
        if window.get("chromeMenu") and window.get("active"):
            self.draw_chrome_menu(window, x, y, w, h, y + body_top)

    def draw_chrome_menu(self, window, x, y, width, height, top):
        label = partial(self.label, family=self.chrome_font)
        menu = window["chromeMenu"]
        rows, selected = menu["rows"], menu["selected"]
        hit = partial(self.chrome_surface_hit, window)
        hit((x, y, width, height), "menu", "Закрыть меню браузера")
        left = x + width - min(334, width - 12) - 6
        panel = x + width - 6 - left
        top = max(y + 5, min(top, y + height - 170))
        header, controls = 35, 30
        span = y + height - top - 6
        pitch = max(24, min(28, (span-header-10)//len(rows)))
        paged = len(rows) * pitch + header + 10 > span
        visible = min(len(rows), max(1, int((span-header-10-(controls if paged else 0))/pitch)))
        start = min(max(0, selected-visible+1), len(rows)-visible)
        pane_height = header + visible * pitch + 10 + (controls if paged else 0)
        self.fill("#515357", left, top, panel, pane_height, 9)
        self.fill("#303134", left+1, top+1, panel-2, pane_height-2, 8)
        label("Команды браузера",left+13,top+11,14,"#f2f2f2",width=panel-105,bold=True)
        label(str(window.get("zoom",100))+"%",left+panel-64,top+11,12,"#c4c7c5",width=55)
        self.fill("#515357",left+9,top+header-3,panel-18,1)
        for i, entry in enumerate(rows[start:start+visible], start):
            row_y = top + header + (i-start)*pitch
            if i == selected:
                self.fill("#384962",left+6,row_y,panel-12,pitch-2,5)
            color = "#f2f2f2" if entry["enabled"] else "#757773"
            show_keys = not self.scene.get("examMode")
            key_width = min(109, panel*.39) if show_keys else 0
            label(entry["title"],left+14,row_y+6,13,color,width=panel-key_width-21)
            if show_keys:
                label(entry["keys"],left+panel-key_width,row_y+7,11,
                      "#c4c7c5" if entry["enabled"] else color,width=key_width-7)
            hit((left+5,row_y,panel-10,pitch-1),"menu-option",
                entry["title"] if entry["enabled"] else None, i)
        if paged:
            row_y = top + header + visible*pitch
            for index, (glyph, action, caption) in enumerate((("↑", "menu-prev", "Предыдущий пункт"),
                                                            ("↓", "menu-next", "Следующий пункт"))):
                offset = left + panel / 2 + (index-1)*44
                self.fill("#384962", offset+3,row_y+3,38,controls-7,5)
                label(glyph,offset+17,row_y+4,15,"#f2f2f2")
                hit((offset+3,row_y+3,38,controls-7), action, caption)

    def chrome_tab_search(self, window, x, top, width, bottom):
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        search = window["tabSearch"]
        rows, selected = search["rows"], search["selected"]
        left, pane, pitch = x+8, min(520, width-16), 39
        visible = min(len(rows), max(0, int((bottom-top-110)/pitch)))
        start = min(max(0, selected-visible+1), max(0,len(rows)-visible))
        if pane < 105 or bottom-top < 102:
            return
        self.fill("#16171a", left-1, top, pane+2, 104+visible*pitch, 11)
        self.fill("#303134", left, top+1, pane, 102+visible*pitch, 10)
        self.fill("#a7c6fa", left+10, top+10, pane-20, 35, 7)
        self.fill("#27282b", left+11, top+11, pane-22, 33, 6)
        self.chrome_mark("search", left+19, top+20, 15, "#bdc1c6", "#27282b")
        if not window.get("input"):
            label("Поиск открытых вкладок", left+44, top+18, 13, "#bdc1c6", width=pane-65)
        field(window["input"], window, left+44, top+18, pane-65, 13, "#f3f4f6",
              focused=window.get("active"), scroll_key=("tabs-search",window["id"]), selection_color="#415c84")
        label("Открытые вкладки · " + str(len(rows)) if rows else "Нет совпадений",
              left+13, top+55, 12, "#bdc1c6", width=pane-26)
        for i in range(start, start+visible):
            item = rows[i]
            y = top+75+(i-start)*pitch
            chosen = i == selected
            tone = "#41536d" if chosen else "#303134"
            self.fill(tone, left+6, y, pane-12, pitch-2, 6)
            self.chrome_site_mark(item["url"], left+15, y+10, 17, "#d4e3fb" if chosen else "#bdc1c6", tone)
            label(item["title"], left+43, y+3, 13, "#f3f4f6", width=pane-60)
            label(self.browser_short_address(item["url"]), left+43, y+20, 11, "#c2c8d0", width=pane-60)
            if window.get("active") and self.browser_tab_command:
                self._nb_hit((left+6,y,pane-12,pitch-2), "browser-tabs:select",
                             "Перейти: " + item["title"], path=str(i))
        if not self.scene.get("examMode"):
            label("↑ ↓ выбрать  ·  Enter открыть  ·  Esc закрыть", left+13, top+80+visible*pitch,
                  11, "#bdc1c6", width=pane-26)

    def chrome_source_review(self, window, x, top, width, bottom):
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        review = window["sourceReview"]
        pane, left = min(660,width-28), x+14
        left += max(0,(width-28-pane)/2)
        area=max(0, min(216,bottom-top-16))
        if area < 100 or pane < 145:
            return
        self.fill("#e4e8ef",left,top+8,pane,area,10)
        self.fill("#ffffff",left+1,top+9,pane-2,area-2,9)
        label("Лист сверки",left+16,top+19,20,"#202124",width=pane-32)
        if review["saved"]:
            label("Сверка сохранена",left+16,top+53,15,"#246143",width=pane-32)
            for i, line in enumerate(review["saved"].splitlines()):
                label(line,left+16,top+79+i*21,13,"#3f4651",width=pane-32)
            return
        if area >= 170:
            label("Скопируйте ссылку действующей редакции и внесите её трёхзначный код.",
                  left+16,top+52,13,"#4c5159",width=pane-32)
        row = top+(82 if area>=170 else 55)
        focused = window.get("focus")=="source-review" and window.get("active")
        self.fill("#3078d2" if focused else "#c1c5cf",left+16,row,154,36,6)
        self.fill("#ffffff",left+17,row+1,152,34,5)
        code = review["code"]
        if not code:
            label("Контрольный код",left+25,row+9,13,"#555d69",width=123)
        if focused or code:
            field(code,window,left+25,row+9,135,13,"#202124",focused=focused,
                  scroll_key=("source-review",window.get("id")), selection_color="#a7c6fa", caret_color="#1f334c")
        if window.get("active") and self.browser_tab_command:
            self._nb_hit((left+16,row,154,36),"browser-tabs:review","Контрольный код")
        if area >= 154:
            label("Адрес из буфера",left+16,row+44,12,"#555d69",width=pane-32)
            label(review["copied"] or "Адрес не скопирован",left+16,row+63,13,"#20324c",width=pane-32)

    @staticmethod
    def browser_address_parts(value):
        # The lesson can navigate to an arbitrary typed string. Malformed
        # URLs should render as plain text rather than aborting the frame.
        try:
            parts = urlsplit(value)
            return parts.netloc.lower(), parts.path
        except ValueError:
            return "", ""

    @staticmethod
    def browser_short_address(value):
        host, path = BrowserSurface.browser_address_parts(value)
        if not host:
            return value
        path = path.strip("/").replace("/", "  ›  ")
        return host + ("  ›  " + path if path else "")

    def browser_centered(self, value, center, y, size, color, width):
        measure = self.text_layout(value, size, family=self.chrome_font)
        advance = min(width, measure.get_pixel_size()[0])
        self.label(value, center - advance / 2, y, size, color, width=width, family=self.chrome_font)

    def google_wordmark(self, x, y, size, centered):
        colors = ("#4285f4", "#ea4335", "#fbbc05", "#4285f4", "#34a853", "#ea4335")
        word = "Google"
        layout = self.text_layout(word, size, family=self.chrome_font)
        attrs = Pango.AttrList()
        for i, color in enumerate(colors):
            rgb = ink(color)
            attr = Pango.attr_foreground_new(*(round(value * 65535) for value in (rgb.red, rgb.green, rgb.blue)))
            attr.start_index, attr.end_index = i, i + 1
            attrs.insert(attr)
        layout.set_attributes(attrs)
        point = Graphene.Point()
        point.init(x - layout.get_pixel_size()[0] / 2 if centered else x, y)
        self.snapshot.save()
        self.snapshot.translate(point)
        self.snapshot.append_layout(layout, ink(colors[0]))
        self.snapshot.restore()

    def browser_search_bar(self, x, y, width, value, active):
        self.fill("#dadce0" if active else "#dfe1e5", x, y, width, 39, 20)
        self.fill("#ffffff", x + 1, y + 1, width - 2, 37, 19)
        label = partial(self.label, family=self.chrome_font)
        label("⌕", x + 14, y + 7, 18, "#70757a", width=22)
        label(value, x + 43, y + 10, 14, "#202124" if active else "#5f6368", width=width - 60)

    def browser_search_page(self, window, x, top, width, bottom, home, query, entries, scale):
        label = partial(self.label, family=self.chrome_font)
        pad = min(36, width * .075)
        self.fill("#ffffff", x, top, width, bottom - top)
        if home:
            logo_size = 49 if bottom - top < 300 else 64
            label("Учебный поиск", x + width - 124, top + 12, 11, "#5f6368", width=110)
            logo_y = top + max(22, min(74, (bottom - top - 133) * .35))
            self.google_wordmark(x + width / 2, logo_y, logo_size * min(1.18, scale), True)
            bar_w = min(584, width - 2 * pad)
            bar_y = logo_y + (logo_size + 20) * min(1.18, scale)
            if window.get("active") and self.chrome_surface_command:
                self._nb_hit((x+(width-bar_w)/2,bar_y,bar_w,44),"browser-surface:page-search","Введите поисковый запрос",path=window["id"])
            self.browser_search_bar(x + (width - bar_w) / 2, bar_y, bar_w, "Поиск в Google", False)
            self.browser_centered("Поиск в адресной строке" if self.scene.get("examMode") else "Начните поиск в адресной строке: Ctrl+L", x + width / 2, bar_y + 54,
                                  12, "#5f6368", bar_w)
            if bottom - bar_y > 106:
                self.fill("#f1f3f4", x, bottom - 32, width, 32)
                label("Учебная копия · Интернет не используется", x + pad, bottom - 24, 11,
                      "#5f6368", width=width - 2 * pad)
            return
        left = x + (133 if width >= 700 else pad)
        bar_w = min(612, x + width - left - pad)
        if width >= 700:
            self.google_wordmark(x + pad, top + 14, 22, False)
        if window.get("active") and self.chrome_surface_command:
            self._nb_hit((left,top+9,bar_w,40),"browser-surface:page-search","Изменить поисковый запрос",path=window["id"])
        self.browser_search_bar(left, top + 9, bar_w, query, True)
        label("Все", left + 4, top + 55, 12, "#202124", width=66)
        label("Учебный поиск", left + 45, top + 55, 11, "#5f6368", width=bar_w - 45)
        self.fill("#ebedf0", x, top + 76, width, 1)
        self.fill("#202124", left + 4, top + 74, 24, 2)
        first_y = top + 86
        if not entries:
            label("По этому запросу ничего не найдено", left, first_y + 6, 16, "#202124", width=bar_w)
            label("Проверьте слова в запросе или попробуйте другой.", left, first_y + 34, 13,
                  "#5f6368", width=bar_w)
            return

        pitch = min(84, max(46, (bottom - first_y) / min(3, len(entries))))
        visible = max(1, int((bottom - first_y + 3) / pitch))
        selected = window.get("item", -1)
        start = max(0, selected - visible + 1)
        for i, entry in enumerate(entries[start:start + visible], start):
            row_y = first_y + (i - start) * pitch
            if window.get("active") and self.chrome_surface_command:
                self._nb_hit((left,row_y,bar_w,max(1,min(pitch-2,bottom-row_y))),"browser-surface:search-result",
                             "Открыть: "+entry["title"],cell=i,path=window["id"])
            if i == selected and window.get("focus") == "body":
                self.fill("#e9f1fd", left - 8, row_y - 3, bar_w + 12, pitch - 2, 8)
                self.fill("#1a73e8", left - 8, row_y + 3, 2, pitch - 14)
            path = entry.get("path", "")
            host, _ = self.browser_address_parts(path)
            self.fill("#e9eef6", left + 1, row_y + 2, 22, 22, 11)
            self.browser_centered((host[:1] or "↗").upper(), left + 12, row_y + 5, 11, "#36567d", 20)
            label(self.browser_short_address(path), left + 33, row_y + 3, 11, "#5f6368", width=bar_w - 33)
            label(entry["title"], left, row_y + 23, min(22, 18 * scale), "#1a0dab", width=bar_w)
            detail = entry.get("detail") or {
                "github.com": "Исходный код, документация и выпуски проекта.",
                "docs.python.org": "Руководство и справочные материалы по Python.",
            }.get(host, "")
            if not detail and path == "https://practice.local/tutorials/touch-typing":
                detail = "Советы и упражнения для слепой печати."
            if pitch >= 64 and detail:
                label(detail, left, row_y + 49, 12, "#4d5156", width=bar_w)

    def browser_history_hotspot(self, action, path):
        prefix = "browser-history:"
        if not action.startswith(prefix) or self.browser_history_command is None:
            return False
        self.browser_history_command(action[len(prefix):], path)
        return True

    def browser_tab_hotspot(self, action, path):
        prefix = "browser-tabs:"
        if not action.startswith(prefix) or self.browser_tab_command is None:
            return False
        self.browser_tab_command(action[len(prefix):], path)
        return True

    def chrome_history(self, window, x, top, width, bottom, entries):
        """Paint in Chrome logical units and bind clicks to the same scaled controls."""
        density = self.chrome_density(width)
        def hit(rx, ry, rw, rh, action, title, path=""):
            self._nb_hit((x+rx*density,top+ry*density,rw*density,rh*density),
                         "browser-history:"+action,title,path=path)
        self.snapshot.save()
        self.snapshot.translate(Graphene.Point().init(x, top))
        self.snapshot.scale(density, density)
        try:
            self._draw_chrome_history(window, 0, 0, width/density, (bottom-top)/density, entries, hit)
        finally:
            self.snapshot.restore()

    def _draw_chrome_history(self, window, x, top, width, bottom, entries, hit):
        """Only the local lesson's visit ledger is rendered, never host history."""
        if isinstance(window.get("historyFocus"), str):
            return self._draw_live_history(window, x, top, width, bottom, entries, hit)
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        bg, card, fg, muted, blue = "#252629", "#2d2e31", "#e2e2e2", "#bdc1c6", "#a7c6fa"
        self.fill(bg, x, top, width, bottom-top)
        roomy = width >= 725 and bottom-top >= 140
        rail = min(254, width*.24) if roomy else 0
        if roomy:
            self.chrome_mark("chrome",x+18,top+13,27,fg,bg)
            label("История",x+65,top+13,22,fg,bold=True,width=rail-70)
            self.fill("#89b3f8",x,top+64,rail,40,22)
            self.fill("#89b3f8",x,top+64,rail/2,40)
            self.chrome_mark("history",x+24,top+74,18,"#161c22","#89b3f8")
            label("История Chrome",x+64,top+74,14,"#17212a",bold=True,width=rail-72)
            label("Посещения в тренажёре",x+64,top+118,12,muted,width=rail-72)
        else:
            self.chrome_mark("chrome",x+16,top+6,20,fg,bg)
            label("История",x+43,top+6,16,fg,bold=True,width=width-60)
        left = x+rail+max(14,(width-rail-960)/2)
        pane = min(960,x+width-left-14)
        if pane <= 85:
            return
        shallow = bottom-top < 290
        sy, sh = top+(8 if roomy else 31), 35 if shallow else 42
        sw = min(698,pane-2)
        query = window.get("historySearch") or ""
        selected = window.get("item", -1)
        focused = (window.get("active", True) and window.get("focus") == "history" and selected < 0)
        interactive = window.get("active", True) and self.browser_history_command and "historySearch" in window
        stroke = 1.6 if focused else 1
        self.fill(blue if focused else "#515357",left+3,sy,sw,sh,sh/2)
        self.fill("#292929",left+3+stroke,sy+stroke,sw-2*stroke,sh-2*stroke,sh/2-stroke)
        self.chrome_mark("search",left+17,sy+(sh-16)/2,16,muted,"#292929")
        search_y = sy+(sh-17)/2
        if not query:
            label("Поиск в истории",left+40,search_y,13,muted,width=sw-48)
        if query or focused:
            field(query,window,left+40,search_y,sw-48,13,fg,focused=focused,
                  scroll_key=("history-search",window.get("id")),selection_color="#415c84",caret_color=fg)
        if interactive:
            hit(left+3,sy,sw,sh,"search","Поиск в истории · Ctrl+F")
        nav_y = sy+sh+(4 if shallow else 10)
        label("Недавние",left+19,nav_y+8,14,blue,bold=True,width=pane-36)
        line_y = nav_y+(26 if shallow else 42)
        self.fill("#3c3d41",left+4,line_y,pane-4,1)
        self.fill(blue,left+19,line_y-2,72,3,1.5)
        panel_y = line_y+(9 if shallow else 24)
        if bottom-panel_y < 28:
            return
        head_h, pitch = (32,31) if shallow else (58,44)
        visible = min(len(entries), max(0,int((bottom-panel_y-head_h-8)/pitch)))
        first = max(0,min(len(entries)-visible,selected-visible+1)) if visible else 0
        panel_h = min(bottom-panel_y-3, head_h+visible*pitch+9)
        self.fill("#212225",left-1,panel_y-1,pane+2,panel_h+2,10)
        self.fill(card,left,panel_y,pane,panel_h,10)
        heading = ("Найдено: "+str(len(entries))) if query else "Посещения в этом занятии"
        if not entries:
            heading = "Ничего не найдено" if query else "История пока пуста"
        label(heading,left+24,panel_y+(8 if shallow else 25),16,fg,bold=True,width=pane-48)
        if visible == 0:
            return
        for idx, entry in enumerate(entries[first:first+visible],first):
            row_y = panel_y+head_h+(idx-first)*pitch
            chosen = idx == selected
            path, title = entry.get("path",""), entry.get("title","")
            row_bg = "#384962" if chosen else card
            if chosen:
                self.fill(row_bg,left+8,row_y+2,pane-16,pitch-4,6)
                self.fill(blue,left+8,row_y+6,2,pitch-12,1)
            self.chrome_site_mark(path,left+22,row_y+(pitch-16)/2,16,blue if chosen else muted,row_bg)
            ty = row_y+(pitch-16)/2
            host,_ = self.browser_address_parts(path)
            title_w = min(self.text_layout(title,13,family=self.chrome_font).get_pixel_size()[0]+6,
                          pane*(.66 if pane>=330 else .74),pane-72)
            label(title,left+48,ty,13,fg,bold=True,width=title_w)
            if host and pane-title_w >= 168:
                label(host,left+58+title_w,ty+1,12,muted,width=pane-84-title_w)
            if chosen and pane >= 260 and not self.scene.get("examMode"):
                label("Enter",left+pane-57,ty+1,11,blue,width=44)
            if interactive and path:
                hit(left+8,row_y+2,pane-16,pitch-4,"entry","Выбрать: "+title+" · Enter — открыть",path=path)
        if len(entries)>visible:
            track = max(6,panel_h-head_h-10)
            thumb = max(19,track*visible/len(entries))
            read = (track-thumb)*first/(len(entries)-visible)
            self.fill("#3b3c40",left+pane-5,panel_y+head_h,3,track,1.5)
            self.fill("#9aa0a6",left+pane-5,panel_y+head_h+read,3,thumb,1.5)

    def _draw_live_history(self, window, x, top, width, bottom, entries, hit):
        """Chrome history with semantic focus owned by the Live engine."""
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        bg, card, fg, muted, blue = "#252629", "#2d2e31", "#e2e2e2", "#bdc1c6", "#a7c6fa"
        active = bool(window.get("active", True))
        focus = window.get("historyFocus", "") if active else ""
        query = str(window.get("historySearch") or "")
        checked = set(window.get("historyChecked") or ())
        selected = window.get("item", -1)
        selected = selected if isinstance(selected, int) else -1
        interactive = active and bool(self.browser_history_command)
        self.fill(bg, x, top, width, bottom-top)

        def outline(rx, ry, rw, rh, color=blue, radius=4, inside=None):
            if rw <= 2 or rh <= 2: return
            self.fill(self.foreground(color),rx,ry,rw,rh,radius)
            self.fill(inside or bg,rx+1.5,ry+1.5,rw-3,rh-3,max(0,radius-1))

        roomy = width >= 650
        rail = min(228, max(155, width*.22)) if roomy else 0
        if roomy:
            self.chrome_mark("chrome", x+18, top+13, 27, fg, bg)
            label("История",x+58,top+14,21,fg,bold=True,width=max(1,rail-65))
            side_y = top+64
            self.fill("#89b3f8",x,side_y,rail,40,20)
            self.fill("#89b3f8",x,side_y,rail/2,40)
            if focus == "side": outline(x+1,side_y+1,rail-2,38,fg,19,"#89b3f8")
            self.chrome_mark("history",x+21,side_y+11,18,"#161c22","#89b3f8")
            label("История Chrome",x+51,side_y+11,13,"#17212a",bold=True,width=rail-58)
            if interactive: hit(x,side_y,rail,40,"side","История Chrome")
        else:
            self.chrome_mark("chrome",x+14,top+7,20,fg,bg)
            label("История",x+43,top+8,17,fg,bold=True,width=max(1,width-60))
        left = x+rail+max(14,(width-rail-960)/2)
        pane = min(960,x+width-left-14)
        if pane <= 85: return
        sy, sh = top+(8 if roomy else 34), 40
        sw = min(698,pane-2)
        focused = focus == "search"
        self.fill(self.foreground(blue) if focused else "#515357",left+3,sy,sw,sh,sh/2)
        self.fill("#292929",left+4.5,sy+1.5,sw-3,sh-3,sh/2-1)
        self.chrome_mark("search",left+17,sy+12,16,muted,"#292929")
        clear_width = 37 if query else 0
        if not query:
            label("Поиск в истории",left+40,sy+12,13,muted,width=max(1,sw-48))
        if query or focused:
            field(query,window,left+40,sy+11,max(1,sw-48-clear_width),13,fg,focused=focused,
                  scroll_key=("history-search",window.get("id")),selection_color="#415c84",caret_color=fg)
        if interactive: hit(left+3,sy,sw-clear_width,sh,"search","Поиск в истории")
        if query:
            clear_x = left+sw-28
            if focus == "clear": outline(clear_x-4,sy+6,28,28,blue,14,"#292929")
            self.chrome_mark("close",clear_x+3,sy+13,14,muted,"#292929")
            if interactive: hit(clear_x-4,sy+4,30,32,"clear","Очистить поиск")
        nav_y = sy+sh+8
        if not roomy:
            side_w = min(150, max(100,pane*.4))
            if focus == "side": outline(left,nav_y,side_w,36,blue,4,bg)
            label("История",left+10,nav_y+10,13,fg,width=side_w-20)
            if interactive: hit(left,nav_y,side_w,36,"side","История Chrome")
            date_x = left+side_w+8
        else:
            date_x = left+4
        date_w = 110
        if focus == "date": outline(date_x,nav_y,date_w,36,blue,4,bg)
        label("≡",date_x+12,nav_y+9,15,blue,width=17)
        label("По дате",date_x+36,nav_y+10,13,blue,bold=True,width=70)
        self.fill(blue,date_x+12,nav_y+35,date_w-24,2,1)
        if interactive: hit(date_x,nav_y,date_w,36,"date","По дате")
        line_y = nav_y+39
        self.fill("#3c3d41",left,line_y,pane,1)
        panel_y = line_y+17
        if bottom-panel_y < 48: return
        head_h, pitch = 49, 48
        visible = min(len(entries), max(0,int((bottom-panel_y-head_h-6)/pitch)))
        first = max(0,min(max(0,len(entries)-visible),selected-visible+1)) if selected >= 0 and visible else 0
        panel_h = min(bottom-panel_y-3,head_h+visible*pitch+8)
        self.fill(card,left,panel_y,pane,panel_h,8)
        if query:
            count = len(entries)
            noun = "результат" if count % 10 == 1 and count % 100 != 11 else (
                "результата" if 2 <= count % 10 <= 4 and not 12 <= count % 100 <= 14 else "результатов")
            heading = f"Найдено: {count} {noun}" if count else "Ничего не найдено"
        else:
            heading = "Посещения в этом занятии" if entries else "История пока пуста"
        label(heading,left+22,panel_y+17,15,fg,bold=True,width=max(1,pane-44))
        for idx in range(first, first+visible):
            entry = entries[idx]
            row_y = panel_y+head_h+(idx-first)*pitch
            path, title = str(entry.get("path") or ""), str(entry.get("title") or "")
            check_x, check_y = left+18, row_y+15
            if focus == "check" and idx == selected:
                outline(check_x-4,check_y-4,24,24,blue,5,card)
            self.fill("#89b3f8" if path in checked else self.foreground(muted),check_x,check_y,16,16,3)
            if path in checked:
                label("✓",check_x+2,check_y-1,13,"#17212a",bold=True,width=15)
            else:
                self.fill(card,check_x+1.5,check_y+1.5,13,13,2)
            if interactive and path: hit(check_x-7,row_y+3,30,pitch-6,"check","Отметить: "+title,path=path)
            icon_x = left+52
            self.chrome_site_mark(path,icon_x,row_y+16,16,muted,card)
            text_x = left+76
            menu_x = left+pane-39
            available = max(1,menu_x-text_x-10)
            host,_ = self.browser_address_parts(path)
            natural = self.text_layout(title,13,family=self.chrome_font).get_pixel_size()[0]
            host_room = min(130, available*.3) if host and available >= 240 else 0
            title_w = min(natural+4, max(1, available-host_room-(8 if host_room else 0)))
            if focus == "link" and idx == selected:
                outline(text_x-4,row_y+8,min(title_w+8,available+8),31,fg,4,card)
            label(title,text_x,row_y+15,13,fg,bold=True,width=title_w)
            host_x = text_x+title_w+8
            if host and menu_x-host_x > 45:
                label(host,host_x,row_y+16,12,muted,width=menu_x-host_x-4)
            if interactive and path:
                hit(icon_x-3,row_y+4,max(1,menu_x-icon_x-3),pitch-8,"entry","Открыть: "+title,path=path)
            if focus == "menu" and idx == selected:
                outline(menu_x-2,row_y+8,30,30,blue,15,card)
            self.chrome_mark("more",menu_x+4,row_y+15,16,muted,card)
            if interactive and path: hit(menu_x-5,row_y+4,34,pitch-8,"menu","Другие действия: "+title,path=path)
        if len(entries)>visible and visible:
            track = max(6,panel_h-head_h-10); thumb = max(19,track*visible/len(entries))
            offset = (track-thumb)*first/max(1,len(entries)-visible)
            self.fill("#3b3c40",left+pane-5,panel_y+head_h,3,track,1.5)
            self.fill("#9aa0a6",left+pane-5,panel_y+head_h+offset,3,thumb,1.5)
        if window.get("historyOptions") and 0 <= selected < len(entries) and visible:
            path = str(entries[selected].get("path") or "")
            row_y = panel_y+head_h+(selected-first)*pitch
            menu_w = min(260,max(160,pane-16)); menu_h = 42
            menu_x = left+pane-menu_w-8
            menu_y = min(bottom-menu_h-5,max(panel_y+2,row_y+pitch-4))
            self.fill("#515357",menu_x-1,menu_y-1,menu_w+2,menu_h+2,5)
            self.fill(card,menu_x,menu_y,menu_w,menu_h,5)
            outline(menu_x+3,menu_y+3,menu_w-6,menu_h-6,blue,4,card)
            label("Другие записи с этого сайта",menu_x+12,menu_y+13,13,fg,width=menu_w-24)
            if interactive and path: hit(menu_x,menu_y,menu_w,menu_h,"more","Другие записи с этого сайта",path=path)

    def browser_manager(self, window, x, top, width, bottom, url, entries, scale):
        label = partial(self.label, family=self.chrome_font)
        hit = partial(self.chrome_surface_hit, window)
        title, icon = {"chrome://bookmarks": ("Закладки", "☆"),
                       "chrome://downloads": ("Загрузки", "↓")}[url]
        self.fill("#f3f6fc", x, top, width, bottom - top)
        self.fill("#dce7fc", x, top, width, 46)
        label(icon, x + 18, top + 12, 18, "#29466b", width=23)
        label(title, x + 54, top + 12, 18, "#202124", width=170)
        panel_w = min(650, width - 38)
        panel_x = x + (width - panel_w) / 2
        row_y = top + 58
        pitch = min(55, max(38, 46 * scale))
        if not entries:
            label("Пока ничего нет", panel_x + 16, row_y + 11, 14, "#5f6368", width=panel_w - 32)
            return
        visible = max(1, int((bottom - row_y) / pitch))
        selected = window.get("item", -1)
        if url == "chrome://downloads":
            # The filename and its Show in folder control share one download card.
            # They remain distinct keyboard targets in the original entries list.
            files = [(i, row) for i, row in enumerate(entries) if row.get("kind") == "file"]
            can_reveal = 0 <= selected < len(entries) and entries[selected].get("kind") == "reveal"
            current = next((n for n, (i, _) in enumerate(files)
                            if selected == i or can_reveal and selected == i+1), -1)
            first = max(0, current-visible+1)
            for idx, entry in files[first:first+visible]:
                bw = min(148, panel_w * .43)
                bx = panel_x + panel_w - bw - 8
                self.fill("#ffffff", panel_x, row_y, panel_w, pitch-3, 8)
                if selected == idx:
                    self.fill("#dbe9fc", panel_x+5, row_y+3, bx-panel_x-10, pitch-9, 5)
                label("↓", panel_x+12, row_y+10, 17, "#365e98")
                label(entry["title"], panel_x+36, row_y+4, 14, "#1a427e", width=bx-panel_x-45)
                label("Загрузки", panel_x+36, row_y+22, 11, "#5f6368", width=bx-panel_x-45)
                hit((panel_x, row_y, bx-panel_x-3, pitch-3), "page-entry", "Открыть " + entry["title"], idx)
                focused = can_reveal and selected == idx+1
                self.fill("#1a5ea9" if focused else "#e6edf8", bx, row_y+6, bw, pitch-16, 12)
                if focused: self.fill("#dbe9fc", bx+2, row_y+8, bw-4, pitch-20, 10)
                self.browser_centered("Показать в папке" if bw>113 else "В папку",
                                      bx+bw/2, row_y+11, 12, "#174682", bw-8)
                hit((bx,row_y+6,bw,pitch-16), "reveal-download", "Показать в папке: " + entry["title"], idx)
                row_y += pitch
            return
        start = max(0, selected - visible + 1)
        self.fill("#ffffff", panel_x, row_y, panel_w, min(len(entries), visible) * pitch, 9)
        for i, entry in enumerate(entries[start:start + visible], start):
            if i == selected:
                self.fill("#deeafd", panel_x + 4, row_y + 2, panel_w - 8, pitch - 4, 6)
            label(icon, panel_x + 13, row_y + 11, 16, "#4b6586")
            label(entry["title"], panel_x + 42, row_y + 5, 14, "#202124", width=panel_w - 58)
            label(self.browser_short_address(entry.get("path", "")), panel_x + 42, row_y + 23, 11,
                  "#526274", width=panel_w - 58)
            hit((panel_x,row_y,panel_w,pitch-2), "page-entry", "Открыть " + entry["title"], i)
            row_y += pitch

    def browser_document(self, window, x, top, width, bottom, url, title, body, entries, scale):
        label = partial(self.label, family=self.chrome_font)
        field = partial(self.field, family=self.chrome_font, mono=False)
        host, path = self.browser_address_parts(url)
        repository, python = host == "github.com", host == "docs.python.org"
        release = repository and "/releases" in path
        page_bg = "#ffffff" if repository else "#f6f7f9" if python else "#fafbfc"
        header = "#f6f8fa" if repository else "#285273" if python else "#173640"
        site_name = "◉  GitHub" if repository else "Python" if python else (host or "Материалы")
        if host == "practice.local":
            if path.startswith("/workshop/"):
                site_name, header, page_bg = "Мастерская  /  Отчёты", "#25493d", "#fcfcf8"
            elif path.startswith("/handbook/"):
                site_name, header, page_bg = "Справочник  /  Рабочие инструкции", "#583f3b", "#fcf9f5"
            elif path.startswith("/releases/"):
                site_name, header, page_bg = "Версии  /  Журнал изменений", "#3f3b5c", "#faf9fe"
        text_ink = "#1f2328" if repository else "#263342"
        pad = min(64, width * .07)
        left, pane = x + pad, width - pad * 2
        self.fill(page_bg, x, top, width, bottom - top)
        self.fill(header, x, top, width, 32)
        label(site_name, left, top + 6, 15, "#1f2328" if repository else "#ffffff", width=pane)
        content = top + 43
        if python and width >= 680:
            self.fill("#e8eef3", left, content, 145, bottom - content - 5)
            label("Содержание", left + 12, content + 10, 13, "#234968", width=121)
            label("Документация", left + 12, content + 39, 12, "#234968", width=121)
            label("Версия Python 3", left + 12, content + 61, 11, "#536c7f", width=121)
            left, pane = left + 166, pane - 166
        label(title, left, content, min(31, 24 * scale), text_ink, width=pane)
        if repository:
            label("Релизы" if release else "Код", left, content + 32, 12, "#1f2328", width=pane)
            self.fill("#d0d7de", left, content + 51, pane, 1)
            self.fill("#fd8c73", left, content + 49, 52 if release else 29, 2)
            content += 20
        body_y = content + 39
        if repository:
            self.fill("#d0d7de", left, body_y, pane, bottom - body_y - 7, 6)
            self.fill("#ffffff", left + 1, body_y + 1, pane - 2, bottom - body_y - 9, 5)
            label("◇  Заметки к выпуску" if release else "▤  README", left + 12, body_y + 7, 11, "#57606a", width=pane - 24)
            body_y, left, pane = body_y + 28, left + 12, pane - 24
        body_cursor = window.get("bodyCursor", 0)
        body_anchor = window.get("bodyAnchor", 0)
        body_field = dict(window, cursor=body_cursor, anchor=body_anchor)
        pitch = 22 * scale
        max_lines = max(1, int((bottom - body_y - 3) / pitch))
        lines = body.split("\n")
        target_line = body.encode("utf-16-le")[:max(0, body_cursor) * 2].decode("utf-16-le", "ignore").count("\n")
        first_line = max(0, target_line - max_lines + 1) if body_cursor != body_anchor else 0
        offset = 0
        for i, line in enumerate(lines):
            if i >= first_line and body_y + pitch <= bottom - 3:
                field(line, body_field, left, body_y, pane, 14 * scale, text_ink, offset=offset,
                      focused=body_cursor != body_anchor)
                body_y += pitch
            offset += self.units(line) + 1
        if entries:
            row_h = min(34, 29 * scale)
            selected = window.get("item", -1)
            start_y = min(body_y + 7, bottom - row_h)
            if selected >= 0:
                start_y = min(start_y, max(content + 24, bottom - min(len(entries), selected + 1) * row_h))
            visible = max(1, int((bottom - start_y + 1) / row_h))
            start = max(0, selected - visible + 1)
            if start_y < body_y + 2:
                self.fill(page_bg, left - 3, start_y, pane + 6, bottom - start_y)
            for i, entry in enumerate(entries[start:start + visible], start):
                row_y = start_y + (i - start) * row_h
                if selected == i and window.get("focus") == "body":
                    self.fill("#d8e8ff", left - 4, row_y, pane + 5, row_h - 2, 5)
                label("↓" if entry.get("kind") == "download" else "↗", left + 4, row_y + 2, 13, "#365d88")
                label(entry["title"], left + 23, row_y + 2, 13 * scale, "#205496", width=pane - 25)
                self.chrome_surface_hit(window, (left,row_y,pane,row_h-2), "page-entry", entry["title"], i)
