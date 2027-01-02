using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace TouchTypingStudio;

internal static class Program
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static void Main(string[] args)
    {
        Console.InputEncoding = Console.OutputEncoding = Encoding.UTF8;
        if (args is ["--app-update-probe"])
        {
            Console.WriteLine(typeof(Program).Assembly.GetName().Version.ToString(3));
            return;
        }
        if (args.FirstOrDefault() == "--app-update")
        {
            Environment.ExitCode = AppUpdate.Run(args[1..]).GetAwaiter().GetResult();
            return;
        }
        var service = new PracticeService(args.Contains("--verify"));
        // The small default Console writer splits each state into many pipe
        // writes. Most typing responses fit in one buffer. Flush every line so
        // the client waiting for this key never depends on the next request.
        using var pipe = Console.IsOutputRedirected
            ? new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false), 8192) { AutoFlush = true }
            : null;
        var responses = pipe ?? Console.Out;
        bool firstLine = true;
        while (Console.ReadLine() is { } line)
        {
            // A Windows .NET Framework parent can flush a UTF-8 preamble
            // when it opens redirected stdin, before our first request.
            if (firstLine && line.StartsWith('\uFEFF')) line = line[1..];
            firstLine = false;
            try
            {
                using var message = JsonDocument.Parse(line);
                object value = service.Handle(message.RootElement);
                responses.WriteLine(JsonSerializer.Serialize(new { ok = true, value, storageError = service.StorageError ?? service.TypingAccuracyStorageError }, Json));
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or JsonException or FormatException)
            {
                responses.WriteLine(JsonSerializer.Serialize(new { ok = false, error = exception.Message }, Json));
            }
        }
        service.CloseTypingKeyAccuracy();
        service.SuspendTyping();
        service.FinishLab();
        service.SavePendingShortcuts();
    }
}

internal sealed partial class PracticeService
{
    private const string DefaultLayoutBinding = "Super+Space";
    private readonly ProfileStore store;
    private StudioProfile profile;
    private bool windows = OperatingSystem.IsWindows();
    private string rightAltMode = "alt";
    private string layout = "EN", forward = DefaultLayoutBinding, backward = "Super+Shift+Space";
    private string initialTypingPracticeLayout;
    private ShortcutRun run;
    private readonly List<ShortcutAttempt> pendingShortcuts = [];
    private TypingRun typing;
    private LabRun lab;
    private LiveDraft labCheckpoint;
    private bool preservePreviousLabDraft, singleLabSession;
    private bool labLimitCheckpointAttempted;
    private int persistedLabAttempts;
    private bool labFinishAttempted;
    private string labSaveError;
    // Batch unsubmitted terminal edits. Active GTK/WPF lessons poll lab-state,
    // so even a single edit followed by idle time gets a durable checkpoint.
    private const long TerminalDraftIntervalMs = 650;
    private long? terminalDraftDue;
    private string[] dock, desktopProfile;
    private bool freshAttempts, compactTyping;
    private double? verifyExamTime;
    internal string StorageError => typingConflictNotice ?? store.Error;

    private readonly bool neutralProject, verifyInputs;

    internal PracticeService(bool verify)
    {
        verifyInputs = verify;
        freshAttempts = !verify;
        neutralProject = !verify || Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_LEGACY_PROJECT") != "1";
        string data = null;
        if (!windows)
        {
            data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (string.IsNullOrEmpty(data) || !Path.IsPathFullyQualified(data))
                data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }
        store = new ProfileStore(verify, data);
        profile = store.Read();
        typingAccuracy = new TypingAccuracyBuffer(store.Root, profile.TypingKeyAccuracies, store.Error);
        TrainingProgress.Migrate(profile, DateTime.Now);
        if (windows) UseStoredWindowsLayoutBindings();
    }

