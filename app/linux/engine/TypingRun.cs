using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed record ProjectExercise(string Path, string Name, int Tier, string Code);

internal sealed partial class TypingRun
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const int MaxClassicDraftLength = 2_000_000, MaxLessonDraftLength = 4_000_000;
    private static bool HasAuthoredCycleBounds(string mode) =>
        mode != null && mode.StartsWith("lesson:", StringComparison.Ordinal) && TypingCurriculum.IsSourceLesson(mode[7..]);
    internal static readonly ProjectExercise[] Project = JsonSerializer.Deserialize<ProjectExercise[]>(
        typeof(TypingRun).Assembly.GetManifestResourceStream("TouchTyping.Engine.piling-python.json")!, Json);
    private readonly Lesson lesson;
    private readonly TypingExam exam;
    private readonly ExamHintBudget examBudget;
    private readonly TypingErrorPause errorPause;
    private readonly bool trueType;
    private readonly TypingLatency latency = new();
    internal TypingConfusions Confusions { get; } = new();

    internal void ClearErrorPause()
    {
        if (errorPause?.Pending != true) return;
        errorPause.Clear();
        if (IsRunning && !waitingForInput) Attempt.Start();
    }
    internal bool IsExam => examBudget != null;
    private readonly bool curriculumLesson;
    private readonly int variant;
    private readonly int? generatedRoundLength;
    private readonly ContinuousTyping continuous;
    private readonly string title, source, tag, recordMaterial, recordLayout;
    private readonly ClassicTypingPlan classic;
    private readonly ContinuousKind kind;
    private readonly int level;
    internal string AttemptId { get; } = Guid.NewGuid().ToString("N");
    internal int CycleCount => classic?.Lengths.Length ?? 0;
    internal int? PlannedUnits => classic?.Total;
    internal bool CompletedPlan => classic?.Finished == true;
    internal IReadOnlyDictionary<char, long> MistakeCounts => classic?.MistakeCounts ?? continuous.MistakeCounts;
    private readonly int timeLimit;
    private bool saved;
    private bool paused, waitingForInput = true;
    private readonly List<TypingPoint> samples = [];
    private sealed record TypingPoint(int Seconds, int Speed, int Errors);
    internal bool LastCorrect { get; private set; } = true;
    internal TypingAttempt Attempt => classic?.Attempt ?? continuous.Attempt;
    internal bool Finished => CompletedPlan || examBudget?.Failed == true || (timeLimit > 0 && Snapshot.Seconds >= timeLimit);
    private ContinuousTypingSnapshot Snapshot => classic?.Snapshot() ?? continuous.Snapshot();
    internal bool CanSave => !saved && (!IsExam || Finished) && (Snapshot.Count > 0 || Snapshot.Errors > 0);
    internal bool IsRunning => !saved && !paused && !Finished && errorPause?.Pending != true;
    internal bool HasFiniteDraft => !IsExam && classic != null && !Finished && !saved && (classic.Count != 0 || classic.MistakeCounts.Count > 0);
    internal bool IsSaved => saved;
    private static readonly (string Id, string Title)[] PrimaryModes =
    [
        ("Russian", "Русские фразы"), ("English", "Английские фразы"),
        ("WordsRU", "Русские слова"), ("WordsEN", "Английские слова"), (BilingualPractice.Mode, BilingualPractice.Title),
        .. MixedTypingRun.Modes.Select(item => (item.Key, item.Value)),
        ("Project", "Python · примеры кода"), ("Symbols", "Спецсимволы"),
        ("WeakRU", "Работа над промахами · RU"), ("WeakEN", "Работа над промахами · EN"),
    ];

    internal static object Catalog(StudioProfile profile, bool allowContinuation) => new
    {
        reviewDrafts = allowContinuation ? TypingReviewLedger.Drafts(profile) : [],
        draft = allowContinuation ? DraftHeader(profile.ClassicTypingDraft) ?? MixedTypingRun.DraftSummary(profile.ClassicTypingDraft) : null,
        modes = PrimaryModes.Select(item => new { item.Id, item.Title }),
        actionModes = MixedTypingRun.Modes.Select(p => new { id = p.Key, title = p.Value }).ToArray(),
        exams = TypingExams.Catalog(profile),
        lessons = Lessons.All.Select(item => LessonCard(profile, item)).Concat(
            TypingCurriculum.Entries.Select(entry => LessonCard(profile, entry.Lesson, entry))),
        projects = PythonTypingMaterial.Files.Values.Select(item => new { id = "project:" + item.Id, title = item.Title, source = item.Source }),
        sets = profile.PracticeSets.Where(item => item.Kind != PracticeSetKind.Shortcuts)
            .Select(item => new { id = "set:" + item.Id, title = item.Name, content = item.Content, kind = item.Kind.ToString() }),
        oldShortcuts = profile.PracticeSets.Where(item => item.Kind == PracticeSetKind.Shortcuts)
            .Select(item => new { id = item.Id, title = item.Name, content = item.Content })
    };

    internal static string ReplayableTitle(StudioProfile profile, string mode)
    {
        if (TypingExams.Find(mode) is { } exam) return $"Экзамен · {exam.Title} · {exam.Language}";
        if (mode.StartsWith("lesson:", StringComparison.Ordinal))
            return (TypingCurriculum.Find(mode[7..]) ?? Lessons.Find(mode[7..]))?.Title;
        if (mode.StartsWith("project:", StringComparison.Ordinal))
            return PythonTypingMaterial.Files.GetValueOrDefault(mode[8..])?.Title ??
                NeutralProject.Exercises.Concat(Project).FirstOrDefault(block => block.Name == mode[8..])?.Name;
        if (mode.StartsWith("set:", StringComparison.Ordinal))
        {
            var set = profile.PracticeSets.Find(item => item.Id == mode[4..] && item.Kind != PracticeSetKind.Shortcuts);
            return set != null && !string.IsNullOrWhiteSpace(set.Content) && !string.IsNullOrWhiteSpace(set.Name) &&
                PracticeSetInput.Validate(set) == null ? set.Name : null;
        }
        if (mode is "WeakRU" or "WeakEN" && !TrainingProgress.Weak(profile, mode[^2..], DateTime.Now)
            .Any(item => item.Sequence.All(TypingKeyboard.Supports))) return null;
        return PrimaryModes.FirstOrDefault(item => item.Id == mode).Title;
    }

    private static object LessonCard(StudioProfile profile, Lesson lesson, TypingCurriculum.Entry entry = null) => new
    {
        id = "lesson:" + lesson.Id, title = lesson.Title, language = CodeText.LanguageName(lesson.Language),
        group = entry?.Group, groupTitle = entry?.GroupTitle, specimen = entry?.Specimen, keyGroups = entry?.KeyGroups,
        sourceLessonId = entry?.SourceLessonId ?? 0,
        roundCount = entry?.Lesson.Rounds.Length, completedRounds = entry?.Lesson.GoodRounds(profile)
    };

    internal TypingRun(string mode, int level, int requestedRound, int seconds, StudioProfile profile, Random random,
        int cycles = 1, bool infinite = false, string layout = "EN", bool examMode = false, Func<int> errorPauseSeconds = null, bool trueType = false)
    {
        tag = mode;
        exam = TypingExams.Find(mode);
        this.trueType = trueType && !examMode && exam == null;
        if (!this.trueType && !examMode && exam == null && errorPauseSeconds != null)
            errorPause = new TypingErrorPause(errorPauseSeconds);
        if (examMode || exam != null)
        {
            examBudget = new ExamHintBudget();
            infinite = false;
        }
        if (exam != null)
        {
            title = $"Экзамен · {exam.Title} · {exam.Language}";
            source = exam.Description;
            kind = ContinuousKind.Custom;
            classic = new ClassicTypingPlan([[exam.Draw(random)]], wholeLesson: true);
            return;
        }
        recordMaterial = TypingModeRecords.Material(profile, mode);
        timeLimit = Math.Clamp(seconds, 0, 3600);
        this.level = level = Math.Clamp(level, 0, 2);
        kind = ContinuousKind.Custom;
        string[] snippets = null;
        Func<Random, string>[] material = null;
        Func<Random, int, string> lessonMaterial = null;
        bool pythonMaterial = false;
        if (mode.StartsWith("lesson:"))
        {
            var course = TypingCurriculum.Find(mode[7..]);
            curriculumLesson = course != null;
            lesson = course ?? Lessons.Find(mode[7..]) ?? throw new ArgumentException("Урок не найден.");
            variant = requestedRound < 0
                ? (curriculumLesson ? ReadingCourse.NextRound(lesson, profile, random) : TrainingProgress.Variant(lesson, profile))
                : Math.Clamp(requestedRound, 0, lesson.Rounds.Length - 1);
            title = lesson.Title;
            source = lesson.Skill;
            snippets = lesson.WholeRounds && infinite ? lesson.Rounds : [lesson.Rounds[variant]];
            if (requestedRound < 0)
            {
                lessonMaterial = TypingCurriculum.PracticeFor(lesson.Id) ?? lesson.PracticeRound;
                if (lessonMaterial != null) material = [r => lessonMaterial(r, variant)];
            }
        }
        else
        switch (mode)
        {
            case "Russian": title = "Русские фразы"; kind = ContinuousKind.Russian; break;
            case "English": title = "Английские фразы"; kind = ContinuousKind.English; break;
            case BilingualPractice.Mode:
                title = BilingualPractice.Title;
                source = "Печатайте по образцу, переключая раскладку клавиатуры.";
                material = BilingualPractice.Blocks(level, layout);
                break;
            case "Digits":
            case "TopRow":
            case "WordsDigits":
                recordLayout = layout;
                title = MixedTypingRun.Modes[mode];
                material = [r => MixedTypingRun.GenerateText(mode, layout, level, r)];
                break;
            case "Symbols": title = "Спецсимволы"; kind = ContinuousKind.Symbols; break;
            case "WordsRU":
            case "WordsEN":
                bool russian = mode == "WordsRU";
                title = russian ? "Русские слова" : "Английские слова";
                var words = PracticeCorpus.Words(russian, level);
                material = [r => string.Join(" ", words.OrderBy(_ => r.Next()).Take(8 + level * 2))];
                break;
            case "Project":
                title = "Python · примеры кода";
                source = "Разные программы на Python по уровню сложности";
                material = PythonTypingMaterial.General(level);
                pythonMaterial = true;
                break;
            case "WeakRU":
            case "WeakEN":
                bool ru = mode == "WeakRU";
                var language = ru ? "RU" : "EN";
                title = $"Работа над промахами · {language}";
                var weak = TrainingProgress.Weak(profile, language, DateTime.Now)
                    .Where(item => item.Sequence.All(TypingKeyboard.Supports)).Take(6).ToArray();
                if (weak.Length == 0) throw new ArgumentException("Нужно сохранить тренировку с промахами в этой раскладке.");
                var practiceWords = PracticeCorpus.Words(ru, 2);
                material = weak.Select(item => TypingMaterial.WeakWord(item.Sequence, practiceWords, ru)).ToArray();
                break;
            default:
                if (mode.StartsWith("project:", StringComparison.Ordinal) &&
                    PythonTypingMaterial.Files.TryGetValue(mode[8..], out var file))
                {
                    title = file.Title;
                    source = file.Source;
                    material = file.Blocks;
                    pythonMaterial = true;
                }
                else if (mode.StartsWith("project:", StringComparison.Ordinal))
                {
                    var item = NeutralProject.Exercises.Concat(Project).FirstOrDefault(block => block.Name == mode[8..])
                        ?? throw new ArgumentException("Фрагмент проекта не найден.");
                    title = item.Name;
                    source = item.Path;
                    snippets = [item.Code];
                }
                else if (mode.StartsWith("set:"))
                {
                    var set = profile.PracticeSets.Find(item => item.Id == mode[4..] && item.Kind != PracticeSetKind.Shortcuts)
                        ?? throw new ArgumentException("Набор не найден.");
                    title = set.Name;
                    snippets = PracticeSetInput.Fragments(set);
                    if (set.Kind == PracticeSetKind.Symbols) kind = ContinuousKind.Symbols;
                }
                else throw new ArgumentException("Выберите упражнение.");
                break;
        }
        bool fixedRounds = HasAuthoredCycleBounds(tag);
        if (lesson?.WholeRounds == true && !infinite)
        {
            // This mode asks for a complete note, not a random prefix or a
            // second note cut at its budget. Keep each round as its own cycle.
            classic = new ClassicTypingPlan(Enumerable.Range(0, Math.Clamp(cycles, 1, ClassicTypingPlan.MaxCycles))
                .Select(i => (variant + i) % lesson.Rounds.Length)
                .Select(i => new[] { lessonMaterial?.Invoke(random, i) ?? lesson.Rounds[i] }).ToArray(), fixedRounds);
            if (lessonMaterial != null) generatedRoundLength = classic.Lengths[0];
        }
        else
        {
            int firstBlock = pythonMaterial && ReferenceEquals(random, Random.Shared)
                ? PracticeSetRotation.Next("typing/" + mode + "/" + level, material.Length, random)
                : -1;
            var generator = new ContinuousTyping(random, kind, level, profile.Training.Goal, snippets,
                authored: lesson != null, orderedRound: fixedRounds && infinite ? variant : -1,
                generatedBlocks: material, generatedRound: lessonMaterial, firstBlock: firstBlock);
            if (infinite) continuous = generator;
            else
            {
                string first = generator.Attempt.Target;
                if (lessonMaterial != null) generatedRoundLength = first.TrimEnd().Length;
                classic = ClassicTypingPlan.Build(cycles, random, () =>
                {
                    if (first == null) return generator.NextStandardBlock();
                    string next = first; first = null;
                    return next;
                }, joinFragments: this.trueType);
            }
        }
    }

    private bool NeedsLayoutSwitch(string layout)
    {
        if (!IsBilingual) return false;
        Layout expected = CodeText.Language(waitingForInput ? Attempt.Target[Attempt.Position] : Attempt.Expected);
        return expected != Layout.Neutral && CodeText.LanguageName(expected) != layout;
    }

    private bool IsBilingual => tag == BilingualPractice.Mode || exam?.Language == "RU+EN";

    internal void Enter(string text, string layout)
    {
        if (saved || paused || Finished || text.Length != 1) return;
        var character = text[0];
        if (character == CodeText.Erase || char.IsControl(character) && character is not ('\b' or '\n' or '\t')) return;
        if (char.IsSurrogate(character) || trueType && (
            !waitingForInput && Attempt.CorrectionRequired && character != '\b' ||
            character == '\b' && Attempt.Cursor == 0 && Attempt.Expected != CodeText.Erase)) return;
        if (IsExam && character == '\b') return;
        if (waitingForInput && trueType)
        {
            Attempt.ClearOpeningInput();
            if (character == '\b') { LastCorrect = true; return; }
        }
        if (errorPause?.Pending == true)
        {
            if (!errorPause.Accept(Attempt.Accepts(character) && !NeedsLayoutSwitch(layout))) return;
            if (!waitingForInput) Attempt.Start();
        }
        // A composed glyph can match the target even on the other layout.
        // Require a native switch for this exercise. Spaces work on either layout.
        if (character == Attempt.Expected && NeedsLayoutSwitch(layout))
        {
            LastCorrect = false;
            return;
        }
        if (waitingForInput && Attempt.Accepts(character))
        {
            waitingForInput = false;
            Attempt.Start();
        }
        var measuredAttempt = Attempt;
        int oldPosition = measuredAttempt.Position, oldCursor = measuredAttempt.Cursor, oldErrors = measuredAttempt.Errors;
        if (classic != null) LastCorrect = classic.Enter(character, PreferredLayout, trueType, waitingForInput);
        else LastCorrect = continuous.Enter(character, trueType, waitingForInput);
        if (measuredAttempt.Errors > oldErrors)
        {
            latency.RecordError(measuredAttempt, oldCursor);
            // An error in a pending True Type suffix may be out of alignment.
            if (oldPosition == oldCursor && oldCursor < measuredAttempt.Target.Length)
                Confusions.Record(measuredAttempt.Target[oldCursor].ToString(), text, layout);
        }
        if (measuredAttempt.Position > oldPosition)
            latency.RecordAccepted(measuredAttempt, oldPosition, measuredAttempt.Position - oldPosition, character);
        if (examBudget != null)
        {
            if (LastCorrect) examBudget.Advance();
            else examBudget.Reject();
        }
        if (Finished || !LastCorrect && errorPause?.TryStart() == true) Attempt.Pause();
    }

    internal void Pause() { paused = true; Attempt.Pause(); }
    internal void Resume()
    {
        if (saved || Finished) return;
        paused = false;
        if (!waitingForInput && errorPause?.Pending != true) Attempt.Start();
    }

    internal void Save(StudioProfile profile)
    {
        if (!CanSave) return;
        var now = DateTime.Now;
        var score = Snapshot;
        if (IsExam)
        {
            bool passed = ExamPassed(score);
            exam?.Record(profile, passed);
            TypingModeRecords.PreserveHistory(profile);
            var examResult = new TypingResult { Lesson = title, Task = tag, Activity = "TypingPractice", Date = now,
                Count = (int)score.Count, Errors = (int)score.Errors, Seconds = score.Seconds, Qualified = passed,
                Language = CodeText.LanguageOfText(Attempt.Target), Completed = CompletedPlan,
                PracticeAttemptId = AttemptId, IsExam = true, ExamFailed = !passed, ExamHintsUsed = examBudget.HintsUsed,
                TimingEvidence = latency.SaveEvidence() };
            TypingReviewLedger.Register(profile, examResult, AttemptId, title, ReviewMisses(), latency.ReviewEvidence(), Confusions.Evidence());
            TypingModeRecords.Record(profile, examResult, level, CycleCount, timeLimit);
            profile.Results.Add(examResult);
            if (profile.Results.Count > 500) profile.Results.RemoveRange(0, profile.Results.Count - 500);
            return;
        }
        TypingModeRecords.PreserveHistory(profile); // Before motor/typing history can rotate.
        if (continuous != null)
        {
            continuous.SaveProgress(profile, now, standalone: false);
            if (Attempt.Position + Attempt.Errors > 0)
                TrainingProgress.SaveMotor(profile, Attempt, false, now, tag);
        }
        else classic.SaveMotor(profile, now, tag);
        // A short budget that covers only part of a long authored round is practice,
        // not evidence that the entire original motor lesson was completed.
        if (curriculumLesson && classic != null)
        {
            // New cards count passed variants. The finite curriculum has one
            // whole variant per cycle, so judge each variant by its own accuracy.
            int round = variant;
            foreach (var attempt in classic.CompletedAttempts)
            {
                string pass = lesson.PassId(round);
                if (TrainingProgress.Pass(profile, attempt.Accuracy) && !profile.GoodPasses.Contains(pass))
                    profile.GoodPasses.Add(pass);
                round = (round + 1) % lesson.Rounds.Length;
            }
        }
        else if (lesson != null && !curriculumLesson)
            TrainingProgress.OnLesson(profile, lesson, variant,
                (classic == null ? continuous.HasPendingProgress : CompletedPlan && classic.Count >= (generatedRoundLength ?? lesson.Rounds[variant].Length)) &&
                score.Accuracy >= profile.Training.Goal, now);
        var item = new TypingResult { Lesson = title, Task = tag, Activity = "TypingPractice", Date = now,
            Count = (int)score.Count, Errors = (int)score.Errors, Seconds = score.Seconds,
            Language = curriculumLesson ? CodeText.LanguageName(lesson.Language) : CodeText.LanguageOfText(Attempt.Target),
            Completed = CompletedPlan || (CycleCount == 0 && timeLimit > 0 && Finished),
            TimingEvidence = latency.SaveEvidence() };
        TypingModeRecords.Record(profile, item, level, CycleCount, timeLimit, lesson == null ? -1 : variant, layout: recordLayout, material: recordMaterial, trueType: trueType);
        JourneyRecords.RecordTyping(profile, item);
        profile.Results.Add(item);
        if (profile.Results.Count > 500) profile.Results.RemoveRange(0, profile.Results.Count - 500);
        TypingReviewLedger.Register(profile, item, AttemptId, title, ReviewMisses(), latency.ReviewEvidence(), Confusions.Evidence());
        if (PracticeRecords.CanRecordTyping(score)) PracticeRecords.Record(profile, "linux-typing/" + tag, score.Cpm, score.Accuracy);
    }

    internal void Saved() => saved = true;

    private bool ExamPassed(ContinuousTypingSnapshot score) => IsExam && !examBudget.Failed && CompletedPlan &&
        (exam == null || exam.Passed(score.Count, score.Errors));

    private Layout PreferredLayout => exam?.Language switch
    {
        "RU" => Layout.Russian,
        "EN" => Layout.English,
        _ => lesson?.Language ?? (kind == ContinuousKind.Russian ? Layout.Russian :
            kind == ContinuousKind.Custom ? Layout.Neutral : Layout.English)
    };

    private static readonly JsonSerializerOptions DraftJson = new(JsonSerializerDefaults.Web) { IncludeFields = true };
    internal string Checkpoint()
    {
        if (!HasFiniteDraft) return null;
        return JsonSerializer.Serialize(new ClassicRunCheckpoint("classic-v1", AttemptId, tag, title, source, level, variant,
            timeLimit, kind.ToString(), classic.Cycle, CycleCount, classic.Count, classic.Total, classic.Checkpoint(),
            recordMaterial, generatedRoundLength, errorPause?.SavedDeadline ?? 0, trueType, Attempt.PendingInput, recordLayout,
            Confusions.Save()), DraftJson);
    }

    internal static TypingRun Continue(string saved, Func<int> errorPauseSeconds = null)
    {
        if (string.IsNullOrEmpty(saved) || saved.Length > MaxLessonDraftLength) throw ClassicTypingPlan.InvalidDraft();
        try
        {
            var d = JsonSerializer.Deserialize<ClassicRunCheckpoint>(saved, DraftJson);
            if (d?.Format != "classic-v1" || !Guid.TryParseExact(d.Id, "N", out _) || string.IsNullOrEmpty(d.Mode) ||
                string.IsNullOrEmpty(d.Title) || d.TimeLimit is < 0 or > 3600 || d.Level is < 0 or > 2 ||
                (saved.Length > MaxClassicDraftLength && !HasAuthoredCycleBounds(d.Mode)))
                throw ClassicTypingPlan.InvalidDraft();
            return new TypingRun(d, errorPauseSeconds);
        }
        catch (JsonException) { throw ClassicTypingPlan.InvalidDraft(); }
    }

    private TypingRun(ClassicRunCheckpoint d, Func<int> errorPauseSeconds)
    {
        trueType = d.TrueType;
        if (!trueType && errorPauseSeconds != null) errorPause = new TypingErrorPause(errorPauseSeconds, d.ErrorPauseUntil);
        if (!Enum.TryParse<ContinuousKind>(d.Kind, out kind) || !Enum.IsDefined(kind)) throw ClassicTypingPlan.InvalidDraft();
        tag = d.Mode; title = d.Title; source = d.Source; level = d.Level; AttemptId = d.Id;
        recordMaterial = d.RecordMaterial;
        recordLayout = d.RecordLayout;
        if (d.GeneratedRoundLength is < 1 or > ClassicTypingPlan.MaxLessonUnits) throw ClassicTypingPlan.InvalidDraft();
        generatedRoundLength = d.GeneratedRoundLength;
        timeLimit = d.TimeLimit; variant = d.Round;
        if (tag.StartsWith("lesson:", StringComparison.Ordinal))
        {
            var course = TypingCurriculum.Find(tag[7..]);
            curriculumLesson = course != null;
            lesson = course ?? Lessons.Find(tag[7..]);
        }
        if (lesson != null && (variant < 0 || variant >= lesson.Rounds.Length)) throw ClassicTypingPlan.InvalidDraft();
        classic = ClassicTypingPlan.Restore(d.Plan, HasAuthoredCycleBounds(tag));
        if (!string.IsNullOrEmpty(d.PendingInput) && (!trueType || !Attempt.RestorePendingInput(d.PendingInput))) throw ClassicTypingPlan.InvalidDraft();
        if (classic.Total != d.Total || classic.Count != d.Done || classic.Cycle != d.Cycle || CycleCount != d.Cycles)
            throw ClassicTypingPlan.InvalidDraft();
        foreach (var previous in classic.CompletedAttempts) latency.SeedFrom(previous);
        if (!classic.Finished) latency.SeedFrom(classic.Attempt);
        Confusions.Restore(d.ConfusionEvidence);
        waitingForInput = classic.Count == 0 && Attempt.Seconds == 0;
        Resume();
    }

    internal static object DraftHeader(string json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > MaxLessonDraftLength) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var d = doc.RootElement;
            if (d.ValueKind != JsonValueKind.Object || !d.TryGetProperty("format", out var format) ||
                format.ValueKind != JsonValueKind.String || format.GetString() != "classic-v1") return null;
            string Txt(string key) => d.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            int Num(string key) => d.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
            var id = Txt("id"); var mode = Txt("mode"); var title = Txt("title");
            bool wholeLesson = HasAuthoredCycleBounds(mode);
            var bounds = ClassicTypingPlan.CycleBounds(wholeLesson);
            var done = Num("done"); var total = Num("total"); var cycle = Num("cycle"); var cycles = Num("cycles");
            var timeLimit = Num("timeLimit"); var level = Num("level");
            if (!Guid.TryParseExact(id, "N", out _) || string.IsNullOrEmpty(mode) || string.IsNullOrEmpty(title) ||
                cycles is < 1 or > ClassicTypingPlan.MaxCycles || cycle < 1 || cycle > cycles ||
                total < cycles * bounds.Min || total > cycles * bounds.Max ||
                (!wholeLesson && json.Length > MaxClassicDraftLength) ||
                done < 0 || done >= total || timeLimit is < 0 or > 3600 || level is < 0 or > 2) return null;
            return new { id, mode, title, done, total, cycle, cycles, timeLimit, level };
        }
        catch (JsonException) { return null; }
    }

    internal object Result(string layout)
    {
        UpdateTimeline(Snapshot);
        return new { state = State(layout), series = samples.ToArray() };
    }

    private void UpdateTimeline(ContinuousTypingSnapshot score)
    {
        if (score.Seconds < 1 || score.Count + score.Errors == 0) return;
        int second = (int)score.Seconds;
        var point = new TypingPoint(second, (int)Math.Round(score.Cpm), (int)score.Errors);
        if (samples.Count == 0 || samples[^1].Seconds != second)
            samples.Add(point);
        else
            samples[^1] = point;
    }

    internal object State(string layout)
    {
        var score = Snapshot;
        UpdateTimeline(score);
        var target = Attempt.Target;
        int position = Attempt.Position;
        char next = waitingForInput ? Attempt.Target[position] : Attempt.Expected;
        Layout requested = CodeText.Language(next);
        if (requested == Layout.Neutral)
            requested = PreferredLayout;
        if (requested == Layout.Neutral || kind == ContinuousKind.Custom && lesson == null && exam == null)
            requested = CodeText.Language(next) == Layout.Neutral
                ? (layout == "RU" ? Layout.Russian : Layout.English) : CodeText.Language(next);
        var hint = TypingKeyboard.Hint(!waitingForInput && Attempt.CorrectionRequired ? CodeText.Erase : next, requested);
        var guide = !IsExam || examBudget.Revealed ? hint : null;
        // At the first keystroke only a few clock ticks have elapsed.
        // Wait for a measurable interval before projecting a live rate.
        double cpm = score.Seconds >= 1 || Finished ? score.Cpm : 0;
        int currentRound = continuous?.OrderedRound >= 0 ? continuous.OrderedRound : variant;
        if (curriculumLesson && classic != null && lesson.WholeRounds)
            currentRound = (variant + classic.Cycle - 1) % lesson.Rounds.Length;
        return new
        {
            id = AttemptId, mode = tag, level, title, source = ReadingCourse.Credit(lesson?.Id, currentRound, source),
            before = (classic?.Prefix ?? continuous?.Prefix ?? "") + target[..position], after = target[Attempt.Cursor..],
            trueType, trueTypeInput = Attempt.PendingInput, trueTypeTarget = target[position..Attempt.Cursor],
            trueTypeBlocked = !waitingForInput && Attempt.CorrectionRequired,
            isExam = IsExam, examMode = IsExam, bilingual = IsBilingual, requiredAccuracy = exam?.RequiredAccuracy ?? 0,
            examPassed = ExamPassed(score), examFailed = IsExam && Finished && !ExamPassed(score),
            examHint = examBudget?.Revealed == true, examStepErrors = examBudget?.StepErrors ?? 0, examHintsUsed = examBudget?.HintsUsed ?? 0,
            examHintLimit = ExamHintBudget.HintLimit, examAttemptsPerHint = ExamHintBudget.AttemptsPerHint,
            progressDone = classic?.Count ?? continuous?.AcceptedUnits ?? 0L, progressTotal = PlannedUnits,
            progressFraction = classic == null ? 0 : (double)classic.Count / classic.Total,
            progressVisible = classic != null, infinite = classic == null,
            cycle = classic?.Cycle ?? 0, cycles = CycleCount, cycleLengths = classic?.Lengths ?? [],
            // This compatibility alias must not expose fragment-local resets to older clients.
            fragmentProgress = classic == null ? 0 : (double)classic.Count / classic.Total,
            expected = CodeText.Display(next),
            wantedLayout = hint == null ? layout : CodeText.LanguageName(hint.Layout),
            wrongLayout = (waitingForInput || !Attempt.CorrectionRequired) && NeedsLayoutSwitch(layout),
            key = guide == null ? "" : ShortcutCatalog.KeyName(guide.Cap),
            modifier = guide == null || guide.Modifier == LinuxKey.None ? "" : guide.Modifier == LinuxKey.LeftShift ? "LShift" : "RShift",
            finger = guide?.Cap.Finger, written = Attempt.HasRepairs ? Attempt.Written : "",
            count = score.Count, errors = score.Errors, accuracy = score.Accuracy, accuracyLabel = TypingPrecision.Label(score.Count, score.Errors),
            cpm = Math.Round(cpm), wpm = Math.Round(cpm / 5), seconds = (int)score.Seconds, timeLimit,
            textCpm = Math.Round(cpm), textWpm = Math.Round(cpm / 5), hasCommands = false,
            topMistakes = score.TopMistakes.Select(item => new { key = CodeText.Display(item.Key), count = item.Value }),
            keyTimings = latency.KeyTimings, slowKeys = latency.SlowKeys, slowPairs = latency.SlowPairs,
            running = IsRunning, waitingForInput, finished = Finished, correct = LastCorrect, weak = continuous?.Focus,
            errorPause = saved || Finished ? null : errorPause?.Snapshot(),
            lesson = lesson?.Id, round = currentRound + 1,
            rounds = lesson?.Rounds.Length ?? 0
        };
    }
}
