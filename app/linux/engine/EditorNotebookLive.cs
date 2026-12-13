using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json.Nodes;

namespace TouchTypingStudio;

internal sealed record NotebookCellSource(string Id, string Kind, string Source);
internal sealed record NotebookCellCopy(string Kind, string Source, JsonArray Outputs);
internal sealed record NotebookTransfer(string Text, object Origin);
internal readonly record struct NotebookResult(string Output, bool Failed = false, bool StopBatch = false);

internal sealed partial class EditorNotebook
{
    private Dictionary<string, (int Generation, string Source, int Sequence, NotebookPythonKernel.Execution Run)> liveExecutions;
    // A transfer belongs to the revision that received it. Undoing a paste restores
    // both the text and its source, even after copying something else in another tab.
    private ImmutableDictionary<string, NotebookTransfer> transfers = ImmutableDictionary<string, NotebookTransfer>.Empty;
    internal NotebookTransfer Transfer(string id) => transfers.GetValueOrDefault(id);

    internal void TransferFrom(object origin, string text)
    {
        string id = Id(Selected);
        transfers = origin == null ? transfers.Remove(id) : transfers.SetItem(id, new(text, origin));
    }

    // Structural undo keeps deleted cells reachable. A long practice should not
    // retain caret positions or kernel metadata past the last restorable revision.
    internal void PruneCellState(Dictionary<string, (int Anchor, int Caret)> positions)
    {
        if (positions.Count + liveExecutions.Count <= MaxCells * 2) return;
        var reachable = undo.Concat(redo).Where(item => item.Structure != null)
            .SelectMany(item => item.Structure).Concat(Cells)
            .Select(item => Str(item["id"])).ToHashSet(StringComparer.Ordinal);
        foreach (string key in positions.Keys.Where(key => !reachable.Contains(key)).ToArray()) positions.Remove(key);
        foreach (string key in liveExecutions.Keys.Where(key => !reachable.Contains(key)).ToArray()) liveExecutions.Remove(key);
    }

    internal Func<object> LiveSnapshot;
    internal int LiveSelectionAnchor;

    internal static EditorNotebook CreateLive(IEnumerable<NotebookCellSource> cells)
    {
        var root = (JsonObject)JsonNode.Parse(Empty());
        root["cells"] = new JsonArray(cells.Select(cell => (JsonNode)NewCell(cell.Id, cell.Kind, cell.Source)).ToArray());
        return new(root) { liveExecutions = [] };
    }

    internal NotebookCellSource LiveCell(int index) => new(Id(index), Kind(index), Source(index));

    internal NotebookCellCopy[] CopyLiveCells(int first, int count) => Enumerable.Range(first, count)
        .Select(index => new NotebookCellCopy(Kind(index), Source(index), (JsonArray)Cell(index)["outputs"]?.DeepClone()))
        .ToArray();

    // The clip carries the displayed output. The new cell and its kernel execution are distinct.
    internal bool SpliceLiveCells(int index, int delete, IReadOnlyList<NotebookCellCopy> insert)
    {
        if (Busy || Count - delete + insert.Count > MaxCells) return false;
        var before = Capture(true);
        int priorId = nextId;
        for (int i = 0; i < delete; i++) Cells.RemoveAt(index);
        for (int i = 0; i < insert.Count; i++)
        {
            var item = insert[i];
            var cell = NewCell(NewId(), item.Kind, item.Source);
            if (item.Outputs != null) cell["outputs"] = item.Outputs.DeepClone();
            Cells.Insert(index + i, cell);
        }
        if (Count == 0) Cells.Add(NewCell(NewId(), "code"));
        if (!FitsDocument())
        {
            doc["cells"] = before.Structure;
            nextId = priorId;
            packed = null;
            return false;
        }
        Remember(before);
        for (int i = 0; i < delete; i++)
            transfers = transfers.Remove(Str(before.Structure[index + i]["id"]));
        ClearProblem();
        Selected = Math.Min(index, Count - 1);
        Caret = Anchor = 0;
        Editing = false;
        return true;
    }

    internal NotebookEvaluation EvaluateLiveSource(string source)
    {
        var next = kernel.Clone();
        var execution = next.Run(source, read: null);
        var lines = new[] { execution.Stream.TrimEnd('\n'), execution.Result,
            execution.Error is { } error ? error.Name + ": " + error.Message : "" };
        return new(new(string.Join('\n', lines.Where(line => !string.IsNullOrEmpty(line))), execution.Error != null),
            () => kernel = next, execution);
    }

    internal bool RecordLiveExecution(int index, NotebookEvaluation evaluation)
    {
        var result = evaluation.Result;
        string source = Source(index), output = result.Output ?? "";
        var cell = Cell(index);
        var previousCount = cell["execution_count"];
        var previousOutput = cell["outputs"];
        int sequence = Counter + 1;
        cell["execution_count"] = sequence;
        var outputs = new JsonArray();
        cell["outputs"] = outputs;
        if (result.Failed)
            outputs.Add(new JsonObject { ["output_type"] = "error", ["ename"] = "Проверка", ["evalue"] = output,
                ["traceback"] = new JsonArray((JsonNode)output) });
        else if (output.Length != 0)
            outputs.Add(new JsonObject { ["output_type"] = "stream", ["name"] = "stdout", ["text"] = output });
        if (!FitsDocument())
        {
            cell["execution_count"] = previousCount;
            cell["outputs"] = previousOutput;
            packed = null;
            return false;
        }
        Counter = sequence;
        liveExecutions[Id(index)] = (generation, source, sequence, evaluation.Execution);
        return true;
    }

    internal string LiveOutput(int index) => Failed(index) ? Traceback(index) : Output(index);

    internal bool LiveDependencyChanged(int index) => liveExecutions.TryGetValue(Id(index), out var saved) &&
        saved.Run is { Error: null } run && !kernel.Fresh(run, run.Source, null);

    internal bool LiveOutputStale(int index) => Runs(index) > 0 && liveExecutions.TryGetValue(Id(index), out var run) &&
        (run.Generation != generation || run.Source != Source(index) || run.Sequence != Runs(index) ||
            LiveDependencyChanged(index));

    internal object LiveKernel(string label, bool running) => new
    {
        label, state = running ? "busy" : "idle", generation, counter = Counter
    };
}
