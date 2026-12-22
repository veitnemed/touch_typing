"""Use the release's own widgets and WASI worker on a disposable Windows desktop."""

import ctypes as C
from pathlib import Path
import json
import os
import struct
import subprocess
import sys
import tempfile
import time
import tkinter as tk
from tkinter import ttk
import zipfile
import zlib

DRAFT = "def edition(book, pages):\n    # Сохраним исходную книгу\n    return dict(book, pages=pages)"
TEMP = Path(os.environ["RUNNER_TEMP"])
PROOF = TEMP / "desktop-windows-proof" / "reader"
PROOF.mkdir(exist_ok=True)
COURSE = Path(sys.argv[1]).resolve()
sys.path.insert(0, str(COURSE))
from reader import Reader


def frame(root, name):
    # Capture only the course's client, including the part beyond a small VM desktop.
    root.update()
    u, g = C.windll.user32, C.windll.gdi32
    h = C.c_void_p(root.winfo_id())
    width, height = root.winfo_width(), root.winfo_height()
    u.GetDC.restype = g.CreateCompatibleDC.restype = g.CreateCompatibleBitmap.restype = (
        g.SelectObject.restype
    ) = C.c_void_p
    dc = C.c_void_p(u.GetDC(h))
    mem = C.c_void_p(g.CreateCompatibleDC(dc))
    bitmap = C.c_void_p(g.CreateCompatibleBitmap(dc, width, height))
    old = C.c_void_p(g.SelectObject(mem, bitmap))
    try:
        assert u.PrintWindow(h, mem, 3)
        g.SelectObject(mem, old)
        stride = (width * 3 + 3) & ~3
        buf = C.create_string_buffer(height * stride)
        info = struct.pack("<IiiHHIIiiII", 40, width, -height, 1, 24, 0, 0, 0, 0, 0, 0)
        assert g.GetDIBits(mem, bitmap, 0, height, buf, info, 0) == height
        raw = buf.raw
        # A hosted desktop can be narrower than the requested Tk client.
        # Move this same window, verify its origin and the common columns,
        # then retain only pixels from inside the guest's visible desktop.
        if width > root.winfo_screenwidth():
            u.GetParent.restype = C.c_void_p
            outer = C.c_void_p(u.GetParent(h))
            def move(x):
                assert u.SetWindowPos(outer, None, x, 0, 0, 0, 0x0015)
                root.update()
                assert root.winfo_rootx() == x and root.winfo_rooty() == 0
                assert (root.winfo_width(), root.winfo_height()) == (width,height)
            move(-220)
            g.SelectObject(mem,bitmap)
            assert u.PrintWindow(h, mem, 3)
            g.SelectObject(mem,old)
            assert g.GetDIBits(mem, bitmap, 0, height, buf, info, 0) == height
            other = buf.raw
            move(0)
            offset = (width//2)*3
            rows = []
            for y in range(0,len(raw),stride):
                cut = y+offset
                assert raw[cut-15:cut+15]==other[cut-15:cut+15], (name,y//stride)
                rows.append(raw[y:cut]+other[cut:y+stride])
            raw=b"".join(rows)
            assert any(raw[(width-32)*3:width*3])

        rgb = bytearray(height * (width * 3 + 1))
        for y in range(height):
            start = y * (width * 3 + 1) + 1
            line = raw[y * stride : y * stride + width * 3]
            for j in range(3):
                rgb[start + j : start + width * 3 : 3] = line[2 - j :: 3]

        def chunk(key, data):
            return struct.pack(">I", len(data)) + key + data + struct.pack(">I", zlib.crc32(key + data))

        data = (
            b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(rgb, 2))
            + chunk(b"IEND", b"")
        )
        (PROOF / f"{width}-{name}.png").write_bytes(data)
    finally:
        g.DeleteObject(bitmap)
        g.DeleteDC(mem)
        u.ReleaseDC(None if not h else h, dc)


def wait(app):
    end = time.monotonic() + 25
    while app.job:
        assert time.monotonic() < end
        app.root.update()
        time.sleep(0.02)
    app.root.update()


def launch():
    root = tk.Tk()
    root.report_callback_exception = lambda *args: errors.append(str(args[1]))
    app = Reader(root)
    root.geometry("720x600+0+0")
    root.update()
    assert not errors, errors[:3]
    return root, app


def feedback(app, expected):
    app.check.invoke()
    wait(app)
    assert app.status["text"] == expected, (app.index, app.status["text"], errors[:3])
    assert app.feedback.winfo_ismapped()


def project(app):
    from course_runner import run_code

    src = "\n\n".join(app.progress.drafts[app.steps[i - 1]["id"]] for i in (100, 101, 105, 106, 107, 109))
    src += "\n\n" + next(b["text"] for b in app.steps[101]["blocks"] if b.get("fold") == "Исходный расчёт")
    main, export = [b["text"] for b in app.item["blocks"] if b["type"] == "code"]
    for fragment, expected in [
        (main, "None"),
        (main.replace("reset=reset", "reset=False"), "('restart', 'array')"),
        (main, "None"),
        (main.replace("[case]", "build_cases()") + "\n" + export, "None\n0 True\n42 True"),
    ]:
        result = run_code(src + "\n" + fragment, None)
        print("manual project", result, flush=True)
        assert result["status"] == "ran" and result["output"].strip() == expected


def run():
    references = json.loads(
        (Path(__file__).parents[1] / "linux/tests/fixtures/dataclasses_course_qa.json").read_text(
            encoding="utf-8"
        )
    )
    root, app = launch()
    assert len(app.steps) == 110 and not app.progress.passed
    # Tk defaults to the desktop size plus the non-client frame. PrintWindow
    # captures an oversized client even on the 1024px hosted desktop.
    if os.environ.get("READER_VIEWPORT")=="1":
        root.withdraw()
        root.overrideredirect(True)
        root.deiconify()
        root.update()
    root.maxsize(1920, 1200)
    for width, height in ((1140, 710), (720, 600)):
        root.geometry(f"{width}x{height}+0+0")
        root.update()
        assert (root.winfo_width(), root.winfo_height()) == (width, height)
        app.catalog()
        frame(root, "catalog")
        for i, step in enumerate(app.steps):
            app.show(i)
            root.update()
            assert not errors, errors[:4]
            assert app.item == step and app.doc.winfo_height() > 80
            assert app.next.winfo_rootx() + app.next.winfo_width() <= root.winfo_rootx() + width + 1
            frame(root, f"{i+1:03}")
            app.scroll.yview_moveto(1)
            root.update()
            assert app.scroll.yview()[1] > 0.995
            if i + 1 in (1, 4, 6, 11, 31, 72, 106, 110):
                frame(root, f"{i+1:03}-end")
            if i == 3:
                bar = next(w for w in app.input.master.winfo_children() if isinstance(w, ttk.Scrollbar))
                assert not bar.winfo_ismapped()
                app.input.insert("1.0", "123\n" * 15)
                root.update()
                assert bar.winfo_ismapped()
                app.input.delete("1.0", "end")
                root.update()
                assert not bar.winfo_ismapped()
            if step["kind"] == "code":
                assert app.editor.winfo_height() > 60
            if step["kind"] == "theory":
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
                            assert isinstance(field, tk.Text)
                            field.event_generate("<Control-a>")
                            field.event_generate("<<Copy>>")
                            root.update()
                            assert root.clipboard_get().replace("\r\n", "\n") == next(
                                b["text"] for b in step["blocks"] if b.get("fold") == "Исходный расчёт"
                            )
                        w.invoke()
                        root.update()
        print("Rendered and scrolled", width, len(app.steps), flush=True)
    if os.environ.get("READER_VIEWPORT")=="1":
        app.close()
        return
    app.show(0)
    root.update()
    for i, step in enumerate(app.steps):
        assert app.index == i
        k = step["kind"]
        if k == "code":
            field = app.editor
            field.focus_force()
            root.update()
            if i == 5:
                field.delete("1.0", "end")
                field.event_generate("<Tab>")
                root.update()
                assert field.get("1.0", "end-1c") == "    "
                field.event_generate("<Control-Tab>")
                root.update()
                assert root.focus_get() == app.check
                for source, label in [
                    ("print(", "Ошибка запуска или проверки"),
                    ("def edition(book, pages): return book", "Пока неверно"),
                ]:
                    field.delete("1.0", "end")
                    field.insert("1.0", source)
                    field.focus_force()
                    root.update()
                    field.event_generate("<Control-Return>")
                    wait(app)
                    assert app.status["text"] == label, app.status["text"]
                    frame(root, "006-" + ("syntax" if source == "print(" else "wrong"))
            field.delete("1.0", "end")
            field.insert("1.0", DRAFT if i == 5 else references[step["id"]]["reference"])
            root.update()
            if i == 5:
                field.event_generate("<Control-Shift-Return>")
                wait(app)
                assert app.status["text"] == "Вывод программы"
        elif k == "output":
            if i == 3:
                app.input.insert("1.0", "999999")
                feedback(app, "Пока неверно")
                frame(root, "004-wrong")
                app.input.delete("1.0", "end")
            app.input.insert("1.0", step["expected"])
        elif k == "match":
            boxes = [w for w in app.doc.winfo_children() if isinstance(w, ttk.Combobox)]
            for box, (_, target) in zip(boxes, step["pairs"], strict=True):
                box.current(list(box["values"]).index(target))
                box.event_generate("<<ComboboxSelected>>")
        elif k in ("single", "multiple"):
            choices = [w for w in app.doc.winfo_children() if isinstance(w, (tk.Checkbutton, tk.Radiobutton))]
            if i == 10:
                choices[next(j for j in range(len(choices)) if j not in step["correct"])].invoke()
                feedback(app, "Пока неверно")
            for j in step["correct"]:
                choices[j].invoke()
        if k != "theory":
            feedback(app, "Верно")
            if i in (3, 5, 10, 108):
                frame(root, f"{i+1:03}-ok")
        elif i == 109:
            project(app)
        app.next.invoke()
        root.update()
        assert not errors and step["id"] in app.progress.passed, (i, errors[:3])
        print("PASS", i + 1, k, step["id"], flush=True)
    assert len(app.progress.passed) == 110
    app.show(5)
    root.update()
    app.close()
    subprocess.run(
        [sys.executable, "-IB", "-X", "utf8", __file__, str(COURSE), "restore"], timeout=30, check=True
    )


def restore(count):
    root, app = launch()
    assert app.index == 5 and app.editor.get("1.0", "end-1c") == DRAFT
    assert len(app.progress.passed) == count and app.item["id"] in app.progress.passed
    print("PASS profile reload in fresh process", count, flush=True)
    app.close()


if __name__ == "__main__":
    C.windll.user32.SetProcessDPIAware()
    errors = []
    if sys.argv[2:] == ["restore"]:
        restore(110)
    elif sys.argv[2:] == ["baseline"]:
        root, app = launch()
        app.show(5)
        app.editor.delete("1.0", "end")
        app.editor.insert("1.0", DRAFT)
        app.check.invoke()
        wait(app)
        assert app.status["text"] == "Верно"
        app.close()
    else:
        with tempfile.TemporaryDirectory() as temp:
            os.environ["NABIRASHKA_DEV_PROFILE"] = temp
            run()
        if os.environ.get("READER_VIEWPORT")=="1":
            sys.exit(0)
        with tempfile.TemporaryDirectory() as temp:
            os.environ["NABIRASHKA_DEV_PROFILE"] = temp
            old = Path(temp) / "old"
            with zipfile.ZipFile(TEMP / "desktop-baselines/touch-typing-v3.4.9-windows-x64.zip") as archive:
                archive.extractall(old)
            subprocess.run(
                [
                    str(old / "course/python/python.exe"),
                    "-IB",
                    "-X",
                    "utf8",
                    __file__,
                    str(old / "course"),
                    "baseline",
                ],
                timeout=60,
                check=True,
            )
            restore(1)
