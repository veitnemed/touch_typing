using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class LabScene
{
    internal string[] MatchingApplications() => OverviewApps().Select(entry => entry.Path).ToArray();
    internal string[] MatchingStartApps() => LauncherApps.Where(a => PickerMatches(StartQuery,
        a.Id, a.Title, a.Aliases, a.Id switch
        {
            "files" => "File Explorer Проводник", "terminal" => "Windows PowerShell", _ => ""
        })).Select(a => a.Id).ToArray();
}

internal sealed partial class FieldBoard
{
    protected override bool ConsumesEscape => IssueOpen || NotebookActive && notebook.ConsumesEscape || fileMenu != "" ||
        fileControl != FileControl.List || this.field.Length != 0 || preview >= 0 ||
        desktop.Overview || desktop.DesktopOverlay.Length > 0 || desktop.ChromeMenuActive || historyOptions || (Page.Files && (Visit(Page).Location != null || Page.Mounted != null && !temporary.ContainsKey(Page)));

    private void SelectApplication(string name, bool cycle = false)
    {
        var choices = recent.Where(q => Application(q) == name).DistinctBy(HostKey).ToArray();
        if (choices.Length == 0)
        {
            var closedPage = dismissed.FirstOrDefault(q => Application(q) == name);
            if (closedPage != null) { OpenDocument(closedPage); return; }
            if (desktop.DesktopOverlay.Length > 0) WindowAction("win-cancel");
            if (desktop.Overview) WindowAction("overview");
            Notice("Это приложение не открыто в задании");
            return;
        }
        Activate(choices[cycle && choices.Length > 1 && choices[0] == Page ? 1 : 0]);
        desktop.Search = "";
    }

    private bool WindowAction(string command)
    {
        if (!InDesktop || command == "") return false;
        if (!desktop.Apply(command)) return false;
        if (desktop.Active is { } w && Host(Page) != w && Front(w) is { } front)
            SwitchContent(front, focusHost: false);
        return true;
    }

    private bool Modal => this.field == "confirm" || fileMenu != "" || !windows && this.field is "folder" or "rename";
    protected override bool ToggleLauncher() => !Modal && preview < 0 &&
        WindowAction(windows ? "win-start" : "overview");

    protected override bool DesktopKey(EditorKey key)
    {
        if (!InDesktop || Modal || preview >= 0) return false;
        if (key.Key == "Space")
        {
            WindowAction(windows ? "win-layout" : "layout");
            return false;
        }
        if (key.Key == "S" && windows) return OpenStartSearch();
        if (key.Key == "E")
        {
            if (dismissed.TryPeek(out var page) && page.Files) return ReopenDocument();
            SelectApplication("files");
            if (windows && Page.Files)
            {
                var old = Page;
                NewFolderView(true);
                if (old != Page) Travel("/home/student");
            }
            return true;
        }
        if (key.Key.Length == 1 && key.Key[0] is >= '1' and <= '9')
        {
            int slot = key.Key[0] - '1';
            if (slot < desktop.Dock.Length) SelectApplication(desktop.Dock[slot], true);
            return false;
        }
        string action = key.Key switch
        {
            "Up" => windows ? "win-maximize" : "maximize",
            "Down" => windows ? "win-down" : desktop.Active?.State == "normal" ? "minimize" : "restore",
            "Left" => windows ? "win-left" : "tile-left",
            "Right" => windows ? "win-right" : "tile-right",
            "D" => windows ? "win-desktop" : "desktop",
            "H" when !windows => "minimize",
            "Tab" => windows ? "win-task-view" : "overview",
            _ => ""
        };
        return WindowAction(action);
    }

    private bool OpenStartSearch() => windows && InDesktop &&
        (desktop.DesktopOverlay == "start" || WindowAction("win-start"));

    private bool ToggleEditorSidebar(EditorKey key)
    {
        if (Page.Kind != "code" || !key.Control || key.Key != "B" || field.Length != 0) return false;
        var editor = Host(Page);
        editor.Sidebar = !editor.Sidebar;
        return true;
    }

    private bool HandleDesktop(EditorKey key)
    {
        if (preview >= 0) return false;
        if (!InDesktop) return ToggleEditorSidebar(key);
        bool start = desktop.DesktopOverlay == "start";
        if (desktop.Overview || start)
        {
            string query = start ? desktop.StartQuery : desktop.Search;
            if (key.Key == "Esc")
            {
                if (start) WindowAction("win-cancel");
                else WindowAction("overview");
                return true;
            }
            if (key.Key == "Backspace" || key.Printable.HasValue)
            {
                if (key.Key == "Backspace") query = query.Length == 0 ? "" : query[..^1];
                else if (query.Length < 64) query += key.Printable;
                if (start)
                {
                    desktop.StartQuery = query;
                    desktop.DesktopOverlaySelection = 0;
                }
                else
                {
                    desktop.Search = query;
                    desktop.OverviewIndex = 0;
                }
                return true;
            }
            bool openWindows = !start && query.Length == 0;
            string[] choices = openWindows ? desktop.Windows.Select(w => w.Id).ToArray() :
                start ? desktop.MatchingStartApps() : desktop.MatchingApplications();
            if (choices.Length == 0) return true;
            int current = start ? desktop.DesktopOverlaySelection : desktop.OverviewIndex;
            int delta = key.Key switch { "Up" or "Left" => -1, "Down" or "Right" or "Tab" => 1, _ => 0 };
            int index = (current + delta + choices.Length) % choices.Length;
            if (start) desktop.DesktopOverlaySelection = index;
            else desktop.OverviewIndex = index;
            if (key.Enter)
            {
                if (openWindows) Activate(Front(desktop.Windows[index]));
                else SelectApplication(choices[index]);
            }
            return true;
        }
        if (desktop.DesktopOverlay != "")
        {
            WindowAction(key.Key switch
            {
                "Esc" => "win-cancel", "Enter" or "NumpadEnter" => "win-overlay-open",
                "Right" or "Down" or "Tab" => "win-overlay-next",
                "Left" or "Up" => "win-overlay-prev", _ => ""
            });
            return true;
        }
        if (desktop.Active == null || desktop.ShowDesktop)
        {
            if (key.Alt && (key.Key == "Tab" || key.Ctrl && !key.Shift && key.Key is ("PageUp" or "PageDown"))) return false;
            if (key.Enter) Activate(Page);
            return true;
        }
        if (key.Alt && key.Key == "F4") { CloseDocument(Page); return true; }
        return ToggleEditorSidebar(key);
    }

    private int[] SwitchChoices() => recent.Select((p, index) => (p, index))
        .Where(item => previewAlt ? Front(Host(item.p)) == item.p : Host(item.p) == Host(Page))
        .Select(item => item.index).ToArray();

    private void PreviewSwitch(EditorKey k)
    {
        previewAlt = k.Alt;
        var choices = SwitchChoices();
        int slot = Array.IndexOf(choices, preview);
        if (slot < 0) slot = desktop.Active == null || desktop.ShowDesktop ? (k.Shift ? 0 : -1) : 0;
        preview = choices[(slot + choices.Length + (k.Shift ? -1 : 1)) % choices.Length];
    }
}
