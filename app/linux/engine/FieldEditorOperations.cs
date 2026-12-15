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
        var original = Page.Document;
        int start = Page.Offset(source);
        (Page.Rows[source], Page.Rows[target]) = (Page.Rows[target], Page.Rows[source]);
        Page.Seek(target);
        // Preserve a partial or reversed selection as well as a bare caret.
        // The adjacent row may have a different length. SelectText also
        // accounts for a whole-line selection ending at the next line's start.
        int shift = Page.Offset(target) - start;
        Page.SelectText(original.Anchor + shift, original.Caret + shift);
        CommitEdit();
    }

    private bool AtMark => Goal.Diagnostic is { } gap && AtTarget() && Page.Document.Anchor == Page.Document.Caret &&
        Page.Document.Caret == Page.Offset(Goal.Index) + gap.Column;

    private bool IssueOpen => Page.Editor && Page.Document.FocusStart >= 0;

    private object CurrentIssue(FieldGoal[] issues)
    {
        if (!IssueOpen) return null;
        int index = Array.FindIndex(issues, issue => CompareIssue(issue) == 0);
        if (index < 0) return null;
        return new { position = Page.Document.FocusStart, number = index + 1, total = issues.Length,
            message = issues[index].Diagnostic.Problem, file = Page.Title };
    }

    private FieldGoal[] PendingIssues() => plan.Goals.Skip(completed).Where(goal => goal.Action == FieldOp.InsertMark)
        .OrderBy(goal => plan.Pages.IndexOf(goal.Page)).ThenBy(goal => goal.Index).ToArray();

    private int CompareIssue(FieldGoal problem)
    {
        int file = plan.Pages.IndexOf(problem.Page).CompareTo(plan.Pages.IndexOf(Page));
        return file != 0 ? file : (problem.Page.Offset(problem.Index) + problem.Diagnostic.Column).CompareTo(Page.Document.Caret);
    }

    private int IssueIndex(FieldGoal[] issues, bool backwards)
    {
        // A newly opened diagnostic jumps to the gap under the caret first.
        // Another press in the same visit advances even for a zero-width gap.
        if (!IssueOpen)
        {
            int here = Array.FindIndex(issues, issue => CompareIssue(issue) == 0);
            if (here >= 0) return here;
        }
        int next = backwards ? Array.FindLastIndex(issues, issue => CompareIssue(issue) < 0) :
            Array.FindIndex(issues, issue => CompareIssue(issue) > 0);
        return next >= 0 ? next : backwards ? issues.Length - 1 : 0;
    }

    private (string Chord, int Presses) IssueRoute(FieldGoal goal)
    {
        var issues = PendingIssues();
        int target = Array.FindIndex(issues, issue => issue.Row == goal.Row && issue.Page == goal.Page);
        int count = issues.Length;
        int forward = (target - IssueIndex(issues, false) + count) % count + 1;
        int backward = (IssueIndex(issues, true) - target + count) % count + 1;
        return forward <= backward ? ("F8", forward) : ("Shift+F8", backward);
    }

    private void VisitIssue(bool backwards)
    {
        var issues = PendingIssues();
        if (issues.Length == 0) { Notice("В открытых файлах нет активных ошибок"); return; }
        var issue = issues[IssueIndex(issues, backwards)];
        Page.Document.Mark(-1, -1);
        OpenDocument(issue.Page);
        Page.Seek(issue.Index);
        int start = Page.Document.Caret + issue.Diagnostic.Column;
        Page.Document.Place(start);
        Page.Document.Mark(start, start);
        if (Goal.Action == FieldOp.FindIssue && Goal.Row == issue.Row && Goal.Page == issue.Page) Accept();
        else Notice(issue.Diagnostic.Problem);
    }

    private void FillGap(char key)
    {
        if (!AtMark) { Reject("Вернитесь к отмеченному пропуску через F8 или Shift+F8"); return; }
        var gap = Goal.Diagnostic;
        if (key != gap.Mark) { Reject("Знак не подошёл"); return; }
        BeginEdit();
        int caret = Page.Document.Caret;
        Page.Current[0] = Page.Current[0].Insert(gap.Column, key.ToString());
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
