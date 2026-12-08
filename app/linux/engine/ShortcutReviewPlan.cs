using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed record ShortcutMistake(Skill Skill, int Attempts, int Errors);

internal sealed class ShortcutReviewPlan
{
    private static readonly int[] StageLengths = [14, 13, 13];
    internal static readonly int Length = StageLengths.Sum();

    private readonly Dictionary<string, Skill> skills;
    private readonly ShortcutMistake[] mistakes;
    private readonly Random random;
    private Skill[] route;
    private int stage, start, firstAttempt;

    internal ShortcutReviewPlan(Dictionary<string, Skill> skills, ShortcutMistake[] mistakes, Random random)
    {
        this.skills = skills;
        this.mistakes = mistakes;
        this.random = random;
    }

    internal ShortcutReviewPlan Restart(Random random) => new(skills, mistakes, random);

    internal static ShortcutMistake[] Analyze(IEnumerable<ShortcutAttempt> attempts, IReadOnlyDictionary<string, Skill> skills) =>
        attempts.Where(attempt => !attempt.IsSubstitute && skills.ContainsKey(attempt.Skill))
            .GroupBy(attempt => skills[attempt.Skill].Keys, StringComparer.Ordinal)
            .Select(group => (Failed: group.Where(attempt => !attempt.Correct).ToArray(), Attempts: group.Count()))
            .Where(item => item.Failed.Length > 0)
            .Select(item => new ShortcutMistake(skills[item.Failed[0].Skill], item.Attempts, item.Failed.Length))
            .OrderByDescending(item => item.Errors).ThenByDescending(item => (double)item.Errors / item.Attempts)
            .ThenBy(item => item.Skill.Title, StringComparer.Ordinal).ToArray();

    private static bool IsCombination(Skill skill) => skill.Gesture != null && skill.Action is not ("layout" or "layout-back" or "reboot");

    internal static bool CanPractice(ShortcutMistake[] mistakes) => mistakes.Any(item => IsCombination(item.Skill));

    internal Skill Next(int solved, IReadOnlyList<ShortcutAttempt> attempts)
    {
        if (route == null || solved >= start + route.Length)
        {
            int previousLength = route?.Length ?? 0;
            var recent = Analyze(attempts.Skip(firstAttempt), skills);
            string previousKeys = route?.Last().Keys;
            if (route != null) stage++;
            start += previousLength;
            firstAttempt = attempts.Count;
            var original = mistakes.Select(item => item.Skill).Where(IsCombination).ToArray();
            var remaining = recent.Select(item => item.Skill).Where(IsCombination).ToArray();
            var selection = remaining.Concat(original).DistinctBy(skill => skill.Keys);
            if (stage == 2)
            {
                // Retest weak combinations amid commands the learner already used successfully.
                var matching = selection.Take(8).ToArray();
                var familiar = skills.Values.Where(IsCombination).ToArray();
                random.Shuffle(familiar);
                selection = matching.Concat(familiar).DistinctBy(skill => skill.Keys);
            }
            int length = StageLengths[stage];
            var missedAgain = remaining.Select(skill => skill.Keys).ToHashSet(StringComparer.Ordinal);
            var initiallyMissed = original.Select(skill => skill.Keys).ToHashSet(StringComparer.Ordinal);
            var candidates = selection.Take(stage == 1 ? 6 : length).Select((skill, index) => (Skill: skill, Weight: stage switch
            {
                1 => (missedAgain.Count > 0 ? missedAgain.Contains(skill.Keys) : index == 0) ? 3 : 2,
                2 => initiallyMissed.Contains(skill.Keys) ? 2 : 1,
                _ => index == 0 ? 3 : 2
            })).ToArray();
            route = PracticeService.DrawPresetRoute(candidates, length, random);
            if (route[0].Keys == previousKeys)
            {
                int alternate = Array.FindIndex(route, skill => skill.Keys != previousKeys);
                if (alternate >= 0)
                    (route[0], route[alternate]) = (route[alternate], route[0]);
            }
        }
        return route[solved - start];
    }

    internal object Progress(int solved) => new
    {
        stage = stage + 1, stages = StageLengths.Length, stageSolved = solved - start, stageLimit = StageLengths[stage]
    };

    internal static ShortcutReviewPlan From(ShortcutRun run, Random random)
    {
        var exact = run.Attempts.Where(attempt => !attempt.IsSubstitute).ToArray();
        var skills = exact.Select(attempt => run.SeenSkills[attempt.Skill]).DistinctBy(skill => skill.Id)
            .ToDictionary(skill => skill.Id, StringComparer.Ordinal);
        var mistakes = Analyze(exact, skills).Where(item => IsCombination(item.Skill)).ToArray();
        if (mistakes.Length == 0)
            throw new InvalidOperationException("В этой тренировке нет ошибок в сочетаниях для разбора.");
        return new ShortcutReviewPlan(skills, mistakes, random);
    }
}

internal sealed partial class PracticeService
{
    private object StartShortcutReview(JsonElement message)
    {
        if (run == null || run.ExamMode)
            throw new InvalidOperationException("Сначала завершите тренировку горячих клавиш.");
        string source = Text(message, "session");
        if (source.Length != 0 && source != run.Session)
            throw new InvalidOperationException("Результат тренировки больше недоступен.");
        SavePendingShortcuts();
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        var random = verifyInputs && message.TryGetProperty("seed", out _) ? new Random(Number(message, "seed")) : Random.Shared;
        var plan = run.Review?.Restart(random) ?? ShortcutReviewPlan.From(run, random);
        run = new ShortcutRun([], 0, false, false, ShortcutReviewPlan.Length, () => profile.ShortcutHistory,
            random: random, review: plan) { PhysicalHands = Flag(message, "physicalHands") };
        shortcutReplay = null;
        return ShortcutState();
    }
}
