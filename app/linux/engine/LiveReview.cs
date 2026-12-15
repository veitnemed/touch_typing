using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal static partial class FieldCatalog
{
    // Derive recommendations from the operations in the current training
    // plans. An assignment never recommends itself or crosses desktop profiles.
    private sealed record ReviewPlan(string App, EditorLesson Card, LiveAbility[] Skills);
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

    internal static EditorLesson Review(string id, bool windows, LiveAbility skill)
    {
        var plans = (windows ? WindowsReview : LinuxReview).Value;
        var app = Array.Find(plans, p => p.Card.Id == id)?.App;
        return plans.Where(p => p.App == app && p.Card.Id != id && p.Skills.Contains(skill))
            .OrderByDescending(p => p.Skills.Count(s => s == skill)).Select(p => p.Card).FirstOrDefault();
    }
}
