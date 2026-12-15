using System;
using System.Linq;

namespace TouchTypingStudio;

// A line comment applies to every touched line, except a trailing empty
// selection at column zero. The learner may reach the range in either direction.
internal sealed class CommentProject : EditorNavigationProject
{
    internal sealed record Statement(string Caption, string Input, string Expression)
    {
        internal string Code(int lines)
        {
            string Print(string expression) => $"print('{Caption}:', {expression})";
            string calculation = Expression.Replace("{value}", "value", StringComparison.Ordinal);
            return lines switch
            {
                1 => Print(Expression.Replace("{value}", $"({Input})", StringComparison.Ordinal)),
                2 => $"value = {Input}\n{Print(calculation)}",
                _ => $"value = {Input}\nresult = {calculation}\n{Print("result")}"
            };
        }
    }

    internal sealed record Revision(string Title, string File, string Objective, Statement Temporary, Statement Work, string Result);
    internal static readonly Revision[] Bank =
    [
        new("Рабочая выгрузка", "export", "Отключите пробную выгрузку и включите счётчик рабочих строк.",
            new("Пробная выгрузка", "['sample']", "len({value})"),
            new("Рабочая выгрузка", "['A104', 'A105', 'A106']", "len({value})"), "3"),
        new("Доступность стенда", "health", "Смените адрес тестового стенда на адрес рабочего сервиса.",
            new("Тестовый адрес", "'https://test.example.invalid/'", "{value}.rstrip('/')"),
            new("Рабочий адрес", "'https://app.example.invalid/'", "{value}.rstrip('/')"), "https://app.example.invalid"),
        new("Вес упаковки", "supplies", "Отключите расчёт для одной коробки. Включите расчёт для всей партии.",
            new("Пробный вес, кг", "[3]", "sum({value})"),
            new("Вес партии, кг", "[3, 5, 6]", "sum({value})"), "14"),
        new("Проверка очереди", "queue", "Смените учебную очередь заявок на рабочую.",
            new("Учебная заявка", "['Q-10', 'Q-11']", "{value}[0]"),
            new("Первая в работе", "['A-17', 'A-23', 'A-45']", "{value}[0]"), "A-17"),
        new("Напоминание клиенту", "notice", "Отключите напоминание для коллег и включите текст для клиента.",
            new("Внутреннее напоминание", "' проверить адрес '", "{value}.strip()"),
            new("Напоминание клиенту", "' заберите заказ до пятницы '", "{value}.strip().capitalize()"), "Заберите заказ до пятницы"),
        new("Сводка сбоев", "status", "Замените общий счётчик на сводку только по сбоям.",
            new("Всего проверок", "[200, 200, 503, 404, 502]", "len({value})"),
            new("Сбои сервиса", "[200, 200, 503, 404, 502]", "sum(code >= 500 for code in {value})"), "2"),
        new("Фильтр заказов", "orders", "Отключите вывод всех заказов. Включите вывод готовых к выдаче.",
            new("Все номера", "[104, 105, 106]", "', '.join(map(str, {value}))"),
            new("Готовы к выдаче", "{104: True, 105: False, 106: True}", "', '.join(str(n) for n, ready in {value}.items() if ready)"), "104, 106"),
        new("Порог оповещения", "threshold", "Смените тестовый порог на порог из рабочей настройки.",
            new("Тестовый порог", "{'warn': 5}", "{value}['warn']"),
            new("Рабочий порог", "{'warn': 50, 'limit': 75}", "{value}['warn']"), "50"),
        new("Выгрузка за неделю", "weekly", "Отключите сводку за один день. Включите сводку за неделю.",
            new("Записей за день", "[18]", "max({value})"),
            new("Записей за неделю", "[18, 19, 17, 26, 22]", "sum({value})"), "102"),
        new("Отделы для рассылки", "delivery", "Отключите пробный список. Включите список отделов без повторов.",
            new("Пробный адрес", "['test@office.test']", "{value}[0]"),
            new("Отделы", "['склад', 'сервис', 'склад']", "', '.join(dict.fromkeys({value}))"), "склад, сервис")
    ];

