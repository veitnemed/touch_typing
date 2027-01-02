using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed record ProjectExercise(string Path, string Name, int Tier, string Code);

internal sealed partial class TypingRun
{
    private const int MaxClassicDraftLength = 2_000_000, MaxLessonDraftLength = 4_000_000;
    private static bool HasAuthoredCycleBounds(string mode) =>
        mode != null && mode.StartsWith("lesson:", StringComparison.Ordinal) && TypingCurriculum.IsSourceLesson(mode[7..]);
    private readonly Lesson lesson;
    private readonly TypingExam exam;
    private readonly ExamHintBudget examBudget;
    private readonly double examTimeBudget;
    private double? examCompletedAt;
    private string examFailure = "";
    private readonly TypingErrorPause errorPause;
    private readonly bool trueType;
    private readonly CodeAssist codeAssist;
    private CodeTypingView codeView;
    private int priorCodeLines;
    private readonly TypingLatency latency = new();
    internal TypingConfusions Confusions { get; } = new();

    internal void ClearErrorPause()
    {
        if (errorPause?.Pending != true) return;
        errorPause.Clear();
        if (IsRunning && !waitingForInput) Attempt.Start();
    }

    internal bool IsExam => exam != null || examBudget != null;
    internal bool TimedExam => exam?.Timed == true;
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
    private bool examMistakeAtCurrent;
    private readonly List<TypingPoint> samples = [];
    private sealed record TypingPoint(int Seconds, int Speed, int Errors);
    internal bool LastCorrect { get; private set; } = true;
    internal TypingAttempt Attempt => classic?.Attempt ?? continuous.Attempt;
    internal bool Finished => HasFinished(TimedExam ? Attempt.Seconds : 0);

    private bool HasFinished(double receivedAt)
    {
        if (!TimedExam)
            return CompletedPlan || examBudget?.Failed == true || (timeLimit > 0 && Snapshot.Seconds >= timeLimit);
        if (!CompletedPlan && examFailure.Length == 0 && !waitingForInput && receivedAt >= examTimeBudget)
            FailTimedExam("time");
        return CompletedPlan || examFailure.Length != 0;
    }

    private void FailTimedExam(string reason)
    {
        examFailure = reason;
        Attempt.Pause();
    }
    private ContinuousTypingSnapshot Snapshot
    {
        get
        {
            var raw = classic?.Snapshot() ?? continuous.Snapshot();
            if (TimedExam)
            {
                double elapsed = examCompletedAt ?? Math.Min(raw.Seconds, examTimeBudget);
                return new(raw.Count, raw.Errors, elapsed, raw.Accuracy, raw.TopMistakes);
            }
            if (codeAssist == null) return raw;
            long correct = raw.Count - (classic?.AutomaticUnits ?? continuous.AutomaticUnits);
            return new(correct, raw.Errors, raw.Seconds,
                correct + raw.Errors == 0 ? 0 : 100d * correct / (correct + raw.Errors), raw.TopMistakes);
        }
    }
    internal bool CanSave => !saved && (!IsExam || Finished) && (Snapshot.Count > 0 || Snapshot.Errors > 0);
    internal bool IsRunning => !saved && !paused && !Finished && errorPause?.Pending != true;
    internal bool HasFiniteDraft => tag != PythonPractice.Mode && !IsExam && classic != null && !Finished && !saved && (classic.Count != 0 || classic.MistakeCounts.Count > 0);
    internal bool IsSaved => saved;
    private static readonly (string Id, string Title)[] PrimaryModes =
    [
        ("Russian", "Русские фразы"), ("English", "Английские фразы"),
        ("WordsRU", "Русские слова"), ("WordsEN", "Английские слова"), (BilingualPractice.Mode, BilingualPractice.Title),
        (BilingualPractice.DigitsMode, BilingualPractice.DigitsTitle), (BilingualPractice.SymbolsMode, BilingualPractice.SymbolsTitle),
        .. MixedTypingRun.Modes.Where(item => MixedTypingRun.IsListed(item.Key))
            .Select(item => (item.Key, item.Value)),
        ("Project", "Python · примеры кода"), (CodeAssist.Mode, CodeAssist.Title), (PythonTypingMaterial.MixedMode, PythonTypingMaterial.MixedTitle),
        (GitTypingMaterial.BasicsMode, GitTypingMaterial.BasicsTitle), (GitTypingMaterial.AdvancedMode, GitTypingMaterial.AdvancedTitle),
        ("Symbols", "Спецсимволы"),
        ("WeakRU", "Работа над промахами · RU"), ("WeakEN", "Работа над промахами · EN"),
    ];

