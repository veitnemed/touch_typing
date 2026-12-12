using System;
using System.Linq;

namespace TouchTypingStudio;

internal enum SelectionAction { Line, Copy, Paste, Left, Right, Up, Down, Previous, Next, Recent }

internal sealed class SelectionEditor
{
    internal const int Total = 20;

    private sealed record Document(string Name, string Text, string Note, int Anchor, int Caret,
        int? DesiredColumn = null);

    private readonly record struct Clipboard(string Text, int Source, bool Pasted);
    private readonly record struct Step(SelectionAction Action, int Count);

    private readonly record struct EditorState(Document[] Documents, int Active, int Recent,
        Clipboard? Clipboard = null)
    {
        internal Document Current => Documents[Active];

        internal EditorState Edit(Document document)
        {
            var updated = (Document[])Documents.Clone();
            updated[Active] = document;
            return this with { Documents = updated };
        }
    }

    private readonly Step[] steps;
    private EditorState state;

    internal SelectionEditor(Random random)
    {
        var documents = new[]
        {
            Open("main.py", "# Print one title per line.", """
                # Task list CLI
                # Run with python main.py.
                from storage import load_tasks


                # Print one title per line.
                def main():
                    for task in load_tasks():
                        print(task.title)


                if __name__ == "__main__":
                    main()
                """),
            Open("model.py", "# Titles are plain strings.", """
                # Task model
                # The CLI and storage use this type.
                from dataclasses import dataclass


                # Titles are plain strings.
                @dataclass
                class Task:
                    title: str
                """),
            Open("storage.py", "# Store titles in a JSON array.", """
                # Task storage
                # Keep tasks in a local file.
                import json
                from pathlib import Path
                from model import Task

                # Store titles in a JSON array.
                DATA = Path("tasks.json")


                def load_tasks():
                    if not DATA.exists():
                        return []
                    titles = json.loads(DATA.read_text())
                    return [Task(title) for title in titles]
                """)
        };
        int active = random.Next(documents.Length);
        state = new EditorState(documents, active, (active + documents.Length - 1) % documents.Length);

        steps = BuildPlan(state, random);
        Remaining = steps[0].Count;
    }

    internal int Active => state.Active;
    internal int RecentIndex => state.Recent;
    internal object Files => state.Documents.Select(file => new
    {
        name = file.Name, text = file.Text, anchor = file.Anchor, caret = file.Caret
    }).ToArray();
    internal SelectionAction Action => steps[Finished ? Total - 1 : Solved].Action;
    internal int Remaining { get; private set; }
    internal int Solved { get; private set; }
    internal bool Finished => Solved == Total;

    internal string Task => Finished ? "" : Action switch
    {
        SelectionAction.Line => LineTask(state.Current),
        SelectionAction.Copy => "Скопируйте выделенный фрагмент",
        SelectionAction.Paste => $"Вставьте скопированный фрагмент в {state.Current.Name}",
        SelectionAction.Left => ExtendTask("влево", "символ", "символа", "символов"),
        SelectionAction.Right => ExtendTask("вправо", "символ", "символа", "символов"),
        SelectionAction.Up => ExtendTask("вверх", "строку", "строки", "строк"),
        SelectionAction.Down => ExtendTask("вниз", "строку", "строки", "строк"),
        SelectionAction.Previous => $"Перейдите на соседнюю вкладку слева ({DestinationName(Action)})",
        SelectionAction.Next => $"Перейдите на соседнюю вкладку справа ({DestinationName(Action)})",
        SelectionAction.Recent => $"Вернитесь к предыдущей активной вкладке ({DestinationName(Action)})",
        _ => throw new InvalidOperationException()
    };

    internal void Apply()
    {
        if (Finished) return;

        state = ApplyAtom(state, Action);
        if (--Remaining > 0) return;

        Solved++;
        if (!Finished)
            Remaining = steps[Solved].Count;
    }

