using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace TouchTypingStudio;

// A command is a physical gesture, never a string that can be typed or pasted for credit.
// Layout only describes what to draw on the keycaps and which text the exercise asks for.
internal sealed record TypingAtom(string Kind, string Value, string Layout, NavigationCue Navigation = null)
{
    // Only the scene opening is saved. Rebuild transient caret snapshots from it on resume.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NavigationScene Scene { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SelectionScene Selection { get; init; }
    internal NavigationFrame Frame { get; init; }
    internal bool Command => Kind == "command";
    internal string DisplayFor(bool windows) => Command ? "⟦" + LabelFor(windows) + "⟧" : Value;
    internal string LabelFor(bool windows)
    {
        if (!Command) return Value;
        // The stored, layout-independent physical gesture remains unchanged.
        if (!windows || !Value.Contains("Super", StringComparison.Ordinal)) return Value;
        return string.Join("+", Chord.Tokens.OrderBy(k => KeyChord.Family(k) == "Super" ? 0 : 1)
            .Select(k => k.Replace("Super", "Win", StringComparison.Ordinal)));
    }
    internal KeyChord Chord => Command ? NavigationPractice.MotionChord(Value) ?? Gesture.Parse(Value).Chords[0] : null;

    internal bool IsValid() => (Layout is "RU" or "EN") && (Navigation == null || Navigation.Valid) &&
        (Kind == "text" ? Value?.Length == 1 && (TypingKeyboard.Supports(Value[0]) || Value[0] is '\n' or '\t') :
        Kind == "command" && Gesture.TryParse(Value, out var g) && g.Chords.Length == 1 && g.Chords[0].Label == Value);
}

internal sealed partial class MixedTypingRun
{
    internal const string SystemMode = "SystemHotkeys";
    internal static bool IsRetiredCommandMode(string mode) =>
        mode is "Hotkeys" or "WordsDigitsHotkeys" or SystemMode;
    internal static bool IsListed(string mode) => !IsRetiredCommandMode(mode) && mode is not (NavigationPractice.EditMode or NavigationPractice.SelectionMode);

    internal const string CommandModeNotice = "Тренируйте сочетания в разделе «Горячие клавиши».";
    private static readonly string[] SystemCommon = ["Super+Left", "Super+Right", "Super+Up",
        "Alt+Tab", "Alt+Left", "Alt+Right", "Alt+Home"];
    private static readonly string[] SystemWindows = ["Super+E", "Super+D", "Super+I", "Alt+Super+1"];
    private static readonly string[] SystemUbuntu = ["Super+PageUp", "Super+PageDown", "Super+A", "Shift+Super+PageDown"];
    internal static readonly IReadOnlyDictionary<string, string> Modes = new Dictionary<string, string>
    {
        ["Digits"] = "Цифры", ["TopRow"] = "Цифры и знаки верхнего ряда",
        ["Hotkeys"] = "Горячие клавиши", [SystemMode] = "Win/Super и Alt · с захватом клавиш", ["WordsDigits"] = "Слова и цифры",
        ["WordsDigitsHotkeys"] = "Слова, цифры и горячие клавиши",
        [NavigationPractice.WordsMode] = "Shorts Word + стрелки",
        [NavigationPractice.EditMode] = "Shorts Word · редактирование",
        [NavigationPractice.FlowMode] = NavigationPractice.FlowTitle,
        [NavigationPractice.SelectionMode] = "Выделение с Shift"
    };
    // These run inside a normal unprivileged foreground window. System-reserved chords
    // (e.g. Alt+Tab) match by the same mechanism if delivered, but are not made a
    // prerequisite in the course: don't train an impossible shortcut under a compositor.
    private static readonly string[] BasicCommands = ["Ctrl+C", "Ctrl+V", "Ctrl+X", "Ctrl+Z", "Ctrl+S", "Ctrl+A", "F2"];
    // Useful everyday actions that stay in an ordinary foreground window.
    // They extend only the standalone Hotkeys course, not word exercises.
    private static readonly string[] EverydayCommands = [
        "Ctrl+F", "Ctrl+Y", "Ctrl+T", "Ctrl+W", "Ctrl+Shift+T",
        "Ctrl+Left", "Ctrl+Right", "Ctrl+Backspace", "Ctrl+Delete", "Shift+Home", "Shift+End"];
    private static readonly string[] MoreCommands = ["Ctrl+Shift+P", "Ctrl+Enter", "Ctrl+P", "Ctrl+F", "F3", "Shift+F3", "F12", "Ctrl+2", "Alt+Left"];

