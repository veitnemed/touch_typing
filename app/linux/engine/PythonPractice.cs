using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

// This is a keyboard exercise. Source never goes through a Python interpreter,
// package loader or shell, even when the pasted file contains executable code.
internal static class PythonPractice
{
    internal const string Mode = "CodeCustom";
    internal const int MaxLength = 16_000;
    internal const int MaxSnippets = 30;

    internal static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
    private static string Spaces(string text) => text.Replace("\t", "    ");
    private static int Indent(string line) => line.Length - line.TrimStart(' ').Length;

    internal static string Target(string text)
    {
        text = Normalize(text);
        var issues = Inspect(text, out _);
        if (issues.Length > 0)
            throw new ArgumentException($"Строка {issues[0].Line}, столбец {issues[0].Column}. {issues[0].Message}");
        return Spaces(text);
    }

    internal static object Check(string text)
    {
        text = Normalize(text);
        var issues = Inspect(text, out var info);
        var formattedText = info == null ? text : Format(Spaces(text), info);
        return new { issues, formattedText, changed = formattedText != text,
            formattedIssues = formattedText == text ? issues : Inspect(formattedText, out _) };
    }

    private static PythonSnippetIssue[] Inspect(string text, out PythonSnippetLine[] info)
    {
        info = null;
        if (string.IsNullOrWhiteSpace(text)) return [new(1, 1, 1, "Вставьте фрагмент Python.")];
        if (text.Length > MaxLength || Spaces(text).Length > MaxLength)
            return [new(1, 1, 1, "Выберите фрагмент до 16 000 знаков.")];
        var issues = PythonSnippetCheck.Check(text, out info).ToList();
        var lines = text.Split('\n');
        int pending = -1, start = 0;
        for (int i = 0; i < lines.Length && issues.Count < 32; i++)
        {
            string line = lines[i];
            int column = 0;
            foreach (var rune in line.EnumerateRunes())
            {
                column++;
                if (rune.Value == '\t' || rune.IsBmp && TypingKeyboard.Supports((char)rune.Value)) continue;
                issues.Add(new(i + 1, column, 1, $"Символ «{rune}» недоступен на клавиатуре RU/EN."));
                break;
            }
            if (!info[i].Continuation && info[i].HasCode)
            {
                start = i;
                if (pending >= 0 && Indent(Spaces(line)) <= Indent(Spaces(lines[pending])))
                    issues.Add(new(i + 1, line.Length - line.TrimStart().Length + 1, 1, "Добавьте отступ в начале строки."));
                pending = -1;
            }
            if (info[i].EndsWithColon && Block(lines[start]) != "") pending = start;
        }
        if (pending >= 0 && issues.Count == 0)
            issues.Add(new(pending + 1, 1, 1, "После заголовка нужна строка с отступом."));
        return issues.OrderBy(x => x.Line).ThenBy(x => x.Column).Take(32).ToArray();
    }

    private static string Block(string line)
    {
        string body = line.TrimStart();
        if (body.StartsWith("async ", StringComparison.Ordinal)) body = body[6..].TrimStart();
        int end = 0;
        while (end < body.Length && char.IsAsciiLetter(body[end])) end++;
        var word = body[..end];
        return word is "def" or "class" or "if" or "elif" or "else" or "for" or "while" or
            "try" or "except" or "finally" or "with" or "match" or "case" ? word : "";
    }

