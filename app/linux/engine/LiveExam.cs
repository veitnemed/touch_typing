using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Each question owns its starting scene. A mistake can never strand the next
// question behind a closed window, an empty history or an unfinished dialog.
internal sealed record LiveExamQuestion(string App, string TaskId);

internal static class LiveExam
{
    internal const int Total = 5, Required = Total;

    private static readonly Dictionary<string, string[][]> topics = new()
    {
        ["ubuntu"] = [
            ["overview", "maximize", "desktop", "switch-next", "close-window"],
            ["tile-left", "tile-right", "restore", "minimize", "workspace-next"],
            ["move-next", "move-prev", "workspace-prev", "switch-prev", "screenshot"]],
        ["windows"] = [
            ["win-start", "win-maximize", "win-desktop", "win-explorer", "win-close"],
            ["win-left", "win-right", "win-down", "win-switch", "win-task-view"],
            ["win-new-desktop", "win-prev-desktop", "win-next-desktop", "win-close-desktop", "win-explorer-parent"]],
        ["chrome"] = [
            ["new-tab", "url", "find", "next-tab", "close-tab"],
            ["restore-tab", "history", "downloads", "zoom-in", "bookmark"],
            ["bookmark-manager", "bookmarks", "fullscreen", "zoom-reset", "browser-tabs-open"]],
        ["code"] = [
            ["new-file", "quick-open", "find", "select-line", "save"],
            ["explorer", "project-search", "comment", "goto-line", "palette"],
            ["split", "code-rename", "code-definition", "move-line-down", "code-problem-next"]],
        ["terminal"] = [
            ["terminal-history-up", "terminal-submit", "terminal-cancel", "terminal-paste", "terminal-home"],
            ["terminal-search", "terminal-end", "terminal-history-down", "terminal-copy", "terminal-erase"],
            ["terminal-word-left", "terminal-word-right", "terminal-kill", "terminal-yank", "terminal-search"]],
        ["powershell"] = [
            ["terminal-history-up", "terminal-submit", "terminal-cancel", "terminal-paste", "terminal-home"],
            ["terminal-search", "terminal-copy", "terminal-history-down", "terminal-end", "terminal-paste"],
            ["terminal-word-left", "terminal-word-right", "terminal-search", "terminal-history-down", "terminal-copy"]]
    };

    internal static LiveExamQuestion[] Create(string app, string environment, int level, Random random)
    {
        bool rotating = ReferenceEquals(random, Random.Shared);
        int set = rotating
            ? PracticeSetRotation.Next($"live-exam/{app}/{environment}/{level}", 3, random)
            : 0;
        LiveExamQuestion[] For(string subject)
        {
            string topic = subject == "terminal" && environment == "windows" ? "powershell" : subject;
            var levels = topics[topic];
            var selected = levels[level].ToArray();
            if (set > 0)
            {
                var additions = levels[level == 0 ? 1 : level - 1].Except(selected).Take(2).ToArray();
                // Retain three objectives of the current level. The two
                // alternate sets replace different pairs of questions.
                Array.Copy(additions, 0, selected, (set - 1) * 2, additions.Length);
            }
            return selected.Select(id => new LiveExamQuestion(subject, id)).ToArray();
        }

        if (app != "workday")
        {
            var deck = For(app);
            random.Shuffle(deck);
            return deck;
        }
        var desktop = For(environment);
        if (!rotating) random.Shuffle(desktop);
        var mixed = new[] { desktop[set == 2 ? 2 : 0], desktop[set == 2 ? 4 : 1], For("chrome")[random.Next(Total)],
            For("code")[random.Next(Total)], For("terminal")[random.Next(Total)] };
        random.Shuffle(mixed);
        return mixed;
    }

