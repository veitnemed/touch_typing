using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TouchTypingStudio;

// Serialized source observations and generated plans are deliberately separate from
// historical aggregate key statistics. A symbol and a command have different identities.
internal sealed record ReviewMiss(string Kind, string Value, string Layout, long Count, int Positions = 0, int Failed = 0)
{
    internal bool Reliable => Positions >= 10 && Failed > 0 && Failed <= Positions;
    internal decimal Rate => Reliable ? 100m * Failed / Positions : 0;
    // A single bad position does not give a stable rate. Preserve a bounded
    // practice budget for it, without letting retries outrank repeated errors.
    internal decimal Priority => Positions == 0 ? Count : Reliable ? Rate : Math.Clamp(Failed, 1, 5);
}
internal sealed record ReviewDeck(TypingAtom[] Units, int[] GroupEnds, bool HasTypedSeparators = false, bool FocusedRound = false)
{
    // Stored drafts and exam controls retain their original limits and cursor.
    internal bool Valid() => Units != null && Units.Length >= (FocusedRound ? 75 : 150)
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
    internal const int Minimum = 300, Maximum = 400;
    internal static int RoundLength(int previous) =>
        previous is >= 150 and <= 200 ? 2 * previous : Math.Clamp(previous, Minimum, Maximum);
    internal const int VariantCount = 3;
    // Compare the exact source ratio, NOT the rounded presentation. For example
    // 49/50 is exactly 98%; 39/40 is green (97.5%) but still eligible.
    internal static bool Eligible(long correct, long errors, bool completed, bool isReview = false) =>
        completed && !isReview && correct > 0 && errors > 0 && 100m * correct < 98m * ((decimal)correct + errors);

    internal static bool Valid(ReviewMiss m) => m != null && m.Count > 0 && (m.Layout is "EN" or "RU") &&
        new TypingAtom(m.Kind, m.Value, m.Layout).IsValid();
    internal static bool ValidTiming(TypingLatencyObservation item) => item != null &&
        item.Layout is "EN" or "RU" && item.Samples is >= 3 and <= 100000 &&
        item.MedianMs is >= 25 and <= 4000 && item.Errors is >= 0 and <= 100000 &&
        (item.Kind == "key" && item.Value != null &&
            (item.Value.Length == 1 && new TypingAtom("text", item.Value, item.Layout).IsValid() ||
             new TypingAtom("command", item.Value, item.Layout).IsValid()) ||
         item.Kind == "pair" && item.Value?.Length == 2 &&
            TypingLatency.ValidPair(item.Value[0], item.Value[1]) && item.Value.All(c => new TypingAtom("text", c.ToString(), item.Layout).IsValid()));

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
    private sealed record Group(string Layout, string Kind, string[] Keys)
    {
        internal string Label => string.Concat(Keys);
        internal int Cost => Keys.Length + 1;
        internal static Group Text(string layout, string word) =>
            new(layout, "text", word.Select(letter => letter.ToString()).ToArray());
    }

    private sealed record Choice(Group[] Groups)
    {
        internal int Cost => Groups.Sum(group => group.Cost);
        internal string Layout => Groups[0].Layout;
    }

    private sealed record Focus(double Weight, Choice[] Choices, string Key = null)
    {
        internal int Repetitions;
        internal double Priority => Weight / (1 + Repetitions);

        internal void Practised(Choice choice)
        {
            Repetitions += Key == null ? 1 : Math.Max(1, choice.Groups.Sum(group => group.Keys.Count(key => key == Key)));
        }
    }

