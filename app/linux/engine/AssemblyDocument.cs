using System;

namespace TouchTypingStudio;

// Offsets refer to LF text, just as they do in the two editor views. Lesson
// content is restricted to BMP characters (one offset in both GTK and WPF).
internal sealed class AssemblyDocument(string name, string text)
{
    internal string Name => name;
    internal string Text { get; private set; } = text;
    internal int Anchor { get; private set; }
    internal int Caret { get; private set; }
    internal int FocusStart { get; private set; } = -1;
    internal int FocusEnd { get; private set; } = -1;
    private int? column;
    private int Left => Math.Min(Anchor, Caret);
    private int Right => Math.Max(Anchor, Caret);
    internal string Selected => Text[Left..Right];
    internal bool AtSlot => FocusStart >= 0 && Left == FocusStart && Right == FocusEnd;
    internal object View => new { Name, Text, Anchor, Caret, FocusStart, FocusEnd };

    // A preview owns its selection, mark and preferred vertical column.
    // The only shared data are immutable strings.
    internal AssemblyDocument Snapshot() => new(Name, Text)
    {
        Anchor = this.Anchor, Caret = this.Caret, FocusStart = this.FocusStart,
        FocusEnd = this.FocusEnd, column = this.column
    };

    internal void Mark(int start, int end)
    {
        FocusStart = start;
        FocusEnd = end;
    }

    internal void Place(int position, bool extend = false)
    {
        column = null;
        Caret = Math.Clamp(position, 0, Text.Length);
        if (!extend) Anchor = Caret;
    }

    internal void FocusSlot()
    {
        Place(FocusStart);
        Place(FocusEnd, true);
    }

    internal void Insert(string value)
    {
        Text = Text[..FocusStart] + value + Text[FocusEnd..];
        Place(FocusStart + value.Length);
    }

    // Free editing, unlike Insert(), which fills a protected slot.
    internal bool ReplaceSelection(string value)
    {
        int left = Left, right = Right;
        if (left == right && value.Length == 0) return false;
        string updated = Text[..left] + value + Text[right..];
        if (updated.Length > 4096) return false;
        Text = updated;
        Place(left + value.Length);
        return true;
    }

    internal bool Erase(bool backward)
    {
        if (Anchor == Caret)
        {
            if (backward && Caret == 0 || !backward && Caret == Text.Length) return false;
            Place(Caret + (backward ? -1 : 1), true);
        }
        return ReplaceSelection("");
    }

    private int Start(int offset) => offset <= 0 ? 0 : Text.LastIndexOf('\n', offset - 1) + 1;
    private int End(int offset)
    {
        int end = Text.IndexOf('\n', offset);
        return end < 0 ? Text.Length : end;
    }

    internal void SelectLine()
    {
        int anchor = Start(Left);
        int end = End(Right);
        Place(anchor);
        Place(end + 1, true);
    }

    private static int Kind(char c) => char.IsWhiteSpace(c) ? 0 : char.IsLetterOrDigit(c) || c == '_' ? 1 : 2;

    private int WordBoundary(int direction)
    {
        int pos = Caret;
        int Peek() => direction > 0 ? pos : pos - 1;
        bool InLine() => Peek() >= 0 && Peek() < Text.Length && Text[Peek()] != '\n';
        if (!InLine()) return pos + direction;
        while (InLine() && Kind(Text[Peek()]) == 0) pos += direction;
        if (!InLine()) return pos;
        int kind = Kind(Text[Peek()]);
        while (InLine() && Kind(Text[Peek()]) == kind) pos += direction;
        return pos;
    }

    internal void Move(string key, bool ctrl, bool extend)
    {
        int direction = key is "Left" or "Up" ? -1 : 1;
        int start = Start(Caret);
        switch (key)
        {
            case "Left":
            case "Right":
                int target = ctrl ? WordBoundary(direction) :
                    !extend && Anchor != Caret ? (direction < 0 ? Left : Right) : Caret + direction;
                Place(target, extend);
                break;
            case "Home":
                int first = start;
                while (first < Text.Length && Text[first] == ' ') first++;
                Place(ctrl ? 0 : Caret == first ? start : first, extend);
                break;
            case "End":
                Place(ctrl ? Text.Length : End(Caret), extend);
                break;
            case "Up":
            case "Down":
                int desired = column ?? Caret - start;
                int next = direction < 0 ? Start(start - 1) : End(Caret) + 1;
                if (direction < 0 && start == 0) Place(0, extend);
                else if (next > Text.Length) Place(Text.Length, extend);
                else Place(Math.Min(next + desired, End(next)), extend);
                column = desired;
                break;
        }
    }
}
