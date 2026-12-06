using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal static class PythonTypingMaterial
{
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
