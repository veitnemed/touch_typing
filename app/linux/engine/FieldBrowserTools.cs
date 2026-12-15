using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Normal Chrome popups, including their disabled items and keyboard focus,
// are shared with the full lab. The only difference is where the chosen
// command gets its content: addresses can resolve only inside this mission.
internal sealed partial class LabScene
{
    internal object FieldMenu(LabWindow w) => ChromeMenuSnapshot(w);
    internal object FieldTabSearch(LabWindow w) => ChromeTabsSnapshot(w);

    internal static int[] FilteredTabs(LabWindow w) => TabSearchRows(w).Select(row => row.Index).ToArray();
    internal string MenuAction(LabWindow w, int index) =>
        ChromeMenuEntries(w).ElementAtOrDefault(index) is { Enabled:true } row ? row.Action : "";
}

internal sealed partial class FieldBoard
{
    private readonly Dictionary<FieldPage, string> temporary = [];
    private readonly List<LabEntry> history = [];
    private readonly FieldPage browserHome = new("Новая вкладка", "about:blank", "chrome", "Новая вкладка");
    private static bool InternalPage(FieldPage p) => p.Source.Path.StartsWith("chrome://") || p.Source.Path == "about:blank";
    private bool IsSite => Page.Browser || Page.Kind == "workday";
    private bool NewBrowserTab => Page.Source == Page && Page.Path == "about:blank" && temporary.ContainsKey(Page);

    private void Remember(FieldPage p)
    {
        if (!p.Source.Browser || InternalPage(p)) return;
        string address = BrowserAddress(p);
        history.RemoveAll(e => e.Path == address);
        string title = p.Detail && p.Current != null ? p.Current[1] + " · " + p.Source.Title : p.Source.Title;
        history.Insert(0, new(title, address, "history", new Uri(address).Host));
        if (history.Count > 64)
        {
            historyChecks.Remove(history[^1].Path);
            history.RemoveAt(history.Count - 1);
        }
    }

    private void OpenTemporary(string uri, string title)
    {
        var existing = temporary.Keys.FirstOrDefault(q => !q.Hidden && q.Source.Path == uri && HostKey(q) == HostKey(Page));
        if (existing != null && uri != "about:blank") Activate(existing);
        else
        {
            if (!RoomForView) { Notice("Закройте свободную вкладку, чтобы открыть новую"); return; }
            var p = new FieldPage(title, uri, "chrome", title);
            temporary.Add(p, HostKey(Page));
            plan.Pages.Add(p);
            Activate(p);
        }
        if (uri == "about:blank") BeginInput("address");
        else if (uri == "chrome://history") BeginInput("history", Page.Query);
    }

    private void RemoveTemporary(FieldPage p)
    {
        if (!temporary.Remove(p, out var owner)) return;
        bool current = p == Page;
        recent.Remove(p);
        plan.Pages.Remove(p);
        documents.Remove(p);
        addressDrafts.Remove(p);
        visits.Remove(p);
        routes.Remove(p);
        if (p.Files && owner.StartsWith("extra-", StringComparison.Ordinal) && !plan.Pages.Any(q => HostKey(q) == owner)
            && hosts.Remove(owner, out var draft)) desktop.Windows.Remove(draft);
        if (current) EndInput();
        BindWindows();
        if (current) { FocusPage(Page); Notice(""); }
    }

    private bool CloseBrowserTab(FieldPage page, bool transient)
    {
        addressDrafts.Remove(page);
        bool active = page == Page;
        var tabs = Hosted(Host(page));
        int index = Array.IndexOf(tabs, page);
        var adjacent = tabs.ElementAtOrDefault(index + 1) ?? tabs.ElementAtOrDefault(index - 1);
        var trail = Trail(page);
        bool visited = page.Source.Path != "about:blank" || trail.Back.Concat(trail.Next).Any(point => point.Source.Path != "about:blank");
        if (transient && !visited) RemoveTemporary(page);
        else
        {
            page.Hidden = true;
            dismissed.Push(page);
            recent.Remove(page);
            if (active) EndInput();
            ForgetOldTemporaryTabs();
            BindWindows();
        }
        if (active)
        {
            if (adjacent != null) Activate(adjacent);
            else FocusPage(Page);
        }
        if (Goal.Action == FieldOp.Close && page == Goal.Page && page.Source == Goal.Page) Accept();
        else Notice("Закрыто: " + ViewTitle(page));
        return true;
    }

