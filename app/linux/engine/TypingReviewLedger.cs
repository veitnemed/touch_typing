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

    private const string FocusPrefix = "focus/";
    internal const string SelectedKeysMode = "key-review";
    internal const string SelectedWordsMode = "key-review-words";
    internal static bool IsSelectedMode(string mode) => mode is SelectedKeysMode or SelectedWordsMode;

    internal static TypingReviewTicket NextRound(StudioProfile p, string id) =>
        Stage(id) < 3 && Find(p, FocusPrefix + id) is { Completed: false } ticket ? ticket : null;

    internal static int Stage(string id) => id?.StartsWith(FocusPrefix + FocusPrefix, StringComparison.Ordinal) == true ? 3 :
        id?.StartsWith(FocusPrefix, StringComparison.Ordinal) == true ? 2 : 1;

    internal static int PlannedLength(TypingReviewTicket ticket)
    {
        if (!string.IsNullOrEmpty(ticket.Plan))
        {
            try { return TypingReviewPlan.ReadDeck(ticket.Plan).Units.Length; }
            catch (Exception ex) when (ex is ArgumentException or System.Text.Json.JsonException) { }
        }
        return TypingReviewPlan.RoundLength(ticket.FocusLength);
    }

    internal static string FocusCaption(TypingReviewTicket ticket)
    {
        if (ticket.ExamBaseline != null) return "Контроль на новом тексте";
        int length = PlannedLength(ticket);
        int last = length % 10;
        string unit = length % 100 is >= 11 and <= 14 ? "нажатий" :
            last == 1 ? "нажатие" : last is >= 2 and <= 4 ? "нажатия" : "нажатий";
        return $"Раунд {Stage(ticket.SourceId)} · {length} {unit}";
    }

    internal static string HistoryId(TypingResult row) =>
        row.Activity == "TypingMistakeReview" && !string.IsNullOrEmpty(row.ReviewOf)
            ? ReviewHistoryPrefix + row.ReviewOf : row.PracticeAttemptId;

    internal static TypingReviewTicket Find(StudioProfile p, string sourceId) =>
        !string.IsNullOrEmpty(sourceId) ? p.TypingReviews.Find(t => t.SourceId == sourceId) : null;

    internal static TypingLatencyObservation[] ReadTiming(string raw)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > 32768) return [];
        try { return (TypingReviewPlan.Load<TypingLatencyObservation[]>(raw) ?? [])
            .Where(TypingReviewPlan.ValidTiming).Take(20).ToArray(); }
        catch (Exception ex) when (ex is ArgumentException or System.Text.Json.JsonException) { return []; }
    }

    internal static void Register(StudioProfile p, TypingResult result, string sourceId, string title,
            IEnumerable<ReviewMiss> misses, IEnumerable<TypingLatencyObservation> timing = null,
            IEnumerable<TypingConfusion> confusions = null, string examTarget = null)
    {
        if (result == null || string.IsNullOrEmpty(sourceId)) return;
        result.PracticeAttemptId = sourceId;
        // Prune unstarted/completed tickets with their old history rows. Explicitly
        // opened correction drafts remain resumable even after 500 other sessions.
        var retained = p.Results.SelectMany(row => new[] { row.PracticeAttemptId, row.ReviewOf,
                row.ReviewOf == null ? null : FocusPrefix + row.ReviewOf })
            .Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);
        p.TypingReviews.RemoveAll(t => (t.Completed || string.IsNullOrEmpty(t.Plan)) && !retained.Contains(t.SourceId));
        var m = misses.Where(item => item.Count > 0).ToArray();
        var slow = (timing ?? []).Where(TypingReviewPlan.ValidTiming).Take(20).ToArray();
        result.ConfusionEvidence = TypingConfusions.Serialize(TypingConfusions.Rank(confusions));
        if (m.Length > 0) result.ErrorEvidence = TypingReviewPlan.Save(m);
        bool mistakeEligible = TypingReviewPlan.Eligible(result.Count, result.Errors, result.Completed, !string.IsNullOrEmpty(result.ReviewOf));
        // Two distinct misses in at least ten observations can identify a local
        // weakness even when the entire exercise meets the 98% target.
        mistakeEligible |= result.Completed && result.Count > 0 && string.IsNullOrEmpty(result.ReviewOf) &&
            m.Any(hit => hit.Reliable && hit.Failed >= 2 && hit.Rate >= 10);
        bool slowEligible = result.Completed && result.Count > 0 && string.IsNullOrEmpty(result.ReviewOf) && slow.Length > 0;
        if (Find(p, sourceId) != null) return;
        if (result.IsExam)
        {
            TypingExamReview.Offer(p, result, examTarget, m, slow);
            return;
        }
        if (!(mistakeEligible || slowEligible)) return;
        var trainable = m.Where(TypingReviewPlan.Valid).ToArray();
        if (trainable.Length == 0 && slow.Length == 0) return;
        p.TypingReviews.Add(new TypingReviewTicket { SourceId = sourceId, SourceMode = result.Task, Title = title, Weights = TypingReviewPlan.Save(trainable),
            TimingEvidence = TypingReviewPlan.Save(slow),
            ConfusionEvidence = result.ConfusionEvidence,
            SystemCapture = trainable.Any(x => x.Kind == "command" && Gesture.TryParse(x.Value, out var g) && g.Chords.Any(c => c.UsesSystem)) ||
                slow.Any(x => x.Kind == "key" && x.Value.Length > 1 && Gesture.TryParse(x.Value, out var chord) && chord.Chords.Any(c => c.UsesSystem)) });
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
            var deck = t.ExamBaseline != null ? TypingExamReview.Build(t) : TypingReviewPlan.Build(id, TypingReviewPlan.Load<ReviewMiss[]>(t.Weights), focusLength: t.FocusLength,
                timing: ReadTiming(t.TimingEvidence), confusions: TypingConfusions.Read(t.ConfusionEvidence),
                extraWords: TypingDictionaries.ExtraWords(p), selectedKeys: IsSelectedMode(t.SourceMode));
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
            SystemCapture = source.SystemCapture, Revision = source.Revision, FocusLength = source.FocusLength,
            TimingEvidence = source.TimingEvidence,
            ConfusionEvidence = source.ConfusionEvidence,
            ExamBaseline = source.ExamBaseline,
            Plan = TypingReviewPlan.Save(source.ExamBaseline != null ? TypingExamReview.Build(source) :
                TypingReviewPlan.Build(source.SourceId, observations, variant, source.FocusLength,
                ReadTiming(source.TimingEvidence), TypingConfusions.Read(source.ConfusionEvidence),
                TypingDictionaries.ExtraWords(profile), selectedKeys: IsSelectedMode(source.SourceMode)))
        };
    }

    internal static bool Update(StudioProfile p, string id, int revision,
        int position, int errors, double seconds, IEnumerable<ReviewMiss> reviewMisses, bool complete, int total,
        long errorPauseUntil = 0, bool freshAttempt = false, ReviewDeck practiced = null,
        string reviewTimingEvidence = null, IEnumerable<TypingLatencyObservation> reviewTiming = null,
        TypingConfusion[] reviewConfusions = null, int? typedTextCount = null)
    {
        var t = Find(p, id);
        if (t == null || t.Completed || t.Revision != revision) return false;
        if (position < 0 || position > total || errors < 0 || !double.IsFinite(seconds) || seconds < 0 ||
            complete != (position == total)) return false;
        if (freshAttempt ? !complete : position < t.Position || errors < t.Errors || seconds < t.Seconds) return false;
        t.Position = position; t.Errors = errors; t.Seconds = seconds; t.Revision++;
        t.ErrorPauseUntil = errorPauseUntil;
        if (reviewTimingEvidence != null) t.ReviewTimingEvidence = reviewTimingEvidence;
        if (reviewConfusions != null) t.ReviewConfusionEvidence = TypingConfusions.Serialize(reviewConfusions);
        if (!complete)
        {
            t.Mistakes = TypingReviewPlan.Save(reviewMisses);
            return true;
        }
        var lastMisses = reviewMisses.ToArray();
        if (t.ExamBaseline != null) TypingExamReview.OfferControl(p, t);
        else if (Stage(t.SourceId) < 3)
            OfferFocusRound(p, t, practiced ?? TypingReviewPlan.ReadDeck(t.Plan), lastMisses, reviewTiming);
        t.Completed = true;
        t.Plan = null;
        t.Mistakes = TypingReviewPlan.Save(lastMisses); // final report, not a resumable deck
        TypingModeRecords.PreserveHistory(p);
        var result = new TypingResult { Lesson = (Stage(t.SourceId) switch {
                1 => "Работа над ошибками · ", 2 when t.ExamBaseline == null => "Закрепление · ", _ => "Контроль · " }) + t.Title,
            Activity = "TypingMistakeReview", Task = "mistake-review", ReviewOf = id,
            Date = DateTime.Now, Count = position, Errors = errors, Seconds = seconds, Completed = true,
            TypedTextCount = typedTextCount,
            TimingEvidence = t.ReviewTimingEvidence, ConfusionEvidence = t.ReviewConfusionEvidence };
        JourneyRecords.RecordTyping(p, result);
        p.Results.Add(result);
        if (p.Results.Count > 500) p.Results.RemoveRange(0, p.Results.Count - 500);
        return true;
    }

    // Narrow the second and third rounds to material actually practised.
    // Recent misses outrank source observations; they can identify a new weak key.
    private static void OfferFocusRound(StudioProfile p, TypingReviewTicket t, ReviewDeck deck, ReviewMiss[] recent,
        IEnumerable<TypingLatencyObservation> reviewTiming)
    {
        // Map drills must keep the promised targets. An incidental miss in
        // a surrounding word must not displace the chosen letter in round two.
        var requested = TypingReviewPlan.Load<ReviewMiss[]>(t.Weights);
        if (IsSelectedMode(t.SourceMode))
        {
            var keys = requested.Select(m => (m.Kind, m.Value, m.Layout)).ToHashSet();
            recent = recent.Where(m => keys.Contains((m.Kind, m.Value, m.Layout))).ToArray();
            reviewTiming = (reviewTiming ?? []).Where(item => item.Value != null &&
                item.Value.All(c => keys.Contains(("text", c.ToString(), item.Layout))));
        }
        var timing = ReadTiming(t.TimingEvidence).Concat((reviewTiming ?? []).Where(TypingReviewPlan.ValidTiming))
            .GroupBy(item => (item.Kind, item.Value, item.Layout))
            .Select(group => group.OrderByDescending(item => item.MedianMs).First()).Take(20).ToArray();
        var original = requested.Concat(TypingReviewPlan.TrainingObservations(timing)).ToArray();
        var practiced = deck.Units.Select(a => (a.Kind, a.Value, a.Layout)).ToHashSet();
        var pool = original.Concat(recent).Where(m => practiced.Contains((m.Kind, m.Value, m.Layout)))
            .GroupBy(m => (m.Kind, m.Value)).Select(g => new {
                g.Key, Layouts = g.GroupBy(m => m.Layout).Select(l => new ReviewMiss(
                    g.Key.Kind, g.Key.Value, l.Key, l.Sum(m => m.Count),
                    l.Sum(m => m.Positions), l.Sum(m => m.Failed))),
                Recent = recent.Where(m => m.Kind == g.Key.Kind && m.Value == g.Key.Value).Sum(m => m.Count),
                Total = g.Sum(m => m.Priority)
            }).OrderByDescending(x => x.Recent).ThenByDescending(x => x.Total)
            .ThenBy(x => x.Key.Value, StringComparer.Ordinal).ToArray();
        if (pool.Length == 0) return;
        // Retain every explicit choice for the control round. Only unsolicited
        // post-exercise reviews progressively narrow the observations.
        int keep = IsSelectedMode(t.SourceMode) ? pool.Length : (pool.Length + 1) / 2;
        var chosen = pool.Take(keep).SelectMany(x => x.Layouts).ToList();
        var selected = chosen.Select(m => (m.Kind, m.Value, m.Layout)).ToHashSet();
        var confusions = TypingConfusions.Rank(TypingConfusions.Read(t.ConfusionEvidence)
            .Concat(TypingConfusions.Read(t.ReviewConfusionEvidence)))
            .Where(pair => selected.Contains(("text", pair.Expected, pair.Layout)) &&
                (t.SourceMode != SelectedWordsMode || pair.Typed.All(char.IsLower))).ToArray();
        // Keep both sides of a timed transition so later rounds can rehearse
        // the connection as a unit rather than only its slower second key.
        foreach (var pair in timing.Where(item => item.Kind == "pair"))
            foreach (char symbol in pair.Value)
                if (!chosen.Any(m => m.Kind == "text" && m.Value == symbol.ToString() && m.Layout == pair.Layout))
                    chosen.Add(new ReviewMiss("text", symbol.ToString(), pair.Layout, 1));
        // Practising a boundary still needs real material on either side of Space.
        foreach (var layout in chosen.Where(m => m.Kind == "text" && m.Value == " ").Select(m => m.Layout).Distinct().ToArray())
        {
            if (IsSelectedMode(t.SourceMode) || chosen.Any(m => m.Layout == layout && (m.Kind != "text" || m.Value != " "))) continue;
            var context = deck.Units.FirstOrDefault(a => a.Layout == layout && (a.Command || a.Value != " "));
            if (context != null) chosen.Add(new ReviewMiss(context.Kind, context.Value, layout, 1));
        }
        p.TypingReviews.Add(new TypingReviewTicket {
            SourceId = FocusPrefix + t.SourceId, SourceMode = SourceMode(p, t), Title = t.Title,
            FocusLength = deck.Units.Length, Weights = TypingReviewPlan.Save(chosen),
            TimingEvidence = TypingReviewPlan.Save(timing),
            ConfusionEvidence = TypingConfusions.Serialize(confusions),
            SystemCapture = chosen.Any(m => m.Kind == "command" && Gesture.TryParse(m.Value, out var gesture) && gesture.Chords.Any(c => c.UsesSystem))
        });
    }

    internal static string FocusSummary(IEnumerable<ReviewMiss> entries, bool windows)
    {
        var target = entries.Where(m => m.Reliable && TypingReviewPlan.Valid(m))
            .OrderByDescending(m => m.Rate).ThenByDescending(m => m.Positions).FirstOrDefault();
        if (target == null) return "";
        string key = new TypingAtom(target.Kind, target.Value, target.Layout).LabelFor(windows);
        return $"«{key}» · с ошибкой в {target.Failed} из {target.Positions} позиций";
    }

    internal static object[] ErrorBars(IEnumerable<ReviewMiss> observations, long total, bool windows)
    {
        if (total <= 0) return [];
        return observations.Where(m => m.Count > 0)
            .GroupBy(m => new TypingAtom(m.Kind, m.Value, m.Layout).LabelFor(windows))
            .Select(g => (symbol: g.Key switch { " " => "Пробел", "\n" => "Enter", "\t" => "Tab", _ => g.Key }, count: g.Sum(m => m.Count)))
            .OrderByDescending(m => m.count).ThenBy(m => m.symbol, StringComparer.Ordinal).Take(5)
            .Select(m => {
                decimal share = 100m * m.count / total;
                string label = share < 0.1m ? "<0,1%" : share.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + "%";
                return (object)new { m.symbol, m.count, share, label };
            }).ToArray();
    }

    internal static object HistoricalResult(StudioProfile p, string id, bool windows, bool allowLegacyCommandReview)
    {
        var row = !string.IsNullOrEmpty(id) ? p.Results.LastOrDefault(t => HistoryId(t) == id) : null;
        if (row == null) throw new ArgumentException("Эта попытка не найдена в истории занятий.");
        bool isReview = row.Activity == "TypingMistakeReview";
        var ticket = Find(p, isReview ? row.ReviewOf : id);
        var sourceMode = isReview ? SourceMode(p, ticket) : row.Task;
        bool canTrain = allowLegacyCommandReview || !MixedTypingRun.IsRetiredCommandMode(sourceMode);
        var next = isReview && canTrain ? NextRound(p, row.ReviewOf) : null;
        string evidence = isReview ? ticket?.Mistakes : row.ErrorEvidence ?? ticket?.Weights;
        var counts = string.IsNullOrEmpty(evidence) ? Array.Empty<ReviewMiss>() : TypingReviewPlan.Load<ReviewMiss[]>(evidence);
        var latency = new TypingLatency();
        latency.RestoreEvidence(row.TimingEvidence);
        var exam = TypingExams.Find(row.Task);
        bool isExam = row.IsExam || exam != null;
        bool examTimed = row.ExamMinimumCpm > 0 && row.ExamTargetLength > 0;
        double examBudget = examTimed ? 60d * row.ExamTargetLength / row.ExamMinimumCpm : 0;
        bool mightIncludeCommands = isReview || row.Task != null && MixedTypingRun.Modes.ContainsKey(row.Task) && !MixedTypingRun.IsTextMode(row.Task);
        int? textCount = row.TypedTextCount ?? (mightIncludeCommands ? (int?)null : row.Count);
        double? textRate = textCount.HasValue && (textCount > 0 || !mightIncludeCommands)
            ? row.Seconds > 0 ? 60d * textCount.Value / row.Seconds : 0
            : null;
        return new { state = new { title = row.Lesson, mode = row.Task, sourceMode,
            navigationStats = !isReview && NavigationPractice.IsDocument(row.Task)
                ? NavigationHistory.Historical(p, row.Task, row.Language, id) : null,
            count = row.Count, errors = row.Errors, seconds = (int)row.Seconds,
            isExam, examPassed = isExam && row.Qualified, row.ExamFailed, row.ExamHintsUsed,
            requiredAccuracy = examTimed ? 0 : exam?.RequiredAccuracy ?? row.ExamRequiredAccuracy,
            examTimed, minimumCpm = row.ExamMinimumCpm, errorLimit = row.ExamErrorLimit,
            minimumLength = examTimed ? row.ExamTargetLength : 0, exactLength = examTimed, examTimeLimitSeconds = examBudget,
            examRemainingSeconds = examTimed ? (int)Math.Ceiling(Math.Max(0, examBudget - row.Seconds)) : 0,
            examErrorsRemaining = examTimed ? Math.Max(0, row.ExamErrorLimit - row.Errors) : 0,
            examFailureReason = row.ExamFailureReason ?? "", timeLimit = (int)Math.Ceiling(examBudget),
            progressDone = row.Count, progressTotal = examTimed ? row.ExamTargetLength : isExam && row.Completed ? (int?)row.Count : null,
            cpm = row.Speed, accuracy = row.Accuracy, accuracyLabel = TypingPrecision.Label(row.Count, row.Errors), attemptId = id, isReview, isHistory = true,
            textCpm = textRate is double rate ? Math.Round(rate) : (double?)null,
            textWpm = textRate is double speed ? Math.Round(speed / 5) : (double?)null,
            hasCommands = textCount.HasValue ? textCount < row.Count : mightIncludeCommands,
            reviewRequiresCapture = canTrain && !isReview && ticket is { Completed: false, SystemCapture: true },
            errorBars = ErrorBars(counts, row.Errors, windows), focusSummary = FocusSummary(counts, windows),
            confusions = TypingConfusions.Display(TypingConfusions.Read(row.ConfusionEvidence)),
            keyTimings = latency.KeyTimings, slowKeys = latency.SlowKeys, slowPairs = latency.SlowPairs,
            reviewStage = isReview ? Stage(row.ReviewOf) : 0, reviewTotalStages = isReview ? ticket?.ExamBaseline != null ? 2 : 3 : 0,
            nextReviewId = next?.SourceId, nextReviewCaption = next == null ? null : FocusCaption(next), nextReviewLength = next == null || next.ExamBaseline != null ? (int?)null : PlannedLength(next), nextReviewRequiresCapture = next?.SystemCapture,
            reviewAvailable = canTrain && !isReview && (!isExam || ticket?.ExamBaseline != null) && ticket is { Completed: false }, finished = row.Completed || row.ExamFailed,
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