    internal readonly string Mode, Title, StartLayout;
    internal readonly int Level, TimeLimit, Cycles;
    private readonly Random random;
    private readonly Stopwatch watch = new();
    private readonly double priorSeconds;
    private double lastAcceptedActiveMs;
    private string previousTextKey, previousLayout;
    private bool mistakeAtCurrent, skipNextInterval;
    internal TypingLatency Latency { get; } = new();
    internal TypingConfusions Confusions { get; } = new();
    private readonly Dictionary<TypingAtom, int> mistakes;
    private readonly HashSet<string> held = new(StringComparer.Ordinal);
    // A key consumed as a command stays consumed until key-up, even if its OS text
    // callback or auto-repeat arrives after the exercise advanced to a text unit.
    private readonly HashSet<string> consumedTriggers = new(StringComparer.Ordinal);
    private readonly List<TypingAtom> plan;
    private readonly bool includesText, includesCommands;
    private readonly int[] lengths;
    private int cycleIndex, cycleStart, absoluteOffset;
    private int? typedTextCount;
    internal int? TypedTextCount => typedTextCount;
    private string carry = "";
    private KeyChord[] layoutBindings = [];
    private string rightAltMode = "alt";
    private bool paired = true;
    internal bool PhysicalHands { get; set; }
    private string handHint = "";
    internal bool WindowsLabels { get; private set; }
    private bool saved, paused;
    internal ExamHintBudget Exam { get; private set; }
    internal string AttemptId { get; } = Guid.NewGuid().ToString("N");
    internal int Position { get; private set; }
    internal int Errors { get; private set; }
    private readonly TypingErrorPause errorPause;

    internal void ClearErrorPause()
    {
        if (errorPause?.Pending != true) return;
        errorPause.Clear();
        if (Active && !WaitingForInput) watch.Start();
    }

    internal long ErrorPauseUntil => errorPause?.SavedDeadline ?? 0;
    internal bool IsInfinite => Cycles == 0;
    internal int? PlannedUnits => IsInfinite ? null : plan.Count;
    internal bool Completed => !IsInfinite && Position >= plan.Count;
    internal bool Finished => Completed || Exam?.Failed == true || (TimeLimit > 0 && Seconds >= TimeLimit);
    private bool Active => !paused && !saved && !Finished;
    internal bool Running => Active && errorPause?.Pending != true;
    private bool WaitingForInput => Position == 0 && priorSeconds == 0 && !watch.IsRunning && watch.ElapsedTicks == 0;
    internal bool CanSave => !saved && (Exam == null || Finished) && (Position > 0 || Errors > 0);
    internal bool LastCorrect { get; private set; } = true;
    internal bool ConsumePhysical { get; private set; }
    internal double Seconds => TimeLimit > 0 ? Math.Min(TimeLimit, priorSeconds + watch.Elapsed.TotalSeconds) : priorSeconds + watch.Elapsed.TotalSeconds;
    private bool ExamPassed => Exam != null && Completed && !Exam.Failed &&
        (!IsTextMode(Mode) || TypingRun.PracticePassed(Position, Errors));
    private int ExamThreshold => Exam != null && IsTextMode(Mode) ? TypingRun.PracticeThreshold : 0;
    internal double Accuracy => Position == 0 ? 0 : 100d * Position / ((double)Position + Errors);
    internal IReadOnlyDictionary<TypingAtom, int> Mistakes => mistakes;
    internal IReadOnlyList<TypingAtom> Units => plan;
    internal TypingAtom Expected => !Completed ? plan[Position - absoluteOffset] : null;

    private MixedTypingRun(string mode, string title, string layout, int level, int seconds, bool infinite,
        IReadOnlyList<IReadOnlyList<TypingAtom>> cycles, Random random, int position = 0, int errors = 0,
        double activeSeconds = 0, IReadOnlyDictionary<TypingAtom,int> previousMistakes = null, string attemptId = null,
        TypingErrorPause errorPause = null)
    {
        if (cycles.Count is < 1 or > 5 || cycles.Any(c => c == null || c.Count is < 1 or > 550))
            throw new ArgumentException("Некорректная длина тренировки.");
        Mode = mode; Title = title; StartLayout = layout == "RU" ? "RU" : "EN"; Level = level;
        TimeLimit = Math.Clamp(seconds, 0, 3600); Cycles = infinite ? 0 : cycles.Count;
        this.random = random ?? Random.Shared;
        lengths = cycles.Select(c => c.Count).ToArray();
        plan = cycles.SelectMany(c => c).ToList();
        if (plan.Distinct().Any(a => a == null || !a.IsValid()) || position < 0 || position > plan.Count || errors < 0 ||
            !double.IsFinite(activeSeconds) || activeSeconds < 0) throw new ArgumentException("Некорректные данные тренировки.");
        includesCommands = plan.Any(unit => unit.Command);
        includesText = !includesCommands || plan.Any(unit => !unit.Command && unit.Value.Any(c => !char.IsWhiteSpace(c)));
        Position = position; Errors = errors; priorSeconds = activeSeconds;
        typedTextCount = includesText ? plan.Take(position).Count(unit => !unit.Command) : 0;
        lastAcceptedActiveMs = activeSeconds * 1000;
        skipNextInterval = position > 0;
        if (position > 0)
        {
            var previous = plan[position - 1];
            if (!previous.Command) { previousTextKey = previous.Value; previousLayout = previous.Layout; }
        }
        this.errorPause = errorPause;
        if (Guid.TryParseExact(attemptId, "N", out _)) AttemptId = attemptId;
        mistakes = previousMistakes == null ? [] : new(previousMistakes);
        while (cycleIndex < lengths.Length - 1 && Position >= cycleStart + lengths[cycleIndex]) cycleStart += lengths[cycleIndex++];
        Resume();
    }

