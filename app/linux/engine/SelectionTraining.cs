using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// One clock and scoring policy for all editor lessons. No file on the user's
// disk is opened or executed. Completed documents live only in this session.
internal sealed partial class SelectionTraining(EditorLesson lesson, EditorProject[] deck, SelectionRecord previous) : EditorSession
{
    private sealed class Score(string title)
    {
        internal readonly string Title = title;
        internal int Tasks, Errors;
        internal long Milliseconds;
    }

    private sealed record ProjectResult(string Title, string Output, int Errors, double Seconds,
                                        string FileName, string Code, int[] Chart, ProjectArtifact Artifact);
    private readonly Dictionary<string, Score> scores = new();
    private readonly List<ProjectResult> projects = new();
    private readonly Dictionary<string, int> practiceTips = new();
    private readonly object nextLesson = lesson.Next();
    private readonly EditorProject[] projectsDeck = deck;
    private int index;
    private EditorProject Project => projectsDeck[index];
    protected override LiveNotebook ActiveNotebook => (Project as CellProject)?.Book;
    private int Solved => index * EditorProject.Parts + Project.Solved;
    private long elapsed, lastAction, projectStart;
    private int projectErrors;
    private long? runningSince;
    private bool paused, newRecord, keypadNotice, startedProject, workspacePreview;
    private bool? manualHint;
    private int taskErrors, errors, streak, bestStreak;
    private long? switchStarted;
    private int switchStage;
    private SelectionRecord best = Valid(previous) ? previous : null;
    internal override bool Paused => paused;
    internal override int PreviewIndex => Solved;
    internal override LiveSample Sample => new(Solved, errors, startedProject, runningSince.HasValue, Project.Title);
    internal override bool Finished => Solved == EditorProject.Total;

    internal override long Time(long now) => elapsed + (runningSince.HasValue ? Math.Max(0, now - runningSince.Value) : 0);

    private void Freeze(long now)
    {
        elapsed = Time(now);
        runningSince = null;
        Project.CancelSwitch();
        keypadNotice = false;
    }

    internal override void Pause(long now)
    {
        if (Finished || paused) return;
        paused = true;
        Freeze(now);
        ReleaseAll();
    }

    internal override void Resume(long now)
    {
        if (!paused) return;
        paused = false;
        if (startedProject && !Project.Complete) runningSince = now;
    }

    private bool ShowHint => Project is NavigationTextProject nav ? !nav.Exam && nav.Guided && (manualHint ?? true) :
        manualHint ?? (taskErrors >= 2 || Project.Attempts >= 2);

