using System;
using System.Linq;
using System.Text;

namespace TouchTypingStudio;

internal enum ExamMaterial { Note, Short, Normal, Capitalized, Phrases, Punctuation, Numbers, Symbols, Story, Log, MixedReport, PythonFile }

internal static partial class TypingExamMaterial
{
    internal static string Draw(Random random, ExamMaterial material, bool russian, int length) => material switch
    {
        ExamMaterial.Short => ExamWords(random, russian, length, 2, 5),
        ExamMaterial.Normal => ExamWords(random, russian, length, 5, 10),
        ExamMaterial.Capitalized => ExamWords(random, russian, length, 2, 10, capitalized: true),
        ExamMaterial.Phrases => DrawNotes(random, russian, length, [CapitalizedNotes]),
        ExamMaterial.Punctuation => DrawNotes(random, russian, length, PunctuationNotes),
        ExamMaterial.Numbers => DrawNotes(random, russian, length, NumberNotes, FillNumbers),
        ExamMaterial.Symbols => DrawNotes(random, russian, length, SymbolNotes, FillSymbols),
        ExamMaterial.Story or ExamMaterial.Log or ExamMaterial.MixedReport or ExamMaterial.PythonFile
            => DocumentExams.Draw(material, russian, random),
        _ => throw new ArgumentOutOfRangeException(nameof(material))
    };

    private readonly record struct ExamNote(string Russian, string English);

    private static string DrawNotes(Random random, bool russian, int minimumLength, ExamNote[][] bank,
        Func<Random, bool, string, string> fill = null)
    {
        var groups = bank.Select(group => group.ToArray()).ToArray();
        random.Shuffle(groups);
        foreach (var group in groups) random.Shuffle(group);

        // Take one note from each group before returning to a skill. Keep notes whole
        // so the last exercise still has its context and all its practice characters.
        var text = new StringBuilder(minimumLength);
        int longestGroup = groups.Max(group => group.Length);
        for (int round = 0; text.Length < minimumLength; round++)
        {
            int index = round % longestGroup;
            if (round > 0 && index == 0)
                foreach (var group in groups) random.Shuffle(group);

            foreach (var group in groups)
            {
                if (index >= group.Length) continue;
                if (text.Length > 0) text.Append(' ');
                var note = group[index];
                string sample = russian ? note.Russian : note.English;
                text.Append(fill == null ? sample : fill(random, russian, sample));
                if (round > 0 && text.Length >= minimumLength) break;
            }
        }
        return text.ToString();
    }

    private static string ExamWords(Random random, bool russian, int length, int min, int max, bool capitalized = false)
    {
        var bank = TypingWordBank.Words(!russian, min, max);
        var alphabet = russian ? TypingWordBank.RussianAlphabet : TypingWordBank.EnglishAlphabet;
        var text = new StringBuilder(length);
        foreach (string word in TypingWordBank.CoveredTokens(bank, alphabet, random))
        {
            // Reserve enough room for at least one more whole word and its space.
            // Each bank covers every length in its range, including the final fit.
            int remaining = length - text.Length - (text.Length == 0 ? 0 : 1) - word.Length;
            if (remaining != 0 && remaining < min + 1) continue;
            if (text.Length > 0) text.Append(' ');
            text.Append(capitalized ? TypingPassageTheme.Capital(word) : word);
            if (remaining == 0) return text.ToString();
        }
        throw new InvalidOperationException("Недостаточно слов для заданной длины экзамена.");
    }
}