    internal static MixedTypingRun Create(string mode, string layout, int level, int seconds, int cycles, bool infinite, Random random,
        string rightAltMode = "alt", bool windows = false, bool examMode = false, Func<int> errorPauseSeconds = null,
        NavigationFlowStats previousNavigation = null)
    {
        if (!Modes.TryGetValue(mode, out string title)) throw new ArgumentException("Выберите режим практики.");
        layout = layout == "RU" ? "RU" : "EN"; level = Math.Clamp(level, 0, 2);
        if (mode == SystemMode)
        {
            string[] commands = [.. SystemCommon, .. windows ? SystemWindows : SystemUbuntu];
            var plan = Enumerable.Range(0, 4).SelectMany(_ => commands.OrderBy(_ => random.Next()))
                .Select(key => new TypingAtom("command", key, layout)).ToArray();
            return new(mode, title, layout, 0, 0, false, [plan], random) { Exam = examMode ? new ExamHintBudget() : null };
        }
        if (NavigationPractice.IsMode(mode)) examMode = false;
        if (examMode) infinite = false;
        bool adaptive = mode == NavigationPractice.FlowMode && previousNavigation?.Mixups >= 2;
        var plans = Enumerable.Range(0, infinite ? 1 : Math.Clamp(cycles, 1, 5))
            .Select(_ => (IReadOnlyList<TypingAtom>)Generate(mode, layout, level, random, rightAltMode, adaptive)).ToArray();
        return new(mode, title, layout, level, seconds, infinite, plans, random,
            errorPause: examMode || errorPauseSeconds == null ? null : new TypingErrorPause(errorPauseSeconds))
            { Exam = examMode ? new ExamHintBudget() : null,
              NavigationStats = NavigationPractice.IsDocument(mode) ? NewNavigationStats(adaptive) : null };
    }

    internal static MixedTypingRun FromPlan(string mode, string title, IReadOnlyList<TypingAtom> units,
        int position = 0, int errors = 0, double activeSeconds = 0, IReadOnlyDictionary<TypingAtom,int> mistakes = null,
        string attemptId = null, TypingErrorPause errorPause = null)
        => new(mode, title, units.FirstOrDefault()?.Layout, 0, 0, false, [units], null, position, errors, activeSeconds,
            mistakes, attemptId, errorPause);

    internal static bool IsTextMode(string mode) => mode is "Digits" or "TopRow" or "WordsDigits";

    internal static string GenerateText(string mode, string layout, int level, Random random)
    {
        if (!IsTextMode(mode)) throw new ArgumentException("Для этого упражнения нужны физические сочетания.");
        return string.Concat(Generate(mode, layout, level, random, "alt").Select(atom => atom.Value)).TrimEnd();
    }

    private static List<TypingAtom> Generate(string mode, string firstLayout, int level, Random random, string actualRightAltMode,
        bool adaptive = false)
    {
        if (mode == NavigationPractice.SelectionMode) return SelectionScene.Cycle(firstLayout, level, random);
        if (mode == NavigationPractice.FlowMode) return NavigationScene.Cycle(firstLayout, level, random, adaptive);
        int goal = random.Next(350, 551);
        if (NavigationPractice.IsMode(mode)) return NavigationPractice.Generate(mode, firstLayout, level, goal, random);
        var atoms = new List<TypingAtom>(goal);
        string[] commands = (level == 0 ? BasicCommands : [.. BasicCommands, .. MoreCommands]).OrderBy(_ => random.Next()).ToArray();
        // Repeat the foundation in both layouts, then practice explicit sides
        // followed by the everyday extensions. AltGr may teach the physical
        // right-thumb position, but must never stand in for a normal Alt chord.
        string[] navigation = ["LAlt+Right", actualRightAltMode switch
        {
            "alt" => "RAlt+D",
            "altgr" => "RAlt",
            _ => "LAlt+Left"
        }];
        string[] rotation = mode == "Hotkeys"
            ? [.. commands, .. commands, .. navigation,
                .. EverydayCommands.Except(commands).OrderBy(_ => random.Next()), "Alt+Home", "Alt+Right",
                .. new[] { "Shift+Left", "Shift+Right", "Shift+Tab", "Alt+Down", "F3", "Shift+F3" }.Except(commands)]
            : commands;
        string Command(int index) => rotation[index % rotation.Length];
        void Text(string text, string lang)
        {
            foreach (char c in text)
                if (atoms.Count < goal) atoms.Add(new("text", c.ToString(), lang));
        }
        int i = 0;
        using var russianLabels = TypingMaterial.NumberLabels("RU", random).GetEnumerator();
        using var englishLabels = TypingMaterial.NumberLabels("EN", random).GetEnumerator();
        int[] digits = Enumerable.Range(0, 10).ToArray(), signs = (int[])digits.Clone();
        while (atoms.Count < goal)
        {
            string lang = (i % 2 == 0 || mode is "TopRow" or "Digits") ? firstLayout : (firstLayout == "RU" ? "EN" : "RU");
            if (mode == "Digits") Text(random.Next(10).ToString(System.Globalization.CultureInfo.InvariantCulture), lang);
            else if (mode == "TopRow")
            {
                // Cover every digit and shifted symbol in every 20 units, in new orders.
                if (i % 20 == 0) { random.Shuffle(digits); random.Shuffle(signs); }
                int digit = (i % 2 == 0 ? digits : signs)[i / 2 % 10];
                var cap = TypingKeyboard.Rows[0][digit == 0 ? 10 : digit];
                var layout = lang == "RU" ? Layout.Russian : Layout.English;
                Text(i % 2 == 0 ? cap.Base(layout) : cap.Shifted(layout), lang);
            }
            else
            {
                if (mode != "Hotkeys")
                {
                    var labels = lang == "RU" ? russianLabels : englishLabels;
                    labels.MoveNext();
                    Text(TypingMaterial.NumberPhrase(random, lang, level, labels.Current), lang);
                    if (mode == "WordsDigitsHotkeys" && i % 3 == 1)
                        Text(lang == "RU" ? "№" : "#", lang);
                    Text(" ", lang);
                }
                if (mode != "WordsDigits" && atoms.Count < goal)
                    atoms.Add(new("command", Command(i), lang));
            }
            i++;
        }
        return atoms;
    }

