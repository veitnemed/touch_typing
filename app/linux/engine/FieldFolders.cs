using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Folder history belongs to a Files tab or Explorer window. No path is
// passed to System.IO and nothing outside a session can be opened.
internal sealed partial class FieldBoard
{
    private sealed class FolderVisit
    {
        internal readonly Stack<string> Back = [], Forward = [];
        internal string Location;
        internal bool SeparateWindow;
        internal QuickInput AddressDraft;
        internal bool SearchSelection;
        internal int Index;
        internal string Sort = "name";
        internal bool Descending;
    }

    private readonly Dictionary<FieldPage, FolderVisit> visits = [];
    private readonly HashSet<string> starred = [];
    private bool grid;
    internal int GridColumns { private get; set; } = 6;
    private FolderVisit Visit(FieldPage p)
    {
        if (!visits.TryGetValue(p, out var visit)) visits[p] = visit = new FolderVisit();
        return visit;
    }

    private string Canonical(string address)
    {
        const string home = "/home/student";
        string path = address.Trim().TrimEnd('/');
        if (windows)
        {
            path = path.Replace('\\', '/').TrimEnd('/');
            if (path.Equals("C:", StringComparison.OrdinalIgnoreCase)) return "/";
            if (path.Equals("C:/Users", StringComparison.OrdinalIgnoreCase)) return "/home";
            if (path.Equals("C:/Users/Student", StringComparison.OrdinalIgnoreCase)) return home;
            if (path.StartsWith("C:/Users/Student/", StringComparison.OrdinalIgnoreCase))
                path = home + path["C:/Users/Student".Length..];
            else if (path.StartsWith("C:/", StringComparison.OrdinalIgnoreCase)) path = path[2..];
            if (path.StartsWith(home + "/", StringComparison.OrdinalIgnoreCase))
            {
                var parts = path[(home.Length + 1)..].Split('/', 2);
                string folder = parts[0].ToLowerInvariant() switch
                {
                    "downloads" => "Загрузки", "documents" => "Документы",
                    "изображения" => "Pictures", "рабочий стол" => "Desktop", _ => parts[0]
                };
                path = home + "/" + folder + (parts.Length == 2 ? "/" + parts[1] : "");
            }
        }
        else if (path == "~" || path.StartsWith("~/", StringComparison.Ordinal)) path = home + path[1..];
        return path.Length == 0 ? "/" : path;
    }

    private static string Parent(string path) => path.LastIndexOf('/') > 0 ? path[..path.LastIndexOf('/')] : "/";
    // Resolve typed paths in the simulated hierarchy only, including
    // relative names entered from a second view of a course folder.
    private string TypedPath(string value)
    {
        string path = windows ? value.Replace('\\', '/') : value;
        if (path.StartsWith('@')) return path;
        if (windows && path.StartsWith("//", StringComparison.Ordinal)) return value;
        if (!(path.StartsWith('/') || windows && path.StartsWith("C:", StringComparison.OrdinalIgnoreCase) ||
              !windows && (path == "~" || path.StartsWith("~/", StringComparison.Ordinal))))
        {
            if (FolderPath(Page).StartsWith('@')) return path;
            path = FolderPath(Page).TrimEnd('/') + "/" + path;
        }
        string normalized = Canonical(path);
        string current = "/";
        foreach (var part in normalized.Split('/', StringSplitOptions.RemoveEmptyEntries))
            if (part == "..") current = Parent(current);
            else if (part != ".") current = current.TrimEnd('/') + "/" + part;
        return Canonical(current);
    }

    private string FolderPath(FieldPage p) => Visit(p).Location ?? Canonical(p.Source.Path);
    private string FolderAddress(FieldPage p) => FolderAddress(FolderPath(p));
    private string FolderAddress(string path)
    {
        if (!windows || path.StartsWith('@')) return path;
        if (path == "/home") return @"C:\Users";
        string address = path == "/home/student" || path.StartsWith("/home/student/", StringComparison.Ordinal)
            ? @"C:\Users\Student" + path["/home/student".Length..] : "C:" + path;
        return address.Replace('/', '\\');
    }

    private string FolderCaption(FieldPage p) => Visit(p).Location == null ? p.Source.Title : Caption(FolderPath(p));

    private string Caption(string path)
    {
        if (path == "/home") return windows ? "Users" : "home";
        if (path == "/home/student") return windows ? "Student" : "Домашняя папка";
        if (path == "/") return windows ? "Этот компьютер" : "Файловая система";
        return Places().FirstOrDefault(place => place.Path == path)?.Title ?? path.Split('/')[^1];
    }

    private sealed record Crumb(string Label, string Path, bool Active);
    private Crumb[] Breadcrumbs(FieldPage page)
    {
        string path = FolderPath(page);
        var parts = new Stack<Crumb>();
        for (string at = path; ; at = Parent(at))
        {
            parts.Push(new(windows && at == "/" ? "C:" : Caption(at), at, at == path));
            if (at == "/" || at.StartsWith('@') || !windows && at == "/home/student") break;
        }
        return parts.ToArray();
    }

