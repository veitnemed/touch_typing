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
        Deck = TypingReviewPlan.ReadDeck(ticket.Plan);
        RequiresCapture = ticket.SystemCapture || Deck.Units.Any(a => a.Command && a.Chord.UsesSystem);
        if (ticket.Position < 0 || ticket.Position >= Deck.Units.Length || ticket.Errors < 0 ||
            !double.IsFinite(ticket.Seconds) || ticket.Seconds < 0)
            throw new ArgumentException("Сохранённая позиция исправления неверна. Другие упражнения доступны.");
        var errors = string.IsNullOrEmpty(ticket.Mistakes) ? new Dictionary<TypingAtom,int>() :
            TypingReviewPlan.Load<ReviewMiss[]>(ticket.Mistakes).ToDictionary(
                x => new TypingAtom(x.Kind, x.Value, x.Layout), x => checked((int)x.Count));
        Run = MixedTypingRun.FromPlan("mistake-review", (TypingReviewLedger.Stage(ticket.SourceId) switch {
                1 => "Работа над ошибками · ", 2 => "Закрепление · ", _ => "Контроль · " }) + ticket.Title, Deck.Units,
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
        state["errorBars"] = JsonSerializer.SerializeToNode(TypingReviewLedger.ErrorBars(entries, state["errors"].GetValue<long>(), windows), Program.Json);
        state["confusions"] = JsonSerializer.SerializeToNode(TypingConfusions.Display(confusions), Program.Json);
        state["attemptId"] = attemptId; state["isReview"] = false;
        var ticket = TypingReviewLedger.Find(profile, attemptId);
        state["reviewAvailable"] = ticket is { Completed: false };
        state["reviewRequiresCapture"] = ticket is { Completed: false, SystemCapture: true };
        return payload;
    }

    internal object State(string layout, TypingInputOutcome? inputOutcome = null)
    {
        var state = JsonSerializer.SerializeToNode(Run.State(layout, inputOutcome), Program.Json).AsObject();
        int at = Run.Position;
        state["before"] = Deck.Ribbon(Math.Max(0, at - 18), at, Run.WindowsLabels, separatorAfterEnd: true);
        state["after"] = Deck.Ribbon(at, Math.Min(Deck.Units.Length, at + 75), Run.WindowsLabels);
        state["source"] = Deck.GroupLabel(at);
        state["isReview"] = true;
        state["reviewStage"] = TypingReviewLedger.Stage(SourceId);
        state["reviewTotalStages"] = 3;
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
        state["nextReviewId"] = next?.SourceId;
        state["nextReviewCaption"] = next == null ? null : TypingReviewLedger.FocusCaption(next);
        state["nextReviewLength"] = next == null ? null : TypingReviewLedger.PlannedLength(next);
        state["nextReviewRequiresCapture"] = next?.SystemCapture;
        return new { state, series = Array.Empty<object>() };
    }
}