    internal static object Catalog(StudioProfile profile, bool allowContinuation)
    {
        var raw = profile.ClassicTypingDraft;
        var header = DraftHeader(raw);
        return new
        {
            // Other versions use the same slot for mixed exercises. Never
            // offer one as a classic run, or silently overwrite it on exit.
            savedClassic = allowContinuation ? null : header,
            otherDraftRevision = !allowContinuation && header == null && !string.IsNullOrEmpty(raw)
                ? DraftRevision(raw) : null,
            reviewDrafts = allowContinuation ? TypingReviewLedger.Drafts(profile) : [],
            draft = allowContinuation ? header ?? MixedTypingRun.DraftSummary(raw) : null,
            pythonSnippets = (profile.PythonSnippets ?? []).Where(item => item?.Title != null && item.CodeText != null)
                .Select(item => new { item.Title, item.CodeText }).ToArray(),
            modes = PrimaryModes.Select(item => new { item.Id, item.Title }),
            practiceGroups = TypingCatalogRules.PracticeGroups,
            accuracyBands = TypingCatalogRules.AccuracyBands(profile.TypingGreenThreshold),
            greenMinimum = TypingCatalogRules.MinimumGreen, greenMaximum = TypingCatalogRules.MaximumGreen,
            actionModes = MixedTypingRun.Modes.Where(item => MixedTypingRun.IsListed(item.Key))
                .Select(item => new { id = item.Key, title = item.Value }).ToArray(),
            exams = TypingExams.Catalog(profile), practicalExams = TypingExams.Catalog(profile, true),
            lessons = Lessons.All.Select(item => LessonCard(profile, item)).Concat(
                TypingCurriculum.Entries.Select(entry => LessonCard(profile, entry.Lesson, entry))),
            projects = PythonTypingMaterial.Files.Values.Select(item => new { id = "project:" + item.Id, title = item.Title, source = item.Source }),
            sets = profile.PracticeSets.Where(item => item.Kind != PracticeSetKind.Shortcuts)
                .Select(item => new { id = "set:" + item.Id, title = item.Name, content = item.Content, kind = item.Kind.ToString() }),
            oldShortcuts = profile.PracticeSets.Where(item => item.Kind == PracticeSetKind.Shortcuts)
                .Select(item => new { id = item.Id, title = item.Name, content = item.Content })
        };
    }

