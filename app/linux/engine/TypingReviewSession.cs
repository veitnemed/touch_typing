using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TouchTypingStudio;

// A correction reuses the exact mixed-input engine (including physical chords).
// Its result stays out of normal-run records and the history used to qualify curriculum progress.
internal sealed class TypingReviewSession
{
    internal const int MinimumErrorPauseSeconds = 2;
    internal static int EffectiveErrorPauseSeconds(int configured) => Math.Max(MinimumErrorPauseSeconds, configured);

    internal readonly string SourceId;
    internal readonly string SourceMode;
    internal readonly ReviewDeck Deck;
    private readonly ExamReviewBaseline examBaseline;
    internal readonly MixedTypingRun Run;
    internal readonly bool RequiresCapture;
    internal int Revision;
    internal int WrittenAt;
    internal double SavedSeconds;
    internal long SavedErrorPause;
    internal bool FinishedOnDisk, Conflict;
    internal TypingReviewSession(TypingReviewTicket ticket, Func<int> errorPauseSeconds = null)
    {
        SourceId = ticket.SourceId;
        SourceMode = ticket.SourceMode;
        examBaseline = ticket.ExamBaseline;
        Deck = TypingReviewPlan.ReadDeck(ticket.Plan);
        RequiresCapture = ticket.SystemCapture || Deck.Units.Any(a => a.Command && a.Chord.UsesSystem);
        if (ticket.Position < 0 || ticket.Position >= Deck.Units.Length || ticket.Errors < 0 ||
            !double.IsFinite(ticket.Seconds) || ticket.Seconds < 0)
            throw new ArgumentException("Сохранённая позиция исправления неверна. Другие упражнения доступны.");
        var errors = string.IsNullOrEmpty(ticket.Mistakes) ? new Dictionary<TypingAtom,int>() :
            TypingReviewPlan.Load<ReviewMiss[]>(ticket.Mistakes).ToDictionary(
                x => new TypingAtom(x.Kind, x.Value, x.Layout), x => checked((int)x.Count));
        Run = MixedTypingRun.FromPlan("mistake-review", (TypingReviewLedger.Stage(ticket.SourceId) switch {
                1 => "Работа над ошибками · ", 2 when examBaseline == null => "Закрепление · ", _ => "Контроль · " }) + ticket.Title, Deck.Units,
            ticket.Position, ticket.Errors, ticket.Seconds, errors,
            errorPause: new TypingErrorPause(() => EffectiveErrorPauseSeconds(errorPauseSeconds?.Invoke() ?? 0),
                ticket.ErrorPauseUntil));
        Run.Latency.RestoreEvidence(ticket.ReviewTimingEvidence);
        Run.Confusions.Restore(ticket.ReviewConfusionEvidence);
        Revision = ticket.Revision; WrittenAt = ticket.Position + ticket.Errors;
        SavedSeconds = ticket.Seconds;
        SavedErrorPause = ticket.ErrorPauseUntil;
    }

    internal static object AttachOffer(object result, string attemptId, StudioProfile profile, IEnumerable<ReviewMiss> entries,
        bool windows, IEnumerable<TypingConfusion> confusions = null)
    {
        if (result == null) return null;
        var payload = JsonSerializer.SerializeToNode(result, Program.Json).AsObject();
        var state = payload["state"].AsObject();
        state["focusSummary"] = TypingReviewLedger.FocusSummary(entries, windows);
        state["errorBars"] = JsonSerializer.SerializeToNode(TypingReviewLedger.ErrorBars(entries, state["errors"].GetValue<long>(), windows), Program.Json);
        state["confusions"] = JsonSerializer.SerializeToNode(TypingConfusions.Display(confusions), Program.Json);
        state["attemptId"] = attemptId; state["isReview"] = false;
        var ticket = TypingReviewLedger.Find(profile, attemptId);
        state["reviewAvailable"] = ticket is { Completed: false };
        if (ticket?.ExamBaseline != null) state["examFeedback"] = TypingExamReview.Feedback(ticket.ExamBaseline);
        state["reviewRequiresCapture"] = ticket is { Completed: false, SystemCapture: true };
        return payload;
    }

    internal object State(string layout, TypingInputOutcome? inputOutcome = null, bool compactTyping = false)
    {
        var state = JsonSerializer.SerializeToNode(Run.State(layout, inputOutcome, compactTyping), Program.Json).AsObject();
        int at = Run.Position;
        state["before"] = Deck.Ribbon(Math.Max(0, at - 18), at, Run.WindowsLabels, separatorAfterEnd: true);
        state["after"] = Deck.Ribbon(at, Math.Min(Deck.Units.Length, at + 75), Run.WindowsLabels);
        state["source"] = examBaseline == null ? Deck.GroupLabel(at) :
            (TypingReviewLedger.Stage(SourceId) == 1 ? "Тренировка · " : "Контроль · ") + TypingExamReview.Focus(examBaseline);
        state["isReview"] = true;
        state["reviewStage"] = TypingReviewLedger.Stage(SourceId);
        state["reviewTotalStages"] = examBaseline == null ? 3 : 2;
        state["sourceMode"] = SourceMode;
        state["requiresSystemCapture"] = RequiresCapture;
        state["attemptId"] = SourceId;
        state["reviewAvailable"] = false;
        return state;
    }

    internal object Result(string layout, TypingReviewTicket next)
    {
        var state = (JsonObject)State(layout);
        state["errorBars"] = JsonSerializer.SerializeToNode(TypingReviewLedger.ErrorBars(
            PracticeService.ReviewMisses(Run.Mistakes), Run.Errors, Run.WindowsLabels), Program.Json);
        state["confusions"] = JsonSerializer.SerializeToNode(TypingConfusions.Display(Run.Confusions.Evidence()), Program.Json);
        if (examBaseline != null && Run.Completed)
            state["examFeedback"] = TypingExamReview.Feedback(examBaseline, Deck, Run);
        state["nextReviewId"] = next?.SourceId;
        state["nextReviewCaption"] = next == null ? null : TypingReviewLedger.FocusCaption(next);
        state["nextReviewLength"] = next == null || next.ExamBaseline != null ? null : TypingReviewLedger.PlannedLength(next);
        state["nextReviewRequiresCapture"] = next?.SystemCapture;
        return new { state, series = Array.Empty<object>() };
    }
}
