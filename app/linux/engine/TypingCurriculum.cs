using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TouchTypingStudio;

internal static class TypingCurriculum
{
    internal const string NumbersGroupTitle = "Цифры и символы";

    internal sealed record Entry(Lesson Lesson, string Group, string GroupTitle, string Specimen, int SourceLessonId, string[] KeyGroups);

    // Public workout numbers identify the original lessons. The offline material is
    // generated here from our own vocabulary and the keys named on each card.
    private sealed record Exercise(int Number, string Title, string Group, string Specimen,
        Func<Random, IEnumerable<string>> Tokens, bool KeyExercise = false,
        Func<Random, IEnumerable<string>> FreshTokens = null)
    {
        internal Layout Language => Number <= 24 ? Layout.Russian : Layout.English;
        internal string Id => "stamina-" + (Language == Layout.Russian ? "ru-" : "en-") + Number;
        internal string GroupTitle => Group switch
        {
            "basic" => "Базовые уроки",
            "words" => "Набираем слова",
            "punctuation" => "Знаки препинания",
            "numbers" => NumbersGroupTitle,
            "symbols" => "Остальные символы",
            _ => throw new InvalidOperationException("Неизвестная группа уроков.")
        };

        internal Lesson Generate(Random random)
        {
            return new Lesson(Id, Title, GroupTitle, "Курс печати", Specimen, Language,
                Enumerable.Range(0, 5).Select(i => Round(random, i)).ToArray()) { WholeRounds = true };
        }

        internal string Round(Random random, int index, bool fresh = false)
        {
            var text = new StringBuilder();
            int target = random.Next(356, 384) + index * 23;
            IEnumerable<string> tokens = fresh && FreshTokens != null ? FreshTokens(random) : Tokens(random);
            // Authored rounds are fixed for old progress and explicit round selection.
            // A new attempt keeps the same material but rearranges small practice
            // blocks so its beginning and hand transitions are not memorized.
            // In key lessons the warmup retains its gradual introduction; only
            // the following practice blocks rotate.
            if (fresh && FreshTokens == null) tokens = RotateBlocks(tokens, random);
            foreach (string token in tokens)
            {
                if (text.Length != 0) text.Append(' ');
                text.Append(token);
                if (text.Length >= target) break;
            }
            return text.ToString();
        }
    }

    private const string ShortRu = "мост лес ключ дом мох шум лён мел кит юла ёж щит ива кедр утро гусь рис след бухта шёлк рысь хлеб гром плот чаша чай зонт искра клён снег озеро ветер волна песок луч шар дуб";
    private const string ShortEn = "bay oak ash fern dune hill pond dusk reed elm ink jar kite leaf mint nest owl pine raft sage tide urn veil wick yarn zinc book bell clay dove fawn glow hive iris jazz lamp mist opal path quay";
    private const string LongRu = "обсерватория путешествие библиотекарь расписание акварель водопровод перекрёсток метеостанция промышленность подоконник теплоходный иллюстрация приключение земледелие фотография равновесие исследователь электричка оранжерея телескоп архитектура велосипедист гостеприимство вдохновение лаборатория экспедиция расстояние мастерская землетрясение зарисовка";
    private const string LongEn = "watercolor observatory landscape lighthouse curiosity blackberry porcelain courtyard adventure telescope navigation snowflake riverside parchment jellyfish evergreen discovery afternoon bookshelf carpenter mountain woodland instrument windmill direction wonderful librarian waterfall orchestra cloudless magnolia daylight";
    private const string NamesRu = "Лена Мария Пётр Анна Глеб Софья Кирилл Ольга Артём Елена Зоя Лев Тимур Яна Ирина Павел Борис Вера Алексей Алиса Ярослав Роман Наталья Юлия Вероника Екатерина Григорий Варвара";
    private const string NamesEn = "Ada Maya Robin Oliver June Felix Hazel Zoe Oscar Noah Nora Mira Lucy Rowan Iris Yasmin Theo Quinn Ruben Vera Sam Peter Eliza Hugo Milo Simon Clara Daisy Jasper Owen Anya Ezra";
    private const string AlphabetRu = "аист/арбуз берег/бумага волна/ветка гусь/груша дом/дорога ель/енот ёжик/ёлка жук/жасмин зебра/заяц игла/искра йод/йогурт ключ/клён лёд/лента море/маяк небо/нить окно/овёс подъезд/письмо рысь/река съезд/соль тень/тыква утро/укроп флаг/фонарь хлеб/холм цветок/цапля чаша/чайник шкаф/шёлк щётка/щука экран/эхо юла/юность яхта/ясень";
    private const string AlphabetEn = "acorn/amber birch/bell cedar/cloud drift/dawn elm/echo fern/flame grape/glass harbor/harp iris/ivory jar/jade kettle/kite larch/linen moss/maple nest/north oak/olive pearl/plum quarry/quill reed/river spruce/snow thyme/thorn urn/umber vine/velvet wave/willow xylophone/xylem yarn/yellow zinc/zebra";

