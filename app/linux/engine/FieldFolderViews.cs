using System;
using System.Linq;

namespace TouchTypingStudio;

// A folder belongs to the practice filesystem. A window only owns its
// location, history, selection and focus, even when two windows show it.
internal sealed partial class FieldBoard
{
    private int nextExtraWindow;


    private void SaveFileAddress()
    {
        if (Page.Files && field == "address") Visit(Page).AddressDraft = input;
    }

    private void RestoreFileAddress()
    {
        if (!Page.Files || field.Length > 0 || Visit(Page).AddressDraft is not { } address) return;
        Visit(Page).AddressDraft = null;
        field = "address";
        input = address;
    }

    private void FocusFileAddress()
    {
        if (field == "address") input.Select(0, input.Text.Length);
        else BeginInput("address", FolderAddress(Page));
    }

    private string ViewTitle(FieldPage view) => view.Files ? FolderCaption(view) : view.Source.Title;
    private bool At(FieldPage source) => Page.Source == source && (!Page.Files || Visit(Page).Location == null);

    private bool ForAddress(FieldPage page) => page.Files && temporary.ContainsKey(page) &&
        Visit(page).SeparateWindow == windows;

    private void NewFolderView(bool separate)
    {
        if (!RoomForView)
        {
            Notice("Закройте лишнее окно или вкладку через Ctrl+W");
            return;
        }
        var original = Page;
        var source = original.Source;
        var view = new FieldPage(source.Title, source.Path, source.Kind, source.Heading, source.Columns)
        {
            Mounted = source
        };
        temporary.Add(view, separate ? "extra-" + ++nextExtraWindow : HostKey(original));
        plan.Pages.Add(view);
        var visit = Visit(view);
        visit.Location = Visit(original).Location;
        visit.SeparateWindow = separate;
        Activate(view);
    }

    // Restoring hidden documents needs a slot even after someone has
    // filled every other slot with new windows or tabs.
    private bool RoomForView => Visible.Length + dismissed.Count(p => !temporary.ContainsKey(p)) +
        plan.Goals.Skip(Solved).Count(g => g.Action == FieldOp.Restore && g.Page.Hidden) < 9;

    // Resolve in the tab where the URL or folder path was entered. Keep its
    // identity, position and any tiling while binding it to the lesson source.
    private void ResolveAddress(FieldPage target)
    {
        var current = Page;
        if (current.Files)
        {
            var visit = Visit(current);
            visit.Back.Push(FolderPath(current));
            visit.Forward.Clear();
            visit.Location = null;
            visits.Remove(current);
            visits[target] = visit;
            target.FileWindow = temporary[current];
        }
        else
        {
            NavigateSite(target, 0, false);
            if (routes.Remove(current, out var trail)) routes[target] = trail;
        }
        temporary.Remove(current);
        target.Hidden = false;
        int original = plan.Pages.IndexOf(target);
        plan.Pages[plan.Pages.IndexOf(current)] = target;
        plan.Pages.RemoveAt(original);
        recent[0] = target;
        if (documents.Remove(current, out var tab)) documents[target] = tab;
        FocusPage(target);
    }

    private bool EnterDeliveryFolder()
    {
        var old = FolderPath(Page);
        var visit = Visit(Page);
        visit.Back.Push(old);
        visit.Forward.Clear();
        foreach (var other in plan.Pages.Where(q => q != Page && q.Files && q.Source == Desk))
        {
            // A second view of Documents remains at the parent, including
            // when the learner used a newly opened tab to enter the folder.
            Visit(other).Location ??= old;
            other.Seek(0);
        }
        Desk.StoredRows.Clear();
        Page.Seek(0);
        Desk.Title = Goal.Value;
        Desk.Path += (windows ? "\\" : "/") + Goal.Value;
        Desk.Heading = Goal.Value;
        Page.Query = "";
        ClearFileSearchSelection();
        EndInput();
        Accept();
        return true;
    }

    // Reconcile cursor and selections by object identity, not by the indices
    // left behind after sorting, moving or undoing an operation in another tab.
    private void ChangeFolder(FieldPage source, Action change = null)
    {
        var views = plan.Pages.Where(p => p.Files && p.Source == source && Visit(p).Location == null).Select(p => new
        {
            View = p,
            p.Cursor,
            p.Current,
            Anchor = p.Anchor < 0 ? null : p.Rows.ElementAtOrDefault(p.Anchor),
            Selection = p.Selected.Select(i => p.Rows[i]).ToHashSet()
        }).ToArray();
        change?.Invoke();
        SortFolderRows(source);
        foreach (var state in views)
        {
            var view = state.View;
            int cursor = view.Rows.IndexOf(state.Current);
            view.Seek(cursor >= 0 ? cursor : state.Cursor);
            state.Selection.IntersectWith(view.Rows);
            int anchor = view.Rows.IndexOf(state.Anchor);
            if (anchor >= 0 && cursor >= 0 &&
                state.Selection.Count == Math.Abs(anchor - cursor) + 1 &&
                view.Rows.Skip(Math.Min(anchor, cursor)).Take(state.Selection.Count).All(state.Selection.Contains))
                view.Anchor = anchor;
            else if (state.Selection.Count != 1 || !state.Selection.Contains(view.Current))
                view.Marked = state.Selection;
        }
    }

    private void SelectFiles(string[][] rows)
    {
        int first = Page.Rows.FindIndex(rows.Contains);
        if (first < 0) return;
        ClearFileSearchSelection();
        Page.Seek(first);
        if (rows.Length > 1) Page.Marked = rows.ToHashSet();
    }
}