    internal object Handle(JsonElement message)
    {
        typingConflictNotice = null;
        string command = Text(message, "command");
        // A retry gets its own profile-write decision. Earlier read or save
        // errors cannot invalidate a result that was already saved.
        if (command is "typing-stop" or "typing-suspend" or "typing-discard" or "typing-forget") store.ClearError();
        FlushTypingKeyAccuracyAtBoundary(command);
        if (command == "typing-discard")
        {
            typing = null;
            mixedTyping = null;
            review = null;
            return "ok";
        }
        if (command == "typing-forget")
        {
            ForgetSavedClassic(message);
            return "ok";
        }
        if (freshAttempts && command == "typing-start" && MixedTypingRun.IsRetiredCommandMode(Text(message, "mode")))
            throw new InvalidOperationException(MixedTypingRun.CommandModeNotice);
        string alt = Text(message, "rightAltMode");
        if (alt is "alt" or "altgr" or "unknown")
        {
            rightAltMode = alt;
            if (lab != null) lab.RightAltAvailable = alt == "alt";
            mixedTyping?.SetGuide(profile.RightHandChord, alt, windows);
            review?.Run.SetGuide(profile.RightHandChord, alt, windows);
        }
        if (command == "navigation-settings") return NavigationSettings(message);
        if (command.StartsWith("selection-", StringComparison.Ordinal)) return SelectionCommand(message, command);
        if ((command is "lab-start" or "lab-next-mission" or "circle-settings") &&
            !LegacyTraining)
            throw new InvalidOperationException("Эта тренировка пока закрыта. Выберите миссию в разделе Live.");
        if (command is "typing-check-python" or "typing-save-python" or "typing-delete-python")
            return PythonSnippetCommand(message, command);
        // Validate before leaving any live attempt or taking ownership of its draft.
        string customPython = command == "typing-start" && Text(message, "mode") == PythonPractice.Mode
            ? PythonPractice.Target(Text(message, "codeText")) : null;
        if (TryReviewCommand(message, out var reviewResponse)) return reviewResponse;
        bool verifyProfile = false;
        TypingInputOutcome? inputOutcome = null;
        switch (command)
        {
            case "practice-hold":
                // The desktop input-source picker owns focus until Win is released.
                // Freeze the active clock and abandon held keys without saving a draft.
                switch (Text(message, "scope"))
                {
                    case "typing":
                        if (review != null) review.Run.Pause();
                        else if (mixedTyping != null) mixedTyping.Pause();
                        else typing?.Pause();
                        break;
                    case "shortcuts": run?.Pause(); break;
                    case "live": lab?.Pause(); selection?.Pause(SelectionNow); break;
                    default: throw new ArgumentException("Неизвестный режим тренировки.");
                }
                return true;
            case "training-plan": return TrainingPlan(message);
            case "mode-options": return ModeOptions(message);
            case "practice-history": return PracticeHistory();
            case "journey-state":
                profile = store.Read();
                if (store.Error != null) throw new InvalidOperationException(store.Error);
                return LearningJourney.State(profile, RequestedDesktop(message), layout, Text(message, "layout"));
            case "journey-select":
                string journeyEnvironment = RequestedDesktop(message);
                Save(p => LearningJourney.Select(p, Text(message, "goal"), Text(message, "layout")));
                if (store.Error != null) throw new InvalidOperationException(store.Error);
                return LearningJourney.State(profile, journeyEnvironment, layout);
            case "configure":
                if (Flag(message, "freshAttempts")) freshAttempts = true;
                if (message.TryGetProperty("compactTyping", out _)) compactTyping = Flag(message, "compactTyping");
                string observedLayout = Text(message, "layout");
                layout = observedLayout == "RU" ? "RU" : "EN";
                if (observedLayout is "RU" or "EN") initialTypingPracticeLayout ??= observedLayout;
                string platform = Text(message, "platform");
                if (platform is "windows" or "linux") windows = platform == "windows";
                if (windows)
                {
                    UseStoredWindowsLayoutBindings();
                    if (message.TryGetProperty("forward", out _)) forward = WindowsLayoutBinding(Text(message, "forward"));
                    if (message.TryGetProperty("backward", out _)) backward = WindowsLayoutBinding(Text(message, "backward"));
                }
                else
                {
                    forward = ValidBinding(Text(message, "forward"));
                    backward = ValidBinding(Text(message, "backward"));
                }
                if (!windows && message.TryGetProperty("desktopBindings", out var bindings) && bindings.ValueKind == JsonValueKind.Object)
                    desktopProfile = LabScene.NormalizeDesktopProfile(LabScene.GnomeProfileActions
                        .Where(id => bindings.TryGetProperty(id, out var entry) && entry.ValueKind == JsonValueKind.String)
                        .Select(id => KeyValuePair.Create(id, bindings.GetProperty(id).GetString())));
                if (message.TryGetProperty("dock", out var pinned) && pinned.ValueKind == JsonValueKind.Array)
                    dock = pinned.EnumerateArray().Take(9).Select(item => item.GetString() ?? "").ToArray();
                return Library(includeKeyboard: !Flag(message, "keepKeyboard"));
            case "circle-settings": return CircleSettings(message);
            case "lab-catalog":
                return LabCatalog.Catalog(freshAttempts ? [] : profile.LiveDrafts, profile.ShortcutHistory,
                    layout, neutralProject, RequestedDesktop(message), profile.LabSessions.Concat(profile.LabRecords),
                    profile.LiveMasteredSkills, Access, menuOnly: Flag(message, "menuOnly"), skillsFor: Text(message, "skillsFor"));
            case "lab-next-mission":
                string suggestApp = Text(message, "app");
                string suggestEnvironment = RequestedDesktop(message, suggestApp);
                int suggestLevel = Math.Clamp(Number(message, "level"), 0, 2);
                var routes = (neutralProject ? NeutralProject.MissionCatalog : LiveCourse.Missions)
                    .Where(m => m.App == suggestApp && (m.Level == suggestLevel || suggestApp == "terminal" && LiveCourse.TerminalEnvironment(m.Id) == suggestEnvironment) &&
                        (suggestApp != "terminal" || LiveCourse.TerminalCourseMission(m, suggestEnvironment)) &&
                        (LabScene.MissionEnvironment(m) is null || LabScene.MissionEnvironment(m) == suggestEnvironment)).ToArray();
                routes = routes.Where(m => m.Id != LiveCourse.RecordedNavigation).ToArray();
                if (suggestApp == "code") routes = routes.Where(m => !LiveRoutePolicy.EditorSupplement(m.Id)).ToArray();
                var lastUsed = profile.ShortcutHistory.Where(a => a.Correct && a.Mission != null)
                    .GroupBy(a => a.Mission).ToDictionary(g => g.Key, g => g.Max(a => a.Date));
                return new { mission = routes.OrderBy(m => lastUsed.GetValueOrDefault(m.Id)).FirstOrDefault()?.Id ?? "" };

            case "lab-start":
                string chosenEnvironment = RequestedDesktop(message, Text(message, "app"));
                string chosenApp = Text(message, "app");
                if (chosenApp == "ubuntu" && chosenEnvironment == "windows") chosenApp = "windows";
                if (chosenApp == "windows" && chosenEnvironment != "windows")
                    throw new ArgumentException("Для этого класса выберите Windows 10.");
                bool circle = Text(message, "routeKind") == "circle";
                if (circle && (chosenApp != "workday" || chosenEnvironment != "windows" || Text(message, "mission").Length > 0))
                    throw new ArgumentException("Личный круг открывается в учебном рабочем столе Windows.");
                if (circle)
                {
                    profile = store.Read();
                    if (store.Error != null) throw new InvalidOperationException(store.Error);
                }
                bool recordedLoop = Text(message, "routeKind") == LiveRoutePolicy.RecordedLoop;
                bool recordedMission = Text(message, "mission") == LiveCourse.RecordedNavigation;
                if ((recordedMission || recordedLoop) && (!recordedMission || chosenEnvironment != "ubuntu" ||
                    chosenApp != "code" || Number(message, "level") != 0))
                    throw new ArgumentException("Откройте цикл навигации в классе VS Code для Ubuntu.");
                bool exam = Text(message, "routeKind") == "exam";
                bool examMode = exam || Flag(message, "examMode");
                if (exam && (!string.IsNullOrEmpty(Text(message, "mission")) || Number(message, "level") is < 0 or > 2))
                    throw new ArgumentException("Выберите класс и уровень экзамена.");
                bool singleSession = freshAttempts || recordedLoop || examMode || circle || Flag(message, "singleSession");
                bool continuing = !singleSession && Flag(message, "continue");
                bool explicitEnvironment = message.TryGetProperty("desktopProfile", out _);
                LiveDraft MatchingDraft() => profile.LiveDrafts.LastOrDefault(item =>
                    item.App == chosenApp && item.Level == Number(message, "level") && item.Guidance == Text(message, "guidance") &&
                    LabScene.DesktopEnvironment(item.DesktopEnvironment) == (chosenApp is "workday" or "windows" or "terminal" ? chosenEnvironment : "ubuntu"));
                if (continuing && explicitEnvironment && MatchingDraft() == null)
                    throw new ArgumentException("Для выбранной среды нет сохранённого поручения.");
                FinishLab();
                if (lab?.Saved == false) return LabState(startBlocked: true);
                // Finishing may update the durable revision. Read the current
                // draft again, while preserving old clients' fresh fallback.
                var draft = continuing ? MatchingDraft() : null;
                if (draft?.Mission == LiveCourse.RecordedNavigation && chosenEnvironment != "ubuntu")
                    throw new ArgumentException("Для продолжения этого цикла выберите Ubuntu.");
                if (continuing && explicitEnvironment && draft == null)
                    throw new ArgumentException("Для выбранной среды нет сохранённого поручения.");
                bool combinedLimits = Flag(message, "combinedLimits");
                string selectedMission = Text(message, "mission");
                string routeKind = Text(message, "routeKind");
                if (!continuing && (routeKind == LiveRoutePolicy.Course && selectedMission.Length > 0 ||
                    routeKind == LiveRoutePolicy.Mission && selectedMission.Length == 0))
                    throw new ArgumentException("Выберите маршрут или конкретное поручение.");
                bool editorCourse = Flag(message, "editorCourse");
                bool course = LiveRoutePolicy.Resolve(routeKind, selectedMission, editorCourse, chosenApp, draft) == LiveRoutePolicy.Course;
                lab = new LabRun(chosenApp, Text(message, "mode"), Number(message, "level"),
                    Number(message, "seconds", combinedLimits || course || routeKind == LiveRoutePolicy.Mission ? 0 : 180), layout, profile.ShortcutHistory,
                    message.TryGetProperty("seed", out _) ? new Random(Number(message, "seed")) : Random.Shared, actionLimit: Number(message, "actionLimit", course ? LiveRoutePolicy.DefaultActions : 0), guidance: Text(message, "guidance"), dock: dock, layoutKey: windows || string.IsNullOrEmpty(forward) ? DefaultLayoutBinding : forward, missionId: selectedMission, draft: draft, softFinish: Flag(message, "softFinish"), combinedLimits: combinedLimits, windowsBindings: windows, desktopProfile: windows ? null : desktopProfile, neutralProject: neutralProject, environment: chosenEnvironment, nativeEnglishInput: Flag(message, "nativeEnglishInput"), editorCourse: editorCourse, routeKind: routeKind, adaptiveGuide: Flag(message, "adaptiveGuide"), circle: circle ? new PersonalCircle(profile) : null, explicitTransitions: Flag(message, "explicitTransitions"), examMode: examMode, learningCycle: Flag(message, "learningCycle"), knownSkills: profile.LiveMasteredSkills);
                selectedLabMission = draft?.Mission ?? selectedMission;
                persistedLabAttempts = 0;
                singleLabSession = singleSession;
                lab.PhysicalHands = Flag(message, "physicalHands");
                lab.RightAltAvailable = rightAltMode == "alt";
                labCheckpoint = draft;
                preservePreviousLabDraft = !continuing && Flag(message, "preserveDraft");
                labLimitCheckpointAttempted = draft?.Progress?.LimitDecisionPending == true;
                labFinishAttempted = false;
                labSaveError = null;
                terminalDraftDue = null;
                FinishLabAutomatically();
                return LabState();
            case "lab-native-layout":
                if (windows && lab != null && Text(message, "layout") is "EN" or "RU")
                {
                    layout = Text(message, "layout");
                    lab.ApplyNativeLayout(layout, Flag(message, "takeOver"));
                }
                return LabState();
            case "lab-key":
                if (lab == null) throw new InvalidOperationException("Сначала выберите учебный класс.");
                var beforeTerminal = TerminalDraftPosition();
                bool editorClosePending = lab.Scene.EditorClosePromptActive;
                var labAttempt = lab.Input(Text(message, "key"), Flag(message, "pressed"), Text(message, "text"), Text(message, "nativeLayout"));
                if (lab.Finished) FinishLabAutomatically();
                else if (lab.AwaitingLimitChoice) CheckLabLimit();
                else if (labAttempt != null || editorClosePending != lab.Scene.EditorClosePromptActive) SaveLabCheckpoint();
                else
                {
                    if (TerminalDraftPosition() is { } after && after != beforeTerminal)
                        terminalDraftDue ??= Environment.TickCount64 + TerminalDraftIntervalMs;
                    CheckTerminalDraft();
                }
                return LabState();
            case "lab-retry-step":
                CheckLabLimit();
                if (lab?.RetryStep() == true) SaveLabCheckpoint();
                return LabState();
            case "lab-switch-demonstration":
                CheckLabLimit();
                if (lab?.SimulateWindowSwitch() == true)
                {
                    if (lab.Finished) FinishLabAutomatically();
                    else SaveLabCheckpoint();
                }
                return LabState();
            case "lab-browser-history-focus":
                CheckLabLimit();
                if (lab?.BrowserHistoryPointer(Text(message, "action"), Text(message, "path")) == true) SaveLabCheckpoint();
                return LabState();
            case "lab-browser-tab-search":
                CheckLabLimit();
                if (lab?.BrowserTabPointer(Text(message, "action"), Text(message, "index")) == true) SaveLabCheckpoint();
                return LabState();
            case "lab-browser-surface-action":
                CheckLabLimit();
                if (lab?.ChromeSurfacePointer(Text(message, "owner"), Text(message, "action"), Number(message, "slot", -1)) == true) SaveLabCheckpoint();
                return LabState();
            case "lab-terminal-action":
                CheckLabLimit();
                if (lab?.TerminalPointer(Text(message, "action"), Text(message, "id")) == true) SaveLabCheckpoint();
                return LabState();
            case "lab-editor-surface-action":
                CheckLabLimit();
                if (lab?.EditorSurfacePointer(Text(message, "owner"), Text(message, "action"), Number(message, "slot", -1)) == true) SaveLabCheckpoint();
                return LabState();
            case "lab-picker-action":
                CheckLabLimit();
                if (lab?.PickerPointer(Text(message, "action"), Number(message, "index", -1)) == true) SaveLabCheckpoint();
                return LabState();
            case "lab-explorer-action":
                CheckLabLimit();
                if (lab?.ExplorerPointer(Text(message, "action"), Text(message, "path")) == true) SaveLabCheckpoint();
                return LabState();
            case "lab-notebook-action":
                CheckLabLimit();
                if (lab?.NotebookPointer(Text(message, "action"), Number(message, "cell", -1), Number(message, "offset", -1)) == true) SaveLabCheckpoint();
                return LabState();
            case "lab-state":
                CheckLabLimit(); lab?.TickNotebook(); lab?.TickTerminal(); FinishLabAutomatically(); CheckTerminalDraft(); return LabState();
            case "lab-hint":
                CheckLabLimit();
                if (lab is { Paused: false, Finished: false } && !lab.AwaitingLimitChoice)
                {
                    lab.Hint();
                    if (lab.LearningChanged) SaveLabCheckpoint();
                }
                return LabState();
            case "lab-advance-scene":
                if (lab?.TransitionPending == true && !lab.Finished)
                {
                    if (labSaveError != null) SaveLabCheckpoint();
                    if (labSaveError == null && lab.AdvanceScene()) SaveLabCheckpoint();
                }
                return LabState();
            case "lab-limit-choice":
                if (lab == null || !lab.ChooseLimit(Text(message, "choice"))) return LabState();
                if (lab.Finished) FinishLab();
                else
                {
                    SaveLabCheckpoint();
                    if (labSaveError != null) lab.CancelContinuation();
                }
                return LabState();
            case "lab-pause":
                lab?.Pause();
                if (lab?.Finished == true) FinishLabAutomatically();
                else if (lab?.HasDraft == true && !lab.Saved)
                {
                    if (lab.AwaitingLimitChoice)
                    {
                        lab.HoldForLimit();
                        labLimitCheckpointAttempted = true;
                    }
                    SaveLabCheckpoint();
                }
                return LabState();
            case "lab-resume":
                CheckLabLimit();
                lab?.Resume();
                if (lab != null && !lab.Finished && !lab.Paused && !lab.Saved) labFinishAttempted = false;
                return LabState();
            case "lab-leave":
                if (!SaveCircleEpisodes()) throw new InvalidOperationException(labSaveError);
                lab = null;
                terminalDraftDue = null;
                return true;
            case "lab-stop": lab?.Stop(); FinishLab(); return LabState();
            case "lab-result":
                CheckLabLimit();
                FinishLabAutomatically();
                if (lab?.LimitFlowInProgress == true || lab?.Finished == true && !lab.Saved) return null;
                return lab?.Result(profile.LabSessions, profile.LabRecords);
            case "library": return Library();
            case "inspect": return Describe(Gesture.Parse(Text(message, "keys")), Text(message, "fingers"), Flag(message, "physicalHands"));
            case "shortcut-title":
                RenameShortcut(Text(message, "id"), Text(message, "title"), Flag(message, "reset"));
                return Library();
            case "shortcut-save": return Library(SaveShortcut(message));
            case "shortcut-delete": DeleteShortcut(Text(message, "id")); return Library();
            case "shortcut-hide": HideShortcut(Text(message, "id"), Flag(message, "hide")); return Library();
            case "shortcut-presets": return ShortcutPresets();
            case "shortcut-preset-settings": return SaveShortcutPresetSettings(message);
            case "shortcut-preset-save": return SaveShortcutPreset(message);
            case "shortcut-preset-inspect": return InspectPresetShortcut(message);
            case "shortcut-preset-delete": return ClearShortcutPreset(Text(message, "id"), false);
            case "shortcut-preset-reset": return ClearShortcutPreset(Text(message, "id"), true);
            case "shortcut-import": ImportShortcuts(Text(message, "id")); return Library();
            case "typing-save-set": SaveSet(message); return Library();
            case "typing-delete-set": DeleteSet(Text(message, "id")); return Library();
            case "typing-dictionaries":
            case "typing-dictionary-install":
            case "typing-dictionary-remove": return DictionaryComponents(command, message);
            case "settings": return Settings(message);
            case "shortcut-start":
            case "shortcut-review-start":
                var initialState = command == "shortcut-start" ? StartShortcut(message) : StartShortcutReview(message);
                if (!windows && run != null)
                {
                    run.MergedCtrl = Flag(message, "mergedCtrl");
                    run.MergedShift = Flag(message, "mergedShift");
                }
                return initialState;
            case "shortcut-input-mode":
                if (run == null) throw new InvalidOperationException("Сначала начните тренировку.");
                run.SetInputMode(Text(message, "mode"), Number(message, "stepToken", run.StepToken));
                return ShortcutState();
            case "shortcut-key":
            case "shortcut-native-layout":
                if (run == null) throw new InvalidOperationException("Сначала начните тренировку.");
                string key = Text(message, "key");
                var recorded = command == "shortcut-native-layout"
                    ? run.NativeLayout(Number(message, "stepToken"), key, Text(message, "before"), Text(message, "after"))
                    : key.Length == 0 ? null : run.Input(key, Flag(message, "pressed"), Text(message, "text"), rightAltMode,
                        profile.RightHandChord, ReadFingers(run.Skill.Fingers));
                if (recorded != null)
                {
                    recorded.ReplayTracked = shortcutReplay != null || run.Review != null;
                    pendingShortcuts.Add(recorded);
                    SavePendingShortcuts();
                }
                return ShortcutState();
            case "shortcut-result":
                SavePendingShortcuts();
                return run?.Result();
            case "shortcut-state": return ShortcutState();
            case "shortcut-pause": run?.Pause(); return ShortcutState();
            case "shortcut-resume": run?.Resume(); return ShortcutState();
            case "typing-start":
                string repeatSource = Text(message, "repeatSource");
                if (repeatSource.Length > 0 && (typing?.CanRepeatText != true || typing.AttemptId != repeatSource ||
                    !typing.MatchesSource(Text(message, "mode"), Number(message, "level"), Number(message, "cycles", 1)) || Flag(message, "examMode") || Flag(message, "trueType") ||
                    Flag(message, "infinite") || Number(message, "seconds") != 0))
                    throw new InvalidOperationException("Повтор недоступен. Начните новую тренировку.");
                if (Text(message, "mode") == MixedTypingRun.SystemMode && !Flag(message, "systemCapture"))
                    throw new InvalidOperationException("Для упражнения Win/Super требуется захват системных клавиш.");
                if (!freshAttempts || typing?.Finished == true || mixedTyping?.Finished == true)
                {
                    FinishTyping();
                    if ((typing?.CanSave == true || mixedTyping?.CanSave == true) && store.Error != null)
                        throw new InvalidOperationException(store.Error);
                }
                profile = store.Read();
                if (store.Error != null) throw new InvalidOperationException(store.Error);
                TrainingProgress.Migrate(profile, DateTime.Now);
                mixedTyping = null;
                if (StartMixedTyping(message)) return TypingState(message);
                string typingMode = Text(message, "mode");
                verifyExamTime = verifyInputs && Flag(message, "verifyExamClock") && TypingExams.Find(typingMode)?.Timed == true ? 0 : null;
                typing = customPython != null ? new TypingRun(customPython, ErrorPauseSetting(message)) :
                    repeatSource.Length > 0 ? new TypingRun(typing, ErrorPauseSetting(message)) :
                    new TypingRun(typingMode.Length == 0 ? "Russian" : typingMode, Number(message, "level"), Number(message, "round", -1),
                    Number(message, "seconds"), profile,
                    verifyInputs && message.TryGetProperty("seed", out _) ? new Random(Number(message, "seed")) : Random.Shared,
                    Number(message, "cycles", 1), Flag(message, "infinite"), TypingInputLayout(message), Flag(message, "examMode"),
                    ErrorPauseSetting(message), Flag(message, "trueType"), verifyExamTime.HasValue ? () => verifyExamTime.Value : null,
                    RequestedCodeLibrary(message, "codeLibrary"));
                BeginTypingOwnership(profile.ClassicTypingDraft, false);
                return TypingState(message);
            case "typing-continue":
                // Do not stop/save an attempt that is merely being continued after
                // a pause in this process. Re-read the atomic persisted checkpoint.
                profile = store.Read();
                if (store.Error != null) throw new InvalidOperationException(store.Error);
                if (freshAttempts) RequireSavedClassic(message, profile.ClassicTypingDraft);
                else RequireRequestedTypingDraft(message, profile.ClassicTypingDraft);
                if (MixedTypingRun.NeedsSystemCapture(profile.ClassicTypingDraft) && !Flag(message, "systemCapture"))
                    throw new InvalidOperationException("Для продолжения Win/Super требуется захват системных клавиш.");
                if (ContinueMixedTyping(message)) return TypingState(message);
                mixedTyping = null;
                typing = TypingRun.Continue(profile.ClassicTypingDraft, ErrorPauseSetting(message));
                BeginTypingOwnership(profile.ClassicTypingDraft, true);
                return TypingState(message);
            case "typing-physical": return MixedInputState(message);
            case "typing-key":
                var input = ReadTypingInput(message);
                inputOutcome = RecordTypingInput(mixedTyping?.Enter(input) ?? typing?.Enter(input));
                verifyProfile = mixedTyping?.Finished ?? typing?.Finished == true;
                break;
            case "typing-recovery-resume":
                break; // Legacy clients cannot bypass the input gate.
            case "typing-code-edit":
                inputOutcome = RecordTypingInput(typing?.CodeEdit(Text(message, "key"), TypingInputLayout(message)));
                verifyProfile = typing?.Finished == true;
                break;
            case "typing-state": verifyProfile = mixedTyping?.Finished ?? typing?.Finished == true; break;
            case "typing-exam-test-clock" when verifyInputs && verifyExamTime.HasValue && mixedTyping == null && typing != null:
                if (!message.TryGetProperty("seconds", out var clock) || clock.ValueKind != JsonValueKind.Number ||
                    !clock.TryGetDouble(out double seconds) || !double.IsFinite(seconds) || seconds < verifyExamTime.Value || seconds > 7200)
                    throw new ArgumentException("Некорректное время проверки экзамена.");
                verifyExamTime = seconds;
                return "ok";
            case "typing-pause": SuspendTyping(close: false); break;
            case "typing-suspend":
                if (freshAttempts && Flag(message, "saveForLater")) SaveClassicForLater(message);
                else SuspendTyping();
                if (StorageError is { } suspendError) throw new InvalidOperationException(suspendError);
                if (!freshAttempts) break;
                var abandoned = TypingState(message);
                typing = null;
                mixedTyping = null;
                return abandoned;
            case "typing-resume":
                if (mixedTyping?.Mode == MixedTypingRun.SystemMode && !Flag(message, "systemCapture"))
                    throw new InvalidOperationException("Для продолжения Win/Super требуется захват системных клавиш.");
                if (mixedTyping != null) mixedTyping.Resume(); else typing?.Resume();
                break;
            case "typing-stop":
                FinishTyping();
                if (StorageError is { } stopError) throw new InvalidOperationException(stopError);
                break;
            case "typing-key-accuracy": return ReadTypingKeyAccuracy(Text(message, "layout"), Text(message, "layer"), Flag(message, "includeHistory"), Flag(message, "byTarget"), Flag(message, "focus"));
            case "typing-records":
                return TypingModeRecords.ForCards(profile, Number(message, "level"),
                    Flag(message, "infinite") ? 0 : Number(message, "cycles", 1),
                    Number(message, "seconds"), Number(message, "round", -1), Text(message, "layout"), Flag(message, "courseOverview"));
            case "typing-result": return mixedTyping?.Result(Text(message, "layout")) ?? typing?.Result(Text(message, "layout"));
            case "hello": return new { protocolVersion = 1, capabilities = new[] { "typing-input-outcome" } };
            case "ping": return "ok";
            default: throw new ArgumentException("Неизвестная команда.");
        }
        if (verifyProfile) FinishTyping();
        return TypingState(message, inputOutcome);
    }

