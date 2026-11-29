using System;

namespace TouchTypingStudio;

internal sealed class TypingErrorPause
{
    internal const int DurationMs = 3000;
    private long deadline;
    private bool spaceDown, armed;

    internal long SavedDeadline { get; private set; }
    internal bool Pending => SavedDeadline != 0;
    private int RemainingMs => (int)Math.Max(0, deadline - Environment.TickCount64);

    internal TypingErrorPause(long savedDeadline = 0)
    {
        if (savedDeadline <= 0) return;
        // The monotonic deadline is authoritative while the app is open. The
        // saved wall-clock deadline carries the pause across an app restart.
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SavedDeadline = Math.Min(savedDeadline, now + DurationMs);
        deadline = Environment.TickCount64 + Math.Max(0, SavedDeadline - now);
    }

    internal void Start()
    {
        deadline = Environment.TickCount64 + DurationMs;
        SavedDeadline = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + DurationMs;
        Disarm();
    }

    internal void Disarm() => spaceDown = armed = false;

    internal bool Space(bool pressed, bool unmodified)
    {
        if (!Pending) return false;
        if (pressed)
        {
            if (spaceDown) return false;
            spaceDown = true;
            armed = unmodified && RemainingMs == 0;
            return false;
        }
        bool accepted = armed && unmodified;
        Disarm();
        if (accepted) SavedDeadline = 0;
        return accepted;
    }

    internal object Snapshot() => Pending ? new { remainingMs = RemainingMs, durationMs = DurationMs } : null;
}
