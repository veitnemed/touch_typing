using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace TouchTypingStudio;

internal static class TypingDictionaries
{
    private const int MaxBytes = 128 * 1024;
    private const int MinWords = 5;
    private const int MaxWords = 1200;
    private const int MinWordLength = 2;
    private const int MaxWordLength = 24;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    internal static string CheckLayout(string layout) => layout is "RU" or "EN" ? layout :
        throw new ArgumentException("Выберите язык словаря: RU или EN.");

    private static bool IsLetter(char letter, string layout) => layout == "RU"
        ? letter is >= 'а' and <= 'я' or 'ё'
        : letter is >= 'a' and <= 'z';

    internal static string[] Parse(string content, string layout)
    {
        CheckLayout(layout);
        try
        {
            if (content.Length > MaxBytes || Utf8.GetByteCount(content) > MaxBytes)
                throw new ArgumentException("Словарь должен занимать не больше 128 КБ.");
        }
        catch (EncoderFallbackException)
        {
            throw new ArgumentException("Сохраните словарь как текстовый файл в кодировке UTF-8.");
        }

        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (string token in content.TrimStart('\uFEFF').Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
        {
            string word = token.Normalize(NormalizationForm.FormC).ToLowerInvariant();
            if (word.Length is < MinWordLength or > MaxWordLength || !word.All(letter => IsLetter(letter, layout)))
                throw new ArgumentException($"Словарь {layout} должен содержать слова из {MinWordLength}–{MaxWordLength} букв выбранной раскладки. Разделяйте слова пробелами или переносами строк.");
            words.Add(word);
            if (words.Count > MaxWords)
                throw new ArgumentException($"Добавьте не больше {MaxWords} разных слов в один словарь.");
        }
        if (words.Count < MinWords)
            throw new ArgumentException($"Добавьте хотя бы {MinWords} разных слов.");
        return words.Order(StringComparer.Ordinal).ToArray();
    }

    internal static void Set(StudioProfile profile, string layout, string[] words)
    {
        string content = words == null ? null : string.Join('\n', words);
        if (CheckLayout(layout) == "RU") profile.TypingDictionaryRussian = content;
        else profile.TypingDictionaryEnglish = content;
    }

    private static string[] Words(StudioProfile profile, string layout)
    {
        string content = layout == "RU" ? profile.TypingDictionaryRussian : profile.TypingDictionaryEnglish;
        if (string.IsNullOrEmpty(content)) return [];
        try { return Parse(content, layout); }
        catch (ArgumentException) { return []; } // A damaged optional entry leaves the bundled dictionary available.
    }

    internal static IReadOnlyDictionary<string, string[]> ExtraWords(StudioProfile profile) =>
        new Dictionary<string, string[]>(StringComparer.Ordinal) { ["RU"] = Words(profile, "RU"), ["EN"] = Words(profile, "EN") };

    internal static object Status(StudioProfile profile) => new
    {
        maxBytes = MaxBytes, minWords = MinWords, maxWords = MaxWords,
        minWordLength = MinWordLength, maxWordLength = MaxWordLength,
        dictionaries = ExtraWords(profile).Select(item => new { layout = item.Key, customWords = item.Value.Length }).ToArray()
    };
}

internal sealed partial class PracticeService
{
    private object DictionaryComponents(string command, JsonElement message)
    {
        if (command == "typing-dictionaries") profile = store.Read();
        else
        {
            string language = TypingDictionaries.CheckLayout(Text(message, "layout"));
            string[] words = command == "typing-dictionary-install"
                ? TypingDictionaries.Parse(Text(message, "content"), language)
                : null;
            Save(current => TypingDictionaries.Set(current, language, words));
        }
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        return TypingDictionaries.Status(profile);
    }
}
