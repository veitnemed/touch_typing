using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal readonly record struct LiveOpportunity(string Ability, string Condition, int Position, LiveAbility? Operation = null, int? Material = null)
{
    internal static LiveOpportunity At(FieldPlan plan, int position)
    {
        var goal = plan.Goals[position];
        var previous = position > 0 ? plan.Goals[position - 1] : null;
        // Use the exercise structure, independent of ticket numbers, names and
        // typed text. A wider selection or a transition between sources changes
        // the context of an otherwise identical command.
        string from = previous == null ? "start" :
            $"{previous.Action}/{previous.Page.Kind}/{(previous.Page == goal.Page ? "same" : "other")}";
        string operation = goal.Action switch
        {
            // Different keys at the insertion point, never raw learner input.
            FieldOp.InsertMark when goal.Diagnostic is { } d => $"InsertMark-{(int)d.Mark}",
            _ => goal.Action.ToString()
        };
        return new(LiveSkillMap.Board(goal).Id, $"{operation}/{goal.Page.Kind}/{goal.Count}/{from}", position);
    }
}

internal sealed partial class FieldBoard
{
    internal LiveOpportunity Opportunity => LiveOpportunity.At(plan, completed);
}

// A priority may change which document comes next. It never completes
// work on that document, and cannot displace any of the base materials.
internal sealed class LiveAdaptation
{
    private const int Strength = 2;
    private const int MaxPriority = 4;
    private readonly int materialCount;
    private readonly int allMaterials;
    private readonly string prefix;
    private readonly Dictionary<string, Focus> focus = new(StringComparer.Ordinal);
    private readonly List<Observation> pending = [];
    private readonly HashSet<int> signalled = [];
    private int settled, used;
    private int material = -1;

    private sealed record Focus(int Priority, int Material, string Condition, int ReadyAt);
    private readonly record struct Observation(LiveOpportunity Opportunity, int Material, bool Difficulty);

    internal LiveAdaptation(string lesson, bool windows, StudioProfile profile, int materials = FieldCatalog.MaterialCount)
    {
        // Keep material bits below the sign bit. Two materials guarantee
        // a different first item on the next pass.
        if (materials is < 2 or > 30) throw new ArgumentOutOfRangeException(nameof(materials));
        materialCount = materials;
        allMaterials = (1 << materials) - 1;
        prefix = (windows ? "windows/" : "ubuntu/") + lesson + "/";
        foreach (var row in profile.LiveAdaptive ?? [])
        {
            if (row?.Key == null || !row.Key.StartsWith(prefix, StringComparison.Ordinal) ||
                row.Key.Length == prefix.Length || !Valid(row)) continue;
            string ability = row.Key[prefix.Length..];
            focus.TryAdd(ability, new(row.Priority, row.Material, row.Condition, 1));
        }
    }

    private bool Valid(LiveAdaptiveFocus row) =>
        row.Priority is >= 1 and <= MaxPriority &&
        row.Material >= 0 && row.Material < materialCount && !string.IsNullOrWhiteSpace(row.Condition);

    internal bool Pending => pending.Count > 0;
    internal void Commit() => pending.Clear();