    internal override void Key(string key, bool pressed, bool repeat, long now, string character = null)
    {
        if (paused || Finished || string.IsNullOrEmpty(key)) return;
        if (key is "NumLock" or "CapsLock" or "ScrollLock")
        {
            if (pressed && key == "NumLock") keypadNotice = false;
            return;
        }
        if (!pressed)
        {
            if (ReleaseKey(key) && key is "LCtrl" or "RCtrl" && !Ctrl)
                Track(Project.Active, Project.ReleaseControl(), now);
            return;
        }
        if (!PressKey(key, repeat, out bool fresh)) return;
        if (KeyChord.IsModifier(key) || Super) return;
        var stroke = Stroke(key, character);
        // A held arrow can extend a selection. Never replay a command, submit
        // a result twice, or let a held key leak across a focus boundary.
        var repeatStroke = Project is NavigationTextProject navigation ? navigation.ResolveStroke(stroke) : stroke;
        bool repeatEdit = (Project is CellProject { Editing: true } || Project is NavigationTextProject) && !repeatStroke.Ctrl &&
            (repeatStroke.Printable.HasValue || key is "Backspace" or "Delete");
        if (!fresh && (!Project.AllowRepeat || repeatStroke.Alt ||
            !repeatStroke.Motion && !repeatEdit && !(key == "Backspace" && Project is FileSearchProject))) return;
        keypadNotice = Project is SelectionEditor && stroke.Control && key is "NumPad9" or "NumPad3";
        if (keypadNotice) return;
        if (key == "F1")
        {
            if (stroke.Bare && Project is not NavigationTextProject { Exam: true })
            {
                manualHint = !ShowHint;
                if (manualHint == true && Hint().Length > 0) Practice?.Assisted();
            }
            return;
        }
        if (key == "F7") return;
        int before = Project.Solved, previousFile = Project.Active;
        var diagnostic = Project as DiagnosticProject;
        int activity = diagnostic?.Activity ?? 0;
        bool problemsFocused = diagnostic?.ProblemsFocused == true;
        int transition = (Project as NavigationTextProject)?.Transition ?? 0;
        var action = Project is CellProject cell ? cell.Press(stroke, now) : Project.Press(stroke);
        if (Project is NavigationTextProject changed)
        {
            if (switchStarted.HasValue && !action.Failed && action.Shortcut != null &&
                (switchStage == 1 || switchStage == 2 && (repeatStroke.Printable.HasValue || repeatStroke.Enter)))
            {
                changed.SwitchSamples++;
                changed.SwitchLatencyMs += Math.Max(0, Time(now) - switchStarted.Value);
                switchStarted = null;
            }
            if (changed.Transition != transition)
            {
                StopRepeats();
                if (changed.Mixed && !changed.Complete && changed.MixedStage != 0)
                { switchStarted = Time(now); switchStage = changed.MixedStage; }
                else switchStarted = null;
            }
        }
        if (diagnostic != null)
        {
            if (diagnostic.ProblemsFocused != problemsFocused) StopRepeats();
            if (diagnostic.Activity != activity)
            {
                startedProject = true;
                runningSince ??= now;
            }
        }
        if (Project is NavigationTextProject navProject && action.Shortcut != null && !startedProject && (!navProject.Mixed || !action.Failed))
        { startedProject = true; runningSince ??= now; }
        AfterInput(previousFile, before, action, now);
    }

    internal bool NotebookPointer(string action, int cell, int offset, int anchor, string id, long now)
    {
        if (paused || Finished || Project is not CellProject project) return false;
        int previous = project.Solved, previousFile = project.Active;
        if (!project.Pointer(action, cell, offset, anchor, id, out var result)) return false;
        AfterInput(previousFile, previous, result, now);
        return true;
    }

    private void AfterInput(int previousFile, int before, EditorAction action, long now)
    {
        Track(previousFile, action, now);
        if (before == Project.Solved) return;
        if (Project is NavigationTextProject) StopRepeats();
        if (taskErrors == 0) bestStreak = Math.Max(bestStreak, ++streak);
        taskErrors = 0;
        manualHint = null;
        if (Project.Complete)
        {
            Freeze(now);
            projects.Add(new(Project.Title, Project.Output, projectErrors, (elapsed - projectStart) / 1000d,
                Project.FileName, Project.Code, Project.Chart, Project.Artifact));
            projectStart = elapsed;
            projectErrors = 0;
            if (!Finished && !workspacePreview)
            {
                // Commit the old artifact first. A key held through the last
                // paste or run must never act on the next document.
                ReleaseAll();
                startedProject = false;
                index++;
                if (projectsDeck[index - 1] is NavigationTextProject { Mixed: true } prior && Project is NavigationTextProject next)
                    next.ContinueFrom(prior);
            }
        }
    }

    private void Track(int previousFile, EditorAction action, long now)
    {
        // A held arrow belongs to its original editor. Repeats must not
        // collapse a selection or move the caret in the newly active file.
        if (previousFile != Project.Active && Project is not DiagnosticProject { ProblemsFocused: true })
            StopRepeats();
        if (action.Shortcut == null) return;
        if (action.Failed)
        {
            errors++;
            projectErrors++;
            taskErrors++;
            practiceTips[action.Advice] = practiceTips.GetValueOrDefault(action.Advice) + 1;
            streak = 0;
            if (taskErrors == 2) manualHint = null;
        }
        else
        {
            if (Project is SelectionEditor)
            {
                if (previousFile != Project.Active) Practice?.Used(LiveSkillMap.Tabs);
                if (action.Shortcut == "Ctrl + C")
                {
                    Practice?.Used(LiveSkillMap.Select);
                    Practice?.Used(LiveSkillMap.Copy);
                }
            }
            startedProject = true;
            runningSince ??= now;
        }
        long time = Time(now);
        if (!scores.TryGetValue(action.Shortcut, out var score))
            scores.Add(action.Shortcut, score = new(action.Title));
        score.Milliseconds += time - lastAction;
        score.Tasks++;
        if (action.Failed) score.Errors++;
        lastAction = time;
    }

