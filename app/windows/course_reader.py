"""Windows desktop reader. Only course_runner may execute a submission."""

import builtins
import io
import keyword
import tokenize
import os
from pathlib import Path
import random
import re
import sys
import tkinter as tk
from concurrent.futures import ThreadPoolExecutor
from tkinter import ttk, messagebox

BASE = Path(__file__).resolve().parent
sys.path.insert(0, str(BASE))
from course_data import CourseProgress, MAX_CODE, grade_answer, load_course
from course_runner import run_code

PAPER, INK, DARK = "#ffffff", "#222222", "#222222"
EDGE, CODE, BLUE, GREEN = "#dce0e3", "#f2f3f5", "#346bcb", "#348c3c"


class Reader:
    def __init__(self, root):
        self.root = root
        root.title("Набирашка · От словаря к dataclass")
        self.scale = max(1, round(root.winfo_fpixels("1i") / 96, 2))
        px = self.px
        root.geometry(
            f"{min(px(1140),root.winfo_screenwidth()-32)}x{min(px(710),root.winfo_screenheight()-100)}"
        )
        root.minsize(
            min(px(640), root.winfo_screenwidth() - 32), min(px(480), root.winfo_screenheight() - 100)
        )
        root.protocol("WM_DELETE_WINDOW", self.close)
        self.pool = ThreadPoolExecutor(max_workers=1)
        self.job = self.editor = self.timer = None
        self.progress = CourseProgress()
        if self.progress.error:
            raise ValueError(self.progress.error)
        self.steps, self.lessons, self.groups, self.offsets = [], [], {}, []
        for mi, module in enumerate(load_course()["modules"], 1):
            self.groups[len(self.lessons)] = f"{mi}  {module['title']}"
            for li, lesson in enumerate(module["lessons"], 1):
                self.lessons.append(f"{mi}.{li}  {lesson['title']}")
                self.offsets.append(len(self.steps))
                self.steps.extend(lesson["steps"])
        style = ttk.Style()
        style.theme_use("clam")
        style.configure(
            "Vertical.TScrollbar",
            arrowsize=px(12),
            troughcolor=PAPER,
            background="#c4c9cc",
            borderwidth=0,
            relief="flat",
        )
        style.configure(
            "TButton",
            font=self.font(15),
            foreground=INK,
            background=PAPER,
            bordercolor=EDGE,
            lightcolor=PAPER,
            darkcolor=PAPER,
            padding=(px(11), px(7)),
        )
        style.map("TButton", background=[("active", CODE)], bordercolor=[("focus", BLUE)])
        style.configure(
            "Go.TButton",
            foreground=PAPER,
            background=GREEN,
            bordercolor=GREEN,
            darkcolor=GREEN,
            lightcolor=GREEN,
            padding=(px(18), px(7)),
        )
        style.map("Go.TButton", background=[("active", "#267331")], bordercolor=[("focus", BLUE)])
        self.bar = tk.Frame(root, bg=DARK, height=px(50))
        self.bar.pack(fill="x")
        self.bar.pack_propagate(False)
        self.link(self.bar, "› NABIRASHKA_", self.catalog, 20, True).pack(side="left", padx=px(16))
        self.track = tk.Frame(self.bar, bg=DARK)
        self.track.pack(side="left", padx=px(12))
        self.side, self.menu = self.scroller(root, DARK)
        self.side.configure(width=px(234))
        self.side.pack_propagate(False)
        self.main = tk.Frame(root, bg=PAPER)
        self.main.pack(fill="both", expand=True)
        self.head = tk.Frame(self.main, bg=PAPER)
        self.head.pack(fill="x")
        self.commands = tk.Frame(self.main, bg=PAPER, padx=px(14), pady=px(7))
        self.commands.pack(side="bottom", fill="x")
        self.rule(self.main, "bottom")
        self.viewport, self.doc = self.scroller(self.main, PAPER)
        self.viewport.pack(fill="both", expand=True)
        self.scroll = self.doc.master
        self.compact = None
        root.bind("<Configure>", self.layout)
        root.bind_all("<MouseWheel>", self.wheel)
        root.bind("<Control-Return>", lambda e: self.submit())
        root.bind("<Control-Shift-Return>", lambda e: self.submit(False))
        root.bind("<Alt-Left>", lambda e: self.show(self.index - 1))
        root.bind("<Alt-Right>", lambda e: self.show(self.index + 1))
        root.bind("<Control-m>", lambda e: self.catalog())
        for key, delta in (("Prior", -1), ("Next", 1)):
            root.bind("<" + key + ">", lambda e, n=delta: self.page(e, n))
        self.index = next((i for i, s in enumerate(self.steps) if s["id"] == self.progress.current), 0)
        self.item = self.steps[self.index]
        self.in_catalog = False
        self.show(self.index)

    def font(self, size=16, bold=False, mono=False):
        return ("Consolas" if mono else "Segoe UI", -self.px(size), "bold" if bold else "normal")

    def px(self, value):
        return round(self.scale * value)

    def rule(self, parent, side="top"):
        tk.Frame(parent, height=1, bg=EDGE).pack(side=side, fill="x")

    def scroller(self, parent, color):
        frame = tk.Frame(parent, bg=color)
        canvas = tk.Canvas(frame, width=1, height=1, highlightthickness=0, bg=color)
        bar = ttk.Scrollbar(frame, command=canvas.yview)

        def adjust(first, last):
            bar.set(first, last)
            if float(first) <= 0 and float(last) >= 1:
                bar.pack_forget()
            elif not bar.winfo_manager():
                bar.pack(side="right", fill="y", before=canvas)

        canvas.config(yscrollcommand=adjust)
        canvas.pack(fill="both", expand=True)
        content = tk.Frame(canvas, bg=color)
        slot = canvas.create_window(0, 0, anchor="n", window=content)

        def resize(e):
            width = e.width if color == DARK else min(self.px(840), max(1, e.width - self.px(48)))
            canvas.coords(slot, e.width // 2, 0)
            canvas.itemconfigure(slot, width=width)

        canvas.bind("<Configure>", resize)
        content.bind(
            "<Configure>", lambda e: canvas.config(scrollregion=(0, 0, canvas.winfo_width(), e.height))
        )
        return frame, content

    def wheel(self, event):
        if isinstance(event.widget, ttk.Combobox):
            return
        canvas = self.menu.master if str(event.widget).startswith(str(self.side) + ".") else self.scroll
        height = max(1, canvas.winfo_height())
        fraction = canvas.yview()
        if fraction:
            amount = event.delta / 120 if sys.platform == "win32" else event.delta
            canvas.yview_moveto(fraction[0] - amount * self.px(64) * (fraction[1] - fraction[0]) / height)

    def page(self, event, delta):
        if event.widget not in (self.input, self.editor):
            self.scroll.yview_scroll(delta, "pages")

    def reveal(self, widget, canvas=None):
        if not widget.winfo_exists():
            return
        canvas = canvas or self.scroll
        y = widget.winfo_rooty() - canvas.winfo_rooty()
        end = y + widget.winfo_height() + self.px(10)
        height = canvas.winfo_height()
        if y < 0 or end > height:
            offset = y - self.px(10) if y < 0 or widget.winfo_height() >= height else end - height
            first, last = canvas.yview()
            canvas.yview_moveto(first + offset * (last - first) / max(1, height))

    def link(self, parent, text, command, size=14, bold=False, active=False):
        bg = "#393939" if active else parent["bg"]
        w = tk.Label(
            parent,
            bg=bg,
            fg=PAPER if bg != PAPER else INK,
            anchor="w",
            font=self.font(size, bold),
            text=text,
            takefocus=True,
            cursor="hand2",
            padx=self.px(9),
            pady=self.px(7),
            highlightthickness=1,
            highlightcolor="#78ade4",
            highlightbackground=bg,
            justify="left",
        )
        w.bind("<Configure>", lambda e: w.configure(wraplength=max(1, e.width - self.px(22))))
        for event in ("<Button-1>", "<Return>", "<space>"):
            w.bind(event, lambda e: command())
        w.bind("<Enter>", lambda e: w.config(bg=CODE if bg == PAPER else "#424242"))
        w.bind("<Leave>", lambda e: w.config(bg=bg))
        w.bind(
            "<FocusIn>",
            lambda e: (
                self.reveal(w, self.menu.master)
                if parent == self.menu
                else self.reveal(w) if parent == self.doc else None
            ),
        )
        return w

    def layout(self, event):
        if event.widget != self.root:
            return
        narrow = event.width < self.px(990)
        if self.compact != narrow:
            self.compact = narrow
            self.refresh()

    @staticmethod
    def clear(parent):
        for w in parent.winfo_children():
            w.destroy()

    def button(self, parent, text, action, side, primary=False):
        b = ttk.Button(
            parent, text=text, command=action, width=-1, style="Go.TButton" if primary else "TButton"
        )
        b.pack(side=side, padx=self.px(3))
        return b

    def catalog(self):
        if self.job or self.in_catalog or not self.save():
            return
        self.in_catalog = True
        self.prepare()
        self.refresh()
        self.text("От словаря к dataclass", size=30, bold=True)
        self.button(self.commands, "Продолжить", lambda: self.show(self.index), "right", True)
        for i, title in enumerate(self.lessons):
            if i in self.groups:
                self.text(self.groups[i], size=20, bold=True)
            start, end = self.offsets[i], (self.offsets + [len(self.steps)])[i + 1]
            done = sum(s["id"] in self.progress.passed for s in self.steps[start:end])
            w = self.link(
                self.doc, f"›   {title}     ·     {done} / {end-start}", lambda n=start: self.show(n), 16
            )
            w.pack(fill="x")
            self.rule(self.doc)
        self.scroll.focus_set()

    def prepare(self):
        self.editor = self.input = None
        for panel in (self.commands, self.doc):
            self.clear(panel)
        self.scroll.yview_moveto(0)
        self.doc.configure(pady=self.px(28))
        self.status = tk.Label(self.commands, bg=PAPER, fg=INK, font=self.font(13), wraplength=self.px(145))
        self.status.pack(side="left")

    def save(self):
        if self.timer:
            self.root.after_cancel(self.timer)
            self.timer = None
        if self.editor:
            draft = self.editor.get("1.0", "end-1c")
            if len(draft.encode()) > MAX_CODE:
                self.status.config(text="Черновик больше 16 КиБ. Сократите его перед сохранением.")
                return False
            self.progress.drafts[self.item["id"]] = draft
        if not self.progress.save():
            self.status.config(text=self.progress.error)
            return False
        return True

    def close(self):
        if not self.save() and not messagebox.askyesno(
            "Набирашка", "Черновик не сохранён. Выйти без сохранения?"
        ):
            return
        self.pool.shutdown(wait=False)
        self.root.destroy()

    def refresh(self):
        for panel in (self.head, self.track, self.menu):
            self.clear(panel)
        self.side.pack_forget()
        done = sum(s["id"] in self.progress.passed for s in self.steps)
        if self.in_catalog:
            return
        lesson = max(i for i, start in enumerate(self.offsets) if start <= self.index)
        start = self.offsets[lesson]
        stop = (self.offsets + [len(self.steps)])[lesson + 1]
        self.chips = []
        if not self.compact:
            self.side.pack(side="left", fill="y", before=self.main)
            self.link(self.menu, "От словаря к dataclass", self.catalog, 16, True).pack(
                fill="x", pady=self.px(9)
            )
            for i, name in enumerate(self.lessons):
                if i in self.groups:
                    label = tk.Label(
                        self.menu,
                        text=self.groups[i],
                        bg=DARK,
                        fg=PAPER,
                        font=self.font(14, True),
                        anchor="w",
                        justify="left",
                        wraplength=self.px(195),
                        padx=self.px(13),
                    )
                    label.pack(fill="x", pady=(self.px(17), self.px(6)))
                row = tk.Frame(self.menu, bg="#67c966" if lesson == i else DARK)
                row.pack(fill="x")
                link = self.link(row, name, lambda n=i: self.show(self.offsets[n]), active=i == lesson)
                link.pack(fill="x", padx=(self.px(4), 0))
                link.bind("<FocusIn>", lambda e: self.reveal(e.widget, self.menu.master))
                if lesson == i:
                    link.after_idle(lambda w=link: self.reveal(w, self.menu.master))
            for n in range(start, stop):
                step = self.steps[n]
                size = self.px(23)
                c = tk.Canvas(
                    self.track,
                    width=size,
                    height=size,
                    highlightthickness=1,
                    highlightbackground=PAPER if n == self.index else DARK,
                    highlightcolor="#7fbfff",
                    takefocus=True,
                    cursor="hand2",
                    bg=(
                        "#67c966"
                        if step["id"] in self.progress.passed
                        else "#383838" if n == self.index else "#606060"
                    ),
                )
                c.pack(side="left", padx=1)
                c.create_text(
                    size / 2 + 1,
                    size / 2 + 1,
                    text={"code": "›_", "theory": ""}.get(step["kind"], "?"),
                    fill=PAPER if n == self.index else "#202020",
                    font=self.font(14, True),
                )
                for event in ("<Button-1>", "<Return>", "<space>"):
                    c.bind(event, lambda e, n=n: self.show(n))
                self.chips.append(c)
        else:
            strip = tk.Frame(self.head, bg=CODE)
            strip.pack(fill="x")
            row = tk.Frame(strip, bg=CODE)
            row.pack(pady=self.px(3))
            self.button(row, "‹", lambda: self.show(self.index - 1), "left")
            tk.Label(
                row,
                text=f"Шаг {self.index-start+1} из {stop-start}",
                bg=CODE,
                fg=INK,
                font=self.font(16),
                padx=self.px(22),
            ).pack(side="left")
            self.button(row, "›", lambda: self.show(self.index + 1), "left")
        line = tk.Frame(self.head, bg=PAPER, padx=self.px(15), pady=self.px(13))
        line.pack(fill="x")
        if self.compact:
            self.button(line, "☰", self.catalog, "left")
        tk.Label(
            line, bg=PAPER, fg="#536070", text=f"{done} / {len(self.steps)}", font=self.font(13, mono=True)
        ).pack(side="right")
        caption = tk.Label(
            line, text=self.lessons[lesson], bg=PAPER, fg=INK, font=self.font(17), anchor="w", justify="left"
        )
        caption.pack(side="left", fill="x", expand=True)
        caption.bind("<Configure>", lambda e: caption.configure(wraplength=max(1, e.width - 6)))
        self.rule(self.head)

    def show(self, index):
        if self.job or not 0 <= index < len(self.steps) or (hasattr(self, "status") and not self.save()):
            return
        self.in_catalog = False
        self.index = index
        self.item = s = self.steps[index]
        self.progress.current = s["id"]
        self.prepare()
        self.refresh()
        self.save()
        self.prev = self.button(self.commands, "Назад", lambda: self.show(index - 1), "left")
        if not index:
            self.prev.state(["disabled"])
        kind = s["kind"]
        self.next = self.button(
            self.commands,
            "Дальше" if index + 1 < len(self.steps) else "К модулям",
            self.advance,
            "right",
            kind == "theory",
        )
        self.text(s["title"], size=31 if kind == "theory" else 24, bold=True)
        if kind == "theory":
            for b in s["blocks"]:
                self.block(b)
        else:
            self.text(s["prompt"])
            if s.get("snippet"):
                self.text(s["snippet"], code=True)
            if kind == "code":
                self.text(s["signature"], size=15)
                for key, caption in (("sample", "Пример"), ("sample_output", "Вывод")):
                    if s.get(key):
                        self.text(caption, bold=True, size=14)
                        self.text(s[key], code=True, syntax=key == "sample")
                self.fold("Подсказка", s["hint"], False)
                self.button(self.commands, "К коду", self.focus_code, "left")
                self.button(self.commands, "Запустить", lambda: self.submit(False), "left")
            self.check = self.button(self.commands, "Проверить", self.submit, "right", True)
            self.answers(s)
        self.feedback = tk.Frame(self.doc)
        self.scroll.focus_set()
        self.scroll.yview_moveto(0)

    def focus_code(self):
        self.editor.focus_set()
        self.reveal(self.editor)

    def text(self, value, *, size=16, bold=False, code=False, syntax=True, parent=None, center=False):
        parent = parent or self.doc
        bg = CODE if code else parent["bg"]
        d = tk.Text(
            parent,
            bg=bg,
            fg=INK,
            bd=0,
            highlightthickness=0,
            font=self.font(15 if code else size, bold, code),
            height=1,
            width=1,
            wrap="char" if code else "word",
            takefocus=code,
            padx=self.px(13 if code else 0),
            pady=self.px(9 if code else 0),
            spacing1=self.px(2),
            spacing2=self.px(5),
            spacing3=self.px(2),
            cursor="xterm",
        )
        if code:
            d.insert("1.0", value)
            if syntax:
                self.highlight(d)
        else:
            d.tag_configure("inline", font=self.font(size, False, True), background=CODE)
            d.tag_configure("strong", font=self.font(size, True))
            for piece in re.split(r"(`[^`\n]+`|\*\*[^*\n]+\*\*)", value):
                if piece.startswith(chr(96)) and piece.endswith(chr(96)) and len(piece) > 1:
                    d.insert("end", piece[1:-1], "inline")
                elif piece.startswith("**") and piece.endswith("**") and len(piece) > 4:
                    d.insert("end", piece[2:-2], "strong")
                else:
                    d.insert("end", piece)
        if center:
            d.tag_configure("center", justify="center")
            d.tag_add("center", "1.0", "end")
        d.config(state="disabled")
        d.pack(fill="x", pady=(0, self.px(12)))

        def fit(e):
            if getattr(d, "last_width", None) == e.width:
                return
            d.last_width = e.width
            # Include soft wraps, even below the viewport.
            lines = int(d.tk.call(d, "count", "-update", "-displaylines", "1.0", "end"))
            d.config(height=max(1, lines))
            d.yview_moveto(0)

        d.bind("<Configure>", fit)

        def select(e):
            d.tag_add("sel", "1.0", "end-1c")
            return "break"

        d.bind("<Control-a>", select)
        d.bind("<Tab>", lambda e: (d.tk_focusNext().focus_set(), "break")[1])
        d.bind("<FocusIn>", lambda e: self.reveal(d))
        d.bind("<MouseWheel>", lambda e: (self.wheel(e), "break")[1])
        return d

    @staticmethod
    def highlight(d):
        colors = {
            "word": "#8040a0",
            "function": "#005cb5",
            "number": "#125eb1",
            "string": "#177343",
            "comment": "#6b7179",
            "op": "#a53149",
        }
        for tag, color in colors.items():
            d.tag_configure(tag, foreground=color)
            d.tag_remove(tag, "1.0", "end")
        try:
            for t in tokenize.generate_tokens(io.StringIO(d.get("1.0", "end-1c")).readline):
                tag = {
                    tokenize.NUMBER: "number",
                    tokenize.STRING: "string",
                    tokenize.COMMENT: "comment",
                    tokenize.OP: "op",
                }.get(t.type)
                if t.type == tokenize.NAME:
                    tag = (
                        "word"
                        if keyword.iskeyword(t.string)
                        else "function" if t.string in vars(builtins) else None
                    )
                if tag:
                    d.tag_add(tag, "%d.%d" % t.start, "%d.%d" % t.end)
        except (tokenize.TokenError, IndentationError, SyntaxError):
            pass

    def fold(self, title, value, code):
        button = ttk.Button(self.doc, text="+ " + title)
        button.pack(anchor="w", pady=(0, self.px(10)))
        box = tk.Frame(self.doc, bg=PAPER)
        field = self.text(value, code=code, parent=box)

        def toggle():
            if box.winfo_manager():
                box.pack_forget()
                button.configure(text="+ " + title)
            else:
                box.pack(after=button, fill="x")
                button.configure(text="− " + title)

        button.config(command=toggle)
        button.bind("<FocusIn>", lambda e: self.reveal(button))
        if code:
            button.bind("<Tab>", lambda e: (field.focus_set(), "break")[1] if box.winfo_manager() else None)

    def block(self, b):
        kind = b["type"]
        if kind == "reveal" or b.get("fold"):
            self.fold(b.get("fold") or b.get("label", "Разбор"), b["text"], kind == "code")
        elif kind in ("ol", "ul"):
            for i, item in enumerate(b["items"], 1):
                self.text((f"{i}.   " if kind == "ol" else "•   ") + item)
        elif kind == "table":
            if b.get("caption"):
                self.text(b["caption"], bold=True)
            grid = tk.Frame(self.doc, bg=EDGE)
            grid.pack(fill="x", pady=(0, self.px(14)))
            for col in range(len(b["headers"])):
                grid.columnconfigure(col, weight=1, uniform="columns")
            for row, values in enumerate([b["headers"], *b["rows"]]):
                for col, val in enumerate(values):
                    cell = tk.Label(
                        grid,
                        text=val.replace(chr(96), "").replace("**", ""),
                        bg=CODE if not row else PAPER,
                        font=self.font(15, not row),
                        fg=INK,
                        justify="left",
                        anchor="w",
                        width=1,
                        padx=self.px(9),
                        pady=self.px(8),
                    )
                    cell.grid(row=row, column=col, sticky="nsew", padx=(1, 0), pady=(1, 0))
                    cell.bind(
                        "<Configure>", lambda e: e.widget.config(wraplength=max(1, e.width - self.px(20)))
                    )
        elif kind == "note":
            frame = tk.Frame(
                self.doc,
                bg="#f2f5f8",
                highlightthickness=1,
                highlightbackground=EDGE,
                padx=self.px(12),
                pady=self.px(5),
            )
            frame.pack(fill="x", pady=(0, self.px(12)))
            if b.get("label"):
                self.text(b["label"], bold=True, parent=frame)
            self.text(b["text"], parent=frame)
        elif kind in ("code", "output"):
            if kind == "output":
                self.text("Вывод", size=14, bold=True)
            self.text(b["text"], code=True, syntax=kind == "code")
        else:
            self.text(b["text"], size=23 if kind == "h" else 16, bold=kind == "h", center=kind == "h")

    def answers(self, s):
        k = s["kind"]
        if k in ("output", "code"):
            code = k == "code"
            self.text(
                (
                    "Python    ·    Tab — отступ    ·    Ctrl+Tab — выйти    ·    Ctrl+Enter — проверить"
                    if code
                    else "Введите вывод программы"
                ),
                size=14,
                bold=True,
            )
            box = tk.Frame(self.doc, bg=PAPER, highlightbackground="#bcc5ce", highlightthickness=1)
            box.pack(fill="x", pady=(0, self.px(10)))
            field = self.input = tk.Text(
                box,
                width=1,
                height=10 if code else 3,
                bd=0,
                highlightthickness=0,
                font=self.font(16, mono=True),
                bg=PAPER,
                fg=INK,
                padx=self.px(10),
                pady=self.px(10),
                wrap="char",
                spacing3=self.px(3),
                undo=True,
            )
            bar = ttk.Scrollbar(box, command=field.yview)
            field.pack(fill="both", expand=True)

            def scroll_editor(first, last):
                bar.set(first, last)
                if float(first) <= 0 and float(last) >= 1:
                    bar.pack_forget()
                elif not bar.winfo_manager():
                    bar.pack(side="right", fill="y", before=field)

            field.configure(yscrollcommand=scroll_editor)
            field.bind("<FocusIn>", lambda e: (box.config(highlightbackground=BLUE), self.reveal(field)))
            field.bind("<FocusOut>", lambda e: box.config(highlightbackground="#bcc5ce"))
            field.bind("<Tab>", lambda e: (self.check.focus_set(), "break")[1])
            if code:
                self.editor = field
                field.insert("1.0", self.progress.drafts.get(s["id"], s["starter"]))
                self.highlight(field)
                field.edit_reset()
                field.edit_modified(False)
                field.bind("<Tab>", lambda e: (field.insert("insert", "    "), "break")[1])
                field.bind("<Control-Tab>", lambda e: (self.check.focus_set(), "break")[1])
                field.bind("<<Modified>>", self.modified)
            field.bind("<Control-Return>", lambda e: (self.submit(), "break")[1])
            field.bind("<Control-Shift-Return>", lambda e: (self.submit(False), "break")[1])
            return
        self.variables = []
        self.pick = tk.IntVar(value=-1)
        if k == "match":
            vals = [p[1] for p in s["pairs"]]
            random.shuffle(vals)
            for left, _ in s["pairs"]:
                self.text(left, bold=True)
                var = tk.StringVar()
                self.variables.append(var)
                box = ttk.Combobox(
                    self.doc, values=vals, textvariable=var, state="readonly", font=self.font(15)
                )
                box.pack(fill="x", pady=(0, self.px(16)))
                box.bind("<FocusIn>", lambda e: self.reveal(e.widget))
                box.bind("<MouseWheel>", lambda e: (self.wheel(e), "break")[1])
        else:
            self.text(
                "Выберите один вариант" if k == "single" else "Выберите все подходящие варианты",
                size=15,
                bold=True,
            )
            for i, choice in enumerate(s["choices"]):
                var = tk.BooleanVar()
                self.variables.append(var)
                args = dict(
                    master=self.doc,
                    text=choice.replace(chr(96), ""),
                    bg=PAPER,
                    fg=INK,
                    anchor="w",
                    padx=self.px(12),
                    pady=self.px(9),
                    selectcolor="#d7f1df",
                    activebackground=CODE,
                    font=self.font(16),
                    highlightthickness=1,
                    highlightcolor=BLUE,
                    highlightbackground=EDGE,
                    takefocus=True,
                    cursor="hand2",
                    justify="left",
                )
                w = (
                    tk.Radiobutton(**args, variable=self.pick, value=i)
                    if k == "single"
                    else tk.Checkbutton(**args, variable=var)
                )
                w.pack(fill="x", pady=(0, self.px(8)))
                w.bind("<FocusIn>", lambda e: self.reveal(e.widget))
                w.bind("<Configure>", lambda e: e.widget.config(wraplength=max(1, e.width - self.px(65))))

    def modified(self, event):
        if event.widget is self.editor and self.editor.edit_modified():
            self.editor.edit_modified(False)
            if self.timer:
                self.root.after_cancel(self.timer)
            self.timer = self.root.after(350, self.save)
            self.highlight(self.editor)

    def advance(self):
        if self.job:
            return
        if self.item["kind"] == "theory":
            self.progress.passed.add(self.item["id"])
        if self.index == len(self.steps) - 1:
            self.save()
            self.catalog()
        else:
            self.show(self.index + 1)

    def submit(self, check=True):
        s = self.item
        kind = s["kind"]
        if self.in_catalog or self.job or kind == "theory" or not self.save():
            return
        if kind == "code":
            code = self.editor.get("1.0", "end-1c")
            self.status.config(text="Выполняется проверка…" if check else "Запуск…")
            self.editor.config(state="disabled")
            self.job = self.pool.submit(run_code, code, s["checks"] if check else None)
            self.poll()
            return
        if kind == "output":
            answer = self.input.get("1.0", "end-1c")
        elif kind == "match":
            answer = [v.get() for v in self.variables]
        elif kind == "single":
            answer = [self.pick.get()]
        else:
            answer = [i for i, v in enumerate(self.variables) if v.get()]
        correct = grade_answer(s, answer)
        feedback = s.get("choice_feedback", {})
        detail = "\n".join(feedback[str(i)] for i in answer if str(i) in feedback)
        detail = detail or s.get("retry_hint", "Попробуйте ещё раз.")
        self.result(correct, "Верно" if correct else "Пока неверно", detail)

    def poll(self):
        if not self.job.done():
            self.root.after(80, self.poll)
            return
        self.editor.config(state="normal")
        job, self.job = self.job, None
        try:
            data = job.result()
        except Exception:
            self.result(False, "Не удалось запустить среду проверки", "")
            return
        status = data["status"]
        if status == "failed":
            for case, check in zip(data["cases"], self.item["checks"]):
                if not case["passed"]:
                    data["tip"] = check.get("feedback", "")
                    break
        detail = "\n".join(data[k] for k in ("detail", "tip", "comparison", "output") if data.get(k))
        title = {"accepted": "Верно", "ran": "Вывод программы", "failed": "Пока неверно"}.get(
            status, "Ошибка запуска или проверки"
        )
        self.result(status == "accepted", title, detail)

    def result(self, passed, title, detail):
        if passed:
            self.progress.passed.add(self.item["id"])
            detail = self.item["explanation"]
            self.refresh()
        self.clear(self.feedback)
        neutral = title == "Вывод программы"
        bg = "#e8f7ec" if passed else CODE if neutral else "#fff1ef"
        color = GREEN if passed else INK if neutral else "#a42520"
        self.feedback.config(bg=bg, padx=self.px(14), pady=self.px(10))
        self.feedback.pack(fill="x")
        self.text(title, bold=True, parent=self.feedback)
        if detail:
            self.text(detail, parent=self.feedback, code=neutral, syntax=False)
        self.status.config(text=title, fg=color)
        self.save()
        self.root.update_idletasks()
        self.reveal(self.feedback)


if __name__ == "__main__":
    if sys.platform == "win32" and not os.environ.get("NABIRASHKA_DEV_PROFILE"):
        os.environ["XDG_DATA_HOME"] = os.environ["LOCALAPPDATA"]
    if sys.platform == "win32":
        import ctypes

        ctypes.windll.user32.SetProcessDPIAware()
    root = tk.Tk()
    try:
        reader = Reader(root)
    except Exception as error:
        messagebox.showerror("Набирашка", str(error))
        raise
    root.mainloop()
