using System;
using System.Text.Json;

namespace TouchTypingStudio;

// The workshop is separate from the archived Live scenarios. Only the
// existing isolated QA entry points may run the latter.
internal sealed class LiveAccess(bool archive, StudioProfile profile)
{
    internal static readonly LiveAccess Default = new(false, null);
    internal bool Archive => archive;
    internal bool Module(string app) => archive || app == "code";
    internal object Best => SelectionTraining.Record(profile?.AssemblyBest);
    internal object Lessons(string environment) => EditorLesson.Catalog(profile, environment);
}

internal sealed partial class PracticeService
{
    private readonly EditorDeck editorDeck = new(Random.Shared);
    private SelectionTraining selection;
    private long? selectionClock;
    private long SelectionNow => selectionClock ?? Environment.TickCount64;

    // Archived scenarios still run in isolated regression jobs, never via a user preference.
    private bool LegacyTraining =>
        Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_LEGACY_LIVE") == "1" &&
        (verifyInputs ||
         Environment.GetEnvironmentVariable("NABIRASHKA_UPDATE_OFFLINE") == "1" &&
         !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NABIRASHKA_DEV_PROFILE")));

    private LiveAccess Access => new(LegacyTraining, profile);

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
            var lesson = EditorLesson.Find(Text(message, "id"));
            profile = store.Read();
            var windowsProfile = RequestedDesktop(message) == "windows";
            var deck = verifyInputs && message.TryGetProperty("seed", out _)
                ? new EditorDeck(new Random(Number(message, "seed"))) : editorDeck;
            selection = new SelectionTraining(lesson, deck.Deal(lesson, windowsProfile), lesson.Best(profile));
            selectionClock = verifyInputs && Flag(message, "verifyClock") ? 0L : null;
            return selection.State(SelectionNow);
        }
        if (selection == null) throw new InvalidOperationException("Сначала откройте тренировку VS Code.");
        long now = SelectionNow;
        switch (command)
        {
            case "selection-key":
                selection.Key(Text(message, "key"), Flag(message, "pressed"), Flag(message, "repeat"), now,
                    message.TryGetProperty("character", out var character) ?
                        (character.ValueKind == JsonValueKind.String ? character.GetString() : "") : null);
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
