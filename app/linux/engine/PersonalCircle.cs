using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private object CircleSettings(JsonElement message)
    {
        string[] fields = ["windowsLevel", "chromeLevel", "codeLevel"];
        if (fields.Any(key => message.TryGetProperty(key, out _)))
        {
            int Choice(string key, int fallback)
            {
                if (!message.TryGetProperty(key, out var value)) return fallback;
                if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var level) && level is >= -1 and <= 2)
                    return level;
                throw new ArgumentException("Выберите уровень от 0 до 2 или отключите тему.");
            }
            Save(current =>
            {
                int windows = Choice(fields[0], current.CircleWindowsLevel);
                int chrome = Choice(fields[1], current.CircleChromeLevel);
                int code = Choice(fields[2], current.CircleCodeLevel);
                if (Math.Max(windows, Math.Max(chrome, code)) < 0)
                    throw new ArgumentException("Оставьте хотя бы одну тему в круге.");
                (current.CircleWindowsLevel, current.CircleChromeLevel, current.CircleCodeLevel) = (windows, chrome, code);
            });
        }
        else profile = store.Read();
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        return new { windowsLevel = profile.CircleWindowsLevel, chromeLevel = profile.CircleChromeLevel,
            codeLevel = profile.CircleCodeLevel, windowsCompleted = profile.CircleWindowsCompleted,
            chromeCompleted = profile.CircleChromeCompleted, codeCompleted = profile.CircleCodeCompleted };
    }

    private bool SaveCircleEpisodes()
    {
        if (lab == null || lab.PendingCircleWins == default) return true;
        var wins = lab.PendingCircleWins;
        int actionCount = lab.FinishedCircleAttempts;
        // Save all earned counters and keyboard evidence in one locked profile update.
        // Keep the in-memory batch until the atomic file replacement succeeds.
        Save(current =>
        {
            current.CircleWindowsCompleted += wins.Windows;
            current.CircleChromeCompleted += wins.Chrome;
            current.CircleCodeCompleted += wins.Code;
            current.CircleLastPlayed = DateTime.Now;
            current.ShortcutHistory.AddRange(lab.Attempts.Take(actionCount));
            TrimShortcutHistory(current);
        });
        labSaveError = store.Error;
        if (labSaveError != null) return false;
        lab.PendingCircleWins = default;
        lab.Attempts.RemoveRange(0, actionCount);
        lab.FinishedCircleAttempts = 0;
        return true;
    }
}

internal sealed class PersonalCircle
{
    private readonly List<LiveMission> lessons = [];
    internal int EpisodeCount => lessons.Count;
    private readonly List<LiveMission> remaining = [];
    private string previousId, previousTrack;
    private readonly string openingScope;

