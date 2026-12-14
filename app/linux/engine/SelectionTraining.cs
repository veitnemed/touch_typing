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
    private readonly HashSet<string> held = new();
    private readonly object nextLesson = lesson.Next();
    private readonly EditorProject[] projectsDeck = deck;
    private int index;
    private EditorProject Project => projectsDeck[index];
    private int Solved => index * EditorProject.Parts + Project.Solved;
    private long elapsed, lastAction, projectStart;
    private int projectErrors;
    private long? runningSince;
    private bool paused, newRecord, keypadNotice, startedProject, workspacePreview;
    private bool? manualHint;
    private int taskErrors, errors, streak, bestStreak;
    private SelectionRecord best = Valid(previous) ? previous : null;
    internal override bool Paused => paused;
    internal override int PreviewIndex => Solved;
    internal override LiveSample Sample => new(Solved, errors, startedProject, runningSince.HasValue, Project.Title);
    internal override bool Finished => Solved == EditorProject.Total;

    private long Time(long now) => elapsed + (runningSince.HasValue ? Math.Max(0, now - runningSince.Value) : 0);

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
        held.Clear();
    }

    internal override void Resume(long now)
    {
        if (!paused) return;
        paused = false;
        if (startedProject && !Project.Complete) runningSince = now;
    }

    private bool ShowHint => manualHint ?? (taskErrors >= 2 || Project.Attempts >= 2);
    private bool Ctrl => held.Contains("LCtrl") || held.Contains("RCtrl");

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
            if (held.Remove(key) && key is "LCtrl" or "RCtrl" && !Ctrl)
                Track(Project.Active, Project.ReleaseControl(), now);
            return;
        }
        if (repeat && !held.Contains(key)) return;
        bool fresh = held.Add(key);
        if (KeyChord.IsModifier(key) || held.Contains("LSuper") || held.Contains("RSuper")) return;
        var stroke = new EditorKey(key, Ctrl, held.Contains("LShift") || held.Contains("RShift"),
            held.Contains("LAlt") || held.Contains("RAlt"), character);
        // A held arrow can extend a selection. Never replay a command, submit
        // a result twice, or let a held key leak across a focus boundary.
        bool repeatEdit = Project is CellProject { Editing: true } && !stroke.Ctrl &&
            (stroke.Printable.HasValue || key is "Backspace" or "Delete");
        if (!fresh && (!Project.AllowRepeat || stroke.Alt ||
            !stroke.Motion && !repeatEdit && !(key == "Backspace" && Project is FileSearchProject))) return;
        keypadNotice = Project is SelectionEditor && stroke.Control && key is "NumPad9" or "NumPad3";
        if (keypadNotice) return;
        if (key == "F1")
        {
            if (stroke.Bare)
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
        var action = Project is CellProject cell ? cell.Press(stroke, now) : Project.Press(stroke);
        if (diagnostic != null)
        {
            if (diagnostic.ProblemsFocused != problemsFocused) held.RemoveWhere(EditorKey.IsMotion);
            if (diagnostic.Activity != activity)
            {
                startedProject = true;
                runningSince ??= now;
            }
        }
        AfterInput(previousFile, before, action, now);
    }

    internal bool NotebookPointer(string action, int cell, int offset, int anchor, string id, long now)
    {
        if (paused || Finished || Project is not CellProject project) return false;
        int previous = project.Solved;
        if (!project.Pointer(action, cell, offset, anchor, id, out var result)) return false;
        AfterInput(project.Active, previous, result, now);
        return true;
    }

    private void AfterInput(int previousFile, int before, EditorAction action, long now)
    {
        Track(previousFile, action, now);
        if (before == Project.Solved) return;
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
                held.Clear();
                startedProject = false;
                index++;
            }
        }
    }

    private void Track(int previousFile, EditorAction action, long now)
    {
        // A held arrow belongs to its original editor. Repeats must not
        // collapse a selection or move the caret in the newly active file.
        if (previousFile != Project.Active && Project is not DiagnosticProject { ProblemsFocused: true })
            held.RemoveWhere(EditorKey.IsMotion);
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
    internal static object Record(SelectionRecord entry, int total = EditorProject.Total) => !Valid(entry, total) ? null : new
    {
        accuracy = Accuracy(entry.Correct, entry.Errors), entry.Errors, entry.Seconds,
        averageSeconds = entry.Seconds / total
    };

    internal override void Save(ProfileStore store, ref StudioProfile profile)
    {
        if (!Finished || Saved) return;
        var attempt = new SelectionRecord { Correct = Solved, Errors = errors, Seconds = elapsed / 1000d };
        bool improved = false;
        var updated = WriteResult(store, current => improved = lesson.Submit(current, attempt));
        SaveError = store.Error;
        if (SaveError != null) return;
        profile = updated;
        best = lesson.Best(updated);
        newRecord = improved;
        Saved = true;
    }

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
            accuracy = Accuracy(Solved, errors), errors, seconds = elapsed / 1000d,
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
    private object Receipt()
    {
        if (index == 0 || Project.Solved != 0 || startedProject) return null;
        var last = projects[^1];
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
        Project.Active, files = Project.Files.Select(file => file.View), task = Project.Complete ? "Проект готов" : Project.Task,
        scriptTitle = Project.Title, scriptNumber = index + 1, scriptCount = projectsDeck.Length,
        part = Math.Min(Project.Solved + 1, EditorProject.Parts), parts = EditorProject.Parts,
        Project.Clipboard, Project.ClipboardReady, Project.Feedback, stageComplete = Project.Complete,
        output = Project.Complete ? Project.Output : "", streak, bestStreak, nextLesson,
        completedProjects = projects.Count, completedProject = Receipt(),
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
