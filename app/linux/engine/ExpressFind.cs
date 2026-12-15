using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A separate search buffer per editor lets the user return to the same
// occurrence after checking a train in the notebook.
internal sealed class ExpressFind(AssemblyDocument file)
{
    private readonly QuickInput input = new(64);
    private readonly List<int> hits = [];
    internal readonly DocumentFindEvidence Evidence = new();
    private int index = -1;
    private bool visible;
    internal bool Focused { get; private set; }
    internal int Count => hits.Count;
    internal string Query => input.Text;
    internal object View => !visible ? null : new
    {
        query = input.Text, input.Anchor, input.Caret, index = index + 1, count = Count,
        matches = hits.Select(start => new { start, end = start + input.Text.Length }), Focused
    };

    internal void Open()
    {
        visible = Focused = true;
        Evidence.Begin(file);
        input.Edit(new("A", true, false, false));
        Select();
    }

    internal void Close() => visible = Focused = false;
    internal void Blur() => Focused = false;

    internal void Next(bool backwards)
    {
        if (Count == 0) return;
        visible = true;
        index = (index + (backwards ? Count - 1 : 1)) % Count;
        Select(next: true);
    }

    internal void Edit(EditorKey key, NotebookClipboard clipboard)
    {
        string previous = input.Text;
        if (!input.ClipboardKey(key, clipboard)) input.Edit(key);
        if (input.Text == previous) return;
        hits.Clear();
        if (input.Text.Length != 0)
        {
            Search(input.Text);
            // A Russian city and a Latin shelf code often occur in the same
            // session. Try the other layout only if the literal has no hits.
            if (Count == 0) Search(OtherLayout(input.Text));
        }
        index = Count == 0 ? -1 : 0;
        Select();
    }

    internal static string OtherLayout(string text)
    {
        return new(text.ToLowerInvariant().Select(c =>
        {
            var key = TypingKeyboard.Hint(c, Layout.English);
            if (key == null || key.IsShifted) return c;
            var other = key.Layout == Layout.Russian ? Layout.English : Layout.Russian;
            string value = key.Cap.Base(other);
            return value?.Length == 1 ? value[0] : c;
        }).ToArray());
    }

    private void Search(string query)
    {
        int position = 0;
        while ((position = file.Text.IndexOf(query, position, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            hits.Add(position);
            position += query.Length;
        }
    }

    private void Select(bool next = false)
    {
        if (Count == 0) { Evidence.Invalidate(); return; }
        int start = hits[index], end = start + input.Text.Length;
        int? previous = next ? Math.Min(file.Anchor, file.Caret) : null;
        file.Place(start);
        file.Place(end, true);
        Evidence.Selected(file, start, end, Count, previous);
    }
}
