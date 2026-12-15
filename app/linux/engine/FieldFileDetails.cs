using System;
using System.Linq;

namespace TouchTypingStudio;

// Details and context actions share the same virtual paths and row identities
// as the list. Neither the file system nor the system clipboard is consulted.
internal sealed partial class FieldBoard
{
    private LabEntry[] propertyItems;
    private bool ContextOpen => fileMenu is "context" or "win-context";

    private LabEntry[] InspectedItems(bool directory)
    {
        if (!directory && Visit(Page).Location is { } location)
        {
            var entries = DirectoryRows(location);
            int i = Visit(Page).Index;
            if ((uint)i < (uint)entries.Length) return [entries[i]];
        }
        else if (!directory && Page.Selected.Length > 0)
        {
            return Page.Selected.Select(i => FileEntry(FolderPath(Page), Page.Rows[i])).ToArray();
        }
        return [new(FolderCaption(Page), FolderPath(Page), "folder")];
    }

    private static string FileDescription(LabEntry item)
    {
        if (item.Kind == "folder") return "Папка";
        string suffix = item.Title[(item.Title.LastIndexOf('.') + 1)..].ToUpperInvariant();
        return suffix switch
        {
            "PDF" or "DOCX" or "ODT" => "Документ " + suffix,
            "CSV" or "XLSX" or "ODS" => "Таблица " + suffix,
            "PNG" or "JPG" or "JPEG" or "SVG" => "Изображение " + suffix,
            "ZIP" or "TAR" => "Архив " + suffix,
            "WAV" or "MP3" => "Аудио " + suffix,
            "TXT" => "Текстовый документ", "PPTX" => "Презентация PowerPoint",
            _ => "Файл " + suffix
        };
    }

    private object DetailsSnapshot()
    {
        if (fileMenu != "properties") return null;
        var entries = propertyItems;
        var item = entries[0];
        int count = entries.Length;
        bool folder = item.Kind == "folder";
        var parts = entries.Select(e => (e.Detail ?? "").Split(" · ")).ToArray();
        string modified = count == 1 && parts[0].Length > 1 ? parts[0][0] : "";
        string size = parts[0].Length > 1 ? parts[0][^1] : "";
        if (folder)
        {
            int length = AvailableFolders.FirstOrDefault(q => Canonical(q.Path) == item.Path)?.StoredRows.Count
                ?? DirectoryRows(item.Path).Length;
            size = $"Объектов: {length}";
        }
        else if (count > 1)
        {
            size = parts.All(p => p[^1].EndsWith(" КБ", StringComparison.Ordinal))
                ? parts.Sum(p => int.TryParse(p[^1].Split(' ')[0], out int n) ? n : 0) + " КБ" : "";
        }
        return new
        {
            name = count == 1 ? item.Title : $"Выбрано объектов: {count}",
            type = entries.Select(FileDescription).Distinct().Count() == 1 ? FileDescription(item) : "Разные типы",
            location = item.Path.StartsWith('@') ? Caption(item.Path) : FolderAddress(Parent(item.Path)),
            size, modified, folder, count, starred = count == 1 && starred.Contains(item.Path)
        };
    }

    private bool FolderProperties(bool directory = false)
    {
        propertyItems = InspectedItems(directory);
        fileMenu = "properties";
        return true;
    }

    private bool PropertyAction(string action)
    {
        if (action == "manager-dismiss") { fileMenu = ""; return true; }
        if (windows || action != "manager-property-star" || propertyItems is not [var item]) return false;
        if (!starred.Add(item.Path)) starred.Remove(item.Path);
        return true;
    }

    private bool OpenContext(string path = null)
    {
        if (field is not ("" or "results" or "find")) return false;
        var visit = Visit(Page);
        if (path != null)
        {
            bool filtered = field is "results" or "find" && Page.Query.Length > 0;
            int i = visit.Location == null
                ? Page.Rows.FindIndex(r => FolderPath(Page) + "/" + r[0] == path)
                : Array.FindIndex(DirectoryRows(visit.Location), e => e.Path == path);
            if (i < 0 || filtered && !Hits(Page.Query).Contains(i)) return false;
            if (visit.Location != null) visit.Index = i;
            else if (!Page.Selected.Contains(i)) Page.Seek(i);
        }
        if (visit.Location == null && Page.Selected.Length == 0) return false;
        if (visit.Location != null && (uint)visit.Index >= (uint)DirectoryRows(visit.Location).Length) return false;
        if (field == "find") field = "results";
        fileMenu = windows ? "win-context" : "context";
        menuIndex = Array.FindIndex(Commands(), row => row.Enabled);
        return true;
    }

    private FileCommand[] ContextCommands()
    {
        var items = InspectedItems(false);
        bool inFolder = Visit(Page).Location == null;
        bool single = items.Length == 1;
        string open = single && items[0].Kind == "folder" ? "open" : "";
        FileCommand Modify(string title, string name, string shortcut, bool separator = false) =>
            new(title, inFolder && (single || name is "copy" or "cut") ? name : "", shortcut, Separator: separator);
        if (windows) return [
            new("Открыть", open, "Enter"), new("Открыть с помощью…"), new("Отправить", Separator:true),
            Modify("Вырезать", "cut", "Ctrl+X", true), Modify("Копировать", "copy", "Ctrl+C"),
            new("Создать ярлык", Separator:true), Modify("Удалить", "delete", "Del"),
            Modify("Переименовать", "rename", "F2"), new("Свойства", "properties", "Alt+Enter", Separator:true)
        ];
        return [
            new("Открыть", open, "Return"), new("Открыть с помощью…"),
            Modify("Вырезать", "cut", "Ctrl+X", true), Modify("Копировать", "copy", "Ctrl+C"),
            new("Переместить в…"), new("Копировать в…"), Modify("Переименовать…", "rename", "F2", true),
            new("Сжать…"), new("Отправить по эл. почте…"), Modify("Отправить в корзину", "delete", "Delete"),
            new("Свойства", "properties", "Alt+Return", Separator:true)
        ];
    }

    private bool InspectKey(EditorKey key)
    {
        if (field is not ("" or "results")) return false;
        if (key.Alt && !key.Ctrl && key.Enter) return FolderProperties();
        if (key.Key == "F10" && key.Shift && !key.Ctrl && !key.Alt || key.Bare && key.Key == "Menu")
        {
            OpenContext();
            return true;
        }
        return false;
    }
}