    private object LabState(bool startBlocked = false)
    {
        if (lab == null) return null;
        var prompt = lab.ExamMode ? lab.ExamPrompt : lab.ShowGuide ? lab.Scene.ReplacementGuide(lab.PromptTask) : lab.PromptTask;
        var gesture = Gesture.TryParse(prompt.Keys, out var parsed) ? lab.PracticeGesture(parsed) : null;
        bool escapeGesture = Gesture.TryParse(lab.PromptTask.Keys, out var actualGesture) && actualGesture.Chords.Any(chord => chord.Trigger == "Esc");
        if (lab.PhysicalHands && prompt.Action == "layout" && gesture?.Chords is [{ Trigger: null }])
            prompt = prompt with { Hint = "Удержите обе клавиши и отпустите сочетание." };
        return new { lab.App, lab.Mode, lab.Level, desktopProfile = lab.EnvironmentProfile, task = prompt.Snapshot(gesture?.Label),
            acceptsNativeLayoutChord = actualGesture?.Chords.Any(c => c.Trigger == "Space" &&
                c.Modifiers.Any(k => KeyChord.Family(k) == "Super")) == true,
            lab.ExamMode, lab.ExamStepErrors, lab.ExamHintsUsed, lab.ExamHintKeys, lab.ExamHintText, lab.ExamHint, lab.ExamFailed,
            examHintLimit = ExamHintBudget.HintLimit, examAttemptsPerHint = ExamHintBudget.AttemptsPerHint,
            commandTheory = lab.ExamMode ? null : ConsoleTheory.For(lab.Task, lab.Scene, lab.ShowGuide),
            scene = lab.Scene.Snapshot(lab.IsExam && lab.EnvironmentProfile == "windows", lab.EditorControlsLocked, lab.ExamMode), held = lab.Held,
            editorClosePending = lab.Scene.EditorClosePromptActive,
            lab.WaitingForCommandChord,
            sceneUsesEscape = lab.CanCancelCircleFolderPicker || lab.WaitingForCommandChord || lab.Scene.EditorClosePromptActive || !lab.IsExam && lab.Scene.ChromeMenuActive
                || !lab.IsExam && !lab.Scene.RecordedNavigation && (escapeGesture
                || lab.RouteKind != "circle" && (lab.Scene.DesktopOverlay.Length > 0 || lab.Scene.Switcher || lab.Scene.Overview || lab.Scene.Screenshot
                    || lab.Scene.OnNotebook && lab.Scene.Active.Tab.Notebook.Editing
                    || lab.Scene.Active?.Focus is "scm-menu" or "scm-message" or "quick-open" or "palette" or "tab-search" or "code-quick-fix" or "project-search" or "project-results"
                        or "symbol-rename" or "file-name" or "find" or "replace" or "reverse-search")),
            lab.LastKey, status = lab.ExamMode ? lab.ExamStatus : lab.Status, feedback = !lab.ExamMode && lab.WindowsRecoveryHint() != null ? "recovery" : lab.Feedback,
            lab.Errors, lab.Solved, lab.Block, index = lab.Solved % 20 + 1,
            lab.Seconds, lab.Remaining, lab.WaitingForInput, lab.TimeLimit, lab.ActionLimit, lab.Guidance, lab.ShowGuide, lab.Finished, lab.Paused, lab.Saved, startBlocked, saveError = labSaveError, needsCapture = true,
            // A time cap may be crossed between polling and serialization.
            // Never show its decision until capture actually paused.
            limitDecisionPending = lab.Paused && lab.AwaitingLimitChoice, finishingMission = lab.FinishingMission, limitReached = lab.LimitReached,
            transitionPending = lab.TransitionPending && !lab.Finished, transitionNextTitle = "",
            lab.CanRetryStep, lab.CanSimulateWindowSwitch, lab.SimulatedWindowSwitches, terminalPractical = lab.Scene.PracticalTerminal, reportArtifact = lab.ReportArtifact, lab.EditorCourse, lab.RouteKind, lab.AdaptiveGuide, lab.LearningCycle, lab.ReviewingExample, lab.LearningCaption, lab.CoachStage, lab.CoachReason, lab.CoachPrompt,
            circleTrack = lab.CircleTrack, circleLevel = lab.CircleLevel, lab.CircleCompleted, lab.RecordedLaps,
            mission = lab.MissionId, phase = lab.PhaseTitle, objectives = lab.Objectives, scenario = lab.ScenarioTitle, scenarioStep = lab.ScenarioStep, scenarioLength = lab.ScenarioLength, scenarioCompletedGoals = lab.ScenarioCompletedGoals,
            guide = !lab.ShowGuide || gesture == null ? null : Describe(gesture, "") };
    }

