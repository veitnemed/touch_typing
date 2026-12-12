using System;
using System.Linq;

namespace TouchTypingStudio;

// A small, in-memory workspace. Search and preview never touch the user's
// recent files, real projects or clipboard. Keep typed text separate from matching.
internal sealed class FileSearchProject : EditorProject
{
    internal sealed record Pair(string Title, string Source, string Left, string Detail, string Right);
    internal static readonly Pair[] Bank =
    [
        new("Где поднимется занавес", "atrium", "Зал под стеклом", "curtain", "Начало в 20:00"),
        new("Полоса на бегущей строке", "ribbon", "Конец рекламы", "midnight", "После полуночи"),
        new("Фильм для дальней стены", "loop", "Свет внизу", "wall", "Третий экран"),
        new("Фонарь в фойе", "lobby", "Вход под аркой", "beacon", "Тёплый круг"),
        new("Голос вместо пресс-релиза", "notices", "Открытый микрофон", "minutes", "Пять минут на голос"),
        new("Табличка на фасаде", "facade", "Медные крыши", "plaque", "Музей витрин"),
        new("Хор после тишины", "chorus", "Город без вывесок", "volume", "Громкость 40%"),
        new("Надпись под лестницей", "shadow", "Тёмный лифт", "stairs", "Нулевой этаж"),
        new("Выпуск без имени КОНТУРа", "program", "Последний свет", "credits", "Мастерская «Искра»"),
        new("Цвет на вечерней стене", "canvas", "Меловая рамка", "lantern", "Свет после 21:00")
    ];

    private const int Page = 5, QueryLimit = 64;
    private readonly Pair pair;
    private readonly string[] paths;
    private string[] matches = [];
    private bool open;
    private int selected;
    private string query = "";
    private bool First => Solved < 2;
    internal string Target => (First ? pair.Source : pair.Detail) + ".py";
    private string Value => First ? pair.Left : pair.Right;

    internal FileSearchProject(Pair data, Random random)
        : base(data.Title, "Найдите два файла монтажной и соберите карточку на замену объявлению КОНТУРа")
    {
        pair = data;
        Files = [new("brief.md", $"# {data.Title}\n\n1. {data.Source}.py\n2. {data.Detail}.py\n")];
        string[] others = Bank.SelectMany(p => new[] { p.Source, p.Detail })
            .Where(s => s != data.Source && s != data.Detail).Select(s => s + ".py").ToArray();
        random.Shuffle(others);
        // The last working file stays first. The target must not be a fixed
        // number of arrows away. Exclude ambiguous three-letter prefixes
        // so the short query in the hint also works on its own.
        string[] candidates = ["settings.py", "reports.py", data.Source + ".py", data.Detail + ".py",
            data.Source + "_test.py", data.Detail + "_test.py", ..others.Where(name =>
                !name.StartsWith(data.Source[..3], StringComparison.Ordinal) &&
                !name.StartsWith(data.Detail[..3], StringComparison.Ordinal)).Take(8)];
        random.Shuffle(candidates);
        paths = ["main.py", ..candidates];
    }

    private static int Rank(string name, string filter)
    {
        if (filter.Length == 0) return 0;
        if (name == filter) return 0;
        if (name.StartsWith(filter, StringComparison.Ordinal)) return 1;
        if (name.Contains(filter, StringComparison.Ordinal)) return 2;
        int offset = 0;
        foreach (char character in filter)
        {
            int index = name.IndexOf(character, offset);
            if (index < 0) return -1;
            offset = index + 1;
        }
        return 3;
    }

    // A user working in RU can search the Latin examples by key position.
    // Keep the text they actually entered in the picker and in Backspace edits.
    private static char SearchLetter(char letter)
    {
        char c = char.ToLowerInvariant(letter);
        if (c is not (>= 'а' and <= 'я') && c != 'ё') return c;
        string latin = TypingKeyboard.Hint(c, Layout.Russian)?.Cap.Base(Layout.English);
        return latin?.Length == 1 ? latin[0] : c;
    }

    private bool Narrowed => matches.Length < paths.Length && query.Count(char.IsLetterOrDigit) >= 2;
    private bool NeedsCorrection => query.Length > 0 && !matches.Contains(Target);

