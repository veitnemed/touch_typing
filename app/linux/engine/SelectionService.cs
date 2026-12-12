using System;
using System.Collections.Generic;
using System.Text.Json;

namespace TouchTypingStudio;

// All clients and direct route requests use the same release policy. To open a
// follow-up lesson, register its id and threshold against the saved result.
internal sealed class LiveAccess(bool archive, SelectionRecord best)
{
    internal static readonly LiveAccess Default = new(false, null);
    internal bool Archive => archive;
    internal bool Module(string app) => archive || app == "code";
    // No follow-ups are enabled yet, even after a perfect run. Rules can use
    // both elapsed time and the hit/miss counts from the same completed run.
    private static readonly Dictionary<string, Predicate<SelectionRecord>> FollowUps = new(StringComparer.Ordinal);
    internal bool ArchivedLesson(string id) => archive ||
        (!string.IsNullOrEmpty(id) && FollowUps.TryGetValue(id, out var eligible) &&
         SelectionTraining.Valid(best) && eligible(best));
    internal object Best => SelectionTraining.Record(best);
}

internal sealed partial class PracticeService
{
    private readonly AssemblyScripts assemblyDeck = new(Random.Shared);
    private SelectionTraining selection;
    private long? selectionClock;
    private long SelectionNow => selectionClock ?? Environment.TickCount64;

    // Archived scenarios still run in isolated regression jobs, never via a user preference.
    private bool LegacyTraining =>
        Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_LEGACY_LIVE") == "1" &&
        (verifyInputs ||
         Environment.GetEnvironmentVariable("NABIRASHKA_UPDATE_OFFLINE") == "1" &&
         !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NABIRASHKA_DEV_PROFILE")));

    private LiveAccess Access => new(LegacyTraining, profile.AssemblyBest);

    private object SelectionCommand(JsonElement message, string command)
    {
        if (command == "selection-leave")
        {
            selection = null;
            selectionClock = null;
            return true;
        }
        if (command == "selection-start")
        {
            if (Text(message, "id") is not ("" or SelectionTraining.Id))
                throw new InvalidOperationException("Эта тренировка пока закрыта.");
            profile = store.Read();
            selectionClock = verifyInputs && Flag(message, "verifyClock") ? 0L : null;
            var deck = verifyInputs && message.TryGetProperty("seed", out _)
                ? new AssemblyScripts(new Random(Number(message, "seed"))) : assemblyDeck;
            selection = new SelectionTraining(deck.Deal(), profile.AssemblyBest);
            return selection.State(SelectionNow);
        }
        if (selection == null) throw new InvalidOperationException("Сначала откройте тренировку VS Code.");
        long now = SelectionNow;
        switch (command)
        {
            case "selection-key":
                selection.Key(Text(message, "key"), Flag(message, "pressed"), Flag(message, "repeat"), now);
                if (selection.Finished && !selection.Saved && selection.SaveError == null)
                    selection.Save(store, ref profile);
                break;
            case "selection-pause": selection.Pause(now); break;
            case "selection-resume": selection.Resume(now); break;
            case "selection-state": break;
            case "selection-result":
                if (!selection.Finished) throw new InvalidOperationException("Завершите все задания.");
                selection.Save(store, ref profile);
                break;
            case "selection-test-clock" when verifyInputs && selectionClock.HasValue:
                selectionClock += Math.Clamp(Number(message, "milliseconds"), 0, 3600000);
                break;
            default: throw new ArgumentException("Неизвестная команда тренировки.");
        }
        return selection.State(SelectionNow);
    }
}
