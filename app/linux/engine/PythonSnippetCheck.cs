using System;
using System.Collections.Generic;

namespace TouchTypingStudio;

internal sealed record PythonSnippetIssue(int Line, int Column, int Length, string Message);
internal readonly record struct PythonSnippetLine(bool Continuation, bool HasCode, bool EndsWithColon,
    bool InString = false);

// Only scan delimiters and physical lines. Even nested f-strings are handled
// with a single explicit stack, without evaluating the pasted source.
internal static class PythonSnippetCheck
{
    internal static PythonSnippetIssue[] Check(string text) => Check(text, out _);

    internal static PythonSnippetIssue[] Check(string text, out PythonSnippetLine[] lines)
    {
        var source = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var scanner = new Scanner();
        lines = new PythonSnippetLine[source.Length];
        for (int i = 0; i < source.Length; i++)
            lines[i] = scanner.ReadLine(source[i], i + 1);
        return scanner.Finish();
    }

    private enum Kind { Bracket, String, Formatted, Field, Format }
    private readonly record struct Open(Kind Kind, char Mark, int Line, int Column, int Width = 1)
    {
        internal char Close => Mark switch { '(' => ')', '[' => ']', '{' => '}', _ => Mark };
        internal bool Quoted => Kind is Kind.String or Kind.Formatted;
    }

    private sealed class Scanner
    {
        private const int MaxIssues = 32;
        private readonly List<PythonSnippetIssue> issues = [];
        private readonly List<Open> stack = [];
        private bool continued;
        private int unclosedStringLine;
        private Open Top => stack.Count == 0 ? default : stack[^1];

        internal PythonSnippetLine ReadLine(string row, int line)
        {
            bool continuation = continued || stack.Count != 0;
            bool inString = Top.Quoted || Top.Kind == Kind.Format;
            continued = false;
            char last = '\0';
            int extraUnits = 0;
            for (int i = 0; i < row.Length; i++)
            {
                char c = row[i];
                if (i > 0 && char.IsSurrogatePair(row, i - 1)) extraUnits++;
                int column = i + 1 - extraUnits;
                char next = i + 1 < row.Length ? row[i + 1] : '\0';
                var top = Top;
                if (top.Quoted || top.Kind == Kind.Format)
                {
                    last = '"';
                    if (top.Quoted && c == top.Mark && QuoteWidth(row, i) >= top.Width)
                    {
                        stack.RemoveAt(stack.Count - 1);
                        i += top.Width - 1;
                    }
                    else if (c == '\\')
                    {
                        // Raw strings also use backslashes to protect quotes.
                        if (i + 1 == row.Length) continued = true;
                        else if (top.Kind == Kind.String || next is not ('{' or '}')) i++;
                    }
                    else if (top.Kind == Kind.Formatted && c is '{' or '}' && c == next) i++;
                    else if (top.Kind != Kind.String && c == '{') stack.Add(new(Kind.Field, c, line, column));
                    else if (top.Kind != Kind.String && c == '}') CloseBracket(c, line, column);
                    continue;
                }

                if (c == '#') break;
                if (char.IsWhiteSpace(c)) continue;
                last = c;
                if (c is '\'' or '"')
                {
                    int width = QuoteWidth(row, i);
                    var kind = IsFormatted(row, i) ? Kind.Formatted : Kind.String;
                    stack.Add(new(kind, c, line, column, width));
                    i += width - 1;
                }
                else if (c is '(' or '[' or '{') stack.Add(new(Kind.Bracket, c, line, column));
                else if (c is ')' or ']' or '}') i += CloseBracket(c, line, column, next);
                else if (c == ':' && top.Kind == Kind.Field) stack[^1] = top with { Kind = Kind.Format };
                else if (c == '\\' && i + 1 == row.Length) continued = true;
            }

            if (Top.Quoted && Top.Width == 1 && !continued) UnclosedString();
            return new(continuation, last != '\0', last == ':' && stack.Count == 0, inString);
        }

        private static int QuoteWidth(string row, int i) =>
            i + 2 < row.Length && row[i + 1] == row[i] && row[i + 2] == row[i] ? 3 : 1;

        private static bool IsFormatted(string row, int quote)
        {
            int start = quote;
            while (start > 0 && (char.IsLetterOrDigit(row[start - 1]) || row[start - 1] == '_')) start--;
            return row[start..quote].ToLowerInvariant() is "f" or "fr" or "rf";
        }

        private int CloseBracket(char c, int line, int column, char next = '\0')
        {
            if (stack.Count == 0 || Top.Quoted)
            {
                Report(line, column, 1, $"Лишняя закрывающая скобка «{c}».");
                return 0;
            }

            var open = Top;
            if (open.Close != c)
            {
                Report(line, column, 1, $"Для «{open.Mark}» нужна «{open.Close}» вместо «{c}».");
                // In print([1, 2) the ')' still closes the outer call.
                if (stack.Count >= 2 && stack[^2].Close == c)
                {
                    stack.RemoveRange(stack.Count - 2, 2);
                    return next == open.Close ? 1 : 0; // Transposed pair, as in ([)].
                }
                if (next == open.Close) return 0;
            }
            stack.RemoveAt(stack.Count - 1);
            return 0;
        }

        private void UnclosedString()
        {
            var quote = Top;
            stack.RemoveAt(stack.Count - 1);
            // A missing quote may have hidden closing brackets, e.g. print("abc).
            unclosedStringLine = quote.Line;
            // In f"{name" the last quote belongs to the outer string.
            if (Top.Kind == Kind.Field && stack.Count >= 2 && stack[^2].Kind == Kind.Formatted &&
                stack[^2].Mark == quote.Mark && stack[^2].Width == quote.Width)
            {
                UnclosedBracket(Top);
                stack.RemoveRange(stack.Count - 2, 2);
                return;
            }
            Report(quote.Line, quote.Column, quote.Width,
                $"Строка не закрыта. Нужны кавычки «{new string(quote.Mark, quote.Width)}».");
        }

        private void UnclosedBracket(Open open) =>
            Report(open.Line, open.Column, 1, $"Скобка «{open.Mark}» не закрыта. Нужна «{open.Close}».");

        private void Report(int line, int column, int width, string message)
        {
            if (issues.Count < MaxIssues) issues.Add(new(line, column, width, message));
        }

        internal PythonSnippetIssue[] Finish()
        {
            if (Top.Quoted) UnclosedString();
            for (int i = stack.Count - 1; i >= 0 && issues.Count < MaxIssues; i--)
            {
                if (stack[i].Quoted || stack[i].Line <= unclosedStringLine) break;
                UnclosedBracket(stack[i]);
            }
            issues.Sort((a, b) => a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Column.CompareTo(b.Column));
            return [.. issues];
        }
    }
}
