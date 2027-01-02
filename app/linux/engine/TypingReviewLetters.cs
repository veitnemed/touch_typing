using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// One budget per layout. Whole words transfer the movement to ordinary text.
// Compact return strokes make a rare letter frequent without repeating one word.
internal sealed class TypingReviewLetters
{
    private sealed record Pool(string[] Local, string[] Words, char[] Bridges);
    private readonly Dictionary<char, Pool> pools = new();
    private readonly HashSet<string> used = new(StringComparer.Ordinal);
    private readonly Dictionary<char, int> counts;
    private readonly Queue<string> recent = new();
    private readonly Random random;
    private int hits, letters;
    private int sinceWord;

    internal TypingReviewLetters(string language, IEnumerable<char> keys, TypingReviewWords vocabulary, Random random)
    {
        this.random = random;
        counts = keys.Distinct().Order().ToDictionary(c => c, _ => 0);
        string vowels = language == "RU" ? "аеёиоуыэюя" : "aeiou";
        Layout layout = language == "RU" ? Layout.Russian : Layout.English;
        foreach (char key in counts.Keys)
        {
            char lower = char.ToLowerInvariant(key);
            string[] matches = vocabulary.Find(language, lower.ToString());
            var ranked = matches.Where(w => w.Length >= 3)
                .Select(w => char.IsUpper(key) ? w.ToUpperInvariant() : w)
                .OrderByDescending(w => Score(w, layout, key)).ToArray();
            var words = ranked.Where(w => w.Length is >= 7 and <= 13).Take(12)
                .Concat(ranked.Take(48)).Distinct(StringComparer.Ordinal).ToArray();
            var local = matches.Where(w => vocabulary.FromLocal(language, w))
                .Select(w => char.IsUpper(key) ? w.ToUpperInvariant() : w).ToArray();
            // Draw entry and return strokes from actual adjacent letters.
            // In съёмка, for instance, both с and ё border the hard sign.
            var neighbours = matches.SelectMany(word => word.Zip(word.Skip(1)))
                .Where(p => p.First == lower || p.Second == lower)
                .Select(p => p.First == lower ? p.Second : p.First).Where(c => c != lower)
                .GroupBy(c => c).OrderByDescending(g => g.Count()).Select(g => g.Key).ToArray();
            var bridges = neighbours.Where(c => vowels.Contains(c) != vowels.Contains(lower)).Take(8).ToArray();
            if (bridges.Length < 4)
                bridges = bridges.Concat(vowels.Contains(lower) ? neighbours : vowels)
                    .Where(c => c != lower).Distinct().Take(6).ToArray();
            if (char.IsUpper(key)) bridges = bridges.Select(char.ToUpperInvariant).ToArray();
            pools[key] = new Pool(local, words, bridges);
        }
    }

    // Doubles, close keys and row changes on the same finger are harder
    // than easy hand alternation. Evaluate the actual RU/EN key positions.
    private double Score(string word, Layout layout, char key)
    {
        int count = 0, repeats = 0, motion = 0;
        Cap previous = null;
        foreach (char c in word)
        {
            if (counts.ContainsKey(c)) count++;
            if (c == key) repeats++;
            var cap = TypingKeyboard.Hint(c, layout)?.Cap;
            if (cap != null && previous != null)
            {
                int distance = Math.Abs(cap.Finger - previous.Finger);
                if (distance == 0) motion += cap == previous ? 2 : 3;
                else if (distance == 1 && (cap.Finger < 4) == (previous.Finger < 4)) motion++;
            }
            previous = cap;
        }
        return (8.0 * count + 3.0 * repeats + motion) / word.Length + Math.Min(3, count) * .7;
    }

    // A word chosen for V can also rehearse I. Charge both keys before
    // deciding which movement is still underrepresented in the next word.
    internal int Occurrences(char key) => counts[key];

    internal void Observe(string word)
    {
        recent.Enqueue(word);
        if (recent.Count > 7) recent.Dequeue();
        used.Add(word);
        foreach (char c in word)
            if (char.IsLetter(c))
            {
                letters++;
                if (counts.ContainsKey(c))
                {
                    counts[c]++;
                    hits++;
                }
            }
    }

    internal string Pick(char key, int available, bool first)
    {
        // One slot pays for the separator. Never strand a single slot at
        // the end, which would require a trailing space or a cut-off word.
        bool Fits(string word) => word.Length + 1 <= available && word.Length + 2 != available &&
            !recent.Contains(word);
        var pool = pools[key];
        if (first && pool.Local.Length > 0 && pool.Local.Where(Fits).ToArray() is { Length: > 0 } local)
            return local[random.Next(local.Length)];

        // Spend surplus repetitions on whole words. Reserve a small margin
        // for final filler, timed pairs and actual confusions from the source.
        int balance = 100 * hits - 54 * letters;
        var words = pool.Words.Where(w => Fits(w) && !used.Contains(w));
        int floor = sinceWord >= 4 && available > 48 ? -270 : -100;
        var candidates = words.Where(w => first ||
            balance + 100 * w.Count(counts.ContainsKey) - 54 * w.Length >= floor).Take(16).ToArray();
        if (candidates.Length > 0)
        {
            sinceWord = 0;
            var hard = candidates.Where(w => w.Length >= 7).ToArray();
            var choice = hard.Length > 0 && (first || random.Next(2) == 0) ? hard : candidates;
            return choice[random.Next(choice.Length)];
        }
        if (available < 4) return null;
        sinceWord++;
        return Link(key, pool.Bridges, Fits);
    }

    // Alternate targets with their natural neighbours. One target gives a
    // short return stroke, several give changes of direction. No key mashing.
    private string Link(char key, char[] neighbours, Func<string, bool> fits)
    {
        var others = pools.Keys.Where(c => c != key).OrderBy(Occurrences).ToArray();
        string fallback = null;
        for (int attempt = 0; attempt < 20; attempt++)
        {
            char other = others.Length == 0 ? key : others[Math.Min(random.Next(others.Length), random.Next(others.Length))];
            char x = neighbours[random.Next(neighbours.Length)];
            char y = pools[other].Bridges[random.Next(pools[other].Bridges.Length)];
            if (x == other || y == key || x == y) continue;
            string word = random.Next(3) == 0 ? new string([key, x, other])
                : new string([key, x, other, y, key]);
            if (!fits(word)) continue;
            if (!used.Contains(word)) return word;
            fallback = word;
        }
        return fallback;
    }
}
