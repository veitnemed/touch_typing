using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace TouchTypingStudio;

internal sealed class ShortcutRun
{
    private static int nextStepToken;
    private readonly Func<double> clock;
    private readonly Random random;
    private readonly SkillPicker picker;
    private readonly Skill[] presetRoute;
    private readonly Func<IEnumerable<ShortcutAttempt>> history;
    private readonly GestureTracker tracker = new();
    private PracticeScene scene;
    private Gesture gesture;
    private int step, elapsed;
    private string entry = "", beforeLayout = "";
    private string highlightMistakeKey;
    // Match the result's grouping by authored gesture. Never carry live advice into another run.
    private readonly Dictionary<string, string> sideHints = new(StringComparer.Ordinal);
    private bool hadErrors, usedSubstitute, usedExamHint;
    private bool clockStarted;
    private double started, activeMilliseconds;
    private double? activeSince;
    private double firstCompletion, lastCompletion;
    internal readonly List<ShortcutAttempt> Attempts = [];
    internal readonly Dictionary<string, Skill> SeenSkills = new(StringComparer.Ordinal);
    internal readonly string Session = Guid.NewGuid().ToString("N");
    internal readonly int Limit;
    internal int Solved { get; private set; }
    internal Skill Skill { get; private set; }
    internal int Tier => picker?.Tier ?? 0;
    internal string Preset { get; }
    internal string PresetTitle { get; }
    internal string PresetRecordSignature { get; }
    internal ShortcutReviewPlan Review { get; }
    internal ExamHintBudget Exam { get; }
    internal bool Finished => Solved >= Limit || Exam?.Failed == true;
    private int recallErrors;
    internal string RecallHint => !NamesOnly || Finished || recallErrors < 3 ? "" :
        Skill.Action == "reboot" ? "reboot → Enter" : IsLayout ? "A → " + Skill.Keys + " → A" : Skill.Keys;
    // A hand-specific recorded shortcut is still exact in recall mode. Explain
    // a wrong side without disclosing the trigger or changing the hint budget.
    internal string RecallSideFeedback => NamesOnly && Feedback == "error" && MistakeKey != null &&
        KeyChord.IsModifier(MistakeKey) && Chord != null && Chord.Modifiers.Any(expected =>
            KeyChord.IsModifier(expected) && expected != MistakeKey && KeyChord.Family(expected) == KeyChord.Family(MistakeKey))
        ? $"Неверная сторона клавиши {KeyChord.Family(MistakeKey)}." : "";
    internal bool NamesOnly { get; set; }
    internal bool ShowGuide => !NamesOnly && (Exam == null || Exam.Revealed);
    internal bool ExamMode => Exam != null;
    internal Skill VisibleSkill => !ExamMode && !NamesOnly ? Skill : Skill with
    {
        Title = NamesOnly ? ActionPrompt(Skill) : ExamPrompt(Skill), Keys = "", Note = "", Character = "", Fingers = ""
    };
    internal bool Paused { get; private set; }
    internal bool WaitingForInput => !clockStarted && !Finished;
    private double ActiveMilliseconds => activeMilliseconds + (activeSince is double since ? Math.Max(0, clock() - since) : 0);
    internal int Seconds => (int)(ActiveMilliseconds / 1000);
    // The first correct input starts the clock. Completed commands bound
    // N - 1 intervals. Leave the pace empty before a full second of evidence.
    private double? ActionsPerMinute => Solved < 2 || lastCompletion - firstCompletion < 1000
        ? null : (Solved - 1) * 60000d / (lastCompletion - firstCompletion);
    internal object VerifiedScene { get; private set; }
    internal string Status { get; private set; } = "";
    internal string Feedback { get; private set; } = "ready";
    internal bool NeedsSystem => !Finished && !IsLayout && TargetChord?.UsesSystem == true;
    internal bool IsLayout => Skill.Action is "layout" or "layout-back";
    internal int Step => step;
    internal int StepToken { get; private set; }
    internal string InputMode { get; private set; }
    private KeyChord TargetChord => gesture != null && step < gesture.Chords.Length ? gesture.Chords[step] : null;
    private KeyChord Chord => InputMode switch
    {
        "waiting" => null,
        "substitute" => TargetChord?.Substitute(),
        _ => TargetChord
    };
    internal bool PhysicalHands { get; set; }
    internal bool MergedCtrl, MergedShift;