    private void Filter(string value)
    {
        query = value;
        string search = new(query.Select(SearchLetter).ToArray());
        matches = paths.Select(path => (path, rank: Rank(path, search))).Where(m => m.rank >= 0)
            .OrderBy(m => m.rank).ThenBy(m => query.Length == 0 ? 0 : m.path.Length)
            .Select(m => m.path).ToArray();
        selected = matches.Length > 0 ? 0 : -1;
        ClearFeedback();
    }

    private void Cycle(int step)
    {
        if (matches.Length != 0) selected = (selected + step + matches.Length) % matches.Length;
        ClearFeedback();
    }

    internal override bool AllowRepeat => open;
    internal override object Picker
    {
        get
        {
            if (!open) return null;
            int first = Math.Clamp(selected - Page / 2, 0, Math.Max(0, matches.Length - Page));
            return new { query, items = matches[first..Math.Min(first + Page, matches.Length)], selected = selected - first };
        }
    }

    internal override string Task => !open ? $"Откройте быстрый поиск для {Target}" :
        NeedsCorrection ? $"Исправьте запрос, чтобы найти {Target}" :
        !Narrowed ? $"Введите часть имени {Target} · от двух букв" : $"Найдите и откройте {Target}";
    internal override string Guidance() => !open ? "Ctrl + P — быстрый поиск файла" :
        NeedsCorrection ? $"Ctrl + Backspace — очистить запрос. Затем введите «{Target[..3]}»." :
        Narrowed ? $"Выберите {Target} стрелками и нажмите Enter" :
        $"Введите «{Target[..3]}», выберите {Target} и нажмите Enter";
    internal override ProjectArtifact Artifact => Preview("ticket", "КАРТОЧКА",
        "Соберите данные из двух файлов", $"Первый файл · {pair.Source}.py", $"{pair.Left} · …", $"Второй файл · {pair.Detail}.py");
    internal override string Output => $"{pair.Left} · {pair.Right}";
    internal override string FileName => $"{pair.Source}.py + {pair.Detail}.py";
    internal override string Code => string.Join("\n", Files.Skip(1).Select(file => $"# {file.Name}\n{file.Text}"));

    internal override EditorAction Press(EditorKey key)
    {
        if (!open)
        {
            if (!(key.Control && key.Key == "P"))
                return Miss("Ctrl + P", "Быстрый поиск", "Откройте поиск по имени файла.");
            open = true;
            Filter("");
            if (Solved % 2 == 1) return default; // reopened after Escape
            return Credit("Ctrl + P", "Быстрый поиск", $"Поиск · {Target}");
        }
        if (key.Key == "Esc")
        {
            open = false;
            ClearFeedback();
            return default;
        }
        if (key.Bare && key.Enter)
        {
            if (selected < 0)
                return Miss("Enter", "Открыть файл", "Ничего не найдено. Сократите запрос.",
                    "Если список пуст, удалите последние буквы и проверьте имя перед нажатием Enter.");
            if (!Narrowed)
                return Miss("Enter", "Открыть файл", "Введите хотя бы две буквы из имени файла, чтобы сузить список.",
                    "Сначала наберите две-три буквы имени, затем выберите файл.");
            if (matches[selected] != Target)
                return Miss("Enter", "Открыть файл", $"Выбран другой файл. Нужен {Target}.",
                    "Перед нажатием Enter сверьте имя в выделенной строке с заданием.");
            string name = Target, value = Value;
            var file = new AssemblyDocument(name, $"{(First ? "title" : "detail")} = '{value}'\n");
            Files = [..Files, file];
            Active = Files.Length - 1;
            open = false;
            return Credit("Enter", "Открыть файл", First ? $"Найдено · {value}" : Output);
        }
        if (key.Key == "Backspace" && (key.Bare || key.Control))
        {
            Filter(key.Ctrl || query.Length == 0 ? "" : query[..^1]);
            return default;
        }
        if (key.Bare && key.Key is "Up" or "Down" || key.Control && key.Key == "P")
        {
            Cycle(key.Key == "Up" ? -1 : 1);
            return default;
        }
        if (query.Length < QueryLimit && key.Printable is char c) Filter(query + c);
        return default;
    }
}
