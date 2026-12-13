using System;
using System.Linq;

namespace TouchTypingStudio;

// One editor model is shared by quick-open, the real working surface and F7.
// A goal follows its row object even if other rows have moved or been deleted.
internal sealed partial class FieldBoard
{
    private bool AtAppendPoint => Page == Desk && Desk.Editor && Desk.Document.Caret == Desk.Document.Text.Length
        && Desk.Document.Caret == Desk.Document.Anchor && Desk.Current is [""];

    private void PasteLines()
    {
        if (!Correct(clip)) { Reject(Explain(clip)); return; }
        if (!AtAppendPoint)
        {
            Reject("Перейдите в конец документа. Текст под курсором сохранён.");
            return;
        }
        BeginEdit();
        Desk.Rows.InsertRange(Desk.Rows.Count - 1, clip.Rows.Select(r => (string[])r.Clone()));
        Desk.Seek(Desk.Rows.Count - 1);
        CommitEdit();
    }

    private void MoveLine(bool up)
    {
        if (Goal.Action is not (FieldOp.LineUp or FieldOp.LineDown)) { Notice("Сейчас строку перемещать не нужно"); return; }
        int source = Page.First;
        int target = source + (up ? -1 : 1);
        if (!AtTarget() || up != (Goal.Action == FieldOp.LineUp) || (uint)target >= (uint)Page.Rows.Count)
        {
            Reject("Сверьте строку и направление переноса");
            return;
        }
        BeginEdit();
        int column = Page.Document.Caret - Page.Document.Text.AsSpan(0, Page.Document.Caret).LastIndexOf('\n') - 1;
        bool select = Page.Anchor >= 0;
        (Page.Rows[source], Page.Rows[target]) = (Page.Rows[target], Page.Rows[source]);
        Page.Seek(target);
        if (select) Page.MoveEditor(new("L", true, false, false));
        else Page.Document.Place(Page.Document.Caret + column);
        CommitEdit();
    }

    private int MarkColumn => Goal.Row[0].IndexOf("' ", StringComparison.Ordinal) + 1;
    private bool AtMark => AtTarget() && Page.Document.Anchor == Page.Document.Caret &&
        Page.Document.Caret == Page.Offset(Goal.Index) + MarkColumn;

    private void VisitIssue()
    {
        if (Goal.Action is not (FieldOp.FindIssue or FieldOp.InsertMark)) { Notice("В этом файле нет активных ошибок"); return; }
        if (!At(Goal.Page)) { Reject("Перейдите в " + Goal.Page.Title); return; }
        Page.Seek(Goal.Index);
        int start = Page.Document.Caret + MarkColumn;
        Page.Document.Place(start);
        Page.Document.Mark(start, start + 1);
        if (Goal.Action == FieldOp.FindIssue) Accept();
        else Notice("Между названием и числом пропущена запятая");
    }

    private void FillGap(char key)
    {
        if (!AtMark) { Reject("Вернитесь к отмеченному пропуску клавишей F8"); return; }
        if (key != ',') { Reject("Нужна запятая после названия"); return; }
        BeginEdit();
        int caret = Page.Document.Caret;
        Page.Current[0] = Page.Current[0].Insert(MarkColumn, ",");
        Page.Seek(Page.Cursor);
        Page.Document.Place(caret + 1);
        CommitEdit();
    }

    // Undo restores both the document and the skill checkpoint, including the
    // original row references. Never grant a second credit for redoing it.
    private sealed record EditUndo(FieldPage Owner, int Step, string[][] Rows, string[] Values, int Cursor, int Anchor,
        int From, int To, bool WasDirty, Clip Clipboard);
    private readonly System.Collections.Generic.Stack<EditUndo> edits = [];

    private void BeginEdit()
    {
        edits.Push(new(Page, Solved, [.. Page.Rows], Page.Rows.Select(r => r[0]).ToArray(), Page.Cursor, Page.Anchor,
            Page.Document.Anchor, Page.Document.Caret, Page.Dirty, clip));
    }

    private void CommitEdit()
    {
        Page.Dirty = true;
        revision++;
        Accept();
    }

    private void UndoEdit()
    {
        if (!edits.TryPeek(out var edit) || Page != edit.Owner || edit.Step + 1 != Solved)
        {
            Notice("В этом файле нет незавершённых правок");
            return;
        }
        edits.Pop();
        completed--;
        log.RemoveAt(completed);
        Page.Rows.Clear();
        Page.Rows.AddRange(edit.Rows);
        for (int i = 0; i < Page.Rows.Count; i++) Page.Rows[i][0] = edit.Values[i];
        Page.Dirty = edit.WasDirty;
        Page.Seek(edit.Cursor);
        Page.Anchor = edit.Anchor;
        Page.Document.Place(edit.From);
        Page.Document.Place(edit.To, true);
        revision++;
        clip = edit.Clipboard == null ? null : edit.Clipboard with { Revision = revision };
        pending = null;
        manualHint = false;
        mistakes = 0;
        Notice("Правка отменена");
    }
}
