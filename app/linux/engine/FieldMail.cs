using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A message is entirely local. Its contents come from the documents the
// learner actually selected. Closing a tab must not discard a draft.
internal sealed partial class FieldBoard
{
    private readonly List<string> messageLines = [], attachments = [];

    private void AppendDraft(FieldGoal step)
    {
        if (Desk.Kind != "workday") return;
        if (step.Action is FieldOp.Copy or FieldOp.Link && pending != null)
        {
            if (pending.Page.Files) attachments.AddRange(pending.Rows.Select(row => row[0]));
            else messageLines.Add(pending.Text);
        }
        else if (step.Action == FieldOp.Bookmark && plan.StaleUrl.Length == 0) messageLines.Add(Page.Address);
        else if (step.Action == FieldOp.Save) attachments.Add(step.Page.Title);
    }

    private object Draft()
    {
        var lines = messageLines.AsEnumerable();
        var files = attachments.AsEnumerable();
        if (pending != null)
        {
            if (pending.Page.Files) files = files.Concat(pending.Rows.Select(row => row[0]));
            else lines = lines.Append(pending.Text);
        }
        return new
        {
            editLine = EditingDraft && field == "" ? UrlLine : -1,
            start = mailUrl?.Anchor ?? 0, end = mailUrl?.Caret ?? 0,
            to = Desk.Title, address = Desk.Recipient, subject = Desk.Heading,
            lines = lines.SelectMany(s => s.Split('\n')).ToArray(), attachments = files.ToArray(),
            pending = pending != null, ready = Goal?.Action == FieldOp.Send, sent = Finished
        };
    }

    private bool PagePointer(string action)
    {
        if (field != "" || InternalPage(Page) || !IsSite) return false;
        if (action == "back" && Page.Detail)
        {
            // The site's own link always returns to its list, even when
            // this detail was opened directly from a bookmark or history.
            if (Trail(Page).Back.LastOrDefault() is { Detail: false } last && last.Source == Page.Source)
                BrowseHistory(false);
            else NavigateSite(Page.Source, Page.Cursor, false);
            return true;
        }
        if (!At(Desk)) return false;
        if (action == "send" && Goal.Action == FieldOp.Send) return Input(Press("Enter", ctrl:true));
        if (action == "submit" && Goal.Action == FieldOp.Run || action == "accept" && pending != null)
            return Input(Press("Enter"));
        return false;
    }
}
