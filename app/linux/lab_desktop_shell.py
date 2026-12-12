"""Render desktop-specific wallpaper, shell and window overview."""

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
        for i, app in enumerate(("files", "chrome", "code", "terminal")):
            x = 116 + i * 37
            if x + 32 > width - 94:
                break
            opened = [v for v in windows if v.get("app") == app and v.get("workspace", 0) == workspace]
            if any(v.get("active") and v.get("state") != "minimized" for v in opened):
                self.fill("#263f57", x, top, 33, height)
            if opened:
                self.fill("#4cb9fa", x + 7, top + height - 2, 19, 2)
            self.win10_app_icon(app, x + 7, mid - 9, 19)
            self._nb_hit((x,top,33,height),"explorer:desktop-taskbar",self.win10_caption(app),path=app)
        self.label(self.scene.get("layout", "EN"), width - 80, mid - 8, 11, "#e2eaf3", width=25)
        self.label("10:00", width - 49, mid - 8, 11, "#e2eaf3", width=44)
        self.fill("#748395", width - 4, top, 1, height)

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

    def draw_win10(self, width, height):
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
        for i, window in enumerate(windows):
            self.draw_window(window, *self.win10_window_bounds(window, i, width, top), win10=True)
        if overlay in ("task-view", "snap"):
            by_id = {v["id"]: v for v in current}
            ids = self.scene.get("desktopOverlayWindows")
            candidates = list(current) if ids is None else [by_id[i] for i in ids if i in by_id]
        if overlay == "start":
            self.win10_start(width, top)
        elif overlay == "task-view":
            self.win10_cards(width, top, candidates, "Представление задач",
                             self.scene.get("desktopOverlaySelection", -1), workspaces=True)
        elif overlay == "snap":
            x = width / 2 if active and active.get("state") not in right else 0
            limit = width if x else width / 2
            self.win10_cards(limit, top, candidates, "Выберите второе окно",
                             self.scene.get("desktopOverlaySelection", -1), x=x)
        elif self.scene.get("switcher"):
            candidates = current
            ids = self.scene.get("switchChoices")
            if ids:
                by_id = {v["id"]: v for v in candidates}
                candidates = [by_id[i] for i in ids if i in by_id]
            target = self.scene.get("switchTarget")
            self.win10_cards(width, top, candidates, "Переключение окон",
                             next((i for i, v in enumerate(candidates) if v["id"] == target), -1))
        self.win10_taskbar(width, top, bar, state_windows, workspace, overlay)
