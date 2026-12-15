using System;
using System.Linq;

namespace TouchTypingStudio;

// Select a notebook by position, run its cell, and join the two consecutive
// batches of readings. The plotted samples come from those specific cells.
internal sealed class CellProject : EditorNavigationProject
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

    internal const int TabCount = 4;
    internal static string Shortcuts => string.Join(" · ", Enumerable.Range(1, TabCount)
        .Select(n => $"Alt+{n}").Append("Ctrl+Enter"));

    // Every four jumps visit all four positions. Avoid a repeated target
    // at a permutation boundary, so the learner has to look at the tabs.
    internal static int[] TabOrder(Random random)
    {
        int[] jumps = new int[Count * 2];
        int[] positions = Enumerable.Range(0, TabCount).ToArray();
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
        int[] windows = Enumerable.Range(0, TabCount)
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
        var shared = new NotebookClipboard();
        books = Files.Select((file, i) => new LiveNotebook([
            new(DataId(i), "code", file.Text.TrimEnd()),
            new($"peak-{series.Prefix}-{i}", "code", $"# Максимум · {series.Unit}\nprint(max(values))")],
            shared, label: "Python 3")).ToArray();
        Active = Array.IndexOf(windows, random.Next(3, 5));
    }

    private readonly LiveNotebook[] books;
    internal LiveNotebook Book => books[Active];
    private string DataId(int tab) => $"sample-{series.Prefix}-{tab}";
    private int DataCell => Book.IndexOf(DataId(Active));
    private bool Original(int index) => index >= 0 && Book.Source(index).TrimEnd() == Current.Text.TrimEnd();
    private bool OnTarget => DataCell == Book.Selected && Book.SingleCell && Book.Document.IsCode(Book.Selected);
    internal override string TargetFile => Name;
    internal override string Clipboard => Book.Clipboard.Text;
    internal override bool AllowRepeat => true;
    internal bool Editing => Book.Editing;
    internal bool ConsumesEscape => Book.ConsumesEscape;
    internal object Notebook => Book.Snapshot(targetCell: NeedsTab || Complete ? -1 : DataCell);
    internal override string Task => NeedsTab ? $"Откройте {Name} · {Interval}" :
        !Original(DataCell) ? $"Верните исходные данные · {Interval}" :
        !OnTarget ? $"Выберите ячейку с замерами · {Interval}" : $"Выполните ячейку · {Interval}";
    internal override string Guidance()
    {
        if (NeedsTab) return $"Alt + {Target + 1} — вкладка {Name}";
        if (!Original(DataCell)) return Book.Document.CanUndo ? "Ctrl + Z — вернуть исходные данные" :
            "Выйдите из ячейки и начните заново из паузы";
        string hint = Book.TargetHint(DataCell);
        return hint.Length > 0 ? hint : "Ctrl + Enter — выполнить ячейку без перехода к следующей";
    }
    internal override string Output => $"{series.Finding} · {series.Unit}: {chart.Min()}–{chart.Max()}";
    internal override int[] Chart => chart;
    internal override string FileName => $"{series.Prefix}.ipynb";
    internal override string Code =>
        $"# {series.Title}\nfrom matplotlib import pyplot as plt\n\n" +
        $"values = [{string.Join(", ", chart)}]\n" +
        $"print(f'{series.Finding} · {series.Unit}: {{min(values)}}–{{max(values)}}')\n" +
        $"plt.plot(values, marker='o')\nplt.axvline(4.5, linestyle='--')\n" +
        $"plt.xticks([2, 7], ['{series.First}', '{series.Second}'])\nplt.ylabel('{series.Unit}')\nplt.show()\n";
    internal override EditorAction Press(EditorKey key) => Press(key, 0);

    internal EditorAction Press(EditorKey key, long now)
    {
        bool direct = key.Alt && !key.Ctrl && !key.Shift && key.Key is { Length: 1 } &&
                      key.Key[0] >= '1' && key.Key[0] < '1' + TabCount;
        if (direct || TabKey(key))
        {
            if (direct) Active = key.Key[0] - '1';
            else SwitchTab(key);
            if (Active != Target)
                return direct ? Miss("Alt + " + (Target + 1), "Выбрать вкладку", $"Нужна вкладка {Name}. Считайте слева направо.") : default;
            if (Opening) return Credit(key.Label, "Выбрать вкладку", $"Открыт блокнот · {Interval}");
            ClearFeedback();
            return default;
        }
        bool run = key.Enter && (key.Ctrl && !key.Alt && !key.Shift || key.Shift && !key.Ctrl && !key.Alt ||
                                 key.Alt && !key.Ctrl && !key.Shift);
        bool attempt = !NeedsTab && OnTarget && Original(DataCell);
        int before = Book.Document.Counter;
        bool handled = Book.Key(key, now);
        if (!run)
        {
            if (handled) ClearFeedback();
            return default;
        }
        return RunResult(attempt, before, key.Label);
    }

    internal bool Pointer(string action, int cell, int offset, int anchor, string id, out EditorAction result)
    {
        result = default;
        if (cell >= 0 && string.IsNullOrEmpty(id)) return false;
        if (action == "tab")
        {
            // Validate both the current tab strip and the originating view.
            // A click can open a file, but cannot demonstrate an Alt shortcut.
            if (cell < 0 || cell >= Files.Length || id != Files[cell].Name || cell == Active) return false;
            Active = cell;
            if (Opening && Active == Target)
                result = Credit("Вкладка мышью", "Выбрать вкладку", $"Открыт блокнот · {Interval}");
            else ClearFeedback();
            return true;
        }
        int before = Book.Document.Counter;
        bool attempt = !NeedsTab && Original(DataCell) && action is "run" or "run-next" or "run-insert" &&
            (cell < 0 ? OnTarget : cell == DataCell);
        if (!Book.Pointer(action, cell, offset, anchor, id)) return false;
        if (Book.Document.Counter > before) result = RunResult(attempt, before, "Запуск мышью");
        else ClearFeedback();
        return true;
    }

    private EditorAction RunResult(bool attempt, int before, string shortcut)
    {
        // A genuine execution in the wrong tab still has output, but only
        // the intended cell's new result contributes to this comparison.
        if (NeedsTab)
            return Miss("Alt + " + (Target + 1), "Выбрать вкладку", $"Для этой серии нужен {Name}.");
        int index = DataCell;
        if (!attempt || index < 0 || Book.Document.Runs(index) <= before ||
            Book.Document.Failed(index) || Book.Document.LiveOutput(index).Trim() != $"[{string.Join(", ", readings[Active])}]")
            return Miss("Ctrl + Enter", "Запустить ячейку", Original(index) ?
                "Запустите одну ячейку с замерами." : "Верните исходную ячейку с данными.");
        chart = [.. chart, .. readings[Active]];
        return Credit(shortcut, "Запустить ячейку", $"На графике {chart.Length} из {series.Samples.Length} точек");
    }

    internal override void CopyWorkspace(EditorNavigationProject source)
    {
        base.CopyWorkspace(source);
        var live = (CellProject)source;
        var shared = live.Book.Clipboard.Copy();
        for (int i = 0; i < books.Length; i++) books[i] = new(live.books[i], shared);
        chart = [.. live.chart];
    }

    internal override void Demonstrate(LivePreview demo)
    {
        demo.Start(Title, NeedsTab ? $"Найдите вкладку {Name}." : $"Нужна серия «{Interval}».");
        if (NeedsTab) demo.Tap("Alt+" + (Target + 1), "Номер вкладки отсчитывается от левого края.");
        for (int i = 0; !Original(DataCell) && Book.Document.CanUndo && i < 3; i++)
            demo.Tap("Ctrl+Z", "Отмените правку в этом блокноте.");
        if (!Original(DataCell)) { demo.Frame("", Guidance()); return; }
        if (!OnTarget)
        {
            if (Book.Editing && Book.Anchor != Book.Caret) demo.Tap("Esc", "Снимите выделение текста.");
            if (Book.Editing || !Book.SingleCell) demo.Tap("Esc", "Вернитесь к выбору ячейки.");
            int gap = DataCell - Book.Selected;
            if (gap != 0) demo.Tap(gap < 0 ? "Up" : "Down", "Вернитесь к исходным замерам.", Math.Abs(gap));
            if (!Book.Document.IsCode(Book.Selected)) demo.Tap("Y", "Верните ячейке тип «Код».");
        }
        if (OnTarget)
            demo.Tap("Ctrl+Enter", "Результат появляется под ячейкой. Выбор остаётся на ней.");
        demo.Frame("", Complete ? "Теперь можно сравнить обе серии." : "Повторите запуск на своих данных.");
    }
}
