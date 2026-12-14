using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TouchTypingStudio;

internal sealed record ShellCompletion(string Before, string After, string[] Options, int Index, string Applied, int Caret, bool CycleOnly = false);

internal sealed partial class LabScene
{
    // Completion edits only the token containing the caret. The rest of the
    // line, including later arguments and following pipeline stages, is kept.
    private bool CompleteTerminalLine(LabWindow window, bool backwards)
    {
        string line = TerminalInput;
        int caret = Math.Clamp(window.Cursor, 0, line.Length);
        var current = window.Completion;
        if (current != null && current.Applied == line && current.Caret == caret && current.Options.Length > 1)
        {
            if (Terminal.IsPowerShell)
            {
                int delta = backwards ? -1 : 1;
                int next = (current.Index + current.Options.Length + delta) % current.Options.Length;
                ApplyCompletion(window, current, current.Options[next], next);
            }
            return true;
        }

        var (start, end, command, argument, prefix) = ShellTokenAt(line, caret, Terminal.IsPowerShell);
        var matches = Terminal.CompleteWord(prefix, command, argument).ToArray();
        var completion = new ShellCompletion(line[..start], line[end..], matches, -1, line, caret);
        if (matches.Length == 0)
        {
            window.Completion = completion;
            window.Status = "";
            Version++;
            return true;
        }
        if (Terminal.IsPowerShell || matches.Length == 1)
        {
            int index = backwards ? matches.Length - 1 : 0;
            ApplyCompletion(window, completion, matches[index], index);
        }
        else
        {
            string common = matches[0];
            foreach (var option in matches.Skip(1))
            {
                int length = Math.Min(common.Length, option.Length);
                int equal = 0;
                while (equal < length && common[equal] == option[equal]) equal++;
                if (equal > 0 && char.IsHighSurrogate(common[equal - 1])) equal--;
                common = common[..equal];
            }
            if (common.Length > prefix.Length) ApplyCompletion(window, completion, common, -1);
            else
            {
                window.Completion = completion;
                window.Status = "";
                Version++;
            }
        }
        return true;
    }

    private void ApplyCompletion(LabWindow window, ShellCompletion source, string option, int index, char quote = '\0')
    {
        string token = Terminal.IsPowerShell
            ? option.Any(c => char.IsWhiteSpace(c) || "'\"|<>;&()$`,".Contains(c)) ? "'" + option.Replace("'", "''") + "'" : option
            : string.Concat(option.EnumerateRunes().Select(c =>
                Rune.IsLetterOrDigit(c) || !Rune.IsWhiteSpace(c) && !c.IsAscii || c.IsAscii && "-_/~.".Contains((char)c.Value)
                    ? c.ToString() : "\\" + c));
        if (Terminal.IsPowerShell && quote == '"' && option.IndexOfAny(['"', '$', '`']) < 0)
            token = "\"" + option + "\"";
        string applied = source.Before + token + source.After;
        TerminalInput = applied;
        window.Cursor = source.Before.Length + token.Length;
        window.Completion = source.Options.Length > 1 ? source with { Index = index, Applied = applied, Caret = window.Cursor } : null;
        window.Status = "";
        Version++;
    }

