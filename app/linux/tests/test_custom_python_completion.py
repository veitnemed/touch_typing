"""Completion menus in a pasted Python lesson, using only synthetic source."""
from contextlib import closing
import os
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine


class CustomPythonCompletion(unittest.TestCase):
    def setUp(self):
        profile = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, XDG_DATA_HOME=profile,
                                     TOUCH_TYPING_QA_DATA_ROOT=profile))
        self.engine = self.enterContext(closing(Engine(verify=True)))
        self.engine.call("configure", platform="linux", layout="EN")

    def check_menus(self, marked, *expected):
        """A bar marks a caret position. None means no menu at all."""
        source = marked.replace("|", "")
        stops = [(part.count("\n"), len(part.rsplit("\n", 1)[-1]))
                 for part in (marked[:i].replace("|", "") for i, c in enumerate(marked) if c == "|")]
        self.assertEqual(len(stops), len(expected))
        run = self.engine.call("typing-start", mode="CodeCustom", layout="EN", codeText=source, cycles=1)
        for stop, wanted in zip(stops, expected):
            for _ in range(len(source) + 1):
                frame = run["code"]
                if (frame["line"], frame["column"]) == stop:
                    break
                row, column = frame["rows"][0], frame["actionColumn"]
                run = self.engine.call("typing-key", layout="EN", text=row[column] if column < len(row) else "\n")
                self.assertEqual(run["errors"], 0, row)
            else:
                self.fail(f"Did not reach {stop}")
            names = [item["name"] for item in frame["suggestions"]]
            if isinstance(wanted, str):
                self.assertIn(wanted, names, frame["rows"][0])
            else:
                self.assertEqual(names, wanted or [], frame["rows"][0])
        return run

    def test_external_calls_and_user_code_are_manual(self):
        self.check_menus(
            "im|port numpy as np\nfrom copy import dee|pcopy\nimport src.settings as cfg\n"
            "cl|ass Example:\n    def te|st_batch(self, x):\n"
            "        cfg.in|it_rng()\n        np.random.de|fault_rng()\n"
            "        np.ar|ray_equal(x, de|epcopy(x))\n        self.sp|awn()\n"
            "        return in|t(x // self.va|lue) + le|n(x)\n",
            None, None, None, None, None, None, None, None, None, "int", None, "len")

    def test_known_receivers_and_menu_navigation(self):
        self.check_menus(
            "labels = ['one', 'two']\nlookup = {'k': labels}\nseen = set()\n"
            "seen.ad|d('two')\nlookup.it|ems()\n'abc'.up|per()\n"
            "labels.c|ou|nt('one')\n",
            "add", "items", "upper", ["clear", "copy", "count"], ["count"])
        run = self.engine.call("typing-code-edit", key="Tab")
        self.assertEqual(run["inputOutcome"]["automaticUnits"], 2)
        self.assertEqual(run["errors"], 0)

    def test_unknown_types_and_longer_identifiers_never_open_a_menu(self):
        self.check_menus(
            "rows = []\nrows.|copycat()\nrows.co|pycat()\nrows[0].ap|pend(1)\n"
            "rows = make_rows()\nrows.ap|pend(1)\n"
            "unknown.st|rip()\n(unknown).co|unt()\npr|inter()\n"
            "text = 'pr|int()'  # le|n(text)\n"
            "block = '''\nvalues = []\n'''\nvalues.ap|pend(2)\n",
            None, None, None, None, None, None, None, None, None, None)

    def test_shadowed_builtins_and_local_variables(self):
        self.check_menus(
            "from helpers import transform as len\nle|n([])\n"
            "def print(value):\n    return value\npr|int(1)\n"
            "def work(sorted, data):\n    local = []\n    so|rted(data)\n"
            "    local.ap|pend(data)\nlocal.ap|pend(1)\nso|rted([])\n"
            "list = custom\nitems = li|st()\nitems.ap|pend(1)\n",
            None, None, None, "append", None, "sorted", None, None)

    def test_multiline_literals_and_chains(self):
        self.check_menus(
            "rows = [\n    [1, 2],\n    [3, 4],\n]\nrows.co|py()\n"
            "names = 'a b'.strip().split()\nnames.ap|pend('c')\n"
            "obj.names.ap|pend('d')\n"
            "x = [1][0]\nx.ap|pend(3)\n"
            "codes = {'a:b', 'c'}\ncodes.ad|d('d')\n",
            "copy", "append", None, None, "add")

    def test_calls_in_expressions_and_comprehension_scope(self):
        self.check_menus(
            "results = [le|n(item) for len in functions]\nle|n(results)\n"
            "message = f'le|n: {le|n(results)}'\nmessage.up|per()\n"
            "pr|int = fn\nother = pr|int\nother.pr|int()\n"
            "key = i|nt(4)\nkey.bit_l|ength()\n",
            None, "len", None, None, "upper", None, None, None, "int", "bit_length")