    internal void SetGuide(bool usePairedTechnique, string actualRightAltMode, bool windows)
    { paired = usePairedTechnique; rightAltMode = actualRightAltMode; WindowsLabels = windows; }

    internal void SetLayoutBindings(params string[] bindings) => layoutBindings = bindings
        .Where(b => Gesture.TryParse(b, out var g) && g.Chords.Length == 1)
        .Select(b => Gesture.Parse(b).Chords[0]).ToArray();
    internal void Pause()
    {
        paused = true;
        skipNextInterval = true;
        watch.Stop();
        held.Clear();
        consumedTriggers.Clear();
        ConsumePhysical = false;
    }
    internal void Resume()
    {
        if (saved || Finished) return;
        paused = false;
        if (!WaitingForInput && errorPause?.Pending != true) watch.Start();
    }
    internal void Saved() => saved = true;

    internal TypingInputOutcome Enter(TypingInput input)
    {
        var (text, layout, physicalKey) = input;
        var skipped = new TypingInputOutcome(TypingInputKind.Skip, physicalKey);
        if (!Active || errorPause?.CountingDown == true || text?.Length != 1) return skipped; // a commit from an IME may span many chars; bulk paste never completes a drill
        if (char.IsControl(text[0]) && text[0] is not ('\b' or '\n' or '\t')) return skipped;
        if (Exam != null && text[0] == '\b') return skipped;
        if (consumedTriggers.Count > 0 || held.Any(k => KeyChord.Family(k) is "Ctrl" or "Alt" or "Super")) return skipped;
        var target = Expected;
        // Physical events are the only way to enter or miss a command. Its
        // accompanying text notification must never count the same strike twice.
        if (target.Command) return skipped;
        bool correct = text == target.Value;
        bool recovering = errorPause?.Pending == true;
        if (correct) Advance();
        else if (Miss())
        {
            if (layout == null || layout == target.Layout)
                Confusions.Record(target.Value, text, target.Layout);
        }
        else return skipped;
        var preferred = target.Layout == "RU" ? Layout.Russian : Layout.English;
        var expected = TypingKeyboard.Hint(target.Value[0], preferred);
        return new TypingInputOutcome(correct ? TypingInputKind.Correct : TypingInputKind.Miss,
            physicalKey, Exam == null && target.Frame?.Stage is not (5 or 6) ? expected?.PhysicalName : null,
            ErrorPauseStarted: !recovering && errorPause?.Pending == true,
            ScoreKey: text[0] == '\b' ? null : TypingKeyboard.AccuracyHint(target.Value[0], preferred, correct ? physicalKey : null));
    }

    internal TypingInputOutcome PhysicalInput(string key, bool pressed)
    {
        var target = Expected;
        string expected = Exam != null || target == null || target.Frame?.Stage is 5 or 6 ? null : target.Command ? target.Chord.Trigger :
            TypingKeyboard.Hint(target.Value[0], target.Layout == "RU" ? Layout.Russian : Layout.English)?.PhysicalName;
        var (position, errors, recovering) = (Position, Errors, errorPause?.Pending == true);
        Physical(key, pressed);
        return new TypingInputOutcome(Position > position ? TypingInputKind.Correct :
            Errors > errors ? TypingInputKind.Miss : TypingInputKind.Skip, key, expected,
            ErrorPauseStarted: !recovering && errorPause?.Pending == true);
    }

