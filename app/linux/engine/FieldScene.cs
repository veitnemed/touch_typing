using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// The lesson owns the data and the success criteria. The ordinary desktop
// owns the window manager and exposes exactly the same application snapshots
// as the free Live workspace.
internal sealed partial class FieldBoard
{
    private readonly LabScene desktop;
    private int nextWindowId, nextDocumentId;
    private readonly Dictionary<string, LabWindow> hosts = [];
    private readonly Dictionary<FieldPage, LabTab> documents = [];
    private bool InDesktop => app is "ubuntu" or "windows" or "workday" or "circle";

    private string HostKey(FieldPage p) => temporary.TryGetValue(p, out var owner) ? owner :
        p.FileWindow ?? p.Kind;
    private static string Application(FieldPage p) => p.Files ? "files" : p.Kind == "code" ? "code" : "chrome";
    private LabWindow Host(FieldPage p) => hosts[HostKey(p)];
    private FieldPage Front(LabWindow w) => recent.FirstOrDefault(p => hosts.GetValueOrDefault(HostKey(p)) == w);
    private FieldPage[] Hosted(LabWindow w) => Visible.Where(p => hosts.GetValueOrDefault(HostKey(p)) == w).ToArray();

    private void BindWindows()
    {
        var visible = Visible;
        foreach (var group in visible.GroupBy(HostKey))
        {
            if (!hosts.TryGetValue(group.Key, out var host))
            {
                var page = group.First();
                host = new LabWindow(Application(page), ++nextWindowId, 0)
                {
                    State = "maximized",
                    Title = page.Files ? windows ? "Проводник" : "Файлы" : page.Kind == "code"
                        ? "Visual Studio Code" : "Google Chrome"
                };
                hosts.Add(group.Key, host);
            }
            if (!desktop.Windows.Contains(host)) desktop.Windows.Add(host);
        }
        desktop.Windows.RemoveAll(w => Front(w) == null);
        if (desktop.ActiveWindow == null || desktop.Active == null)
            desktop.Activate(Host(Page));
    }

    private void FocusPage(FieldPage p)
    {
        if (!hosts.ContainsKey(HostKey(p)) || !desktop.Windows.Contains(Host(p))) BindWindows();
        var host = Host(p);
        if (desktop.DesktopOverlay.Length > 0) desktop.Apply("win-cancel");
        desktop.Activate(host);
        if (p == Page) RestoreFileAddress();
    }

    private static string MailAddress(FieldPage p) => "https://mail.practice.local/drafts/" + p.Recipient.Split('@')[0];
    private static string BrowserAddress(FieldPage p) => p.Source.Kind == "workday" ? MailAddress(p.Source) : p.Address;

    private LabTab Document(FieldPage p)
    {
        bool notebook = UsesNotebook && p == Desk;
        string url = p.Files ? FolderPath(p) : p.Kind == "code" ?
            "/home/student/project/" + p.Path.Replace(" / ", "/") : BrowserAddress(p);
        string body = p.Editor ? p.Document.Text : notebook ? this.notebook.Document.Pack() : "";
        if (!documents.TryGetValue(p, out var tab))
        {
            documents[p] = tab = new LabTab(p.Title, url, body) { Id = "doc-" + ++nextDocumentId };
        }
        tab.Title = ViewTitle(p);
        tab.Url = url;
        if (body != tab.Body) tab.Body = body;
        if (notebook) tab.Notebook = this.notebook.Document;
        else if (!p.Dirty) tab.SavedBody = body;
        if (p.Editor)
        {
            tab.Position.Anchor = p.Document.Anchor;
            tab.Position.Caret = p.Document.Caret;
        }
        if (p.Browser || p.Kind == "workday") SyncHistory(p, tab);
        return tab;
    }

