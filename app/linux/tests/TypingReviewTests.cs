using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal static class TypingReviewTests
{
    private static int passed;
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        passed++;
    }

    public static void Main()
    {
        Check(TypingReviewPlan.Eligible(39, 1, true), "97.5% is eligible");
        Check(TypingReviewPlan.Eligible(48999, 1001, true), "97.998% is eligible before display rounding");
        Check(!TypingReviewPlan.Eligible(49, 1, true), "98% strictly excluded");
        Check(!TypingReviewPlan.Eligible(99, 1, true), "99% excluded");
        Check(!TypingReviewPlan.Eligible(100, 0, true), "100% excluded");
        Check(!TypingReviewPlan.Eligible(1, 10, false), "abandoned source excluded");
        Check(!TypingReviewPlan.Eligible(1, 10, true, true), "no chain");

        ReviewMiss[] weights = [
            new("text","ж","RU",5), new("text","7","EN",1), new("text","7","RU",2),
            new("text","%","EN",1), new("command","Ctrl+V","RU",2)];
        var singleLengths = new HashSet<int>();
        var singleGroups = new HashSet<string>();
        for (int seed = 0; seed < 300; seed++)
        {
            var deck = TypingReviewPlan.Build("source/" + seed, weights);
            Check(deck.Units.Length is >= 300 and <= 400, "deck size bounds");
            Check(deck.GroupEnds[^1] == deck.Units.Length && deck.GroupEnds[0] > 0 &&
                deck.GroupEnds.Zip(deck.GroupEnds.Skip(1)).All(p => p.Second > p.First), "group partition");
            CheckTypedGroups(deck);
            var counts = deck.Units.Where(t => t.Value is "ж" or "7" or "%" or "Ctrl+V")
                .GroupBy(t => t.Value).ToDictionary(g => g.Key, g => g.Count());
            Check(counts.Count == 4 && counts["ж"] > counts["%"], "the most frequent miss is prioritised in the finished deck");
            Check(deck.Units.Any(t => t.Value == "Ctrl+V" && t.Command && t.Layout == "RU"), "canonical physical command");
            Check(deck.Units.Where(t => t.Value == "7").Select(t => t.Layout).Distinct().Count() == 2, "one symbol, both observed layouts");
            Check(TypingReviewPlan.Save(deck) == TypingReviewPlan.Save(TypingReviewPlan.Build("source/" + seed, weights.Reverse())),
                "source identity reproduces the same material independently of enumeration order");
            var one = TypingReviewPlan.Build("source/" + seed, [new("text","ж","RU",90)]);
            var words = TextGroups(one);
            Check(words.Count(word => word.Contains('ж')) >= words.Length - 1 && words.Distinct().Count() >= 10,
                "one consonant yields diverse whole words focused on that consonant");
            singleLengths.Add(one.Units.Length); singleGroups.Add(string.Join(",", one.GroupEnds));
        }
        Check(singleLengths.Count > 40 && singleGroups.Count > 250, "single-symbol attempts vary in length and grouping");
        foreach (string layout in new[] { "EN", "RU" })
        for (int seed = 0; seed < 200; seed++)
        {
            string id = "verification-" + seed;
            var rehearsed = new HashSet<string>();
            for (int stage = 1; stage <= 3; stage++, id = "focus/" + id)
            {
                var deck = TypingReviewPlan.Build(id, [new("text", ":", layout, 1)],
                    focusLength: 300 + seed % 101, selectedKeys: true);
                string passage = string.Concat(deck.Units.Select(unit => unit.Value));
                var times = System.Text.RegularExpressions.Regex.Matches(passage, @"\d\d:\d\d")
                    .Select(match => match.Value).ToHashSet();
                Check(times.Count >= 4, $"{layout} {id} needs four different times: {passage}");
                if (stage == 3) Check(!rehearsed.Overlaps(times), $"{layout} {id} repeated practice material");
                else rehearsed.UnionWith(times);
            }
        }
        var weightedSymbols = Enumerable.Range(0, 40).SelectMany(seed => TypingReviewPlan.Build("weights/" + seed,
            [new("text", "7", "EN", 40), new("text", "%", "EN", 5)]).Units).ToArray();
        Check(weightedSymbols.Count(unit => unit.Value == "7") > weightedSymbols.Count(unit => unit.Value == "%") * 2,
            "the randomized lengths of symbol groups still prioritize the often missed key");
        var casing = TypingReviewPlan.Build("case", [new("text", "G", "EN", 15), new("text", "Д", "RU", 8)]);
        CheckTypedGroups(casing);
        Check(TextGroups(casing).Any(word => word.StartsWith('G') && word.Length > 1) &&
            TextGroups(casing).Any(word => word.StartsWith('Д') && word.Length > 1), "uppercase targets use whole capitalized words");
        var onlySpace = TypingReviewPlan.Build("space", [new("text", " ", "RU", 25)]);
        CheckTypedGroups(onlySpace);
        Check(onlySpace.Units.All(t => t.Layout == "RU") && TextGroups(onlySpace).Distinct().Count() >= 14,
            "space-only errors use boundaries between different real local words");
        var weak = TypingMaterial.WeakWord("АК", ["абак", "макао", "форма"], true)(new Random(8));
        Check(weak.Split(' ').All(word => word.Length > 0 && word.Skip(1).All(c => !char.IsUpper(c))),
            "weak-key words do not inherit capitals in the middle of a word");
        Check(TypingReviewPlan.RoundLength(150) == 300 && TypingReviewPlan.RoundLength(175) == 350 &&
            TypingReviewPlan.RoundLength(200) == 400 && TypingReviewPlan.RoundLength(350) == 350,
            "only unbuilt legacy follow-ups are doubled and only once");
        var oldFocus = new ReviewDeck(Enumerable.Repeat(new TypingAtom("text", "a", "EN"), 75).ToArray(),
            [75], FocusedRound: true);
        Check(TypingReviewPlan.ReadDeck(TypingReviewPlan.Save(oldFocus)).Units.Length == 75 &&
            TypingReviewLedger.PlannedLength(new TypingReviewTicket { Plan = TypingReviewPlan.Save(oldFocus) }) == 75,
            "saved short follow-up keeps its original length");
        var old = TypingReviewPlan.ReadDeck(TypingReviewPlan.Save(new
        {
            Units = Enumerable.Repeat(new TypingAtom("text", "a", "EN"), 150).ToArray(),
            GroupEnds = new[] { 6, 150 }
        }));
        Check(!old.HasTypedSeparators && old.Ribbon(4, 8, false) == "aa   aa" && old.Units[6].Value == "a",
            "read a pre-separator draft without moving progress or changing its required keys");

        TypingLatencyObservation[] slow = [
            new("key", "a", "EN", 640, 12, 0), new("key", "b", "EN", 680, 9, 0),
            new("pair", "ab", "EN", 950, 8, 0)];
        Check(TypingReviewPlan.TrainingObservations(slow).All(m => m.Count > 0) &&
            TypingReviewPlan.TrainingObservations(slow).Length == 4,
            "slow keys and both sides of a transition become training material");
        Check(new[] { "a+", "aB", "):", "a ", " b" }.All(pair =>
            TypingReviewPlan.ValidTiming(new("pair", pair, "EN", 950, 8, 0))),
            "preserve shifted signs, case and word boundaries");
        Check(new[] { "a\n", "a\t", "  ", "a", "abc" }.All(pair =>
            !TypingReviewPlan.ValidTiming(new("pair", pair, "EN", 950, 8, 0))) &&
            !TypingReviewPlan.ValidTiming(new("key", "a", "EN", 950, 1, 0)),
            "ignore malformed or statistically unsupported timing observations");
        Check(TypingReviewPlan.TrainingObservations([new("key", "\n", "EN", 800, 4, 0)])
            .Single() is { Kind: "command", Value: "Enter" },
            "slow newline is practised as a physical Enter, not an impossible text commit");
        for (int variant = 0; variant < TypingReviewPlan.VariantCount; variant++)
        {
            var timed = TypingReviewPlan.Build("slow-only", [], variant, timing: slow);
            Check(timed.Units.Length is >= 300 and <= 400 && timed.Valid(), "timing-only review has a valid full plan");
            Check(timed.Units.Zip(timed.Units.Skip(1)).Any(pair => pair.First.Value == "a" && pair.Second.Value == "b"),
                "slow transition appears as adjacent keys, not only isolated letters");
            foreach (string pair in new[] { "Ab", "AB" })
            {
                var capitals = TypingReviewPlan.Build("slow-capitals-" + pair, [], variant,
                    timing: [new("pair", pair, "EN", 950, 8, 0)]);
                Check(capitals.Units.Zip(capitals.Units.Skip(1)).Any(keys =>
                    keys.First.Value == pair[0].ToString() && keys.Second.Value == pair[1].ToString()),
                    "timed capital transition stays adjacent with its actual case");
            }
            var unsupportedCase = TypingReviewPlan.Build("slow-mid-capital", [], variant,
                timing: [new("pair", "aB", "EN", 950, 8, 0)]);
            var caseWords = TextGroups(unsupportedCase);
            Check(!caseWords.Contains("aB") && caseWords.Zip(caseWords.Skip(1)).Any(pair =>
                pair.First.Contains('a') && pair.Second.StartsWith('B')),
                "unavailable casing transition uses two whole words");
        }
        var contrast = TypingReviewPlan.Build("confused-letters", [new("text", "ж", "RU", 15)],
            confusions: [new("ж", "ш", "RU", 15)]);
        var contrastWords = TextGroups(contrast);
        Check(contrastWords.Any(word => word.Length > 2 && word.Contains('ж')) &&
            contrastWords.Any(word => word.Length > 2 && word.Contains('ш')),
            "directed substitution selects natural practice for both letters");
        var custom = TypingReviewPlan.Build("local-dictionary", [new("text", "щ", "RU", 2)],
            extraWords: new Dictionary<string, string[]> { ["RU"] = ["щебетание", "щавелевый"], ["EN"] = ["squeak"] });
        Check(TextGroups(custom).Any(word => word is "щебетание" or "щавелевый") && custom.Units.All(unit => unit.Layout == "RU"),
            "an installed local vocabulary contributes matching words in its own layout");
        var normalDictionary = TypingReviewPlan.Build("dictionary-removed", [new("text", "щ", "RU", 2)]);
        var emptyDictionary = TypingReviewPlan.Build("dictionary-removed", [new("text", "щ", "RU", 2)],
            extraWords: new Dictionary<string, string[]> { ["RU"] = [] });
        Check(TypingReviewPlan.Save(normalDictionary) == TypingReviewPlan.Save(emptyDictionary), "no local dictionary is required");
        foreach (var (language, targets) in new[]
        {
            ("RU", "абвгдеёжзийклмнопрстуфхцчшщъыьэюя1234567890-=\\. "),
            ("EN", "ABCDEFGHIJKLMNOPQRSTUVWXYZ~!@#$%^&*()_+{}|:\"<>?"),
        })
        {
            for (int variant = 0; variant < TypingReviewPlan.VariantCount; variant++)
            {
                var hits = targets.Select(c => new ReviewMiss("text", c.ToString(), language, 1));
                var selection = TypingReviewPlan.Build("all selected " + language, hits, variant, selectedKeys: true);
                Check(selection.Valid() && targets.All(c => selection.Units.Any(unit => unit.Value == c.ToString())),
                    "every selected key survives the shortest and longest coverage budgets");
            }
        }
        var fallback = TypingReviewWords.Pseudo("EN", "qz", repeated: true);
        Check(fallback.Distinct().Count() >= 20 && fallback.All(word => word.Contains("qz") && word.Count(c => c == 'q') == 2 &&
            word.All(char.IsLower) && word.Any(c => "aeiou".Contains(c))), "rare repeated finger transitions use varied syllabic stems");
        var rareTransition = TypingReviewPlan.Build("rare-pair", [], timing: [new("pair", "qz", "EN", 900, 12, 0)]);
        Check(TextGroups(rareTransition).Where(word => word.Contains("qz")).Distinct().Count() >= 6,
            "a rare pair is rehearsed as an adjacent transition in whole pseudowords");
        var vocabulary = new TypingReviewWords(null);
        foreach (var (layout, alphabet) in new[] { ("EN", "abcdefghijklmnopqrstuvwxyz"), ("RU", "абвгдеёжзийклмнопрстуфхцчшщъыьэюя") })
            foreach (char key in alphabet + alphabet.ToUpperInvariant())
                Check(vocabulary.Find(layout, key.ToString()).Any(word => word.Length >= 2 && word.Contains(key)),
                    $"bundled vocabulary has a whole {layout} word for '{key}'");

        foreach (var (layout, alphabet) in new[] { ("EN", "abcdefghijklmnopqrstuvwxyz"), ("RU", "абвгдеёжзийклмнопрстуфхцчшщъыьэюя") })
        {
            foreach (char key in alphabet)
            {
                Check(vocabulary.Find(layout, key.ToString()).Count(w => w.Length >= 7) >= 20,
                    $"long examples cover {layout} {key}");
                CheckDensity(layout, key.ToString(), 0);
            }
        }
        foreach (var (language, keys) in new[] { ("EN", "vgi"), ("EN", "qx"), ("EN", "JX"),
            ("RU", "щця"), ("RU", "ъь"), ("RU", "ЖЭ"), ("RU", "прол") })
            for (int seed = 0; seed < 8; seed++) CheckDensity(language, keys, seed);

        foreach (int size in Enumerable.Range(300, 101))
        {
            Check(TypingReviewPlan.Build("exact-length", [new("command", "F2", "EN", 20)], focusLength: size).Units.Length == size,
                "one command fills every valid focused round length");
            Check(TypingReviewPlan.Build("exact-length", [new("text", "ё", "RU", 20)], focusLength: size).Units.Length == size,
                "a rare letter fills every valid focused round length without chopping words");
        }
        var slowProfile = new StudioProfile();
        var savedLatency = new TypingLatency();
        savedLatency.ObserveKey("a", "EN", 640);
        var cleanSource = new TypingResult { Completed = true, Count = 600, Errors = 0, Lesson = "slow",
            TimingEvidence = savedLatency.SaveEvidence() };
        slowProfile.Results.Add(cleanSource);
        TypingReviewLedger.Register(slowProfile, cleanSource, "slow-source", "slow", [], slow);
        Check(slowProfile.TypingReviews.Count == 1 && string.IsNullOrEmpty(cleanSource.ErrorEvidence) &&
            !string.IsNullOrEmpty(slowProfile.TypingReviews[0].TimingEvidence),
            "clean but consistently slow source offers review without inventing mistakes");
        foreach (var excluded in new[] {
            new TypingResult { Completed = false, Count = 600 },
            new TypingResult { Completed = true, Count = 600, IsExam = true },
            new TypingResult { Completed = true, Count = 600, ReviewOf = "other" } })
        {
            var untouched = new StudioProfile();
            TypingReviewLedger.Register(untouched, excluded, Guid.NewGuid().ToString("N"), "not eligible", [], slow);
            Check(untouched.TypingReviews.Count == 0,
                "slow-only evidence never starts review for abandoned, exam, or review sessions");
        }
        var timedHistory = System.Text.Json.JsonSerializer.SerializeToNode(
            TypingReviewLedger.HistoricalResult(slowProfile, "slow-source", windows: false, allowLegacyCommandReview: false),
            Program.Json).AsObject()["state"].AsObject();
        Check(timedHistory["keyTimings"].AsArray().Count == 1 &&
            timedHistory["slowKeys"].AsArray().Count == 0 && timedHistory["slowPairs"].AsArray().Count == 0,
            "history restores measured key timings without inventing a slow key from one sample");
        var timedTicket = TypingReviewLedger.Open(slowProfile, "slow-source");
        var timedDeck = TypingReviewPlan.ReadDeck(timedTicket.Plan);
        Check(timedDeck.Units.Zip(timedDeck.Units.Skip(1)).Any(pair => pair.First.Value == "a" && pair.Second.Value == "b"),
            "ticket reload retains the slow connection");
        Check(TypingReviewLedger.Update(slowProfile, timedTicket.SourceId, timedTicket.Revision,
            timedDeck.Units.Length, 0, 25, [], true, timedDeck.Units.Length),
            "slow-only review can complete without any mistakes");
        var timedFocus = TypingReviewLedger.NextRound(slowProfile, "slow-source");
        Check(timedFocus != null && !string.IsNullOrEmpty(timedFocus.TimingEvidence) &&
            TypingReviewLedger.PlannedLength(timedFocus) == timedDeck.Units.Length,
            "focused round keeps slow-pair evidence and the full duration");

        var brief = MixedTypingRun.FromPlan("mistake-review", "timed", [
            new("text", "a", "EN"), new("text", "b", "EN"),
            new("text", "a", "EN"), new("text", "b", "EN")]);
        brief.Enter(new("a", "EN", "A"));
        System.Threading.Thread.Sleep(35);
        brief.Enter(new("b", "EN", "B"));
        int beforePause = TypingReviewPlan.Load<TypingLatencyObservation[]>(brief.Latency.SaveEvidence())
            .Single(item => item.Kind == "key" && item.Value == "b").Samples;
        brief.Pause();
        System.Threading.Thread.Sleep(55);
        brief.Resume();
        brief.Enter(new("a", "EN", "A"));
        int afterPause = TypingReviewPlan.Load<TypingLatencyObservation[]>(brief.Latency.SaveEvidence())
            .Single(item => item.Kind == "key" && item.Value == "b").Samples;
        Check(beforePause == 1 && afterPause == 1, "reading time after pause is not scored as a slow key");
        System.Threading.Thread.Sleep(35);
        brief.Enter(new("b", "EN", "B"));
        int afterResumedKey = TypingReviewPlan.Load<TypingLatencyObservation[]>(brief.Latency.SaveEvidence())
            .Single(item => item.Kind == "key" && item.Value == "b").Samples;
        Check(afterResumedKey == 2, "timing resumes after one accepted key");
        var savedMixed = MixedTypingRun.Create("Digits", "EN", 0, 0, 1, false, new Random(9));
        savedMixed.Enter(new(savedMixed.Expected.Value, savedMixed.Expected.Layout, null));
        System.Threading.Thread.Sleep(35);
        savedMixed.Enter(new(savedMixed.Expected.Value, savedMixed.Expected.Layout, null));
        string mixedDraft = savedMixed.Draft();
        var restoredMixed = MixedTypingRun.Restore(mixedDraft);
        int restoredSamples = TypingReviewPlan.Load<TypingLatencyObservation[]>(restoredMixed.Latency.SaveEvidence())
            .Sum(item => item.Kind == "key" ? item.Samples : 0);
        restoredMixed.Enter(new(restoredMixed.Expected.Value, restoredMixed.Expected.Layout, null));
        int afterRestoreSamples = TypingReviewPlan.Load<TypingLatencyObservation[]>(restoredMixed.Latency.SaveEvidence())
            .Sum(item => item.Kind == "key" ? item.Samples : 0);
        Check(restoredSamples == 1 && afterRestoreSamples == 1,
            "mixed draft keeps key timings and excludes the first post-restore interval");
        System.Threading.Thread.Sleep(35);
        restoredMixed.Enter(new(restoredMixed.Expected.Value, restoredMixed.Expected.Layout, null));
        Check(TypingReviewPlan.Load<TypingLatencyObservation[]>(restoredMixed.Latency.SaveEvidence())
            .Sum(item => item.Kind == "key" ? item.Samples : 0) == 2,
            "mixed draft restarts latency measurement from its first resumed key");

        var p = new StudioProfile();
        var source = new TypingResult { Completed = true, Count = 39, Errors = 1, Lesson = "mixed" };
        p.Results.Add(source);
        TypingReviewLedger.Register(p, source, "s", "lesson", weights);
        TypingReviewLedger.Register(p, source, "s", "lesson", weights);
        Check(p.TypingReviews.Count == 1 && source.PracticeAttemptId == "s", "one ticket per completed source");
        var oldHistory = System.Text.Json.JsonSerializer.SerializeToNode(
            TypingReviewLedger.HistoricalResult(p, "s", windows: false, allowLegacyCommandReview: false),
            Program.Json).AsObject()["state"].AsObject();
        Check(oldHistory["keyTimings"].AsArray().Count == 0,
            "historical results without timing evidence remain readable");
        var t = TypingReviewLedger.Open(p, "s");
        string plan = t.Plan; int rev = t.Revision;
        var duplicate = TypingReviewLedger.Open(p, "s");
        Check(duplicate.Plan == plan && duplicate.Revision == rev, "double open is idempotent");
        var units = TypingReviewPlan.Load<ReviewDeck>(plan).Units;
        Check(TypingReviewLedger.Update(p,"s",rev,4,1,2,[],false,units.Length), "save draft");
        Check(!TypingReviewLedger.Update(p,"s",rev,1,0,1,[],false,units.Length), "stale process cannot overwrite draft");
        Check(t.Position == 4 && t.Errors == 1, "winning progress preserved");
        Check(TypingReviewLedger.Update(p,"s",t.Revision,units.Length,3,10,[],true,units.Length), "complete");
        Check(!TypingReviewLedger.Update(p,"s",t.Revision,units.Length,3,10,[],true,units.Length), "no second finish");
        Check(p.Results.Count(r => r.ReviewOf == "s") == 1 && !string.IsNullOrEmpty(source.PracticeAttemptId), "distinct result");
        var second = TypingReviewLedger.NextRound(p, "s");
        Check(second != null && TypingReviewLedger.Stage(second.SourceId) == 2 &&
            TypingReviewLedger.PlannedLength(second) == units.Length &&
            TypingReviewLedger.FocusCaption(second).StartsWith("Раунд 2 · "), "second round has a full-length plan");
        second = TypingReviewLedger.Open(p, second.SourceId);
        int secondLength = TypingReviewPlan.ReadDeck(second.Plan).Units.Length;
        Check(secondLength == units.Length && TypingReviewLedger.Update(p, second.SourceId, second.Revision,
            secondLength, 0, 12, [], true, secondLength), "complete the second round");
        var third = TypingReviewLedger.NextRound(p, second.SourceId);
        Check(third != null && TypingReviewLedger.Stage(third.SourceId) == 3 &&
            TypingReviewLedger.PlannedLength(third) == secondLength &&
            TypingReviewLedger.FocusCaption(third).StartsWith("Раунд 3 · "), "third round repeats the full duration");
        third = TypingReviewLedger.Open(p, third.SourceId);
        int thirdLength = TypingReviewPlan.ReadDeck(third.Plan).Units.Length;
        Check(thirdLength == secondLength && TypingReviewLedger.Update(p, third.SourceId, third.Revision,
            thirdLength, 0, 12, [], true, thirdLength), "complete third round");
        Check(TypingReviewLedger.NextRound(p, third.SourceId) == null &&
            p.Results.Count(r => r.Activity == "TypingMistakeReview") == 3, "no fourth round or duplicate result");
        bool rejected = false;
        try { TypingReviewLedger.Open(p,"s"); } catch (ArgumentException) { rejected = true; }
        Check(rejected && TypingReviewLedger.Drafts(p).Length == 0, "completed review cannot restart");
        Console.WriteLine("PASS typing review: " + passed + " planner, threshold, source and ledger checks.");
    }

    private static void CheckDensity(string language, string keys, int seed)
    {
        var observations = keys.Select((key, i) => new ReviewMiss("text", key.ToString(), language, i == 0 ? 5 : 1));
        var deck = TypingReviewPlan.Build("density/" + seed, observations, seed % 3, selectedKeys: true);
        var words = TextGroups(deck);
        var letters = string.Concat(words);
        Check(deck.Valid() && letters.All(char.IsLetter) && keys.All(letters.Contains) &&
            letters.Count(keys.Contains) * 2 > letters.Length, $"{language} {keys} must account for most letters");
        Check(words.Any(w => w.Length >= 7) && words.Distinct().Count() >= 12 &&
            !words.Zip(words.Skip(1)).Any(pair => pair.First == pair.Second),
            $"{language} {keys} must include difficult words without a repeat loop");
    }

    private static void CheckTypedGroups(ReviewDeck deck)
    {
        int start = 0;
        foreach (int end in deck.GroupEnds)
        {
            var units = deck.Units[start..end];
            bool followedByAnotherGroup = end < deck.Units.Length;
            Check(units.Length > 0 && units[0].Value != " " &&
                units.Count(t => t.Value == " ") == (followedByAnotherGroup ? 1 : 0) &&
                (!followedByAnotherGroup || units[^1].Value == " "), "exactly one required Space between two groups");
            Check(units.Select(t => t.Layout).Distinct().Count() == 1, "each shorter group uses one layout");
            Check(units.Skip(1).All(t => t.Command || !char.IsUpper(t.Value[0])), "no uppercase letters inside a group");
            start = end;
        }
        Check(deck.HasTypedSeparators && deck.Units.Zip(deck.Units.Skip(1)).Count(pair => pair.First.Layout != pair.Second.Layout) <= 1,
            "all short groups are contained in at most one block for each layout");
        Check(deck.Ribbon(0, deck.Units.Length, false) == string.Concat(deck.Units.Select(t => t.DisplayFor(false))),
            "only actual sequential input appears in the exercise ribbon");
    }

    private static string[] TextGroups(ReviewDeck deck)
    {
        int start = 0;
        var groups = new List<string>();
        foreach (int end in deck.GroupEnds)
        {
            groups.Add(string.Concat(deck.Units[start..end].Select(unit => unit.Value)).Trim());
            start = end;
        }
        return groups.ToArray();
    }
}
