using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A projection of the validated exercises. The UI displays the Python source,
// but the engine never imports modules or runs pasted code.
internal sealed partial class FieldBoard
{
    private sealed record Cell(string Code, int Execution = 0, string Output = "",
        string Status = "idle", bool Pasted = false);

    private readonly Dictionary<int, Cell> cells = [];
    private int selectedCell, executions;
    private static bool InNotebook(FieldGoal g) => g.Action is FieldOp.Copy or FieldOp.Run;
    private int CurrentCell => plan.Goals.Take(completed).Count(InNotebook);

    private void MoveCell(int delta)
    {
        selectedCell = Math.Clamp(selectedCell + delta, 0, CurrentCell);
        Notice("");
    }

    private void PrepareCell()
    {
        selectedCell = CurrentCell;
        cells[selectedCell] = new(AsCell(pending.Text), Pasted: true);
    }

    // Extracting an indented assignment from a function into a top-level
    // cell removes the shared indentation, preserving nested dictionaries.
    private static string AsCell(string text)
    {
        var lines = text.Split('\n');
        int indent = lines.Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty().Min();
        return string.Join("\n", lines.Select(l => l.Length >= indent ? l[indent..] : ""));
    }

    private bool CheckCell()
    {
        int i = CurrentCell;
        if (selectedCell != i)
        {
            Notice("Эта ячейка уже выполнена. Стрелка ↓ — к следующей");
            return false;
        }
        if (!InNotebook(Goal))
        {
            Notice("Сначала завершите шаг в " + Goal.Page.Title);
            return false;
        }
        if (Goal.Action == FieldOp.Run)
        {
            cells[i] = new(Goal.Value, ++executions, Goal.Output, "success");
            if (plan.Goals.Skip(completed + 1).Any(InNotebook)) selectedCell++;
            return true;
        }
        if (pending == null) return true;
        bool correct = Correct(pending);
        cells[i] = new(AsCell(pending.Text), ++executions, correct ? "✓ " + Goal.Label + " · " +
            Goal.Page.Title : Explain(pending), correct ? "success" : "error", true);
        if (correct) selectedCell++;
        return true;
    }

    private Cell[] ProjectCells() => plan.Goals.Where(InNotebook).Select((g, i) =>
        {
            if (cells.TryGetValue(i, out var cell)) return cell;
            return new Cell(g.Action == FieldOp.Run ? g.Value : $"# {g.Label} · {g.Page.Title}\n# Вставьте фрагмент сюда");
        }).ToArray();

    private object NotebookView()
    {
        var projections = ProjectCells();
        return new { selected = selectedCell, count = projections.Length, cells = projections };
    }
}
