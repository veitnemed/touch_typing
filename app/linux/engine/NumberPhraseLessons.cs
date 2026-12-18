using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal static class NumberPhraseLessons
{
    // One whole phrase is the shuffle unit. In every round the numbers grow
    // from one to three digits; no word/number/word transition is cut off.
    private static readonly string[][] Russian =
    [
        ["взял 1 зонт", "сорвал 2 груши", "купил 3 дыни", "съел 4 сливы", "нашёл 5 монет", "ждал 6 минут", "унёс 7 книг", "сделал 8 шагов", "срезал 9 роз"],
        ["прошёл 10 км", "собрал 21 гриб", "набрал 32 очка", "весит 43 кг", "ждал 54 мин", "нашёл 65 писем", "залил 76 мл", "сдал 87 анкет", "цена 98 руб", "ещё 19 дней", "взял 24 г", "полил 30 кустов"],
        ["цена 130 руб", "пробег 241 км", "весит 352 г", "отмерил 463 мл", "рейс 574 прибыл", "отдал 685 руб", "груз 796 кг", "проехал 817 м", "заказ 928 готов", "улов 109 кг", "рост 172 см", "номер 605 занят"]
    ];

    private static readonly string[][] English =
    [
        ["took 1 pen", "saw 2 cats", "fed 3 hens", "lost 4 keys", "wait 5 min", "pack 6 cups", "read 7 lines", "saw 8 birds", "cut 9 plums"],
        ["sent 10 cards", "saw 21 birds", "read 32 pages", "weighs 43 kg", "wait 54 min", "sold 65 buns", "pour 76 ml", "gain 87 points", "cost 98 euros", "keep 19 coins", "take 24 g", "walk 30 km"],
        ["cost 130 euros", "trip 241 km", "weighs 352 g", "pour 463 ml", "train 574 left", "paid 685 euros", "load 796 kg", "walk 817 m", "order 928 ready", "take 109 steps", "room 172 ready", "box 605 open"]
    ];

    internal static IEnumerable<TypingCurriculum.Entry> Entries()
    {
        foreach (bool russian in new[] { true, false })
        {
            string id = russian ? "number-phrases-ru" : "number-phrases-en";
            string title = russian ? "Числа + короткие слова" : "Numbers + short words";
            string skill = russian ? "Цифры верхнего ряда → буквы" : "Top-row digits → letters";
            string example = russian ? "купил 3 дыни · весит 43 кг · цена 130 руб" : "fed 3 hens · weighs 43 kg · cost 130 euros";
            var bands = russian ? Russian : English;
            var random = new Random(russian ? 3_413 : 3_419);
            var rounds = Enumerable.Range(0, 5).Select(_ => Round(bands, random)).ToArray();
            var lesson = new Lesson(id, title, skill, "Набирашка", example,
                russian ? Layout.Russian : Layout.English, rounds)
            {
                WholeRounds = true,
                PracticeRound = (rng, _) => Round(bands, rng)
            };
            yield return new(lesson, "numbers", TypingCurriculum.NumbersGroupTitle, example, 0, []);
        }
    }

    private static string Round(string[][] bands, Random random) =>
        string.Join(' ', bands.SelectMany(phrases => TypingWordBank.Deal(phrases, random).Take(phrases.Length)));
}
