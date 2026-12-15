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
    internal object Serial(string environment) => Broadcast.Catalog(profile, environment == "windows");
    internal bool Module(string app) => archive || Array.IndexOf(LabCatalog.Apps, app) >= 0 || app == "circle";
    internal object Assignments(string app, string environment, bool basics = false) =>
        FieldCatalog.Assignments(app, environment == "windows", profile, basics);
    internal object Review(string app, string environment) =>
        archive ? null : FieldCatalog.Recall(profile, app, environment == "windows");
    internal object Best => SelectionTraining.Record(profile?.AssemblyBest);
    internal object Mission => NightExpressSession.Catalog(profile);
    internal object Lessons(string environment) => EditorLesson.Catalog(profile, environment);
}

internal abstract class EditorSession
{
    internal readonly string session = Guid.NewGuid().ToString("N");

    // Repeats need a physical key-down in the same focus context. Modifier
    // state persists while switching tabs (e.g. holding Ctrl for PageDown).
    private readonly HashSet<string> held = [];
    protected bool Ctrl => held.Contains("LCtrl") || held.Contains("RCtrl");
    protected bool Shift => held.Contains("LShift") || held.Contains("RShift");
    protected bool Alt => held.Contains("LAlt") || held.Contains("RAlt");
    protected bool Super => held.Contains("LSuper") || held.Contains("RSuper");
    protected int HeldCount => held.Count;
    protected bool PressKey(string key, bool repeat, out bool fresh)
    {
        fresh = !repeat && held.Add(key);
        return fresh || held.Contains(key);
    }
    protected bool ReleaseKey(string key) => held.Remove(key);
    protected void ReleaseAll() => held.Clear();
    internal void StopRepeats() => held.RemoveWhere(key => !KeyChord.IsModifier(key));

    // Command mode can scroll across cells on a held arrow. Text repeats
    // belong to one editing cell, including when focus moved by mouse.
    protected virtual LiveNotebook ActiveNotebook => null;
    internal (LiveNotebook Book, string Cell) EditingCell => ActiveNotebook is { Editing: true } book
        ? (book, book.SelectedId) : default;
    protected EditorKey Stroke(string key, string character) => new(key, Ctrl, Shift, Alt, character);

    internal abstract bool Finished { get; }
    internal LivePractice Practice { get; set; }
    internal abstract LiveSample Sample { get; }
    internal abstract LiveTarget Target { get; }

    protected StudioProfile WriteResult(ProfileStore store, Action<StudioProfile> record)
    {
        var updated = store.Update(current =>
        {
            record(current);
            Practice?.Skills.Merge(current);
        });
        if (store.Error == null) Practice?.Skills.Commit();
        return updated;
    }
    internal abstract bool Paused { get; }
    internal abstract long Time(long now);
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

    // An event belongs to the workspace that emitted it. In particular an
    // old release, poll or result must not end a demonstration or finalize a
    // timer in a newly dealt project. Older clients omit the field entirely.
    private bool StaleWorkspace(JsonElement message) =>
        message.TryGetProperty("session", out var source) &&
        (selection == null || source.ValueKind != JsonValueKind.String ||
         !string.Equals(source.GetString(), selection.session, StringComparison.Ordinal));