    // keyd may send the same left keycode for both sides. Keep the original
    // gesture, guide and held keys intact. Relax only the missing distinction.
    private bool Merged(string key) => key switch
    {
        "RCtrl" => MergedCtrl,
        "RShift" => MergedShift,
        _ => false
    };

    private KeyChord InputChord => (MergedCtrl || MergedShift) && Chord.Modifiers.Any(Merged)
        ? Chord with { Modifiers = Chord.Modifiers.Select(k => Merged(k) ? KeyChord.Family(k) : k).ToArray() }
        : Chord;

    internal string TargetKeys => TargetChord?.Label ?? "";
    internal string InputKeys => Chord?.Label ?? "";
    internal bool OwnsSuper => Chord?.Modifiers.Any(key => KeyChord.Family(key) == "Super") == true;
    internal bool AcceptsNativeLayoutChord => IsLayout || OwnsSuper && Chord?.Trigger == "Space";
    internal bool CanVerifyNativeLayout => !Finished && !Paused && InputMode == "substitute" &&
        TargetChord is { Trigger: "Space", Modifiers: [var modifier] } && KeyChord.Family(modifier) == "Super";
    internal string SubstituteKeys => NeedsSystem ? TargetChord.Substitute().Label : "";
    internal Gesture Guide => InputMode == "substitute" && Chord is { } replacement
        ? new Gesture(gesture.Chords.Select((chord, index) => index == step ? replacement : chord).ToArray())
        : gesture;
    internal Gesture VisibleGuide => !ShowGuide ? null : !ExamMode ? Guide : Chord is { } current ? new Gesture([current]) : null;
    internal string LastKey => tracker.LastKey;
    internal string MistakeKey { get; private set; }
    internal string HighlightMistakeKey => Feedback == "error" && ShowGuide ? highlightMistakeKey : null;
    // A merged event carries no reliable side for the on-screen keyboard.
    internal string[] Held => tracker.Held.Select(k => k switch
    {
        "LCtrl" when MergedCtrl => "Ctrl",
        "LShift" when MergedShift => "Shift",
        _ => k
    }).ToArray();
    internal object SceneRow => scene.Snapshot(entry);
    internal string ExitKey => Chord?.Trigger == "Esc" ? "F12" : "Esc";
    internal string PreviewKey => Chord?.Trigger == "F6" ? "F7" : "F6";
    internal string Activity => IsLayout && beforeLayout != "" ? "layout-after" : Skill.Action;

    internal ShortcutRun(Skill[] skills, int tier, bool auto, bool studyOnly, int limit,
        Func<IEnumerable<ShortcutAttempt>> history, Random random = null, Func<double> clock = null,
        string preset = "", string presetTitle = "", bool examMode = false, string presetRecordSignature = null,
        ShortcutReviewPlan review = null)
    {
        if (skills.Length == 0 && review == null) throw new ArgumentException("Выберите хотя бы одно упражнение.");
        this.random = random ?? Random.Shared;
        this.clock = clock ?? (() => Environment.TickCount64);
        this.history = history;
        Preset = preset;
        PresetTitle = presetTitle;
        PresetRecordSignature = presetRecordSignature;
        Review = review;
        Exam = examMode ? new ExamHintBudget() : null;
        if (Review != null)
            Limit = ShortcutReviewPlan.Length;
        else if (Preset.Length == 0)
        {
            picker = new SkillPicker(this.random, skills, tier, auto, studyOnly);
            Limit = Math.Clamp(limit, 3, 60);
        }
        else
        {
            presetRoute = skills;
            Limit = skills.Length;
        }
        Next(false);
    }

    private void Next(bool keepFeedback)
    {
        Skill = Review?.Next(Solved, Attempts) ?? (presetRoute == null ? picker.Next(history()) : presetRoute[Solved]);
        SeenSkills.TryAdd(Skill.Id, Skill);
        int sceneVariant = ReferenceEquals(random, Random.Shared) && !ExamMode
            ? PracticeSetRotation.Next("shortcut-scene/" + Skill.Action, PracticeScene.VariantCount, random)
            : 0;
        scene = new PracticeScene(Skill.Action, sceneVariant);
        gesture = Skill.Gesture;
        recallErrors = 0;
        step = elapsed = 0;
        entry = beforeLayout = "";
        hadErrors = usedSubstitute = usedExamHint = false;
        if (!keepFeedback) ClearFeedback();
        BeginStep();
    }

