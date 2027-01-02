using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// A timed exam always ends before practice begins. The two short drills are
// independent results, never additional time, hints or credit for the exam.
internal static class TypingExamReview
{
    internal static void Offer(StudioProfile profile, TypingResult result, string target,
        ReviewMiss[] misses, TypingLatencyObservation[] slow)
    {
        if (result.ExamMinimumCpm <= 0 || !result.ExamFailed || result.Count < 1 ||
            string.IsNullOrEmpty(target) || TypingExams.Find(result.Task) is not { Timed: true } exam) return;
        var errors = misses.Select(m => m.Kind == "command" && m.Value == "Enter" && target.Contains('\n')
                ? m with { Kind = "text", Value = "\n" } : m)
            .Where(m => m.Kind == "text" && TypingReviewPlan.Valid(m))
            .OrderByDescending(m => m.Count).ThenBy(m => m.Value, StringComparer.Ordinal).Take(2).ToArray();
        // One stray keystroke followed by a timeout provides no useful pace sample.
        if (errors.Length == 0 && (result.ExamFailureReason != "time" || result.Count < 12)) return;
        string keys = string.Concat(errors.Select(m => m.Value));
        var baseline = new ExamReviewBaseline {
            Keys = keys, Cpm = result.Speed, Misses = (int)errors.Sum(m => m.Count),
            Hits = target.Take(result.Count).Count(keys.Contains)
        };
        // Keep only small, generated target examples for rare symbols. Never
        // store the user's keystrokes or extract a whole passage from their profile.
        var examples = target.Split(' ').Where(s => s.Length is > 0 and <= 36 && s.Any(keys.Contains))
            .Distinct().Take(8).ToList();
        foreach (char key in keys.Where(c => c != ' ' && !examples.Any(s => s.Contains(c))))
        {
            string word = target.Split(' ').FirstOrDefault(w => w.Length <= 36 && w.Contains(key));
            if (word != null) examples.Add(word);
        }
        baseline.Examples = string.Join(' ', examples);
        profile.TypingReviews.Add(new TypingReviewTicket {
            SourceId = result.PracticeAttemptId, Title = exam.Title, SourceMode = exam.Id,
            Weights = TypingReviewPlan.Save(errors), TimingEvidence = TypingReviewPlan.Save(slow),
            ConfusionEvidence = result.ConfusionEvidence, ExamBaseline = baseline
        });
    }

    internal static void OfferControl(StudioProfile profile, TypingReviewTicket source)
    {
        if (TypingReviewLedger.Stage(source.SourceId) != 1) return;
        profile.TypingReviews.Add(new TypingReviewTicket {
            SourceId = "focus/" + source.SourceId, Title = source.Title, SourceMode = source.SourceMode,
            Weights = source.Weights, ExamBaseline = source.ExamBaseline,
            TimingEvidence = source.TimingEvidence, ConfusionEvidence = source.ConfusionEvidence
        });
    }

    internal static string Focus(ExamReviewBaseline baseline) => string.IsNullOrEmpty(baseline.Keys)
        ? "Ровный темп" : string.Join(" · ", baseline.Keys.Select(c => c == ' ' ? "Пробел" : c == '\n' ? "Enter" : c.ToString()));

    internal static string Feedback(ExamReviewBaseline baseline, ReviewDeck deck = null, MixedTypingRun run = null)
    {
        if (string.IsNullOrEmpty(baseline.Keys))
            return run == null ? $"Темп на экзамене · {baseline.Cpm} зн/мин" :
                $"Темп · экзамен {baseline.Cpm}  →  тренировка {Math.Round(60 * run.Position / Math.Max(1, run.Seconds))} зн/мин";
        string text = $"{Focus(baseline)}   ·   Промахи на экзамене {baseline.Misses} из {baseline.Hits + baseline.Misses}";
        if (run == null) return text;
        int hits = deck.Units.Take(run.Position).Count(a => baseline.Keys.Contains(a.Value));
        int misses = run.Mistakes.Where(pair => baseline.Keys.Contains(pair.Key.Value)).Sum(pair => pair.Value);
        return text + $"   →   сейчас {misses} из {hits + misses}";
    }

