using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A page in the lesson is a data source, not a browser tab. Each tab keeps
// its own route, query and selection even when two of them visit one URL.
internal sealed partial class FieldBoard
{
    private sealed record VisitPoint(FieldPage Source, int Index, bool Detail, string Query, int Link = -1, int Match = -1);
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

    private VisitPoint Here() => new(Page.Source, Page.Cursor, Page.Detail, Page.Query, Page.WebLink, Page.WebMatch);

    private void DisplaySite(VisitPoint visit, bool followSelection = false)
    {
        if (!followSelection) ClearBrowserFind();
        EndInput();
        Page.Mounted = visit.Source == Page ? null : visit.Source;
        Page.Query = visit.Query;
        Page.Scroll = null;
        Page.WebLink = visit.Link;
        Page.WebMatch = visit.Match;
        Page.Seek(visit.Index);
        if (InternalPage(Page)) Page.Cursor = Math.Clamp(visit.Index, 0, Math.Max(0, InternalEntries(Page).Length - 1));
        Page.Detail = visit.Detail && Page.Current != null;
        Remember(Page);
        Notice("");
    }

    private void NavigateSite(FieldPage target, int index, bool detail, bool followSelection = false)
    {
        var trail = Trail(Page);
        var here = Here();
        if (here.Source != target || here.Detail != detail || detail && here.Index != index)
        {
            if (trail.Back.Count == 64) trail.Back.RemoveAt(0);
            trail.Back.Add(here);
            trail.Next.Clear();
        }
        DisplaySite(new(target, index, detail, target == here.Source ? here.Query : ""), followSelection);
    }

    // A detail opened from a pasted URL can have a blank tab or a different
    // record behind it. In that case the publication's first link is the
    // reliable keyboard route to its directory.
    private (string Key, string Label, int Times) DirectoryRoute()
    {
        if (Trail(Page).Back.LastOrDefault() is { Detail: false } last && last.Source == Page.Source)
            return ("Alt+Left", "вернуться к списку", 1);
        if (DocumentFor(Page)?.Links is not { Length: > 0 } links)
            return ("Alt+Left", "вернуться к списку", 1);
        if (Page.WebLink == 0) return ("Enter", $"открыть «{links[0].Label}»", 1);
        return ("Tab", $"к ссылке «{links[0].Label}»", Page.WebLink < 0 ? 1 : links.Length - Page.WebLink);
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

    private static bool SameBrowserAddress(string address, string expected)
    {
        static (string Host, string Path) Split(string input)
        {
            if (input.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) input = input[8..];
            int start = input.IndexOfAny(['/', '?', '#']);
            if (start < 0) return (input, "");
            string host = input[..start], path = input[start..];
            return (host, path == "/" ? "" : path);
        }
        var requested = Split(address);
        var stored = Split(expected);
        return requested.Host.Equals(stored.Host, StringComparison.OrdinalIgnoreCase) && requested.Path == stored.Path;
    }

    private bool FollowAddress(string path)
    {
        // Only sites already issued by the lesson can be visited. A manually
        // closed tab is still a valid site, unlike a future restore/address goal.
        foreach (var target in plan.Pages.Where(p => (p.Browser || p.Kind == "workday") &&
            !temporary.ContainsKey(p) && (!p.Hidden || dismissed.Contains(p) || closed.Contains(p) &&
                !plan.Goals.Skip(Solved).Any(g => g.Action == FieldOp.Restore && g.Page == p))))
        {
            int row = target.Browser ? target.StoredRows.FindIndex(r =>
                SameBrowserAddress(path, target.RowAddress(r))) : -1;
            var url = target.Browser ? target.Path : MailAddress(target);
            if (row < 0 && !SameBrowserAddress(path, url)) continue;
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
            if (temporary.ContainsKey(last) && !RoomForView)
            {
                Notice("Освободите место для закрытой вкладки");
                return true;
            }
            OpenDocument(last);
            return true;
        }
        if (Goal.Action != FieldOp.Restore || !closed.TryPeek(out var target) || target != Goal.Page) return false;
        closed.Pop();
        target.Hidden = false;
        Activate(target);
        Accept();
        return true;
    }
}
