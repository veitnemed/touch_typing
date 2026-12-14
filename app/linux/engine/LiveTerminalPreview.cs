using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class FieldTerminal
{
    internal bool PathChoice(string line, out string start, out int steps)
    {
        start = "";
        steps = 0;
        if (!IsWindows) return false;
        int split = line.IndexOf(' ');
        if (split < 1) return false;
        string verb = line[..split];
        string path = line[(split + 1)..].Trim('"');
        int separator = path.LastIndexOf('\\');
        if (separator <= 0) return false;
        string folder = path[..(separator + 1)];
        var options = shell.CompleteFieldWord(folder, false, verb).ToArray();
        start = verb + " " + folder;
        steps = Array.FindIndex(options, p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        return options.Length > 1 && steps is >= 0 and <= 3;
    }

    private sealed record Instruction(int GoalIndex, string Line, string Purpose, Func<bool> Ready, bool Observation);
    private readonly List<Instruction> instructions = [];
    private readonly HashSet<int> observations = [];

    private void Teach(int goal, string bash, string powershell, string purpose, Func<bool> ready = null) =>
        instructions.Add(new(goal, windows ? powershell : bash, purpose, ready, Observation: false));

    private void ReadStep(int goal, string file, string purpose) =>
        Observe(goal, "cat " + file, "Get-Content " + file, purpose);

    private void Observe(int goal, string bash, string powershell, string purpose) =>
        instructions.Add(new(goal, windows ? powershell : bash, purpose, null, Observation: true));

    private Instruction CurrentInstruction
    {
        get
        {
            var current = CurrentGoal;
            if (current == null) return null;
            int goal = goals.IndexOf(current);
            if (current.Directory is bool directory && Has(current.Focus) && directory != IsFolder(current.Focus))
            {
                string bash = directory ? "rm " : "rm -r ";
                string powershell = directory ? "Remove-Item " : "Remove-Item -Recurse ";
                string purpose = directory ? "Освободите имя рабочей папки. Сейчас этот путь занят файлом."
                    : "Освободите имя результата. Сейчас под этим именем находится папка.";
                return new(goal, (windows ? powershell : bash) + current.Focus, purpose, null, Observation: false);
            }
            for (int i = 0; i < instructions.Count; i++)
            {
                var item = instructions[i];
                if (item.GoalIndex != goal || observations.Contains(i) || item.Ready?.Invoke() == true)
                    continue;
                return item;
            }
            return null;
        }
    }

    internal void CopyWorkspaceFrom(FieldTerminal source)
    {
        shell.CopyFieldWorkspaceFrom(source.shell);
        shell.FieldClear();
        shell.FieldNote(source.History);
        scene.RestorePreviewCommands(source.scene);
        observations.UnionWith(source.observations);
        course?.ResumeAt(source.Solved);
        scene.Active.Title = shell.FieldTitle;
    }

    private bool Away => course == null && shell.Cwd != VirtualTerminal.FieldRoot;
    private const string ReturnToWorkspace = "Вернитесь в папку задания, чтобы относительные пути снова работали.";

    internal string Example => Away ? windows ? @"cd ~\station" : "cd ~/station"
        : course?.Sample ?? CurrentInstruction?.Line ?? "";
    internal string Purpose => Away ? ReturnToWorkspace : course?.Explanation ?? CurrentInstruction?.Purpose ?? "";
    internal bool IsWindows => windows;
    internal TerminalCourse.ExampleKind ExampleKind => course?.Example ?? TerminalCourse.ExampleKind.Command;
    internal string PreviousCommand => scene.LastCommandForPreview;
    private string GuideHint() => Following ? "Дождитесь новой строки с READY. Ctrl+C остановит только чтение." :
        Example.Length > 0 ? $"{Example}  ↵  ·  {Purpose}" : "";

    private void TrackInstruction(string line, TerminalCommandResult result)
    {
        if (Away || result.Output.Length == 0) return;
        string ReadVerb(string command)
        {
            var words = command.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return words.Length == 0 ? "" : VirtualTerminal.FieldVerb(words[0], windows);
        }
        string verb = ReadVerb(line);
        if (verb is not ("cat" or "get-content" or "find" or "get-childitem" or "ls")) return;

        // Record equivalent reads even if the player inspects evidence before
        // the corresponding objective. A demonstration uses the same record.
        for (int i = 0; i < instructions.Count; i++)
        {
            var item = instructions[i];
            if (!item.Observation || observations.Contains(i) || ReadVerb(item.Line) != verb) continue;
            var expected = shell.Clone().ExecuteField(item.Line);
            if (expected.Success && SameObservation(verb, result.Output, expected.Output)) observations.Add(i);
        }
    }

    private bool SameObservation(string verb, string[] actual, string[] expected)
    {
        if (actual.SequenceEqual(expected)) return true;
        if (verb is not ("find" or "get-childitem") || actual.Length != 1 || expected.Length != 1)
            return false;
        string Path(string value) => "/" + value.Replace('\\', '/').TrimStart('/', '.');
        return Path(actual[0]).EndsWith(Path(expected[0]),
            windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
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
        if (Finished) return;
        if (Following)
        {
            demo.Start(shell.Task, "Команда ждёт новые строки. Приглашение пока скрыто.");
            while (!shell.WatchMarkerArrived && shell.AppendWatchEvent())
            {
                if (!shell.WatchMarkerArrived)
                    demo.Frame("", "Появилась запись NOTE. Продолжаем ждать READY.");
            }
            demo.Frame("", "Появилась новая строка READY. Обратите внимание на номер после id=.");
            demo.Tap("Ctrl+C", "Остановите чтение журнала. Теперь снова можно вводить команды.");
            return;
        }
        string line = shell.Example;
        if (line.Length == 0) return;
        bool powershell = shell.IsWindows;
        if (basics && ReuseExample(demo, line)) return;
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
        demo.Frame("", Following ? "Журнал открыт. Новые строки появятся без ввода команд." :
            shell.Feedback.Length > 0 ? shell.Feedback : "Ответ виден над новой строкой ввода.", 2000);
    }

    private bool ReuseExample(LivePreview demo, string line)
    {
        if (shell.ExampleKind == TerminalCourse.ExampleKind.ChoosePath &&
            shell.PathChoice(line, out string start, out int steps))
        {
            demo.Start(shell.Task, "Если помните папку, имя можно выбрать из списка.");
            demo.Text(start, "Начните с папки.");
            demo.Tap("Ctrl+Space", steps == 0 ? "Первым уже стоит нужный файл." : "PowerShell показывает файлы этой папки.");
            if (steps > 0) demo.Tap("Right", "Выберите файл со временем проверки.", steps);
            demo.Tap("Enter", "Имя подставлено. Команда ждёт запуска.");
        }
        else if (shell.ExampleKind is TerminalCourse.ExampleKind.CompletePath or TerminalCourse.ExampleKind.ChoosePath)
        {
            // Complete against the live document names, so the learner sees
            // how the local shell escapes the space in the selected file.
            string prefix = line.Replace("\"", "");
            int separator = prefix.LastIndexOf(shell.IsWindows ? '\\' : '/');
            if (separator <= 0 || separator + 4 >= prefix.Length) return false;
            demo.Start(shell.Task, "Файл с пробелом можно открыть, не набирая имя полностью.");
            demo.Text(prefix[..(separator + 4)], "Введите команду, папку и начало имени.");
            demo.Tap("Tab", shell.IsWindows ? "PowerShell дописал путь и заключил его в кавычки." :
                "Bash дописал путь. Обратная черта перед пробелом сохраняет имя целиком.");
        }
        else if (shell.ExampleKind == TerminalCourse.ExampleKind.ReviseCount)
        {
            string previous = shell.IsWindows ? shell.PreviousCommand : shell.PreviousCommand.TrimEnd();
            int pos = shell.IsWindows ? line.Length - 1 : "tail -n ".Length;
            if (previous.Length != line.Length || pos >= line.Length ||
                !char.IsAsciiDigit(line[pos]) || !char.IsAsciiDigit(previous[pos]) ||
                previous[pos] == line[pos] || previous.Remove(pos, 1) != line.Remove(pos, 1))
                return false;
            demo.Start(shell.Task, "Команда уже в истории. Нужно изменить одно число.");
            demo.Tap("Up", "Стрелка вверх возвращает предыдущую команду.");
            if (!shell.IsWindows)
            {
                demo.Tap("Alt+B", "Перейдите по словам к числу перед именем журнала.", 3);
                demo.Tap("Delete", "Удалите старое число.");
            }
            else demo.Tap("Backspace", "Число стоит в конце команды. Удалите его.");
            demo.Text(line[pos].ToString(), "Укажите, сколько строк нужно теперь.");
        }
        else return false;
        demo.Frame("Enter", "Выполните команду.", 1000);
        demo.Tap("Enter");
        demo.Frame("", shell.Feedback, 2000);
        return true;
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