    private bool OpenCrumb(string path)
    {
        if (!Breadcrumbs(Page).Any(c => !c.Active && c.Path == path)) return false;
        return Travel(path);
    }

    private LabEntry[] Places()
    {
        if (!windows)
            return [new("Домашняя папка", "/home/student", "home"), new("Избранное", "@starred", "star"),
                new("Рабочий стол", "/home/student/Desktop", "desktop"), new("Сеть", "@network", "network"),
                new("Корзина", "/home/student/.Trash", "bin"),
                .. pinnedFolders.Select(item => new LabEntry(item.Value, item.Key, "folder"))];
        var entries = LabScene.FilePlaces(true).Where(e => e.Title != "project");
        // Match localized titles to the same virtual directories as the tasks.
        return entries.Select(e => e.Title == "Документы" || e.Title == "Загрузки"
            ? e with { Path = "/home/student/" + e.Title } : e).ToArray();
    }

    private object FolderInfo(FieldPage p, LabWindow window)
    {
        var visit = Visit(p);
        void Sync(Stack<string> destination, Stack<string> source)
        {
            destination.Clear();
            foreach (string path in source.Reverse()) destination.Push(path);
        }
        Sync(window.FolderBack, visit.Back);
        Sync(window.FolderForward, visit.Forward);
        return new
        {
            places = Places(), recent = FolderPath(p) == "@recent-files",
            canGoUp = FolderPath(p) is not ("/" or "@recent-files" or "@starred" or "@network")
        };
    }

    private static LabEntry FileEntry(string folder, string[] row) =>
        new(row[0], folder + "/" + row[0], row.ElementAtOrDefault(2) == "Папка" ? "folder" : "file",
            string.Join(" · ", row.Skip(1)));

    private IEnumerable<LabEntry> StarredEntries()
    {
        // Standard places and ancestors (Desktop, Home, …) have no task
        // document, but use the same path identity as files and folders.
        var folders = new HashSet<string>();
        foreach (var page in AvailableFolders)
        {
            string path = Canonical(page.Path);
            foreach (var row in page.StoredRows)
                if (starred.Contains(path + "/" + row[0])) yield return FileEntry(path, row);
            if (folders.Add(path) && starred.Contains(path)) yield return new(page.Title, path, "folder");
        }
        foreach (var path in Places().Select(e => e.Path).Concat(AvailableFolders.Select(p => Canonical(p.Path))))
        {
            for (string at = path; ; at = Parent(at))
            {
                if (folders.Add(at) && starred.Contains(at))
                    yield return new(at == "/" || at.StartsWith('@') ? Caption(at) : at.Split('/')[^1], at, "folder");
                if (at == "/" || at.StartsWith('@')) break;
            }
        }
    }

    private LabEntry[] DirectoryRows(string path)
    {
        if (path == "@starred") return StarredEntries().ToArray();
        if (path == "@recent-files")
            return AvailableFolders.Select(p => new LabEntry(p.Title, Canonical(p.Path), "folder")).ToArray();
        if (path == "/home/student/.Trash" && discarded is { } item)
            return [new(item.Row[0], path + "/" + item.Row[0], "file", item.Page.Title)];
        var paths = Places().Select(e => e.Path).Where(q => showHidden || !q.EndsWith("/.Trash"))
            .Concat(AvailableFolders.Select(p => Canonical(p.Path)));
        string prefix = path.TrimEnd('/') + "/";
        return paths.Where(q => q.StartsWith(prefix, StringComparison.Ordinal) && q.Length > prefix.Length)
            .Select(q => q[prefix.Length..].Split('/')[0]).Distinct().OrderBy(n => n, StringComparer.Ordinal)
            .Select(n => new LabEntry(windows && prefix + n == "/home" ? "Users" :
                windows && prefix + n == "/home/student" ? "Student" : n, prefix + n, "folder")).ToArray();
    }

    private IEnumerable<FieldPage> AvailableFolders => plan.Pages.Where(p => p.Files &&
        !temporary.ContainsKey(p) && (!p.Hidden || dismissed.Contains(p)));

    private LabEntry[] FolderItems(FieldPage p, string editing, ref int cursor, ref int anchor)
    {
        string folder = FolderPath(p);
        var visit = Visit(p);
        if (visit.Location != null)
        {
            var directory = DirectoryRows(folder);
            visit.Index = Math.Clamp(visit.Index, 0, Math.Max(0, directory.Length - 1));
            anchor = -1;
            cursor = directory.Length == 0 ? -1 : visit.Index;
            if (editing is "find" or "results" && p.Query.Length > 0)
            {
                var results = Hits(p.Query);
                cursor = Array.IndexOf(results, visit.Index);
                return results.Select(i => directory[i]).ToArray();
            }
            return directory;
        }
        var entries = p.Rows.Select(row => FileEntry(folder, row)).ToList();
        if (editing == "folder" && windows)
        {
            anchor = -1;
            cursor = entries.Count;
            entries.Add(new("Новая папка", folder + "/@new", "folder"));
        }
        else if (editing is "find" or "results" && p.Query.Length > 0)
        {
            var hits = Hits(p.Query);
            anchor = -1;
            cursor = Array.IndexOf(hits, p.Cursor);
            return hits.Select(i => entries[i]).ToArray();
        }
        return entries.ToArray();
    }

