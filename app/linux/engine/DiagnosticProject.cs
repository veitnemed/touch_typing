using System;

namespace TouchTypingStudio;

// The missing separators sit between a string and a number. Unlike two
// neighbouring string literals, these arguments really need a comma in Python.
internal sealed class DiagnosticProject : EditorProject
{
    internal sealed record Order(string Title, string File, string First, string Second);
    internal static readonly Order[] Bank =
    [
        new("Склад ночной сцены", "stage", "Стойка", "Динамик"),
        new("Трафареты для холла", "stencils", "Луна", "Стрелка"),
        new("Печать новой афиши", "posters", "Афиша концерта", "Указатель входа"),
        new("Титры в двух форматах", "subtitles", "Текст титров", "Кадр с подписью"),
        new("Таблички на нулевой", "plates", "Знак этажа", "Схема зала"),
        new("Матовая витрина", "windows", "Матовый лист", "Меловые буквы"),
        new("Сцены на замену", "reels", "Немой ролик", "Чёрный кадр"),
        new("Вечерняя выставка", "exhibit", "Бирка работы", "Табличка автора"),
        new("Подборка для табло", "signage", "Портрет квартала", "Обращение зрителей"),
        new("Звук вместо рекламы", "audio", "Запись хора", "Приветствие ведущих")
    ];

    private readonly int[] gaps;
    private readonly string output, firstLine, firstItem, secondItem;
    private bool Searching => Solved % 2 == 0;
    internal DiagnosticProject(Order item, Random random)
        : base(item.Title, "Исправьте две ошибки в списке для нового показа")
    {
        int first = random.Next(1, 10), second = random.Next(1, 10);
        firstItem = item.First;
        secondItem = item.Second;
        firstLine = $"{item.First} × {first}";
        output = $"{firstLine} · {item.Second} × {second}";
        string prefix = "def line(name, count):\n    return f'{name} × {count}'\n\n";
        string beforeFirst = prefix + $"first = line('{item.First}'";
        string beforeSecond = beforeFirst + $" {first})\nsecond = line('{item.Second}'";
        // Editing is limited to these two positions. The first accepted
        // comma shifts the second gap one column in the flat document.
        gaps = [beforeFirst.Length, beforeSecond.Length + 1];
        Files = [new(item.File + ".py", beforeSecond + $" {second})\n\nprint(first, second, sep=' · ')\n")];
    }

    internal override string Task => Searching ? "Перейдите к следующей ошибке в файле" :
        "Вставьте запятую между названием и количеством";
    internal override string Guidance() => Searching ? "F8 — перейти к следующей проблеме" :
        "Запятая после кавычки. EN — справа от M, RU — Shift + клавиша с точкой.";
    internal override ProjectArtifact Artifact => Preview("receipt", "СМЕНА ПОКАЗА",
        "Проверьте количество для двух позиций", $"{firstItem} · нужна запятая", firstLine,
        $"{secondItem} · нужна запятая");
    internal override string Output => output;

    internal override EditorAction Press(EditorKey key)
    {
        if (Searching)
        {
            if (!(key.Bare && key.Key == "F8"))
                return Miss("F8", "К ошибке", "Используйте переход к следующей проблеме редактора.");
            int point = gaps[Solved / 2];
            Current.Place(point);
            Current.Mark(point, point + 1);
            return Credit("F8", "К ошибке", $"Строка {Solved / 2 + 4} · пропущена запятая");
        }
        if (key.Printable != ',')
            return Miss(",", "Вставить запятую", "Курсор уже у ошибки. Нужно разделить два аргумента.");
        Current.Mark(Current.Caret, Current.Caret);
        Current.Insert(",");
        Current.Mark(-1, -1);
        return Credit(",", "Вставить запятую", $"Исправлено ошибок · {Solved / 2 + 1} из 2");
    }
}