    private void MergeMastery(StudioProfile current)
    {
        if (!lab.LearningChanged) return;
        current.LiveMasteredSkills = (current.LiveMasteredSkills ?? []).Except(lab.ReopenedSkills).Union(lab.NewlyMastered).ToList();
    }

    private void CheckLabLimit()
    {
        if (lab?.AwaitingLimitChoice != true) return;
        lab.HoldForLimit();
        if (labLimitCheckpointAttempted) return;
        labLimitCheckpointAttempted = true;
        SaveLabCheckpoint();
    }

    private void FinishLabAutomatically()
    {
        // Polling keeps the scene available for retry instead of repeatedly blocking on the same failed write.
        if (lab?.Finished == true && !labFinishAttempted) FinishLab();
    }

    internal void FinishLab()
    {
        if (lab == null || lab.Saved) return;
        labFinishAttempted = true;
        if (!SaveCircleEpisodes()) return;
        lab.Pause();
        lab.HoldForLimit();
        var record = lab.SessionRecord();
        if (singleLabSession && !record.Completed && !lab.ExamFailed) { lab.MarkSaved(); return; }
        DescribeLabReplay(record);
        bool hasOldDraft = profile.LiveDrafts.Any(item => item.App == lab.App && item.Level == lab.Level && item.Guidance == lab.Guidance && LabScene.DesktopEnvironment(item.DesktopEnvironment) == lab.EnvironmentProfile);
        // An elapsed-only timed session has no credits but its previous
        // checkpoint must still be retired if this attempt reached its limit.
        if (!lab.HasDraft && record.Solved + record.Errors == 0 && !lab.LimitAccepted && !(record.Completed && hasOldDraft))
        { lab.MarkSaved(); return; }
        SaveLabCheckpoint(lab.LimitFlowInProgress ? null : record);
        if (store.Error == null) lab.MarkSaved();
    }