    internal PersonalCircle(StudioProfile profile)
    {
        // Each level covers every skill. Longer variations combine several gestures before changing context.
        void Add(string track, int level, string id, string title, string basic, string intermediate, string advanced,
            Action<LabScene> prepare = null)
        {
            if (level < 0) return;
            string route = level == 0 ? basic : level == 1 ? intermediate : advanced;
            lessons.Add(new(track, level, "circle-" + track + "-" + id, title, [new(title, route)], Curated: true, Prepare: prepare));
        }
        int windows = profile.CircleWindowsLevel, chrome = profile.CircleChromeLevel, code = profile.CircleCodeLevel;
        openingScope = $"circle/{windows}/{chrome}/{code}";
        Add("windows", windows, "start", "Откройте приложение через Пуск",
            "win-start win-overlay-open", "win-start circle-start-search win-overlay-open win-maximize",
            "win-start circle-start-search win-overlay-open win-maximize win-down win-close");
        Add("windows", windows, "focus", "Переключитесь между окнами и вернитесь на рабочий стол",
            "win-switch win-desktop win-desktop", "win-switch win-maximize win-desktop win-desktop win-switch",
            "win-switch win-left win-overlay-open win-switch win-desktop win-desktop", s => { s.Open("chrome"); s.Open("code"); });
        Add("windows", windows, "close", "Разверните и закройте окно",
            "win-maximize win-close", "win-maximize win-switch win-close win-desktop win-desktop",
            "win-maximize win-down win-switch win-maximize win-close win-start win-overlay-open",
            s => { s.Open("chrome"); s.Open("files"); });
        Add("chrome", chrome, "address", "Откройте вкладку и введите запрос",
            "new-tab url browser-search", "new-tab url browser-search prev-tab next-tab",
            "new-tab url browser-search prev-tab next-tab close-tab restore-tab", s => s.PrepareBrowserPractice());
        Add("chrome", chrome, "tabs", "Переключайтесь между вкладками Chrome",
            "new-tab prev-tab next-tab", "new-tab prev-tab next-tab first-tab last-tab close-tab",
            "new-tab prev-tab first-tab last-tab close-tab restore-tab prev-tab next-tab");
        Add("chrome", chrome, "history", "Вернитесь к странице в Chrome",
            "new-tab close-tab restore-tab", "new-tab url browser-search back forward",
            "new-tab url browser-search pick:" + LabScene.RepositoryPage + " link-open back forward close-tab restore-tab",
            s => s.PrepareBrowserPractice());
        Add("code", code, "project", "Откройте проект, создайте файл в подпапке и запустите Python",
            "circle-folder-picker circle-folder-open circle-run terminal-toggle " + LiveCourse.CircleFileBlock + " circle-folder-close",
            "circle-folder-picker circle-folder-open " + LiveCourse.CircleFileBlock + " circle-run terminal-toggle circle-folder-close circle-recent circle-project-open circle-folder-close",
            "circle-folder-picker circle-folder-open quick-open quick:README.md quick-choose prev-tab circle-run terminal-toggle " + LiveCourse.CircleFileBlock + " circle-folder-close circle-recent circle-project-open circle-folder-close",
            s => s.PrepareCircleProject());
        Add("code", code, "edit", "Выделите текст с Shift и смените вкладку",
            "python-edit-home python-edit-select-end new-file prev-tab",
            "python-edit-home python-edit-select-word-right new-file prev-tab next-tab",
            "python-edit-home python-edit-select-end python-edit-select-word-left copy new-file paste prev-tab next-tab",
            s => s.PreparePythonEditExercise());
        Add("code", code, "rename", "Переименуйте символ проекта",
            "code-rename code-rename-confirm", "code-references code-reference-next code-reference-open code-rename code-rename-confirm",
            "code-references code-reference-next code-reference-open code-rename code-rename-confirm code-definition code-back",
            s => s.PrepareSymbolCase("code-rename-symbol"));
        Add("code", code, "file", "Переименуйте файл в дереве проекта",
            "explorer pick:@source file-name-start file-name-commit file-open",
            "explorer pick:@source file-name-start file-name-commit file-open new-file prev-tab",
            "explorer pick:@source file-name-start file-name-commit file-open new-file prev-tab next-tab prev-tab",
            s => s.PrepareProjectFiles("move", false));
        if (lessons.Count == 0) throw new ArgumentException("Выберите хотя бы одну тему круга.");
    }

    internal LiveMission Pick(Random random)
    {
        if (remaining.Count == 0) remaining.AddRange(lessons);
        var candidates = remaining.Where(m => m.App != previousTrack).ToArray();
        if (candidates.Length == 0) candidates = remaining.Where(m => m.Id != previousId).ToArray();
        if (candidates.Length == 0) candidates = remaining.ToArray();
        bool opening = previousId == null && ReferenceEquals(random, Random.Shared);
        if (opening) candidates = PracticeSetRotation.PreferFresh(openingScope, candidates, lesson => lesson.Id);
        var next = candidates[random.Next(candidates.Length)];
        if (opening) PracticeSetRotation.Remember(openingScope, next.Id);
        remaining.Remove(next);
        previousTrack = next.App; previousId = next.Id;
        return next;
    }
}
