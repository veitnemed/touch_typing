using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

// A compact summary, rather than a log of every keystroke. The interval is the
// time from the previous accepted key; pauses, corrections and the first key
// have no meaningful interval and are deliberately excluded.
internal sealed record TypingLatencyObservation(string Kind, string Value, string Layout,
    int MedianMs, int Samples, int Errors);

internal sealed class TypingLatency
{
    private const int MinimumIntervalMs = 25;
    private const int MaximumIntervalMs = 4000;
    private const int Window = 32;
    private readonly Dictionary<(string Kind, string Value, string Layout), Series> series = [];
    private TypingLatencyObservation[] keys;
    private object[] keyTimings, slowKeys, slowPairs;

    private sealed class Series
    {
        internal readonly Queue<int> Recent = new();
        internal int Samples;
        internal int Errors;
        private int? median;

        internal void Add(int milliseconds)
        {
            if (Recent.Count == Window) Recent.Dequeue();
            Recent.Enqueue(milliseconds);
            median = null;
            Samples++;
        }

        internal int Median()
        {
            if (Recent.Count == 0) return 0;
            if (median.HasValue) return median.Value;
            int[] sorted = Recent.ToArray();
            Array.Sort(sorted);
            int middle = sorted.Length / 2;
            median = sorted.Length % 2 == 0 ? (sorted[middle - 1] + sorted[middle]) / 2 : sorted[middle];
            return median.Value;
        }
    }

    private static string NormalizeLayout(string layout) => layout == "RU" ? "RU" : "EN";

    private Series ForUpdate(string kind, string value, string layout)
    {
        // A poll or a key-up doesn't change the observations. Keep the immutable
        // presentation until a sample, error, restore or eviction can change it.
        keys = null;
        keyTimings = slowKeys = slowPairs = null;
        var id = (kind, value, NormalizeLayout(layout));
        if (!series.TryGetValue(id, out var item))
        {
            // Endless practice may encounter many distinct links; retain the
            // frequently practised ones instead of growing with every novel pair.
            if (series.Count >= 512)
            {
                var coldest = series.MinBy(entry => entry.Value.Samples + entry.Value.Errors * 2);
                series.Remove(coldest.Key);
            }
            series[id] = item = new Series();
        }
        return item;
    }

    private static bool PairCharacter(char c) => !char.IsWhiteSpace(c) && !char.IsControl(c);

    internal static bool ValidPair(char left, char right) =>
        (PairCharacter(left) && PairCharacter(right)) ||
        (left == ' ' && char.IsLetter(right)) || (right == ' ' && char.IsLetter(left));

    private static bool IsPair(string previous, string current) =>
        previous?.Length == 1 && current?.Length == 1 &&
        ValidPair(previous[0], current[0]);

    internal void ObserveKey(string key, string layout, int intervalMs, string previousKey = null)
    {
        if (string.IsNullOrEmpty(key) || key.Length > 40 ||
            intervalMs is < MinimumIntervalMs or > MaximumIntervalMs) return;
        ForUpdate("key", key, layout).Add(intervalMs);
        if (IsPair(previousKey, key)) ForUpdate("pair", previousKey + key, layout).Add(intervalMs);
    }

    internal void MissKey(string key, string layout, string previousKey = null)
    {
        if (string.IsNullOrEmpty(key) || key.Length > 40) return;
        ForUpdate("key", key, layout).Errors++;
        if (IsPair(previousKey, key)) ForUpdate("pair", previousKey + key, layout).Errors++;
    }

    // A neutral Space in custom text may be stored as EN even between two
    // Russian words. Never count indentation or a layout switch as a word link.
    private static string TransitionFrom(string text, int at, string priorLayout, ref string layout)
    {
        if (at == 0) return null;
        int space = text[at] == ' ' ? at : text[at - 1] == ' ' ? at - 1 : -1;
        if (space < 0) return priorLayout == layout ? text[at - 1].ToString() : null;
        if (space == 0 || space + 1 >= text.Length ||
            !char.IsLetter(text[space - 1]) || !char.IsLetter(text[space + 1])) return null;
        var language = CodeText.Language(text[space - 1]);
        if (language == Layout.Neutral || language != CodeText.Language(text[space + 1])) return null;
        layout = TrainingProgress.Locale(language);
        return text[at - 1].ToString();
    }

    internal void RecordAccepted(TypingAttempt attempt, int position, int advance, char input = '\0')
    {
        if (attempt == null || position < 0 || position >= attempt.Target.Length ||
            attempt.ErrorsAt(position) != 0) return;
        var stroke = attempt.StrokeAt(position);
        if (stroke == null || stroke.Automatic || stroke.IntervalMs == 0) return;
        string layout = stroke.Locale ?? TrainingProgress.Locale(CodeText.Language(attempt.Target[position]));
        // A physical Tab can advance across four indentation spaces. It is one
        // measured key, not four fast spaces and not an invisible omission.
        if (advance == 4 && input == '\t')
        {
            ObserveKey("Tab", layout, stroke.IntervalMs);
            return;
        }
        if (advance != 1) return;
        string previous = null;
        if (position > 0 && attempt.ErrorsAt(position - 1) == 0 &&
            attempt.StrokeAt(position - 1) is { Automatic: false } prior)
            previous = TransitionFrom(attempt.Target, position, prior.Locale, ref layout);
        ObserveKey(attempt.Target[position].ToString(), layout, stroke.IntervalMs, previous);
    }

    internal void RecordError(TypingAttempt attempt, int position)
    {
        if (attempt == null || position < 0 || position >= attempt.Target.Length) return;
        string layout = attempt.StrokeAt(position)?.Locale ??
            TrainingProgress.Locale(CodeText.Language(attempt.Target[position]));
        string previous = TransitionFrom(attempt.Target, position, layout, ref layout);
        MissKey(attempt.Target[position].ToString(), layout, previous);
    }

