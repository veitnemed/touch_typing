using System;
using System.Linq;

namespace TouchTypingStudio;

// Select a notebook by position, run its cell, and join the two consecutive
// batches of readings. The plotted samples come from those specific cells.
internal sealed class CellProject : EditorProject
{
    internal sealed record Series(string Title, string Unit, string Prefix, int[] Samples);

    internal static readonly Series[] Bank =
    [
        new("Пробуждение витрины", "Яркость, %", "glow", [12, 21, 43, 62, 85, 92, 81, 64, 47, 19]),
        new("Джингл затихает", "Громкость, %", "fade", [98, 91, 83, 74, 62, 64, 48, 41, 28, 16]),
        new("Толпа на нулевом", "Зрители", "visitors", [11, 23, 18, 45, 59, 71, 66, 42, 27, 8]),
        new("Окна после рекламы", "Светящиеся окна", "windows", [7, 29, 42, 70, 65, 88, 63, 54, 25, 4]),
        new("Фонарь на крыше", "Длина вспышки, мс", "flashes", [24, 33, 54, 30, 58, 76, 80, 57, 48, 39]),
        new("Стена заполняется афишами", "Афиши", "prints", [18, 32, 29, 62, 77, 42, 50, 81, 75, 96]),
        new("Ритм вместо логотипа", "Длительность кадра, мс", "frames", [14, 53, 61, 43, 8, 24, 60, 85, 37, 26]),
        new("Из темноты в кадр", "Затемнение, %", "shade", [92, 88, 49, 74, 51, 61, 37, 21, 12, 8]),
        new("Табло голосует за бис", "Голоса зрителей", "encore", [24, 54, 87, 67, 45, 16, 49, 63, 44, 13]),
        new("Строка над сценой", "Символы в строке", "captions", [9, 37, 43, 11, 34, 54, 78, 13, 30, 39])
    ];

    private readonly Series series;
    private readonly int[] targets;
    private int[] chart = [];
    private int Batch => Solved / 2;
    private bool Opening => Solved % 2 == 0;
    internal int Target => targets[Batch];
    private bool NeedsTab => Opening || Active != Target;
    private string Name => Files[Target].Name;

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
        : base(data.Title, $"Проверьте ночной показ по двум сериям данных · {data.Unit}")
    {
        series = data;
        // The distractors are other sample windows, not alternate names for the same cell.
        targets = [firstTab, secondTab];
        int distractor = 3;
        int[] windows = Enumerable.Range(0, 4)
            .Select(i => i == firstTab ? 1 : i == secondTab ? 2 : distractor++).ToArray();
        Files = windows.Select(n =>
        {
            int[] readings = n <= 2 ? data.Samples[((n - 1) * 5)..(n * 5)] : data.Samples.Skip(n).Take(5).Reverse().ToArray();
            string source = $"# {data.Title} · {data.Unit}\n# Серия {n}\n\n" +
                $"values = [{string.Join(", ", readings)}]\n" +
                "print(values)\n";
            return new AssemblyDocument($"{data.Prefix}_{n}.ipynb", source);
        }).ToArray();
        Active = Array.IndexOf(windows, random.Next(3, 5));
    }

    internal override string Task => NeedsTab ? $"Откройте {Name} по номеру вкладки" : $"Выполните ячейку в {Name}";
    internal override string Guidance() => NeedsTab ? $"Alt + {Target + 1} — вкладка {Name}" :
        "Ctrl + Enter — выполнить ячейку и оставить курсор на месте";
    internal override string Output => $"{series.Unit} · минимум {chart.Min()} · максимум {chart.Max()}";
    internal override int[] Chart => chart;
    internal override string FileName => $"{series.Prefix}.ipynb";
    internal override string Code =>
        $"# {series.Title}\nfrom matplotlib import pyplot as plt\n\n" +
        $"values = [{string.Join(", ", chart)}]\n" +
        $"print(f'{series.Unit} · минимум {{min(values)}} · максимум {{max(values)}}')\n" +
        $"plt.plot(values, marker='o')\nplt.ylabel('{series.Unit}')\nplt.show()\n";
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
        chart = series.Samples[..((Batch + 1) * 5)];
        return Credit("Ctrl + Enter", "Запустить ячейку", $"На графике {chart.Length} из {series.Samples.Length} точек");
    }
}