    internal static ReviewDeck Build(string sourceId, IEnumerable<ReviewMiss> observations, int? variant = null, int focusLength = 0,
        IEnumerable<TypingLatencyObservation> timing = null, IEnumerable<TypingConfusion> confusions = null,
        IReadOnlyDictionary<string, string[]> extraWords = null, bool selectedKeys = false)
    {
        var slow = (timing ?? []).Where(ValidTiming).Take(20).ToArray();
        var vocabulary = new TypingReviewWords(extraWords);
        var focus = new List<Focus>();
        foreach (var miss in observations.Where(Valid).Concat(TrainingObservations(slow))
            .GroupBy(m => (m.Kind, m.Value, m.Layout))
            .Select(group => (group.Key.Kind, group.Key.Value, group.Key.Layout, Weight: group.Sum(m => m.Priority)))
            .OrderByDescending(m => m.Weight).ThenBy(m => m.Layout, StringComparer.Ordinal)
            .ThenBy(m => m.Kind, StringComparer.Ordinal).ThenBy(m => m.Value, StringComparer.Ordinal).Take(selectedKeys ? 64 : 24))
        {
            var choices = Targets(miss.Kind, miss.Value, miss.Layout, vocabulary, selectedKeys)
                .Select(group => new Choice([group])).ToArray();
            if (miss.Kind == "text" && Contexts(miss.Value, miss.Layout, TypingReviewLedger.Stage(sourceId)) is { Length: > 0 } phrases)
            {
                // Keep one compact fallback for a crowded multi-key selection.
                var contextual = phrases.Select(phrase => new Choice(phrase.Split(' ')
                    .Select(word => Group.Text(miss.Layout, word)).ToArray()));
                choices = contextual.Append(choices[0]).ToArray();
            }
            focus.Add(new Focus(Weight(miss.Weight), choices, miss.Value));
        }
        foreach (var pair in slow.Where(item => item.Kind == "pair").DistinctBy(item => (item.Value, item.Layout))
            .OrderByDescending(item => item.MedianMs).ThenBy(item => item.Layout, StringComparer.Ordinal)
            .ThenBy(item => item.Value, StringComparer.Ordinal))
        {
            focus.Add(new Focus(Weight(pair.MedianMs / 125m), Transition(vocabulary, pair.Layout, pair.Value, TypingReviewLedger.Stage(sourceId))));
        }
        foreach (var confusion in TypingConfusions.Rank(confusions).Take(8))
            focus.Add(new Focus(Weight(confusion.Count), Contrast(vocabulary, confusion)));

        if (focus.Count == 0) throw new ArgumentException("В этой попытке нет данных для работы над ошибками.");
        // Stored drafts continue from their serialized units. The seed makes
        // the word plan repeatable when an unstarted ticket is opened again.
        string identity = variant is int index ? sourceId + "/" + index : sourceId;
        var seed = SHA256.HashData(Encoding.UTF8.GetBytes("typing-review-v1/" + identity));
        var rng = new Random(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(seed));
        const int span = Maximum - Minimum + 1;
        int length = focusLength > 0 ? RoundLength(focusLength) : variant is int band
            ? rng.Next(Minimum + band * span / VariantCount, Minimum + (band + 1) * span / VariantCount)
            : rng.Next(Minimum, Maximum + 1);

        var active = focus.OrderByDescending(item => item.Weight).Take(selectedKeys ? 64 : 24).ToArray();
        bool IsLetter(Focus item) => item.Key is { Length: 1 } &&
            (char.IsLower(item.Key[0]) || selectedKeys && char.IsUpper(item.Key[0]));
        var letters = active.Where(IsLetter)
            .GroupBy(item => item.Choices[0].Layout)
            .ToDictionary(group => group.Key, group => new TypingReviewLetters(group.Key,
                group.Select(item => item.Key[0]), vocabulary, rng));
        double Priority(Focus item) => IsLetter(item)
            ? item.Weight / (1 + letters[item.Choices[0].Layout].Occurrences(item.Key[0])) : item.Priority;
        var minimumCosts = active.Select(target => target.Choices.Min(choice => choice.Cost)).ToArray();
        int coverageBudget = selectedKeys ? minimumCosts.Sum() : 0;
        // The extra unit keeps the optional filler budget out of the one-unit gap.
        length = Math.Max(length, coverageBudget + 1);

        var groups = new List<Group>();
        var recent = new Dictionary<string, Queue<string>> { ["EN"] = new(), ["RU"] = new() };
        int remaining = length + 1; // reserve one separator per group, then omit the final one

        // Cover the most useful observations first; thereafter pick by weight
        // adjusted for the number of groups already dedicated to each target.
        for (int i = 0; i < active.Length; i++)
        {
            if (remaining == 0) break;
            if (selectedKeys) coverageBudget -= minimumCosts[i];
            Add(active[i], coverageBudget);
        }
        // In a small mixed drill a numeral can be repeated cheaply, while a
        // letter needs a whole word. Retain enough distinct word examples.
        if (active.Length <= 6 && active.Any(item => !IsLetter(item)))
            foreach (var target in active.Where(t => t.Key is { Length: 1 } && char.IsLetter(t.Key[0])))
            {
                var seen = groups.Select(g => g.Label).ToHashSet(StringComparer.Ordinal);
                int needed = 5 - seen.Count(word => word.Contains(target.Key, StringComparison.Ordinal));
                foreach (var choice in target.Choices.OrderBy(c => c.Cost))
                {
                    if (needed <= 0 || choice.Cost > remaining) break;
                    if (remaining - choice.Cost == 1 || !seen.Add(choice.Groups[0].Label)) continue;
                    AddChoice(choice);
                    target.Practised(choice);
                    needed--;
                }
            }
        while (remaining > 0)
        {
            // A recent mix-up deserves a contrast, without spending most of
            // the selected-key exercise practising an incidental letter.
            if (active.Where(item => !selectedKeys || item.Key != null || item.Repetitions < 2)
                .OrderByDescending(Priority).Any(target => Add(target, 0))) continue;
            // Use a short genuine word of the exact size needed. This keeps a
            // rare target's last word whole instead of cutting it to fit.
            string layout = groups[^1].Layout;
            int cost = Math.Min(remaining, 4);
            if (remaining - cost == 1) cost--;
            var fillers = vocabulary.Fill(layout, cost - 1);
            AddChoice(new Choice([Group.Text(layout, fillers[rng.Next(fillers.Length)])]));
        }

        var ordered = groups.OrderBy(group => group.Layout, StringComparer.Ordinal).ToArray();
        var units = new List<TypingAtom>(length);
        var ends = new int[ordered.Length];
        for (int i = 0; i < ordered.Length; i++)
        {
            var group = ordered[i];
            units.AddRange(group.Keys.Select(key => new TypingAtom(group.Kind, key, group.Layout)));
            if (i < ordered.Length - 1) units.Add(new TypingAtom("text", " ", group.Layout));
            ends[i] = units.Count;
        }
        return new(units.ToArray(), ends, HasTypedSeparators: true, FocusedRound: focusLength > 0);

        bool Add(Focus target, int reserved)
        {
            if (IsLetter(target))
            {
                var layout = target.Choices[0].Layout;
                string word = letters[layout].Pick(target.Key[0], remaining - reserved, target.Repetitions == 0);
                if (word != null)
                {
                    var choice = new Choice([Group.Text(layout, word)]);
                    AddChoice(choice);
                    target.Practised(choice);
                    return true;
                }
            }
            var fit = target.Choices.Where(choice => choice.Cost <= remaining - reserved && remaining - choice.Cost - reserved != 1).ToArray();
            if (target.Choices[0].Groups.Length > 1 && target.Choices[^1].Groups.Length == 1 &&
                (target.Repetitions > 0 || fit.Length > 1))
                fit = fit.Where(choice => choice.Groups.Length > 1).ToArray();
            if (fit.Length == 0) return false;
            // Time phrases share "at" or "в". Prefer unseen times before
            // comparing individual words, without changing the fit budget.
            if (target.Key == ":" && fit[0].Groups.Length > 1)
            {
                var unseen = fit.Where(choice => !groups.Any(group =>
                    group.Layout == choice.Layout && group.Label == choice.Groups[^1].Label)).ToArray();
                if (unseen.Length > 0) fit = unseen;
            }
            var fresh = fit.Where(choice => choice.Groups.All(group => !recent[choice.Layout].Contains(group.Label)))
                .ToArray();
            if (fresh.Length == 0)
                fresh = fit.Where(choice => choice.Groups[0].Label != recent[choice.Layout].LastOrDefault()).ToArray();
            var candidates = fresh.Length > 0 ? fresh : fit;
            if (target.Repetitions == 0)
            {
                var local = candidates.Where(choice => choice.Groups.Any(group => group.Kind == "text" &&
                    vocabulary.FromLocal(group.Layout, group.Label))).ToArray();
                if (local.Length > 0) candidates = local;
            }
            var selected = candidates[rng.Next(candidates.Length)];
            AddChoice(selected);
            target.Practised(selected);
            return true;
        }

        void AddChoice(Choice choice)
        {
            groups.AddRange(choice.Groups);
            remaining -= choice.Cost;
            var last = recent[choice.Layout];
            foreach (var group in choice.Groups)
            {
                if (group.Kind == "text" && letters.TryGetValue(group.Layout, out var drill)) drill.Observe(group.Label);
                last.Enqueue(group.Label);
                if (last.Count > 5) last.Dequeue();
            }
        }
    }