    private void BeginStep()
    {
        StepToken = Interlocked.Increment(ref nextStepToken);
        InputMode = NeedsSystem ? "waiting" : "exact";
        UpdateSessionClock();
        // Text tasks bypass GestureTracker, including releases from the previous
        // chord. Keep held modifiers only across steps that track key releases.
        ResetTiming(keepHeld: !IsLayout && Skill.Action != "reboot");
    }

    internal void SetInputMode(string mode, int token)
    {
        if (mode is not ("exact" or "substitute" or "waiting"))
            throw new ArgumentException("Выберите проверку исходного сочетания или учебную замену.");
        if (token != StepToken || !NeedsSystem || mode == InputMode || (ExamMode || NamesOnly) && mode == "substitute") return;
        bool beginsStep = InputMode == "waiting";
        InputMode = mode;
        UpdateSessionClock();
        ResetTiming();
        if (!beginsStep || Feedback != "good") ClearFeedback();
    }

    internal void Pause()
    {
        Paused = true;
        UpdateSessionClock();
        ResetTiming();
    }

    internal void Resume()
    {
        if (!Paused || Finished) return;
        Paused = false;
        UpdateSessionClock();
        ResetTiming();
        ClearFeedback();
    }

    private void UpdateSessionClock()
    {
        if (clockStarted && !Paused && !Finished && InputMode != "waiting")
            activeSince ??= clock();
        else if (activeSince is double since)
        {
            activeMilliseconds += Math.Max(0, clock() - since);
            activeSince = null;
        }
    }

    private void ResetTiming(bool keepHeld = false)
    {
        started = clock();
        tracker.Reset(started, keepHeld);
    }

    private void ClearFeedback()
    {
        Feedback = "ready";
        MistakeKey = highlightMistakeKey = null;
        Status = "";
    }

    internal ShortcutAttempt Input(string key, bool pressed, string text, string rightAltMode = "alt",
        bool paired = true, Dictionary<string, int> overrides = null)
    {
        if (Finished || Paused || InputMode == "waiting") return null;
        if (pressed && tracker.Held.Count == 0) VerifiedScene = null;
        if (IsLayout) return pressed ? CheckLayout(key, text) : null;
        if (Skill.Action == "reboot") return pressed ? CheckCommand(key, text) : null;
        if (Chord == null) return null;
        // A real right event proves that this family is distinguishable.
        if (key == "RCtrl") MergedCtrl = false;
        if (key == "RShift") MergedShift = false;
        var inputChord = InputChord;
        bool FitsHands(IEnumerable<string> held)
        {
            if (ShortcutCatalog.FitsPracticeModifiers(Chord, held, rightAltMode == "alt", overrides, paired)) return true;
            if (!MergedCtrl && !MergedShift) return false;
            var guide = ShortcutCatalog.PracticeChord(Chord, rightAltMode == "alt", overrides, paired);
            var projected = held.Select(k => k switch
            {
                "LCtrl" when MergedCtrl && guide.Modifiers.Contains("RCtrl") => "RCtrl",
                "LShift" when MergedShift && guide.Modifiers.Contains("RShift") => "RShift",
                _ => k
            });
            return ShortcutCatalog.FitsPracticeModifiers(Chord, projected, rightAltMode == "alt", overrides, paired);
        }
        bool wrongHand = false;
        if (PhysicalHands && pressed)
        {
            if (Chord.Label == "RAlt" && rightAltMode == "altgr" && key == "RAlt" && tracker.Held.SequenceEqual(["LCtrl"]))
                tracker.Reset(clock());
            // Command recall tests the authored gesture, not a hidden hand-placement hint.
            // GestureTracker still enforces explicitly authored LCtrl/RCtrl (and other sides).
            if (!NamesOnly && Chord.Trigger == null && KeyChord.IsModifier(key))
            {
                var modifiers = tracker.Held.Append(key);
                if (inputChord.FitsModifiers(modifiers))
                    wrongHand = !FitsHands(modifiers);
            }
            else if (!NamesOnly && !KeyChord.IsModifier(key) && Chord.Modifiers.Length > 0 && (Chord.Trigger == key || Chord.AcceptsNavigationKeypad(key, tracker.Held)))
            {
                wrongHand = !FitsHands(tracker.Held);
            }
        }
        var outcome = tracker.Change(inputChord, key, pressed, Skill.Character == "" || text == Skill.Character, clock(), !wrongHand);
        if (outcome == StrokeOutcome.Pending) return null;
        if (outcome == StrokeOutcome.Error)
        {
            string keyName = tracker.ErrorKey ?? tracker.LastKey ?? key;
            var practiceChord = wrongHand || PhysicalHands && Chord.Trigger == null
                ? ShortcutCatalog.PracticeChord(Chord, rightAltMode == "alt", overrides, paired) : null;
            string hint = practiceChord != null ? ShortcutCatalog.SideHint(practiceChord) : "";
            string highlight = gesture.Chords.Length == 1 && TargetChord.Tokens.Count() == 2 && Chord.Tokens.Count() == 2
                ? tracker.PressedErrorKey : null;
            // Only attribute a side error when the whole chord matched by modifier family.
            // A bare letter, another family or an extra modifier is a different mistake.
            if (wrongHand && Chord.FitsModifiers(tracker.Held) && !ExamMode)
            {
                var misplaced = tracker.Held.Where(candidate => KeyChord.IsModifier(candidate) &&
                    !practiceChord.Modifiers.Contains(candidate)).ToArray();
                // Several valid splits can correct a one-handed chord. Don't blame its
                // letter, or choose a modifier arbitrarily when more than one could move.
                keyName = misplaced.Length == 1 ? misplaced[0] : null;
                if (highlight != null) highlight = keyName;
                if (!usedSubstitute && InputMode == "exact" && hint.Length > 0)
                    sideHints.TryAdd(Skill.Keys, hint);
            }
            return Fail(hint.Length == 0 ? "Промах. Повторите текущий шаг." : hint, keyName, highlight,
                countRecall: Chord.Trigger == null || pressed && !KeyChord.IsModifier(key));
        }

        return CompleteChord(tracker.ReactionMs, InputMode == "substitute");
    }