    internal void SeedFrom(TypingAttempt attempt)
    {
        if (attempt == null) return;
        int length = Math.Min(attempt.MeasuredLength, attempt.Target.Length);
        for (int position = 0; position < length; position++)
        {
            int errors = attempt.ErrorsAt(position);
            for (int i = 0; i < Math.Min(errors, 100); i++) RecordError(attempt, position);
            if (position >= attempt.Position) continue;
            var stroke = attempt.StrokeAt(position);
            bool tab = position + 4 <= attempt.Position && position + 4 <= attempt.Target.Length &&
                attempt.Target.AsSpan(position, 4).SequenceEqual("    ") && stroke != null &&
                Enumerable.Range(position + 1, 3).All(i => attempt.StrokeAt(i) is { } next &&
                    next.ElapsedMs == stroke.ElapsedMs && next.IntervalMs == 0);
            RecordAccepted(attempt, position, tab ? 4 : 1, tab ? '\t' : '\0');
            if (tab) position += 3;
        }
    }

    private TypingLatencyObservation[] Snapshot(string kind = null) => series
        .Where(item => kind == null || item.Key.Kind == kind)
        .Select(item => new TypingLatencyObservation(item.Key.Kind, item.Key.Value, item.Key.Layout,
            item.Value.Median(), item.Value.Samples, item.Value.Errors))
        .OrderBy(item => item.Layout).ThenBy(item => item.Kind).ThenBy(item => item.Value, StringComparer.Ordinal)
        .ToArray();

    private TypingLatencyObservation[] Keys => keys ??= Snapshot("key");

    private TypingLatencyObservation[] Slow(string kind)
    {
        var observations = kind == "key" ? Keys : Snapshot(kind);
        var candidates = new List<TypingLatencyObservation>();
        foreach (var layout in observations.GroupBy(item => item.Layout))
        {
            int[] measured = layout.Where(item => item.Samples >= 3).Select(item => item.MedianMs)
                .Order().ToArray();
            if (measured.Length == 0) continue;
            int baseline = measured[measured.Length / 2];
            int floor = kind == "pair" ? 550 : 450;
            int absolute = kind == "pair" ? 1100 : 900;
            int threshold = Math.Max(floor, (int)Math.Ceiling(baseline * 1.35));
            candidates.AddRange(layout.Where(item => item.Samples >= 3 &&
                (item.MedianMs >= threshold || item.MedianMs >= absolute)));
        }
        return candidates
            .OrderByDescending(item => item.MedianMs).ThenByDescending(item => item.Errors)
            .Take(kind == "pair" ? 6 : 8).ToArray();
    }

    internal TypingLatencyObservation[] ReviewEvidence() =>
        Slow("key").Concat(Slow("pair")).ToArray();

    private static object KeyRow(TypingLatencyObservation item) => new
    {
        key = item.Value.Length == 1 ? CodeText.Display(item.Value[0]) : item.Value,
        layout = item.Layout, medianMs = item.MedianMs, count = item.Samples, errors = item.Errors
    };

    // The live hint uses only the first matching row in KeyTimings. Preserve
    // its ranking (including EN before RU on a tie) without sorting all pairs.
    internal object[] CurrentKey(string value)
    {
        if (string.IsNullOrEmpty(value)) return [];
        series.TryGetValue(("key", value, "EN"), out var en);
        series.TryGetValue(("key", value, "RU"), out var ru);
        if (en == null && ru == null) return [];
        bool english = ru == null || en != null && (en.Errors > ru.Errors ||
            en.Errors == ru.Errors && en.Median() >= ru.Median());
        var row = english ? en : ru;
        return [KeyRow(new("key", value, english ? "EN" : "RU", row.Median(), row.Samples, row.Errors))];
    }

    internal object[] KeyTimings => keyTimings ??= Keys.OrderByDescending(item => item.Errors)
        .ThenByDescending(item => item.MedianMs).Select(KeyRow).ToArray();

    internal object[] SlowKeys => slowKeys ??= Slow("key").Select(KeyRow).ToArray();

    internal object[] SlowPairs => slowPairs ??= Slow("pair").Select(item => (object)new
    {
        pair = item.Value, layout = item.Layout, medianMs = item.MedianMs,
        count = item.Samples, errors = item.Errors
    }).ToArray();

    internal string SaveEvidence()
    {
        var weak = ReviewEvidence().ToHashSet();
        return JsonSerializer.Serialize(Snapshot()
            .OrderByDescending(item => weak.Contains(item))
            .ThenByDescending(item => item.Samples + item.Errors * 2)
            .Take(160).ToArray());
    }

    internal void RestoreEvidence(string json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 32768) return;
        TypingLatencyObservation[] observations;
        try { observations = JsonSerializer.Deserialize<TypingLatencyObservation[]>(json); }
        catch (JsonException) { return; }
        if (observations == null || observations.Length > 200) return;
        foreach (var item in observations)
        {
            if (item == null || item.Kind is not ("key" or "pair") ||
                string.IsNullOrEmpty(item.Value) || item.Value.Length > 40 ||
                item.Samples is < 0 or > 100000 || item.Errors is < 0 or > 100000 ||
                item.MedianMs is < 0 or > MaximumIntervalMs) continue;
            var value = ForUpdate(item.Kind, item.Value, item.Layout);
            value.Errors += item.Errors;
            int retained = item.MedianMs >= MinimumIntervalMs ? Math.Min(Window, item.Samples) : 0;
            value.Samples += item.Samples - retained;
            for (int i = 0; i < retained; i++) value.Add(item.MedianMs);
        }
    }
}
