using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed record FieldTab(string Title, string Path, string Kind);

internal sealed record FieldFrame(string Task, string Feedback, string Hint, bool Failed, FieldTab[] Tabs,
    int Active, string Heading, string[] Columns, List<string[]> Rows, int Cursor = -1, int Anchor = -1,
    string Field = "", string Input = "", int Caret = 0, string Clipboard = "", string[] Switcher = null,
    int Preview = -1, string Prompt = "", string[] History = null, int InputAnchor = -1,
    int HistoryOffset = 0, object Notebook = null, bool Detail = false, bool Bookmarked = false);

// Timing, repeat suppression and record writes must agree across both desktop
// frontends and across the terminal and multi-window workspaces.
internal abstract class FieldSession(FieldEntry entry, bool windows) : EditorSession
{
    internal bool? ChapterReplay => entry.Story?.Replay;
    private readonly HashSet<string> held = [];
    private readonly EditorLesson score = entry.ScoreKey(windows);
    private bool paused, started, newRecord, pauseAfterInteraction;
    private long elapsed, since;
    protected int Errors { get; set; }
    protected long InputTime { get; private set; }
    protected int Total => score.Steps;
    protected string Title => score.Title;
    protected abstract int Solved { get; }
    protected abstract FieldFrame Frame();
    protected abstract LiveCue Cue();
    protected LiveCue BuildCue(int phase, int count, string label, string focus) =>
        LiveCue.For(entry.Id, phase, count, label, focus, entry.Skill);
    protected abstract bool Input(EditorKey key);
    protected abstract object Scene(FieldFrame frame);
    protected virtual object Coach => null;
    protected virtual bool ConsumesEscape => false;
    protected virtual string WindowFallback => "";
    protected virtual bool Point(JsonElement message) => false;
    protected virtual bool DesktopKey(EditorKey key) => false;
    protected virtual bool ToggleLauncher() => false;
    private bool launcherPending;
    protected bool Shift => held.Contains("LShift") || held.Contains("RShift");
    private bool Super => held.Contains("LSuper") || held.Contains("RSuper");
    protected virtual bool Released() => false;
    protected virtual bool RepeatText(EditorKey key) => false;
    protected virtual void CancelSwitch() { }
    protected bool Ctrl => held.Contains("LCtrl") || held.Contains("RCtrl");
    protected bool Alt => held.Contains("LAlt") || held.Contains("RAlt");
    internal override bool Paused => paused;
    internal override int PreviewIndex => Solved;
    protected abstract string Outcome { get; }
    internal override LiveSample Sample => new(Solved, Errors, started, started && !paused && !Finished, Finished ? Outcome : "");
    internal override bool Finished => Solved == Total;
    protected long Time(long now) => elapsed + (started && !paused && !Finished ? Math.Max(0, now - since) : 0);

    internal override void Key(string key, bool pressed, bool repeat, long now, string character = null)
    {
        if (paused || Finished || string.IsNullOrEmpty(key)) return;

        if (!pressed)
        {
            if (!held.Remove(key)) return;
            if (key is "LSuper" or "RSuper" && launcherPending && !Super)
            {
                launcherPending = false;
                ToggleLauncher();
            }
            if (Released()) RecordAction(now);
            return;
        }
        if (repeat && !held.Contains(key)) return;
        bool fresh = held.Add(key);
        if (fresh && key is "LSuper" or "RSuper") launcherPending = held.Count == 1;
        else if (fresh) launcherPending = false;
        if (KeyChord.IsModifier(key) || key is "NumLock" or "CapsLock" or "ScrollLock") return;
        var k = new EditorKey(key, Ctrl, Shift, Alt, character);
        if (!fresh && (!RepeatText(k) && !k.Motion && key is not ("Delete" or "Backspace") || k.Ctrl || k.Alt)) return;
        InputTime = now;
        CompleteInteraction(Super ? fresh && DesktopKey(k) : Input(k), now);
    }

    internal void Pointer(JsonElement message, long now)
    {
        if (paused || Finished || !message.TryGetProperty("session", out var id) ||
            id.ValueKind != JsonValueKind.String || id.GetString() != session) return;
        CompleteInteraction(Point(message), now);
    }

