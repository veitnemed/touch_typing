using System;
using System.Linq;

namespace TouchTypingStudio;

// Select a notebook by position, run its cell, and join the two consecutive
// batches of readings. The plotted samples come from those specific cells.
internal sealed class CellProject : EditorProject
{
    internal sealed record Series(string Title, string Objective, string Unit, string Prefix,
                                  string First, string Second, string Finding, int[] Samples);

    internal static readonly Series[] Bank =
    [
        new("Время запроса", "Сравните замеры до и после добавления индекса", "Задержка, мс", "latency",
            "до индекса", "после индекса", "После индекса запросы быстрее", [420, 470, 440, 500, 460, 110, 125, 100, 145, 130]),
        new("Температура в офисе", "Сведите замеры двух соседних кабинетов", "Температура, °C", "rooms",
            "кабинет 4", "кабинет 5", "В кабинете 5 прохладнее", [23, 24, 24, 25, 24, 20, 20, 21, 20, 19]),
        new("Очередь поддержки", "Сравните очередь за час до обеда и после", "Заявки", "queue",
            "до обеда", "после обеда", "После обеда очередь растёт", [2, 0, 3, 5, 6, 8, 11, 12, 14, 17]),
        new("Расход воды", "Проверьте ночные замеры до и после замены крана", "Расход, л/ч", "meter",
            "до замены", "после замены", "После замены ночной расход почти исчез", [9, 8, 9, 9, 8, 1, 0, 1, 0, 0]),
        new("Входящие заявки", "Сравните число заявок за две рабочие недели", "Заявки за день", "tickets",
            "прошлая неделя", "эта неделя", "На этой неделе больше заявок", [12, 16, 10, 14, 13, 18, 19, 17, 26, 22]),
        new("Время копирования", "Сравните замеры на двух накопителях", "Длительность, с", "transfer",
            "диск A", "диск B", "На диске B копирование быстрее", [48, 62, 57, 57, 59, 24, 22, 23, 25, 24]),
        new("Заряд ноутбука", "Сведите замеры заряда до и после подключения питания", "Заряд, %", "battery",
            "от батареи", "от сети", "После подключения заряд растёт", [66, 63, 59, 53, 49, 50, 54, 57, 61, 65]),
        new("Вес посылок", "Сравните данные двух весов для одной партии", "Вес, г", "scales",
            "весы A", "весы B", "Оба прибора дали близкие показания", [1000, 1000, 990, 1000, 990, 1000, 990, 1000, 1000, 990]),
        new("Пропуски в выгрузке", "Проверьте пять файлов до и после обновления проверки", "Пустые поля", "export",
            "до обновления", "после обновления", "После обновления пустых полей меньше", [19, 21, 24, 28, 31, 1, 2, 1, 1, 0]),
        new("Нагрузка сервера", "Сравните обычную нагрузку с нагрузочным прогоном", "Загрузка CPU, %", "cpu",
            "в покое", "под нагрузкой", "При нагрузке CPU дважды достигает предела", [28, 34, 30, 45, 37, 62, 84, 100, 100, 89])
    ];

    private readonly Series series;
    private readonly int[] targets;
    private readonly int[][] readings;
    private int[] chart = [];
    private int Batch => Math.Min(Solved / 2, targets.Length - 1);
    private bool Opening => Solved % 2 == 0;
    internal int Target => targets[Batch];
    private bool NeedsTab => Opening || Active != Target;
    private string Name => Files[Target].Name;
    private string Interval => Batch == 0 ? series.First : series.Second;

    // Every four jumps visit all four positions. Avoid a repeated target
    // at a permutation boundary, so the learner has to look at the tabs.
    internal static int[] TabOrder(Random random)
    {
        int[] jumps = new int[Count * 2];
        int[] positions = [0, 1, 2, 3];
        for (int offset = 0; offset < jumps.Length; offset += positions.Length)
        {
            random.Shuffle(positions);
            if (offset > 0 && jumps[offset - 1] == positions[0])
                (positions[0], positions[1]) = (positions[1], positions[0]);
            Array.Copy(positions, 0, jumps, offset, Math.Min(positions.Length, jumps.Length - offset));
        }
        return jumps;
    }

