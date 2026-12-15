using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A Live session owns its teaching clipboard. Copying cells also exposes their plain source to text editors.
internal sealed class NotebookClipboard
{
    internal string Text { get; private set; } = "";
    internal object Origin { get; private set; }
    internal bool Linewise { get; private set; }
    internal NotebookCellCopy[] Cells { get; private set; } = [];

    internal NotebookClipboard Copy() => new() { Text = Text, Origin = Origin, Linewise = Linewise, Cells = [.. Cells] };

    internal void WriteText(string text, object origin = null, bool linewise = false)
    {
        Text = text;
        Origin = origin;
        Linewise = linewise;
    }

    internal void WriteCells(NotebookCellCopy[] cells)
    {
        WriteText(string.Join('\n', cells.Select(cell => cell.Source)));
        Cells = cells;
    }
}

// Evaluation is supplied by each lesson. This editor records it before the lesson accepts a step.
internal readonly record struct NotebookEvaluation(NotebookResult Result, Action Recorded = null,
    NotebookPythonKernel.Execution Execution = null);

internal sealed partial class LiveNotebook
{
    private readonly Dictionary<string, (int Anchor, int Caret)> positions = [];
    private readonly Func<NotebookCellSource, NotebookEvaluation?> evaluate;
    private readonly string label;
    private readonly Action restart;
    private int SelectionAnchor { get => Document.LiveSelectionAnchor; set => Document.LiveSelectionAnchor = value; }
    private bool running;

    internal LiveNotebook(IEnumerable<NotebookCellSource> cells, NotebookClipboard clipboard,
        Func<NotebookCellSource, NotebookEvaluation?> evaluate = null, string label = "Python 3 · учебная проверка",
        Action restart = null)
    {
        Document = EditorNotebook.CreateLive(cells);
        Document.LiveSnapshot = () => Snapshot();
        Clipboard = clipboard;
        this.evaluate = evaluate;
        this.label = label;
        this.restart = restart;
    }

    // For ordinary, self-contained notebooks. A lesson-specific evaluator
    // may capture another session, so it may not cross into a demonstration.
    internal LiveNotebook(LiveNotebook source, NotebookClipboard clipboard)
    {
        if (source.evaluate != null || source.restart != null)
            throw new InvalidOperationException("Для показа нужен независимый блокнот.");
        Document = source.Document.Clone();
        Document.LiveSnapshot = () => Snapshot();
        Clipboard = clipboard;
        label = source.label;
        preferredColumn = source.preferredColumn;
        foreach (var pos in source.positions) positions.Add(pos.Key, pos.Value);
    }

    internal EditorNotebook Document { get; }
    internal NotebookClipboard Clipboard { get; }
    internal int Selected => Document.Selected;
    internal string SelectedId => Document.CellIdentity(Selected);
    internal int Count => Document.Count;
    internal bool Editing => Document.Editing;
    internal int Caret => Document.Caret;
    internal int Anchor => Document.Anchor;
    internal int IndexOf(string id) => Document.CellIndex(id);
    internal string Source(int index) => Document.Source(index);
    internal bool ConsumesEscape => Editing || SelectionAnchor != Selected || Document.DeleteArmed;
    // Select All leaves the focused cell where it was, even in the middle.
    private const int AllCells = -1;
    private int First => SelectionAnchor == AllCells ? 0 : Math.Min(SelectionAnchor, Selected);
    private int Last => SelectionAnchor == AllCells ? Count - 1 : Math.Max(SelectionAnchor, Selected);
    internal bool SingleCell => First == Last;
    private string Text => Source(Selected);

    internal bool Key(EditorKey key, long now)
    {
        string name = key.Key;
        bool armed = Document.DeleteArmed;
        bool eraseChord = !Editing && key.Bare && name == "D";
        if (!eraseChord) Document.DeleteArmed = false;
        if (key.Bare && name == "Esc" && armed) return true;
        if (key.Enter && !key.Alt)
        {
            if (key.Control) return Invoke("run");
            if (key.Shift && !key.Ctrl) return Invoke("run-next");
            if (key.Bare && !Editing) return Invoke("edit");
        }
        if (key.Enter && key.Alt && !key.Ctrl && !key.Shift) return Invoke("run-insert");
        if (Editing) return TextKey(key, now);
        EndTextGesture();
        if (name == "Esc" && First != Last) { SelectionAnchor = Selected; return true; }
        if (name is "Up" or "Down" && !key.Alt && !key.Ctrl || key.Bare && name is "J" or "K")
        {
            int direction = name is "Up" or "K" ? -1 : 1;
            return Select(Math.Clamp(Selected + direction, 0, Count - 1), key.Shift);
        }
        if (name is "Up" or "Down" && key.Alt && !key.Ctrl && !key.Shift)
            return Invoke(name == "Up" ? "move-up" : "move-down");
        if (!key.Alt && name is "Home" or "End")
            return Select(name == "Home" ? 0 : Count - 1, key.Shift);
        if (key.Control && name == "A")
        {
            SelectionAnchor = Count > 1 ? AllCells : Selected;
            return true;
        }
        if (key.Control || key.Bare)
        {
            switch (name)
            {
                case "C": return Invoke("copy-cell");
                case "X": return Invoke("cut-cell");
                case "V": return Invoke("paste-cell");
                case "Z": return Invoke("undo");
            }
        }
        if (key.Control && name == "Y" || key.Ctrl && key.Shift && !key.Alt && name == "Z")
            return Invoke("redo");
        if (key.Ctrl && key.Shift && !key.Alt && name == "V") return Invoke("paste-above");
        if (eraseChord)
        {
            if (Document.DeleteArmed) return Invoke("delete-cell");
            Document.DeleteArmed = true;
            return true;
        }
        return key.Bare && name switch
        {
            "A" => Invoke("add-above"), "B" => Invoke("add-below"),
            "M" => Invoke("markdown"), "Y" => Invoke("code"),
            _ => false
        };
    }

