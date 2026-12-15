using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    private sealed record Mission(string Title, string Description, Action<FieldTerminal, Random> Build);
    private sealed record Goal(int Phase, string Focus, string Task, string Result, Func<bool> Check, bool? Directory,
        Func<bool> InvalidResult, string Correction, string PreviewPath = null);

    private static readonly Mission[] Missions =
    [
        new("Журнал: нужные строки", "Из списка выдачи выберите принятую запись и соберите короткую сводку.", (terminal, random) => terminal.ReceivedInventory(random)),
        new("Журнал в реальном времени", "Дождитесь отметки о выдаче, остановите чтение и сохраните точную выдержку.", (terminal, random) => terminal.Timing(random)),
        new("Перенос по метке", "Найдите по журналу рабочий экземпляр и подготовьте его к повторной проверке.", (terminal, random) => terminal.SelectInspection(random)),
        new("Выбор верной версии", "Найдите в описи проверенную записку и обновите рабочую копию.", (terminal, random) => terminal.Restore(random)),
        new("Список без повторов", "Соберите список подтверждённых участников без повторов.", (terminal, random) => terminal.UniqueRoster(random)),
        new("Сверка двух журналов", "Найдите, какую заявку подтвердили, и сохраните исходный обмен.", (terminal, random) => terminal.MatchRequests(random)),
        new("Очередь печати", "Снимите отозванные листы и соберите нужные материалы для печати.", (terminal, random) => terminal.Drafts(random)),
        new("Сводка и квитанция", "Соедините опись и квитанцию, чтобы коллега мог проверить комплект.", (terminal, random) => terminal.Depot(random)),
        new("Путь отправления", "Проследите по накладной, где осталось отправление.", (terminal, random) => terminal.LocateParcel(random)),
        new("Поиск во вложенных папках", "Найдите набор по ярлыку и проверьте готовую копию.", (terminal, random) => terminal.FindLabeledKit(random))
    ];

    internal static (string Title, string Description, int Total)[] Catalog() =>
        Missions.Select(mission =>
        {
            // Derive the card's total from the same plan the player uses.
            var card = new FieldTerminal(mission, windows: false, new Random(0));
            return (mission.Title, mission.Description, card.goals.Count);
        }).ToArray();

    private readonly VirtualTerminal shell;
    private readonly LabScene scene;
    private readonly List<Goal> goals = [];
    private readonly List<string> phases = [];
    private readonly bool windows;
    private readonly bool compactPowerShell;
    private readonly int material;
    private readonly TerminalCourse course;
    private string brief = "", conclusion = "";
    private bool showHint;
    private const int InputLimit = 1024;

    internal FieldTerminal(FieldEntry entry, bool windows, Random random, int variant)
        : this(windows)
    {
        if (entry.Basics)
        {
            course = new TerminalCourse(entry.Index, variant, shell);
            scene = new LabScene(shell);
            return;
        }
        material = variant;
        compactPowerShell = windows && entry.Story != null;
        if (entry.Story != null) NightLine(entry.Story, random);
        else Missions[entry.Index].Build(this, random);
        scene = new LabScene(shell);
        Brief();
    }

    private FieldTerminal(bool windows)
    {
        this.windows = windows;
        shell = VirtualTerminal.NewFieldWorkspace(windows);
    }

    private FieldTerminal(Mission mission, bool windows, Random random) : this(windows) =>
        mission.Build(this, random);

    private Goal CurrentGoal => goals.Find(goal => !goal.Check());
    internal string Prompt => shell.FieldPrompt;
    internal string[] History => shell.History;
    internal int Solved => course?.Solved ?? goals.Count(goal => goal.Check());
    internal int Phase => course?.Phase ?? CurrentGoal?.Phase ?? phases.Count;
    internal int Phases => course?.Phases ?? phases.Count;
    internal string PhaseLabel => course?.PhaseLabel ?? phases[Phase - 1];
    internal string Focus => Away ? "~/station" : course?.Focus ?? CurrentGoal?.Focus ?? "";
    internal object Coach => course?.Coach(showHint, Recall);
    internal bool Recall { get; set; }
    internal bool RevealedRetryExample => course?.RevealedRetryExample == true;
    internal string Task => course?.Task ?? CurrentGoal?.Task ?? conclusion;
    internal string Hint => course != null ? course.Hint(showHint) : CurrentGoal == null ? ""
        : !showHint ? (Recall ? "" : "F1 — подсказка · F7 — показ · Tab — дополнение")
        : GuideHint();
    internal bool HintRevealed => showHint && Hint.Length > 0;
    internal string Feedback { get; private set; } = "";
    internal bool Failed { get; private set; }
    internal bool ResultRejected { get; private set; }
    internal bool Following => shell.FollowingLog;
    internal bool AppendWatchEvent() => shell.AppendLogFeedLine();

    internal bool WatchMarkerArrived => shell.LogIncidentArrived;
    internal string Input => scene.TerminalInput;
    internal int Caret => scene.Active.Cursor;
    internal int Anchor => scene.Active.Anchor;
    internal bool Recalled => scene.CanHistoryDown;
    internal bool Matching => scene.CanExecuteHistoryMatch;
    internal bool SearchingHistory => scene.Active.Focus == "reverse-search";
    internal bool ConsumesEscape => SearchingHistory || Input.Length > 0 || scene.Active.Completion != null;

    internal string WindowId => scene.ActiveWindow;
    internal string WindowTitle => shell.FieldTitle;
    internal bool Maximized => scene.Active.State == "maximized";
    internal string Clipboard => scene.Clipboard;
    internal bool CanCopy => !SearchingHistory && Anchor != Caret;
    internal bool CanPaste => !SearchingHistory && Clipboard.Length > 0 && scene.FieldCanInsert(Clipboard, InputLimit);

    internal void ToggleMaximized() => scene.Apply(Maximized ? "restore" : "maximize");
    internal string InputLayout
    {
        get => scene.Layout;
        set { if (value is "RU" or "EN") scene.Layout = value; }
    }

    internal object Scene(int historyOffset, object terminalWindow) =>
        scene.FieldTerminalSnapshot(historyOffset, terminalWindow);

    internal void Key(EditorKey key)
    {
        if (course?.Finished ?? (Solved == goals.Count)) return;
        Failed = false;
        ResultRejected = false;
        var window = scene.Active;
        bool prefixHistory = windows && key.Key == "F8" && !key.Ctrl && !key.Alt;
        if (windows && !prefixHistory) scene.EndFieldPrefixHistory();
        if (key.Bare && key.Key == "F1") { showHint = !showHint; return; }
        if (Choosing && MenuKey(key)) return;
        bool hadCompletion = window.Completion != null;
        if (key.Key != "Tab") window.Completion = null;
        if (Following)
        {
            if (key.Control && key.Key == "C") StopWatching();
            return;
        }
        if (key.Control && key.Key == "R") { scene.Apply("terminal-search"); return; }
        if (key.Control && key.Key == "L") { shell.FieldClear(); scene.Version++; return; }
        if (SearchingHistory)
        {
            SearchKey(key);
            return;
        }

        if (windows && key.Control && key.Key == "Space")
        {
            BeginCompletionMenu();
            return;
        }
        if (prefixHistory)
        {
            RecallLine(() => scene.FieldPrefixHistory(key.Shift));
            return;
        }

        if (windows && key.Ctrl && !key.Alt && key.Key is "Left" or "Right")
        {
            scene.MoveFieldPowerShellWord(left: key.Key == "Left", extend: key.Shift);
            return;
        }

        if (!windows && (key.Alt && !key.Ctrl && key.Key is "Right" or "F" ||
            key.Ctrl && !key.Alt && key.Key == "Right"))
        {
            scene.FieldForwardWord(key.Shift);
            return;
        }

        if (key.Alt)
        {
            if (!key.Ctrl && key.Key is "Left" or "Right" or "B" or "F")
                scene.Text(key.Key is "Left" or "B" ? "Left" : "Right", "",
                    extend: key.Shift, word: true);
            return;
        }

        if (key.Ctrl && key.Shift)
        {
            if (key.Key == "C") { scene.Apply("terminal-copy"); return; }
            if (key.Key == "V") { EditLine(() => scene.FieldPaste("paste", InputLimit)); return; }
        }
        if (key.Control)
        {
            if (key.Key == "C")
            {
                if (windows && CanCopy) scene.Apply("terminal-copy");
                else CancelLine(interrupt: true);
                return;
            }
            if (windows && key.Key == "X" && CanCopy)
            {
                scene.Apply("terminal-copy");
                EditLine(() => scene.Text("Backspace", ""));
                return;
            }
            if (windows && key.Key == "V") { EditLine(() => scene.FieldPaste("paste", InputLimit)); return; }
            if (windows && key.Key is "Z" or "Y") { RestoreLineEdit(redo: key.Key == "Y"); return; }
            if (windows && key.Key == "A") { window.Select(0, Input.Length); scene.Version++; return; }
            if (!windows && ReadlineKey(key.Key)) return;
        }

        switch (key.Key)
        {
            case "Up" or "Down" when key.Bare: RecallLine(() => scene.Text(key.Key, "")); return;
            case "Tab" when !key.Ctrl: EditLine(() => scene.CompleteFieldTerminal(key.Shift, InputLimit), completion: true); return;
            case "Esc" when key.Bare:
                if (hadCompletion && !windows) scene.Version++;
                else if (Input.Length > 0) CancelLine(interrupt: false);
                return;
            case "Left" or "Right" or "Home" or "End":
                scene.Text(key.Key, "", extend: key.Shift, word: key.Ctrl); return;
            case "Backspace" or "Delete":
                if (key.Ctrl) EditLine(() => scene.FieldEraseWord(key.Key == "Backspace", kill: false));
                else EditLine(() => scene.Text(key.Key, ""));
                return;
        }
        if (key.Enter && key.Bare) { Submit(); return; }
        if (key.Printable is char c && Input.Length - (window.End - window.Start) < InputLimit)
            EditLine(() => scene.Text(key.Key, c.ToString()));
    }

    private bool ReadlineKey(string key)
    {
        switch (key)
        {
            case "P": return scene.Apply("terminal-history-up");
            case "N": return scene.Apply("terminal-history-down");
            case "F": return scene.Text("Right", "");
            case "B": return scene.Text("Left", "");
            case "A": return scene.Apply("terminal-home");
            case "E": return scene.Apply("terminal-end");
            case "U": return scene.Apply("terminal-erase");
            case "K": return scene.Apply("terminal-kill");
            case "W": scene.FieldEraseWord(left: true, kill: true); return true;
            case "Y": scene.FieldPaste("terminal-yank", InputLimit); return true;
            default: return false;
        }
    }

    private void SearchKey(EditorKey key)
    {
        if (key.Enter && key.Bare && scene.CanExecuteHistoryMatch)
        {
            scene.Text("Right", "");
            Submit();
        }
        else if (key.Control && (key.Key == "C" || !windows && key.Key == "G"))
        {
            scene.Text("Esc", "");
            if (windows) CancelLine(interrupt: true);
        }
        else if (windows && key.Bare && Matching && key.Key is "Esc" or "Left" or "Right")
        {
            scene.AcceptFieldHistoryMatch(key.Key);
            ClearLineEdits();
        }
        else if (key.Bare && (key.Enter || key.Key is "Esc" or "Backspace" or "Left" or "Right"))
            scene.Text(key.Enter ? "Enter" : key.Key, "");
        else if (key.Printable is char c && scene.Active.Query.Length < InputLimit)
            scene.Text(key.Key, c.ToString());
    }

    internal int SkippedStages { get; private set; }

    private void Submit()
    {
        ClearLineEdits();
        if (course != null)
        {
            int previous = Solved;
            var submitted = scene.SubmitFieldTerminal(course.Submit);
            Failed = !submitted.Success;
            SkippedStages = submitted.SkippedStages;
            shell.TrimFieldTranscript();
            Feedback = course.Feedback;
            if (previous != Solved) showHint = false;
            return;
        }
        var before = GoalStatus();
        string shown = showHint ? Example : null;
        string entered = Input;
        var result = scene.SubmitFieldTerminal(command => shell.TryMissionCommand(command, preserved));
        SkippedStages = result.SkippedStages;
        if (result.Success) TrackInstruction(entered, result);
        shell.TrimFieldTranscript();
        Failed = !result.Success;
        Feedback = Failed ? result.Output.LastOrDefault() ?? "Команда не выполнена." : "";
        UpdateGoals(before);
        if (result.Success)
        {
            // A single command can invalidate an earlier document or work
            // ahead of the current goal. Report only newly invalid outcomes.
            for (int i = 0; i < goals.Count; i++)
            {
                if (before[i].Rejected || goals[i].InvalidResult?.Invoke() != true) continue;
                ResultRejected = true;
                Feedback = goals[i].Correction;
                TrainerNote(Feedback);
                break;
            }
        }
        if (shown != null && Example != shown) showHint = false;
    }

    private readonly record struct GoalState(bool Complete, bool Rejected);

    private GoalState[] GoalStatus() => goals.Select(goal =>
        new GoalState(goal.Check(), goal.InvalidResult?.Invoke() == true)).ToArray();

    private void StopWatching()
    {
        var before = GoalStatus();
        shell.InterruptLog();
        scene.Active.Status = "Просмотр остановлен";
        scene.Version++;
        Feedback = shell.LogIncidentArrived ? "Приглашение вернулось." :
            "Новой строки ещё нет. Запустите просмотр снова и дождитесь отметки READY.";
        UpdateGoals(before);
    }

    private void UpdateGoals(GoalState[] before)
    {
        for (int i = 0; i < goals.Count; i++)
        {
            var goal = goals[i];
            bool after = goal.Check();
            if (before[i].Complete == after) continue;
            if (after)
            {
                Feedback = goal.Result;
                TrainerNote("✓ " + Feedback);
                if (goal.PreviewPath is string path) ShowAssembledDocument(path);
                showHint = false;
            }
            else TrainerNote("↶ Условие снова открыто. " + goal.Task);
        }
        if (Solved != goals.Count) return;
        Feedback = conclusion;
        TrainerNote(conclusion);
    }

    private const string TrainerPrefix = "Тренажёр: ";

    private void TrainerNote(string text) => shell.FieldNote(TrainerPrefix + text);

    private void ShowAssembledDocument(string path)
    {
        // Read the committed workspace, never the expected answer or stdout.
        // This is a snapshot at acceptance, not another shell command or goal.
        string body = shell.ReadFile(shell.FieldWorkspacePath(path));
        if (string.IsNullOrEmpty(body)) return;
        string[] rows = body.Replace("\r\n", "\n").Split('\n');
        if (rows[^1].Length == 0) rows = rows[..^1];
        const int limit = 8;
        var preview = new List<string> { TrainerPrefix + "файл " + path };
        preview.AddRange(rows.Take(limit).Select(row => TrainerPrefix + "│ " + row));
        if (rows.Length > limit) preview.Add($"{TrainerPrefix}… ещё строк: {rows.Length - limit}");
        shell.FieldNote(preview.ToArray());
    }

    private void Brief()
    {
        string[] lines = brief.Split('\n');
        foreach (string line in lines) TrainerNote(line);
        TrainerNote("F1 — подсказка    F7 — показ    briefing — перечитать");
        shell.FieldNote("");
        shell.SetFieldBrief(lines);
    }
}
