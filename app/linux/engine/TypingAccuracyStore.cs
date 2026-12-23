using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace TouchTypingStudio;

internal sealed record TypingAccuracyEntry(string Layout, string Key, long Attempts, long Correct, string Layer = null);

internal sealed class TypingAccuracyStore : IDisposable
{
    internal const string FileName = "typing-key-accuracy.v1.json";
    private const int Version = 1;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false
    };
    private sealed record Payload(int Version, TypingAccuracyEntry[] Keys);

    private readonly string path;
    private readonly Mutex gate;
    private readonly TypingAccuracyEntry[] legacy;
    private readonly string legacyError;

    internal TypingAccuracyStore(string root, List<TypingKeyAccuracy> legacy, string legacyError)
    {
        path = Path.Combine(root, FileName);
        string identity = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows()) identity = identity.ToUpperInvariant();
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        gate = new Mutex(false, @"Local\TouchTypingStudio.TypingAccuracy." + digest);
        // Keep this startup snapshot until the separate file has been committed.
        // Another process may still serialize the rest of the profile in the meantime.
        this.legacy = legacy?.Select(row => new TypingAccuracyEntry(row.Layout, row.Key, row.Attempts, row.Correct)).ToArray() ?? [];
        this.legacyError = legacyError;
    }

    internal void MigrateLegacy()
    {
        // With no legacy data, the first actual batch creates the file.
        if (legacy.Length != 0) Access([]);
    }

    internal void Add(IEnumerable<TypingAccuracyEntry> batch) => Access(batch);

    internal Dictionary<string, object> Read(string layout, string layer, bool byTarget = false) => Access([])
        .Where(row => row.Layout == layout && (layer.Length == 0 || row.Layer == layer || layer == "base" && row.Layer == null))
        // Misses already use the target digit. Merge successful keypad strikes
        // only for the target view, keeping raw physical records intact.
        .GroupBy(row => byTarget && row.Key.Length == 7 && row.Key.StartsWith("NumPad", StringComparison.Ordinal)
            && char.IsAsciiDigit(row.Key[6]) ? row.Key[6..] : row.Key, StringComparer.Ordinal)
        .ToDictionary(group => group.Key, group => Sample(group, layer), StringComparer.Ordinal);

    private static object Sample(IEnumerable<TypingAccuracyEntry> rows, string layer)
    {
        if (layer.Length == 0) return new { Correct = rows.Sum(row => row.Correct), Attempts = rows.Sum(row => row.Attempts) };
        var known = rows.Where(row => row.Layer == layer);
        var legacy = rows.Where(row => row.Layer == null);
        return new { Correct = known.Sum(row => row.Correct), Attempts = known.Sum(row => row.Attempts),
            LegacyCorrect = legacy.Sum(row => row.Correct), LegacyAttempts = legacy.Sum(row => row.Attempts) };
    }

    private TypingAccuracyEntry[] Access(IEnumerable<TypingAccuracyEntry> batch)
    {
        bool acquired = false;
        try
        {
            try { acquired = gate.WaitOne(350); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new IOException("Хранилище точности клавиш занято.");

            var totals = new Dictionary<(string Layout, string Key, string Layer), TypingAccuracyEntry>();
            bool exists = false;
            using (var stream = OpenExisting())
            {
                if (stream != null)
                {
                    exists = true;
                    var payload = JsonSerializer.Deserialize<Payload>(stream, Json);
                    if (payload?.Version != Version || payload.Keys is null)
                        throw new InvalidDataException("Версия файла точности клавиш не поддерживается.");
                    foreach (var row in payload.Keys) Merge(totals, row);
                }
            }

            if (!exists)
            {
                if (legacyError != null) throw new InvalidDataException(legacyError);
                foreach (var row in legacy) Merge(totals, row);
            }

            bool changed = !exists && totals.Count > 0;
            foreach (var row in batch)
            {
                Merge(totals, row);
                changed = true;
            }

            var rows = totals.Values.ToArray();
            if (changed) Save(rows);
            return rows;
        }
        finally
        {
            if (acquired) gate.ReleaseMutex();
        }
    }

    private FileStream OpenExisting()
    {
        // File.Exists returns false for permission errors, which must not turn a
        // failure to read existing counters into permission to overwrite them.
        try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static void Merge(Dictionary<(string Layout, string Key, string Layer), TypingAccuracyEntry> totals, TypingAccuracyEntry row)
    {
        if (row is null || row.Layout is not ("RU" or "EN") || string.IsNullOrEmpty(row.Key) || row.Key.Length > 64 ||
            row.Attempts <= 0 || row.Correct < 0 || row.Correct > row.Attempts || row.Layer is not (null or "base" or "symbols"))
            throw new InvalidDataException("Файл содержит некорректные счётчики клавиш.");
        var key = (row.Layout, row.Key, row.Layer);
        totals[key] = totals.TryGetValue(key, out var previous)
            ? row with { Attempts = checked(row.Attempts + previous.Attempts), Correct = checked(row.Correct + previous.Correct) }
            : row;
    }

    private void Save(TypingAccuracyEntry[] values)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".writing";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new Payload(Version, values), Json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public void Dispose() => gate.Dispose();
}