    protected void RequestPause() => pauseAfterInteraction = true;

    private void CompleteInteraction(bool record, long now)
    {
        if (record) RecordAction(now);
        if (!pauseAfterInteraction) return;
        pauseAfterInteraction = false;
        Pause(now);
    }

    private void RecordAction(long now)
    {
        if (!started)
        {
            since = now;
            started = true;
        }
        if (Finished)
        {
            elapsed += Math.Max(0, now - since);
            held.Clear();
        }
    }

    internal override void Pause(long now)
    {
        if (paused || Finished) return;
        elapsed = Time(now);
        paused = true;
        launcherPending = false;
        held.Clear();
        CancelSwitch();
    }

    internal override void Resume(long now)
    {
        if (!paused) return;
        since = now;
        paused = false;
    }

    internal override void Save(ProfileStore store, ref StudioProfile profile)
    {
        if (!Finished || Saved) return;
        var attempt = new SelectionRecord { Correct = Total, Errors = Errors, Seconds = elapsed / 1000d };
        bool improved = false;
        var updated = WriteResult(store, current =>
        {
            improved = score.Submit(current, attempt);
            entry.Story?.Record(current);
        });
        SaveError = store.Error;
        if (SaveError != null) return;
        profile = updated;
        entry.Story?.Refresh(updated);
        newRecord = improved;
        Saved = true;
    }

    internal override object State(long now) => WorkspaceFrame(now, false);

    internal object WorkspaceFrame(long now, bool demonstration)
    {
        var f = Frame();
        return new
        {
            session, lessonId = entry.Id, lessonTitle = score.Title, entry.App, windows, cue = Cue(),
            story = entry.Story?.View(),
            solved = Solved, total = Total, errors = Errors, seconds = Time(now) / 1000d,
            accuracy = !demonstration && Finished ? SelectionTraining.Accuracy(Solved, Errors) : (double?)null,
            waitingForInput = !started, paused = paused && Practice?.Done != true,
            finished = !demonstration && (Finished || Practice?.Done == true), practice = Practice?.View(this, now), Saved, SaveError, newRecord,
            f.Task, f.Feedback, f.Hint, f.Failed, f.Tabs, f.Active, f.Heading, f.Columns, f.Rows,
            f.Cursor, f.Anchor, f.Field, f.Input, f.Caret, f.InputAnchor, f.Clipboard,
            coach = Coach, following = this is FieldConsole console && console.Following, scene = Scene(f), windowFallback = WindowFallback, consumesEscape = !Finished && ConsumesEscape,
            f.Switcher, f.Preview, f.Prompt, history = f.History ?? [], f.HistoryOffset, f.Notebook, f.Detail, f.Bookmarked
        };
    }
}

internal sealed partial class FieldConsole(FieldEntry entry, bool windows, Random random, int variant) : FieldSession(entry, windows)
{
    private sealed record MenuRow(string Action, string Label, string Shortcut = "", bool Enabled = true)
    {
        internal bool Separator => Action.Length == 0;
    }

    private static readonly MenuRow Separator = new("", "", Enabled: false);
    private readonly bool basics = entry.Basics;
    private readonly FieldTerminal shell = new(entry, windows, random, variant);
    internal string InputLayout { get => shell.InputLayout; set => shell.InputLayout = value; }
    private readonly FieldTab[] tabs = [new(windows ? "Windows PowerShell" : "Bash",
        windows ? "Windows Terminal" : "Терминал", "terminal")];
    private int historyOffset, zoom, menuIndex = -1;
    private long? nextWatchEvent;
    internal bool Following => shell.Following;

    private void AdvanceWatch(long now)
    {
        if (!Following)
        {
            nextWatchEvent = null;
            return;
        }
        if (Paused) return;
        long active = Time(now);
        nextWatchEvent ??= active + 800;
        while (active >= nextWatchEvent)
        {
            if (!shell.AppendWatchEvent()) { nextWatchEvent = long.MaxValue; break; }
            nextWatchEvent += 800;
        }
    }