    // The last round deliberately uses different phrases from both practice rounds.
    private static string[] Contexts(string key, string layout, int stage)
    {
        bool ru = layout == "RU", control = stage == 3;
        string phrases = key switch
        {
            "." => ru ? control ? "Идёт снег.|Ветер стих.|Мост открыт.|Море тихое.|Лёд растаял.|Свет погас."
                               : "Поезд ушёл.|Чай остыл.|Дождь прошёл.|Настал май.|Уже утро.|Пора домой.|Лес шумит.|Кот спит."
                      : control ? "Snow fell.|The wind died down.|The bridge is open.|The sea is calm.|Ice melted.|Lights went out."
                                : "The train left.|Tea got cold.|Rain stopped.|It is May.|Dawn broke.|Time to go.|Trees sway.|The cat sleeps.",
            ":" => ru ? control ? "Сбор в 09:45|Старт в 07:20|Обед в 12:05|Вылет в 18:50|Ужин в 20:00|Отбой в 22:40"
                               : "Рейс в 08:25|Поезд в 06:40|Вход с 10:00|Сеанс в 19:05|Урок в 11:20|Закат в 21:50|Обед в 13:15"
                      : control ? "Meet at 09:45|Start at 07:20|Lunch at 12:05|Fly at 18:50|Dinner at 20:00|Sleep at 22:40"
                                : "Flight at 08:25|Train at 06:40|Open at 10:00|Film at 19:05|Class at 11:20|Sunset at 21:50|Lunch at 13:15",
            "," => ru ? control ? "Да, успеем.|Нет, рано.|Вижу, спасибо.|Олег, заходи.|Маша, лови!|Лена, подожди!"
                               : "Миша, иди сюда.|Мама, смотри!|Да, конечно.|Нет, спасибо.|Вера, привет!|Папа, лови!"
                      : control ? "Yes, we can.|No, too soon.|Thanks, Sam.|Ben, come in.|Amy, catch!|Wait, Jo!"
                                : "Hi, Tom!|Look, Mum!|Yes, please.|No, thanks.|Hello, Jane!|Dad, look!",
            "?" => ru ? control ? "Кто там?|Чей зонт?|Как дела?|Где вход?|Пора идти?|Ты дома?"
                               : "Как зовут кота?|Ты готов?|Где ключи?|Кто идёт?|Куда едем?|Чай будешь?"
                      : control ? "Who is there?|Whose hat is it?|How are you?|Where is it?|Time to go?|Are you home?"
                                : "What time is it?|Are you ready?|Where are my keys?|Who came?|Can we go?|Want tea?",
            "!" => ru ? control ? "Доброе утро!|Счастливо доехать!|Как красиво!|Смотри под ноги!|До встречи!|Удачи тебе!"
                               : "Как тихо!|В добрый путь!|Пора вставать!|Добрый день!|Вот это да!|Спасибо за помощь!"
                      : control ? "Good morning!|Safe travels!|How lovely!|Watch your step!|See you soon!|Good luck!"
                                : "How quiet!|Have fun!|Wake up!|Good evening!|Well done!|Thanks for helping!",
            "-" => ru ? control ? "Кто-то звонил.|Где-то рядом.|Светло-зелёный шар.|Юго-западный ветер.|Кое-что осталось.|По-моему, да."
                               : "Когда-то давно.|Кто-нибудь дома?|Тёмно-синий шарф.|Северо-западный ветер.|Где-то далеко.|Всё-таки успели."
                      : control ? "part-time work|a well-lit room|a two-day trip|a sugar-free drink|a one-way street|a ten-page report"
                                : "full-time work|a well-known song|a half-hour break|a smoke-free zone|a two-way street|a six-page letter",
            "№" when ru => control ? "Место № 8|Ряд № 5|Билет № 42|Дом № 6|Окно № 9|Вагон № 7"
                                   : "Стол № 4|Рейс № 85|Школа № 7|Зал № 9|Заказ № 62|Вход № 2",
            _ => ""
        };
        return phrases.Split('|', StringSplitOptions.RemoveEmptyEntries);
    }

