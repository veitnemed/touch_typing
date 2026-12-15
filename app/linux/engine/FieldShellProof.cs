using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class VirtualTerminal
{
    private FieldReadProof fieldReadProof;

    private sealed record FieldSourceVersion(string Path, string Body);
    [Flags]
    private enum RowOperation { None = 0, Sort = 1, Deduplicate = 2, Search = 4 }
    private sealed record FieldSourceLine(FieldSourceVersion File, int Index, RowOperation Operations = RowOperation.None);
    private sealed record FieldRowProof(FieldSourceLine[] Lines, FieldSourceVersion[] Counts = null);

    internal void TrackFieldSources(params string[] sources)
    {
        fieldReadProof ??= new(IsPowerShell);
        foreach (string source in sources) fieldReadProof.Track(FieldWorkspacePath(source));
    }

    internal bool FieldWroteFrom(string destination, (string Source, int Rows)[] sections, bool uniqueSort = false)
    {
        string path = FieldWorkspacePath(destination);
        if (!files.TryGetValue(path, out string body) || fieldReadProof?.Saved(path, body) is not { } rows)
            return false;
        var required = uniqueSort ? RowOperation.Sort | RowOperation.Deduplicate : RowOperation.None;
        int offset = 0;
        foreach (var (source, size) in sections)
        {
            string filename = FieldWorkspacePath(source);
            int length = size < 0 ? rows.Length : size;
            if (length == 0 || offset + length > rows.Length || !files.TryGetValue(filename, out string current))
                return false;
            for (int i = offset; i < offset + length; i++)
                if (rows[i]?.Lines.Any(line => (line.Operations & required) == required &&
                    fieldReadProof.Matches(line.File, filename, current, allowAppend: !uniqueSort)) != true)
                    return false;
            offset += length;
        }
        return offset == rows.Length;
    }

    internal bool FieldWroteLineCount(string destination, string source)
    {
        string path = FieldWorkspacePath(destination);
        string filename = FieldWorkspacePath(source);
        return files.TryGetValue(path, out string body) && files.TryGetValue(filename, out string current) &&
            fieldReadProof?.Saved(path, body) is [var row] &&
            row?.Counts?.Any(count => fieldReadProof.Matches(count, filename, current, allowAppend: false)) == true;
    }

    // One entry for each actual line, including empty lines. Like the shell's
    // file contents, a final newline terminates the row rather than adding one.
    private static string[] ProofLines(string text) => text.Length == 0 ? [] :
        (text.EndsWith('\n') ? text[..^1] : text).Split('\n');

    private sealed class FieldReadProof
    {
        private const int MaxEvidenceCharacters = 262144;
        private const int MaxEvidenceRows = 4096;
        private readonly StringComparer paths;
        private readonly HashSet<string> sources;
        private readonly Dictionary<string, SavedRows> saved;
        private sealed record SavedRows(string Body, FieldRowProof[] Rows);

        internal FieldReadProof(bool windows) : this(windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal) {}
        private FieldReadProof(StringComparer paths)
        {
            this.paths = paths;
            sources = new(paths);
            saved = new(paths);
        }

        internal FieldReadProof Fork()
        {
            var copy = new FieldReadProof(paths);
            copy.sources.UnionWith(sources);
            foreach (var file in saved) copy.saved.Add(file.Key, file.Value);
            return copy;
        }

        internal void Track(string path) => sources.Add(path);

        internal bool Matches(FieldSourceVersion source, string path, string body, bool allowAppend) =>
            paths.Equals(source.Path, path) && (source.Body == body ||
                allowAppend && source.Body.EndsWith('\n') && body.StartsWith(source.Body, StringComparison.Ordinal));

        internal FieldRowProof[] Saved(string path, string body) =>
            saved.TryGetValue(path, out var item) && item.Body == body ? item.Rows : null;

        internal FieldRowProof[] Read(string path, string body)
        {
            var prior = Saved(path, body);
            if (!sources.Contains(path)) return prior;
            if (body.Length > MaxEvidenceCharacters) return null;
            int count = ProofLines(body).Length;
            if (count > MaxEvidenceRows) return null;
            var version = new FieldSourceVersion(path, body);
            var result = new FieldRowProof[count];
            for (int i = 0; i < count; i++)
            {
                var old = prior?[i];
                var direct = new FieldSourceLine(version, i);
                result[i] = old?.Lines.Any(line => line.File == version && line.Index == i) == true ? old :
                    new([direct, .. (old?.Lines.Where(line => !paths.Equals(line.File.Path, path)) ?? [])], old?.Counts);
            }
            return result;
        }

        internal void Forget(string path) => saved.Remove(path);

        internal void ForgetTree(string path)
        {
            foreach (string key in saved.Keys.Where(key => Within(key, path)).ToArray()) saved.Remove(key);
        }

        internal void Transfer(string source, string destination, string body) =>
            Save(destination, body, "", null, body, Read(source, body));

        internal void Save(string path, string body, string prefix, FieldRowProof[] before,
            string written, FieldRowProof[] after)
        {
            Forget(path);
            if (before == null && after == null || body.Length > MaxEvidenceCharacters ||
                prefix.Length > 0 && !prefix.EndsWith('\n') && written.Length > 0)
                return;
            int count = ProofLines(body).Length;
            if (count > MaxEvidenceRows) return;
            var rows = new FieldRowProof[count];
            int prefixRows = ProofLines(prefix).Length;
            if (before != null && before.Length == prefixRows) before.CopyTo(rows, 0);
            if (after != null && after.Length == count - prefixRows) after.CopyTo(rows, prefixRows);
            if (rows.Any(row => row != null)) saved[path] = new(body, rows);
        }

        internal static FieldRowProof At(FieldRowProof[] rows, int index) =>
            rows != null && (uint)index < (uint)rows.Length ? rows[index] : null;

        internal static FieldRowProof Mark(FieldRowProof row, RowOperation operation) =>
            row == null ? null : row with
            {
                Lines = row.Lines.Select(line => line with { Operations = line.Operations | operation }).ToArray()
            };

        internal static FieldSourceVersion[] Measured(FieldRowProof[] input)
        {
            if (input is not { Length: > 0 } || input[0] == null) return [];
            var result = new List<FieldSourceVersion>();
            foreach (var source in input[0].Lines.Select(line => line.File).Distinct())
            {
                if (ProofLines(source.Body).Length != input.Length) continue;
                var seen = new HashSet<int>();
                foreach (var row in input)
                    if (row != null)
                        foreach (var line in row.Lines)
                            if (line.File == source) seen.Add(line.Index);
                if (seen.Count == input.Length) result.Add(source);
            }
            return result.ToArray();
        }

        internal static FieldRowProof[] Counted(FieldSourceVersion[] sources) =>
            sources.Length > 0 ? [new([], sources)] : null;

        internal FieldRowProof[] BashInput { get; set; }
        internal FieldRowProof[] BashOutput { get; set; }

        internal void BeginBashStage(string inputPath, string input)
        {
            BashInput = inputPath == null ? BashOutput : Read(inputPath, input);
            BashOutput = null;
        }

        internal void JoinBashFiles((string Path, string Body)[] parts, string output)
        {
            if (output.Length > MaxEvidenceCharacters || parts.SkipLast(1).Any(part =>
                part.Body.Length > 0 && !part.Body.EndsWith('\n'))) return;
            BashOutput = parts.SelectMany(part => Read(part.Path, part.Body) ??
                new FieldRowProof[ProofLines(part.Body).Length]).ToArray();
        }

        internal void SortBashRows(string source, string[] sorted)
        {
            if (BashOutput == null) return;
            var lines = ProofLines(source);
            var matches = lines.Select((line, i) => (line, i)).GroupBy(item => item.line)
                .ToDictionary(group => group.Key, group => new Queue<int>(group.Select(item => item.i)), StringComparer.Ordinal);
            var origin = BashOutput;
            BashOutput = sorted.Select(line => Mark(At(origin, matches[line].Dequeue()), RowOperation.Sort)).ToArray();
        }
    }
}