    private void ForgetOldTemporaryTabs()
    {
        var expired = dismissed.Where(p => temporary.ContainsKey(p)).Skip(12).ToArray();
        if (expired.Length == 0) return;
        var remaining = dismissed.Where(p => !expired.Contains(p)).Reverse().ToArray();
        dismissed.Clear();
        foreach (var page in remaining) dismissed.Push(page);
        foreach (var page in expired) RemoveTemporary(page);
    }

    private bool BrowserTabs(string action, int index)
    {
        if (field == "tabs" && action == "open") { EndInput(); return true; }
        if (action == "open") { BeginInput("tabs"); Host(Page).TabSearchIndex = 0; return true; }
        if (field != "tabs" || action != "select") return false;
        var w = Host(Page);
        int[] matching = MatchingTabs(w);
        if ((uint)index >= (uint)matching.Length)
        {
            Notice("Подходящих вкладок нет. Измените запрос.");
            return false;
        }
        var target = Hosted(w)[matching[index]];
        bool narrowed = input.Text.Trim().Length != 0 && matching.Length < w.Tabs.Count;
        EndInput();
        Activate(target);
        if (Goal.Action == FieldOp.FindTab)
        {
            if (!narrowed) Notice("Отфильтруйте вкладки по названию или адресу");
            else if (!At(Goal.Page)) Reject("Откройте через поиск вкладку «" + Goal.Page.Title + "»");
            else Accept();
        }
        return true;
    }

    // Input playback and a live keyboard must see identical search results
    // even if the client did not request a snapshot between consecutive keys.
    private int[] MatchingTabs(LabWindow w)
    {
        w.Tabs.Clear();
        w.Tabs.AddRange(Hosted(w).Select(Document));
        w.Input = input.Text;
        return LabScene.FilteredTabs(w);
    }

    private void SeedHistory()
    {
        foreach (var goal in plan.Goals.Where(g => g.Action == FieldOp.InHistory))
        {
            foreach (var row in goal.Page.Rows)
                history.Insert(0, new(row[1] + " · " + row[2],
                    goal.Page.RowAddress(row), "history", new Uri(goal.Page.Path).Host));
        }
    }

    private bool OpenVisit(string path)
    {
        bool fromHistory = Page.Source.Path == "chrome://history";
        if (!FollowAddress(path)) return false;
        if (fromHistory && Goal.Action == FieldOp.InHistory)
        {
            if (At(Goal.Page) && Page.Detail && Page.Current == Goal.Row) Accept();
            else Reject("Проверьте номер и адрес в истории");
        }
        return true;
    }

    private LabEntry[] InternalEntries(FieldPage p) => p.Source.Path switch
    {
        "chrome://history" => history.Where(e => e.Title.Contains(p.Query, StringComparison.OrdinalIgnoreCase) ||
            e.Path.Contains(p.Query, StringComparison.OrdinalIgnoreCase)).ToArray(),
        "chrome://bookmarks" => history.Where(e => bookmarks.Contains(e.Path)).ToArray(),
        _ => []
    };

    private bool BrowserPointer(string action, int slot = -1)
    {
        if (!IsSite) return false;
        var w = Host(Page);
        if (action == "menu-option")
        {
            if (w.ChromeMenuSelection < 0) return false;
            action = desktop.MenuAction(w, slot);
            if (action == "") return false;
            w.ChromeMenuSelection = -1;
        }
        switch (action)
        {
            case "menu": case "menu-prev": case "menu-next":
                return desktop.ChromeSurfacePointer(w.Id, action, -1);
            case "address": case "page-search": FocusBrowserAddress(); break;
            case "history": OpenTemporary("chrome://history", "История"); break;
            case "downloads": OpenTemporary("chrome://downloads", "Загрузки"); break;
            case "bookmark-manager": OpenTemporary("chrome://bookmarks", "Закладки"); break;
            case "page-entry":
                var entries = InternalEntries(Page);
                return (uint)slot < (uint)entries.Length && OpenVisit(entries[slot].Path);
            case "saved-bookmark":
                return (uint)slot < (uint)w.SavedBookmarks.Count && FollowAddress(w.SavedBookmarks.ElementAt(slot));
            case "new-tab": OpenTemporary(browserHome.Path, browserHome.Title); break;
            case "home": NavigateSite(browserHome, 0, false); break;
            case "back": case "forward": BrowseHistory(action == "forward"); break;
            case "restore-tab": return RestoreBrowserTab();
            case "refresh": Remember(Page); Notice("Страница обновлена"); break;
            case "bookmark": BrowserKey(Press("D", ctrl:true)); break;
            case "find-next": case "find-prev": case "find-close":
                if (field != "find") return false;
                if (action == "find-close") { EndInput(); Notice(""); }
                else Find(action == "find-prev" ? -1 : 1);
                break;
            case "find":
                string target = Page.Source.Path == "chrome://history" ? "history" : "find";
                if (field == target) input.Select(0, input.Text.Length);
                else BeginInput(target, Page.Query);
                break;
            case "zoom-in": case "zoom-out": case "zoom-reset": case "bookmarks": case "fullscreen":
                return desktop.Apply(action);
            default: return false;
        }
        return true;
    }

