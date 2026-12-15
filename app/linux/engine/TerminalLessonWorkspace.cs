using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class VirtualTerminal
{
    internal void BeginLesson(Dictionary<string, string> starterFiles, string startFolder = null)
    {
        directories.Remove(FieldRoot);
        Cwd = Home;
        foreach (var name in new[] { "Documents", "Downloads", "Pictures" }) CreateFolder(name);
        foreach (var file in starterFiles)
        {
            string path = Resolve(file.Key);
            string folder = Parent(path);
            if (!directories.Contains(folder)) CreateFolder(folder);
            StoreFile(path, file.Value);
        }
        if (startFolder != null) Cwd = LessonSource(startFolder);
        FieldNote("Учебные файлы · Ваши папки на компьютере не изменятся.", "");
    }

    internal void CopyLessonWorkspaceFrom(VirtualTerminal source)
    {
        Replace(files, source.files);
        Replace(modes, source.modes);
        Replace(owners, source.owners);
        CopyFieldTransfersFrom(source);
        directories.Clear();
        directories.UnionWith(source.directories);
        Cwd = source.Cwd;
        followedLogPath = source.followedLogPath;
        liveLogNext = source.liveLogNext;
        LogInterrupted = source.LogInterrupted;
        Version = source.Version;
    }

    internal TerminalCommandResult LessonHelp(string command, string task, string sample, string help)
    {
        FieldRemember(command);
        return FieldResult(true, [task, "  " + sample, help]);
    }

    private static string Verb(string line) =>
        line.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";

    // Run each attempt in a disposable copy. The real lesson changes only if
    // both the operation and its effect match the goal. This also covers a
    // partial copy/move and a mistaken > instead of >>. Keep the history, so
    // the learner can edit and retry the unsuccessful line with Up.
    internal TerminalCommandResult TryLessonCommand(string command, string sample, LessonSearch search, out bool advanced, out string tip)
    {
        string entered = Verb(command), word = FieldVerb(entered, IsPowerShell);
        string goal = FieldVerb(Verb(sample), IsPowerShell);
        advanced = false;
        tip = "";
        if (word is "history" or "get-history" or "clear" or "clear-host" &&
            command.Trim().Length == entered.Length) return ExecuteField(command);

        var attempt = Clone();
        if (search != null) attempt.TrackLessonSearch(search);
        var result = attempt.ExecuteField(command);
        if (result.Success && search != null)
        {
            var found = attempt.LessonSearchRows(search, result.Output.Length);
            if (found.Length > 0 && attempt.LessonFilesMatch(this))
            {
                var reference = Clone();
                reference.TrackLessonSearch(search);
                var expected = reference.ExecuteField(sample);
                advanced = expected.Success && found.SequenceEqual(reference.LessonSearchRows(search, expected.Output.Length));
            }
        }
        else if (result.Success && CompatibleVerbs(word, goal))
        {
            var reference = Clone();
            var expected = reference.ExecuteField(sample);
            advanced = expected.Success && attempt.LessonFilesMatch(reference) &&
                LessonOutputMatches(command, sample, goal, result.Output, expected.Output);
        }
        // Echo the command at the prompt where it was typed, before cd changes it.
        FieldRemember(command);
        bool moved = search != null && result.Success && word is ("cd" or "set-location") &&
            command.AsSpan().IndexOfAny('|', '<', '>') < 0 && Within(attempt.Cwd, Home) &&
            attempt.LessonFilesMatch(this, compareLocation: false);
        if (advanced || moved)
        {
            CopyLessonWorkspaceFrom(attempt);
            if (!advanced) tip = "Рабочая папка изменилась. Продолжите поиск из нового приглашения.";
            return FieldResult(true, result.Output) with { SkippedStages = result.SkippedStages };
        }

        bool changed = !SameWorkspace(attempt);
        if (!changed && result.Success && word != goal && !attempt.lessonSearchInvoked &&
            word is "pwd" or "get-location" or "ls" or "get-childitem" or "cat" or "get-content" or "tree" or "test-path")
        {
            tip = "Можно осмотреться. Чтобы продолжить, выполните действие из задания.";
            return FieldResult(true, result.Output) with { SkippedStages = result.SkippedStages };
        }

        tip = search != null && result.Success && !changed ?
            "Проверьте, что поиск по указанному тексту вернул строки именно из нужного файла. Стрелка ↑ вернёт команду." :
            LessonCorrection(command.Trim(), sample, word, goal, result.Success, changed);
        string[] output = changed ? ["Изменения отменены. Учебная папка осталась прежней."] : result.Output;
        return FieldResult(false, output);
    }

    private static bool CompatibleVerbs(string actual, string goal) =>
        actual == goal || goal == "mkdir" && actual == "new-item" ||
        goal == "rename-item" && actual == "move-item" ||
        goal is "add-content" or "set-content" && actual == "write-output";

    private bool LessonFilesMatch(VirtualTerminal reference, bool compareLocation = true)
    {
        if (!IsPowerShell) return SameWorkspace(reference, compareLocation);
        // PowerShell accepts different filename casing, including on creation.
        // Never fold case in the contents of a file.
        var ignoreCase = StringComparer.OrdinalIgnoreCase;
        return (!compareLocation || ignoreCase.Equals(Cwd, reference.Cwd)) &&
            directories.Count == reference.directories.Count &&
            new HashSet<string>(directories, ignoreCase).SetEquals(reference.directories) &&
            files.Count == reference.files.Count &&
            files.All(file => reference.files.Any(other => ignoreCase.Equals(file.Key, other.Key) &&
                file.Value == other.Value));
    }

    private bool LessonOutputMatches(string command, string sample, string goal, string[] actual, string[] expected)
    {
        if (goal is "mkdir" or "set-location" or "cd") return true;
        if (goal is "ls" or "get-childitem")
        {
            // Listing a single file can produce the same output as listing
            // its parent. Require the directory even if it has just one item.
            try
            {
                string Directory(string line)
                {
                    if (IsPowerShell)
                    {
                        var args = new FieldArguments(goal, PowerShellWords(line));
                        return FieldPath(args.Path("."));
                    }
                    var paths = Tokenize(line).Skip(1).Where(t => !t.Value.StartsWith('-')).ToArray();
                    return paths.Length > 1 ? "" : Resolve(paths.FirstOrDefault()?.Value ?? ".");
                }
                if (Directory(sample) != Directory(command) || actual.Length != expected.Length) return false;
                string Bare(string line) => line.TrimEnd('/', '\\');
                return expected.All(name => actual.Any(value => Bare(value) == Bare(name) ||
                    (!IsPowerShell && value.EndsWith(" " + Bare(name), StringComparison.Ordinal))));
            }
            catch (ArgumentException) { return false; }
        }
        if (goal == "grep" && actual.Length == expected.Length)
        {
            for (int i = 0; i < actual.Length; i++)
            {
                if (actual[i] == expected[i]) continue;
                int colon = actual[i].IndexOf(':');
                if (colon < 1 || !int.TryParse(actual[i][..colon], out _) || actual[i][(colon + 1)..] != expected[i])
                    return false;
            }
            return true;
        }
        return string.Join("\n", actual) == string.Join("\n", expected);
    }

    private string LessonCorrection(string line, string sample, string word, string goal, bool ran, bool changed)
    {
        if (line.StartsWith('$') || line.StartsWith('>') || line.StartsWith("student@") ||
            line.StartsWith("PS ", StringComparison.OrdinalIgnoreCase))
            return "Введите только команду из примера. Начало строки уже напечатано.";
        if (sample.Contains(">>") && line.Contains('>') && !line.Contains(">>") ||
            goal == "add-content" && word == "set-content")
            return "Так исчезнет первая отметка. Файл сохранён без изменений. Допишите строку в конец.";
        if (sample.Contains('"') && !line.Contains('"') && !line.Contains('\'') && !line.Contains("\\ "))
            return "В имени есть пробел. Заключите весь путь в двойные кавычки.";
        if (!IsPowerShell && word != goal && word.Equals(goal, StringComparison.OrdinalIgnoreCase))
            return "В Bash важен регистр. Введите название команды маленькими буквами.";
        if (word != goal && word.StartsWith(Verb(sample), StringComparison.OrdinalIgnoreCase))
            return "Отделите команду от имени пробелом. Нажмите ↑, чтобы исправить строку.";
        if (changed) return "Получился другой результат. Изменения отменены. Сверьте имена и порядок путей.";
        if (!CompatibleVerbs(word, goal))
            return $"Начните с {Verb(sample)}. Нажмите ↑, чтобы изменить предыдущую строку.";
        if (goal is "grep" or "select-string") return "Проверьте слово для поиска и имя файла. Стрелка ↑ вернёт команду.";
        if (ran) return "Команда сработала, но результат другой. Сверьте текст после команды с примером.";
        return IsPowerShell ? "Сверьте путь и пробелы. Стрелка ↑ вернёт команду для правки."
            : "Проверьте путь, пробелы и регистр букв. Нажмите ↑, чтобы исправить строку.";
    }
}
