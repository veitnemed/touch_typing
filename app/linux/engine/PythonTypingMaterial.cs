using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal static class PythonTypingMaterial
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
        $"from collections import Counter\n\nrecords = [\"INFO {Pick(r, Places)}\", \"WARN low battery\", \"INFO ready\"]\nlevels = Counter(line.split(maxsplit=1)[0] for line in records)\nfor level, count in sorted(levels.items()):\n    print(level, count)";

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

    private static readonly Func<Random, string>[][] Levels =
    [
        [TotalPrices, Measurements, Ticket, Stock, PathName, Calendar],
        [NormalizeNames, IndexByName, MovingPairs, ReadNumber, JsonRecord, CsvTable, LogSummary],
        [Triples, ConfigFile, EntryPoint, ArgumentParser, CommandMenu, TestsForRanges, TestsForIndex, TestsForSerialization, TestsForGenerators]
    ];

    internal static Func<Random, string>[] General(int level) => Levels[Math.Clamp(level, 0, Levels.Length - 1)];

    private static Func<Random, string> WithCount(Func<Random, string> block) => random =>
        block(random) + $"\n\nsamples = [{Values(random, 3)}]\nprint(samples.count(samples[0]))";

    private static string PriceTag(Random r) =>
        $"class PriceTag:\n    def __init__(self, value):\n        self.value = value\n\n    def display(self):\n        return str(self.value)\n\n    def discounted(self):\n        return round(self.value * 0.9, 2)\n\ntag = PriceTag({Sample(r)})\nprint(tag.discounted())";

    private static readonly Func<Random, string>[][] AssistedPython =
    [
        [
            WithCount(TotalPrices),
            r => Measurements(r) + "\nprint(readings.count(readings[0]))",
            WithCount(Ticket), WithCount(Stock), WithCount(PathName), WithCount(Calendar)
        ],
        [NormalizeNames, IndexByName, MovingPairs, ReadNumber, JsonRecord, CsvTable, LogSummary, PriceTag],
        [Triples, ConfigFile, EntryPoint, ArgumentParser, CommandMenu, TestsForRanges, TestsForIndex, TestsForSerialization,
            TestsForGenerators, PriceTag]
    ];

    private static readonly Func<Random, string>[][] NumPy =
    [
        [
            r => $"import numpy as np\n\nsamples = np.array([{Values(r, 5)}])\nprint(samples.mean())\nprint(samples.argmax())",
            r => $"import numpy as np\n\nvalues = np.arange(0, {r.Next(8, 24)}, 2)\nprint(values.cumsum())\nprint(values.tolist())",
            r => $"import numpy as np\n\nitems = np.array([{Values(r, 6)}])\nprint(np.sort(items))\nprint(np.unique(items))"
        ],
        [
            r => $"import numpy as np\n\nvalues = np.array([{Values(r, 6)}])\nmatrix = values.reshape(2, 3)\nprint(matrix.sum(axis=0))\nprint(matrix.transpose())",
            r => $"import numpy as np\n\npoints = np.linspace(0, np.pi, {r.Next(5, 16)})\nprint(np.sin(points))\nprint(np.gradient(points))\nprint(points.round(2))",
            r => $"import numpy as np\n\nrng = np.random.default_rng({Sample(r)})\nrow = rng.integers(1, 100, size=6)\nprint(np.percentile(row, 75))\nprint(row.clip(20, 80))"
        ],
        [
            r => $"import numpy as np\n\npoints = np.array([{Values(r, 6)}])\nmatrix = points.reshape(2, 3)\ncentered = matrix - matrix.mean(axis=1, keepdims=True)\nprint(np.linalg.norm(centered, axis=1))\nprint(np.linalg.svd(centered, compute_uv=False))",
            r => $"import numpy as np\n\nweights = np.array([{Values(r, 4)}])\nrows = np.array([[{Values(r, 4)}], [{Values(r, 4)}]])\nprint(np.average(rows, weights=weights, axis=1))\nprint(np.concatenate([rows, rows], axis=0))",
            r => $"import numpy as np\n\ntimes = np.linspace(0, 1, {r.Next(32, 96)})\nwave = np.cos(2 * np.pi * {Sample(r)} * times)\nspectrum = np.fft.rfft(wave)\nprint(np.abs(spectrum).argmax())"
        ]
    ];

    private static readonly Func<Random, string>[][] Matplotlib =
    [
        [
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\nax.plot([{Values(r, 4)}])\nax.set_title(\"Daily total\")\nplt.show()",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\nax.bar([1, 2, 3], [{Values(r, 3)}])\nax.set_ylabel(\"Units\")\nfig.tight_layout()",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\nax.scatter([1, 2, 3, 4], [{Values(r, 4)}])\nax.grid(True)\nplt.show()"
        ],
        [
            r => $"import matplotlib.pyplot as plt\n\nvalues = [{Values(r, 9)}]\nfig, ax = plt.subplots()\nax.hist(values, bins=5, color=\"teal\")\nax.set_xlabel(\"Measurements\")\nax.set_title(\"Distribution\")\nfig.tight_layout()",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\nax.plot([{Values(r, 4)}], label=\"Samples\", marker=\"o\")\nax.axhline({Sample(r)}, color=\"gray\", linestyle=\"--\")\nax.legend(loc=\"upper left\")\nfig.tight_layout()",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots(figsize=(6, 4))\nax.step([1, 2, 3], [{Values(r, 3)}], where=\"mid\")\nax.set_xticks([1, 2, 3])\nax.set_xlim(0.5, 3.5)\nplt.show()"
        ],
        [
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots(layout=\"constrained\")\npoints = [{Values(r, 5)}]\nax.plot(points, marker=\"o\", label=\"Series\")\nax.annotate(\"Peak\", xy=(points.index(max(points)), max(points)))\nax.legend(frameon=False)\nfig.savefig(\"series.png\", dpi=160)",
            r => $"import matplotlib.pyplot as plt\n\nfig = plt.figure(layout=\"constrained\")\nax = fig.add_subplot()\nvalues = [[{Values(r, 3)}], [{Values(r, 3)}]]\nimage = ax.imshow(values, cmap=\"viridis\")\nfig.colorbar(image, ax=ax, label=\"Count\")\nax.set_title(\"Grid values\")",
            r => $"import matplotlib.pyplot as plt\n\nfig, ax = plt.subplots()\ntime = [0, 1, 2, 3]\nreadings = [{Values(r, 4)}]\nax.fill_between(time, readings, alpha=0.25)\nax.plot(time, readings, label=\"Readings\")\nax.tick_params(axis=\"both\", labelsize=10)\nax.legend()\nfig.savefig(\"readings.svg\")"
        ]
    ];

    internal static Func<Random, string>[] Assisted(int level, string library) =>
        (library switch { "numpy" => NumPy, "matplotlib" => Matplotlib, _ => AssistedPython })[level];

    private static readonly Func<Random, string>[][] MixedLevels =
    [
        [
            r => $"distances = [{Values(r, 4)}]\n# Складываем расстояния по участкам\ntotal = sum(distances)\nprint(\"Длина маршрута:\", total)",
            r => $"guests = {Sample(r)}\n# К каждой группе добавляем ведущего\nseats = guests + 1\nprint(\"Забронировано мест:\", seats)",
            r => $"stock = {{\"груши\": {Sample(r)}, \"яблоки\": {Sample(r)}}}\n# Считаем общий остаток на складе\ncount = sum(stock.values())\nprint(\"Остаток:\", count)",
            r => $"minutes = {r.Next(61, 321)}\n# Отделяем целые часы от минут\nhours, rest = divmod(minutes, 60)\nprint(f\"Время в пути: {{hours}} ч {{rest}} мин\")"
        ],
        [
            r => $"def average(values):\n    # Среднее без набора данных не определено\n    if not values:\n        return None\n    return sum(values) / len(values)\n\nprint(\"Среднее значение:\", average([{Values(r, 4)}]))",
            r => $"def label(count):\n    # Формируем подпись для витрины\n    if count == 0:\n        return \"Нет в наличии\"\n    return f\"Товаров в наличии: {{count}}\"\n\nprint(label({Sample(r)}))",
            r => $"records = {{\"март\": {Sample(r)}, \"апрель\": {Sample(r)}, \"май\": {Sample(r)}}}\n# Сначала показываем месяцы с большим числом заявок\nfor month, count in sorted(records.items(), key=lambda row: -row[1]):\n    print(month, count)",
            r => $"def clean(values):\n    # Не принимаем отрицательные показания\n    return [value for value in values if value >= 0]\n\nvalues = clean([-{Sample(r)}, 0, {Values(r, 3)}])\nprint(\"Проверенные данные:\", values)"
        ],
        [
            r => $"from dataclasses import dataclass\n\n@dataclass\nclass Order:\n    client: str\n    units: int\n\n    def label(self):\n        # Подпись для наклейки на посылке\n        return f\"Получатель: {{self.client}}; мест: {{self.units}}\"\n\nprint(Order(\"{TypingPassageTheme.Name(r, true)}\", {Sample(r)}).label())",
            r => $"import json\n\n# Не экранируем кириллицу в отчёте для оператора\nreport = {{\"станция\": \"{TypingPassageTheme.Any(r).Topic(true)}\", \"значения\": [{Values(r, 4)}]}}\nencoded = json.dumps(report, ensure_ascii=False, sort_keys=True)\nprint(f\"Отчёт: {{encoded}}\")",
            r => $"def read_units(text):\n    try:\n        return int(text.strip())\n    except ValueError as error:\n        # Объясняем, какое значение ожидается\n        raise ValueError(\"Количество должно быть целым числом\") from error\n\nprint(\"Количество:\", read_units(\" {Sample(r)} \"))",
            r => $"from collections import Counter\n\n# Собираем статистику по статусам заявок\nqueue = [\"новая\"] * {r.Next(2, 8)} + [\"готова\"] * {r.Next(2, 8)}\nfor status, count in Counter(queue).most_common():\n    print(f\"Статус: {{status}}; заявок: {{count}}\")"
        ]
    ];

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
