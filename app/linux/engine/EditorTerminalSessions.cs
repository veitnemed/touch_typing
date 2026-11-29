using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record ShellBuffer(string Cwd, string[] Lines, string[] History, string LastCommand,
    string[] Output, bool Success, string FollowPath, bool Interrupted);
internal sealed record EditorTerminalTab(string Id, string Title, ShellBuffer Buffer = null, string Input = "",
    int Anchor = 0, int Caret = 0, string[] Commands = null, int HistoryIndex = 0, string Draft = "", string KillBuffer = "");

internal sealed partial class VirtualTerminal
{
    internal ShellBuffer CaptureBuffer() => new(Cwd, history.ToArray(), commandHistory.ToArray(),
        LastCommand, LastOutput, LastSuccess, followedLogPath, LogInterrupted);

    internal void LoadBuffer(ShellBuffer buffer, string project)
    {
        Cwd = buffer?.Cwd ?? (DirectoryExists(project) ? project : Home);
        history.Clear(); history.AddRange(buffer?.Lines ?? []);
        commandHistory.Clear(); commandHistory.AddRange(buffer?.History ?? []);
        LastCommand = buffer?.LastCommand ?? ""; LastOutput = buffer?.Output ?? [];
        LastSuccess = buffer?.Success ?? false;
        followedLogPath = buffer?.FollowPath; LogInterrupted = buffer?.Interrupted ?? false;
    }
}

internal sealed partial class LabScene
{
    private void StoreEditorTerminal(LabWindow w)
    {
        int index = w.TerminalTabs.FindIndex(t => t.Id == w.ActiveTerminalId);
        if (index < 0) return;
        string previousFocus = w.Focus;
        w.Focus = "terminal";
        w.TerminalTabs[index] = w.TerminalTabs[index] with { Buffer = Terminal.CaptureBuffer(), Input = w.ShellInput,
            Anchor = w.Anchor, Caret = w.Cursor, Commands = commands.ToArray(), HistoryIndex = commandIndex,
            Draft = historyDraft, KillBuffer = killedText };
        w.Focus = previousFocus;
    }

    private void LoadEditorTerminal(LabWindow w, EditorTerminalTab tab)
    {
        w.ActiveTerminalId = tab?.Id ?? "";
        Terminal.LoadBuffer(tab?.Buffer, EditorProjectRoot);
        commands.Clear(); commands.AddRange(tab?.Commands ?? []);
        commandIndex = tab?.HistoryIndex ?? 0; historyDraft = tab?.Draft ?? ""; killedText = tab?.KillBuffer ?? "";
        w.ShellInput = tab?.Input ?? ""; w.Focus = "terminal"; w.Select(tab?.Anchor ?? 0, tab?.Caret ?? 0);
        w.Completion = null;
    }

    private EditorTerminalTab AddEditorTerminal(LabWindow w)
    {
        int n = ++w.TerminalOrdinal;
        string shell = Terminal.IsPowerShell ? "PowerShell" : "bash";
        var tab = new EditorTerminalTab(w.Id + "-shell-" + n, n == 1 ? shell : shell + " (" + n + ")");
        w.TerminalTabs.Add(tab);
        return tab;
    }

    private void EnsureEditorTerminal(LabWindow w)
    {
        if (w.TerminalTabs.Count == 0) w.ActiveTerminalId = AddEditorTerminal(w).Id;
    }

    internal bool EditorTerminalAction(string action, string id)
    {
        var w = Active;
        if (w?.App != "code") return false;
        int index = w.TerminalTabs.FindIndex(t => t.Id == (string.IsNullOrEmpty(id) ? w.ActiveTerminalId : id));
        switch (action)
        {
            case "new":
                StoreEditorTerminal(w);
                var created = AddEditorTerminal(w);
                LoadEditorTerminal(w, created); w.Panel = true;
                w.TerminalNotice = "Открыт терминал " + created.Title; break;
            case "select" when index >= 0:
                if (w.ActiveTerminalId != w.TerminalTabs[index].Id)
                { StoreEditorTerminal(w); LoadEditorTerminal(w, w.TerminalTabs[index]); }
                w.Panel = true; w.Focus = "terminal"; w.TerminalNotice = ""; break;
            case "kill" when index >= 0:
                var closed = w.TerminalTabs[index];
                w.TerminalTabs.RemoveAt(index);
                if (closed.Id == w.ActiveTerminalId)
                    LoadEditorTerminal(w, w.TerminalTabs.ElementAtOrDefault(Math.Min(index, w.TerminalTabs.Count - 1)));
                w.TerminalNotice = "Закрыт терминал " + closed.Title;
                break;
            case "kill-all" when w.TerminalTabs.Count > 0:
                w.TerminalNotice = "Закрыты терминалы: " + string.Join(", ", w.TerminalSessions);
                w.TerminalTabs.Clear(); LoadEditorTerminal(w, null); break;
            default: return false;
        }
        if (w.TerminalTabs.Count == 0) { w.Panel = w.PanelMaximized = false; w.Focus = "body"; }
        if (w.TerminalNotice.Length > 0) w.Status = w.TerminalNotice;
        Version++; return true;
    }
}
