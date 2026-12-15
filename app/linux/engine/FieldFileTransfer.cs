using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    private sealed record FileTransfer(Clip Files, string[][] Arrived, int Completed);
    private FileTransfer lastFileTransfer;

    private void PasteFiles()
    {
        if (!Correct(clip)) { Reject(Explain(clip)); return; }
        var files = clip;
        var comparison = windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var collision = Desk.StoredRows.FirstOrDefault(existing => files.Rows.Any(row =>
            string.Equals(existing[0], row[0], comparison)));
        if (collision != null)
        {
            Notice($"В папке уже есть «{collision[0]}». Файлы не изменились");
            return;
        }

        var arrived = files.Cut ? files.Rows : files.Rows.Select(row => (string[])row.Clone()).ToArray();
        if (files.Cut)
        {
            ChangeFolder(files.Page, () => files.Page.StoredRows.RemoveAll(files.Rows.Contains));
            RelocateStars(files.Rows, files.Page, Desk);
        }
        else RetargetFileRename(files.Rows, arrived);
        ChangeFolder(Desk, () => Desk.StoredRows.AddRange(arrived));
        SelectFiles(arrived);
        revision++;
        Accept();
        lastFileTransfer = new(files, arrived, Solved);
    }

    // Only the destination copy belongs to a later rename. The separately
    // selected original keeps its identity and metadata in every source view.
    private void RetargetFileRename(string[][] before, string[][] after)
    {
        for (int i = Solved; i < plan.Goals.Count; i++)
        {
            var goal = plan.Goals[i];
            if (goal.Action != FieldOp.Rename || goal.Page != Desk) continue;
            int file = Array.IndexOf(before, goal.Row);
            if (file >= 0) plan.Goals[i] = goal with { Row = after[file] };
        }
    }

    private void RelocateStars(string[][] rows, FieldPage from, FieldPage to)
    {
        string origin = Canonical(from.Path) + "/", destination = Canonical(to.Path) + "/";
        foreach (var row in rows)
            if (starred.Remove(origin + row[0])) starred.Add(destination + row[0]);
    }

    private bool CanUndoDiscard => Goal?.Action == FieldOp.Undo && discarded.HasValue && At(discarded.Value.Page);

    // The following verified task can depend on this result. Undo the current
    // transfer before that dependent task is accepted, without replaying it.
    private bool CanUndoTransfer => lastFileTransfer is { } transfer && Solved > 0 && transfer.Completed == Solved &&
        (At(transfer.Files.Page) || At(Desk));

    private bool UndoFileOperation()
    {
        if (CanUndoDiscard)
        {
            var old = discarded.Value;
            ChangeFolder(old.Page, () => old.Page.StoredRows.Add(old.Row));
            SelectFiles([old.Row]);
            discarded = null;
            revision++;
            Accept();
        }
        else if (CanUndoTransfer)
        {
            var transfer = lastFileTransfer;
            ChangeFolder(Desk, () => Desk.StoredRows.RemoveAll(transfer.Arrived.Contains));
            if (transfer.Files.Cut)
            {
                var source = transfer.Files.Page;
                ChangeFolder(source, () => source.StoredRows.AddRange(transfer.Files.Rows));
                RelocateStars(transfer.Files.Rows, Desk, source);
                if (At(source)) SelectFiles(transfer.Files.Rows);
            }
            else
            {
                string path = Canonical(Desk.Path) + "/";
                foreach (var row in transfer.Arrived) starred.Remove(path + row[0]);
                RetargetFileRename(transfer.Arrived, transfer.Files.Rows);
            }

            lastFileTransfer = null;
            clip = null;
            revision++;
            completed--;
            log.RemoveAt(completed);
            var action = Goal.Action;
            if (!plan.Goals.Take(Solved).Any(goal => goal.Action == action)) practiced.Remove(action);
            mistakes = 0;
            manualHint = false;
            Notice(transfer.Files.Cut ? "Перемещение отменено" : "Копирование отменено");
        }
        else Notice("В этой папке сейчас нечего отменять");
        return true;
    }
}