    internal ShortcutAttempt NativeLayout(int token, string modifier, string before, string after)
    {
        if (!CanVerifyNativeLayout || token != StepToken || modifier is not ("LSuper" or "RSuper") ||
            !TargetChord.FitsModifiers([modifier]) || before == after ||
            before is not ("EN" or "RU") || after is not ("EN" or "RU")) return null;
        int reaction = (int)Math.Clamp(clock() - started, 1, 60000);
        ResetTiming(); // The compositor owns the key releases in this path.
        return CompleteChord(reaction, false, $"{before} → {after}. Раскладка сменилась.");
    }

    private ShortcutAttempt CompleteChord(int reaction, bool substitute, string nativeLayout = null)
    {
        StartOnCorrectInput();
        elapsed += reaction;
        scene.Apply(step);
        if (!scene.Verify(step))
            return Fail("Проверьте результат в учебной сцене.");
        usedSubstitute |= substitute;
        step++;
        string result = nativeLayout ?? scene.Outcome;
        if (step < gesture.Chords.Length)
        {
            Exam?.Advance();
            Feedback = "good";
            Status = result.Length > 0 ? result : "Шаг выполнен. Следующее нажатие.";
            BeginStep();
            return null;
        }
        return Pass(result.Length > 0 ? result : "Сочетание выполнено.",
            nativeLayout != null ? "layout" : scene.HasResult ? "scene" : "keys", elapsed);
    }

    private ShortcutAttempt CheckLayout(string key, string text)
    {
        if (key != "A")
            return KeyChord.IsModifier(key) || key == "Space" || key == TargetChord?.Trigger
                ? null : Fail("Нажмите физическую A.", key);
        string observed = text.ToLowerInvariant() switch { "a" => "EN", "ф" => "RU", _ => "" };
        if (observed.Length == 0) return Fail("Для проверки нужна раскладка EN (US) или RU.", "A");
        if (beforeLayout == "")
        {
            StartOnCorrectInput();
            beforeLayout = observed;
            Exam?.Advance();
            Feedback = "good";
            Status = $"Сейчас {observed}. Переключите раскладку и снова нажмите A.";
            ResetTiming();
            return null;
        }
        if (observed == beforeLayout) return Fail($"По-прежнему {observed}. Повторите переключение.", "A");
        return Pass($"{beforeLayout} → {observed}. Раскладка сменилась.", "layout", (int)(clock() - started));
    }