    private bool BrowserTools(EditorKey k)
    {
        if (!IsSite) return false;
        var w = Host(Page);
        if (w.ChromeMenuSelection >= 0)
        {
            if (k.Enter) BrowserPointer("menu-option", w.ChromeMenuSelection);
            else desktop.ChromeMenuKey(k.Key, []);
            return true;
        }
        if (k.Alt && !k.Ctrl && k.Key is "Left" or "Right")
        {
            BrowseHistory(k.Key == "Right");
            return true;
        }
        if (k.Alt && !k.Ctrl && !k.Shift && k.Key is "F" or "E") return BrowserPointer("menu");
        if (k.Alt && !k.Ctrl && !k.Shift && k.Key == "D") return BrowserPointer("address");
        if (k.Alt && !k.Ctrl && !k.Shift && k.Key == "Home") return BrowserPointer("home");
        if (k.Ctrl && k.Shift && !k.Alt && k.Key == "A") return BrowserTabs("open", -1);
        if (field == "tabs")
        {
            if (k.Key == "Esc") EndInput();
            else if (k.Enter) BrowserTabs("select", w.TabSearchIndex);
            else if (k.Key is "Up" or "Down")
            {
                int count = MatchingTabs(w).Length;
                if (count > 0) w.TabSearchIndex = (w.TabSearchIndex + (k.Key == "Up" ? count - 1 : 1)) % count;
            }
            else EditBrowserInput(k);
            return true;
        }
        if (field == "address" && k.Bare && k.Key == "Esc")
        {
            EscapeBrowserAddress();
            return true;
        }
        if (k.Key == "F11") return BrowserPointer("fullscreen");
        if (k.Key == "F5") return BrowserPointer("refresh");
        if (k.Key == "F3" && !k.Ctrl && !k.Alt || k.Ctrl && !k.Alt && k.Key == "G")
        {
            if (InternalPage(Page) || Page.Query.Length == 0) return BrowserPointer("find");
            if (field != "find") BeginInput("find", Page.Query);
            Find(k.Shift ? -1 : 1);
            return true;
        }
        if (k.Ctrl && !k.Alt)
        {
            string cmd = (k.Key, k.Shift) switch
            {
                ("B", true) => "bookmarks", ("O", true) => "bookmark-manager",
                ("J", false) => "downloads", ("H", false) => "history",
                ("R", false) => "refresh", ("L", false) => "address",
                ("F", false) => "find", ("T", false) => "new-tab",
                ("=", _) or ("+", _) => "zoom-in", ("-", false) => "zoom-out",
                ("0", false) => "zoom-reset", _ => ""
            };
            if (cmd != "") return BrowserPointer(cmd);
        }
        if (!InternalPage(Page) || field is "address" or "find") return false;
        var entries = InternalEntries(Page);
        if (OnHistory) VisitKey(k, entries);
        else if (k.Key == "Esc") EndInput();
        else if (k.Bare && k.Enter && (uint)Page.Cursor < (uint)entries.Length) OpenVisit(entries[Page.Cursor].Path);
        else if (k.Key is "Tab" or "Up" or "Down" or "Home" or "End")
        {
            int delta = k.Key switch
            {
                "Home" => -entries.Length, "End" => entries.Length,
                "Up" => -1, "Tab" when k.Shift => -1, _ => 1
            };
            EndInput();
            Page.Cursor = Math.Clamp(Page.Cursor + delta, 0, Math.Max(0, entries.Length - 1));
        }
        return true;
    }
}
