using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Prefer complete words. For an uncommon finger transition, make stems with a
// vowel and a syllable around it, so the exact target stays in the exercise.
internal sealed class TypingReviewWords
{
    private const string ShortEn = "a i an as at by do go he if in is it me my no of on or so to up us we";
    private const string ShortRu = "а в и к о с у я бы вы да до из ли мы на не но ну об он от по ты уж за";
    private static readonly Dictionary<string, string[]> Bundled = new()
    {
        ["EN"] = Build("EN", ShortEn),
        ["RU"] = Build("RU", ShortRu)
    };

    private readonly Dictionary<string, string[]> words;
    private readonly Dictionary<string, HashSet<string>> local;
    private readonly Dictionary<(string Layout, string Pattern), string[]> matches = new();

    internal TypingReviewWords(IReadOnlyDictionary<string, string[]> extra)
    {
        local = Bundled.Keys.ToDictionary(layout => layout, layout => (extra?.GetValueOrDefault(layout) ?? [])
            .Where(word => IsWord(word, layout)).Select(word => word.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal));
        words = Bundled.ToDictionary(row => row.Key, row => local[row.Key].Count == 0 ? row.Value
            : row.Value.Concat(local[row.Key]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    }

    private static string[] Build(string layout, string shortWords) =>
        ReadingCourse.ReviewWords(layout).Concat(TypingCurriculum.ReviewWords(layout == "EN")).Concat(shortWords.Split(' '))
            .Where(word => IsWord(word, layout)).Select(word => word.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    private static bool IsLexical(string value, string layout) => value is { Length: >= 1 and <= 24 } &&
        value.ToLowerInvariant().All(c => layout == "RU" ? c is >= 'а' and <= 'я' or 'ё' : c is >= 'a' and <= 'z');

    private static bool IsWord(string word, string layout) => IsLexical(word, layout) &&
        (word.Length != 1 || (layout == "RU" ? "авикосуя" : "ai").Contains(char.ToLowerInvariant(word[0])));

    internal string[] Find(string layout, string pattern)
    {
        var key = (layout, pattern);
        if (matches.TryGetValue(key, out var known)) return known;
        if (pattern == " ") return matches[key] = words[layout].Where(word => word.Length is >= 3 and <= 8).ToArray();
        if (!IsLexical(pattern, layout)) return matches[key] = [];

        string lower = pattern.ToLowerInvariant();
        var bank = words[layout];
        if (pattern == lower)
            return matches[key] = bank.Where(word => word != "i" && word.Contains(pattern, StringComparison.Ordinal)).ToArray();

        // Title case can produce an initial uppercase transition. Words in all
        // caps cover a requested uppercase key even if it never starts a word.
        var initial = bank.Where(word => word.StartsWith(lower, StringComparison.Ordinal))
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]).ToArray();
        if (initial.Any(word => word.StartsWith(pattern, StringComparison.Ordinal)))
            return matches[key] = initial.Where(word => word.StartsWith(pattern, StringComparison.Ordinal)).ToArray();
        if (pattern == pattern.ToUpperInvariant())
            return matches[key] = bank.Where(word => word.Contains(lower, StringComparison.Ordinal))
                .Select(word => word.ToUpperInvariant()).ToArray();
        return matches[key] = [];
    }

    internal string[] Fill(string layout, int length) => words[layout].Where(word => word != "i" && word.Length == length).ToArray();

    internal static string[] Pseudo(string layout, string pattern, bool repeated = false, bool compact = false)
    {
        if (!IsLexical(pattern, layout)) return [];
        bool capitalized = pattern[0] != char.ToLowerInvariant(pattern[0]);
        bool allCaps = pattern.Length > 1 && pattern == pattern.ToUpperInvariant();
        if (!capitalized && pattern.Any(char.IsUpper) ||
            capitalized && !allCaps && pattern.Skip(1).Any(char.IsUpper)) return [];
        string vowels = layout == "RU" ? "аеёиоуыэюя" : "aeiou";
        string[] syllables = layout == "RU" ? ["ра", "пе", "то", "ми", "су", "ле", "на", "во"] :
            ["pe", "ra", "to", "mi", "su", "le", "na", "vo"];
        return vowels.SelectMany((vowel, index) => syllables.Select((syllable, stem) =>
        {
            string sound = repeated ? pattern + vowel + pattern : pattern + vowel;
            string syllableFragment = compact ? syllable[..1] : syllable;
            bool prefix = !repeated && !compact && !capitalized && (index + stem) % 2 != 0;
            string word = prefix ? syllableFragment + sound : sound + syllableFragment;
            return allCaps ? word.ToUpperInvariant() : word;
        })).Distinct(StringComparer.Ordinal).ToArray();
    }

    internal bool FromLocal(string layout, string word) => local[layout].Contains(word.ToLowerInvariant());
}
