using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TouchTypingStudio;

internal sealed partial class LabScene
{
    internal LabScene(VirtualTerminal fieldTerminal)
    {
        Terminal = fieldTerminal;
        WindowsDesktop = Terminal.IsPowerShell;
        fieldPowerShellHistory = WindowsDesktop;
        if (WindowsDesktop) WorkspaceCount = 1;
        Layout = "EN";
        Clipboard = "pwd";
        var window = Open("terminal");
        window.Title = Terminal.FieldTitle;
        EnsureEditorTerminal(window);
    }

    internal object FieldTerminalSnapshot(int historyOffset, object terminalWindow)
    {
        var snapshot = JsonSerializer.SerializeToNode(Snapshot(), Program.Json).AsObject();
        snapshot["presentationApp"] = "terminal";
        snapshot["historyOffset"] = historyOffset;
        snapshot["terminalWindow"] = JsonSerializer.SerializeToNode(terminalWindow, Program.Json);
        snapshot["terminal"]["prompt"] = Terminal.FieldPrompt;
        return snapshot;
    }

    internal string LastCommandForPreview => commands.LastOrDefault() ?? "";

    internal void RestorePreviewCommands(LabScene source)
    {
        commands.Clear();
        commands.AddRange(source.commands);
        commandIndex = commands.Count;
    }

    internal TerminalCommandResult SubmitFieldTerminal(Func<string, TerminalCommandResult> execute)
    {
        var window = Active;
        string command = TerminalInput;
        var result = execute(command);
        if (!string.IsNullOrWhiteSpace(command))
        {
            commands.Add(command);
            if (commands.Count > 160) commands.RemoveAt(0);
        }
        commandIndex = commands.Count;
        historyDraft = "";
        TerminalInput = "";
        window.Cursor = 0;
        window.Title = Terminal.FieldTitle;
        window.Status = !result.Success ? "Проверьте команду" :
            Terminal.FollowingLog ? "Чтение журнала · Ctrl+C" : "Команда выполнена";
        Version++;
        return result;
    }

    internal void CancelFieldTerminal(bool interrupt)
    {
        if (interrupt) Terminal.FieldNote(Terminal.FieldPrompt + TerminalInput + "^C");
        Apply("terminal-cancel");
        commandIndex = commands.Count;
        historyDraft = "";
    }

    // Readline's forward-word stops at the end of the word. The default
    // desktop movement in LabScene jumps to the start of the next one.
    internal void FieldForwardWord(bool extend)
    {
        int start = Active.Cursor, index = start;
        foreach (Rune c in TerminalInput.AsSpan(start).EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(c)) break;
            index += c.Utf16SequenceLength;
        }
        foreach (Rune c in TerminalInput.AsSpan(index).EnumerateRunes())
        {
            if (!Rune.IsLetterOrDigit(c)) break;
            index += c.Utf16SequenceLength;
        }
        if (index == start && (!Active.Selected || extend)) return;
        Active.Select(extend ? Active.Anchor : index, index);
        Version++;
    }

    internal void FieldEraseWord(bool left, bool kill)
    {
        var window = Active;
        if (!window.Selected)
        {
            int edge = window.Cursor;
            if (kill)
            {
                while (edge > 0 && char.IsWhiteSpace(TerminalInput[edge - 1])) edge--;
                while (edge > 0 && !char.IsWhiteSpace(TerminalInput[edge - 1])) edge--;
            }
            else edge = Terminal.IsPowerShell ? FieldPowerShellWordEdge(left) : WordBoundary(TerminalInput, edge, left);
            window.Select(window.Cursor, edge);
        }
        if (!window.Selected) return;
        if (kill) killedText = Slice(window, TerminalInput);
        Insert(window, "");
    }

    internal bool FieldCanInsert(string text, int limit) =>
        TerminalInput.Length - (Active.End - Active.Start) + text.Length <= limit;

    internal void FieldPaste(string action, int limit)
    {
        if (FieldCanInsert(action == "terminal-yank" ? killedText : Clipboard, limit))
            Apply(action);
    }

    internal void CompleteFieldTerminal(bool backwards, int limit)
    {
        var window = Active;
        string line = TerminalInput;
        int caret = window.Cursor;
        bool windows = Terminal.IsPowerShell;
        if (window.Completion is { } current && current.Applied == line &&
            current.Caret == caret && current.Options.Length > 1)
        {
            if (windows)
            {
                int next = (current.Index + current.Options.Length + (backwards ? -1 : 1)) %
                    current.Options.Length;
                FieldSelectChoice(current, next, limit);
            }
            return;
        }

        var (start, end, command, verb, prefix) = ShellTokenAt(line, caret, windows, allowLists: windows);
        // PowerShell matches the whole token at point. Bash completes only
        // the prefix before point and leaves the suffix in the input.
        if (windows && caret < end) prefix = ShellTokenAt(line, end, windows, allowLists: true).Prefix;
        string[] matches = Terminal.CompleteFieldWord(prefix, command, verb).ToArray();
        var source = new ShellCompletion(line[..start], line[(windows ? end : caret)..], matches, -1, line, caret, CycleOnly: windows);
        if (matches.Length > 0 && (windows || matches.Length == 1))
        {
            int index = backwards ? matches.Length - 1 : 0;
            if (windows) FieldSelectChoice(source, index, limit);
            else Complete(source, matches[index], index);
            return;
        }
        if (matches.Length > 1)
        {
            string common = matches[0];
            foreach (string option in matches.Skip(1))
            {
                int equal = 0;
                while (equal < common.Length && equal < option.Length && common[equal] == option[equal])
                    equal++;
                if (equal > 0 && char.IsHighSurrogate(common[equal - 1])) equal--;
                common = common[..equal];
            }
            if (common.Length > prefix.Length) { Complete(source, common, -1); return; }
        }
        window.Completion = source;
        window.Status = "";
        Version++;

        void Complete(ShellCompletion completion, string option, int index)
        {
            bool directory = option.EndsWith('/');
            bool unique = completion.Options.Length == 1;
            int tokenStart = completion.Before.Length;
            var quote = tokenStart < caret && line[tokenStart] is '\'' or '"' ? line[tokenStart] : '\0';
            bool quoted = quote != '\0' && !option.Contains(quote) &&
                !line.AsSpan(tokenStart + 1, caret - tokenStart - 1).Contains(quote);
            if (quoted)
            {
                string close = directory || completion.After.StartsWith(quote) || !unique ? "" : quote.ToString();
                string value = completion.Before + quote + option + close;
                TerminalInput = value + completion.After;
                window.Cursor = value.Length;
                window.Completion = null;
                window.Status = "";
                Version++;
            }
            else ApplyCompletion(window, completion, option, index, quote);
            if (!directory && unique && caret == line.Length)
            {
                TerminalInput += " ";
                window.Cursor = TerminalInput.Length;
            }
            if (TerminalInput.Length > limit)
            {
                TerminalInput = line;
                window.Cursor = caret;
                window.Completion = null;
                return;
            }
        }
    }

    // One edit policy for Tab cycling and the Ctrl+Space preview. A candidate
    // can grow when quoted. Keep the prior selection if it won't fit.
    internal ShellCompletion FieldSelectChoice(ShellCompletion list, int index, int limit)
    {
        var window = Active;
        var (line, caret, anchor, previous) = (TerminalInput, window.Cursor, window.Anchor, window.Completion);
        int start = list.Before.Length;
        var quote = start < line.Length && line[start] is '\'' or '"' ? line[start] : '\0';
        string option = list.Options[index];
        ApplyCompletion(window, list, option, index, quote);
        if (TerminalInput.Length > limit)
        {
            TerminalInput = line;
            window.Select(anchor, caret);
            window.Completion = previous;
            return null;
        }
        // Keep typing inside the closing quote of a directory.
        if ((option.EndsWith('\\') || option.EndsWith('/')) &&
            window.Cursor > 0 && TerminalInput[window.Cursor - 1] is '\'' or '"')
            window.Cursor--;
        var applied = list with { Applied = TerminalInput, Index = index, Caret = window.Cursor };
        window.Completion = list.Options.Length > 1 ? applied : null;
        return applied;
    }
}