    internal static string ReplayableTitle(StudioProfile profile, string mode)
    {
        if (TypingExams.Find(mode) is { } exam) return $"Экзамен · {exam.DisplayTitle} · {exam.Language}";
        if (mode.StartsWith("lesson:", StringComparison.Ordinal))
            return (TypingCurriculum.Find(mode[7..]) ?? Lessons.Find(mode[7..]))?.Title;
        if (mode.StartsWith("project:", StringComparison.Ordinal))
            return PythonTypingMaterial.Files.GetValueOrDefault(mode[8..])?.Title ??
                NeutralProject.Exercises.FirstOrDefault(block => block.Name == mode[8..])?.Name;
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

    private readonly bool exactReplay;
    internal bool MatchesSource(string mode, int difficulty, int cycles) => tag == mode && level == difficulty && cycles == CycleCount;
    internal bool CanRepeatText => classic?.Finished == true && !IsExam && !trueType && timeLimit == 0 &&
        tag is "WordsRU" or "WordsEN" or "Russian" or "English";

    // Only the frozen material is shared. No cursor, time, mistakes or attempt identity carry over.
    internal TypingRun(TypingRun prior, Func<int> errorPauseSeconds)
    {
        if (!prior.CanRepeatText) throw new InvalidOperationException("Повтор текста недоступен.");
        exactReplay = true;
        tag = prior.tag;
        title = prior.title;
        source = prior.source;
        level = prior.level;
        kind = prior.kind;
        recordMaterial = prior.recordMaterial;
        classic = prior.classic.Restart();
        if (errorPauseSeconds != null) errorPause = new TypingErrorPause(errorPauseSeconds);
    }

    // A private snippet is one immutable pass, never a rotating curriculum
    // block. Its text only enters the profile on an explicit save request.
    internal TypingRun(string codeText, Func<int> errorPauseSeconds)
    {
        tag = PythonPractice.Mode;
        title = "Python · Свой код";
        source = "Свой код";
        codeAssist = new CodeAssist(strict: true);
        kind = ContinuousKind.Custom;
        classic = new ClassicTypingPlan([[codeText]], wholeLesson: true, code: true, userCode: true);
        if (errorPauseSeconds != null) errorPause = new TypingErrorPause(errorPauseSeconds);
    }

    internal TypingRun(string mode, int level, int requestedRound, int seconds, StudioProfile profile, Random random,
        int cycles = 1, bool infinite = false, string layout = "EN", bool examMode = false, Func<int> errorPauseSeconds = null,
        bool trueType = false, Func<double> examClock = null, string codeLibrary = null)
    {
        tag = mode;
        exam = TypingExams.Find(mode);
        this.trueType = trueType && !examMode && exam == null && mode != CodeAssist.Mode;
        if (mode == CodeAssist.Mode && !examMode) codeAssist = new(codeLibrary ?? profile.TypingCodeLibrary);
        if (!this.trueType && !examMode && exam == null && errorPauseSeconds != null)
            errorPause = new TypingErrorPause(errorPauseSeconds);
        if (examMode || exam != null)
        {
            if (!TimedExam) examBudget = new ExamHintBudget();
            infinite = false;
        }
        if (exam != null)
        {
            title = $"Экзамен · {exam.DisplayTitle} · {exam.Language}";
            source = exam.Description;
            kind = ContinuousKind.Custom;
            string target = exam.NextText(profile, random);
            classic = new ClassicTypingPlan([[target]], wholeLesson: true, monotonicSeconds: examClock);
            if (TimedExam)
            {
                examTimeBudget = exam.TimeBudget(target.Length);
                timeLimit = (int)Math.Ceiling(examTimeBudget);
            }
            return;
        }
        recordMaterial = TypingModeRecords.Material(profile, mode);
        timeLimit = Math.Clamp(seconds, 0, 3600);
        this.level = level = Math.Clamp(level, 0, 2);
        kind = ContinuousKind.Custom;
        string[] snippets = null;
        Func<Random, string>[] material = null;
        Func<Random, int, string> lessonMaterial = null;
        bool rotateLaunch = false, wholeRotation = false;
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
            case BilingualPractice.DigitsMode:
            case BilingualPractice.SymbolsMode:
                (title, source) = mode switch {
                    BilingualPractice.DigitsMode => (BilingualPractice.DigitsTitle, "Меняйте раскладку после каждого предложения. Набирайте числа, запятые и точки."),
                    BilingualPractice.SymbolsMode => (BilingualPractice.SymbolsTitle, "Печатайте знаки обеих раскладок в названиях, метках и адресах."),
                    _ => (BilingualPractice.Title, "Начинайте каждое предложение с заглавной буквы. После точки и пробела меняйте раскладку.")
                };
                material = BilingualPractice.Blocks(mode, level, layout, random);
                rotateLaunch = wholeRotation = true;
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
                material = [r => TypingWordBank.Practice(r, russian, level)];
                break;
            case "Project":
            case CodeAssist.Mode:
                title = mode == CodeAssist.Mode ? CodeAssist.Title : "Python · примеры кода";
                source = codeAssist == null ? "Разные программы на Python по уровню сложности" :
                    "Tab принимает подсказку, ↑ и ↓ меняют выбор, → выводит за вставленную скобку.";
                material = codeAssist == null ? PythonTypingMaterial.General(level) :
                    PythonTypingMaterial.Assisted(level, codeAssist.Library);
                rotateLaunch = wholeRotation = true;
                break;
            case PythonTypingMaterial.MixedMode:
                title = PythonTypingMaterial.MixedTitle;
                source = "Печатайте Python, переключаясь на RU в комментариях и строках.";
                material = PythonTypingMaterial.Mixed(level);
                rotateLaunch = wholeRotation = true;
                break;
            case GitTypingMaterial.BasicsMode:
            case GitTypingMaterial.AdvancedMode:
                bool basics = mode == GitTypingMaterial.BasicsMode;
                title = basics ? GitTypingMaterial.BasicsTitle : GitTypingMaterial.AdvancedTitle;
                source = basics ? "Состояние, коммиты и ветки в учебном терминале." :
                    "Сравнение веток, stash, rebase и worktree в учебном терминале.";
                material = GitTypingMaterial.Blocks(mode, level);
                rotateLaunch = wholeRotation = true;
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
                    rotateLaunch = true;
                }
                else if (mode.StartsWith("project:", StringComparison.Ordinal))
                {
                    var item = NeutralProject.Exercises.FirstOrDefault(block => block.Name == mode[8..])
                        ?? throw new ArgumentException("Фрагмент проекта не найден.");
                    title = item.Name;
                    source = item.Path;
                    snippets = [CodeText.Normalize(item.Code).TrimEnd('\n') + "\n"];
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
            int firstBlock = rotateLaunch && ReferenceEquals(random, Random.Shared)
                ? PracticeSetRotation.Next("typing/" + mode + "/" + level + (codeAssist == null ? "" : "/" + codeAssist.Library),
                    material.Length, random, wholeRotation: wholeRotation)
                : -1;
            var generator = new ContinuousTyping(random, kind, level, profile.Training.Goal, snippets,
                authored: lesson != null, orderedRound: fixedRounds && infinite ? variant : -1,
                generatedBlocks: material, generatedRound: lessonMaterial, firstBlock: firstBlock,
                previewCode: infinite && CodeAssist.IsCode(tag),
                focusMistakes: mode is not (BilingualPractice.DigitsMode or BilingualPractice.SymbolsMode));
            if (infinite) continuous = generator;
            else
            {
                string first = generator.Attempt.Target;
                if (lessonMaterial != null) generatedRoundLength = first.TrimEnd().Length;
                string NextBlock()
                {
                    if (first == null) return generator.NextStandardBlock();
                    string next = first; first = null;
                    return next;
                }
                bool code = CodeAssist.IsCode(tag);
                string NextCode()
                {
                    string source = NextBlock();
                    return source.EndsWith('\n') ? source : source.TrimEnd() + "\n";
                }
                classic = ClassicTypingPlan.Build(cycles, random, code ? NextCode : NextBlock,
                    joinFragments: this.trueType, code: code);
            }
        }
    }

    private bool NeedsLayoutSwitch(string layout, char character)
    {
        if (!IsBilingual && codeAssist == null && !GitTypingMaterial.IsMode(tag)) return false;
        var current = layout == "RU" ? Layout.Russian : Layout.English;
        return TypingKeyboard.Hint(character, current) is { } hint && hint.Layout != current;
    }

