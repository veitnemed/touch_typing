using System;
using System.Collections.Generic;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private EditorDeck liveDeck;
    private Random practiceSeeds;
    private string practiceId;
    private string practiceNavigationLayout = "EN";
    private static string NativeInputLayout(JsonElement message) =>
        message.TryGetProperty("nativeLayout", out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
    private bool practiceWindows;
    private readonly Dictionary<string, int> lastMaterials = [];
    // Vary the kind of source before varying its values. A preview is a
    // replay of the current deal, never another draw from this sequence.
    private int Material(string id, int? seed, bool next)
    {
        int initial = seed.HasValue ? (seed.Value & int.MaxValue) % FieldCatalog.MaterialCount
                                    : Random.Shared.Next(FieldCatalog.MaterialCount);
        if ((next || !seed.HasValue) && lastMaterials.TryGetValue(id, out int prior))
            initial = (prior + 1) % FieldCatalog.MaterialCount;
        lastMaterials[id] = initial;
        return initial;
    }

    private object StartSelection(JsonElement message)
    {
        int duration = Number(message, "practiceSeconds");
        if (duration is not (0 or LivePractice.Minutes * 60))
            throw new ArgumentException("Выберите одно задание или десять минут.");
        int? seed = verifyInputs && message.TryGetProperty("seed", out _) ? Number(message, "seed") : null;
        string id = Text(message, "id");
        if (NavigationTextProject.Owns(id)) duration = 0;
        bool windows = RequestedDesktop(message) == "windows";
        // Look up a validated card before replacing any active workspace.
        bool story = Broadcast.Owns(id);
        var entry = !story && id.StartsWith("field-", StringComparison.Ordinal) ? FieldCatalog.Find(id, windows) : null;
        if (story) Broadcast.Require(id, store.Read());
        var workshop = !story && entry == null && id != NightExpressSession.Id ? EditorLesson.Find(id) : null;
        RememberLiveAdaptation();
        profile = store.Read();
        if (NavigationTextProject.Owns(id))
        {
            // Explicit learning language is immutable once a navigation round starts.
            // An older restart omitting it reuses that active round's choice.
            string chosen = message.TryGetProperty("layout", out var requested) ?
                (requested.ValueKind == JsonValueKind.String ? requested.GetString() : "") :
                selection != null && practiceId == id ? practiceNavigationLayout :
                NavigationTextProject.LayoutOrEnglish(profile.TypingPracticeLayout);
            if (chosen is not ("EN" or "RU")) throw new ArgumentException("Выберите раскладку практики: RU или EN.");
            practiceNavigationLayout = chosen;
        }
        LiveAdaptation adaptation = null;
        if (duration != 0 && entry != null)
            adaptation = new(id, windows, profile, entry.Basics ? TerminalCourse.Variants : FieldCatalog.MaterialCount);
        else if (duration != 0 && workshop?.Drill.Exercise == EditorExercise.Diagnostics)
            adaptation = new(id, windows, profile, DiagnosticProject.Bank.Length);
        practiceId = id;
        practiceWindows = windows;
        liveDeck = seed.HasValue ? new EditorDeck(new Random(seed.Value)) : editorDeck;
        practiceSeeds = seed.HasValue ? new Random(seed.Value) : null;
        DealSelection(id, windows, seed, false, adaptation);
        previewDuration = 0;
        previewStart = null;
        selectionClock = verifyInputs && Flag(message, "verifyClock") ? 0L : null;
        selection = previewSession();
        if (selection is FieldConsole console) console.InputLayout = NativeInputLayout(message);
        if (duration != 0) selection.Practice = new LivePractice(id, windows, profile, Flag(message, "recall"), adaptation);
        return selection.State(SelectionNow);
    }

    private void DealSelection(string id, bool windows, int? seed, bool next, LiveAdaptation adaptation)
    {
        if (Broadcast.Owns(id))
        {
            int deal = seed ?? Random.Shared.Next();
            int variant = Material(id, seed, next);
            int previous = lastFieldTickets.GetValueOrDefault(id, -1);
            var story = Broadcast.Draw(id, profile, deal, variant, previous,
                next ? (selection as FieldSession)?.ChapterReplay : null);
            lastFieldTickets[id] = story.Slot * FieldCatalog.MaterialCount + story.Route;
            previewSession = () => story.Workspace(windows);
        }
        else if (id.StartsWith("field-", StringComparison.Ordinal))
        {
            var entry = FieldCatalog.Find(id, windows);
            int deal = seed ?? Random.Shared.Next();
            var random = new Random(deal);
            if (entry.App == "terminal")
            {
                int variant = 0;
                if (entry.Basics)
                {
                    variant = random.Next(TerminalCourse.Variants);
                    if (!seed.HasValue || next)
                    {
                        string key = entry.ScoreKey(windows).Id;
                        if (lastFieldTickets.GetValueOrDefault(key, -1) == variant)
                            variant = (variant + 1) % TerminalCourse.Variants;
                    }
                }
                else variant = Material(id, seed, next);
                if (adaptation != null)
                {
                    if (next)
                        variant = adaptation.AdvanceUsing(variant, candidate =>
                            new FieldTerminal(entry, windows, new Random(deal), candidate).Opportunities);
                    else adaptation.Enter(variant);
                }
                if (entry.Basics) lastFieldTickets[entry.ScoreKey(windows).Id] = variant;
                else lastMaterials[id] = variant;
                previewSession = () => new FieldConsole(entry, windows, new Random(deal), variant);
            }
            else
            {
                int material = Material(id, seed, next);
                int ticket = random.Next(120, 930);
                if ((!seed.HasValue || next) && lastFieldTickets.GetValueOrDefault(id) == ticket)
                    ticket = ticket == 929 ? 120 : ticket + 1;
                FieldPlan Plan(int variant)
                {
                    var replay = new Random(deal);
                    replay.Next(120, 930); // skip the ticket already fixed for this attempt
                    return FieldCatalog.Create(entry.App, entry.Index, windows, replay, ticket, variant);
                }
                if (adaptation != null)
                {
                    if (next) lastMaterials[id] = material = adaptation.Advance(material, Plan);
                    else adaptation.Enter(material);
                }
                previewSession = () => new FieldBoard(entry, windows, Plan(material), material);
                lastFieldTickets[id] = ticket;
            }
        }
        else if (id == NightExpressSession.Id)
        {
            var freight = ExpressFreight.Create(seed, lastOrder, next);
            lastOrder = freight.First.Order;
            previewSession = () => new NightExpressSession(freight);
        }
        else
        {
            var lesson = EditorLesson.Find(id);
            var projects = liveDeck.Deal(lesson, windows, next, adaptation, profile, practiceNavigationLayout);
            previewSession = () => new SelectionTraining(lesson, projects(), lesson.Best(profile));
        }
    }

    private void RememberLiveAdaptation()
    {
        if (selection?.Practice is not { Done: false, Adaptation: { Pending: true } adaptation }) return;
        // Leaving or restarting still abandons the unfinished score. Only
        // retain the scheduling observation if the profile is writable.
        store.Update(adaptation.Merge);
        if (store.Error == null) adaptation.Commit();
    }

    private void CompleteSelection(long now, bool retry)
    {
        if (!selection.Finished || selection.Saved) return;
        var practice = selection.Practice;
        if (selection.SaveError == null || retry) selection.Save(store, ref profile);
        // Keep the current artifact intact on a failed write. A successful
        // retry enters the very same continuation as a normal completion.
        if (practice == null || !selection.Saved) return;
        practice.Complete(selection, now);
        DealSelection(practiceId, practiceWindows, practiceSeeds?.Next(), true, practice.Adaptation);
        string inputLayout = (selection as FieldConsole)?.InputLayout;
        selection = previewSession();
        if (selection is FieldConsole console) console.InputLayout = inputLayout;
        selection.Practice = practice;
    }
}
