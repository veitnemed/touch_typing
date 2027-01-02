using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace TouchTypingStudio;

internal sealed class TypingAccuracyBuffer : IDisposable
{
    private const int BatchSize = 32;
    private const long FlushIntervalMs = 2000;
    private readonly TypingAccuracyStore store;
    private readonly Timer timer;
    private readonly object sync = new();
    private Dictionary<(string Session, string Layout, string Key, string Layer), TypingAccuracyEntry> pending = [];
    private int events;
    private long due, retryAfter;
    private bool writing, disposed;
    private string error;

    internal TypingAccuracyBuffer(string root, List<TypingKeyAccuracy> legacy, string legacyError)
    {
        store = new TypingAccuracyStore(root, legacy, legacyError);
        timer = new Timer(OnTimer);
        try { store.MigrateLegacy(); }
        catch (Exception exception) when (IsStorageError(exception)) { SetError(exception); }
    }

    internal string Error => Volatile.Read(ref error);

    internal void Record(string session, string layout, string key, string layer, bool correct)
    {
        lock (sync)
        {
            if (events == 0) due = Environment.TickCount64 + FlushIntervalMs;
            var id = (session, layout, key, layer);
            pending.TryGetValue(id, out var previous);
            pending[id] = new TypingAccuracyEntry(layout, key,
                (previous?.Attempts ?? 0) + 1, (previous?.Correct ?? 0) + (correct ? 1 : 0), layer);
            // The interval is measured from the first stroke, not restarted
            // by later strokes. Only the batch limit can move that deadline.
            if (++events == BatchSize) due = Environment.TickCount64;
            if (events is 1 or BatchSize) ScheduleLocked();
        }
    }

    private void ScheduleLocked()
    {
        if (!disposed && !writing && events > 0)
            timer.Change(Math.Max(0, Math.Max(due, retryAfter) - Environment.TickCount64), Timeout.Infinite);
    }

    private void OnTimer(object _)
    {
        Dictionary<(string Session, string Layout, string Key, string Layer), TypingAccuracyEntry> batch;
        lock (sync)
        {
            if (disposed || writing || events == 0) return;
            if (Math.Max(due, retryAfter) > Environment.TickCount64)
            {
                ScheduleLocked();
                return;
            }
            batch = TakeLocked();
        }
        Write(batch);
    }

    internal void Flush()
    {
        Dictionary<(string Session, string Layout, string Key, string Layer), TypingAccuracyEntry> batch;
        lock (sync)
        {
            while (writing) Monitor.Wait(sync);
            if (events == 0) return;
            batch = TakeLocked();
        }
        Write(batch);
    }

    private Dictionary<(string Session, string Layout, string Key, string Layer), TypingAccuracyEntry> TakeLocked()
    {
        writing = true;
        events = 0;
        var batch = pending;
        pending = [];
        return batch;
    }

    private void Write(Dictionary<(string Session, string Layout, string Key, string Layer), TypingAccuracyEntry> batch)
    {
        bool saved = false;
        try
        {
            store.Add(batch.Select(pair => (pair.Key.Session, pair.Value)));
            saved = true;
            Volatile.Write(ref error, null);
        }
        catch (Exception exception) when (IsStorageError(exception)) { SetError(exception); }
        finally
        {
            lock (sync)
            {
                if (!saved)
                {
                    foreach (var entry in batch)
                    {
                        var row = entry.Value;
                        pending[entry.Key] = pending.TryGetValue(entry.Key, out var current)
                            ? row with { Attempts = row.Attempts + current.Attempts, Correct = row.Correct + current.Correct }
                            : row;
                    }
                    events = BatchSize;
                    due = retryAfter = Environment.TickCount64 + FlushIntervalMs;
                }
                else retryAfter = 0;
                writing = false;
                Monitor.PulseAll(sync);
                ScheduleLocked();
            }
        }
    }

    internal Dictionary<string, object> Read(string layout, string layer, bool byTarget = false, bool focus = false)
    {
        Flush();
        lock (sync)
        {
            if (events > 0 && Error is { } writeError) throw new InvalidOperationException(writeError);
        }
        try
        {
            var result = store.Read(layout, layer, byTarget, focus);
            Volatile.Write(ref error, null);
            return result;
        }
        catch (Exception exception) when (IsStorageError(exception))
        {
            SetError(exception);
            throw new InvalidOperationException(Error, exception);
        }
    }

    private void SetError(Exception exception) =>
        Volatile.Write(ref error, "Не удалось сохранить или прочитать точность клавиш. " + exception.Message);

    private static bool IsStorageError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or JsonException or OverflowException or InvalidDataException;

    public void Dispose()
    {
        lock (sync) disposed = true;
        timer.Dispose();
        Flush();
        store.Dispose();
    }
}
