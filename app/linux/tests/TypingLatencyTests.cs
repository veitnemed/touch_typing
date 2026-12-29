using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal static class TypingLatencyTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }

    public static void Main()
    {
        var latency = new TypingLatency();
        for (int i = 0; i < 5; i++)
        {
            latency.ObserveKey("a", "EN", 180);
            latency.ObserveKey("b", "EN", 160, "a");
            latency.ObserveKey("c", "EN", 180, "b");
            latency.ObserveKey("d", "EN", 900, "c");
        }
        latency.ObserveKey("d", "EN", 0, "c");
        latency.ObserveKey("d", "EN", 6000, "c");
        latency.MissKey("d", "EN", "c");
        var slow = latency.ReviewEvidence();
        Check(slow.Any(item => item.Kind == "key" && item.Value == "d" && item.MedianMs == 900 &&
            item.Samples == 5 && item.Errors == 1), "slow key uses the median and ignores invalid intervals");
        Check(slow.Any(item => item.Kind == "pair" && item.Value == "cd" && item.MedianMs == 900 &&
            item.Errors == 1), "slow adjacent pair is retained independently");
        Check(!slow.Any(item => item.Value is "a" or "ab"), "normal keys and links do not become review tasks");
        var restored = new TypingLatency();
        restored.RestoreEvidence(latency.SaveEvidence());
        Check(restored.ReviewEvidence().Any(item => item.Kind == "pair" && item.Value == "cd" &&
            item.Samples == 5 && item.Errors == 1), "serialized summary restores the weak link");
        restored.RestoreEvidence("{bad json");
        restored.RestoreEvidence(new string('x', 40000));
        Check(restored.ReviewEvidence().Any(item => item.Value == "cd"), "damaged or oversized old evidence is ignored");

        var draft = new TypingDraft
        {
            Target = "abcd", Position = 4, Errors = 1,
            Mistakes = [new Mistake { Position = 2, Count = 1 }],
            Strokes =
            [
                new Stroke { Position = 0, Locale = "EN", IntervalMs = 0 },
                new Stroke { Position = 1, Locale = "EN", IntervalMs = 160 },
                new Stroke { Position = 2, Locale = "EN", IntervalMs = 800 },
                new Stroke { Position = 3, Locale = "EN", IntervalMs = 900 }
            ]
        };
        var continued = new TypingLatency();
        continued.SeedFrom(new TypingAttempt("abcd", draft, allowCompletedDraft: true));
        var data = JsonSerializer.Deserialize<TypingLatencyObservation[]>(continued.SaveEvidence());
        Check(data.Any(item => item.Kind == "key" && item.Value == "c" && item.Errors == 1 && item.Samples == 0),
            "correction delay does not make the mistaken key appear slow");
        Check(data.Any(item => item.Kind == "key" && item.Value == "b" && item.Samples == 1) &&
            !data.Any(item => item.Kind == "key" && item.Value == "a" && item.Samples > 0),
            "opening key has no interval");
        Check(!data.Any(item => item.Kind == "pair" && item.Value == "cd"),
            "a link after a corrected miss is not timed as motor latency");

        var indented = new TypingDraft
        {
            Target = "a    b", Position = 6,
            Strokes =
            [
                new Stroke { Position = 0, Locale = "EN", ElapsedMs = 100, IntervalMs = 0 },
                new Stroke { Position = 1, Locale = "EN", ElapsedMs = 400, IntervalMs = 300 },
                new Stroke { Position = 2, Locale = "EN", ElapsedMs = 400, IntervalMs = 0 },
                new Stroke { Position = 3, Locale = "EN", ElapsedMs = 400, IntervalMs = 0 },
                new Stroke { Position = 4, Locale = "EN", ElapsedMs = 400, IntervalMs = 0 },
                new Stroke { Position = 5, Locale = "EN", ElapsedMs = 550, IntervalMs = 150 }
            ]
        };
        var tabLatency = new TypingLatency();
        tabLatency.SeedFrom(new TypingAttempt(indented.Target, indented, allowCompletedDraft: true));
        var tabRows = JsonSerializer.Deserialize<TypingLatencyObservation[]>(tabLatency.SaveEvidence());
        Check(tabRows.Any(item => item.Kind == "key" && item.Value == "Tab" && item.Samples == 1 && item.MedianMs == 300) &&
            !tabRows.Any(item => item.Kind == "key" && item.Value == " "),
            "one Tab advancing four spaces survives a draft as one key");

        var bilingual = new TypingLatency();
        for (int i = 0; i < 4; i++)
        {
            bilingual.ObserveKey("a", "EN", 120);
            bilingual.ObserveKey("b", "EN", 140);
            bilingual.ObserveKey("c", "EN", 160);
            bilingual.ObserveKey("ф", "RU", 700);
            bilingual.ObserveKey("ы", "RU", 710);
            bilingual.ObserveKey("в", "RU", 720);
        }
        Check(bilingual.ReviewEvidence().Length == 0,
            "a slower layout as a whole is not mistaken for one slow key");

        var commands = new TypingLatency();
        commands.ObserveKey("Ctrl+V", "EN", 750);
        commands.MissKey("Ctrl+V", "EN");
        var row = commands.KeyTimings.Single();
        string rendered = JsonSerializer.Serialize(row);
        using var renderedJson = JsonDocument.Parse(rendered);
        Check(renderedJson.RootElement.GetProperty("key").GetString() == "Ctrl+V" &&
            renderedJson.RootElement.GetProperty("medianMs").GetInt32() == 750,
            "a shortcut keeps its full name in the timing panel");
        CheckLiveView();
        CheckTypingRates();
        Console.WriteLine($"PASS typing latency and rates: {checks} checks.");
    }

    private static void CheckLiveView()
    {
        var latency = new TypingLatency();
        latency.ObserveKey(" ", "RU", 260);
        latency.ObserveKey(" ", "EN", 260);
        Check(latency.CurrentKey(" ").Single().Equals(latency.KeyTimings.First()) &&
            JsonSerializer.SerializeToElement(latency.CurrentKey(" ").Single()).GetProperty("layout").GetString() == "EN",
            "shared space uses the same tie-break and symbol as full results");
        latency.ObserveKey(" ", "RU", 280);
        Check(latency.CurrentKey(" ").Single().Equals(latency.KeyTimings.First()) &&
            JsonSerializer.SerializeToElement(latency.KeyTimings.First()).GetProperty("medianMs").GetInt32() == 270,
            "a new interval updates the median and the live hint");
        latency.MissKey(" ", "EN");
        Check(latency.CurrentKey(" ").Single().Equals(latency.KeyTimings.First()) &&
            JsonSerializer.SerializeToElement(latency.KeyTimings.First()).GetProperty("errors").GetInt32() == 1,
            "a missed key updates the row order even when no interval was measured");
        Check(latency.CurrentKey("z").Length == 0 && latency.CurrentKey(null).Length == 0,
            "unmeasured and hidden keys do not expose hints");
        for (int i = 0; i < 3; i++) latency.ObserveKey("b", "EN", 1150, "a");
        var keys = latency.KeyTimings;
        var pairs = latency.SlowPairs;
        Check(ReferenceEquals(keys, latency.KeyTimings) && ReferenceEquals(pairs, latency.SlowPairs) &&
            pairs.Length == 1 && latency.SlowKeys.Length == 1, "idle polls reuse the latest presentation");
        for (int i = 0; i < 32; i++) latency.ObserveKey("b", "EN", 120, "a");
        Check(latency.SlowPairs.Length == 0 && latency.SlowKeys.Length == 0 &&
            JsonSerializer.SerializeToElement(latency.CurrentKey("b").Single()).GetProperty("count").GetInt32() == 35,
            "retiring the old window updates slow links without losing total attempts");
        var history = new TypingLatency();
        for (int i = 0; i < 3; i++) history.ObserveKey("c", "EN", 1250, "a");
        latency.RestoreEvidence(history.SaveEvidence());
        Check(latency.SlowPairs.Length == 1 && latency.CurrentKey("c").Length == 1,
            "restored samples invalidate existing snapshots");
    }

    private static void CheckTypingRates()
    {
        var text = new TypingAtom("text", "a", "EN");
        var command = new TypingAtom("command", "Ctrl+V", "EN");
        TypingAtom[] units = [.. Enumerable.Repeat(text, 40), .. Enumerable.Repeat(command, 20), text];
        var mixed = MixedTypingRun.FromPlan("mistake-review", "Review", units, position: 60, activeSeconds: 60);
        var state = JsonSerializer.SerializeToElement(mixed.State("EN"), Program.Json);
        Check(state.GetProperty("cpm").GetInt32() == 60 && state.GetProperty("textCpm").GetInt32() == 40 &&
            state.GetProperty("textWpm").GetInt32() == 8 && state.GetProperty("hasCommands").GetBoolean(),
            "words and text rate omit chords but the action rate includes them");
        mixed.Enter(new("a", "EN", "A"));
        Check(mixed.MakeResult(DateTime.Now).TypedTextCount == 41, "finished mixed runs retain the exact text total");
        var space = new TypingAtom("text", " ", "EN");
        var chords = MixedTypingRun.FromPlan("mistake-review", "Review", [command, space, command], position: 2, activeSeconds: 3);
        var chordsState = JsonSerializer.SerializeToElement(chords.State("EN"), Program.Json);
        Check(chordsState.GetProperty("textWpm").ValueKind == JsonValueKind.Null && chords.TypedTextCount == 0,
            "a chord-only run with separators does not get a word speed");
    }
}