    internal CellProject(Series data, int firstTab, int secondTab, Random random)
        : base(data.Title, $"{data.Objective} · {data.Unit}")
    {
        series = data;
        // The distractors are other sample windows, not alternate names for the same cell.
        targets = [firstTab, secondTab];
        int distractor = 3;
        int[] windows = Enumerable.Range(0, 4)
            .Select(i => i == firstTab ? 1 : i == secondTab ? 2 : distractor++).ToArray();
        readings = windows.Select(n => n <= 2 ? data.Samples[((n - 1) * 5)..(n * 5)] :
            data.Samples.Skip(n).Take(5).Reverse().ToArray()).ToArray();
        Files = windows.Select((n, tab) =>
        {
            string interval = n switch { 1 => data.First, 2 => data.Second, _ => "пробный замер" };
            string source = $"# {data.Title} · {data.Unit}\n# Серия {n} · {interval}\n\n" +
                $"values = [{string.Join(", ", readings[tab])}]\n" +
                "print(values)\n";
            return new AssemblyDocument($"{data.Prefix}_{n}.ipynb", source);
        }).ToArray();
        Active = Array.IndexOf(windows, random.Next(3, 5));
    }

    internal override string Task => NeedsTab ? $"Откройте {Name} · {Interval}" :
        $"Выполните ячейку · {Interval}";
    internal override string Guidance() => NeedsTab ? $"Alt + {Target + 1} — вкладка {Name}" :
        "Ctrl + Enter — выполнить ячейку и оставить курсор на месте";
    internal override string Output => $"{series.Finding} · {series.Unit}: {chart.Min()}–{chart.Max()}";
    internal override int[] Chart => chart;
    internal override string FileName => $"{series.Prefix}.ipynb";
    internal override string Code =>
        $"# {series.Title}\nfrom matplotlib import pyplot as plt\n\n" +
        $"values = [{string.Join(", ", chart)}]\n" +
        $"print(f'{series.Finding} · {series.Unit}: {{min(values)}}–{{max(values)}}')\n" +
        $"plt.plot(values, marker='o')\nplt.axvline(4.5, linestyle='--')\n" +
        $"plt.xticks([2, 7], ['{series.First}', '{series.Second}'])\nplt.ylabel('{series.Unit}')\nplt.show()\n";
    internal override EditorAction Press(EditorKey key)
    {
        bool changeTab = key.Alt && !key.Ctrl && !key.Shift && key.Key is "1" or "2" or "3" or "4";
        if (changeTab || NeedsTab)
        {
            string shortcut = $"Alt + {Target + 1}";
            if (changeTab)
            {
                // A mistyped number really opens that notebook. Running a different
                // notebook must not plot the data from the intended one.
                Current.Mark(-1, -1);
                Active = key.Key[0] - '1';
            }
            if (Active != Target)
                return Miss(shortcut, "Выбрать вкладку", $"Нужна вкладка {Name}. Считайте слева направо.");
            Current.Mark(0, Current.Text.Length - 1);
            if (!Opening)
            {
                // Returning to the selected cell is a correction, not a second step.
                ClearFeedback();
                return default;
            }
            return Credit(shortcut, "Выбрать вкладку", $"Выбрана ячейка · серия {Batch + 1} из 2");
        }
        if (!key.Control || !key.Enter)
            return Miss("Ctrl + Enter", "Запустить ячейку", "Вкладка уже открыта. Запустите выделенную ячейку.");
        Current.Mark(-1, -1);
        chart = [..chart, ..readings[Active]];
        return Credit("Ctrl + Enter", "Запустить ячейку", $"На графике {chart.Length} из {series.Samples.Length} точек");
    }
}
