using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TouchTypingStudio;

// Serialized source observations and generated plans are deliberately separate from
// historical aggregate key statistics. A symbol and a command have different identities.
internal sealed record ReviewMiss(string Kind, string Value, string Layout, long Count);
internal sealed record ReviewDeck(TypingAtom[] Units, int[] GroupEnds, bool HasTypedSeparators = false, bool FocusedRound = false)
{
    // The old two-round format saved 75–100-key focused drafts. Continue them
    // exactly as written; new focused rounds use the full 150–200-key budget.
    internal bool Valid() => Units != null && Units.Length >= (FocusedRound ? TypingReviewPlan.Minimum / 2 : TypingReviewPlan.Minimum)
        && Units.Length <= TypingReviewPlan.Maximum
        && GroupEnds is { Length: > 0 } && GroupEnds.Length <= Units.Length && GroupEnds[^1] == Units.Length
        && GroupEnds.Select((end, i) => end > (i == 0 ? 0 : GroupEnds[i - 1]) && end <= Units.Length).All(ok => ok)
        && Units.All(unit => unit != null && unit.IsValid());

    // Older saved drafts have display-only spacing. Keep their saved cursor
    // and exercises intact when they are opened through the continuation API.
    internal string Ribbon(int start, int end, bool windows, bool separatorAfterEnd = false)
    {
        var buffer = new StringBuilder();
        for (int i = start; i < end; i++)
        {
            if (!HasTypedSeparators && i > start && Array.BinarySearch(GroupEnds, i) >= 0) buffer.Append("   ");
            buffer.Append(Units[i].DisplayFor(windows));
        }
        if (!HasTypedSeparators && separatorAfterEnd && end > 0 && end < Units.Length && Array.BinarySearch(GroupEnds, end) >= 0)
            buffer.Append("   ");
        return buffer.ToString();
    }

    internal string GroupLabel(int position)
    {
        int i = Array.FindIndex(GroupEnds, end => end > position);
        return i < 0 ? "" : $"Группа {i + 1}/{GroupEnds.Length} · {position - (i == 0 ? 0 : GroupEnds[i - 1])}/{GroupEnds[i] - (i == 0 ? 0 : GroupEnds[i - 1])}";
    }
}

internal static class TypingReviewPlan
{
    internal const int Minimum = 150, Maximum = 200;
    internal const int VariantCount = 3;
    // Compare the exact source ratio, NOT the rounded presentation. For example
    // 49/50 is exactly 98%; 39/40 is green (97.5%) but still eligible.
    internal static bool Eligible(long correct, long errors, bool completed, bool isReview = false) =>
        completed && !isReview && correct > 0 && errors > 0 && 100m * correct < 98m * ((decimal)correct + errors);

    private sealed record Rank(string Kind, string Value, decimal Weight, ReviewMiss[] Layouts);
    internal static bool Valid(ReviewMiss m) => m != null && m.Count > 0 && (m.Layout is "EN" or "RU") &&
        new TypingAtom(m.Kind, m.Value, m.Layout).IsValid();
    internal static bool ValidTiming(TypingLatencyObservation item) => item != null &&
        item.Layout is "EN" or "RU" && item.Samples is >= 3 and <= 100000 &&
        item.MedianMs is >= 25 and <= 4000 && item.Errors is >= 0 and <= 100000 &&
        (item.Kind == "key" && item.Value != null &&
            (item.Value.Length == 1 && new TypingAtom("text", item.Value, item.Layout).IsValid() ||
             new TypingAtom("command", item.Value, item.Layout).IsValid()) ||
         item.Kind == "pair" && item.Value?.Length == 2 &&
            item.Value.All(char.IsLetterOrDigit) && item.Value.All(c => new TypingAtom("text", c.ToString(), item.Layout).IsValid()));

