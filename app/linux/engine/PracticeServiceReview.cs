using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private TypingReviewSession review;
    // An abandoned selection is only a recipe in this process. Persist its
    // ticket together with a completed result, never as a suspended exercise.
    private TypingReviewTicket keyReviewSource;

    private void PersistReview(bool pause = false, bool force = false)
    {
        var r = review;
        if (r == null || r.FinishedOnDisk) return;
        if (r.Conflict) throw new InvalidOperationException(freshAttempts ? "Эту работу над ошибками уже завершили в другом окне." :
            "Эту работу уже продолжили в другом окне. Вернитесь к занятиям и откройте сохранённую попытку.");
        if (pause) r.Run.Pause(); // clears pressed modifiers; time closed/on pause is not practice time
        var selectedSource = keyReviewSource?.SourceId == r.SourceId ? keyReviewSource : null;
        bool newAttempt = freshAttempts || selectedSource != null;
        if (newAttempt && !r.Run.Completed) return;
        int position = r.Run.Position, errors = r.Run.Errors;
        double seconds = r.Run.Seconds;
        int units = position + errors;
        long errorPauseUntil = r.Run.ErrorPauseUntil;
        bool recoveryChanged = errorPauseUntil != r.SavedErrorPause;
        if (!r.Run.Completed && !force && !recoveryChanged && units - r.WrittenAt < 12 &&
            (units == r.WrittenAt || seconds - r.SavedSeconds < 3.0)) return;
        if (units == r.WrittenAt && seconds == r.SavedSeconds && !r.Run.Completed && !recoveryChanged) return;
        bool applied = false;
        Save(p =>
        {
            if (selectedSource != null && TypingReviewLedger.Find(p, r.SourceId) == null)
                p.TypingReviews.Add(new TypingReviewTicket { SourceId = selectedSource.SourceId, SourceMode = selectedSource.SourceMode,
                    Title = selectedSource.Title, Weights = selectedSource.Weights });
            applied = TypingReviewLedger.Update(p, r.SourceId, r.Revision, position,
                errors, seconds, ReviewMisses(r.Run.Mistakes), r.Run.Completed, r.Deck.Units.Length, errorPauseUntil, newAttempt, r.Deck,
                r.Run.Latency.SaveEvidence(), r.Run.Latency.ReviewEvidence(), r.Run.Confusions.Evidence(), r.Run.TypedTextCount);
        });
        // ProfileStore may return the mutated in-memory object after an I/O failure.
        // Never mark a finished result or advance the local revision until disk succeeded.
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        if (!applied)
        {
            r.Run.Pause();
            r.Conflict = true;
            throw new InvalidOperationException(freshAttempts ? "Эту работу над ошибками уже завершили в другом окне." :
                "Сохранение уже обновлено другим окном. Откройте «Печать» и продолжите актуальную попытку.");
        }
        r.Revision++;
        r.WrittenAt = units;
        r.SavedSeconds = seconds;
        r.SavedErrorPause = errorPauseUntil;
        r.FinishedOnDisk = r.Run.Completed;
    }

    internal static IEnumerable<ReviewMiss> ReviewMisses(IReadOnlyDictionary<TypingAtom, int> entries) =>
        entries.Select(e => new ReviewMiss(e.Key.Kind, e.Key.Value, e.Key.Layout, e.Value));

    private static void RequireReviewCapture(bool needs, JsonElement message)
    {
        if (needs && !Flag(message, "systemCapture"))
            throw new InvalidOperationException("Для этой работы над ошибками требуется захват системных клавиш.");
    }

    private ReviewMiss[] SelectedReviewKeys(JsonElement message)
    {
        string language = Text(message, "layout"), layer = Text(message, "layer");
        if (language is not ("RU" or "EN") || layer is not ("base" or "symbols"))
            throw new ArgumentException("Выберите раскладку и слой клавиатуры.");
        if (!message.TryGetProperty("keys", out var list) || list.ValueKind != JsonValueKind.Array ||
            list.GetArrayLength() is < 1 or > 64)
            throw new ArgumentException("Выберите хотя бы одну клавишу.");
        var layout = language == "RU" ? Layout.Russian : Layout.English;
        bool wordsOnly = Flag(message, "wordsOnly");
        if (wordsOnly && layer != "base")
            throw new ArgumentException("Для строчных слов выберите слой «Основа».");
        var caps = TypingKeyboard.Rows.SelectMany(row => row).ToDictionary(cap => cap.PhysicalName, StringComparer.Ordinal);
        var targets = new HashSet<char>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || !caps.TryGetValue(item.GetString(), out var cap))
                throw new ArgumentException("Выбрана неизвестная клавиша.");
            string value = layer == "symbols" ? cap.Shifted(layout) : cap.PhysicalName == "Space" ? " " : cap.Base(layout);
            if (value.Length != 1 || TypingKeyboard.Hint(value[0], layout)?.PhysicalName != cap.PhysicalName)
                throw new ArgumentException("Для этой клавиши нет символа на выбранном слое.");
            if (wordsOnly && !char.IsLetter(value[0]))
                throw new ArgumentException("Для упражнения «Только строчные буквы» выберите буквы.");
            targets.Add(wordsOnly ? char.ToLowerInvariant(value[0]) : value[0]);
        }
        // Preserve the user's selection even when the statistics file cannot be read.
        // The deck builder covers every target, then scales repetition by sqrt(weight).
        var scores = new Dictionary<char, decimal>();
        if (targets.Count > 1)
        {
            try
            {
                var map = typingAccuracy.Read(language, layer, byTarget: true, focus: true);
                var samples = targets.ToDictionary(c => c, c =>
                    map.GetValueOrDefault(TypingKeyboard.Hint(c, layout).PhysicalName) as TypingAccuracyStore.PracticeSample);
                bool recent = samples.Values.Any(s => s?.RecentMisses > 0);
                foreach (var (c, sample) in samples)
                    scores[c] = sample?.Priority(recent) ?? 0;
            }
            catch (InvalidOperationException) when (typingAccuracy.Error != null) { }
        }
        decimal peak = scores.Values.DefaultIfEmpty().Max();
        return targets.Order().Select(c =>
        {
            decimal fraction = peak > 0 ? scores.GetValueOrDefault(c) / peak : 0;
            return new ReviewMiss("text", c.ToString(), language, 1 + (long)Math.Round(8 * fraction * fraction));
        }).ToArray();
    }

    private void LeaveRunForReview()
    {
        if (review != null && !review.Conflict) PersistReview(pause: true, force: true);
        if (review == null && (typing != null || mixedTyping != null))
        {
            SuspendTyping();
            if (typingConflictNotice != null) throw new InvalidOperationException(typingConflictNotice);
        }
        if (store.Error != null) throw new InvalidOperationException(store.Error);
    }

    private object AcceptReview(TypingReviewSession opened, JsonElement message, string language)
    {
        review = opened;
        review.Run.PhysicalHands = Flag(message, "physicalHands");
        review.Run.SetLayoutBindings(forward, backward);
        review.Run.SetGuide(profile.RightHandChord, rightAltMode, windows);
        typing = null;
        mixedTyping = null;
        return review.State(language, compactTyping: compactTyping);
    }

    private bool TryReviewCommand(JsonElement m, out object response)
    {
        response = null;
        string command = Text(m, "command"), lang = Text(m, "layout") == "RU" ? "RU" : "EN";
        if (command == "typing-history-result")
        {
            profile = store.Read(); // including completions made by a second open window
            if (store.Error != null) throw new InvalidOperationException(store.Error);
            response = TypingReviewLedger.HistoricalResult(profile, Text(m, "sourceId"), windows,
                allowLegacyCommandReview: !freshAttempts);
            return true;
        }
        if (command == "typing-key-review-start")
        {
            var targets = SelectedReviewKeys(m);
            var current = store.Read();
            if (store.Error != null) throw new InvalidOperationException(store.Error);
            var source = new TypingReviewTicket { SourceId = "keys/" + Guid.NewGuid().ToString("N"),
                SourceMode = Flag(m, "wordsOnly") ? TypingReviewLedger.SelectedWordsMode : TypingReviewLedger.SelectedKeysMode,
                Title = "Выбранные клавиши", Weights = TypingReviewPlan.Save(targets) };
            var opened = new TypingReviewSession(TypingReviewLedger.ForFreshAttempt(current, source), ErrorPauseSetting(m));
            LeaveRunForReview();
            keyReviewSource = source;
            response = AcceptReview(opened, m, lang);
            return true;
        }
        if (command == "typing-review-start")
        {
            string id = Text(m, "sourceId");
            bool selected = keyReviewSource?.SourceId == id;
            if (!freshAttempts && !selected && review?.SourceId == id && !review.Conflict && !review.FinishedOnDisk)
            {
                RequireReviewCapture(review.RequiresCapture, m);
                review.Run.PhysicalHands = Flag(m, "physicalHands");
                review.Run.Resume();
                response = review.State(lang, compactTyping: compactTyping);
                return true;
            }
            // Do not destroy a main/older review draft on a malformed or repeated request.
            var current = store.Read();
            if (store.Error != null) throw new InvalidOperationException(store.Error);
            var available = TypingReviewLedger.Find(current, id) ?? (selected ? keyReviewSource : null);
            if (available == null || available.Completed) throw new ArgumentException("Для этой попытки работа над ошибками недоступна.");
            if (freshAttempts && MixedTypingRun.IsRetiredCommandMode(TypingReviewLedger.SourceMode(current, available)))
                throw new InvalidOperationException(MixedTypingRun.CommandModeNotice);
            RequireReviewCapture(available.SystemCapture, m);
            LeaveRunForReview();
            TypingReviewSession opened = null;
            if (freshAttempts || selected)
            {
                opened = new TypingReviewSession(TypingReviewLedger.ForFreshAttempt(current, available), ErrorPauseSetting(m));
                RequireReviewCapture(opened.RequiresCapture, m);
            }
            else Save(p =>
            {
                opened = new TypingReviewSession(TypingReviewLedger.Open(p, id), ErrorPauseSetting(m));
                RequireReviewCapture(opened.RequiresCapture, m);
            });
            if (store.Error != null) throw new InvalidOperationException(store.Error);
            response = AcceptReview(opened, m, lang);
            return true;
        }
        if (review == null)
        {
            if (command != "typing-result") return false;
            if (typing?.TimedExam == true && typing.Finished) FinishTyping();
            if (StorageError != null) throw new InvalidOperationException(StorageError);
            var result = mixedTyping?.Result(lang) ?? typing?.Result(lang);
            // An I/O failure can leave a mutated in-memory profile; a second window may
            // also have completed this source's review. Only persisted tickets are offers.
            var durable = store.Read();
            if (store.Error != null) throw new InvalidOperationException(store.Error);
            var entries = mixedTyping != null ? ReviewMisses(mixedTyping.Mistakes) : typing?.ReviewMisses();
            var confusions = mixedTyping?.Confusions ?? typing?.Confusions;
            response = TypingReviewSession.AttachOffer(result, mixedTyping?.AttemptId ?? typing?.AttemptId,
                durable, entries, windows, confusions?.Evidence());
            return true;
        }
        TypingInputOutcome? inputOutcome = null;
        switch (command)
        {
            case "typing-start": case "typing-continue":
                if (!review.Conflict) PersistReview(pause: true, force: true);
                review = null;
                return false; // main run creation is kept in its original code path
            case "typing-physical":
                inputOutcome = review.Run.PhysicalInput(TypingInput.NormalizeKey(Text(m, "key")), Flag(m, "pressed"));
                PersistReview();
                break;
            case "typing-key":
                inputOutcome = RecordTypingInput(review.Run.Enter(ReadTypingInput(m)));
                PersistReview();
                break;
            case "typing-recovery-resume": break; // Legacy clients cannot bypass the input gate.
            case "typing-result":
                PersistReview(pause: true, force: true);
                var latest = store.Read();
                if (store.Error != null) throw new InvalidOperationException(store.Error);
                response = review.Result(lang, review.FinishedOnDisk ? TypingReviewLedger.NextRound(latest, review.SourceId) : null);
                return true;
            case "typing-state": PersistReview(); break;
            case "typing-stop": case "typing-suspend": case "typing-pause":
                PersistReview(pause: true, force: true); break;
            case "typing-resume": RequireReviewCapture(review.RequiresCapture, m); review.Run.Resume(); break;
            default: return false;
        }
        response = review.State(lang, inputOutcome, compactTyping);
        if (freshAttempts && command == "typing-suspend") review = null;
        return true;
    }
}

