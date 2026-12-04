using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed record LiveEvent(string Key, bool Down = false, string Text = "", bool NativeEnglish = false);

internal sealed record LabPoint(int Second, bool Correct, string Key, string Task, int Milliseconds);

internal sealed partial class LabRun
{
    private readonly Func<double> clock;
    private const string TerminalLogArrivalEvent = "@terminal-log-arrival";
    private double? nextLogArrival;
    private readonly Random random;
    private readonly HashSet<string> held = [];
    private readonly HashSet<string> layoutBlockedKeys = [];
    private readonly List<LabPoint> points = [];
    private readonly List<LiveEvent> trace = [];
    private bool restoring, replayLegacyUrl, replayLegacyReport, replayLegacyNavigation;
    private const string NativeLayoutEvent = "@native-layout";
    private const string SimulatedWindowSwitchEvent = "@simulated-window-switch", TerminalHistoryEvent = "@terminal-reverse-search";
    private const string TerminalCompletionEvent = "@terminal-completion-v1";
    private const string ExactUrlEvent = "@exact-url", ExactQuickOpenEvent = "@exact-quick-open";
    private const string StepEvidenceEvent = "@step-evidence-v2";
    private bool replayLegacyStepEvidence;
    private const string OrdinaryChromeSearchEvent = "@ordinary-chrome-search";
    private const string ChromeHistoryEvent = "@chrome-history-filter", ChromeHistoryPointerEvent = "@chrome-history-pointer";
    private const string ChromeTabSearchEvent = "@chrome-tab-search", ChromeTabPointerEvent = "@chrome-tab-pointer";
    private const string StrictReportEvent = "@strict-report";
    private const string ClusterNavigationEvent = "@cluster-navigation";
    private const string ChromeSurfaceEvent = "@chrome-surface-pointer";
    private const string LineEditingEvent = "@line-editing";
    private const string PythonEditingEvent = "@python-editing";
    private const string NotebookWordEraseEvent = "@notebook-word-erase";
    private const string NotebookActionsEvent = "@notebook-actions-v2";
    private const string NotebookPointerEvent = "@notebook-pointer", NotebookKernelStepEvent = "@notebook-kernel-step",
        ExplorerPointerEvent = "@explorer-pointer";
    private bool replayLegacyNotebookWordErase, replayLegacyCsvExplorer;
    private bool replayLegacyExplorerTargetGuard;
    private readonly bool restoreLegacyCheckout, restoreLegacyTerminalCourse;
    private const string ExplorerTargetGuardEvent = "@explorer-target-guard-v1";
    private const string CsvExplorerScopeEvent = "@csv-explorer-scope";
    private const string StrictTriggersEvent = "@strict-triggers";
    private const string DesktopFileSearchEvent = "@desktop-file-search";
    private const string WindowsRecoveryScopeEvent = "@windows-recovery-scope";
    private const string GnomeWindowScopeEvent = "@gnome-window-scope";
    private bool replayLegacyWindowsRecovery, replayLegacyGnomeWindowGoals;
    private bool replayLegacyTriggers;
    private bool replayLegacyLineEditing, replayLegacyPythonEditing;
    private readonly bool neutralProject, nativeEnglishInput, restoreOriginalGuide, restoreLegacyEditorReorder;
    private int variant;
    private string initialLayout, attemptLayout;
    private bool initialVirtual;
    internal bool HasDraft => !ExamMode && !IsRecordedLoop && !CompletedRoute && !limitAccepted && (!ReachedLimit || softFinish || FinishingMission) &&
        (Solved > 0 || Errors > 0 || ActiveMilliseconds > 0 ||
        trace.Any(item => item.Key is not (OrdinaryChromeSearchEvent or ChromeTabSearchEvent or ChromeHistoryEvent or TerminalHistoryEvent or TerminalCompletionEvent or ExactUrlEvent or ExactQuickOpenEvent or StepEvidenceEvent or StrictReportEvent or ClusterNavigationEvent or NativeLayoutEvent or LineEditingEvent or PythonEditingEvent or NotebookWordEraseEvent or NotebookActionsEvent or StrictTriggersEvent or CsvExplorerScopeEvent or DesktopFileSearchEvent or WindowsRecoveryScopeEvent or GnomeWindowScopeEvent or ExplorerTargetGuardEvent)));
    private readonly HashSet<string> used = [];
    private readonly ShortcutAttempt[] past;
    private double activeMilliseconds, sinceTask, inputAtActiveMilliseconds;
    private string latchedLimit;
    private double? activeSince;
    private bool clockStarted;
    internal bool WaitingForInput => !clockStarted && !Finished;
    private bool stopped, superUsed, finishSingleRoute, limitAccepted, explicitFinish;
    private readonly bool softFinish, explicitTransitions, restoreTransitionPending;
    internal bool TransitionPending { get; private set; }
    internal bool FinishingMission { get; private set; }
    private int taskInBlock;
    internal readonly string Session = Guid.NewGuid().ToString("N");
    internal readonly string App, Mode;
    internal readonly int Level, TimeLimit, ActionLimit;
    internal readonly string Guidance;
    internal bool HintVisible { get; private set; }
    private bool hadError;
    private LiveCoaching coach = LiveCoaching.None;
    private string attemptCoachContext;
    internal bool AdaptiveGuide { get; }
    internal string CoachStage => coach.Stage;
    internal string CoachReason => LearningCycle && coach.Blind && HintVisible
        ? "Сейчас подсказка открыта. Повторите действие, затем попробуйте самостоятельно." : coach.Reason;
    internal string CoachPrompt => coach.Blind && !ShowGuide ? Task.Title : "";
    internal bool ShowGuide => !ExamMode && (HintVisible || Guidance == "guided" && !coach.Blind);
    internal void Hint()
    {
        if (ExamMode || TransitionPending) return;
        if (!HintVisible && (!ShowGuide || restoring)) trace.Add(new("@hint"));
        HintVisible = true;
        ReopenAssistedSkill();
    }
    private double ActiveMilliseconds => activeMilliseconds + (activeSince is double since ? Math.Max(0, clock() - since) : 0);
    private int Elapsed => (int)Math.Min(ActiveMilliseconds / 1000, int.MaxValue);
    internal LabScene Scene { get; private set; }
    private LabReportArtifact verifiedReport;
    internal LabReportArtifact ReportArtifact => verifiedReport != null && verifiedReport == Scene.ReadReportArtifact() ? verifiedReport : null;
    private LiveMission mission;
    private List<LiveGoal> pending;
    private List<(LiveGoal Goal, string Before)> watching;
    private string requestedMission, switchEvidenceId, switchReleaseKey;
    private readonly bool windowsBindings;
    private readonly string[] dockProfile, desktopProfile;
    private readonly string layoutBinding;
    private readonly PersonalCircle circle;
    internal int CircleCompleted { get; private set; }
    internal (int Windows, int Chrome, int Code) PendingCircleWins;
    internal int FinishedCircleAttempts;
    private readonly Dictionary<string, int> circleMistakes = [];
    internal string CircleTrack => circle == null ? null : mission?.App;
    internal int CircleLevel => circle == null ? -1 : mission?.Level ?? -1;
    internal string RouteKind { get; }
    internal bool IsRecordedLoop => RouteKind == LiveRoutePolicy.RecordedLoop;
    internal int RecordedLaps { get; private set; }
    internal bool IsCourse => RouteKind == LiveRoutePolicy.Course;
    internal bool EditorCourse => IsCourse && App == "code";
    internal string MissionId => IsExam ? $"exam-{App}-{Level}" : mission?.Id;
    internal string PhaseTitle => IsExam ? Task.Title : mission == null || pending.Count == 0 ? "" : mission.Phases[pending[0].Phase].Title;
    private int missionLength;
    internal string[] Objectives => IsExam ? [Task.Title] : mission == null || pending.Count == 0 ? [] : mission.Phases.Skip(pending[0].Phase).Select(phase => phase.Title).ToArray();
    internal readonly List<ShortcutAttempt> Attempts = [];
    internal LabTask Task { get; private set; }
    internal bool Paused { get; private set; } = true;
    internal bool Saved { get; private set; }
    private string status = "Нажмите «Продолжить» после передачи клавиш в учебное окно.";
    internal string Status { get => WindowsRecoveryHint() ?? status; private set => status = value; }
    internal string Feedback { get; private set; } = "ready";
    internal string LastKey { get; private set; } = "";
    internal int Solved { get; private set; }
    internal int SimulatedWindowSwitches { get; private set; }
    internal bool CanSimulateWindowSwitch => resumeGoals == null && !ExamMode && App == "ubuntu" && mission != null && !Finished && !AwaitingLimitChoice &&
        pending?.Count > 0 && Task == pending[0].Task &&
        Task.Action is ("switch-next" or "switch-prev" or "switch-group-next" or "switch-group-prev") &&
        !Scene.Switcher && !Scene.Overview && !Scene.Screenshot && LabCatalog.Available(Task, Scene);
    internal int Errors { get; private set; }
    internal int Block { get; private set; } = 1;
    internal string EnvironmentProfile { get; }
    private string SceneApp => App == "workday" ? (EnvironmentProfile == "windows" ? "windows" : "ubuntu") : App;
    internal string ScenarioTitle => IsExam ? ExamContext : mission?.Title ?? "";
    private int RealGoalsRemaining => resumeGoals?.Count ?? pending.Count;
    internal int ScenarioStep => IsExam ? Math.Min(ExamSubmitted + 1, LiveExam.Total) : Math.Min(missionLength, missionLength - RealGoalsRemaining + 1);
    internal int ScenarioLength => IsExam ? LiveExam.Total : missionLength;
    internal int ScenarioCompletedGoals => IsExam ? ExamSubmitted : Math.Max(0, missionLength - (resumeGoals?.Count ?? pending?.Count ?? 0));
    internal int Seconds => TimeLimit > 0 && !FinishingMission ? Math.Min(Elapsed, TimeLimit) : Elapsed;
    internal string LimitReached => latchedLimit ?? (TimeLimit > 0 && Elapsed >= TimeLimit ? "timer" :
        ActionLimit > 0 && Solved >= ActionLimit ? "actions" : null);
    private bool ReachedLimit => LimitReached != null;
    private static bool IsEssentials(string missionId) => missionId?.StartsWith("terminal-essentials-", StringComparison.Ordinal) == true;
    private static bool JoinsTimedRotation(string missionId) => missionId?.StartsWith("chrome-", StringComparison.Ordinal) == true ||
        missionId is "workday-download-handoff" or "workday-project-file-inbox" or "workday-repair-source-link" ||
        missionId?.StartsWith("code-notebook-", StringComparison.Ordinal) == true ||
        missionId?.StartsWith("code-project-file-", StringComparison.Ordinal) == true;
    private bool CompletedRoute => resumeGoals == null && !IsRecordedLoop && circle == null && !restoring && mission != null && pending.Count == 0 &&
        (FinishingMission || softFinish && ReachedLimit || RouteKind == LiveRoutePolicy.Mission ||
            restoreLegacyTerminalCourse && LiveCourse.PracticalTerminalMission(mission.Id) ||
            !IsCourse && (finishSingleRoute || mission.Curated && (EnvironmentProfile != "windows" && !IsEssentials(mission.Id) && !JoinsTimedRotation(mission.Id) || TimeLimit == 0 && ActionLimit == 0))
                && mission.FinishAfterRoute);
    private bool PendingLimitChoice => softFinish && !restoring && ReachedLimit &&
        !limitAccepted && !FinishingMission && !CompletedRoute;
    internal bool AwaitingLimitChoice => !stopped && PendingLimitChoice;
    internal bool LimitFlowInProgress => !Completed && (FinishingMission || PendingLimitChoice);
    internal bool LimitAccepted => limitAccepted;
    private bool Completed => ExamMode ? ExamPassed : IsRecordedLoop ? stopped && RecordedLaps > 0 : limitAccepted || (explicitFinish && (IsCourse || circle != null) && ActionLimit == 0 && TimeLimit == 0 && Solved > 0) || CompletedRoute || !softFinish && !FinishingMission && ReachedLimit;
    internal bool Finished => stopped || !restoring && Completed;
    internal int Remaining => TimeLimit == 0 ? 0 : Math.Max(0, TimeLimit - Seconds);
    internal string[] Held => held.ToArray();

}