    internal bool Pointer(string action, int cell, int offset = -1, int anchor = -1,
        string id = "", bool extend = false)
    {
        if (cell < -1 || cell >= Count || id.Length != 0 && (cell < 0 || Document.CellIdentity(cell) != id))
            return false;
        if (action == "edit" && cell >= 0)
        {
            var before = (Selected, SelectionAnchor, Editing, Caret, Anchor);
            if (cell != Selected) Select(cell);
            Document.Editing = true;
            SelectionAnchor = Selected;
            if (offset >= 0) Place(offset, anchor >= 0 ? anchor : extend ? Anchor : offset);
            EndTextGesture();
            return before != (Selected, SelectionAnchor, Editing, Caret, Anchor);
        }
        if (action == "select" && cell >= 0) return Select(cell, extend);
        if (!IsCommand(action)) return false;
        bool focused = cell >= 0 && (cell < First || cell > Last || action is "run" or "run-next") && Select(cell, extend);
        return Invoke(action) || focused;
    }

    private static bool IsCommand(string action) => action is "edit" or "leave" or "run" or "run-next" or "run-insert" or
        "run-all" or "run-above" or "run-below" or "restart" or "clear" or "add-above" or "add-below" or "add-markdown" or
        "move-up" or "move-down" or "copy-cell" or "cut-cell" or "paste-cell" or "paste-above" or "duplicate-cell" or
        "delete-cell" or "undo" or "redo" or "code" or "markdown";

    private bool Invoke(string action)
    {
        EndTextGesture();
        Document.DeleteArmed = false;
        return action switch
        {
            "edit" => EnterEditor(),
            "leave" => Select(Selected),
            "run" or "run-next" or "run-insert" or "run-all" or "run-above" or "run-below" => Run(action),
            "restart" => Restart(),
            "clear" => Document.ClearOutput(),
            "add-above" or "add-below" or "add-markdown" => Add(action == "add-above", action == "add-markdown" ? "markdown" : "code"),
            "move-up" or "move-down" => MoveCell(action == "move-up" ? -1 : 1),
            "copy-cell" or "cut-cell" => CopyCells(action == "cut-cell"),
            "paste-cell" or "paste-above" => PasteCells(action == "paste-above", Clipboard.Cells),
            "duplicate-cell" => PasteCells(false, Document.CopyLiveCells(First, Last - First + 1)),
            "delete-cell" => DeleteCells(),
            "undo" or "redo" => Undo(action == "redo"),
            "code" or "markdown" => Document.SetKind(action),
            _ => false
        };
    }

    internal string TargetHint(int target)
    {
        if (target < 0) return Document.CanUndo ? "Ctrl+Z — вернуть ячейку задания" : "Esc — начать заново из паузы";
        if (Editing && (Selected != target || !Document.IsCode(target)))
            return Anchor != Caret ? "Esc — снять выделение" : "Esc — выйти из редактирования";
        if (Selected != target) return Selected < target ? "↓ — к ячейке с заданием" : "↑ — к ячейке с заданием";
        if (First != Last) return "Esc — оставить одну ячейку";
        return Document.IsCode(target) ? "" : "Y — вернуть ячейку кода";
    }

    private bool EnterEditor()
    {
        bool changed = !Editing;
        Document.Editing = true;
        SelectionAnchor = Selected;
        return changed;
    }

    private bool Select(int cell, bool extend = false)
    {
        var before = (Selected, SelectionAnchor, Editing);
        if (extend && SelectionAnchor == AllCells) SelectionAnchor = Selected;
        if (Selected != cell)
        {
            RememberPosition();
            Document.Select(cell);
            if (positions.TryGetValue(SelectedId, out var saved)) Place(saved.Caret, saved.Anchor);
        }
        Document.Editing = false;
        Document.DeleteArmed = false;
        if (!extend) SelectionAnchor = cell;
        EndTextGesture();
        return before != (Selected, SelectionAnchor, Editing);
    }