    private object MissionWindow(LabWindow window, FieldFrame frame)
    {
        FieldPage p = Front(window);
        bool active = window == desktop.Active;
        var pages = Hosted(window);
        var (columns, rows, cursor, anchor) = Content(p);
        window.Tabs.Clear();
        window.Tabs.AddRange(pages.Select(Document));
        window.ActiveTab = Array.IndexOf(pages, p);
        if (p.Files) window.Title = FolderCaption(p) + (windows ? " — Проводник" : " — Файлы");
        else if (window.App == "chrome") window.Title = ViewTitle(p) + " — Google Chrome";
        else window.Title = p.Title + " — Visual Studio Code";
        window.SavedBookmarks.UnionWith(bookmarks);
        string editing = active && p == Page ? field : "";
        window.Focus = editing switch
        {
            "find" => p.Files ? "file-search" : "find",
            "results" => "file-results",
            "tabs" => "tab-search", "history" => "history",
            "quick" => "quick-open", "line" => "goto-line",
            "address" => p.Files ? "file-address" : "url",
            "rename" or "folder" => "file-name",
            _ => "body"
        };
        window.Find = p.Query;
        window.Query = p.Query;
        window.Status = editing switch
        {
            "find" when p.Editor && !string.IsNullOrEmpty(frame.Input) => EditorFindStatus(p.Document, frame.Input),
            "folder" => "Имя новой папки", "rename" => "Введите новое имя файла",
            _ => p.Editor && p.Dirty ? "Есть несохранённые изменения" : "Готово"
        };
        if (window.Focus != "body")
        {
            window.Input = frame.Input;
            window.Select(Math.Max(0, frame.InputAnchor), frame.Caret);
        }
        LabEntry[] entries = [];
        object manager = null;
        if (p.Files)
        {
            window.Folder = FolderPath(p);
            entries = FolderItems(p, editing, ref cursor, ref anchor);
            manager = FolderInfo(p, window);
        }
        var files = window.App == "code" ? ProjectFiles : [];
        var project = files.Select(q => q.Title).ToArray();
        LabEntry[] explorer = files.Select(q => new LabEntry(q.Title, Document(q).Url, "file")).ToArray();
        if (editing == "quick")
            entries = QuickMatches().Select(q => new LabEntry(q.Title, Document(q).Url, "file")).ToArray();
        bool historyPage = p.Source.Path == "chrome://history";
        string visitControl = historyPage ? (active && p == Page ? HistoryFocus : "") : null;
        if (InternalPage(p))
        {
            entries = InternalEntries(p);
            cursor = entries.Length == 0 || historyPage && !(active && InHistoryRow) ? -1 : Math.Min(p.Cursor, entries.Length - 1);
        }
        window.Item = editing == "quick" ? (entries.Length > 0 ? quickIndex : -1) : cursor;
        if (window.App == "chrome")
        {
            window.ClosedTabs.Clear();
            if (Goal?.Action == FieldOp.Restore && closed.Contains(Goal.Page)) window.ClosedTabs.Push(Document(Goal.Page));
            if (LastBrowserTab is { } last) window.ClosedTabs.Push(Document(last));
        }
        var tabs = !p.Files || windows || pages.Length == 1 ? [] :
            pages.Select(q => new { title = FolderCaption(q), index = Array.IndexOf(Visible, q), active = q == p }).ToArray();
        var issues = p.Editor ? PendingIssues() : [];
        object page = new
        {
            heading = p == Page ? frame.Heading : p.Source.Heading, title = ViewTitle(p), columns, rows, cursor, anchor,
            role = p.Source == Desk ? (p.Source.Kind == "workday" ? "mail" : "review") : p.Detail ? "detail" : "list",
            dossier = p.Source == Desk && plan.Dossier != null ? DossierView(plan.Dossier) : null,
            submitted = p.Source == Desk && Finished, grid = p.Files && grid,
            mail = p.Source == Desk && p.Source.Kind == "workday" ? Draft() : null, confirmation = Confirmation(p),
            canAccept = p.Source == Desk && pending != null, canSubmit = p.Source == Desk && Goal?.Action == FieldOp.Run,
            fileMenu = p.Files && active ? MenuSnapshot() : null, navigation, extensions,
            fileToolbar = p.Files && active && fileControl != FileControl.List
                ? fileControl.ToString().ToLowerInvariant() : null,
            properties = p.Files && active ? DetailsSnapshot() : null,
            breadcrumbs = p.Files ? Breadcrumbs(p) : [],
            sort = p.Files ? Visit(p.Source).Sort : "", descending = p.Files && Visit(p.Source).Descending, zoom = p.Files ? zoom : 0,
            diagnostics = issues.Length == 0 ? [] : issues.Where(g => g.Page == p)
                .Select(g => g.Page.Offset(g.Index) + g.Diagnostic.Column).ToArray(),
            activeIssue = p == Page && active && editing == "" && issues.Length > 0 ? CurrentIssue(issues) : null,
            selected = p.Files ? SelectedItems(p, editing, cursor) : [],
            starred = p.Files ? starred.ToArray() : [],
            web = DocumentFor(p)?.Snapshot(p, editing == "find", active && editing == ""),
            p.Detail, bookmarked = bookmarks.Contains(p.Address), kind = p.Source.Kind, field = editing,
            input = active ? frame.Input : "", inputAnchor = active ? frame.InputAnchor : -1,
            caret = active ? frame.Caret : 0, frame.Clipboard, tabs
        };
        return window.Snapshot(active, entries, project, files.Where(q => q.Dirty).Select(q => q.Title), [],
            window.App == "code" ? p.Path.Split(" / ")[0] : "", window.App == "code" ? p.Title : "",
            windowsPath: p.Files && windows ? FolderAddress(p) : null, explorerEntries: explorer,
            canPasteCell: notebookClipboard.Cells.Length > 0, fileManager: manager, chromeMenu: desktop.FieldMenu(window),
            tabSearch: desktop.FieldTabSearch(window), fieldPage: InternalPage(p) ? null : page,
            historyFocus: visitControl, historyChecked: historyPage ? historyChecks.ToArray() : null,
            historyOptions: historyPage && active && historyOptions, visitQuery: historyPage ? p.Query : null);
    }

    protected override object Scene(FieldFrame f)
    {
        desktop.Clipboard = f.Clipboard;
        desktop.Switcher = preview >= 0 && previewAlt;
        desktop.SwitchTarget = desktop.Switcher ? Host(recent[preview]).Id : null;
        desktop.SwitchChoices = desktop.Switcher ? recent.Select(q => Host(q).Id).Distinct().ToArray() : [];
        return desktop.Snapshot(presentationApp: InDesktop ? windows ? "windows" : "ubuntu" : app,
            projectWindow: window => MissionWindow(window, f), pendingProblems: app == "code" ? PendingIssues().Length : null);
    }
}
