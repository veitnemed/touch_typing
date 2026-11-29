using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class LabScene
{
    private sealed record ChromeMenuItem(string Action, string Title, string Keys, bool Enabled = true);

    private ChromeMenuItem[] ChromeMenuEntries(LabWindow w) =>
    [
        new("new-tab", "Новая вкладка", "Ctrl+T", w.Tabs.Count < BrowserTabLimit),
        new("restore-tab", "Последняя закрытая вкладка", "Ctrl+Shift+T",
            w.ClosedTabs.Count > 0 && w.Tabs.Count < BrowserTabLimit),
        new("history", "История", "Ctrl+H"),
        new("downloads", "Загрузки", "Ctrl+J"),
        new("bookmark-manager", "Менеджер закладок", "Ctrl+Shift+O"),
        new("bookmarks", w.Bookmarks ? "Скрыть панель закладок" : "Показать панель закладок", "Ctrl+Shift+B"),
        new("find", "Найти на странице", "Ctrl+F"),
        new("zoom-out", "Уменьшить масштаб", "Ctrl+−", w.Zoom > 50),
        new("zoom-in", "Увеличить масштаб", "Ctrl++", w.Zoom < 200),
        new("zoom-reset", "Масштаб 100%", "Ctrl+0", w.Zoom != 100),
        new("fullscreen", w.State == "fullscreen" ? "Выйти из полного экрана" : "На весь экран", "F11")
    ];

    internal bool ChromeMenuActive => BrowserForTabOperation is { ChromeMenuSelection: >= 0 };

    private object ChromeMenuSnapshot(LabWindow w) => w.App == "chrome" && w.ChromeMenuSelection >= 0
        ? new { rows = ChromeMenuEntries(w), selected = w.ChromeMenuSelection }
        : null;

    private bool ToggleChromeMenu(LabWindow w)
    {
        w.ChromeMenuSelection = w.ChromeMenuSelection >= 0
            ? -1 : Array.FindIndex(ChromeMenuEntries(w), row => row.Enabled);
        Version++;
        return true;
    }

    private bool ApplyChromeMenuChoice(LabWindow w, int slot)
    {
        var entries = ChromeMenuEntries(w);
        if ((uint)slot >= (uint)entries.Length || !entries[slot].Enabled) return false;
        string action = entries[slot].Action;
        w.ChromeMenuSelection = action.StartsWith("zoom-", StringComparison.Ordinal) ? slot : -1;
        if (!Apply(action)) return false;
        if (w.ChromeMenuSelection >= 0 && !ChromeMenuEntries(w)[slot].Enabled)
            MoveChromeMenu(w, 1);
        return true;
    }

    private void MoveChromeMenu(LabWindow w, int direction)
    {
        var entries = ChromeMenuEntries(w);
        for (int i = 1; i < entries.Length; i++)
        {
            int target = (w.ChromeMenuSelection + i * direction + entries.Length) % entries.Length;
            if (!entries[target].Enabled) continue;
            w.ChromeMenuSelection = target;
            Version++;
            return;
        }
    }

    internal bool ChromeMenuKey(string key, IReadOnlyCollection<string> held)
    {
        var w = BrowserForTabOperation;
        if (w == null || w.Focus == "tab-search") return false;
        var modifiers = held.Where(KeyChord.IsModifier).ToArray();
        if (key == "F" && modifiers.Length == 1 && KeyChord.Family(modifiers[0]) == "Alt")
            return ToggleChromeMenu(w);
        if (w.ChromeMenuSelection < 0) return false;
        if (modifiers.Any(item => KeyChord.Family(item) is "Alt" or "Ctrl" or "Super"))
        {
            ToggleChromeMenu(w);
            return false;
        }
        switch (key)
        {
            case "Esc": return ToggleChromeMenu(w);
            case "Enter": case "NumEnter":
                ApplyChromeMenuChoice(w, w.ChromeMenuSelection); return true;
            case "Up": case "Down":
                MoveChromeMenu(w, key == "Up" ? -1 : 1); return true;
            case "Home": case "End":
                var entries = ChromeMenuEntries(w);
                w.ChromeMenuSelection = key == "Home" ? Array.FindIndex(entries, row => row.Enabled) :
                    Array.FindLastIndex(entries, row => row.Enabled);
                Version++; return true;
            default: return true;
        }
    }

    // A pointer is a navigation aid, never evidence that a shortcut was pressed.
    // Window IDs and tab positions (rather than random per-process tab GUIDs)
    // are replayable when restoring a saved classroom session.
    internal bool ChromeSurfacePointer(string owner, string action, int slot)
    {
        var w = Active;
        if (w?.App != "chrome" || w.Id != owner || w.Tab == null || Overview || Switcher ||
            Screenshot || ShowDesktop || DesktopOverlay.Length > 0 || w.Focus == "tab-search") return false;
        if (action == "menu" && slot == -1) return ToggleChromeMenu(w);
        if (w.ChromeMenuSelection >= 0)
        {
            if (slot == -1 && (action is "menu-prev" or "menu-next"))
            {
                MoveChromeMenu(w, action == "menu-prev" ? -1 : 1);
                return true;
            }
            return action == "menu-option" && ApplyChromeMenuChoice(w, slot);
        }
        switch (action)
        {
            case "address":
                if (slot != -1 || w.Focus == "url") return false;
                return Apply("url");
            case "tab":
                if ((uint)slot >= (uint)w.Tabs.Count || w.ActiveTab == slot) return false;
                w.ActiveTab = slot; w.Focus = "body"; w.Find = ""; w.Item = -1; w.Status = "Готово";
                Version++; return true;
            case "new-tab":
                return slot == -1 && w.Tabs.Count < BrowserTabLimit && Apply(action);
            case "refresh":
            case "downloads":
            case "bookmark":
            case "bookmark-manager":
                return slot == -1 && Apply(action);
            case "saved-bookmark":
                if (!w.Bookmarks || (uint)slot >= (uint)w.SavedBookmarks.Count) return false;
                Navigate(w, w.SavedBookmarks.ElementAt(slot));
                return true;
            case "page-search":
                if (slot!=-1 || !(w.Url==SearchHome || w.Url=="about:blank" || IsSearchResult(w.Url))) return false;
                w.Focus="url"; w.Input=IsSearchResult(w.Url) ? SearchQuery(w.Url) : ""; w.Select(0,w.Input.Length);
                Version++; return true;
            case "search-result":
                return IsSearchResult(w.Url) && OpenChromeEntry(w, slot);
            case "page-entry":
                return w.Url is not ("about:blank" or SearchHome or ChromeHistory) && OpenChromeEntry(w, slot);
            case "reveal-download":
                if (w.Url != "chrome://downloads" || Entries(w).ElementAtOrDefault(slot) is not { Kind: "file" } download ||
                    !Terminal.Exists(download.Path) || !RevealDownload(download.Path, w)) return false;
                Version++; return true;
            case "home":
                if (slot != -1 || w.Url == SearchHome) return false;
                Navigate(w, SearchHome); // local training site, never a host-browser navigation
                return w.Url == SearchHome;
            case "close-tab":
                if ((uint)slot >= (uint)w.Tabs.Count || w.Tabs.Count <= 1) return false;
                if (slot == w.ActiveTab) return Apply("close-tab");
                // Closing a background tab must not steal keyboard focus or destroy
                // a draft in the address field of the still-visible document.
                w.ClosedTabs.Push(w.Tabs[slot]); w.Tabs.RemoveAt(slot);
                if (slot < w.ActiveTab) w.ActiveTab--;
                Version++; return true;
            case "back": case "forward":
                if (slot != -1 || !Apply(action)) return false;
                w.Focus = "body";
                return true;
            default: return false;
        }
    }

    private bool OpenChromeEntry(LabWindow w, int slot)
    {
        var entry = Entries(w).ElementAtOrDefault(slot);
        if (entry == null) return false;
        if ((entry.Kind is "file" or "reveal") && !Terminal.Exists(entry.Path)) return false;
        w.Focus = "body";
        w.Item = slot;
        return Apply("item-open");
    }

}