internal sealed partial class VirtualTerminal
{
    internal const string FieldRoot = Home + "/station";
    private const string FieldWindowsHome = @"C:\Users\Student";
    private string[] fieldBrief = [];

    internal static VirtualTerminal NewFieldWorkspace(bool windows)
    {
        var shell = new VirtualTerminal { IsPowerShell = windows, fieldTransfers = new(StringComparer.Ordinal) };
        shell.files.Clear();
        shell.directories.RemoveWhere(path => path.StartsWith(Home + "/", StringComparison.Ordinal));
        shell.directories.Add(FieldRoot);
        shell.history.Clear();
        shell.Cwd = FieldRoot;
        return shell;
    }

    internal string FieldPrompt => FollowingLog ? "" : IsPowerShell ? $"PS {FieldWindowsPath(Cwd)}> " : Prompt;
    internal string FieldTitle => IsPowerShell ? "Windows PowerShell" : $"student@ubuntu: {Abbreviate(Cwd)}";
    internal void FieldNote(params string[] lines)
    {
        history.AddRange(lines);
        TrimFieldTranscript();
    }

    internal void TrimFieldTranscript()
    {
        const int limit = 160;
        if (history.Count > limit) history.RemoveRange(0, history.Count - limit);
    }
    internal void FieldClear() => history.Clear();
    internal void SetFieldBrief(string[] lines) => fieldBrief = lines;

    private static readonly string[] FieldWindowsCommands =
    [
        "Add-Content", "Clear-Host", "Copy-Item", "Get-ChildItem", "Get-Command", "Get-Content", "Get-Help",
        "Get-History", "Get-Location", "Measure-Object", "mkdir", "Move-Item", "New-Item",
        "Remove-Item", "Rename-Item", "Select-Object", "Select-String", "Set-Content", "Set-Location",
        "Sort-Object", "Test-Path", "Write-Output"
    ];

