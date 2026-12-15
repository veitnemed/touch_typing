using System;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldBoard
{
    private string typePrefix = "";
    private long typedAt;

    private void ClearFileSearchSelection() => Visit(Page).SearchSelection = false;

    private bool FoundInFileSearch(string[][] rows)
    {
        var visit = Visit(Page);
        if (!visit.SearchSelection || visit.Location != null || Page.Query.Length == 0) return false;
        var matches = Hits(Page.Query).Select(i => Page.Rows[i]).ToHashSet();
        return rows.All(matches.Contains);
    }

    // Explorer selects by prefix without filtering the view. A repeated
    // initial cycles through matching names. A new search starts after an
    // idle second, on pointer activity or after a navigation command.
    private bool TypeInExplorer(EditorKey key)
    {
        if (key.Bare && key.Key == "F3")
        {
            BeginInput("find", Page.Query);
            return true;
        }
        if (key.Printable is not char c || c == ' ' && typePrefix.Length == 0) return false;
        if (InputTime - typedAt >= 1000) typePrefix = "";
        typedAt = InputTime;
        var visit = Visit(Page);
        bool inFolder = visit.Location == null;
        var names = inFolder ? Page.Rows.Select(row => row[0]).ToArray()
            : DirectoryRows(visit.Location).Select(e => e.Title).ToArray();
        if (names.Length == 0) return true;
        int cursor = inFolder ? Page.Cursor : visit.Index;
        int FindPrefix(string letters, bool cycle)
        {
            var other = ExpressFind.OtherLayout(letters);
            for (int i = 0; i < names.Length; i++)
            {
                int index = (Math.Max(0, cursor) + i + (cycle ? 1 : 0)) % names.Length;
                if (names[index].StartsWith(letters, StringComparison.OrdinalIgnoreCase) ||
                    names[index].StartsWith(other, StringComparison.OrdinalIgnoreCase)) return index;
            }
            return -1;
        }
        bool cycle = string.Equals(typePrefix, c.ToString(), StringComparison.OrdinalIgnoreCase);
        string prefix = cycle ? c.ToString() : typePrefix + c;
        int found = FindPrefix(prefix, cycle || typePrefix.Length == 0);
        if (found < 0) return true;
        typePrefix = prefix;
        if (inFolder)
        {
            ClearFileSearchSelection();
            Page.Seek(found);
        }
        else visit.Index = found;
        Notice("");
        return true;
    }

    // Files and Explorer move focus into the filtered list. A single Down
    // must not select the next, unrelated file in the underlying directory.
    private bool SearchListKey(EditorKey key)
    {
        if (field is not ("find" or "results")) return false;
        bool entering = field == "find";
        if (entering && (key.Ctrl || key.Alt || key.Key is not ("Down" or "Up" or "Tab"))) return false;
        if (!entering && key.Key == "Tab" && !key.Ctrl && !key.Alt)
        {
            BeginInput("find", Page.Query);
            return true;
        }
        var visit = Visit(Page);
        bool inFolder = visit.Location == null;
        int[] matches = Page.Query.Length != 0 ? Hits(Page.Query) :
            Enumerable.Range(0, inFolder ? Page.Rows.Count : DirectoryRows(visit.Location).Length).ToArray();
        if (matches.Length == 0)
        {
            if (entering) { Notice("Совпадений нет. Измените запрос или нажмите Esc"); return true; }
            EndInput();
            return key.Key == "Esc";
        }
        if (entering)
        {
            field = "results";
            int index = key.Key == "Up" || key.Key == "Tab" && key.Shift ? matches[^1] : matches[0];
            if (inFolder) Page.Seek(index);
            else visit.Index = index;
            Notice("");
            return true;
        }
        if (key.Control && key.Key is "C" or "X" or "Space" or "A")
        {
            if (!inFolder) return true;
            if (key.Key == "A")
            {
                Page.Anchor = -1;
                Page.Marked = matches.Select(i => Page.Rows[i]).ToHashSet();
            }
            else if (key.Key == "Space") ToggleSelection(Page.Cursor);
            else Copy(key.Key == "X", false);
            return true;
        }
        if (!key.Alt && (key.Motion || key.Key is "PageUp" or "PageDown"))
        {
            int by = grid ? GridColumns : 1;
            int current = Array.IndexOf(matches, inFolder ? Page.Cursor : visit.Index);
            int next = Math.Clamp(key.Key switch
            {
                "Home" => 0, "End" => matches.Length - 1, "Left" => current - 1, "Right" => current + 1,
                "Down" => current + by, "Up" => current - by,
                "PageUp" => current - 7 * by, "PageDown" => current + 7 * by, _ => current
            }, 0, matches.Length - 1);
            if (!inFolder) visit.Index = matches[next];
            else SelectResult(matches, next, key.Shift, key.Ctrl);
            Notice("");
            return true;
        }
        // File operations below use the original row identities. Keep the
        // selected items but drop the filter before renaming or deleting.
        EndInput();
        if (key.Key == "Esc") { Notice(""); return true; }
        return false;
    }

    private void SelectResult(int[] matches, int position, bool shift, bool ctrl)
    {
        if (shift)
        {
            if (Page.Anchor < 0 || !matches.Contains(Page.Anchor)) Page.Anchor = Page.Cursor;
            int first = Math.Max(0, Array.IndexOf(matches, Page.Anchor));
            Page.Marked = matches[Math.Min(first, position)..(Math.Max(first, position)+1)]
                .Select(i => Page.Rows[i]).ToHashSet();
            Page.Cursor = matches[position];
        }
        else if (ctrl)
        {
            Page.Marked ??= Page.Selected.Select(i => Page.Rows[i]).ToHashSet();
            Page.Anchor = -1;
            Page.Cursor = matches[position];
        }
        else Page.Seek(matches[position]);
    }
}