internal static class LabSessionRecords
{
    internal static void Update(StudioProfile profile, LabSessionRecord record)
    {
        JourneyRecords.RecordLive(profile, record);
        profile.LabSessions.RemoveAll(item => item.Session == record.Session);
        profile.LabSessions.Add(record);
        // Read legacy history before pruning so its best completed run survives migration.
        profile.LabRecords = profile.LabRecords.Concat(profile.LabSessions)
            .Where(item => item.Completed && LabCatalog.Apps.Contains(item.App) && item.Level is >= 0 and <= 2 &&
                (item.Mode == "exam" || item.Mode is ("drill" or "sandbox") &&
                    (item.ActionLimit > 0 && item.Solved >= item.ActionLimit || item.TimeLimit > 0 && item.Seconds >= item.TimeLimit)))
            .GroupBy(item => new { item.App, item.Mode, item.Level, item.Guidance, item.TimeLimit, item.ActionLimit,
                examEnvironment = item.Mode == "exam" ? LabScene.DesktopEnvironment(item.DesktopEnvironment) : null })
            .Select(group => group.OrderByDescending(item => item.Solved).ThenBy(item => item.Errors)
                .ThenBy(item => item.Date).First()).ToList();
        if (profile.LabSessions.Count > 500)
            profile.LabSessions.RemoveRange(0, profile.LabSessions.Count - 500);
    }
}
