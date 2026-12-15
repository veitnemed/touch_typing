using System;

namespace TouchTypingStudio;

// A keystroke alone is not evidence. Track only the origin of characters
// still in the editable line, never store the user's command in the profile.
internal sealed class TerminalReuse
{
    [Flags]
    internal enum Source : byte { Typed, History = 1, Completion = 2 }

    // Edits replace whole arrays, so the small undo records can retain an
    // earlier reference without making every keystroke copy it twice.
    private Source[] origins = [], draft = [];
    internal Source[] LineOrigins { get => origins; set => origins = value; }
    internal void Clear() => origins = draft = [];

    internal Source Apply(FieldTerminal shell, EditorKey key)
    {
        bool choosing = shell.Choosing;
        bool searching = shell.SearchingHistory;
        bool match = searching && shell.Matching;
        bool recalled = shell.Recalled;
        string original = shell.Input;
        int start = Math.Min(shell.Caret, shell.Anchor);
        shell.Key(key);

        if (choosing || shell.SearchingHistory) return Source.Typed;
        bool keepMatch = key.Key is "Left" or "Right" or "Enter" or "NumEnter" ||
            shell.IsWindows && key.Key == "Esc";
        if (searching && (!match || !keepMatch))
            return Source.Typed; // cancelled search, old draft restored
        if (searching) origins = FromHistory(original);

        if (key.Enter && key.Bare)
        {
            Source used = Source.Typed;
            foreach (var tag in origins) used |= tag;
            Clear();
            return used;
        }
        if (searching) return Source.Typed;

        bool browsing = key.Bare && key.Key is "Up" or "Down" ||
            shell.IsWindows && key.Key == "F8" && !key.Ctrl && !key.Alt ||
            !shell.IsWindows && key.Control && key.Key is "P" or "N";
        if (browsing && (recalled || shell.Recalled))
        {
            if (!recalled) draft = origins;
            if (!shell.Recalled) origins = draft;
            else if (original != shell.Input) origins = FromHistory(shell.Input);
            return Source.Typed;
        }
        // The PowerShell edit journal captures the origins and the caret
        // together, including changes introduced by undoing a replacement.
        if (shell.IsWindows || original == shell.Input) return Source.Typed;
        if (shell.Input.Length == 0)
        {
            origins = [];
            if (!shell.Recalled) draft = [];
            return Source.Typed;
        }
        var typed = key.Key == "Tab" ? Source.Completion : Source.Typed;
        if (origins.Length != 0 || typed != Source.Typed)
            Edit(original, shell.Input, start, shell.Caret, typed);
        return Source.Typed;
    }

    private static Source[] FromHistory(string value)
    {
        var result = new Source[value.Length];
        for (int i = 0; i < result.Length; ++i)
            if (!char.IsWhiteSpace(value[i])) result[i] = Source.History;
        return result;
    }

    internal void Edit(string before, string after, int start, int caret, Source insertion)
    {
        // Keep both unchanged sides of an edit. Bound comparisons by the
        // actual caret, so repeated letters are attributed to the right edit.
        int prefix = 0, suffix = 0;
        int limit = Math.Min(Math.Min(start, caret), Math.Min(before.Length, after.Length));
        while (prefix < limit && before[prefix] == after[prefix]) prefix++;
        while (suffix < before.Length - prefix && suffix < after.Length - caret &&
               before[^(suffix + 1)] == after[^(suffix + 1)]) suffix++;
        var edited = new Source[after.Length];
        if (origins.Length == before.Length)
        {
            Array.Copy(origins, edited, prefix);
            Array.Copy(origins, before.Length - suffix, edited, after.Length - suffix, suffix);
        }
        if (insertion == Source.Completion)
            for (int i = prefix; i < after.Length - suffix; i++)
                if (!char.IsWhiteSpace(after[i])) edited[i] = insertion;
        origins = edited;
    }
}
