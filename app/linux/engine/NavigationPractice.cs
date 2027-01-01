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
    internal const string FlowMode = "NavigationFlow", FlowTitle = "Навигация в тексте";
    internal const string SelectionMode = "NavigationSelection";
    internal static bool IsDocument(string mode) => mode is FlowMode or SelectionMode;
    internal static bool IsMode(string mode) => mode is WordsMode or EditMode || IsDocument(mode);
    private static readonly string[] Motions = ["Left", "Down", "Up", "Right", "Home", "End"];
    private static readonly Dictionary<string, KeyChord> Chords = Motions
        .SelectMany(key => new[] { new KeyChord([], key), new KeyChord(["Shift"], key) })
        .ToDictionary(chord => chord.Label, StringComparer.Ordinal);

    internal static string Direction(string key) => key switch
    {
        "J" => "Left", "K" => "Down", "I" => "Up", "L" => "Right",
        "U" => "Home", "O" => "End", _ => null
    };
    internal static bool IsMotion(string key) => Array.IndexOf(Motions, key) >= 0;
    internal static KeyChord MotionChord(string key) => key == null ? null : Chords.GetValueOrDefault(key);
    internal static string Instruction(string key) => key switch
    {
        "Left" => "Перейдите на один символ влево",
        "Right" => "Перейдите на один символ вправо",
        "Up" => "Перейдите на строку вверх",
        "Down" => "Перейдите на строку вниз",
        "Home" => "Перейдите влево, в начало строки",
        "End" => "Перейдите вправо, в конец строки",
        _ => ""
    };

    internal static List<TypingAtom> Generate(string mode, string layout, int level, int goal, Random random)
    {
        goal = Math.Max(360, goal);
        bool english = layout != "RU";
        var pool = TypingWordBank.Words(english, 2 + level, 3 + level).ToArray();
        if (pool.Length == 0) throw new InvalidOperationException("Не найдены короткие слова.");
        var atoms = new List<TypingAtom>();
        var motions = (string[])Motions.Clone();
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
                if (used % motions.Length == 0) random.Shuffle(motions);
                foreach (char ch in NextWord()) block.Add(new("text", ch.ToString(), layout));
                block.Add(new("command", motions[used++ % motions.Length], layout));
            }
            else
            {
                string[] desired = [NextWord(), NextWord()];
                int route = used++ % 4, targetRow = route % 2;
                int targetColumn = random.Next(desired[targetRow].Length);
                // One edit each from the left and right, then two that start
                // with a jump to the end or beginning of the destination line.
                if (route == 1) targetColumn = 0;
                if (route == 2) targetColumn = desired[targetRow].Length - 1;
                string[] buffer = (string[])desired.Clone();
                string letters = english ? TypingWordBank.EnglishAlphabet : TypingWordBank.RussianAlphabet;
                char wrong;
                do { wrong = letters[random.Next(letters.Length)]; } while (wrong == desired[targetRow][targetColumn]);
                buffer[targetRow] = buffer[targetRow][..targetColumn] + wrong + buffer[targetRow][(targetColumn + 1)..];
                int row = 1 - targetRow;
                int col = route % 2 == 0 ? 0 : buffer[row].Length;
                void Add(string kind, string value, string instruction) => block.Add(new(kind, value, layout,
                    new NavigationCue(buffer[0], buffer[1], row, col, desired[0], desired[1], instruction)));
                Add("command", row < targetRow ? "Down" : "Up", "Перейдите на строку с ошибкой");
                row = targetRow; col = Math.Min(col, buffer[row].Length);
                int destination = targetColumn + 1;
                if (route >= 2)
                {
                    string jump = route == 2 ? "End" : "Home";
                    Add("command", jump, Instruction(jump));
                    col = route == 2 ? buffer[row].Length : 0;
                }
                while (col != destination)
                {
                    bool right = col < destination;
                    string direction = right ? "Right" : "Left";
                    Add("command", direction, Instruction(direction));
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
