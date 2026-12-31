using System;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private MixedTypingRun mixedTyping;

    private bool StartMixedTyping(JsonElement m)
    {
        string mode = Text(m, "mode");
        if (!MixedTypingRun.Modes.ContainsKey(mode)) return false;
        if (Flag(m, "trueType") && !Flag(m, "examMode") && MixedTypingRun.IsTextMode(mode)) return false;
        string startLayout = Text(m, "layout") is "RU" or "EN" ? Text(m, "layout") : layout;
        var (previous, trend) = NavigationPractice.IsDocument(mode) ? NavigationHistory.Baseline(profile, mode, startLayout) : (null, []);
        mixedTyping = MixedTypingRun.Create(mode, startLayout,
            Number(m, "level"), Number(m, "seconds"), Number(m, "cycles", 1), Flag(m, "infinite"),
            verifyInputs && m.TryGetProperty("seed", out _) ? new Random(Number(m, "seed")) : Random.Shared, rightAltMode, windows,
            Flag(m, "examMode"), ErrorPauseSetting(m), previousNavigation: previous);
        mixedTyping.NavigationHistory = trend;
        mixedTyping.PhysicalHands = mixedTyping.Mode != NavigationPractice.SelectionMode && Flag(m, "physicalHands");
        mixedTyping.SetLayoutBindings(forward, backward);
        mixedTyping.SetGuide(profile.RightHandChord, rightAltMode, windows);
        BeginTypingOwnership(profile.ClassicTypingDraft, false);
        typing = null;
        return true;
    }

    private bool ContinueMixedTyping(JsonElement m)
    {
        var restored = MixedTypingRun.Restore(profile.ClassicTypingDraft, ErrorPauseSetting(m));
        if (restored == null) return false;
        mixedTyping = restored;
        if (NavigationPractice.IsDocument(restored.Mode))
            restored.NavigationHistory = NavigationHistory.Baseline(profile, restored.Mode, restored.StartLayout).Trend;
        mixedTyping.PhysicalHands = mixedTyping.Mode != NavigationPractice.SelectionMode && Flag(m, "physicalHands");
        mixedTyping.SetLayoutBindings(forward, backward);
        mixedTyping.SetGuide(profile.RightHandChord, rightAltMode, windows);
        BeginTypingOwnership(profile.ClassicTypingDraft, true);
        typing = null;
        return true;
    }

    private void SuspendMixedTyping()
    {
        var t = mixedTyping;
        if (t == null) return;
        t.Pause();
        if (t.Finished) { FinishMixedTyping(); return; }
        if (t.Exam == null && t.CanSave) SaveTypingCheckpoint(t.Draft());
    }

    private void FinishMixedTyping()
    {
        var t = mixedTyping;
        if (t == null) return;
        t.Pause();
        if (!t.CanSave) return;
        if (SaveTypingOutcome(t.AttemptId, p =>
        {
            var item = t.MakeResult(DateTime.Now);
            item.TimingEvidence = t.Latency.SaveEvidence();
            if (NavigationPractice.IsDocument(t.Mode))
                NavigationHistory.Record(p, t.Mode, t.StartLayout, t.AttemptId, t.NavigationStats);
            TypingModeRecords.PreserveHistory(p);
            TypingModeRecords.Record(p, item, t.Level, t.Cycles, t.TimeLimit, -1, t.StartLayout, completed: item.Completed);
            if (!item.IsExam)
            {
                JourneyRecords.RecordTyping(p, item);
            }
            else item.PracticeAttemptId = t.AttemptId;
            p.Results.Add(item);
            if (p.Results.Count > 500) p.Results.RemoveRange(0, p.Results.Count - 500);
            TypingReviewLedger.Register(p, item, t.AttemptId, t.Title, ReviewMisses(t.Mistakes),
                t.Latency.ReviewEvidence(), t.Confusions.Evidence());
        })) t.Saved();
    }

    private object MixedInputState(JsonElement m)
    {
        if (mixedTyping == null) throw new InvalidOperationException("Сначала выберите упражнение на ввод.");
        var outcome = mixedTyping.PhysicalInput(TypingInput.NormalizeKey(Text(m, "key")), Flag(m, "pressed"));
        if (mixedTyping.Finished) FinishMixedTyping();
        return mixedTyping.State(Text(m, "layout"), outcome, compactTyping);
    }
}
