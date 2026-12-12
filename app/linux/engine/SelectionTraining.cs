using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// One physical press may move the caret once without finishing the objective.
// Only a fresh press may start the next objective, even if it uses the same keys.
internal sealed class SelectionTraining
{
    internal const string Title = "Выделение и переключение вкладок";
    internal const string Id = "selection-tabs";
    private sealed record Shortcut(string Modifier, string Trigger, string Title)
    {
        internal string Label => KeyChord.Family(Modifier) + " + " + Trigger;
        internal string Hint => (Modifier == "LCtrl" ? "Левый " : Modifier == "RCtrl" ? "Правый " : "") + Label;
    }

    private static readonly Dictionary<SelectionAction, Shortcut> Shortcuts = new()
    {
        [SelectionAction.Line] = new("LCtrl", "L", "Выделить строку"),
        [SelectionAction.Copy] = new("RCtrl", "C", "Скопировать"),
        [SelectionAction.Paste] = new("RCtrl", "V", "Вставить"),
        [SelectionAction.Left] = new("Shift", "Left", "Выделить влево"),
        [SelectionAction.Right] = new("Shift", "Right", "Выделить вправо"),
        [SelectionAction.Up] = new("Shift", "Up", "Выделить вверх"),
        [SelectionAction.Down] = new("Shift", "Down", "Выделить вниз"),
        [SelectionAction.Previous] = new("LCtrl", "PageUp", "Вкладка слева"),
        [SelectionAction.Next] = new("LCtrl", "PageDown", "Вкладка справа"),
        [SelectionAction.Recent] = new("RCtrl", "Tab", "Недавний файл")
    };

    private sealed class Score
    {
        internal int Tasks, Errors, Correct;
        internal long Milliseconds;
    }

    private readonly Dictionary<SelectionAction, Score> scores = Shortcuts.Keys.ToDictionary(k => k, _ => new Score());
    private readonly SelectionEditor editor;
    private readonly HashSet<string> held = new();
    private readonly string session = Guid.NewGuid().ToString("N");
    private long elapsed, lastTaskEnd;
    private long? runningSince;
    private bool paused, wrong, newRecord, keypadNotice;
    private int taskErrors, switchIndex;
    private int[] order;
    private string repeatable;
    private SelectionRecord best;
    internal bool Saved { get; private set; }
    internal string SaveError { get; private set; }
    internal bool Finished => editor.Finished;

    internal SelectionTraining(Random random, SelectionRecord previous)
    {
        editor = new SelectionEditor(random);
        best = Valid(previous) ? previous : null;
    }

    private long Time(long now) => elapsed + (runningSince.HasValue ? Math.Max(0, now - runningSince.Value) : 0);

    internal void Pause(long now)
    {
        if (Finished || paused) return;
        paused = true;
        elapsed = Time(now);
        runningSince = null;
        held.Clear();
        keypadNotice = false;
        repeatable = null;
        order = null;
    }

    internal void Resume(long now)
    {
        if (!paused) return;
        paused = false;
        if (Started) runningSince = now;
    }

