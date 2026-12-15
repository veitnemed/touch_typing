using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    // Derive recommendations from the operations in the current training
    // plans. An assignment never recommends itself or crosses desktop profiles.
    private sealed record ReviewPlan(string App, EditorLesson Card, LiveAbility[] Skills)
    {
        // Review ranking needs repetitions. The catalog needs each visible name once.
        public string[] Titles { get; } = Skills.Select(skill => skill.Title).Distinct().ToArray();
    }

    internal static Dictionary<string, string[]> PracticeSkills(string app, bool windows) =>
        (windows ? WindowsReview : LinuxReview).Value.Where(plan => plan.App == app)
            .ToDictionary(plan => plan.Card.Id, plan => plan.Titles);
    private static readonly Lazy<ReviewPlan[]> LinuxReview = new(() => ReviewPlans(false).ToArray());
    private static readonly Lazy<ReviewPlan[]> WindowsReview = new(() => ReviewPlans(true).ToArray());

    private static IEnumerable<ReviewPlan> ReviewPlans(bool windows)
    {
        foreach (var item in Items(windows))
        {
            if (item.App == "terminal")
            {
                var shell = new FieldTerminal(item, windows, new Random(0), 0);
                yield return new(item.App, item.Lesson, shell.Skills().ToArray());
                continue;
            }
            var plan = Create(item.App, item.Index, windows, new Random(0), 123);
            bool lineNavigation = plan.Keys.Contains("Ctrl+G", StringComparison.Ordinal);
            var skills = new List<LiveAbility>();
            foreach (var goal in plan.Goals)
            {
                skills.Add(LiveSkillMap.Board(goal));
                if (goal is { Page.Browser: true, Row: not null, Action: FieldOp.Copy or FieldOp.Link or FieldOp.Bookmark or FieldOp.ReviseLink })
                    skills.Add(LiveSkillMap.Search);
                if (goal.Page.Files && goal.Count > 1) skills.Add(LiveSkillMap.Group);
                if (goal is { Action: FieldOp.Copy, Page.Files: false }) skills.Add(LiveSkillMap.Copy);
                if (goal is { Page.Editor: true, Row: not null })
                {
                    if (goal.Page.Hidden) skills.Add(LiveSkillMap.QuickFile);
                    if (goal.EditorSearch.Length > 0) skills.Add(LiveSkillMap.Search);
                    if (lineNavigation) skills.Add(LiveSkillMap.GoToLine);
                }
            }
            yield return new(item.App, item.Lesson, skills.ToArray());
        }
        foreach (var card in EditorLesson.Training)
        {
            var skills = new List<LiveAbility> { LiveSkillMap.Editor(card.Id, 0), LiveSkillMap.Editor(card.Id, 1) };
            if (card.Id == EditorLesson.Assembly)
                skills.AddRange([LiveSkillMap.Select, LiveSkillMap.Copy, LiveSkillMap.Tabs]);
            yield return new("code", card, skills.ToArray());
        }
        yield return new("code", NightExpressSession.Card,
            [LiveSkillMap.Text, LiveSkillMap.Select, LiveSkillMap.Copy, LiveSkillMap.Tabs,
             LiveSkillMap.Search, LiveSkillMap.Execute]);
    }

    internal sealed record ReviewOption(string App, string Id, string Title, string Ability, string Skill);

    private static string ReviewKey(string app, bool windows) => (windows ? "windows/" : "ubuntu/") + app;

    internal static ReviewOption Review(string id, bool windows, string ability)
    {
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(ability)) return null;
        var plans = (windows ? WindowsReview : LinuxReview).Value;
        var app = Array.Find(plans, p => p.Card.Id == id)?.App;
        if (app == null) return null;
        var next = plans.Where(p => p.App == app && p.Card.Id != id && p.Skills.Any(s => s.Id == ability))
            .OrderByDescending(p => p.Skills.Count(s => s.Id == ability)).FirstOrDefault();
        if (next == null) return null;
        var skill = next.Skills.First(s => s.Id == ability);
        return new(app, next.Card.Id, next.Card.Title, skill.Id, skill.Title);
    }

    internal static ReviewOption Recall(StudioProfile profile, string app, bool windows)
    {
        string key = ReviewKey(app, windows);
        var row = profile?.LiveReviews?.Find(item => item?.Key == key);
        if (row == null) return null;
        // Ignore retired IDs, links to other modules and invalid profile data.
        var next = Review(row.Source, windows, row.Ability);
        return next?.App == app ? next : null;
    }

    internal static void SaveReview(StudioProfile profile, string lesson, bool windows,
        ReviewOption suggestion, Func<string, bool> independent)
    {
        if (suggestion == null && !(profile.LiveReviews?.Count > 0)) return;
        var app = suggestion?.App ?? Array.Find((windows ? WindowsReview : LinuxReview).Value,
            plan => plan.Card.Id == lesson)?.App;
        if (app == null) return;
        string key = ReviewKey(app, windows);
        profile.LiveReviews ??= [];
        if (suggestion == null)
        {
            // Opening a card, asking for help and practising another ability
            // cannot dismiss an unresolved review. Merge under the profile lock.
            profile.LiveReviews.RemoveAll(row => row?.Key == key && independent(row.Ability));
            return;
        }
        profile.LiveReviews.RemoveAll(row => row?.Key == key);
        profile.LiveReviews.Add(new() { Key = key, Source = lesson, Ability = suggestion.Ability });
    }
}