    // Slow intervals influence the exercise, but never masquerade as source
    // errors in ErrorEvidence, the history graph or the mistake counter.
    internal static ReviewMiss[] TrainingObservations(IEnumerable<TypingLatencyObservation> timing) =>
        (timing ?? []).Where(ValidTiming).Take(20).SelectMany(item =>
        {
            long weight = Math.Clamp(item.MedianMs / 250, 2, 8);
            string key = item.Value switch { "\n" or "\r" => "Enter", "\t" => "Tab", "\b" => "Backspace", _ => item.Value };
            return item.Kind == "pair"
                ? item.Value.Select(c => new ReviewMiss("text", c.ToString(), item.Layout, weight))
                : [new ReviewMiss(key.Length == 1 ? "text" : "command", key, item.Layout, weight)];
        }).ToArray();
    private static Rank[] RankMisses(IEnumerable<ReviewMiss> input) =>
        input.Where(Valid).GroupBy(x => (x.Kind, x.Value))
            .Select(g => new Rank(g.Key.Kind, g.Key.Value, g.Sum(m => (decimal)m.Count),
                g.OrderBy(x => x.Layout, StringComparer.Ordinal).ToArray()))
            .OrderByDescending(x => x.Weight).ThenBy(x => x.Kind, StringComparer.Ordinal)
            .ThenBy(x => x.Value, StringComparer.Ordinal).ToArray();

    private static int[] MinimumCounts(Rank[] ranks)
    {
        var counts = new int[ranks.Length];
        int floor = 0;
        for (int i = ranks.Length - 1; i >= 0; i--)
        {
            if (i == ranks.Length - 1 || ranks[i].Weight != ranks[i + 1].Weight) floor++;
            counts[i] = floor;
        }
        return counts;
    }

