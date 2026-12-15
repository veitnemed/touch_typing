using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static TouchTypingStudio.LabScene;

namespace TouchTypingStudio;

internal sealed partial class LiveNotebook
{
    private const int IndentSize = 4, TypingInterval = 1000;
    private static readonly Regex PythonBlock = new(@"^\s*(?:(?:async\s+)?(?:def|for|with)|class|if|elif|else|while|try|except|finally|match|case)\b.*:\s*$",
        RegexOptions.CultureInvariant);
    private int? preferredColumn;
    private (string Cell, string Operation, int Caret, long Time) previousEdit;
    private int Lower => Math.Min(Anchor, Caret);
    private int Upper => Math.Max(Anchor, Caret);

    private void EndTextGesture()
    {
        previousEdit = default;
        preferredColumn = null;
    }

    private void Place(int caret, int anchor)
    {
        string source = Text;
        Document.Caret = InsertionBoundary(source, Math.Clamp(caret, 0, source.Length));
        Document.Anchor = InsertionBoundary(source, Math.Clamp(anchor, 0, source.Length));
    }

    private bool TextKey(EditorKey key, long now)
    {
        string name = key.Key;
        if (key.Alt) return false;
        if (name == "Esc" && key.Bare)
        {
            if (Anchor == Caret) return Invoke("leave");
            Place(Caret, Caret);
            EndTextGesture();
            return true;
        }
        if (key.Control)
        {
            switch (name)
            {
                case "A": EndTextGesture(); Document.SelectAll(); return true;
                case "C": case "X": return CopyText(name == "X");
                case "V": return PasteText();
                case "Z": return Invoke("undo");
                case "Y": return Invoke("redo");
                case "L": return SelectLines();
                case "[": return IndentLines(true);
                case "]": return IndentLines(false);
            }
        }
        if (key.Ctrl && key.Shift && name == "Z") return Invoke("redo");
        if (key.Motion && (!key.Ctrl || name is "Left" or "Right" or "Home" or "End")) return MoveCaret(key);
        if (name is "Delete" or "Backspace" && !key.Shift) return EraseText(name == "Backspace", key.Ctrl, now);
        if (key.Enter && key.Bare) return NewLine();
        if (name == "Tab" && !key.Ctrl)
        {
            if (key.Shift) return IndentLines(true);
            return Tab();
        }
        if (key.Ctrl) return false;
        string printable = key.Character ?? key.Printable?.ToString() ?? "";
        if (printable.Length == 0 || printable.Any(char.IsControl)) return false;
        return Replace(Lower, Upper, printable, printable.All(c => char.IsLetterOrDigit(c) || c == '_') ? "type" : "", now);
    }

    private bool SelectLines()
    {
        EndTextGesture();
        string text = Text;
        Place(Math.Min(text.Length, LineEnd(text, Upper) + 1), LineStart(text, Lower));
        return true;
    }

    private bool CopyText(bool cut)
    {
        string text = Text;
        int start = Lower, end = Upper;
        bool linewise = start == end;
        if (linewise)
        {
            start = LineStart(text, Caret);
            end = Math.Min(text.Length, LineEnd(text, Caret) + 1);
        }
        EndTextGesture();
        string copied = text[start..end];
        if (linewise && !copied.EndsWith('\n')) copied += "\n";
        if (cut)
        {
            int deleteStart = linewise && end == text.Length && start > 0 && (start == end || text[end - 1] != '\n') ? start - 1 : start;
            if (!Replace(deleteStart, end, "")) return false;
        }
        Clipboard.WriteText(copied, linewise: linewise);
        return true;
    }

    private bool PasteText()
    {
        EndTextGesture();
        if (Clipboard.Text.Length == 0) return true;
        string text = Clipboard.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        bool linewise = Clipboard.Linewise && Anchor == Caret && text.IndexOf('\n') == text.Length - 1;
        int caret = Caret, first = linewise ? LineStart(Text, caret) : Lower;
        if (!Replace(first, linewise ? first : Upper, text)) return false;
        if (linewise) Place(caret + text.Length, caret + text.Length);
        Document.TransferFrom(Clipboard.Origin, text);
        return true;
    }

    private bool MoveCaret(EditorKey key)
    {
        string text = Text;
        int start = LineStart(text, Caret), end = LineEnd(text, Caret);
        bool vertical = key.Key is "Up" or "Down";
        if (!vertical) preferredColumn = null;
        previousEdit = default;
        int next = key.Key switch
        {
            "Left" => !key.Shift && Anchor != Caret ? Lower : key.Ctrl ? EditorWordEdge(text, Caret, true) : PreviousBoundary(text, Caret),
            "Right" => !key.Shift && Anchor != Caret ? Upper : key.Ctrl ? EditorWordEdge(text, Caret, false) : NextBoundary(text, Caret),
            "Home" when key.Ctrl => 0,
            "Home" => Caret == IndentEnd(text, start) ? start : IndentEnd(text, start),
            "End" => key.Ctrl ? text.Length : end,
            "Up" when start > 0 => Vertical(text, LineStart(text, start - 1), preferredColumn ??= Column(text, start, Caret)),
            "Down" when end < text.Length => Vertical(text, end + 1, preferredColumn ??= Column(text, start, Caret)),
            "Up" => 0,
            "Down" => text.Length,
            _ => Caret
        };
        Place(next, key.Shift ? Anchor : next);
        return true;
    }

