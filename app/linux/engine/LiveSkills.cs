using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace TouchTypingStudio;

// One primary source per *confirmed* action lets the result explain the
// difference between a perfect attempt and an unaided one. Opening a demo
// is counted separately and doesn't mean the action was completed.
internal enum PracticeAid { None, Example, Pointer, Hint, Demo }

// Evidence is collected in memory while typing. The pending delta is merged
// under the same lock as the lesson record, and survives a failed write.
internal sealed class LiveSkills(string lesson, bool windows, StudioProfile profile)
{
    private const int DifficultyLimit = 4, DifficultyPerError = 2, DifficultyWithHelp = 2;
    private readonly string run = Guid.NewGuid().ToString("N");
    private readonly Dictionary<LiveAbility, Summary> rows = [];
    private readonly List<Trial> pending = [];
    private readonly HashSet<LiveAbility> involved = [];
    private int misses, highest;
    private PracticeAid aid;
    private long started;
    private readonly record struct Trial(LiveAbility Ability, string Context = "", PracticeAid Aid = PracticeAid.None,
        int Milliseconds = 0, bool Corrected = false, int Errors = 0)
    {
        internal bool Help => Aid != PracticeAid.None;
    }
    private sealed class Summary(LiveAbility ability)
    {
        internal readonly LiveAbility Ability = ability;
        internal readonly List<int> Times = [];
        internal LiveSkillRecord Lifetime;
        internal int Solved, Errors, Assisted, Independent, Demos, Transfer, Returning, Priority;
        internal int Guided, WithHint, WithDemo, WithPointer, Corrected;
        internal string LastDifficulty = "";
        internal double Accuracy => Solved == 0 ? 0 : 100d * Solved / (Solved + (double)Errors);
        internal string Stage
        {
            get
            {
                if (Solved == 0) return Demos > 0 ? "Знакомство" : "Попробуйте ещё";
                if (Independent == 0) return WithHint > 0 ? "С подсказкой" : WithDemo > 0 ? "После показа" :
                    Guided > 0 ? "По образцу" : WithPointer > 0 ? "С мышью" : "С исправлением";
                if (Lifetime.Returns > 0 && Lifetime.Transfers >= 4 && Lifetime.Independent >= 8 &&
                    Lifetime.Streak >= 5 && Accuracy >= 90 && Stable(Lifetime.Times)) return "Стабильно";
                if (Returning > 0) return "В новом занятии";
                return Transfer > 0 ? "На новом материале" : "Самостоятельно";
            }
        }
        internal object View() => new
        {
            Ability.Id, Ability.Title, Solved, Errors, Assisted, Independent, Transfer, Returning, Demos, Accuracy,
            Guided, WithHint, WithDemo, WithPointer, Corrected,
            streak = Lifetime.Streak, medianSeconds = Median(Times) / 1000d, Stage
        };
    }

