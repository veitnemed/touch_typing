using System;

namespace TouchTypingStudio;

// A round keeps its own score and document state. This clock spans rounds, including
// the time spent reading a new brief. SelectionNow already excludes any F7 preview.
internal readonly record struct LiveSample(int Solved, int Errors, bool Started, bool Running, string Outcome);

internal sealed class LivePractice
{
    internal const int Minutes = 10;
    private const int Duration = Minutes * 60;
    private const long Limit = Duration * 1000L;
    private long elapsed;
    private long? since;
    private int solved, errors, independent;
    private bool usedHelp;
    private string lastResult = "";

    internal int Completed { get; private set; }
    internal bool Done { get; private set; }
    internal bool Recall => Completed > 0;
    internal void Assisted() => usedHelp = true;

    private long Time(long now) => Math.Min(Limit, elapsed + (since.HasValue ? Math.Max(0, now - since.Value) : 0));

    private void Freeze(long now)
    {
        elapsed = Time(now);
        since = null;
    }

    internal void Sync(EditorSession session, long now)
    {
        if (Done) return;
        if (session.Paused || session.Finished && !session.Saved) Freeze(now);
        else if (Recall || session.Sample.Running) since ??= now;
    }

    internal bool Expired(long now) => Time(now) >= Limit;

    internal void Finish(long now)
    {
        Freeze(now);
        Done = true;
    }

    // Only completed rounds count as transfer. The first is a guided baseline,
    // a request for help applies to just this round, and a partial round never
    // becomes a personal record, even on an exact ten-minute boundary.
    internal void Complete(EditorSession session, long now)
    {
        var sample = session.Sample;
        if (Recall && !usedHelp && sample.Errors == 0) independent++;
        solved += sample.Solved;
        errors += sample.Errors;
        Completed++;
        lastResult = sample.Outcome;
        usedHelp = false;
        since ??= now;
    }

    internal object View(EditorSession session, long now)
    {
        var sample = session.Sample;
        int all = solved + sample.Solved;
        int misses = errors + sample.Errors;
        int seconds = (int)(Time(now) / 1000);
        return new
        {
            duration = Duration, seconds, remaining = Duration - seconds,
            running = !Done && since.HasValue, completed = Completed, solved = all, errors = misses,
            accuracy = all == 0 ? 0 : 100d * all / (all + (double)misses), independent,
            @checked = Math.Max(0, Completed - 1), lastResult, done = Done
        };
    }
}