    private ShortcutAttempt CheckCommand(string key, string text)
    {
        if (key == "Enter")
        {
            if (entry == "reboot")
            {
                scene.Apply(0);
                if (scene.Verify(0)) return Pass(scene.Outcome, "scene", (int)(clock() - started));
            }
            return Fail("Команда не совпала. Исправьте строку и нажмите Enter.", "Enter");
        }
        if (key == "Backspace")
            entry = entry.Length > 0 ? entry[..^1] : "";
        else if (text.Length == 1 && !char.IsControl(text[0]) && entry.Length < 64)
        {
            if ((entry + text).Equals("reboot"[..Math.Min(entry.Length + 1, 6)], StringComparison.Ordinal))
                StartOnCorrectInput();
            entry += text;
        }
        return null;
    }

    private void StartOnCorrectInput()
    {
        if (clockStarted) return;
        clockStarted = true;
        UpdateSessionClock();
        started = clock();
    }

    private ShortcutAttempt Fail(string message, string mistake = null, string highlight = null, bool countRecall = true)
    {
        // Count submitted triggers, rejected modifier-only gestures and layout/terminal submissions.
        // Releasing a partial ordinary chord is not a recall attempt.
        if (NamesOnly && countRecall && recallErrors < 3) recallErrors++;
        hadErrors = true;
        MistakeKey = mistake;
        highlightMistakeKey = highlight;
        Feedback = "error";
        if (Exam?.Reject() == true) usedExamHint = true;
        Status = ExamMode ? Exam.Failed ? "Экзамен не сдан. Использованы три подсказки." :
            Exam.Revealed ? "Подсказка открыта. Выполните текущий шаг." : "Действие не засчитано. Повторите попытку." : message;
        var attempt = Record(false, "keys", 0, mistake);
        ResetTiming(true);
        if (Finished) UpdateSessionClock();
        return attempt;
    }

    private ShortcutAttempt Pass(string message, string verification, int milliseconds)
    {
        StartOnCorrectInput();
        Feedback = "good";
        Status = message;
        var completed = Skill;
        VerifiedScene = scene.HasResult && !IsLayout ? scene.Snapshot(entry) : null;
        var attempt = Record(true, verification, Math.Clamp(milliseconds, 1, 60000));
        lastCompletion = ActiveMilliseconds;
        if (Solved == 0) firstCompletion = lastCompletion;
        Solved++;
        Exam?.Advance();
        picker?.Update(completed, hadErrors, Attempts);
        if (!Finished) Next(true);
        else UpdateSessionClock();
        return attempt;
    }

    internal object Result()
    {
        var exact = Attempts.Where(attempt => !attempt.IsSubstitute).ToArray();
        var substitute = Attempts.Where(attempt => attempt.IsSubstitute).ToArray();
        var mistakes = ExamMode ? [] : ShortcutReviewPlan.Analyze(exact, SeenSkills);
        return new
        {
            Session, Solved, Limit, Finished, Seconds, ActionsPerMinute, Preset, PresetTitle,
            shortcutReview = Review?.Progress(Solved), reviewAvailable = Review == null && ShortcutReviewPlan.CanPractice(mistakes),
            shortcutMistakes = mistakes.Take(8).Select(item => new
            {
                item.Skill.Keys, item.Skill.Title, item.Attempts, item.Errors,
                sideHint = sideHints.GetValueOrDefault(item.Skill.Keys)
            }),
            ExamMode, examPassed = ExamMode && Solved >= Limit, examFailed = Exam?.Failed == true,
            examHintsUsed = Exam?.HintsUsed ?? 0,
            score = ShortcutScore.From(Attempts),
            series = Times(exact),
            topMistakes = Mistakes(exact),
            substituteSeries = Times(substitute),
            substituteTopMistakes = Mistakes(substitute)
        };
    }

    private static IEnumerable<int?> Times(IEnumerable<ShortcutAttempt> attempts) =>
        attempts.Select(attempt => attempt.Correct ? (int?)attempt.Milliseconds : null);

