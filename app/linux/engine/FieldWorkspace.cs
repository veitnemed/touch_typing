using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A goal refers to a particular row, not its position in a shuffled list.
// Moving a file or removing a line therefore cannot change the next target.
internal enum FieldOp
{
    Copy, Move, Link, Bookmark, Restore, Address, Close, Folder, OpenFolder, Rename, Discard, Undo,
    Comment, Uncomment, DeleteLine, Definition, Back, Save, Send, Run
}

internal sealed record FieldGoal(FieldOp Action, FieldPage Page, string Task, string Label, string Output,
    string[] Row = null, int Count = 1, string Value = "", string Problem = "")
{
    // A view change may scatter a series across the list. Validate the
    // original file identities, even if a different sort order is active.
    internal string[][] Batch { get; } = Page.Files && Row != null && Count > 1
        ? Page.StoredRows.GetRange(Page.StoredRows.IndexOf(Row), Count).ToArray() : null;
    internal int Index => Row == null ? -1 : Page.StoredRows.IndexOf(Row);
    internal string Key => Row?.FirstOrDefault()?.Trim() ?? Page.Title;
}

internal sealed class FieldPage(string title, string path, string kind, string heading, params string[] columns)
{
    internal string Title = title;
    internal string Path = path;
    internal readonly string Kind = kind;
    internal string Heading = heading;
    internal string[] Columns = columns;
    // A folder may be visible in several independent tabs. An exercise and
    // the clipboard refer to its contents even if the original tab navigates
    // away. The pointer is one hop, never another view's navigation chain.
    internal readonly List<string[]> StoredRows = [];
    internal FieldPage Mounted;
    internal string FileWindow;
    internal FieldPage Source => Mounted ?? this;
    internal List<string[]> Rows => Source.StoredRows;
    internal int Cursor, Anchor = -1;
    internal bool Detail, Hidden, Dirty;
    internal string Query = "", Recipient = "";
    internal bool Files => Kind is "ubuntu" or "windows";
    internal bool Browser => Kind == "chrome";
    internal bool Editor => Kind == "code" && Columns.Length == 0;
    internal HashSet<string[]> Marked;
    internal int[] Selected => Rows.Count == 0 ? [] : Marked == null
        ? Enumerable.Range(First, Count).ToArray()
        : Enumerable.Range(0, Rows.Count).Where(i => Marked.Contains(Rows[i])).ToArray();
    internal int First => Anchor >= 0 ? Math.Min(Cursor, Anchor) : Cursor;
    internal int Count => Marked?.Count ?? (Anchor >= 0 ? Math.Abs(Cursor - Anchor) + 1 : 1);
    internal string[] Current => Cursor >= 0 && Cursor < Rows.Count ? Rows[Cursor] : null;
    internal string RowAddress(string[] row) =>
        Path + "/" + Uri.EscapeDataString(row[0].Split(' ')[0]).ToLowerInvariant();
    internal string Address => Detail && Source.Browser && Current != null ? Source.RowAddress(Current) : Source.Path;

    internal string[] Add(params string[] values)
    {
        Rows.Add(values);
        return values;
    }

    // Keep real editor offsets separate from the row IDs used by the
    // exercises. A selection ending at column 1 excludes that final line.
    private AssemblyDocument document;
    internal AssemblyDocument Document
    {
        get
        {
            if (document == null)
            {
                document = new(Title, string.Join("\n", Rows.Select(r => r[0])));
                document.Place(Rows.Take(Cursor).Sum(r => r[0].Length + 1));
            }
            return document;
        }
    }

    internal bool MoveEditor(EditorKey key)
    {
        if (!Editor || key.Alt) return false;
        var doc = Document;
        if (key.Control && key.Key == "L") doc.SelectLine();
        else if (key.Control && key.Key == "A")
        {
            doc.Place(0);
            doc.Place(doc.Text.Length, true);
        }
        else if (key.Motion) doc.Move(key.Key, key.Ctrl, key.Shift);
        else if (key.Key is "PageDown" or "PageUp")
        {
            for (int i = 0; i < 10; i++) doc.Move(key.Key == "PageDown" ? "Down" : "Up", false, key.Shift);
        }
        else return false;
        int Line(int offset) => doc.Text.AsSpan(0, offset).Count('\n');
        Cursor = Line(doc.Caret > doc.Anchor ? doc.Caret-1 : doc.Caret);
        Anchor = doc.Anchor == doc.Caret ? -1 : Line(doc.Anchor > doc.Caret ? doc.Anchor-1 : doc.Anchor);
        return true;
    }

    internal void Seek(int position, bool extend = false)
    {
        document = null;
        Marked = null;
        if (extend && Anchor < 0) Anchor = Cursor;
        if (!extend) Anchor = -1;
        Cursor = Math.Clamp(position, 0, Math.Max(0, Rows.Count - 1));
    }

    internal void Shuffle(Random random)
    {
        random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Rows));
    }
}

internal sealed class FieldPlan(string title, string description, string keys, FieldPage desk, string result)
{
    internal readonly string Title = title, Description = description, Keys = keys, Result = result;
    internal readonly List<FieldPage> Pages = [desk];
    internal readonly List<FieldGoal> Goals = [];
    internal FieldPage Desk => Pages[0];

    internal void Step(FieldOp op, FieldPage page, string task, string label, string output,
        string[] row = null, int count = 1, string value = "", string problem = "") =>
        Goals.Add(new(op, page, task, label, output, row, count, value, problem));
}

internal static partial class FieldCatalog
{
    private static void RegisterPlans(bool windows, Action<string,int,string,string,string,int> add)
    {
        // Only metadata survives catalog initialization. New sessions always
        // get a fresh set of documents, even if a previous one was abandoned.
        foreach (var app in new[] { windows ? "windows" : "ubuntu", "chrome", "code", "workday", "circle" })
        {
            for (int i = app == "code" ? 1 : 0; i < 10; i++)
            {
                var demo = Create(app, i, windows, new Random(0), 123);
                add(app, i, demo.Title, demo.Description, demo.Keys, demo.Goals.Count);
            }
        }
    }

    internal static FieldPlan Create(string app, int index, bool windows, Random rng, int ticket) => app switch
    {
        "chrome" => Browser(index, rng, ticket),
        "code" => Studio(index - 1, rng, ticket),
        "ubuntu" or "windows" => Files(index, windows, rng, ticket),
        "workday" or "circle" => Shift(index, app == "circle", windows, rng, ticket),
        _ => throw new ArgumentOutOfRangeException(nameof(app))
    };

    private static readonly string[] Districts = ["Медные крыши", "Ломаный мост", "Сухой канал", "Лунный двор",
        "Сад фонарей", "Синие арки", "Угольная набережная", "Бумажный холм", "Тихий проезд", "Меловой берег",
        "Длинный спуск", "Старый переплёт", "Звонкая площадь", "Стекольный ряд", "Квартал ласточек", "Оловянные ворота", "Ясный тупик"];
    private static readonly string[] Names = ["Призма", "Парус", "Меридиан", "Свеча", "Маятник", "Отблеск",
        "Эхо", "Плёнка", "Фанера", "Фонарь", "Лампа", "Синус", "Окно", "Перемена", "Шов", "Искра"];
    private static string[] Mix(string[] source, Random random)
    {
        string[] values = (string[])source.Clone();
        random.Shuffle(values);
        return values;
    }
}
