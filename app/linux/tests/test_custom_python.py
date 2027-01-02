"""End-to-end engine contract for private user-provided Python practice."""
from contextlib import closing
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


class PythonPracticeTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(TemporaryDirectory()))
        self.enterContext(patch.dict(os.environ, XDG_DATA_HOME=str(self.root),
                                     TOUCH_TYPING_QA_DATA_ROOT=str(self.root)))
        self.connect()

    def connect(self):
        self.engine = self.enterContext(closing(Engine(verify=True)))
        self.engine.call("configure", layout="EN", platform="linux", freshAttempts=True)

    def start(self, source):
        return self.engine.call("typing-start", mode="CodeCustom", codeText=source, layout="EN", cycles=3)

    def check(self, source):
        return self.engine.call("typing-check-python", codeText=source)

    def save(self, title, code, overwrite=False):
        return self.engine.call("typing-save-python", title=title, codeText=code,
                                overwrite=overwrite)["typing"]["pythonSnippets"]

    def test_flat_copy_is_recoverable_in_one_pass(self):
        source = ("import example\r\n\r\ndef from_lines(rows):\r\n"
                  "keys = [row.strip() for row in rows]\r\nreturn len(keys)\r\n\r\n"
                  "def report():\r\nline = example.format(\r\nlabel='done',\r\ncount=1\r\n)\r\nreturn line")
        parsed = self.check(source)
        self.assertTrue(parsed["issues"])
        self.assertFalse(parsed["formattedIssues"])
        self.assertEqual(parsed["formattedText"], (
            "import example\n\ndef from_lines(rows):\n    keys = [row.strip() for row in rows]\n"
            "    return len(keys)\n\ndef report():\n    line = example.format(\n"
            "        label='done',\n        count=1\n    )\n    return line"))
        self.assertFalse(self.check(parsed["formattedText"])["changed"])

    def test_alignment_comments_and_literal_text(self):
        source = ('def price(x):\n    note = """a (\nb\n  )"""\n    # )\n'
                  '    return max(x,\n               11)\n')
        self.assertFalse(self.check(source)["changed"])
        self.assertEqual(self.check("class List:\ndef read(self):\nreturn 0\n"
                                    "def save(self):\nreturn 1")["formattedText"],
                         "class List:\n    def read(self):\n        return 0\n    def save(self):\n        return 1")
        self.assertEqual(self.check("def load():\n\treturn 1")["formattedText"], "def load():\n    return 1")
        self.assertTrue(self.check("def load():\n   # later")["issues"])

    def test_exact_order_long_and_trailing_blank_lines(self):
        source = "\n" + ("def count(items):\n    return len(items)\n\n" * 27) + "x\n"
        run = self.start(source)
        self.assertEqual(run["progressTotal"], len(source))
        rows = source.split("\n")
        for _ in range(len(source) + 1):
            if run["finished"]:
                break
            frame = run["code"]
            row, col = frame["rows"][0], frame["actionColumn"]
            self.assertEqual(row, rows[frame["line"]])
            run = self.engine.call("typing-key", text=row[col] if col < len(row) else "\n", layout="EN")
            self.assertEqual(run["errors"], 0)
        self.assertTrue(run["finished"])
        self.assertEqual(run["progressDone"], len(source))

    def test_invalid_start_does_not_discard_a_good_attempt(self):
        self.start("sample")
        self.engine.call("typing-key", text="s", layout="EN")
        for source in ("", "  ", "[)", "\U0001f680", "x" * 16001, "\t" * 4000 + "x", "if x:\npass"):
            with self.assertRaises(EngineError):
                self.start(source)
            self.assertEqual(self.engine.call("typing-state")["progressDone"], 1)
        self.assertEqual(self.start("x")["progressTotal"], 1)
        self.assertEqual(self.start("s" * 16000)["progressTotal"], 16000)

    def test_unsaved_snippet_is_never_run_or_written_as_a_draft(self):
        marker = self.root / "do_not_execute_873"
        source = f"open('{marker}', 'w')"
        self.start(source)
        self.assertFalse(self.engine.call("typing-key", text="o", layout="EN")["canSaveForLater"])
        self.engine.call("typing-suspend", saveForLater=True)
        self.start(source)
        self.engine.call("typing-key", text="o", layout="EN")
        self.engine.call("typing-stop")
        self.engine.close()
        self.assertFalse(marker.exists())
        self.assertTrue(any(p.is_file() for p in self.root.rglob("*")))
        for path in self.root.rglob("*"):
            if path.is_file():
                self.assertNotIn(marker.name.encode(), path.read_bytes())
        self.connect()
        self.assertEqual(self.engine.call("library")["typing"]["pythonSnippets"], [])

    def test_explicit_local_save_overwrite_delete_and_reload(self):
        source = "def demo():\n\treturn '<draft>'\n\n"
        self.assertEqual(self.save(" Версия ", source)[0]["codeText"], source)
        self.engine.close()
        self.connect()
        self.assertEqual(self.engine.call("library")["typing"]["pythonSnippets"],
                         [{"title": "Версия", "codeText": source}])
        for title, text in (("версия", "y"), ("", "x"), ("x" * 61, "a"),
                            ("test", ""), ("test", "a\x00"), ("test", "x" * 16001)):
            with self.assertRaises(EngineError):
                self.save(title, text)
        self.assertEqual(self.save("ВЕРСИЯ", "a = [", True), [{"title": "ВЕРСИЯ", "codeText": "a = ["}])
        self.assertFalse(self.engine.call("typing-delete-python", title="версия")["typing"]["pythonSnippets"])
        with self.assertRaises(EngineError):
            self.engine.call("typing-delete-python", title="версия")

    def test_library_bounds_still_allow_updates(self):
        for number in range(30):
            self.save(str(number), "x")
        with self.assertRaises(EngineError):
            self.save("31", "x")
        self.assertEqual(len(self.save("0", "edited", True)), 30)