    // Only submitted steps count. Extra navigation neither pads nor damages a record.
    internal static double Accuracy(int correct, int errors) => correct <= 0 ? 0 : 100d * correct / ((double)correct + errors);
    internal static bool Valid(SelectionRecord entry, int total = EditorProject.Total) => entry != null && entry.Correct == total &&
        entry.Errors >= 0 && double.IsFinite(entry.Seconds) && entry.Seconds >= 0;
    internal static object Record(SelectionRecord entry, int total = EditorProject.Total)
    {
        if (!Valid(entry, total)) return null;
        // Preserve the published record shape for older workshops/profiles.
        if (entry.Navigation == null) return new
        {
            accuracy = Accuracy(entry.Correct, entry.Errors), entry.Errors, entry.Seconds,
            averageSeconds = entry.Seconds / total
        };
        return new
        {
            accuracy = Accuracy(entry.Correct, entry.Errors), entry.Errors, entry.Seconds,
            averageSeconds = entry.Seconds / total, navigation = NavigationView(entry.Navigation)
        };
    }

    internal override void Save(ProfileStore store, ref StudioProfile profile)
    {
        if (!Finished || Saved) return;
        var attempt = new SelectionRecord { Correct = Solved, Errors = errors, Seconds = elapsed / 1000d,
            Navigation = NavigationRecord() };
        bool improved = false;
        var updated = WriteResult(store, current => improved = lesson.Submit(current, attempt));
        SaveError = store.Error;
        if (SaveError != null) return;
        profile = updated;
        best = lesson.Best(updated);
        newRecord = improved;
        Saved = true;
    }

    private NavigationRecord NavigationRecord()
    {
        if (Project is not NavigationTextProject) return null;
        var all = projectsDeck.OfType<NavigationTextProject>();
        return new NavigationRecord { Actions = all.Sum(p => p.NavigationActions), MovementErrors = all.Sum(p => p.MovementErrors),
            SelectionErrors = all.Sum(p => p.SelectionErrors), EditingErrors = all.Sum(p => p.EditingErrors),
            Edits = all.Sum(p => p.CorrectEdits), Submitted = all.Sum(p => p.EditSubmissions),
            TypedCharacters = all.Sum(p => p.TypedCharacters), TypingErrors = all.Sum(p => p.TypingErrors), Switches = all.Sum(p => p.Switches), SwitchSamples = all.Sum(p => p.SwitchSamples),
            SwitchLatencyMs = all.Sum(p => p.SwitchLatencyMs) };
    }

    private static object NavigationView(NavigationRecord record, bool exam = true) => record == null ? null : new
    {
        record.Actions, record.MovementErrors, record.SelectionErrors, record.EditingErrors, record.Edits, record.Submitted, record.TypedCharacters, record.TypingErrors, record.Switches, record.SwitchSamples,
        switchAverageMs = record.SwitchSamples == 0 ? (double?)null : (double)record.SwitchLatencyMs / record.SwitchSamples,
        editAccuracy = record.Submitted == 0 ? (double?)null : 100d * record.Edits / record.Submitted, exam
    };

    private object NavigationMetrics() => NavigationView(NavigationRecord(), Project is NavigationTextProject { Exam: true });

