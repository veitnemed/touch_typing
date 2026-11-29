using System;
using System.Linq;

namespace TouchTypingStudio;

internal static class LearningJourney
{
    private sealed record Goal(string Id, string Title, string Description);
    private sealed record Step(string Id, string Kind, string Target, string Title, string Description, bool Done,
        string Mission = null, int Level = 0);
    private static readonly Goal[] Goals =
    [
        new("fluency", "Печатать вслепую", "От опорных клавиш к длинным фразам и поиску в браузере."),
        new("office", "Работать с документами", "Набор слов и чисел, поиск материалов и рабочие сочетания."),
        new("developer", "Писать код", "Знаки в коде, редактирование проекта и команды терминала."),
        new("keyboard", "Управлять без мыши", "Горячие клавиши, переключение окон и навигация по вкладкам.")
    ];

    private const int SessionXp = 20, ShortcutXp = 2, CircleXp = 5, XpPerLevel = 100, ShortcutTarget = 5;

    internal static void Select(StudioProfile p, string goal, string language)
    {
        if (!Goals.Any(g => g.Id == goal)) throw new ArgumentException("Выберите цель обучения.");
        if (language is not ("RU" or "EN")) throw new ArgumentException("Выберите русскую или английскую раскладку.");
        var progress = JourneyRecords.Progress(p);
        progress.Goal = goal;
        progress.Layout = language;
    }

    internal static object State(StudioProfile p, string environment, string currentLayout, string previewLayout = null)
    {
        var progress = JourneyRecords.Progress(p);
        var goal = Goals.FirstOrDefault(g => g.Id == progress.Goal);
        string language = progress.Layout is "RU" or "EN" ? progress.Layout : currentLayout;
        var steps = Steps(p, goal?.Id, language, environment);
        string previewLanguage = previewLayout is "RU" or "EN" ? previewLayout : language;
        var choices = Goals.Select(g => new {
            g.Id, g.Title, g.Description,
            steps = (g.Id == goal?.Id && previewLanguage == language ? steps : Steps(p, g.Id, previewLanguage, environment))
                .Select(s => new { s.Title, s.Kind })
        });
        long episodes = (long)p.CircleWindowsCompleted + p.CircleChromeCompleted + p.CircleCodeCompleted;
        long xp = SessionXp * (progress.TypingSessions + progress.LiveSessions)
            + ShortcutXp * progress.ShortcutActions + CircleXp * episodes;
        return new
        {
            goals = choices, goal = goal?.Id, layout = language, title = goal?.Title, description = goal?.Description,
            xp, level = 1 + xp / XpPerLevel, levelXp = xp % XpPerLevel, levelTarget = XpPerLevel,
            done = steps.Count(s => s.Done), total = steps.Length, steps, next = steps.FirstOrDefault(s => !s.Done),
            xpHint = "20 XP за завершённое занятие по печати или Live, 2 XP за задание на клавиши, 5 XP за эпизод личного круга. В бесконечном режиме без таймера — от 60 знаков."
        };
    }

    private static Step[] Steps(StudioProfile p, string goal, string language, string environment)
    {
        var progress = p.Journey;
        bool russian = language == "RU";
        Step Typing(int russianLesson, int englishLesson, string previousSkill)
        {
            string locale = language.ToLowerInvariant();
            var lesson = TypingCurriculum.Find($"stamina-{locale}-{(russian ? russianLesson : englishLesson)}");
            // The learner already earned this plan step in the earlier course.
            // Only attempts in the new exercise count toward its card record.
            var previous = TypingCurriculum.Find($"keys-{locale}-{previousSkill}");
            string target = "lesson:" + lesson.Id;
            bool done = lesson.GoodRounds(p) > 0 || previous.GoodRounds(p) > 0;
            string cue = $"Пройдите один подход с точностью от {p.Training.Goal}%.";
            var last = p.Results.LastOrDefault(r => r.Task == target && r.Completed && r.Count > 0);
            if (!done && last != null && last.Accuracy < p.Training.Goal)
                cue = $"Последняя точность {TypingPrecision.Label(last.Count, last.Errors)}. Замедлите темп и наберите от {p.Training.Goal}%.";
            return new(target, "typing", target, lesson.Title, cue, done);
        }
        Step Live(string missionId)
        {
            var mission = LiveCourse.Missions.First(m => m.Id == missionId);
            string key = JourneyRecords.LiveKey(mission.App, environment);
            string module = mission.App == "terminal" ? (environment == "windows" ? "PowerShell" : "Bash") : LabCatalog.Title(mission.App);
            return new("live:" + key, "live", mission.App, mission.Title,
                $"Для зачёта завершите любое занятие Live в разделе «{module}».",
                progress.CompletedLiveApps.Contains(key), mission.Id, mission.Level);
        }
        Step Shortcuts() => new("shortcuts", "shortcuts", "", "Практика клавиш",
            $"Выполните пять заданий в тренажёре клавиш. Зачтено {Math.Min(progress.ShortcutActions, ShortcutTarget)} из {ShortcutTarget}.",
            progress.ShortcutActions >= ShortcutTarget);
        bool windows = environment == "windows";
        return goal switch
        {
            "fluency" => [Typing(1, 25, "anchor"), Typing(22, 50, "short-words"), Live("chrome-docs-reference"),
                Typing(23, 51, "long-words"), Typing(20, 48, "punctuation-mix")],
            "office" => [Typing(22, 50, "short-words"), Live("chrome-report"), Typing(12, 36, "dates"), Shortcuts(),
                Live(windows ? "workday-windows-return-0" : "workday-report")],
            "developer" => [Typing(19, 42, russian ? "quotes" : "brackets"), Live("code-line-edit"),
                Typing(16, 44, "symbols-mix"), Live(windows ? "terminal-delivery-hash-ps" : "terminal-delivery-hash-bash"),
                Live(windows ? "workday-windows-0" : "workday-source-note")],
            "keyboard" => [Shortcuts(), Live(windows ? "windows-desktop-0" : "ubuntu-start"),
                Typing(1, 25, "anchor"), Live("chrome-return"), Live(windows ? "workday-windows-0" : "workday-source-note")],
            _ => []
        };
    }
}
