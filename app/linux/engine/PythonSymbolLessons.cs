using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal static class PythonSymbolLessons
{
    private const string GroupTitle = "Спецсимволы Python";
    private static readonly string[][] Blocks =
    [
        ["()", "():", "(,)", "(.)", "(_)", "(\"\")", "\"_\"", "_._", ":_", "_ , _"],
        ["[]", "{}", "+=", "[]/[]", "{}+=[]", "[{}]", "{[]}", "[]{}", "{} / []", "/ +="],
        ["@", "**", "#", "@_", "#_", "@()", "**{}", "#[]", "@_.", "# \"_\""]
    ];
    private static readonly string[] Focus = ["() : , . _ \"", "[] += / {}", "() : , . _ \" [] += / {} @ * #"];

    internal static IEnumerable<TypingCurriculum.Entry> Entries()
    {
        for (int level = 0; level < Blocks.Length; level++)
        {
            int current = level;
            string id = "python-symbols-" + (current + 1);
            string title = "Уровень " + (current + 1);
            string focus = Focus[current];
            var random = new Random(1733 + current);
            var rounds = Enumerable.Range(0, 5).Select(round => Practice(random, current, round)).ToArray();
            var lesson = new Lesson(id, title, GroupTitle, "Набирашка", focus, Layout.English, rounds)
            {
                WholeRounds = true,
                PracticeRound = (rng, round) => Practice(rng, current, round)
            };
            yield return new(lesson, "python-symbols", GroupTitle, focus, 0, focus.Split(' '));
        }
    }

    private static string Practice(Random random, int level, int round)
    {
        string[] units = level == 2 ? Blocks.SelectMany(block => block).ToArray() : Blocks[level];
        return TypingWordBank.Text(TypingWordBank.Deal(units, random), random.Next(355, 410) + round * 16);
    }
}