    // A fixed-length workshop can move a project inside its hand, but cannot
    // add or replace projects. The opening always comes before this review.
    internal IEnumerable<(string Ability, string Condition, int Material)> ReadyAfter(int steps) =>
        focus.Where(pair => pair.Value.ReadyAt <= settled + steps)
            .OrderByDescending(pair => pair.Value.Priority).ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => (pair.Key, pair.Value.Condition, pair.Value.Material));

    internal int Advance(int ordinary, Func<int, FieldPlan> plan) =>
        AdvanceUsing(ordinary, material =>
        {
            var next = plan(material);
            return Enumerable.Range(0, next.Goals.Count).Select(i => LiveOpportunity.At(next, i)).ToArray();
        });

    internal int AdvanceUsing(int ordinary, Func<int, LiveOpportunity[]> candidatesFor)
    {
        var ready = focus.Where(pair => pair.Value.ReadyAt <= settled)
            .OrderByDescending(pair => pair.Value.Priority).ThenBy(pair => pair.Key, StringComparer.Ordinal).ToArray();
        // One optional revisit *after* covering the deck. It does not count
        // towards the next deck, which starts on another material.
        bool full = used == allMaterials;
        if (full) used = 0;
        int available = allMaterials & ~used & ~(1 << material);
        int baseline = ordinary;
        while ((available & (1 << baseline)) == 0) baseline = (baseline + 1) % materialCount;
        if ((available & (available - 1)) == 0 || ready.Length == 0) return Enter(baseline);

        bool revisit = full && ready[0].Value.Priority > Strength &&
            (ready.Length == 1 || ready[0].Value.Priority > ready[1].Value.Priority);
        var candidates = new Dictionary<int, LiveOpportunity[]>();
        for (int offset = 0; offset < materialCount; offset++)
        {
            int candidate = (baseline + offset) % materialCount;
            if (!revisit && (available & (1 << candidate)) == 0) continue;
            candidates.Add(candidate, candidatesFor(candidate));
        }
        if (revisit)
        {
            var (ability, observation) = ready[0];
            int length = candidates.Values.Sum(items => items.Length);
            int work = candidates.Values.Sum(items => items.Count(item => item.Ability == ability));
            // More repetitions in a much longer job may still mean *less*
            // practice. Compare density against all ordinary jobs.
            var extra = candidates.Where(pair => pair.Key != material &&
                    Score(pair.Key, pair.Value, ability, observation).Count > 0 &&
                    pair.Value.Count(item => item.Ability == ability) * length > work * pair.Value.Length)
                .OrderByDescending(pair => (double)pair.Value.Count(item => item.Ability == ability) / pair.Value.Length)
                .Select(pair => pair.Key).FirstOrDefault(-1);
            if (extra >= 0) return Enter(extra, extraPractice: true);
            candidates.Remove(material);
        }
        foreach (var (ability, observation) in ready)
        {
            int chosen = baseline;
            var score = Score(baseline, candidates[baseline], ability, observation);
            foreach (var (candidate, opportunities) in candidates)
            {
                var alternative = Score(candidate, opportunities, ability, observation);
                if (alternative.CompareTo(score) <= 0) continue;
                score = alternative;
                chosen = candidate;
            }
            if (chosen != baseline) return Enter(chosen);
            if (score.Count > 0) break;
        }
        return Enter(baseline);
    }

    private static (int Count, int Early) Score(int candidate, LiveOpportunity[] opportunities, string ability, Focus observation)
    {
        if (candidate == observation.Material) return default;
        var first = Array.FindIndex(opportunities, opportunity => opportunity.Ability == ability);
        // An early return to the same conditions is not a new practice angle,
        // even if a different opportunity appears much later in this deal.
        if (first < 0 || opportunities[first].Condition == observation.Condition) return default;
        int count = opportunities.Count(opportunity => opportunity.Ability == ability && opportunity.Condition != observation.Condition);
        return (count, -opportunities[first].Position);
    }

    internal int Enter(int next) => Enter(next, extraPractice: false);

    private int Enter(int next, bool extraPractice)
    {
        if (!extraPractice) used |= 1 << next;
        material = next;
        signalled.Clear();
        return next;
    }

    internal void Difficulty(LiveOpportunity? opportunity)
    {
        if (opportunity is not { } target || !signalled.Add(target.Position)) return;
        Record(new(target, target.Material ?? material, true));
    }

    internal void Confirmed(LiveOpportunity? opportunity, PracticeAid assistance, bool corrected)
    {
        if (assistance == PracticeAid.Demo) Difficulty(opportunity);
        if (opportunity is { } target && assistance == PracticeAid.None && !corrected)
            Record(new(target, target.Material ?? material, false));
        settled++;
    }

    private void Record(Observation observation)
    {
        string key = observation.Opportunity.Ability;
        var prior = focus.GetValueOrDefault(key);
        int priority = Adjust(prior?.Priority ?? 0, prior?.Material ?? -1, prior?.Condition, observation);
        if (observation.Difficulty)
            focus[key] = new(priority, observation.Material, observation.Opportunity.Condition, settled + 2);
        else if (prior == null || priority == prior.Priority) return;
        else if (priority == 0) focus.Remove(key);
        else focus[key] = new(priority, observation.Material, observation.Opportunity.Condition, prior.ReadyAt);
        pending.Add(observation);
    }

    private static int Adjust(int priority, int priorMaterial, string priorCondition, Observation observation)
    {
        priority = Math.Clamp(priority, 0, MaxPriority);
        if (observation.Difficulty) return Math.Min(MaxPriority, priority + Strength);
        if (observation.Material == priorMaterial || observation.Opportunity.Condition == priorCondition) return priority;
        return Math.Max(0, priority - 1);
    }

    internal void Merge(StudioProfile profile)
    {
        if (!Pending) return;
        profile.LiveAdaptive ??= [];
        // A restored profile can contain duplicates or partial rows. Repair
        // only the keys this session has evidence for. Preserve other courses.
        var touched = pending.Select(x => prefix + x.Opportunity.Ability).ToHashSet(StringComparer.Ordinal);
        var found = new HashSet<string>(StringComparer.Ordinal);
        profile.LiveAdaptive.RemoveAll(row => row?.Key != null && touched.Contains(row.Key) &&
            (!Valid(row) || !found.Add(row.Key)));
        foreach (var observation in pending)
        {
            string key = prefix + observation.Opportunity.Ability;
            var prior = profile.LiveAdaptive.Find(row => row?.Key == key);
            int priority = Adjust(prior?.Priority ?? 0, prior?.Material ?? -1, prior?.Condition, observation);
            if (!observation.Difficulty && priority == (prior?.Priority ?? 0)) continue;
            if (priority == 0)
            {
                profile.LiveAdaptive.Remove(prior);
                continue;
            }
            if (prior == null) profile.LiveAdaptive.Add(prior = new() { Key = key });
            prior.Priority = priority;
            prior.Material = observation.Material;
            prior.Condition = observation.Opportunity.Condition;
        }
    }
}
