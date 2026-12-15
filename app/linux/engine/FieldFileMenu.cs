using System;
using System.Linq;

namespace TouchTypingStudio;

// Disabled rows are commands outside the training sandbox. Menu keys and
// pointer activation use the same command table and the same validation.
internal sealed partial class FieldBoard
{
    private string fileMenu = "";
    private bool navigation = true, extensions = true;
    private static readonly string[] RibbonTabs = ["win-file", "win-home", "win-share", "win-view"];
    private int menuIndex;
    private sealed record FileCommand(string Label, string Action = "", string Shortcut = "",
        bool Checked = false, bool Radio = false, bool Separator = false)
    {
        public bool Enabled => Action != "";
    }

    private FileCommand[] Commands()
    {
        if (ContextOpen) return ContextCommands();
        var visit = Visit(Page);
        string sort = Visit(Page.Source).Sort;
        bool desc = Visit(Page.Source).Descending;
        bool undo = CanUndoDiscard || CanUndoTransfer;
        bool valid = visit.Location == null;
        bool pinned = pinnedFolders.ContainsKey(FolderPath(Page));
        FileCommand Order(string title, string name, bool reverse, bool first = false) =>
            new(title, valid ? name + (reverse ? "-" : "+") : "", "",
                sort == name && (reverse == desc || name is "type" or "size"), true, first);
        bool hasSelection = valid && Page.Selected.Length > 0;
        return fileMenu switch
        {
            "win-file" => [
                new("Открыть новое окно", "window", "Ctrl+N"),
                new("Открыть Windows PowerShell"), new("Изменить параметры папок и поиска"),
                new("Справка", "hint", "F1", Separator:true), new("Закрыть", "close", "Ctrl+W")
            ],
            "win-home" => [
                new("Вставить", valid && clip != null ? "paste" : "", "Ctrl+V"),
                new("Копировать", hasSelection ? "copy" : "", "Ctrl+C"),
                new("Вырезать", hasSelection ? "cut" : "", "Ctrl+X"),
                new("Копировать путь", hasSelection ? "copy-item-path" : ""),
                new("Удалить", hasSelection ? "delete" : "", "Del", Separator:true),
                new("Переименовать", hasSelection && Page.Count == 1 ? "rename" : "", "F2"),
                new("Создать папку", valid ? "create" : "", "Ctrl+Shift+N", Separator:true),
                new("Свойства", "properties", "Alt+Enter", Separator:true),
                new("Выделить все", valid && Page.Rows.Count > 0 ? "all" : "", "Ctrl+A", Separator:true),
                new("Снять выделение", hasSelection ? "none" : ""),
                new("Обратить выделение", valid && Page.Rows.Count > 0 ? "invert" : "")
            ],
            "win-share" => [
                new("Отправить"), new("Архивировать"), new("Печать"), new("Факс"),
                new("Открыть доступ", Separator:true), new("Закрыть доступ"),
                new("Безопасность", Separator:true)
            ],
            "win-view" => [
                new("Область навигации", "navigation", "", navigation),
                new("Таблица", "details", "", true, true, true),
                Order("Сортировать по имени", "name", false), Order("По дате изменения", "modified", true),
                Order("По типу", "type", false), Order("По размеру", "size", true),
                new("Расширения имён файлов", "extensions", "", extensions, Separator:true),
                new("Скрытые элементы", "hidden", "", showHidden)
            ],
            "main" => [
                new("Создать окно", "window", "Ctrl+N"),
                new("Создать вкладку", "tab", "Ctrl+T"),
                new("Отменить", undo ? "undo" : "", "Ctrl+Z", Separator:true),
                new("Повторить", "", "Shift+Ctrl+Z"),
                new("Параметры", "", "Ctrl+,", Separator:true),
                new("Комбинации клавиш", "shortcuts", "Ctrl+?"),
                new("Справка", "hint", "F1"), new("О приложении", "about")
            ],
            "view" => [
                new("Размер значков", "zoom"),
                Order("А-Я", "name", false, true), Order("Я-А", "name", true),
                Order("Последнее изменение", "modified", true), Order("Первое изменение", "modified", false),
                Order("Размер", "size", true), Order("Тип", "type", false),
                new("Показывать скрытые файлы", "hidden", "Ctrl+H", showHidden, Separator:true),
                new("Видимые столбцы…", Separator:true)
            ],
            "folder" => [
                new("Создать папку…", valid ? "create" : "", "Shift+Ctrl+N"),
                new("Открыть с помощью…"), new("Открыть в Терминале"),
                new("Обновить", "refresh", "F5", Separator:true),
                new(pinned ? "Удалить из закладок" : "Добавить в закладки", "pin", "Ctrl+D"),
                new(starred.Contains(FolderPath(Page)) ? "Удалить папку из избранного" :
                    "Добавить папку в избранное", valid ? "star" : ""),
                new("Копировать расположение", "copy-path"),
                new("Вставить", valid && clip != null ? "paste" : "", Separator:true),
                new("Выделить всё", valid && Page.Rows.Count > 0 ? "all" : "", "Ctrl+A"),
                new("Свойства", "folder-properties", "Alt+Return", Separator:true)
            ],
            _ => []
        };
    }