    internal override object State(long now)
    {
        AdvanceWatch(now);
        return base.State(now);
    }

    internal override void Key(string key, bool pressed, bool repeat, long now, string character = null)
    {
        AdvanceWatch(now);
        base.Key(key, pressed, repeat, now, character);
        AdvanceWatch(now);
    }

    internal override void Pause(long now)
    {
        AdvanceWatch(now);
        base.Pause(now);
    }

    internal override void Resume(long now)
    {
        base.Resume(now);
        AdvanceWatch(now);
    }
    private bool MenuOpen => menuIndex >= 0;

    protected override int Solved => shell.Solved;
    protected override string Outcome => shell.Task;
    protected override LiveCue Cue() => BuildCue(shell.Phase, shell.Phases, shell.PhaseLabel, shell.Focus);
    protected override object Coach => shell.Coach;
    protected override bool ConsumesEscape => MenuOpen || shell.ConsumesEscape;
    protected override void CancelSwitch() => menuIndex = -1;

    private MenuRow[] MenuRows() =>
    [
        new("copy", "Копировать", "Ctrl+Shift+C", shell.CanCopy),
        new("paste", "Вставить", "Ctrl+Shift+V", shell.CanPaste),
        Separator,
        new("history", "Поиск по истории", "Ctrl+R"),
        new("clear", "Очистить экран", "Ctrl+L"),
        Separator,
        new("zoom-in", "Увеличить масштаб", "Ctrl++", zoom < 1),
        new("zoom-out", "Уменьшить масштаб", "Ctrl+−", zoom > -1),
        new("zoom-reset", "Обычный масштаб", "Ctrl+0", zoom != 0),
        Separator,
        new("hint", "Подсказка к заданию", "F1")
    ];

    protected override object Scene(FieldFrame f) => shell.Scene(historyOffset, new
    {
        title = shell.WindowTitle, menu = MenuOpen, index = menuIndex, zoom, maximized = shell.Maximized,
        rows = Array.ConvertAll(MenuRows(), row => new { row.Label, row.Shortcut, row.Enabled, row.Separator })
    });

    protected override bool Point(JsonElement message)
    {
        string Read(string name) => message.TryGetProperty(name, out var item) &&
            item.ValueKind == JsonValueKind.String ? item.GetString() : "";
        string target = Read("windowId");
        if (Read("source") != "terminal" || target != "" && target != shell.WindowId) return false;
        string action = Read("action"), id = Read("id");
        if (action == "option")
            return int.TryParse(id, out int index) && ChooseMenuRow(index, pointer: true);
        if (id.Length == 0) WindowAction(action);
        return false;
    }

    protected override bool Input(EditorKey key)
    {
        if (key.Bare && key.Key == "F10") { WindowAction("menu"); return false; }
        string scale = ZoomShortcut(key);
        if (scale.Length > 0) { WindowAction(scale); return false; }
        if (MenuOpen)
        {
            if (!key.Bare) return false;
            if (key.Enter) return ChooseMenuRow(menuIndex);
            if (key.Key == "Esc") WindowAction("dismiss");
            if (key.Key is "Up" or "Down") MoveMenu(key.Key == "Up" ? -1 : 1);
            return false;
        }
        if (key.Shift && !key.Ctrl && !key.Alt && key.Key is "PageUp" or "PageDown")
        {
            historyOffset = Math.Clamp(historyOffset + (key.Key == "PageUp" ? 5 : -5),
                0, Math.Max(0, shell.History.Length - 1));
            return false;
        }
        return ShellKey(key);
    }

