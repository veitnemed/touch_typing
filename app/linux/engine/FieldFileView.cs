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

    // F10 activates the current location menu. On dismissal Tab traverses
    // the search button, the list/grid switch and the view menu, in order.
    private enum FileControl { List, Location, Search, Layout, View }
    private FileControl fileControl;

    private bool FileToolbarKey(EditorKey key)
    {
        if (fileControl == FileControl.List) return false;
        if (key.Key == "Tab" && !key.Ctrl && !key.Alt)
        {
            fileControl = (fileControl, key.Shift) switch
            {
                (FileControl.Location, false) or (FileControl.Layout, true) => FileControl.Search,
                (FileControl.Search, false) or (FileControl.View, true) => FileControl.Layout,
                (FileControl.Layout, false) => FileControl.View,
                (FileControl.Search, true) => FileControl.Location,
                _ => FileControl.List
            };
            return true;
        }
        if (key.Bare && (key.Enter || key.Key == "Space"))
        {
            switch (fileControl)
            {
                case FileControl.Location: return OpenMenu("folder");
                case FileControl.Search: fileControl = FileControl.List; BeginInput("find", Page.Query); return true;
                case FileControl.Layout: grid = !grid; return true;
                case FileControl.View:
                    OpenMenu("view");
                    // In list view the first focused option is sort by name.
                    if (!grid && Visit(Page).Location == null)
                        menuIndex = Array.FindIndex(Commands(), command => command.Action == "name+");
                    return true;
            }
        }
        fileControl = FileControl.List;
        return key.Bare && key.Key == "Esc";
    }

    private string FileToolbarHint()
    {
        if (fileMenu == "folder" && fileControl == FileControl.Location && Goal?.FileOrder != null && At(Goal.Page))
            return "Esc — к кнопке папки  ·  Затем Tab три раза до параметров вида";
        if (fileMenu != "") return "";
        return fileControl switch
        {
            FileControl.Location => "Меню папки  ·  Tab три раза до параметров вида  ·  Esc — к списку",
            FileControl.Search => "Поиск  ·  Tab два раза до параметров вида  ·  Esc — к списку",
            FileControl.Layout => "Список или сетка  ·  Tab — к параметрам вида  ·  Esc — к списку",
            FileControl.View => "Параметры вида  ·  Пробел — выбрать сортировку  ·  Tab — к списку",
            _ => ""
        };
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
                $"Параметры вида  ·  F10, Esc, Tab × 3, Пробел  ·  выберите «{label}»  ·  Или сравните строки ↑ ↓";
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
            if (key.Bare && key.Key == "F10")
            {
                fileControl = FileControl.Location;
                return OpenMenu("folder");
            }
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