    private (string Window, string Focus, string Line, int Cursor, int Anchor)? TerminalDraftPosition()
    {
        var window = lab?.Scene.Active;
        return window != null && (window.App == "terminal" || window.Focus == "terminal")
            ? (window.Id, window.Focus, lab.Scene.TerminalInput, window.Cursor, window.Anchor)
            : null;
    }

    private void CheckTerminalDraft()
    {
        if (terminalDraftDue is long due && Environment.TickCount64 >= due && lab is { Paused: false, Finished: false, HasDraft: true, Saved: false }
            && !lab.AwaitingLimitChoice)
            SaveLabCheckpoint();
    }

    // The profile is atomically replaced before acknowledging a successful save.
    // Keep immediate scored checkpoints and explicit pause; never write on every edit.
    private void SaveLabCheckpoint(LabSessionRecord record = null)
    {
        terminalDraftDue = null;
        if (singleLabSession && record == null)
        {
            if (!SaveCircleEpisodes()) return;
            int archiveCount = lab.LearningArchiveCount;
            if (!lab.LearningChanged && archiveCount == 0) return;
            Save(p =>
            {
                MergeMastery(p);
                if (archiveCount == 0) return;
                p.ShortcutHistory.AddRange(lab.Attempts.Take(archiveCount));
                TrimShortcutHistory(p);
            });
            labSaveError = store.Error;
            if (labSaveError == null)
            {
                if (archiveCount > 0) lab.ArchiveLearning(archiveCount);
                lab.LearningSaved();
            }
            return;
        }
        var pending = lab.Attempts.Skip(persistedLabAttempts).ToArray();
        var draft = !singleLabSession && lab.HasDraft ? lab.Draft() : null;
        if (draft != null) draft.Progress.Revision = Guid.NewGuid().ToString("N");
        var previousProfile = profile;
        bool leftPreviousDraft = false;
        Save(current =>
        {
            bool SameSlot(LiveDraft item) => item.App == lab.App && item.Level == lab.Level && item.Guidance == lab.Guidance && LabScene.DesktopEnvironment(item.DesktopEnvironment) == lab.EnvironmentProfile;
            var previousDraft = current.LiveDrafts.LastOrDefault(SameSlot);
            // Two engines can restore the same durable attempt. Only the one
            // whose snapshot still matches may add credits to that attempt.
            if (labCheckpoint != null && (previousDraft == null || (labCheckpoint.Progress != null
                ? previousDraft.Progress?.Revision != labCheckpoint.Progress.Revision || previousDraft.Progress?.Session != labCheckpoint.Progress.Session
                : previousDraft.Progress != null || previousDraft.Mission != labCheckpoint.Mission || previousDraft.Trace != labCheckpoint.Trace)))
                throw new IOException("Занятие уже изменилось в другом окне. Перезапустите тренажёр и продолжите из сохранённой версии.");
            // A fresh card launch is separate from resuming an existing attempt.
            // If that slot is already occupied, keep its saved lesson but still
            // persist new attempts and results. Do not claim a new checkpoint.
            leftPreviousDraft = preservePreviousLabDraft && labCheckpoint == null && previousDraft != null;
            if (!singleLabSession && !leftPreviousDraft)
            {
                current.LiveDrafts.RemoveAll(item => SameSlot(item));
                if (draft != null) current.LiveDrafts.Add(draft);
            }
            MergeMastery(current);
            current.ShortcutHistory.AddRange(pending);
            TrimShortcutHistory(current);
            if (record != null && (record.Solved + record.Errors > 0 || lab.LimitAccepted)) LabSessionRecords.Update(current, record);
        });
        labSaveError = store.Error;
        if (labSaveError == null)
        {
            lab.LearningSaved();
            persistedLabAttempts += pending.Length;
            labCheckpoint = leftPreviousDraft ? null : draft;
        }
        else profile = previousProfile; // a failed disk write must not expose speculative credits or drafts
    }

    private Skill[] Skills() => ShortcutCatalog.All(profile, layout, forward, backward);

    private static object DescribeKeyboardCap(AuxiliaryCap cap) => new
    {
        cap.Key, cap.Label, cap.Group, cap.Alias, cap.Column, cap.Row, cap.Width, cap.Height
    };

