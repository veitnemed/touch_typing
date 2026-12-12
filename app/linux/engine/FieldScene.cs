using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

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
        Remember(p);
    }

    private static string MailAddress(FieldPage p) => "https://mail.practice.local/drafts/" + p.Recipient.Split('@')[0];
    private static string BrowserAddress(FieldPage p) => p.Source.Kind == "workday" ? MailAddress(p.Source) : p.Address;

    private LabTab Document(FieldPage p)
    {
        bool notebook = app == "code" && p == Desk;
        string url = p.Files ? FolderPath(p) : p.Kind == "code" ?
            "/home/student/project/" + p.Path.Replace(" / ", "/") : BrowserAddress(p);
        string body = p.Editor ? p.Document.Text : notebook ? NotebookJson() : "";
        if (!documents.TryGetValue(p, out var tab))
        {
            documents[p] = tab = new LabTab(p.Title, url, body) { Id = "doc-" + ++nextDocumentId };
        }
        tab.Title = ViewTitle(p);
        tab.Url = url;
        if (body != tab.Body)
        {
            tab.Body = body;
            if (notebook) tab.Notebook = EditorNotebook.Open(url, body);
        }
        if (!p.Dirty) tab.SavedBody = body;
        if (tab.Notebook != null)
        {
            tab.Notebook.Selected = Math.Clamp(selectedCell, 0, tab.Notebook.Count - 1);
            tab.Notebook.Counter = executions;
        }
        if (p.Editor)
        {
            tab.Position.Anchor = p.Document.Anchor;
            tab.Position.Caret = p.Document.Caret;
        }
        if (p.Browser || p.Kind == "workday") SyncHistory(p, tab);
        return tab;
    }

    // Use real nbformat so the two notebook surfaces share cell IDs,
    // execution counts, errors, syntax runs and output semantics.
    private string NotebookJson() => JsonSerializer.Serialize(new
    {
        nbformat = 4, nbformat_minor = 5, metadata = new { },
        cells = ProjectCells().Select((c, i) => new
        {
            id = "step-" + i, cell_type = "code", source = c.Code, metadata = new { },
            execution_count = c.Execution == 0 ? (int?)null : c.Execution,
            outputs = c.Output.Length == 0 ? Array.Empty<object>() : c.Status == "error"
                ? new object[] { new { output_type = "error", ename = "Проверьте фрагмент", evalue = c.Output,
                    traceback = new[] { c.Output } } }
                : new object[] { new { output_type = "stream", name = "stdout", text = c.Output } }
        })
    });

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
        if (InternalPage(p))
        {
            entries = InternalEntries(p);
            cursor = editing == "history" || entries.Length == 0 ? -1 : Math.Min(p.Cursor, entries.Length - 1);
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
        object page = new
        {
            heading = p == Page ? frame.Heading : p.Source.Heading, title = ViewTitle(p), columns, rows, cursor, anchor,
            role = p.Source == Desk ? (p.Source.Kind == "workday" ? "mail" : "review") : p.Detail ? "detail" : "list",
            submitted = p.Source == Desk && Finished, grid = p.Files && grid,
            mail = p.Source == Desk && p.Source.Kind == "workday" ? Draft() : null, confirmation = Confirmation(p),
            canAccept = p.Source == Desk && pending != null, canSubmit = p.Source == Desk && Goal?.Action == FieldOp.Run,
            fileMenu = p.Files && active ? MenuSnapshot() : null, navigation, extensions,
            properties = p.Files && active ? DetailsSnapshot() : null,
            breadcrumbs = p.Files ? Breadcrumbs(p) : [],
            sort = p.Files ? Visit(p.Source).Sort : "", descending = p.Files && Visit(p.Source).Descending, zoom = p.Files ? zoom : 0,
            selected = p.Files ? SelectedItems(p, editing, cursor) : [],
            starred = p.Files ? starred.ToArray() : [],
            p.Detail, bookmarked = bookmarks.Contains(p.Address), kind = p.Source.Kind, field = editing,
            input = active ? frame.Input : "", inputAnchor = active ? frame.InputAnchor : -1,
            caret = active ? frame.Caret : 0, frame.Clipboard, tabs
        };
        return window.Snapshot(active, entries, project, files.Where(q => q.Dirty).Select(q => q.Title), [],
            window.App == "code" ? p.Path.Split(" / ")[0] : "", window.App == "code" ? p.Title : "",
            windowsPath: p.Files && windows ? FolderAddress(p) : null, explorerEntries: explorer,
            canPasteCell: clip != null, fileManager: manager, chromeMenu: desktop.FieldMenu(window),
            tabSearch: desktop.FieldTabSearch(window), fieldPage: InternalPage(p) ? null : page);
    }

    protected override object Scene(FieldFrame f)
    {
        desktop.Clipboard = f.Clipboard;
        desktop.Switcher = preview >= 0 && previewAlt;
        desktop.SwitchTarget = desktop.Switcher ? Host(recent[preview]).Id : null;
        desktop.SwitchChoices = desktop.Switcher ? recent.Select(q => Host(q).Id).Distinct().ToArray() : [];
        return desktop.Snapshot(presentationApp: InDesktop ? windows ? "windows" : "ubuntu" : app,
            projectWindow: window => MissionWindow(window, f));
    }
}