    // Only the most recent clean, timed trials enter stability. A single
    // instant gesture or a repeat storm must not be enough to reach it.
    private static double Median(List<int> times)
    {
        if (times.Count == 0) return 0;
        var sorted = times.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + (double)sorted[sorted.Length / 2]) / 2;
    }

    private static bool Stable(List<int> times)
    {
        if (times.Count < 5) return false;
        double typical = Median(times);
        return times.Count(t => t >= typical * .5 && t <= typical * 1.5) >= Math.Ceiling(times.Count * .75);
    }

    private string Key(LiveAbility skill) => (windows ? "windows/" : "ubuntu/") + skill.Id;
    private static int Add(int count, int delta = 1) => (int)Math.Clamp((long)Math.Max(0, count) + delta, 0, int.MaxValue);

    private Summary Row(LiveAbility ability)
    {
        if (rows.TryGetValue(ability, out var row)) return row;
        string key = Key(ability);
        var prior = profile.LiveSkills?.Find(r => r?.Key == key);
        var lifetime = new LiveSkillRecord { Key = key };
        if (prior != null)
        {
            lifetime.LastCase = prior.LastCase;
            lifetime.LastRun = prior.LastRun;
            lifetime.Solved = prior.Solved;
            lifetime.Errors = prior.Errors;
            lifetime.Independent = prior.Independent;
            lifetime.Assisted = prior.Assisted;
            lifetime.Transfers = prior.Transfers;
            lifetime.Returns = prior.Returns;
            lifetime.Streak = Math.Max(0, prior.Streak);
            lifetime.Times = prior.Times?.Where(ValidTime).TakeLast(8).ToList() ?? [];
        }
        rows[ability] = row = new(ability) { Lifetime = lifetime };
        return row;
    }

    internal void Help(PracticeAid source)
    {
        if (source > aid) aid = source;
    }
    internal void Demo(LiveTarget target)
    {
        Help(PracticeAid.Demo);
        Row(target.Ability).Demos++;
    }

    internal void Used(LiveAbility ability) => involved.Add(ability);

    internal void Observe(LiveTarget target, LiveSample before, LiveSample after, long time, LiveAbility? submitted)
    {
        int added = Math.Max(0, after.Errors - before.Errors);
        if (added > 0)
        {
            misses = Add(misses, added);
            Record(new(target.Ability, Errors: added));
        }
        if (after.Solved <= before.Solved && !submitted.HasValue) return;
        // Never pay twice for undo and redo of the same workspace state.
        if (after.Solved > highest || submitted.HasValue && after.Solved == before.Solved)
        {
            var primary = submitted ?? target.Ability;
            var context = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                lesson + "/" + target.Context)), 0, 8);
            int ms = (int)Math.Clamp(time - started, 0, int.MaxValue);
            var support = aid != PracticeAid.None ? aid : target.Guided ? PracticeAid.Example : PracticeAid.None;
            Record(new(primary, context, support, ms, Corrected: misses > 0));
            foreach (var skill in involved)
                if (skill != primary)
                    Record(new(skill, context, support, Corrected: misses > 0));
        }
        highest = Math.Max(highest, after.Solved);
        ResetObjective(time);
    }

    private void ResetObjective(long time)
    {
        involved.Clear();
        aid = PracticeAid.None;
        misses = 0;
        started = time;
    }

    internal void Round(long time)
    {
        highest = 0;
        ResetObjective(time);
    }

    private static bool ValidTime(int ms) => ms is >= 60 and <= 120000;
    private void Record(Trial trial)
    {
        var row = Row(trial.Ability);
        if (trial.Errors > 0)
        {
            row.Errors = Add(row.Errors, trial.Errors);
            row.LastDifficulty = "error";
            row.Priority = Math.Min(DifficultyLimit, row.Priority + Math.Min(trial.Errors, 2) * DifficultyPerError);
        }
        else
        {
            row.Solved++;
            if (trial.Help)
            {
                row.Assisted++;
                // An automatic first example is a reason to offer a fresh
                // context, never a stronger signal than a mistake.
                if (trial.Aid == PracticeAid.Example)
                {
                    row.Guided++;
                    if (row.Priority == 0)
                    {
                        row.Priority = 1;
                        row.LastDifficulty = "example";
                    }
                }
                else
                {
                    if (trial.Aid == PracticeAid.Demo) row.WithDemo++;
                    if (trial.Aid == PracticeAid.Hint) row.WithHint++;
                    if (trial.Aid == PracticeAid.Pointer) row.WithPointer++;
                    row.LastDifficulty = trial.Aid switch
                    {
                        PracticeAid.Demo => "demo", PracticeAid.Pointer => "pointer", _ => "hint"
                    };
                    row.Priority = Math.Min(DifficultyLimit, row.Priority + DifficultyWithHelp);
                }
            }
            else if (trial.Corrected) row.Corrected++;
            else
            {
                row.Independent++;
                row.Priority = Math.Max(0, row.Priority - 1);
                var prior = row.Lifetime;
                if (Changed(prior, trial)) row.Transfer++;
                if (Returned(prior)) row.Returning++;
                if (ValidTime(trial.Milliseconds)) row.Times.Add(trial.Milliseconds);
            }
        }
        Apply(row.Lifetime, trial);
        pending.Add(trial);
    }

    private static bool Changed(LiveSkillRecord r, Trial trial) =>
        !string.IsNullOrEmpty(r.LastCase) && r.LastCase != trial.Context;
    private bool Returned(LiveSkillRecord r) => !string.IsNullOrEmpty(r.LastRun) && r.LastRun != run;

    private void Apply(LiveSkillRecord r, Trial trial)
    {
        // A rejected action belongs to the skill attempted at that moment,
        // even if the learner ends here or then submits a different operation.
        if (trial.Errors > 0)
        {
            r.Errors = Add(r.Errors, trial.Errors);
            r.Streak = 0;
            return;
        }
        r.Solved = Add(r.Solved);
        if (trial.Help) r.Assisted = Add(r.Assisted);
        if (trial.Help || trial.Corrected)
        {
            r.Streak = 0;
            return;
        }
        r.Independent = Add(r.Independent);
        r.Streak = Add(r.Streak);
        if (Changed(r, trial)) r.Transfers = Add(r.Transfers);
        if (Returned(r)) r.Returns = Add(r.Returns);
        r.LastCase = trial.Context;
        r.LastRun = run;
        if (!ValidTime(trial.Milliseconds)) return;
        r.Times ??= [];
        r.Times.RemoveAll(t => !ValidTime(t));
        r.Times.Add(trial.Milliseconds);
        if (r.Times.Count > 8) r.Times.RemoveRange(0, r.Times.Count - 8);
    }

    internal bool Pending => pending.Count > 0;
    internal void Commit() => pending.Clear();

    internal void Merge(StudioProfile current)
    {
        current.LiveSkills ??= [];
        foreach (var trial in pending)
        {
            string key = Key(trial.Ability);
            var record = current.LiveSkills.Find(r => r?.Key == key);
            if (record == null) current.LiveSkills.Add(record = new() { Key = key });
            Apply(record, trial);
        }
    }

    private IEnumerable<Summary> Ranked => rows.Values.OrderByDescending(row => row.Priority)
        .ThenBy(row => row.Accuracy).ThenByDescending(row => row.Solved);
    internal object[] View() => Ranked.Select(row => row.View()).ToArray();
    internal object Suggestion()
    {
        foreach (var row in Ranked.Where(r => r.Priority > 0 && (r.Solved > 0 || r.Errors > 0)))
        {
            var next = FieldCatalog.Review(lesson, windows, row.Ability);
            if (next != null) return new { next.Id, next.Title, skill = row.Ability.Title, ability = row.Ability.Id, reason = row.LastDifficulty };
        }
        return null;
    }
}
