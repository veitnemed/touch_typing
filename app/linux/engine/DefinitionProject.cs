using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Each lookup preserves the call-site caret. Back only returns to the caller.
// The next symbol is a target, never an implicit cursor movement.
internal sealed class DefinitionProject : EditorNavigationProject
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

    private readonly record struct Site(int File, int Start, int End);
    private readonly record struct Lookup(Definition Definition, Site Call, Site Declaration);
    private readonly record struct Visit(int File, int Anchor, int Caret, bool Confirmed);
    private readonly Label label;
    private readonly bool windows;
    private const string Entry = "card.py";
    private readonly Lookup[] lookups;
    private readonly List<Visit> history = [];
    private bool Returning => Solved % 2 == 1;
    private Lookup Target => lookups[Solved < 2 ? 0 : 1];
    private string Symbol => Target.Definition.Name;
    private string Caller => Files[Target.Call.File].Name;
    private string BackShortcut => EditorLesson.BackKey(windows).Replace("+", " + ");
    private string BackKey => windows ? "Alt+Left" : "Ctrl+Alt+-";

    internal DefinitionProject(Label item, bool windows, int layout, bool alternate)
        : base(item.Title, item.Objective)
    {
        label = item;
        this.windows = windows;
        string nameA = item.First.Name, nameB = item.Second.Name;
        const string otherCaller = "check.py";
        string module = item.Module + ".py", extraModule = item.Module + "_extra.py";
        string callA = $"title = {nameA}()", callB = $"extra = {nameB}()";
        string header = $"# {item.Title}\n# {item.Objective}\n\n";
        const string output = "print(title, extra, sep=' · ')\n";
        string usingBoth = $"from {item.Module} import {nameA}, {nameB}\n\n";
        string uses = alternate ? $"{callB}\n\n# Значение для основной строки\n{callA}\n" :
            $"{callA}\n\n# Дополнительная настройка для той же сводки\n{callB}\n";
        string implementations = alternate ? item.Second.Code + "\n" + item.First.Code : item.First.Code + "\n" + item.Second.Code;
        string fileA = Entry, fileB = Entry, definitionA = module, definitionB = module;
        switch (layout)
        {
            case 0:
                Files = [new(Entry, header + usingBoth + uses + output), new(module, header + implementations)];
                break;
            case 1:
                definitionA = Entry;
                Files = [new(Entry, header + $"from {item.Module} import {nameB}\n\n" + item.First.Code + "\n" + uses + output),
                    new(module, header + item.Second.Code)];
                break;
            case 2:
                fileB = otherCaller;
                var card = new AssemblyDocument(Entry, header + $"from {item.Module} import {nameA}\nfrom check import extra\n\n{callA}\n{output}");
                var check = new AssemblyDocument(otherCaller, $"# Дополнительные параметры: {item.Title}\n" +
                    $"from {item.Module} import {nameB}\n\n{callB}\n");
                var source = new AssemblyDocument(module, header + implementations);
                Files = alternate ? [check, source, card] : [source, card, check];
                break;
            case 3:
                definitionA = definitionB = Entry;
                Files = [new(Entry, header + implementations + "\n# Итоговые параметры\n\n" + uses + output)];
                if (alternate) Current.Place(Current.Text.Length);
                break;
            default:
                definitionB = extraModule;
                callA = callB = alternate ? $"extra, title = {nameB}(), {nameA}()" : $"title, extra = {nameA}(), {nameB}()";
                var result = new AssemblyDocument(Entry, header +
                    $"from {item.Module} import {nameA}\nfrom {item.Module}_extra import {nameB}\n\n{callA}\n{output}");
                Files = [new(module, header + item.First.Code), result, new(extraModule, header + item.Second.Code)];
                Active = 1;
                break;
        }
        lookups = [new(item.First, FindSite(fileA, callA, nameA + "()", nameA.Length),
            FindSite(definitionA, "def " + nameA + "():", nameA + "()", nameA.Length)),
            new(item.Second, FindSite(fileB, callB, nameB + "()", nameB.Length),
            FindSite(definitionB, "def " + nameB + "():", nameB + "()", nameB.Length))];
        MarkTarget();
    }

    private Site FindSite(string file, string line, string token, int length)
    {
        int index = Array.FindIndex(Files, document => document.Name == file);
        int position = Files[index].Text.IndexOf(line, StringComparison.Ordinal);
        int column = line.IndexOf(token, StringComparison.Ordinal);
        if (position < 0 || column < 0) throw new InvalidOperationException("Не найдено место вызова или определения.");
        int start = position + column;
        return new(index, start, start + length);
    }

    private void MarkTarget()
    {
        var site = Returning ? Target.Declaration : Target.Call;
        Mark(site.File, site.Start, site.End);
    }

    private bool At(Site site) => Active == site.File && Current.Caret >= site.Start && Current.Caret <= site.End;
    internal override bool AllowRepeat => true;
    internal override string TargetFile => Returning ? Files[Target.Declaration.File].Name : Caller;
    internal override string Task => Returning ? $"Вернитесь к вызову {Symbol}() в {Caller}" :
        At(Target.Call) ? $"Перейдите к определению {Symbol}(), чтобы прочитать исходное значение" :
        $"Поставьте курсор на вызов {Symbol}() в {Caller}";
    internal override string Guidance()
    {
        if (Returning) return BackShortcut + $" — по истории к {Symbol}() в {Caller}";
        if (Active != Target.Call.File) return $"Ctrl + Page Up / Page Down — к вкладке {Caller}";
        if (At(Target.Call)) return "F12 — открыть определение. Строка return задаёт результат вызова.";
        return $"Найдите вызов {Symbol}() на строке {Row(Current, Target.Call.Start) + 1} и поставьте каретку на имя.";
    }
    internal override ProjectArtifact Artifact => Preview("label", "СВЕРКА ИСТОЧНИКОВ",
        "Нужно проверить оба значения", label.First.Value, $"Записано: {label.First.Value}", label.Second.Value);
    internal override string Output => $"{label.First.Value} · {label.Second.Value}";
    internal override string FileName => Entry;
    internal override string Code => string.Join("\n", Files.Select(file => $"# {file.Name}\n{file.Text}"));

    private EditorAction GoToDefinition()
    {
        int lookup = Array.FindIndex(lookups, item => At(item.Call));
        if (lookup < 0)
            return Miss("F12", "К определению", Returning ? $"Вернитесь по истории к {Symbol}() в {Caller}." :
                $"Поставьте каретку на имя в вызове {Symbol}() в {Caller}.");
        var target = lookups[lookup];
        bool correct = !Returning && target == Target;
        history.Add(new(Active, Current.Anchor, Current.Caret, correct));
        Active = target.Declaration.File;
        Current.Place(target.Declaration.Start);
        if (!correct)
            return Miss("F12", "К определению", $"Открыто определение {target.Definition.Name}(). Вернитесь к нужному вызову.",
                Returning ? Guidance() : BackShortcut + " — вернуться к предыдущему месту");
        var result = Credit("F12", "К определению", $"{Symbol}() возвращает «{Target.Definition.Value}»");
        MarkTarget();
        return result;
    }

    private EditorAction Return()
    {
        if (history.Count == 0) return default;
        var origin = history[^1];
        history.RemoveAt(history.Count - 1);
        Active = origin.File;
        Current.Place(origin.Anchor);
        Current.Place(origin.Caret, true);
        ClearFeedback();
        if (!origin.Confirmed) return new(BackShortcut, "Назад по истории");
        var result = Credit(BackShortcut, "К вызову", Solved == 1 ? $"Записано · {label.First.Value}" : Output);
        if (!Complete) MarkTarget();
        return result;
    }

    internal override EditorAction Press(EditorKey key)
    {
        if (TabKey(key))
        {
            if (Files.Length > 1) history.Add(new(Active, Current.Anchor, Current.Caret, false));
            return SwitchTab(key);
        }
        if (key.Motion && !key.Alt) return Move(key);
        if (key.Bare && key.Key == "F12") return GoToDefinition();
        bool windowsBack = key.Alt && !key.Shift && !key.Ctrl && key.Key == "Left";
        bool ubuntuBack = key.Alt && !key.Shift && key.Ctrl && key.Key == "-";
        if (windows ? windowsBack : ubuntuBack) return Return();
        if (Returning && (windowsBack || ubuntuBack))
            return Miss(BackShortcut, "К вызову", "Для этого рабочего профиля используйте его команду перехода назад.");
        return default;
    }

    internal override void CopyWorkspace(EditorNavigationProject live)
    {
        base.CopyWorkspace(live);
        history.AddRange(((DefinitionProject)live).history);
    }

    internal override void Demonstrate(LivePreview demo)
    {
        if (Complete) return;
        demo.Start(Task, "Переход открывает определение имени под кареткой и запоминает место вызова.");
        if (!Returning)
        {
            ShowFile(demo, Target.Call.File);
            ShowLine(demo, Target.Call.Start);
            if (!At(Target.Call) && Current.Anchor != Current.Caret)
                demo.Tap("Home", "Снимите прежнее выделение.");
            int distance = Target.Call.Start - Current.Caret;
            if (!At(Target.Call) && distance != 0)
                demo.Tap(distance > 0 ? "Right" : "Left", $"Поставьте каретку на имя {Symbol}.", Math.Abs(distance));
            demo.Tap("F12", "В строке return видно исходное значение.");
        }
        if (Returning)
        {
            int confirmed = history.FindLastIndex(visit => visit.Confirmed);
            if (confirmed >= 0)
            {
                int intermediate = history.Count - confirmed - 1;
                if (intermediate > 0)
                    demo.Tap(BackKey, "Вернитесь через промежуточные вкладки к определению.", intermediate);
                demo.Tap(BackKey, "Вернитесь к сохранённому месту вызова.");
            }
        }
        if (demo.Count < 3) demo.Frame("", Complete ? "Оба исходных значения проверены." : Task);
    }
}