    private static double Weight(decimal count) => Math.Sqrt((double)Math.Clamp(count, 1, 10_000));

    private static Group[] Targets(string kind, string value, string layout, TypingReviewWords vocabulary, bool selected = false)
    {
        if (kind == "text")
        {
            string[] options = vocabulary.Find(layout, value);
            if (value.Length == 1 && char.IsLetter(value[0]))
            {
                if (options.Length < 12)
                    options = options.Concat(TypingReviewWords.Pseudo(layout, value).Take(28)).ToArray();
                if (selected && options.Length < 12)
                    options = options.Concat(TypingReviewWords.Pseudo(layout, value, compact: true).Take(16)).ToArray();
                if (options.Length < 12 && char.IsLower(value[0]) && options.Count(word => word.Count(c => c == value[0]) > 1) < 6)
                    options = options.Concat(TypingReviewWords.Pseudo(layout, value, repeated: true).Take(16)).ToArray();
            }
            if (options.Length > 0)
                return options.Distinct(StringComparer.Ordinal).Select(word => Group.Text(layout, word)).ToArray();
        }
        // A number, punctuation mark, or physical command is a standalone
        // exercise group. Repeat only these non-lexical keys to fill a round.
        int versions = kind == "text" && char.IsLetter(value[0]) ? 1 : 3;
        return Enumerable.Range(1, versions).Select(repeats => new Group(layout, kind, Enumerable.Repeat(value, repeats).ToArray())).ToArray();
    }

