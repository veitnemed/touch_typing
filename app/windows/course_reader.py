"""Windows desktop reader. Only course_runner may execute a submission."""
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


class Reader:
    def __init__(self, root):
        self.root = root
        root.title("Набирашка · От словаря к dataclass")
        root.geometry("940x710")
        root.minsize(640, 480)
        root.protocol("WM_DELETE_WINDOW", self.close)
        self.pool = ThreadPoolExecutor(max_workers=1)
        self.job = self.editor = self.timer = None
        self.progress = CourseProgress()
        if self.progress.error:
            raise ValueError(self.progress.error)
        self.steps, lessons = [], []
        self.offsets = []
        for mi, module in enumerate(load_course()["modules"], 1):
            for li, lesson in enumerate(module["lessons"], 1):
                lessons.append(f"{mi}.{li}  {lesson['title']}")
                self.offsets.append(len(self.steps))
                self.steps.extend(lesson["steps"])
        bar = ttk.Frame(root, padding=8)
        bar.pack(fill="x")
        self.lesson = ttk.Combobox(bar, state="readonly", values=lessons, width=25)
        self.lesson.pack(fill="x", expand=True, side="left")
        self.lesson.bind("<<ComboboxSelected>>", lambda e: self.show(self.offsets[self.lesson.current()]))
        self.step = ttk.Combobox(bar, state="readonly", width=19)
        self.step.pack(side="left", padx=8)
        self.step.bind("<<ComboboxSelected>>", lambda e: self.show(self.offsets[self.lesson.current()] + self.step.current()))
        self.count = ttk.Label(bar)
        self.count.pack(side="left")
        self.commands = ttk.Frame(root, padding=8)
        self.commands.pack(side="bottom", fill="x")
        self.status = ttk.Label(root, anchor="w", padding=(10, 4), wraplength=590)
        self.status.pack(side="bottom", fill="x")
        self.body = ttk.Frame(root)
        self.body.pack(fill="both", expand=True)
        root.bind("<Control-Return>", lambda e: self.submit())
        root.bind("<Control-Shift-Return>", lambda e: self.submit(False))
        root.bind("<Alt-Left>", lambda e: self.show(self.index - 1))
        root.bind("<Alt-Right>", lambda e: self.show(self.index + 1))
        self.show(next((i for i, s in enumerate(self.steps) if s["id"] == self.progress.current), 0))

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
        if not self.save() and not messagebox.askyesno("Набирашка", "Черновик не сохранён. Выйти без сохранения?"):
            return
        self.pool.shutdown(wait=False)
        self.root.destroy()

    def refresh(self):
        lesson = max(i for i, start in enumerate(self.offsets) if start <= self.index)
        start = self.offsets[lesson]
        stop = (self.offsets + [len(self.steps)])[lesson+1]
        self.lesson.current(lesson)
        self.step["values"] = [f"Шаг {i} из {stop-start}" + ("  ✓" if s["id"] in self.progress.passed else "")
                               for i, s in enumerate(self.steps[start:stop], 1)]
        self.step.current(self.index - start)
        self.count.config(text=f"{sum(s['id'] in self.progress.passed for s in self.steps)} / {len(self.steps)}")

    def show(self, index):
        if self.job or not 0 <= index < len(self.steps) or (hasattr(self, "index") and not self.save()):
            self.refresh()
            return
        self.editor = None
        self.index = index
        self.item = s = self.steps[index]
        self.progress.current = s["id"]
        for panel in (self.commands, self.body):
            for w in panel.winfo_children():
                w.destroy()
        self.status.config(text="")
        self.save()
        self.refresh()
        self.prev = ttk.Button(self.commands, text="Назад", command=lambda: self.show(index-1))
        self.prev.pack(side="left")
        if not index:
            self.prev.state(["disabled"])
        self.next = ttk.Button(self.commands, text="Дальше" if index+1 < len(self.steps) else "Завершить чтение",
                               command=self.advance)
        self.next.pack(side="right")
        kind = s["kind"]
        self.parts = ttk.Panedwindow(self.body, orient="vertical")
        self.parts.pack(fill="both", expand=True)
        top = ttk.Frame(self.parts)
        self.parts.add(top, weight=3)
        d = self.doc = self.text_area(top, 8, "Segoe UI", 12)
        d.config(padx=20, pady=10, spacing1=3, spacing3=3)
        d.tag_configure("title", font=("Segoe UI", 17, "bold"), spacing3=12)
        d.tag_configure("h", font=("Segoe UI", 14, "bold"), spacing1=9)
        d.tag_configure("bold", font=("Segoe UI", 12, "bold"))
        d.tag_configure("code", font=("Consolas", 11), background="#eff3f6")
        d.tag_configure("feedback", foreground="#124d6c")
        d.insert("end", s["title"]+"\n", "title")
        if kind == "theory":
            for block in s["blocks"]:
                self.block(block)
        else:
            self.prose(s["prompt"])
            if s.get("snippet"):
                d.insert("end", s["snippet"]+"\n", "code")
            if kind == "code":
                self.prose(s["signature"])
                for key, caption in (("sample", "Пример"), ("sample_output", "Вывод")):
                    if s.get(key):
                        d.insert("end", caption+"\n", "bold")
                        d.insert("end", s[key]+"\n", "code")
                self.fold("Подсказка", s["hint"], "")
                ttk.Button(self.commands, text="К коду", command=lambda: self.editor.focus_set()).pack(side="left", padx=6)
                ttk.Button(self.commands, text="Запустить", command=lambda: self.submit(False)).pack(side="left")
            self.check = ttk.Button(self.commands, text="Проверить", command=self.submit)
            self.check.pack(side="right", padx=6)
            self.answers(s)
        d.mark_set("response", "end-1c")
        d.mark_gravity("response", "left")
        d.mark_set("insert", "1.0")
        d.config(state="disabled")
        d.yview_moveto(0)
        d.focus_set()

    def text_area(self, panel, height, font, size):
        field = tk.Text(panel, height=height, width=1, wrap="word", undo=True,
                        font=(font, size), relief="flat", background="white", foreground="#202936")
        bar = ttk.Scrollbar(panel, command=field.yview)
        field.config(yscrollcommand=bar.set)
        bar.pack(side="right", fill="y")
        field.pack(fill="both", expand=True)
        field.bind("<Tab>", lambda e: (field.tk_focusNext().focus_set(), "break")[1])
        return field

    def prose(self, text):
        for piece in re.split(r"(`[^`\n]+`|\*\*.+?\*\*)", text):
            if piece.startswith("`") and piece.endswith("`"):
                self.doc.insert("end", piece[1:-1], "code")
            elif piece.startswith("**") and piece.endswith("**"):
                self.doc.insert("end", piece[2:-2], "bold")
            else:
                self.doc.insert("end", piece)
        self.doc.insert("end", "\n")

    def fold(self, name, text, style):
        d = self.doc
        if style == "code":
            field = tk.Text(d, height=min(14, text.count("\n")+1), width=1, wrap="char",
                            font=("Consolas", 11), background="#eff3f6")
            field.insert("1.0", text)
            field.configure(state="disabled")

            def select(event):
                field.tag_add("sel", "1.0", "end-1c")
                return "break"

            def toggle_code():
                opened = str(d.window_cget(pos, "window")) != ""
                if opened:
                    d.window_configure(pos, window="")
                else:
                    d.window_configure(pos, window=field)
                button.config(text=("+ " if opened else "− ") + name)
                d.see(button)

            field.bind("<Control-a>", select)
            field.bind("<Tab>", lambda e: (field.tk_focusNext().focus_set(), "break")[1])
            button = ttk.Button(d, text="+ "+name, command=toggle_code)
            d.window_create("end", window=button)
            d.insert("end", "\n")
            pos = d.index("end-1c")
            d.window_create("end")
            d.insert("end", "\n")
            button.bind("<FocusIn>", lambda e: d.see(button))
            button.bind("<Tab>", lambda e: (field.focus_set(), "break")[1] if field.winfo_ismapped() else None)
            d.bind("<Configure>", lambda e: field.config(width=max(10, (e.width-50)//11)), add="+")
            return
        tag = "fold" + str(len(d.tag_names()))
        def toggle():
            hidden = bool(int(d.tag_cget(tag, "elide")))
            d.tag_configure(tag, elide=not hidden)
            button.config(text=("− " if hidden else "+ ")+name)
            d.see(button)
        button = ttk.Button(d, text="+ "+name, command=toggle)
        d.window_create("end", window=button)
        d.insert("end", "\n")
        d.tag_configure(tag, elide=True)
        d.insert("end", text+"\n", (style, tag) if style else (tag,))
        button.bind("<FocusIn>", lambda e: d.see(button))

    def block(self, b):
        kind = b["type"]
        d = self.doc
        if kind == "reveal" or b.get("fold"):
            self.fold(b.get("fold") or b.get("label", "Разбор"), b["text"], "code" if kind == "code" else "")
        elif kind in ("ol", "ul"):
            for i, text in enumerate(b["items"], 1):
                self.prose((f"{i}. " if kind == "ol" else "• ")+text)
        elif kind == "table":
            if b.get("caption"):
                self.prose(b["caption"])
            for row in b["rows"]:
                for heading, value in zip(b["headers"], row):
                    self.prose(f"**{heading}**  {value}")
                d.insert("end","\n")
        elif kind in ("code", "output"):
            d.insert("end", ("Вывод\n" if kind == "output" else "")+b["text"]+"\n", "code")
        elif kind == "h":
            d.insert("end", b["text"]+"\n", "h")
        else:
            if b.get("label"):
                d.insert("end", b["label"]+"\n", "bold")
            self.prose(b["text"])

    def answers(self, s):
        k = s["kind"]
        if k in ("output", "code"):
            box = ttk.Frame(self.parts, padding=6)
            self.parts.add(box, weight=2)
            if k == "code":
                ttk.Label(box, text="Python    Tab — отступ    Ctrl+Tab — выйти    Ctrl+Enter — проверить").pack(anchor="w")
            field = self.input = self.text_area(box, 7 if k == "code" else 3, "Consolas", 12)
            if k == "code":
                self.editor = field
                field.insert("1.0", self.progress.drafts.get(s["id"], s["starter"]))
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
                self.prose(left)
                var = tk.StringVar()
                self.variables.append(var)
                self.embed(ttk.Combobox(self.doc, values=vals, textvariable=var, state="readonly", width=52))
        else:
            for i, choice in enumerate(s["choices"]):
                var = tk.BooleanVar()
                self.variables.append(var)
                args = dict(master=self.doc, text=str(i+1), bg="white", takefocus=True)
                self.embed(tk.Radiobutton(**args, variable=self.pick, value=i) if k == "single"
                           else tk.Checkbutton(**args, variable=var), choice)

    def embed(self, widget, text=""):
        self.doc.window_create("end", window=widget)
        widget.bind("<FocusIn>", lambda e: self.doc.see(widget))
        self.prose(" "+text)

    def modified(self, event):
        if event.widget is self.editor and self.editor.edit_modified():
            self.editor.edit_modified(False)
            if self.timer:
                self.root.after_cancel(self.timer)
            self.timer = self.root.after(350, self.save)

    def advance(self):
        if self.job:
            return
        if self.item["kind"] == "theory":
            self.progress.passed.add(self.item["id"])
        if self.index == len(self.steps)-1:
            self.refresh()
            self.close()
        else:
            self.show(self.index+1)

    def submit(self, check=True):
        s = self.item
        kind = s["kind"]
        if self.job or kind == "theory" or not self.save():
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
        title = {"accepted": "Верно", "ran": "Вывод программы", "failed": "Пока неверно"}.get(status, "Ошибка запуска или проверки")
        self.result(status=="accepted", title, detail)

    def result(self, passed, title, detail):
        if passed:
            self.progress.passed.add(self.item["id"])
            detail = self.item["explanation"]
            self.refresh()
        d = self.doc
        d.config(state="normal")
        d.delete("response", "end")
        d.insert("end", "\n"+title+"\n"+detail+"\n", "feedback")
        d.config(state="disabled")
        d.see("response")
        self.status.config(text=title)
        self.save()


if __name__ == "__main__":
    if sys.platform == "win32" and not os.environ.get("NABIRASHKA_DEV_PROFILE"):
        os.environ["XDG_DATA_HOME"] = os.environ["LOCALAPPDATA"]
    root = tk.Tk()
    try:
        reader = Reader(root)
    except Exception as error:
        messagebox.showerror("Набирашка", str(error))
        raise
    root.mainloop()