    private bool Physical(string key, bool pressed)
    {
        ConsumePhysical = false;
        if (string.IsNullOrEmpty(key)) return false;
        if (!pressed) { held.Remove(key); consumedTriggers.Remove(key); return false; }
        if (!Active || errorPause?.CountingDown == true) return false;
        var chord = Expected.Command ? Expected.Chord : null;
        bool modifier = KeyChord.IsModifier(key);
        bool blockedText = held.Any(k => KeyChord.Family(k) is "Ctrl" or "Alt" or "Super");
        ConsumePhysical = chord != null || blockedText || modifier && KeyChord.Family(key) is not "Shift";
        // Physical lock events can change native text but are not failures unless
        // a lesson explicitly expects that particular key.
        if (key is ("NumLock" or "CapsLock" or "ScrollLock") && chord?.Trigger != key)
            return ConsumePhysical = false;
        if (!held.Add(key)) return ConsumePhysical = ConsumePhysical || consumedTriggers.Contains(key);
        bool onlyTrigger = held.All(k => KeyChord.IsModifier(k) || k == key);
        // Windows may precede AltGr with synthetic LCtrl. Only a drill on
        // the standalone physical RAlt position folds that specific pair.
        bool standaloneAltGr = chord?.Trigger == null && chord?.Label == "RAlt" && rightAltMode == "altgr" &&
            key == "RAlt" && held.SetEquals(["LCtrl", "RAlt"]);
        bool targetPressed = chord != null && (chord.Trigger == null ? modifier && (standaloneAltGr || chord.FitsModifiers(held)) :
            !modifier && onlyTrigger && (chord.Trigger == key && chord.FitsModifiers(held) ||
            chord.AcceptsNavigationKeypad(key, held)));
        // Accept a physical Ctrl navigation layer on either layout, as well as
        // OS-remapped Caps keys and ordinary arrow/Home/End events.
        if (Mode == NavigationPractice.FlowMode && chord != null && onlyTrigger &&
            NavigationPractice.Direction(key) == chord.Trigger && held.Count(k => KeyChord.Family(k) == "Ctrl") == 1 &&
            held.All(k => k == key || KeyChord.Family(k) is "Ctrl" or "Shift") &&
            held.Count(k => KeyChord.Family(k) == "Shift") == chord.Modifiers.Length)
            targetPressed = true;
        bool matches = targetPressed && (!PhysicalHands || standaloneAltGr ||
            ShortcutCatalog.FitsPracticeModifiers(chord, held, rightAltMode == "alt", paired: paired));
        // A modifier-only OS binding (e.g. Alt+Shift) has no trigger key. Its
        // prefix must also remain unconsumed so a native frontend can route the
        // full switch. Track it for exact matching; never credit an unrelated step.
        bool switchingLayout = layoutBindings.Any(c => c.Trigger == null
            ? modifier && held.All(active => KeyChord.IsModifier(active) &&
                c.Modifiers.Any(expected => KeyChord.Fits(expected, active))) &&
                held.Select(KeyChord.Family).Distinct().Count() == held.Count
            : c.Trigger == key && onlyTrigger && c.FitsModifiers(held));
        if (switchingLayout && !targetPressed) return ConsumePhysical = false;
        if (modifier && (chord == null || chord.Trigger != null)) return ConsumePhysical;
        if (chord != null)
        {
            if (!modifier) consumedTriggers.Add(key);
            // A mapped AltGr can arrive as physical RAlt alone (GTK) or
            // with a synthetic Ctrl (Windows). It is not a system Alt in either case.
            bool unavailable = rightAltMode != "alt" && chord.Trigger != null && held.Contains("RAlt");
            if (matches && !unavailable) Advance();
            else if ((!modifier || PhysicalHands && targetPressed) && !unavailable)
            {
                bool shifted = held.Any(k => KeyChord.Family(k) == "Shift");
                bool motionKey = NavigationPractice.IsMotion(key) || NavigationPractice.Direction(key) != null;
                Miss(NavigationStats != null && motionKey && shifted != chord.Modifiers.Contains("Shift"));
                if (PhysicalHands && chord.Modifiers.Length > 0 && (targetPressed || key == chord.Trigger))
                    handHint = ShortcutCatalog.SideHint(ShortcutCatalog.PracticeChord(chord, rightAltMode == "alt", paired: paired));
            }
            else if (unavailable && PhysicalHands && !modifier)
                handHint = ShortcutCatalog.AltGuideNote(chord, rightAltMode);
        }
        else if (NavigationPractice.IsMode(Mode) && NavigationPractice.IsMotion(key))
        {
            // Navigation keys have no text event; count a wrong arrow over a word exactly once.
            consumedTriggers.Add(key);
            ConsumePhysical = true;
            Miss(NavigationStats != null && char.IsUpper(Expected.Value[0]));
        }
        else if (blockedText && !modifier) Miss(); // Ctrl+V over a text unit is not text input
        return ConsumePhysical;
    }