    private bool ShellKey(EditorKey key)
    {
        if (key.Key != "F1") historyOffset = 0;
        string previous = shell.Input;
        int previousSolved = Solved;
        int observations = shell.ObservationCount;
        bool retryAlreadyRevealed = shell.RevealedRetryExample;
        string previousHint = key.Bare && key.Key == "F1" ? shell.Hint : null;
        bool submit = !shell.Choosing && key.Enter && key.Bare;
        if (submit && !basics && Practice?.Adaptation != null)
            Practice.TerminalAttempt(shell.SkillTarget(material, adaptive: true, submission: previous));
        var used = shell.ApplyKey(key);
        if (previousHint != null && shell.HintRevealed && shell.Hint != previousHint) Practice?.Assisted();
        if (submit)
        {
            if (shell.Failed || shell.ResultRejected) Errors++;
            else if (Practice != null && (previousSolved < Solved || observations < shell.ObservationCount))
            {
                var components = LiveSkillMap.ShellOperations(previous, shell.IsWindows, shell.SkippedStages).ToArray();
                var primary = LiveSkillMap.Shell(previous, shell.IsWindows);
                if (shell.SkippedStages != 0 && components.Length > 0 && !components.Contains(primary))
                    primary = components[^1];
                Practice.Submitted(primary);
                if (!basics) Practice.CheckTerminalGoal(shell);
                if ((used & TerminalReuse.Source.History) != 0)
                    Practice.Used(new("shell-history", "Повтор команды из истории"));
                if ((used & TerminalReuse.Source.Completion) != 0)
                    Practice.Used(new("shell-complete", "Дополнение команды или пути"));
                foreach (var component in components)
                    Practice.Used(component);
            }
            else if (!retryAlreadyRevealed && shell.RevealedRetryExample) Practice?.Assisted(PracticeAid.Example);
        }
        if (basics && previousSolved == Solved && string.IsNullOrWhiteSpace(previous) && string.IsNullOrWhiteSpace(shell.Input))
            return false;
        return previousSolved != Solved || previous != shell.Input || submit && !shell.Failed && previous.Length > 0;
    }

    private static string ZoomShortcut(EditorKey key) => !key.Ctrl || key.Alt ? "" : key.Key switch
    {
        "=" or "+" or "NumAdd" => "zoom-in",
        "-" or "−" or "NumSubtract" => "zoom-out",
        "0" or "NumPad0" => "zoom-reset",
        _ => ""
    };

    private void WindowAction(string action)
    {
        switch (action)
        {
            case "menu": menuIndex = MenuOpen ? -1 : Array.FindIndex(MenuRows(), row => row.Enabled); return;
            case "dismiss": break;
            case "zoom-in": zoom = Math.Min(1, zoom + 1); break;
            case "zoom-out": zoom = Math.Max(-1, zoom - 1); break;
            case "zoom-reset": zoom = 0; break;
            case "maximize": shell.ToggleMaximized(); break;
            case "close" or "minimize": RequestPause(); break;
            default: return;
        }
        menuIndex = -1;
    }

    private void MoveMenu(int direction)
    {
        var rows = MenuRows();
        do { menuIndex = (menuIndex + direction + rows.Length) % rows.Length; }
        while (!rows[menuIndex].Enabled);
    }

    private bool ChooseMenuRow(int index, bool pointer = false)
    {
        if (!MenuOpen) return false;
        var rows = MenuRows();
        if ((uint)index >= (uint)rows.Length || !rows[index].Enabled) return false;
        menuIndex = -1;
        var key = rows[index].Action switch
        {
            "copy" => new EditorKey("C", true, true, false),
            "paste" => new EditorKey("V", true, true, false),
            "history" => new EditorKey("R", true, false, false),
            "clear" => new EditorKey("L", true, false, false),
            "hint" => new EditorKey("F1", false, false, false),
            _ => default
        };
        if (key.Key == null)
        {
            WindowAction(rows[index].Action);
            return false;
        }
        var before = (shell.Input, shell.Clipboard, shell.SearchingHistory);
        bool changed = ShellKey(key);
        if (pointer && before != (shell.Input, shell.Clipboard, shell.SearchingHistory)) Practice?.Assisted(PracticeAid.Pointer);
        return changed;
    }

    protected override FieldFrame Frame()
    {
        shell.Recall = Practice?.Recall == true;
        return new(shell.Task, shell.Feedback, shell.Hint, shell.Failed,
            tabs, 0, Title, [], [], Field: "terminal", Input: shell.Input, Caret: shell.Caret,
            Clipboard: shell.Clipboard, Prompt: shell.Prompt, History: shell.History,
            InputAnchor: shell.Anchor, HistoryOffset: historyOffset);
    }
}