    private bool IsBilingual => BilingualPractice.IsMode(tag) || tag == PythonTypingMaterial.MixedMode || exam?.Language == "RU+EN";

    internal TypingInputOutcome Enter(TypingInput input)
    {
        var (text, layout, physicalKey) = input;
        var skipped = new TypingInputOutcome(TypingInputKind.Skip, physicalKey);
        double receivedAt = TimedExam ? Attempt.Seconds : 0;
        if (saved || paused || errorPause?.CountingDown == true || HasFinished(receivedAt) || text.Length != 1) return skipped;
        var character = text[0];
        if (character == '\t' && exam?.Material == ExamMaterial.PythonFile) return skipped;
        if (character == CodeText.Erase || char.IsControl(character) && character is not ('\b' or '\n' or '\t')) return skipped;
        if (codeAssist != null && character == '\b')
        {
            return CodeEdit("Backspace", layout);
        }
        if (codeAssist?.WrongCompletion != null) return skipped;
        bool code = CodeAssist.IsCode(tag);
        if (code && trueType && character == '\b' && Attempt.PendingInput.Length == 0 &&
            Attempt.Position == CodeAssist.LineStart(Attempt.Target, Attempt.Position)) return skipped;
        if (char.IsSurrogate(character) || trueType && (
            !waitingForInput && Attempt.CorrectionRequired && character != '\b' ||
            character == '\b' && Attempt.Cursor == 0 && Attempt.Expected != CodeText.Erase)) return skipped;
        if (IsExam && character == '\b') return skipped;
        if (waitingForInput && trueType)
        {
            Attempt.ClearOpeningInput();
            if (character == '\b') { LastCorrect = true; return skipped; }
        }
        bool switchRequired = NeedsLayoutSwitch(layout, character);
        bool recovering = errorPause?.Pending == true;
        bool matches = (recovering || waitingForInput || IsExam && examMistakeAtCurrent) && Attempt.Accepts(character);
        if (recovering && (!matches || switchRequired)) return skipped;
        if (waitingForInput && (!matches || switchRequired)) return skipped;
        if (IsExam && examMistakeAtCurrent && !matches)
        {
            // Legacy exams can still reveal a hint after repeated attempts.
            // Only the first miss at this symbol affects the typing score.
            if (examBudget?.Reject() == true && examBudget.Failed) Attempt.Pause();
            return skipped;
        }
        if (!recovering && character == '\t' && CompleteCode(input) is { } completion) return completion;
        // A composed glyph can match the target even on the other layout.
        // Require a native switch for this exercise. Spaces work on either layout.
        if (character == Attempt.Expected && switchRequired)
        {
            LastCorrect = false;
            return skipped;
        }
        if (recovering) ClearErrorPause();
        if (waitingForInput && matches)
        {
            waitingForInput = false;
            Attempt.Start();
        }
        long automaticBefore = AutomaticUnits;
        var measuredAttempt = Attempt;
        char expected = measuredAttempt.Expected;
        int oldPosition = measuredAttempt.Position, oldCursor = measuredAttempt.Cursor, oldErrors = measuredAttempt.Errors;
        if (classic != null) LastCorrect = classic.Enter(character, PreferredLayout, trueType, waitingForInput);
        else LastCorrect = continuous.Enter(character, trueType, waitingForInput);
        int advance = measuredAttempt.Position - oldPosition;
        if (code && advance > 0)
        {
            if (codeAssist != null && character == '\t' && advance > 1)
                measuredAttempt.MarkAutomatic(oldPosition + 1, advance - 1);
            TrackCodeInput(measuredAttempt, oldPosition, character);
        }
        bool missed = measuredAttempt.Errors > oldErrors;
        if (missed)
        {
            if (IsExam) examMistakeAtCurrent = true;
            latency.RecordError(measuredAttempt, oldCursor);
            // An error in a pending True Type suffix may be out of alignment.
            if (oldPosition == oldCursor && oldCursor < measuredAttempt.Target.Length)
                Confusions.Record(measuredAttempt.Target[oldCursor].ToString(), text, layout);
        }
        if (advance > 0)
        {
            examMistakeAtCurrent = false;
            latency.RecordAccepted(measuredAttempt, oldPosition, advance, character);
        }
        if (examBudget != null)
        {
            if (LastCorrect) examBudget.Advance();
            else examBudget.Reject();
        }
        if (TimedExam)
        {
            if (measuredAttempt.Errors > exam.ErrorLimit) FailTimedExam("errors");
            if (CompletedPlan) examCompletedAt = receivedAt;
        }
        bool penalty = ApplyInputPause(!LastCorrect);
        var requested = RequestedKeyLayout(expected, layout);
        int automatic = (int)Math.Max(0, AutomaticUnits - automaticBefore);
        bool countsKey = character != '\b' || expected == CodeText.Erase;
        var expectedHint = TypingKeyboard.Hint(expected, requested);
        string expectedKey = IsExam ? null : expectedHint?.PhysicalName;
        if (missed)
            return new TypingInputOutcome(TypingInputKind.Miss, physicalKey, expectedKey, automatic, penalty,
                countsKey ? expectedHint : null);
        if (!countsKey || !LastCorrect || advance <= 0 && measuredAttempt.Cursor <= oldCursor)
            return skipped with { ErrorPauseStarted = penalty };
        return new TypingInputOutcome(automatic > 0 ? TypingInputKind.AutoInsert : TypingInputKind.Correct,
            physicalKey, expectedKey, automatic,
            ScoreKey: TypingKeyboard.AccuracyHint(character == '\t' ? '\t' : expected, requested, physicalKey));
    }

