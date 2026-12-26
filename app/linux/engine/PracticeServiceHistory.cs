using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private sealed record PlayableExercise(string Id, string Kind, string Title, string Detail, DateTime Date, object Launch);
    private ShortcutReplayRecord shortcutReplay;
    private string selectedLabMission;

    private object PracticeHistory()
    {
        profile = store.Read();
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        return PracticedTyping().Concat(PracticedShortcuts()).Concat(PracticedLive())
            .Where(item => item.Date != default)
            .OrderByDescending(item => item.Date).ThenBy(item => item.Title, StringComparer.Ordinal)
            .DistinctBy(item => item.Id).ToArray();
    }

    private IEnumerable<PlayableExercise> PracticedTyping()
    {
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        var pairedResults = profile.Results.Where(result => result.Activity is "TypingPractice" or "LinuxTyping")
            .Select(result => result.Date).ToHashSet();
        foreach (var result in profile.Results)
        {
            var conditions = result.TypingConditions;
            // An unbounded exercise has no final key. Use the same meaningful
            // practice threshold as the session ledger for a deliberate finish.
            bool openPractice = conditions is { Cycles: 0, TimerSeconds: 0 } && result.Count >= JourneyRecords.OpenPracticeUnits;
            if (result.Count < 0 || result.Errors < 0 || result.Count == 0 && result.Errors == 0 ||
                !result.Completed && !result.ExamFailed && !openPractice) continue;
            string mode = result.Activity is "TypingPractice" or "LinuxTyping" ? result.Task : TypingModeRecords.LegacyMode(result);
            bool legacyOpen = mode == null && result.Count >= JourneyRecords.OpenPracticeUnits && !pairedResults.Contains(result.Date);
            if (legacyOpen)
                mode = result.Activity switch { "ContinuousRussian" => "Russian", "ContinuousEnglish" => "English",
                    "ContinuousPython" => "Project", "ContinuousSymbols" => "Symbols", _ => null };
            if (string.IsNullOrEmpty(mode)) continue;
            if (!titles.TryGetValue(mode, out string title)) titles[mode] = title = TypingRun.ReplayableTitle(profile, mode);
            if (title == null || conditions?.Material is string material && material != TypingModeRecords.Material(profile, mode)) continue;

            bool dedicatedExam = TypingExams.Find(mode) != null;
            bool examMode = result.IsExam || dedicatedExam;
            int level = Math.Clamp(conditions?.Level ?? 0, 0, 2);
            int seconds = Math.Clamp(conditions?.TimerSeconds ?? 0, 0, 3600);
            int cycles = (conditions?.Cycles == 0 || legacyOpen) && !examMode ? 0 :
                Math.Clamp(conditions?.Cycles ?? 1, 1, ClassicTypingPlan.MaxCycles);
            string knownLayout = conditions?.Layout ?? result.Language;
            string startLayout = knownLayout is "RU" or "EN" ? knownLayout : layout;
            string detail = examMode ? "Экзамен" : cycles == 0 ? "Без ограничения по объёму" : Difficulty(level);
            bool trueType = !examMode && conditions?.TrueType == true;
            if (trueType) detail = "True Type · " + detail;
            if (examMode && !dedicatedExam) title = "Экзамен · " + title;
            yield return new("typing/" + mode + (examMode ? "/exam" : trueType ? "/true-type" : ""), "typing", title, detail, result.Date,
                new { mode, level, cycles, infinite = cycles == 0, seconds, round = -1, examMode, trueType, layout = startLayout });
        }
    }

    private static string ShortcutReplayKey(ShortcutReplayRecord replay)
    {
        string target = string.IsNullOrEmpty(replay.Preset) ? string.Join("+", replay.Ids ?? []) : "preset/" + replay.Preset;
        return "shortcuts/" + target + (replay.ExamMode ? "/exam" : "") + (replay.NamesOnly ? "/names" : "");
    }

    private IEnumerable<PlayableExercise> PracticedShortcuts()
    {
        var skills = Skills().Where(skill => !skill.Hidden).ToDictionary(skill => skill.Id, StringComparer.Ordinal);
        var studied = profile.ShortcutHistory.Where(item => item.Correct && !item.IsSubstitute).Select(item => item.Skill).ToHashSet();
        var presets = CurrentPresets().Select(item => item.Preset).Where(item => item.Items.Any(member => skills.ContainsKey(member.Id)))
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        foreach (var replay in profile.ShortcutReplays)
        {
            string title;
            if (!string.IsNullOrEmpty(replay.Preset))
            {
                if (!presets.TryGetValue(replay.Preset, out var preset)) continue;
                if (replay.NamesOnly && !Skill.RecallTogether(PresetSelection(preset, skills).Select(item => item.Skill))) continue;
                title = preset.Title;
            }
            else
            {
                if (replay.Ids == null || replay.Ids.Length == 0 || replay.Ids.Any(id => string.IsNullOrEmpty(id) || !skills.ContainsKey(id)) ||
                    replay.Studied && replay.Ids.Count(studied.Contains) < 2) continue;
                if (replay.NamesOnly && !Skill.RecallTogether(replay.Ids.Where(id => !replay.Studied || studied.Contains(id)).Select(id => skills[id]))) continue;
                title = replay.Ids.Length == 1 ? skills[replay.Ids[0]].Title : "Серия команд";
            }
            yield return BuildShortcutReplay(replay, title);
        }

        // Old profiles only know which command was verified. Offer that
        // exact command, without inventing a preset or grouping unrelated keys.
        foreach (var attempt in profile.ShortcutHistory.Where(item => !item.ReplayTracked && item.Correct && !item.IsSubstitute && string.IsNullOrEmpty(item.Mission)))
        {
            if (string.IsNullOrEmpty(attempt.Skill) || !skills.TryGetValue(attempt.Skill, out var skill)) continue;
            var replay = new ShortcutReplayRecord { Ids = [skill.Id], Level = skill.Tier, Limit = 10, Date = attempt.Date };
            yield return BuildShortcutReplay(replay, skill.Title);
        }
    }

    private static PlayableExercise BuildShortcutReplay(ShortcutReplayRecord replay, string title)
    {
        string detail = replay.ExamMode ? "Экзамен" : string.IsNullOrEmpty(replay.Preset) || replay.FixedLength
            ? $"Заданий: {replay.Limit}" : $"Повторов на команду: {replay.Repetitions}";
        if (replay.NamesOnly) detail = "Названия команд · " + detail;
        return new(ShortcutReplayKey(replay), "shortcuts", title, detail, replay.Date,
            new { preset = replay.Preset ?? "", ids = replay.Ids ?? [], level = replay.Level, replay.Auto, replay.Studied,
                replay.Limit, replay.Repetitions, replay.ExamMode, replay.FixedLength, replay.NamesOnly });
    }

    private void SaveShortcutReplay(StudioProfile current)
    {
        if (shortcutReplay == null || run?.Finished != true || run.Attempts.Count == 0) return;
        shortcutReplay.Date = run.Attempts[^1].Date;
        string key = ShortcutReplayKey(shortcutReplay);
        if (current.ShortcutReplays.Any(item => ShortcutReplayKey(item) == key && item.Date > shortcutReplay.Date)) return;
        current.ShortcutReplays.RemoveAll(item => ShortcutReplayKey(item) == key);
        current.ShortcutReplays.Add(shortcutReplay);
        if (current.ShortcutReplays.Count > 200)
            current.ShortcutReplays = current.ShortcutReplays.OrderByDescending(item => item.Date).Take(200).ToList();
    }

    private void DescribeLabReplay(LabSessionRecord record)
    {
        string route = lab.RouteKind;
        record.ReplayRoute = route.Length > 0 ? route : string.IsNullOrEmpty(selectedLabMission) ? LiveRoutePolicy.Course : LiveRoutePolicy.Mission;
        record.ReplayMission = record.ReplayRoute is LiveRoutePolicy.Mission or LiveRoutePolicy.RecordedLoop ? selectedLabMission : null;
        record.ReplayExam = lab.ExamMode;
        record.ReplayAdaptive = lab.AdaptiveGuide;
        record.ReplayGraded = lab.ExamFailed;
    }

    private IEnumerable<PlayableExercise> PracticedLive()
    {
        var missions = (neutralProject ? NeutralProject.MissionCatalog : LiveCourse.Missions)
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        var evidence = profile.ShortcutHistory.Where(item => item.Correct && !string.IsNullOrEmpty(item.Session) && !string.IsNullOrEmpty(item.Mission))
            .ToLookup(item => item.Session);
        foreach (var record in profile.LabSessions.Concat(profile.LabRecords))
        {
            if ((!record.Completed || record.Solved <= 0) && (!record.ReplayGraded || record.Errors <= 0) ||
                !LabCatalog.Apps.Contains(record.App) || record.Level is < 0 or > 2) continue;
            string environment = record.App == "windows" ? "windows" : LabScene.DesktopEnvironment(record.DesktopEnvironment);
            if (!LabCatalog.VisibleApps(environment).Contains(record.App)) continue;
            string route = record.ReplayRoute;
            string mission = record.ReplayMission;
            bool examMode = record.ReplayExam || record.Mode == "exam" || record.Mode?.StartsWith("exam-", StringComparison.Ordinal) == true;
            if (string.IsNullOrEmpty(route))
            {
                var tried = evidence[record.Session].Select(item => item.Mission).Distinct().ToArray();
                if (record.Mode is "circle" or "exam-circle") route = "circle";
                else if (tried.Contains(LiveCourse.RecordedNavigation)) route = LiveRoutePolicy.RecordedLoop;
                else if (record.Mode == "exam") route = "exam";
                else if ((record.Mode == "exam-mission" || record.TimeLimit == 0 && record.ActionLimit == 0) &&
                    tried.Length == 1 && missions.ContainsKey(tried[0]))
                { route = LiveRoutePolicy.Mission; mission = tried[0]; }
                else if (record.Mode is "sandbox" or "drill" or "exam-course") route = LiveRoutePolicy.Course;
                else continue;
            }

            string title = record.App == "terminal" && environment == "windows" ? "PowerShell" : LabCatalog.Title(record.App);
            if (route == LiveRoutePolicy.RecordedLoop)
            {
                if (record.App != "code" || environment != "ubuntu" || record.Level != 0) continue;
                mission = LiveCourse.RecordedNavigation;
                title = LiveCourse.RecordedNavigationTitle;
            }
            else if (route == LiveRoutePolicy.Mission)
            {
                if (string.IsNullOrEmpty(mission) || !missions.TryGetValue(mission, out var scenario) || scenario.App != record.App ||
                    LabScene.MissionEnvironment(scenario) is string only && only != environment) continue;
                if (scenario.Level != record.Level && (record.App != "terminal" || environment != "windows" ||
                    LiveCourse.TerminalEnvironment(mission) != environment)) continue;
                title = scenario.Title;
            }
            else if (route == "circle")
            {
                if (record.App != "workday" || environment != "windows" || !CircleAvailable()) continue;
                title = "Рабочий круг";
            }
            else if (route is not (LiveRoutePolicy.Course or "exam")) continue;
            if (examMode) title = "Экзамен · " + title;
            yield return BuildLiveReplay(record, environment, route, mission, title, examMode);
        }

        if (!CircleAvailable() || profile.CircleWindowsCompleted <= 0 && profile.CircleChromeCompleted <= 0 && profile.CircleCodeCompleted <= 0)
            yield break;
        var circleDate = profile.CircleLastPlayed;
        if (circleDate == default)
            circleDate = profile.ShortcutHistory.Where(item => item.Correct && item.Mission?.StartsWith("circle-", StringComparison.Ordinal) == true)
                .Select(item => item.Date).DefaultIfEmpty().Max();
        if (circleDate != default)
            yield return BuildLiveReplay(new LabSessionRecord { App = "workday", Date = circleDate, TimeLimit = 0 },
                "windows", "circle", "", "Рабочий круг", false);
    }

    private bool CircleAvailable() => Math.Max(profile.CircleWindowsLevel, Math.Max(profile.CircleChromeLevel, profile.CircleCodeLevel)) >= 0;

    private static PlayableExercise BuildLiveReplay(LabSessionRecord record, string environment, string route, string mission, string title, bool examMode)
    {
        string detail = (environment == "windows" ? "Windows 10" : "Ubuntu") + " · " + Difficulty(record.Level);
        string id = $"live/{environment}/{record.App}/{route}/{mission}/{record.Level}" + (examMode ? "/exam" : "");
        string guidance = record.Guidance == "independent" ? "independent" : "guided";
        string mode = record.Mode is "sandbox" or "drill" ? record.Mode : guidance == "independent" ? "drill" : "sandbox";
        return new(id, "live", title, detail, record.Date, new { record.App, mode,
            record.Level, desktopProfile = environment, mission = mission ?? "", routeKind = route,
            seconds = Math.Max(0, record.TimeLimit), actionLimit = Math.Max(0, record.ActionLimit), guidance,
            adaptiveGuide = record.ReplayAdaptive, examMode });
    }

    private static string Difficulty(int level) => level switch { 2 => "Продвинутый", 1 => "Средний", _ => "Базовый" };
}
