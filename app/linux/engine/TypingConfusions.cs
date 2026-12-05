using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed record TypingConfusion(string Expected, string Typed, string Layout, long Count);

// Retain counts of substitutions inside a typing exercise, never an input trace.
internal sealed class TypingConfusions
{
    private const int MaxEvidence = 32;
    private const int MaxTracked = 256;
    private readonly Dictionary<(string Expected, string Typed, string Layout), long> counts = [];

    internal void Record(string expected, string typed, string layout)
    {
        var pair = new TypingConfusion(expected, typed, layout, 1);
        if (Valid(pair)) Add(pair);
    }

    private void Add(TypingConfusion pair)
    {
        var key = (pair.Expected, pair.Typed, pair.Layout);
        if (counts.Count < MaxTracked || counts.ContainsKey(key))
            counts[key] = Math.Min(1_000_000, counts.GetValueOrDefault(key) + pair.Count);
    }

    internal static bool Valid(TypingConfusion pair)
    {
        if (pair?.Expected?.Length != 1 || pair.Typed?.Length != 1 ||
            pair.Layout is not ("RU" or "EN") || pair.Count is < 1 or > 1_000_000)
            return false;
        char expected = pair.Expected[0], typed = pair.Typed[0];
        if (char.ToLowerInvariant(expected) == char.ToLowerInvariant(typed)) return false;
        var layout = pair.Layout == "RU" ? Layout.Russian : Layout.English;
        return InLayout(expected, layout) && InLayout(typed, layout);
    }

    private static bool InLayout(char value, Layout layout)
    {
        if (char.IsControl(value) || char.IsSurrogate(value) || char.IsWhiteSpace(value) && value != ' ')
            return false;
        var language = CodeText.Language(value);
        return (language == Layout.Neutral || language == layout) &&
            TypingKeyboard.Hint(value, layout)?.Layout == layout;
    }

    internal static TypingConfusion[] Rank(IEnumerable<TypingConfusion> pairs) => (pairs ?? [])
        .Where(Valid)
        .GroupBy(pair => (pair.Expected, pair.Typed, pair.Layout))
        .Select(group => new TypingConfusion(group.Key.Expected, group.Key.Typed, group.Key.Layout,
            Math.Min(1_000_000, group.Sum(pair => pair.Count))))
        .OrderByDescending(pair => pair.Count)
        .ThenBy(pair => pair.Layout, StringComparer.Ordinal)
        .ThenBy(pair => pair.Expected, StringComparer.Ordinal)
        .ThenBy(pair => pair.Typed, StringComparer.Ordinal)
        .Take(MaxEvidence).ToArray();

    internal TypingConfusion[] Evidence() => Rank(counts.Select(pair =>
        new TypingConfusion(pair.Key.Expected, pair.Key.Typed, pair.Key.Layout, pair.Value)));

    internal string Save() => Serialize(Evidence());
    internal static string Serialize(TypingConfusion[] pairs) =>
        pairs.Length == 0 ? null : JsonSerializer.Serialize(pairs, Program.Json);

    internal void Restore(string raw)
    {
        foreach (var pair in Read(raw)) Add(pair);
    }

    internal static TypingConfusion[] Read(string raw)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > 16_384) return [];
        try { return Rank(JsonSerializer.Deserialize<TypingConfusion[]>(raw, Program.Json)); }
        catch (JsonException) { return []; }
    }

    internal static object[] Display(IEnumerable<TypingConfusion> pairs) => Rank(pairs).Take(8)
        .Select(pair => (object)new { expected = CodeText.Display(pair.Expected[0]),
            typed = CodeText.Display(pair.Typed[0]), layout = pair.Layout, count = pair.Count }).ToArray();
}
