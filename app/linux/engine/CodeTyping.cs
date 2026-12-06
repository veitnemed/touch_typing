using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record CodePair(int Open, int Close);
internal sealed record CodeAssistCheckpoint(int Indent, int Dedent, int PreviousIndent, CodePair[] Pairs);

internal sealed class CodeAssist
{
    internal const string Mode = "CodeAssist";
    internal const string Title = "Python · с автодополнением";
    private static readonly HashSet<string> Blocks = ["def", "class", "for", "if", "elif", "else", "while",
        "try", "with", "finally", "except", "async", "match", "case"];
    private readonly List<CodePair> pairs = [];
    internal int Dedent { get; private set; }
    internal int Indent { get; private set; }
    private int previousIndent;

    internal static bool IsCode(string mode) => mode is "Project" or Mode or PythonTypingMaterial.MixedMode || GitTypingMaterial.IsMode(mode) ||
        mode?.StartsWith("project:", StringComparison.Ordinal) == true;

    internal static int LineStart(string source, int position) =>
        position == 0 ? 0 : source.LastIndexOf('\n', position - 1) + 1;

    private static int Leading(string row) => row.Length - row.TrimStart(' ').Length;

    internal int EnterLine(string previous, string current)
    {
        pairs.Clear();
        int inherited = string.IsNullOrWhiteSpace(previous) ? previousIndent : Leading(previous);
        var trimmed = previous.Trim();
        var first = trimmed.Split([' ', '(', ':'], 2)[0];
        if (Blocks.Contains(first) && IsBlockColon(trimmed)) inherited += 4;
        // A blank source line needs only Enter. Preserve the inherited indent
        // for its successor, as the editor trims indent-only lines on Enter.
        previousIndent = inherited;
        int required = Leading(current);
        Indent = Math.Min(required, inherited);
        Dedent = current.Length == 0 ? 0 : Math.Max(0, inherited - required);
        return Indent;
    }

    private static bool IsBlockColon(string row)
    {
        var comment = PythonHighlight.For(row, "practice.py").FirstOrDefault(span => span.Kind == "comment");
        return (comment == null ? row : row[..comment.Start]).TrimEnd().EndsWith(':');
    }

    internal bool RemoveIndent()
    {
        if (Dedent == 0) return false;
        int step = (Indent + Dedent) % 4;
        int removed = Math.Min(Dedent, step == 0 ? 4 : step);
        Dedent -= removed;
        previousIndent = Math.Max(0, previousIndent - removed);
        return true;
    }

    internal void DiscardSurplusIndent()
    {
        previousIndent = Math.Max(0, previousIndent - Dedent);
        Dedent = 0;
    }

    internal void Rewind(int column)
    {
        pairs.RemoveAll(pair => pair.Open >= column);
        Indent = Math.Min(Indent, column);
    }

    internal bool CanSkip(int column) => pairs.Any(pair => pair.Close == column);

    internal void Pass(int column, int count = 1) =>
        pairs.RemoveAll(pair => pair.Close >= column && pair.Close - column < count);

    internal int SkipFor(string source, int position, char input)
    {
        // An explicitly typed closer takes precedence. Otherwise follow only
        // real, already-inserted closers, and commit nothing on an unmatched key.
        if (position == source.Length || source[position] == input) return 0;
        int column = position - LineStart(source, position);
        for (int skipped = 0; CanSkip(column + skipped);)
        {
            skipped++;
            if (position + skipped >= source.Length) return 0;
            if (source[position + skipped] == input) return skipped;
        }
        return 0;
    }

    internal int RecommendedAdvance(string source, int position)
    {
        int column = position - LineStart(source, position);
        int distance = 0;
        while (position + distance < source.Length && CanSkip(column + distance)) distance++;
        return position + distance < source.Length ? distance : 0;
    }

    internal int[] Closing(int column) =>
        pairs.Where(pair => pair.Close >= column).Select(pair => pair.Close).Order().ToArray();

