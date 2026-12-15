using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class VirtualTerminal
{
    internal bool FieldTransferred(string source, string destination, bool move) =>
        fieldTransfers?.TryGetValue(FieldWorkspacePath(destination), out var receipt) == true &&
        receipt == (FieldWorkspacePath(source), move);

    internal sealed record FieldTree(IReadOnlySet<string> Directories, IReadOnlyDictionary<string, string> Files);

    internal FieldTree CaptureFieldTree(string source)
    {
        string root = FieldWorkspacePath(source);
        return new(directories.Where(path => Within(path, root)).Select(path => path[root.Length..]).ToHashSet(StringComparer.Ordinal),
            files.Where(file => Within(file.Key, root)).ToDictionary(file => file.Key[root.Length..], file => file.Value, StringComparer.Ordinal));
    }

    internal bool ExtraFieldEntries(FieldTree source, string destination)
    {
        string root = FieldWorkspacePath(destination);
        return files.Keys.Any(path => Within(path, root) && !source.Files.ContainsKey(path[root.Length..])) ||
            directories.Any(path => Within(path, root) && !source.Directories.Contains(path[root.Length..]));
    }

    internal bool SameFieldTree(FieldTree source, string destination)
    {
        string root = FieldWorkspacePath(destination);
        return directories.Contains(root) && !ExtraFieldEntries(source, destination) &&
            source.Files.All(file => files.GetValueOrDefault(root + file.Key) == file.Value) &&
            source.Directories.All(path => directories.Contains(root + path));
    }
}
