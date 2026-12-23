using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TouchTypingStudio;

internal sealed record TypingExam(string Id, string Language, int Stage, string Title,
    string Description, int RequiredAccuracy, int MinimumCpm = 0, int ErrorLimit = 0,
    int MinimumLength = 0, ExamMaterial Material = ExamMaterial.Note)
{
    internal bool ExactLength => Material is ExamMaterial.Short or ExamMaterial.Normal or ExamMaterial.Capitalized;
    internal int ArtStage => Material switch
    {
        ExamMaterial.Short => Stage == 1 ? 1 : 6,
        ExamMaterial.Capitalized => 7,
        ExamMaterial.Punctuation => 3,
        ExamMaterial.Numbers => 4,
        ExamMaterial.Symbols => 5,
        _ => 2
    };

    // Existing replay IDs remain valid. A different target gets its own marks, even
    // when an older exam had the same name and speed but required 600 characters.
    internal string ProgressKey => Timed && Stage > 0 ? $"{Id}/{MinimumCpm}/{MinimumLength}/{ErrorLimit}" : Id;
    internal string DisplayTitle => Timed ? $"{Title} · {MinimumCpm}" : Title;
    internal bool Timed => MinimumCpm != 0;

    internal string Draw(Random random) => Timed
        ? TypingExamMaterial.Draw(random, Material, Language == "RU", MinimumLength)
        : TypingMaterial.ExamNote(random, Language);

    internal double TimeBudget(int length) => 60d * length / MinimumCpm;

    internal bool PassedAccuracy(long count, long errors) =>
        count > 0 && count * 100 >= RequiredAccuracy * (count + errors);

    // Compare the wording, ignoring values such as a new date on an old invoice.
    // These fingerprints contain no user input. Keep just two exercises per exam.
    private static HashSet<string> Phrases(string text)
    {
        var words = Regex.Matches(text.ToLowerInvariant(), @"\p{L}+").Select(m => m.Value).ToArray();
        var phrases = new HashSet<string>();
        for (int i = 2; i < words.Length; i++)
        {
            uint hash = 2166136261;
            foreach (char c in $"{words[i - 2]} {words[i - 1]} {words[i]}")
                hash = unchecked((hash ^ c) * 16777619);
            phrases.Add(hash.ToString("x8"));
        }
        return phrases;
    }

    internal string NextText(StudioProfile profile, Random random)
    {
        string selected = Draw(random);
        var progress = profile.TypingExamResults.Find(row => row.Mode == ProgressKey);
        if (!Timed || string.IsNullOrEmpty(progress?.RecentPhrases)) return selected;
        var recent = (progress.RecentPhrases + " " + progress.PreviousPhrases).Split(' ').ToHashSet();
        double Repetition(string text)
        {
            var phrases = Phrases(text);
            return (double)phrases.Count(recent.Contains) / Math.Max(1, phrases.Count);
        }
        double best = Repetition(selected);
        for (int i = 0; i < 5 && best > 0; i++)
        {
            string candidate = Draw(random);
            double overlap = Repetition(candidate);
            if (overlap < best) (selected, best) = (candidate, overlap);
        }
        return selected;
    }

    private static ExamAttemptSummary Summary(TypingResult result) => new()
    {
        Done = result.Count, Total = result.ExamTargetLength, Errors = result.Errors,
        Cpm = result.Speed, Reason = result.ExamFailureReason, Passed = result.Qualified
    };

    internal (ExamAttemptSummary Last, int Best) History(StudioProfile profile, TypingExamProgress progress)
    {
        if (progress?.Last != null) return (progress.Last, progress.BestCpm);
        // Earlier profiles kept timed attempts in the rolling 500-result list.
        var history = profile.Results.Where(r => r.IsExam && r.Task == Id && r.ExamMinimumCpm == MinimumCpm &&
            (ExactLength ? r.ExamTargetLength == MinimumLength : r.ExamTargetLength >= MinimumLength) &&
            r.ExamErrorLimit == ErrorLimit && (r.Qualified || r.ExamFailed)).ToArray();
        return (history.Length == 0 ? null : Summary(history[^1]),
            history.Where(r => r.Qualified).Select(r => r.Speed).DefaultIfEmpty().Max());
    }

    internal void Record(StudioProfile profile, TypingResult result, string material)
    {
        var progress = profile.TypingExamResults.Find(row => row.Mode == ProgressKey);
        if (progress == null)
        {
            progress = new TypingExamProgress { Mode = ProgressKey };
            profile.TypingExamResults.Add(progress);
        }
        progress.Attempts++;
        progress.Passed |= result.Qualified;
        if (!Timed) return;
        progress.BestCpm = Math.Max(History(profile, progress).Best, result.Qualified ? result.Speed : 0);
        progress.Last = Summary(result);
        progress.PreviousPhrases = progress.RecentPhrases;
        progress.RecentPhrases = string.Join(' ', Phrases(material));
    }
}

