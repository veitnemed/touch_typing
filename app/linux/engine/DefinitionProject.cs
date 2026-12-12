using System;

namespace TouchTypingStudio;

// Follow the two lookups behind a label. On return the evidence is filled
// in and the next call is selected. An ordinary file switch is not "Back".
internal sealed class DefinitionProject : EditorProject
{
    internal sealed record Label(string Title, string Module, string First, string Left, string Second, string Right);
    internal static readonly Label[] Bank =
    [
        new("Бирка для посылки", "shipping", "city", "Рига", "shelf", "Стеллаж 8"),
        new("Киноафиша", "cinema", "film", "Северное лето", "showtime", "19:20"),
        new("Табло вокзала", "station", "direction", "Озёрная", "platform", "Путь 5"),
        new("Напиток дня", "menu", "drink", "Какао", "topping", "Корица"),
        new("Походный маршрут", "trail", "start", "Водопад", "finish", "Перевал"),
        new("Любимая пластинка", "records", "artist", "Метеоры", "album", "Зелёный винил"),
        new("Пропуск в читальный зал", "library", "room", "Рукописи", "desk", "Стол 12"),
        new("Лодочная станция", "harbour", "boat", "Бриз", "pier", "Причал 3"),
        new("Выставка", "gallery", "author", "Лев Невский", "painting", "Набережная"),
        new("Путеводитель", "guide", "museum", "Дом часов", "street", "Садовая, 6")
    ];

    private readonly Label label;
    private readonly bool windows;
    private bool Returning => Active == 1;
    private string Symbol => Solved < 2 ? label.First : label.Second;
    private string BackShortcut => windows ? "Alt + ←" : "Ctrl + Alt + −";
    private string Value => Solved < 2 ? label.Left : label.Right;

    internal DefinitionProject(Label item, bool windows)
        : base(item.Title, "Проверьте два источника и соберите подпись")
    {
        label = item;
        this.windows = windows;
        Files = [
            new("card.py", $"from {item.Module} import {item.First}, {item.Second}\n\n" +
                $"title = {item.First}()\ndetail = {item.Second}()\nprint(title, detail, sep=' · ')\n"),
            new($"{item.Module}.py", $"def {item.First}():\n    return '{item.Left}'\n\n\ndef {item.Second}():\n    return '{item.Right}'\n")
        ];
        LocateCall();
    }

    private void LocateCall()
    {
        int start = Current.Text.IndexOf(Symbol + "()", StringComparison.Ordinal);
        Current.Place(start);
        Current.Mark(start, start + Symbol.Length);
    }

    internal override string Task => Returning ? $"Вернитесь к вызову {Symbol}() в card.py" :
        $"Перейдите к определению {Symbol}()";
    internal override string Guidance() => Returning ? BackShortcut + " — назад к месту вызова" :
        "F12 — перейти к определению функции";
    internal override string Output => $"{label.Left} · {label.Right}";
    internal override string FileName => $"{Files[1].Name} + {Files[0].Name}";
    internal override string Code => $"# {Files[1].Name}\n{Files[1].Text}\n# {Files[0].Name}\n{Files[0].Text}";
    internal override EditorAction Press(EditorKey key)
    {
        if (!Returning)
        {
            if (!(key.Bare && key.Key == "F12"))
                return Miss("F12", "К определению", $"Откройте реализацию {Symbol}() прямо из строки вызова.");
            Active = 1;
            LocateCall();
            return Credit("F12", "К определению", $"{Symbol}() возвращает «{Value}»");
        }
        bool goBack = key.Alt && !key.Shift &&
            (windows ? !key.Ctrl && key.Key == "Left" : key.Ctrl && key.Key == "-");
        if (!goBack)
            return Miss(BackShortcut, "К вызову", "Вернитесь по истории переходов в редакторе.");
        Active = 0;
        var action = Credit(BackShortcut, "К вызову", Solved == 1 ? $"Подпись · {label.Left} · …" : Output);
        if (!Complete) LocateCall();
        return action;
    }
}
