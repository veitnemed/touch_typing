using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class LabRun
{
    internal LabRun(string app, string mode, int level, int seconds, string layout, IEnumerable<ShortcutAttempt> history,
        Random random = null, Func<double> clock = null, int actionLimit = 0, string guidance = "guided", string[] dock = null, string layoutKey = "Super+Space", string missionId = null, LiveDraft draft = null, bool softFinish = false, bool combinedLimits = false, bool windowsBindings = false, string[] desktopProfile = null, bool neutralProject = false, string environment = "ubuntu", bool nativeEnglishInput = false, bool editorCourse = false, string routeKind = "", bool adaptiveGuide = false, PersonalCircle circle = null, bool explicitTransitions = false, bool examMode = false, bool learningCycle = false, IEnumerable<string> knownSkills = null)
    {
        if (!LabCatalog.Apps.Contains(app)) throw new ArgumentException("Выберите Ubuntu, Chrome, VS Code или Терминал.");
        if (mode is not ("drill" or "sandbox")) throw new ArgumentException("Выберите тренировку или учебный рабочий стол.");
        var progress = draft?.Progress;
        this.explicitTransitions = explicitTransitions;
        restoreTransitionPending = explicitTransitions && progress?.TransitionPending == true;
        this.neutralProject = draft == null ? neutralProject : draft.ProjectFixture == NeutralProject.FixtureId;
        this.nativeEnglishInput = draft?.NativeEnglishInput ?? nativeEnglishInput;
        restoreLegacyTerminalCourse = draft?.App == "terminal" && draft.RouteKind == LiveRoutePolicy.Course && draft.MissionRevision != LiveCourse.TerminalCourseRevision;
        restoreLegacyCheckout = draft?.Mission == "code-repair-checkout" && draft.MissionRevision != LabScene.CheckoutRevision;
        restoreOriginalGuide = this.neutralProject && draft?.Mission == "code-guide" &&
            draft.MissionRevision != LabScene.GuideNoteRevision;
        restoreLegacyEditorReorder = draft?.Mission is "code-refactor" or "code-repair" or "code-inspection" &&
            draft.MissionRevision != LabScene.SafeReorderRevision;
        RouteKind = LiveRoutePolicy.Resolve(routeKind, missionId, editorCourse, app, draft);
        ExamMode = IsExam || examMode;
        AdaptiveGuide = !ExamMode && (RouteKind is LiveRoutePolicy.Course or LiveRoutePolicy.Mission) && (draft?.AdaptiveGuide ?? adaptiveGuide);
        this.circle = RouteKind == "circle" ? circle ?? throw new ArgumentException("Выберите темы круга.") : null;
        this.softFinish = !IsRecordedLoop && !ExamMode && this.circle == null && softFinish;
        this.windowsBindings = windowsBindings;
        EnvironmentProfile = app == "windows" ? "windows" : (IsExam || app is "workday" or "terminal") ? LabScene.DesktopEnvironment(draft?.DesktopEnvironment ?? environment) : "ubuntu";
        App = app; Mode = IsRecordedLoop ? LiveRoutePolicy.RecordedLoop : IsExam ? "exam" : progress?.Mode is "drill" or "sandbox" ? progress.Mode : mode; Level = Math.Clamp(level, 0, 2);
        ActionLimit = IsRecordedLoop || ExamMode || circle != null ? 0 : Math.Max(0, progress?.ActionLimit ?? actionLimit);
        // Old callers preserve action-over-timer precedence. Any saved pair
        // has already been normalized by the client that started the attempt.
        TimeLimit = IsRecordedLoop || ExamMode || circle != null ? 0 : Math.Max(0, progress?.TimeLimit ?? (ActionLimit > 0 && !combinedLimits ? 0 : seconds));
        if (!string.IsNullOrEmpty(progress?.Session)) Session = progress.Session;
        // Forced guidance on isolated debug exercises must not mutate a
        // rotating course merely because it was resumed during that scene.
        Guidance = ExamMode ? "independent" : (IsCourse ? null : draft?.Mission ?? missionId) switch
        {
            "workday-debug-guided" => "guided",
            "workday-debug-independent" or LiveCourse.BashDiskRepeatId or LiveCourse.PowerShellDiskRepeatId => "independent",
            _ => guidance == "independent" ? guidance : "guided"
        };
        LearningCycle = !ExamMode && Guidance == "guided" && (IsCourse || IsRecordedLoop || RouteKind == LiveRoutePolicy.Mission || this.circle != null) &&
            (draft?.LearningCycle ?? learningCycle);
        if (LearningCycle)
        {
            var known = draft != null ? draft.LearningBaseline ?? [] :
                knownSkills ?? Enumerable.Empty<string>();
            masteredSkills.UnionWith(known);
        }
        this.random = random ?? Random.Shared; this.clock = clock ?? (() => Environment.TickCount64);
        past = history.Where(attempt => attempt.Skill?.StartsWith("lab/" + app + "/", StringComparison.Ordinal) == true).ToArray();
        requestedMission = draft?.Mission ?? missionId;
        if (IsCourse && draft != null)
            used.UnionWith(past.Where(a => a.Session == Session && a.Correct && a.Mission != null).Select(a => a.Mission));
        // Preserve what older clients meant by an explicit unbounded curated
        // task. New clients explicitly distinguish a course from a mission.
        finishSingleRoute = !string.IsNullOrEmpty(requestedMission) && TimeLimit == 0 && ActionLimit == 0;
        dockProfile = draft?.Dock ?? dock; layoutBinding = draft?.LayoutKey ?? layoutKey;
        this.desktopProfile = draft?.DesktopProfile ?? desktopProfile ?? [];
        variant = draft?.Variant ?? -1; restoring = replayLegacyNavigation = draft != null;
        var savedEvents = draft == null ? Array.Empty<LiveEvent>() : JsonSerializer.Deserialize<LiveEvent[]>(draft.Trace) ?? [];
        // New traces begin with format markers. Old ones acquire the line
        // marker only after the historic keystrokes have been replayed.
        var initialFormat = savedEvents.TakeWhile(e => e.Key is
            OrdinaryChromeSearchEvent or ChromeTabSearchEvent or ChromeHistoryEvent or TerminalHistoryEvent or TerminalCompletionEvent or ExactUrlEvent or ExactQuickOpenEvent or StepEvidenceEvent or StrictReportEvent or ClusterNavigationEvent or LineEditingEvent or PythonEditingEvent or NotebookWordEraseEvent or NotebookActionsEvent or StrictTriggersEvent or CsvExplorerScopeEvent or DesktopFileSearchEvent or WindowsRecoveryScopeEvent or GnomeWindowScopeEvent or ExplorerTargetGuardEvent);
        replayLegacyNotebookWordErase = draft != null && !initialFormat.Any(e => e.Key == NotebookWordEraseEvent);
        replayLegacyTriggers = replayLegacyCsvExplorer = replayLegacyWindowsRecovery = replayLegacyExplorerTargetGuard = draft != null;
        replayLegacyGnomeWindowGoals = draft != null;
        replayLegacyLineEditing = draft != null && !initialFormat.Any(e => e.Key == LineEditingEvent);
        replayLegacyPythonEditing = draft != null && !initialFormat.Any(e => e.Key == PythonEditingEvent);
        Scene = new LabScene(SceneApp, draft?.Layout ?? layout, this.neutralProject) { LayoutKey = layoutKey, LayoutIsVirtual = draft?.VirtualLayout ?? false };
        bool legacyNotebookActions = draft != null && !initialFormat.Any(e => e.Key == NotebookActionsEvent);
        if (dock != null) Scene.Dock = dock;
        if (IsExam)
        {
            examQuestions = LiveExam.Create(App, EnvironmentProfile, Level, this.random);
            NextExamQuestion();
            return;
        }
        Next();
        // Next creates the mission's prepared scene. Only historical input,
        // not the route definitions used by its compiler, has legacy semantics.
        Scene.ReplayLegacyNotebookActions = legacyNotebookActions;
        Scene.ReplayLegacyQuickOpen = draft != null && !initialFormat.Any(e => e.Key == ExactQuickOpenEvent);
        Scene.ReplayLegacyTerminalSearch = draft != null && !initialFormat.Any(e => e.Key == TerminalHistoryEvent);
        Scene.ReplayLegacyTerminalCompletion = draft != null && !initialFormat.Any(e => e.Key == TerminalCompletionEvent);
        Scene.LegacyOrdinarySearch = draft != null && !initialFormat.Any(e => e.Key == OrdinaryChromeSearchEvent);
        Scene.ReplayLegacyChromeHistory = draft != null && !initialFormat.Any(e => e.Key == ChromeHistoryEvent);
        Scene.ReplayLegacyDesktopFileSearch = draft != null && !initialFormat.Any(e => e.Key == DesktopFileSearchEvent);
        if (draft != null)
        {
            Resume();
            replayLegacyUrl = replayLegacyReport = replayLegacyStepEvidence = true;
            foreach (var e in savedEvents)
            {
                if (e.Key.StartsWith("@held/")) { held.Add(e.Key[6..]); superUsed = e.Down; }
                else if (e.Key == "@release") { Pause(); Resume(); }
                else if (e.Key == RetryStepEvent) { RetryStep(); Resume(); }
                else if (e.Key == KeypadSubmitEvent) Input("NumEnter", true, e.Text, replayKeypadSubmit: true);
                else if (e.Key == "@hint") Hint();
                else if (e.Key == NotebookPointerEvent)
                {
                    var parts = e.Text.Split(':');
                    if (parts.Length is 2 or 3 && int.TryParse(parts[1], out int index))
                        NotebookPointer(parts[0], index, parts.Length == 3 && int.TryParse(parts[2], out int offset) ? offset : -1);
                }
                else if (e.Key == NotebookKernelStepEvent) TickNotebook();
                else if (e.Key == TerminalLogArrivalEvent) AppendTerminalLog();
                else if (e.Key == SimulatedWindowSwitchEvent) SimulateWindowSwitch();
                else if (e.Key == EditorShortcutCloseEvent) { replayEditorShortcutClose = true; trace.Add(e); }
                else if (e.Key is ChromeSurfaceEvent or EditorSurfaceEvent)
                {
                    string[] args = e.Text.Split(':');
                    if (args.Length == 3 && int.TryParse(args[2], System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out var slot))
                    {
                        if (e.Key == EditorSurfaceEvent) EditorSurfacePointer(args[0], args[1], slot);
                        else ChromeSurfacePointer(args[0], args[1], slot);
                    }
                }
                else if (e.Key is "@terminal-pointer" or "@picker-pointer")
                {
                    int cut = e.Text.IndexOf(':');
                    if (cut > 0 && e.Key == "@terminal-pointer") TerminalPointer(e.Text[..cut], e.Text[(cut + 1)..]);
                    else if (cut > 0 && int.TryParse(e.Text[(cut + 1)..], out int item)) PickerPointer(e.Text[..cut], item);
                }
                else if (e.Key == ExplorerPointerEvent)
                {
                    int cut = e.Text.IndexOf(':');
                    if (cut > 0) ExplorerPointer(e.Text[..cut], e.Text[(cut + 1)..]);
                }
                else if (e.Key == NativeLayoutEvent) ApplyNativeLayout(e.Text, true);
                else if (e.Key == ExactUrlEvent) { replayLegacyUrl = false; trace.Add(e); }
                else if (e.Key == StepEvidenceEvent) { replayLegacyStepEvidence = false; trace.Add(e); }
                else if (e.Key == ExactQuickOpenEvent) { Scene.ReplayLegacyQuickOpen = false; trace.Add(e); }
                else if (e.Key == TerminalHistoryEvent) EndLegacyTerminalSearch(e);
                else if (e.Key == TerminalCompletionEvent) { Scene.ReplayLegacyTerminalCompletion = false; trace.Add(e); }
                else if (e.Key == OrdinaryChromeSearchEvent) { Scene.LegacyOrdinarySearch=false; trace.Add(e); }
                else if (e.Key == ChromeHistoryEvent) EndLegacyChromeHistory(e);
                else if (e.Key == ChromeTabSearchEvent) { Scene.ReplayLegacyTabSearch = false; trace.Add(e); }
                else if (e.Key == ChromeTabPointerEvent)
                {
                    int cut = e.Text.IndexOf(':');
                    if (cut > 0) BrowserTabPointer(e.Text[..cut], e.Text[(cut + 1)..]);
                }
                else if (e.Key == ChromeHistoryPointerEvent)
                {
                    int cut = e.Text.IndexOf(':');
                    if (cut > 0) BrowserHistoryPointer(e.Text[..cut], e.Text[(cut + 1)..]);
                }
                else if (e.Key == StrictReportEvent) { replayLegacyReport = false; trace.Add(e); }
                else if (e.Key == ClusterNavigationEvent) EndLegacyNavigation(e);
                else if (e.Key == LineEditingEvent) EndLegacyLineEditing(e);
                else if (e.Key == PythonEditingEvent) EndLegacyPythonEditing(e);
                else if (e.Key == NotebookActionsEvent) { Scene.ReplayLegacyNotebookActions = false; trace.Add(e); }
                else if (e.Key == NotebookWordEraseEvent) { replayLegacyNotebookWordErase = false; trace.Add(e); }
                else if (e.Key == StrictTriggersEvent) { replayLegacyTriggers = false; trace.Add(e); }
                else if (e.Key == DesktopFileSearchEvent) { Scene.ReplayLegacyDesktopFileSearch = false; trace.Add(e); }
                else if (e.Key == ExplorerTargetGuardEvent) { replayLegacyExplorerTargetGuard = false; trace.Add(e); }
                else if (e.Key == CsvExplorerScopeEvent) { replayLegacyCsvExplorer = false; trace.Add(e); }
                else if (e.Key == WindowsRecoveryScopeEvent) { replayLegacyWindowsRecovery = false; trace.Add(e); }
                else if (e.Key == GnomeWindowScopeEvent) { replayLegacyGnomeWindowGoals = false; trace.Add(e); }
                else
                {
                    Input(e.Key, e.Down, e.Text, e.NativeEnglish ? "EN" : "");
                    replayEditorShortcutClose = false;
                }
            }
            if (replayLegacyUrl) trace.Add(new(ExactUrlEvent));
            if (replayLegacyStepEvidence) { replayLegacyStepEvidence = false; trace.Add(new(StepEvidenceEvent)); }
            if (Scene.ReplayLegacyTerminalSearch) EndLegacyTerminalSearch(new(TerminalHistoryEvent));
            if (Scene.ReplayLegacyTerminalCompletion) { Scene.ReplayLegacyTerminalCompletion = false; trace.Add(new(TerminalCompletionEvent)); }
            if (Scene.LegacyOrdinarySearch) { Scene.LegacyOrdinarySearch=false; trace.Add(new(OrdinaryChromeSearchEvent)); }
            if (Scene.ReplayLegacyChromeHistory) EndLegacyChromeHistory(new(ChromeHistoryEvent));
            if (Scene.ReplayLegacyTabSearch) { Scene.ReplayLegacyTabSearch = false; trace.Add(new(ChromeTabSearchEvent)); }
            if (Scene.ReplayLegacyQuickOpen)
            { Scene.ReplayLegacyQuickOpen = false; trace.Add(new(ExactQuickOpenEvent)); }
            if (replayLegacyReport) trace.Add(new(StrictReportEvent));
            if (replayLegacyNavigation) EndLegacyNavigation(new(ClusterNavigationEvent));
            if (replayLegacyLineEditing) EndLegacyLineEditing(new(LineEditingEvent));
            if (replayLegacyPythonEditing) EndLegacyPythonEditing(new(PythonEditingEvent));
            if (replayLegacyTriggers) { replayLegacyTriggers = false; trace.Add(new(StrictTriggersEvent)); }
            if (Scene.ReplayLegacyDesktopFileSearch) { Scene.ReplayLegacyDesktopFileSearch = false; trace.Add(new(DesktopFileSearchEvent)); }
            // Do not earn different credits for already-recorded keys. A resumed CSV
            // lesson starts using object-scoped evidence only for subsequent input.
            if (replayLegacyCsvExplorer && Scene.CsvNotebook) trace.Add(new(CsvExplorerScopeEvent));
            replayLegacyCsvExplorer = false;
            if (replayLegacyWindowsRecovery && LiveCourse.HasWindowsRecoveryScope(MissionId))
                trace.Add(new(WindowsRecoveryScopeEvent));
            replayLegacyWindowsRecovery = false;
            if (replayLegacyGnomeWindowGoals && LiveCourse.HasGnomeWindowGoals(MissionId))
                trace.Add(new(GnomeWindowScopeEvent));
            replayLegacyGnomeWindowGoals = false;
            if (replayLegacyExplorerTargetGuard && App == "code") trace.Add(new(ExplorerTargetGuardEvent));
            replayLegacyExplorerTargetGuard = false;
            // Earlier notebook drafts recorded rejected Ctrl+Delete/Backspace
            // as key events. Do not turn them into edits while replaying.
            if (replayLegacyNotebookWordErase && Scene.NotebookCourse) trace.Add(new(NotebookWordEraseEvent));
            replayLegacyNotebookWordErase = false;
            if (Scene.ReplayLegacyNotebookActions)
            { Scene.ReplayLegacyNotebookActions = false; trace.Add(new(NotebookActionsEvent)); }
            replayLegacyUrl = replayLegacyReport = false;
            Pause();
            // Trace describes the current mission, not the whole attempt. Its
            // replay reconstructs the scene without generating any new credit.
            Solved = Math.Max(0, progress?.Solved ?? 0);
            SimulatedWindowSwitches = Math.Max(0, progress?.SimulatedWindowSwitches ?? SimulatedWindowSwitches);
            Errors = Math.Max(0, progress?.Errors ?? 0);
            taskInBlock = Solved % 20;
            Block = 1 + Solved / 20;
            activeMilliseconds = progress != null && double.IsFinite(progress.ActiveMilliseconds)
                ? Math.Clamp(progress.ActiveMilliseconds, 0, (double)int.MaxValue * 1000) : 0;
            // Older profiles have no explicit start flag. Replay already
            // recognizes physical input, even a keystroke with zero elapsed
            // milliseconds; older timed checkpoints also carry the budget.
            clockStarted |= progress?.ClockStarted == true || activeMilliseconds > 0 || Solved + Errors > 0;
            points.Clear();
            if (progress?.Series != null)
                points.AddRange(JsonSerializer.Deserialize<LabPoint[]>(progress.Series) ?? []);
            Attempts.Clear(); LastKey = ""; Feedback = "ready";
            FinishingMission = progress?.FinishingMission == true;
            latchedLimit = progress?.LimitReached is "timer" or "actions" ? progress.LimitReached : null;
            if (!LearningCycle && AdaptiveGuide && draft.CoachStage is LiveCoach.Practice or LiveCoach.Recall or LiveCoach.Transfer)
                coach = new(draft.CoachStage, draft.CoachReason ?? "");
            restoring = false;
        }
    }
}
