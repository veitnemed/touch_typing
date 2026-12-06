using System;
using System.Linq;

namespace TouchTypingStudio;

internal static class BilingualPractice
{
    internal const string Mode = "Bilingual", Title = "Смена раскладки";
    internal const string DigitsMode = "BilingualDigits", DigitsTitle = "RU / EN · цифры";
    internal const string SymbolsMode = "BilingualSymbols", SymbolsTitle = "RU / EN · спецсимволы";
    private const string LeftLetters = "qwertasdfgzxcvb", RightLetters = "yuiophjklnm";

    private static readonly (string En, string Ru)[] Words = [
        ("desk", "стол"), ("book", "книга"), ("window", "окно"), ("lamp", "лампа"), ("river", "река"),
        ("bridge", "мост"), ("shore", "берег"), ("path", "тропа"), ("key", "ключ"), ("lock", "замок"),
        ("box", "ящик"), ("shelf", "полка"), ("snow", "снег"), ("ice", "лёд"), ("boat", "лодка"),
        ("oar", "весло"), ("rope", "верёвка"), ("ticket", "билет"), ("map", "карта"), ("train", "поезд"),
        ("sail", "парус"), ("pencil", "карандаш"), ("brush", "кисть"), ("paint", "краска"), ("frame", "рама"),
        ("violin", "скрипка"), ("note", "нота"), ("choir", "хор"), ("voice", "голос"), ("song", "песня"),
        ("garden", "сад"), ("apple", "яблоко"), ("pear", "груша"), ("plum", "слива"), ("cherry", "вишня"),
        ("bread", "хлеб"), ("honey", "мёд"), ("pie", "пирог"), ("flour", "мука"), ("dough", "тесто"),
        ("paper", "бумага"), ("parcel", "посылка"), ("letter", "письмо"), ("stamp", "марка"), ("photo", "снимок"),
        ("shell", "ракушка"), ("storm", "буря"), ("rain", "дождь"), ("cloud", "облако"), ("wind", "ветер")
    ];

    internal static bool IsMode(string mode) => mode is Mode or DigitsMode or SymbolsMode;

    internal static Func<Random, string>[] Blocks(string mode, int level, string firstLayout)
    {
        string Pair(string en, string ru) => firstLayout == "RU" ? ru + " " + en : en + " " + ru;
        if (mode == DigitsMode) return DigitBlocks(level, Pair);
        if (mode == SymbolsMode) return SymbolBlocks(level, Pair);
        if (level == 0)
        {
            string Keys(Random r)
            {
                int length = r.Next(2, 5);
                bool firstLeft = r.Next(2) == 0;
                string en = string.Concat(Enumerable.Range(0, length).Select(i => {
                    var bank = (i % 2 == 0) == firstLeft ? LeftLetters : RightLetters;
                    return bank[r.Next(bank.Length)];
                }));
                return Pair(en, string.Concat(en.Select(c => TypingKeyboard.Hint(c, Layout.English).Cap.Russian)));
            }
            return [r => Keys(r) + " " + Keys(r)];
        }
        if (level == 1)
            return Words.Select(word => (Func<Random, string>)(r => {
                var other = Words[r.Next(Words.Length - 1)];
                if (other == word) other = Words[^1];
                return Pair(word.En, word.Ru) + " " + Pair(other.En, other.Ru);
            })).ToArray();
        return TypingPassageTheme.All.Select(scene => (Func<Random, string>)(r => {
            var line = scene.Instructions(r);
            int frame = r.Next(3);
            string ru = frame switch {
                0 => TypingPassageTheme.Capital(line[0]),
                1 => TypingPassageTheme.Capital(line[3]) + " " + line[0],
                _ => "Не забудь " + line[2] };
            string en = frame switch {
                0 => TypingPassageTheme.Capital(line[1]),
                1 => TypingPassageTheme.Capital(line[4]) + ", " + line[1],
                _ => "Remember to " + line[1] };
            return Pair(en + ".", ru + ".");
        })).ToArray();
    }

    private static Func<Random, string>[] DigitBlocks(int level, Func<string, string, string> pair)
    {
        if (level < 2)
            return Words.Select(word => (Func<Random, string>)(r => {
                int first = level == 0 ? r.Next(10) : r.Next(10, 1000);
                int second = level == 0 ? r.Next(10) : r.Next(10, 1000);
                return pair($"{word.En} {first}", $"{word.Ru} {first}") + " " + pair($"{second} left", $"{second} осталось");
            })).ToArray();
        return
        [
            r => { int n = r.Next(20, 900); string time = TypingPassageTheme.Clock(r);
                return pair($"Route {n} leaves at {time}.", $"Маршрут {n} отправится в {time}."); },
            r => { int n = r.Next(100, 999), room = r.Next(20, 299);
                return pair($"Booking {n} is for room {room}.", $"Бронь {n} оформлена на зал {room}."); },
            r => { string date = TypingPassageTheme.Date(r); int n = r.Next(2, 35);
                return pair($"By {date} we need {n} copies.", $"К {date} нужны копии в количестве {n} штук."); },
            r => { int shelf = r.Next(2, 20), box = r.Next(20, 899);
                return pair($"Put box {box} on shelf {shelf}.", $"Ящик {box} положи на полку {shelf}."); },
            r => { int n = r.Next(4, 99); string time = TypingPassageTheme.Clock(r);
                return pair($"Gate {n} closes at {time}.", $"Выход {n} закроется в {time}."); }
        ];
    }

    private static Func<Random, string>[] SymbolBlocks(int level, Func<string, string, string> pair)
    {
        if (level == 0)
            return Words.Select((word, i) => (Func<Random, string>)(r => (i % 3) switch {
                0 => pair($"[{word.En}]", $"№{r.Next(1, 10)} ({word.Ru})"),
                1 => pair($"{{{word.En}}}", $"{word.Ru}: {r.Next(1, 10)}%"),
                _ => pair($"#{word.En}!", $"\"{word.Ru}\"?")
            })).ToArray();
        return TypingPassageTheme.All.Select((scene, i) => (Func<Random, string>)(r => {
            int n = r.Next(12, 100);
            string topic = scene.Topic(true);
            if (level == 1)
                return (i % 3) switch {
                    0 => pair($"[{scene.Folder}_{n}]", $"№{n}: \"{topic}\""),
                    1 => pair($"{scene.Folder}/note-{n}.txt", $"(папка: {topic})"),
                    _ => pair($"@{scene.Folder} #{n}", $"{topic}: готово на {n}%")
                };
            return (i % 3) switch {
                0 => pair($"[{scene.Folder}] status = \"ready\";", $"Заявка №{n}: \"{topic}\" (готово)."),
                1 => pair($"Contact: {scene.Folder}@example.test", $"Тема: {topic}; номер: №{n}."),
                _ => pair($"{scene.Folder}/notes_{n}.txt -> [archive]", $"Перенос: \"{topic}\"; резерв +{n}%.")
            };
        })).ToArray();
    }
}
