using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    // PSReadLine (Windows mode) distinguishes cycling with Tab from
    // MenuComplete. A menu preview is neither a command nor an undo step.
    private sealed record Choice(string Input, int Caret, int Anchor,
        ShellCompletion List, string Prefix, string Filter, int End);
    private Choice choice;
    internal bool Choosing => choice != null;

    private void BeginCompletionMenu()
    {
        string draft = Input;
        int caret = Caret, anchor = Anchor;
        scene.CompleteFieldTerminal(false, InputLimit);
        if (scene.Active.Completion is not { Options.Length: > 1 } list)
        {
            string applied = Input;
            int end = Caret;
            scene.Active.Completion = null;
            if (draft != applied)
            {
                RestoreDraft(draft, caret, anchor);
                EditLine(() => scene.SetFieldLine(applied, end), completion: true);
            }
            return;
        }

        string prefix = draft[list.Before.Length..caret].TrimStart('\'', '"');
        choice = new(draft, caret, anchor, list, prefix, "", Caret);
        PreviewChoice(list);
    }

    private void RestoreDraft(string draft, int caret, int anchor)
    {
        scene.SetFieldLine(draft, caret);
        scene.Active.Select(anchor, caret);
    }

    private void PreviewChoice(ShellCompletion current)
    {
        choice = choice with { End = Caret };
        // A path may acquire quotes or a .\ prefix as we cycle between
        // candidates. The selection begins after the letters actually typed.
        int start = current.Before.Length;
        string typed = choice.Prefix + choice.Filter;
        int offset = Input.AsSpan(start, Caret - start).IndexOf(typed, StringComparison.OrdinalIgnoreCase);
        int prefixEnd = start + Math.Max(0, offset) + typed.Length;
        scene.Active.Select(Caret, Math.Min(Caret, prefixEnd));
        scene.Active.Completion = current with { Caret = Caret, CycleOnly = false };
    }

    private void CloseCompletionMenu(bool accept)
    {
        var original = choice;
        string preview = Input;
        choice = null;
        RestoreDraft(original.Input, original.Caret, original.Anchor);
        if (accept)
            EditLine(() => scene.SetFieldLine(preview, original.End), completion: true);
    }

    private bool MenuKey(EditorKey key)
    {
        if (key.Bare && key.Key == "Esc" || key.Control && key.Key == "G")
        {
            CloseCompletionMenu(false);
            return true;
        }
        if (key.Bare && key.Enter || key.Control && key.Key == "Space")
        {
            CloseCompletionMenu(true);
            return true;
        }
        if (key.Bare && key.Key is "Left" or "Right" or "Up" or "Down" ||
            !key.Alt && !key.Ctrl && key.Key == "Tab")
        {
            var current = scene.Active.Completion;
            int delta = key.Key is "Left" or "Up" || key.Shift ? -1 : 1;
            int size = current.Options.Length;
            SelectChoice(current, (size + current.Index + delta) % size);
            return true;
        }
        bool erase = key.Bare && key.Key == "Backspace";
        if (erase || key.Printable is char c && c != ' ')
        {
            if (erase && choice.Filter.Length == 0) return true;
            string filter = erase ? choice.Filter[..^1] : choice.Filter + key.Printable.Value;
            var list = choice.List;
            string typed = choice.Prefix + filter;
            bool Matches(string option) =>
                option.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ||
                option.Length >= 2 && option[0] == '.' && option[1] is '/' or '\\' &&
                option.AsSpan(2).StartsWith(typed, StringComparison.OrdinalIgnoreCase);
            var matches = list.Options.Where(Matches).ToArray();
            if (matches.Length > 0)
            {
                var old = choice;
                choice = choice with { Filter = filter };
                if (!SelectChoice(list with { Options = matches }, 0)) choice = old;
                return true;
            }
            // An unmatched letter replaces just the previewed suffix. Keep
            // any path quoting already shown, and the rest of the command.
            string kept = Input[..Caret] + key.Printable.Value;
            CloseCompletionMenu(false);
            if (kept.Length + list.After.Length <= InputLimit)
                EditLine(() => scene.SetFieldLine(kept + list.After, kept.Length));
            return true;
        }
        // The highlighted suffix is a real selection for copy/cut/paste and
        // Delete. Cursor movement starts at the end of the typed prefix.
        int prefix = Caret, end = Anchor;
        CloseCompletionMenu(true);
        if (key.Key == "Delete" && key.Bare || key.Control && key.Key is "C" or "X" or "V")
        {
            scene.Active.Select(end, prefix);
            if (key.Key == "C" && CanCopy)
            {
                scene.Apply("terminal-copy");
                scene.Active.Cursor = prefix;
                return true;
            }
        }
        else if (key.Key is "Left" or "Right" or "Home" or "End") scene.Active.Cursor = prefix;
        return false; // e.g. Space commits the match and then inserts a space.
    }

    private bool SelectChoice(ShellCompletion list, int index)
    {
        if (scene.FieldSelectChoice(list, index, InputLimit) is not { } preview) return false;
        PreviewChoice(preview);
        return true;
    }
}
