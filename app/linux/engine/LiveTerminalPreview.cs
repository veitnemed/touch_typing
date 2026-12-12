using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    private sealed record Instruction(int GoalIndex, string Line, string Purpose, Func<bool> Ready);
    private readonly List<Instruction> instructions = [];
    private int nextHelp;

    private void Teach(int goal, string bash, string powershell, string purpose, Func<bool> ready = null) =>
        instructions.Add(new(goal, windows ? powershell : bash, purpose, ready));
    private void ReadStep(int goal, string file, string purpose) => Teach(goal, "cat " + file, "type " + file, purpose);

    private int NextInstruction
    {
        get
        {
            int index = goals.IndexOf(CurrentGoal);
            if (index < 0) return instructions.Count;
            int first = instructions.FindIndex(item => item.GoalIndex == index);
            if (first < 0) return instructions.Count;
            int candidate = nextHelp < instructions.Count && instructions[nextHelp].GoalIndex == index ? nextHelp : first;
            // Accept equivalent commands, including quoted paths or doing the
            // two intermediate file operations in a different order.
            for (int i = first; i < instructions.Count && instructions[i].GoalIndex == index; i++)
            {
                if (instructions[i].Ready is not { } ready) continue;
                if (ready()) candidate = Math.Max(candidate, i + 1);
                else return Math.Min(candidate, i);
            }
            return candidate;
        }
    }

    private Instruction CurrentInstruction => instructions.ElementAtOrDefault(NextInstruction);
    internal void CopyWorkspaceFrom(FieldTerminal source)
    {
        shell.CopyLessonWorkspaceFrom(source.shell);
        shell.LoadBuffer(source.shell.CaptureBuffer(), VirtualTerminal.FieldRoot);
        nextHelp = source.nextHelp;
        course?.ResumeAt(source.Solved);
        scene.Active.Title = shell.FieldTitle;
    }

    private bool Away => course == null && shell.Cwd != VirtualTerminal.FieldRoot;
    internal string Example => Away ? windows ? @"cd ~\station" : "cd ~/station"
        : course?.Sample ?? CurrentInstruction?.Line ?? "";
    internal string Purpose => Away ? "Вернитесь в папку задания, чтобы относительные пути снова работали."
        : course?.Explanation ?? CurrentInstruction?.Purpose ?? "";
    internal bool IsWindows => windows;
    private string GuideHint(Goal goal)
    {
        if (Away) return Example + " — вернуться к заданию";
        return CurrentInstruction is { } item ? $"{item.Line}  ↵  ·  {item.Purpose}"
            : windows ? goal.WindowsHint : goal.BashHint;
    }

    private void TrackInstruction(string line)
    {
        int now = goals.IndexOf(CurrentGoal);
        if (now < 0) return;
        // A different valid solution can finish a goal without following our
        // examples. Skip its remaining hints and track the next actual goal.
        if (nextHelp >= instructions.Count || now != instructions[nextHelp].GoalIndex)
        {
            nextHelp = NextInstruction;
            return;
        }
        nextHelp = NextInstruction;
        if (nextHelp + 1 >= instructions.Count || instructions[nextHelp + 1].GoalIndex != now ||
            instructions[nextHelp].Ready != null || Away) return;
        string Normalize(string command)
        {
            var words = command.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return "";
            words[0] = VirtualTerminal.FieldVerb(words[0], windows);
            return string.Join(" ", words).Replace('\\', '/').Replace("./", "")
                .Replace("\"", "").Replace("'", "");
        }
        if (Normalize(instructions[nextHelp].Line).Equals(Normalize(line),
            windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            nextHelp++;
    }
}

internal sealed partial class FieldConsole
{
    internal void CopyWorkspaceFrom(FieldConsole original)
    {
        shell.CopyWorkspaceFrom(original.shell);
        zoom = original.zoom;
    }

    internal override void Demonstrate(LivePreview demo, int progress)
    {
        string line = shell.Example;
        if (line.Length == 0 || Finished) return;
        bool powershell = shell.IsWindows;
        string marker = powershell ? ">" : "$";
        demo.Start(shell.Task, $"Печатайте в нижней строке после {marker}. Начало строки уже есть.");
        int end = line.IndexOf(' ');
        string verb = end < 0 ? line : line[..end];
        string name = VirtualTerminal.FieldVerb(verb, powershell);
        var explanation = name switch
        {
            "pwd" or "get-location" => "Здесь появится путь к папке, где вы сейчас работаете.",
            "ls" or "get-childitem" => "Эта команда перечисляет файлы и папки.",
            "cat" or "get-content" => "Эта команда показывает текст из файла.",
            "cd" or "set-location" => "Эта команда переводит вас в другую папку.",
            "copy" or "cp" or "copy-item" => "Копия сохранит оригинал на месте.",
            "mv" or "move-item" => "Переместите файл или дайте ему новое имя.",
            "rename-item" => "Смените имя файла в той же папке.",
            "grep" or "select-string" => "Поиск оставит строки, в которых встречается нужное слово.",
            "echo" or "write-output" => "Выведите текст. Его можно направить в файл.",
            "set-content" => "Запишите текст в файл. Старый текст будет заменён.",
            "add-content" => "Добавьте строку в конец, сохраняя написанное выше.",
            "tail" => "Прочитайте последние строки, где видны свежие события.",
            "mkdir" => "Создайте папку. Команда не переходит в неё.",
            "sort" => "Расположите строки файла по порядку.",
            "head" => "Покажите начало файла.",
            "rm" or "remove-item" => "Удалите только указанную учебную копию. Сначала сверьте имя.",
            "find" => "Укажите папку и условие поиска по имени.",
            _ => shell.Purpose
        };
        // Sound out the shortest commands for beginners. Paths, quoted
        // names and options stay together so the example remains readable.
        if (basics && verb.Length <= 3)
        {
            for (int i = 0; i < verb.Length; i++)
                demo.Text(verb[i].ToString(), explanation, i + 1 == verb.Length ? 1200 : 650);
        }
        else demo.Text(verb, explanation);

        if (end > 0) ExplainArguments(demo, name, line[end..]);
        demo.Frame("Enter", "Нажмите Enter, чтобы выполнить команду.", 1300);
        demo.Tap("Enter");
        demo.Frame("", shell.Feedback.Length > 0 ? shell.Feedback : "Ответ виден над новой строкой ввода.", 2000);
    }

    private void ExplainArguments(LivePreview demo, string name, string rest)
    {
        int split = rest.IndexOf(" | ", StringComparison.Ordinal);
        if (split < 0) split = rest.IndexOf(" >", StringComparison.Ordinal);
        if (split < 0 && !rest.Contains('"') && !rest.Contains('\''))
            split = rest.IndexOf(' ', rest.StartsWith(" -", StringComparison.Ordinal) ? rest.IndexOf(' ', 1) + 1 : 1);
        if (split > 0)
        {
            string first = name switch
            {
                "grep" => "Сначала укажите, какие строки нужно найти.",
                "select-string" => "После -Path укажите файл для поиска.",
                "cp" or "copy-item" => "Первый путь указывает, что копировать.",
                "mv" or "move-item" or "rename-item" => "Сначала напишите текущее имя файла.",
                "echo" or "write-output" => "После пробела введите текст для записи.",
                "set-content" or "add-content" => "Сначала имя файла, затем сам текст.",
                "tail" or "head" => "Число после -n указывает, сколько строк показать.",
                "get-content" or "cat" => "После пробела укажите имя файла.",
                _ => "Пробел отделяет команду от её параметров."
            };
            demo.Text(rest[..split], first);
            rest = rest[split..];
        }
        string last = rest.TrimStart() switch
        {
            var tail when tail.StartsWith("| ") => "Знак | передаёт результат следующей команде. " + shell.Purpose,
            var tail when tail.StartsWith(">> ") => "Два знака >> допишут ответ в конец файла.",
            var tail when tail.StartsWith("> ") => "Один знак > запишет ответ в файл, заменив его содержимое.",
            _ when name == "select-string" && rest.Contains("-Pattern") => "После -Pattern укажите слово, которое ищете.",
            _ when name == "grep" && split > 0 => "Теперь укажите имя файла, в котором нужно искать.",
            _ when name is "cp" or "copy-item" && split > 0 => "Второй путь указывает, где сохранить копию.",
            _ when name == "get-content" && rest.Contains("-Tail") => "После -Tail укажите число последних строк.",
            _ => shell.Purpose
        };
        demo.Text(rest, last, 2050);
    }
}
