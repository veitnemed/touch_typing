using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record CodePair(int Open, int Close);
internal sealed record CodeCompletionEffect(int Id, int Start, int Length);
internal sealed record CodeCompletionError(int Start, int End, string Text);
internal sealed record CodeAssistCheckpoint(int Indent, int Dedent, int PreviousIndent, CodePair[] Pairs,
    string Library = null, CodeCompletionError WrongCompletion = null);

internal sealed class CodeAssist(string library = "python", bool strict = false)
{
    internal const string Mode = "CodeAssist";
    internal const string Title = "Python · с автодополнением";
    private static readonly HashSet<string> Blocks = ["def", "class", "for", "if", "elif", "else", "while",
        "try", "with", "finally", "except", "async", "match", "case"];
    private readonly List<CodePair> pairs = [];
    private readonly PythonCompletion completion = new(library, strict);
    internal string Library => completion.SelectedLibrary;
    internal CodeCompletionEffect Completion { get; private set; }
    internal CodeCompletionError WrongCompletion { get; private set; }
    private int completionId;
    private string suggestionSource;
    private int suggestionPosition = -1;
    private PythonCompletionMatch matches;
    internal int Selection { get; private set; }
    internal int Dedent { get; private set; }
    internal int Indent { get; private set; }
    private int previousIndent;

    internal static bool IsCode(string mode) => mode is "Project" or PythonPractice.Mode or "exam:python-file" or Mode or PythonTypingMaterial.MixedMode || GitTypingMaterial.IsMode(mode) ||
        mode?.StartsWith("project:", StringComparison.Ordinal) == true;

    internal static int LineStart(string source, int position) =>
        position == 0 ? 0 : source.LastIndexOf('\n', position - 1) + 1;

    private static int Leading(string row) => row.Length - row.TrimStart(' ').Length;

    internal int EnterLine(string previous, string current)
    {
        pairs.Clear();
        Completion = null;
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
        // Keep a pair after backing over its closer so it is still visible
        // and can be crossed again. Backspacing the opener removes both.
        pairs.RemoveAll(pair => pair.Open >= column);
        Indent = Math.Min(Indent, column);
        Completion = null;
    }

    internal bool CanSkip(int column) => pairs.Any(pair => pair.Close == column);

    internal PythonCompletionMatch Suggestions(string source, int position)
    {
        if (WrongCompletion != null) return null;
        if (!ReferenceEquals(suggestionSource, source) || suggestionPosition != position)
        {
            suggestionSource = source;
            suggestionPosition = position;
            matches = completion.At(source, position);
            Selection = 0;
        }
        return matches;
    }

    internal void SelectSuggestion(string source, int position, int step)
    {
        if (Suggestions(source, position) is { } menu)
            Selection = (Selection + step + menu.Items.Length) % menu.Items.Length;
    }

    internal void FlashCompletion(int column, int count) =>
        Completion = new(++completionId, column, count);

    internal void RejectCompletion(int start, int end, string name)
    {
        WrongCompletion = new(start, end, name);
        Completion = null;
        Selection = 0;
    }

