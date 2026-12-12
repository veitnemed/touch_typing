using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record EditorLesson(string Id, string Title, string Description, string Shortcuts)
{
    internal const string Assembly = "selection-tabs";
    internal const string Cells = "run-cells";
    internal const string Definitions = "definitions";
    internal const string Comments = "comments";
    internal const string Diagnostics = "diagnostics";
    internal const string Search = "quick-open";

    private static readonly EditorLesson[] All =
    [
        new(Assembly, "Сборка скриптов", "Переносите строки и фрагменты между двумя файлами.", "Ctrl+L · Ctrl+C · Ctrl+Tab · Ctrl+V"),
        new(Cells, "Вкладки и ячейки", "Запустите нужные ячейки и постройте график.", "Alt+1…4 · Ctrl+Enter"),
        new(Definitions, "К определению и обратно", "Найдите источник каждого значения и вернитесь к вызову.", "F12 · Ctrl+Alt+−"),
        new(Comments, "Комментарии", "Отключите черновик и включите чистовую версию.", "Ctrl+L · Ctrl+/"),
        new(Diagnostics, "Поиск ошибок", "Перейдите к ошибкам и восстановите пропущенные запятые.", "F8 · запятая"),
        new(Search, "Быстрое открытие", "Соберите пару файлов по коротким фрагментам имён.", "Ctrl+P · Enter")
    ];

    internal static EditorLesson Find(string id) => string.IsNullOrEmpty(id) ? All[0] :
        Array.Find(All, lesson => lesson.Id == id) ?? throw new InvalidOperationException("Эта тренировка пока закрыта.");

    internal static object Catalog(StudioProfile profile, string environment) =>
        All.Select(lesson => new {
            lesson.Id, lesson.Title, lesson.Description, available = true, total = EditorProject.Total,
            shortcuts = lesson.Id == Definitions && environment == "windows" ? "F12 · Alt+←" : lesson.Shortcuts,
            best = SelectionTraining.Record(lesson.Best(profile))
        });

    internal object Next()
    {
        int next = Array.IndexOf(All, this) + 1;
        return next < All.Length ? new { All[next].Id, All[next].Title } : null;
    }

    // Keep the 2.8.13 field for compatibility. A record from a different
    // lesson, including the retired editor drill, cannot beat this one.
    internal SelectionRecord Best(StudioProfile profile)
    {
        if (Id == Assembly) return profile?.AssemblyBest;
        return profile?.EditorLessonBests?.Where(r => r?.Lesson == Id && SelectionTraining.Valid(r.Best))
            .Select(r => r.Best).OrderBy(r => r.Errors).ThenBy(r => r.Seconds).FirstOrDefault();
    }

    internal bool Submit(StudioProfile profile, SelectionRecord attempt)
    {
        var previous = Best(profile);
        if (SelectionTraining.Valid(previous) && (previous.Errors < attempt.Errors ||
            previous.Errors == attempt.Errors && previous.Seconds <= attempt.Seconds)) return false;
        if (Id == Assembly) profile.AssemblyBest = attempt;
        else
        {
            profile.EditorLessonBests ??= [];
            profile.EditorLessonBests.RemoveAll(r => r == null || r.Lesson == Id);
            profile.EditorLessonBests.Add(new() { Lesson = Id, Best = attempt });
        }
        return true;
    }
}

// Each exercise draws from its own shuffled bag. Replaying a lesson cannot
// exhaust another lesson's examples or repeat the previous five in order.
internal sealed class EditorDeck(Random random)
{
    private readonly AssemblyScripts scripts = new(random);
    private readonly Dictionary<string, ProjectBag> bags = new(StringComparer.Ordinal);

    // Independent shuffled decks. If a future bank isn't a multiple of the
    // lesson length, deal across the boundary without duplicating a project.
    private sealed class ProjectBag(int size)
    {
        private readonly int[] order = Enumerable.Range(0, size).ToArray();
        private int next = size;
        private int last = -1;

        internal int[] Take(Random rng)
        {
            if (order.Length < EditorProject.Count)
                throw new InvalidOperationException("Для урока нужно больше разных проектов.");
            int[] batch = new int[EditorProject.Count];
            for (int i = 0; i < batch.Length; i++)
            {
                if (next == order.Length)
                {
                    rng.Shuffle(order);
                    next = 0;
                    if (i == 0 && order[0] == last) (order[0], order[1]) = (order[1], order[0]);
                    if (i > 0)
                    {
                        // Move the already dealt tail behind the unused projects.
                        int slot = 0;
                        for (int j = 0; j < order.Length; j++)
                        {
                            if (Array.IndexOf(batch, order[j], 0, i) >= 0) continue;
                            (order[slot], order[j]) = (order[j], order[slot]);
                            slot++;
                        }
                    }
                }
                batch[i] = last = order[next++];
            }
            return batch;
        }
    }

    internal EditorProject[] Deal(EditorLesson lesson, bool windows)
    {
        if (lesson.Id == EditorLesson.Assembly)
            return Array.ConvertAll(scripts.Deal(), p => (EditorProject)new SelectionEditor(p));

        int bankSize = lesson.Id switch
        {
            EditorLesson.Cells => CellProject.Bank.Length,
            EditorLesson.Definitions => DefinitionProject.Bank.Length,
            EditorLesson.Comments => CommentProject.Bank.Length,
            EditorLesson.Diagnostics => DiagnosticProject.Bank.Length,
            EditorLesson.Search => FileSearchProject.Bank.Length,
            _ => throw new InvalidOperationException("Урок недоступен.")
        };
        if (!bags.TryGetValue(lesson.Id, out var bag)) bags[lesson.Id] = bag = new(bankSize);
        int[] indices = bag.Take(random);
        int[] tabs = lesson.Id == EditorLesson.Cells ? CellProject.TabOrder(random) : null;
        var result = new EditorProject[EditorProject.Count];
        for (int i = 0; i < result.Length; i++)
        {
            int index = indices[i];
            result[i] = lesson.Id switch
            {
                EditorLesson.Cells => new CellProject(CellProject.Bank[index], tabs[2 * i], tabs[2 * i + 1], random),
                EditorLesson.Definitions => new DefinitionProject(DefinitionProject.Bank[index], windows),
                EditorLesson.Comments => new CommentProject(CommentProject.Bank[index], i),
                EditorLesson.Diagnostics => new DiagnosticProject(DiagnosticProject.Bank[index], random),
                EditorLesson.Search => new FileSearchProject(FileSearchProject.Bank[index], random),
                _ => throw new InvalidOperationException("Урок недоступен.")
            };
        }
        return result;
    }
}