    private static Step[] BuildPlan(EditorState position, Random random)
    {
        bool clockwise = random.Next(2) == 0;
        var forward = clockwise ? SelectionAction.Next : SelectionAction.Previous;
        var backward = clockwise ? SelectionAction.Previous : SelectionAction.Next;

        // The two transfers leave an empty selection for expanding backwards
        // and a whole-line selection for expanding forwards.
        Step[] plan =
        [
            new(SelectionAction.Line, 1), new(SelectionAction.Copy, 1), new(forward, 1), new(SelectionAction.Paste, 1),
            new(SelectionAction.Line, 1), new(SelectionAction.Copy, 1), new(forward, 1), new(SelectionAction.Paste, 1),
            new(SelectionAction.Left, 1), new(SelectionAction.Up, 1), new(SelectionAction.Left, 1), new(SelectionAction.Up, 1),
            new(backward, 1), new(SelectionAction.Right, 1), new(SelectionAction.Down, 1), new(SelectionAction.Right, 1),
            new(SelectionAction.Down, 1), new(SelectionAction.Recent, 1), new(backward, 1), new(SelectionAction.Recent, 1)
        ];

        var candidate = new Step[Total];
        for (int attempt = 0; attempt < 64; attempt++)
        {
            int from = random.Next(Total);
            int to = random.Next(Total);
            if (from == to) continue;

            plan.CopyTo(candidate, 0);
            if (attempt % 2 == 0)
            {
                (candidate[from], candidate[to]) = (candidate[to], candidate[from]);
            }
            else
            {
                if (from < to)
                    Array.Copy(plan, from + 1, candidate, from, to - from);
                else
                    Array.Copy(plan, to, candidate, to + 1, from - to);
                candidate[to] = plan[from];
            }
            if (CanComplete(position, candidate))
                (plan, candidate) = (candidate, plan);
        }

        for (int index = 0; index < plan.Length; index++)
        {
            var original = plan[index];
            int maximum = original.Action switch
            {
                SelectionAction.Left or SelectionAction.Right => 5,
                SelectionAction.Up or SelectionAction.Down => 3,
                _ => 1
            };
            if (maximum == 1) continue;

            plan[index] = original with { Count = random.Next(1, maximum + 1) };
            if (!CanComplete(position, plan))
                plan[index] = original;
        }
        return plan;
    }

    private static bool CanComplete(EditorState position, Step[] plan)
    {
        bool switched = false;
        SelectionAction? previous = null;
        foreach (var step in plan)
        {
            if (step.Action == previous || (step.Action == SelectionAction.Recent && !switched) ||
                step.Count > Available(position, step.Action))
                return false;
            for (int atom = 0; atom < step.Count; atom++)
                position = ApplyAtom(position, step.Action);
            switched |= step.Action is SelectionAction.Previous or SelectionAction.Next;
            previous = step.Action;
        }
        return true;
    }

    private static int Available(EditorState position, SelectionAction action)
    {
        var file = position.Current;
        string text = file.Text;
        var clipboard = position.Clipboard;
        switch (action)
        {
            case SelectionAction.Line:
                var expanded = SelectWholeLines(file);
                return (expanded.Anchor != Math.Min(file.Anchor, file.Caret) ||
                        expanded.Caret != Math.Max(file.Anchor, file.Caret)) &&
                    !text.AsSpan(expanded.Anchor, expanded.Caret - expanded.Anchor).Trim().IsEmpty ? 1 : 0;
            case SelectionAction.Copy:
                return clipboard is not { Pasted: false } && position.Active != clipboard?.Source &&
                    Selected(file) == file.Note ? 1 : 0;
            case SelectionAction.Paste:
                return clipboard is { Pasted: false } copied && copied.Source != position.Active &&
                    IsPastePosition(file) && !text.Contains(copied.Text, StringComparison.Ordinal) ? 1 : 0;
            case SelectionAction.Left:
                return file.Caret <= file.Anchor ? Math.Min(file.Caret, 5) : 0;
            case SelectionAction.Right:
                return file.Caret >= file.Anchor ? Math.Min(text.Length - file.Caret, 5) : 0;
            case SelectionAction.Up:
                return file.Caret <= file.Anchor ? Math.Min(LineNumber(text, file.Caret) - 1, 3) : 0;
            case SelectionAction.Down:
                return file.Caret >= file.Anchor ? Math.Min(LineNumber(text, text.Length) - LineNumber(text, file.Caret), 3) : 0;
            default:
                return 1;
        }
    }

