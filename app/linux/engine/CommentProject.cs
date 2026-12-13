using System;
using System.Linq;

namespace TouchTypingStudio;

// A line comment applies to every touched line, except a trailing empty
// selection at column zero. The learner may reach the range in either direction.
internal sealed class CommentProject : EditorProject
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

    private readonly Revision revision;
    private readonly string draft, final;
    private bool Enabling => Solved >= 2;
    private string Block => Enabling ? final : draft;
    private int Lines => Block.Count(c => c == '\n') + 1;
    private bool Ready
    {
        get
        {
            int start = Math.Min(Current.Caret, Current.Anchor);
            int end = Math.Max(Current.Caret, Current.Anchor);
            // Ctrl+L and Shift+Down include the newline. Shift+End stops just before it.
            // Touching part of the target would toggle the comment in a real editor,
            // but this exercise also requires selecting the indicated lines in full.
            return start == Current.FocusStart &&
                   (end == Current.FocusEnd || end == Current.FocusEnd + 1 && Current.Text[Current.FocusEnd] == '\n');
        }
    }

    private const string TemporaryBlock = "Временный блок";
    private const string WorkBlock = "Рабочий блок";
    private static string Comment(string text) => "# " + text.Replace("\n", "\n# ");

    internal CommentProject(Revision item, int index) : base(item.Title, item.Objective)
    {
        revision = item;
        draft = item.Temporary.Code(1 + index / 2);
        final = Comment(item.Work.Code(1 + (index + 1) / 2));
        Files = [new(item.File + ".py", $"# {TemporaryBlock}\n{draft}\n\n# {WorkBlock}\n{final}\n")];
        Locate();
    }

    private void Locate()
    {
        int start = Current.Text.IndexOf(Block, StringComparison.Ordinal);
        Current.Place(start);
        Current.Mark(start, start + Block.Length);
    }

    internal override bool AllowRepeat => true;
    internal override ProjectArtifact Artifact => Preview("poster", "РАБОЧИЙ РЕЖИМ",
        revision.Temporary.Caption, "Временный блок выделен", "Временный блок отключён", "Рабочий блок выделен");
    internal override string Output => $"{revision.Work.Caption}: {revision.Result}";
    internal override string Task => Ready ?
        (Enabling ? "Раскомментируйте строки рабочего блока" : "Закомментируйте строки временного блока") :
        $"Выделите {(Lines == 1 ? "строку" : $"{Lines} строки")} в блоке «{(Enabling ? WorkBlock : TemporaryBlock)}»";
    internal override string Guidance()
    {
        if (Ready) return $"Ctrl + / — {(Enabling ? "убрать" : "добавить")} комментарий в каждой строке";
        if (Current.Anchor == Current.FocusStart && Current.Caret > Current.FocusEnd + 1)
            return "Shift + ↑ — уберите лишние строки снизу";
        if ((Current.Anchor == Current.FocusEnd || Current.Anchor == Current.FocusEnd + 1) &&
            Current.Caret < Current.FocusStart)
            return "Shift + ↓ — уберите лишние строки сверху";
        return Lines == 1 ? "На отмеченной строке нажмите Ctrl + L" :
            $"С первой отмеченной строки нажмите Ctrl + L {Lines} раза";
    }

    internal override EditorAction Press(EditorKey key)
    {
        if (key.Motion || key.Control && key.Key == "L")
        {
            var move = Move(key);
            if (move.Shortcut == null) return default;
            if (Solved % 2 == 0 && Ready)
                return Credit(move.Shortcut, move.Title, $"Выделено строк · {Lines}");
            if (Math.Max(Current.Anchor, Current.Caret) > Current.FocusEnd + 1 ||
                Math.Min(Current.Anchor, Current.Caret) < Current.FocusStart)
                Feedback = "Выделение вышло за границы. Оставьте только отмеченные строки.";
            if (Solved % 2 != 0)
                Milestone = Ready ? $"Выделено строк · {Lines}" : "";
            return move;
        }
        if (!Ready)
            return Miss("Ctrl + L", "Выделить строку", "Сначала выделите весь отмеченный блок без соседних строк.");
        if (!key.Control || key.Key is not ("/" or "NumDivide"))
            return Miss("Ctrl + /", "Комментарий", "Выделение готово. Переключите комментарий для всего блока.");
        Current.Insert(Enabling ? final[2..].Replace("\n# ", "\n") : Comment(draft));
        var result = Credit("Ctrl + /", "Комментарий", Enabling ? Output : "Временный блок отключён");
        if (!Complete) Locate();
        return result;
    }
}