    private object MenuSnapshot() => fileMenu is "" or "properties" ? null : new
    {
        kind = fileMenu, index = menuIndex,
        rows = Commands().Select(c => new { c.Label, c.Shortcut, c.Enabled, c.Checked, c.Radio, c.Separator })
    };

    private bool OpenMenu(string name)
    {
        if (windows ? !RibbonTabs.Contains(name) : name is not ("view" or "main" or "folder")) return false;
        if (field.Length > 0) EndInput();
        if (fileMenu == name) { fileMenu = ""; return true; }
        fileMenu = name;
        menuIndex = Array.FindIndex(Commands(), r => r.Enabled);
        return true;
    }

    private bool MenuKey(EditorKey key)
    {
        if (key.Key is "Esc" or "F10") { fileMenu = ""; return false; }
        if (fileMenu == "properties")
        {
            if (key.Enter || key.Alt && key.Key == "F4" || key.Control && key.Key == "W") fileMenu = "";
            return false;
        }
        if (windows && !ContextOpen && key.Key is "Left" or "Right")
        {
            int tab = Array.IndexOf(RibbonTabs, fileMenu);
            OpenMenu(RibbonTabs[(tab + (key.Key == "Left" ? -1 : 1) + RibbonTabs.Length) % RibbonTabs.Length]);
            return false;
        }
        if (key.Enter || key.Key == "Space") return ChooseOption(menuIndex);
        if (fileMenu == "view" && menuIndex == 0 && key.Key is "Left" or "Right")
            return Zoom(key.Key == "Right" ? 1 : -1);
        var rows = Commands();
        if (!rows.Any(r => r.Enabled)) return false;
        if (key.Key is "Home" or "End") menuIndex = key.Key == "Home"
            ? Array.FindIndex(rows, r => r.Enabled) : Array.FindLastIndex(rows, r => r.Enabled);
        else if (key.Key is "Up" or "Down" or "Tab")
        {
            int delta = key.Key == "Up" || key.Shift ? -1 : 1;
            for (int i = 0; i < rows.Length; i++)
            {
                menuIndex = (menuIndex + delta + rows.Length) % rows.Length;
                if (rows[menuIndex].Enabled) break;
            }
        }
        return false;
    }

    private bool ChooseOption(int index)
    {
        var rows = Commands();
        if ((uint)index >= (uint)rows.Length || !rows[index].Enabled) return false;
        string action = rows[index].Action;
        if (fileMenu != "view" || !rows[index].Radio) fileControl = FileControl.List;
        fileMenu = "";
        switch (action)
        {
            case "open":
                EndInput();
                Operate(Press("Enter"));
                return true;
            case "window": case "tab": NewFolderView(action == "window"); break;
            case "close": return CloseDocument(Page);
            case "copy": case "cut": Copy(action == "cut", false); break;
            case "copy-item-path":
                string value = string.Join("\n", Page.Selected.Select(i =>
                    "\"" + FolderAddress(Page).TrimEnd('\\') + "\\" + Page.Rows[i][0] + "\""));
                clip = new(Page, [[value]], false, false, value, revision);
                Notice("Путь скопирован");
                break;
            case "delete": EndInput(); return FilesKey(Press("Delete"));
            case "rename": EndInput(); return FilesKey(Press("F2"));
            case "none": case "invert":
                var old = Page.Selected;
                Page.Anchor = -1;
                Page.Marked = action == "none" ? [] : Page.Rows.Where((row,i) => !old.Contains(i)).ToHashSet();
                Notice("");
                break;
            case "navigation": navigation = !navigation; break;
            case "extensions": extensions = !extensions; break;
            case "details": grid = false; break;
            case "undo": return FilesKey(Press("Z", ctrl:true));
            case "shortcuts": Notice("Ctrl+L — адрес  ·  Ctrl+F — поиск  ·  Alt+↑ — на уровень выше"); break;
            case "hint": manualHint = true; break;
            case "about": Notice("Файлы  ·  Учебный рабочий стол Ubuntu"); break;
            case "zoom": return Zoom(-zoom);
            case "hidden": showHidden = !showHidden; break;
            case "create": return FilesKey(Press("N", ctrl:true, shift:true));
            case "refresh": return FileViewKey(Press("F5"));
            case "pin": return PinLocation();
            case "star":
                if (!starred.Add(FolderPath(Page))) starred.Remove(FolderPath(Page));
                break;
            case "copy-path":
                clip = new(Page, [[FolderAddress(Page)]], false, false, FolderAddress(Page), revision);
                Notice("Расположение скопировано");
                break;
            case "all": EndInput(); return DirectoryKey(Press("A", ctrl:true));
            case "paste": EndInput(); Paste(); break;
            case "properties": FolderProperties(); return false;
            case "folder-properties": FolderProperties(true); return false;
            default: return SortFiles(action[..^1], action.EndsWith('-'));
        }
        return true;
    }
}
