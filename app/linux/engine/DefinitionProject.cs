using System;

namespace TouchTypingStudio;

// Each lookup preserves the call-site caret. Back only returns to the caller.
// The next symbol is a target, never an implicit cursor movement.
internal sealed class DefinitionProject : EditorProject
{
    internal sealed record Label(string Title, string Module, string First, string Left, string Second, string Right);
    internal static readonly Label[] Bank =
    [
        new("Лифт пропускает этаж", "elevator", "button", "Кнопка без цифры", "floor", "Уровень −1"),
        new("Кто-то ждёт у двери", "intercom", "voice", "Голос Ники", "reply", "Выключи свет"),
        new("Двойник диспетчера", "dispatch", "clock", "Встреча в 00:17", "entrance", "Чёрный ход"),
        new("Карта для слепых", "corridor", "start", "Арка с глазом", "finish", "Дверь без ручки"),
        new("Телефон в бетоне", "receiver", "phone", "Красная трубка", "rings", "Три гудка"),
        new("Станция наизнанку", "metro", "stop", "Конечная «Реверс»", "exit", "Лестница вниз"),
        new("Квартира 0", "apartment", "door", "За дверью № 0", "route", "Налево за штору"),
        new("Проводник без лица", "courier", "alias", "Посыльный «Моль»", "sign", "Белая перчатка"),
        new("Часы идут назад", "clockwork", "hour", "Без минуты полночь", "signal", "Двойной звонок"),
        new("Радио в подвале", "studio", "studio_name", "Радио «Изнанка»", "light", "Красная лампа")
    ];

    private readonly Label label;
    private readonly bool windows;
    private bool Returning => Active == 1;
    private string Symbol => Solved < 2 ? label.First : label.Second;
    internal bool Windows => windows;
    private string BackShortcut => windows ? "Alt + ←" : "Ctrl + Alt + −";
    private string Value => Solved < 2 ? label.Left : label.Right;

    internal DefinitionProject(Label item, bool windows)
        : base(item.Title, "Узнайте две детали пути в подпольную студию")
    {
        label = item;
        this.windows = windows;
        Files = [
            new("card.py", $"from {item.Module} import {item.First}, {item.Second}\n\n" +
                $"title = {item.First}()\nextra = {item.Second}()\nprint(title, extra, sep=' · ')\n"),
            new($"{item.Module}.py", $"def {item.First}():\n    return '{item.Left}'\n\n\ndef {item.Second}():\n    return '{item.Right}'\n")
        ];
        LocateCall();
    }

    private void LocateCall(bool place = true)
    {
        int start = Current.Text.IndexOf(Symbol + "()", StringComparison.Ordinal);
        if (place) Current.Place(start);
        Current.Mark(start, start + Symbol.Length);
    }

    internal override bool AllowRepeat => true;
    private bool OnTarget => Current.Caret >= Current.FocusStart && Current.Caret <= Current.FocusEnd;
    internal override string Task => Returning ? $"Вернитесь к вызову {Symbol}() в card.py" :
        OnTarget ? $"Перейдите к определению {Symbol}()" : $"Поставьте курсор на вызов {Symbol}() в card.py";
    internal override string Guidance()
    {
        if (Returning) return BackShortcut + " — назад к месту вызова";
        if (OnTarget) return "F12 — перейти к определению функции";
        int first = Current.Text.IndexOf(label.First + "()", StringComparison.Ordinal);
        return Solved == 2 && Current.Caret >= first && Current.Caret <= first + Math.Min(label.First.Length, label.Second.Length)
            ? $"↓ — к вызову {Symbol}() на следующей строке"
            : $"Стрелками переместите курсор на подсвеченное имя {Symbol} в строке {(Solved == 0 ? 3 : 4)}.";
    }
    internal override ProjectArtifact Artifact => Preview("label", "МАРШРУТ",
        "Соберите маршрут по двум зацепкам", $"Найдено · {label.Left}", $"{label.Left} · …", $"Найдено · {label.Right}");
    internal override string Output => $"{label.Left} · {label.Right}";
    internal override string FileName => $"{Files[1].Name} + {Files[0].Name}";
    internal override string Code => $"# {Files[1].Name}\n{Files[1].Text}\n# {Files[0].Name}\n{Files[0].Text}";
    internal override EditorAction Press(EditorKey key)
    {
        if (key.Motion && !key.Alt) return Move(key);
        if (!Returning)
        {
            if (!OnTarget)
                return Miss("F12", "К определению", $"Сначала поставьте курсор на {Symbol}() в подсвеченной строке.");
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
        var action = Credit(BackShortcut, "К вызову", Solved == 1 ? $"Маршрут · {label.Left} · …" : Output);
        if (!Complete) LocateCall(place: false);
        return action;
    }
}
