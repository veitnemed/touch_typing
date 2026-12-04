using System;

namespace TouchTypingStudio;

internal sealed partial class LabScene
{
    internal bool EditorClosePromptActive => Active?.EditorClosingTab != null;

    internal bool BeginDirtyEditorShortcutClose()
    {
        var w = Active;
        return w?.App == "code" && w.Tab != null && w.Tab.Body != w.Tab.SavedBody &&
            EditorSurfaceAction(w.Id, "close", w.ActiveTab);
    }

    private static bool CloseTab(LabWindow w, int slot)
    {
        if (w.Tabs.Count <= 1 || (uint)slot >= (uint)w.Tabs.Count) return false;
        var active = w.Tab;
        var closing = w.Tabs[slot];
        bool closeComparisonGroup = w.Split && w.Group == 1 && closing == active && closing.Id == w.CircleComparisonTab;
        w.ClosedTabs.Push(closing);
        w.Tabs.RemoveAt(slot);
        if (closing == active)
        {
            int origin = w.Tabs.FindIndex(t => t.Id == (closeComparisonGroup ? w.OtherTab : closing.Origin));
            w.ActiveTab = origin >= 0 ? origin : Math.Min(slot, w.Tabs.Count - 1);
            w.Focus = "body";
        }
        else w.ActiveTab = w.Tabs.IndexOf(active);
        if (closeComparisonGroup || closing.Id == w.OtherTab)
        {
            w.Split = false;
            w.Group = 0;
            w.OtherTab = w.CircleComparisonTab = null;
        }
        return true;
    }

    private void SaveEditorTab(LabWindow w, LabTab tab)
    {
        Terminal.StoreFile(EditorPath(tab), tab.Body);
        tab.SavedBody = tab.Body;
        if (tab == w.Tab) AfterNotebookSave(w);
        w.Status = "Файл «" + tab.Title + "» сохранён";
    }

    private bool BeginEditorClose(LabWindow w, int slot)
    {
        if (w.Tabs.Count <= 1 || (uint)slot >= (uint)w.Tabs.Count) return false;
        var tab = w.Tabs[slot];
        if (tab.Body == tab.SavedBody) return CloseTab(w, slot);
        w.EditorClosingId = tab.Id;
        w.EditorCloseSelection = 0;
        return true;
    }

    private bool ResolveEditorClose(LabWindow w, int choice)
    {
        var tab = w.EditorClosingTab;
        if (tab == null || choice is < 0 or > 2) return false;
        if (choice == 2) { w.EditorClosingId = null; return true; }
        if (choice == 0)
        {
            try { SaveEditorTab(w, tab); }
            catch (ArgumentException error) { w.Status = error.Message; return false; }
        }
        else
        {
            tab.Body = tab.SavedBody;
            tab.Notebook = EditorNotebook.Open(tab.Url, tab.SavedBody);
            tab.Position = new();
            tab.ExtraMatches.Clear();
            tab.Undo.Clear();
            tab.Redo.Clear();
            w.Status = "Изменения в «" + tab.Title + "» отброшены";
        }
        w.EditorClosingId = null;
        return CloseTab(w, w.Tabs.IndexOf(tab));
    }

    internal bool EditorSurfaceAction(string owner, string action, int slot)
    {
        var w = Active;
        if (w?.App != "code" || w.Id != owner || Overview || Switcher || Screenshot || ShowDesktop || DesktopOverlay.Length > 0)
            return false;
        if (w.EditorClosingTab != null)
        {
            if (action == "close-choice")
            {
                if (!ResolveEditorClose(w, slot)) return false;
            }
            else if (action == "close-highlight" && slot is >= 0 and <= 2)
                w.EditorCloseSelection = slot;
            else return false;
            Version++;
            return true;
        }
        if (w.Focus is "quick-open" or "palette" or "symbols" or "file-name" or "symbol-rename") return false;
        switch (action)
        {
            case "file-search": return slot == -1 && Apply("quick-open");
            case "explorer": return slot == -1 && Apply("explorer");
            case "search":
                if (slot != -1 || w.Focus == "project-search" || !Apply("project-search")) return false;
                w.Input = w.ProjectSearchQuery;
                w.Cursor = w.Input.Length;
                return true;
            case "terminal": return slot == -1 && Apply("terminal-toggle");
            case "extensions": return slot == -1 && Apply("extensions");
            case "editors":
                if (slot != -1 || w.Tabs.Count == 0 || !Apply("quick-open")) return false;
                w.PickerMode = "open-editors";
                w.OptionIndex = w.ActiveTab;
                return true;
            case "tab":
                if ((uint)slot >= (uint)w.Tabs.Count || (slot == w.ActiveTab && w.Focus == "body")) return false;
                w.ActiveTab = slot;
                w.Focus = "body";
                break;
            case "close":
                if (!BeginEditorClose(w, slot)) return false;
                break;
            case "search-result":
                if (w.View != "project-search") return false;
                string query = w.Focus == "project-search" ? w.Input : w.ProjectSearchQuery;
                if ((uint)slot >= (uint)ProjectMatches(w, query).Length) return false;
                w.ProjectSearchQuery = query.Trim();
                w.Focus = "project-results";
                w.OptionIndex = slot;
                return Apply("project-search-open");
            default: return false;
        }
        Version++;
        return true;
    }
}

internal sealed partial class LabRun
{
    private const string EditorSurfaceEvent = "@editor-surface-pointer";
    private const string EditorShortcutCloseEvent = "@editor-shortcut-close";
    private bool replayEditorShortcutClose;
    internal bool EditorControlsLocked => ExamMode || IsRecordedLoop || circle != null;

    private bool TryPromptEditorShortcutClose(LabTask actual)
    {
        if (actual?.Action != "close-tab" || Task.Action == "close-tab" || EditorControlsLocked ||
            restoring && !replayEditorShortcutClose || !Scene.BeginDirtyEditorShortcutClose()) return false;
        // The marker belongs before the recorded W press so old drafts still
        // replay a direct close, while newer ones reconstruct the open dialog.
        if (!restoring) trace.Insert(trace.Count - 1, new(EditorShortcutCloseEvent));
        return true;
    }

    internal bool EditorSurfacePointer(string owner, string action, int slot)
    {
        if (KeepReviewWorkspace()) return false;
        if (EditorControlsLocked || Finished || AwaitingLimitChoice || Paused || TransitionPending ||
            action == "close" && Task.Action == "close-tab" || action == "search-result" && Task.Action == "project-search-open" ||
            !Scene.EditorSurfaceAction(owner, action, slot))
            return false;
        trace.Add(new(EditorSurfaceEvent, Text: owner + ":" + action + ":" + slot));
        return true;
    }

    private void EditorCloseKey(string key, bool pressed)
    {
        if (pressed ? !held.Add(key) : !held.Remove(key)) return;
        modifierOnlyCandidate = false;
        trace.Add(new(key, pressed));
        if (!pressed || KeyChord.IsModifier(key)) return;
        var window = Scene.Active;
        bool backwards = key == "Left" || key == "Tab" && (held.Contains("LShift") || held.Contains("RShift"));
        if (key == "Esc") Scene.EditorSurfaceAction(window.Id, "close-choice", 2);
        else if (key is "Enter" or "Space") Scene.EditorSurfaceAction(window.Id, "close-choice", window.EditorCloseSelection);
        else if (key is "Left" or "Right" or "Tab")
            Scene.EditorSurfaceAction(window.Id, "close-highlight", (window.EditorCloseSelection + (backwards ? 2 : 1)) % 3);
    }
}
