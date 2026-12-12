using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed class SelectionTraining
{
    internal const string Title = "Выделение и переключение вкладок";
    internal const string Id = "selection-tabs";

    private sealed class Score(string title)
    {
        internal readonly string Title = title;
        internal int Tasks, Errors;
        internal long Milliseconds;
    }

    private readonly Dictionary<string, Score> scores = new();
    private sealed record ProjectResult(string Title, string Output, int Errors, double Seconds);
    private readonly List<ProjectResult> projects = new();
    private readonly Dictionary<string, int> practiceTips = new();
    private readonly SelectionEditor editor;
    private readonly HashSet<string> held = new();
    private readonly string session = Guid.NewGuid().ToString("N");
    private long elapsed, lastAction, projectStart;
    private int projectErrors;
    private long? runningSince;
    private bool paused, newRecord, keypadNotice, started;
    private bool? manualHint;
    private int taskErrors, errors, streak, bestStreak;
    private int? switchTo;
    private SelectionRecord best;
    internal bool Saved { get; private set; }
    internal string SaveError { get; private set; }
    internal bool Finished => editor.Finished;

    internal SelectionTraining(AssemblyScript[] scripts, SelectionRecord previous)
    {
        editor = new SelectionEditor(scripts);
        best = Valid(previous) ? previous : null;
    }

    private long Time(long now) => elapsed + (runningSince.HasValue ? Math.Max(0, now - runningSince.Value) : 0);

    private void Freeze(long now)
    {
        elapsed = Time(now);
        runningSince = null;
        switchTo = null;
        keypadNotice = false;
    }

    internal void Pause(long now)
    {
        if (Finished || paused) return;
        paused = true;
        Freeze(now);
        held.Clear();
    }

    internal void Resume(long now)
    {
        if (!paused) return;
        paused = false;
        if (started && !editor.StageComplete) runningSince = now;
    }

    private bool ShowHint => manualHint ?? (taskErrors >= 2 || editor.Attempts >= 2);
    private bool Ctrl => held.Contains("LCtrl") || held.Contains("RCtrl");
    private bool Shift => held.Contains("LShift") || held.Contains("RShift");

    internal void Key(string key, bool pressed, bool repeat, long now)
    {
        if (paused || Finished || string.IsNullOrEmpty(key)) return;
        if (key == "NumLock")
        {
            if (pressed) keypadNotice = false;
            return;
        }
        if (!pressed)
        {
            if (!held.Remove(key)) return;
            if (switchTo.HasValue && !Ctrl)
            {
                if (switchTo.Value != editor.Active) ChangeTab("Ctrl + Tab", now);
                switchTo = null;
            }
            return;
        }
        // A late auto-repeat after pause/focus loss must not restore a phantom held key.
        if (repeat && !held.Contains(key)) return;
        bool fresh = held.Add(key);
        bool movement = key is "Left" or "Right" or "Up" or "Down" or "Home" or "End";
        if (KeyChord.IsModifier(key) || !fresh && !movement) return;
        if (held.Any(k => KeyChord.Family(k) is "Alt" or "Super")) return;
        if (editor.StageComplete)
        {
            if (!Ctrl && !Shift && key is "Enter" or "NumEnter") editor.Continue();
            return;
        }
        bool ctrl = Ctrl, shift = Shift;
        if (ctrl && key == "Tab")
        {
            // With two files, both MRU directions alternate between the same
            // two entries. Releasing Ctrl on the current file cancels the switch.
            switchTo = 1 - (switchTo ?? editor.Active);
            keypadNotice = false;
            return;
        }
        if (switchTo.HasValue) return;
        keypadNotice = ctrl && !shift && key is "NumPad9" or "NumPad3";
        if (keypadNotice) return;
        if (key == "F1" && !ctrl && !shift)
        {
            manualHint = !ShowHint;
            return;
        }
        if (movement)
        {
            if (ctrl && key is "Up" or "Down") return;
            editor.Navigate();
            editor.Current.Move(key, ctrl, shift);
            string label = (ctrl ? "Ctrl + " : "") + (shift ? "Shift + " : "") + key;
            Track(label, shift ? "Выделение" : "Навигация", now);
            return;
        }
        if (!ctrl || shift) return;
        switch (key)
        {
            case "PageUp":
            case "PageDown":
                ChangeTab("Ctrl + " + key, now);
                break;
            case "L":
                editor.Navigate();
                editor.Current.SelectLine();
                Track("Ctrl + L", "Выделить строку", now);
                break;
            case "C":
                if (editor.Copy()) Track("Ctrl + C", "Скопировать", now);
                break;
            case "V":
                if (editor.Paste())
                {
                    Track("Ctrl + V", "Вставить", now);
                    if (taskErrors == 0) bestStreak = Math.Max(bestStreak, ++streak);
                    taskErrors = 0;
                    manualHint = null;
                    if (editor.StageComplete)
                    {
                        Freeze(now);
                        projects.Add(new(editor.ScriptTitle, editor.Output, projectErrors, (elapsed - projectStart) / 1000d));
                        projectStart = elapsed;
                        projectErrors = 0;
                    }
                }
                else if (editor.Wrong)
                {
                    errors++;
                    projectErrors++;
                    taskErrors++;
                    string tip = editor.PracticeTip;
                    practiceTips[tip] = practiceTips.GetValueOrDefault(tip) + 1;
                    streak = 0;
                    if (taskErrors == 2) manualHint = null;
                    Track("Ctrl + V", "Вставить", now, error: true);
                }
                break;
        }
    }

    private void ChangeTab(string label, long now)
    {
        editor.Switch();
        Track(label, "Сменить файл", now);
    }

    private void Track(string label, string title, long now, bool error = false)
    {
        started = true;
        runningSince ??= now;
        long time = Time(now);
        if (!scores.TryGetValue(label, out var score)) scores.Add(label, score = new(title));
        score.Milliseconds += time - lastAction;
        score.Tasks++;
        if (error) score.Errors++;
        lastAction = time;
    }

    // Accuracy is based only on submitted pieces, never on the number of
    // navigation keys. A longer route cannot pad or damage the record.
    private static double Accuracy(int correct, int errors) => 100d * correct / ((double)correct + errors);
    internal static bool Valid(SelectionRecord entry) => entry != null && entry.Correct == SelectionEditor.Total &&
        entry.Errors >= 0 && double.IsFinite(entry.Seconds) && entry.Seconds >= 0;
    internal static object Record(SelectionRecord entry) => !Valid(entry) ? null : new
    {
        accuracy = Accuracy(entry.Correct, entry.Errors), entry.Errors, entry.Seconds,
        averageSeconds = entry.Seconds / SelectionEditor.Total
    };

    internal void Save(ProfileStore store, ref StudioProfile profile)
    {
        if (!Finished || Saved) return;
        var attempt = new SelectionRecord { Correct = editor.Solved, Errors = errors, Seconds = elapsed / 1000d };
        bool improved = false;
        var updated = store.Update(current =>
        {
            var previous = current.AssemblyBest;
            improved = !Valid(previous) || attempt.Errors < previous.Errors ||
                attempt.Errors == previous.Errors && attempt.Seconds < previous.Seconds;
            if (improved) current.AssemblyBest = attempt;
        });
        SaveError = store.Error;
        if (SaveError != null) return;
        profile = updated;
        best = updated.AssemblyBest;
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
            accuracy = Accuracy(editor.Solved, errors), errors, seconds = elapsed / 1000d,
            averageSeconds = elapsed / (1000d * SelectionEditor.Total), byShortcut = rows,
            weakest = rows.Where(r => r.Errors != 0).OrderBy(r => r.accuracy).Take(3).Select(r => r.label),
            scripts = projects.Count, projects, bestStreak, editor.Output,
            advice = practiceTips.Count == 0 ? "" : practiceTips.MaxBy(pair => pair.Value).Key,
            best = Record(best), newRecord, Saved, saveError = SaveError ?? ""
        };
    }

    private string Hint()
    {
        if (Finished) return "";
        if (keypadNotice) return "Выключите Num Lock и повторите нажатие";
        return editor.StageComplete || ShowHint ? editor.Guidance() : "";
    }

    internal object State(long now) => new
    {
        session, Title, editor.Active, editor.Files, task = editor.Task,
        editor.ScriptTitle, editor.ScriptNumber, scriptCount = SelectionEditor.ScriptCount,
        editor.Part, parts = SelectionEditor.Parts, editor.Clipboard, editor.ClipboardReady,
        editor.Feedback, editor.StageComplete, editor.Output, streak, bestStreak,
        hint = Hint(), taskErrors, errors,
        editor.Solved, total = SelectionEditor.Total, seconds = Time(now) / 1000d, paused, Finished,
        waitingForInput = !started, editor.Wrong,
        switcher = switchTo.HasValue ? new { order = new[] { editor.Active, 1 - editor.Active }, selected = switchTo.Value } : null,
        report = Finished ? Report() : null
    };
}