    private long AutomaticUnits => classic?.AutomaticUnits ?? continuous.AutomaticUnits;

    private bool ApplyInputPause(bool missed)
    {
        bool finished = Finished;
        bool started = !finished && missed && errorPause?.TryStart() == true;
        if (finished || started) Attempt.Pause();
        return started;
    }

    private void TrackCodeInput(TypingAttempt previous, int position, char character)
    {
        if (!ReferenceEquals(previous, Attempt)) priorCodeLines += CodeTypingView.CountLines(previous.Target);
        if (codeAssist == null) return;
        // A confirmed source character snaps the editor to the intended indent.
        // The extra inherited spaces were never typed or recorded as progress.
        codeAssist.DiscardSurplusIndent();
        if (character == '\n' && !Finished)
        {
            string prior = CodeTypingView.Row(previous.Target, CodeAssist.LineStart(previous.Target, position));
            string line = CodeTypingView.Row(Attempt.Target, Attempt.Position);
            int indent = codeAssist.EnterLine(prior, line);
            if (indent > 0) AcceptAutomatic(indent);
        }
        else if (ReferenceEquals(previous, Attempt)) codeAssist.AddPair(previous.Target, position);
    }

    private TypingInputOutcome? CompleteCode(TypingInput input)
    {
        if (codeAssist == null || waitingForInput) return null;
        var attempt = Attempt;
        int position = attempt.Position;
        if (codeAssist.Suggestions(attempt.Target, position) is not { } suggestions) return null;
        string selected = suggestions.Items[codeAssist.Selection].Name;
        int lineStart = CodeAssist.LineStart(attempt.Target, position);
        var targetLayout = RequestedKeyLayout(attempt.Expected, input.Layout);
        bool matches = attempt.Target.AsSpan(suggestions.Start, suggestions.End - suggestions.Start).SequenceEqual(selected);
        var scoreKey = TypingKeyboard.Hint('\t', targetLayout);
        if (matches)
        {
            int count = suggestions.End - position;
            codeAssist.FlashCompletion(position - lineStart, count);
            AcceptAutomatic(count);
            return new TypingInputOutcome(TypingInputKind.AutoInsert, input.PhysicalKey ?? "Tab", "Tab", count,
                ScoreKey: scoreKey);
        }
        // A whole wrong completion is one input error. Keep it visible for
        // editing without committing any of its suffix to the lesson.
        if (classic != null) classic.Enter('\t', PreferredLayout);
        else continuous.Enter('\t');
        latency.RecordError(attempt, position);
        codeAssist.RejectCompletion(suggestions.Start - lineStart, suggestions.End - lineStart, selected);
        LastCorrect = false;
        return new TypingInputOutcome(TypingInputKind.Miss, input.PhysicalKey ?? "Tab", "Tab",
            ErrorPauseStarted: ApplyInputPause(true), ScoreKey: scoreKey);
    }

    private void AcceptAutomatic(int count)
    {
        var previous = Attempt;
        if (classic != null) classic.AcceptAutomatic(count);
        else continuous.AcceptAutomatic(count);
        if (!ReferenceEquals(previous, Attempt)) priorCodeLines += CodeTypingView.CountLines(previous.Target);
        LastCorrect = true;
    }

