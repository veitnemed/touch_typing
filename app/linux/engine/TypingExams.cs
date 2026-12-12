using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TouchTypingStudio;

internal sealed record TypingExam(string Id, string Language, int Stage, string Title,
    string Description, int RequiredAccuracy, int MinimumCpm = 0, int ErrorLimit = 0,
    TypingExamWordSet WordSet = TypingExamWordSet.None)
{
    internal const int MinimumLength = 600;
    internal bool Timed => MinimumCpm != 0;

    internal string Draw(Random random) => Timed
        ? TypingExamMaterial.Draw(random, Stage, Language == "RU", MinimumLength, WordSet)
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
        var progress = profile.TypingExamResults.Find(row => row.Mode == Id);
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
            r.ExamTargetLength > 0 && (r.Qualified || r.ExamFailed)).ToArray();
        return (history.Length == 0 ? null : Summary(history[^1]),
            history.Where(r => r.Qualified).Select(r => r.Speed).DefaultIfEmpty().Max());
    }

    internal void Record(StudioProfile profile, TypingResult result, string material)
    {
        var progress = profile.TypingExamResults.Find(row => row.Mode == Id);
        if (progress == null)
        {
            progress = new TypingExamProgress { Mode = Id };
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
    private static readonly TypingExam[] All =
    [
        new("exam:ru-letters", "RU", 1, "Короткие слова", "Наберите слова из 2–5 строчных букв через пробел.", 90, 75, 7),
        new("exam:ru-words", "RU", 2, "Слова и регистр", "Наберите фразы и имена с заглавной буквы. Знаков препинания пока нет.", 92, 90, 7),
        new("exam:ru-punctuation", "RU", 3, "Буквы и пунктуация", "Сохраните знаки в репликах, перечислениях и коротких заметках.", 93, 110, 5),
        new("exam:ru-numbers", "RU", 4, "Числа в тексте", "Перепечатайте даты, время, диапазоны, номера и суммы внутри сообщений.", 94, 130, 5),
        new("exam:ru-symbols", "RU", 5, "Буквы и спецсимволы", "Наберите формулы, метки и рабочие записи со скобками, процентами и знаком номера.", 95, 150, 3),
        new("exam:ru-short-120", "RU", 6, "Короткие слова · 120", "Наберите короткие строчные слова из 2–5 букв.", 0, 120, 5, TypingExamWordSet.Short),
        new("exam:ru-caps-120", "RU", 7, "Заглавные буквы · 120", "Начинайте каждое слово с заглавной буквы.", 0, 120, 5, TypingExamWordSet.Capitalized),
        new("exam:ru-note", "RU", 6, "Рабочая заметка", "Наберите записку из двух строк, сохранив регистр, числа и оформление.", 96),
        new("exam:en-letters", "EN", 1, "Короткие слова", "Наберите слова из 2–5 строчных букв через пробел.", 90, 75, 7),
        new("exam:en-words", "EN", 2, "Слова и регистр", "Наберите фразы и имена с заглавной буквы. Знаков препинания пока нет.", 92, 90, 7),
        new("exam:en-punctuation", "EN", 3, "Буквы и пунктуация", "Сохраните апострофы и другие знаки в репликах, перечислениях и заметках.", 93, 110, 5),
        new("exam:en-numbers", "EN", 4, "Числа в тексте", "Перепечатайте даты, время, диапазоны, номера и суммы внутри сообщений.", 94, 130, 5),
        new("exam:en-symbols", "EN", 5, "Буквы и спецсимволы", "Наберите формулы, метки и рабочие записи с адресами, скобками и операторами.", 95, 150, 3),
        new("exam:en-short-120", "EN", 6, "Короткие слова · 120", "Наберите короткие строчные слова из 2–5 букв.", 0, 120, 5, TypingExamWordSet.Short),
        new("exam:en-caps-120", "EN", 7, "Заглавные буквы · 120", "Начинайте каждое слово с заглавной буквы.", 0, 120, 5, TypingExamWordSet.Capitalized),
        new("exam:en-note", "EN", 6, "Рабочая заметка", "Перепечатайте две связанные строки с именами, числами и спецсимволами.", 96),
        new("exam:mixed-note", "RU+EN", 6, "Смена раскладки", "Переключайтесь между русским и английским при вводе имён файлов и рабочих сообщений.", 96)
    ];

    private static readonly Dictionary<string, TypingExam> ById = All.ToDictionary(exam => exam.Id, StringComparer.Ordinal);

    internal static TypingExam Find(string mode) => mode == null ? null : ById.GetValueOrDefault(mode);

    internal static object Catalog(StudioProfile profile) => All.Where(exam => exam.Timed).Select(exam =>
    {
        var progress = profile.TypingExamResults.Find(row => row.Mode == exam.Id);
        var (last, best) = exam.History(profile, progress);
        return new { exam.Id, exam.Language, exam.Stage, exam.Title, exam.Description, requiredAccuracy = 0,
            exam.MinimumCpm, exam.ErrorLimit, minimumLength = TypingExam.MinimumLength,
            lastCpm = last?.Cpm, bestCpm = best > 0 ? best : (int?)null, lastErrors = last?.Errors,
            lastPassed = last?.Passed, lastReason = last?.Reason, lastDone = last?.Done, lastTotal = last?.Total,
            supplemental = exam.WordSet != TypingExamWordSet.None, attempts = progress?.Attempts ?? 0, passed = progress?.Passed == true };
    }).ToArray();
}