    internal void AddPair(string source, int at)
    {
        char opener = source[at];
        char closer = opener switch { '(' => ')', '[' => ']', '{' => '}', '\'' => '\'', '"' => '"', _ => '\0' };
        if (closer == '\0') return;
        var spans = PythonHighlight.For(source, "practice.py");
        var context = spans.FirstOrDefault(span => at >= span.Start && at < span.End && span.Kind is "string" or "comment");
        int start = LineStart(source, at);
        int end = source.IndexOf('\n', at);
        if (end < 0) end = source.Length;
        if (opener == closer)
        {
            int matching = PythonHighlight.MatchingQuote(source, at);
            if (matching > at && matching < end) pairs.Add(new(at - start, matching - start));
            return;
        }
        if (context != null) return;
        int depth = 1;
        for (int i = at + 1; i < end; i++)
        {
            if (spans.Any(span => i >= span.Start && i < span.End && span.Kind is "string" or "comment")) continue;
            if (source[i] == opener) depth++;
            else if (source[i] == closer && --depth == 0)
            {
                pairs.Add(new(at - start, i - start));
                return;
            }
        }
    }

    internal CodeAssistCheckpoint Checkpoint() => new(Indent, Dedent, previousIndent, [.. pairs]);

    internal void Restore(CodeAssistCheckpoint checkpoint, string row, int column)
    {
        if (checkpoint == null) return;
        int leading = Leading(row);
        if (checkpoint.Indent < 0 || checkpoint.Indent > leading || checkpoint.Indent > column ||
            checkpoint.Dedent is < 0 or > 1000 || checkpoint.PreviousIndent is < 0 or > 1000 ||
            checkpoint.Pairs == null || checkpoint.Pairs.Length > row.Length ||
            checkpoint.Pairs.Any(pair => pair == null || pair.Open < 0 || pair.Open >= column ||
                pair.Close < column || pair.Close >= row.Length))
            throw ClassicTypingPlan.InvalidDraft();
        Indent = checkpoint.Indent;
        Dedent = checkpoint.Dedent;
        previousIndent = checkpoint.PreviousIndent;
        pairs.AddRange(checkpoint.Pairs);
    }
}

internal static class CodeTypingView
{
    internal static string Row(string source, int start)
    {
        int end = source.IndexOf('\n', start);
        return end < 0 ? source[start..] : source[start..end];
    }

    internal static object Frame(TypingAttempt attempt, int priorLines, IEnumerable<string> next,
        CodeAssist assist, int recommendedAdvance, bool shell)
    {
        string target = attempt.Target;
        int start = CodeAssist.LineStart(target, attempt.Position);
        int caretStart = CodeAssist.LineStart(target, attempt.Cursor);
        int column = attempt.Position - start;
        var rows = new List<string>(4);
        var paints = new List<PythonHighlight.Span[]>(4);
        bool first = true;
        foreach (string text in next.Prepend(target))
        {
            var spans = shell ? null : PythonHighlight.For(text, "practice.py");
            int offset = first ? start : 0;
            first = false;
            while (offset < text.Length && rows.Count < 4)
            {
                int end = text.IndexOf('\n', offset);
                if (end < 0) end = text.Length;
                string row = text[offset..end];
                rows.Add(row);
                paints.Add(shell ? GitTypingMaterial.Highlight(row) : spans.Where(span => span.End > offset && span.Start < end)
                    .Select(span => new PythonHighlight.Span(Math.Max(0, span.Start - offset),
                        Math.Min(end, span.End) - offset, span.Kind)).ToArray());
                offset = end + 1;
            }
            if (rows.Count == 4) break;
        }
        while (rows.Count < 4)
        {
            rows.Add("");
            paints.Add([]);
        }
        return new { rows, highlights = paints, line = priorLines + CountLines(target.AsSpan(0, start)), column,
            syntax = shell ? "shell" : "python", help = shell ? GitTypingMaterial.Help(rows[0]) : null,
            cursorLine = CountLines(target.AsSpan(start, caretStart - start)), cursorColumn = attempt.Cursor - caretStart,
            actionColumn = attempt.Cursor - caretStart + recommendedAdvance,
            assisted = assist != null, closing = assist?.Closing(column) ?? [],
            dedent = assist?.Dedent ?? 0, indent = assist?.Indent ?? 0 };
    }

    internal static int CountLines(ReadOnlySpan<char> text)
    {
        int lines = 0;
        foreach (char character in text)
            if (character == '\n') lines++;
        return lines;
    }
}