    private bool Miss(bool mixup = false)
    {
        // Shortcut attempts still count for feedback. Text practice starts on the first matching character.
        if (errorPause?.Pending == true) return false;
        if (WaitingForInput && (!Expected.Command || NavigationPractice.IsMode(Mode)))
        {
            if (NavigationStats != null) NavigationStats.LastMixup = mixup;
            if (Mode == NavigationPractice.SelectionMode) LastCorrect = false;
            return false;
        }
        var atom = Expected;
        if (atom.Frame?.Stage == 6 && mistakeAtCurrent)
        {
            NavigationStats.LastMixup = mixup;
            return false;
        }
        if (Exam != null && !atom.Command)
        {
            if (mistakeAtCurrent)
            {
                if (Exam.Reject() && Exam.Failed) watch.Stop();
                return false;
            }
        }
        handHint = "";
        NavigationAttempt(false, mixup);
        if (atom.Frame != null) atom = atom with { Scene = null, Selection = null, Frame = null };
        mistakes[atom] = mistakes.GetValueOrDefault(atom) + 1;
        Latency.MissKey(atom.Value, atom.Layout,
            !atom.Command && previousLayout == atom.Layout ? previousTextKey : null);
        mistakeAtCurrent = true;
        Errors++; LastCorrect = false;
        Exam?.Reject();
        if (!Finished && (Mode == "mistake-review" || !atom.Command || NavigationStats != null) && errorPause?.TryStart() == true)
        {
            watch.Stop();
            held.Clear();
            consumedTriggers.Clear();
        }
        if (Finished) watch.Stop();
        return true;
    }
    private void Advance()
    {
        bool first = WaitingForInput;
        if (errorPause?.Ready == true) ClearErrorPause();
        if (first) watch.Start();
        var accepted = Expected;
        if (includesText && !accepted.Command) typedTextCount++;
        double activeMs = Seconds * 1000;
        NavigationAttempt(true, false, activeMs);
        if (!first && !mistakeAtCurrent && !skipNextInterval)
            Latency.ObserveKey(accepted.Value, accepted.Layout,
                (int)Math.Round(activeMs - lastAcceptedActiveMs),
                !accepted.Command && previousLayout == accepted.Layout ? previousTextKey : null);
        lastAcceptedActiveMs = activeMs;
        previousTextKey = accepted.Command ? null : accepted.Value;
        previousLayout = accepted.Layout;
        mistakeAtCurrent = false;
        skipNextInterval = false;
        handHint = "";
        Position++; LastCorrect = true;
        Exam?.Advance();
        if (Completed) { watch.Stop(); return; }
        if (IsInfinite && Position == absoluteOffset + plan.Count)
        {
            carry = string.Concat(plan.TakeLast(9).Select(a=>a.DisplayFor(WindowsLabels)));
            absoluteOffset += plan.Count; cycleIndex++;
            plan.Clear(); plan.AddRange(Generate(Mode, StartLayout, Level, random, rightAltMode, NavigationStats?.Adaptive == true));
        }
        else if (!IsInfinite && Position == cycleStart + lengths[cycleIndex]) cycleStart += lengths[cycleIndex++];
    }