    private static Choice[] Contrast(TypingReviewWords vocabulary, TypingConfusion pair)
    {
        var expected = Targets("text", pair.Expected, pair.Layout, vocabulary);
        var together = expected.Where(group => group.Label.Contains(pair.Typed, StringComparison.Ordinal)).ToArray();
        if (together.Length > 0)
            return together.Select(group => new Choice([group])).ToArray();
        if (pair.Expected.All(char.IsLower) && pair.Typed.All(char.IsLower))
        {
            var alternating = TypingReviewWords.Pseudo(pair.Layout, pair.Expected + pair.Typed, repeated: true)
                .Concat(TypingReviewWords.Pseudo(pair.Layout, pair.Typed + pair.Expected, repeated: true)).ToArray();
            if (alternating.Length > 0)
                return alternating.Select(word => new Choice([Group.Text(pair.Layout, word)])).ToArray();
        }
        return Alternating(expected, Targets("text", pair.Typed, pair.Layout, vocabulary));
    }

    private static Choice[] Transition(TypingReviewWords vocabulary, string layout, string pair, int stage)
    {
        if (pair.Contains(' '))
        {
            // The deck already inserts one typed space between groups.
            var neighbours = BilingualPractice.WordBoundaries(layout, pair);
            if (neighbours.Length > 0)
                return neighbours.Select(words => new Choice(words.Select(w => Group.Text(layout, w)).ToArray())).ToArray();

            bool initial = pair[0] == ' ';
            string letter = pair.Trim();
            var matches = vocabulary.Find(layout, letter).Where(word =>
                initial ? word[0] == letter[0] : word[^1] == letter[0]).Take(16).ToArray();
            string[] others = vocabulary.Find(layout, " ");
            if (matches.Length == 0) matches = [letter];
            return matches.Select((word, i) => initial
                ? new Choice([Group.Text(layout, others[i]), Group.Text(layout, word)])
                : new Choice([Group.Text(layout, word), Group.Text(layout, others[i])])).ToArray();
        }
        // Practise the actual boundary inside an identifier or a Python line.
        // Only offer snippets containing the observed, case-sensitive transition.
        if (layout == "EN" && (!pair.All(char.IsLetter) || char.IsLower(pair[0]) && char.IsUpper(pair[1])))
        {
            string[] bank = stage == 3
                ? ["dataBlock", "areaBorder", "extraBytes", "itemCount", "pageTitle", "fileSize", "startTime",
                   "if ready():", "while pending():", "def total(items):", "if any(flags):", "def label(name):",
                   "x = 12", "x += 3", "x != 7", "data[2]", "price * count", "items.append(x)"]
                : ["dataBuffer", "areaBounds", "extraBits", "itemPrice", "pageCount", "fileName", "startDate",
                   "if valid(x):", "while active():", "def read(path):", "if all(rows):", "def size(box):",
                   "y = 20", "y += 5", "y != 3", "rows[1]", "rate * hours", "rows.append(y)"];
            var examples = bank.Where(line => line.Contains(pair, StringComparison.Ordinal))
                .Select(line => new Choice(line.Split(' ').Select(word => Group.Text(layout, word)).ToArray())).ToArray();
            if (examples.Length >= 2) return examples;
        }
        var words = vocabulary.Find(layout, pair);
        if (words.Length > 0)
            return words.Select(word => new Choice([Group.Text(layout, word)])).ToArray();
        if (!pair.All(char.IsLetter)) return [new Choice([Group.Text(layout, pair)])];
        var pseudo = TypingReviewWords.Pseudo(layout, pair);
        if (pseudo.Length > 0) return pseudo.Select(word => new Choice([Group.Text(layout, word)])).ToArray();
        // A mixed-case link such as aB must stay adjacent and retain its case.
        return [new Choice([Group.Text(layout, pair)])];
    }

    private static Choice[] Alternating(Group[] first, Group[] second)
    {
        int count = Math.Max(first.Length, second.Length);
        return Enumerable.Range(0, count)
            .Select(i => new Choice([first[i % first.Length], second[i % second.Length]]))
            .ToArray();
    }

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