    private object Library(string selectedId = "", bool includeKeyboard = true)
    {
        var history = profile.ShortcutHistory.ToLookup(item => item.Skill);
        return new
        {
            layout, forward, backward, rightAltMode, selectedId,
            skills = Skills().Select(skill => new { skill, editable = !skill.BuiltIn, score = ShortcutScore.From(history[skill.Id]) }),
            shortcutPresetRules = ShortcutPresetRules,
            // Only the physical cap definitions are fixed for the life of this engine.
            keyboard = !includeKeyboard ? null : TypingKeyboard.Rows.Select(row => row.Select(cap => new
            {
                key = ShortcutCatalog.KeyName(cap), cap.Units, cap.Finger, cap.Anchor,
                en = cap.English, ru = cap.Russian, enShift = cap.EnglishShift, ruShift = cap.RussianShift
            })),
            keyboardAux = !includeKeyboard ? null : TypingKeyboard.Auxiliary.Select(DescribeKeyboardCap),
            matebookDeck = !includeKeyboard ? null : TypingKeyboard.MateBookDeck.Select(DescribeKeyboardCap),
            keyboardProfiles = !includeKeyboard ? null : TypingKeyboard.Profiles.Select(model => new
            {
                model.Id, model.Title, model.SupportsFn, model.Columns, model.Rows,
                deck = model.Deck.Select(DescribeKeyboardCap)
            }),
            liveSkills = profile.ShortcutHistory.Where(a => a.Mission != null).GroupBy(a => a.Skill).Select(group =>
            {
                var samples = group.Where(a => a.Layout == layout && a.Independent && !a.Assisted).TakeLast(10).ToArray();
                string id = group.Key[(group.Key.IndexOf('/', 4) + 1)..];
                var successes = samples.Where(a => a.FirstTry).ToArray();
                return new { group.Key, title = LabCatalog.Shortcuts.FirstOrDefault(t => t.Id == id)?.Title ?? id.Replace("command/", ""),
                    count = group.Count(), accuracy = ShortcutScore.AccuracyOf(group), milliseconds = ShortcutScore.From(group).Median,
                    independent = group.Count(a => a.Independent && !a.Assisted && a.Correct), hints = group.Count(a => a.Independent && a.Assisted),
                    confirmed = samples.Length == 10 && successes.Length >= 9 && successes.Select(a => a.Mission).Distinct().Count() >= 3
                        && successes.Select(a => a.Session).Distinct().Count() >= 2 };
            }),
            typing = TypingRun.Catalog(profile, allowContinuation: !freshAttempts),
            navigationBest = SelectionTraining.Record(EditorLesson.Find(NavigationTextProject.LessonId).Best(profile)),
            navigationSwitchBest = SelectionTraining.Record(EditorLesson.Find(NavigationTextProject.SwitchLessonId).Best(profile)),
            typingHistory = profile.Results.Where(item => item.Activity is "LinuxTyping" or "TypingPractice" or "TypingMistakeReview")
                .TakeLast(60).Reverse().Select(item => new
            {
                item.Lesson, item.Date, item.Speed, item.Accuracy, accuracyLabel = TypingPrecision.Label(item.Count, item.Errors), item.Count, item.Errors, item.Seconds,
                isExam = item.IsExam || TypingExams.Find(item.Task) != null,
                examPassed = (item.IsExam || TypingExams.Find(item.Task) != null) && item.Qualified,
                item.ExamFailed, item.ExamHintsUsed,
                sourceId = TypingReviewLedger.HistoryId(item),
                sourceMode = item.Activity == "TypingMistakeReview" ? TypingReviewLedger.SourceMode(profile, TypingReviewLedger.Find(profile, item.ReviewOf)) : item.Task
            }),
            profile.ShowKeys, profile.ShowHands, profile.LiveShowKeys, profile.LiveShowHands, profile.LightTheme,
            profile.ShowMistakeKey, profile.RightHandChord, profile.TypingVisualEffects, profile.TypingSideAnimation,
            profile.TypingSounds, profile.TypingPaint,
            profile.TypingCodeSplash,
            profile.RestrictMouseMinimize, profile.RestrictMouseMaximize, profile.RestrictMouseClose, profile.RestrictMouseHome,
            typingPracticeLayout = profile.TypingPracticeLayout is "RU" or "EN" ? profile.TypingPracticeLayout : initialTypingPracticeLayout ?? "RU",
            typingCodeLibrary = PythonCompletion.Library(profile.TypingCodeLibrary),
            typingErrorPauseSeconds = CurrentTypingErrorPauseSeconds,
            typingReviewErrorPauseSeconds = TypingReviewSession.EffectiveErrorPauseSeconds(CurrentTypingErrorPauseSeconds),
            minTypingReviewErrorPauseSeconds = TypingReviewSession.MinimumErrorPauseSeconds,
            maxTypingErrorPauseSeconds = StudioProfile.MaxTypingErrorPauseSeconds,
            keyboardProfile = TypingKeyboard.FindProfile(profile.KeyboardProfile)?.Id ?? TypingKeyboard.DefaultProfile,
            profile.MonochromeKeyboard, profile.FnMode, desktopProfile = LabScene.DesktopEnvironment(profile.LabDesktopEnvironment)
        };
    }

    private object StartShortcut(JsonElement message)
    {
        if (pendingShortcuts.Count > 0)
        {
            SavePendingShortcuts();
            if (store.Error != null) throw new InvalidOperationException(store.Error);
        }
        string presetId = Text(message, "preset");
        if (presetId.Length > 0) return StartShortcutPreset(message, presetId);
        var ids = message.GetProperty("ids").EnumerateArray().Select(value => value.GetString()).ToHashSet();
        bool study = Flag(message, "studied");
        var studied = profile.ShortcutHistory.Where(item => item.Correct && !item.IsSubstitute).Select(item => item.Skill).ToHashSet();
        Skill[] selection = Skills().Where(skill => !skill.Hidden && ids.Contains(skill.Id) && (!study || studied.Contains(skill.Id))).ToArray();
        if (Flag(message, "namesOnly") && !Skill.RecallTogether(selection))
            throw new ArgumentException("Выберите команды с различимыми названиями действий и сочетаниями клавиш.");
        if (study && selection.Length < 2)
            throw new ArgumentException("Для случайной серии сначала выполните хотя бы два разных упражнения.");
        int tier = Math.Clamp(Number(message, "level"), 0, 2);
        if (selection.Length > 0) tier = Math.Max(tier, selection.Min(skill => skill.Tier));
        run = new ShortcutRun(selection, tier, Flag(message, "auto"), study, Number(message, "limit", 10), () => profile.ShortcutHistory,
            examMode: Flag(message, "examMode"));
        shortcutReplay = new ShortcutReplayRecord { Ids = selection.Select(skill => skill.Id).Order(StringComparer.Ordinal).ToArray(),
            Level = tier, Auto = Flag(message, "auto"), Studied = study, Limit = run.Limit, ExamMode = run.ExamMode, NamesOnly = Flag(message, "namesOnly") };
        run.NamesOnly = Flag(message, "namesOnly");
        run.PhysicalHands = Flag(message, "physicalHands");
        return ShortcutState();
    }

    private object ShortcutState()
    {
        if (run == null) return null;
        return new
        {
            skill = run.VisibleSkill, run.NamesOnly, run.RecallHint, run.RecallSideFeedback, status = run.NamesOnly ? "" : run.Status, run.Feedback, run.Solved, run.Limit, run.Tier, run.LastKey, run.MistakeKey, run.Held, run.Finished,
            run.NeedsSystem, run.Activity, run.ExitKey, run.PreviewKey, scene = run.SceneRow, run.VerifiedScene, run.Step,
            run.StepToken, run.InputMode,
            reservedControls = run.NamesOnly ? run.InputKeys.Split('+').Where(k => k is "F4" or "F7" or "F8" or "F10" or "F11" or "F12").ToArray() : null,
            targetKeys = run.ShowGuide ? run.TargetKeys : "", inputKeys = run.ShowGuide ? run.InputKeys : "",
            acceptsNativeLayoutChord = run.AcceptsNativeLayoutChord, ownsSuper = run.OwnsSuper, run.CanVerifyNativeLayout,
            substituteKeys = run.ExamMode || run.NamesOnly ? "" : run.SubstituteKeys, run.Paused, run.Seconds, run.WaitingForInput,
            run.Preset, run.PresetTitle, run.HighlightMistakeKey, shortcutReview = run.Review?.Progress(run.Solved),
            run.ExamMode, examStepErrors = run.Exam?.StepErrors ?? 0, examHintsUsed = run.Exam?.HintsUsed ?? 0,
            examHintLimit = ExamHintBudget.HintLimit, examAttemptsPerHint = ExamHintBudget.AttemptsPerHint,
            examHint = run.Exam?.Revealed == true, examFailed = run.Exam?.Failed == true,
            examHintText = run.Exam?.Revealed == true && run.Skill.Action == "reboot" ? "reboot" : "",
            guide = run.VisibleGuide is { } guide ? Describe(guide, run.Skill.Fingers, run.PhysicalHands) : null,
            score = ShortcutScore.From(run.Attempts),
            lifetime = ShortcutScore.From(profile.ShortcutHistory.Where(item => item.Skill == run.Skill.Id))
        };
    }

    private string RequestedDesktop(JsonElement message, string app = null)
    {
        if (!message.TryGetProperty("desktopProfile", out var property))
            return app == "windows" ? "windows" : LabScene.DesktopEnvironment(profile.LabDesktopEnvironment);
        if (property.ValueKind == JsonValueKind.String && property.GetString() is string choice && choice is "ubuntu" or "windows")
            return choice;
        throw new ArgumentException("Выберите учебную среду Ubuntu или Windows 10.");
    }

    private static string RequestedCodeLibrary(JsonElement message, string field)
    {
        if (!message.TryGetProperty(field, out var property)) return null;
        if (property.ValueKind != JsonValueKind.String || !PythonCompletion.IsLibrary(property.GetString()))
            throw new ArgumentException("Выберите Python, NumPy или Matplotlib.");
        return property.GetString();
    }