    internal object State(string nativeLayout, TypingInputOutcome? outcome = null, bool compactTyping = false)
    {
        var atom = Expected;
        bool showGuide = (Exam == null || Exam.Revealed) && atom?.Frame?.Stage is not (5 or 6);
        var preferred = atom?.Layout == "RU" ? Layout.Russian : Layout.English;
        KeyHint hint = atom != null && !atom.Command ? TypingKeyboard.Hint(atom.Value[0], preferred) : null;
        string key = atom == null ? "" : atom.Command ? atom.Chord.Trigger ?? "" : hint == null ? "" : ShortcutCatalog.KeyName(hint.Cap);
        string modifier = hint?.Modifier switch { LinuxKey.LeftShift => "LShift", LinuxKey.RightShift => "RShift", _ => "" };
        GuideKey[] targets = atom == null ? [] : atom.Command ? ShortcutCatalog.Guide(atom.Chord, null, paired, rightAltMode == "alt", PhysicalHands) :
            (modifier == "" ? new[] { key } : [modifier, key]).Select(k => new GuideKey(k, k, ShortcutCatalog.Finger(k))).ToArray();
        string expectedNote = atom?.Value switch
        {
            "Alt+Super+1" => "В Windows открывает список последних файлов и действий первого приложения на панели задач. Нажмите 1 в верхнем ряду.",
            "Super+I" => "В Windows открывает параметры компьютера без поиска в меню «Пуск».",
            "Super+A" => "В GNOME открывает список приложений: можно сразу искать по названию.",
            "Shift+Super+PageDown" => "В GNOME переносит активное окно на следующий рабочий стол.",
            "LAlt+Right" => "Вперёд по истории: левый Alt большим пальцем, правая рука на стрелке.",
            "LAlt+Left" when rightAltMode == "unknown" =>
                "Назад по истории: левый Alt большим пальцем. Роль правой клавиши не подтверждена; этот цикл не требует её.",
            "LAlt+Left" => "Назад по истории: левый Alt большим пальцем, правая рука на стрелке.",
            "RAlt" when rightAltMode == "altgr" =>
                "Нажмите AltGr правым большим пальцем. Здесь проверяем только положение клавиши, а не сочетание с Alt.",
            "RAlt" => "Нащупайте правую клавишу Alt большим пальцем. Нажмите только её.",
            "RAlt+D" when rightAltMode == "alt" => "В адресную строку: правый Alt большим пальцем, D левым средним.",
            "RAlt+D" => "Правый Alt этой раскладки не подтверждён как обычный Alt. Выберите стандартную раскладку EN или RU.",
            string motion when NavigationPractice.IsMode(Mode) && NavigationPractice.IsMotion(motion) =>
                NavigationPractice.Instruction(motion),
            _ => atom?.Command == true ? ShortcutCatalog.AltGuideNote(atom.Chord, rightAltMode) : ""
        };
        if (PhysicalHands && atom?.Command == true && (atom.Chord.Trigger != null || atom.Chord.Modifiers.Length > 1) &&
            (rightAltMode == "alt" || !atom.Chord.Modifiers.Contains("RAlt")))
            expectedNote = (expectedNote + " " + ShortcutCatalog.SideHint(ShortcutCatalog.PracticeChord(atom.Chord, rightAltMode == "alt", paired: paired))).Trim();
        string Display(TypingAtom item, bool isCurrent) => item.Command && item.Frame?.Stage is 5 or 6 ? "" :
            NavigationPractice.IsMode(Mode) && item.Command
            ? "⟦" + (item.Value switch { "Left" => "←", "Right" => "→", "Up" => "↑", "Down" => "↓", "Backspace" => "⌫", _ => item.Value }) + "⟧"
            : Exam != null && item.Command && !(isCurrent && showGuide) ? "⟦Действие⟧" : item.DisplayFor(WindowsLabels);
        int visibleIndex = Position - absoluteOffset;
        bool compact = compactTyping && Running;
        string before = NavigationStats != null ? "" : (IsInfinite && visibleIndex < 9 ? carry : "") + string.Concat(plan.Take(visibleIndex).TakeLast(18).Select(a => Display(a, false)));
        string after = atom?.Frame?.Stage is 5 or 6 ? atom.Frame.Fragment :
            string.Concat(plan.Skip(visibleIndex).Take(75).Select((a, i) => Display(a, i == 0)));
        var errors = Mistakes.Where(kv => Exam == null || !kv.Key.Command).GroupBy(kv => kv.Key.LabelFor(WindowsLabels))
            .Select(g => new { key = g.Key, count = g.Sum(kv => kv.Value) }).OrderByDescending(a => a.count).ThenBy(a => a.key).ToArray();
        double elapsed = Seconds;
        double cpm = elapsed > 0 && (elapsed >= 1 || Finished) ? 60d * Position / elapsed : 0;
        double? textCpm = typedTextCount.HasValue && includesText
            ? elapsed > 0 && (elapsed >= 1 || Finished) ? 60d * typedTextCount.Value / elapsed : 0
            : null;
        return new {
            id = AttemptId, infinite = IsInfinite, completedPlan = Completed, title = Title, source = "", mode = Mode, typedActions = true, requiresSystemCapture = Mode == SystemMode, expectedKind = atom?.Kind ?? "",
            expectedKeys = showGuide ? targets.Select(k => k.Key).ToArray() : [],
            expectedTargets = (showGuide ? targets : []).Select(k => new { key = k.Key, finger = k.Finger }).ToArray(),
            expectedNote = showGuide && NavigationStats == null ? expectedNote : "", handHint = showGuide ? handHint : "",
            expected = atom == null ? "" : atom.Command ? showGuide || atom.Frame != null ? atom.Value : ExamCommand(atom.Value) : CodeText.Display(atom.Value[0]),
            navigation = (object)atom?.Frame ?? atom?.Navigation, logicalNavigation = NavigationPractice.IsMode(Mode),
            navigationStats = NavigationStats?.WithHistory(NavigationHistory),
            examMode = Exam != null, isExam = Exam != null, examPassed = ExamPassed, requiredAccuracy = ExamThreshold,
            examFailed = Exam != null && Finished && !ExamPassed, examAction = Exam != null && atom?.Command == true ? ExamCommand(atom.Value) : "",
            examHint = Exam?.Revealed == true, examStepErrors = Exam?.StepErrors ?? 0, examHintsUsed = Exam?.HintsUsed ?? 0,
            examHintLimit = ExamHintBudget.HintLimit, examAttemptsPerHint = ExamHintBudget.AttemptsPerHint,
            // Ribbon: command label is an atomic unit, not the sequence of characters C,t,r,l,+,...
            expectedDisplay = atom == null ? "" : Display(atom, true), before, after,
            wantedLayout = atom?.Layout ?? StartLayout, key = showGuide ? key : "", modifier = showGuide ? modifier : "",
            finger = !showGuide || key == "" ? (int?)null : ShortcutCatalog.Finger(key),
            held = held.ToArray(), consumePhysical = ConsumePhysical, written = "", weak = (string)null,
            count = Position, progressDone = Position, progressTotal = PlannedUnits, progressVisible = !IsInfinite,
            progressFraction = PlannedUnits is int total ? (double)Position / total : (double?)null,
            fragmentProgress = !IsInfinite ? (double)Position / plan.Count : 0d, cycle = cycleIndex + 1, cycles = Cycles,
            cycleLengths = IsInfinite ? Array.Empty<int>() : lengths, level = Level,
            errors = Errors, accuracy = Accuracy, accuracyLabel = TypingPrecision.Label(Position, Errors), cpm = Math.Round(cpm), wpm = Math.Round(cpm / 5),
            textCpm = textCpm is double rate ? Math.Round(rate) : (double?)null,
            textWpm = textCpm is double speed ? Math.Round(speed / 5) : (double?)null,
            hasCommands = includesCommands,
            seconds = (int)elapsed, timeLimit = TimeLimit, topMistakes = errors, running = Running, waitingForInput = WaitingForInput, finished = Finished,
            errorPause = saved || Finished ? null : errorPause?.Snapshot(),
            keyTimings = compact ? Latency.CurrentKey(Exam == null && showGuide ? atom?.Value : null) : Latency.KeyTimings,
            slowKeys = compact ? [] : Latency.SlowKeys, slowPairs = compact ? [] : Latency.SlowPairs,
            correct = LastCorrect, inputOutcome = outcome?.Wire, round = 0, rounds = 0, lesson = (string)null
        };
    }

