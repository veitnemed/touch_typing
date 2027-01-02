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
    // Only counters per expected key, never the typed text or its order.
    private sealed record Counts(long Attempts, long Correct);
    private sealed record Session(string Id, string Layout, string Layer, Dictionary<string, Counts> Keys);
    private sealed record Payload(int Version, TypingAccuracyEntry[] Keys, Session[] Recent = null);
    private const int Window = 10;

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

    internal void Add(IEnumerable<(string Session, TypingAccuracyEntry Row)> batch) => Access(batch);

    private static string Target(string key) => key.Length == 7 && key.StartsWith("NumPad", StringComparison.Ordinal)
        && char.IsAsciiDigit(key[6]) ? key[6..] : key;

    internal Dictionary<string, object> Read(string layout, string layer, bool byTarget = false, bool focus = false)
    {
        var snapshot = Access([]);
        var sessions = focus && byTarget && layer.Length != 0
            ? snapshot.Recent.Where(r => r.Layout == layout && r.Layer == layer).ToArray() : null;
        return snapshot.Keys
            .Where(row => row.Layout == layout && (layer.Length == 0 || row.Layer == layer || layer == "base" && row.Layer == null))
            .GroupBy(row => byTarget ? Target(row.Key) : row.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => Sample(group, layer, sessions), StringComparer.Ordinal);
    }

    internal sealed record PracticeSample(long Correct, long Attempts, long LegacyCorrect, long LegacyAttempts,
        int RecentSessions, long RecentAttempts, long RecentMisses)
    {
        // Smooth small samples. A lone miss on a new key should not outweigh
        // several recurring misses, and common letters get no bonus for volume.
        internal decimal Priority(bool recent) => recent ? RecentMisses / (RecentAttempts + 40m)
            : (Attempts - Correct) / (Attempts + 40m);
        public decimal FocusScore => Priority(RecentMisses > 0);
    }

    private static object Sample(IGrouping<string, TypingAccuracyEntry> rows, string layer, Session[] sessions)
    {
        if (layer.Length == 0) return new { Correct = rows.Sum(row => row.Correct), Attempts = rows.Sum(row => row.Attempts) };
        var known = rows.Where(row => row.Layer == layer);
        var legacy = rows.Where(row => row.Layer == null);
        long correct = known.Sum(row => row.Correct), attempts = known.Sum(row => row.Attempts);
        long oldCorrect = legacy.Sum(row => row.Correct), oldAttempts = legacy.Sum(row => row.Attempts);
        if (sessions == null) return new { Correct = correct, Attempts = attempts, LegacyCorrect = oldCorrect, LegacyAttempts = oldAttempts };
        var recent = sessions.Where(s => s.Keys.ContainsKey(rows.Key)).Select(s => s.Keys[rows.Key]);
        return new PracticeSample(correct, attempts, oldCorrect, oldAttempts, sessions.Length,
            recent.Sum(r => r.Attempts), recent.Sum(r => r.Attempts - r.Correct));
    }

    private static void UpdateRecent(List<Session> recent, string id, TypingAccuracyEntry entry)
    {
        var session = recent.Find(s => s.Id == id && s.Layout == entry.Layout && s.Layer == entry.Layer);
        if (session != null) recent.Remove(session);
        else
        {
            session = new Session(id, entry.Layout, entry.Layer, new(StringComparer.Ordinal));
            var sameMap = recent.Where(s => s.Layout == entry.Layout && s.Layer == entry.Layer);
            if (sameMap.Count() >= Window) recent.Remove(sameMap.First());
        }
        recent.Add(session);
        string target = Target(entry.Key);
        var old = session.Keys.GetValueOrDefault(target);
        session.Keys[target] = new Counts(checked((old?.Attempts ?? 0) + entry.Attempts),
            checked((old?.Correct ?? 0) + entry.Correct));
    }

    private Payload Access(IEnumerable<(string Session, TypingAccuracyEntry Row)> batch)
    {
        bool acquired = false;
        try
        {
            try { acquired = gate.WaitOne(350); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new IOException("Хранилище точности клавиш занято.");

            var totals = new Dictionary<(string Layout, string Key, string Layer), TypingAccuracyEntry>();
            var recent = new List<Session>();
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
                    foreach (var item in payload.Recent ?? [])
                    {
                        if (item == null || !Guid.TryParseExact(item.Id, "N", out _) ||
                            item.Layer is not ("base" or "symbols") || item.Layout is not ("RU" or "EN") ||
                            item.Keys == null || item.Keys.Any(k => k.Key.Length is 0 or > 64 || k.Value == null ||
                                k.Value.Attempts < 1 || k.Value.Correct < 0 || k.Value.Correct > k.Value.Attempts) ||
                            recent.Any(s => s.Layout == item.Layout && s.Layer == item.Layer && s.Id == item.Id) ||
                            recent.Count(s => s.Layout == item.Layout && s.Layer == item.Layer) >= Window)
                            throw new InvalidDataException("Повреждена статистика недавних занятий.");
                        recent.Add(item);
                    }
                }
            }

            if (!exists)
            {
                if (legacyError != null) throw new InvalidDataException(legacyError);
                foreach (var row in legacy) Merge(totals, row);
            }

            bool changed = !exists && totals.Count > 0;
            foreach (var (id, row) in batch)
            {
                Merge(totals, row);
                UpdateRecent(recent, id, row);
                changed = true;
            }

            var rows = new Payload(Version, totals.Values.ToArray(), recent.ToArray());
            if (changed)
            {
                // Insertion order could disclose the first few letters of a short run.
                foreach (var session in recent)
                {
                    var ordered = session.Keys.OrderBy(k => k.Key, StringComparer.Ordinal).ToArray();
                    session.Keys.Clear();
                    foreach (var pair in ordered) session.Keys.Add(pair.Key, pair.Value);
                }
                Save(rows with { Keys = rows.Keys.OrderBy(r => r.Layout, StringComparer.Ordinal)
                    .ThenBy(r => r.Layer, StringComparer.Ordinal).ThenBy(r => r.Key, StringComparer.Ordinal).ToArray() });
            }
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

    private void Save(Payload values)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".writing";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, values, Json);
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
