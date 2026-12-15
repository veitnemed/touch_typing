using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    // Chrome desktop history has several separate focus stops. A row is
    // actionable only while its link, rather than its checkbox, has focus.
    private string historyControl = "";
    private bool historyOptions;
    private readonly HashSet<string> historyChecks = new(StringComparer.Ordinal);

    private bool OnHistory => Page.Source.Path == "chrome://history";
    private string HistoryFocus => this.field == "history" ? "search" : historyControl;
    private bool InHistoryRow => historyControl is "link" or "check" or "menu";
    private static readonly string[] HistoryFiltered = ["search", "clear", "side", "date", "check", "link", "menu"];
    private static readonly string[] HistoryAll = ["search", "side", "date", "check", "link", "menu"];

    private void LeaveHistoryControl()
    {
        historyControl = "";
        historyOptions = false;
    }

    private void HistoryTab(bool reverse, bool any)
    {
        string[] stops = Page.Query.Length == 0 ? HistoryAll : HistoryFiltered;
        int count = stops.Length - (any ? 0 : 3);
        int current = Math.Max(0, Array.IndexOf(stops, HistoryFocus));
        int next = (current + (reverse ? count - 1 : 1)) % count;
        EndInput();
        if (next == 0) BeginInput("history", Page.Query);
        else historyControl = stops[next];
        Notice("");
    }

    private void FilterVisits(string query)
    {
        historyChecks.Clear();
        Page.Query = query;
        Page.Cursor = 0;
        BeginInput("history", query);
    }

    private bool OpenHistory(string action, string path)
    {
        if (!OnHistory) return false;
        switch (action)
        {
            case "search": BeginInput("history", Page.Query); return true;
            case "clear": FilterVisits(""); return true;
            case "side": case "date":
                EndInput();
                historyControl = action;
                return true;
        }
        var entries = InternalEntries(Page);
        int index = Array.FindIndex(entries, e => e.Path == path);
        if (index < 0 || action is not ("entry" or "check" or "menu" or "more")) return false;
        if (action == "more" && (!historyOptions || Page.Cursor != index)) return false;
        if (action == "entry")
        {
            Page.Cursor = index;
            return OpenVisit(path);
        }
        if (action == "more")
        {
            FilterVisits(new Uri(path).Host);
            return true;
        }
        bool show = action == "menu" && (!historyOptions || index != Page.Cursor);
        EndInput();
        Page.Cursor = index;
        historyControl = action;
        historyOptions = show;
        if (action == "check" && !historyChecks.Add(path)) historyChecks.Remove(path);
        return true;
    }

    private void VisitKey(EditorKey key, LabEntry[] entries)
    {
        if (historyOptions)
        {
            if (key.Key == "Esc") historyOptions = false;
            else if (key.Bare && (key.Enter || key.Key == "Space") && (uint)Page.Cursor < (uint)entries.Length)
                OpenHistory("more", entries[Page.Cursor].Path);
            return;
        }
        if (key.Key == "Esc")
        {
            if (field == "history") { Page.Query = ""; Page.Cursor = 0; historyChecks.Clear(); }
            EndInput();
            Notice("");
            return;
        }
        if (key.Key == "Tab" && !key.Ctrl && !key.Alt)
        {
            HistoryTab(key.Shift, entries.Length > 0);
            return;
        }
        if (field == "history")
        {
            if (!key.Enter) EditBrowserInput(key);
            else Notice(entries.Length == 0 ? "Совпадений нет" : "Перейдите по Tab к названию страницы");
            return;
        }
        if (!key.Bare) return;
        if (key.Enter || key.Key == "Space")
        {
            if (historyControl == "clear") FilterVisits("");
            else if (InHistoryRow && (uint)Page.Cursor < (uint)entries.Length)
            {
                if (historyControl != "link" || key.Enter)
                    OpenHistory(historyControl == "link" ? "entry" : historyControl, entries[Page.Cursor].Path);
            }
            return;
        }
        if (!InHistoryRow || entries.Length == 0) return;
        Page.Cursor = Math.Clamp(key.Key switch
        {
            "Up" => Page.Cursor - 1, "Down" => Page.Cursor + 1,
            "Home" => 0, "End" => entries.Length - 1, _ => Page.Cursor
        }, 0, entries.Length - 1);
    }

    private string VisitHint(FieldGoal goal)
    {
        if (historyOptions) return "Esc — закрыть меню записи";
        if (!Page.Query.Equals(goal.Value, StringComparison.OrdinalIgnoreCase))
            return field == "history" ? "Введите " + goal.Value + " и перейдите к ссылке" : "Ctrl+H — найти страницу в истории";
        return historyControl switch
        {
            "link" => "Enter — открыть выделенную страницу",
            "menu" => "Shift+Tab — вернуться к ссылке",
            _ => "Tab — к названию страницы"
        };
    }
}
