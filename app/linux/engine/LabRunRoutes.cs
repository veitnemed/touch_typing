using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class LabRun
{
    private void Next(bool advanceScene = false)
    {
        if (!advanceScene && FinishExamRoute()) return;
        var courses = circle != null ? Array.Empty<LiveMission>() : (neutralProject ? NeutralProject.MissionCatalog : LiveCourse.Missions)
            .Where(m => m.App == App && (m.Level == Level || App == "terminal" && (IsCourse || EnvironmentProfile == "windows") &&
                LiveCourse.TerminalEnvironment(m.Id) == EnvironmentProfile) &&
                (LabScene.MissionEnvironment(m) is null || LabScene.MissionEnvironment(m) == EnvironmentProfile))
            .Select(m => App == "terminal" && IsCourse && !restoreLegacyTerminalCourse ? LiveCourse.PracticalBashRoute(m) : m).ToArray();
        if (LearningCycle && mission != null && pending.Count == 0 && missionSkills.Count > 0 && missionSkills.All(masteredSkills.Contains))
            RememberLearning(MissionSkill(mission.Id));
        if (CompletedRoute || explicitTransitions && !restoring && Finished)
        {
            Stop();
            return; // Keep the verified artifact in the final scene snapshot.
        }
        if (IsRecordedLoop && mission != null && pending.Count == 0)
        {
            // Keep the same virtual workspace. Every lap closes its folder
            // before the next route starts at Welcome.
            RecordedLaps++;
            missionSkills.Clear();
            mission = LiveCourse.RecordedNavigationLoop(random);
            if (!ExamMode) missionStart = Scene.Clone();
            pending = LiveCourse.Compile(mission, Scene, prepared: true, nativeEnglishInput: nativeEnglishInput);
            missionLength = pending.Count;
            trace.Clear();
        }
        if (mission != null && pending.Count == 0 && !advanceScene)
        {
            // Credit the completed circle before the learner can leave this
            // scene. Acknowledgement only prepares the next episode.
            if (circle != null)
            {
                if (!ExamMode) switch (mission.App)
                {
                    case "windows": PendingCircleWins.Windows++; break;
                    case "chrome": PendingCircleWins.Chrome++; break;
                    case "code": PendingCircleWins.Code++; break;
                }
                CircleCompleted++;
                if (!ExamMode) FinishedCircleAttempts = Attempts.Count;
            }
            if (explicitTransitions && (restoring ? restoreTransitionPending : !ReachedLimit))
            {
                TransitionPending = true;
                Pause();
                return;
            }
        }
        if (mission == null || pending.Count == 0)
        {
            var last = mission?.Id;
            bool newLaunch = last == null && !restoring && ReferenceEquals(random, Random.Shared);
            string rotationScope = $"live/{App}/{EnvironmentProfile}/{Level}/{RouteKind}/{Mode}/{requestedMission ?? ""}";
            int Variant(bool journal = false)
            {
                int previous = journal ? PreviousJournalVariant() : -1;
                if (newLaunch) return PracticeSetRotation.Next(rotationScope + "/data", 3, random, previous);
                int drawn = random.Next(3);
                return drawn == previous ? (drawn + 1) % 3 : drawn;
            }
            // Keep standalone projects out of other modes. Chrome research cases are part
            // of the same rotation as the older browser routes.
            bool essentials = IsEssentials(last);
            var rotation = App == "terminal" && (IsCourse || EnvironmentProfile == "windows")
                ? courses.Where(m => LiveCourse.TerminalCourseMission(m, EnvironmentProfile)).ToArray()
                : IsCourse ? courses : courses.Where(m => essentials
                ? IsEssentials(m.Id)
                : !m.FinishAfterRoute || (EnvironmentProfile == "windows" || JoinsTimedRotation(m.Id)) && m.Curated).ToArray();
            rotation = rotation.Where(m => m.Id != LiveCourse.RecordedNavigation).ToArray();
            if (LearningCycle && IsCourse)
            {
                var unfinished = rotation.Where(m => !masteredSkills.Contains(MissionSkill(m.Id))).ToArray();
                if (unfinished.Length > 0) rotation = unfinished;
            }
            var available = rotation.Where(m => !used.Contains(m.Id)).ToArray();
            if (available.Length == 0) { used.Clear(); available = rotation.Where(m => m.Id != last || rotation.Length == 1).ToArray(); }
            var recent = past.Concat(Attempts).Where(a => a.Mission != null).Select(a => a.Mission).Reverse().Distinct().Take(2).ToHashSet();
            var fresh = available.Where(m => !recent.Contains(m.Id)).ToArray();
            if (!IsCourse && fresh.Length > 0) available = fresh;
            if (newLaunch && circle == null && string.IsNullOrEmpty(requestedMission))
                available = PracticeSetRotation.PreferFresh(rotationScope, available, item => item.Id);
            initialLayout = Scene.Layout;
            initialVirtual = Scene.LayoutIsVirtual;
            if (circle != null)
            {
                mission = circle.Pick(random);
                variant = Variant();
                Scene = PrepareMissionScene();
                mission.Prepare?.Invoke(Scene);
                pending = LiveCourse.Compile(mission, Scene, prepared: true, nativeEnglishInput: nativeEnglishInput);
            }
            else if (IsCourse && string.IsNullOrEmpty(requestedMission))
            {
                var history = past.Concat(Attempts);
                // Alternate a weak-skill opportunity with the least recently
                // seen lesson. Keep the established-vs-supplement balance.
                var target = AdaptiveGuide && used.Count % 2 == 1
                    ? LiveCoach.Outstanding(App, initialLayout, history) : null;
                mission = LiveRoutePolicy.Pick(available, mission, EnvironmentProfile, history, target);
                variant = Variant(journal: true);
                Scene = PrepareMissionScene();
                mission.Prepare?.Invoke(Scene);
                pending = LiveCourse.Compile(mission, Scene, prepared: true, nativeEnglishInput: nativeEnglishInput);
            }
            else if (string.IsNullOrEmpty(requestedMission))
            {
                // Keep the original seeded order: one draw per eligible mission, then the case variant.
                var draws = available.Select(m => (Mission: m, Draw: random.NextDouble())).ToArray();
                if (!restoring) variant = Variant();
                var startingScene = PrepareMissionScene();
                string skillPrefix = "lab/" + App + "/";
                // Old unlabeled mistakes remain in the journal but cannot target an input layout.
                var weak = past.Concat(Attempts).TakeLast(60).Where(a => !a.Correct && a.Layout is "EN" or "RU")
                    .Select(a => (a.Skill[skillPrefix.Length..], a.Layout)).ToHashSet();
                if (weak.Count == 0 || draws.Length == 1)
                {
                    mission = draws.OrderBy(item => item.Draw).First().Mission;
                    pending = LiveCourse.Compile(mission, startingScene, nativeEnglishInput: nativeEnglishInput);
                }
                else
                {
                    // At most one isolated compile per eligible route at mission selection.
                    // Reuse the winner's exact scene variant and goals for the actual lesson.
                    var weakTasks = weak.Select(hit => hit.Item1).ToHashSet(StringComparer.Ordinal);
                    var selected = draws.Select(item =>
                    {
                        if (!LiveCourse.CouldPracticeAny(item.Mission, weakTasks))
                            return (item.Mission, Goals: (List<LiveGoal>)null, Score: item.Draw);
                        var goals = LiveCourse.Compile(item.Mission, startingScene, nativeEnglishInput: nativeEnglishInput);
                        return (item.Mission, Goals: goals, Score: item.Draw / (1 + LiveCourse.CountWeakGoals(goals, weak)));
                    }).OrderBy(item => item.Score).First();
                    mission = selected.Mission;
                    pending = selected.Goals ?? LiveCourse.Compile(mission, startingScene, nativeEnglishInput: nativeEnglishInput);
                }
                mission.Prepare?.Invoke(startingScene);
                Scene = startingScene;
            }
            else
            {
                mission = courses.FirstOrDefault(m => m.Id == requestedMission) ?? throw new ArgumentException("Поручение недоступно для выбранного уровня.");
                if (restoring && restoreOriginalGuide && mission.Id == "code-guide")
                    mission = NeutralProject.LegacyMission(LiveCourse.Missions.Single(m => m.Id == "code-guide"));
                if (restoring && restoreLegacyEditorReorder)
                    mission = LiveCourse.LegacyEditorReorder(mission);
                if (!restoring) variant = Variant(journal: true);
                if (IsRecordedLoop) mission = LiveCourse.RecordedNavigationLoop(random);
                Scene = PrepareMissionScene();
                mission.Prepare?.Invoke(Scene);
                pending = LiveCourse.Compile(mission, Scene, prepared: true, nativeEnglishInput: nativeEnglishInput);
            }
            if (newLaunch && circle == null && string.IsNullOrEmpty(requestedMission))
                PracticeSetRotation.Remember(rotationScope, mission.Id);
            requestedMission = null; if (circle == null) used.Add(mission.Id); trace.Clear();
            verifiedReport = null;
            if (!restoring && circle == null)
            {
                trace.Add(new(ExactUrlEvent));
                trace.Add(new(StepEvidenceEvent));
                trace.Add(new(ExactQuickOpenEvent));
                trace.Add(new(TerminalHistoryEvent));
                trace.Add(new(TerminalCompletionEvent));
                trace.Add(new(ChromeHistoryEvent));
                trace.Add(new(OrdinaryChromeSearchEvent));
                trace.Add(new(ChromeTabSearchEvent));
                trace.Add(new(StrictReportEvent));
                trace.Add(new(ClusterNavigationEvent));
                trace.Add(new(LineEditingEvent));
                trace.Add(new(PythonEditingEvent));
                trace.Add(new(NotebookActionsEvent));
                trace.Add(new(StrictTriggersEvent));
                trace.Add(new(DesktopFileSearchEvent));
                if (LiveCourse.HasWindowsRecoveryScope(mission.Id)) trace.Add(new(WindowsRecoveryScopeEvent));
                if (LiveCourse.HasGnomeWindowGoals(mission.Id)) trace.Add(new(GnomeWindowScopeEvent));
                if (Scene.NotebookCourse) trace.Add(new(NotebookWordEraseEvent));
                if (Scene.CsvNotebook) trace.Add(new(CsvExplorerScopeEvent));
                if (App == "code") trace.Add(new(ExplorerTargetGuardEvent));
            }
            foreach (string key in held) trace.Add(new("@held/" + key, superUsed));
            if (LearningCycle) { learningBaseline = masteredSkills.ToArray(); missionSkills.Clear(); }
            missionLength = pending.Count;
            if (!ExamMode) missionStart = Scene.Clone();
            PrepareCommandHistory(Scene, pending);
        }
        Task = pending[0].Task;
        if (!ExamMode) stepStart = Scene.Clone();
        sinceTask = clock(); HintVisible = hadError = false;
        if (!restoring || LearningCycle) UpdateCoaching();
    }

    private void PrepareCommandHistory(LabScene scene, IEnumerable<LiveGoal> goals)
    {
        if (!scene.PracticalTerminal && !scene.DiskSpaceLesson && scene.Terminal.DeliveryLesson == "" &&
            !(App == "terminal" && IsCourse && !restoreLegacyTerminalCourse))
            scene.PrepareHistory(goals.Where(goal => goal.Task.Action == "command" && goal.Task.Text.Length > 12).Select(goal => goal.Task.Text));
    }

    private int PreviousJournalVariant()
    {
        if (!LiveCourse.PracticalTerminalMission(mission.Id)) return -1;
        var finalSkill = mission.Id == LiveCourse.PracticalPowerShellId ?
            "lab/terminal/command/powershell-incident" : "lab/terminal/command/filter-incident";
        int previousCase = past.Concat(Attempts).Where(attempt => attempt.Correct && attempt.TerminalCase > 0 &&
            attempt.Mission == mission.Id && attempt.Skill == finalSkill)
            .OrderByDescending(attempt => attempt.Date).FirstOrDefault()?.TerminalCase ?? 0;
        return previousCase - 1;
    }

    private string CoachContext() =>
        string.Join("|", Scene.Active?.App ?? "", Scene.Active?.Focus ?? "", Scene.Active?.Url ?? "", Scene.Terminal.Cwd) +
        (Scene.PracticalTerminal ? "|" + EnvironmentProfile + "-journal-" + variant : "");

    private void UpdateCoaching()
    {
        if (LearningCycle)
        {
            coach = CycleCoaching();
            return;
        }
        coach = AdaptiveGuide && Guidance == "guided"
            ? LiveCoach.Decide(Task, App, Scene.Layout, MissionId, CoachContext(), past.Concat(Attempts))
            : LiveCoaching.None;
    }

    private LabScene PrepareMissionScene()
    {
        var scene = new LabScene(circle == null ? SceneApp : mission.App, initialLayout, neutralProject)
        { LayoutKey = layoutBinding, LayoutIsVirtual = initialVirtual, ReplayLegacyNavigation = replayLegacyNavigation,
            ReplayLegacyLineEditing = replayLegacyLineEditing, ReplayLegacyPythonEditing = replayLegacyPythonEditing, UseWindowsBindings = windowsBindings };
        scene.Terminal.LegacyCheckoutStdout = restoring && restoreLegacyCheckout;
        if (dockProfile != null) scene.Dock = dockProfile;
        scene.DesktopProfile = desktopProfile;
        if (circle != null) { scene.CircleDesktop = true; scene.PrepareWindowsDesktop(); }
        scene.PrepareCase(variant, circle == null ? App : mission.App);
        return scene;
    }

    private string RecordMode => ExamMode && !IsExam ? "exam-" + (RouteKind.Length > 0 ? RouteKind : Mode) : circle == null ? Mode : "circle";

    internal LabSessionRecord SessionRecord() => new() { Session = Session, App = App, DesktopEnvironment = EnvironmentProfile, Mode = RecordMode, Level = Level, Date = DateTime.Now,
        Seconds = Seconds, Solved = Solved, Errors = Errors, TimeLimit = TimeLimit, ActionLimit = ActionLimit, Guidance = Guidance, Completed = Completed };

    internal object Result(IEnumerable<LabSessionRecord> sessions, IEnumerable<LabSessionRecord> records = null)
    {
        var matching = sessions.Concat(records ?? []).GroupBy(item => item.Session).Select(group => group.First()).Where(item => item.App == App && LabScene.DesktopEnvironment(item.DesktopEnvironment) == EnvironmentProfile && item.Mode == RecordMode && item.Level == Level && item.TimeLimit == TimeLimit && item.ActionLimit == ActionLimit && item.Guidance == Guidance).ToArray();
        var previousBest = matching.Where(item => item.Session != Session && item.Completed)
            .OrderByDescending(item => item.Solved).ThenBy(item => item.Errors).FirstOrDefault();
        int previousRecord = previousBest?.Solved ?? 0;
        bool complete = Completed;
        bool better = complete && (previousBest == null || Solved > previousBest.Solved || Solved == previousBest.Solved && Errors < previousBest.Errors);
        var mistakes = circle != null || IsRecordedLoop ? circleMistakes : points.Where(p => !p.Correct)
            .GroupBy(p => p.Task).ToDictionary(g => g.Key, g => g.Count());
        foreach (var (skill, count) in archivedErrors) mistakes[skill] = mistakes.GetValueOrDefault(skill) + count;
        return new { App, Mode, Level, RouteKind, RecordedLaps, examMode = ExamMode, examPassed = ExamPassed, examFailed = ExamFailed, examHintsUsed = ExamHintsUsed,
            examHintLimit = ExamHintBudget.HintLimit, examAttemptsPerHint = ExamHintBudget.AttemptsPerHint,
            examCorrect = ExamMode ? Solved : 0, examTotal = ExamMode ? ExamTotal : 0, examRequired = ExamMode ? ExamTotal : 0, Solved, Errors, Seconds, TimeLimit, ActionLimit, Guidance, CircleCompleted,
            SimulatedWindowSwitches, completed = complete,
            sourceReview = Scene.TabReviewReceipt(), diskCapacityConclusion = Scene.DiskCapacityConclusion,
            accuracy = Solved + Errors == 0 ? 0 : Math.Round(100.0 * Solved / (Solved + Errors), 1),
            record = Math.Max(previousRecord, complete ? Solved : 0), previousRecord, previousRecordErrors = previousBest?.Errors ?? 0, newRecord = better,
            series = ExamMode ? [] : points, weak = mistakes.Select(group =>
            { var task = LabCatalog.AllTasks.Append(LiveCourse.RecordedSidebar).Concat(LiveCourse.CircleProjectActions).Concat(LiveCourse.NotebookActions).FirstOrDefault(item => item.Id == group.Key); return new { id = ExamMode ? "exam-question" : group.Key, title = ExamMode ? "Действие в экзамене" : task?.Title ?? (group.Key == "notebook-type" ? "Редактирование ячейки" : "Ввод команды"), keys = ExamMode ? "" : task?.Keys ?? "", errors = group.Value }; }),
            history = matching.OrderByDescending(item => item.Date).Take(15).Select(item => new
            { item.Session, item.App, item.Mode, item.Level, item.Date, item.Seconds, item.Solved, item.Errors, item.Completed }) };
    }
}