    internal TypingInputOutcome CodeEdit(string key, string layout)
    {
        var skipped = new TypingInputOutcome(TypingInputKind.Skip, TypingInput.NormalizeKey(key));
        if (codeAssist == null || saved || paused || errorPause?.CountingDown == true || Finished) return skipped;
        var attempt = Attempt;
        int column = attempt.Position - CodeAssist.LineStart(attempt.Target, attempt.Position);
        bool right = key == "Right" && codeAssist.Dedent == 0 && codeAssist.CanSkip(column);
        if (codeAssist.WrongCompletion != null)
        {
            if (key != "Backspace") return skipped;
            if (!codeAssist.RemoveWrongCompletionCharacter(column))
            {
                LastCorrect = codeAssist.WrongCompletion == null;
                return skipped;
            }
        }
        if (key is "Up" or "Down")
        {
            codeAssist.SelectSuggestion(attempt.Target, attempt.Position, key == "Up" ? -1 : 1);
            return skipped;
        }
        if (key == "Tab") return Enter(new TypingInput("\t", layout, key));
        if (errorPause?.Pending == true && !right) return skipped;
        bool dedent = key is "Backspace" or "Dedent";
        if (dedent && codeAssist.RemoveIndent())
        {
            LastCorrect = true;
            return skipped;
        }
        if (right)
        {
            if (errorPause?.Ready == true) ClearErrorPause();
            var expected = TypingKeyboard.Hint(attempt.Expected, RequestedKeyLayout(attempt.Expected, layout));
            AcceptAutomatic(1);
            return new TypingInputOutcome(TypingInputKind.AutoInsert, key, expected?.PhysicalName, 1);
        }
        if (dedent && column > 0 && attempt.Running)
        {
            if (key == "Dedent" && attempt.Target.AsSpan(attempt.Position - column, column).IndexOfAnyExcept(' ') >= 0)
                return skipped;
            int remove = key == "Dedent" ? Math.Min(column, column % 4 == 0 ? 4 : column % 4) : 1;
            for (int i = 0; i < remove; i++) attempt.Enter('\b', trueType: true);
            codeAssist.Rewind(column - remove);
            LastCorrect = true;
        }
        return skipped;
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
            TypingModeRecords.PreserveHistory(profile);
            var examResult = new TypingResult { Lesson = title, Task = tag, Activity = "TypingPractice", Date = now,
                Count = (int)score.Count, Errors = (int)score.Errors, Seconds = score.Seconds, Qualified = passed,
                Language = CodeText.LanguageOfText(Attempt.Target), Completed = CompletedPlan,
                PracticeAttemptId = AttemptId, IsExam = true, ExamFailed = !passed, ExamHintsUsed = examBudget?.HintsUsed ?? 0,
                ExamRequiredAccuracy = exam == null ? PracticeThreshold : 0,
                ExamMinimumCpm = exam?.MinimumCpm ?? 0, ExamErrorLimit = exam?.ErrorLimit ?? 0,
                ExamTargetLength = TimedExam ? PlannedUnits.Value : 0, ExamFailureReason = TimedExam ? examFailure : null,
                TimingEvidence = latency.SaveEvidence() };
            exam?.Record(profile, examResult, Attempt.Target);
            TypingReviewLedger.Register(profile, examResult, AttemptId, title, ReviewMisses(), latency.ReviewEvidence(), Confusions.Evidence(), Attempt.Target);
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
        var item = new TypingResult { Lesson = exactReplay ? "Повтор · " + title : title, Task = tag, Activity = "TypingPractice", Date = now,
            Count = (int)score.Count, Errors = (int)score.Errors, Seconds = score.Seconds,
            Language = curriculumLesson ? CodeText.LanguageName(lesson.Language) : CodeText.LanguageOfText(Attempt.Target),
            Completed = CompletedPlan || (CycleCount == 0 && timeLimit > 0 && Finished),
            TimingEvidence = latency.SaveEvidence() };
        TypingModeRecords.Record(profile, item, level, CycleCount, timeLimit, lesson == null ? -1 : variant,
            layout: recordLayout, completed: !exactReplay && tag != PythonPractice.Mode, material: recordMaterial, trueType: trueType);
        JourneyRecords.RecordTyping(profile, item);
        profile.Results.Add(item);
        if (profile.Results.Count > 500) profile.Results.RemoveRange(0, profile.Results.Count - 500);
        TypingReviewLedger.Register(profile, item, AttemptId, title, ReviewMisses(), latency.ReviewEvidence(), Confusions.Evidence());
        // Open practice has no finish line. For a timed or finite goal, the
        // legacy maxima must respect the same completion gate as mode cards.
        bool openPractice = CycleCount == 0 && timeLimit == 0;
        if (tag != PythonPractice.Mode && !exactReplay && (item.Completed || openPractice) && PracticeRecords.CanRecordTyping(score))
            PracticeRecords.Record(profile, "linux-typing/" + tag, score.Cpm, score.Accuracy);
    }

    internal void Saved() => saved = true;

    // An ad hoc practice exam has no catalogue speed requirement. Use the same
    // unrounded ratio as the results view, with at most one miss per position.
    internal const int PracticeThreshold = 90;
    internal static bool PracticePassed(long count, long errors) =>
        count > 0 && count * 100m >= PracticeThreshold * (count + errors);
    private bool ExamPassed(ContinuousTypingSnapshot score) => IsExam && CompletedPlan &&
        (TimedExam
            ? examFailure.Length == 0 && score.Errors <= exam.ErrorLimit && score.Seconds <= examTimeBudget
            : examBudget?.Failed != true && (exam?.PassedAccuracy(score.Count, score.Errors) ??
                PracticePassed(score.Count, score.Errors)));

    private Layout PreferredLayout => exam?.Language switch
    {
        "RU" => Layout.Russian,
        "EN" => Layout.English,
        _ => lesson?.Language ?? (kind == ContinuousKind.Russian ? Layout.Russian :
            kind == ContinuousKind.Custom ? Layout.Neutral : Layout.English)
    };

    private Layout RequestedKeyLayout(char target, string layout)
    {
        var language = CodeText.Language(target);
        if (language != Layout.Neutral) return language;
        var preferred = PreferredLayout;
        return preferred == Layout.Neutral || kind == ContinuousKind.Custom && lesson == null && exam == null
            ? layout == "RU" ? Layout.Russian : Layout.English
            : preferred;
    }