    private static readonly Dictionary<string, string> FieldWindowsAliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["gcm"] = "Get-Command",
            ["cat"] = "Get-Content", ["gc"] = "Get-Content", ["type"] = "Get-Content",
            ["cd"] = "Set-Location", ["sl"] = "Set-Location", ["pwd"] = "Get-Location",
            ["ls"] = "Get-ChildItem", ["dir"] = "Get-ChildItem", ["gci"] = "Get-ChildItem",
            ["cp"] = "Copy-Item", ["copy"] = "Copy-Item", ["mv"] = "Move-Item",
            ["move"] = "Move-Item", ["rm"] = "Remove-Item", ["del"] = "Remove-Item",
            ["md"] = "mkdir", ["ren"] = "Rename-Item", ["rni"] = "Rename-Item",
            ["echo"] = "Write-Output", ["clear"] = "Clear-Host", ["cls"] = "Clear-Host",
            ["history"] = "Get-History", ["h"] = "Get-History", ["sls"] = "Select-String",
            ["sort"] = "Sort-Object", ["select"] = "Select-Object", ["measure"] = "Measure-Object"
        };

    internal static string FieldVerb(string word, bool windows) => windows
        ? FieldWindowsAliases.GetValueOrDefault(word, word).ToLowerInvariant()
        : word;

    private static readonly Dictionary<string, string[]> FieldWindowsFlags =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Add-Content"] = ["-Path", "-LiteralPath", "-Value"],
            ["Copy-Item"] = ["-Path", "-LiteralPath", "-Destination", "-Recurse", "-Force"],
            ["Get-ChildItem"] = ["-Path", "-LiteralPath", "-Filter", "-Recurse", "-File", "-Directory", "-Name", "-Force"],
            ["Get-Command"] = ["-Name"],
            ["Get-Content"] = ["-Path", "-LiteralPath", "-Tail", "-TotalCount", "-Raw", "-Wait"],
            ["Measure-Object"] = ["-Line", "-Word", "-Character"],
            ["mkdir"] = ["-Path", "-Force"],
            ["Move-Item"] = ["-Path", "-LiteralPath", "-Destination", "-Force"],
            ["New-Item"] = ["-Path", "-Name", "-ItemType", "-Value", "-Force"],
            ["Remove-Item"] = ["-Path", "-LiteralPath", "-Recurse", "-Force"],
            ["Rename-Item"] = ["-Path", "-LiteralPath", "-NewName"],
            ["Select-Object"] = ["-ExpandProperty", "-First", "-Last"],
            ["Select-String"] = ["-Pattern", "-Path", "-LiteralPath", "-SimpleMatch", "-CaseSensitive", "-NotMatch"],
            ["Set-Content"] = ["-Path", "-LiteralPath", "-Value"],
            ["Set-Location"] = ["-Path", "-LiteralPath"],
            ["Sort-Object"] = ["-Unique", "-Descending", "-CaseSensitive"],
            ["Test-Path"] = ["-Path", "-LiteralPath"],
            ["Write-Output"] = ["-InputObject"]
        };

    private const string FieldSwitches =
        "|-recurse|-force|-file|-directory|-raw|-wait|-line|-word|-character|" +
        "-simplematch|-casesensitive|-notmatch|-unique|-descending|";

    private sealed class FieldArguments
    {
        private readonly Queue<PsWord> positional = new();
        private readonly Dictionary<string, PsWord> named = new(StringComparer.OrdinalIgnoreCase);
        private readonly string command;

        internal FieldArguments(string command, List<PsWord> words)
        {
            this.command = command;
            string[] flags = FieldWindowsFlags.GetValueOrDefault(command) ?? [];
            for (int i = 1; i < words.Count; i++)
            {
                var word = words[i];
                if (word.Quoted || !word.Value.StartsWith('-'))
                {
                    if (word.Items != null && command != "write-output" &&
                        (command != "get-content" || positional.Count != 0))
                        throw Error(command, "здесь ожидается одно значение");
                    positional.Enqueue(word);
                    continue;
                }
                if (command == "select-object" && word.Value.Equals("-Expand", StringComparison.OrdinalIgnoreCase))
                    word = word with { Value = "-ExpandProperty" };
                if (!flags.Contains(word.Value, StringComparer.OrdinalIgnoreCase))
                    throw Error(command, "неподдерживаемый параметр " + word.Value);
                string name = word.Value.ToLowerInvariant();
                bool isSwitch = (name == "-name" && command.Equals("Get-ChildItem",
                    StringComparison.OrdinalIgnoreCase)) || FieldSwitches.Contains("|" + name + "|",
                    StringComparison.Ordinal);
                PsWord value = null;
                if (!isSwitch)
                {
                    if (++i == words.Count || !words[i].Quoted && words[i].Value.StartsWith('-'))
                        throw Error(command, "после " + name + " нужно значение");
                    value = words[i];
                    if (value.Items != null && (command, name) is not
                        (("get-content", "-path" or "-literalpath") or ("write-output", "-inputobject")))
                        throw Error(command, "после " + name + " укажите одно значение");
                }
                if (!named.TryAdd(name, value)) throw Error(command, "параметр повторён " + name);
            }
        }

        internal bool Has(string name) => named.ContainsKey(name);
        internal string Named(string name) => named.GetValueOrDefault(name)?.Value;

        private PsWord Argument(string name) => named.GetValueOrDefault(name) ??
            (positional.TryDequeue(out var value) ? value : null);

        internal string Value(string name, string fallback = null) => Argument(name)?.Value ?? fallback;

        internal string Required(string name) => Value(name) ??
            throw Error(command, "укажите " + name);

        private PsWord PathArgument()
        {
            if (Has("-Path") && Has("-LiteralPath"))
                throw Error(command, "укажите один путь");
            return named.GetValueOrDefault("-LiteralPath") ?? Argument("-Path");
        }

        internal string Path(string fallback = null) => PathArgument()?.Value ?? fallback;

        internal int? Count(string name)
        {
            string value = Named(name);
            if (value == null) return null;
            if (int.TryParse(value, out int result) && result >= 0) return result;
            throw Error(command, "после " + name + " нужно неотрицательное число");
        }

        internal IEnumerable<string> Paths()
        {
            var path = PathArgument() ?? throw Error(command, "укажите путь");
            Check();
            return path.Items ?? [path.Value];
        }

        internal string[] OutputValues()
        {
            if (named.TryGetValue("-InputObject", out var value))
            {
                Check();
                return value.Items?.ToArray() ?? [value.Value];
            }
            if (positional.Count == 1 && positional.Peek().Items is { } items) return items.ToArray();
            if (positional.Any(word => word.Items != null))
                throw Error(command, "вложенные списки объектов не поддерживаются в учебной PowerShell");
            return positional.Select(word => word.Value).ToArray();
        }

        internal void Check()
        {
            if (positional.Count != 0) throw Error(command, "лишние позиционные аргументы");
        }
    }

    private sealed record FieldMeasurement(string Property, FieldSourceVersion[] Sources);

    private sealed record FieldLine(string Text, string Path = null, int Number = 0,
        IReadOnlyDictionary<string, int> Measures = null, FieldRowProof[] Proof = null, FieldMeasurement Measurement = null)
    {
        internal string Display => Path == null ? Text : $"{Path}:{Number}:{Text}";
    }

    internal TerminalCommandResult ExecuteField(string command)
    {
        bool windows = IsPowerShell;
        var comparison = windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string line = command.Trim();
        if (line.Equals("briefing", comparison) || line.Equals("help", comparison) ||
            windows && line.Equals("Get-Help", comparison))
        {
            string[] output = line.Equals("briefing", comparison) ? fieldBrief :
                windows
                    ? ["Файлы: dir, cd, type, copy, move, ren. Папки: mkdir.",
                       "Запись: New-Item, Set-Content, Add-Content, Remove-Item, >, >>.",
                       "gc = Get-Content, sls = Select-String, measure = Measure-Object.",
                       "Пример чтения двух файлов: gc first.txt,second.txt | Sort-Object.",
                       "Get-Command Get-* — узнать команды. Get-History — введённые команды.",
                       "briefing — перечитать задание."]
                    : ["Файлы: ls, cd, cat, cp, mv, mkdir, rm, find.",
                       "Строки: grep, head, tail, sort, uniq, wc. Конвейер соединяется через |.",
                       "Запись: echo, > заменяет файл, >> дописывает к нему.",
                       "briefing — перечитать задание, history — история команд."];
            FieldRemember(command);
            return FieldResult(true, output);
        }

        if (!windows) return Execute(command);
        FieldRemember(command);
        if (line.Length == 0) return FieldResult(true, []);
        try
        {
            string[] output = RunFieldWindows(line, out int skipped);
            return FieldResult(true, output) with { SkippedStages = skipped };
        }
        catch (ArgumentException error) { return FieldResult(false, [error.Message]); }
        catch (RegexMatchTimeoutException)
        {
            return FieldResult(false, ["Select-String: слишком сложное выражение"]);
        }
    }

    internal TerminalCommandResult TryMissionCommand(string command, IReadOnlyList<string> preserved)
    {
        // A failed pipeline can leave intermediate writes behind. Work on a
        // copy so a typo cannot damage the case files or the last valid result.
        var attempt = Clone();
        attempt.fieldReadProof = fieldReadProof?.Fork();
        attempt.fieldBrief = fieldBrief;
        var result = attempt.ExecuteField(command);
        if (!result.Success || PreservedFilesChanged(attempt, preserved))
        {
            FieldRemember(command);
            return FieldResult(false, !result.Success ? result.Output :
                ["Исходные материалы защищены. Работайте с копиями в папке задания."]);
        }

        CopyFieldWorkspaceFrom(attempt);
        return result;
    }

    internal void CopyFieldWorkspaceFrom(VirtualTerminal source)
    {
        CopyLessonWorkspaceFrom(source);
        LoadBuffer(source.CaptureBuffer(), FieldRoot);
        fieldReadProof = source.fieldReadProof?.Fork();
        if (IsPowerShell) return;

        packages.Clear();
        packages.UnionWith(source.packages);
        processes.Clear();
        foreach (var process in source.processes) processes.Add(process.Key, process.Value);
        packagesUpdated = source.packagesUpdated;
        reboots = source.reboots;
        shutdowns = source.shutdowns;
        repository = source.repository;
        branch = source.branch;
        Replace(committed, source.committed);
        Replace(index, source.index);
        commits.Clear();
        commits.AddRange(source.commits);
        branches.Clear();
        foreach (var item in source.branches) branches.Add(item.Key, new(item.Value));
        branchLogs.Clear();
        foreach (var item in source.branchLogs) branchLogs.Add(item.Key, new(item.Value));
    }

    private bool PreservedFilesChanged(VirtualTerminal after, IReadOnlyList<string> preserved)
    {
        foreach (string path in preserved.Prepend(FieldRoot))
        {
            if (directories.Contains(path) != after.directories.Contains(path) ||
                files.GetValueOrDefault(path) != after.files.GetValueOrDefault(path) ||
                modes.GetValueOrDefault(path) != after.modes.GetValueOrDefault(path) ||
                owners.GetValueOrDefault(path) != after.owners.GetValueOrDefault(path))
                return true;
        }

        return false;
    }

    private TerminalCommandResult FieldResult(bool success, string[] output)
    {
        LastSuccess = success;
        LastOutput = output;
        FieldNote(output);
        return new(success, output);
    }

    private void FieldRemember(string command)
    {
        LastCommand = command;
        FieldNote(FieldPrompt + command);
        if (string.IsNullOrWhiteSpace(command)) return;
        commandHistory.Add(command);
        if (commandHistory.Count > 160) commandHistory.RemoveAt(0);
    }

    private static string FieldWindowsPath(string path) => path == Home ? FieldWindowsHome :
        FieldWindowsHome + path[Home.Length..].Replace('/', '\\');

    internal string FieldWorkspacePath(string path) => IsPowerShell
        ? FieldPath("~/station/" + path)
        : FieldRoot + "/" + path;

    private string FieldPath(string input, bool validateNames = false)
    {
        if (string.IsNullOrEmpty(input)) throw Error("path", "укажите путь");
        string path = input.Replace('\\', '/');
        string windowsHome = FieldWindowsHome.Replace('\\', '/');
        if (path.Equals(windowsHome, StringComparison.OrdinalIgnoreCase)) path = Home;
        else if (path.StartsWith(windowsHome + "/", StringComparison.OrdinalIgnoreCase))
            path = Home + path[windowsHome.Length..];
        else if (path.Contains(':') || path.StartsWith('/'))
            throw Error("path", "учебные файлы находятся в " + FieldWindowsHome);
        if (validateNames)
        {
            foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
                if (part is not ("." or "..")) CheckFieldWindowsName(part);
        }
        path = Resolve(path);
        if (!Within(path, Home)) throw Error("path", "путь выходит из пользовательской папки");
        string current = Home;
        foreach (string component in path[Home.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries))
            current = FindFieldChild(current, component) ?? Combine(current, component);
        return current;
    }

    private string FindFieldChild(string directory, string name) => Children(directory)
        .FirstOrDefault(candidate => Name(candidate).Equals(name, StringComparison.OrdinalIgnoreCase));

    private static void CheckFieldWindowsName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.EndsWith(' ') || name.EndsWith('.') ||
            name.Any(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c)))
            throw Error("path", "недопустимое имя: " + name);
        string stem = name.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" || stem.Length == 4 &&
            (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
            "123456789¹²³".Contains(stem[3]))
            throw Error("path", "зарезервированное имя: " + name);
    }

    private void MakeFieldDirectory(string verb, string destination, bool force)
    {
        if (files.ContainsKey(destination) || !force && directories.Contains(destination))
            throw Error(verb, "элемент уже существует");
        for (string parent = Parent(destination); Within(parent, Home); parent = Parent(parent))
            if (files.ContainsKey(parent)) throw Error(verb, "родительский путь является файлом");
        MakeDirectories(["-p", destination]);
    }

    private void RenameFieldItem(string verb, string source, string name)
    {
        CheckFieldWindowsName(name);
        if (!Exists(source)) throw Error(verb, "путь не найден");
        string parent = Parent(source);
        string existing = FindFieldChild(parent, name);
        string destination = Resolve(Combine(parent, name));
        if (existing != null && (existing != source || destination == source))
            throw Error(verb, "элемент с таким именем уже существует");
        CopyMove([source, destination], true);
    }

    private IEnumerable<string> FieldPaths(string input, bool literal = false)
    {
        string path = FieldPath(input);
        if (literal || !Name(path).Contains('*') && !Name(path).Contains('?')) return [path];
        string pattern = Name(path).ToUpperInvariant();
        return Children(Parent(path)).Where(p => Wildcard(Name(p).ToUpperInvariant(), pattern))
            .Order(StringComparer.OrdinalIgnoreCase);
    }

    internal IEnumerable<string> CompleteFieldWord(string prefix, bool command, string verb) =>
        IsPowerShell ? CompleteFieldWindows(prefix, command, verb)
            : CompleteWord(prefix, command, verb).Concat(
                command && "briefing".StartsWith(prefix, StringComparison.Ordinal) ? ["briefing"] : []);

    private IEnumerable<string> CompleteFieldWindows(string prefix, bool command, string verb)
    {
        var comparison = StringComparison.OrdinalIgnoreCase;
        if (command)
            return FieldWindowsCommands.Concat(["briefing"])
                .Where(name => name.StartsWith(prefix, comparison));
        verb = FieldVerb(verb, true);
        if (prefix.StartsWith('-'))
            return (FieldWindowsFlags.GetValueOrDefault(verb) ?? [])
                .Where(name => name.StartsWith(prefix, comparison));
        if (verb == "get-command")
            return FieldWindowsCommands.Where(name => name.StartsWith(prefix, comparison));
        int slash = Math.Max(prefix.LastIndexOf('/'), prefix.LastIndexOf('\\'));
        string folder = prefix[..(slash + 1)];
        string directory;
        try { directory = FieldPath(folder.Length == 0 ? "." : folder); }
        catch (ArgumentException) { return []; }
        string separator = folder.EndsWith('/') ? "/" : "\\";
        if (folder.Length == 0) folder = ".\\";
        return Children(directory).Order(StringComparer.OrdinalIgnoreCase)
            .Where(item => !verb.Equals("Set-Location", comparison) || directories.Contains(item))
            .Select(Name).Where(name => name.StartsWith(prefix[(slash + 1)..], comparison))
            .Select(name => folder + name + (directories.Contains(Combine(directory, name)) ? separator : ""));
    }

    private string[] RunFieldWindows(string line, out int skipped)
    {
        skipped = 0;
        var commands = new List<string>();
        int start = 0;
        char quote = '\0';
        string redirect = null;
        bool append = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quote != '\0')
            {
                if (c != quote) continue;
                if (i + 1 < line.Length && line[i + 1] == quote) i++;
                else quote = '\0';
                continue;
            }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c is not ('|' or '>')) continue;
            commands.Add(line[start..i]);
            if (c == '>')
            {
                append = i + 1 < line.Length && line[i + 1] == '>';
                var target = PowerShellWords(line[(i + (append ? 2 : 1))..]);
                if (target.Count != 1) throw Error("PowerShell", "после > укажите один файл");
                redirect = FieldPath(target[0].Value);
                start = line.Length;
                break;
            }
            start = i + 1;
        }
        if (redirect == null) commands.Add(line[start..]);
        if (commands.Count > 16) throw Error("PowerShell", "слишком длинный конвейер");
        var input = Array.Empty<FieldLine>();
        for (int i = 0; i < commands.Count; i++)
        {
            var words = PowerShellWords(commands[i], allowLists: true);
            if (words.Count == 0 || words[0].Quoted) throw Error("PowerShell", "ожидалось имя команды");
            bool empty = i > 0 && input.Length == 0;
            input = RunFieldWindowsStage(words, input, receivesPipeline: i > 0,
                standAlone: commands.Count == 1 && redirect == null);
            // An aggregate can emit a count even for an empty stream.
            if (empty && input.Length == 0) skipped |= 1 << i;
        }
        if (redirect == null)
        {
            if (lessonSearchTerm != null) lessonSearchScreen = FieldStreamProof(input);
            return input.SelectMany(item => item.Measures == null ? [item.Display] : item.Display.Split('\n')).ToArray();
        }
        FieldWrite(redirect, input, append);
        return [];
    }

    private void FieldWrite(string path, FieldLine[] lines, bool append)
    {
        string prefix = append ? files.GetValueOrDefault(path, "") : "";
        string output = JoinLines(lines.Select(line => line.Display));
        var prior = fieldReadProof?.Saved(path, prefix);
        Write(path, prefix + output);
        if (fieldReadProof != null)
            fieldReadProof.Save(path, prefix + output, prefix, prior, output, FieldStreamProof(lines, display: true));
    }

    private static FieldRowProof[] FieldStreamProof(FieldLine[] lines, bool display = false)
    {
        if (!lines.Any(line => line.Proof != null)) return null;
        return lines.SelectMany(line =>
        {
            string body = display ? line.Display : line.Text;
            bool endsWithNewline = body.EndsWith('\n');
            int count = body.Count(c => c == '\n') + (display || !endsWithNewline ? 1 : 0);
            if (line.Proof == null || body != line.Text) return new FieldRowProof[count];
            if (line.Proof.Length == count) return line.Proof;
            // File output adds a terminator. After a raw object ending in a newline,
            // the extra empty row has no corresponding row in its source.
            return display && endsWithNewline && line.Proof.Length == count - 1
                ? [.. line.Proof, null] : new FieldRowProof[count];
        }).ToArray();
    }

    private IEnumerable<FieldLine> FieldFileLines(string path, int? tail = null, int? first = null,
        bool raw = false, bool numbered = false)
    {
        string body = File(path);
        var proof = fieldReadProof?.Read(path, body);
        if (raw) return body.Length == 0 ? [] : [new FieldLine(body, Proof: proof)];
        var lines = ProofLines(body).Select((text, i) => new FieldLine(text, numbered ? Name(path) : null,
            numbered ? i + 1 : 0, Proof: proof == null ? null : [FieldReadProof.At(proof, i)]));
        return tail is int t ? lines.TakeLast(t) : first is int f ? lines.Take(f) : lines;
    }

    // These input parameters can bind either a literal or each incoming object.
    // With no incoming object, their pipeline stage never processes a value.
    private static bool FieldUsesExplicitInput(string verb, int incoming, bool receivesPipeline)
    {
        if (!receivesPipeline) return true;
        if (incoming > 0)
            throw Error(verb, "входной параметр уже указан. Уберите его или не передавайте объекты по конвейеру");
        return false;
    }

    private FieldLine[] RunFieldWindowsStage(List<PsWord> words, FieldLine[] input, bool receivesPipeline,
        bool standAlone)
    {
        string verb = FieldVerb(words[0].Value, true);
        var args = new FieldArguments(verb, words);
        if (receivesPipeline && verb is "set-location" or "get-childitem" or "get-content" or
            "copy-item" or "move-item" or "rename-item" or "remove-item" or "new-item" or "test-path")
        {
            // In these supported explicit-path forms ProcessRecord runs
            // once per incoming object. An empty stream is not a blank line.
            if (input.Length == 0) return [];
            if (verb != "get-content" && (verb != "new-item" || args.Has("-Value")))
                throw Error(verb, "путь уже задан. Уберите входной конвейер");
        }
        string source, destination;
        string[] output;
        switch (verb)
        {
            case "get-location":
                output = [FieldWindowsPath(Cwd)];
                break;
            case "set-location":
                string next = FieldPath(args.Path("~"));
                if (!directories.Contains(next)) throw Error(verb, "каталог не найден");
                args.Check();
                Cwd = next;
                Version++;
                return [];
            case "get-childitem":
                output = FieldWindowsChildren(args);
                break;
            case "get-content":
                string[] filesToRead = args.Paths().SelectMany(path => FieldPaths(path, args.Has("-LiteralPath"))).ToArray();
                if (filesToRead.Length == 0) throw Error(verb, "файл не найден");
                int? tail = args.Count("-Tail"), first = args.Count("-TotalCount");
                if (tail.HasValue && first.HasValue) throw Error(verb, "выберите -Tail или -TotalCount");
                if (args.Has("-Wait"))
                {
                    if (!standAlone || filesToRead.Length != 1 || args.Has("-Raw") || first.HasValue)
                        throw Error(verb, "для просмотра укажите один журнал и -Wait");
                    StartFollowingLog(filesToRead[0], "Get-Content");
                }
                bool raw = args.Has("-Raw");
                return filesToRead.SelectMany(path => FieldFileLines(path, tail, first, raw)).ToArray();
            case "copy-item":
            case "move-item":
                source = FieldPath(args.Path() ?? throw Error(verb, "укажите источник"));
                destination = FieldPath(args.Required("-Destination"));
                args.Check();
                CopyMove(args.Has("-Recurse") ? ["-r", source, destination] : [source, destination],
                    verb == "move-item");
                return [];
            case "rename-item":
                source = FieldPath(args.Path() ?? throw Error(verb, "укажите путь"), validateNames: true);
                string newName = args.Required("-NewName");
                args.Check();
                RenameFieldItem(verb, source, newName);
                return [];
            case "remove-item":
                source = args.Path() ?? throw Error(verb, "укажите путь");
                var operands = FieldPaths(source, args.Has("-LiteralPath")).ToList();
                args.Check();
                if (operands.Count == 0) throw Error(verb, "путь не найден");
                if (args.Has("-Recurse")) operands.Insert(0, "-r");
                Remove(operands.ToArray());
                return [];
            case "mkdir":
            case "new-item":
                string path = args.Path(verb == "mkdir" ? null : ".") ??
                    throw Error(verb, "укажите путь");
                string name = args.Named("-Name");
                string type = verb == "mkdir" ? "Directory" : args.Named("-ItemType") ?? "File";
                args.Check();
                bool directory = type.Equals("Directory", StringComparison.OrdinalIgnoreCase);
                destination = FieldPath(name == null ? path : path.TrimEnd('/', '\\') + "\\" + name,
                    validateNames: directory);
                if (directory)
                {
                    MakeFieldDirectory(verb, destination, args.Has("-Force"));
                }
                else if (type.Equals("File", StringComparison.OrdinalIgnoreCase))
                {
                    if (!args.Has("-Force") && Exists(destination))
                        throw Error(verb, "элемент уже существует");
                    Write(destination, args.Named("-Value") ?? "");
                }
                else throw Error(verb, "доступны -ItemType Directory и File");
                output = [FieldWindowsPath(destination)];
                break;
            case "set-content":
            case "add-content":
                destination = FieldPath(args.Path() ?? throw Error(verb, "укажите файл"));
                string value = args.Value("-Value");
                args.Check();
                if (value == null)
                {
                    if (!receivesPipeline) throw Error(verb, "укажите -Value или передайте строки по конвейеру");
                    if (input.Length == 0) return [];
                }
                else if (!FieldUsesExplicitInput(verb, input.Length, receivesPipeline)) return [];
                FieldWrite(destination, value == null ? input : [new FieldLine(value)], verb == "add-content");
                return [];
            case "test-path":
                output = [Exists(FieldPath(args.Path() ?? throw Error(verb, "укажите путь")))
                    ? "True" : "False"];
                break;
            case "select-string":
                return FieldSelectString(verb, args, input, receivesPipeline);
            case "select-object":
                return FieldSelectObject(verb, args, input);
            case "sort-object":
                var comparer = args.Has("-CaseSensitive") ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
                IEnumerable<FieldLine> sorted = args.Has("-Descending")
                    ? input.OrderByDescending(item => item.Text, comparer)
                    : input.OrderBy(item => item.Text, comparer);
                if (args.Has("-Unique")) sorted = sorted.DistinctBy(item => item.Text, comparer);
                args.Check();
                if (fieldReadProof == null) return sorted.ToArray();
                var operations = RowOperation.Sort | (args.Has("-Unique") ? RowOperation.Deduplicate : RowOperation.None);
                return sorted.Select(item => item.Proof == null ? item : item with
                    { Proof = item.Proof.Select(row => FieldReadProof.Mark(row, operations)).ToArray() }).ToArray();
            case "measure-object":
                var measured = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (args.Has("-Line"))
                    measured["Lines"] = input.Sum(item => item.Text.Count(c => c == '\n') +
                        (item.Text.Length == 0 || item.Text.EndsWith('\n') ? 0 : 1));
                if (args.Has("-Word"))
                    measured["Words"] = input.Sum(item => item.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length);
                if (args.Has("-Character")) measured["Characters"] = input.Sum(item => item.Text.Length);
                args.Check();
                if (measured.Count == 0)
                {
                    measured["Count"] = input.Length;
                    var count = fieldReadProof != null && input.All(item => !item.Text.Contains('\n'))
                        ? new FieldMeasurement("Count", FieldReadProof.Measured(FieldStreamProof(input))) : null;
                    return [new FieldLine($"Count : {input.Length}", Measures: measured, Measurement: count)];
                }
                var measurement = fieldReadProof != null && measured.ContainsKey("Lines")
                    ? new FieldMeasurement("Lines", FieldReadProof.Measured(FieldStreamProof(input))) : null;
                return [new FieldLine(string.Join("\n", measured.Select(pair => $"{pair.Key,-11}: {pair.Value}")),
                    Measures: measured, Measurement: measurement)];
            case "write-output":
                output = args.OutputValues();
                if (output.Length == 0)
                {
                    if (receivesPipeline) return input;
                    throw Error(verb, "укажите значение или передайте объекты по конвейеру");
                }
                return FieldUsesExplicitInput(verb, input.Length, receivesPipeline)
                    ? output.Select(item => new FieldLine(item)).ToArray() : [];
            case "get-command":
                // Show only commands actually available on the virtual workstation.
                string pattern = args.Value("-Name", "*").ToUpperInvariant();
                output = FieldWindowsCommands.Where(name => Wildcard(name.ToUpperInvariant(), pattern)).ToArray();
                if (output.Length == 0 && !pattern.Contains('*') && !pattern.Contains('?'))
                    throw Error(verb, "команда не найдена в учебной PowerShell");
                break;
            case "get-history":
                output = commandHistory.Select((command, index) => $"{index + 1}  {command}").ToArray();
                break;
            case "clear-host":
                args.Check();
                FieldClear();
                return [];
            default:
                throw Error(verb, "команда не поддерживается в учебной PowerShell. Введите help.");
        }
        args.Check();
        return output.Select(item => new FieldLine(item)).ToArray();
    }

    private string[] FieldWindowsChildren(FieldArguments args)
    {
        string[] roots = FieldPaths(args.Path("."), args.Has("-LiteralPath")).ToArray();
        string pattern = args.Named("-Filter")?.ToUpperInvariant();
        var output = new List<string>();
        foreach (string root in roots)
        {
            if (!Exists(root)) throw Error("Get-ChildItem", "путь не найден");
            var entries = !directories.Contains(root) ? [root] : args.Has("-Recurse")
                ? files.Keys.Concat(directories).Where(item => item != root && Within(item, root))
                : Children(root);
            string Display(string item)
            {
                if (!args.Has("-Recurse"))
                    return Name(item) + (directories.Contains(item) && !args.Has("-Name") ? "\\" : "");
                if (!args.Has("-Name")) return FieldWindowsPath(item);
                return item == root ? Name(item) : item[(root.Length + 1)..].Replace('/', '\\');
            }
            output.AddRange(entries.Where(item => args.Has("-Force") || !Name(item).StartsWith('.'))
                .Where(item => pattern == null || Wildcard(Name(item).ToUpperInvariant(), pattern))
                .Where(item => !args.Has("-File") || files.ContainsKey(item))
                .Where(item => !args.Has("-Directory") || directories.Contains(item))
                .Order(StringComparer.OrdinalIgnoreCase).Select(Display));
        }
        return output.ToArray();
    }

    private FieldLine[] FieldSelectString(string verb, FieldArguments args, FieldLine[] input, bool receivesPipeline)
    {
        if (lessonSearchTerm != null) lessonSearchInvoked = true;
        string pattern = args.Required("-Pattern");
        string source = args.Path();
        args.Check();
        if (source == null && !receivesPipeline)
            throw Error(verb, "укажите файл или передайте строки по конвейеру");
        if (source != null && !FieldUsesExplicitInput(verb, input.Length, receivesPipeline)) return [];
        bool exact = args.Has("-SimpleMatch");
        bool caseSensitive = args.Has("-CaseSensitive");
        var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        Regex matcher = null;
        if (!exact)
        {
            try
            {
                matcher = new Regex(pattern, RegexOptions.CultureInvariant |
                    (caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase),
                    TimeSpan.FromMilliseconds(50));
            }
            catch (ArgumentException) { throw Error(verb, "неверное регулярное выражение"); }
        }
        IEnumerable<FieldLine> numbered = source == null
            ? input.Select((item, index) => item.Number > 0 ? item :
                new FieldLine(item.Text, null, index + 1, Proof: item.Proof))
            : FieldPaths(source, args.Has("-LiteralPath")).SelectMany(path => FieldFileLines(path, numbered: true));
        bool Matches(string line) => exact ? line.Contains(pattern, comparison) : matcher.IsMatch(line);
        bool inverted = args.Has("-NotMatch");
        var found = numbered.Where(item => Matches(item.Text) != inverted);
        if (lessonSearchTerm != null)
            found = found.Select(item => item.Proof is [var origin] ? item with
                { Proof = [LessonMatchedRow(origin, item.Text, Matches, inverted)] } : item);
        return found.ToArray();
    }

    private static FieldLine[] FieldSelectObject(string verb, FieldArguments args, FieldLine[] input)
    {
        IEnumerable<FieldLine> selected = input;
        if (args.Count("-First") is int first) selected = selected.Take(first);
        if (args.Count("-Last") is int last) selected = selected.TakeLast(last);
        string property = args.Named("-ExpandProperty");
        args.Check();
        if (property == null) return selected.ToArray();
        return selected.Select(item => item.Measures?.TryGetValue(property, out int measure) == true
            ? new FieldLine(measure.ToString(), Proof: item.Measurement is { } computed &&
                string.Equals(computed.Property, property, StringComparison.OrdinalIgnoreCase)
                ? FieldReadProof.Counted(computed.Sources) : null)
            : property.ToLowerInvariant() switch
        {
            "line" when item.Number > 0 => new FieldLine(item.Text, Proof: item.Proof),
            "linenumber" when item.Number > 0 => new FieldLine(item.Number.ToString()),
            "path" when item.Number > 0 => new FieldLine(item.Path ?? "InputStream"),
            _ => throw Error(verb, "свойство не найдено: " + property)
        }).ToArray();
    }
}
