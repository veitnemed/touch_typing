using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A page in the lesson is a data source, not a browser tab. Each tab keeps
// its own route, query and selection even when two of them visit one URL.
internal sealed partial class FieldBoard
{
    private sealed record VisitPoint(FieldPage Source, int Index, bool Detail, string Query);
    private sealed class BrowserTrail
    {
        internal readonly List<VisitPoint> Back = [], Next = [];
    }
    private readonly Dictionary<FieldPage, BrowserTrail> routes = [];

    private BrowserTrail Trail(FieldPage view)
    {
        if (!routes.TryGetValue(view, out var trail)) routes[view] = trail = new();
        return trail;
    }

    private VisitPoint Here() => new(Page.Source, Page.Cursor, Page.Detail, Page.Query);

    private void DisplaySite(VisitPoint visit)
    {
        EndInput();
        Page.Mounted = visit.Source == Page ? null : visit.Source;
        Page.Query = visit.Query;
        Page.Seek(visit.Index);
        if (InternalPage(Page)) Page.Cursor = Math.Clamp(visit.Index, 0, Math.Max(0, InternalEntries(Page).Length - 1));
        Page.Detail = visit.Detail && Page.Current != null;
        Remember(Page);
        Notice("");
    }

    private void NavigateSite(FieldPage target, int index, bool detail)
    {
        var trail = Trail(Page);
        var here = Here();
        if (here.Source != target || here.Detail != detail || detail && here.Index != index)
        {
            if (trail.Back.Count == 64) trail.Back.RemoveAt(0);
            trail.Back.Add(here);
            trail.Next.Clear();
        }
        DisplaySite(new(target, index, detail, target == here.Source ? here.Query : ""));
    }

    private void BrowseHistory(bool forward)
    {
        var trail = Trail(Page);
        var steps = forward ? trail.Next : trail.Back;
        if (steps.Count == 0) return;
        (forward ? trail.Back : trail.Next).Add(Here());
        var next = steps[^1];
        steps.RemoveAt(steps.Count - 1);
        DisplaySite(next);
    }

    private void SyncHistory(FieldPage p, LabTab tab)
    {
        static string LocationOf(VisitPoint point)
        {
            var site = point.Source;
            if (site.Kind == "workday") return MailAddress(site);
            if (point.Detail && (uint)point.Index < (uint)site.StoredRows.Count)
                return site.RowAddress(site.StoredRows[point.Index]);
            return site.Path;
        }
        var trail = Trail(p);
        tab.History.Clear();
        tab.History.AddRange(trail.Back.Select(LocationOf));
        tab.HistoryIndex = tab.History.Count;
        tab.History.Add(BrowserAddress(p));
        tab.History.AddRange(trail.Next.AsEnumerable().Reverse().Select(LocationOf));
    }

    private bool FollowAddress(string path)
    {
        static string Normalize(string address) => (address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? address[8..] : address).TrimEnd('/');
        string requested = Normalize(path);
        // Only sites already issued by the lesson can be visited. A manually
        // closed tab is still a valid site, unlike a future restore/address goal.
        foreach (var target in plan.Pages.Where(p => (p.Browser || p.Kind == "workday") &&
            !temporary.ContainsKey(p) && (!p.Hidden || dismissed.Contains(p) || closed.Contains(p) &&
                !plan.Goals.Skip(Solved).Any(g => g.Action == FieldOp.Restore && g.Page == p))))
        {
            int row = target.Browser ? target.StoredRows.FindIndex(r =>
                Normalize(target.RowAddress(r)).Equals(requested, StringComparison.OrdinalIgnoreCase)) : -1;
            var url = target.Browser ? target.Path : MailAddress(target);
            if (row < 0 && !Normalize(url).Equals(requested, StringComparison.OrdinalIgnoreCase)) continue;
            NavigateSite(target, Math.Max(0, row), row >= 0);
            return true;
        }
        return false;
    }

    private FieldPage LastBrowserTab => dismissed.FirstOrDefault(p => Application(p) == "chrome");

    private bool RestoreBrowserTab()
    {
        if (LastBrowserTab is { } last)
        {
            OpenDocument(last);
            return true;
        }
        if (Goal.Action != FieldOp.Restore || !closed.Contains(Goal.Page)) return false;
        var target = Goal.Page;
        target.Hidden = false;
        closed.Clear();
        Activate(target);
        Accept();
        return true;
    }
}