    internal object Result(string layout) => new { state = State(layout), series = Array.Empty<object>() };

    internal TypingResult MakeResult(DateTime now) => new() {
        Date = now, Lesson = Title, Task = Mode, Activity = "TypingPractice", Count = Position, Errors = Errors,
        TypedTextCount = typedTextCount,
        Seconds = Seconds, Language = StartLayout, Completed = Completed || (IsInfinite && TimeLimit > 0 && Finished),
        IsExam = Exam != null, Qualified = ExamPassed, ExamRequiredAccuracy = ExamThreshold,
        ExamFailed = Exam != null && !ExamPassed, ExamHintsUsed = Exam?.HintsUsed ?? 0
    };

    private static string ExamCommand(string gesture) => gesture switch
    {
        "Ctrl+C" => "Скопируйте выделение", "Ctrl+V" => "Вставьте из буфера", "Ctrl+X" => "Вырежьте выделение",
        "Ctrl+Z" => "Отмените правку", "Ctrl+Y" => "Верните отменённую правку", "Ctrl+S" => "Сохраните файл",
        "Ctrl+A" => "Выделите всё", "F2" => "Переименуйте выбранный объект", "Ctrl+F" => "Откройте поиск",
        "F3" => "Перейдите к следующему совпадению", "Shift+F3" => "Перейдите к предыдущему совпадению",
        "Ctrl+T" => "Откройте новую вкладку", "Ctrl+W" => "Закройте текущую вкладку", "Ctrl+Shift+T" => "Верните закрытую вкладку",
        "Ctrl+Left" => "Перейдите на слово влево", "Ctrl+Right" => "Перейдите на слово вправо",
        "Ctrl+Backspace" => "Удалите слово слева", "Ctrl+Delete" => "Удалите слово справа",
        "Shift+Left" => "Выделите знак слева", "Shift+Right" => "Выделите знак справа",
        "Shift+Home" => "Выделите текст до начала строки", "Shift+End" => "Выделите текст до конца строки",
        "Ctrl+Shift+P" => "Откройте палитру команд", "Ctrl+Enter" => "Вставьте строку ниже",
        "Ctrl+P" => "Откройте быстрый поиск файла", "F12" => "Перейдите к определению", "Ctrl+2" => "Перейдите во вторую группу редактора",
        "Alt+Left" or "LAlt+Left" => "Вернитесь назад по истории", "Alt+Right" or "LAlt+Right" => "Перейдите вперёд по истории",
        "Alt+Home" => "Откройте домашнюю страницу", "RAlt+D" => "Перейдите в адресную строку правой рукой",
        "RAlt" => "Нажмите правый модификатор рядом с пробелом", "Shift+Tab" => "Верните фокус к предыдущему элементу",
        "Alt+Down" => "Переместите строку вниз", "Alt+Tab" => "Переключитесь на другое окно",
        "Super+Left" => "Закрепите окно слева", "Super+Right" => "Закрепите окно справа", "Super+Up" => "Разверните окно",
        "Super+E" => "Откройте Проводник", "Super+D" => "Покажите рабочий стол", "Super+I" => "Откройте параметры системы",
        "Alt+Super+1" => "Откройте список действий первого приложения на панели задач",
        "Super+PageUp" => "Перейдите на предыдущий рабочий стол", "Super+PageDown" => "Перейдите на следующий рабочий стол",
        "Super+A" => "Откройте список приложений", "Shift+Super+PageDown" => "Перенесите окно на следующий рабочий стол",
        _ => "Выполните учебное действие"
    };
}
