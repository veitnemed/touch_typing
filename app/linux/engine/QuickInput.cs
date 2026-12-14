using System;

namespace TouchTypingStudio;

// Single-line input for workspace text fields. Offsets index BMP characters in its
// UTF-16 text, as they do in the GTK and WPF editor payloads.
internal sealed class QuickInput(int limit, string text = "")
{
    internal string Text { get; private set; } = text;
    internal int Anchor { get; private set; }
    internal int Caret { get; private set; }
    private int Start => Math.Min(Anchor, Caret);
    private int End => Math.Max(Anchor, Caret);
    internal string Selected => Text[Start..End];

    internal void Insert(string value) => Replace(Start, End, value);

    internal void Select(int anchor, int caret)
    {
        Anchor = Math.Clamp(anchor, 0, Text.Length);
        Caret = Math.Clamp(caret, 0, Text.Length);
    }

    internal void Edit(EditorKey key)
    {
        if (key.Alt) return;
        switch (key.Key)
        {
            case "A" when key.Control:
                Anchor = 0;
                Caret = Text.Length;
                break;
            case "Left":
            case "Right":
                int direction = key.Key == "Left" ? -1 : 1;
                int position = key.Ctrl ? WordEdge(direction) : Caret + direction;
                if (!key.Ctrl && !key.Shift && Anchor != Caret)
                    position = direction < 0 ? Start : End;
                Move(position, key.Shift);
                break;
            case "Home":
            case "End":
                Move(key.Key == "Home" ? 0 : Text.Length, key.Shift);
                break;
            case "Backspace" when key.Bare || key.Control:
                Delete(-1, key.Ctrl);
                break;
            case "Delete" when key.Bare || key.Control:
                Delete(1, key.Ctrl);
                break;
            default:
                if (key.Printable is char c) Replace(Start, End, c.ToString());
                break;
        }
    }

    internal bool ClipboardKey(EditorKey key, NotebookClipboard clipboard)
    {
        if (!key.Control || key.Key is not ("C" or "X" or "V")) return false;
        if (key.Key == "V")
        {
            string value = clipboard.Text.Split('\r', '\n')[0];
            if (value.Length > 0) Replace(Start, End, value);
        }
        else if (Start != End)
        {
            clipboard.WriteText(Text[Start..End]);
            if (key.Key == "X") Replace(Start, End, "");
        }
        return true;
    }

    private void Move(int position, bool extend)
    {
        Caret = Math.Clamp(position, 0, Text.Length);
        if (!extend) Anchor = Caret;
    }

    private void Delete(int direction, bool word)
    {
        if (Anchor != Caret)
        {
            Replace(Start, End, "");
            return;
        }
        int edge = word ? WordEdge(direction) : Math.Clamp(Caret + direction, 0, Text.Length);
        Replace(Math.Min(edge, Caret), Math.Max(edge, Caret), "");
    }

    private void Replace(int start, int end, string value)
    {
        if (Text.Length - (end - start) + value.Length > limit) return;
        Text = Text[..start] + value + Text[end..];
        Move(start + value.Length, false);
    }

    private enum CharacterKind { Space, Word, Separator }

    private static CharacterKind Kind(char c) => char.IsWhiteSpace(c) ? CharacterKind.Space :
        char.IsLetterOrDigit(c) || c == '_' ? CharacterKind.Word : CharacterKind.Separator;

    // An underscore stays inside a word. Dots and other punctuation form
    // separate runs, so Ctrl+Backspace can remove an extension in two steps.
    private int WordEdge(int direction)
    {
        int index = direction < 0 ? Caret - 1 : Caret;
        bool InRange() => index >= 0 && index < Text.Length;
        while (InRange() && Kind(Text[index]) == CharacterKind.Space) index += direction;
        if (InRange())
        {
            CharacterKind kind = Kind(Text[index]);
            while (InRange() && Kind(Text[index]) == kind) index += direction;
        }
        return direction < 0 ? index + 1 : index;
    }
}
