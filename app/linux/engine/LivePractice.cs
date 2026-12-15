using System;

namespace TouchTypingStudio;

// A round keeps its own score and document state. This clock spans rounds, including
// the time spent reading a new brief. SelectionNow already excludes any F7 preview.
internal readonly record struct LiveSample(int Solved, int Errors, bool Started, bool Running, string Outcome);

internal sealed class LivePractice(string lesson, bool windows, StudioProfile profile, bool recall, LiveAdaptation adaptation = null)
{
    internal const int Minutes = 10;
    private const int Duration = Minutes * 60;
    private int duration = Duration;
    private long Limit => duration * 1000L;
    private long elapsed;
    private long? since;
    private int solved, errors, independent;
    private bool usedHelp;
    private string lastResult = "";
    private LiveTarget target;
    private LiveOpportunity? opportunity;
    private LiveAbility? submitted;
    private LiveSample before;
    private string saveError;
    internal LiveSkills Skills { get; } = new(lesson, windows, profile, adaptation);
    internal LiveAdaptation Adaptation => adaptation;

    internal int Completed { get; private set; }
    internal bool Done { get; private set; }
    internal bool Running => !Done && since.HasValue;
    internal bool Recall => recall || Completed > 0;
    internal void Assisted(PracticeAid source = PracticeAid.Hint)
    {
        usedHelp = true;
        Skills.Help(source);
        if (source == PracticeAid.Hint) Adaptation?.Difficulty(opportunity);
    }

    internal void Demonstrated(EditorSession session)
    {
        usedHelp = true;
        Skills.Demo(session.Target);
    }

    internal void BeginInput(EditorSession session)
    {
        submitted = null;
        before = session.Sample;
        target = session.Target;
        opportunity = adaptation == null ? null :
            session is FieldBoard board ? board.Opportunity : target.Opportunity;
    }

    internal void TerminalAttempt(LiveTarget action)
    {
        target = action;
        opportunity = action.Opportunity;
    }

    internal void CheckTerminalGoal(FieldTerminal shell)
    {
        if (opportunity is { } item && !shell.ConfirmedInstruction(item.Position)) opportunity = null;
    }

    internal void Submitted(LiveAbility skill) => submitted = skill;
    internal void Used(LiveAbility skill) => Skills.Used(skill);
    internal void ObserveInput(EditorSession session, long now) =>
        Skills.Observe(target, before, session.Sample, Time(now), submitted, opportunity);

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
        else if (Completed > 0 || session.Sample.Running) since ??= now;
    }

    internal bool Expired(long now) => Time(now) >= Limit;

    internal void Finish(long now, ProfileStore store, ref StudioProfile current)
    {
        Freeze(now);
        Done = true;
        if (!Skills.Pending) return;
        var updated = store.Update(Skills.Merge);
        saveError = store.Error;
        if (saveError != null) return;
        current = updated;
        Skills.Commit();
    }

    private bool CanExtend => Done && saveError == null && (elapsed < Limit || duration <= int.MaxValue - Duration);

    internal void Extend(EditorSession session, long now)
    {
        if (!CanExtend) throw new InvalidOperationException("Сначала сохраните результат занятия.");
        if (elapsed >= Limit) duration += Duration;
        Done = false;
        session.Resume(now);
        if (elapsed > 0) since = now;
        Sync(session, now);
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
        Skills.Round(Time(now));
    }

    internal object View(EditorSession session, long now)
    {
        var sample = session.Sample;
        int all = solved + sample.Solved;
        int misses = errors + sample.Errors;
        int seconds = (int)(Time(now) / 1000);
        var reflection = Done && saveError == null ? Skills.Reflection() : default;
        return new
        {
            duration, seconds, remaining = duration - seconds, activeMilliseconds = Done ? Time(now) : 0L,
            endReason = Done ? (elapsed >= Limit ? "time" : "user") : "",
            running = Running, completed = Completed, solved = all, errors = misses,
            accuracy = SelectionTraining.Accuracy(all, misses), independent,
            @checked = Math.Max(0, Completed - (recall ? 0 : 1)), lastResult, done = Done,
            canExtend = CanExtend, saveError = saveError == null ? "" : "проверьте доступ к папке профиля и повторите сохранение.",
            skillsSaved = Done && saveError == null && Skills.Recorded,
            skills = Done ? Skills.View() : [], reflection.Takeaway, reflection.Suggestion
        };
    }
}
