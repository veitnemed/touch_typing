using System;
using System.Linq;
using System.Text;

namespace TouchTypingStudio;

internal enum TypingExamWordSet { None, Short, Capitalized }

internal static partial class TypingExamMaterial
{
    internal static string Draw(Random random, int stage, bool russian, int minimumLength,
        TypingExamWordSet wordSet = TypingExamWordSet.None)
    {
        if (stage == 1 || wordSet == TypingExamWordSet.Short) return ExamWords(random, russian, minimumLength);
        if (wordSet == TypingExamWordSet.Capitalized) return ExamWords(random, russian, minimumLength, capitalized: true);

        return stage switch
        {
            2 => DrawNotes(random, russian, minimumLength, [CapitalizedNotes]),
            3 => DrawNotes(random, russian, minimumLength, PunctuationNotes),
            4 => DrawNotes(random, russian, minimumLength, NumberNotes, FillNumbers),
            _ => DrawNotes(random, russian, minimumLength, SymbolNotes, FillSymbols)
        };
    }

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
                if (text.Length >= minimumLength) break;
            }
        }
        return text.ToString();
    }

    private static string ExamWords(Random random, bool russian, int minimumLength, bool capitalized = false)
    {
        var bank = TypingWordBank.Words(!russian, 2, capitalized ? 10 : 5);
        var alphabet = russian ? TypingWordBank.RussianAlphabet : TypingWordBank.EnglishAlphabet;
        var words = TypingWordBank.CoveredTokens(bank, alphabet, random);
        return TypingWordBank.Text(capitalized ? words.Select(word => TypingPassageTheme.Capital(word)) : words, minimumLength);
    }
}