    internal static ReviewDeck Build(string sourceId, IEnumerable<ReviewMiss> observations, int? variant = null, int focusLength = 0,
        IEnumerable<TypingLatencyObservation> timing = null)
    {
        var slow = (timing ?? []).Where(ValidTiming).Take(20).ToArray();
        var observed = observations.Where(Valid).Concat(TrainingObservations(slow)).ToArray();
        var content = observed.Where(m => m.Kind != "text" || m.Value != " ").ToList();
        // Every separator rehearses Space. When it was the only miss in a
        // layout, give the learner a key from that layout on either side.
        foreach (var layout in observed.Where(m => m.Kind == "text" && m.Value == " ").Select(m => m.Layout).Distinct())
            if (!content.Any(m => m.Layout == layout))
                content.Add(new ReviewMiss("text", layout == "RU" ? "а" : "a", layout, 1));
        var ranks = RankMisses(content);
        if (ranks.Length == 0) throw new ArgumentException("В этой попытке нет данных для работы над ошибками.");
        // Keep the original seed for earlier clients that persist review decks.
        string identity = variant is int index ? sourceId + "/" + index : sourceId;
        var seed = SHA256.HashData(Encoding.UTF8.GetBytes("typing-review-v1/" + identity));
        var rng = new Random(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(seed));
        int width = (Maximum - Minimum + 1) / VariantCount;
        int length = focusLength > 0 ? Math.Clamp(focusLength, Minimum, Maximum) : variant is int band
            ? rng.Next(Minimum + band * width, Minimum + (band + 1) * width)
            : rng.Next(Minimum, Maximum + 1);

        // Reserve room for actual separators in the same 150–200 action budget.
        // The full ledger still contains every observed mistake.
        int maxContent = ContentBudget(focusLength > 0 ? length : Maximum);
        if (ranks.Length > maxContent) ranks = ranks[..maxContent];
        int[] counts = MinimumCounts(ranks);
        while (counts.Sum() > maxContent) { ranks = ranks[..^1]; counts = MinimumCounts(ranks); }
        int minimum = counts.Sum();
        while (ContentBudget(length) < minimum) length++;
        int budget = ContentBudget(length), free = budget - minimum;
        decimal total = ranks.Sum(x => x.Weight);
        for (int i = 0; i < counts.Length; i++) counts[i] += (int)decimal.Floor(free * ranks[i].Weight / total);
        // Hand out integer remainders in rank order, never letting a lower
        // frequency tie/overtake a strictly higher one in the finished deck.
        int leftover = budget - counts.Sum();
        for (int i = 0; i < leftover; i++) counts[i]++;

        var tokens = new List<TypingAtom>(budget);
        for (int i = 0; i < ranks.Length; i++)
        {
            var rank = ranks[i];
            for (int j = 0; j < counts[i]; j++)
            {
                // E.g. '%' can be expected in two layouts. Choose layout from
                // this source's observations; command name remains unlocalized.
                decimal at = (j + .5m) * rank.Weight / counts[i], sum = 0;
                var pick = rank.Layouts.First(m => (sum += m.Count) > at);
                tokens.Add(new TypingAtom(rank.Kind, rank.Value, pick.Layout));
            }
        }
        var english = tokens.Where(token => token.Layout == "EN").ToArray();
        var russian = tokens.Where(token => token.Layout == "RU").ToArray();
        rng.Shuffle(english);
        rng.Shuffle(russian);
        int groupCount = GroupsForLength(length);
        int englishGroups = english.Length == 0 ? 0 : russian.Length == 0 ? groupCount :
            Math.Clamp((int)Math.Round(groupCount * (double)english.Length / budget),
                Math.Max(1, groupCount - russian.Length), Math.Min(groupCount - 1, english.Length));

        var units = new List<TypingAtom>(length);
        var groupEnds = new List<int>();
        AddLayout(english, englishGroups);
        AddLayout(russian, groupCount - englishGroups);
        return new(units.ToArray(), groupEnds.ToArray(), HasTypedSeparators: true, FocusedRound: focusLength > 0);

        void AddLayout(TypingAtom[] block, int groups)
        {
            if (groups == 0) return;
            var pairs = slow.Where(item => item.Kind == "pair" && item.Layout == block[0].Layout)
                .OrderByDescending(item => item.MedianMs).ThenBy(item => item.Value, StringComparer.Ordinal).ToArray();
            int minimumSize = Math.Min(4, block.Length / groups);
            int maximumSize = Math.Max(9, (block.Length + groups - 1) / groups);
            int start = 0;
            for (int remainingGroups = groups - 1; remainingGroups >= 0; remainingGroups--)
            {
                int remainingUnits = block.Length - start;
                int first = Math.Max(minimumSize, remainingUnits - remainingGroups * maximumSize);
                int last = Math.Min(maximumSize, remainingUnits - remainingGroups * minimumSize);
                int size = rng.Next(first, last + 1);
                bool pairPlaced = false;
                if (size >= 2 && pairs.Length > 0)
                {
                    var pair = pairs[(groups - remainingGroups - 1) % pairs.Length].Value;
                    int firstAt = Array.FindIndex(block, start, block.Length - start,
                        a => !a.Command && a.Value == pair[0].ToString());
                    if (firstAt >= 0)
                    {
                        (block[start], block[firstAt]) = (block[firstAt], block[start]);
                        int secondAt = Array.FindIndex(block, start + 1, block.Length - start - 1,
                            a => !a.Command && a.Value == pair[1].ToString());
                        if (secondAt >= 0)
                        {
                            (block[start + 1], block[secondAt]) = (block[secondAt], block[start + 1]);
                            pairPlaced = true;
                        }
                    }
                }
                int uppercase = Array.FindIndex(block, start, size, IsUpperText);
                if (!pairPlaced && uppercase > start) (block[start], block[uppercase]) = (block[uppercase], block[start]);
                for (int i = start; i < start + size; i++)
                {
                    var token = block[i];
                    units.Add(i != start && !(pairPlaced && i == start + 1) && IsUpperText(token)
                        ? token with { Value = token.Value.ToLowerInvariant() }
                        : token);
                }
                if (groupEnds.Count < groupCount - 1) units.Add(new TypingAtom("text", " ", block[start].Layout));
                groupEnds.Add(units.Count);
                start += size;
            }
        }
    }

    private static int GroupsForLength(int length) => (length + 6) / 7;
    private static int ContentBudget(int length) => length - GroupsForLength(length) + 1;
    private static bool IsUpperText(TypingAtom token) => !token.Command && char.IsUpper(token.Value[0]);

    internal static ReviewDeck ReadDeck(string raw)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > 65_536)
            throw new ArgumentException("Размер сохранённой работы над ошибками неверен.");
        var deck = Load<ReviewDeck>(raw);
        if (!deck.Valid()) throw new ArgumentException("Не удалось подтвердить состав сохранённой работы над ошибками.");
        return deck;
    }
    internal static string Save<T>(T value) => JsonSerializer.Serialize(value, Program.Json);
    internal static T Load<T>(string value) => JsonSerializer.Deserialize<T>(value, Program.Json) ??
        throw new ArgumentException("Не удалось прочитать сохранённую работу над ошибками.");
}