    private static object Mistakes(IEnumerable<ShortcutAttempt> attempts) =>
        attempts.Where(attempt => !attempt.Correct && attempt.MistakeKey != null)
            .GroupBy(attempt => attempt.MistakeKey).Select(group => new { key = group.Key, count = group.Count() })
            .OrderByDescending(item => item.count).Take(8);

    private ShortcutAttempt Record(bool correct, string verification, int milliseconds, string mistake = null)
    {
        var attempt = new ShortcutAttempt
        {
            Skill = Skill.Id, Session = Session, Date = DateTime.Now,
            Correct = correct, Verification = verification, Milliseconds = milliseconds, MistakeKey = mistake,
            InputMode = usedSubstitute || InputMode == "substitute" && verification != "layout" ? "substitute" : "exact",
            Assisted = usedExamHint, Independent = ExamMode && !usedExamHint
        };
        Attempts.Add(attempt);
        return attempt;
    }

    internal static string ActionPrompt(Skill skill)
    {
        if (skill.Renamed) return skill.Title;
        return skill.Id switch
        {
            "terminal-right-paste" => "Вставить в терминал правой рукой",
            "terminal-right-copy" => "Скопировать из терминала правой рукой",
            "terminal-right-cut" => "Вырезать в терминале правой рукой",
            _ => ExamPrompt(skill)
        };
    }

    private static string ExamPrompt(Skill skill) => skill.Id switch
    {
        "code-help" => "Откройте палитру команд через справку редактора",
        "window-layout" => "Вызовите меню смены раскладки средствами системы",
        "layout-forward" => "Отметьте исходную раскладку пробной клавишей A, переключите язык и снова нажмите A",
        "layout-back" => "Отметьте исходную раскладку клавишей A, вернитесь к предыдущему языку и снова нажмите A",
        "chord-alt-j" => "Вызовите дополнительную команду редактора для J",
        "reboot" => "Перезапустите учебную систему командой",
        _ => skill.Keys.Contains('+') && (skill.Title.Contains(skill.Keys, StringComparison.OrdinalIgnoreCase) ||
            Gesture.TryParse(skill.Title, out var label) && label.Label == skill.Keys)
                ? "Выполните действие из группы «" + skill.Group + "»" : skill.Title
    };
}

internal sealed class PracticeScene
{
    private sealed record Scenario(string Sample, string Capture, string[] Tabs, string ArchivedTab, string[] Windows);

    private static readonly Scenario[] Scenarios =
    [
        new("build: 17 tests passed", "Отчёт · 17 проверок",
            ["Журнал", "Черновик", "Справка"], "Архив", ["Проводник", "Браузер"]),
        new("route: pier 4 at 08:15", "Расписание · причал 4",
            ["Карта", "Маршрут", "Билеты"], "История рейсов", ["Карты", "Расписание"]),
        new("studio: 3 tracks ready", "Студия · 3 дорожки",
            ["Микшер", "Запись", "Заметки"], "Демо", ["Список дорожек", "Проигрыватель"])
    ];

    internal static int VariantCount => Scenarios.Length;
    private readonly WorkbenchScene panel = new();
    private readonly string action;
    private readonly Scenario scenario;
    private string clipboard = "";
    private string captureId, clipboardCaptureId;
    private bool window = true, maximized, fullscreen, rebooted;

    internal string Outcome { get; private set; } = "";
    internal bool HasResult => action is not ("keys" or "digit" or "digits" or "symbol");

    internal PracticeScene(string action, int variant)
    {
        this.action = action;
        scenario = Scenarios[variant];
        if (action.StartsWith("tab-"))
        {
            panel.ReplaceItems(scenario.Tabs);
            panel.Selection = 1;
        }
        if (action == "paste") clipboard = scenario.Sample;
        if (action is "copy" or "cut" or "transfer") panel.Body = scenario.Sample;
        if (action == "undo") panel.Body = scenario.Sample + "!";
        if (action == "terminal-open") panel.Terminal = false;
        if (action == "window-switch") panel.ReplaceItems(scenario.Windows);
    }

