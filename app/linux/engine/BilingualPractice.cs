using System;
using System.Linq;

namespace TouchTypingStudio;

internal static class BilingualPractice
{
    internal const string Mode = "Bilingual", Title = "Смена раскладки";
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

    internal static Func<Random, string>[] Blocks(int level, string firstLayout)
    {
        string Pair(string en, string ru) => firstLayout == "RU" ? ru + " " + en : en + " " + ru;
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
}