    internal static ReviewDeck Build(TypingReviewTicket ticket)
    {
        var exam = TypingExams.Find(ticket.SourceMode);
        var baseline = ticket.ExamBaseline;
        if (exam is not { Timed: true } || baseline?.Keys is not { Length: <= 2 } ||
            baseline.Examples is { Length: > 400 } || baseline.Keys.Any(c => c != '\n' && !TypingKeyboard.Supports(c)))
            throw new ArgumentException("Данные разбора экзамена повреждены.");
        bool control = TypingReviewLedger.Stage(ticket.SourceId) == 2;
        var random = Random.Shared;
        var samples = Enumerable.Range(0, 3).Select(_ => exam.Draw(random).Split(' ')).ToArray();
        var pool = samples.SelectMany(s => s).Concat((baseline.Examples ?? "").Split(' '))
            .Where(s => s.Length is > 0 and <= 36).Distinct().ToArray();
        random.Shuffle(pool);
        var words = new List<string>();
        var focuses = baseline.Keys.Where(c => c != ' ').ToList();
        if (!control)
        {
            // Contrast similar letters in the same layout, but never train an
            // unrelated typo such as a number pressed in a short-word exam.
            var contrast = TypingConfusions.Read(ticket.ConfusionEvidence).FirstOrDefault(pair =>
                baseline.Keys.Contains(pair.Expected) && char.IsLetter(pair.Typed[0]) &&
                char.IsLetter(pair.Expected[0]) && pool.Any(word => word.Contains(pair.Typed)));
            if (contrast != null && !focuses.Contains(contrast.Typed[0])) focuses.Add(contrast.Typed[0]);
        }
        if (focuses.Count == 0 || control || focuses.Contains('\n') || exam.Language == "RU+EN")
        {
            // Use an intact passage for the timed rehearsal and for the check.
            // Prefer a segment where the missed characters actually reoccur.
            var focus = baseline.Keys.Length == 0 ? TypingReviewLedger.ReadTiming(ticket.TimingEvidence).Select(t => t.Value).Take(3).ToArray()
                : focuses.Select(c => c.ToString()).ToArray();
            int best = -1;
            int minimum = control ? 110 : 80;
            foreach (var sample in samples)
            {
                for (int i = 0; i < sample.Length; i++)
                {
                    int end = i, size = 0;
                    while (size < minimum && end < sample.Length)
                        size += sample[end++].Length + 1;
                    if (size < minimum) break;
                    string candidate = string.Join(' ', sample[i..end]);
                    int score = focus.Sum(value => Math.Min(4, candidate.Split(value).Length - 1));
                    if (score <= best) continue;
                    best = score;
                    words = sample[i..end].ToList();
                }
            }
            foreach (char key in focuses.Where(c => !words.Any(s => s.Contains(c))))
            {
                var extra = pool.FirstOrDefault(w => w.Contains(key));
                const int examLimit = 200;
                int available = examLimit - words.Sum(w => w.Length + 1);
                words.Add(extra != null && extra.Length <= available ? extra : key.ToString());
            }
        }
        else
        {
            // Rotate the target letters through complete words or real values
            // (dates, addresses, prices). Space is practised between each pair.
            var decks = focuses.Select(c => pool.Where(w => w.Contains(c)).DefaultIfEmpty(c.ToString()).ToArray()).ToArray();
            for (int i = 0, size = 0; size < 84; i++)
            {
                var deck = decks[i % decks.Length];
                string next = deck[(i / decks.Length) % deck.Length];
                if (words.LastOrDefault() == next)
                    next = deck.FirstOrDefault(w => w != next) ?? pool.First(w => w != next);
                words.Add(next);
                size += next.Length + 1;
            }
        }
        string passage = string.Join(' ', words);
        // A bilingual document label is not a physical layout. Keep neutral
        // separators on the preceding layout when both keyboards can type them.
        string language = exam.Language == "EN" ? "EN" : "RU";
        var units = new List<TypingAtom>(passage.Length);
        foreach (char c in passage)
        {
            if (exam.Language == "RU+EN")
            {
                var preferred = language == "EN" ? Layout.English : Layout.Russian;
                var layout = TypingKeyboard.Hint(c, preferred)?.Layout ?? CodeText.Language(c);
                if (layout is Layout.Russian or Layout.English) language = CodeText.LanguageName(layout);
            }
            units.Add(new TypingAtom("text", c.ToString(), language));
        }
        return new ReviewDeck(units.ToArray(), [units.Count], HasTypedSeparators: true, FocusedRound: true);
    }
}
