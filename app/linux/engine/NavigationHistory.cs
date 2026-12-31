using System;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed class NavigationDirectionStats
{
    public string Key { get; set; }
    public int Correct { get; set; }
    public int Errors { get; set; }
}

internal sealed class NavigationFlowStats
{
    public int ToMotionMs { get; set; }
    public int ToTextMs { get; set; }
    public int ToMotionCount { get; set; }
    public int ToTextCount { get; set; }
    public int Mixups { get; set; }
    public string Weakest { get; set; }
    public NavigationDirectionStats[] Directions { get; set; } = [];
    public bool Adaptive { get; set; }
    public bool LastMixup { get; set; }

    // Do not let text strokes mask movement errors or an untouched exercise become a zero.
    internal double? Accuracy
    {
        get
        {
            long correct = 0, errors = 0;
            foreach (var row in Directions) { correct += row.Correct; errors += row.Errors; }
            return correct + errors == 0 ? null : 100d * correct / (correct + errors);
        }
    }

    // History belongs to the response only. Never nest earlier runs in each saved row.
    internal object WithHistory(double[] trend) => new
    {
        ToMotionMs, ToTextMs, ToMotionCount, ToTextCount, Mixups, Weakest, Directions, Adaptive, LastMixup,
        Accuracy, previousAccuracy = trend.Length == 0 ? (double?)null : trend[^1], trend
    };
}

internal sealed partial class MixedTypingRun
{
    // Snapshot before the first input. A final state must not compare the run to itself.
    internal double[] NavigationHistory { get; set; } = [];
}

internal static class NavigationHistory
{
    private const int Limit = 10;
    private sealed record Entry(string Id, NavigationFlowStats Stats);
    private sealed record Archive(int Version, Entry[] En, Entry[] Ru)
    {
        internal Entry[] For(string layout) => layout == "RU" ? Ru : En;
    }

    internal static bool Measured(NavigationFlowStats stats) =>
        stats is { ToMotionMs: >= 0, ToTextMs: >= 0, ToMotionCount: >= 0, ToTextCount: >= 0, Mixups: >= 0,
            Directions.Length: > 0 and <= 6 } && stats.Weakest is not { Length: > 64 } &&
        stats.Directions.All(d => d is { Correct: >= 0, Errors: >= 0 } && NavigationPractice.IsMotion(d.Key)) &&
        stats.Directions.DistinctBy(d => d.Key).Count() == stats.Directions.Length && stats.Accuracy.HasValue;

    // Keep the latest result plus the same ten prior points when reopened from History.
    private static Entry[] Recent(Entry[] rows) =>
        rows?.Where(e => Guid.TryParseExact(e?.Id, "N", out _) && Measured(e.Stats))
            .TakeLast(Limit + 1).ToArray() ?? [];

    private static Archive Read(StudioProfile profile, string mode)
    {
        var data = mode == NavigationPractice.SelectionMode ? profile.NavigationSelectionHistory : profile.NavigationFlowHistory;
        if (data is { Length: > 0 and <= 65536 } raw)
        {
            try
            {
                var stored = JsonSerializer.Deserialize<Archive>(raw, Program.Json);
                if (stored?.Version == 1) return new(1, Recent(stored.En), Recent(stored.Ru));
                if (stored?.Version > 1) return null; // Preserve a newer schema on downgrade.
            }
            catch (JsonException) { } // A damaged optional measurement must not block typing.
        }
        return new(1, [], []);
    }

    internal static (NavigationFlowStats Previous, double[] Trend) Baseline(StudioProfile profile, string mode, string layout)
    {
        var rows = Read(profile, mode)?.For(layout) ?? [];
        return (rows.LastOrDefault()?.Stats, rows.TakeLast(Limit).Select(e => e.Stats.Accuracy.Value).ToArray());
    }

    internal static object Historical(StudioProfile profile, string mode, string layout, string id)
    {
        var rows = Read(profile, mode)?.For(layout) ?? [];
        int index = Array.FindIndex(rows, entry => entry.Id == id);
        return index < 0 ? null : rows[index].Stats.WithHistory(rows.Take(index).Select(e => e.Stats.Accuracy.Value).ToArray());
    }

    // Called inside the same profile transaction as the typing result. Only aggregate
    // measurements are retained, independently of the main 500-result rotation.
    internal static void Record(StudioProfile profile, string mode, string layout, string id, NavigationFlowStats stats)
    {
        if (!Measured(stats)) return;
        var archive = Read(profile, mode);
        if (archive == null || archive.For(layout).Any(e => e.Id == id)) return;
        var updated = Recent([.. archive.For(layout), new Entry(id, stats)]);
        archive = layout == "RU" ? archive with { Ru = updated } : archive with { En = updated };
        string saved = JsonSerializer.Serialize(archive, Program.Json);
        if (mode == NavigationPractice.SelectionMode) profile.NavigationSelectionHistory = saved;
        else profile.NavigationFlowHistory = saved;
    }
}