    private object SelectionCommand(JsonElement message, string command)
    {
        if (StaleWorkspace(message))
        {
            // Pointer and demonstration consumers expect a snapshot or a
            // missing preview. Commands that navigate or save must not report
            // success to a stale screen.
            if (command == "selection-demo") return new { };
            if (command is "selection-pointer" or "selection-demo-end" && selection != null)
                return selection.State(SelectionNow);
            throw new InvalidOperationException("Занятие уже сменилось.");
        }
        // A failed full round and a failed early finish keep different
        // pending data. Neither may be replaced by an old Enter or by a
        // late navigation event from the previous result screen.
        if (command is "selection-leave" or "selection-start" && selection != null &&
            (selection.SaveError != null && !selection.Saved ||
             selection.Practice is { Done: true, Skills.Pending: true }))
        {
            bool discard = command == "selection-leave" &&
                message.TryGetProperty("discardUnsaved", out var consent) && consent.ValueKind == JsonValueKind.True &&
                message.TryGetProperty("session", out var source) && source.ValueKind == JsonValueKind.String &&
                string.Equals(source.GetString(), selection.session, StringComparison.Ordinal);
            if (!discard) throw new InvalidOperationException("Результат не сохранён. Повторите сохранение или выберите выход без сохранения.");
        }
        if (command == "selection-leave")
        {
            if (!Flag(message, "discardUnsaved")) RememberLiveAdaptation();
            selection = null;
            selectionClock = previewStart = null;
            previewSession = null;
            practiceSeeds = null;
            liveDeck = null;
            return true;
        }
        if (command == "selection-start") return StartSelection(message);
        if (selection == null) throw new InvalidOperationException("Сначала откройте тренировку Live.");
        var practice = selection.Practice;
        if (command == "selection-extend")
        {
            if (practice == null || !practice.Done || Text(message, "session") != selection.session)
                throw new InvalidOperationException("Занятие уже сменилось.");
            practice.Extend(selection, SelectionNow);
            return selection.State(SelectionNow);
        }
        if (practice != null && !selection.Finished &&
            (practice.Done || practice.Expired(SelectionNow) || command == "selection-finish"))
        {
            if (!practice.Done)
            {
                EndPreview();
                selection.Pause(SelectionNow);
                practice.Finish(SelectionNow, store, ref profile);
            }
            else if (command == "selection-result") practice.Finish(SelectionNow, store, ref profile);
            return command == "selection-demo" ? new { } : selection.State(SelectionNow);
        }
        if (command == "selection-demo")
        {
            if (selection.Finished || selection.Paused)
                return new { };
            bool opening = previewStart == null;
            previewStart ??= RawSelectionTime;
            try
            {
                var intro = LivePreview.Play(previewSession, selection, Flag(message, "windowFallback"));
                if (intro != null)
                {
                    if (opening) practice?.Demonstrated(selection);
                    return intro;
                }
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
        bool observing = practice != null && !selection.Finished && !selection.Paused &&
            (command == "selection-key" || command == "selection-pointer" && Text(message, "session") == selection.session);
        var editingCell = selection.EditingCell;
        if (observing) practice.BeginInput(selection);
        switch (command)
        {
            case "selection-pointer":
                if (selection is FieldSession field)
                    field.Pointer(message, now);
                else if (Text(message, "session") == selection.session &&
                         (Text(message, "source") == "notebook" || Text(message, "type") == "notebook"))
                {
                    string action = Text(message, "action"), id = Text(message, "cellId");
                    int cell = Number(message, "cell", -1), offset = Number(message, "offset", -1), anchor = Number(message, "anchor", -1);
                    bool used = selection switch
                    {
                        NightExpressSession express => express.NotebookPointer(action, cell, offset, anchor, id, now),
                        SelectionTraining editor => editor.NotebookPointer(action, cell, offset, anchor, id, now),
                        _ => false
                    };
                    if (used) practice?.Assisted(PracticeAid.Pointer);
                }
                break;
            case "selection-key":
                if (selection is FieldConsole consoleInput && Flag(message, "pressed") &&
                    !consoleInput.Paused && !consoleInput.Finished)
                    consoleInput.InputLayout = NativeInputLayout(message);
                if (selection is FieldBoard workspace && message.TryGetProperty("gridColumns", out var cols) &&
                    cols.ValueKind == JsonValueKind.Number && cols.TryGetInt32(out int columns))
                    workspace.GridColumns = Math.Clamp(columns, 1, 128);
                selection.Key(Text(message, "key"), Flag(message, "pressed"), Flag(message, "repeat"), now,
                    message.TryGetProperty("character", out var character) ?
                        (character.ValueKind == JsonValueKind.String ? character.GetString() : "") : null);
                break;
            case "selection-pause": selection.Pause(now); break;
            case "selection-resume": selection.Resume(now); break;
            case "selection-state": break;
            case "selection-result":
                if (!selection.Finished) throw new InvalidOperationException("Завершите все задания.");
                break;
            case "selection-test-clock" when verifyInputs && selectionClock.HasValue:
                selectionClock += Math.Clamp(Number(message, "milliseconds"), 0, 3600000);
                now = SelectionNow;
                break;
            default: throw new ArgumentException("Неизвестная команда тренировки.");
        }
        if (editingCell != selection.EditingCell) selection.StopRepeats();
        if (observing) practice.ObserveInput(selection, now);
        if (practice?.Expired(now) == true)
        {
            selection.Pause(now);
            practice.Finish(now, store, ref profile);
        }
        else
        {
            CompleteSelection(now, command == "selection-result");
            practice?.Sync(selection, now);
        }
        // Only the active owner polling an unchanged, timed workspace can
        // reuse its document. The live log advances on State(), even while idle.
        if (command == "selection-state" && Flag(message, "clockOnly") &&
            Text(message, "session") == selection.session && previewStart == null &&
            practice is { Running: true } && !selection.Finished && !selection.Paused &&
            selection is not FieldConsole { Following: true })
            return new { selection.session, clockOnly = true, seconds = selection.Time(now) / 1000d,
                         practice = practice.View(selection, now) };
        return selection.State(now);
    }
}