    private static EditorState ApplyAtom(EditorState position, SelectionAction action)
    {
        var file = position.Current;
        switch (action)
        {
            case SelectionAction.Line:
                return position.Edit(SelectWholeLines(file));
            case SelectionAction.Copy:
                return position with { Clipboard = new Clipboard(Selected(file), position.Active, false) };
            case SelectionAction.Paste:
                var copied = position.Clipboard.Value;
                return position.Edit(Paste(file, copied.Text)) with { Clipboard = copied with { Pasted = true } };
            case SelectionAction.Left:
                return position.Edit(file with { Caret = file.Caret - 1, DesiredColumn = null });
            case SelectionAction.Right:
                return position.Edit(file with { Caret = file.Caret + 1, DesiredColumn = null });
            case SelectionAction.Up:
                return position.Edit(MoveVertically(file, -1));
            case SelectionAction.Down:
                return position.Edit(MoveVertically(file, 1));
            default:
                return position with { Active = Destination(position, action), Recent = position.Active };
        }
    }

    private static Document Open(string name, string textNote, string text)
    {
        string note = textNote + "\n";
        text = text.ReplaceLineEndings("\n");
        int offset = text.IndexOf(note, StringComparison.Ordinal);
        return new Document(name, text + "\n", note, offset, offset);
    }

    private static Document SelectWholeLines(Document file)
    {
        int anchor = StartOfLine(file.Text, Math.Min(file.Anchor, file.Caret));
        int end = EndOfLine(file.Text, Math.Max(file.Anchor, file.Caret));
        return file with { Anchor = anchor, Caret = Math.Min(end + 1, file.Text.Length), DesiredColumn = null };
    }

    private static Document MoveVertically(Document file, int direction)
    {
        int start = StartOfLine(file.Text, file.Caret);
        int column = file.DesiredColumn ?? file.Caret - start;
        int targetStart = direction < 0 ? StartOfLine(file.Text, start - 1) : EndOfLine(file.Text, file.Caret) + 1;
        int caret = Math.Min(targetStart + column, EndOfLine(file.Text, targetStart));
        return file with { Caret = caret, DesiredColumn = column };
    }

    private static Document Paste(Document file, string text)
    {
        int start = Math.Min(file.Anchor, file.Caret);
        int end = Math.Max(file.Anchor, file.Caret);
        int caret = start + text.Length;
        return file with { Text = file.Text[..start] + text + file.Text[end..],
            Anchor = caret, Caret = caret, DesiredColumn = null };
    }

    private static int NoteStart(Document file) => file.Text.IndexOf(file.Note, StringComparison.Ordinal);
    private static bool IsPastePosition(Document file) => file.Anchor == file.Caret && file.Caret == NoteStart(file);
    private static string Selected(Document file) => file.Text[Math.Min(file.Anchor, file.Caret)..Math.Max(file.Anchor, file.Caret)];
    private static int StartOfLine(string text, int offset) => offset == 0 ? 0 : text.LastIndexOf('\n', offset - 1) + 1;

    private static int EndOfLine(string text, int offset)
    {
        int end = text.IndexOf('\n', offset);
        return end < 0 ? text.Length : end;
    }

    private static int LineNumber(string text, int offset)
    {
        int line = 1;
        for (int i = 0; i < offset; i++)
            if (text[i] == '\n') line++;
        return line;
    }

    private static int Destination(EditorState position, SelectionAction action) => action switch
    {
        SelectionAction.Recent => position.Recent,
        SelectionAction.Previous => (position.Active + position.Documents.Length - 1) % position.Documents.Length,
        _ => (position.Active + 1) % position.Documents.Length
    };

    private string DestinationName(SelectionAction action) => state.Documents[Destination(state, action)].Name;

    private static string LineTask(Document file)
    {
        int first = LineNumber(file.Text, Math.Min(file.Anchor, file.Caret));
        int last = LineNumber(file.Text, Math.Max(file.Anchor, file.Caret));
        return first == last ? $"Выделите строку {first} целиком" : $"Выделите целиком строки {first}–{last}";
    }

    private string ExtendTask(string direction, string singular, string few, string many)
    {
        string quantity = Remaining switch { 1 => singular, <= 4 => few, _ => many };
        return $"Расширьте выделение {direction} на {Remaining} {quantity}";
    }
}
