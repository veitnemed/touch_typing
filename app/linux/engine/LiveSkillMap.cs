using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// The skill is an operation on a validated result, never a keyboard gesture
// on its own. Only these stable identifiers may enter the user's profile.
internal readonly record struct LiveAbility(string Id, string Title);
internal readonly record struct LiveTarget(LiveAbility Ability, string Context, bool Guided = false,
    LiveOpportunity? Opportunity = null);

internal static class LiveSkillMap
{
    private static readonly LiveAbility Comment = new("comment", "Переключение комментария");
    private static readonly LiveAbility Definition = new("definition", "Переход к определению");
    private static readonly LiveAbility Back = new("back", "Возврат к вызову");
    private static readonly LiveAbility Issue = new("issue", "Переход к ошибке");
    private static readonly LiveAbility FixMark = new("fix", "Исправление опечатки");
    internal static readonly LiveAbility Select = new("select", "Выделение текста");
    internal static readonly LiveAbility Tabs = new("switch", "Переход между вкладками");
    internal static readonly LiveAbility Windows = new("window", "Переключение окон");
    internal static readonly LiveAbility Text = new("transfer", "Перенос фрагмента");
    internal static readonly LiveAbility Execute = new("run", "Запуск ячейки");
    internal static readonly LiveAbility Copy = new("copy", "Копирование текста");
    internal static readonly LiveAbility Search = new("search", "Поиск в документе");
    internal static readonly LiveAbility QuickFile = new("quick", "Быстрый поиск файла");
    internal static readonly LiveAbility GoToLine = new("goto-line", "Переход к строке");
    internal static readonly LiveAbility Group = new("group", "Выделение группы файлов");
    internal static readonly LiveAbility Path = new("location", "Ориентирование в папках");
    internal static readonly LiveAbility Stop = new("stop", "Остановка вывода");
    internal static readonly LiveAbility Address = new("url", "Копирование адреса");

    internal static LiveAbility Board(FieldGoal g) => g.Action switch
    {
        FieldOp.Copy when g.Page.Files => new("file-copy", "Копирование файлов"),
        FieldOp.Copy => Text,
        FieldOp.Move => new("file-cut", "Перемещение файлов"),
        FieldOp.Link => Address,
        FieldOp.Bookmark => new("bookmark", "Добавление закладки"),
        FieldOp.Restore => new("restore", "Возврат закрытой вкладки"),
        FieldOp.Address => new("address", "Переход по адресу"),
        FieldOp.Close => new("close", "Закрытие вкладки"),
        FieldOp.Folder => new("folder", "Создание папки"),
        FieldOp.OpenFolder => new("open", "Переход в папку"),
        FieldOp.Rename => new("rename", "Переименование"),
        FieldOp.Discard => new("discard", "Перенос в корзину"),
        FieldOp.Undo => new("undo", "Отмена действия"),
        FieldOp.Comment or FieldOp.Uncomment => Comment,
        FieldOp.DeleteLine => new("delete-line", "Удаление строки"),
        FieldOp.Definition => Definition,
        FieldOp.Back => Back,
        FieldOp.Save => new("save", "Сохранение файла"),
        FieldOp.Send => new("send", "Отправка письма"),
        FieldOp.Run when g.Page.Browser => new("submit", "Отправка формы"),
        FieldOp.Run => Execute,
        FieldOp.LineUp or FieldOp.LineDown => new("move-line", "Перемещение строки"),
        FieldOp.FindIssue => Issue,
        FieldOp.InsertMark => FixMark,
        FieldOp.ReviseLink => new("edit-link", "Замена ссылки"),
        FieldOp.VerifyLink => new("follow", "Проверка ссылки"),
        FieldOp.FindTab => new("tab-search", "Поиск открытой вкладки"),
        FieldOp.InHistory => new("history", "Поиск в истории"),
        _ => throw new ArgumentOutOfRangeException(nameof(g))
    };

    internal static LiveAbility Editor(string lesson, int solved) => (lesson, solved % 2 == 0) switch
    {
        (EditorLesson.Assembly, _) => Text,
        (EditorLesson.Cells, true) => Tabs,
        (EditorLesson.Cells, false) => Execute,
        (EditorLesson.Definitions, true) => Definition,
        (EditorLesson.Definitions, false) => Back,
        (EditorLesson.Diagnostics, true) => Issue,
        (EditorLesson.Diagnostics, false) => FixMark,
        (EditorLesson.Comments, true) => Select,
        (EditorLesson.Comments, false) => Comment,
        (EditorLesson.Search, true) => QuickFile,
        (EditorLesson.Search, false) => new("open-match", "Открытие из результатов"),
        _ => throw new ArgumentOutOfRangeException(nameof(lesson))
    };

    internal static IEnumerable<LiveAbility> ShellOperations(string line, bool windows, int skipped = 0)
    {
        int stage = 0;
        foreach (var piece in ShellParts(line, windows))
        {
            if (piece == "|")
            {
                if ((skipped & (1 << ++stage)) == 0)
                    yield return new("pipeline", "Обработка через конвейер");
                continue;
            }
            if (piece == ">") { yield return new("redirect", "Запись вывода в файл"); continue; }
            if (piece == ">>") { yield return new("append", "Добавление в файл"); continue; }
            if ((skipped & (1 << stage)) != 0) continue;
            var action = Stage(piece, windows);
            yield return action;
            if (action.Id == "sort" && RemovesDuplicates(piece, windows))
                yield return new("unique", "Устранение повторов");
        }
    }

