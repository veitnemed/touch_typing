using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record EditorLesson(string Id, string Title, string Description, string Shortcuts,
                                     int Steps = EditorProject.Total, string Headline = "", string Outcome = "")
{
    internal const string Assembly = "selection-tabs";
    internal const string Cells = "run-cells";
    internal const string Definitions = "definitions";
    internal const string Comments = "comments";
    internal const string Diagnostics = "diagnostics";
    internal const string Search = "quick-open";

    private static readonly EditorLesson[] All =
    [
        new(Assembly, "Перенос фрагментов", "Переносите строки и блоки между вкладками. Соберите рабочий файл из проверенного исходника.", "Ctrl+L · Ctrl+C · Ctrl+Tab · Ctrl+V",
            Headline: "Фрагменты перенесены", Outcome: "Исходные файлы сохранены. Готовые программы можно открыть в результатах."),
        new(Cells, "Запуск ячеек", "Запускайте нужные ячейки в блокнотах. Сведите две серии замеров на одном графике.", "Alt+1…4 · Ctrl+Enter",
            Headline: "Графики готовы", Outcome: "Для каждого проекта на графике собраны обе серии измерений."),
        new(Definitions, "Переход к определению", "Открывайте реализацию из строки вызова и возвращайтесь к ней. Сверьте, какие значения попадут в рабочий результат.", "F12 · Ctrl+Alt+−",
            Headline: "Значения сверены", Outcome: "Оба значения в каждом проекте проверены по исходному модулю."),
        new(Comments, "Комментарии в коде", "Включайте и отключайте строки, сохраняя текст. Переключите временное поведение на рабочее.", "Ctrl+L · Ctrl+/",
            Headline: "Рабочие блоки включены", Outcome: "Временные строки остались в файлах как комментарии. При запуске отработают рабочие блоки."),
        new(Diagnostics, "Переход к ошибке", "Найдите запись в панели «Проблемы» или перейдите к ней из редактора. Исправьте знаки в рабочих настройках.", "Ctrl+Shift+M · F8 · Shift+F8",
            Headline: "Ошибки исправлены", Outcome: "Проверьте значения из обоих исправленных файлов."),
        new(Search, "Поиск файла по имени", "Открывайте нужный файл среди похожих имён. Найдите оба рабочих источника проекта.", "Ctrl+P · Enter",
            Headline: "Нужные файлы открыты", Outcome: "В результатах можно сверить имена файлов и найденные в них строки.")
    ];

    internal static IEnumerable<EditorLesson> Training => All;

    internal static EditorLesson Find(string id) => string.IsNullOrEmpty(id) ? All[0] :
        Array.Find(All, lesson => lesson.Id == id) ?? throw new InvalidOperationException("Эта тренировка пока закрыта.");

    internal static object Catalog(StudioProfile profile, string environment) =>
        All.Select(lesson => new {
            lesson.Id, lesson.Title, lesson.Description, icon = LiveBadges.For(lesson.Id), available = true, total = EditorProject.Total,
            skill = LiveCue.EditorSkill(lesson.Id),
            shortcuts = lesson.Id == Definitions && environment == "windows" ? "F12 · Alt+←" : lesson.Shortcuts,
            best = SelectionTraining.Record(lesson.Best(profile)),
            earlierDrill = lesson.Id == Diagnostics ? SelectionTraining.Record(lesson.FindBest(profile, Diagnostics)) : null
        });

    internal object Next()
    {
        int next = Array.IndexOf(All, this) + 1;
        return next < All.Length ? new { All[next].Id, All[next].Title } : null;
    }

    // The Problems workflow takes a different route through twenty steps.
    // Keep the earlier marker drill's benchmark readable by older clients.
    private string RecordKey => Id == Diagnostics ? "diagnostics-problems" : Id;

    // Keep the 2.8.13 assembly field for compatibility.
    internal SelectionRecord Best(StudioProfile profile)
    {
        if (Id == Assembly) return profile?.AssemblyBest;
        return FindBest(profile, RecordKey);
    }

    private SelectionRecord FindBest(StudioProfile profile, string key) =>
        profile?.EditorLessonBests?.Where(r => r?.Lesson == key && SelectionTraining.Valid(r.Best, Steps))
            .Select(r => r.Best).OrderBy(r => r.Errors).ThenBy(r => r.Seconds).FirstOrDefault();

    internal bool Submit(StudioProfile profile, SelectionRecord attempt)
    {
        var previous = Best(profile);
        if (SelectionTraining.Valid(previous, Steps) && (previous.Errors < attempt.Errors ||
            previous.Errors == attempt.Errors && previous.Seconds <= attempt.Seconds)) return false;
        if (Id == Assembly) profile.AssemblyBest = attempt;
        else
        {
            profile.EditorLessonBests ??= [];
            // A longer edition of a mission has a separate benchmark. An
            // older build can still find the score for its original length.
            profile.EditorLessonBests.RemoveAll(r => r == null || r.Lesson == RecordKey &&
                (r.Best == null || r.Best.Correct == Steps));
            profile.EditorLessonBests.Add(new() { Lesson = RecordKey, Best = attempt });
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

    private char previousOpening;

    private int? DiagnosticOpening(int index, bool continuing)
    {
        // Only the introductory project simplifies both documents. Subsequent
        // rounds use the original pair and open on a different repair. Decide
        // once per deal so a demonstration cannot consume a new variant.
        if (!continuing)
        {
            previousOpening = ',';
            return null;
        }
        var pair = DiagnosticProject.Bank[index];
        int file = pair.First.Sign == previousOpening ? 1 : 0;
        previousOpening = (file == 0 ? pair.First : pair.Second).Sign;
        return file;
    }

    internal Func<EditorProject[]> Deal(EditorLesson lesson, bool windows, bool continuing, LiveAdaptation adaptation)
    {
        if (lesson.Id == EditorLesson.Assembly)
        {
            var pieces = scripts.Deal();
            return () => Array.ConvertAll(pieces, p => (EditorProject)new SelectionEditor(p));
        }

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
        // The player and the demonstration have the same cards, tab order and
        // values but separate documents. A replay must not draw another hand.
        var review = lesson.Id == EditorLesson.Diagnostics && adaptation != null
            ? DiagnosticProject.PlanReview(indices, adaptation) : default;
        int? opening = lesson.Id == EditorLesson.Diagnostics ? DiagnosticOpening(indices[0], continuing) : null;
        int seed = random.Next();
        return () => Create(lesson.Id, windows, indices, tabs, opening, review, new Random(seed));
    }

    private static EditorProject[] Create(string id, bool windows, int[] indices, int[] tabs, int? opening, (int Slot, char? Sign) review, Random random)
    {
        var result = new EditorProject[EditorProject.Count];
        for (int i = 0; i < result.Length; i++)
        {
            int index = indices[i];
            result[i] = id switch
            {
                EditorLesson.Cells => new CellProject(CellProject.Bank[index], tabs[2 * i], tabs[2 * i + 1], random),
                EditorLesson.Definitions => new DefinitionProject(DefinitionProject.Bank[index], windows, i, random.Next(2) != 0),
                EditorLesson.Comments => new CommentProject(CommentProject.Bank[index], i, random.Next(2) != 0),
                EditorLesson.Diagnostics => new DiagnosticProject(index, i, random, opening, i == review.Slot ? review.Sign : null),
                EditorLesson.Search => new FileSearchProject(FileSearchProject.Bank[index], random),
                _ => throw new InvalidOperationException("Урок недоступен.")
            };
        }
        return result;
    }
}
