using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// The public assignments share the editor session lifecycle. An archived route
// name (or a catalog index supplied by a client) is never treated as a mission.
internal sealed record FieldEntry(string App, int Index, EditorLesson Lesson, string Skill, bool Basics = false)
{
    internal BroadcastDeal Story { get; init; }
    internal string Id => Lesson.Id;
    internal EditorLesson ScoreKey(bool windows) => windows && (App is "terminal" or "workday" or "circle" || Story != null && App == "windows")
        ? Lesson with { Id = Id + "-windows" } : Lesson;
}

internal static partial class FieldCatalog
{
    private static readonly Lazy<FieldEntry[]> Ubuntu = new(() => Build(false));
    private static readonly Lazy<FieldEntry[]> Windows = new(() => Build(true));
    private static FieldEntry[] Items(bool windows) => (windows ? Windows : Ubuntu).Value;

    private static FieldEntry[] Build(bool windows)
    {
        var entries = new List<FieldEntry>();
        void Add(string app, int i, string title, string description, string keys, int total, string skill) =>
            entries.Add(new(app, i, new($"field-{app}-{i + 1:00}", title, description, keys, total), skill));

        var console = FieldTerminal.Catalog();
        for (int i = 0; i < console.Length; i++)
        {
            var (title, description, total) = console[i];
            Add("terminal", i, title, description, windows ? "PowerShell · Tab · ↑" : "Bash · Tab · ↑", total,
                ConsoleSkills[i]);
        }
        foreach (var lesson in TerminalCourse.Catalog(windows))
            entries.Add(new("terminal", lesson.Index, lesson.Card, BasicSkills[lesson.Index], Basics: true));
        RegisterPlans(windows, Add);
        var ids = new HashSet<string>(StringComparer.Ordinal) { NightExpressSession.Id };
        foreach (var lesson in entries.Select(e => e.Lesson).Concat(EditorLesson.Training))
        {
            if (!ids.Add(lesson.Id) || string.IsNullOrEmpty(LiveBadges.For(lesson.Id)))
                throw new InvalidOperationException("Повтор номера или отсутствует значок занятия " + lesson.Id);
        }
        return entries.ToArray();
    }

    private static readonly string[] BasicSkills =
    [
        "Чтение и повтор команды", "Переход между папками", "Пути с пробелами", "Папка для выдачи",
        "Копирование с новым именем", "Переименование и перенос", "Поиск слова и фразы", "Перезапись и добавление",
        "Последние строки журнала", "Сборка набора файлов"
    ];
    private static readonly string[] ConsoleSkills =
    [
        "Фильтр и выдержка", "Слежение и остановка", "Перенос по метке", "Выбор версии по описи",
        "Реестр без дублей", "Сопоставление двух журналов", "Очистка очереди печати", "Сборка манифеста",
        "Поиск записей по номеру", "Поиск во вложенных папках"
    ];

    internal static FieldEntry Find(string id, bool windows) =>
        Array.Find(Items(windows), entry => entry.Id == id)
        ?? throw new InvalidOperationException("Эта миссия недоступна в выбранной среде.");

    internal static IEnumerable<object> Assignments(string app, bool windows, StudioProfile profile, bool basics = false)
    {
        if (!basics && app == "code") yield return NightExpressSession.Catalog(profile);
        foreach (var item in Items(windows).Where(entry => entry.App == app && entry.Basics == basics))
        {
            var lesson = item.Lesson;
            yield return new
            {
                lesson.Id, lesson.Title, lesson.Description, lesson.Shortcuts, item.Skill,
                icon = LiveBadges.For(item.Id), total = lesson.Steps, available = true,
                best = SelectionTraining.Record(item.ScoreKey(windows).Best(profile), lesson.Steps)
            };
        }
    }
}