internal static class TypingExams
{
    private static IEnumerable<TypingExam> Course(string language)
    {
        string prefix = $"exam:{language.ToLowerInvariant()}-";
        int stage = 0;
        TypingExam Level(string id, string title, string description, int speed, int length, ExamMaterial material,
                         int legacyAccuracy = 0) =>
            new(prefix + id, language, ++stage, title, description, legacyAccuracy, speed, 5, length, material);

        for (int step = 0; step <= 6; step++)
        {
            int speed = 80 + 20 * step;
            int length = 300 + 50 * step;
            if (step % 2 == 0)
                yield return Level(step == 0 ? "letters" : $"short-{speed}", "Shorts",
                    "Слова из 2–5 строчных букв через пробел.", speed, length, ExamMaterial.Short, step == 0 ? 90 : 0);
            else
                yield return Level($"normal-{speed}", "Normal",
                    "Слова из 5–10 строчных букв через пробел.", speed, length, ExamMaterial.Normal);

            if (speed == 200) break;
            int capsSpeed = speed * 3 / 4;
            yield return Level($"caps-{capsSpeed}", "Заглавные буквы", "Начинайте каждое слово с заглавной буквы.",
                capsSpeed, length, ExamMaterial.Capitalized);

            switch (step)
            {
                case 2:
                    yield return Level("punctuation", "Буквы и пунктуация", "Сохраните знаки в репликах и перечислениях.",
                        80, length, ExamMaterial.Punctuation, 93);
                    break;
                case 3:
                    yield return Level("numbers", "Числа в тексте", "Наберите даты, время, диапазоны, номера и суммы.",
                        90, length, ExamMaterial.Numbers, 94);
                    break;
                case 4:
                    yield return Level("symbols", "Буквы и спецсимволы", "Наберите формулы и метки со скобками, процентами и другими знаками.",
                        100, length, ExamMaterial.Symbols, 95);
                    break;
            }
        }
    }

    private static readonly TypingExam[] All = [.. Course("RU"), .. Course("EN")];

    // Keep retired tasks available for old history, review tickets and replays only.
    private static readonly TypingExam[] Legacy =
    [
        new("exam:ru-words", "RU", 0, "Слова и регистр", "Наберите фразы и имена с заглавной буквы.", 92, 90, 7, 600, ExamMaterial.Phrases),
        new("exam:en-words", "EN", 0, "Слова и регистр", "Наберите фразы и имена с заглавной буквы.", 92, 90, 7, 600, ExamMaterial.Phrases),
        new("exam:ru-note", "RU", 0, "Рабочая заметка", "Наберите записку из двух строк, сохранив регистр, числа и оформление.", 96),
        new("exam:en-note", "EN", 0, "Рабочая заметка", "Перепечатайте две связанные строки с именами, числами и спецсимволами.", 96),
        new("exam:mixed-note", "RU+EN", 0, "Смена раскладки", "Переключайтесь между русским и английским при вводе имён файлов и рабочих сообщений.", 96)
    ];

    private static readonly Dictionary<string, TypingExam> ById = All.Concat(Legacy).Concat(DocumentExams.Catalog).ToDictionary(exam => exam.Id, StringComparer.Ordinal);

    internal static TypingExam Find(string mode) => mode == null ? null : ById.GetValueOrDefault(mode);

    internal static object Catalog(StudioProfile profile, bool practical = false) => (practical ? DocumentExams.Catalog : All).Select(exam =>
    {
        var progress = profile.TypingExamResults.Find(row => row.Mode == exam.ProgressKey);
        var (last, best) = exam.History(profile, progress);
        return new { exam.Id, language = exam.Language == "RU+EN" ? "RU" : exam.Language, practical, exam.Stage, exam.Title, exam.Description, requiredAccuracy = 0,
            exam.MinimumCpm, exam.ErrorLimit, exam.MinimumLength, exam.ExactLength, exam.ArtStage,
            lastCpm = last?.Cpm, bestCpm = best > 0 ? best : (int?)null, lastErrors = last?.Errors,
            lastPassed = last?.Passed, lastReason = last?.Reason, lastDone = last?.Done, lastTotal = last?.Total,
            supplemental = false, attempts = progress?.Attempts ?? 0, passed = progress?.Passed == true };
    }).ToArray();
}
