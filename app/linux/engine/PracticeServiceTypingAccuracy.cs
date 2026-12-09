using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private const int AccuracyBatchSize = 32;
    private const int AccuracyFlushIntervalMs = 2000;
    private readonly Dictionary<(string Layout, string Key), TypingKeyAccuracy> pendingAccuracy = [];
    private long nextAccuracyFlush;
    private int accuracyBatchAttempts;

    private void ObserveTypingKey(KeyHint hint, bool correct)
    {
        if (hint == null) return;
        if (pendingAccuracy.Count == 0) nextAccuracyFlush = Environment.TickCount64 + AccuracyFlushIntervalMs;
        var id = (Layout: TrainingProgress.Locale(hint.Layout), Key: hint.Cap.PhysicalName);
        if (!pendingAccuracy.TryGetValue(id, out var item))
            pendingAccuracy[id] = item = new TypingKeyAccuracy { Layout = id.Layout, Key = id.Key };
        item.Attempts++;
        if (correct) item.Correct++;
        accuracyBatchAttempts++;
    }

    private void FlushTypingKeyAccuracyIfDue(string command)
    {
        if (pendingAccuracy.Count > 0 &&
            (Environment.TickCount64 >= nextAccuracyFlush || command is "typing-start" or "typing-continue"
                or "typing-review-start" or "typing-result" or "typing-stop" or "typing-pause" or "typing-suspend"))
            FlushTypingKeyAccuracy();
    }

    internal void FlushTypingKeyAccuracy()
    {
        if (pendingAccuracy.Count == 0) return;
        // Save only the new strokes. Another engine may have updated the same
        // keys since this window began typing.
        store.Update(current =>
        {
            foreach (var item in pendingAccuracy.Values)
            {
                var existing = current.TypingKeyAccuracies.Find(key => key.Layout == item.Layout && key.Key == item.Key);
                if (existing == null)
                    current.TypingKeyAccuracies.Add(new TypingKeyAccuracy { Layout = item.Layout, Key = item.Key,
                        Attempts = item.Attempts, Correct = item.Correct });
                else
                {
                    existing.Attempts += item.Attempts;
                    existing.Correct += item.Correct;
                }
            }
        });
        accuracyBatchAttempts = 0;
        if (store.Error == null) pendingAccuracy.Clear();
        else nextAccuracyFlush = Environment.TickCount64 + AccuracyFlushIntervalMs;
    }

    private void FlushFullTypingAccuracyBatch()
    {
        if (accuracyBatchAttempts >= AccuracyBatchSize)
            FlushTypingKeyAccuracy();
    }

    private object ReadTypingKeyAccuracy(string language)
    {
        if (language is not ("RU" or "EN")) throw new ArgumentException("Выберите раскладку RU или EN.");
        FlushTypingKeyAccuracy();
        if (store.Error != null && pendingAccuracy.Count > 0) throw new InvalidOperationException(store.Error);
        var current = store.Read();
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        return current.TypingKeyAccuracies
            .Where(item => item.Layout == language && item.Attempts > 0)
            .ToDictionary(item => item.Key, item => new { item.Correct, item.Attempts }, StringComparer.Ordinal);
    }
}