    private static int Column(string text, int start, int end)
    {
        int column = 0;
        for (int position = start; position < end; position += StringInfo.GetNextTextElementLength(text.AsSpan(position)))
            column += text[position] == '\t' ? IndentSize - column % IndentSize : 1;
        return column;
    }

    private static int Vertical(string text, int start, int desired)
    {
        int column = 0, position = start;
        for (int end = LineEnd(text, start); position < end; position += StringInfo.GetNextTextElementLength(text.AsSpan(position)))
        {
            column += text[position] == '\t' ? IndentSize - column % IndentSize : 1;
            if (column > desired) break;
        }
        return position;
    }

    private bool EraseText(bool left, bool word, long now)
    {
        if (Anchor != Caret) return Replace(Lower, Upper, "");
        string text = Text;
        int edge = word ? left ? EditorWordEdge(text, Caret, true) : EditorDeleteRightEdge(text, Caret) :
            left ? PreviousBoundary(text, Caret) : NextBoundary(text, Caret);
        int start = LineStart(text, Caret);
        if (!word && left && Caret > start && Caret <= IndentEnd(text, start) && text[Caret - 1] == ' ')
        {
            int column = Column(text, start, Caret);
            int limit = Math.Max(0, column - (column - 1) % IndentSize - 1);
            while (edge > start && text[edge - 1] == ' ' && Column(text, start, edge) > limit) edge--;
        }
        if (edge == Caret) return true;
        return Replace(Math.Min(edge, Caret), Math.Max(edge, Caret), "", word ? "" : left ? "backspace" : "delete", now);
    }

    private static int IndentEnd(string text, int start)
    {
        int end = start;
        while (end < text.Length && text[end] is ' ' or '\t') end++;
        return end;
    }

    private bool NewLine()
    {
        string text = Text;
        int start = LineStart(text, Lower);
        string indent = text[start..Math.Min(Lower, IndentEnd(text, start))];
        string prefix = text[start..Lower];
        if (Document.IsCode(Selected) && PythonBlock.IsMatch(prefix)) indent += new string(' ', IndentSize);
        return Replace(Lower, Upper, "\n" + indent);
    }

    private bool Tab()
    {
        string text = Text;
        int start = LineStart(text, Lower), end = LineEnd(text, Lower);
        if (Anchor != Caret && (Upper > end || Lower == start && Upper == end)) return IndentLines(false);
        if (Anchor == Caret && IndentEnd(text, start) == end)
        {
            int previous = start > 0 ? LineStart(text, start - 1) : 0;
            string previousLine = start > 0 ? text[previous..(start - 1)] : "";
            int inherited = Column(text, previous, IndentEnd(text, previous));
            if (Document.IsCode(Selected) && PythonBlock.IsMatch(previousLine)) inherited += IndentSize;
            int desired = Math.Max(IndentSize, inherited);
            if (Column(text, start, end) < desired) return Replace(start, end, new string(' ', desired));
        }
        return Replace(Lower, Upper, new string(' ', IndentSize - Column(text, start, Lower) % IndentSize));
    }

    private bool IndentLines(bool outdent)
    {
        string text = Text;
        int start = LineStart(text, Lower);
        int end = LineEnd(text, Upper > Lower && Upper == LineStart(text, Upper) ? Upper - 1 : Upper);
        var edits = new List<(int Start, int Removed, string Inserted)>();
        for (int line = start; line <= end; line = LineEnd(text, line) + 1)
        {
            int content = IndentEnd(text, line);
            int current = Column(text, line, content);
            int desired = outdent ? Math.Max(0, current - 1) / IndentSize * IndentSize : (current / IndentSize + 1) * IndentSize;
            if (desired != current) edits.Add((line, content - line, new string(' ', desired)));
        }
        if (edits.Count == 0) return true;
        var changed = new StringBuilder();
        int copied = start;
        foreach (var edit in edits)
        {
            changed.Append(text, copied, edit.Start - copied).Append(edit.Inserted);
            copied = edit.Start + edit.Removed;
        }
        changed.Append(text, copied, end - copied);
        int oldCaret = Caret, oldAnchor = Anchor;
        if (!Replace(start, end, changed.ToString(), preserveOrigin: true)) return false;
        Place(Map(oldCaret), Map(oldAnchor));
        return true;

        int Map(int offset)
        {
            int delta = 0;
            foreach (var change in edits)
            {
                if (offset < change.Start) break;
                if (offset < change.Start + change.Removed) return change.Start + delta + change.Inserted.Length;
                delta += change.Inserted.Length - change.Removed;
            }
            return offset + delta;
        }
    }

    private bool Replace(int first, int last, string value, string operation = "", long now = 0, bool preserveOrigin = false)
    {
        preferredColumn = null;
        if (Text.AsSpan(first, last - first).SequenceEqual(value))
        {
            Place(first + value.Length, first + value.Length);
            previousEdit = default;
            return true;
        }
        bool merge = operation.Length != 0 && previousEdit.Cell == SelectedId && previousEdit.Operation == operation &&
            previousEdit.Caret == Caret && Anchor == Caret && now - previousEdit.Time is >= 0 and <= TypingInterval;
        bool replacingCell = first == 0 && last == Text.Length && last > 0;
        if (!Document.ReplaceRange(first, last, value, recordRevision: !merge)) return false;
        if (replacingCell && !preserveOrigin) Document.TransferFrom(null, "");
        Place(Caret, Caret);
        previousEdit = operation.Length == 0 ? default : (SelectedId, operation, Caret, now);
        return true;
    }

    internal void Blur() => EndTextGesture();
}
