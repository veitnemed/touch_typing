using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal enum EditorExercise { Assembly, Cells, Definitions, Comments, Diagnostics, Search, Navigation }

internal sealed record EditorDrill(EditorExercise Exercise, string Skill, LiveAbility First, LiveAbility Second)
{
    internal LiveAbility At(int solved) => solved % 2 == 0 ? First : Second;
}

internal sealed record EditorLesson(string Id, string Title, string Description, string Shortcuts,
                                     int Steps = EditorProject.Total, string Headline = "", string Outcome = "")
{
    internal const string Assembly = "selection-tabs";
    internal const string Cells = "run-cells";
    internal const string Definitions = "definitions";
    internal const string Comments = "comments";
    internal const string Diagnostics = "diagnostics";
    internal const string Search = "quick-open";

    internal static string BackKey(bool windows) => windows ? "Alt+←" : "Ctrl+Alt+−";

    // Field cards also use EditorLesson for scoring. Only the standalone
    // workshops have a deck and a pair of alternating practice operations.
    internal EditorDrill Drill { get; private init; }

    private static EditorLesson Workshop(string id, string title, string description, string shortcuts,
                                        string headline, string outcome, EditorDrill drill) =>
        new(id, title, description, shortcuts, Headline: headline, Outcome: outcome) { Drill = drill };

    private static readonly EditorLesson[] All =
    [
        Workshop(Assembly, "Перенос фрагментов", "Переносите строки и блоки между вкладками. Соберите рабочий файл из проверенного исходника.", "Ctrl+L · Ctrl+C · Ctrl+Tab · Ctrl+V",
            "Фрагменты перенесены", "Исходные файлы сохранены. Готовые программы можно открыть в результатах.",
            new(EditorExercise.Assembly, "Выделение и перенос строк", LiveSkillMap.Text, LiveSkillMap.Text)),
        Workshop(Cells, "Запуск ячеек", "Запускайте нужные ячейки в блокнотах. Сведите две серии замеров на одном графике.", CellProject.Shortcuts,
            "Графики готовы", "Для каждого проекта на графике собраны обе серии измерений.",
            new(EditorExercise.Cells, "Вкладки и запуск ячеек", LiveSkillMap.Tabs, LiveSkillMap.Execute)),
        Workshop(Definitions, "Переход к определению", "Открывайте реализацию из строки вызова и возвращайтесь к ней. Сверьте, какие значения попадут в рабочий результат.", "F12 · " + BackKey(false),
            "Значения сверены", "Оба значения в каждом проекте проверены по исходному модулю.",
            new(EditorExercise.Definitions, "К определению и обратно", LiveSkillMap.Definition, LiveSkillMap.Back)),
        Workshop(Comments, "Комментарии в коде", "Включайте и отключайте строки, сохраняя текст. Переключите временное поведение на рабочее.", "Ctrl+L · Ctrl+/",
            "Рабочие блоки включены", "Временные строки остались в файлах как комментарии. При запуске отработают рабочие блоки.",
            new(EditorExercise.Comments, "Блочные комментарии", LiveSkillMap.Select, LiveSkillMap.Comment)),
        Workshop(Diagnostics, "Переход к ошибке", "Найдите запись в панели «Проблемы» или перейдите к ней из редактора. Исправьте знаки в рабочих настройках.", "Ctrl+Shift+M · F8 · Shift+F8",
            "Ошибки исправлены", "Проверьте значения из обоих исправленных файлов.",
            new(EditorExercise.Diagnostics, "Переход между ошибками", LiveSkillMap.Issue, LiveSkillMap.FixMark)),
        Workshop(Search, "Поиск файла по имени", "Открывайте нужный файл среди похожих имён. Найдите оба рабочих источника проекта.", "Ctrl+P · Enter",
            "Нужные файлы открыты", "В результатах можно сверить имена файлов и найденные в них строки.",
            new(EditorExercise.Search, "Открытие файла по имени", LiveSkillMap.QuickFile, new("open-match", "Открытие из результатов"))),
    ];

    private static readonly EditorLesson NavigationLesson =
        Workshop(NavigationTextProject.LessonId, "Навигация и редактирование текста", "Курсор, выделение и исправление текста. Используйте стрелки, Home и End или настроенные сочетания.", "← ↑ ↓ → · Home · End",
            "Навигация проверена", "20 целей выполнены; экзамен пройден без подсказок.",
            new(EditorExercise.Navigation, "Навигация по тексту", LiveSkillMap.Text, LiveSkillMap.Select));

    private static readonly EditorLesson NavigationSwitchLesson =
        Workshop(NavigationTextProject.SwitchLessonId, "Переключение: правки и навигация", "Готовый документ: 14 смысловых замен, выделение и навигация, четыре коротких дополнения.", "Shift · Caps + IJKL",
            "Переключение проверено", "20 смешанных целей выполнены; экзамен пройден.",
            new(EditorExercise.Navigation, "Переключение между правками и навигацией", LiveSkillMap.Text, LiveSkillMap.Select));

    internal static IEnumerable<EditorLesson> Training => All;

    internal static EditorLesson Find(string id) => id == NavigationTextProject.SwitchLessonId ? NavigationSwitchLesson : id == NavigationTextProject.LessonId ? NavigationLesson : string.IsNullOrEmpty(id) ? All[0] :
        Array.Find(All, lesson => lesson.Id == id) ?? throw new InvalidOperationException("Эта тренировка пока закрыта.");

    internal static object Catalog(StudioProfile profile, string environment) =>
        All.Select(lesson => new {
            lesson.Id, lesson.Title, lesson.Description, icon = LiveBadges.For(lesson.Id), available = true, total = EditorProject.Total,
            skill = lesson.Drill.Skill,
            shortcuts = lesson.Drill.Exercise == EditorExercise.Definitions ? "F12 · " + BackKey(environment == "windows") : lesson.Shortcuts,
            best = SelectionTraining.Record(lesson.Best(profile)),
            earlierDrill = lesson.Id == Diagnostics ? SelectionTraining.Record(lesson.FindBest(profile, Diagnostics)) : null
        });

    internal object Next()
    {
        if (NavigationTextProject.Owns(Id)) return null;
        int next = Array.IndexOf(All, this) + 1;
        return next < All.Length ? new { All[next].Id, All[next].Title } : null;
    }

    // The Problems workflow takes a different route through twenty steps.
    // Keep the earlier marker drill's benchmark readable by older clients.
    // The edit-heavy 3.5.7 course is not comparable to the old copy-heavy
    // lesson. Leave the old record intact; older builds retain their own best.
    private string RecordKey => Id == Diagnostics ? "diagnostics-problems" :
        Id == NavigationTextProject.SwitchLessonId ? "navigation-switch-edits" : Id;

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

    internal Func<EditorProject[]> Deal(EditorLesson lesson, bool windows, bool continuing, LiveAdaptation adaptation, StudioProfile profile = null, string navigationLayout = "EN")
    {
        var exercise = lesson.Drill.Exercise;
        if (exercise == EditorExercise.Navigation)
        {
            int navSeed = random.Next();
            var bindings = NavigationBindings.Read(profile ?? new StudioProfile());
            return () =>
            {
                var rng = new Random(navSeed);
                var result = new EditorProject[EditorProject.Count];
                string prefix = "";
                bool mixed = lesson.Id == NavigationTextProject.SwitchLessonId;
                for (int i = 0; i < result.Length; i++)
                {
                    var project = new NavigationTextProject(i, rng, bindings, mixed, navigationLayout, prefix);
                    result[i] = project;
                    if (mixed) prefix = project.FinalDocument;
                }
                return result;
            };
        }
        if (exercise == EditorExercise.Assembly)
        {
            var pieces = scripts.Deal();
            return () => Array.ConvertAll(pieces, p => (EditorProject)new SelectionEditor(p));
        }

        int bankSize = exercise switch
        {
            EditorExercise.Cells => CellProject.Bank.Length,
            EditorExercise.Definitions => DefinitionProject.Bank.Length,
            EditorExercise.Comments => CommentProject.Bank.Length,
            EditorExercise.Diagnostics => DiagnosticProject.Bank.Length,
            EditorExercise.Search => FileSearchProject.Bank.Length,
            _ => throw new InvalidOperationException("Урок недоступен.")
        };
        if (!bags.TryGetValue(lesson.Id, out var bag)) bags[lesson.Id] = bag = new(bankSize);
        int[] indices = bag.Take(random);
        int[] tabs = exercise == EditorExercise.Cells ? CellProject.TabOrder(random) : null;
        // The player and the demonstration have the same cards, tab order and
        // values but separate documents. A replay must not draw another hand.
        var review = exercise == EditorExercise.Diagnostics && adaptation != null
            ? DiagnosticProject.PlanReview(indices, adaptation) : default;
        int? opening = exercise == EditorExercise.Diagnostics ? DiagnosticOpening(indices[0], continuing) : null;
        int seed = random.Next();
        return () => Create(exercise, windows, indices, tabs, opening, review, new Random(seed));
    }

    private static EditorProject[] Create(EditorExercise exercise, bool windows, int[] indices, int[] tabs, int? opening, (int Slot, char? Sign) review, Random random)
    {
        var result = new EditorProject[EditorProject.Count];
        for (int i = 0; i < result.Length; i++)
        {
            int index = indices[i];
            result[i] = exercise switch
            {
                EditorExercise.Cells => new CellProject(CellProject.Bank[index], tabs[2 * i], tabs[2 * i + 1], random),
                EditorExercise.Definitions => new DefinitionProject(DefinitionProject.Bank[index], windows, i, random.Next(2) != 0),
                EditorExercise.Comments => new CommentProject(CommentProject.Bank[index], i, random.Next(2) != 0),
                EditorExercise.Diagnostics => new DiagnosticProject(index, i, random, opening, i == review.Slot ? review.Sign : null),
                EditorExercise.Search => new FileSearchProject(FileSearchProject.Bank[index], random),
                _ => throw new InvalidOperationException("Урок недоступен.")
            };
        }
        return result;
    }
}
