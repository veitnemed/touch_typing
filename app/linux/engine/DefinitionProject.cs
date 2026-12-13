using System;

namespace TouchTypingStudio;

// Each lookup preserves the call-site caret. Back only returns to the caller.
// The next symbol is a target, never an implicit cursor movement.
internal sealed class DefinitionProject : EditorProject
{
    internal sealed record Definition(string Name, string Value, string Body = null)
    {
        internal string Code => $"def {Name}():\n{Body ?? $"    return '{Value}'"}\n";
    }

    internal sealed record Label(string Title, string Objective, string Module, Definition First, Definition Second);
    internal static readonly Label[] Bank =
    [
        new("Формат выгрузки", "Проверьте, какой формат и кодировка попадут в параметры экспорта.",
            "export_config", new("file_format", "CSV"), new("encoding", "UTF-8", "    return 'utf-8'.upper()")),
        new("Адрес доставки", "Сверьте склад отправления и пункт выдачи по справочнику.",
            "locations", new("sender_site", "Московский склад"), new("pickup_point", "Пункт 7", "    point = 7\n    return f'Пункт {point}'")),
        new("Расписание дежурств", "Уточните начало и конец дежурства в настройках.",
            "schedule", new("opens_at", "09:00", "    hour = 9\n    return f'{hour:02d}:00'"),
            new("closes_at", "18:00", "    hour = 18\n    return f'{hour:02d}:00'")),
        new("Кэш приложения", "Проверьте хранилище кэша и срок хранения в рабочем профиле.",
            "cache_config", new("backend", "Локальный Redis"),
            new("retention", "10 минут", "    seconds = 600\n    return f'{seconds // 60} минут'")),
        new("Шаблон чека", "Проверьте валюту и формат даты, которые подставятся в чек.",
            "billing", new("currency", "RUB"), new("date_format", "ДД.ММ.ГГГГ")),
        new("Параметры отчёта", "Сверьте, какой период и какое подразделение выбраны для сводки.",
            "report_defaults", new("report_period", "Апрель"), new("department", "Поддержка")),
        new("Тема и получатель", "Уточните тему и адрес для уведомлений о возвратах.",
            "notifications", new("subject_line", "Заявка на возврат"),
            new("recipient", "returns@shop.test", "    domain = 'shop.test'\n    return f'returns@{domain}'")),
        new("Пакет перевода", "Проверьте, какой язык и регион открывает действующий профиль.",
            "locale_config", new("language", "Португальский"), new("region", "Бразилия")),
        new("Доступ к документам", "Сверьте роль по умолчанию и видимую ей папку.",
            "permissions", new("default_role", "Читатель"),
            new("shared_folder", "Общие шаблоны", "    return ' '.join(['Общие', 'шаблоны'])")),
        new("Окно обновления", "Уточните день и длительность регламентных работ.",
            "maintenance", new("weekday", "Воскресенье"),
            new("window_length", "30 минут", "    start, end = 60, 90\n    return f'{end - start} минут'"))
    ];

    private readonly Label label;
    private readonly bool windows;
    private bool Returning => Active == 1;
    private Definition CurrentDefinition => Solved < 2 ? label.First : label.Second;
    private string Symbol => CurrentDefinition.Name;
    internal bool Windows => windows;
    private string BackShortcut => windows ? "Alt + ←" : "Ctrl + Alt + −";

    internal DefinitionProject(Label item, bool windows)
        : base(item.Title, item.Objective)
    {
        label = item;
        this.windows = windows;
        Files = [
            new("card.py", $"from {item.Module} import {item.First.Name}, {item.Second.Name}\n\n" +
                $"title = {item.First.Name}()\nextra = {item.Second.Name}()\nprint(title, extra, sep=' · ')\n"),
            new($"{item.Module}.py", $"{item.First.Code}\n\n{item.Second.Code}")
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
        OnTarget ? $"Перейдите к определению {Symbol}(), чтобы прочитать исходное значение" : $"Поставьте курсор на вызов {Symbol}() в card.py";
    internal override string Guidance()
    {
        if (Returning) return BackShortcut + " — назад к месту вызова";
        if (OnTarget) return "F12 — открыть определение. Строка return задаёт результат вызова.";
        int first = Current.Text.IndexOf(label.First.Name + "()", StringComparison.Ordinal);
        return Solved == 2 && Current.Caret >= first && Current.Caret <= first + Math.Min(label.First.Name.Length, label.Second.Name.Length)
            ? $"↓ — к вызову {Symbol}() на следующей строке"
            : $"Стрелками переместите курсор на подсвеченное имя {Symbol} в строке {(Solved == 0 ? 3 : 4)}.";
    }
    internal override ProjectArtifact Artifact => Preview("label", "СВЕРКА ИСТОЧНИКОВ",
        "Нужно проверить оба значения", label.First.Value, $"Записано: {label.First.Value}", label.Second.Value);
    internal override string Output => $"{label.First.Value} · {label.Second.Value}";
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
            return Credit("F12", "К определению", $"{Symbol}() возвращает «{CurrentDefinition.Value}»");
        }
        bool goBack = key.Alt && !key.Shift &&
            (windows ? !key.Ctrl && key.Key == "Left" : key.Ctrl && key.Key == "-");
        if (!goBack)
            return Miss(BackShortcut, "К вызову", "Вернитесь по истории переходов в редакторе.");
        Active = 0;
        var action = Credit(BackShortcut, "К вызову", Solved == 1 ? $"Записано · {label.First.Value}" : Output);
        if (!Complete) LocateCall(place: false);
        return action;
    }
}