internal sealed partial class TypingRun
{
    // For old ordinary modes, preserve the actual expected text, never the erroneous input.
    // Authored navigation tokens become physical gestures rather than literal control characters.
    internal IEnumerable<ReviewMiss> ReviewMisses()
    {
        // Completed fixed rounds have a per-position trace. Do not estimate
        // missing denominators for continuous input or old, partial drafts.
        var positions = new Dictionary<char, (int Total, int Failed)>();
        if (classic?.Finished == true && !IsExam && MistakeCounts.Count > 0)
            foreach (var attempt in classic.CompletedAttempts)
                for (int i = 0; i < attempt.Position; i++)
                {
                    char key = attempt.Target[i];
                    if (!MistakeCounts.ContainsKey(key) || attempt.StrokeAt(i) is not { Automatic: false }) continue;
                    var counts = positions.GetValueOrDefault(key);
                    positions[key] = (counts.Total + 1, counts.Failed + (attempt.ErrorsAt(i) > 0 ? 1 : 0));
                }
        foreach (var hit in MistakeCounts)
        {
            char c = hit.Key;
            string command = c switch { CodeText.Erase or '\b' => "Backspace", '\n' or '\r' => "Enter", '\t' => "Tab", _ => null };
            Layout lang = CodeText.Language(c);
            if (lang == Layout.Neutral) lang = PreferredLayout;
            string layout = lang == Layout.Russian ? "RU" : "EN";
            if (command != null) yield return new ReviewMiss("command", command, layout, hit.Value);
            else
            {
                var counts = positions.GetValueOrDefault(c);
                yield return new ReviewMiss("text", c.ToString(), layout, hit.Value, counts.Total, counts.Failed);
            }
        }
    }
}
