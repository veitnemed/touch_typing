using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal static partial class PythonTypingMaterial
{
    internal const string MixedMode = "CodeMixed", MixedTitle = "Python · RU / EN";
    internal sealed record FileLesson(string Id, string Title, string Source, Func<Random, string>[] Blocks);

    private static readonly string[] Names = ["oak", "fern", "iris", "sage", "mint", "basil", "thyme"];
    private static readonly string[] Places = ["pier", "depot", "hangar", "garden", "bridge", "station"];

    private static string Pick(Random random, string[] words) => words[random.Next(words.Length)];
    private static int Sample(Random random) => random.Next(3, 32);
    private static string Values(Random random, int count) =>
        string.Join(", ", Enumerable.Range(0, count).Select(_ => Sample(random)));

    private static string Measurements(Random r) =>
        $"readings = [{Values(r, 4)}]\naverage = sum(readings) / len(readings)\nprint(round(average, 1))";

    private static string TotalPrices(Random r) =>
        $"def total(prices):\n    result = 0\n    for price in prices:\n        result += price\n    return result\n\nprint(total([{Values(r, 4)}]))";

    private static string Ticket(Random r) =>
        $"zone = \"{Pick(r, Places)}\"\nprice = {Sample(r)}\nguests = {r.Next(2, 9)}\nprint(f\"{{zone.title()}}: {{price * guests}}\")";

    private static string Stock(Random r) =>
        $"stock = {{\"{Pick(r, Names)}\": {Sample(r)}, \"seeds\": {Sample(r)}}}\nfor name, count in sorted(stock.items()):\n    print(name, count)";

    private static string PathName(Random r) =>
        $"from pathlib import Path\n\nsource = Path(\"samples/{Pick(r, Places)}_{Sample(r)}.csv\")\nprint(source.stem, source.suffix)";

    private static string NormalizeNames(Random r) =>
        $"def normalize(names):\n    return sorted({{name.strip().lower() for name in names if name.strip()}})\n\nprint(normalize([\" {Pick(r, Names)} \", \"\", \"{Pick(r, Names).ToUpperInvariant()}\" ]))";

    private static string IndexByName(Random r) =>
        $"def index_by_name(rows):\n    return {{row[\"name\"]: row[\"count\"] for row in rows}}\n\nrows = [{{\"name\": \"{Pick(r, Names)}\", \"count\": {Sample(r)}}}]\nprint(index_by_name(rows))";

    private static string MovingPairs(Random r) =>
        $"def differences(values):\n    for first, second in zip(values, values[1:]):\n        yield second - first\n\nprint(list(differences([{Values(r, 5)}])))";

    private static string Triples(Random r) =>
        $"def chunks(values, size):\n    return [values[i:i + size] for i in range(0, len(values), size)]\n\nfor group in chunks([{Values(r, 7)}], 3):\n    print(group)";

    private static string ReadNumber(Random r) =>
        $"def read_number(text):\n    try:\n        return int(text.strip())\n    except ValueError:\n        return None\n\nfor raw in [\"{Sample(r)}\", \"?\", \" {Sample(r)} \"]:\n    print(read_number(raw))";

    private static string JsonRecord(Random r) =>
        $"import json\n\ndata = {{\"station\": \"{Pick(r, Places)}\", \"values\": [{Values(r, 3)}]}}\nencoded = json.dumps(data, sort_keys=True)\nrecord = json.loads(encoded)\nprint(record[\"station\"])";

    private static string CsvTable(Random r) =>
        $"import csv\nfrom io import StringIO\n\nstream = StringIO()\nwriter = csv.writer(stream)\nwriter.writerow([\"item\", \"count\"])\nwriter.writerow([\"{Pick(r, Names)}\", {Sample(r)}])\nprint(stream.getvalue())";

    private static string ConfigFile(Random r) =>
        $"from configparser import ConfigParser\n\nsettings = ConfigParser()\nsettings.read_string(\"[station]\\nname = {Pick(r, Places)}\\nlimit = {Sample(r)}\")\nprint(settings.getint(\"station\", \"limit\"))";

    private static string LogSummary(Random r) =>
        $"from collections import Counter\n\nrecords = [\"INFO {Pick(r, Places)}\", \"WARN low battery\", \"INFO ready\"]\nlevels = Counter(line.split(maxsplit=1)[0] for line in records)\nreport = {{name: levels[name] for name in sorted(levels)}}\nprint(report)";

    private static string Calendar(Random r) =>
        $"from datetime import date, timedelta\n\nstart = date(2026, {r.Next(1, 13)}, {r.Next(1, 29)})\nrelease = start + timedelta(days={r.Next(3, 15)})\nprint(release.isoformat())";

    private static string EntryPoint(Random r) =>
        $"def main():\n    values = [{Values(r, 5)}]\n    print(max(values) - min(values))\n\n\nif __name__ == \"__main__\":\n    main()";

    private static string ArgumentParser(Random r) =>
        $"from argparse import ArgumentParser\n\ndef parse_args(args):\n    parser = ArgumentParser()\n    parser.add_argument(\"--limit\", type=int, default={Sample(r)})\n    return parser.parse_args(args)\n\nprint(parse_args([]).limit)";

    private static string CommandMenu(Random r) =>
        $"def main(action, values):\n    commands = {{\"count\": len, \"total\": sum, \"largest\": max}}\n    operation = commands.get(action, len)\n    return operation(values)\n\nprint(main(\"total\", [{Values(r, 4)}]))";

    private static string TestsForRanges(Random r)
    {
        int bound = Sample(r);
        return $"def clamp(value, lower, upper):\n    return min(max(value, lower), upper)\n\n\ndef test_bounds():\n    assert clamp(-1, 0, {bound}) == 0\n    assert clamp({bound} + 1, 0, {bound}) == {bound}\n    assert clamp(1, 0, {bound}) == 1";
    }

    private static string TestsForIndex(Random r) =>
        $"import unittest\n\nclass StockTest(unittest.TestCase):\n    def test_in_stock(self):\n        inventory = {{\"{Pick(r, Names)}\": {Sample(r)}}}\n        item, count = next(iter(inventory.items()))\n        self.assertIn(item, inventory)\n        self.assertGreater(count, 0)\n\n    def test_empty(self):\n        self.assertEqual(list({{}}), [])";

    private static string TestsForSerialization(Random r) =>
        $"import json\n\ndef test_round_trip():\n    original = {{\"kind\": \"{Pick(r, Places)}\", \"values\": [{Values(r, 4)}]}}\n    actual = json.loads(json.dumps(original))\n    assert actual == original\n    assert isinstance(actual[\"values\"], list)";

    private static string TestsForGenerators(Random r)
    {
        int start = Sample(r);
        return $"from itertools import islice, count\n\ndef test_even_series():\n    stream = count({start * 2}, 2)\n    sample = list(islice(stream, 3))\n    assert sample == [{start * 2}, {start * 2 + 2}, {start * 2 + 4}]";
    }

    private static Func<Random, string>[] Fixed(params string[] blocks) =>
        blocks.Select(CodeText.Normalize).Select(block => new Func<Random, string>(_ => block)).ToArray();

    // Shared bank for the simplest lessons. Manual code adds attribute
    // practice below without changing the assisted or bilingual exercises.
    private static readonly Func<Random, string>[] Beginner = Fixed(
        """
        def total(prices):
            return sum(prices)

        print(total(range(int(True))))
        """,
        """
        def choose(primary):
            if primary:
                return True
            return False

        print(choose(bool()))
        """,
        """
        def countdown(items):
            for item in reversed(items):
                print(item)

        countdown(range(int(True)))
        """,
        """
        def readnames(lines):
            for line in lines:
                if not line:
                    break
                print(line)

        readnames(tuple())
        """,
        """
        def readable(value):
            if value is None:
                return str()
            return repr(value)

        print(readable(None))
        """,
        """
        from statistics import mean

        def average(values):
            if values:
                return mean(values)
            else:
                return None

        print(average(tuple()))
        """,
        """
        class Report:
            def render(self):
                return str()

        def create():
            return Report()

        print(type(create()))
        """,
        """
        def examples(values):
            for value in values:
                yield str(value)

        print(list(examples(range(int(True)))))
        """,
        """
        def transform(values):
            return tuple(sorted(values))

        print(transform(tuple()))
        """,
        """
        def verify(value):
            try:
                return int(value)
            except ValueError:
                return None

        print(verify(str()))
        """,
        """
        def banner():
            print(str())
            print(str(True))

        def main():
            banner()

        main()
        """,
        """
        def ready(flags):
            match flags:
                case True:
                    return bool(True)
                case False:
                    return bool()

        print(ready(True))
        """,
        """
        def paths():
            from pathlib import Path
            return Path()

        print(paths())
        """,
        """
        def freeze(values):
            if values is None:
                raise RuntimeError()
            return frozenset(values)

        print(freeze(tuple()))
        """,
        """
        def guard(action):
            try:
                action()
            finally:
                print(str())

        guard(print)
        """,
        """
        def watch(events):
            for event in events:
                if not event:
                    continue
                print(event)

        watch(bytes())
        """
    );

    private static string PriceTag(Random r) =>
        $"class PriceTag:\n    def __init__(self, value):\n        self.value = value\n\n    def display(self):\n        return str(self.value)\n\n    def discounted(self):\n        return round(self.value * 0.9, 2)\n\ntags = [PriceTag({Sample(r)})]\nprint({{tag.display(): tag.discounted() for tag in tags}})";

    private static readonly Func<Random, string>[] Intermediate =
    [
        r => TotalPrices(r) + "\nprint({\"items\": [\"bread\", \"tea\"]})",
        r => Measurements(r) + "\nprint(readings.count(readings[0]))\nprint({\"count\": len(readings)})",
        r => Ticket(r) + "\nprint({zone: [price, guests]})",
        r => Stock(r) + "\nquantity = [count for count in stock.values()]\nprint(max(quantity))",
        r => PathName(r) + "\nparts = [source.stem, source.suffix]\nprint({\"parts\": parts})",
        r => Calendar(r) + "\nprint({\"days\": [start.day, release.day]})",
        NormalizeNames, IndexByName,
        r => JsonRecord(r) + "\nprint(record[\"values\"][:2])",
        PriceTag,
        r => $"tags = [\"bug\", \"task\", \"bug\", \"draft\"]\nprint(tags.count(\"bug\"))\nreport = {{label: tags.count(label) for label in set(tags)}}\nprint(report)",
        r => $"visits = [{Values(r, 5)}]\ncounts = {{day: visits.count(day) for day in visits}}\nprint(sorted(counts.items()))",
        r => $"colors = [\"blue\", \"red\", \"red\"]\nprint(colors.count(colors[1]))\nlookup = {{index: color for index, color in enumerate(colors)}}\nprint(lookup[0])",
        r => $"rows = [[1, {Sample(r)}], [2, {Sample(r)}]]\nheaders = [\"id\", \"units\"]\nrecords = [dict(zip(headers, row)) for row in rows]\nprint({{row[\"id\"]: row[\"units\"] for row in records}})",
        LogSummary
    ];

    private static readonly Func<Random, string>[] Advanced = Fixed(
        """"
        from functools import cache

        @cache
        def routes(depth: int) -> int:
            if depth <= 1:
                return 1
            return routes(depth - 1) + routes(depth - 2)

        print([routes(step) for step in range(8)])
        """",
        """"
        from dataclasses import dataclass

        @dataclass(frozen=True)
        class Coordinate:
            x: int
            y: int

            @property
            def label(self) -> str:
                return f"({self.x:+d}, {self.y:+d})"

        print(Coordinate(3, -2).label)
        """",
        """"
        from contextlib import contextmanager, closing
        from io import StringIO

        @contextmanager
        def capture():
            with closing(StringIO()) as buffer:
                yield buffer

        with capture() as target:
            target.write("alpha\n"); target.write("beta\n")
            print(target.getvalue().splitlines()[::-1])
        """",
        """"
        from functools import singledispatch

        @singledispatch
        def formatvalue(value):
            return f'Unknown: {value!r}'

        @formatvalue.register
        def _(value: float):
            return f"{value:.2%}"

        print(formatvalue(.125))
        """",
        """"
        from collections.abc import Callable
        from functools import wraps

        def traced(function: Callable) -> Callable:
            @wraps(function)
            def wrapper(*args, **kwargs):
                print(f"{function.__name__}: {args!r}")
                return function(*args, **kwargs)
            return wrapper

        @traced
        def greet(name: str, *, ending: str = "!") -> str:
            return f"Hello, {name}{ending}"

        print(greet("Ada", ending="?"))
        """",
        """"
        from functools import lru_cache

        @lru_cache(maxsize=32)
        def mask(flags: int, selected: int) -> tuple[int, int]:
            return (flags << 1) & selected, (flags ^ selected) | 0b0101

        flags = mask(0b1100, 0b0111)
        print(~flags[0], flags[1] >> 1)
        """",
        """"
        from re import compile, IGNORECASE

        class Reference:
            @staticmethod
            def split(text: str) -> list[str]:
                marker = compile(r"^\$?([a-z]+)[!?]?$", IGNORECASE)
                return marker.findall(text)

        print(Reference.split("$Line?"))
        """",
        """"
        from enum import Enum, unique

        @unique
        class Item(Enum):
            NOTE = "note"
            TOTAL = "total"

        def unpack(record: dict) -> int | None:
            match record:
                case {"type": Item.TOTAL, "value": int(value)} if value >= 0:
                    return value
                case _:
                    return None

        print(unpack({"type": Item.TOTAL, "value": 4}))
        """",
        """"
        from functools import partialmethod

        class Labels:
            @classmethod
            def prefix(cls, value):
                return f"{cls.__name__}::{value}"

            numeric = partialmethod(prefix, "42")

        print(Labels.numeric())
        """",
        """"
        from collections import Counter
        from functools import cache

        @cache
        def frequencies(message: str) -> tuple:
            cleaned = message.strip("` #")
            return tuple(Counter(cleaned.casefold()).most_common())

        print(dict(frequencies("  `Ada`  ")))
        """",
        """"
        from functools import wraps

        def requirepositive(function):
            @wraps(function)
            def checked(volume: int, /):
                if volume <= 0 or volume % 3 != 0:
                    raise ValueError(f"{volume!r} must be a positive multiple of three")
                return function(volume)
            return checked

        @requirepositive
        def portions(volume: int, /) -> int:
            return volume // 3

        print(portions(12))
        """",
        """"
        from functools import cached_property
        from pathlib import PureWindowsPath

        class Location:
            @cached_property
            def path(self) -> PureWindowsPath:
                return PureWindowsPath(r"C:\Users\public\notes.txt")

        data = {"latest": Location().path}
        print({key: value.suffix for key, value in data.items()})
        """",
        """"
        from unittest import skip

        @skip("Sample of a failing comparison")
        def testcomparison():
            measured = (3 + 0.05) ** 2
            assert 8.9 < measured <= 9.5, f"Unexpected result: {measured=:.2f}"
        """",
        """"
        from dataclasses import dataclass, field

        @dataclass(slots=True)
        class Basket:
            quantities: dict[str, int] = field(default_factory=dict)

        basket = Basket({"nuts": 4, "fruit": 12})
        extra = {"tea": 2}
        print({**basket.quantities, **extra})
        """"
    );

    private static readonly Func<Random, string>[][] Levels = Extend([Beginner, Intermediate, Advanced], AdditionalPython());

    // Every whole manual fragment ends with a few lines for the two new
    // patterns, rather than relying on a random draw from the exercise bank.
    // Raw string literals retain checkout line endings. Normalize these
    // additions like the rest of the bank so Enter is always a single unit.
    private static readonly Func<Random, string>[] AttributePractice = Fixed(
        """
        class Sampling:
            fs: int

        def rate(cfg: Sampling):
            return cfg.fs
        """,
        """
        def ticks(fs: int):
            return range(fs)

        def indices(cfg):
            return ticks(cfg.fs)
        """,
        """
        def label(fs: int):
            return str(fs)

        def frequency(cfg):
            return label(cfg.fs)
        """
    );

    private static readonly Func<Random, string>[] ManualBeginner = Levels[0]
        .Select((generate, i) => new Func<Random, string>(r =>
            generate(r).TrimEnd() + "\n\n" + AttributePractice[i % AttributePractice.Length](r)))
        .ToArray();

    internal static Func<Random, string>[] General(int level) =>
        level <= 0 ? ManualBeginner : Levels[Math.Clamp(level, 1, Levels.Length - 1)];

    private static readonly Func<Random, string>[][] NumPy = Extend(
    [
        Fixed(
            "from numpy import isfinite\n\nprint(isfinite(float()))",
            "from numpy import sqrt\n\nprint(sqrt(float()))",
            "from numpy import finfo\n\nprint(finfo(float))",
            "from numpy import iinfo\n\nprint(iinfo(int))",
            "from numpy import absolute\n\nprint(absolute(int(False)))",
            "from numpy import arange\n\nprint(arange(int(True)))",
            "from numpy import asarray\n\nprint(asarray(tuple()))",
            "from numpy import dtype as check\n\nprint(check(bool))",
            "from numpy import array\n\ndef values():\n    return array(range(int(True)))\n\nprint(values())"
        ),
        [
            // Use an explicit module alias here so practice includes suggestions
            // on both the library and objects returned by its functions.
            r => $"import numpy as np\n\nsamples = np.array([{Values(r, 5)}])\nprint(samples.mean())\nprint(samples.argmax())\nprint({{\"items\": samples.size}})",
            r => $"import numpy as np\n\nvalues = np.arange(0, {r.Next(8, 24)}, 2)\nprint(values.cumsum())\nprint({{\"first\": values[:3].tolist()}})",
            r => $"import numpy as np\n\nitems = np.array([{Values(r, 6)}])\nprint({{\"sorted\": np.sort(items), \"unique\": np.unique(items)}})",
            r => $"import numpy as np\n\nvalues = np.array([{Values(r, 6)}])\nmatrix = values.reshape(2, 3)\nprint({{\"total\": matrix.sum(axis=0), \"shape\": matrix.transpose().shape}})",
            r => $"import numpy as np\n\npoints = np.linspace(0, np.pi, {r.Next(5, 16)})\nprint({{\"sine\": np.sin(points[:3]), \"slope\": np.gradient(points)}})",
            r => $"import numpy as np\n\nrng = np.random.default_rng({Sample(r)})\nrow = rng.integers(1, 100, size=6)\nprint({{\"quartile\": np.percentile(row, 75), \"middle\": row[1:-1].clip(20, 80)}})",
            r => $"import numpy as np\n\nx = np.array([{Values(r, 4)}])\ny = np.repeat(x, 2).reshape(4, 2)\nprint({{\"first\": y[:, 0], \"axis\": np.argmax(y, axis=0)}})",
            r => $"import numpy as np\n\nrows = [[1, {Sample(r)}], [2, {Sample(r)}]]\npoints = np.asarray(rows)\nprint({{\"size\": points.size, \"total\": points[:, -1].sum()}})",
            r => $"import numpy as np\n\ncells = np.array([{Values(r, 4)}])\nactive = cells > cells.mean()\nprint({{\"selected\": cells[active], \"count\": int(active.sum())}})"
        ],
        Fixed(
            """"
            import numpy as np
            from functools import cache

            @cache
            def table(size: int) -> np.ndarray:
                values = np.arange(size ** 2, dtype=float).reshape(size, size)
                return values - values.mean(axis=1, keepdims=True)

            print(np.linalg.norm(table(4), axis=1))
            """",
            """"
            import numpy as np
            from functools import lru_cache

            @lru_cache(maxsize=8)
            def spectrum(size: int, frequency: int) -> np.ndarray:
                times = np.linspace(0, 1, size, endpoint=False)
                samples = np.cos(2 * np.pi * frequency * times)
                return np.abs(np.fft.rfft(samples))

            print({"peak": spectrum(32, 3).argmax()})
            """",
            """"
            import numpy as np
            from dataclasses import dataclass

            @dataclass(frozen=True)
            class Curve:
                x: np.ndarray
                y: np.ndarray

                @property
                def area(self) -> float:
                    return float(np.sum(np.diff(self.x) * (self.y[:-1] + self.y[1:]) / 2))

            x = np.arange(4, dtype=float)
            print(Curve(x=x, y=x ** 2).area)
            """",
            """"
            import numpy as np

            class Weights:
                @staticmethod
                def combine(rows, weights):
                    values = np.asarray(rows)
                    return np.average(values, weights=weights, axis=1)

            print(Weights.combine([[2, 4], [6, 8]], [0.25, 0.75]))
            """",
            """"
            import numpy as np
            from functools import cached_property

            class Sample:
                @cached_property
                def points(self) -> np.ndarray:
                    rng = np.random.default_rng(42)
                    return rng.integers(0, 16, size=(3, 4), dtype=np.int16)

            points = Sample().points
            print(np.where((points >= 5) & (points < 12), points, -1))
            """",
            """"
            import numpy as np
            from functools import wraps

            def readonly(function):
                @wraps(function)
                def freeze(*args, **kwargs):
                    result = function(*args, **kwargs)
                    result.flags.writeable = False
                    return result
                return freeze

            @readonly
            def square(size: int) -> np.ndarray:
                return np.eye(size, dtype=int) ** 2

            print(square(3).trace())
            """",
            """"
            import numpy as np
            from re import findall
            from functools import cache

            @cache
            def fees(note: str) -> np.ndarray:
                # The note uses one dollar sign per fee.
                values = np.asarray(findall(r'\$([0-9]+)', note), dtype=float)
                return values * 1.05

            note = 'Base $14; shipping $8'
            print(f'`fees` with 5% surcharge? {fees(note)!r}')
            """",
            """"
            import numpy as np

            class Channels:
                @staticmethod
                def flags(values: np.ndarray, enabled: int, toggle: int):
                    return ((values & ~np.uint8(toggle)) | enabled) ^ toggle

            values = np.asarray([0b0001, 0b0011, 0b0111], dtype=np.uint8)
            print(Channels.flags(values, 0b1000, 0b0010))
            """"
        )
    ], AdditionalNumPy());

    private static readonly Func<Random, string>[][] Matplotlib = Extend(
    [
        Fixed(
            "from matplotlib import colormaps\n\nprint(len(colormaps))",
            "from matplotlib import interactive\n\ninteractive(False)",
            "from matplotlib import rcParams\n\nprint(len(rcParams))",
            "from matplotlib import rcdefaults\n\nrcdefaults()",
            "from matplotlib import pyplot\n\nprint(type(pyplot))",
            "from matplotlib import rcParamsDefault\n\nprint(sorted(rcParamsDefault))",
            "from matplotlib import style\n\nprint(dir(style))",
            "from matplotlib import cycler\n\nprint(callable(cycler))",
            "from matplotlib import rcParams\n\nfor key in sorted(rcParams):\n    if key:\n        print(key)"
        ),
        [
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\nvalues = [{Values(r, 4)}]\noptions = {{\"color\": \"teal\"}}\nax.plot(values, **options)\nax.set_title(\"Daily total\")",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\nax.bar([1, 2, 3], [{Values(r, 3)}], **{{\"width\": 0.7}})\nax.set_ylabel(\"Units\")\nfig.tight_layout()",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\nax.scatter([1, 2, 3, 4], [{Values(r, 4)}], **{{\"marker\": \"+\"}})\nax.grid(True)",
            r => $"import matplotlib.pyplot as plt\n\nvalues = [{Values(r, 9)}]\nfig, ax = plt.subplots()\nstyle = {{\"color\": \"teal\", \"bins\": 5}}\nax.hist(values, **style)\nax.set_xlabel(\"Measurements\")",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\nstyle = {{\"label\": \"Samples\", \"marker\": \"o\"}}\nax.plot([{Values(r, 4)}], **style)\nax.axhline({Sample(r)}, color=\"gray\")\nax.legend()",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots(figsize=(6, 4))\nax.step([1, 2, 3], [{Values(r, 3)}], **{{\"where\": \"mid\"}})\nax.set_xticks([1, 2, 3])",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\nrows = [[{Values(r, 3)}], [{Values(r, 3)}]]\nimage = ax.imshow(rows, **{{\"cmap\": \"viridis\"}})\nfig.colorbar(image, ax=ax)",
            r => $"import matplotlib.pyplot as plt\n\nfig, axes = plt.subplots(1, 2)\nsets = {{\"north\": [{Values(r, 3)}], \"south\": [{Values(r, 3)}]}}\nfor axis, (label, values) in zip(axes, sets.items()):\n    axis.plot(values)\n    axis.set_title(label)",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\ncounts = [{Values(r, 4)}]\nax.stem(counts, **{{\"basefmt\": \" \"}})\nax.set_title(\"Observations\")"
        ],
        Fixed(
            """"
            import matplotlib.pyplot as plt
            from contextlib import contextmanager

            @contextmanager
            def figure(**kwargs):
                fig, ax = plt.subplots(**kwargs)
                try:
                    yield fig, ax
                finally:
                    plt.close(fig)

            with figure(layout="constrained") as (fig, ax):
                ax.plot([3, 2, 8], marker="o")
                ax.annotate("Peak", xy=(2, 8), xytext=(1, 7))
            """",
            """"
            import matplotlib.pyplot as plt
            from dataclasses import dataclass

            @dataclass(frozen=True)
            class Theme:
                marker: str = "o"
                color: str = "#455e65"

            fig, ax = plt.subplots(figsize=(5, 3))
            options = {"marker": Theme().marker, "color": Theme().color}
            ax.scatter([1, 2, 3], [3, 1, 4], **options)
            """",
            """"
            import matplotlib.pyplot as plt

            class Histogram:
                @staticmethod
                def draw(values, *, axes):
                    style = {"bins": 5, "color": "#2b906d"}
                    return axes.hist(values, **style)

            fig, ax = plt.subplots()
            Histogram.draw([3, 8, 5, 9, 12], axes=ax)
            ax.set_xlabel("Measurements (units)")
            """",
            """"
            import matplotlib.pyplot as plt

            class Labels:
                @classmethod
                def apply(cls, ax, name: str):
                    ax.set(title=f"{name}: {cls.__name__}", ylabel="Units")

            fig, ax = plt.subplots()
            ax.bar([1, 2, 3], [5, 6, 2], width=.6)
            Labels.apply(ax, "Inventory")
            """",
            """"
            import matplotlib.pyplot as plt
            from functools import cache

            @cache
            def percent(values: tuple[int, ...]) -> tuple:
                total = sum(values)
                return tuple(value / total * 100 for value in values)

            fig, ax = plt.subplots()
            ax.pie(percent((10, 5, 7)), autopct="%1.0f%%", labels=["A", "B", "C"])
            """",
            """"
            import matplotlib.pyplot as plt
            from functools import cached_property

            class Limits:
                @cached_property
                def span(self):
                    return {"xlim": (0, 3), "ylim": (0, 12)}

            fig, ax = plt.subplots()
            ax.fill_between([0, 1, 2, 3], [2, 6, 4, 11], alpha=.25)
            ax.tick_params(axis="both", labelsize=10)
            ax.set(**Limits().span)
            """",
            """"
            import matplotlib.pyplot as plt
            from pathlib import PureWindowsPath
            from functools import cache

            @cache
            def active(flags: int, toggles: int) -> list[int]:
                mask = ((flags | 2) ^ toggles) & ~32
                return [index + 1 for index in range(4) if 0 < (mask & (1 << index))]

            fig, ax = plt.subplots()
            ax.bar(active(0b1101, 0b0010), [7, 8, 5])
            target = PureWindowsPath(r'C:\reports\fees.svg')
            ax.set_title(f'`{target.stem}`: $20; estimate #4! Confirm?')
            """"
        )
    ], AdditionalMatplotlib());

    internal static Func<Random, string>[] Assisted(int level, string library) =>
        (library switch { "numpy" => NumPy, "matplotlib" => Matplotlib, _ => Levels })[Math.Clamp(level, 0, Levels.Length - 1)];

    private static readonly Func<Random, string>[][] MixedLevels = Extend(
    [
        Fixed(
            "# Печатаем элементы по одному\ndef display(items):\n    for item in items:\n        print(item)",
            "# Проверяем наличие элементов\ndef available(items):\n    if items:\n        return True\n    return False",
            "# Готовим данные для отчета\ndef source():\n    return tuple()\n\nprint(len(source()))",
            "# Сначала обрабатываем последние записи\ndef reverse(items):\n    return tuple(reversed(items))",
            "# Считаем среднее значение при наличии данных\nfrom statistics import mean\n\ndef average(values):\n    if values:\n        return mean(values)\n    return None",
            "# Сортируем и убираем повторы\ndef clean(items):\n    return sorted(set(items))",
            "# Ищем наибольшее значение\ndef largest(items):\n    if not items:\n        return None\n    return max(items)",
            "# Сообщаем об ошибке преобразования\ndef number(text):\n    try:\n        return int(text)\n    except ValueError:\n        return None",
            "# Формируем описание результата\ndef label(value):\n    if value is None:\n        return str()\n    return repr(value)",
            "# Пропускаем пустые записи\ndef copy(items):\n    for item in items:\n        if not item:\n            continue\n        yield item"
        ),
        [
            r => $"distances = [{Values(r, 4)}]\n# Складываем расстояния по участкам\nreport = {{\"длина маршрута\": sum(distances)}}\nprint(report)",
            r => $"guests = [{Values(r, 3)}]\n# К каждой группе добавляем ведущего\nseats = {{\"места\": [size + 1 for size in guests]}}\nprint(seats)",
            r => $"stock = {{\"груши\": [{Values(r, 3)}], \"яблоки\": [{Values(r, 3)}]}}\n# Считаем общий остаток\nprint({{name: sum(values) for name, values in stock.items()}})",
            r => $"minutes = [{Values(r, 5)}]\n# Отделяем целые часы от минут\ndurations = {{\"поездки\": [divmod(value, 60) for value in minutes]}}\nprint(durations)",
            r => $"records = {{\"север\": [{Values(r, 3)}], \"юг\": [{Values(r, 3)}]}}\n# Последнее измерение по каждому посту\nprint({{name: values[-1] for name, values in records.items()}})",
            r => $"results = [{Values(r, 7)}]\n# Берем только первые измерения\npreview = {{\"сводка\": results[:3]}}\nprint(preview)",
            r => $"sales = {{\"чай\": [{Values(r, 3)}], \"кофе\": [{Values(r, 3)}]}}\n# Сортируем продажи по сумме\nprint(sorted(sales, key=lambda name: sum(sales[name])))",
            r => $"data = [{Values(r, 6)}]\n# Размечаем строки для выгрузки\nrows = [{{\"номер\": i, \"значение\": value}} for i, value in enumerate(data)]\nprint(rows[:2])",
            r => $"queue = [\"новая\", \"готова\", \"новая\"]\n# Подсчитываем одинаковые отметки\nprint({{status: queue.count(status) for status in sorted(set(queue))}})"
        ],
        Fixed(
            """"
            from dataclasses import dataclass

            @dataclass(frozen=True)
            class Order:
                client: str
                units: int

                @property
                def label(self) -> str:
                    # Подпись для наклейки на посылке
                    return f"Получатель: {self.client}; мест: {self.units}"

            print(Order("Анна", 4).label)
            """",
            """"
            from functools import cache

            @cache
            def pack(size: int, rate: float = .15) -> dict[str, float]:
                # Печатаем смету с процентной надбавкой
                return {"стоимость": round(size * (1 + rate), 2)}

            print(pack(45))
            """",
            """"
            from contextlib import contextmanager
            from io import StringIO

            @contextmanager
            def journal():
                # Закрываем журнал после записи
                with StringIO() as stream:
                    yield stream

            with journal() as stream:
                stream.write("Станция работает\n")
                print(stream.getvalue().strip())
            """",
            """"
            from enum import Enum, unique

            @unique
            class Result(Enum):
                PASS = "зачет"
                RETRY = "повтор"

            def grade(points: int) -> str:
                # На границе засчитываем проходной балл
                return (Result.PASS if points >= 80 else Result.RETRY).value

            print(f"Итог: {grade(80)!r}")
            """",
            """"
            from functools import cached_property
            from pathlib import PureWindowsPath

            class Storage:
                @cached_property
                def folder(self):
                    # Собираем путь к папке с отчетами
                    return PureWindowsPath(r"C:\Работа\Отчеты")

            print(Storage().folder / "сводка.txt")
            """",
            """"
            from functools import singledispatch

            @singledispatch
            def formatvalue(value):
                return f"Другой тип: {value!r}"

            @formatvalue.register
            def _(value: float):
                # Сохраняем два знака после запятой
                return f"Доля: {value:.2%}"

            print(formatvalue(.375))
            """",
            """"
            from typing import NamedTuple

            class Remark(NamedTuple):
                title: str
                rank: int

                @staticmethod
                def create(title: str, grade: int) -> "Remark":
                    # Обрезаем пробелы по краям
                    return Remark(title.strip(), max(grade, 0))

            print(Remark.create("  черновик  ", 2))
            """",
            """"
            from functools import wraps

            def trace(function):
                @wraps(function)
                def record(*args, **kwargs):
                    # Печатаем аргументы перед вызовом
                    print(f"Параметры: {args!r}")
                    return function(*args, **kwargs)
                return record

            @trace
            def title(text: str, *, ending: str = "!") -> str:
                return f"{text.title()}{ending}"

            print(title("северный путь", ending="?"))
            """",
            """"
            from functools import cache
            from re import findall

            @cache
            def prices(message: str) -> list[float]:
                # Ищем цены с обозначением валюты
                return [float(item) for item in findall(r'\$([0-9]+)', message)]

            print(prices('Суммы в поле `счет`: $15; $23.'))
            """",
            """"
            from enum import IntFlag, unique

            @unique
            class Signal(IntFlag):
                POWER = 1
                STATUS = 2
                ALARM = 4

            def revise(before: Signal, disable: Signal, signal: Signal) -> Signal:
                # Снимаем один флаг и переключаем другой
                return (before & ~disable) ^ signal

            flags = revise(Signal.POWER | Signal.STATUS, Signal.STATUS, Signal.ALARM)
            if flags.value < 8:
                print(f"Маска датчика: {flags.value:04b}")
            """"
        )
    ], AdditionalMixed());

    internal static Func<Random, string>[] Mixed(int level) => MixedLevels[Math.Clamp(level, 0, MixedLevels.Length - 1)];

    // Keep saved card IDs while replacing the fixed samples. The Live
    // simulator continues using NeutralProject's exact, executable fixtures.
    internal static readonly Dictionary<string, FileLesson> Files = new[]
    {
        Card("app.py", "Запуск программы", "main.py", EntryPoint, ArgumentParser, CommandMenu),
        Card("tasks.py", "Обработка данных", "transform.py", NormalizeNames, IndexByName, ReadNumber, MovingPairs, Triples),
        Card("storage.py", "Форматы данных", "storage.py", JsonRecord, CsvTable, ConfigFile),
        Card("test_tasks.py", "Проверка кода", "test_example.py", TestsForRanges, TestsForIndex, TestsForSerialization, TestsForGenerators)
    }.ToDictionary(card => card.Id, StringComparer.Ordinal);

    private static FileLesson Card(string previousPath, string title, string source, params Func<Random, string>[] blocks) =>
        new(NeutralProject.Exercises.Single(item => item.Path == previousPath).Name, title, source, blocks);
}
