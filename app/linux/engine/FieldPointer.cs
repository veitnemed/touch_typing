using System;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    private static EditorKey Press(string key, bool ctrl = false, bool shift = false, bool alt = false) =>
        new(key, ctrl, shift, alt);

    // All hotspots operate on the same row/cell identities as the keyboard.
    // An event queued for another window or session cannot change this one.
    protected override bool Point(JsonElement message)
    {
        typePrefix = "";
        var before = Page;
        int PickerIndex() => field == "quick" ? quickIndex : field == "tabs" ? Host(Page).TabSearchIndex : -1;
        int previous = Solved, cursor = before.Cursor, errors = Errors, cell = SelectedCell;
        var clipboard = clip;
        bool detailed = before.Detail;
        var inputBefore = (field, input.Text, input.Caret, input.Anchor, before.Anchor, PickerIndex());
        var folderBefore = PointerFolderPosition();
        var selectionBefore = before.Files ? before.Selected.ToArray() : null;
        int tabCount = Visible.Length;
        // Opening a menu or an empty name field does not start the timer.
        if (!DispatchPoint(message)) return false;
        fileControl = FileControl.List;
        bool workspaceChanged = previous != Solved || before != Page || cursor != Page.Cursor || clipboard != clip ||
            detailed != Page.Detail || cell != SelectedCell;
        if (workspaceChanged || errors != Errors || tabCount != Visible.Length || folderBefore != PointerFolderPosition() ||
            inputBefore != (field, input.Text, input.Caret, input.Anchor, Page.Anchor, PickerIndex()) ||
            selectionBefore != null && !selectionBefore.SequenceEqual(Page.Selected))
            Practice?.Assisted(PracticeAid.Pointer);
        return Finished || errors == Errors && workspaceChanged;
    }

    private (string Location, int Index, string Sort, bool Descending) PointerFolderPosition()
    {
        if (!Page.Files) return default;
        var visit = Visit(Page);
        var order = Visit(Page.Source);
        return (visit.Location, visit.Index, order.Sort, order.Descending);
    }

    private bool DispatchPoint(JsonElement message)
    {
        if (preview >= 0) return false;
        string Read(string name) => message.TryGetProperty(name, out var item) &&
            item.ValueKind == JsonValueKind.String ? item.GetString() : "";
        int Number(string name) => message.TryGetProperty(name, out var item) &&
            item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int n) ? n : -1;
        string owner = Read("owner"), expected = Read("windowId");
        if (expected != "" && desktop.ActiveWindow != expected || owner != "" && owner != desktop.ActiveWindow) return false;
        string type = Read("source"), action = Read("action"), path = Read("path");
        if (type.Length == 0) type = Read("type");
        int index = Number("index"), slot = Number("slot");
        if (field == "confirm")
            return type == "confirmation" && action is "accept" or "cancel" && ChooseConfirmation(action == "cancel");
        if (fileMenu == "properties") return type == "explorer" && PropertyAction(action);
        if (ContextOpen && action is not ("manager-option" or "manager-dismiss")) return false;
        if (fileMenu != "" && (type != "explorer" || action is not ("manager-option" or "manager-menu" or "manager-dismiss" or "manager-zoom"))) return false;
        if (field is "rename" or "folder" && !windows && (type != "explorer" ||
            action is not ("manager-name-ok" or "manager-name-cancel"))) return false;
        if (type == "explorer" && (action.StartsWith("desktop-") || action.StartsWith("gnome-")))
            return DesktopPointer(action, path);
        var window = desktop.Active;
        if (window == null || desktop.ShowDesktop || desktop.Overview || desktop.DesktopOverlay.Length > 0) return false;
        if (type == "explorer" && Page.Files) return FolderPointer(action, path);
        if (type == "field-page" && action is "accept" or "submit" or "send" or "back") return PagePointer(action);
        if (type == "field-page" && action == "link") return OpenWebLink(index);
        if (type == "field-page" && Page.Source.Browser && !Page.Detail && !At(Desk) &&
            (uint)index < (uint)Page.Rows.Count && action is "select" or "open")
        {
            EndInput();
            if (action == "select" || index != Page.Cursor) ClearBrowserFind();
            Page.Seek(index);
            Notice("");
            if (action == "open") Operate(Press("Enter"));
            return true;
        }
        if (type == "notebook" && NotebookActive)
        {
            if (!notebook.Pointer(action, Number("cell"), Number("offset"), Number("anchor"), Read("cellId"), Shift))
                return false;
            Practice?.Assisted(PracticeAid.Pointer);
            EndInput();
            return true;
        }
        if (type == "picker" && field == "quick" && action is "select" or "choose")
        {
            var choices = QuickMatches();
            if ((uint)index >= (uint)choices.Length) return false;
            quickIndex = index;
            if (action == "choose") SelectQuick(choices[index], fromPicker: true);
            return true;
        }
        if (type == "explorer" && window.App == "code" && action is "select" or "open")
        {
            var tab = ProjectFiles.FirstOrDefault(q => Document(q).Url == path);
            if (tab == null) return false;
            SelectQuick(tab);
            return true;
        }
        if (type is "editor" or "chrome" && window.App == (type == "editor" ? "code" : "chrome") &&
            action is "tab" or "close-tab" or "close")
        {
            var tabs = Hosted(window);
            if ((uint)slot >= (uint)tabs.Length) return false;
            if (action == "tab")
            {
                if (tabs[slot] == Page) EndInput();
                Activate(tabs[slot]);
                return true;
            }
            return CloseDocument(tabs[slot]);
        }
        if (type == "editor" && window.App == "code")
        {
            switch (action)
            {
                case "file-search": case "editors": BeginInput("quick"); break;
                case "search": BeginInput("find", Page.Query); break;
                case "explorer": window.Sidebar = !window.Sidebar; break;
                default: return false;
            }
            return true;
        }
        if (window.App != "chrome") return false;
        if (type == "browser-tabs")
        {
            if (index == -1 && int.TryParse(Read("index"), out int picked)) index = picked;
            return BrowserTabs(action, index);
        }
        if (type == "browser-history") return OpenHistory(action, path);
        return type == "chrome" && BrowserPointer(action, slot);
    }

    private bool FolderPointer(string action, string path)
    {
        if (field is "folder" or "rename")
        {
            if (action == "manager-name-cancel") { EndInput(); Notice(""); return true; }
            if (action == "manager-name-ok") return Input(Press("Enter"));
            return false;
        }
        switch (action)
        {
            case "manager-context": return OpenContext(path);
            case "manager-menu": return OpenMenu(path);
            case "manager-option" when int.TryParse(path, out int choice): return ChooseOption(choice);
            case "manager-dismiss" when fileMenu != "": fileMenu = ""; return true;
            case "manager-zoom" when !windows && path is "+1" or "-1": return Zoom(path == "+1" ? 1 : -1);
            case "manager-sort" when path is "name" or "size" or "modified" or "type":
                return SortFiles(path, Visit(Page.Source).Sort == path && !Visit(Page.Source).Descending);
            case "manager-search-clear" when field is "find" or "results":
                Page.Query = ""; BeginInput("find"); return true;
            case "manager-address-cancel" when field == "address":
                EndInput(); Notice(""); return true;
            case "manager-view" when !windows: grid = !grid; return true;
            case "manager-star" when !windows:
                if (starred.Contains(path) && FolderPath(Page) == "@starred") return starred.Remove(path);
                if (!Page.Rows.Any(row => FolderPath(Page) + "/" + row[0] == path) ||
                    Visit(Page).Location != null) return false;
                if (!starred.Add(path)) starred.Remove(path);
                return true;
            case "manager-close-tab":
                if (!int.TryParse(path, out int closing) || (uint)closing >= (uint)Visible.Length ||
                    !Visible[closing].Files || Host(Visible[closing]) != desktop.Active) return false;
                return CloseDocument(Visible[closing]);
            case "manager-tab":
                if (!int.TryParse(path, out int index) || (uint)index >= (uint)Visible.Length ||
                    !Visible[index].Files || Host(Visible[index]) != desktop.Active) return false;
                Activate(Visible[index]);
                return true;
            case "manager-place": return Places().Any(place => place.Path == path) && Travel(path);
            case "manager-breadcrumb": return OpenCrumb(path);
            case "manager-up": return Travel(Parent(FolderPath(Page)));
            case "manager-back": FolderHistory(false); return true;
            case "manager-forward": FolderHistory(true); return true;
            case "manager-search": BeginInput("find", Page.Query); return true;
            case "manager-address": BeginInput("address", FolderAddress(Page)); return true;
            case "manager-select": case "manager-open":
                var visit = Visit(Page);
                bool filtered = field is "find" or "results" && Page.Query.Length > 0;
                var matches = filtered ? Hits(Page.Query) : [];
                if (visit.Location != null)
                {
                    var items = DirectoryRows(visit.Location);
                    int i = Array.FindIndex(items, e => e.Path == path);
                    if (i < 0 || filtered && !matches.Contains(i)) return false;
                    if (filtered && action == "manager-select") field = "results";
                    else EndInput();
                    visit.Index = i;
                    if (action == "manager-open" && items[i].Kind == "folder") Travel(path);
                }
                else
                {
                    int i = Page.Rows.FindIndex(r => FolderPath(Page) + "/" + r[0] == path);
                    if (i < 0 || filtered && !matches.Contains(i)) return false;
                    if (filtered && action == "manager-select")
                    {
                        field = "results";
                        if (Ctrl && !Shift) ToggleSelection(i);
                        else SelectResult(matches, Array.IndexOf(matches, i), Shift, Ctrl);
                        Notice("");
                        return true;
                    }
                    EndInput();
                    ClearFileSearchSelection();
                    if (Ctrl && action == "manager-select") ToggleSelection(i);
                    else Page.Seek(i, Shift && action == "manager-select");
                    Notice("");
                    if (action == "manager-open") Operate(Press("Enter"));
                }
                return true;
        }
        return false;
    }

    private bool DesktopPointer(string action, string path)
    {
        if (!InDesktop || windows != action.StartsWith("desktop-", StringComparison.Ordinal)) return false;
        if (action == "desktop-start") return ToggleLauncher();
        if (action == "desktop-search") return OpenStartSearch();
        if (action == "desktop-task-view") return WindowAction("win-task-view");
        if (desktop.DesktopOverlay.Length > 0)
        {
            if (action == "desktop-dismiss") return WindowAction("win-cancel");
            if (desktop.DesktopOverlay == "start" && action == "desktop-launch" && desktop.MatchingStartApps().Contains(path))
            {
                SelectApplication(path);
                return true;
            }
            if (action != "desktop-choose" || desktop.DesktopOverlay is not ("snap" or "task-view")) return false;
            int index = Array.IndexOf(desktop.DesktopOverlayWindows, path);
            if (index < 0 || !desktop.Windows.Any(w => w.Id == path)) return false;
            desktop.DesktopOverlaySelection = index;
            return WindowAction("win-overlay-open");
        }
        if (action == "desktop-show-desktop") return WindowAction("win-desktop");
        if (action == "gnome-overview") return WindowAction("overview");
        if (action is "gnome-dock" or "desktop-taskbar" or "gnome-result")
        {
            if (!desktop.Windows.Any(w => w.App == path)) return false;
            SelectApplication(path, true);
            return true;
        }
        if (action == "gnome-workspace" && int.TryParse(path, out int slot) &&
            slot >= 0 && slot < desktop.WorkspaceCount)
        {
            desktop.Workspace = slot;
            desktop.ActiveWindow = null;
            var target = desktop.Windows.Where(w => w.Workspace == slot && w.State != "minimized").MaxBy(w => w.Activation);
            if (target != null) Activate(Front(target));
            return true;
        }
        var host = desktop.Windows.FirstOrDefault(w => w.Id == path);
        if (host == null || !InDesktop) return false;
        switch (action)
        {
            case "gnome-preview": case "desktop-focus": case "gnome-focus":
                Activate(Front(host));
                return true;
            case "desktop-maximize": case "gnome-maximize":
                Activate(Front(host));
                return WindowAction(host.State == "maximized" ? "restore" : "maximize");
            case "desktop-minimize": case "gnome-minimize":
                Activate(Front(host));
                return WindowAction("minimize");
            case "desktop-close": case "gnome-close":
                return CloseDocument(Front(host));
            default: return false;
        }
    }
}