    private static readonly JsonSerializerOptions DraftJson = new(JsonSerializerDefaults.Web) { IncludeFields = true };
    internal string Checkpoint()
    {
        if (!HasFiniteDraft) return null;
        return JsonSerializer.Serialize(new ClassicRunCheckpoint("classic-v1", AttemptId, tag, title, source, level, variant,
            timeLimit, kind.ToString(), classic.Cycle, CycleCount, classic.Count, classic.Total, classic.Checkpoint(),
            recordMaterial, generatedRoundLength, errorPause?.SavedDeadline ?? 0, trueType, Attempt.PendingInput, recordLayout,
            Confusions.Save(), codeAssist?.Checkpoint(), exactReplay), DraftJson);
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
        exactReplay = d.ExactReplay;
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
        classic = ClassicTypingPlan.Restore(d.Plan, HasAuthoredCycleBounds(tag), CodeAssist.IsCode(tag));
        if (!string.IsNullOrEmpty(d.PendingInput) && (!trueType || !Attempt.RestorePendingInput(d.PendingInput))) throw ClassicTypingPlan.InvalidDraft();
        if (classic.Total != d.Total || classic.Count != d.Done || classic.Cycle != d.Cycle || CycleCount != d.Cycles)
            throw ClassicTypingPlan.InvalidDraft();
        if (CodeAssist.IsCode(tag))
        {
            priorCodeLines = classic.CompletedAttempts.Sum(item => CodeTypingView.CountLines(item.Target));
            if (tag == CodeAssist.Mode)
            {
                codeAssist = new(d.CodeAssist?.Library);
                int start = CodeAssist.LineStart(Attempt.Target, Attempt.Position);
                codeAssist.Restore(d.CodeAssist, CodeTypingView.Row(Attempt.Target, start), Attempt.Position - start);
            }
        }
        foreach (var previous in classic.CompletedAttempts) latency.SeedFrom(previous);
        if (!classic.Finished) latency.SeedFrom(classic.Attempt);
        Confusions.Restore(d.ConfusionEvidence);
        waitingForInput = classic.Count == 0 && Attempt.Seconds == 0;
        Resume();
    }

