using System;
using System.Linq;

namespace TouchTypingStudio;

internal enum LessonSearchSyntax { Word, IgnoreCase, Literal }

internal sealed record LessonSearch(string Source, string Term, LessonSearchSyntax Syntax = LessonSearchSyntax.Word);

internal sealed partial class VirtualTerminal
{
    private string lessonSearchTerm;
    private bool lessonSearchInvoked;
    private FieldRowProof[] lessonSearchScreen;

    private string LessonSource(string path) => IsPowerShell ? FieldPath("~/" + path) : Resolve("~/" + path);

    internal string LessonSearchPath(LessonSearch goal)
    {
        string source = LessonSource(goal.Source);
        string path = Within(Cwd, Home) ? RelativeLessonPath(source) : source;
        if (IsPowerShell) path = path == source ? FieldWindowsPath(source) : path.Replace('/', '\\');
        return path;
    }

    internal string LessonSearchExample(LessonSearch goal)
    {
        string file = Quote(LessonSearchPath(goal)), term = Quote(goal.Term);
        if (IsPowerShell)
        {
            string literal = goal.Syntax == LessonSearchSyntax.Literal ? " -SimpleMatch" : "";
            return $"Select-String -Path {file} -Pattern {term}{literal}";
        }
        string option = goal.Syntax switch { LessonSearchSyntax.IgnoreCase => " -i", LessonSearchSyntax.Literal => " -F", _ => "" };
        return $"grep{option} {term} {file}";

        string Quote(string value)
        {
            if (value.All(ch => char.IsAsciiLetterOrDigit(ch) || "-_/.:\\".Contains(ch))) return value;
            string apostrophe = IsPowerShell ? "''" : "'\\''";
            return "'" + value.Replace("'", apostrophe, StringComparison.Ordinal) + "'";
        }
    }

    private string RelativeLessonPath(string source)
    {
        var comparison = IsPowerShell ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string[] from = Cwd[Home.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
        string[] to = source[Home.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
        int common = 0;
        while (common < Math.Min(from.Length, to.Length) && string.Equals(from[common], to[common], comparison))
            common++;
        return string.Join('/', Enumerable.Repeat("..", from.Length - common).Concat(to.Skip(common)));
    }

    private void TrackLessonSearch(LessonSearch goal)
    {
        lessonSearchTerm = goal.Term;
        fieldReadProof = new(IsPowerShell);
        fieldReadProof.Track(LessonSource(goal.Source));
    }

    private FieldRowProof LessonMatchedRow(FieldRowProof row, string text, Func<string, bool> matches, bool inverted)
    {
        if (lessonSearchTerm == null || row == null || inverted ||
            !text.Contains(lessonSearchTerm, StringComparison.OrdinalIgnoreCase)) return row;
        // A hit on a timestamp or ticket can have the same visible output.
        // Change just the requested field and check whether it caused the hit.
        string changed = text.Replace(lessonSearchTerm, "§", StringComparison.OrdinalIgnoreCase);
        return matches(changed) ? row : FieldReadProof.Mark(row, RowOperation.Search);
    }

    private int[] LessonSearchRows(LessonSearch goal, int displayed)
    {
        var rows = lessonSearchScreen ?? (IsPowerShell ? null : fieldReadProof?.BashOutput);
        if (rows == null || rows.Length == 0 || rows.Length != displayed) return [];
        string source = LessonSource(goal.Source);
        if (!files.TryGetValue(source, out string current)) return [];

        var result = new int[rows.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            var match = Array.Find(rows[i]?.Lines ?? [], origin => origin.Operations.HasFlag(RowOperation.Search) &&
                fieldReadProof.Matches(origin.File, source, current, allowAppend: false));
            if (match == null) return [];
            result[i] = match.Index;
        }
        return result;
    }
}