    private bool Travel(string destination, bool remember = true)
    {
        var p = Page;
        if (!p.Files || string.IsNullOrWhiteSpace(destination)) return false;
        string path = Canonical(destination);
        bool Same(string left, string right) => string.Equals(left, right, windows
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        var target = AvailableFolders.FirstOrDefault(q => Same(Canonical(q.Path), path));
        if (Goal?.Action == FieldOp.OpenFolder && At(Desk) && Same(path, FolderPath(p) + "/" + Goal.Value))
            return EnterDeliveryFolder();
        if (target != null) path = Canonical(target.Path);
        if (target == null)
        {
            // Recover the stored capitalization on Windows before indexing a directory.
            var known = Places().Select(e => e.Path).FirstOrDefault(q => Same(q, path));
            if (known == null && path != "/")
            {
                var child = AvailableFolders.Select(q => Canonical(q.Path)).FirstOrDefault(q =>
                    q.StartsWith(path + "/", windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
                if (child == null) return false;
                known = child[..path.Length];
            }
            path = known ?? "/";
        }
        string old = FolderPath(p);
        var visit = Visit(p);
        if (remember && !Same(old, path))
        {
            visit.Back.Push(old);
            visit.Forward.Clear();
        }
        if (target != null && p.Source != target)
        {
            p.Mounted = target == p ? null : target;
            p.Seek(0);
        }
        visit.Location = target == null ? path : null;
        p.Query = "";
        visit.SearchSelection = false;
        visit.Index = Math.Max(0, Array.FindIndex(DirectoryRows(path), e => e.Path == old));
        EndInput();
        Notice("");
        return true;
    }

    private void FolderHistory(bool forward)
    {
        var visit = Visit(Page);
        var source = forward ? visit.Forward : visit.Back;
        if (!source.TryPop(out string next)) return;
        (forward ? visit.Back : visit.Forward).Push(FolderPath(Page));
        Travel(next, false);
    }

    private bool DirectoryKey(EditorKey key)
    {
        if (!Page.Files) return false;
        if (FileViewKey(key)) return true;
        if (key.Bare && key.Key == "Esc" && field == "" && Page.Mounted != null &&
            !temporary.ContainsKey(Page))
            return Travel(Page.Path);
        if (!windows && key.Control && key.Key is "1" or "2")
        {
            grid = key.Key == "2";
            return true;
        }
        if (key.Alt && !key.Ctrl && !key.Shift && key.Key is "Left" or "Right" or "Up" or "Home")
        {
            switch (key.Key)
            {
                case "Up": Travel(Parent(FolderPath(Page))); break;
                case "Home": Travel("/home/student"); break;
                default: FolderHistory(key.Key == "Right"); break;
            }
            return true;
        }
        if (field.Length > 0 || key.Key == "F3" || key.Control && key.Key is "L" or "T" or "N" or "F" or "E")
            return false;
        if (Visit(Page).Location == null)
        {
            if (grid && !key.Ctrl && !key.Alt && key.Key is "Up" or "Down" or "Left" or "Right")
            {
                int next = Page.Cursor + (key.Key switch
                {
                    "Left" => -1, "Right" => 1, "Up" => -GridColumns, _ => GridColumns
                });
                if (!key.Shift) ClearFileSearchSelection();
                Page.Seek(next, key.Shift);
                Notice("");
                return true;
            }
            if (key.Bare && key.Key == "Backspace") { FolderHistory(false); return true; }
            if (key.Control && key.Key == "A" && Page.Rows.Count > 0)
            {
                ClearFileSearchSelection();
                Page.Seek(0);
                Page.Seek(Page.Rows.Count - 1, true);
                return true;
            }
            if (key.Printable is char c && char.IsLetterOrDigit(c))
            {
                BeginInput("find");
                Edit(key);
                return true;
            }
            return false;
        }
        var visit = Visit(Page);
        var entries = DirectoryRows(visit.Location);
        visit.Index = Math.Clamp(visit.Index, 0, Math.Max(0, entries.Length - 1));
        if (key.Printable is char first && char.IsLetterOrDigit(first))
        {
            BeginInput("find");
            Edit(key);
            return true;
        }
        if (key.Key == "Esc") Travel(Canonical(Page.Source.Path));
        else if (key.Key == "Backspace") FolderHistory(false);
        else if (entries.Length > 0 && key.Bare)
        {
            if (key.Enter)
            {
                if (entries[visit.Index].Kind == "folder") Travel(entries[visit.Index].Path);
            }
            else visit.Index = Math.Clamp(key.Key switch
            {
                "Left" or "Up" => visit.Index - (grid && key.Key == "Up" ? GridColumns : 1),
                "Right" or "Down" => visit.Index + (grid && key.Key == "Down" ? GridColumns : 1),
                "Home" => 0, "End" => entries.Length - 1, _ => visit.Index
            }, 0, entries.Length - 1);
        }
        return true;
    }
}
