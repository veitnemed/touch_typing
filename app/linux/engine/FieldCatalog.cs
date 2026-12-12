using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// The public assignments share the editor session lifecycle. An archived route
// name (or a catalog index supplied by a client) is never treated as a mission.
internal sealed record FieldEntry(string App, int Index, EditorLesson Lesson, bool Basics = false)
{
    internal string Id => Lesson.Id;
    internal EditorLesson ScoreKey(bool windows) => windows && App is "terminal" or "workday" or "circle"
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
        void Add(string app, int i, string title, string description, string keys, int total) =>
            entries.Add(new(app, i, new($"field-{app}-{i + 1:00}", title, description, keys, total)));

        var console = FieldTerminal.Catalog();
        for (int i = 0; i < console.Length; i++)
        {
            var (title, description, total) = console[i];
            Add("terminal", i, title, description, windows ? "PowerShell · Tab · ↑" : "Bash · Tab · ↑", total);
        }
        foreach (var lesson in TerminalCourse.Catalog(windows))
            entries.Add(new("terminal", lesson.Index, lesson.Card, Basics: true));
        RegisterPlans(windows, Add);
        return entries.ToArray();
    }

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
                lesson.Id, lesson.Title, lesson.Description, lesson.Shortcuts, icon = LiveBadges.For(item.Id), total = lesson.Steps, available = true,
                best = SelectionTraining.Record(item.ScoreKey(windows).Best(profile), lesson.Steps)
            };
        }
    }
}