    // Infer only the suggestion. A complete loss of indentation is ambiguous,
    // so never rewrite the editor behind a manual change or a saved snippet.
    private static string Format(string text, PythonSnippetLine[] info)
    {
        var lines = text.Split('\n');
        var code = Enumerable.Range(0, lines.Length).Where(i => info[i].HasCode && !info[i].Continuation).ToArray();
        if (code.Length == 0) return text;
        int margin = code.Min(i => Indent(lines[i]));
        bool flat = code.All(i => Indent(lines[i]) == margin);
        var blocks = new List<(string Kind, int Indent)>();
        int offset = 0, start = code[0], depth = 0;
        bool opened = false;
        for (int i = 0; i < lines.Length; i++)
        {
            if (info[i].InString) continue;
            string body = lines[i].TrimStart(' ');
            int original = Math.Max(0, Indent(lines[i]) - margin);
            int indent = original;
            if (body.Length == 0) { lines[i] = ""; continue; }
            if (info[i].Continuation)
            {
                int minimum = body[0] is ')' or ']' or '}' ? depth : depth + 4;
                if (original == 0) indent = minimum;
            }
            else if (info[i].HasCode)
            {
                start = i;
                var keyword = Block(body);
                if (flat)
                {
                    int parent = keyword switch
                    {
                        "elif" => blocks.FindLastIndex(b => b.Kind is "if" or "elif"),
                        "else" => blocks.FindLastIndex(b => b.Kind is "if" or "elif" or "for" or "while" or "except"),
                        "except" or "finally" => blocks.FindLastIndex(b => b.Kind is "try" or "except" or "else"),
                        "case" => blocks.FindLastIndex(b => b.Kind == "case"),
                        "class" => 0,
                        "def" => blocks.Count > 0 && blocks[0].Kind == "class" ? 1 : 0,
                        _ => -1
                    };
                    if (parent >= 0 && parent < blocks.Count) blocks.RemoveRange(parent, blocks.Count - parent);
                    indent = blocks.Count * 4;
                    if (body is "return" or "break" or "continue" or "pass" || body.StartsWith("return ", StringComparison.Ordinal))
                        if (blocks.Count > 0) blocks.RemoveAt(blocks.Count - 1);
                }
                else
                {
                    if (!opened && original == 0 && (keyword is "def" or "class" || body.StartsWith('@'))) offset = 0;
                    if (opened && original + offset <= depth) offset = depth + 4 - original;
                    indent = original + offset;
                }
                depth = indent;
                opened = false;
            }
            else if (flat) indent = blocks.Count * 4;
            if (indent > 512) return text;
            lines[i] = new string(' ', indent) + body;
            if (info[i].EndsWithColon && Block(lines[start]) is { Length: > 0 } kind)
            {
                opened = true;
                if (flat) blocks.Add((kind, depth));
            }
        }
        string formatted = string.Join('\n', lines);
        return formatted.Length <= MaxLength ? formatted : text;
    }
}

internal sealed partial class PracticeService
{
    private object PythonSnippetCommand(JsonElement message, string command)
    {
        string text = Text(message, "codeText");
        if (command == "typing-check-python") return PythonPractice.Check(text);
        string title = Bounded(Text(message, "title"), 60, "Введите название от 1 до 60 знаков.");
        if (title.Any(char.IsControl)) throw new ArgumentException("В названии есть управляющие символы.");
        bool delete = command == "typing-delete-python";
        text = PythonPractice.Normalize(text);
        if (!delete && (string.IsNullOrWhiteSpace(text) || text.Length > PythonPractice.MaxLength ||
            text.Any(c => char.IsControl(c) && c is not ('\t' or '\n'))))
            throw new ArgumentException("Вставьте код от 1 до 16 000 знаков без управляющих символов.");
        Save(current =>
        {
            var snippets = current.PythonSnippets ??= [];
            int index = snippets.FindIndex(s => string.Equals(s?.Title, title, StringComparison.OrdinalIgnoreCase));
            if (delete)
            {
                if (index < 0) throw new ArgumentException("Фрагмент уже удалён.");
                snippets.RemoveAt(index);
                return;
            }
            var entry = new PythonUserSnippet { Title = title, CodeText = text };
            if (index >= 0)
            {
                if (!Flag(message, "overwrite")) throw new ArgumentException("Это название уже занято.");
                snippets[index] = entry;
                return;
            }
            if (snippets.Count >= PythonPractice.MaxSnippets) throw new ArgumentException("В библиотеке уже 30 фрагментов.");
            snippets.Add(entry);
        });
        if (store.Error is { } error)
        {
            profile = store.ReadCommitted(profile);
            throw new InvalidOperationException(error);
        }
        return Library();
    }
}
