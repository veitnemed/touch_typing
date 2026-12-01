using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// All methods which mutate a ticket run under ProfileStore.Update's existing cross-
// process mutex and single atomic XML replacement. One logical completion writes
// both the terminal ticket and the result; neither can be exposed on a failed save.
internal static class TypingReviewLedger
{
    private const string ReviewHistoryPrefix = "review/";

    internal static string HistoryId(TypingResult row) =>
        row.Activity == "TypingMistakeReview" && !string.IsNullOrEmpty(row.ReviewOf)
            ? ReviewHistoryPrefix + row.ReviewOf : row.PracticeAttemptId;

    internal static TypingReviewTicket Find(StudioProfile p, string sourceId) =>
        !string.IsNullOrEmpty(sourceId) ? p.TypingReviews.Find(t => t.SourceId == sourceId) : null;

    internal static void Register(StudioProfile p, TypingResult result, string sourceId, string title,
            IEnumerable<ReviewMiss> misses)
    {
        if (result == null || string.IsNullOrEmpty(sourceId)) return;
        result.PracticeAttemptId = sourceId;
        // Prune unstarted/completed tickets with their old history rows. Explicitly
        // opened correction drafts remain resumable even after 500 other sessions.
        var retained = p.Results.SelectMany(row => new[] { row.PracticeAttemptId, row.ReviewOf })
            .Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);
        p.TypingReviews.RemoveAll(t => (t.Completed || string.IsNullOrEmpty(t.Plan)) && !retained.Contains(t.SourceId));
        if (!TypingReviewPlan.Eligible(result.Count, result.Errors, result.Completed, !string.IsNullOrEmpty(result.ReviewOf)) ||
            Find(p, sourceId) != null) return;
        var m = misses.Where(item => item.Count > 0).ToArray();
        if (m.Length == 0) return; // Do not invent per-key data for an old/aggregate-only result.
        p.TypingReviews.Add(new TypingReviewTicket { SourceId = sourceId, SourceMode = result.Task, Title = title, Weights = TypingReviewPlan.Save(m),
            SystemCapture = m.Any(x => x.Kind == "command" && Gesture.TryParse(x.Value, out var g) && g.Chords.Any(c => c.UsesSystem)) });
    }

    internal static string SourceMode(StudioProfile p, TypingReviewTicket t) =>
        t?.SourceMode ?? (t == null ? null : p.Results.LastOrDefault(r => r.PracticeAttemptId == t.SourceId)?.Task ??
            MixedTypingRun.Modes.FirstOrDefault(mode => mode.Value == t.Title).Key);

    internal static TypingReviewTicket Open(StudioProfile p, string id)
    {
        var t = Find(p, id) ?? throw new ArgumentException("Для этой попытки нет работы над ошибками.");
        t.SourceMode ??= SourceMode(p, t);
        if (t.Completed) throw new ArgumentException("Работа над ошибками этой попытки уже завершена.");
        if (string.IsNullOrEmpty(t.Plan))
        {
            var deck = TypingReviewPlan.Build(id, TypingReviewPlan.Load<ReviewMiss[]>(t.Weights));
            t.Plan = TypingReviewPlan.Save(deck);
            t.Revision = 1;
        }
        return t;
    }

    internal static TypingReviewTicket ForFreshAttempt(StudioProfile profile, TypingReviewTicket source)
    {
        var observations = TypingReviewPlan.Load<ReviewMiss[]>(source.Weights);
        int variant = PracticeSetRotation.Next("review/" + source.SourceId, TypingReviewPlan.VariantCount, Random.Shared);
        return new()
        {
            SourceId = source.SourceId, SourceMode = SourceMode(profile, source), Title = source.Title,
            SystemCapture = source.SystemCapture, Revision = source.Revision,
            Plan = TypingReviewPlan.Save(TypingReviewPlan.Build(source.SourceId, observations, variant))
        };
    }

    internal static bool Update(StudioProfile p, string id, int revision,
        int position, int errors, double seconds, IEnumerable<ReviewMiss> reviewMisses, bool complete, int total,
        long errorPauseUntil = 0, bool freshAttempt = false)
    {
        var t = Find(p, id);
        if (t == null || t.Completed || t.Revision != revision) return false;
        if (position < 0 || position > total || errors < 0 || !double.IsFinite(seconds) || seconds < 0 ||
            complete != (position == total)) return false;
        if (freshAttempt ? !complete : position < t.Position || errors < t.Errors || seconds < t.Seconds) return false;
        t.Position = position; t.Errors = errors; t.Seconds = seconds; t.Revision++;
        t.ErrorPauseUntil = errorPauseUntil;
        if (!complete)
        {
            t.Mistakes = TypingReviewPlan.Save(reviewMisses);
            return true;
        }
        t.Completed = true;
        t.Plan = null;
        t.Mistakes = TypingReviewPlan.Save(reviewMisses); // final report, not a resumable deck
        TypingModeRecords.PreserveHistory(p);
        var result = new TypingResult { Lesson = "Работа над ошибками · " + t.Title,
            Activity = "TypingMistakeReview", Task = "mistake-review", ReviewOf = id,
            Date = DateTime.Now, Count = position, Errors = errors, Seconds = seconds, Completed = true };
        JourneyRecords.RecordTyping(p, result);
        p.Results.Add(result);
        if (p.Results.Count > 500) p.Results.RemoveRange(0, p.Results.Count - 500);
        return true;
    }

    internal static object HistoricalResult(StudioProfile p, string id, bool windows)
    {
        var row = !string.IsNullOrEmpty(id) ? p.Results.LastOrDefault(t => HistoryId(t) == id) : null;
        if (row == null) throw new ArgumentException("Эта попытка не найдена в истории занятий.");
        bool isReview = row.Activity == "TypingMistakeReview";
        var ticket = Find(p, isReview ? row.ReviewOf : id);
        string evidence = isReview ? ticket?.Mistakes : ticket?.Weights;
        var counts = string.IsNullOrEmpty(evidence) ? Array.Empty<ReviewMiss>() : TypingReviewPlan.Load<ReviewMiss[]>(evidence);
        var exam = TypingExams.Find(row.Task);
        bool isExam = row.IsExam || exam != null;
        return new { state = new { title = row.Lesson, mode = row.Task, sourceMode = isReview ? SourceMode(p, ticket) : row.Task,
            count = row.Count, errors = row.Errors, seconds = (int)row.Seconds,
            isExam, examPassed = isExam && row.Qualified, row.ExamFailed, row.ExamHintsUsed, requiredAccuracy = exam?.RequiredAccuracy ?? 0,
            progressDone = row.Count, progressTotal = isExam && row.Completed ? (int?)row.Count : null,
            cpm = row.Speed, accuracy = row.Accuracy, accuracyLabel = TypingPrecision.Label(row.Count, row.Errors), attemptId = id, isReview, isHistory = true,
            reviewRequiresCapture = !isReview && ticket is { Completed: false, SystemCapture: true },
            reviewAvailable = !isReview && !isExam && ticket is { Completed: false }, finished = row.Completed || row.ExamFailed,
            topMistakes = counts.GroupBy(m => new TypingAtom(m.Kind, m.Value, m.Layout).LabelFor(windows)).Select(g => new { key = g.Key, count = g.Sum(m => m.Count) })
                .OrderByDescending(m => m.count).ThenBy(m => m.key, StringComparer.Ordinal).ToArray() }, series = Array.Empty<object>() };
    }

    internal static object[] Drafts(StudioProfile p)
    {
        var drafts = new List<object>();
        foreach (var t in p.TypingReviews.Where(t => !t.Completed && !string.IsNullOrEmpty(t.Plan)))
        {
            try
            {
                // A corrupt corrective draft must not break startup or the rest of the catalog.
                var deck = TypingReviewPlan.ReadDeck(t.Plan);
                if (t.Position < 0 || t.Position >= deck.Units.Length) continue;
                drafts.Add(new { sourceId = t.SourceId, sourceMode = SourceMode(p, t), title = t.Title, reviewRequiresCapture = t.SystemCapture, position = t.Position, total = deck.Units.Length });
            }
            catch (Exception ex) when (ex is ArgumentException or System.Text.Json.JsonException) { }
        }
        return drafts.ToArray();
    }
}