    private static (int Start, int End, bool Command, string Verb, string Prefix) ShellTokenAt(string line, int caret, bool powershell, bool allowLists = false)
    {
        char quote = '\0';
        int start = 0;
        bool expectingCommand = true;
        bool command = true;
        string verb = "";
        var decoded = new StringBuilder();
        string prefix = "";
        for (int i = 0; i <= line.Length; i++)
        {
            if (i == caret) prefix = decoded.ToString();
            char ch = i < line.Length ? line[i] : '\0';
            bool separator = quote == '\0' && (char.IsWhiteSpace(ch) || ch == '|' ||
                (allowLists && ch == ',') || (!powershell && ch is '<' or '>'));
            if (i == line.Length || separator)
            {
                if (i >= caret) return (start, i, command, verb, prefix);
                if (i > start && expectingCommand) { verb = decoded.ToString(); expectingCommand = false; }
                if (ch == '|') { verb = ""; expectingCommand = true; }
                if (ch is '<' or '>') expectingCommand = false;
                start = i + 1;
                command = expectingCommand;
                decoded.Clear();
                continue;
            }
            if (!powershell && ch == '\\' && quote != '\'' && i + 1 < line.Length &&
                (quote != '"' || "\"\\$`\n".Contains(line[i + 1])))
            {
                if (i + 1 == caret) prefix = decoded.ToString();
                decoded.Append(line[++i]);
            }
            else if ((ch == '\'' || ch == '"') && quote == '\0') quote = ch;
            else if (ch == quote)
            {
                if (powershell && i + 1 < line.Length && line[i + 1] == quote)
                {
                    if (i + 1 == caret) prefix = decoded.ToString();
                    decoded.Append(ch); i++;
                }
                else quote = '\0';
            }
            else decoded.Append(ch);
        }
        return (start, line.Length, command, verb, prefix);
    }
}

internal sealed partial class VirtualTerminal
{
    private static readonly string[] CommonShellCommands =
        ["apt", "cat", "cd", "chmod", "chown", "clear", "cp", "date", "echo", "find", "grep", "head", "history", "id",
          "kill", "less", "ls", "mkdir", "mv", "ps", "pwd", "reboot", "rm", "rmdir", "shutdown", "sort", "sudo",
          "tail", "top", "touch", "uname", "uniq", "wc", "whoami"];

    internal IEnumerable<string> CompleteWord(string prefix, bool command, string verb)
    {
        var comparison = IsPowerShell ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (command)
        {
            string[] names = IsPowerShell
                ? trainingVolumes.Length != 0 ? ["Get-PSDrive"]
                    : DeliveryLesson == "sync" ? ["Get-Content", "robocopy"]
                    : DeliveryLesson == "hash" ? ["Get-Content", "Get-FileHash"]
                    : ["Get-Content", "Select-String"]
                : trainingVolumes.Length != 0 ? ["cd", "df", "pwd"]
                    : DeliveryLesson == "sync" ? ["cat", "rsync"]
                    : DeliveryLesson == "hash" ? ["cat", "sha256sum"]
                    : CommonShellCommands.Concat(packages.Contains("git") ? ["git"] : Array.Empty<string>())
                        .Concat(packages.Contains("tree") ? ["tree"] : Array.Empty<string>())
                        .Concat(lessonUnitTests.Count > 0 ? ["python", "python3"] : Array.Empty<string>()).ToArray();
            return names.Where(name => name.StartsWith(prefix, comparison)).Order(StringComparer.OrdinalIgnoreCase);
        }
        if (IsPowerShell && DeliveryLesson.Length == 0)
        {
            if (trainingVolumes.Length != 0)
                return (prefix.StartsWith('-') ? ["-Name"] : trainingVolumes.Select(volume => volume.Name))
                    .Where(name => name.StartsWith(prefix, comparison));
            if (prefix.StartsWith('-'))
            {
                string[] parameters = verb.Equals("Select-String", comparison)
                    ? ["-CaseSensitive", "-LiteralPath", "-Path", "-Pattern", "-SimpleMatch"]
                    : verb.Equals("Get-Content", comparison) ? ["-LiteralPath", "-Path", "-Tail", "-Wait"] : [];
                return parameters.Where(name => name.StartsWith(prefix, comparison));
            }
        }
        if (!IsPowerShell && verb == "sudo")
            return CommonShellCommands.Where(name => name.StartsWith(prefix, comparison));
        var paths = Complete(prefix);
        return !IsPowerShell && verb == "cd" ? paths.Where(path => path.EndsWith('/')) : paths;
    }
}
