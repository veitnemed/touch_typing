using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record NavigationCue(string First, string Second, int Row, int Column,
    string GoalFirst, string GoalSecond, string Instruction)
{
    internal bool Valid => First != null && Second != null && GoalFirst != null && GoalSecond != null &&
        First.Length <= 24 && Second.Length <= 24 && GoalFirst.Length <= 24 && GoalSecond.Length <= 24 &&
        Row is 0 or 1 && Column >= 0 && Column <= (Row == 0 ? First.Length : Second.Length) &&
        Instruction is { Length: > 0 and <= 100 };
}

internal static class NavigationPractice
{
    internal const string WordsMode = "ShortsArrows", EditMode = "ShortsNavigation";
    internal static bool IsMode(string mode) => mode is WordsMode or EditMode;
    private static readonly string[] Arrows = ["Left", "Down", "Up", "Right"];

    internal static List<TypingAtom> Generate(string mode, string layout, int level, int goal, Random random)
    {
        goal = Math.Max(360, goal);
        bool english = layout != "RU";
        var pool = TypingWordBank.Words(english, 2 + level, 3 + level).ToArray();
        if (pool.Length == 0) throw new InvalidOperationException("Не найдены короткие слова.");
        var atoms = new List<TypingAtom>();
        var arrows = (string[])Arrows.Clone();
        int index = 0, used = 0;
        random.Shuffle(pool);
        string NextWord()
        {
            if (index == pool.Length) { random.Shuffle(pool); index = 0; }
            return pool[index++];
        }
        while (atoms.Count < goal)
        {
            var block = new List<TypingAtom>();
            if (mode == WordsMode)
            {
                if (used % 4 == 0) random.Shuffle(arrows);
                foreach (char ch in NextWord()) block.Add(new("text", ch.ToString(), layout));
                block.Add(new("command", arrows[used++ % 4], layout));
            }
            else
            {
                string[] desired = [NextWord(), NextWord()];
                int targetRow = used % 2, targetColumn = random.Next(desired[targetRow].Length);
                string[] buffer = (string[])desired.Clone();
                string letters = english ? TypingWordBank.EnglishAlphabet : TypingWordBank.RussianAlphabet;
                char wrong;
                do { wrong = letters[random.Next(letters.Length)]; } while (wrong == desired[targetRow][targetColumn]);
                buffer[targetRow] = buffer[targetRow][..targetColumn] + wrong + buffer[targetRow][(targetColumn + 1)..];
                // Alternate the source row and side; all four arrows are exercised.
                int row = 1 - targetRow;
                int col = used % 4 < 2 ? 0 : buffer[row].Length;
                used++;
                void Add(string kind, string value, string instruction) => block.Add(new(kind, value, layout,
                    new NavigationCue(buffer[0], buffer[1], row, col, desired[0], desired[1], instruction)));
                Add("command", row < targetRow ? "Down" : "Up", "Перейдите на строку с ошибкой");
                row = targetRow; col = Math.Min(col, buffer[row].Length);
                int destination = targetColumn + 1;
                while (col != destination)
                {
                    bool right = col < destination;
                    Add("command", right ? "Right" : "Left", "Подведите курсор сразу после неверной буквы");
                    col += right ? 1 : -1;
                }
                Add("command", "Backspace", "Удалите неверную букву");
                buffer[row] = buffer[row].Remove(col - 1, 1); col--;
                Add("text", desired[row][targetColumn].ToString(), "Введите правильную букву");
            }
            // Never end a cycle halfway through a word or an editing task.
            if (atoms.Count + block.Count > goal && atoms.Count > 0) break;
            atoms.AddRange(block);
        }
        return atoms;
    }
}