    // Return true when Backspace also has to remove a previously typed
    // character, as in accepting "min" when "minimum" was the target.
    internal bool RemoveWrongCompletionCharacter(int column)
    {
        var wrong = WrongCompletion;
        WrongCompletion = wrong.Start + wrong.Text.Length - 1 <= column
            ? null : wrong with { Text = wrong.Text[..^1] };
        return wrong.Start + wrong.Text.Length == column;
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

    internal CodeAssistCheckpoint Checkpoint() =>
        new(Indent, Dedent, previousIndent, [.. pairs], Library, WrongCompletion);

    internal void Restore(CodeAssistCheckpoint checkpoint, string row, int column)
    {
        if (checkpoint == null) return;
        int leading = Leading(row);
        if (checkpoint.Indent < 0 || checkpoint.Indent > leading || checkpoint.Indent > column ||
            checkpoint.Dedent is < 0 or > 1000 || checkpoint.PreviousIndent is < 0 or > 1000 ||
            checkpoint.Pairs == null || checkpoint.Pairs.Length > row.Length ||
            checkpoint.Pairs.Any(pair => pair == null || pair.Open < 0 || pair.Open >= column ||
                pair.Close <= pair.Open || pair.Close >= row.Length))
            throw ClassicTypingPlan.InvalidDraft();
        Indent = checkpoint.Indent;
        Dedent = checkpoint.Dedent;
        previousIndent = checkpoint.PreviousIndent;
        pairs.AddRange(checkpoint.Pairs);
        if (checkpoint.WrongCompletion is { } wrong)
        {
            if (wrong.Start < 0 || wrong.Start > column || wrong.End <= column || wrong.End > row.Length ||
                string.IsNullOrEmpty(wrong.Text) || wrong.Text.Length > 256 || wrong.Start + wrong.Text.Length < column ||
                wrong.Text.Any(character => !char.IsLetterOrDigit(character) && character != '_') ||
                !wrong.Text.AsSpan(0, column - wrong.Start).SequenceEqual(row.AsSpan(wrong.Start, column - wrong.Start)))
                throw ClassicTypingPlan.InvalidDraft();
            WrongCompletion = wrong;
        }
    }
}

internal sealed class CodeTypingView
{
    private const int VisibleRows = 4;
    // Both the target and its look-ahead stay fixed for a given attempt.
    // Only the caret, editor assistance and completion data move within a row.
    private sealed record Page(TypingAttempt Attempt, int Start, int Line, List<string> Rows,
        List<PythonHighlight.Span[]> Highlights, string Help);
    private Page page;

    internal static string Row(string source, int start)
    {
        int end = source.IndexOf('\n', start);
        return end < 0 ? source[start..] : source[start..end];
    }

    private static Page Build(TypingAttempt attempt, int priorLines, int start, IEnumerable<string> next, bool shell)
    {
        string target = attempt.Target;
        var rows = new List<string>(VisibleRows);
        var paints = new List<PythonHighlight.Span[]>(VisibleRows);
        bool first = true;
        foreach (string text in next.Prepend(target))
        {
            var spans = shell ? null : PythonHighlight.For(text, "practice.py");
            int offset = first ? start : 0;
            first = false;
            while (offset < text.Length && rows.Count < VisibleRows)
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
            if (rows.Count == VisibleRows) break;
        }
        while (rows.Count < VisibleRows)
        {
            rows.Add("");
            paints.Add([]);
        }
        return new(attempt, start, priorLines + CountLines(target.AsSpan(0, start)),
            rows, paints, shell ? GitTypingMaterial.Help(rows[0]) : null);
    }

    internal object Frame(TypingAttempt attempt, int priorLines, IEnumerable<string> next,
        CodeAssist assist, bool shell)
    {
        string target = attempt.Target;
        int start = CodeAssist.LineStart(target, attempt.Position);
        int caretStart = CodeAssist.LineStart(target, attempt.Cursor);
        // True Type can leave the first error on an earlier line. Keep the
        // input point visible even across several consecutive newlines.
        int cursorLine = CountLines(target.AsSpan(start, caretStart - start));
        while (cursorLine >= VisibleRows)
        {
            start = target.IndexOf('\n', start) + 1;
            cursorLine--;
        }
        int hiddenPending = Math.Max(0, start - attempt.Position);
        if (page?.Attempt != attempt || page.Start != start)
            page = Build(attempt, priorLines, start, next, shell);
        int column = Math.Max(0, attempt.Position - start);
        var suggestions = assist?.Suggestions(target, attempt.Position);
        var wrong = assist?.WrongCompletion;
        int cursorColumn = wrong == null ? attempt.Cursor - caretStart : wrong.Start + wrong.Text.Length;
        return new { rows = page.Rows, highlights = page.Highlights, line = page.Line, column,
            syntax = shell ? "shell" : "python", help = page.Help,
            cursorLine, cursorColumn, hiddenPending,
            actionColumn = attempt.Cursor - caretStart,
            assisted = assist != null, closing = assist?.Closing(column) ?? [],
            library = assist?.Library, completion = assist?.Completion, wrongCompletion = wrong,
            suggestions = suggestions?.Items ?? [], suggestionIndex = assist?.Selection ?? 0,
            suggestionPrefix = suggestions?.Prefix ?? "", suggestionColumn = (suggestions?.Start ?? start) - start,
            rightExit = wrong == null && assist?.CanSkip(column) == true,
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
