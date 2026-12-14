"""Render desktop-specific wallpaper, shell and window overview."""

from datetime import date, datetime

from gi.repository import Graphene

from lab_render import win_shell_glyph


class DesktopShellSurface:
    def ubuntu_wallpaper(self, width, height):
        # Original charcoal facets inspired by the classic Ubuntu greyscale.
        self.gradient(0, 0, width, height, (0, 0), (1, 1),
                      ((0, "#53525a"), (.46, "#33343d"), (1, "#202027")))
        for i in range(4):
            self.gradient(0, i * height / 4, width, height / 4 + 1, (0, 0), (1, 1),
                          ((0, "rgba(255,255,255,.035)"), (.6, "rgba(0,0,0,0)"),
                           (1, "rgba(0,0,0,.07)")))

    def win10_mark(self, x, y, size, color="#ffffff"):
        gap = max(1, size * .075)
        pane = (size - gap) / 2
        for row in range(2):
            for col in range(2):
                self.fill(color, x + col * (pane + gap), y + row * (pane + gap), pane, pane)

    def win10_wallpaper(self, width, height):
        # Original four-pane light study; no system wallpaper or trademark asset imported.
        self.gradient(0, 0, width, height, (0, .2), (1, .64),
                      ((0, "#06264c"), (.47, "#064b87"), (.72, "#087cba"), (1, "#063e82")))
        self.gradient(0, 0, width, height, (.5, 0), (.5, 1),
                      ((0, "rgba(1,9,37,.40)"), (.49, "rgba(4,16,41,0)"), (1, "rgba(0,5,28,.38)")))
        size = min(width * .22, height * .65)
        cx, cy = width * .74, height * .48
        for i in range(5, 0, -1):
            inset = i * size * .036
            self.fill("rgba(55,221,255,.055)", cx - size / 2 - inset, cy - size / 2 - inset,
                      size + 2 * inset, size + 2 * inset, inset)
        pane = size * .478
        for row in range(2):
            for col in range(2):
                x = cx - size / 2 + col * size * .522
                y = cy - size / 2 + row * size * .522
                self.gradient(x, y, pane, pane, (0, 0), (1, 1),
                              ((0, "#43dcfb"), (.042, "#1cb3e7"), (.57, "#1093c8"), (1, "#167dbc")))
                self.fill("rgba(208,255,255,.42)", x, y, pane, 1)

    @staticmethod
    def win10_caption(app):
        return {"files": "Проводник", "chrome": "Chrome", "code": "VS Code",
                "terminal": "Терминал", "settings": "Параметры"}.get(app, app)

    def win10_app_icon(self, app, x, y, size):
        if app in ("files","code"):
            self.snapshot.append_texture(win_shell_glyph(app),self.rect(x,y,size,size))
        elif app == "terminal":
            self.fill("#0c1520", x, y + size * .12, size, size * .77, 2)
            self.label(">_", x + size * .14, y + size * .12, size * .58, "#dceafe", mono=True)
        else:
            self.app_icon(app, x, y, size)

    def campaign_clock(self):
        """Return the story clock without ever consulting the host clock."""
        if not self.scene.get("_campaignClock"):
            return None
        clock = str(self.scene.get("_campaignTime") or "").strip()
        raw_date = str(self.scene.get("_campaignDate") or "").strip()
        try:
            day = date.fromisoformat(raw_date) if raw_date else None
        except ValueError:
            day = None
        return clock, day

    def win10_taskbar(self, width, top, height, windows, workspace, overlay):
        self.fill("#101a29", 0, top, width, height)
        mid = top + height / 2
        if overlay == "start":
            self.fill("#30425a", 0, top, 44, height)
        self.win10_mark(14, mid - 8, 16, self.foreground("#74caff" if overlay == "start" else "#f2f5fa"))
        # Search icon and a two-window Task View glyph, without depending on symbol fonts.
        self.fill("#e9f1ff", 56, mid - 6, 11, 11, 6)
        self.fill("#101a29", 58, mid - 4, 7, 7, 4)
        self.fill("#e9f1ff", 65, mid + 4, 5, 2)
        if overlay == "task-view":
            self.fill("#30425a", 76, top, 37, height)
        for x, y in ((89, mid - 5), (94, mid - 8)):
            self.fill("#d3e0ed", x, y, 12, 10)
            self.fill("#192b3f", x + 1, y + 1, 10, 8)
        if self.scene.get("fieldMission"):
            for bounds, action, title in (((0, top, 44, height), "desktop-start", "Пуск"),
                                          ((44, top, 32, height), "desktop-search", "Поиск"),
                                          ((76, top, 37, height), "desktop-task-view", "Представление задач")):
                self._nb_hit(bounds, "explorer:" + action, title)
        for i, app in enumerate(("files", "chrome", "code", "terminal")):
            x = 116 + i * 37
            if x + 32 > width - (177 if self.scene.get("fieldMission") else 94):
                break
            opened = [v for v in windows if v.get("app") == app and v.get("workspace", 0) == workspace]
            if any(v.get("active") and v.get("state") != "minimized" for v in opened):
                self.fill("#263f57", x, top, 33, height)
            if opened:
                self.fill("#4cb9fa", x + 7, top + height - 2, 19, 2)
            self.win10_app_icon(app, x + 7, mid - 9, 19)
            if opened or not self.scene.get("fieldMission"):
                self._nb_hit((x,top,33,height),"explorer:desktop-taskbar",self.win10_caption(app),path=app)
        if self.scene.get("fieldMission"):
            self.chrome_mark("down", width - 166, mid - 6, 12, "#e2eaf3", "#101a29")
            self.label(self.scene.get("layout", "EN"), width - 148, mid - 7, 10, "#e2eaf3", width=23)
            # Speaker and notification centre, drawn without unavailable glyphs.
            self.fill("#e2eaf3", width - 121, mid - 4, 5, 8)
            self.fill("#e2eaf3", width - 116, mid - 6, 3, 12)
            self.chrome_mark("forward", width - 112, mid - 5, 9, "#e2eaf3", "#101a29")
            campaign = self.campaign_clock()
            if campaign is None:
                now = datetime.now().astimezone()
                clock, day = now.strftime("%H:%M"), now.strftime("%d.%m.%Y")
            else:
                clock, date_value = campaign
                day = date_value.strftime("%d.%m.%Y") if date_value else ""
            self.label(clock, width - 95, mid - 15 if day else mid - 7, 10, "#e2eaf3", width=60)
            if day:
                self.label(day, width - 95, mid + 1, 10, "#e2eaf3", width=67)
            self.fill("#e2eaf3", width - 25, mid - 7, 13, 11)
            self.fill("#101a29", width - 24, mid - 6, 11, 9)
            self.fill("#e2eaf3", width - 22, mid + 4, 3, 3)
        else:
            self.label(self.scene.get("layout", "EN"), width - 80, mid - 8, 11, "#e2eaf3", width=25)
            self.label("10:00", width - 49, mid - 8, 11, "#e2eaf3", width=44)
        self.fill("#748395", width - 4, top, 1, height)
        if self.scene.get("fieldMission"):
            self._nb_hit((width - 7, top, 7, height), "explorer:desktop-show-desktop", "Показать рабочий стол")

    def win10_start(self, width, top):
        wm = min(500, width - 2)
        hm = min(326, top - 2)
        y = top - hm
        self.fill("rgba(0,0,0,.25)", 5, y - 2, wm, hm + 2)
        self.fill("#202832", 0, y, wm, hm)
        self.fill("#19212b", 0, y, 45, hm)
        self.label("≡", 14, y + 8, 17)
        self.label("⊙", 14, top - 29, 16)
        self.label("Пуск", 57, y + 11, 14, "#f3f6f9", bold=True, width=wm - 65)
        apps = self.scene.get("startApps", self.scene.get("desktopStartApps", ("chrome", "code", "terminal", "files")))
        selection = self.scene.get("desktopOverlaySelection", 0)
        query = self.scene.get("startQuery", self.scene.get("search", ""))
        has_tiles = wm >= 355 and not query
        list_width = 169 if has_tiles else wm - 58
        show_query = hm >= 146
        row = max(18, min(34, (hm - 32 - (26 if show_query else 0)) / max(1, len(apps))))
        for i, app in enumerate(apps):
            ty = y + 31 + i * row
            if ty + row > top:
                break
            if i == selection:
                self.fill("#34485b", 50, ty, list_width, row - 1)
                self.fill("#63c3ff", 50, ty, 2, row - 1)
            size = min(19, row - 4)
            self.win10_app_icon(app, 59, ty + (row - size) / 2, size)
            self.label(self.win10_caption(app), 85, ty + (row - 15) / 2, 11,
                       "#e9f0f8", width=list_width - 40)
            if self.scene.get("fieldMission") and app in ("files", "chrome", "code", "terminal"):
                self._nb_hit((50, ty, list_width, row - 1), "explorer:desktop-launch",
                             "Открыть " + self.win10_caption(app), path=app)
        if not apps:
            self.label("Ничего не найдено", 59, y + 40, 12, "#bfccd7", width=list_width - 16)
        if show_query:
            self.fill("#f3f5f7", 50, top - 26, list_width, 22)
            self.label(str(query or "Поиск приложения"), 57, top - 23, 11, "#253648", width=list_width - 12)
        if has_tiles:
            self.label("Закреплённые", 235, y + 12, 11, "#d2deea", width=wm - 242)
            unit = min(70, (wm - 243) / 2, (hm - 38) / 2)
            for i, app in enumerate(apps[:4]):
                x, ty = 237 + i % 2 * (unit + 4), y + 31 + i // 2 * (unit + 4)
                self.fill(("#1762a1", "#1d4c77", "#176197", "#28405b")[i], x, ty, unit, unit)
                size = min(22, unit * .36)
                self.win10_app_icon(app, x + (unit - size) / 2, ty + (unit - size) * .37, size)
                if unit >= 42:
                    self.label(self.win10_caption(app), x + 4, ty + unit - 15, 9, width=unit - 8)
                if self.scene.get("fieldMission") and app in ("files", "chrome", "code", "terminal"):
                    self._nb_hit((x, ty, unit, unit), "explorer:desktop-launch",
                                 "Открыть " + self.win10_caption(app), path=app)

    def win10_cards(self, width, top, windows, title, selection, workspaces=False, x=0):
        area = width - x
        self.fill("#10243b" if workspaces else "rgba(7,20,38,.91)", x, 0, area, top)
        self.label(title, x + 16, 10, 15 if area >= 250 else 12, bold=True, width=area - 32)
        start = 41
        if workspaces:
            count = self.scene.get("workspaceCount", 1)
            current = self.scene.get("workspace", 0)
            labels = [("Рабочий стол " + str(i + 1), i == current) for i in range(count)]
            sw = min(116, max(70, (area - 35) / max(1, len(labels)) - 7))
            for i, (label, active) in enumerate(labels):
                left = x + 16 + i * (sw + 7)
                if left + sw > width - 9:
                    break
                self.fill("#286090" if active else "#20354b", left, 36, sw, 25)
                self.label(label, left + 5, 41, 10, width=sw - 10)
            start = 73
        if not windows:
            self.label("На этом рабочем столе нет окон", x + 16, start + 5, 11, "#d1e1f3", width=area - 28)
            return
        columns = min(len(windows), 3 if area >= 615 else 2 if area >= 365 else 1)
        cw = (area - 32 - 8 * (columns - 1)) / columns
        rows = (len(windows) + columns - 1) // columns
        ch = min(114, max(31, (top - start - 9 - (rows - 1) * 6) / rows))
        for i, window in enumerate(windows):
            left, y = x + 16 + (i % columns) * (cw + 8), start + (i // columns) * (ch + 6)
            if y + ch > top:
                break
            selected = i == selection
            self.fill("#9cdaff" if selected else "#4f6883", left, y, cw, ch)
            self.fill("#152a42", left + 2, y + 2, cw - 4, ch - 4)
            self.win10_app_icon(window["app"], left + 9, y + 7, 15)
            self.label(window.get("title", self.win10_caption(window["app"])), left + 31, y + 7, 10,
                       "#e1ecf9", width=cw - 39)
            if ch >= 54:
                self.fill("#24517b", left + 8, y + 26, cw - 16, ch - 34)
                self.fill("#c2dbed", left + 8, y + 26, cw - 16, 5)
                self.fill("#5e819e", left + 13, y + 35, (cw - 28) * .65, 2)

    def field_window_preview(self, window, x, y, width, height, *, win10=False):
        """Paint an isolated miniature of the actual window, with no live hits."""
        if width < 10 or height < 10:
            return
        saved_names = ("_notebook_views", "_notebook_view", "_notebook_menu", "_notebook_menu_visible",
                       "_notebook_menu_states", "_notebook_pointer_pos", "_terminal_scroll", "_terminal_view",
                       "_terminal_wrap", "field_scroll", "_field_files_scroll", "_field_files_view", "field_grid_columns", "_explorer_menu", "_explorer_menu_visible",
                       "_explorer_focused", "_explorer_can_open_menu", "_explorer_choices",
                       "_explorer_selected_path", "_explorer_menu_bounds", "_preview_rendering")
        missing = object()
        saved = {name: getattr(self, name, missing) for name in saved_names}
        self._preview_rendering = True
        self._notebook_views, self._notebook_view = {}, None
        self._notebook_menu, self._notebook_menu_visible = "", False
        self._notebook_menu_states, self._notebook_pointer_pos = [], None
        self._terminal_scroll, self._terminal_view, self._terminal_wrap = {}, None, ((), 0, [])
        self.field_scroll, self._field_files_scroll, self._field_files_view = {}, {}, None
        self._explorer_menu, self._explorer_menu_visible = False, False
        # Render the full workbench at a useful logical size, then scale it as a
        # single image. The miniature never mutates the interactive viewports.
        logical_width = 640.0
        logical_height = logical_width * height / width
        scale = width / logical_width
        self.snapshot.save()
        self.snapshot.push_clip(self.rect(x, y, width, height))
        point = Graphene.Point()
        point.init(x, y)
        self.snapshot.translate(point)
        self.snapshot.scale(scale, scale)
        try:
            preview = dict(window, active=False, state="maximized")
            self.draw_window(preview, 0, 0, logical_width, logical_height, win10=win10)
        finally:
            self.snapshot.pop()
            self.snapshot.restore()
            for name, value in saved.items():
                if value is missing:
                    if hasattr(self, name):
                        delattr(self, name)
                else:
                    setattr(self, name, value)

    def field_window_caption(self, window):
        page = window.get("fieldPage") or {}
        if window.get("app") == "files":
            return page.get("heading") or self.files_caption(window, self.scene.get("desktopStyle") == "win10")
        tabs = window.get("tabs") or []
        active = window.get("activeTab", 0)
        if isinstance(active, int) and 0 <= active < len(tabs):
            return tabs[active].get("title") or window.get("title", "")
        return window.get("title") or self.win10_caption(window.get("app", ""))

    def field_win10_cards(self, width, top, windows, title, selection, *, workspaces=False, x=0):
        """Windows task switcher: live window miniatures in a compact panel."""
        area = width - x
        self.fill("rgba(7, 15, 28, .62)", x, 0, area, top)
        if not windows:
            self.label("На этом рабочем столе нет окон", x + 20, top / 2, 13, "#e4e9ef", width=area - 40)
            return
        columns = min(len(windows), 3 if area >= 650 else 2 if area >= 420 else 1)
        rows = (len(windows) + columns - 1) // columns
        gap, pad = 10, 14
        tile_w = min(255, max(80, (area - 2*pad - (columns - 1)*gap) / columns))
        workspace_h = 28 if workspaces else 0
        preview_h = min(tile_w * .61, max(40, (top - 70 - workspace_h - rows*31 - (rows - 1)*gap) / rows))
        tile_h = preview_h + 31
        panel_w = columns*tile_w + (columns - 1)*gap + 2*pad
        panel_h = rows*tile_h + (rows - 1)*gap + 2*pad + 21 + workspace_h
        panel_x = x + (area - panel_w) / 2
        panel_y = max(8, (top - panel_h) / 2)
        self.fill("#20262f", panel_x, panel_y, panel_w, panel_h, 5)
        self.label(title, panel_x + pad, panel_y + 7, 12, "#f0f3f6", width=panel_w - 2*pad)
        if workspaces:
            count = self.scene.get("workspaceCount", 1)
            current = self.scene.get("workspace", 0)
            step = min(112, max(68, (panel_w - 2*pad) / max(1, count)))
            for i in range(count):
                bx = panel_x + pad + i * step
                if bx + step > panel_x + panel_w - pad + 1:
                    break
                self.fill("#365a7a" if i == current else "#303b47", bx, panel_y + 29, step - 5, 23, 3)
                self.label(f"Рабочий стол {i + 1}", bx + 5, panel_y + 34, 10, "#f0f3f6", width=step - 14)
        for i, window in enumerate(windows):
            left = panel_x + pad + i % columns * (tile_w + gap)
            y = panel_y + pad + 20 + workspace_h + i // columns * (tile_h + gap)
            selected = i == selection
            self.fill("#b9dafa" if selected else "#485563", left, y, tile_w, tile_h, 3)
            self.fill("#252e3a", left + 2, y + 2, tile_w - 4, tile_h - 4, 2)
            self.win10_app_icon(window.get("app", "files"), left + 8, y + 7, 15)
            self.label(self.field_window_caption(window), left + 29, y + 7, 11, "#f4f6f8", width=tile_w - 38)
            self.field_window_preview(window, left + 5, y + 26, tile_w - 10, preview_h - 1, win10=True)
            if self.scene.get("desktopOverlay") in ("task-view", "snap"):
                self._nb_hit((left, y, tile_w, tile_h), "explorer:desktop-choose",
                             "Открыть " + self.field_window_caption(window), path=window.get("id", ""))

    def field_gnome_switcher(self, width, height, windows, target):
        """GNOME-style application switcher with window names beneath icons."""
        if not windows:
            return
        gap, pad = 8, 14
        columns = min(len(windows), max(1, min(6, int((width - 48) / 90))))
        rows = (len(windows) + columns - 1) // columns
        cell_w = min(112, max(72, (width - 2*pad - (columns - 1)*gap - 24) / columns))
        cell_h = 78
        panel_w = columns*cell_w + (columns - 1)*gap + 2*pad
        panel_h = rows*cell_h + (rows - 1)*gap + 2*pad
        left, top = (width - panel_w) / 2, max(35, (height - panel_h) / 2)
        self.fill("#302e37", left, top, panel_w, panel_h, 10)
        for i, window in enumerate(windows):
            bx = left + pad + i % columns * (cell_w + gap)
            by = top + pad + i // columns * (cell_h + gap)
            if window.get("id") == target:
                self.fill("#676470", bx, by, cell_w, cell_h, 7)
            size = 38
            self.app_icon(window.get("app", "files"), bx + (cell_w - size) / 2, by + 7, size)
            caption = self.field_window_caption(window)
            text_width = self.text_width(caption, 10)
            self.label(caption, bx + max(4, (cell_w - text_width) / 2), by + 51, 10,
                       "#f4f3f5", width=cell_w - 8)

    @staticmethod
    def win10_window_bounds(window, index, width, top):
        state = window.get("state")
        if state in ("maximized", "fullscreen"):
            return 0, 0, width, top
        if state in ("left", "right", "snapped-left", "snapped-right"):
            return (width / 2 if state in ("right", "snapped-right") else 0), 0, width / 2, top
        slot = max(0, min(1, window.get("normalSlot", index)))
        w, h = width * .74, top * .75
        return (width - w) * (.21 + .6 * slot), (top - h) * (.22 + .64 * slot), w, h

    def draw_win10(self, width, height, omit_windows=False):
        workspace = self.scene.get("workspace", 0)
        overlay = self.scene.get("desktopOverlay", "")
        state_windows = self.scene.get("windows", [])
        current = [v for v in state_windows if v.get("workspace", 0) == workspace]
        windows = [v for v in current if v.get("state") != "minimized" and not self.scene.get("showDesktop")]
        windows.sort(key=lambda item: bool(item.get("active")))
        bar = min(36, height * .15)
        top = height - bar
        self.win10_wallpaper(width, top)
        active = next((window for window in windows if window.get("active")), None)
        snapped = {"snapped-left", "snapped-right", "left", "right"}
        right = {"snapped-right", "right"}
        if active and active.get("state") in ("maximized", "fullscreen"):
            windows = [active]
        elif active and active.get("state") in snapped:
            other = [v for v in windows if v is not active and v.get("state") in snapped
                     and (v["state"] in right) != (active["state"] in right)]
            windows = other[-1:] + [active]
        else:
            windows = windows[-2:]
        for i, window in enumerate(() if omit_windows else windows):
            self.draw_window(window, *self.win10_window_bounds(window, i, width, top), win10=True)
        if self.scene.get("fieldMission") and overlay in ("start", "task-view", "snap"):
            self._nb_hit((0, 0, width, height), "explorer:desktop-dismiss", "Закрыть системную панель")
        if overlay in ("task-view", "snap"):
            by_id = {v["id"]: v for v in current}
            ids = self.scene.get("desktopOverlayWindows")
            candidates = list(current) if ids is None else [by_id[i] for i in ids if i in by_id]
        if overlay == "start":
            self.win10_start(width, top)
        elif overlay == "task-view":
            if self.scene.get("fieldMission"):
                self.field_win10_cards(width, top, candidates, "Представление задач",
                                       self.scene.get("desktopOverlaySelection", -1), workspaces=True)
            else:
                self.win10_cards(width, top, candidates, "Представление задач",
                                 self.scene.get("desktopOverlaySelection", -1), workspaces=True)
        elif overlay == "snap":
            x = width / 2 if active and active.get("state") not in right else 0
            limit = width if x else width / 2
            if self.scene.get("fieldMission"):
                self.field_win10_cards(limit, top, candidates, "Выберите второе окно",
                                       self.scene.get("desktopOverlaySelection", -1), x=x)
            else:
                self.win10_cards(limit, top, candidates, "Выберите второе окно",
                                 self.scene.get("desktopOverlaySelection", -1), x=x)
        elif self.scene.get("switcher"):
            candidates = current
            ids = self.scene.get("switchChoices")
            if ids:
                by_id = {v["id"]: v for v in candidates}
                candidates = [by_id[i] for i in ids if i in by_id]
            target = self.scene.get("switchTarget")
            selection = next((i for i, v in enumerate(candidates) if v["id"] == target), -1)
            if self.scene.get("fieldMission"):
                self.field_win10_cards(width, top, candidates, "Переключение окон", selection)
            else:
                self.win10_cards(width, top, candidates, "Переключение окон", selection)
        self.win10_taskbar(width, top, bar, state_windows, workspace, overlay)