    private bool Started => editor.Solved > 0 || scores.Values.Any(s => s.Correct > 0);
    private void Miss()
    {
        wrong = true;
        taskErrors++;
        scores[editor.Action].Errors++;
        order = null;
        repeatable = null;
    }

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
            if (key == repeatable || KeyChord.IsModifier(key)) repeatable = null;
            if (order != null && key == "RCtrl")
            {
                if (order[switchIndex] == editor.RecentIndex) Accept(now);
                else Miss();
                order = null;
            }
            return;
        }
        // A late auto-repeat after pause/focus loss must not restore a phantom held key.
        if (repeat && !held.Contains(key)) return;
        bool fresh = held.Add(key);
        if (!fresh && key != repeatable) return;
        if (KeyChord.IsModifier(key))
        {
            if (order != null) Miss();
            return;
        }
        Shortcut shortcut = Shortcuts[editor.Action];
        bool modifierMatches = held.Count == 2 && held.Any(k => KeyChord.Fits(shortcut.Modifier, k));
        // A keypad digit in place of its navigation legend is a keyboard
        // setup issue. Never advance on a digit or charge a fault for Num Lock.
        keypadNotice = modifierMatches && (key == "NumPad9" && editor.Action == SelectionAction.Previous ||
                                            key == "NumPad3" && editor.Action == SelectionAction.Next);
        if (keypadNotice)
        {
            wrong = false;
            return;
        }
        if (key != shortcut.Trigger || !modifierMatches)
        {
            if (fresh) Miss();
            return;
        }
        if (editor.Action == SelectionAction.Recent)
        {
            // Like Quick Open, keep the current editor until Ctrl is released.
            if (order == null)
            {
                order = [editor.Active, editor.RecentIndex, 3 - editor.Active - editor.RecentIndex];
                switchIndex = 1;
            }
            else switchIndex = (switchIndex + 1) % order.Length;
            wrong = false;
            return;
        }
        repeatable = shortcut.Modifier == "Shift" && editor.Remaining > 1 ? key : null;
        Accept(now);
    }

    private void Accept(long now)
    {
        runningSince ??= now;
        wrong = false;
        Score score = scores[editor.Action];
        score.Correct++;
        int prior = editor.Solved;
        editor.Apply();
        if (prior == editor.Solved) return;
        taskErrors = 0;
        repeatable = null;
        score.Tasks++;
        long time = Time(now);
        score.Milliseconds += time - lastTaskEnd;
        lastTaskEnd = time;
        if (Finished)
        {
            elapsed = time;
            runningSince = null;
        }
    }

    private int Correct => scores.Values.Sum(s => s.Correct);
    private int Errors => scores.Values.Sum(s => s.Errors);
    private static double Accuracy(int correct, int errors) => 100d * correct / ((double)correct + errors);
    internal static bool Valid(SelectionRecord entry) => entry != null && entry.Correct >= SelectionEditor.Total &&
        entry.Errors >= 0 && double.IsFinite(entry.Seconds) && entry.Seconds >= 0;
    internal static object Record(SelectionRecord entry) => !Valid(entry) ? null : new
    {
        accuracy = Accuracy(entry.Correct, entry.Errors), entry.Errors, entry.Seconds,
        averageSeconds = entry.Seconds / SelectionEditor.Total
    };

    internal void Save(ProfileStore store, ref StudioProfile profile)
    {
        if (!Finished || Saved) return;
        var attempt = new SelectionRecord { Correct = Correct, Errors = Errors, Seconds = elapsed / 1000d };
        bool improved = false;
        var updated = store.Update(current =>
        {
            var previous = current.SelectionBest;
            improved = !Valid(previous) || Better(attempt, previous);
            if (improved) current.SelectionBest = attempt;
        });
        SaveError = store.Error;
        if (SaveError != null) return;
        profile = updated;
        best = updated.SelectionBest;
        newRecord = improved;
        Saved = true;
    }

    private static bool Better(SelectionRecord attempt, SelectionRecord previous)
    {
        // Compare unrounded accuracy first. A shorter run only wins a tie.
        long penalty = (long)attempt.Errors * previous.Correct - (long)previous.Errors * attempt.Correct;
        return penalty < 0 || penalty == 0 && attempt.Seconds < previous.Seconds;
    }

    private object Report()
    {
        var rows = scores.Select(pair => new
        {
            Shortcuts[pair.Key].Label, Shortcuts[pair.Key].Title,
            pair.Value.Tasks, pair.Value.Errors, accuracy = Accuracy(pair.Value.Correct, pair.Value.Errors),
            averageSeconds = pair.Value.Milliseconds / (1000d * pair.Value.Tasks)
        }).ToArray();
        return new
        {
            accuracy = Accuracy(Correct, Errors), errors = Errors, seconds = elapsed / 1000d,
            averageSeconds = elapsed / (1000d * SelectionEditor.Total), byShortcut = rows,
            weakest = rows.Where(r => r.Errors != 0).OrderBy(r => r.accuracy).ThenByDescending(r => r.Errors)
                .Take(3).Select(r => r.Label),
            best = Record(best), newRecord, Saved, saveError = SaveError ?? ""
        };
    }

    private string Hint()
    {
        if (Finished) return "";
        if (keypadNotice) return "Выключите Num Lock и повторите нажатие";
        if (taskErrors < 2) return "";
        string hint = Shortcuts[editor.Action].Hint;
        return editor.Action switch
        {
            SelectionAction.Previous => hint + "  ·  9 на цифровом блоке при выключенном Num Lock",
            SelectionAction.Next => hint + "  ·  3 на цифровом блоке при выключенном Num Lock",
            _ => hint
        };
    }

    internal object State(long now) => new
    {
        session, Title, editor.Active, editor.Files, task = editor.Task,
        hint = Hint(), taskErrors, errors = Errors,
        editor.Solved, total = SelectionEditor.Total, seconds = Time(now) / 1000d, paused, Finished,
        waitingForInput = !Started, wrong,
        switcher = order == null ? null : new { order, selected = order[switchIndex] },
        report = Finished ? Report() : null
    };
}
