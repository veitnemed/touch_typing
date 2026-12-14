using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Compare opportunities in the authored materials. A simulated difficulty
// here is deliberately extreme. No user actions or learning are inferred.
internal static class LiveScheduleChecks
{
    internal static void Run()
    {
        Compare(false);
        Compare(true);
    }

    private static void Compare(bool terminal)
    {
        int compared = 0, reordered = 0, denser = 0;
        var adjusted = new HashSet<string>();
        var denserCourses = new HashSet<string>();
        foreach (bool windows in new[] { false, true })
        foreach (string app in terminal ? new[] { "terminal", "basics" } :
            new[] { windows ? "windows" : "ubuntu", "chrome", "code", "workday", "circle" })
        for (int i = app == "code" ? 1 : 0; i < 10; i++)
        {
            string id = $"field-{app}-{i + 1:00}";
            FieldPlan Plan(int variant) => FieldCatalog.Create(app, i, windows, new Random(525), 677, variant);
            int materials = app == "basics" ? TerminalCourse.Variants : FieldCatalog.MaterialCount;
            LiveOpportunity[] Schedule(int variant)
            {
                if (terminal)
                    return new FieldTerminal(FieldCatalog.Find(id, windows), windows, new Random(525), variant).Opportunities;
                var plan = Plan(variant);
                return Enumerable.Range(0, plan.Goals.Count).Select(index => LiveOpportunity.At(plan, index)).ToArray();
            }
            var jobs = Enumerable.Range(0, materials).Select(Schedule).ToArray();
            if (jobs.Any(j => j.Length == 0)) throw new Exception($"Missing practice: {id}");

            foreach (var ability in jobs.SelectMany(j => j.Select(x => x.Ability)).Distinct())
            for (int first = 0; first < jobs.Length; first++)
            {
                string explain = $"{id} / {windows} / {ability} / {first}";
                var clean = Series(first, id, windows, jobs, null);
                var hard = Series(first, id, windows, jobs, ability);
                for (int j = 0; j < clean.Length; j++)
                {
                    if (clean[j] != (first + j) % jobs.Length) throw new Exception($"Changed clean rotation: {explain}");
                    if (j > 0 && hard[j] == hard[j - 1]) throw new Exception($"Repeated job: {explain}");
                    // In two full cycles, including any optional revisit, no
                    // material may have been crowded out.
                    int horizon = 2 * jobs.Length;
                    if (j >= horizon && hard[(j - horizon)..(j + 1)].Distinct().Count() != jobs.Length)
                        throw new Exception($"Missing material: {explain}");
                }
                int Count(int[] series) => series.Sum(m => jobs[m].Count(x => x.Ability == ability));
                compared++;
                if (!clean.SequenceEqual(hard)) { reordered++; adjusted.Add(id); }
                if (Count(clean) > Count(hard)) throw new Exception($"Lost target practice: {explain}");
                if (Count(clean) < Count(hard)) { denser++; denserCourses.Add(id); }
            }
        }
        if (terminal) Console.WriteLine("Terminal scheduling");
        if (denser == 0) throw new Exception("No targeted extra practice in the catalog");
        Console.WriteLine($"PASS {compared} schedule pairs, reordered {reordered} in {adjusted.Count} courses, " +
                          $"denser {denser} in {denserCourses.Count} courses");
    }

    private static int[] Series(int first, string id, bool windows, LiveOpportunity[][] jobs,
        string difficulty)
    {
        var deck = new LiveAdaptation(id, windows, new StudioProfile(), jobs.Length);
        var series = new int[24];
        int current = deck.Enter(first);
        for (int i = 0; i < series.Length; i++)
        {
            series[i] = current;
            foreach (var target in jobs[current])
            {
                bool miss = target.Ability == difficulty;
                if (miss) deck.Difficulty(target);
                deck.Confirmed(target, PracticeAid.None, miss);
            }
            current = deck.AdvanceUsing((current + 1) % jobs.Length, index => jobs[index]);
        }
        return series;
    }
}