    internal static IEnumerable<string> ReviewWords(bool english) =>
        (english ? $"{ShortEn} {LongEn} {AlphabetEn}" : $"{ShortRu} {LongRu} {AlphabetRu}").Split(' ', '/')
            .Concat(TypingWordBank.Words(english));

    private static readonly Exercise[] Catalog = [.. LayoutExercises(false), .. LayoutExercises(true)];
    // The four digit-only courses have identical keys in both keyboard layouts.
    internal static readonly Entry[] Entries = Catalog.Select(e => new Entry(
        e.Generate(new Random(e.Number is >= 33 and <= 36 ? e.Number - 24 : e.Number)),
        e.Group, e.GroupTitle, e.Specimen, e.Number, e.KeyExercise ? e.Specimen.Split(' ') : []))
        .Concat(NumberPhraseLessons.Entries()).Concat(PythonSymbolLessons.Entries()).Concat(ReadingCourse.Entries()).ToArray();
    private static readonly Dictionary<string, Lesson> ById = Entries.ToDictionary(e => e.Lesson.Id, e => e.Lesson);

    internal static Lesson Find(string id) => ById.GetValueOrDefault(id) ?? LegacyTypingCurriculum.Find(id);

    internal static bool IsSourceLesson(string id) => ById.ContainsKey(id);

    internal static Func<Random, int, string> PracticeFor(string id)
    {
        var source = Catalog.FirstOrDefault(e => e.Id == id);
        return source == null ? null : (random, round) => source.Round(random, round, fresh: true);
    }