    private void RememberPosition()
    {
        positions[SelectedId] = (Anchor, Caret);
        Document.PruneCellState(positions);
    }

    private bool Add(bool above, string kind, bool edit = false)
    {
        RememberPosition();
        if (!Document.InsertCell(above, kind, edit: edit)) return false;
        SelectionAnchor = Selected;
        return true;
    }

    private bool MoveCell(int delta)
    {
        if (!Document.ShiftCell(delta)) return false;
        SelectionAnchor = Selected;
        return true;
    }

    private bool DeleteCells()
    {
        RememberPosition();
        if (!Document.SpliceLiveCells(First, Last - First + 1, [])) return false;
        SelectionAnchor = Selected;
        if (positions.TryGetValue(SelectedId, out var saved)) Place(saved.Caret, saved.Anchor);
        return true;
    }

    private bool CopyCells(bool cut)
    {
        var cells = Document.CopyLiveCells(First, Last - First + 1);
        if (cut && !DeleteCells()) return false;
        Clipboard.WriteCells(cells);
        return true;
    }

    private bool PasteCells(bool above, NotebookCellCopy[] cells)
    {
        if (cells.Length == 0) return false;
        RememberPosition();
        if (!Document.SpliceLiveCells(Selected + (above ? 0 : 1), 0, cells)) return false;
        SelectionAnchor = Selected + cells.Length - 1;
        return true;
    }

    private bool Undo(bool redo)
    {
        bool editing = Editing;
        RememberPosition();
        if (!Document.Undo(redo)) return false;
        if (!editing) Document.Editing = false;
        return true;
    }

    private bool Restart()
    {
        if (!Document.Restart()) return false;
        SelectionAnchor = Selected;
        restart?.Invoke();
        return true;
    }

    private bool Run(string action)
    {
        int selected = Selected;
        bool insert = action == "run-insert", advance = action == "run-next";
        int first = action is "run-all" or "run-above" ? 0 : action == "run-below" ? selected : First;
        int last = action is "run-all" or "run-below" ? Count - 1 : action == "run-above" ? selected - 1 : Last;
        if (first > last) return false;
        // An insertion can split the selection. Resolve the original IDs before moving focus.
        string[] ids = Enumerable.Range(first, last - first + 1).Select(Document.CellIdentity).ToArray();
        bool wasEditing = Editing;
        string kind = Document.LiveCell(selected).Kind;
        bool changed = Select(action == "run" ? first : selected);
        if (advance && selected < Count - 1) changed |= Select(selected + 1);
        else if (advance || insert) changed |= Add(false, kind, advance || wasEditing);
        running = true;
        try
        {
            foreach (string id in ids)
            {
                int index = IndexOf(id);
                if (index < 0 || !Document.IsCode(index)) continue;
                var cell = Document.LiveCell(index);
                var evaluation = evaluate?.Invoke(cell) ?? Document.EvaluateLiveSource(cell.Source);
                if (!Document.RecordLiveExecution(index, evaluation)) break;
                changed = true;
                evaluation.Recorded?.Invoke();
                if (evaluation.Result.Failed || evaluation.Result.StopBatch) break;
            }
            return changed;
        }
        finally { running = false; }
    }

    internal object Snapshot(object invoice = null, string quantityLabel = null, string firstQuantityLabel = null, int targetCell = -1,
        string invoiceCellId = "") => new
    {
        simulated = true, Selected, count = Count, Editing, Caret, Anchor,
        selectionStart = First, selectionEnd = Last, focus = Editing ? "editor" : "container",
        targetCell, problem = Document.Problem, canUndo = Document.CanUndo, canRedo = Document.CanRedo, canPasteCell = Clipboard.Cells.Length > 0,
        kernel = Document.LiveKernel(label, running), invoice, invoiceCellId, quantityLabel, firstQuantityLabel,
        cells = Enumerable.Range(0, Count).Select(index =>
        {
            var cell = Document.LiveCell(index);
            int runs = Document.Runs(index);
            string output = Document.LiveOutput(index);
            bool failed = Document.Failed(index), stale = Document.LiveOutputStale(index);
            return new
            {
                cell.Id, cell.Kind, cell.Source, code = cell.Source, runs, execution = runs,
                status = failed ? "error" : runs > 0 ? "success" : "idle", failed, stale, output,
                outputLabel = stale ? "Предыдущий вывод" : runs == 0 && output.Length > 0 ? "Скопированный вывод" : "Вывод",
                traceback = failed ? output : "", syntax = cell.Kind == "code" ? PythonHighlight.For(cell.Source, "cell.py") : []
            };
        }).ToArray()
    };
}
