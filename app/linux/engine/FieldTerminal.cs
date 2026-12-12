using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    private sealed record Mission(string Title, string Description, int Total);
    private sealed record Goal(string Task, string BashHint, string WindowsHint,
        string Result, Func<bool> Check);

    private static readonly Mission[] Missions =
    [
        new("Плёнки без билета", "Закрытый кинотеатр отправляет последние плёнки ночным поездом КОНТУРа.", 2),
        new("Третий стук", "Бывший киномеханик оставил условный сигнал в журнале тоннеля.", 2),
        new("Трещина на пломбе", "На задержанной кассете остался последний выпуск закрытой станции.", 2),
        new("Архив немого канала", "Выпустите в эфир запись с разогнанной демонстрации.", 2),
        new("Пять голосов Эхо-9", "Пять станций обещали подхватить позывной «Эхо-9». Соберите реестр.", 2),
        new("Ответ через улицу", "Узнайте, дошёл ли сигнал до студии за пределами башни.", 2),
        new("Тираж до облавы", "Ночью типография печатает листовки нулевого этажа. Освободите очередь.", 1),
        new("Дежурный за дверью", "Вахтёр закрытой студии согласился принять плёнки ночного эфира.", 3),
        new("Винил в пути", "Вагон сняли с поезда. Узнайте, куда переложили ящик пластинок.", 1),
        new("Маяк над городом", "Последняя свободная станция ищет комплект для выхода в эфир.", 2)
    ];

    internal static (string Title, string Description, int Total)[] Catalog() =>
        Missions.Select(m => (m.Title, m.Description, m.Total)).ToArray();

    private readonly VirtualTerminal shell;
    private readonly LabScene scene;
    private readonly List<Goal> goals = [];
    private readonly bool windows;
    private readonly Mission mission;
    private readonly TerminalCourse course;
    private string brief = "", conclusion = "";
    private bool showHint;
    private const int InputLimit = 1024;

    internal FieldTerminal(FieldEntry entry, bool windows, Random random, int variant)
    {
        this.windows = windows;
        shell = VirtualTerminal.NewFieldWorkspace(windows);
        int index = entry.Index;
        if (entry.Basics)
            course = new TerminalCourse(index, variant, shell);
        scene = new LabScene(shell);
        if (entry.Basics) return;
        mission = Missions[index];
        switch (index)
        {
            case 0: Dispatch(random); break;
            case 1: Alarms(random); break;
            case 2: Quarantine(random); break;
            case 3: Restore(random); break;
            case 4: Radio(random); break;
            case 5: Relay(random); break;
            case 6: Drafts(random); break;
            case 7: Depot(random); break;
            case 8: Ledger(random); break;
            case 9: Beacon(random); break;
        }
        shell.FieldNote(windows ? "КОНТУР  /  Ночная смена  ·  PowerShell" : "КОНТУР  /  Ночная смена  ·  Bash", "");
        Brief();
    }

    private Goal CurrentGoal => goals.Find(goal => !goal.Check());
    internal string Prompt => shell.FieldPrompt;
    internal string[] History => shell.History;
    internal int Solved => course?.Solved ?? goals.Count(goal => goal.Check());
    internal object Coach => course?.Coach(showHint);
    internal string Task => course?.Task ?? CurrentGoal?.Task ?? conclusion;
    internal string Hint => course != null ? course.Hint(showHint) : CurrentGoal is not { } goal ? ""
        : !showHint ? "F1 — подсказка · Tab — дополнение · ↑/↓ — история"
        : GuideHint(goal);
    internal string Feedback { get; private set; } = "";
    internal bool Failed { get; private set; }
    internal string Input => scene.TerminalInput;
    internal int Caret => scene.Active.Cursor;
    internal int Anchor => scene.Active.Anchor;
    internal bool SearchingHistory => scene.Active.Focus == "reverse-search";
    internal bool ConsumesEscape => SearchingHistory || Input.Length > 0 || scene.Active.Completion != null;

    internal string WindowId => scene.ActiveWindow;
    internal string WindowTitle => shell.FieldTitle;
    internal bool Maximized => scene.Active.State == "maximized";
    internal string Clipboard => scene.Clipboard;
    internal bool CanCopy => !SearchingHistory && Anchor != Caret;
    internal bool CanPaste => !SearchingHistory && Clipboard.Length > 0 && scene.FieldCanInsert(Clipboard, InputLimit);

    internal void ToggleMaximized() => scene.Apply(Maximized ? "restore" : "maximize");
    internal object Scene(int historyOffset, object terminalWindow) =>
        scene.FieldTerminalSnapshot(historyOffset, terminalWindow);

    internal void Key(EditorKey key)
    {
        if (course?.Finished ?? (Solved == mission.Total)) return;
        Failed = false;
        var window = scene.Active;
        bool hadCompletion = window.Completion != null;
        if (key.Key != "Tab") window.Completion = null;
        if (key.Bare && key.Key == "F1") { showHint = !showHint; return; }
        if (key.Control && key.Key == "R") { scene.Apply("terminal-search"); return; }
        if (key.Control && key.Key == "L") { shell.FieldClear(); scene.Version++; return; }
        if (SearchingHistory)
        {
            SearchKey(key);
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
            if (key.Key == "V") { scene.FieldPaste("paste", InputLimit); return; }
        }
        if (key.Control)
        {
            if (key.Key == "C") { scene.CancelFieldTerminal(interrupt: true); return; }
            if (windows && key.Key == "V") { scene.FieldPaste("paste", InputLimit); return; }
            if (windows && key.Key == "A") { window.Select(0, Input.Length); scene.Version++; return; }
            if (!windows && ReadlineKey(key.Key)) return;
        }

        switch (key.Key)
        {
            case "Up" or "Down" when key.Bare: scene.Text(key.Key, ""); return;
            case "Tab" when !key.Ctrl: scene.CompleteFieldTerminal(key.Shift, InputLimit); return;
            case "Esc" when key.Bare:
                if (hadCompletion) scene.Version++;
                else if (Input.Length > 0) scene.CancelFieldTerminal(interrupt: false);
                return;
            case "Left" or "Right" or "Home" or "End":
                scene.Text(key.Key, "", extend: key.Shift, word: key.Ctrl); return;
            case "Backspace" or "Delete":
                if (key.Ctrl) scene.FieldEraseWord(key.Key == "Backspace", kill: false);
                else scene.Text(key.Key, "");
                return;
        }
        if (key.Enter && key.Bare) { Submit(); return; }
        if (Printable(key) is char c && Input.Length - (window.End - window.Start) < InputLimit)
            scene.Text(key.Key, c.ToString());
    }

    private bool ReadlineKey(string key)
    {
        switch (key)
        {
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
        else if (key.Control && key.Key == "C") scene.Text("Esc", "");
        else if (key.Bare && (key.Enter || key.Key is "Esc" or "Backspace" or "Left" or "Right"))
            scene.Text(key.Enter ? "Enter" : key.Key, "");
        else if (Printable(key) is char c && scene.Active.Query.Length < InputLimit)
            scene.Text(key.Key, c.ToString());
    }

    private static char? Printable(EditorKey key)
    {
        // Station files use ASCII. Physical key positions remain usable in
        // the application's Russian layout.
        char? value = key.Printable;
        return value is >= 'А' and <= 'я' or 'Ё' or 'ё'
            ? (key with { Character = null }).Printable ?? value : value;
    }

    private void Submit()
    {
        if (course != null)
        {
            int previous = Solved;
            Failed = !scene.SubmitFieldTerminal(course).Success;
            shell.TrimFieldTranscript();
            Feedback = course.Feedback;
            if (previous != Solved) showHint = false;
            return;
        }
        bool[] before = goals.Select(goal => goal.Check()).ToArray();
        string entered = Input;
        var result = scene.SubmitFieldTerminal();
        if (result.Success) TrackInstruction(entered);
        shell.TrimFieldTranscript();
        Failed = !result.Success;
        Feedback = Failed ? result.Output.LastOrDefault() ?? "Команда не выполнена." : "";
        for (int i = 0; i < goals.Count; i++)
        {
            var goal = goals[i];
            bool after = goal.Check();
            if (before[i] == after) continue;
            if (after)
            {
                Feedback = goal.Result;
                shell.FieldNote("✓ " + Feedback);
                showHint = false;
            }
            else shell.FieldNote("↶ Условие снова открыто. " + goal.Task);
        }
        if (Solved != mission.Total) return;
        Feedback = conclusion;
        shell.FieldNote("", "Итог смены. " + conclusion);
    }

    private void Brief()
    {
        shell.FieldNote(brief.Split('\n'));
        shell.FieldNote("", "Вся работа идёт в учебных файлах. briefing — повторить задачу.");
        shell.FieldNote("Введите " + Example + " и нажмите Enter. Подсказка к шагу — F1.");
        shell.SetFieldBrief(brief.Split('\n'));
    }
}
