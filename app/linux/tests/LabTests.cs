using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal static class LabTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    { checks++; if (!condition) throw new InvalidOperationException(message); }
    private static void Chord(LabRun run, string keys, bool releaseModifiers = true)
    {
        var chord = Gesture.Parse(keys).Chords[0];
        var modifiers = chord.Modifiers.Select(key => key switch { "Ctrl" => "RCtrl", "Shift" => "LShift", "Alt" => "LAlt", "Super" => "LSuper", _ => key }).ToArray();
        foreach (string modifier in modifiers) run.Input(modifier, true, "");
        if (chord.Trigger != null) { run.Input(chord.Trigger, true, ""); run.Input(chord.Trigger, false, ""); }
        if (releaseModifiers) foreach (string modifier in modifiers.Reverse()) run.Input(modifier, false, "");
    }
    private static void Type(LabRun run, string text)
    {
        foreach (char c in text)
        {
            var hint = TypingKeyboard.Hint(c, run.Scene.Layout == "RU" ? Layout.Russian : Layout.English);
            if (hint == null) throw new InvalidOperationException("Unsupported test character " + c);
            string shift = hint.Modifier == LinuxKey.LeftShift ? "LShift" : hint.Modifier == LinuxKey.RightShift ? "RShift" : "";
            if (shift.Length > 0) run.Input(shift, true, "");
            string key = ShortcutCatalog.KeyName(hint.Cap);
            run.Input(key, true, c.ToString()); run.Input(key, false, "");
            if (shift.Length > 0) run.Input(shift, false, "");
        }
    }
    private static void Complete(LabRun run)
    {
        var task = run.Task;
        if (task.Keys.Length > 0)
        {
            int before = run.Solved;
            if (run.Scene.ChromeTabReviewActive)
            {
                var source = run.Scene.Active.Tabs.Single(tab => tab.Url.EndsWith("/current", StringComparison.Ordinal));
                if (task.Id == "browser-tabs-choose") Type(run, source.Url);
                if (task.Id == "browser-review-read") Type(run, task.Text);
                if (task.Id == "browser-review-submit")
                    Type(run, source.Body.Split("control-code: ", 2)[1].Split('\n')[0]);
            }
            for (int i = 0; i < 30 && run.Solved == before; i++) Chord(run, task.Keys);
        }
        else
        {
            Type(run, task.Text);
            if (task.Action != "type-code") Chord(run, "Enter");
        }
    }
    private static LabRun Create(string app, int seed = 1, int level = 2, Func<double> clock = null)
        => new(app, "sandbox", level, 180, "EN", [], new Random(seed), clock);
    private sealed class MissionDraws(params double[] draws) : Random
    {
        private int index;
        public override double NextDouble() => draws[index++];
    }

    private static void TestCommandReviewWeighting()
    {
        static ShortcutAttempt Miss(string skill, string layout = "EN") => new() { Skill = skill, Correct = false, Layout = layout };
        string Pick(double[] draws, params ShortcutAttempt[] history) =>
            new LabRun("terminal", "sandbox", 0, 0, "EN", history, new MissionDraws(draws)).MissionId;

        double[] pwdDraws = [.4, .8, .8, .25];
        var pwd = Miss("lab/terminal/command/pwd");
        Check(Pick(pwdDraws) == "terminal-investigate", "Unweighted draw selects a route without pwd");
        Check(Pick(pwdDraws, pwd, pwd) == "terminal-explore",
            "Recorded pwd misses favor an otherwise unselected route that actually practices pwd");
        Check(Pick(pwdDraws, pwd) == Pick(pwdDraws, pwd, pwd),
            "Repeated misses identify the same skill, not multiple skill IDs");
        Check(Pick(pwdDraws, Miss("lab/code/command/pwd")) == "terminal-investigate",
            "Matching command recorded in another class does not affect the terminal picker");
        double[] pathDraws = [.8, .8, .4, .3];
        Check(Pick(pathDraws, Miss("lab/terminal/command/head -n 2 backup/signals.py")) == "terminal-backup",
            "Picker retains the full path of a spaced command");
        Check(Pick(pathDraws, Miss("lab/terminal/command/signals.py")) == "terminal-investigate",
            "Path suffix alone does not match a command");

        var pwdRoute = LiveCourse.Missions.Single(m => m.Id == "terminal-explore");
        var terminal = new LabScene("terminal", "RU");
        terminal.PrepareCase(0, "terminal");
        var goals = LiveCourse.Compile(pwdRoute, terminal);
        Check(goals.FindIndex(g => g.Task.Id == "layout" && g.Layout == "RU") <
              goals.FindIndex(g => g.Task.Id == "command/pwd" && g.Layout == "EN") &&
              goals.Any(g => g.Task.Id == "layout" && g.Layout == "RU") && terminal.Layout == "RU",
            "RU-start plan records the switch in RU and pwd in EN without changing the starting desk");
        Check(LiveCourse.CountWeakGoals(goals, [("command/pwd", "EN")]) > 0 &&
              LiveCourse.CountWeakGoals(goals, [("command/pwd", "RU")]) == 0 &&
              LiveCourse.CountWeakGoals(goals, [("layout", "RU")]) == 1 &&
              LiveCourse.CountWeakGoals(goals, [("layout", "EN")]) == 0,
            "Only the layout of the actual goal contributes to mission weight");
        LabRun StartRu(params ShortcutAttempt[] history) =>
            new("terminal", "sandbox", 0, 0, "RU", history, new MissionDraws(pwdDraws));
        Check(StartRu(pwd).MissionId == "terminal-explore" && StartRu(pwd).Scene.Layout == "RU",
            "EN pwd misses choose the right RU-start route without running its layout switch");
        Check(StartRu(Miss("lab/terminal/command/pwd", "RU")).MissionId == "terminal-investigate" &&
              StartRu(Miss("lab/terminal/command/pwd", null)).MissionId == "terminal-investigate",
            "Wrong-layout and unlabeled legacy misses cannot affect the choice");

        var editor = new LabScene("code", "EN");
        editor.PrepareCase(0, "code");
        var editorGoals = LiveCourse.Compile(LiveCourse.Missions.Single(m => m.Id == "code-guide"), editor);
        Check(LiveCourse.CountWeakGoals(editorGoals, [("quick-next", "EN")]) > 0 &&
              LiveCourse.CountWeakGoals(editorGoals, [("quick:signals.py", "EN")]) == 0 &&
              LiveCourse.CountWeakGoals(editorGoals, [("quick-next", "RU")]) == 0,
            "Picker weighting uses the compiled task identity and layout, not the raw token");

        var withSpacedPath = pwdRoute with { Phases = [..pwdRoute.Phases,
            new("Read report", "cmd:mkdir~'/home/student/Work~Notes' cmd:echo~hello~>~'/home/student/Work~Notes/report.txt' cmd:cat~'/home/student/Work~Notes/report.txt'")] };
        var spaced = LiveCourse.Compile(withSpacedPath, terminal);
        Check(LiveCourse.CouldPracticeAny(withSpacedPath, ["command/cat '/home/student/Work Notes/report.txt'"]) &&
              !LiveCourse.CouldPracticeAny(pwdRoute, ["command/cat '/home/student/Work Notes/report.txt'"]) &&
              LiveCourse.CouldPracticeAny(pwdRoute, ["layout"]) &&
              LiveCourse.CouldPracticeAny(LiveCourse.Missions.Single(m => m.Id == "code-guide"), ["quick-next"]),
            "Rehearsal prefilter handles exact commands, implicit layout switches and translated picker IDs");
        Check(LiveCourse.CountWeakGoals(spaced, [("command/cat '/home/student/Work Notes/report.txt'", "EN")]) == 1 &&
              LiveCourse.CountWeakGoals(spaced, [("command/cat '/home/student/Other Notes/report.txt'", "EN")]) == 0,
            "A quoted path with spaces matches only the full command, not an equal basename in another directory");

        var recentOther = new ShortcutAttempt { Skill = "lab/terminal/command/ls", Correct = true };
        Check(Pick(pwdDraws, new[] { pwd }.Concat(Enumerable.Repeat(recentOther, 60)).ToArray()) == "terminal-investigate",
            "An older pwd miss beyond the current 60 attempts does not increase weight");
        var run = new LabRun("terminal", "sandbox", 0, 0, "EN", [], new Random(3), missionId: "terminal-explore");
        run.Resume();
        for (int i = 0; i < 5 && run.Task.Id != "command/pwd"; i++) Complete(run);
        Check(run.Task.Id == "command/pwd", "The chosen route really reaches a pwd goal");
        Type(run, "invalid-command");
        Chord(run, "Enter");
        var actualMiss = run.Attempts.Last();
        Check(!actualMiss.Correct && actualMiss.Skill == "lab/terminal/command/pwd",
            "A failed key-driven pwd submission records the matching full skill ID");
        double[] freshDraws = [.8, .4, .3]; // recent terminal-explore is excluded
        Check(Pick(freshDraws, actualMiss) == "terminal-backup",
            "Novelty still excludes the recently practiced route; another route practicing pwd gains priority");
    }

    private static void TestNativeEnglishTextAndRouteProgress()
    {
        var freshRussian = new LabRun("terminal", "sandbox", 0, 0, "RU", [], new Random(3),
            missionId: "terminal-explore", nativeEnglishInput: true);
        Check(freshRussian.Task.Action == "command", "A lesson launched in RU requests real EN, not a virtual layout prerequisite");
        var nativeDraft = new LabRun("terminal", "sandbox", 0, 0, "RU", [], draft: freshRussian.Draft());
        Check(nativeDraft.Task.Id == freshRussian.Task.Id, "New native input draft replays without synthetic steps");
        var oldRussian = new LabRun("terminal", "sandbox", 0, 0, "RU", [], new Random(3), missionId: "terminal-explore");
        var oldDraft = new LabRun("terminal", "sandbox", 0, 0, "EN", [], draft: oldRussian.Draft(), nativeEnglishInput: true);
        Check(oldRussian.Task.Id == "layout" && oldDraft.Task.Id == "layout", "Existing virtual layout drafts are not reinterpreted");
        var layoutDrill = new LabRun("ubuntu", "sandbox", 1, 0, "RU", [], new Random(3),
            missionId: "ubuntu-matebook-layout", nativeEnglishInput: true);
        var virtualGoals = LiveCourse.Compile(LiveCourse.Missions.Single(m => m.Id == layoutDrill.MissionId),
            new LabScene("ubuntu", "RU"), nativeEnglishInput: true);
        Check(virtualGoals.Count(goal => goal.Task.Id == "layout") == 2, "Dedicated virtual layout training retains its required keys");

        var run = new LabRun("terminal", "sandbox", 0, 0, "EN", [], new Random(3), missionId: "terminal-explore");
        run.Resume();
        Check(run.ScenarioCompletedGoals == 0 && run.ScenarioStep == 1, "A new route has zero completed goals");
        for (int i = 0; i < 10 && run.Task.Id != "command/pwd"; i++) Complete(run);
        Check(run.Task.Id == "command/pwd", "The native layout check exercises the real pwd mission");
        var before = (run.Solved, run.Errors, run.Scene.Version, run.Scene.TerminalInput, run.Scene.Active.Cursor, run.Draft().Trace);
        run.Input("P", true, "з", "RU");
        run.Input("P", true, "з", "RU");
        run.Input("P", false, "", "RU");
        Check(run.Feedback == "layout" && run.Status == "Переключи раскладку на EN" &&
              before == (run.Solved, run.Errors, run.Scene.Version, run.Scene.TerminalInput, run.Scene.Active.Cursor, run.Draft().Trace),
            "Wrong native layout leaves text, caret, progress, accuracy and replay intact");
        void Key(string key, string text, string layout = "EN")
        {
            run.Input(key, true, text, layout);
            run.Input(key, false, "", layout);
        }
        // Change only the host input source; do not synthesize a virtual desktop layout gesture.
        Key("P", "p");
        Key("W", "w");
        Key("D", "d");
        var saved = run.Draft();
        var restored = new LabRun("terminal", "sandbox", 0, 0, "RU", [], draft: saved);
        Check(restored.Task.Id == "command/pwd" && restored.Scene.TerminalInput == "pwd" &&
              restored.ScenarioCompletedGoals == run.ScenarioCompletedGoals, "EN text survives draft replay and a new host layout");
        Key("Left", "", "RU");
        Check(run.Scene.TerminalInput == "pwd" && run.Scene.Active.Cursor == 2,
            "Navigation is still available while native RU is active");
        Key("Enter", "", "RU");
        Check(run.Solved == before.Solved + 1 && run.Errors == before.Errors,
            "An actual EN command earns one credit; Enter does not require the US layout");
        var route = new LabRun("terminal", "sandbox", 1, 0, "EN", [], new Random(3), actionLimit: 1,
            missionId: "terminal-access", softFinish: true);
        route.Resume();
        for (int i = 0; !route.Finished && i < route.ScenarioLength; i++)
        {
            Check(route.ScenarioCompletedGoals == i && i < route.ScenarioLength,
                "A standalone route's displayed progress measures effects, not current instructions");
            Complete(route);
            if (i == 0)
            {
                Check(route.AwaitingLimitChoice && route.ScenarioCompletedGoals == 1, "Action cap remains separate from route completion");
                Check(route.ChooseLimit("continue"), "Continue explicit route after reaching action cap");
                route.Resume();
            }
        }
        Check(route.Finished && route.ScenarioCompletedGoals == route.ScenarioLength,
            "Verified final effect fills a complete route");
    }

    private static void TestKeypadNavigation()
    {
        var run = new LabRun("workday", "sandbox", 0, 0, "EN", [], new Random(3), missionId: "workday-report");
        run.Resume();
        for (int i = 0; i < 60 && run.Task.Id != "file-home"; i++) Complete(run);
        Check(run.Task.Id == "file-home", "Workday reaches the exact Alt+Home exercise");
        int prior = run.Solved;
        Chord(run, "Alt+7");
        Chord(run, "Ctrl+Alt+NumPad7");
        Check(run.Solved == prior, "Top-row digit and extra modifiers do not satisfy Alt+Home");
        Chord(run, "Alt+NumPad7");
        Check(run.Solved == prior + 1 && run.Scene.Active?.App == "files",
            "Alt+keypad 7 runs the Home action and credits it exactly once");
        Check(!Gesture.Parse("Ctrl+7").Chords[0].AcceptsNavigationKeypad("NumPad7", ["LCtrl"]),
            "Numeric shortcuts never alias the keypad to the top row");
        foreach (var pair in new[] { ("NumPad7", "Home"), ("NumPad1", "End"), ("NumPad9", "PageUp"),
            ("NumPad3", "PageDown"), ("NumPad8", "Up"), ("NumPad2", "Down"), ("NumPad4", "Left"),
            ("NumPad6", "Right"), ("NumPad0", "Insert"), ("NumDecimal", "Delete") })
            Check(Gesture.Parse("LAlt+" + pair.Item2).Chords[0].AcceptsNavigationKeypad(pair.Item1, ["LAlt"]) &&
                !Gesture.Parse("LAlt+" + pair.Item2).Chords[0].AcceptsNavigationKeypad(pair.Item1, ["RAlt"]),
                pair.Item1 + " honors modifiers and sides");
    }

    private static void TestBrowserSearchClone()
    {
        var run = new LabRun("chrome", "sandbox", 0, 0, "EN", [], new Random(11),
            missionId: "chrome-search-clone", neutralProject: true);
        run.Resume();
        Complete(run);
        Check(run.Scene.Active.Url == LabScene.SearchHome && run.Task.Action == "navigate-pasted", "Course begins on authored Google page");
        int before = run.Solved;
        Type(run, "volcano");
        Chord(run, "Enter");
        Check(run.Solved == before && run.Scene.Entries(run.Scene.Active).Length == 0, "An unrelated query does not reveal the repo or earn credit");
        Chord(run, "Ctrl+L");
        string query = run.Task.Text;
        Complete(run);
        string results = run.Scene.Active.Url;
        Check(LabScene.SearchQuery(results) == query && run.Scene.Entries(run.Scene.Active).Length == 2, "Search returns query-specific candidates");
        Complete(run); Complete(run);
        Check(run.Scene.Active.Url == LabScene.SearchDecoy, "Course opens the similarly named article first");
        Complete(run);
        Check(run.Scene.Active.Url == results && run.Scene.Entries(run.Scene.Active).Length == 2 && run.Scene.Active.Item == 0, "Alt+Left restores the exact previous query, results, and selected link");
        for (int step = 0; step < 12 && run.Task.Id != "bookmark"; step++) Complete(run);
        Check(run.Task.Id == "bookmark", "Only the requested repository leads to the required bookmark step");
        Complete(run);
        Check(run.Scene.Active.SavedBookmarks.Contains(LabScene.RepositoryPage), "Saved URL appears in the bookmark collection");
        for (int step = 0; step < 15 && run.Task.Id != "code-clone-confirm"; step++) Complete(run);
        Check(run.Task.Id == "code-clone-confirm" && run.Scene.Active.Focus == "clone-url" &&
            run.Scene.Active.Input == LabScene.RepositoryPage && run.Scene.Clipboard == LabScene.RepositoryPage,
            "After tab change and bookmark reopen, the exact repo URL transfers through the clipboard into VS Code");
        before = run.Solved;
        Chord(run, "Ctrl+A"); Type(run, "https://github.com/other/typing-demo"); Chord(run, "Enter");
        Check(run.Solved == before && !run.Scene.Terminal.Exists(LabScene.CloneRoot), "An unrelated HTTPS link cannot create or credit a clone");
        Chord(run, "Ctrl+A"); Chord(run, "Ctrl+V");
        for (int step = 0; step < 12 && !run.Finished; step++) Complete(run);
        Check(run.Finished && run.Scene.Active.Url == LabScene.CloneReadme &&
            run.Scene.Terminal.ReadFile(LabScene.CloneReadme) == LabScene.CloneReadmeBody,
            "The full course ends only after opening the README of the actual in-memory copy");
    }

    private static void TestBrowserResearchRotation()
    {
        (string Id, int Level, string FinalAction)[] cases = [
            ("chrome-docs-reference", 0, "escape"),
            ("chrome-download-verify", 0, "escape"),
            ("chrome-release-compare", 1, "item-open"),
            ("chrome-restore-source", 2, "escape")
        ];
        foreach (var item in cases)
        {
            var queries = new HashSet<string>();
            var finals = new HashSet<string>();
            foreach (int seed in new[] { 1, 0, 5 })
            {
                var run = new LabRun("chrome", "sandbox", item.Level, 0, "EN", [], new Random(seed),
                    missionId: item.Id, neutralProject: true);
                string query = run.Scene.BrowserPracticeQuery;
                queries.Add(query);
                run.Resume();
                string lastAction = "";
                for (int i = 0; i < 40 && !run.Finished; i++)
                {
                    var task = run.Task;
                    lastAction = task.Action;
                    int before = run.Solved;
                    if (task.Id == "research-find")
                    {
                        Type(run, "NO-00"); Chord(run, "Enter");
                        Check(run.Solved == before && run.Scene.Active.Status == "Совпадений нет", "A wrong report record is not credited");
                        Chord(run, "Ctrl+A");
                    }
                    Complete(run);
                    Check(run.Solved == before + 1, item.Id + ": must advance " + task.Id);
                    if (task.Action == "navigate-pasted" && task.Keys.Length == 0)
                        Check(run.Scene.Entries(run.Scene.Active).Length == 2, "Query has a relevant result and a readable distractor");
                }
                Check(run.Finished && lastAction == item.FinalAction, item.Id + ": final step uses the intended action");
                var active = run.Scene.Active;
                finals.Add(active.Url);
                switch (item.Id)
                {
                    case "chrome-docs-reference":
                    case "chrome-restore-source":
                        Check(active.Url.Contains('#') && run.Scene.Clipboard == active.Url &&
                            active.Body.Length > 40 && active.Focus == "body", item.Id + ": specific instruction restored/shared");
                        break;
                    case "chrome-download-verify":
                        Check(active.App == "code" && active.Url.StartsWith("/home/student/Downloads/") && active.Url.EndsWith(".csv") &&
                            active.Body == run.Scene.Terminal.ReadFile(active.Url) && active.Body.Split('\n').Length == 4 && active.Find == run.Scene.BrowserResearchNeedle,
                            "Report comes from the simulated download and opens the actual downloaded CSV");
                        break;
                    default:
                        Check(active.Url.Contains("/releases/") && active.SavedBookmarks.Contains(active.Url) &&
                            active.Body.Contains("Связанные материалы"), "Latest release, not archive, restored from bookmarks");
                        break;
                }
            }
            Check(queries.Count == 3 && finals.Count == 3, item.Id + ": three distinct queries and destination artifacts");
        }
        foreach (bool windows in new[] { false, true })
        {
            string id = windows ? "workday-windows-download-handoff" : "workday-download-handoff";
            var run = new LabRun("workday", "sandbox", 1, 0, "EN", [], new Random(5), missionId: id,
                neutralProject: true, environment: windows ? "windows" : "ubuntu", windowsBindings: windows);
            run.Resume();
            for (int i = 0; i < 40 && !run.Finished; i++)
            {
                var task = run.Task;
                int before = run.Solved;
                Complete(run);
                Check(run.Solved == before + 1, id + ": must advance " + task.Id);
            }
            var active = run.Scene.Active;
            Check(run.Finished && active.Url.StartsWith("/home/student/project/") && active.Url.EndsWith(".csv") &&
                !run.Scene.Terminal.Exists("/home/student/Downloads/" + active.Tab.Title) &&
                active.Find == run.Scene.BrowserResearchNeedle && active.Body == run.Scene.Terminal.ReadFile(active.Url),
                id + ": verify the actual CSV from the destination and not the download folder");
        }
        var rotation = new LabRun("chrome", "sandbox", 0, 180, "EN", [],
            new Random(17), () => 10000, missionId: "chrome-docs-reference", neutralProject: true);
        rotation.Resume();
        var seen = new HashSet<string>();
        var expected = NeutralProject.MissionCatalog.Where(m => m.App == "chrome" && m.Level == 0).Select(m => m.Id).ToHashSet();
        for (int i = 0; i < 50 * expected.Count && !seen.SetEquals(expected); i++)
        {
            seen.Add(rotation.MissionId);
            var previousScene = rotation.Scene;
            bool submitting = rotation.Task.Id == "browser-review-submit";
            int previousScore = rotation.Solved;
            Complete(rotation);
            Check(rotation.Solved == previousScore + 1 && !rotation.Finished,
                "Every step must advance without ending the timed Chrome block: " + rotation.Task.Id);
            if (submitting)
                Check(previousScene.TabReviewReceipt() != null,
                    "Dynamic rotation writes the exact current source and control code before moving on");
        }
        Check(seen.Contains("chrome-search-clone") && seen.Contains("chrome-reader") &&
            seen.Contains("chrome-download-verify") && seen.Contains("chrome-project-file-inbox") &&
            seen.Contains("chrome-open-tab-review-basics") && seen.SetEquals(expected), "Research routes and original browser work mix in one rotation");
    }

    private static void TestHeldBackspaceInLiveFields()
    {
        var run = new LabRun("chrome", "sandbox", 0, 0, "EN", [], new Random(11),
            missionId: "chrome-search-clone", neutralProject: true);
        run.Resume();
        Complete(run);
        int score = run.Solved;
        string task = run.Task.Id;
        var field = run.Scene.Active;
        Check(field.Focus == "url", "Search lesson focuses the Chrome omnibox");
        Type(run, "abcdef");
        Chord(run, "Left");
        run.Input("Backspace", true, "");
        run.Input("Backspace", true, "");
        run.Input("Backspace", true, "");
        run.Input("Backspace", false, "");
        Check(field.Input == "abf" && field.Cursor == 2 && !field.Selected,
            "Hold Backspace deletes repeatedly before the Chrome caret without touching the suffix");
        Check(run.Solved == score && run.Task.Id == task,
            "Chrome editing repeats never submit search or claim a goal");
        var reopened = new LabRun("chrome", "sandbox", 0, 0, "EN", [], new Random(11), draft: run.Draft());
        Check(reopened.Scene.Active.Input == "abf" && reopened.Scene.Active.Cursor == 2 &&
            reopened.Solved == score,
            "A draft replays the actual changes from a held Backspace in Chrome");
        Chord(run, "Home");
        run.Input("Delete", true, "");
        run.Input("Delete", true, "");
        run.Input("Delete", false, "");
        Check(field.Input == "f" && field.Cursor == 0,
            "Hold Delete removes forward without moving the Chrome caret");
        Chord(run, "End");
        Chord(run, "Shift+Left");
        run.Input("Backspace", true, "");
        run.Input("Backspace", true, "");
        run.Input("Backspace", false, "");
        Check(field.Input == "" && field.Cursor == 0 && !field.Selected,
            "Repeat after deleting a selection stops at the start of an empty field");
        Chord(run, "Esc");
        Check(field.Focus == "body" && !run.Scene.CanRepeatEditing("Backspace"), "Page body is not an editable field");
        Type(run, "xyz");
        Chord(run, "Ctrl+F");
        Type(run, "needle");
        run.Input("Backspace", true, "");
        run.Input("Backspace", true, "");
        run.Input("Backspace", false, "");
        Check(field.Focus == "find" && field.Input == "need" && field.Cursor == 4,
            "Chrome find bar honors the same repeat behavior");
    }

    private static void TestTerminalEssentialsTimedRotation()
    {
        var run = new LabRun("terminal", "sandbox", 0, 180, "EN", [], new Random(31),
            () => 5000, missionId: "terminal-essentials-locate", neutralProject: true);
        run.Resume();
        Check(run.Scene.Terminal.Cwd == "/home/student/project", "Starter starts inside a real project");
        string first = run.MissionId;
        for (int i = 0; i < 20 && run.MissionId == first; i++)
        {
            Check(!run.Task.Text.Contains(' '), "Starter does not require multiword commands");
            bool home = run.Task.Text == "cd";
            Complete(run);
            if (home) Check(run.Scene.Terminal.Cwd == "/home/student", "cd demonstrably changes directory");
        }
        Check(run.MissionId != first && run.MissionId.StartsWith("terminal-essentials-") &&
            run.Scene.Terminal.Cwd == "/home/student/project", "Timed starter rotates without falling back to complex commands");
    }

    private static void TestOtherShortcutContexts()
    {
        static void Expect(string app, string gesture, string expectedId, Action<LabScene> setup, Func<LabScene, bool> outcome)
        {
            var scene = new LabScene(app, "EN");
            setup(scene);
            var chord = Gesture.Parse(gesture).Chords[0];
            var held = chord.Modifiers.Select(x => x switch {
                "Ctrl" => "RCtrl", "Alt" => "LAlt", "Shift" => "LShift", "Super" => "LSuper", _ => x
            }).Append(chord.Trigger);
            var actual = LabCatalog.Resolve(chord.Trigger, held, scene);
            Check(actual != null && actual.Id == expectedId && scene.Apply(actual.Action) && outcome(scene),
                app + " " + gesture + " must perform " + expectedId);
        }
        Expect("terminal", "Alt+B", "terminal-word-left", s => {s.TerminalInput="cd project"; s.Active.Cursor=10;}, s => s.Active.Cursor==3 && s.TerminalInput=="cd project");
        Expect("terminal", "Alt+F", "terminal-word-right", s => {s.TerminalInput="cd project"; s.Active.Cursor=3;}, s => s.Active.Cursor==10 && s.TerminalInput=="cd project");
        Expect("ubuntu", "Alt+Shift+Tab", "switch-prev", s => {s.Open("chrome"); s.Open("code");}, s => {string before=s.ActiveWindow; s.CommitSwitch(); return !s.Switcher && s.ActiveWindow!=before;});
        Expect("chrome", "Ctrl+-", "zoom-out", s => s.Active.Zoom=100, s => s.Active.Zoom==90);
        Expect("code", "Ctrl+2", "focus-second", s => {s.Apply("new-tab"); s.Apply("split"); s.Apply("focus-editor");}, s => s.Active.Split && s.Active.Group==1);
        Expect("code", "Ctrl+G", "goto-line", s => {}, s => s.Active.Focus=="goto-line");
        Expect("chrome", "Ctrl+G", "find-next", s => {s.Active.Tab.Body="draft text draft"; s.Active.Find="draft"; s.Active.Select(0,5);}, s => s.Active.Start==11 && s.Active.End==16);
        Expect("terminal", "Ctrl+K", "terminal-kill", s => {s.TerminalInput="echo draft"; s.Active.Cursor=5;}, s => s.TerminalInput=="echo " && s.Active.Cursor==5);
        Expect("terminal", "Ctrl+R", "terminal-search", s => {s.TerminalInput="pwd"; s.Text("Enter",""); s.TerminalInput="draft"; s.Active.Cursor=5;}, s => s.Active.Focus=="reverse-search" && s.TerminalInput=="" && s.Text("P","p") && s.TerminalInput=="pwd");
        Expect("chrome", "Ctrl+Shift+B", "bookmarks", s => s.Active.Bookmarks=false, s => s.Active.Bookmarks);
        Expect("terminal", "Ctrl+Shift+C", "terminal-copy", s => {s.TerminalInput="echo draft"; s.Active.Select(5,10);}, s => s.Clipboard=="draft" && s.TerminalInput=="echo draft");
        Expect("code", "Ctrl+Shift+P", "palette", s => {}, s => s.Active.Focus=="palette");
    }

    private static void ReviewCheckoutRepair()
    {
        var run = new LabRun("code", "sandbox", 1, 0, "EN", [], new Random(0), missionId: "code-repair-checkout", neutralProject: true);
        run.Resume();
        string tests = run.Scene.Terminal.ReadFile(LabScene.BlockRepairRoot + "/test_checkout.py");
        int reviews = 0;
        for (int i = 0; i < 40 && !run.Finished; i++)
        {
            var task = run.Task;
            int before = run.Solved;
            if (task.Action == "python-edit-write")
            {
                Type(run, task.Text.Substring(0, task.Text.Length - 1));
                Check(run.Solved == before, "Partial text cannot earn the calibrated editor repair step");
                Type(run, task.Text[^1..]);
            }
            else Complete(run);
            Check(run.Solved == before + 1, "Checkout repair credits exactly one step: " + task.Id);
            if (task.Id == "changes")
            {
                ++reviews;
                using var snapshot = JsonDocument.Parse(JsonSerializer.Serialize(run.Scene.Snapshot(),
                    new JsonSerializerOptions(JsonSerializerDefaults.Web)));
                var active = snapshot.RootElement.GetProperty("windows").EnumerateArray().Single(w => w.GetProperty("active").GetBoolean());
                var source = active.GetProperty("sourceControl");
                var changes = source.GetProperty("changes").EnumerateArray().ToArray();
                Check(changes.Length == 1 && changes[0].GetProperty("path").GetString() == "checkout.py" &&
                    changes[0].GetProperty("state").GetString() == "M", "Source Control marks only the locally saved file as modified");
                var diff = changes[0].GetProperty("diff").EnumerateArray().Select(line => line.GetString()).ToArray();
                Check(diff.Any(line => line.StartsWith("- ")) && diff.Any(line => line.StartsWith("+ ")),
                    "Source Control shows real before/after code, not only the name");
                var rows = changes[0].GetProperty("rows").EnumerateArray().ToArray();
                Check(source.GetProperty("selected").GetInt32() == 0 &&
                    rows.Any(row => row.GetProperty("changed").GetBoolean()) &&
                    rows.Any(row => !row.GetProperty("changed").GetBoolean() &&
                        row.GetProperty("before").GetProperty("text").GetString() ==
                        row.GetProperty("after").GetProperty("text").GetString()),
                    "Source Control selects the changed file and aligns true unchanged context");
            }
        }
        Check(run.Finished && run.Solved >= 30 && reviews == 2 && run.Errors == 0, "Complete the full practical editor repair exercise");
        Check(run.Scene.Terminal.ReadFile(LabScene.BlockRepairPath) == LabScene.RepairedCheckout &&
            tests == run.Scene.Terminal.ReadFile(LabScene.BlockRepairRoot + "/test_checkout.py"),
            "Exact runnable function is saved; unrelated test remains unchanged");
        Check(run.Scene.Active.Url == LabScene.BlockRepairRoot + "/" + LabScene.CheckoutReport &&
            run.Scene.Active.Body == LabScene.CheckoutOutput,
            "Terminal ran both checks, persisted the redirected output, and last opens that exact receipt");
    }

    private static void ReviewPaletteArrows()
    {
        var scene = new LabScene("code", "EN", neutralProject: true);
        scene.PrepareCase(0, "code");
        Check(scene.Apply("palette"), "Open ordinary palette");
        Check(LabCatalog.Resolve("Up", ["Up"], scene)?.Action == "palette-prev", "Physical Up resolves to previous palette command");
        Check(scene.Apply("palette-prev") && scene.Active.OptionIndex == scene.Entries(scene.Active).Length - 1 &&
            scene.Apply("palette-next") && scene.Active.OptionIndex == 0, "Arrow pair moves selection only");
        Check(scene.Active.Focus == "palette" && !scene.Active.Split, "Arrow keys do not execute any action");
        scene.PrepareNotebookCourse(0);
        Check(scene.Apply("palette") && scene.Text("J","J"), "Open filtered notebook palette");
        Check(scene.Apply("palette-prev") && scene.Active.Focus == "palette", "Notebook-specific list handles backward motion without executing");
    }

    private static void TestExplicitLiveTransitions()
    {
        double now = 0;
        static void ReachBoundary(LabRun run)
        {
            run.Resume();
            for (int step = 0; step < 120 && !run.TransitionPending && !run.Finished; step++)
            {
                int before = run.Solved;
                Complete(run);
                Check(run.Solved > before, "Complete a transition step: " + run.Task.Id);
            }
            Check(run.TransitionPending && run.Paused && !run.Finished, "Finished scene waits for acknowledgement");
        }
        LabRun Course(LiveDraft draft = null) => new("chrome", "sandbox", 0, 180, "EN", [], new Random(3), () => now,
            routeKind: LiveRoutePolicy.Course, draft: draft, explicitTransitions: true);
        var course = Course();
        string first = course.MissionId;
        var original = course.Scene;
        ReachBoundary(course);
        Check(course.ScenarioCompletedGoals == course.ScenarioLength && course.MissionId == first &&
            ReferenceEquals(original, course.Scene), "Last visible scene and completed mission are retained");
        int seconds = course.Seconds, solved = course.Solved;
        now += 200000;
        course.Resume(); Chord(course, "Enter");
        Check(course.TransitionPending && course.Paused && course.Seconds == seconds && course.Solved == solved,
            "Polling, resume and repeated keys cannot consume time or the next mission");
        var restored = Course(course.Draft());
        Check(restored.TransitionPending && restored.Paused && restored.Solved == course.Solved && restored.MissionId == first &&
            restored.Scene.Active.Url == course.Scene.Active.Url && restored.Scene.Active.Focus == course.Scene.Active.Focus &&
            restored.Scene.Active.Tabs.Select(t => t.Url).SequenceEqual(course.Scene.Active.Tabs.Select(t => t.Url)),
            "Checkpoint reopens on the same completed scene");
        Check(restored.AdvanceScene() && restored.Paused && !restored.TransitionPending && restored.MissionId != first &&
            restored.ScenarioCompletedGoals == 0 && !restored.AdvanceScene(), "One acknowledgement prepares exactly one new mission");
        now += 12000;
        Check(restored.Seconds == seconds, "New scene waits for fresh keyboard capture");
        restored.Resume(); now += 1000;
        Check(restored.Seconds == seconds + 1, "Reacquired lesson resumes active time");
        var circle = new LabRun("workday", "drill", 0, 0, "EN", [], new Random(1), routeKind: "circle",
            circle: new PersonalCircle(new StudioProfile { CircleWindowsLevel = 0, CircleChromeLevel = -1, CircleCodeLevel = -1 }),
            environment: "windows", explicitTransitions: true);
        ReachBoundary(circle);
        Check(circle.CircleCompleted == 1 && circle.PendingCircleWins.Windows == 1 &&
            circle.FinishedCircleAttempts == circle.Attempts.Count, "Circle already credited at the boundary");
        Check(circle.AdvanceScene() && circle.CircleCompleted == 1 && circle.PendingCircleWins.Windows == 1,
            "Advancing cannot credit the previous episode twice");
        var capped = new LabRun("chrome", "drill", 0, 0, "EN", [], new Random(3), routeKind: LiveRoutePolicy.Course,
            actionLimit: course.ScenarioLength, explicitTransitions: true);
        var cappedScene = capped.Scene;
        capped.Resume();
        for (int i = 0; i < course.ScenarioLength; i++) Complete(capped);
        Check(capped.Finished && !capped.TransitionPending && ReferenceEquals(cappedScene, capped.Scene),
            "A final action limit keeps its scene and presents only its result");
    }

    private static void TestEditorChoicesAndTerminalSessions()
    {
        for (int cycle = 0; cycle < 10; cycle++)
        {
            var scene = new LabScene("code", "EN");
            var w = scene.Active;
            bool Palette(string query)
            {
                if (!scene.Apply("palette")) return false;
                if (query.Length > 0) scene.Text("Text", query);
                return scene.Apply("palette-choose");
            }
            Check(scene.Apply("palette") && scene.Entries(w).Length >= 14, "Multiple real categories in ordinary command palette");
            scene.Text("Text", "zzzzzz");
            Check(scene.Entries(w).Length == 0 && !scene.Apply("palette-choose") && w.Focus == "palette", "Empty query results stay empty on Enter");
            Check(Palette("show all editors") && scene.Entries(w).Length == w.Tabs.Count, "Editor picker contains precisely open editors");
            string second = w.Tabs[^1].Url;
            w.OptionIndex = w.Tabs.Count - 1;
            Check(scene.Apply("quick-choose") && w.Url == second && w.Focus == "body", "Editor picker opens actual selected tab");
            Check(Palette("Terminal: Create") && w.TerminalTabs.Count == 1, "Create first real terminal");
            string first = w.ActiveTerminalId;
            scene.Text("Text", "pwd"); scene.Text("Enter", ""); scene.Text("Text", "first draft");
            Check(scene.EditorTerminalAction("new", "") && w.TerminalTabs.Count == 2 &&
                w.ShellInput == "" && scene.Terminal.History.Length == 0, "Second shell starts with independent input and scrollback");
            string other = w.ActiveTerminalId;
            scene.Text("Text", "second draft");
            Check(!scene.EditorTerminalAction("select", "deleted-id") && w.ActiveTerminalId == other, "Stale id cannot select another shell");
            Check(Palette("switch active terminal") && scene.Entries(w).Length == 2 && scene.Apply("quick-choose") &&
                w.ActiveTerminalId == first && w.ShellInput == "first draft" && scene.Terminal.History.Length > 0,
                "Switching restores actual draft, command transcript and stable identity");
            var clone = scene.Clone();
            Check(clone.EditorTerminalAction("kill", other) && clone.Active.TerminalTabs.Count == 1 && w.TerminalTabs.Count == 2,
                "Trial mutations preserve original terminals");
            Check(scene.EditorTerminalAction("kill", first) && w.ActiveTerminalId == other && w.ShellInput == "second draft" &&
                w.TerminalNotice.Contains("bash"), "Closing active session selects neighbor and names removed shell");
            Check(Palette("Maximized Panel") && w.PanelMaximized, "Maximize an open terminal panel");
            Check(Palette("Kill All") && w.TerminalTabs.Count == 0 && !w.Panel && !w.PanelMaximized && w.Focus == "body" &&
                w.TerminalNotice.Contains("(2)"), "Kill All closes remaining shell and returns focus to editor");
            Check(Palette("Create New Terminal") && w.ActiveTerminalId != first && w.ActiveTerminalId != other, "New shell never reuses an old ID");
            Check(scene.Apply("overview") && scene.Text("Text", "visual studio") && scene.Text("Enter", "") && !scene.Overview &&
                scene.Active.App == "code", "Overview lists, filters and launches a matching real app");
        }
    }

    private static void TestRecordedNavigation()
    {
        static LabRun Start(int? seed, bool examMode = false)
        {
            var run = new LabRun("code", "sandbox", 0, 60, "EN", [], seed.HasValue ? new Random(seed.Value) : null, actionLimit: 1,
                routeKind: LiveRoutePolicy.RecordedLoop, missionId: LiveCourse.RecordedNavigation, nativeEnglishInput: true,
                neutralProject: true, windowsBindings: true, explicitTransitions: true, examMode: examMode) { PhysicalHands = true, RightAltAvailable = true };
            run.Resume();
            return run;
        }
        static void GestureFor(LabRun run, string keys)
        {
            foreach (var chord in run.PracticeGesture(Gesture.Parse(keys)).Chords)
                Chord(run, chord.Label);
        }
        static LabEntry Selected(LabRun run) => run.Scene.Entries(run.Scene.Active).ElementAtOrDefault(run.Scene.Active.OptionIndex);
        (string Output, string Order) CompleteLap(LabRun run, bool resumeChord = false, bool filterFolder = false)
        {
            int lap = run.RecordedLaps;
            Check(run.ScenarioStep == 1 && run.Scene.Active.Url == "welcome", "A new lap begins at the editor Welcome screen");
            var actions = new List<string>();
            string main = null;
            string output = null;
            string definitionCaller = null;
            int callSite = 0;
            string windowId = run.Scene.Active.Id;
            string newFile = null, createdTab = null;
            (string Id, string Body, int Caret, int Anchor) leftSource = default;
            for (int step = 0; step < 70 && run.RecordedLaps == lap; step++)
            {
                var task = run.Task;
                string id = task.Id;
                int solved = run.Solved;
                var scene = run.Scene;
                var window = scene.Active;
                string priorUrl = window.Url;
                string[] history = scene.Terminal.History;
                actions.Add(id == "palette-choose" ? id + ":" + task.Text : id);
                if (id == "circle-folder-picker" && resumeChord)
                {
                    var gesture = run.PracticeGesture(Gesture.Parse(task.Keys));
                    Check(gesture.Chords.Length == 2, "Open Folder teaches the two-step VS Code key sequence");
                    Chord(run, gesture.Chords[0].Label);
                    Check(run.Solved == solved && window.Url == "welcome", "The prefix cannot open or credit a folder");
                    run.Pause();
                    run.Resume();
                    Chord(run, gesture.Chords[1].Label);
                    Check(run.Solved == solved && window.Url == "welcome", "Pausing clears a partially entered key sequence");
                }
                if (id == "circle-folder-open")
                {
                    int count = scene.Entries(window).Length;
                    Check(count >= 2, "The folder chooser has plausible alternatives");
                    if (resumeChord)
                    {
                        GestureFor(run, "Esc");
                        Check(run.Solved == solved && !run.Paused && run.Task.Id == id && window.Url == "welcome" && window.Focus == "body",
                            "Escape cancels the folder chooser and leaves the exact selection step ready to retry");
                        GestureFor(run, "Ctrl+K → Ctrl+O");
                        Check(run.Solved == solved && run.Task.Id == id && window.Focus == "quick-open" && scene.Entries(window).Length == count,
                            "Reopening a canceled chooser preserves the selected route and awards no duplicate credit");
                        if (Selected(run)?.Title == task.Text) GestureFor(run, "Down");
                        GestureFor(run, task.Keys);
                        Check(run.Solved == solved && run.Task.Id == id && window.Url == "welcome", "A different folder cannot pass or leave the chooser");
                    }
                    if (filterFolder) Type(run, task.Text);
                    else for (int i = 0; i < count && Selected(run)?.Title != task.Text; i++) GestureFor(run, "Down");
                    Check(Selected(run)?.Title == task.Text, "The requested folder is selectable from the displayed list");
                }
                if (id == "circle-project-open")
                {
                    for (int i = 0; i < scene.Entries(window).Length && !scene.RequestedRecentSelected; i++) GestureFor(run, "Down");
                    Check(scene.RequestedRecentSelected, "A recent project opens only after its entry is selected");
                }
                if (id == "code-definition")
                {
                    definitionCaller = priorUrl;
                    callSite = window.Cursor;
                }
                if (id == "split") leftSource = (window.Tab.Id, window.Body, window.Cursor, window.Anchor);
                if (id == "file-next" && scene.IsCircleFileFolderSelection(task))
                {
                    for (int i = 0; i < scene.Entries(window).Length && run.Solved == solved; i++)
                        GestureFor(run, resumeChord ? "Up" : "Down");
                }
                else
                {
                    if (id == "palette-choose" || task.Keys.Length == 0) Type(run, task.Text);
                    if (scene.IsCircleNewFileCommand(task))
                    {
                        var wrongFolder = scene.Clone();
                        wrongFolder.Active.Item = window.Item == 0 ? 1 : 0;
                        Check(!wrongFolder.Apply("palette-choose") && wrongFolder.Active.CircleNewFilePath == null &&
                            wrongFolder.Active.Focus == "palette", "The New File command rejects another Explorer location");
                    }
                    if (window.CircleNewFilePath != null && id == "file-name-commit")
                    {
                        newFile = window.CircleNewFilePath;
                        var wrongName = scene.Clone();
                        wrongName.Active.Input = "incorrect.py";
                        Check(!wrongName.Apply("file-name-commit") && wrongName.Terminal.ReadFile(newFile) == null &&
                            wrongName.Terminal.ReadFile(newFile.Substring(0, newFile.LastIndexOf('/')) + "/incorrect.py") == null &&
                            wrongName.Active.Focus == "file-name", "An incorrect name cannot create a file or dismiss the field");
                    }
                    GestureFor(run, task.Keys.Length == 0 ? "Enter" : task.Keys);
                }
                Check(run.Solved == solved + 1, "Recorded action credited: " + id + " — " + run.Status);
                if (id is "circle-folder-open" or "circle-project-open")
                {
                    if (main != null) Check(window.Url == main, "The same project is reopened during this lap");
                    main = window.Url;
                    Check(main.EndsWith("/main.py", StringComparison.Ordinal) && window.Body.Length > 0, "The opened project supplies a runnable Python file");
                }
                if (id == "circle-run")
                {
                    var transcript = scene.Terminal.History;
                    output = transcript.LastOrDefault();
                    Check(priorUrl.EndsWith("/main.py", StringComparison.Ordinal) && window.Panel && window.Focus == "terminal" &&
                        transcript.Except(history).Any(line => line.Contains("python") && line.Contains("main.py")) &&
                        output is "3" or "4" or "6", "Running the prepared source writes its calculated result to the terminal");
                }
                if (id == "split")
                    Check(window.Split && window.Group == 1 && window.OtherTab == leftSource.Id, "Split creates a right group and leaves the left source open");
                if (id == "sidebar") Check(!window.Sidebar && window.Focus == "body", "The left Explorer hides without changing editors");
                if (id == "explorer") Check(window.Sidebar && window.Focus == "explorer", "The left Explorer reopens and receives focus");
                if (id == "file-name-commit")
                {
                    createdTab = window.Tab.Id;
                    Check(window.Id == windowId && window.Split && window.Group == 1 && window.OtherTab == leftSource.Id &&
                        window.Url == newFile && scene.Terminal.ReadFile(newFile) == "",
                        "An empty file is created inside the requested subfolder and opens in the right editor");
                }
                if (id == "focus-editor")
                    Check(window.Split && window.Group == 0 && window.OtherTab == createdTab &&
                        (window.Tab.Id, window.Body, window.Cursor, window.Anchor) == leftSource,
                        "Ctrl+1 restores the exact source editor while keeping the new file open");
                if (id == "focus-second")
                    Check(window.Split && window.Group == 1 && window.OtherTab == leftSource.Id && window.Tab.Id == createdTab,
                        "Ctrl+2 focuses the existing new file on the right");
                if (id == "close-tab" && priorUrl == newFile)
                    Check(!window.Split && window.Group == 0 && window.OtherTab == null &&
                        (window.Tab.Id, window.Body, window.Cursor, window.Anchor) == leftSource &&
                        !window.Tabs.Any(tab => tab.Id == createdTab) && scene.Terminal.ReadFile(newFile) == "",
                        "Closing the right group preserves both the original source editor and the new file");
                if (id == "code-definition") Check(window.Url != definitionCaller && window.Body.Length > 0, "Definition opens real source");
                if (id == "code-back") Check(window.Url == definitionCaller && window.Cursor == callSite, "Back restores the exact call site");
                if (id == "recorded-secondary-sidebar") Check(window.Sidebar, "The secondary sidebar leaves the Explorer unchanged");
                if (id == "palette-choose" && task.Text.Contains("Maximized"))
                    Check(window.PanelMaximized && window.Focus == "terminal" && window.TerminalSessions.Count > 0, "The terminal panel really maximizes");
                if (id == "palette-choose" && task.Text.Contains("Kill All"))
                    Check(!window.Panel && !window.PanelMaximized && window.TerminalSessions.Count == 0 && window.Focus == "body", "Kill All returns to the editor");
                if (id == "circle-folder-close")
                    Check(window.Url == "welcome" && window.Tabs.Count == 1 && !window.Panel && window.TerminalSessions.Count == 0,
                        "Closing the folder returns to Welcome and clears its tabs and terminals");
            }
            Check(createdTab != null && new[] { "circle-folder-picker", "circle-folder-open", "circle-folder-close", "circle-run", "split", "focus-editor", "focus-second",
                "sidebar", "explorer", "file-next", "file-name-commit",
                "new-file", "next-tab", "close-tab", "code-definition", "code-back", "recorded-secondary-sidebar", "palette", "panel" }
                .All(actions.Contains), "Each lap covers opening a real folder, running code, using Explorer and creating a file");
            Check(run.RecordedLaps == lap + 1 && run.Finished == run.ExamMode && run.MissionId == LiveCourse.RecordedNavigation &&
                run.TimeLimit == 0 && run.ActionLimit == 0 && !run.HasDraft && run.Scene.Active.Url == "welcome",
                "A lap ends back at Welcome and regular practice continues without a timer");
            if (run.ExamMode) Check(run.ExamPassed && run.ExamHintsUsed == 0, "A complete recorded lap can pass as a hint-free exam");
            return (output, string.Join(" ", actions));
        }

        var first = Start(4);
        var reference = CompleteLap(first, resumeChord: true);
        Check(CompleteLap(Start(4)) == reference, "An explicit seed reproduces the same program and route");
        Check(CompleteLap(Start(4, examMode: true)) == reference, "The recorded exam performs the exact same scene transitions as practice");
        Check(CompleteLap(Start(3), filterFolder: true) == CompleteLap(Start(3)),
            "Filtering for the project and selecting it with arrows both support the same recorded lap");
        var starts = Enumerable.Range(0, 6).Select(seed => CompleteLap(Start(seed))).ToArray();
        Check(starts.Select(lap => lap.Output).Distinct().Count() > 1 && starts.Select(lap => lap.Order).Distinct().Count() > 1,
            "Different seeds vary both runnable input and order");
        Check(Enumerable.Range(0, 6).Select(_ => CompleteLap(Start(null)).Order).Distinct().Count() > 1,
            "Normal launches vary the order without specifying a seed");
        var another = CompleteLap(first);
        Check(another != reference, "Successive laps vary inside one run as well");
        first.Stop();
        Check(first.SessionRecord().Completed && JsonSerializer.SerializeToElement(first.Result([]), Program.Json)
            .GetProperty("recordedLaps").GetInt32() == 2, "Explicit finish reports completed laps");
    }

    private static void TestExamBrowserAlternatives()
    {
        static LabRun At(string app, string task)
        {
            var run = new LabRun(app, "drill", 0, 0, "EN", [], new Random(3), routeKind: "exam")
                { PhysicalHands = true, RightAltAvailable = true };
            run.Resume();
            while (!run.Finished && run.Task.Id != task)
                Chord(run, run.PracticeGesture(Gesture.Parse(run.Task.Keys)).Label);
            Check(!run.Finished, "Question exists: " + task);
            return run;
        }
        foreach (var (id, keys) in new[] { ("url", "F6"), ("url", "RAlt+D"), ("find", "F3"),
            ("close-tab", "RCtrl+F4"), ("next-tab", "LCtrl+PageDown") })
        {
            var run = At("chrome", id);
            var scene = run.Scene;
            string before = LiveCourse.Evidence(run.Task, scene);
            var task = run.Task;
            int solved = run.Solved;
            Chord(run, keys);
            Check(run.Solved == solved + 1 && LiveCourse.Evidence(task, scene) != before, "Browser equivalent: " + keys);
        }
        var sameHand = At("chrome", "close-tab");
        Chord(sameHand, "LCtrl+F4");
        Check(sameHand.Errors == 1, "Close-tab alternative checks the hand used for F4");
        var otherApp = At("code", "find");
        Chord(otherApp, "F3");
        Check(otherApp.Errors == 1, "Browser find alternative is scoped to Chrome");
        var otherFocus = At("chrome", "url");
        otherFocus.Scene.Apply("find");
        Chord(otherFocus, "F6");
        Check(otherFocus.Errors == 1, "F6 only selects the address from the page surface");
    }

    private static void TestLiveClockStartsWithInput()
    {
        foreach (var route in new[] { "course", "exam", "circle" })
        {
            double now = 0;
            var run = new LabRun(route == "circle" ? "workday" : "chrome", "drill", 0, 10, "EN", [], new Random(4),
                () => now, routeKind: route, environment: route == "circle" ? "windows" : "ubuntu",
                circle: route == "circle" ? new PersonalCircle(new StudioProfile()) : null);
            run.Resume();
            run.Input("A", false, "");
            Chord(run, "CapsLock");
            run.Hint();
            run.ApplyNativeLayout("RU", true);
            now = 25000;
            Check(run.WaitingForInput && run.Seconds == 0 && !run.Finished, "Reading never starts " + route);
            run.Pause();
            now += 30000;
            run.Resume();
            now += 30000;
            Check(run.WaitingForInput && run.Seconds == 0, "Pause and resume before input remain armed");
            run.Input("LCtrl", true, "");
            Check(run.WaitingForInput, "A modifier prefix does not start " + route);
            now += 2500;
            run.Input("A", true, "");
            run.Input("A", false, ""); run.Input("LCtrl", false, "");
            Check(run.Seconds == 0 && run.WaitingForInput && run.Solved + run.Errors <= 1,
                "A failed first chord leaves the clock armed");
            Chord(run, run.PracticeGesture(Gesture.Parse(run.Task.Keys)).Label);
            Check(!run.WaitingForInput && run.Solved > 0, "A verified action starts " + route);
            now += 2500;
            Check(run.Seconds == 2, "Only active time after the first success counts");
            run.Pause();
            now += 12000;
            run.Resume();
            now += 1000;
            Check(run.Seconds == 3, "Started activity keeps its clock across pause");
            if (route == "course")
            {
                now += 7000;
                Check(run.Finished && run.Seconds == 10, "Budget measured from the first valid action");
            }
        }
        double time = 0;
        var exam = new LabRun("chrome", "drill", 0, 0, "EN", [], clock: () => time, routeKind: "exam");
        exam.Resume();
        Chord(exam, "Esc");
        time = 75000;
        Check(exam.WaitingForInput && exam.Seconds == 0, "Pause key excluded from exam timing");
        exam.Input("F7", true, "");
        time += 1500;
        exam.Input("F7", false, "");
        Check(exam.WaitingForInput && exam.Errors == 1 && exam.Seconds == 0, "First wrong answer does not start timing");
        Chord(exam, exam.PracticeGesture(Gesture.Parse(exam.Task.Keys)).Label);
        time += 1500;
        Check(!exam.WaitingForInput && exam.Solved == 1 && exam.Seconds == 1, "First correct exam action starts timing");

        LabRun Terminal(LiveDraft saved = null) => new LabRun("terminal", "drill", 1, 10, "EN", [],
            new Random(3), () => time, missionId: "terminal-access", draft: saved);
        var waiting = Terminal(); waiting.Resume();
        time += 15000;
        waiting.Pause();
        var reopened = Terminal(waiting.Draft()); reopened.Resume(); time += 15000;
        Check(reopened.WaitingForInput && reopened.Remaining == 10, "Unstarted checkpoint still waits");
        Type(reopened, "x"); time += 1500; reopened.Pause();
        var legacy = reopened.Draft(); legacy.Progress.ClockStarted = false;
        var idleRestored = Terminal(legacy); idleRestored.Resume();
        Check(idleRestored.WaitingForInput && idleRestored.Seconds == 0, "An errors-only checkpoint still waits for success");
        legacy.Progress.ActiveMilliseconds = 1500;
        var continued = Terminal(legacy); continued.Resume(); time += 500;
        Check(!continued.WaitingForInput && continued.Seconds == 2, "Old active checkpoint keeps elapsed and resumes immediately");
    }

    private static void TestLiveExams()
    {
        foreach (string environment in new[] { "ubuntu", "windows" })
        foreach (string app in LabCatalog.VisibleApps(environment))
        for (int level = 0; level <= 2; level++)
        {
            var liveSets = new HashSet<string>();
            for (int variant = -1; variant < 3; variant++)
            {
                var run = new LabRun(app, "drill", level, 30, "RU", [], variant < 0 ? new Random(41) : Random.Shared,
                    environment: environment, routeKind: "exam", actionLimit: 1, softFinish: true, adaptiveGuide: true,
                    neutralProject: true, explicitTransitions: true) { PhysicalHands = true, RightAltAvailable = true };
                Check(run.Paused && run.IsExam && !run.ShowGuide && !run.HasDraft && !run.CanSimulateWindowSwitch, "Exam admission");
                run.Hint();
                Check(!run.ShowGuide && !run.HintVisible && !run.AdaptiveGuide && run.ActionLimit == 0 && run.TimeLimit == 0, "Exam rules");
                run.Resume();
                var questions = new HashSet<string>();
                for (int i = 0; i < LiveExam.Total; i++)
                {
                    string id = run.Task.Id;
                    Check(questions.Add(run.ExamContext + "/" + id), "No matching objectives inside an exam");
                    Check(!run.Finished && run.ScenarioStep == i + 1 && run.ScenarioLength == LiveExam.Total, "Exam progress " + id);
                    Chord(run, run.PracticeGesture(Gesture.Parse(run.Task.Keys)).Label);
                    Check(run.Solved == i + 1 && run.Errors == 0, $"Exam answer {environment}/{app}/{level}/{id}");
                }
                Check(run.Finished && run.SessionRecord().Completed && run.SessionRecord().Mode == "exam", "Final exam record");
                var result = JsonSerializer.SerializeToElement(run.Result([]));
                Check(result.GetProperty("examPassed").GetBoolean(), "Perfect exam passes");
                if (variant >= 0)
                    Check(liveSets.Add(string.Join(",", questions.Order())), $"Distinct exam sets for {environment}/{app}/{level}");
            }
        }
        var failed = new LabRun("chrome", "drill", 0, 0, "EN", [], routeKind: "exam");
        failed.Resume();
        failed.Input("LCtrl", true, "");
        failed.Pause();
        failed.Resume();
        failed.Input("LCtrl", false, "");
        Check(failed.Solved + failed.Errors == 0, "Pause discards a partial exam gesture");
        for (int hints = 0; hints < ExamHintBudget.HintLimit; hints++)
        {
            string question = failed.Task.Id;
            for (int i = 0; i < ExamHintBudget.AttemptsPerHint; i++)
            {
                int errors = failed.Errors;
                failed.Input("F7", true, ""); failed.Input("F7", true, "");
                Check(failed.Errors == errors, "Autorepeat never submits an extra answer");
                failed.Input("F7", false, "");
                Check(failed.Task.Id == question && failed.ExamHintsUsed == hints + (i == 2 ? 1 : 0),
                    "A mistake stays on the current question and a hint opens on the third answer");
            }
            if (hints + 1 < ExamHintBudget.HintLimit)
            {
                Check(failed.ExamHintKeys.Length > 0 && !failed.Finished, "Hint remains available for this question");
                Chord(failed, "F7");
                Check(failed.ExamHintsUsed == hints + 1, "Repeated mistakes do not pay twice for the same hint");
                Chord(failed, failed.Task.Keys);
                Check(failed.ExamHintKeys.Length == 0 && failed.ExamStepErrors == 0, "Next question starts with a fresh count");
            }
        }
        Check(failed.Finished && failed.ExamFailed && failed.Solved == 2 &&
            !JsonSerializer.SerializeToElement(failed.Result([])).GetProperty("examPassed").GetBoolean(), "Failed exam ends");
        failed.Resume();
        Chord(failed, failed.Task.Keys);
        Check(failed.Paused && failed.Solved == 2, "A failed exam can only be restarted");
    }

    private static void TestReferenceFilesRemainIndependent()
    {
        foreach (bool windows in new[] { false, true })
        for (int lesson = 0; lesson < 10; lesson++)
        for (int material = 0; material < FieldCatalog.MaterialCount; material++)
        {
            var plan = FieldCatalog.Create(windows ? "windows" : "ubuntu", lesson, windows,
                new Random(819 + lesson), 527, material);
            foreach (var page in plan.Pages.Skip(1))
            {
                var files = page.Rows;
                var names = files.Select(row => row[0]).ToArray();
                var note = files.SingleOrDefault(r => !r[0].Any(char.IsDigit));
                Check(note != null && !plan.Goals.Any(g => g.Row == note || g.Batch?.Contains(note) == true),
                    "A reference document is distinct from the transfer target");
                Check(names.SequenceEqual(names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase)),
                    "Folder is sorted with no colliding names");
                Check(files.All(row => row.Length == 3 && DateTime.TryParseExact(row[1], "yyyy-MM-dd HH:mm",
                        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _) &&
                        int.TryParse(row[2].Split(' ')[0], out int kb) && kb > 0),
                    "File sizes and dates are usable for comparison");
            }
        }
    }

    private static void TestFileTransferNameCollisionIsAtomic()
    {
        foreach (bool windows in new[] { false, true })
        foreach (bool move in new[] { false, true })
        foreach (bool caseOnly in new[] { false, true })
        {
            string kind = windows ? "windows" : "ubuntu";
            string root = windows ? @"C:\Users\Student\" : "/home/student/";
            var desk = new FieldPage("Handoff", root + "Handoff", kind, "Handoff", "Name", "Modified", "Size");
            var source = new FieldPage("Source", root + "Source", kind, "Source", "Name", "Modified", "Size");
            var first = source.Add("other.txt", "2026-11-18 17:00", "22 КБ");
            var second = source.Add("proof.txt", "2026-11-18 17:00", "23 КБ");
            var conflict = desk.Add(caseOnly ? "Proof.txt" : "proof.txt", "2026-11-17 16:00", "12 КБ");
            var plan = new FieldPlan("Folder", "Transfer two files", "Ctrl+V", desk, "Delivered") { Skill = "Transfer" };
            plan.Pages.Add(source);
            plan.Stage("Transfer");
            plan.Step(move ? FieldOp.Move : FieldOp.Copy, source, "Transfer both files", "Transfer", "Done", first, 2);
            plan.Stage("Review");
            plan.Step(FieldOp.Rename, desk, "Rename copied file", "Rename", "Done", first, value:"final.txt");
            var entry = new FieldEntry(kind, 0, new($"field-{kind}-02", "Folder", "Transfer", "Ctrl+V", 2), plan.Skill);
            var board = new FieldBoard(entry, windows, plan);
            long now = 0;
            void Tap(params string[] keys)
            {
                foreach (string key in keys) board.Key(key, true, false, ++now);
                foreach (string key in keys.Reverse()) board.Key(key, false, false, ++now);
            }
            Tap("LAlt", "2");
            Tap("LCtrl", "A");
            Tap("LCtrl", move ? "X" : "C");
            Tap("LAlt", "1");
            Tap("LCtrl", "V");
            if (windows || !caseOnly)
            {
                Check(board.Sample.Solved == 0 && board.Sample.Errors == 0, "A collision does not accept a file batch or blame the learner");
                Check(desk.StoredRows.SequenceEqual(new[] { conflict }) && source.StoredRows.SequenceEqual(new[] { first, second }),
                    "A conflict on the second file must leave the entire batch in place");
                Tap("LCtrl", "Z");
                Check(board.Sample.Solved == 0 && desk.StoredRows.SequenceEqual(new[] { conflict }), "Nothing was committed to undo");
            }
            else
            {
                Check(board.Sample.Solved == 1 && desk.StoredRows.Count == 3 && desk.StoredRows.Contains(conflict),
                    "POSIX distinguishes the two filename cases");
            }
        }
    }

    private static void Main()
    {
        LiveScheduleChecks.Run();
        TestExplicitLiveTransitions();
        TestEditorChoicesAndTerminalSessions();
        TestRecordedNavigation();
        TestLiveClockStartsWithInput();
        TestLiveExams();
        TestExamBrowserAlternatives();
        ReviewCheckoutRepair();
        ReviewPaletteArrows();
        TestTerminalEssentialsTimedRotation();
        TestOtherShortcutContexts();
        TestKeypadNavigation();
        TestBrowserSearchClone();
        TestBrowserResearchRotation();
        TestHeldBackspaceInLiveFields();
        TestReferenceFilesRemainIndependent();
        TestFileTransferNameCollisionIsAtomic();
        TestCommandReviewWeighting();
        TestNativeEnglishTextAndRouteProgress();
        foreach (string app in LabCatalog.Apps)
        foreach (int level in new[] { 0, 1, 2 })
        {
            var courses = LiveCourse.Missions.Where(m => m.App == app && m.Level == level).ToList();
            int expectedCourses = app == "windows" ? 0 : app == "workday" ? (level == 0 ? 2 : 1) : 4;
            Check(courses.Count(course => !course.Curated) == expectedCourses, "Course count: " + app);
            if (app == "windows")
                Check(courses.Any(course => course.Id == "windows-desktop-" + level) &&
                    courses.Any(course => course.Id == "windows-desktop-return-" + level) &&
                    courses.All(course => course.Curated), "Windows original curated routes remain available: " + level);
            foreach (var course in courses)
            foreach (int variant in Enumerable.Range(0, 3))
            foreach (string layout in new[] { "RU", "EN" })
            {
                var initial = new LabScene(app == "workday" ? "ubuntu" : app, layout);
                initial.PrepareCase(variant, app);
                var route = LiveCourse.Compile(course, initial);
                Check(route.Count >= (course.Curated ? 1 : 20), course.Id + ": minimum route length");
                if (!course.Curated)
                {
                    Check(route.Select(step => step.Task.Id).Distinct().Count() >= 8, course.Id + ": distinct actions");
                    Check(route.Select(step => step.Phase).Distinct().Count() >= 3, course.Id + ": meaningful phases");
                }
                else Check(course.FinishAfterRoute, course.Id + ": standalone ends at its last result");
            }
        }
        var reportRun = new LabRun("workday", "sandbox", 0, 0, "EN", [], new Random(3), missionId: "workday-report");
        reportRun.Resume();
        const string verifyId = "command/head -n 2 spectrum-report.txt";
        for (int i = 0; i < 50 && reportRun.Task.Id != verifyId; i++) Complete(reportRun);
        Check(reportRun.Task.Id == verifyId && reportRun.ReportArtifact == null, "Earlier steps do not award report evidence");
        var report = reportRun.Scene.ReadReportArtifact();
        Check(report.Content.Split('\n').Length > 3 && !report.DownloadStillPresent, "Delivery creates a multiline report only in the project");
        var lines = report.Content.Split('\n');
        lines[2] = "quietly corrupted outside the terminal preview";
        reportRun.Scene.Terminal.StoreFile(report.Path, string.Join("\n", lines));
        int reportScore = reportRun.Solved;
        Complete(reportRun);
        Check(reportRun.Scene.Terminal.LastSuccess && reportRun.Scene.Terminal.LastOutput.SequenceEqual(lines.Take(2)) &&
            reportRun.Solved == reportScore && reportRun.ReportArtifact == null && reportRun.Status.Contains("отчёт не совпадает"),
            "Successful preview cannot verify corrupted report content below line two");
        reportRun.Scene.Terminal.StoreFile(report.Path, report.Content);
        reportRun.Scene.Terminal.StoreFile("/home/student/Downloads/spectrum-report.txt", report.Content);
        Complete(reportRun);
        Check(reportRun.Solved == reportScore && reportRun.ReportArtifact == null, "Copy does not qualify as moved delivery");
        reportRun.Scene.Terminal.Execute("rm ~/Downloads/spectrum-report.txt");
        Complete(reportRun);
        Check(reportRun.Solved == reportScore + 1 && reportRun.ReportArtifact == report, "Exact saved report is verified as an artifact");

        // Hold the actual profile mutex on another thread; the timeout must not
        // disappear when Update falls back to returning readable profile contents.
        using (var ready = new System.Threading.ManualResetEventSlim())
        using (var release = new System.Threading.ManualResetEventSlim())
        {
            var writer = new ProfileStore(true, System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            var lockThread = System.Threading.Tasks.Task.Run(() =>
            {
                using var occupied = new System.Threading.Mutex(false, writer.GateName);
                occupied.WaitOne();
                try { ready.Set(); release.Wait(); }
                finally { occupied.ReleaseMutex(); }
            });
            try
            {
                Check(ready.Wait(5000), "Another thread locked the QA profile");
                if (System.IO.Path.DirectorySeparatorChar == '/' &&
                    string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT")))
                {
                    var other = new ProfileStore(true, System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N")));
                    other.Update(_ => { });
                    Check(other.Error == null && other.GateName != writer.GateName,
                        "Independent disposable Linux QA profiles do not block one another");
                    System.IO.Directory.Delete(other.Root, true);
                }
                bool changed = false;
                var snapshot = writer.Update(_ => changed = true);
                Check(snapshot != null && !changed && writer.Error?.Contains("Профиль занят") == true,
                    "Failed profile update retains storage error after fallback read");
            }
            finally { release.Set(); lockThread.GetAwaiter().GetResult(); }
        }

        double now = 0;
        var unlimited = new LabRun("chrome", "sandbox", 0, 0, "EN", [], new Random(4), () => now);
        unlimited.Resume(); Complete(unlimited); now += 8 * 3600 * 1000;
        Check(!unlimited.Finished && unlimited.Seconds == 8 * 3600, "An untimed lesson survives eight hours");
        var timed = Create("chrome", clock: () => now);
        now += 100000; Check(timed.Seconds == 0, "Capture waiting excludes clock");
        timed.Resume(); Complete(timed); now += 10000; timed.Pause(); now += 90000; Check(timed.Seconds == 10, "Pause excludes clock");
        timed.Resume(); Complete(timed); now += 170000;
        Check(timed.Finished && timed.Seconds == 180, "Timed completion");
        var record = timed.SessionRecord(); Check(record.Completed && record.Solved > 0, "Completed session record");
        var result = JsonSerializer.SerializeToElement(timed.Result([record]), Program.Json);
        Check(result.GetProperty("newRecord").GetBoolean(), "New record only after full session");
        Check(Create("chrome").SessionRecord().Completed == false, "Early finish record excluded");
        var scene = new LabScene("code", "EN");
        Check(scene.Active.Body.Contains("np.fft.rfft"), "The starter code uses a synthetic audio example");
        scene.Apply("comment"); Check(scene.Active.Body != scene.Active.Tab.SavedBody, "Editor dirty content");
        scene.Apply("save"); Check(scene.Active.Body == scene.Active.Tab.SavedBody, "Save writes document snapshot");
        var files = new LabScene("files", "EN");
        const string file = "/home/student/notes.txt", occupied = "/home/student/.Trash/1-notes.txt";
        const string movedFile = "/home/student/.Trash/2-notes.txt";
        files.Terminal.StoreFile(file, "original");
        files.Terminal.StoreFile(occupied, "already in the bin");
        files.Active.Item = Array.FindIndex(files.Entries(files.Active), item => item.Path == file);
        Check(files.Apply("trash") && files.Terminal.ReadFile(occupied) == "already in the bin" &&
            files.Terminal.ReadFile(movedFile) == "original", "Deterministic trash skips an occupied slot without overwriting");
        var clonedFiles = files.Clone();
        Check(clonedFiles.Apply("restore-trash") && clonedFiles.Terminal.ReadFile(file) == "original" &&
            files.Terminal.ReadFile(movedFile) == "original", "Restoring the cloned bin does not mutate the source scene");
        clonedFiles.Active.Item = Array.FindIndex(clonedFiles.Entries(clonedFiles.Active), item => item.Path == file);
        Check(clonedFiles.Apply("trash") && clonedFiles.Terminal.ReadFile("/home/student/.Trash/3-notes.txt") == "original",
            "Cloning carries the bin allocation sequence forward");

        var shot = new LabScene("ubuntu", "EN"); shot.Apply("screenshot"); Check(shot.Screenshot && !shot.ScreenshotReady, "Print opens capture panel");
        shot.Apply("screenshot-confirm"); Check(!shot.Screenshot && shot.ScreenshotReady, "Enter captures scene"); shot.Apply("copy-shot"); Check(shot.ScreenshotCopied, "Clipboard owns capture");
        foreach (string layout in new[] { "EN", "RU" })
        {
            var run = new LabRun("terminal", "sandbox", 2, 180, layout, [], new Random(1)); run.Resume();
            // The physical V key works in either layout while both modifiers remain down.
            run.Input("RCtrl", true, ""); run.Input("LShift", true, "");
            int old = run.Scene.Version;
            run.Input("V", true, layout == "RU" ? "М" : "V");
            Check(run.Scene.Version > old && run.Scene.TerminalInput.Length > 0, "Physical paste in " + layout);
            int same = run.Scene.Version; run.Input("V", true, "М"); Check(run.Scene.Version == same, "Autorepeat ignored");
            run.Input("V", false, "");
            run.Input("LShift", false, ""); run.Input("RCtrl", false, "");
            Chord(run, "Ctrl+U");
            Check(run.Scene.TerminalInput == "", "Readline kills to beginning in " + layout);
        }
        foreach (string layout in new[] { "EN", "RU" })
        {
            var edit = new LabRun("terminal", "sandbox", 0, 0, layout, [], new Random(3));
            edit.Resume();
            string line = layout == "RU" ? "абвгде" : "abcdef";
            Type(edit, line);
            int startingScore = edit.Solved;
            edit.Input("Left", true, "");
            edit.Input("Left", true, "");
            edit.Input("Left", false, "");
            Check(edit.Scene.Active.Cursor == 4, "Held Left moves caret twice in " + layout);
            edit.Input("Delete", true, "");
            edit.Input("Delete", true, "");
            edit.Input("Delete", false, "");
            Check(edit.Scene.TerminalInput == line[..4], "Held Delete removes forward in " + layout);
            edit.Input("Backspace", true, "");
            edit.Input("Backspace", true, "");
            edit.Input("Backspace", false, "");
            Check(edit.Scene.TerminalInput == line[..2] && edit.Scene.Active.Cursor == 2, "Held Backspace removes backward in " + layout);
            Check(edit.Solved == startingScore, "Repeat edits do not count as training steps");
            var reopened = new LabRun("terminal", "sandbox", 0, 0, layout, [], new Random(3), draft: edit.Draft());
            Check(reopened.Scene.TerminalInput == line[..2] && reopened.Scene.Active.Cursor == 2,
                "Current draft replays bounded editing repeats in " + layout);
            Chord(edit, "Ctrl+U");
            Type(edit, "pwd");
            edit.Input("Enter", true, "");
            string[] output = edit.Scene.Terminal.History;
            edit.Input("Enter", true, "");
            edit.Input("Enter", false, "");
            Check(edit.Scene.Terminal.History.SequenceEqual(output), "Held Enter does not submit twice");
            Type(edit, line);
            edit.Input("LShift", true, "");
            edit.Pause();
            edit.Resume();
            edit.Input("LShift", false, "");
            Chord(edit, "Left");
            Check(!edit.Scene.Active.Selected, "Focus loss clears held Shift before navigation");
        }
        var historyEdit = new LabRun("terminal", "sandbox", 0, 0, "EN", [], new Random(3));
        historyEdit.Resume();
        Chord(historyEdit, "Ctrl+U");
        Type(historyEdit, "whoami"); Chord(historyEdit, "Enter");
        Type(historyEdit, "pwd"); Chord(historyEdit, "Enter");
        historyEdit.Input("Up", true, "");
        int afterRecall = historyEdit.Solved;
        historyEdit.Input("Up", true, ""); historyEdit.Input("Up", true, "");
        Check(historyEdit.Scene.TerminalInput == "pwd" && historyEdit.Scene.Active.Cursor == 3 &&
            historyEdit.Solved == afterRecall, "Held Up retains the first recalled command without new credit");
        historyEdit.Input("Up", false, "");
        Chord(historyEdit, "Up");
        Check(historyEdit.Scene.TerminalInput == "whoami", "A fresh Up can recall the preceding command");
        historyEdit.Input("Down", true, "");
        historyEdit.Input("Down", true, ""); historyEdit.Input("Down", true, "");
        Check(historyEdit.Scene.TerminalInput == "pwd", "Held Down retains the first recalled command");
        historyEdit.Input("Down", false, "");
        Chord(historyEdit, "Down");
        Check(historyEdit.Scene.TerminalInput == "", "A fresh Down restores the draft");
        var editor = Create("code");
        editor.Resume();
        string body = editor.Scene.Active.Body;
        editor.Scene.Active.Cursor = body.IndexOf("np.fft.rfft", StringComparison.Ordinal);
        if (editor.Scene.Active.Cursor < 0) editor.Scene.Active.Cursor = 0;
        int beforeFind = editor.Scene.Active.Cursor;
        Chord(editor, "Ctrl+F");
        Check(editor.Scene.Active.Focus == "find", "Find opens as a separate editor field");
        Type(editor, "notfoundxyz");
        Chord(editor, "Esc");
        Check(editor.Scene.Active.Focus == "body" && editor.Scene.Active.Body == body && editor.Scene.Active.Cursor == beforeFind,
            "Escape returns to the document without replacing its content");
        int originalCaret = editor.Scene.Active.Cursor;
        editor.Input("Right", true, "");
        editor.Input("Right", true, "");
        editor.Input("Right", false, "");
        Check(editor.Scene.Active.Cursor == originalCaret + 2, "Held Right edits the focused document");

        var strict = new LabRun("chrome", "sandbox", 0, 0, "EN", [], new Random(3));
        strict.Resume();
        for (int step = 0; step < 100 && strict.Task.Id != "url"; step++) Complete(strict);
        Check(strict.Task.Id == "url", "Browser route reaches the physical Ctrl+L step");
        int previousScore = strict.Solved;
        Chord(strict, "Alt+D");
        Check(strict.Scene.Active.Focus == "url" && strict.Scene.Active.Selected && strict.Solved == previousScore,
            "Alt+D selects the address without satisfying Ctrl+L");
        var currentDraft = strict.Draft();
        LabRun Reopen(LiveDraft draft) => new("chrome", "sandbox", 0, 0, "EN", [], new Random(3), draft: draft);
        var reopenedCurrent = Reopen(currentDraft);
        Check(reopenedCurrent.Task.Id == "url" && reopenedCurrent.Scene.Active.Selected,
            "Current trace keeps address effects without crediting the alternate");
        var oldEvents = JsonSerializer.Deserialize<LiveEvent[]>(currentDraft.Trace)
            .Where(item => item.Key != "@exact-url");
        currentDraft.Trace = JsonSerializer.Serialize(oldEvents);
        var reopenedOld = Reopen(currentDraft);
        Check(reopenedOld.Task.Id != "url", "Legacy draft does not revoke earlier alternate credit");
        Check(Reopen(reopenedOld.Draft()).Task.Id == reopenedOld.Task.Id,
            "Legacy state remains stable after upgrade and re-save");
        Chord(strict, "Ctrl+L");
        Check(strict.Solved == previousScore + 1, "Physical Ctrl+L passes even after Alt+D selected the address");

        var tie = new LabSessionRecord { Session = "previous", App = timed.App, Mode = timed.Mode, Level = timed.Level, Completed = true, Solved = timed.Solved, Errors = timed.Errors + 1 };
        var tiedResult = JsonSerializer.SerializeToElement(timed.Result([tie, record]), Program.Json);
        Check(tiedResult.GetProperty("newRecord").GetBoolean(), "Equal score with fewer errors improves record");
        var retry = Create("chrome"); retry.Resume();
        string missed = retry.Task.Id;
        retry.Input("LCtrl", true, ""); retry.Input("F12", true, ""); retry.Input("F12", false, ""); retry.Input("LCtrl", false, "");
        Check(retry.Errors == 1 && retry.Task.Id == missed, "Mistake keeps current instruction for retry");
        Complete(retry); Check(retry.Solved == 1, "Correct retry verifies scene after miss");
        var sceneTabs = new LabScene("chrome", "EN");
        Check(sceneTabs.Apply("new-tab") && sceneTabs.Active.Body.Length == 0 && sceneTabs.Active.Input.Length == 0,
            "New Chrome tab is really blank");
        Check(!LabCatalog.Available(LabCatalog.Shortcuts.Single(item => item.Id == "select-all"), sceneTabs) &&
              !LabCatalog.Available(LabCatalog.Shortcuts.Single(item => item.Id == "cut"), sceneTabs),
            "Empty address cannot offer select-all or cut");
        sceneTabs.Apply("close-tab");
        string address = sceneTabs.Active.Url;
        sceneTabs.Apply("url");
        Check(LabCatalog.Available(LabCatalog.Shortcuts.Single(item => item.Id == "cut"), sceneTabs), "Selected real URL can be cut");
        sceneTabs.Apply("cut"); sceneTabs.Apply("paste"); sceneTabs.Apply("navigate-pasted");
        Check(sceneTabs.Active.Url == address, "Cut and paste restores a navigable address");
        var codeTabs = new LabScene("code", "EN");
        codeTabs.Apply("new-tab");
        Check(!LabCatalog.Available(LabCatalog.Shortcuts.Single(item => item.Id == "select-all"), codeTabs) &&
              !LabCatalog.Available(LabCatalog.Shortcuts.Single(item => item.Id == "cut"), codeTabs),
            "Empty editor cannot offer select-all or cut");
        codeTabs.Apply("close-tab");
        string original = codeTabs.Active.Body;
        codeTabs.Apply("select-all"); codeTabs.Apply("cut"); codeTabs.Apply("paste");
        Check(codeTabs.Active.Body == original, "Code select-cut-paste restores real source");
        var wrongAction = Create("code"); wrongAction.Resume();
        var pending = wrongAction.Task; int unchanged = wrongAction.Scene.Version;
        Chord(wrongAction, "Alt+F4");
        Check(wrongAction.Task == pending && wrongAction.Scene.Version > unchanged && wrongAction.Scene.Windows.Count == 0,
            "Alt+F4 closes only the virtual window while the lesson stays active");
        Chord(wrongAction, "Super+2");
        Check(wrongAction.Scene.Active?.App == "code", "User can reopen the simulated editor");
        LabRun function = null;
        for (int seed = 1; seed <= 8 && function == null; seed++)
        {
            var candidate = Create("chrome", seed, 2); candidate.Resume();
            for (int index = 0; index < 200 && candidate.Task.Id != "fullscreen"; index++) Complete(candidate);
            if (candidate.Task.Id == "fullscreen") function = candidate;
        }
        Check(function != null, "F11 scene is reachable");
        int beforeShot = function.Scene.Version, beforeError = function.Errors;
        function.Input("Print", true, ""); function.Input("Print", false, "");
        Check(function.Task.Id == "fullscreen" && function.Scene.Version == beforeShot && !function.Scene.Screenshot &&
              function.Errors == beforeError + 1 && function.LastKey == "Print" && function.Status.Contains("Fn+F11"),
            "MateBook Print event cannot satisfy F11 or create an unintended screenshot");
        int solvedFunction = function.Solved; Chord(function, "F11");
        Check(function.Solved == solvedFunction + 1, "Real F11 physical key completes fullscreen step");
        var repair = Create("terminal"); repair.Resume();
        for (int index = 0; repair.Task.Action != "command" && index < 200; index++) Complete(repair);
        Check(repair.Task.Action == "command", "Terminal command story is reachable");
        string commandTask = repair.Task.Id, oldCommand = repair.Scene.Terminal.LastCommand;
        Type(repair, "not-a-command"); Chord(repair, "Enter");
        Check(repair.Errors == 1 && repair.Task.Id == commandTask && repair.Scene.TerminalInput == "" &&
              repair.Scene.Terminal.LastCommand == "not-a-command" && !repair.Scene.Terminal.LastSuccess, "Shell executes an unknown command, shows failure and leaves the task pending");
        Chord(repair, "Ctrl+U");
        Check(repair.Scene.TerminalInput.Length == 0 && repair.Task.Id == commandTask, "Ctrl+U repairs command without skipping task");
        int repaired = repair.Solved; Type(repair, repair.Task.Text); Chord(repair, "Enter");
        Check(repair.Solved == repaired + 1, "Corrected command completes the same scenario step");
        var unicode = Create("code"); unicode.Resume();
        unicode.Scene.Active.Focus = "body"; unicode.Scene.Active.Body = "";
        Check(unicode.Scene.Text("A", "ф") && unicode.Scene.Active.Body == "ф", "Scene preserves actual Unicode before virtual layout switch");
        unicode.Input("A", true, "ф"); unicode.Input("A", false, "");
        Check(unicode.Scene.Active.Body == "фф" && unicode.Errors == 0, "Ordinary Unicode editing works during a shortcut mission");
        {
            double budgetNow = 0;
            LabRun OpenBudget(int seconds, int actions, LiveDraft draft = null, string mode = "sandbox") =>
                new LabRun("terminal", mode, 1, seconds, "EN", [], new Random(7), () => budgetNow,
                    actionLimit: actions, missionId: "terminal-access", draft: draft);
            LiveDraft RoundTrip(LiveDraft draft)
            {
                var xml = new System.Xml.Serialization.XmlSerializer(typeof(LiveDraft));
                using var bytes = new System.IO.MemoryStream();
                xml.Serialize(bytes, draft); bytes.Position = 0;
                return (LiveDraft)xml.Deserialize(bytes);
            }
            var budgetTimed = OpenBudget(180, 0);
            budgetTimed.Resume(); Type(budgetTimed, "b"); budgetNow = 10500;
            Type(budgetTimed, "ad-command"); Chord(budgetTimed, "Enter"); Complete(budgetTimed);
            budgetNow += 10500;
            budgetTimed.Pause();
            var checkpoint = RoundTrip(budgetTimed.Draft());
            Check(checkpoint.Progress.ActiveMilliseconds == 10500 && budgetTimed.Solved == 1 && budgetTimed.Errors == 1,
                "Timed draft atomically describes elapsed fractional time with both counters");
            budgetNow = 600000;
            var timedReopened = OpenBudget(0, 100, checkpoint, mode: "drill");
            Check(timedReopened.Paused && timedReopened.Mode == budgetTimed.Mode && timedReopened.Solved == 1 &&
                timedReopened.Errors == 1 && timedReopened.Seconds == 10 && timedReopened.Remaining == 170 &&
                timedReopened.ActionLimit == 0 && timedReopened.Session == budgetTimed.Session &&
                timedReopened.ScenarioStep == budgetTimed.ScenarioStep && timedReopened.Attempts.Count == 0,
                "Saved timed attempt outranks current picker and replay emits no credits");
            timedReopened.Resume(); budgetNow += 500;
            Check(timedReopened.Seconds == 11 && timedReopened.Remaining == 169,
                "A fractional second survives restart and only the active clock advances");
            timedReopened.Pause(); budgetNow += 700000;
            Check(timedReopened.Seconds == 11 && timedReopened.Remaining == 169,
                "Time spent paused is not counted");
            var timeline = JsonSerializer.SerializeToElement(timedReopened.Result([]), Program.Json).GetProperty("series");
            Check(timeline.GetArrayLength() == 2 && timeline[0].GetProperty("second").GetInt32() == 0,
                "Result timeline survives without replaying its timestamps");
            var legacyBudget = RoundTrip(checkpoint);
            legacyBudget.Progress = null;
            var legacyReopened = OpenBudget(0, 20, legacyBudget);
            Check(legacyReopened.ScenarioStep == budgetTimed.ScenarioStep && legacyReopened.Solved == 0 &&
                legacyReopened.Seconds == 0 && legacyReopened.ActionLimit == 20 && legacyReopened.Session != budgetTimed.Session,
                "Legacy draft keeps old semantics when duration and session are unknown");
            var actionLimited = OpenBudget(180, 2);
            actionLimited.Resume(); Complete(actionLimited);
            var limitedReopened = OpenBudget(600, 0, RoundTrip(actionLimited.Draft()));
            Check(limitedReopened.ActionLimit == 2 && limitedReopened.TimeLimit == 0 && limitedReopened.Solved == 1,
                "Saved action limit retains precedence over the incoming time limit");
            limitedReopened.Resume(); Complete(limitedReopened);
            Check(limitedReopened.Finished && !limitedReopened.HasDraft && limitedReopened.SessionRecord().Completed,
                "Only remaining actions are available and final result retires the draft");
            var budgetUnlimited = OpenBudget(0, 0);
            budgetUnlimited.Resume(); Complete(budgetUnlimited);
            var unlimitedReopened = OpenBudget(180, 0, RoundTrip(budgetUnlimited.Draft()));
            Check(unlimitedReopened.TimeLimit == 0 && unlimitedReopened.ActionLimit == 0,
                "Stored unlimited is distinct from an unknown legacy limit");
        }
        {
            double softNow = 0;
            LabRun OpenSoft(int seconds, int actions, LiveDraft saved = null) =>
                new LabRun("terminal", "sandbox", 1, seconds, "EN", [], new Random(7), () => softNow,
                    actionLimit: actions, missionId: "terminal-access", draft: saved, softFinish: true);
            var soft = OpenSoft(10, 0);
            soft.Resume(); Type(soft, "cd /home/student/");
            softNow = 15800;
            soft.HoldForLimit();
            Check(soft.AwaitingLimitChoice && soft.Paused && !soft.Finished && soft.HasDraft,
                "Timer cap holds the open mission instead of making a result");
            Check(soft.Scene.TerminalInput == "cd /home/student/" && soft.Remaining == 0,
                "The unfinished command and timer boundary remain available");
            soft.Resume(); Type(soft, "ignored");
            Check(soft.Scene.TerminalInput == "cd /home/student/" && soft.Paused,
                "Normal resume or keyboard input cannot bypass choice");
            softNow += 500000;
            var softRestored = OpenSoft(123, 20, soft.Draft());
            Check(softRestored.Session == soft.Session && softRestored.AwaitingLimitChoice &&
                softRestored.Scene.TerminalInput == soft.Scene.TerminalInput,
                "Restored cap decision preserves attempt, scene, and current keyboard input");
            Check(softRestored.ChooseLimit("continue") && softRestored.FinishingMission &&
                softRestored.Paused && !softRestored.AwaitingLimitChoice, "Continuation is explicit and waits for input capture");
            softRestored.Resume(); softNow += 1200;
            Type(softRestored, "project"); Chord(softRestored, "Enter");
            Check(softRestored.Solved == 1 && softRestored.Errors == 0 && softRestored.Seconds == 11 &&
                !softRestored.Finished, "Only active post-choice time and fresh action are credited");
            var actionSoft = OpenSoft(0, 1);
            string currentMission = actionSoft.MissionId;
            actionSoft.Resume(); Complete(actionSoft); actionSoft.HoldForLimit();
            Check(actionSoft.AwaitingLimitChoice && actionSoft.Solved == 1 && actionSoft.HasDraft,
                "The last in-budget action pauses at the same mission");
            var finishNow = OpenSoft(0, 0, actionSoft.Draft());
            Check(finishNow.ChooseLimit("finish") && finishNow.Finished && finishNow.Session == actionSoft.Session &&
                finishNow.Solved == 1 && finishNow.SessionRecord().Completed && !finishNow.HasDraft &&
                finishNow.ChooseLimit("finish"), "An accepted but unsaved finish can be retried");
            finishNow.MarkSaved();
            Check(!finishNow.ChooseLimit("finish"), "An already saved finish will never write again");
            softNow = 0;
            var stopRacingLimit = OpenSoft(10, 0);
            stopRacingLimit.Resume(); Type(stopRacingLimit, "cd ");
            softNow = 9999;
            Check(!stopRacingLimit.AwaitingLimitChoice, "Last UI snapshot can be below the timer limit");
            softNow = 10001;
            Check(stopRacingLimit.ChooseLimit("finish") && stopRacingLimit.Finished &&
                stopRacingLimit.SessionRecord().Completed && !stopRacingLimit.HasDraft &&
                stopRacingLimit.Scene.TerminalInput == "cd ", "Explicit Stop at a cap wins without an earlier engine poll");
            var stopBeforeLimit = OpenSoft(10, 0);
            stopBeforeLimit.Resume(); Type(stopBeforeLimit, "cd ");
            Check(stopBeforeLimit.ChooseLimit("finish") && stopBeforeLimit.Finished &&
                !stopBeforeLimit.SessionRecord().Completed && stopBeforeLimit.HasDraft,
                "Explicit Stop before an unexpired cap remains an early, resumable result");
            Check(actionSoft.ChooseLimit("continue"), "Action cap can explicitly extend the current mission");
            var continuation = OpenSoft(0, 0, actionSoft.Draft());
            Check(continuation.FinishingMission && !continuation.AwaitingLimitChoice && continuation.Session == actionSoft.Session,
                "Continuation choice survives reopening");
            continuation.Resume();
            for (int step = 0; step < continuation.ScenarioLength && !continuation.Finished; step++)
                Complete(continuation);
            Check(continuation.Finished && continuation.MissionId == currentMission && continuation.Solved == continuation.ScenarioLength &&
                continuation.SessionRecord().Completed && !continuation.HasDraft, "Continued mission completes without rotation or residual checkpoint");
            var capAtBoundary = OpenSoft(0, continuation.ScenarioLength);
            capAtBoundary.Resume();
            for (int step = 0; step < capAtBoundary.ScenarioLength && !capAtBoundary.Finished; step++)
                Complete(capAtBoundary);
            Check(capAtBoundary.Finished && capAtBoundary.MissionId == currentMission && !capAtBoundary.AwaitingLimitChoice,
                "No continuation is offered if the limit coincides with the mission's final action");
        }
        {
            double nowCombo = 0;
            LabRun OpenCombo(int seconds, int actions, bool combined, LiveDraft saved = null, Func<double> clock = null) =>
                new LabRun("terminal", "sandbox", 1, seconds, "EN", [], new Random(7), clock ?? (() => nowCombo),
                    actionLimit: actions, missionId: "terminal-access", draft: saved, softFinish: true, combinedLimits: combined);
            var timerWins = OpenCombo(10, 1, true);
            timerWins.Resume(); Type(timerWins, timerWins.Task.Text);
            nowCombo = 10000;
            Chord(timerWins, "Enter");
            timerWins.HoldForLimit();
            Check(timerWins.LimitReached == "timer" && timerWins.Solved == 0 &&
                timerWins.Scene.TerminalInput == timerWins.Task.Text && timerWins.AwaitingLimitChoice,
                "An Enter observed at the exact deadline cannot consume the action limit");
            var timerRestored = OpenCombo(100, 20, false, timerWins.Draft());
            Check(timerRestored.TimeLimit == 10 && timerRestored.ActionLimit == 1 && timerRestored.LimitReached == "timer" &&
                timerRestored.Session == timerWins.Session, "Saved pair and timer winner outrank both new picker choices and opt-in flag");
            Check(timerRestored.ChooseLimit("continue"), "Timer-won attempt can continue its current scene");
            timerRestored.Resume(); nowCombo += 2000; Chord(timerRestored, "Enter");
            Check(timerRestored.Solved == 1 && timerRestored.Seconds == 12 && timerRestored.LimitReached == "timer",
                "Extending past both thresholds does not replace the timer winner with actions");

            nowCombo = 0;
            int reads = 0;
            bool processing = false;
            var actionWins = OpenCombo(10, 1, true, clock: () => processing && ++reads > 2 ? 11001 : nowCombo);
            actionWins.Resume(); Type(actionWins, actionWins.Task.Text);
            nowCombo = 9999; processing = true;
            Chord(actionWins, "Enter");
            actionWins.HoldForLimit();
            Check(actionWins.LimitReached == "actions" && actionWins.Solved == 1 && actionWins.AwaitingLimitChoice &&
                actionWins.Seconds == 9 && actionWins.Remaining == 1,
                "Admitted Enter before the deadline wins on actions even if processing crosses the deadline");
            var actionRestored = OpenCombo(0, 0, true, actionWins.Draft());
            Check(actionRestored.ActionLimit == 1 && actionRestored.TimeLimit == 10 && actionRestored.LimitReached == "actions" &&
                actionRestored.Session == actionWins.Session, "The action winner and original pair survive a new process");
            Check(actionRestored.ChooseLimit("continue"), "Action-won attempt can continue");
            actionRestored.Resume(); nowCombo += 5000;
            Check(actionRestored.Seconds == 14 && actionRestored.Remaining == 0 && actionRestored.LimitReached == "actions" &&
                OpenCombo(600, 40, true, actionRestored.Draft()).LimitReached == "actions",
                "Crossing the timer after action extension never changes the original cap notification");

            var oldCaller = OpenCombo(180, 20, false);
            Check(oldCaller.TimeLimit == 0 && oldCaller.ActionLimit == 20 && oldCaller.LimitReached == null,
                "Unopted action cap still disables the legacy/default timer");
            var profile = new StudioProfile();
            var timerRecord = new LabSessionRecord { Session = "combo-timer", App = "terminal", Mode = "sandbox", Level = 1,
                TimeLimit = 180, ActionLimit = 20, Seconds = 180, Solved = 9, Completed = true };
            var actionRecord = new LabSessionRecord { Session = "combo-action", App = "terminal", Mode = "sandbox", Level = 1,
                TimeLimit = 180, ActionLimit = 40, Seconds = 90, Solved = 40, Completed = true };
            var oldTimerRecord = new LabSessionRecord { Session = "legacy-timer", App = "terminal", Mode = "sandbox", Level = 1,
                TimeLimit = 180, ActionLimit = 0, Seconds = 180, Solved = 12, Completed = true };
            var oldActionRecord = new LabSessionRecord { Session = "legacy-action", App = "terminal", Mode = "sandbox", Level = 1,
                TimeLimit = 0, ActionLimit = 20, Seconds = 45, Solved = 20, Completed = true };
            foreach (var budgetRecord in new[] { timerRecord, actionRecord, oldTimerRecord, oldActionRecord })
                LabSessionRecords.Update(profile, budgetRecord);
            Check(profile.LabRecords.Count == 4, "Either combined winner is eligible, and both single-cap groups remain distinct");
            var resultTimerCombo = JsonSerializer.SerializeToElement(OpenCombo(180, 20, true)
                .Result(profile.LabSessions, profile.LabRecords), Program.Json);
            Check(resultTimerCombo.GetProperty("previousRecord").GetInt32() == 9 &&
                resultTimerCombo.GetProperty("history").GetArrayLength() == 1, "Comparable history still uses the exact pair");
        }
        var oldWinner = new LabSessionRecord { Session = "old-winner", App = "chrome", Mode = "sandbox", Level = 2,
            Completed = true, Seconds = 180, Solved = 250, Errors = 2, Date = DateTime.Now.AddYears(-2) };
        var migrated = new StudioProfile(); migrated.LabSessions.Add(oldWinner);
        for (int index = 0; index < 510; index++)
            LabSessionRecords.Update(migrated, new LabSessionRecord { Session = "later-" + index, App = "chrome", Mode = "sandbox", Level = 2,
                Completed = true, Seconds = 180, Solved = 30, Errors = 1, Date = DateTime.Now.AddMinutes(index) });
        Check(migrated.LabSessions.Count == 500 && migrated.LabSessions.All(item => item.Session != "old-winner"), "Bounded history evicts old run");
        Check(migrated.LabRecords.Single().Session == "old-winner", "All-time record survives 510 later worse sessions");
        var oldRecordResult = JsonSerializer.SerializeToElement(Create("chrome").Result(migrated.LabSessions, migrated.LabRecords), Program.Json);
        Check(oldRecordResult.GetProperty("record").GetInt32() == 250, "Result includes surviving all-time record");
        Check(oldRecordResult.GetProperty("history").EnumerateArray().Select(item => item.GetProperty("session").GetString()).Distinct().Count() ==
            oldRecordResult.GetProperty("history").GetArrayLength(), "Result history deduplicates record sessions");
        var serializer = new System.Xml.Serialization.XmlSerializer(typeof(StudioProfile));
        using (var buffer = new System.IO.MemoryStream())
        {
            serializer.Serialize(buffer, migrated); buffer.Position = 0;
            var reopened = (StudioProfile)serializer.Deserialize(buffer);
            Check(reopened.LabRecords.Single().Session == "old-winner", "All-time record survives profile XML roundtrip");
        }
        var legacy = new StudioProfile(); legacy.LabSessions.Add(oldWinner);
        for (int index = 0; index < 500; index++) legacy.LabSessions.Add(new LabSessionRecord { Session = "legacy-" + index,
            App = "chrome", Mode = "sandbox", Level = 2, Completed = true, Seconds = 180, Solved = 10 });
        LabSessionRecords.Update(legacy, new LabSessionRecord { Session = "migration", App = "chrome", Mode = "sandbox", Level = 2, Solved = 1 });
        Check(legacy.LabRecords.Single().Session == "old-winner" && legacy.LabSessions.Count == 500, "Legacy history migrates record before trimming");
        Console.WriteLine("PASS " + checks + " lab checks across state-valid chains, virtual commands, RU/EN physical input, pause and records");
    }
}
