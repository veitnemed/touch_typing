"""Run using the bundled interpreter on a disposable desktop with the staged reader."""
from pathlib import Path
import os
import subprocess
import sys
import time
import tempfile
import tkinter as tk
from tkinter import ttk

DRAFT = "def edition(book, pages):\n    # Сохраним исходную книгу\n    return dict(book, pages=pages)"


def wait(app):
    end = time.monotonic() + 25
    while app.job:
        assert time.monotonic() < end
        app.root.update()
        time.sleep(.02)
    app.root.update()


def smoke():
    root = tk.Tk()
    errors = []
    root.report_callback_exception = lambda *args: errors.append(args)
    app = Reader(root)
    root.geometry("720x600")
    root.update()
    assert len(app.steps) == 110
    for i, step in enumerate(app.steps):
        app.show(i)
        root.update()
        assert app.item == step and app.doc.winfo_height() > 80
        assert app.next.winfo_rootx() + app.next.winfo_width() <= root.winfo_rootx() + 721
        k = step["kind"]
        if k == "theory":
            for w in app.doc.winfo_children():
                if isinstance(w, ttk.Button):
                    w.invoke()
                    root.update()
                    if w["text"].endswith("Исходный расчёт"):
                        w.focus_force()
                        root.update()
                        w.event_generate("<Tab>")
                        root.update()
                        field = root.focus_get()
                        assert isinstance(field, tk.Text) and field != app.doc
                        field.event_generate("<Control-a>")
                        field.event_generate("<<Copy>>")
                        root.update()
                        assert root.clipboard_get().replace("\r\n", "\n") == next(
                            b["text"] for b in step["blocks"] if b.get("fold") == "Исходный расчёт")
                    w.invoke()
                    root.update()
            continue
        if k == "code":
            assert app.editor.winfo_height() > 60
            continue
        if k == "output":
            app.input.insert("1.0", step["expected"])
        elif k == "match":
            for v, (_, target) in zip(app.variables, step["pairs"]):
                v.set(target)
        elif k == "multiple":
            for j in step["correct"]:
                app.variables[j].set(True)
        else:
            app.pick.set(step["correct"][0])
        app.check.invoke()
        root.update()
        assert step["id"] in app.progress.passed, (i, errors)
    assert len(app.progress.passed)==40 and not errors, errors
    print("110 screens, 40 non-code tasks")
    app.lesson.current(0)
    app.lesson.event_generate("<<ComboboxSelected>>")
    root.update()
    app.step.current(5)
    app.step.event_generate("<<ComboboxSelected>>")
    root.update()
    field = app.editor
    field.focus_force()
    root.update()
    field.delete("1.0","end")
    field.event_generate("<Tab>")
    root.update()
    assert field.get("1.0","end-1c")=="    "
    field.event_generate("<Control-Tab>")
    root.update()
    assert root.focus_get()==app.check
    for source, label in [("print(", "Ошибка запуска или проверки"),
                          ("def edition(book, pages): return book", "Пока неверно"),
                          (DRAFT, "Верно")]:
        field.delete("1.0", "end")
        field.insert("1.0",source)
        field.focus_force()
        root.update()
        field.event_generate("<Control-Return>")
        root.update()
        wait(app)
        assert app.status["text"] == label, (app.status["text"],app.doc.get("response","end"),errors)
    assert not errors, errors
    app.close()
    subprocess.run([sys.executable, "-IB", "-X", "utf8", str(Path(__file__).resolve()),
                    sys.argv[1], "--restore"], timeout=30, check=True)


def restore():
    root = tk.Tk()
    app = Reader(root)
    root.update()
    assert app.index==5 and app.editor.get("1.0","end-1c")==DRAFT
    assert len(app.progress.passed)==41 and app.item["id"] in app.progress.passed
    print("PASS keyboard events, invalid syntax, wrong, correct, profile reload in a fresh process")
    app.close()


if __name__ == "__main__":
    sys.path.insert(0, str(Path(sys.argv[1]).resolve()))
    from reader import Reader
    if sys.argv[2:] == ["--restore"]:
        restore()
        sys.exit(0)
    with tempfile.TemporaryDirectory() as temp:
        os.environ["NABIRASHKA_DEV_PROFILE"] = temp
        smoke()