    private static bool RemovesDuplicates(string stage, bool windows)
    {
        var args = stage.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Skip(1);
        if (windows) return args.Contains("-Unique", StringComparer.OrdinalIgnoreCase);
        return args.TakeWhile(arg => arg.StartsWith('-') && arg != "--").Any(flag =>
            flag == "--unique" || flag.Contains('u') && flag.Skip(1).All(c => c is 'r' or 'u'));
    }

    // Both samples and accepted commands can omit spaces around the pipe.
    // Quoted '|' and '>' inside a filename or value are not operations.
    private static IEnumerable<string> ShellParts(string line, bool windows)
    {
        char quote = '\0';
        int start = 0;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (!windows && c == '\\' && quote != '\'') { i++; continue; }
            if (quote != '\0') { if (quote == c) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c is not ('|' or '>')) continue;
            if (i > start) yield return line[start..i].Trim();
            if (c == '>')
            {
                yield return i + 1 < line.Length && line[i+1] == '>' ? ">>" : ">";
                yield break;
            }
            yield return "|";
            start = i + 1;
        }
        if (start < line.Length) yield return line[start..].Trim();
    }

    internal static LiveAbility Shell(string line, bool windows)
    {
        if (!line.Contains('|') && !line.Contains('>')) return Stage(line, windows);
        var commands = ShellParts(line, windows).ToArray();
        if (commands.LastOrDefault() == ">>") return new("append", "Добавление в файл");
        if (commands.LastOrDefault() == ">") return new("redirect", "Запись вывода в файл");
        if (commands.Contains("|")) return new("pipeline", "Обработка через конвейер");
        return Stage(line, windows);
    }

    private static LiveAbility Stage(string line, bool windows)
    {
        var words = line.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        string verb = words.Length == 0 ? "" : VirtualTerminal.FieldVerb(words[0], windows);
        if (verb == "add-content") return new("append", "Добавление в файл");
        if (verb is "set-content" or "out-file") return new("redirect", "Запись вывода в файл");
        return verb switch
        {
            "pwd" or "get-location" or "ls" or "dir" or "get-childitem" or "cd" or "set-location" => Path,
            "sort" or "sort-object" => new("sort", "Сортировка строк"),
            "uniq" => new("unique", "Устранение повторов"),
            "wc" or "measure-object" => new("measure", "Подсчёт строк"),
            "select-object" => new("part", "Выбор части вывода"),
            "mkdir" or "new-item" => new("mkdir", "Создание каталога"),
            "cp" or "copy-item" => new("cp", "Копирование по пути"),
            "mv" or "move-item" or "rename-item" => new("mv", "Перенос по пути"),
            "grep" or "select-string" => new("grep", "Поиск строк по тексту"),
            "tail" or "get-content" when words.Contains("-Tail", StringComparer.OrdinalIgnoreCase) || verb == "tail" =>
                new("tail", "Чтение конца журнала"),
            "cat" or "get-content" or "head" => new("read", "Чтение файла"),
            "find" => new("find", "Поиск по дереву папок"),
            "rm" or "remove-item" => new("rm", "Удаление по имени"),
            _ => new("command", "Работа с командной строкой")
        };
    }
}

internal sealed partial class SelectionTraining
{
    internal override LiveTarget Target =>
        new(LiveSkillMap.Editor(lesson.Id, Project.Solved), Project.Title, ShowHint,
            Practice?.Adaptation != null && Project is DiagnosticProject diagnostic ? diagnostic.RepairOpportunity : null);
}

internal sealed partial class NightExpressSession
{
    internal override LiveTarget Target =>
        new(Solved == 0 ? LiveSkillMap.Execute : LiveSkillMap.Text, $"source-{book.Source}", ShowHint);
}

internal sealed partial class FieldBoard
{
    internal override LiveTarget Target => new(LiveSkillMap.Board(Goal),
        $"{material}/{Goal.Page.Kind}/{Goal.Action}/{Goal.Count}",
        (manualHint || mistakes >= 2 || Practice?.Recall != true && !practiced.Contains(Goal.Action)) && Hint().Length > 0);
}

internal sealed partial class FieldConsole
{
    private readonly int material = variant;
    internal override LiveTarget Target => shell.SkillTarget(material, Practice?.Adaptation != null);
}

internal sealed partial class TerminalCourse
{
    internal bool Guided(bool show, bool recall) => !Finished && ((!Current.Recall && !recall) || show || retry);
    internal IEnumerable<string> Examples => lesson.Steps.Select(SampleFor);
    internal string SearchPath(int index) =>
        lesson.Steps[index].Search is { } goal ? shell.LessonSearchPath(goal) : null;
}

internal sealed partial class FieldTerminal
{
    internal LiveTarget SkillTarget(int index, bool adaptive, string submission = null)
    {
        bool guided = course?.Guided(showHint, Recall) ?? HintRevealed;
        if (Following) return new(LiveSkillMap.Stop, index.ToString(), guided);
        if (!adaptive) return new(LiveSkillMap.Shell(Example, windows), index.ToString(), guided);
        var instruction = course == null && !Away ? CurrentInstruction : null;
        if (submission != null && instruction != null) instruction = SubmittedInstruction(instruction, submission);
        int position = course?.Solved ?? (instruction == null ? -1 : instructions.IndexOf(instruction));
        var opportunity = position >= 0 && position < Opportunities.Length ? Opportunities[position] : (LiveOpportunity?)null;
        string example = course?.Sample ?? instruction?.Line ?? Example;
        return new(opportunity?.Operation ?? LiveSkillMap.Shell(example, windows), opportunity?.Condition ?? index.ToString(),
            guided, opportunity);
    }
    internal int ObservationCount => observations.Count;
    internal IEnumerable<LiveAbility> Skills() =>
        (course?.Examples ?? instructions.Select(item => item.Line)).SelectMany(line => LiveSkillMap.ShellOperations(line, windows));
}
