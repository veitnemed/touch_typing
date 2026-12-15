"""Render the editor, file tabs and source-control surfaces."""

from math import atan2, ceil, degrees, hypot

from gi.repository import Graphene, Pango
from lab_notebook import fit_code_tabs
from lab_render import (CODE_BG, CODE_BORDER, CODE_FG, CODE_FOCUS, CODE_INSET,
                        CODE_LINE_NO, CODE_LIST_SELECTION, CODE_MUTED, CODE_ROW, CODE_SELECTION,
                        CODE_STATUS, WORKBENCH_PATHS, WORKBENCH_RINGS)


def editor_readout(window):
    """Describe the line or selection at the active document's UTF-16 caret."""
    body = window.get("body") or ""
    raw = body.encode("utf-16-le")

    def offset(name, default):
        return max(0, min(len(raw), 2 * window.get(name, default)))

    cursor = offset("bodyCursor", 0)
    anchor = offset("bodyAnchor", cursor // 2)
    lo, hi = sorted((cursor, anchor))
    before = raw[:lo].decode("utf-16-le", "ignore")
    line = before.count("\n") + 1
    current = body[before.rfind("\n") + 1:].split("\n", 1)[0].rstrip("\r")
    selected = raw[lo:hi].decode("utf-16-le", "ignore")

    def excerpt(value, column=0):
        if len(value) <= 180:
            return value
        # Keep the active occurrence in view even near the end of a long line.
        start = max(0, min(column - 40, len(value) - 179))
        if not start:
            return value[:179] + "…"
        if start + 179 == len(value):
            return "…" + value[start:]
        return "…" + value[start:start + 178] + "…"

    column = len(before.rsplit("\n", 1)[-1])

    if window.get("focus") == "find":
        query = window.get("input") or ""
        if not query:
            return "Поиск в файле. Введите текст."
        # VS Code preserves the previous selection when a longer query fails.
        # Use the editor's result, including matches in the other layout.
        status = window.get("status") or ""
        match = status.startswith("Совпадение ")
        if (not selected or status == "Совпадений нет"
                or (not match and query.casefold() != selected.casefold())):
            return f"Поиск «{excerpt(query)}». Совпадений нет."
        count = status + ". " if match else ""
        return f"Поиск «{excerpt(query)}». {count}Строка {line}. {excerpt(current, column)}"
    if not selected:
        return f"Строка {line}. " + (excerpt(current, column) if current else "Пустая строка.")
    if selected in ("\n", "\r\n"):
        return f"Строка {line}. Выделен перенос строки."
    count = selected.count("\n") + int(not selected.endswith("\n"))
    preview = " · ".join(selected.splitlines())
    if count == 1:
        return f"Строка {line}. Выделено «{excerpt(preview)}»."
    return f"Выделены строки {line}–{line + count - 1}. {excerpt(preview)}"


class CodeEditorSurface:
    def workbench_mark(self, name, x, y, size, color):
        """Draw common editor icons without relying on optional font glyphs."""
        color = self.foreground(color)
        paths = WORKBENCH_PATHS[name]
        scale, stroke = size / 16, size * 1.35 / 16
        # Clear the annulus before drawing any lines inside it.
        for cx, cy, outer, inner in WORKBENCH_RINGS.get(name, ()):
            mx, my = x + cx * scale, y + cy * scale
            outer, inner = outer * scale, inner * scale
            self.fill(color, mx - outer, my - outer, 2 * outer, 2 * outer, outer)
            self.fill(CODE_BG, mx - inner, my - inner, 2 * inner, 2 * inner, inner)
        for path in paths:
            for (x1, y1), (x2, y2) in zip(path, path[1:]):
                offset = Graphene.Point()
                offset.init(x + x1 * scale, y + y1 * scale)
                self.snapshot.save()
                self.snapshot.translate(offset)
                self.snapshot.rotate(degrees(atan2(y2 - y1, x2 - x1)))
                self.fill(color, -stroke / 2, -stroke / 2, hypot(x2 - x1, y2 - y1) * scale + stroke, stroke, stroke / 2)
                self.snapshot.restore()

    def code_status_marks(self, x, y, width):
        """Measure the text, reserving a separate slot for both issue counts."""
        cursor = x + 9
        branch = self.scene.get("terminal", {}).get("branch", "main")
        issues = str(self.scene.get("diagnosticProblemCount", 0))
        issue_width = self.text_width(issues, 11) + 2
        zero_width = self.text_width("0", 11) + 2
        # Reserve both counters before fitting the branch. In a split editor
        # keep the actual error count even if no branch name can fit.
        branch_room = width - 9 - 3 * 24 - issue_width - zero_width
        entries = []
        if branch_room >= 18:
            entries.append(("branch", branch, min(branch_room, self.text_width(branch, 11) + 2, 76)))
        entries.extend((("error", issues, issue_width), ("warning", "0", zero_width)))
        for icon, value, span in entries:
            if cursor + 16 + span > x + width:
                break
            self.workbench_mark(icon, cursor, y + 4, 12, CODE_STATUS)
            self.label(value, cursor + 16, y + 2, 11, CODE_STATUS, width=span)
            cursor += 16 + span + 8
        return cursor

    def code_file_icon(self, name, x, y):
        if name.lower().endswith(".ipynb"):
            # A compact, high contrast notebook badge that remains readable at small sizes.
            self.fill("#f4a261", x+1, y+4, 12, 8, 4)
            self.fill(CODE_BG, x+3, y+6, 8, 4, 2)
            self.fill("#f4a261", x+11, y+2, 2, 2)
            self.fill("#b1bac4", x+1, y+12, 2, 2)
        elif name.lower().endswith(".py"):
            self.python_file_icon(x,y)
        else:
            self.fill("#8b949e",x+2,y+1,10,13,1)
            self.fill(CODE_INSET,x+3,y+2,8,11)
            for line in (5,8):
                self.fill("#58a6ff" if name.lower().endswith(".md") else "#8b949e",x+4,y+line,5,1)

    def code_source_control(self, source, x, y, width, height):
        changes = source.get("changes", [])
        self.label("⌄  CHANGES",x+8,y+37,10,CODE_FG,width=width-75,bold=True)
        branch=source.get("branch","main")
        self.workbench_mark("branch",x+width-61,y+38,12,CODE_MUTED)
        self.label(branch,x+width-44,y+37,10,CODE_MUTED,width=38)
        focus = source.get("focus")
        message, caret = source.get("message", ""), source.get("messageCursor", 0)
        self.fill("#2f81f7" if focus == "scm-message" else CODE_BORDER, x+8, y+57, width-16, 27, 3)
        self.fill(CODE_BG, x+9, y+58, width-18, 25, 2)
        if focus == "scm-message":
            # Keep the insertion point visible as a long message is edited.
            start = max(0, caret - max(4, int((width-32)/7)))
            displayed = message[start:caret] + "│" + message[caret:]
        else:
            displayed = message or ("Message" if self.scene.get("examMode") else "Message (Ctrl+Enter)")
        self.label(displayed, x+14, y+63, 11, CODE_FG if message or focus=="scm-message" else CODE_MUTED, width=width-29)
        self._nb_hit((x+8,y+57,width-16,27), "explorer:scm-message", "Сообщение локального коммита")
        enabled = source.get("canCommit", False) and bool(message.strip())
        self.fill("#238636" if enabled else "#182821", x+8, y+89, width-16, 23, 3)
        self.label("✓  Commit",x+(width-self.text_width("✓  Commit",11))/2,y+93,11,"#ffffff" if enabled else CODE_MUTED,width=width/2+10)
        if enabled:
            self._nb_hit((x+8,y+89,width-16,23), "explorer:scm-commit", "Зафиксировать подготовленные изменения")
        selected = source.get("selected", -1)
        # Flatten headers and files into a viewport, so a keyboard selection scrolls
        # into view without rendering over the lower status bar.
        listing = []
        for staged, heading in ((True,"Staged Changes"), (False,"Changes")):
            group = [(i,c) for i,c in enumerate(changes) if bool(c.get("staged")) == staged]
            if not group and staged:
                continue
            listing += [(-1,(heading,len(group)))] + group
        slot = next((n for n,(i,_) in enumerate(listing) if i==selected), 0) if selected>=0 else 0
        capacity = max(0,int((height-139)/22))
        start = max(0,slot-capacity+1)
        for n,(i,item) in enumerate(listing[start:start+capacity]):
            row = y+119+22*n
            if i == -1:
                self.fill(CODE_INSET, x,row,width,21)
                self.label("⌄  " + item[0], x+8,row+2,11,CODE_FG,width=width-32)
                self.fill("#30363d",x+width-27,row+3,20,15,7)
                self.label(str(item[1]),x+width-17-self.text_width(str(item[1]),10)/2,row+3,10,CODE_FG,width=17)
                continue
            path,state,staged = item["path"],item["state"],item.get("staged",False)
            if i==selected: self.fill(CODE_LIST_SELECTION,x+1,row,width-3,21)
            self.code_file_icon(path.split("/")[-1],x+7,row+3)
            self.label(path.split("/")[-1],x+25,row+2,11,CODE_FG,width=width-69)
            self.label(state,x+width-18,row+2,11, "#ff7b72" if state=="D" else "#d29922" if state=="M" else "#7ee787",width=15)
            self.label("−" if staged else "+",x+width-43,row+1,14,CODE_FG,width=16)
            self._nb_hit((x,row,width-48,21),"explorer:" + ("scm-index" if staged else "source-control"),"Diff: "+path,path=path)
            self._nb_hit((x+width-48,row,25,21),"explorer:scm-" + ("unstage" if staged else "stage"),"Убрать из индекса" if staged else "Подготовить",path=path)
        if focus == "scm-menu" and 0<=selected<len(changes):
            it=changes[selected]; staged=it.get("staged",False)
            top=y+max(56,min(height-51,119+(slot-start+1)*22))
            self.fill(CODE_BORDER,x+9,top,width-18,28,3)
            self.fill("#1f2937",x+10,top+1,width-20,26,2)
            self.label("Unstage Changes" if staged else "Stage Changes",x+18,top+6,11,CODE_FG,width=width-32)
            self._nb_hit((x+9,top,width-18,28),"explorer:scm-" + ("unstage" if staged else "stage"),"Применить к выбранному файлу",path=it["path"])
        if not changes and height>187:
            self.label("Рабочая копия чиста",x+10,y+146,11,CODE_MUTED,width=width-21)

    def code_working_diff(self, source, x, y, width, height, tab_h):
        idx, rows = source.get("selected", -1), source.get("changes", [])
        if not 0 <= idx < len(rows):
            return False
        change = rows[idx]
        path = change["path"]
        self.fill(CODE_BG, x, y, width, height - 19)
        self.fill(CODE_INSET, x, y, width, tab_h)
        tab_width = min(width, max(190, self.text_width(path.split("/")[-1], 12) + 135))
        self.fill(CODE_BG, x, y, tab_width, tab_h)
        self.fill("#f78166", x, y, tab_width, 2)
        self.fill(CODE_BORDER, x + tab_width - 1, y, 1, tab_h)
        self.label(path.split("/")[-1] + (" (Index)" if change.get("staged") else " (Working Tree)"), x + 13, y + 7, 12, CODE_FG, width=tab_width - 21)
        self.label("  ›  ".join(path.split("/")), x + 12, y + tab_h + 5, 11, CODE_MUTED, width=width - 20)
        pane = width / 2
        body = y + tab_h + 24
        aligned = change.get("rows") or []
        visible = max(0, int((y + height - 40 - body) / 19))
        first = next((i for i, row in enumerate(aligned) if row["changed"]), 0)
        start = max(0, first - 2)
        for col, side, bg, ink, sign, title in (
            (x, "before", "#351b21", "#ff7b72", "−", "HEAD" if change.get("staged") else "Index"),
            (x + pane, "after", "#142b22", "#7ee787", "+", "Index" if change.get("staged") else "Working Tree"),
        ):
            self.fill(CODE_INSET, col, body, pane, 24)
            self.label(title, col + 12, body + 4, 11, CODE_MUTED, width=pane - 17)
            for i, pair in enumerate(aligned[start:start + visible]):
                row = body + 25 + i*19
                line = pair.get(side)
                tint = pair["changed"] and line is not None
                if pair["changed"]:
                    self.fill(bg if tint else CODE_INSET, col, row, pane, 19)
                if line is None:
                    continue
                self.label(str(line["number"]), col + 6, row + 2, 10, CODE_MUTED, width=29, mono=True)
                self.label(sign if tint else "", col + 29, row + 1, 11, ink, width=11)
                self.label(line["text"], col + 43, row + 1, 11, CODE_FG, width=pane - 47, mono=True)
        self.fill(CODE_BORDER, x + pane, body, 1, max(1, y + height - body - 19))
        return True

    def python_file_icon(self, x, y):
        """Two-tone Python badge at the Explorer's file-icon size."""
        self.fill("#58a6ff", x + 1, y + 1, 9, 7, 2)
        self.fill("#e3b341", x + 4, y + 7, 9, 7, 2)
        self.fill(CODE_BG, x + 6, y + 3, 1, 1)
        self.fill(CODE_BG, x + 9, y + 11, 1, 1)

    def code_welcome(self, window, x, y, w, h):
        width = min(760, w - 42)
        left = x + (w - width) / 2
        compact = h < 250
        columns = width >= 415 or compact and width >= 350
        top = y + max(10, min(61, (h - 258) / 2))
        section_y = top + (47 if compact else 75)
        start_width = min(294, width * .53) if columns else width
        row_height = 28 if compact else 42
        gap = 6
        self.fill(CODE_INSET, x, y + h - 19, w, 19)
        self.fill(CODE_BORDER, x, y + h - 19, w, 1)
        self.app_icon("code", left, top + 2, 32 if compact else 40)
        heading = left + (45 if compact else 54)
        self.label("Visual Studio Code", heading, top - 1, 22 if compact else 24, CODE_FG,
                   width=left + width - heading, bold=True)
        self.label("Папка проекта не открыта", heading + 1, top + (26 if compact else 31), 13, CODE_MUTED,
                   width=left + width - heading - 1)
        self.label("Начало", left, section_y, 14, CODE_FG, bold=True)
        first_row = section_y + 23
        for index, (glyph, title, keys) in enumerate((("folder", "Открыть папку", "Ctrl+K → Ctrl+O"),
                                                      ("history", "Открыть недавнее", "Ctrl+R"))):
            row = first_row + index * (row_height + gap)
            self.fill(CODE_BORDER, left, row, start_width, row_height, 7)
            self.fill(CODE_ROW, left + 1, row + 1, start_width - 2, row_height - 2, 6)
            self.chrome_mark(glyph, left + 9, row + (row_height - 15) / 2, 15, "#58a6ff", CODE_ROW)
            keys_size = 10 if start_width < 235 else 11
            show_keys = not self.scene.get("examMode")
            keys_width = self.text_width(keys, keys_size) + 12 if show_keys else 0
            self.label(title, left + 31, row + (row_height - 17) / 2, 11 if start_width < 235 else 13,
                       CODE_FG, width=start_width - keys_width - 41, bold=True)
            if show_keys:
                self.label(keys, left + start_width - keys_width + 3, row + (row_height - 15) / 2, keys_size,
                           CODE_MUTED, width=keys_width - 9)
        recent_x = left + start_width + 25 if columns else left
        recent_y = section_y if columns else first_row + 2 * (row_height + gap) + 9
        recent_width = left + width - recent_x
        recent = (self.scene.get("circleProject") or {}).get("recentProjects", ())
        self.label("Недавние проекты", recent_x, recent_y, 14, CODE_FG, width=recent_width, bold=True)
        row_top = recent_y + 23
        item_height = 29 if compact else 37
        capacity = max(0, int((y + h - 23 - row_top) / item_height))
        for index, item in enumerate(recent[:min(5, capacity)]):
            row = row_top + index * item_height
            self.fill(CODE_BORDER, recent_x, row + item_height - 1, recent_width, 1)
            self.chrome_mark("folder", recent_x + 2, row + (item_height - 14) / 2, 14, CODE_MUTED, CODE_BG)
            self.label(item["title"], recent_x + 23, row + (1 if compact else 4), 12, "#58a6ff",
                       width=recent_width - 25, bold=True)
            path = item["path"]
            if path.startswith("/home/student/"):
                path = "~" + path[len("/home/student"):]
            self.label(path, recent_x + 23, row + (14 if compact else 19), 9 if compact else 11,
                       CODE_MUTED, width=recent_width - 25)
        if not recent and capacity:
            self.label("Список пока пуст", recent_x, row_top + 5, 12, CODE_MUTED, width=recent_width)
        focus = window.get("focus")
        if focus in ("quick-open", "palette"):
            self.editor_picker(window, x, y, w, h, "Палитра команд" if focus == "palette" else "Открыть файл")

    def code_pane_tab(self, tab, x, y, w, h, focused):
        background = CODE_ROW if focused else CODE_INSET
        self.fill(background, x, y, w - 1, h)
        self.fill(CODE_BORDER, x, y + h - 1, w - 1, 1)
        if focused:
            self.fill("#58a6ff", x, y, w - 1, 2)
        title = tab.get("title", "")
        self.code_file_icon(title, x + 11, y + (h - 16) / 2)
        self.label(title, x + 33, y + (h - 17) / 2, 12, CODE_FG if focused else CODE_MUTED,
                   width=w - 46, bold=focused)

    def code_find_bar(self, window, left, top, pane):
        """Use the breadcrumb row so that both tabs and all matches stay visible."""
        query = window.get("input") or ""
        status = window.get("status") or ""
        missing = status == "Совпадений нет"
        result = status.removeprefix("Совпадение ") if query and (missing or status.startswith("Совпадение ")) else ""
        # Reserve a steady column as the search switches from a count to a miss.
        # On narrow split panes the tab still shows the full active file name.
        width = min(pane - 12, 410)
        x = left + pane - 6 - width
        legend = 51 if width >= 300 else 0
        report = 113
        field = width - legend - report
        if legend:
            self.label("Найти", x, top + 5, 12, CODE_FG, width=legend - 6)
        x += legend
        self.fill(CODE_FOCUS, x, top + 2, field, 23, 3)
        self.fill(CODE_INSET, x + 1, top + 3, field - 2, 21, 2)
        self.field(query, window, x + 6, top + 4, field - 12, 13, CODE_FG, mono=False)
        if result:
            self.label(result, x + field + 8, top + 5, 11, "#ff7b72" if missing else CODE_FG, width=report - 8)
        elif not query and not legend:
            self.label("Найти", x + field + 8, top + 5, 11, CODE_FG, width=report - 8)
        return width + 6

    def code(self, window, x, y, w, h):
        # Only an immersive, comfortably wide editor gets the desktop-style
        # title bar. The editor embedded in lessons keeps its compact chrome.
        wide = self.presentation_app == "code" and w >= 870
        rail, tab_h, line_h = (48, 34, 20) if wide else (35, 28, 22)
        self.fill(CODE_BG, x, y, w, h)
        # Only the dedicated file lessons supply the native status bar.
        # Other appearances of Code on the desktop keep their own chrome.
        native_status = bool(self.scene.get("_nativeEditorStatus") and window.get("active"))
        status_height = 0 if native_status else 19
        if wide:
            self.app_icon("code", x + 9, y + 7, 16)
            self.label("File  Edit  Selection  View  Go  Run  Terminal  Help", x + 35, y + 6, 12, CODE_FG, width=385)
            box_w = min(380, w * .34)
            box_x = x + (w - box_w) / 2 + 65
            self.fill(CODE_ROW, box_x, y + 4, box_w, 21, 5)
            title = "Visual Studio Code" if window.get("url") == "welcome" else window.get("projectName") or "Visual Studio Code"
            self.label("⌕   " + title,
                       box_x + 11, y + 6, 11, CODE_MUTED, width=box_w - 22)
            if window.get("url") != "welcome":
                self.editor_hit(window, (box_x, y + 4, box_w, 21), "file-search", "Быстрый поиск файла · Ctrl+P")
            self.label("−      □      ×", x + w - 92, y + 5, 12, CODE_MUTED)
            self.fill(CODE_BORDER, x, y + 28, w, 1)
            y, h = y + 29, h - 29
        if window.get("url") == "welcome":
            self.code_welcome(window, x, y, w, h)
            return
        split = window.get("split", False)
        other = window.get("otherTab") or {}
        paired_files = window.get("comparisonSplit")
        self.fill(CODE_BG, x, y, rail, max(1, h - status_height))
        self.fill(CODE_BORDER, x + rail - 1, y, 1, h - status_height)
        step = 44 if wide else 33
        for i, icon in enumerate(("files", "search", "branch", "terminal", "extensions", "editors")):
            if y + 28 + i * step >= y + h - status_height:
                break
            active_icon = {"explorer": 0, "project-search": 1, "changes": 2, "extensions": 4}.get(window.get("view"), 0)
            if i == active_icon and window.get("sidebar", True):
                self.fill(CODE_FG if wide else "#f78166", x, y + i * step, 2, step - 1)
            color = CODE_FG if i == active_icon else CODE_MUTED
            if i == 2:
                size = 20 if wide else 17
                self.workbench_mark("branch", x + (rail - size) / 2, y + i * step + (step - size) / 2, size, color)
                changes=window.get("sourceControl")
                count=(len({c["path"] for c in changes.get("changes",[])}) if changes is not None else len(window.get("changedFiles", [])))
                if count:
                    badge=str(min(count,99));bx=x+rail-21;by=y+(i+1)*step-18
                    self.fill("#1f6feb",bx,by,17,16,8)
                    self.label(badge,bx+(17-self.text_width(badge,10))/2,by+1,10,"#ffffff",width=15)
                self._nb_hit((x,y+i*step,rail,step),"explorer:scm-open","Source Control · Git")
            else:
                size = 20 if wide else 17
                self.workbench_mark(icon, x + (rail - size) / 2,
                                    y + i * step + (step - size) / 2, size, color)
                actions = {0: ("explorer", "Проводник файлов"), 1: ("search", "Поиск по проекту"),
                           3: ("terminal", "Показать или скрыть терминал"), 4: ("extensions", "Расширения"),
                           5: ("editors", "Открытые редакторы")}
                action, title = actions[i]
                self.editor_hit(window, (x, y + i * step, rail, step), action, title)
        show_tree = window.get("explorerActions") and window.get("focus") in ("explorer", "file-name", "project-search", "project-results")
        sidebar = (min(225,int(w*.24)) if wide else min(155,int(w*.36))) if window.get("sidebar",True) and (w>450 or show_tree and w>275) else 0
        if sidebar:
            self.fill(CODE_INSET, x + rail, y, sidebar, h - status_height)
            self.fill(CODE_BORDER, x + rail - 1 + sidebar, y, 1, h - status_height)
            self.label({"extensions": "РАСШИРЕНИЯ", "project-search": "ПОИСК", "changes": "SOURCE CONTROL"}.get(
                window.get("view"), "ПРОВОДНИК"), x + rail + 12, y + 10, 10, CODE_FG)
            if wide:
                self.label("···", x + rail + sidebar - 23, y + 8, 14, CODE_MUTED)
            view = window.get("view", "explorer")
            tabs = window.get("tabs", [])
            if view == "changes":
                shown = window.get("changedFiles", [])
                if not shown:
                    shown = ["Изменений нет"]
            elif view == "extensions":
                shown = ["Python", "Pylance"]
            else:
                shown = window.get("projectFiles", [])
            if view == "changes" and window.get("sourceControl") is not None:
                self.code_source_control(window["sourceControl"], x + rail, y, sidebar, h)
            elif view == "explorer" and window.get("explorerActions"):
                self.working_explorer(window,x+rail,y,sidebar,h)
            elif view == "project-search":
                self.editor_search_sidebar(window, x + rail, y, sidebar, h)
            else:
                project = window.get("projectName", "")
                self.label(("⌄  " + project.upper()) if view == "explorer" and project else "",
                           x + rail + 9, y + 35, 10, CODE_FG, bold=True, width=sidebar - 14)
                if window.get("focus") in ("explorer", "file-name") and view == "explorer":
                    entries = window.get("entries", [])
                    selected = window.get("item", -1)
                    visible = max(1, int((h-92)/22))
                    first = max(0, selected-visible+1)
                    expanded = set(window.get("expandedFolders", ()))
                    for idx, entry in enumerate(entries[first:first+visible], first):
                        row_y = y + 55 + 22*(idx-first)
                        if idx == selected:
                            self.fill(CODE_LIST_SELECTION, x+rail+1, row_y, sidebar-3, 22)
                        depth = entry.get("path","").count("/") - window.get("projectRootDepth", 3) - 1
                        left = x+rail+8+13*max(0,depth)
                        folder = entry.get("kind") == "folder"
                        if folder:
                            self.label("⌄" if entry["path"] in expanded else "›", left, row_y+2, 12, CODE_MUTED)
                        else:
                            self.code_file_icon(entry.get("title", ""), left, row_y+3)
                        left += 15
                        width = max(2, x+rail+sidebar-left-4)
                        if idx == selected and window.get("focus") == "file-name":
                            self.fill(CODE_BG, left-2, row_y+1, width, 20, 2)
                            self.field(window.get("input",""), window, left, row_y+2, width-3, 12,
                                       CODE_FG, mono=False, caret_color=CODE_FG)
                        else:
                            self.label(entry.get("title",""), left, row_y+2, 12, CODE_FG, width=width)
                    shown = []
                for i, name in enumerate(shown):
                    if y + 80 + 22 * i >= y + h - status_height + 1:
                        break
                    if view == "explorer" and name == window.get("projectRelative"):
                        self.fill(CODE_LIST_SELECTION, x + rail, y + 55 + 22 * i, sidebar - 2, 22)
                    left = x + rail + 14
                    if view == "explorer" and name.lower().endswith(".py"):
                        self.python_file_icon(left, y + 57 + 22 * i)
                        left += 17
                    self.label(name, left, y + 57 + 22 * i, 12,
                               CODE_FG if name == window.get("projectRelative") else CODE_MUTED,
                               width=x + rail + sidebar - left - 4)
        editor_x = x + rail + sidebar
        secondary_width = min(200, int(w * .23)) if window.get("secondarySidebar") and (not paired_files or w >= 1050) else 0
        editor_w = w - rail - sidebar - secondary_width
        if secondary_width:
            right = x + w - secondary_width
            self.fill(CODE_INSET, right, y, secondary_width, h - status_height)
            self.fill(CODE_BORDER, right, y, 1, h - status_height)
            self.label("ДОПОЛНИТЕЛЬНАЯ ПАНЕЛЬ", right + 9, y + 10, 10, CODE_MUTED,
                       bold=True, width=secondary_width - 18)
        if window.get("focus") in ("changes", "scm-message", "scm-menu") and self.code_working_diff(
                window.get("sourceControl") or {}, editor_x, y, editor_w, h, tab_h):
            if native_status:
                return
            self.fill(CODE_INSET, x, y + h - status_height, w, 19)
            self.label("Git · " + self.scene.get("terminal",{}).get("branch","main"), x + 9, y + h - 17, 10, CODE_MUTED)
            return
        self.fill(CODE_INSET, editor_x, y, editor_w, tab_h)
        self.fill(CODE_BORDER, editor_x, y + tab_h - 1, editor_w, 1)
        tabs = window.get("tabs", [])
        active_index = min(max(0, window.get("activeTab", 0)), max(0, len(tabs) - 1))
        pane = editor_w / 2 if split else editor_w
        current = editor_x + (pane if split and window.get("group") == 1 else 0)
        inactive = editor_x if current != editor_x else editor_x + pane
        if paired_files:
            focused = window.get("active") and window.get("focus") == "body"
            self.code_pane_tab(tabs[active_index] if tabs else {}, current, y, pane, tab_h, focused)
            self.code_pane_tab(other, inactive, y, pane, tab_h, False)
        requested_tabs = [
            max(88, ceil(self.text_width(tab.get("title", ""), 12)) + 34
                + (17 if tab.get("title", "").lower().endswith((".py", ".ipynb")) else 0))
            for tab in (() if paired_files else tabs)]
        first_tab, widths = fit_code_tabs(requested_tabs, editor_w, active_index)
        visible_tabs = tabs[first_tab:first_tab + len(widths)]
        left = editor_x + (18 if first_tab else 0)
        if first_tab:
            self.label("‹", editor_x + 6, y + 5, 15, "#c6ccd4")
            self.editor_hit(window, (editor_x, y, 18, tab_h), "tab", "Предыдущая открытая вкладка", first_tab - 1)
        if not paired_files and first_tab + len(widths) < len(tabs):
            self.label("›", editor_x + editor_w - 16, y + 5, 15, "#c6ccd4")
            self.editor_hit(window, (editor_x + editor_w - 18, y, 18, tab_h), "tab",
                            "Следующая открытая вкладка", first_tab + len(widths))
        for i, (tab, tab_width) in enumerate(zip(visible_tabs, widths)):
            active = first_tab + i == active_index
            self.fill(CODE_BG if active else CODE_INSET, left, y, tab_width - 1, tab_h)
            self.fill(CODE_BORDER, left + tab_width - 1, y, 1, tab_h)
            if active:
                self.fill("#f78166", left, y, tab_width - 2, 2)
            tab_title = tab.get("title", "")
            text_x = left + 9
            if tab_title.lower().endswith((".py", ".ipynb")):
                self.code_file_icon(tab_title, text_x, y + (9 if wide else 6))
                text_x += 17
            self.label(tab_title, text_x, y + (8 if wide else 7), 12, CODE_FG if active else CODE_MUTED,
                       width=left + tab_width - text_x - 21)
            close_area = 23 if len(tabs) > 1 and tab_width > 59 else 0
            if close_area or tab.get("modified"):
                self.label("●" if tab.get("modified") else "×", left + tab_width - 18,
                           y + (7 if wide else 5), 12, CODE_MUTED)
            self.editor_hit(window, (left, y, tab_width - close_area, tab_h), "tab", tab_title, first_tab + i)
            if close_area:
                self.editor_hit(window, (left + tab_width - close_area, y, close_area, tab_h), "close",
                                "Закрыть «" + tab_title + "»", first_tab + i)
            left += tab_width
        name = tabs[active_index]["title"] if tabs else ""
        inline_find = (native_status and window.get("focus") == "find"
                       and not window.get("notebook") and pane >= 214)
        body_top = tab_h + 29
        bottom = h * .54 if window.get("panel") else h - status_height
        lines_visible = max(1, int((bottom - body_top) / line_h))
        if window.get("active"):
            self._code_diagnostics_visible = []
            self._code_issue_visible = None
        def document(path, body, left, active, syntax, notebook):
            if notebook:
                self.notebook_page(window, notebook, path, left, y + tab_h, pane,
                                   (h * .54 if window.get("panel") else h - status_height - 1) - tab_h, active)
                return
            reserved = self.code_find_bar(window, left, y + tab_h, pane) if inline_find and active else 0
            if pane - reserved >= 80:
                self.label("  ›  ".join(path.split("/")), left + 12, y + tab_h + 5, 11, CODE_MUTED,
                           width=pane - 22 - reserved)
            cursor = window.get("bodyCursor", 0) if active else 0
            encoded_body = body.encode("utf-16-le")
            line_num = encoded_body[:cursor * 2].decode("utf-16-le", "ignore").count("\n")
            issue = (window.get("fieldPage") or {}).get("activeIssue") if active and window.get("active") else None
            pos = issue.get("position") if isinstance(issue, dict) else None
            issue_line = (encoded_body[:pos * 2].decode("utf-16-le", "ignore").count("\n")
                          if isinstance(pos, int) and 0 <= pos <= self.units(body) else -1)
            issue_height = 48 if issue_line >= 0 else 0
            # Reserve space within the viewport while keeping the insertion
            # caret above the embedded message and later code below it.
            visible_count = max(1, int((bottom - body_top - issue_height) / line_h))
            first = max(0, line_num - visible_count + 1)
            offset = 0
            field = dict(window, cursor=cursor, anchor=window.get("bodyAnchor", cursor) if active else cursor)
            lines = body.split("\n")
            for i, raw in enumerate(lines):
                line_break = 1 if i + 1 < len(lines) else 0
                line = raw
                if line_break and raw.endswith("\r"):
                    line_break = 2
                    line = raw[:-1]
                ly = y + body_top + (i - first) * line_h + (issue_height if issue_line >= first and i > issue_line else 0)
                if ly + line_h > y + bottom:
                    break
                if i >= first:
                    if i == line_num and active:
                        self.fill(CODE_ROW, left, ly - 2, pane, line_h)
                    self.label(str(i + 1).rjust(2), left + 9, ly, 11,
                               CODE_FG if active and i == line_num else CODE_LINE_NO, mono=True)
                    focused = active and (window.get("focus") == "body" or field["cursor"] != field["anchor"])
                    text_x, text_width = left + 43, pane - 56
                    self.field(line, field, text_x, ly, text_width, 14, CODE_FG, offset=offset,
                               line_break=line_break, syntax=syntax, selection_color=CODE_SELECTION, caret_color=CODE_FOCUS,
                               focused=focused)
                    # Diagnostics are UTF-16 insertion points, not character spans.
                    # Shape against the same font and horizontal offset as the editor.
                    positions = ((window.get("fieldPage") or {}).get("diagnostics") or ()) if active and window.get("active") else ()
                    local = [pos for pos in positions if isinstance(pos, int) and offset <= pos <= offset + self.units(line)]
                    if local and text_width > 0:
                        layout = self.text_layout(line, 14, mono=True)
                        encoded = line.encode("utf-16-le")
                        def edge(pos):
                            prefix = encoded[:max(0, pos - offset) * 2].decode("utf-16-le", "ignore")
                            return layout.get_cursor_pos(len(prefix.encode("utf-8")))[0].x / Pango.SCALE
                        shift = max(0, edge(cursor) - text_width + 3) if focused and offset <= cursor <= offset + self.units(line) else 0
                        self.snapshot.push_clip(self.rect(text_x, ly, text_width, line_h))
                        for pos in local:
                            px = text_x + edge(pos) - shift
                            if text_x - 4 <= px <= text_x + text_width + 4:
                                color = "#c5352b" if self.light_theme else "#f48771"
                                # At line end underline the preceding characters;
                                # elsewhere leave the insertion caret unobstructed.
                                if pos == offset + self.units(line) and line:
                                    self.fill(color, px - 7, ly + line_h - 3, 3, 1.5)
                                    self.fill(color, px - 3, ly + line_h - 3, 2, 1.5)
                                else:
                                    self.fill(color, px - 4, ly + line_h - 3, 3, 1.5)
                                    self.fill(color, px + 2, ly + line_h - 3, 3, 1.5)
                                self._code_diagnostics_visible.append((pos, i, px, ly, line_h))
                        self.snapshot.pop()
                    if i == issue_line and issue_height:
                        panel_y = ly + line_h
                        red = "#b42318" if self.light_theme else "#f48771"
                        header = "#fce8e7" if self.light_theme else "#382225"
                        ink = "#651b16" if self.light_theme else "#f6d5d0"
                        self.fill(red, left, panel_y, pane, 1)
                        self.fill(header, left, panel_y + 1, pane, 21)
                        self.fill(CODE_BG, left, panel_y + 22, pane, issue_height - 23)
                        self.fill(red, left, panel_y + issue_height - 1, pane, 1)
                        title = str(issue.get("file") or path.rsplit("/", 1)[-1])
                        number, total = issue.get("number"), issue.get("total")
                        if isinstance(number, int) and isinstance(total, int) and total > 0:
                            title += f"  ·  {number} из {total}"
                        self.label("×", left + 10, panel_y + 2, 13, red, bold=True)
                        self.label(title, left + 27, panel_y + 4, 11, ink, width=max(0, pane - 38))
                        self.label(str(issue.get("message") or ""), left + 12, panel_y + 26, 12,
                                   CODE_FG, width=max(0, pane - 24))
                        self._code_issue_visible = {"position": pos, "line": i, "caret_y": ly,
                                                    "x": left, "y": panel_y, "width": pane,
                                                    "height": issue_height, "bottom": y + bottom}
                offset += self.units(line) + line_break
        document(window.get("projectRelative") or name, window.get("body", ""), current, True, window.get("syntax", ()), window.get("notebook"))
        if split:
            filename = "/".join(other.get("url", "").rsplit("/", 2)[-2:]) if paired_files else other.get("title", "")
            document(filename, other.get("body", ""), inactive, False, other.get("syntax", ()), other.get("notebook"))
            rule_top = 0 if paired_files else tab_h + 1
            self.fill(CODE_BORDER, editor_x + pane, y + rule_top, 1, max(1, bottom - rule_top))
        if window.get("panel"):
            panel_top = y if window.get("panelMaximized") else y + h * .54
            panel_height = y + h - status_height - panel_top
            self.fill(CODE_INSET, editor_x, panel_top, editor_w, panel_height)
            if self.scene.get("diagnosticWorkspace") and window.get("focus") != "terminal":
                self.label("ПРОБЛЕМЫ" if self.scene.get("examMode") else "ПРОБЛЕМЫ · F8",
                           editor_x + 10, panel_top + 6, 10, "#f3cc73", bold=True)
                problems = [item["title"] for item in window.get("entries", ()) if item.get("kind") == "problem"]
                if window.get("focus") != "code-quick-fix":
                    self.label(problems[0] if problems else "Нет диагностик", editor_x + 10, panel_top + 26, 11, "#d1dceb", width=editor_w-20)
            else:
                self.editor_terminal(window, editor_x, panel_top, editor_w, panel_height)
        focus = window.get("focus", "editor")
        if focus == "code-quick-fix":
            choices = [item.get("title", "") for item in window.get("entries", ())]
            pw = min(w - 24, 480)
            px, py = x + (w - pw) / 2, y + 37
            self.fill(CODE_ROW, px, py, pw, 110, 7)
            self.label("Быстрые исправления", px + 10, py + 8, 13, "#eef1f8", width=pw - 20, bold=True)
            for index, title in enumerate(choices):
                row = py + 32 + 23 * index
                if index == window.get("optionIndex"):
                    self.fill(CODE_SELECTION, px + 5, row - 2, pw - 10, 22, 4)
                self.label(title, px + 10, row, 12, "#eef1f8", width=pw - 20)
            if not self.scene.get("examMode"):
                self.label("↑↓ — выбрать   Enter — применить   Esc — закрыть", px + 10, py + 84, 10, "#b4bfcd", width=pw-20)
        elif focus in ("symbol-references", "symbol-rename") or focus == "project-results" and not sidebar:
            search_results = focus == "project-results"
            references = focus == "symbol-references" or search_results
            choices = [item.get("title", "") for item in window.get("entries", [])] if references else []
            selected = min(max(0, window.get("optionIndex", 0)), max(0, len(choices) - 1))
            visible = min(6, len(choices), max(1, int((h - 100) / 25)))
            first = max(0, selected - visible + 1)
            pw = min(620, w - 24)
            px = x + (w - pw) / 2
            py = y + 34
            self.fill("#121419", px - 1, py + 2, pw + 2, 76 + visible * 25, 8)
            self.fill(CODE_ROW, px, py, pw, 76 + visible * 25, 8)
            title = (f"Поиск «{window.get('projectSearchQuery', '')}» · {len(choices)}" if search_results else
                     f"Использования · {len(choices)}" if references else "Переименовать символ")
            self.label(title, px + 12, py + 8, 13, "#eef1f8", width=pw - 24, bold=True)
            if references:
                for row, index in enumerate(range(first, min(len(choices), first + visible))):
                    iy = py + 34 + row * 25
                    if index == selected:
                        self.fill(CODE_SELECTION, px + 6, iy - 2, pw - 12, 23, 4)
                    self.label(choices[index], px + 13, iy, 12, "#eef1f8", width=pw - 26)
                if not choices:
                    self.label("Совпадений нет" if search_results else "Использования не найдены", px + 12, py + 32, 11, "#b4bfcd", width=pw - 24)
                tip = "↑↓ — выбрать   Enter — открыть   Esc — закрыть"
            else:
                self.fill(CODE_INSET, px + 7, py + 28, pw - 14, 22, 4)
                self.field(window.get("input", ""), window, px + 12, py + 30, pw - 24, 13, "#eef1f8")
                tip = "Enter — переименовать   Esc — отменить"
            if not self.scene.get("examMode"):
                self.label(tip, px + 12, py + 55 + visible * 25, 10, "#b4bfcd", width=pw - 24)
        elif focus in ("palette", "clone-url", "quick-open", "symbols", "find", "replace-find", "replace-with", "goto-line") or focus == "project-search" and not sidebar:
            titles = {"palette": "Палитра команд", "clone-url": "Git: Clone · HTTPS-ссылка (учебная копия)", "quick-open": "Открыть файл", "symbols": "Символы файла",
                      "find": "Найти", "replace-find": "Найти для замены", "replace-with": "Заменить на",
                      "project-search": "Поиск по проекту", "goto-line": "Перейти к строке"}
            if not inline_find:
                self.editor_picker(window, x, y, w, h, titles[focus])
        if native_status:
            return
        self.fill(CODE_BG, x, y + h - 19, w, 19)
        self.fill(CODE_BORDER, x, y + h - 19, w, 1)
        right = min(286, max(110, w * .56))
        left_end = self.code_status_marks(x, y + h - 19, w - right)
        notice = window.get("terminalNotice")
        if notice and focus == "body" and not window.get("panel") and w > 280:
            tw = min(w - 25, self.text_width(notice, 12) + 42)
            tx, ty = x + w - tw - 11, y + h - 66
            self.fill("#455462", tx, ty, tw, 36, 5)
            self.fill("#27323c", tx + 1, ty + 1, tw - 2, 34, 4)
            self.label("✓", tx + 10, ty + 7, 14, "#93d4b0")
            self.label(notice, tx + 30, ty + 8, 12, "#e1e9ef", width=tw-38)
        elif notice and x + w - right - left_end > 58:
            self.label(notice, left_end, y + h - 17, 11, "#accfae", width=x + w - right - left_end - 6)
        before = window.get("body", "").encode("utf-16-le")[:window.get("bodyCursor", 0) * 2].decode("utf-16-le", "ignore")
        line, col = before.count("\n") + 1, self.units(before.rsplit("\n", 1)[-1]) + 1
        support = "Python" if name.lower().endswith(".py") else "Текст"
        status = f"Стр {line}, стлб {col}    UTF-8    {support}    {self.scene.get('layout', 'EN')}"
        if window.get("notebook"):
            nb = window["notebook"]
            mode = "Фокус вне блокнота" if window.get("focus") != "body" else "Редактирование" if nb["editing"] else "Выбор ячеек"
            status = f"Ячейка {nb['selected']+1}/{len(nb['cells'])}   ·   {mode}"
        self.label(status, x + w - right, y + h - 17, 11, CODE_STATUS, width=right - 6)
