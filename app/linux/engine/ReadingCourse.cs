using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TouchTypingStudio;

internal static class ReadingCourse
{
    private sealed record Passage(string Language, string Title, string Author, string Text, bool Symbols, bool LongWords = false);
    private static readonly Passage[] Passages = Load();
    private static readonly Dictionary<string, string[]> Credits = new();
    private static readonly Dictionary<string, List<int>> RecentRounds = new();

    private static Passage[] Load()
    {
        using var stream = typeof(ReadingCourse).Assembly.GetManifestResourceStream("TouchTyping.Engine.reading-passages.json");
        return JsonSerializer.Deserialize<Passage[]>(stream!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    internal static IEnumerable<TypingCurriculum.Entry> Entries()
    {
        foreach (var language in new[] { Layout.Russian, Layout.English })
        {
            bool ru = language == Layout.Russian;
            foreach (string tier in new[] { "words", "sentences", "marks", "longwords" })
            {
                bool marks = tier == "marks";
                bool longWords = tier == "longwords";
                var items = Passages.Where(p => p.Language == (ru ? "RU" : "EN") &&
                    p.LongWords == longWords && (p.Author.Length > 0 || p.Symbols) == marks).ToArray();
                string title = tier switch
                {
                    "words" => ru ? "Текст · слова" : "Text · words",
                    "sentences" => ru ? "Текст · предложения" : "Text · sentences",
                    "longwords" => ru ? "Длинные слова" : "Long words",
                    _ => ru ? "Текст · знаки" : "Text · symbols"
                };
                string specimen = tier switch
                {
                    "words" => ru ? "Рассказы строчными буквами" : "Lowercase stories",
                    "sentences" => ru ? "Прописные, точки и запятые" : "Capitals, commas and periods",
                    "longwords" => ru ? "Сложные связки строчными буквами" : "Tricky finger transitions in lowercase",
                    _ => ru ? "Стихи и заметки со знаками" : "Poems and field notes"
                };
                var bodies = items.Select(p => tier == "words"
                    ? p.Text.Replace(".", "").Replace(",", "").ToLowerInvariant() : p.Text).ToArray();
                string id = "reading-" + (ru ? "ru-" : "en-") + tier;
                Credits.Add(id, items.Select(p => p.Author.Length > 0 ? p.Author + " · " + p.Title : p.Title).ToArray());
                var lesson = new Lesson(id, title, specimen, "Набирашка", specimen, language, bodies) { WholeRounds = true };
                yield return new(lesson, "words", "Набираем слова", specimen, 0, []);
            }
        }
    }

    internal static string Credit(string id, int index, string fallback) =>
        id != null && Credits.TryGetValue(id, out var titles) ? titles[index] : fallback;

    internal static IEnumerable<string> ReviewWords(string layout) => Passages.Where(passage => passage.Language == layout)
        .SelectMany(passage => Regex.Matches(passage.Text, @"\p{L}+(?:['’\-]\p{L}+)*").Select(match => match.Value));

    internal static int NextRound(Lesson lesson, StudioProfile profile, Random random)
    {
        if (!Credits.ContainsKey(lesson.Id)) return lesson.NextRound(profile);
        // Prefer unpassed pieces, and deal every available piece once before repeating it.
        lock (RecentRounds)
        {
            if (!RecentRounds.TryGetValue(lesson.Id, out var played)) RecentRounds[lesson.Id] = played = [];
            var all = Enumerable.Range(0, lesson.Rounds.Length).ToArray();
            var allowed = all.Where(i => !profile.GoodPasses.Contains(lesson.PassId(i))).ToArray();
            if (allowed.Length == 0) allowed = all;
            var fresh = allowed.Except(played).ToArray();
            if (fresh.Length == 0)
            {
                fresh = allowed.Length > 1 ? allowed.Where(i => i != played.LastOrDefault(-1)).ToArray() : allowed;
                played.Clear();
            }
            int next = fresh[random.Next(fresh.Length)];
            played.Add(next);
            return next;
        }
    }
}
