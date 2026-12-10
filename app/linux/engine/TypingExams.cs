using System;
using System.Collections.Generic;
using System.Linq;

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

    internal void Record(StudioProfile profile, bool passed)
    {
        var progress = profile.TypingExamResults.Find(row => row.Mode == Id);
        if (progress == null)
        {
            progress = new TypingExamProgress { Mode = Id };
            profile.TypingExamResults.Add(progress);
        }
        progress.Attempts++;
        progress.Passed |= passed;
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
        return new { exam.Id, exam.Language, exam.Stage, exam.Title, exam.Description, requiredAccuracy = 0,
            exam.MinimumCpm, exam.ErrorLimit, minimumLength = TypingExam.MinimumLength,
            supplemental = exam.WordSet != TypingExamWordSet.None, attempts = progress?.Attempts ?? 0, passed = progress?.Passed == true };
    }).ToArray();
}