    internal static string DraftRevision(string json) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));

    internal sealed record ClassicHeader(string Id, string Mode, string Title, int Done, int Total, int Cycle,
                                         int Cycles, int TimeLimit, int Level, string Revision);

    internal static ClassicHeader DraftHeader(string json)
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
            var bounds = ClassicTypingPlan.CycleBounds(wholeLesson, CodeAssist.IsCode(mode));
            var done = Num("done"); var total = Num("total"); var cycle = Num("cycle"); var cycles = Num("cycles");
            var timeLimit = Num("timeLimit"); var level = Num("level");
            if (!Guid.TryParseExact(id, "N", out _) || string.IsNullOrEmpty(mode) || string.IsNullOrEmpty(title) ||
                cycles is < 1 or > ClassicTypingPlan.MaxCycles || cycle < 1 || cycle > cycles ||
                total < cycles * bounds.Min || total > cycles * bounds.Max ||
                (!wholeLesson && json.Length > MaxClassicDraftLength) ||
                done < 0 || done >= total || timeLimit is < 0 or > 3600 || level is < 0 or > 2) return null;
            return new ClassicHeader(id, mode, title, done, total, cycle, cycles, timeLimit, level, DraftRevision(json));
        }
        catch (JsonException) { return null; }
    }

    internal object Result(string layout)
    {
        var state = State(layout);
        return new { state, series = samples.ToArray() };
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

    internal object State(string layout, TypingInputOutcome? outcome = null, bool compactTyping = false)
    {
        var score = Snapshot;
        bool finished = HasFinished(TimedExam ? score.Seconds : 0);
        bool running = !saved && !paused && !finished && errorPause?.Pending != true;
        bool compact = compactTyping && running;
        UpdateTimeline(score);
        var target = Attempt.Target;
        int position = Attempt.Position;
        char next = waitingForInput ? target[position] : Attempt.Expected;
        var requested = RequestedKeyLayout(next, layout);
        bool correcting = !waitingForInput && (Attempt.CorrectionRequired || codeAssist?.WrongCompletion != null);
        var hint = TypingKeyboard.Hint(correcting ? CodeText.Erase : next, requested);
        var guide = !IsExam || examBudget?.Revealed == true ? hint : null;
        // At the first keystroke only a few clock ticks have elapsed.
        // Wait for a measurable interval before projecting a live rate.
        double cpm = score.Seconds >= 1 || finished ? score.Cpm : 0;
        int currentRound = continuous?.OrderedRound >= 0 ? continuous.OrderedRound : variant;
        if (curriculumLesson && classic != null && lesson.WholeRounds)
            currentRound = (variant + classic.Cycle - 1) % lesson.Rounds.Length;
        // The Windows tape displays at most 90 characters on either side.
        // Slice before concatenating: a long custom lesson must not be copied
        // and serialized in its entirety on every input and clock poll.
        const int ribbon = 96;
        string prefix = classic?.Prefix ?? continuous?.Prefix ?? "";
        int start = compact ? Math.Max(0, position - ribbon) : 0;
        int prefixStart = compact ? Math.Max(0, prefix.Length - (ribbon - (position - start))) : 0;
        int end = compact ? Math.Min(target.Length, Attempt.Cursor + ribbon) : target.Length;
        if (start > 0 && start < target.Length && char.IsLowSurrogate(target[start])) start--;
        if (prefixStart > 0 && prefixStart < prefix.Length && char.IsLowSurrogate(prefix[prefixStart])) prefixStart--;
        if (end < target.Length && char.IsLowSurrogate(target[end])) end++;
        return new
        {
            id = AttemptId, mode = tag, level, title = exactReplay ? "Повтор без рекорда · " + title : title, exactReplay, canRepeatText = CanRepeatText, source = ReadingCourse.Credit(lesson?.Id, currentRound, source),
            before = string.Concat(prefix.AsSpan(prefixStart), target.AsSpan(start, position - start)),
            after = target[Attempt.Cursor..end],
            code = CodeAssist.IsCode(tag)
                ? (codeView ??= new()).Frame(Attempt, priorCodeLines, classic?.Upcoming() ?? continuous.UpcomingCode,
                    codeAssist, GitTypingMaterial.IsMode(tag)) : null,
            trueType, trueTypeInput = Attempt.PendingInput, trueTypeTarget = target[position..Attempt.Cursor],
            trueTypeBlocked = !waitingForInput && Attempt.CorrectionRequired,
            isExam = IsExam, examMode = IsExam, bilingual = IsBilingual, requiredAccuracy = !IsExam || TimedExam ? 0 : exam?.RequiredAccuracy ?? PracticeThreshold,
            examPassed = ExamPassed(score), examFailed = IsExam && finished && !ExamPassed(score),
            examTimed = TimedExam, minimumCpm = exam?.MinimumCpm ?? 0, errorLimit = exam?.ErrorLimit ?? 0,
            minimumLength = exam?.MinimumLength ?? 0, exactLength = exam?.ExactLength == true, examTimeLimitSeconds = examTimeBudget,
            examRemainingSeconds = TimedExam ? (int)Math.Ceiling(examTimeBudget - score.Seconds) : 0,
            examErrorsRemaining = TimedExam ? Math.Max(0, exam.ErrorLimit - (int)score.Errors) : 0,
            examFailureReason = examFailure,
            paceDelta = TimedExam && !waitingForInput
                ? (int)score.Count - (int)Math.Floor(score.Seconds * exam.MinimumCpm / 60d) : 0,
            examHint = examBudget?.Revealed == true, examStepErrors = examBudget?.StepErrors ?? 0, examHintsUsed = examBudget?.HintsUsed ?? 0,
            examHintLimit = TimedExam ? 0 : ExamHintBudget.HintLimit, examAttemptsPerHint = TimedExam ? 0 : ExamHintBudget.AttemptsPerHint,
            progressDone = classic?.Count ?? continuous?.AcceptedUnits ?? 0L, progressTotal = PlannedUnits,
            progressFraction = classic == null ? 0 : (double)classic.Count / classic.Total,
            progressVisible = classic != null, infinite = classic == null,
            canSaveForLater = HasFiniteDraft,
            cycle = classic?.Cycle ?? 0, cycles = CycleCount, cycleLengths = classic?.Lengths ?? [],
            // This compatibility alias must not expose fragment-local resets to older clients.
            fragmentProgress = classic == null ? 0 : (double)classic.Count / classic.Total,
            expected = CodeText.Display(next),
            wantedLayout = hint == null ? layout : CodeText.LanguageName(hint.Layout),
            wrongLayout = !correcting && NeedsLayoutSwitch(layout, next),
            key = guide == null ? "" : ShortcutCatalog.KeyName(guide.Cap),
            modifier = guide == null || guide.Modifier == LinuxKey.None ? "" : guide.Modifier == LinuxKey.LeftShift ? "LShift" : "RShift",
            finger = guide?.Cap.Finger, written = Attempt.HasRepairs ? Attempt.Written : "",
            count = score.Count, errors = score.Errors, accuracy = score.Accuracy, accuracyLabel = TypingPrecision.Label(score.Count, score.Errors),
            cpm = Math.Round(cpm), wpm = Math.Round(cpm / 5), seconds = (int)score.Seconds, timeLimit,
            textCpm = Math.Round(cpm), textWpm = Math.Round(cpm / 5), hasCommands = false,
            topMistakes = score.TopMistakes.Select(item => new { key = CodeText.Display(item.Key), count = item.Value }),
            keyTimings = compact ? latency.CurrentKey(IsExam ? null : next.ToString()) : latency.KeyTimings,
            slowKeys = compact ? [] : latency.SlowKeys, slowPairs = compact ? [] : latency.SlowPairs,
            running,
            waitingForInput, finished, correct = LastCorrect, weak = continuous?.Focus,
            inputOutcome = outcome?.Wire,
            errorPause = saved || finished ? null : errorPause?.Snapshot(),
            lesson = lesson?.Id, round = currentRound + 1,
            rounds = lesson?.Rounds.Length ?? 0
        };
    }
}