    internal void Apply(int step)
    {
        Outcome = action switch
        {
            "copy" => Copy(),
            "cut" => Cut(),
            "paste" => Paste(),
            "transfer" => step == 0 ? Cut() : Paste(),
            "undo" => Undo(),
            "tab-new" => NewTab(),
            "tab-cycle" => step == 0 ? NewTab() : ChangeTab(-1),
            "tab-close" => CloseTab(),
            "tab-restore" => RestoreTab(),
            "tab-prev" => ChangeTab(-1),
            "tab-next" => ChangeTab(1),
            "window-close" => Toggle(ref window, "Учебное окно закрыто."),
            "window-max" => Toggle(ref maximized, "Учебное окно развёрнуто."),
            "window-full" => Toggle(ref fullscreen, "Учебное окно перешло в полный экран."),
            "window-switch" => ChangeTab(1, "Активное окно"),
            "terminal-open" => Toggle(ref panel.Terminal, "Учебная консоль открыта."),
            "screenshot" => TakeCapture("Учебный снимок создан."),
            "screenshot-copy" => step == 0 ? TakeCapture("Снимок готов. Скопируйте его.") : CopyCapture(),
            "reboot" => Toggle(ref rebooted, "Учебная консоль приняла команду."),
            _ => ""
        };
    }

    internal bool Verify(int step) => action switch
    {
        "copy" => clipboard == scenario.Sample && panel.Body == scenario.Sample,
        "cut" => clipboard == scenario.Sample && panel.Body.Length == 0,
        "paste" => clipboard == scenario.Sample && panel.Body == scenario.Sample,
        "transfer" => clipboard == scenario.Sample && panel.Body == (step == 0 ? "" : scenario.Sample),
        "undo" => panel.Body == scenario.Sample,
        "tab-new" => panel.Items.Count == 4 && panel.Selected == "Новая вкладка",
        "tab-cycle" => panel.Items.Count == 4 && panel.Selected == (step == 0 ? "Новая вкладка" : scenario.Tabs[2]),
        "tab-close" => panel.Items.Count == 2 && !panel.Items.Contains(scenario.Tabs[1]),
        "tab-prev" => panel.Selected == scenario.Tabs[0],
        "tab-next" => panel.Selected == scenario.Tabs[2],
        "tab-restore" => panel.Items.Count == 4 && panel.Selected == scenario.ArchivedTab,
        "window-switch" => panel.Selected == scenario.Windows[1],
        "window-close" => !window,
        "window-full" => fullscreen,
        "window-max" => maximized,
        "terminal-open" => panel.Terminal,
        "screenshot" => captureId != null,
        "screenshot-copy" => captureId != null && (step == 0 || clipboardCaptureId == captureId),
        "reboot" => rebooted,
        _ => true
    };

    internal object Snapshot(string entry) => new
    {
        action, tabs = panel.Items, active = panel.Selection, body = panel.Body, entry, clipboard,
        window, maximized, fullscreen, captured = captureId != null, captureId, clipboardCaptureId, terminal = panel.Terminal, rebooted
    };

    private string Copy() { clipboard = panel.Body; return "Учебная строка в буфере обмена."; }
    private string Undo() { panel.Body = scenario.Sample; return "Последний введённый знак удалён."; }
    private string Cut() { clipboard = panel.Body; panel.Body = ""; return "Строка вырезана в учебный буфер."; }
    private string Paste() { panel.Body = clipboard; return "Вставленная строка совпала с содержимым буфера."; }
    private string NewTab() { panel.AddItem("Новая вкладка"); return "Новая вкладка открыта."; }
    private string CloseTab() { panel.RemoveSelected(); return $"Закрыта выбранная вкладка «{scenario.Tabs[1]}»."; }
    private string RestoreTab() { panel.AddItem(scenario.ArchivedTab); return $"Вкладка «{scenario.ArchivedTab}» восстановлена."; }
    private string ChangeTab(int offset, string label = "Активна вкладка")
    {
        panel.Selection = (panel.Selection + offset + panel.Items.Count) % panel.Items.Count;
        return $"{label} «{panel.Selected}».";
    }
    private static string Toggle(ref bool value, string message) { value = !value; return message; }
    private string TakeCapture(string message)
    {
        captureId = Guid.NewGuid().ToString("N");
        return message;
    }

    private string CopyCapture()
    {
        if (captureId == null) return "Сначала сделайте снимок.";
        clipboardCaptureId = captureId;
        clipboard = scenario.Capture;
        return "Свежий учебный снимок найден в буфере обмена.";
    }
}
