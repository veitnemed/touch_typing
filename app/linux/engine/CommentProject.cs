using System;
using System.Linq;

namespace TouchTypingStudio;

// A line comment applies to every touched line, except a trailing empty
// selection at column zero. The learner may reach the range in either direction.
internal sealed class CommentProject : EditorProject
{
    internal sealed record Revision(string Title, string File, string Label, string Draft, string Final);
    internal static readonly Revision[] Bank =
    [
        new("Ника выходит в эфир", "concert", "Ведущая", "диктор КОНТУРа", "Ника, вживую"),
        new("Погода по указу", "weather", "За окном", "ясное небо", "чёрный снег"),
        new("Титры без ретуши", "credits", "Автор песни", "КОНТУР", "аноним из сектора 7"),
        new("Город не спит", "night", "В городе", "полный покой", "поют с крыш"),
        new("Пятый микрофон", "voice", "На связи", "пресс-служба", "рабочие цеха № 5"),
        new("Незаконный смех", "show", "В программе", "час тишины", "запрещённая сатира"),
        new("День без эха", "rule", "Правило дня", "повторяй за нами", "говори сам"),
        new("Уикенд под запретом", "gig", "Полночь", "конец вещания", "концерт «Вне закона»"),
        new("За стеной", "relay", "Западный район", "не существует", "передаёт привет"),
        new("Дубль цензора", "speech", "Заявление", "монтаж не проводился", "вырезано 43 минуты")
    ];

    private readonly Revision revision;
    private readonly string draft, final;
    private bool Publishing => Solved >= 2;
    private string Block => Publishing ? final : draft;
    private int Lines => Block.Count(c => c == '\n') + 1;
    private string Operation => Publishing ? "Раскомментируйте" : "Закомментируйте";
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

    private static string Message(string label, string value, int lines) => lines switch
    {
        1 => $"print('{label}: {value}')",
        2 => $"value = '{value}'\nprint('{label}:', value)",
        _ => $"label = '{label}'\nvalue = '{value}'\nprint(label, value, sep=': ')"
    };

    private static string Comment(string text) => "# " + text.Replace("\n", "\n# ");

    internal CommentProject(Revision item, int index)
        : base(item.Title, "Отключите текст КОНТУРа и включите вырезанную реплику")
    {
        revision = item;
        draft = Message(item.Label, item.Draft, 1 + index / 2);
        final = Comment(Message(item.Label, item.Final, 1 + (index + 1) / 2));
        Files = [new(item.File + ".py", $"# Черновик\n{draft}\n\n# Для публикации\n{final}\n")];
        Locate();
    }

    private void Locate()
    {
        int start = Current.Text.IndexOf(Block, StringComparison.Ordinal);
        Current.Place(start);
        Current.Mark(start, start + Block.Length);
    }

    internal override bool AllowRepeat => true;
    internal override ProjectArtifact Artifact => Preview("poster", "БЕЗ ЦЕНЗУРЫ",
        $"{revision.Label} · {revision.Draft}", "Старый текст выделен", "Старый текст снят", "Реплика готова к эфиру");
    internal override string Output => $"{revision.Label}: {revision.Final}";
    internal override string Task => Ready ? $"{Operation} выделение" :
        $"Выделите {(Lines == 1 ? "строку" : $"{Lines} строки")} в блоке «{(Publishing ? "Для публикации" : "Черновик")}»";
    internal override string Guidance()
    {
        if (Ready) return $"Ctrl + / — {(Publishing ? "убрать" : "добавить")} комментарий в каждой строке";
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
        Current.Insert(Publishing ? final[2..].Replace("\n# ", "\n") : Comment(draft));
        var result = Credit("Ctrl + /", "Комментарий", Publishing ? Output : "Черновик отключён");
        if (!Complete) Locate();
        return result;
    }
}