    private sealed record Block(int File, string Caption, string Active, string Disabled);
    private readonly Revision revision;
    private readonly Block[] blocks;
    private bool Enabling => Solved >= 2;
    private Block Target => blocks[Enabling ? 1 : 0];
    private int Lines => Target.Active.Count(c => c == '\n') + 1;
    private bool Selecting => Solved % 2 == 0;
    private bool Ready
    {
        get
        {
            if (Active != Target.File) return false;
            int start = Math.Min(Current.Caret, Current.Anchor), end = Math.Max(Current.Caret, Current.Anchor);
            return start == Current.FocusStart && (end == Current.FocusEnd || end == Current.FocusEnd + 1 &&
                Current.FocusEnd < Current.Text.Length && Current.Text[Current.FocusEnd] == '\n');
        }
    }

    private static string ApplyToLines(string text, Func<string, string> change) =>
        string.Join('\n', text.Split('\n').Select(change));

    private static string Disable(string text) => ApplyToLines(text, line =>
    {
        int indent = line.Length - line.TrimStart(' ').Length;
        return line[..indent] + "# " + line[indent..];
    });

    internal CommentProject(Revision item, int index, bool alternate) : base(item.Title, item.Objective)
    {
        revision = item;
        bool separate = index is 2 or 4;
        bool indented = index is 1 or 2 or 4;
        bool reversed = index == 1 || index == 3 && alternate;
        string indent = indented ? "    " : "";
        string draft = ApplyToLines(item.Temporary.Code(1 + index / 2), line => indent + line);
        string final = ApplyToLines(item.Work.Code(1 + (index + 1) / 2), line => indent + line);
        int draftFile = separate && !alternate ? 1 : 0;
        int workFile = separate ? 1 - draftFile : 0;
        blocks = [new(draftFile, item.Temporary.Caption, draft, Disable(draft)),
            new(workFile, item.Work.Caption, final, Disable(final))];
        string Section(Block block, bool enabled) => $"{indent}# {block.Caption}\n{(enabled ? block.Active : block.Disabled)}\n";
        string Introduction(string purpose) => $"# {item.Title}\n# {purpose}\n\n";
        const string body = "def render():\n    \"\"\"Вывести текущую настройку.\"\"\"\n";
        if (separate)
        {
            string previousName = item.File + "_preview", currentName = item.File + "_active";
            var previous = new AssemblyDocument(previousName + ".py", Introduction("Пробный профиль") + body + Section(blocks[0], true));
            var current = new AssemblyDocument(currentName + ".py", Introduction("Профиль для рабочих данных") + body + Section(blocks[1], false));
            var entry = new AssemblyDocument(item.File + ".py", Introduction(item.Objective) +
                $"import {previousName} as preview\nimport {currentName} as active\n\npreview.render()\nactive.render()\n");
            Files = draftFile == 0 ? [previous, current, entry] : [current, previous, entry];
            Active = index == 2 ? 2 : draftFile;
        }
        else
        {
            string temporary = Section(blocks[0], true), work = Section(blocks[1], false);
            string contents = Introduction(item.Objective) + (indented ? body : "") +
                (reversed ? work + "\n" + temporary : temporary + "\n" + work) +
                (indented ? "\n\nrender()\n" : "");
            Files = [new(item.File + ".py", contents)];
            if (index == 3 && alternate) Current.Place(Current.Text.Length);
        }
        MarkBlock();
    }

    private void MarkBlock()
    {
        string text = Enabling ? Target.Disabled : Target.Active;
        int start = Files[Target.File].Text.IndexOf(text, StringComparison.Ordinal);
        if (start < 0) throw new InvalidOperationException("Не найден блок для правки.");
        Mark(Target.File, start, start + text.Length);
    }

