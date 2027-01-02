using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private readonly TypingAccuracyBuffer typingAccuracy;
    internal string TypingAccuracyStorageError => typingAccuracy.Error;

    private TypingInputOutcome? RecordTypingInput(TypingInputOutcome? outcome)
    {
        if (outcome is { ScoreKey: { } key } result)
            typingAccuracy.Record(review?.Run.AttemptId ?? mixedTyping?.AttemptId ?? typing.AttemptId,
                TrainingProgress.Locale(key.Layout), key.PhysicalName,
                key.IsShifted ? "symbols" : "base", result.Kind != TypingInputKind.Miss);
        return outcome;
    }

    private void FlushTypingKeyAccuracyAtBoundary(string command)
    {
        // A new attempt can replace a short run before the timer fires, without
        // an explicit stop. Persist only new strokes, never a draft's totals.
        if (command is "typing-result" or "typing-stop" or "typing-pause" or "typing-suspend" or "typing-discard"
            or "typing-start" or "typing-continue" or "typing-review-start" or "typing-key-review-start")
            typingAccuracy.Flush();
    }

    internal void CloseTypingKeyAccuracy()
    {
        typingAccuracy.Dispose();
        if (typingAccuracy.Error is { } error) Console.Error.WriteLine(error);
    }

    private object ReadTypingKeyAccuracy(string language, string layer, bool includeHistory, bool byTarget, bool focus)
    {
        if (language is not ("RU" or "EN")) throw new ArgumentException("Выберите раскладку RU или EN.");
        if (layer is not ("" or "base" or "symbols")) throw new ArgumentException("Выберите слой «Основа» или «Символы».");
        var measured = typingAccuracy.Read(language, layer, byTarget, focus);
        if (!includeHistory || layer.Length == 0 || measured.Count != 0) return measured;

        // Older profiles recorded the expected symbol on mistakes but not how
        // often each key was attempted. Never invent a denominator or persist
        // these suggestions as measurements. A populated map always wins.
        var misses = new Dictionary<string, long>(StringComparer.Ordinal);
        var layout = language == "RU" ? Layout.Russian : Layout.English;
        foreach (var row in profile.Results.Where(item => item.Activity is "LinuxTyping" or "TypingPractice").TakeLast(60))
        {
            if (row.Errors <= 0 || row.ErrorEvidence is not { Length: > 0 and <= 32768 } raw) continue;
            ReviewMiss[] evidence;
            try { evidence = TypingReviewPlan.Load<ReviewMiss[]>(raw); }
            catch (Exception e) when (e is JsonException or ArgumentException) { continue; }
            if (evidence.Any(m => m == null || m.Count <= 0) || evidence.Sum(m => (decimal)m.Count) > row.Errors)
                continue;
            foreach (var m in evidence)
            {
                if (m.Layout != language || m.Kind != "text" || m.Value?.Length != 1 || char.IsControl(m.Value[0]))
                    continue;
                var key = TypingKeyboard.Hint(m.Value[0], layout);
                if (key == null || key.Layout != layout || key.IsShifted != (layer == "symbols")) continue;
                misses[key.PhysicalName] = misses.GetValueOrDefault(key.PhysicalName) + m.Count;
            }
        }
        return misses.ToDictionary(pair => pair.Key, pair => new { HistoryMisses = pair.Value }, StringComparer.Ordinal);
    }
}
