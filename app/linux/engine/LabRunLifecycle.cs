using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class LabRun
{
    private const string RetryStepEvent = "@retry-step";
    private LabScene stepStart, missionStart;
    internal bool CanRetryStep => stepStart != null && !ExamMode && !Finished && !AwaitingLimitChoice && !TransitionPending;

    internal bool RetryStep()
    {
        if (!CanRetryStep) return false;
        Pause();
        var goal = pending[0];
        if (LearningCycle && coach.Blind) { HintVisible = true; hadError = true; ReopenAssistedSkill(); }
        // A detour made *before* the preceding success can already have
        // broken a prerequisite (e.g. an extra tab in an exact tab-count
        // exercise). Reconstruct only a fully earned prefix of this route.
        // Out-of-order independent practice keeps its actual checkpoint.
        if (goal.Before != null && goal.Ordinal == ScenarioCompletedGoals &&
            LiveCourse.Evidence(goal.Task, stepStart, verifyReport: goal.VerifyReport, artifactPath: goal.ArtifactPath,
                inputContext: goal.Task.Action is "layout" or "win-layout" ? null : goal) != goal.Before)
        {
            LabScene reference = null;
            var goals = LiveCourse.Compile(mission, missionStart, prepared: true, nativeEnglishInput: nativeEnglishInput,
                visitGoal: (compiled, scene) =>
                {
                    if (compiled.Ordinal == goal.Ordinal && compiled.Phase == goal.Phase &&
                        compiled.Task == goal.Task && GoalTarget(compiled) == GoalTarget(goal))
                        reference = scene;
                });
            if (reference != null)
            {
                PrepareCommandHistory(reference, goals);
                stepStart = reference;
            }
        }
        var restored = stepStart.Clone();
        // A system layout notification is external to the simulated workspace.
        // Restoring an edit must not change the layout of the physical keyboard.
        if (!Scene.LayoutIsVirtual)
        {
            restored.Layout = Scene.Layout;
            restored.LayoutIsVirtual = false;
        }
        restored.UpgradeStepSnapshot();
        restored.Version = Scene.Version + 1;
        restored.ResetNotebookChord();
        Scene = restored;
        watching = null;
        if (circle == null && !IsRecordedLoop && trace.LastOrDefault()?.Key != RetryStepEvent)
            trace.Add(new(RetryStepEvent));
        LastKey = "";
        Feedback = "ready";
        Status = "Шаг восстановлен. Продолжите занятие и повторите действие.";
        return true;
    }

    private void EndLegacyChromeHistory(LiveEvent marker)
    {
        Scene.FinishLegacyChromeHistory();
        trace.Add(marker);
    }

    private void EndLegacyTerminalSearch(LiveEvent marker)
    {
        Scene.ReplayLegacyTerminalSearch = false;
        trace.Add(marker);
    }

    private void EndLegacyNavigation(LiveEvent marker)
    {
        if (replayLegacyNavigation) Scene.EndLegacyNavigation();
        replayLegacyNavigation = false;
        trace.Add(marker);
    }

    private void EndLegacyLineEditing(LiveEvent marker)
    {
        bool changed = replayLegacyLineEditing;
        replayLegacyLineEditing = Scene.ReplayLegacyLineEditing = false;
        if (changed && App == "code") LiveCourse.RebaseEditorLineGoals(pending, Scene);
        trace.Add(marker);
    }

    private void EndLegacyPythonEditing(LiveEvent marker)
    {
        bool changed = replayLegacyPythonEditing;
        replayLegacyPythonEditing = Scene.ReplayLegacyPythonEditing = false;
        if (changed && App == "code") LiveCourse.RebaseEditorLineGoals(pending, Scene);
        trace.Add(marker);
    }

    internal LiveDraft Draft() => new() { App = App, DesktopEnvironment = EnvironmentProfile, Level = Level, Mission = MissionId, Layout = initialLayout, Guidance = Guidance,
        Dock = Scene.Dock, ProjectFixture = neutralProject ? NeutralProject.FixtureId : null, DesktopProfile = Scene.GnomePractice.Length == 0 ? null : Scene.DesktopProfile, LayoutKey = Scene.LayoutKey, Variant = variant, VirtualLayout = initialVirtual, NativeEnglishInput = nativeEnglishInput, EditorCourse = EditorCourse, RouteKind = RouteKind,
        AdaptiveGuide = AdaptiveGuide, LearningCycle = LearningCycle, LearningBaseline = learningBaseline, CoachStage = CoachStage, CoachReason = CoachReason,
        MissionRevision = App == "terminal" && IsCourse && !restoreLegacyTerminalCourse ? LiveCourse.TerminalCourseRevision : Scene.BlockRepair && !Scene.Terminal.LegacyCheckoutStdout ? LabScene.CheckoutRevision : Scene.GuideNoteActive ? LabScene.GuideNoteRevision : Scene.SafeReorder ? LabScene.SafeReorderRevision : null,
        Trace = JsonSerializer.Serialize(trace),
        Progress = new() { Session = Session, Mode = Mode, TimeLimit = TimeLimit, ActionLimit = ActionLimit, Solved = Solved,
            Errors = Errors, SimulatedWindowSwitches = SimulatedWindowSwitches, ActiveMilliseconds = ActiveMilliseconds, ClockStarted = clockStarted,
            Series = JsonSerializer.Serialize(points),
            LimitDecisionPending = PendingLimitChoice, LimitReached = LimitReached,
            FinishingMission = FinishingMission, TransitionPending = TransitionPending } };

    internal void Pause()
    {
        nextLogArrival = null;
        if (IsExam) ResetExamChord();
        if (activeSince is double since) activeMilliseconds += Math.Max(0, clock() - since);
        if (circle == null && !Paused && held.Count > 0) trace.Add(new("@release"));
        Scene.Switcher = false; Scene.SwitchTarget = null; Scene.SwitchChoices = []; switchReleaseKey = switchEvidenceId = null;
        activeSince = null; Paused = true; held.Clear(); rejectedTriggers.Clear(); layoutBlockedKeys.Clear(); superUsed = false;
        repeatTextHeld.Clear(); modifierOnlyCandidate = false;
        commandChordIndex = 0;
        Scene.ResetNotebookChord();
    }
    internal void Resume()
    {
        if (Finished || AwaitingLimitChoice || TransitionPending) return;
        if (!Paused) return;
        Paused = false; held.Clear();
        if (clockStarted) { sinceTask = clock(); activeSince = sinceTask; }
        Feedback = "ready"; Status = "Клавиши принимаются. Выполните задание.";
    }
    internal bool AdvanceScene()
    {
        if (!TransitionPending || Finished || AwaitingLimitChoice) return false;
        TransitionPending = false;
        Next(advanceScene: true);
        Status = "Следующее задание готово.";
        Feedback = "ready";
        return true;
    }
    internal void HoldForLimit()
    {
        if (!PendingLimitChoice) return;
        latchedLimit ??= LimitReached;
        Pause();
        // Polling and focus handling may notice a deadline after it passed.
        // Time waiting for the choice is not time spent in the mission.
        if (latchedLimit == "timer") activeMilliseconds = Math.Min(activeMilliseconds, TimeLimit * 1000.0);
    }
    internal bool ChooseLimit(string choice)
    {
        if (choice == "finish")
        {
            // Retry the same accepted action after a failed atomic write.
            // Navigation/close never enters this branch.
            if (explicitFinish) return !Saved;
            if (Finished || !softFinish && !FinishingMission && circle == null) return false;
            Pause(); // Freeze the clock before checking a cap the UI may not have observed yet.
            HoldForLimit();
            limitAccepted = PendingLimitChoice || FinishingMission;
            explicitFinish = true;
            stopped = true;
            return true;
        }
        HoldForLimit();
        if (choice != "continue" || !AwaitingLimitChoice) return false;
        // Reacquire the owner's keyboard before counting active time again.
        FinishingMission = true;
        return true;
    }
    internal void CancelContinuation() => FinishingMission = false;
    internal void Stop() { Pause(); stopped = true; }
    internal void MarkSaved() => Saved = true;

    internal void ApplyNativeLayout(string value, bool takeOver)
    {
        if (value is not ("EN" or "RU") || !restoring && Finished || Scene.LayoutIsVirtual && !takeOver) return;
        if (value == "EN" && Feedback == "layout")
        {
            Status = Task.Title;
            Feedback = "ready";
        }
        if (value == Scene.Layout && !Scene.LayoutIsVirtual) return;
        Scene.Layout = value;
        Scene.LayoutIsVirtual = false;
        if (circle == null) trace.Add(new(NativeLayoutEvent, Text: value));
    }

    internal bool NotebookPointer(string action, int index, int offset)
    {
        if (KeepReviewWorkspace()) return false;
        if (ExamMode || circle != null || Finished || AwaitingLimitChoice || Paused || !Scene.NotebookPointer(action, index, offset)) return false;
        // Mouse/UI Automation and keyboard shortcuts alter the same document.
        // Only physical keyboard Input() can earn an exact-shortcut credit.
        trace.Add(new(NotebookPointerEvent, Text: action + ":" + index + ":" + offset));
        return true;
    }

    internal bool TerminalPointer(string action, string id)
    {
        if (KeepReviewWorkspace()) return false;
        if (ExamMode || Finished || AwaitingLimitChoice || Paused || TransitionPending || Scene.Active is not { App: "code", Panel: true } w) return false;
        if (Scene.RecordedNavigation && action is ("kill" or "kill-all") && (action == "kill-all" || w.TerminalTabs.Count == 1))
        { Status = "Последний терминал закройте командой из палитры в конце упражнения."; return false; }
        if (!Scene.EditorTerminalAction(action, id)) return false;
        trace.Add(new("@terminal-pointer", Text: action + ":" + id)); return true;
    }

    internal bool PickerPointer(string action, int index)
    {
        var w = Scene.Active;
        if (ExamMode || Finished || AwaitingLimitChoice || Paused || TransitionPending || w?.App != "code" ||
            w.Focus is not ("quick-open" or "palette" or "symbols") || index < 0 || index >= Scene.Entries(w).Length ||
            action is not ("choose" or "select")) return false;
        w.OptionIndex = index; Scene.Version++;
        if (action == "choose")
        {
            if (mission != null || circle != null || Scene.RecordedNavigation) Status = "Строка выбрана. Нажмите Enter для подтверждения.";
            else Scene.Apply(w.Focus == "palette" ? "palette-choose" : w.Focus == "symbols" ? "symbol-open" : "quick-choose");
        }
        trace.Add(new("@picker-pointer", Text: action + ":" + index)); return true;
    }

    internal bool ExplorerPointer(string action, string path)
    {
        if (KeepReviewWorkspace()) return false;
        if (ExamMode || circle != null || Finished || AwaitingLimitChoice || Paused) return false;
        if (action.StartsWith("gnome-", StringComparison.Ordinal) && (TransitionPending ||
            action == "gnome-close" && Task.Action == "close-window" ||
            action == "gnome-minimize" && Task.Action == "minimize" ||
            action == "gnome-maximize" && Task.Action is "maximize" or "restore" ||
            action == "gnome-result" && Task.Action == "launch")) return false;
        if (action.StartsWith("manager-", StringComparison.Ordinal))
        {
            if (TransitionPending) return false;
            if (action == "manager-open" && pending.Count > 0 && Task.Action == "item-open")
            {
                // Selecting is harmless. Keep the selected target available for
                // the learner to demonstrate the opening key in this step.
                action = "manager-select";
                Status = "Объект выбран. Откройте его клавишей Enter.";
            }
        }
        if (Scene.ReleasePractice && action is "scm-commit" or "scm-stage" or "scm-unstage")
        {
            // Performing the assessed mutation early with a mouse would leave a
            // learner with no key transition to demonstrate (commits cannot be undone here).
            Status = "В этом поручении действие Git проверяется с клавиатуры. " + Task.Title;
            return false;
        }
        int before = Scene.Version;
        if (!Scene.ExplorerPointer(action, path) && before == Scene.Version) return false;
        trace.Add(new(ExplorerPointerEvent, Text: action + ":" + path));
        return true;
    }

    internal bool SimulateWindowSwitch()
    {
        if (!CanSimulateWindowSwitch || held.Count != 0) return false;
        var goal = pending[0];
        var trial = Scene.Clone();
        if (!trial.Apply(goal.Task.Action) || !trial.Switcher) return false;
        trial.CommitSwitch();
        // Demonstrate an actual change in the same desktop, not skip the step
        // from a stale or incorrect window.
        string target = GoalTarget(goal);
        if (ObserveEvidence(goal, null, false, trial) != target || ObserveEvidence(goal, null, false) == target) return false;
        string noCredit = ShowGuide ? goal.Task.Keys + " не зачтено." : "Сочетание не проверялось.";
        Scene = trial;
        watching = null;
        switchEvidenceId = switchReleaseKey = null;
        trace.Add(new(SimulatedWindowSwitchEvent));
        pending.RemoveAt(0);
        SimulatedWindowSwitches++;
        // No Pass/Record: this is a demonstration of the resulting window,
        // not a physical shortcut or an attempt against the action budget.
        ReopenAssistedSkill();
        if (!ReviewingExample || !AdvanceLearningCycle(goal, null)) Next();
        LastKey = "";
        Feedback = "simulation";
        Status = "Учебное окно переключено. " + noCredit;
        return true;
    }

    internal bool BrowserHistoryPointer(string action, string path)
    {
        if (KeepReviewWorkspace()) return false;
        if (ExamMode || circle != null || Finished || AwaitingLimitChoice || Paused || !Scene.BrowserHistoryPointer(action, path)) return false;
        trace.Add(new(ChromeHistoryPointerEvent, Text: action + ":" + path));
        return true;
    }

    internal bool BrowserTabPointer(string action, string index)
    {
        if (KeepReviewWorkspace()) return false;
        if (ExamMode || circle != null || Finished || AwaitingLimitChoice || Paused || !Scene.BrowserTabPointer(action, index)) return false;
        trace.Add(new(ChromeTabPointerEvent, Text: action + ":" + index));
        return true;
    }

    internal bool ChromeSurfacePointer(string owner, string action, int slot)
    {
        if (KeepReviewWorkspace()) return false;
        if (ExamMode || circle != null || Finished || AwaitingLimitChoice || Paused || !Scene.ChromeSurfacePointer(owner, action, slot)) return false;
        trace.Add(new(ChromeSurfaceEvent, Text: owner + ":" + action + ":" + slot.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return true;
    }

    internal void TickTerminal()
    {
        if (Finished || AwaitingLimitChoice || Paused || !Scene.Terminal.FollowingLog)
        { nextLogArrival = null; return; }
        double now = clock();
        nextLogArrival ??= now + Scene.Terminal.LogInterval;
        if (now < nextLogArrival) return;
        AppendTerminalLog();
        nextLogArrival = now + Scene.Terminal.LogInterval;
    }

    private void AppendTerminalLog()
    {
        if (Scene.Terminal.AppendLogFeedLine()) trace.Add(new(TerminalLogArrivalEvent));
    }

    internal void TickNotebook()
    {
        if (!Finished && !AwaitingLimitChoice && !Paused && Scene.TickNotebook())
            trace.Add(new(NotebookKernelStepEvent));
    }
}
