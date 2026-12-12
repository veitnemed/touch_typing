using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class LabScene
{
    private const string FilesHome = "/home/student";
    private const string RecentFiles = "@recent-files";
    private readonly List<string> recentFiles = [];

    private LabEntry[] FilePlaces() => FilePlaces(WindowsDesktop);
    internal static LabEntry[] FilePlaces(bool windows) => windows
        ? [new("Быстрый доступ", RecentFiles, "star"), new("Рабочий стол", FilesHome + "/Desktop", "desktop"),
            new("Загрузки", FilesHome + "/Downloads", "download"), new("Документы", FilesHome + "/Documents", "file"),
            new("Изображения", FilesHome + "/Pictures", "picture"), new("Этот компьютер", "/", "desktop"),
            new("Student", FilesHome, "home"), new("project", Project, "folder")]
        : [new("Недавние", RecentFiles, "clock"), new("Домашняя папка", FilesHome, "home"),
            new("Рабочий стол", FilesHome + "/Desktop", "desktop"), new("Документы", FilesHome + "/Documents", "file"),
            new("Загрузки", FilesHome + "/Downloads", "download"), new("Изображения", FilesHome + "/Pictures", "picture"),
            new("Проект", Project, "folder"), new("Корзина", FilesHome + "/.Trash", "bin")];

    private object FileManagerSnapshot(LabWindow window) => new
    {
        places = FilePlaces(),
        recent = window.Folder == RecentFiles,
        canGoUp = window.Folder is not ("/" or RecentFiles)
    };

    private LabEntry[] RecentFileEntries()
    {
        var files = recentFiles.Where(path => Terminal.ReadFile(path) != null).Select(path =>
            new LabEntry(NameOf(path), path, "file", WindowsDesktop ? WindowsPath(ParentOf(path)) : ParentOf(path)));
        if (!WindowsDesktop) return files.ToArray();
        return FilePlaces().Skip(1).Take(4)
            .Select(place => new LabEntry(place.Title, place.Path, "folder", "Закреплено")).Concat(files).ToArray();
    }

    private void RememberOpenedFile(string path)
    {
        recentFiles.Remove(path);
        recentFiles.Insert(0, path);
        if (recentFiles.Count > 16) recentFiles.RemoveAt(16);
    }

    private bool FollowFilePlace(LabWindow window, string path)
    {
        if (!FilePlaces().Any(place => place.Path == path)) return false;
        // Empty standard folders become available only when the learner opens
        // them. Old routes and their recorded keyboard order stay reproducible.
        if (path != RecentFiles && !Terminal.DirectoryExists(path))
        {
            if (path != FilesHome + "/Desktop" && path != FilesHome + "/Documents") return false;
            Terminal.CreateFolder(path);
        }
        ChangeFolder(window, path);
        window.Status = "Готово";
        Version++;
        return true;
    }

    private bool FileManagerPointer(string action, string path)
    {
        var window = Active;
        if (window?.App != "files" || window.Focus is not ("body" or "file-search" or "file-results") ||
            Switcher || Overview || Screenshot || DesktopOverlay.Length != 0) return false;
        switch (action)
        {
            case "manager-place":
                return FollowFilePlace(window, path);
            case "manager-back":
                return Apply("file-back");
            case "manager-forward":
                return Apply("file-forward");
            case "manager-up":
                return Apply("file-parent");
            case "manager-search":
                return Apply("file-search-open");
            case "manager-select":
            case "manager-open":
                var entries = Entries(window);
                int index = Array.FindIndex(entries, entry => entry.Path == path);
                if (index < 0) return false;
                if (window.Focus == "file-search")
                {
                    window.Query = window.Input;
                    window.Focus = "file-results";
                }
                window.Item = index;
                Version++;
                if (action == "manager-select") return true;
                return Apply("item-open");
            default:
                return false;
        }
    }
}
