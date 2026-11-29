using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class LabScene
{
    private static readonly LabEntry[] WorkbenchCommands =
    [
        new("Format Document", "format", "command"),
        new("View: Toggle Primary Side Bar Visibility", "sidebar", "command"),
        new("View: Split Editor", "split", "command"),
        new("View: Toggle Terminal", "terminal-toggle", "command"),
        new("View: Toggle Maximized Panel", "recorded-maximize-panel", "command"),
        new("Terminal: Kill All Terminals", "recorded-kill-terminals", "command"),
        new("Terminal: Create New Terminal", "terminal-new", "command"),
        new("Terminal: Switch Active Terminal", "terminal-list", "command"),
        new("Terminal: Kill the Active Terminal Instance", "terminal-remove", "command"),
        new("View: Show All Editors", "open-editors", "command"),
        new("File: Quick Open", "quick-open", "command"),
        new("File: New Text File", "new-tab", "command"),
        new("Go to Symbol in Editor", "symbols", "command"),
        new("Go to Line/Column", "goto-line", "command"),
        new("View: Show Explorer", "explorer", "command"),
        new("View: Show Search", "project-search", "command"),
        new("View: Show Source Control", "changes", "command"),
        new("View: Toggle Secondary Side Bar Visibility", "secondary-sidebar", "command"),
        new(CircleNewFileCommandName, CircleNewFileCommandAction, "command")
    ];

    private static bool PickerMatches(string query, params string[] values) =>
        query.Trim().TrimStart('>').Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word => values.Any(value => value.Contains(word, StringComparison.OrdinalIgnoreCase)));

    private static bool OpenEditorPicker(LabWindow w) => w.Focus == "quick-open" &&
        (w.PickerMode == "open-editors" || w.PickerMode == "files" && w.Input.StartsWith("edt ", StringComparison.OrdinalIgnoreCase));

    private LabEntry[] EditorPalette(LabWindow w)
    {
        IEnumerable<LabEntry> commands = WorkbenchCommands.Where(e => e.Path switch {
            "terminal-list" or "terminal-remove" or "recorded-kill-terminals" => w.TerminalTabs.Count > 0,
            "recorded-maximize-panel" => w.Panel,
            CircleNewFileCommandAction => CanCreateCircleFile && w.PaletteFrom == "explorer",
            _ => true
        });
        var notebook = NotebookPalette(w);
        if (w.Tab?.Notebook != null) commands = notebook.Concat(commands);
        else commands = commands.Concat(notebook);
        if (RecordedNavigation) commands = commands.Where(e => e.Path != "format").Append(WorkbenchCommands[0]);
        if (BrowserPracticeActive) commands = commands.Prepend(new("Git: Clone", "code-clone-command", "command"));
        return commands.Where(e => PickerMatches(w.Input, e.Title)).ToArray();
    }

    private bool? ApplyEditorPalette(string action, LabWindow w)
    {
        if (ReplayLegacyNotebookActions || w?.Focus != "palette" || action is not ("palette-choose" or "palette-prev" or "palette-next")) return null;
        var choices = EditorPalette(w);
        if (choices.Length == 0) { w.Status = "Команда не найдена. Уточните запрос."; return false; }
        int index = Math.Clamp(w.OptionIndex, 0, choices.Length - 1);
        if (action != "palette-choose")
        {
            w.OptionIndex = (index + (action == "palette-next" ? 1 : choices.Length - 1)) % choices.Length;
            Version++; return true;
        }
        var chosen = choices[index];
        if (chosen.Kind == "notebook-command") return ExecuteNotebookChoice(w, chosen.Path);
        if (chosen.Path == "code-clone-command") return Apply(chosen.Path);
        if (chosen.Path == CircleNewFileCommandAction) return BeginCircleFileFromPalette(w);
        w.Input = ""; w.Focus = "body";
        switch (chosen.Path)
        {
            case "format":
                Remember(w); w.Body = string.Join("\n", w.Body.Split('\n').Select(line => line.TrimEnd()));
                w.Status = "Документ отформатирован"; break;
            case "recorded-maximize-panel":
                w.PanelMaximized = !w.PanelMaximized; w.Focus = "terminal"; break;
            case "terminal-new": return EditorTerminalAction("new", "");
            case "terminal-remove": return EditorTerminalAction("kill", "");
            case "recorded-kill-terminals": return EditorTerminalAction("kill-all", "");
            case "terminal-list": case "open-editors":
                w.Focus = "quick-open"; w.PickerMode = chosen.Path; w.Input = ""; w.OptionIndex = 0; w.Cursor = 0; break;
            default: return Apply(chosen.Path);
        }
        Version++; return true;
    }
}
