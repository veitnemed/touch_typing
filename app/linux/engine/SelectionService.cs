using System;
using System.Text.Json;
using System.Collections.Generic;

namespace TouchTypingStudio;

// The workshop is separate from the archived Live scenarios. Only the
// existing isolated QA entry points may run the latter.
internal sealed class LiveAccess(bool archive, StudioProfile profile)
{
    internal static readonly LiveAccess Default = new(false, null);
    internal bool Archive => archive;
    internal bool Module(string app) => archive || Array.IndexOf(LabCatalog.Apps, app) >= 0 || app == "circle";
    internal object Assignments(string app, string environment, bool basics = false) =>
        FieldCatalog.Assignments(app, environment == "windows", profile, basics);
    internal object Best => SelectionTraining.Record(profile?.AssemblyBest);
    internal object Mission => NightExpressSession.Catalog(profile);
    internal object Lessons(string environment) => EditorLesson.Catalog(profile, environment);
}

internal abstract class EditorSession
{
    internal readonly string session = Guid.NewGuid().ToString("N");
    internal abstract bool Finished { get; }
    internal abstract bool Paused { get; }
    internal abstract int PreviewIndex { get; }
    internal abstract void Demonstrate(LivePreview demo, int progress);
    internal bool Saved { get; private protected set; }
    internal string SaveError { get; private protected set; }
    internal abstract void Key(string key, bool pressed, bool repeat, long now, string character = null);
    internal abstract void Pause(long now);
    internal abstract void Resume(long now);
    internal abstract void Save(ProfileStore store, ref StudioProfile profile);
    internal abstract object State(long now);
}

internal sealed partial class PracticeService
{
    private readonly EditorDeck editorDeck = new(Random.Shared);
    private EditorSession selection;
    private int lastOrder;
    private readonly Dictionary<string, int> lastFieldTickets = [];
    private long? selectionClock;
    private Func<EditorSession> previewSession;
    private long? previewStart;
    private long previewDuration;
    private long RawSelectionTime => selectionClock ?? Environment.TickCount64;
    private long SelectionNow => (previewStart ?? RawSelectionTime) - previewDuration;

    private void EndPreview()
    {
        if (previewStart is long start) previewDuration += Math.Max(0, RawSelectionTime - start);
        previewStart = null;
    }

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
            selectionClock = previewStart = null;
            previewSession = null;
            return true;
        }
        if (command == "selection-start")
        {
            string id = Text(message, "id");
            profile = store.Read();
            int? seed = verifyInputs && message.TryGetProperty("seed", out _) ? Number(message, "seed") : null;
            if (id.StartsWith("field-", StringComparison.Ordinal))
            {
                bool windows = RequestedDesktop(message) == "windows";
                var entry = FieldCatalog.Find(id, windows);
                int deal = seed ?? Random.Shared.Next();
                var random = new Random(deal);
                if (entry.App == "terminal")
                {
                    int variant = 0;
                    if (entry.Basics)
                    {
                        variant = random.Next(TerminalCourse.Variants);
                        if (!seed.HasValue)
                        {
                            string key = entry.ScoreKey(windows).Id;
                            if (lastFieldTickets.GetValueOrDefault(key, -1) == variant)
                                variant = (variant + 1) % TerminalCourse.Variants;
                            lastFieldTickets[key] = variant;
                        }
                    }
                    previewSession = () => new FieldConsole(entry, windows, new Random(deal), variant);
                }
                else
                {
                    int ticket = random.Next(120, 930);
                    if (!seed.HasValue && lastFieldTickets.GetValueOrDefault(id) == ticket)
                        ticket = ticket == 929 ? 120 : ticket + 1;
                    previewSession = () =>
                    {
                        var replay = new Random(deal);
                        replay.Next(120, 930); // skip the ticket already fixed for this attempt
                        return new FieldBoard(entry, windows, FieldCatalog.Create(entry.App, entry.Index, windows, replay, ticket));
                    };
                    if (!seed.HasValue) lastFieldTickets[id] = ticket;
                }
            }
            else if (id == NightExpressSession.Id)
            {
                var freight = ExpressFreight.Create(seed, lastOrder);
                lastOrder = freight.Order;
                previewSession = () => new NightExpressSession(freight);
            }
            else
            {
                var lesson = EditorLesson.Find(id);
                var deck = seed.HasValue ? new EditorDeck(new Random(seed.Value)) : editorDeck;
                var projects = deck.Deal(lesson, RequestedDesktop(message) == "windows");
                previewSession = () => new SelectionTraining(lesson, projects(), lesson.Best(profile));
            }
            selection = previewSession();
            previewDuration = 0;
            previewStart = null;
            selectionClock = verifyInputs && Flag(message, "verifyClock") ? 0L : null;
            return selection.State(SelectionNow);
        }
        if (selection == null) throw new InvalidOperationException("Сначала откройте тренировку Live.");
        if (command == "selection-demo")
        {
            if (selection.Finished || selection.Paused) return new { };
            previewStart ??= RawSelectionTime;
            try
            {
                var intro = LivePreview.Play(previewSession, selection, Flag(message, "windowFallback"));
                if (intro != null) return intro;
                EndPreview();
                return new { };
            }
            catch
            {
                EndPreview();
                throw;
            }
        }
        if (command == "selection-demo-end")
        {
            if (Text(message, "session") == selection.session) EndPreview();
            return selection.State(SelectionNow);
        }
        // Release a key held before F7 without restarting the active timer.
        // Ignore pointer events from a projected or already closed window.
        if (command == "selection-key" && Flag(message, "pressed") ||
            command == "selection-pointer" && Text(message, "session") == selection.session ||
            command is "selection-pause" or "selection-resume")
            EndPreview();
        long now = SelectionNow;
        switch (command)
        {
            case "selection-pointer":
                if (selection is FieldSession field)
                {
                    field.Pointer(message, now);
                    if (field.Finished && !field.Saved && field.SaveError == null)
                        field.Save(store, ref profile);
                }
                break;
            case "selection-key":
                if (selection is FieldBoard workspace && message.TryGetProperty("gridColumns", out var cols) &&
                    cols.ValueKind == JsonValueKind.Number && cols.TryGetInt32(out int columns))
                    workspace.GridColumns = Math.Clamp(columns, 1, 128);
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
