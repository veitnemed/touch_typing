"""Delimiter diagnostics for Python pasted into the typing trainer."""
from contextlib import closing
import os
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine


class PythonSnippetCheckTests(unittest.TestCase):
    def setUp(self):
        profile = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=profile))
        self.engine = self.enterContext(closing(Engine(verify=True)))
        self.engine.call("configure", platform="linux", layout="EN")

    def issues(self, code):
        return self.engine.call("typing-check-python", codeText=code)["issues"]

    def assert_problem(self, code, line, column, expected, length=1):
        issues = self.issues(code)
        self.assertEqual(len(issues), 1, issues)
        issue = issues[0]
        self.assertEqual((issue["line"], issue["column"], issue["length"]), (line, column, length))
        self.assertIn(expected, issue["message"])

    def test_literals_comments_and_continuations(self):
        for code in (
            'слова = {"утро": [(1, 2)]}  # )] "',
            'print(\n    "#]",  # )\n    "}(")\n',
            r"""print('don\'t ]', r"\"[", b"\\)")""",
            'text = """не скобки (\n] # {\n"""\nprint(text)',
            "doc = r'''(\n # }\n'''",
            'text = "начало\\\n) конец"',
            'raise RuntimeError("не выполнять")',
        ):
            with self.subTest(code=code):
                self.assertEqual(self.issues(code), [])

    def test_reports_opening_or_closing_position(self):
        self.assert_problem("x = [1,\r\n     2", 1, 5, "«]»")
        self.assert_problem("x = 1\r\nprint(x))", 2, 9, "«)»")
        self.assert_problem("данные = {'ключ': 2]", 1, 20, "«}»")
        self.assert_problem("print([1, 2)", 1, 12, "«]»")
        self.assert_problem("x = ([)]", 1, 7, "«]»")

    def test_column_counts_code_points(self):
        # The trainer can separately flag an emoji with no physical key.
        code = 'print("я🙂")]'
        problems = [p for p in self.issues(code) if p["column"] == len(code)]
        self.assertEqual(len(problems), 1)
        self.assertIn("«]»", problems[0]["message"])

    def test_open_quote_does_not_generate_spurious_bracket_errors(self):
        self.assert_problem('print("привет)', 1, 7, '«"»')
        self.assert_problem("x = '''строка\n( ]", 1, 5, "«'''»", length=3)
        self.assert_problem('path = r"abc\\"', 1, 9, '«"»')

    def test_formatted_strings(self):
        for code in (
            'print(f"{{текст}} ] {items[0]!r:>{width}}")',
            '''s = Fr"{{ {data[')']} }}"''',
            's = f"{data["ключ"]}"',
            's = f"{n:]>10}"',
        ):
            with self.subTest(code=code):
                self.assertEqual(self.issues(code), [])
        self.assert_problem('f"{data[0)}"', 1, 10, "«]»")
        self.assert_problem('f"{имя"', 1, 3, "«}»")
        self.assert_problem('print(f"{имя")', 1, 9, "«}»")
        self.assert_problem('f"текст }"', 1, 9, "«}»")

    def test_separate_errors_in_source_order_and_fresh_state(self):
        issues = self.issues("x = 1]\ny = (")
        self.assertEqual([(p["line"], p["column"]) for p in issues], [(1, 6), (2, 5)])
        self.assertEqual(self.issues("x = [1]\ny = (x,)"), [])


if __name__ == "__main__":
    unittest.main()
