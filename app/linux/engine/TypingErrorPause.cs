using System;

namespace TouchTypingStudio;

internal sealed class TypingErrorPause
{
    private readonly Func<int> readSeconds;
    private long deadline;
    private int durationMs;

    internal long SavedDeadline { get; private set; }
    internal bool Pending => SavedDeadline != 0;
    internal void Clear() => SavedDeadline = 0;
    internal bool Ready => Pending && RemainingMs == 0;
    internal bool CountingDown => Pending && RemainingMs > 0;
    private int RemainingMs => (int)Math.Max(0, deadline - Environment.TickCount64);

    internal TypingErrorPause(Func<int> readSeconds, long savedDeadline = 0)
    {
        this.readSeconds = readSeconds;
        durationMs = Duration();
        if (savedDeadline <= 0 || durationMs == 0) return;
        // The monotonic deadline is authoritative while the app is open. The
        // saved wall-clock deadline carries the pause across an app restart.
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SavedDeadline = Math.Min(savedDeadline, now + durationMs);
        deadline = Environment.TickCount64 + Math.Max(0, SavedDeadline - now);
    }

    private int Duration() => Math.Clamp(readSeconds(), 0, StudioProfile.MaxTypingErrorPauseSeconds) * 1000;

    internal bool TryStart()
    {
        durationMs = Duration();
        if (durationMs == 0) return false;
        deadline = Environment.TickCount64 + durationMs;
        SavedDeadline = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + durationMs;
        return true;
    }

    internal object Snapshot()
    {
        if (!Pending) return null;
        int remainingMs = RemainingMs;
        return new { remainingMs, durationMs, awaitingCorrect = remainingMs == 0 };
    }
}