    private static IEnumerable<Exercise> LayoutExercises(bool english)
    {
        string[] basics = english
            ? ["df jk", "as l;", "vb nm", "tg yh", "er ui", "qw op", "xc , .", "z ! ? /"]
            : ["ва ол", "фы дж", "ми ть", "еп нр", "ук гш", "чс бю", "йц щз", "я эхъ ё"];
        string[] marks = english ? [", . ; :", "( ) ' \"", "! ? - /"] : [". , ; :", "! ? \" -", @"( ) \ /"];
        string[] shifted = english ? ["% ^ & *", "# $ ( )", "! @ _ +"] : ["% : ? *", "№ ; ( )", "! \" _ +"];
        string[] numberRow = ["56 78", "34 90", "12 -="];
        string together = english ? "All together" : "Все вместе";

        int firstWord = english ? 49 : 21;
        string[][] letters = (english ? AlphabetEn : AlphabetRu).Split(' ').Select(set => set.Split('/')).ToArray();
        string[] shortWords = (english ? ShortEn : ShortRu).Split(' ');
        string[] longWords = (english ? LongEn : LongRu).Split(' ');
        string[] names = (english ? NamesEn : NamesRu).Split(' ');
        string[] allWords = [.. letters.SelectMany(pair => pair), .. shortWords, .. longWords,
            .. (english ? "as lad fall flask dad ask add glad mild"
                        : "вал лава овал вол дол долг сад зал мыло дым мир игра плов").Split(' ')];
        string alphabet = english ? TypingWordBank.EnglishAlphabet : TypingWordBank.RussianAlphabet;
        string[] freshShort = [.. shortWords, .. TypingWordBank.Words(english, 2, 5)];
        string[] freshLong = [.. longWords, .. TypingWordBank.Words(english, 8)];
        string[] freshNames = [.. names, .. TypingWordBank.Words(english, 3, 10)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..])];
        string[] freshAlphabet = [.. letters.SelectMany(pair => pair), .. TypingWordBank.Words(english, 3, 8)];
        string[] freshAll = [.. allWords, .. freshAlphabet];

        int firstBasic = english ? 25 : 1;
        string learned = "";
        for (int i = 0; i < basics.Length; i++)
        {
            string keys = basics[i].Replace(" ", "");
            learned += keys;
            string available = learned;
            string[] familiarWords = allWords.Where(word => word.All(available.Contains)).Distinct().ToArray();
            string[] freshFamiliar = freshAll.Where(word => word.All(available.Contains)).Distinct().ToArray();
            yield return new(firstBasic + i, basics[i], "basic", basics[i],
                random => Warmup(keys, random).Concat(ReviewKeys(available, familiarWords, random)),
                KeyExercise: true,
                FreshTokens: random => VariedWarmup(keys, random).Concat(
                    RotateBlocks(ReviewKeys(available, freshFamiliar, random, fresh: true), random)));
        }

        yield return new(firstWord, english ? "Alphabet" : "Слова А-Я", "words",
            english ? "acorn · birch · cedar" : "аист · берег · волна", random => Alphabet(letters, random),
            FreshTokens: random => TypingWordBank.CoveredTokens(freshAlphabet, alphabet, random));
        yield return Words(firstWord + 1, english ? "Short words" : "Короткие слова", shortWords, freshShort, alphabet);
        yield return Words(firstWord + 2, english ? "Long words" : "Длинные слова", longWords, freshLong, alphabet);
        yield return Words(firstWord + 3, english ? "Capital letters" : "Прописные буквы", names, freshNames, alphabet);

        int firstPunctuation = english ? 45 : 17;
        for (int i = 0; i <= marks.Length; i++)
        {
            string symbols = i == marks.Length ? string.Join(' ', marks) : marks[i];
            yield return MarkLesson(firstPunctuation + i, i == marks.Length ? together : marks[i],
                "punctuation", symbols, shortWords, i == marks.Length, freshShort);
        }

        int firstNumber = english ? 33 : 9;
        string digits = "";
        for (int i = 0; i < numberRow.Length; i++)
        {
            string keys = numberRow[i].Replace(" ", "");
            digits += keys;
            string available = digits;
            yield return new(firstNumber + i, numberRow[i], "numbers", numberRow[i],
                random => Warmup(keys, random).Concat(KeyGroups(available, random)),
                KeyExercise: true,
                FreshTokens: random => VariedWarmup(keys, random).Concat(
                    RotateBlocks(KeyGroups(available, random), random)));
        }
        string[] numbers = Enumerable.Range(1, 99).Select(n => n.ToString("00", CultureInfo.InvariantCulture)).ToArray();
        yield return new(firstNumber + 3, english ? "Numbers 1 - 99" : "Числа 1 - 99", "numbers", "01 · 42 · 99",
            random => Shuffled(numbers, random).Take(numbers.Length));
        for (int i = 0; i < shifted.Length; i++)
            yield return MarkLesson(firstNumber + 4 + i, shifted[i], "numbers", shifted[i], numbers);
        yield return MarkLesson(firstNumber + 7, together, "numbers", string.Join(' ', numberRow.Concat(shifted)),
            [.. numbers, .. shortWords], true, [.. numbers, .. freshShort]);

        if (english)
        {
            string[] extra = [@"` [ ] \", "~ { } |", "~ < >"];
            for (int i = 0; i < extra.Length; i++)
                yield return MarkLesson(41 + i, extra[i], "symbols", extra[i], shortWords, freshWords: freshShort);
            yield return MarkLesson(44, together, "symbols", string.Join(' ', extra), shortWords, true, freshShort);
        }
    }

    private static Exercise Words(int number, string title, string[] words, string[] freshWords, string alphabet) =>
        new(number, title, "words", string.Join(" · ", words.Take(3)), random => TypingWordBank.CoveredTokens(freshWords, alphabet, random),
            FreshTokens: random => TypingWordBank.CoveredTokens(freshWords, alphabet, random));

    private static Exercise MarkLesson(int number, string title, string group, string symbols, string[] words,
        bool recap = false, string[] freshWords = null)
    {
        string keys = symbols.Replace(" ", "");
        return new(number, title, group, symbols, random => recap ? Phrases(words, keys, random)
            : Warmup(keys, random).Concat(Phrases(words, keys, random)), KeyExercise: !recap,
            FreshTokens: random => recap ? Phrases(freshWords ?? words, keys, random, fresh: true) :
                VariedWarmup(keys, random).Concat(RotateBlocks(Phrases(freshWords ?? words, keys, random, fresh: true), random)));
    }

    private static IEnumerable<string> RotateBlocks(IEnumerable<string> tokens, Random random)
    {
        using var source = tokens.GetEnumerator();
        while (true)
        {
            var blocks = new List<string[]>(4);
            for (int block = 0; block < 4; block++)
            {
                var part = new List<string>(5);
                for (int unit = 0; unit < 5 && source.MoveNext(); unit++) part.Add(source.Current);
                if (part.Count > 0) blocks.Add(part.ToArray());
            }
            if (blocks.Count == 0) yield break;
            var shuffled = blocks.ToArray();
            random.Shuffle(shuffled);
            foreach (var part in shuffled)
                foreach (string token in part) yield return token;
        }
    }

    private static IEnumerable<T> Shuffled<T>(T[] items, Random random)
    {
        var bag = (T[])items.Clone();
        while (true)
        {
            random.Shuffle(bag);
            foreach (T item in bag) yield return item;
        }
    }

    private static IEnumerable<string> KeyGroups(string keys, Random random)
    {
        using var stream = Shuffled(keys.Distinct().ToArray(), random).GetEnumerator();
        while (true)
        {
            var group = new char[random.Next(2, 6)];
            for (int i = 0; i < group.Length; i++)
            {
                stream.MoveNext();
                group[i] = stream.Current;
            }
            yield return new string(group);
        }
    }

    // Begin on two positions, alternate hands, then introduce each remaining
    // position. Later groups also exercise transitions through earlier keys.
    private static IEnumerable<string> Warmup(string keys, Random random)
    {
        char left = keys[0], right = keys[keys.Length / 2];
        yield return new string(left, 3) + new string(right, 3);
        yield return $"{left}{left}{right}{left}{right}";
        yield return $"{right}{left}{left}{right}{right}";
        yield return $"{left}{right}{left}{right}{left}";
        yield return $"{right}{left}{right}{left}{right}";
        string active = $"{left}{right}";
        foreach (char key in keys.Where(k => !active.Contains(k)))
        {
            active += key;
            yield return new string(key, 3) + new string(right, 2);
            foreach (string group in KeyGroups(active, random).Take(6)) yield return group;
            right = key;
        }
        foreach (string group in KeyGroups(keys, random).Take(6)) yield return group;
    }

    private static IEnumerable<string> VariedWarmup(string keys, Random random)
    {
        char left = keys[0], right = keys[keys.Length / 2];
        string[] anchors = [
            $"{left}{left}{right}{right}", $"{right}{right}{left}{left}",
            $"{left}{right}{left}{right}", $"{right}{left}{right}{left}",
            $"{left}{left}{right}{left}{right}"
        ];
        random.Shuffle(anchors);
        foreach (string anchor in anchors) yield return anchor;
        string active = $"{left}{right}";
        foreach (char key in keys.Where(k => !active.Contains(k)))
        {
            active += key;
            yield return new string(key, 3) + right + left;
            string[] bridges = [
                $"{left}{key}{right}{key}", $"{key}{right}{key}{left}",
                $"{right}{key}{left}{key}"
            ];
            random.Shuffle(bridges);
            foreach (string bridge in bridges) yield return bridge;
            foreach (string group in KeyGroups(active, random).Take(4)) yield return group;
            right = key;
        }
        foreach (string group in KeyGroups(keys, random).Take(8)) yield return group;
    }

    private static IEnumerable<string> ReviewKeys(string keys, string[] words, Random random, bool fresh = false)
    {
        int nextWord = 0;
        using var deck = fresh ? TypingWordBank.Deal(words, random).GetEnumerator() : null;
        foreach (string group in KeyGroups(keys, random))
        {
            yield return group;
            if (words.Length > 0 && ++nextWord == 2)
            {
                nextWord = 0;
                if (deck == null) yield return words[random.Next(words.Length)];
                else
                {
                    deck.MoveNext();
                    yield return deck.Current;
                }
            }
        }
    }

    private static IEnumerable<string> Alphabet(string[][] letters, Random random)
    {
        foreach (var words in Shuffled(letters, random))
            yield return words[random.Next(words.Length)];
    }

    private static IEnumerable<string> Phrases(string[] words, string marks, Random random, bool fresh = false)
    {
        using var deck = fresh ? TypingWordBank.Deal(words, random).GetEnumerator() : null;
        string NextWord()
        {
            if (deck == null) return words[random.Next(words.Length)];
            deck.MoveNext();
            return deck.Current;
        }
        foreach (char mark in Shuffled(marks.ToCharArray(), random))
        {
            string word = NextWord();
            switch (mark)
            {
                case '(': case ')': yield return "(" + word + ")"; break;
                case '[': case ']': yield return "[" + word + "]"; break;
                case '{': case '}': yield return "{" + word + "}"; break;
                case '<': case '>': yield return "<" + word + ">"; break;
                case '"': yield return "\"" + word + "\""; break;
                case '\'': yield return "'" + word + "'"; break;
                case '-': case '/': case '\\': yield return word + mark + NextWord(); break;
                default: yield return word + mark; break;
            }
        }
    }
}
