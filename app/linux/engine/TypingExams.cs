using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record TypingExam(string Id, string Language, int Stage, string Title,
    string Description, int RequiredAccuracy, int MinimumCpm = 0, int ErrorLimit = 0)
{
    internal const int MinimumLength = 600;
    internal bool Timed => MinimumCpm != 0;

    internal string Draw(Random random)
    {
        string first = TypingMaterial.Exam(random, Stage, Language);
        if (!Timed) return first;
        var target = new System.Text.StringBuilder(first);
        while (target.Length < MinimumLength)
            target.Append(' ').Append(TypingMaterial.Exam(random, Stage, Language));
        return target.ToString();
    }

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
        new("exam:ru-letters", "RU", 1, "Буквы", "Наберите группы строчных букв со всех трёх рядов, включая ё и ъ.", 90, 75, 7),
        new("exam:ru-words", "RU", 2, "Слова и регистр", "Чередуйте обычные слова и имена с заглавной буквы.", 92, 90, 7),
        new("exam:ru-punctuation", "RU", 3, "Буквы и пунктуация", "Сохраните запятые, кавычки и знаки в конце реплик.", 93, 110, 5),
        new("exam:ru-numbers", "RU", 4, "Числа в тексте", "Перепечатайте время, даты, стоимость и номера заказов.", 94, 130, 5),
        new("exam:ru-symbols", "RU", 5, "Буквы и спецсимволы", "Проверьте набор скобок, процентов, знака номера и арифметических выражений.", 95, 150, 3),
        new("exam:ru-note", "RU", 6, "Рабочая заметка", "Наберите записку из двух строк, сохранив регистр, числа и оформление.", 96),
        new("exam:en-letters", "EN", 1, "Буквы", "Наберите группы строчных букв со всех трёх рядов, включая q, x и z.", 90, 75, 7),
        new("exam:en-words", "EN", 2, "Слова и регистр", "Наберите короткие английские фразы с именами и заглавными буквами.", 92, 90, 7),
        new("exam:en-punctuation", "EN", 3, "Буквы и пунктуация", "Сохраните кавычки, запятые и апострофы в коротком диалоге.", 93, 110, 5),
        new("exam:en-numbers", "EN", 4, "Числа в тексте", "Перепечатайте даты, время, номера и цены внутри предложений.", 94, 130, 5),
        new("exam:en-symbols", "EN", 5, "Буквы и спецсимволы", "Наберите короткие рабочие записи с адресом, скобками и операторами.", 95, 150, 3),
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
            attempts = progress?.Attempts ?? 0, passed = progress?.Passed == true };
    }).ToArray();
}
