using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    private LiveNotebook notebook;
    private readonly NotebookClipboard notebookClipboard = new();
    private FieldGoal[] notebookGoals = [];
    private readonly HashSet<int> loadedCells = [];
    private static bool InNotebook(FieldGoal g) => g.Action is FieldOp.Copy or FieldOp.Run;
    private static string CellId(int stage) => "step-" + stage;
    private int CurrentNotebookStage => plan.Goals.Take(completed).Count(InNotebook);
    private int CurrentCell => notebook.IndexOf(CellId(CurrentNotebookStage));
    private int SelectedCell => notebook?.Selected ?? -1;
    private bool NotebookActive => UsesNotebook && Page == Desk;
    protected override LiveNotebook ActiveNotebook => NotebookActive && this.field.Length == 0 && preview < 0 ? notebook : null;
    protected override bool RepeatText(EditorKey key) => NotebookActive && notebook.Editing && field.Length == 0 &&
        (key.Printable.HasValue || !string.IsNullOrEmpty(key.Character) || key.Bare && key.Enter);
    private string ClipboardText => UsesNotebook ? notebookClipboard.Text : clip?.Text ?? "";
    private Clip ClipboardProof => UsesNotebook ? notebookClipboard.Origin as Clip : clip;

    private void PrepareNotebook()
    {
        if (!UsesNotebook) return;
        notebookGoals = plan.Goals.Where(InNotebook).ToArray();
        notebook = new(notebookGoals.Select((g, index) => new NotebookCellSource(CellId(index), "code",
            g.Action == FieldOp.Run ? g.Value : "")), notebookClipboard, EvaluateCell, restart: loadedCells.Clear);
        notebook.Document.LiveSnapshot = NotebookView;
    }

    // Python source from a function must be shifted to the top level manually after copying.
    private static string TopLevel(string text)
    {
        var lines = text.Split('\n');
        int indent = lines.Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty().Min();
        return string.Join('\n', lines.Select(l => l.Length >= indent ? l[indent..] : ""));
    }

    private static string ExpectedCell(FieldGoal goal) => goal.Action == FieldOp.Run ? goal.Value :
        TopLevel(string.Join('\n', goal.Page.StoredRows.Skip(goal.Index).Take(goal.Count).Select(row => row[0])));

    private NotebookEvaluation? EvaluateCell(NotebookCellSource cell)
    {
        int stage = Enumerable.Range(0, notebookGoals.Length).FirstOrDefault(index => cell.Id == CellId(index), -1);
        if (stage < 0) return null;
        var goal = notebookGoals[stage];
        bool current = goal == Goal;
        if (stage > CurrentNotebookStage || stage == CurrentNotebookStage && !current)
            return NotebookError("Сначала завершите шаг в «" + Goal.Page.Title + "»", false);
        if (stage > 0 && !loadedCells.Contains(stage - 1))
            return NotebookError("Сначала запустите предыдущую ячейку", false);
        string expected = ExpectedCell(goal), source = cell.Source.TrimEnd('\n');
        if (source.Length == 0)
            return NotebookError("В ячейке пока нет кода", false);
        if (source != expected)
        {
            if (TopLevel(source) == expected) return NotebookError("Уберите лишний отступ в начале строк", current);
            if (current && notebook.Document.Transfer(cell.Id)?.Origin is Clip pasted && !Correct(pasted))
                return NotebookError(Explain(pasted), current);
            return NotebookError(goal.Problem.Length > 0 ? goal.Problem : "Сверьте код с заданием", current);
        }
        var transferred = notebook.Document.Transfer(cell.Id)?.Origin as Clip;
        if (current && goal.Action == FieldOp.Copy && !Correct(transferred))
            return NotebookError("Перенесите фрагмент из «" + goal.Page.Title + "»", true);
        var calculation = notebook.Document.EvaluateLiveSource(source);
        var result = calculation.Result;
        bool wrongValue = !result.Failed && goal.Action == FieldOp.Run &&
            (result.Output != goal.Output || NeededInput(stage) >= 0);
        // Keep what Python actually printed, even when the value no longer
        // matches the order. The exercise error belongs in the task strip.
        return new(result with { StopBatch = wrongValue }, () =>
        {
            calculation.Recorded?.Invoke();
            if (result.Failed || wrongValue)
            {
                int input = NeededInput(stage);
                string hint = result.Failed ? "Проверьте ошибку под ячейкой" :
                    input >= 0 ? $"Изменились данные. Повторите ячейку {notebook.IndexOf(CellId(input)) + 1}" :
                    "Данные изменились. Выполните исходные ячейки ещё раз";
                if (current) Reject(hint);
                else Notice(hint);
                return;
            }
            loadedCells.Add(stage);
            if (current)
            {
                Practice?.Used(LiveSkillMap.Execute);
                Accept(transferred);
            }
            else Notice(result.Output);
        }, calculation.Execution);
    }

    private NotebookEvaluation NotebookError(string message, bool score) => new(new(message, true),
        score ? () => Reject(message) : () => Notice(message));

    private int NeededInput(int stage)
    {
        for (int i = 0; i < stage; i++)
        {
            int index = notebook.IndexOf(CellId(i));
            if (!loadedCells.Contains(i) || index >= 0 && notebook.Document.LiveDependencyChanged(index)) return i;
        }
        return -1;
    }

    private string NotebookHint(FieldGoal goal)
    {
        if (!InNotebook(goal)) return "";
        int stage = CurrentNotebookStage;
        int absent = NeededInput(stage);
        if (absent >= 0) stage = absent;
        int cell = notebook.IndexOf(CellId(stage));
        if (notebook.TargetHint(cell) is { Length: > 0 } hint) return hint;
        if (absent >= 0 || goal.Action == FieldOp.Run)
        {
            if (notebook.Source(cell).TrimEnd('\n') != ExpectedCell(notebookGoals[stage]))
                return notebook.Document.CanUndo ? "Ctrl+Z — восстановить исходный код" : "Esc — начать заново из паузы";
            return "Ctrl+Enter — выполнить ячейку";
        }
        string source = notebook.Source(cell);
        if (source.Length == 0)
        {
            if (!Correct(ClipboardProof)) return "";
            return notebook.Editing ? "Ctrl+V — вставить" : "Enter — редактировать выбранную ячейку";
        }
        if (source[0] is ' ' or '\t' && TopLevel(source.TrimEnd('\n')) == ExpectedCell(goal))
        {
            if (!notebook.Editing) return "Enter — редактировать выбранную ячейку";
            if (goal.Count > 1 && Math.Abs(notebook.Anchor - notebook.Caret) != source.Length)
                return "Ctrl+A — выделить строки ячейки";
            if (goal.Count == 1 && LabScene.LineStart(source, notebook.Caret) > 0)
                return "Ctrl+Home — перейти к началу ячейки";
            return "Shift+Tab — убрать отступ";
        }
        bool needsSource = !Correct(notebook.Document.Transfer(CellId(stage))?.Origin as Clip);
        if (needsSource && !Correct(ClipboardProof)) return "";
        if (needsSource || Correct(ClipboardProof) && source.TrimEnd('\n') != ExpectedCell(goal))
        {
            if (!notebook.Editing) return "Enter — редактировать выбранную ячейку";
            return Math.Abs(notebook.Anchor - notebook.Caret) == source.Length ? "Ctrl+V — заменить выделение" :
                "Ctrl+A — выделить прежний код";
        }
        return "Ctrl+Enter — выполнить ячейку";
    }

    private object NotebookView() => notebook.Snapshot(targetCell: CurrentCell);
}