    internal static LabTask Prepare(LiveExamQuestion question, LabScene scene, bool powerShell)
    {
        var id = question.TaskId;
        switch (question.App)
        {
            case "ubuntu":
                if (id is "move-next" or "move-prev" or "workspace-prev" or "workspace-next" or "switch-prev" or "switch-next")
                {
                    scene.PrepareGnomeWorkspaces();
                    if (id is "move-prev" or "workspace-prev") scene.Apply("move-next");
                }
                else { scene.Open("chrome"); scene.Open("code"); }
                if (id == "restore") scene.Apply("maximize");
                break;
            case "windows":
                scene.Open("chrome");
                scene.Open("code");
                if (id is "win-prev-desktop" or "win-next-desktop" or "win-close-desktop")
                {
                    scene.Apply("win-new-desktop");
                    if (id == "win-next-desktop") scene.Apply("win-prev-desktop");
                }
                if (id == "win-down") scene.Apply("win-maximize");
                if (id == "win-explorer-parent")
                {
                    scene.Open("files");
                    scene.Active.Folder = "/home/student/project";
                }
                break;
            case "chrome":
                if (id == "restore-tab") scene.Apply("close-tab");
                if (id == "zoom-reset") scene.Apply("zoom-in");
                break;
            case "code" when id is "code-rename" or "code-definition":
                scene.PrepareSymbolCase("code-rename-symbol");
                break;
            case "code" when id == "code-problem-next":
                scene.PrepareDiagnosticCase();
                break;
            case "code":
                scene.Active.Body = "total = 1\nprint(total)\n";
                scene.Active.Tab.SavedBody = id == "save" ? "total = 1\n" : scene.Active.Body;
                scene.Active.Cursor = 0;
                break;
            case "terminal":
                PrepareTerminal(scene, id, powerShell);
                break;
        }
        foreach (var w in scene.Windows) w.Status = "";
        var task = scene.WithBinding(LabCatalog.AllTasks.First(t => t.Id == id));
        string title = id switch
        {
            "win-start" => "Откройте меню «Пуск»",
            "win-down" => "Верните развёрнутому окну обычный размер",
            "win-desktop" => "Покажите рабочий стол",
            "win-explorer-parent" => "Перейдите из папки проекта в родительскую папку",
            "bookmarks" => "Покажите панель закладок",
            "fullscreen" => "Откройте текущую страницу на весь экран",
            "code-rename" => "Откройте переименование функции под курсором",
            "code-problem-next" => "Откройте строку с ошибкой из панели проблем",
            "terminal-word-left" => "Переместите курсор на одно слово назад",
            "terminal-word-right" => "Переместите курсор на одно слово вперёд",
            "terminal-erase" => "Удалите часть команды от начала до курсора",
            "terminal-yank" => "Вставьте последний удалённый фрагмент команды",
            _ => task.Title
        };
        if (scene.Terminal.IsPowerShell)
            task = task with { Keys = id switch
            {
                "terminal-home" => "Home", "terminal-end" => "End",
                "terminal-word-left" => "Ctrl+Left", "terminal-word-right" => "Ctrl+Right",
                _ => task.Keys
            }};
        return task with { Title = title, Text = "" };
    }

    private static void PrepareTerminal(LabScene scene, string id, bool powerShell)
    {
        string line = powerShell ? "Get-Content notes.txt" : "cat notes.txt";
        if (powerShell)
        {
            scene.Terminal.UsePowerShell();
            scene.Terminal.StoreFile("~/project/notes.txt", "Review complete.");
            scene.Active.Title = "Windows PowerShell";
        }
        scene.Clipboard = line;
        scene.PrepareHistory([powerShell ? "Get-Content notes.txt" : "pwd", line]);
        scene.TerminalInput = line;
        scene.Active.Cursor = line.Length;
        switch (id)
        {
            case "terminal-history-up": case "terminal-paste":
                scene.TerminalInput = ""; scene.Active.Cursor = 0; break;
            case "terminal-history-down":
                scene.TerminalInput = ""; scene.Active.Cursor = 0;
                scene.Apply("terminal-history-up"); break;
            case "terminal-end": case "terminal-word-right":
                scene.Active.Cursor = 0; break;
            case "terminal-copy":
                scene.Active.Select(0, line.IndexOf(' ')); break;
            case "terminal-kill":
                scene.Active.Cursor = line.IndexOf(' '); break;
            case "terminal-yank":
                scene.Active.Cursor = line.IndexOf(' '); scene.Apply("terminal-kill"); break;
            case "terminal-submit" when !powerShell:
                scene.TerminalInput = "pwd"; scene.Active.Cursor = 3; break;
        }
    }
}