    internal override bool AllowRepeat => true;
    internal override string TargetFile => Files[Target.File].Name;
    internal override ProjectArtifact Artifact => Preview("poster", "РАБОЧИЙ РЕЖИМ",
        revision.Temporary.Caption, "Пробный блок выделен", "Пробный блок отключён", "Рабочий блок выделен");
    internal override string FileName => Files.Length == 1 ? base.FileName : Files[^1].Name;
    internal override string Code => Files.Length == 1 ? base.Code : string.Join("\n", Files.Select(file => $"# {file.Name}\n{file.Text}"));
    internal override string Output => $"{revision.Work.Caption}: {revision.Result}";
    internal override string Task => !Selecting && Ready ?
        $"{(Enabling ? "Раскомментируйте" : "Закомментируйте")} «{Target.Caption}» в {TargetFile}" :
        $"Выделите {(Lines == 1 ? "строку" : $"{Lines} строки")} блока «{Target.Caption}» в {TargetFile}";

    internal override string Guidance()
    {
        if (Active != Target.File) return $"Ctrl + Page Up / Page Down — к вкладке {TargetFile}";
        if (!Selecting && Ready) return $"Ctrl + / — {(Enabling ? "убрать" : "добавить")} комментарий в каждой строке";
        if (Selecting && Ready) return "Home — снять прежнее выделение. Затем выделите блок с первой отмеченной строки.";
        if (Current.Anchor == Current.FocusStart && Current.Caret > Current.FocusEnd + 1)
            return "Shift + ↑ — убрать лишние строки снизу";
        if ((Current.Anchor == Current.FocusEnd || Current.Anchor == Current.FocusEnd + 1) &&
            Current.Caret < Current.FocusStart)
            return "Shift + ↓ — убрать лишние строки сверху";
        int start = Row(Current, Current.FocusStart);
        return $"Найдите «{Target.Caption}» на строке {start + 1}. Ctrl + L {(Lines == 1 ? "выделяет строку" : $"× {Lines} — выделить строки подряд")}.";
    }

    internal override EditorAction Press(EditorKey key)
    {
        if (TabKey(key)) return SwitchTab(key);
        if (key.Motion || key.Control && key.Key == "L")
        {
            var move = Move(key);
            if (move.Shortcut == null) return default;
            if (Selecting && Ready) return Credit(move.Shortcut, move.Title, $"Выделено строк · {Lines}");
            if (Active == Target.File && Current.Anchor != Current.Caret &&
                (Math.Max(Current.Anchor, Current.Caret) > Current.FocusEnd + 1 ||
                 Math.Min(Current.Anchor, Current.Caret) < Current.FocusStart))
                Feedback = "Выделение вышло за границы. Оставьте только отмеченные строки.";
            if (!Selecting) Milestone = Ready ? $"Выделено строк · {Lines}" : "";
            return move;
        }
        if (!key.Control || key.Key is not ("/" or "NumDivide")) return default;
        if (Selecting || !Ready)
            return Miss("Ctrl + /", "Комментарий", "Сначала выделите весь отмеченный блок без соседних строк.");
        bool reversed = Current.Anchor > Current.Caret;
        int start = Current.FocusStart;
        bool newline = Math.Max(Current.Caret, Current.Anchor) > Current.FocusEnd;
        string replacement = Enabling ? Target.Active : Target.Disabled;
        Current.Insert(replacement);
        int end = start + replacement.Length + (newline ? 1 : 0);
        Current.Place(reversed ? end : start);
        Current.Place(reversed ? start : end, true);
        var result = Credit("Ctrl + /", "Комментарий", Enabling ? Output : "Пробный блок отключён");
        if (!Complete) MarkBlock();
        return result;
    }

    internal override void Demonstrate(LivePreview demo)
    {
        if (Complete) return;
        demo.Start(Task, "Переключение комментария оставляет выделенные строки на месте.");
        ShowFile(demo, Target.File);
        if (Selecting || !Ready)
        {
            ShowLine(demo, Current.FocusStart);
            // Home collapses even a backward or oversized selection. Ctrl+L
            // can then expand from any column in the first marked line.
            if (Current.Anchor != Current.Caret) demo.Tap("Home", "Снимите прежнее выделение.");
            demo.Tap("Ctrl+L", "Выделите отмеченный блок. Каждое нажатие добавляет строку.", Lines);
        }
        if (!Selecting && Ready) demo.Tap("Ctrl+/", Enabling ? "Рабочие строки включены." : "Пробные строки отключены.");
        if (demo.Count < 3) demo.Frame("", Complete ? "Рабочий код готов." : Task);
    }
}