    private object Report()
    {
        var rows = scores.Select(pair => new
        {
            label = pair.Key, pair.Value.Title, pair.Value.Tasks, pair.Value.Errors,
            accuracy = Accuracy(pair.Value.Tasks - pair.Value.Errors, pair.Value.Errors),
            averageSeconds = pair.Value.Milliseconds / (1000d * pair.Value.Tasks)
        }).ToArray();
        return new
        {
            accuracy = Accuracy(Solved, errors), errors, seconds = elapsed / 1000d, navigation = NavigationMetrics(),
            averageSeconds = elapsed / (1000d * EditorProject.Total), byShortcut = rows,
            weakest = rows.Where(r => r.Errors != 0).OrderBy(r => r.accuracy).Take(3).Select(r => r.label),
            lesson.Headline, outcome = string.Format(lesson.Outcome, Project.Output),
            scripts = projects.Count, projects, bestStreak, Project.Output,
            advice = practiceTips.Count == 0 ? "" : practiceTips.MaxBy(pair => pair.Value).Key,
            best = Record(best), newRecord, Saved, saveError = SaveError ?? ""
        };
    }

    private string Hint()
    {
        if (Project.Complete) return "";
        if (keypadNotice) return "Выключите Num Lock и повторите нажатие";
        return ShowHint ? Project.Guidance() : "";
    }

    // The result is a receipt, not a blocking intermission. Keep it separate
    // from the active document so a paint or F7 can never restore stale input.
    private ProjectResult PreviousResult => index > 0 && Project.Solved == 0 && !startedProject ? projects[^1] : null;

    private string EditorNotice(bool preview)
    {
        // Errors have their own correction. The editor status line carries
        // unscored explanations and the last result until work resumes.
        if (preview || paused || Finished || Practice?.Done == true || Project.Wrong) return "";
        if (!string.IsNullOrWhiteSpace(Project.Feedback))
            return Project.Feedback == Project.Task ? "" : Project.Feedback;
        if (Project is CellProject || PreviousResult is not { } done) return "";
        string output = done.Output.ReplaceLineEndings(" ").Trim();
        return output.Length == 0 ? done.Title : done.Title + "  ·  " + output;
    }

    private object Receipt()
    {
        if (PreviousResult is not { } last) return null;
        var prior = projectsDeck[index - 1];
        return new
        {
            last.Title, last.Output, last.Seconds, last.Errors, last.Artifact, last.FileName,
            last.Code, last.Chart, prior.Active, files = prior.Files.Select(file => file.View),
            problems = (prior as DiagnosticProject)?.Problems
        };
    }

    internal override object State(long now) => View(now, preview: false);
    internal object WorkspacePreviewFrame() => workspacePreview ? View(0, preview: true) : null;

    private object View(long now, bool preview) => new
    {
        session, practice = Practice?.View(this, now), title = lesson.Title, lessonId = lesson.Id, lessonTitle = lesson.Title, cue = Cue(),
        progressLabel = Project is SelectionEditor ? "вставок" : "шагов",
        navigation = NavigationMetrics(), navigationTarget = (Project as NavigationTextProject)?.TargetView,
        Project.Active, files = Project.Files.Select(file => file.View), task = Project.Complete ? "Проект готов" : Project.Task,
        scriptTitle = Project.Title, scriptNumber = index + 1, scriptCount = projectsDeck.Length,
        part = Math.Min(Project.Solved + 1, EditorProject.Parts), parts = EditorProject.Parts,
        Project.Clipboard, Project.ClipboardReady, Project.Feedback, stageComplete = Project.Complete,
        output = Project.Complete ? Project.Output : "", streak, bestStreak, nextLesson,
        completedProjects = projects.Count, completedProject = Receipt(), editorNotice = EditorNotice(preview),
        Project.Objective, Project.Milestone, Project.Chart, Project.Artifact, Project.Picker, Project.Switcher,
        problems = (Project as DiagnosticProject)?.Problems,
        notebook = (Project as CellProject)?.Notebook,
        consumesEscape = Project is CellProject { ConsumesEscape: true },
        hint = Hint(), taskErrors, errors, solved = Solved, total = EditorProject.Total,
        seconds = Time(now) / 1000d, paused = paused && Practice?.Done != true,
        finished = !preview && (Finished || Practice?.Done == true), waitingForInput = !startedProject, Project.Wrong,
        report = !preview && Finished ? Report() : null
    };
}