    private object Settings(JsonElement message)
    {
        string practiceLayout = null;
        if (message.TryGetProperty("typingPracticeLayout", out var requestedPracticeLayout))
        {
            if (requestedPracticeLayout.ValueKind != JsonValueKind.String ||
                (practiceLayout = requestedPracticeLayout.GetString()) is not ("RU" or "EN"))
                throw new ArgumentException("Выберите раскладку практики: RU или EN.");
        }
        int? greenThreshold = null;
        if (message.TryGetProperty("typingGreenThreshold", out var green))
        {
            if (green.ValueKind != JsonValueKind.Number || !green.TryGetInt32(out int threshold) ||
                threshold is < TypingCatalogRules.MinimumGreen or > TypingCatalogRules.MaximumGreen)
                throw new ArgumentException("Выберите целый порог зелёного цвета от 90 до 100%.");
            greenThreshold = threshold;
        }
        int? errorPauseSeconds = null;
        string codeLibrary = RequestedCodeLibrary(message, "typingCodeLibrary");
        if (message.TryGetProperty("typingErrorPauseSeconds", out var pause))
        {
            if (pause.ValueKind != JsonValueKind.Number || !pause.TryGetInt32(out int seconds) ||
                seconds is < 0 or > StudioProfile.MaxTypingErrorPauseSeconds)
                throw new ArgumentException("Выберите допустимую длительность паузы после ошибки.");
            errorPauseSeconds = seconds;
        }
        string selectedKeyboard = null, selectedFnMode = null;
        if (message.TryGetProperty("keyboardProfile", out var requestedKeyboard))
        {
            if (requestedKeyboard.ValueKind != JsonValueKind.String ||
                TypingKeyboard.FindProfile(selectedKeyboard = requestedKeyboard.GetString()) == null)
                throw new ArgumentException("Неизвестный профиль клавиатуры.");
        }
        if (message.TryGetProperty("fnMode", out var requestedFnMode))
        {
            if (requestedFnMode.ValueKind != JsonValueKind.String ||
                (selectedFnMode = requestedFnMode.GetString()) is not ("hotkeys" or "functions"))
                throw new ArgumentException("Выберите режим Fn: hotkeys или functions.");
        }
        string savedEnvironment = message.TryGetProperty("desktopProfile", out _) ? RequestedDesktop(message) : null;
        string savedForward = windows && message.TryGetProperty("forward", out _)
            ? WindowsLayoutBinding(Text(message, "forward")) : null;
        string savedBackward = windows && message.TryGetProperty("backward", out _)
            ? WindowsLayoutBinding(Text(message, "backward")) : null;
        var previous = profile;
        Save(current =>
        {
            if (message.TryGetProperty("keys", out var keys)) current.ShowKeys = keys.GetBoolean();
            if (message.TryGetProperty("hands", out var hands)) current.ShowHands = hands.GetBoolean();
            if (message.TryGetProperty("lightTheme", out var light)) current.LightTheme = light.GetBoolean();
            if (message.TryGetProperty("liveKeys", out var liveKeys)) current.LiveShowKeys = liveKeys.GetBoolean();
            if (message.TryGetProperty("liveHands", out var liveHands)) current.LiveShowHands = liveHands.GetBoolean();
            if (message.TryGetProperty("mistakeKeys", out var mistakeKeys)) current.ShowMistakeKey = mistakeKeys.GetBoolean();
            if (message.TryGetProperty("typingVisualEffects", out var typingEffects)) current.TypingVisualEffects = typingEffects.GetBoolean();
            if (message.TryGetProperty("typingSideAnimation", out var sideAnimation)) current.TypingSideAnimation = sideAnimation.GetBoolean();
            if (message.TryGetProperty("typingSounds", out var typingSounds)) current.TypingSounds = typingSounds.GetBoolean();
            if (message.TryGetProperty("typingPaint", out var typingPaint)) current.TypingPaint = typingPaint.GetBoolean();
            if (message.TryGetProperty("typingCodeSplash", out var codeSplash)) current.TypingCodeSplash = codeSplash.GetBoolean();
            if (greenThreshold.HasValue) current.TypingGreenThreshold = greenThreshold.Value;
            if (errorPauseSeconds.HasValue) current.TypingErrorPauseSeconds = errorPauseSeconds.Value;
            if (message.TryGetProperty("monochromeKeyboard", out var mono)) current.MonochromeKeyboard = mono.GetBoolean();
            if (message.TryGetProperty("restrictMouseMinimize", out var minimize)) current.RestrictMouseMinimize = minimize.GetBoolean();
            if (message.TryGetProperty("restrictMouseMaximize", out var maximize)) current.RestrictMouseMaximize = maximize.GetBoolean();
            if (message.TryGetProperty("restrictMouseClose", out var close)) current.RestrictMouseClose = close.GetBoolean();
            if (message.TryGetProperty("restrictMouseHome", out var home)) current.RestrictMouseHome = home.GetBoolean();
            if (selectedKeyboard != null) current.KeyboardProfile = selectedKeyboard;
            if (selectedFnMode != null) current.FnMode = selectedFnMode;
            if (message.TryGetProperty("paired", out var paired)) current.RightHandChord = paired.GetBoolean();
            if (savedEnvironment != null) current.LabDesktopEnvironment = savedEnvironment;
            if (savedForward != null) current.WindowsLayoutForward = savedForward;
            if (savedBackward != null) current.WindowsLayoutBackward = savedBackward;
            if (practiceLayout != null) current.TypingPracticeLayout = practiceLayout;
            if (codeLibrary != null) current.TypingCodeLibrary = codeLibrary;
        });
        if (store.Error != null)
        {
            profile = store.ReadCommitted(previous);
            TrainingProgress.Migrate(profile, DateTime.Now);
            JourneyRecords.Progress(profile);
            return Library();
        }
        if (errorPauseSeconds == 0 && CurrentTypingErrorPauseSeconds == 0)
        {
            typing?.ClearErrorPause();
            mixedTyping?.ClearErrorPause();
            // Corrective rounds always keep their two-second minimum, even
            // when the ordinary typing cooldown is turned off mid-lesson.
        }
        if (savedForward != null) forward = WindowsLayoutBinding(profile.WindowsLayoutForward);
        if (savedBackward != null) backward = WindowsLayoutBinding(profile.WindowsLayoutBackward);
        return Library();
    }

    private void UseStoredWindowsLayoutBindings()
    {
        forward = WindowsLayoutBinding(profile.WindowsLayoutForward);
        backward = WindowsLayoutBinding(profile.WindowsLayoutBackward);
    }

    private static string WindowsLayoutBinding(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return DefaultLayoutBinding;
        if (!Gesture.TryParse(text, out var gesture) || gesture.Chords.Length != 1)
            throw new ArgumentException("Введите одно сочетание для смены раскладки, например Win+Space.");
        return gesture.Label;
    }

    private object Describe(Gesture gesture, string fingers, bool physicalHands = false)
    {
        var overrides = ReadFingers(fingers);
        string[][] choices = gesture.Chords.Select(chord => chord.Tokens.SelectMany(token =>
            KeyChord.Families.Contains(token) ? KeyChord.ModifierFamilies.Where(pair => pair.Value == token && pair.Key != "RSuper").Select(pair => pair.Key) : [token])
            .ToArray()).ToArray();
        return new
        {
            keys = gesture.Label,
            steps = gesture.Chords.Select(chord => ShortcutCatalog.Guide(chord, overrides, profile.RightHandChord, rightAltMode == "alt", physicalHands)),
            note = string.Join(" ", gesture.Chords.Select(chord => ShortcutCatalog.AltGuideNote(chord, rightAltMode))
                .Where(note => note.Length > 0).Distinct()),
            choices = choices.SelectMany(choice => choice).Distinct().Select(key => new
                { key, finger = overrides.GetValueOrDefault(key, ShortcutCatalog.Finger(key)), custom = overrides.ContainsKey(key) })
        };
    }

    private string SaveShortcut(JsonElement message)
    {
        string id = Text(message, "id");
        var existing = profile.Shortcuts.Find(item => item.Id == id && id.StartsWith("own/"));
        if (id.Length > 0 && existing == null) throw new ArgumentException("Доступно редактирование личных сочетаний.");
        var gesture = Gesture.Parse(Text(message, "keys"));
        string title = Text(message, "title");
        title = Bounded(title, 80, "Введите название действия до 80 символов.");
        if (!Skill.SafeCaption(title))
            throw new ArgumentException("Опишите действие без названий клавиш и сочетаний.");
        var group = Bounded(Text(message, "group"), 50, "Введите группу до 50 символов.");
        string fingers = Text(message, "fingers");
        var overrides = ReadFingers(fingers);
        if (overrides.Count > 36 || overrides.Keys.Any(key => !gesture.Chords.Any(chord =>
            chord.Tokens.Any(token => KeyChord.Fits(token, key)))))
            throw new ArgumentException("Оставьте подсказки для клавиш текущего сочетания.");
        var updated = new SavedShortcut { Id = existing?.Id ?? "own/" + Guid.NewGuid().ToString("N"),
            Title = title, Group = group, Gesture = gesture.Label, Fingers = fingers, Hidden = existing?.Hidden ?? false };
        Save(current =>
        {
            current.Shortcuts.RemoveAll(item => item.Id == updated.Id);
            current.Shortcuts.Add(updated);
        });
        return updated.Id;
    }

