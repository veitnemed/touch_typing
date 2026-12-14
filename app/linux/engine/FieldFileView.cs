using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// File selection is stored by identity so changing view or sort order does
// not change the contents of a pending copy. Window-local search, path and
// history are owned by the folder, presentation preferences by the session.
internal sealed partial class FieldBoard
{
    private int zoom;
    private bool showHidden;
    private readonly Dictionary<string, string> pinnedFolders = [];

    private int[] SelectedItems(FieldPage page, string editing, int item)
    {
        if (item < 0) return [];
        if (Visit(page).Location != null || editing is "folder" or "find" or "rename") return [item];
        if (editing == "results" && page.Query.Length > 0)
        {
            var hits = Hits(page.Query);
            return page.Selected.Select(i => Array.IndexOf(hits, i)).Where(i => i >= 0).ToArray();
        }
        return page.Selected;
    }

    private void ToggleSelection(int index)
    {
        if ((uint)index >= (uint)Page.Rows.Count) return;
        Page.Marked ??= Page.Selected.Select(i => Page.Rows[i]).ToHashSet();
        Page.Anchor = -1;
        Page.Cursor = index;
        if (!Page.Marked.Add(Page.Current)) Page.Marked.Remove(Page.Current);
        Notice("");
    }

    private string SortMenu => windows ? "win-view" : "view";

    private (string Action, string Label) SortOption(FieldFileOrder order) => (windows, order.Column, order.Descending) switch
    {
        (true, "size", _) => ("size-", "По размеру"),
        (true, _, _) => ("modified-", "По дате изменения"),
        (false, "size", _) => ("size-", "Размер"),
        (false, _, true) => ("modified-", "Последнее изменение"),
        _ => ("modified+", "Первое изменение")
    };

    private static string FileComparison(FieldFileOrder order) => order.Column == "size" ? "размеры файлов" : "даты изменения";

    private bool FirstInFileOrder(FieldFileOrder order) => Visit(Page.Source).Descending == order.Descending;

    private string FileOrderHint(FieldFileOrder order)
    {
        if (Visit(Page.Source).Sort != order.Column)
        {
            string label = SortOption(order).Label;
            return windows ? $"Alt+V — откройте «Вид» и выберите «{label}»" :
                $"Параметры вида — выберите «{label}»  ·  Или сравните файлы стрелками ↑ и ↓";
        }
        bool first = FirstInFileOrder(order);
        return $"{(first ? "Home — к началу" : "End — к концу")} списка  ·  Сравните {FileComparison(order)}";
    }

    private bool SortFiles(string key, bool descending)
    {
        if (Visit(Page).Location != null) return false;
        var order = Visit(Page.Source);
        order.Sort = key;
        order.Descending = descending;
        ChangeFolder(Page.Source);
        Notice("");
        return true;
    }

    private void SortFolderRows(FieldPage source)
    {
        var order = Visit(source);
        // Timestamps and byte sizes come from the mission, never from disk.
        static int Size(string[] row) =>
            int.TryParse(row.ElementAtOrDefault(2)?.Split(' ')[0], out int n) ? n : 0;
        static string Stamp(string[] row) =>
            (row[1].StartsWith("Сегодня", StringComparison.Ordinal) ? "1" : "0") + row[1];
        source.StoredRows.Sort((left, right) =>
        {
            int comparison = order.Sort switch
            {
                "size" => Size(left).CompareTo(Size(right)),
                "modified" => string.CompareOrdinal(Stamp(left), Stamp(right)),
                "type" => string.CompareOrdinal(left[0].Split('.').Last(), right[0].Split('.').Last()),
                _ => 0
            };
            if (comparison == 0) comparison = string.Compare(left[0], right[0], StringComparison.OrdinalIgnoreCase);
            return order.Descending ? -comparison : comparison;
        });
    }

    private bool Zoom(int delta)
    {
        zoom = Math.Clamp(zoom + delta, -1, 1);
        return true;
    }

    private bool FileViewKey(EditorKey key)
    {
        if (field.Length != 0) return false;
        if (windows)
        {
            if (TypeInExplorer(key)) return true;
            if (key.Bare && key.Key == "F10") return OpenMenu("win-home");
            if (key.Bare && key.Key == "F4") { BeginInput("address", FolderAddress(Page)); return true; }
            if (key.Control && key.Key == "D" && Visit(Page).Location == null)
                return FilesKey(Press("Delete"));
            if (key.Alt && !key.Shift && !key.Ctrl)
            {
                if (key.Key == "D") { BeginInput("address", FolderAddress(Page)); return true; }
                if (key.Key is "F" or "H" or "S" or "V")
                    return OpenMenu(key.Key switch { "F" => "win-file", "H" => "win-home", "S" => "win-share", _ => "win-view" });
            }
        }
        else
        {
            if (key.Bare && key.Key == "F10") return OpenMenu("main");
            if (key.Printable is '/' or '~')
            {
                BeginInput("address");
                input.Edit(key);
                return true;
            }
            if (key.Control && key.Key == "H") { showHidden = !showHidden; return true; }
            if (key.Control && key.Key == "D") return PinLocation();
            if (key.Ctrl && !key.Alt && key.Key is "=" or "+" or "-" or "0")
                return Zoom(key.Key == "0" ? -zoom : key.Key == "-" ? -1 : 1);
        }
        if (key.Bare && key.Key == "F5") { Notice("Содержимое обновлено"); return true; }
        if (Visit(Page).Location != null || Page.Rows.Count == 0 || !key.Control) return false;
        if (key.Key == "Space")
        {
            ClearFileSearchSelection();
            ToggleSelection(Page.Cursor);
            return true;
        }
        if (!key.Motion) return false;
        Page.Marked ??= Page.Selected.Select(i => Page.Rows[i]).ToHashSet();
        int step = grid ? GridColumns : 1;
        Page.Anchor = -1;
        Page.Cursor = Math.Clamp(key.Key switch
        {
            "Up" => Page.Cursor - step, "Down" => Page.Cursor + step,
            "Left" => Page.Cursor - 1, "Right" => Page.Cursor + 1,
            "Home" => 0, "End" => Page.Rows.Count - 1, _ => Page.Cursor
        }, 0, Page.Rows.Count - 1);
        Notice("");
        return true;
    }

    private bool PinLocation()
    {
        string path = FolderPath(Page);
        if (path.StartsWith('@')) return false;
        if (!pinnedFolders.Remove(path))
        {
            pinnedFolders[path] = FolderCaption(Page);
            Notice("Папка добавлена в закладки");
        }
        else Notice("Закладка удалена");
        return true;
    }
}
