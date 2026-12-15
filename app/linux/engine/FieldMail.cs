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
        else if (step.Action == FieldOp.Save && plan.SavedTemplates.TryGetValue(step.Page, out var saved))
        {
            // Saving changes the local directory. Only an explicit copy and
            // confirmed paste can add this particular file to the message.
            int bytes = System.Text.Encoding.UTF8.GetByteCount(string.Join("\n", step.Page.Rows.Select(row => row[0])));
            saved.Row[1] = "2026-11-24 09:" + Solved.ToString("00");
            saved.Row[2] = ((bytes + 1023) / 1024) + " КБ";
            ChangeFolder(saved.Folder, () => saved.Folder.StoredRows.Add(saved.Row));
        }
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
        bool editingChange = field.Length == 0 && ChangeCaretVisible;
        return new
        {
            editLine = editingChange ? ChangeLine : EditingDraft && field.Length == 0 ? UrlLine : -1,
            start = editingChange ? changeDraft.Anchor : mailUrl?.Anchor ?? 0,
            end = editingChange ? changeDraft.Caret : mailUrl?.Caret ?? 0,
            to = plan.Envelope?.To ?? Desk.Title, address = Desk.Recipient, subject = Desk.Heading,
            role = plan.Envelope?.Role ?? "", context = plan.Envelope?.Context ?? "",
            pendingLine = pending != null && !pending.Page.Files ? messageLines.Sum(s => s.Split('\n').Length) : -1,
            pendingFile = pending?.Page.Files == true ? attachments.Count : -1,
            lines = lines.SelectMany(s => s.Split('\n')).ToArray(), attachments = files.ToArray(),
            pending = pending != null, ready = Goal?.Action == FieldOp.Send && ChangeDraftProblem() == "", sent = Finished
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