    private void DeleteShortcut(string id)
    {
        if (!id.StartsWith("own/")) throw new ArgumentException("Встроенную комбинацию можно скрыть.");
        Save(current =>
        {
            current.Shortcuts.RemoveAll(item => item.Id == id);
            foreach (var preset in current.ShortcutPresets) preset.Items.RemoveAll(item => item.Id == id);
        });
    }

    private void RenameShortcut(string id, string title, bool reset)
    {
        var skill = Skills().FirstOrDefault(item => item.Id == id && item.BuiltIn);
        if (skill == null || !reset && !skill.CanRecall)
            throw new ArgumentException("Выберите команду с сочетанием клавиш.");
        if (!reset)
        {
            title = Bounded(title, 80, "Введите название действия до 80 символов.");
            if (!Skill.SafeCaption(title))
                throw new ArgumentException("Опишите действие без названий клавиш и сочетаний.");
        }
        Save(current =>
        {
            var item = current.Shortcuts.Find(entry => entry.Id == id);
            if (item == null)
            {
                if (reset) return;
                current.Shortcuts.Add(item = new SavedShortcut { Id = id });
            }
            item.Title = reset ? null : title;
            if (reset && !item.Hidden) current.Shortcuts.Remove(item);
        });
    }

    private void HideShortcut(string id, bool hide)
    {
        if (!Skills().Any(item => item.Id == id)) throw new ArgumentException("Сочетание не найдено.");
        Save(current =>
        {
            var item = current.Shortcuts.Find(entry => entry.Id == id);
            if (item != null) item.Hidden = hide;
            else if (hide) current.Shortcuts.Add(new SavedShortcut { Id = id, Hidden = true });
        });
    }

    private void ImportShortcuts(string id)
    {
        var set = profile.PracticeSets.Find(item => item.Id == id && item.Kind == PracticeSetKind.Shortcuts);
        if (set == null) throw new ArgumentException("Набор не найден.");
        var values = (set.Content ?? "").Split('\n').Where(line => line.Trim().Length > 0).Select(line =>
        {
            string[] fields = line.Split('|', 2, StringSplitOptions.TrimEntries);
            if (fields.Length != 2 || fields[1].Length == 0) throw new ArgumentException("Проверьте строки исходного набора.");
            return new SavedShortcut
            {
                Id = "own/" + Guid.NewGuid().ToString("N"), Gesture = Gesture.Parse(fields[0]).Label,
                Title = fields[1], Group = set.Name, Fingers = ""
            };
        }).ToArray();
        Save(current =>
        {
            foreach (var item in values)
                if (!current.Shortcuts.Any(old => old.Gesture == item.Gesture && old.Title == item.Title && old.Group == item.Group))
                    current.Shortcuts.Add(item);
        });
    }

    private void SaveSet(JsonElement message)
    {
        string id = Text(message, "id");
        var existing = profile.PracticeSets.Find(item => item.Id == id && item.Kind != PracticeSetKind.Shortcuts);
        var set = new PracticeSet
        {
            Id = existing?.Id ?? Guid.NewGuid().ToString("N"), Name = Bounded(Text(message, "title"), 70, "Введите название до 70 символов."),
            Kind = Flag(message, "symbols") ? PracticeSetKind.Symbols : PracticeSetKind.Text,
            Content = CodeText.Normalize(Bounded(Text(message, "content"), 12000, "Введите текст до 12 000 символов.", false))
        };
        string error = PracticeSetInput.Validate(set);
        if (error != null) throw new ArgumentException(error);
        Save(current =>
        {
            current.PracticeSets.RemoveAll(item => item.Id == set.Id);
            current.PracticeSets.Add(set);
        });
    }

    private void DeleteSet(string id) => Save(current => current.PracticeSets.RemoveAll(item => item.Id == id && item.Kind != PracticeSetKind.Shortcuts));

    internal void SavePendingShortcuts()
    {
        if (pendingShortcuts.Count == 0) return;
        var previousProfile = profile;
        Save(current =>
        {
            foreach (var attempt in pendingShortcuts)
                JourneyRecords.RecordShortcut(current, attempt);
            current.ShortcutHistory.AddRange(pendingShortcuts);
            TrimShortcutHistory(current);
            SaveShortcutReplay(current);
            SaveShortcutPresetRecord(current);
        });
        if (store.Error == null) pendingShortcuts.Clear();
        else profile = previousProfile;
    }

    private static void TrimShortcutHistory(StudioProfile current)
    {
        if (current.ShortcutHistory.Count > 5000) current.ShortcutHistory.RemoveRange(0, current.ShortcutHistory.Count - 5000);
    }

    internal void FinishTyping()
    {
        if (mixedTyping != null) { FinishMixedTyping(); return; }
        typing?.Pause();
        if (typing?.CanSave != true) return;
        if (SaveTypingOutcome(typing.AttemptId, typing.Save)) typing.Saved();
    }

    internal void SuspendTyping(bool close = true)
    {
        if (review != null)
        {
            // Normal window shutdown reaches this path after stdin EOF. A failed
            // checkpoint has already preserved the previous complete XML on disk.
            try { PersistReview(pause: true, force: true); }
            catch (InvalidOperationException) when (close) { }
            return;
        }
        if (freshAttempts)
        {
            if (typing?.Finished == true || mixedTyping?.Finished == true) FinishTyping();
            else if (mixedTyping != null) mixedTyping.Pause();
            else typing?.Pause();
            return;
        }
        if (mixedTyping != null) { SuspendMixedTyping(); return; }
        typing?.Pause();
        if (typing == null || typing.IsSaved) return;
        if (typing.HasFiniteDraft)
        {
            SaveTypingCheckpoint(typing.Checkpoint());
        }
        else if (typing.Finished || close && typing.CycleCount == 0) FinishTyping();
    }

    private string TypingInputLayout(JsonElement message)
    {
        string active = Text(message, "layout");
        return active is "RU" or "EN" ? active : layout;
    }
    private TypingInput ReadTypingInput(JsonElement message) =>
        new(Text(message, "text"), TypingInputLayout(message), TypingInput.NormalizeKey(Text(message, "physicalKey")));

    private object TypingState(JsonElement message, TypingInputOutcome? inputOutcome = null) =>
        mixedTyping?.State(Text(message, "layout"), inputOutcome, compactTyping) ??
        typing?.State(TypingInputLayout(message), inputOutcome, compactTyping);

    private int CurrentTypingErrorPauseSeconds =>
        Math.Clamp(profile.TypingErrorPauseSeconds, 0, StudioProfile.MaxTypingErrorPauseSeconds);

    private Func<int> ErrorPauseSetting(JsonElement message) =>
        Flag(message, "pauseOnError") ? () => CurrentTypingErrorPauseSeconds : null;

    private void Save(Action<StudioProfile> change)
    {
        profile = store.Update(current =>
        {
            TrainingProgress.Migrate(current, DateTime.Now);
            JourneyRecords.Progress(current);
            change(current);
        });
    }

    private static string ValidBinding(string text) => Gesture.TryParse(text, out var gesture) ? gesture.Label : "";
    private static string Text(JsonElement json, string key) => json.TryGetProperty(key, out var value) ? value.GetString() ?? "" : "";
    private static bool Flag(JsonElement json, string key) => json.TryGetProperty(key, out var value) && value.GetBoolean();
    private static int Number(JsonElement json, string key, int fallback = 0) => json.TryGetProperty(key, out var value) ? value.GetInt32() : fallback;
    private static string Bounded(string value, int limit, string error, bool trim = true)
    {
        if (trim) value = value.Trim();
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit) throw new ArgumentException(error);
        return value;
    }

    private static Dictionary<string, int> ReadFingers(string value)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string pair in (value ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int split = pair.LastIndexOf('=');
            if (split <= 0 || !int.TryParse(pair[(split + 1)..], out int finger) || finger is < 0 or > 9)
                throw new ArgumentException("Проверьте назначение пальцев.");
            result[pair[..split]] = finger;
        }
        return result;
    }
}
