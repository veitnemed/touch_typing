// Build with LiveUiSmoke.cs and TypingProofClient.cs, selecting SelectionTrainingSmokeMain.
// Run on an interactive Windows desktop with a disposable TOUCH_TYPING_QA_DATA_ROOT.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Automation;

internal static partial class LiveUiSmoke
{
    private static void CheckEditorOrigin(string context)
    {
        var viewport = Find("SelectionEditor").Current.BoundingRectangle;
        var surface = Find("SelectionCodeSurface").Current.BoundingRectangle;
        double dx = surface.Left - viewport.Left, dy = surface.Top - viewport.Top;
        Console.WriteLine("METRIC editor " + context + " left=" + dx.ToString("0.##") + " top=" + dy.ToString("0.##") + " width=" + surface.Width.ToString("0.##"));
        Check(Math.Abs(dx) <= 8 && dy <= 8, "code stays anchored to the viewport left and top: " + context);
    }

    private static void CheckSelectionOverview(bool wide)
    {
        Until(delegate { return Visible("SelectionWorkspace"); }, "editor workspace is available");
        var workspace = Find("SelectionWorkspace").Current.BoundingRectangle;
        var editor = Find("SelectionEditor").Current.BoundingRectangle;
        Console.WriteLine("METRIC workspace " + workspace.Width + " editor " + editor.Width);
        if (!wide)
        {
            Check(!Visible("SelectionPreview") && !Visible("SelectionPreviewViewport"), "compact workspace has no hidden overview controls");
            Check(editor.Width > 0 && Math.Abs(editor.Width - workspace.Width) <= 3, "the main editor fills the compact workspace");
            return;
        }
        Until(delegate { return Visible("SelectionPreviewViewport") && Visible("SelectionPreview") &&
            Find("SelectionPreview").Current.HelpText.Contains("viewportWidth="); }, "overview layout is measured");
        var side = Find("SelectionPreviewViewport").Current.BoundingRectangle;
        Check(side.Width > 10 && side.Height > 10 && side.Left >= editor.Right - 2 && side.Right <= workspace.Right + 2,
            "wide overview is beside the editor and inside the workspace");
        string geometry = Find("SelectionPreview").Current.HelpText;
        double content = -1, viewport = -1;
        foreach (string part in geometry.Split(';'))
        {
            var pair = part.Split('='); double value;
            if (pair.Length != 2 || !double.TryParse(pair[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value)) continue;
            if (pair[0] == "contentWidth") content = value;
            if (pair[0] == "viewportWidth") viewport = value;
        }
        Check(content > 0 && viewport > 0 && content <= viewport, "overview fits its full code width");
    }

    private static bool SelectionCapsLock() { return (GetKeyState(0x14) & 1) != 0; }
    private static void SetSelectionProbeCapsLock(bool enabled)
    {
        Check(GetForegroundWindow() == focusProbe, "Caps Lock changes only in the owned QA probe");
        if (SelectionCapsLock() != enabled)
        {
            var input = new[] {
                new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { Key = 0x14 } } },
                new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { Key = 0x14, Flags = 2 } } }
            };
            if (SendInput((uint)input.Length, input, Marshal.SizeOf(typeof(Input))) != input.Length)
                throw new InvalidOperationException("Cannot toggle Caps Lock in the QA probe.");
            Wait(150);
        }
        Until(delegate { return SelectionCapsLock() == enabled; }, "Windows Caps Lock state " + enabled);
    }

    private static void SendSelectionNumLock(IntPtr expectedForeground)
    {
        Check(GetForegroundWindow() == expectedForeground, "Num Lock changes only in an owned QA window");
        var input = new[] {
            new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { Key = 0x90 } } },
            new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { Key = 0x90, Flags = 2 } } }
        };
        if (SendInput((uint)input.Length, input, Marshal.SizeOf(typeof(Input))) != input.Length)
            throw new InvalidOperationException("Cannot toggle Num Lock.");
        Wait(150);
    }

    private static void SetActiveSelectionNumLock(ref bool numLock, bool enabled)
    {
        if (numLock == enabled) return;
        string before = Name("SelectionProgress");
        SendSelectionNumLock(trainer);
        Check(Visible("SelectionEditor") && Name("SelectionProgress") == before, "Num Lock remains usable in the active lesson");
        numLock = enabled;
    }

    private static int SelectionSolved(string progress)
    { return int.Parse(progress.TrimStart().Split(' ')[0]); }

    // WPF can replace the editor between two keystrokes in a SendInput batch.
    // Retry only transient UIA absence. Never replay keys or hide malformed data.
    private static bool SelectionMatches(string id, Func<AutomationElement, bool> condition)
    {
        try
        {
            var node = window.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, id));
            if (node == null) return false;
            if (node.Current.ProcessId != app.Id)
                throw new InvalidOperationException("UI element belongs to a different process");
            return condition(node);
        }
        catch (ElementNotAvailableException) { return false; }
    }

    private static int SelectionOffset(string field)
    { return SelectionOffset(Find("SelectionEditor").Current.HelpText, field); }

    private static int SelectionOffset(string help, string field)
    {
        foreach (string pair in help.Split(';'))
        {
            var parts = pair.Split('=');
            if (parts.Length == 2 && parts[0] == field) return int.Parse(parts[1]);
        }
        throw new InvalidOperationException("Missing editor offset " + field + ": " + help);
    }

    private static void RevealSelectionLesson(string id)
    {
        var card = Find(id);
        object pattern;
        if (card.TryGetCurrentPattern(ScrollItemPattern.Pattern, out pattern))
            ((ScrollItemPattern)pattern).ScrollIntoView();
        if (!Visible(id))
        {
            var scroll = (ScrollPattern)Find("SelectionCatalogScroll").GetCurrentPattern(ScrollPattern.Pattern);
            for (int step = 0; step < 30 && !Visible(id) && scroll.Current.VerticallyScrollable; step++)
            {
                scroll.Scroll(ScrollAmount.NoAmount, ScrollAmount.SmallIncrement);
                Wait(50);
            }
        }
        Until(delegate { return Visible(id); }, "lesson card is visible: " + id);
    }

    private static void CompleteSelectionTasks()
    {
        bool numLock = true;
        SetActiveSelectionNumLock(ref numLock, false);
        for (int solved = 0; solved < 20; solved++)
        {
            Until(() => SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("source.py;", StringComparison.Ordinal)), "source file is active");
            Check(SelectionSolved(Name("SelectionProgress")) == solved, "expected insertion count");
            CheckEditorOrigin("part " + solved);
            string target = Find("SelectionEditor").Current.HelpText;
            int start = SelectionOffset(target, "focusStart"), end = SelectionOffset(target, "focusEnd");
            Check(start >= 0 && end > start, "source target offsets are available");
            Chord("LCtrl+Home");
            var down = Parse("Down")[0]; var move = Parse("Right")[0];
            int line = SelectionOffset(target, "focusLine"), column = SelectionOffset(target, "focusColumn");
            var movement = Enumerable.Range(0, line).SelectMany(i => new[] { down.Down(), down.Up() })
                .Concat(Enumerable.Range(0, column).SelectMany(i => new[] { move.Down(), move.Up() })).ToArray();
            if (movement.Length != 0) Send(movement);
            var shift = Parse("LShift")[0]; var right = Parse("Right")[0];
            Send(new[] { shift.Down() }.Concat(Enumerable.Range(start, end - start).SelectMany(i => new[] { right.Down(), right.Up() })).Concat(new[] { shift.Up() }).ToArray());
            Until(() => SelectionMatches("SelectionEditor", node =>
            {
                string snapshot = node.Current.HelpText;
                return SelectionOffset(snapshot, "anchor") == start && SelectionOffset(snapshot, "caret") == end;
            }), "target selected using physical keys", 15000);
            if (solved == 0) CaptureReferenceFrame("selection-source-selected");
            Chord("RCtrl+C");
            Until(() => SelectionMatches("SelectionDetails", node => node.Current.Name.Contains("Буфер готов")), "clipboard shows copied target");
            CheckSelectionRecent("RCtrl+Tab");
            Until(() => SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("main.py;", StringComparison.Ordinal)), "destination file is active");
            if (solved == 0) CaptureReferenceFrame("selection-destination");
            Chord("RCtrl+V");
            int expected = solved + 1;
            Until(() => expected == 20 ? Exists("SelectionResult") :
                SelectionMatches("SelectionProgress", node => SelectionSolved(node.Current.Name) == expected),
                "insertion advances progress");
            if (expected < 20) Check(!Name("SelectionDetails").Contains("не подходит") && !Name("SelectionDetails").Contains("пуст"), "successful insertion shows cleared buffer without warning");
            if (expected % 4 == 0 && expected < 20)
            {
                Until(() => SelectionMatches("SelectionHint", node => node.Current.Name.Contains("Enter")), "completed project offers next project");
                Check(Visible("SelectionFeedback") && !string.IsNullOrWhiteSpace(Name("SelectionFeedback")), "project console displays its output");
                string art = Visible("SelectionLiveArtwork") ? "SelectionLiveArtwork" : "SelectionLiveArtworkCompact";
                Check(Visible(art) && Find(art).Current.HelpText.Contains("step=4"), "the completed project has an illustrated result");
                if (expected == 4) CaptureReferenceFrame("selection-first-project");
                Key("Enter");
            }
            else if (expected < 20) Chord("RCtrl+Tab");
        }
        Until(delegate { return Exists("SelectionResult"); }, "all 20 insertions completed");
        // A user who opens the statistics moves keyboard focus to the
        // expander. Check the initial focus and scroll before interacting.
        Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "SelectionRepeat"; }, "repeat receives focus");
        var resultScroll = Find("SelectionResultScroll");
        var scrollPattern = resultScroll.GetCurrentPattern(ScrollPattern.Pattern) as ScrollPattern;
        Check(scrollPattern != null && (!scrollPattern.Current.VerticallyScrollable || scrollPattern.Current.VerticalScrollPercent <= 0.1), "results remain scrolled to the top after focusing repeat");
        Check(Name("SelectionResult").Contains("Ошибки  2") && Name("SelectionResult").Contains("Среднее на вставку"), "result retains errors and average time");
        Check(Name("SelectionResult").Contains("Проектов  5") && Name("SelectionResult").Contains("Лучшая серия"), "result reports projects and best streak");
        Check(Name("SelectionResult").Contains("90,9%"), "accuracy keeps one decimal in the active locale");
        Check(Visible("SelectionResultHeadline") && Name("SelectionResultHeadline").Contains("Нику") &&
              Visible("SelectionResultOutcome") && Name("SelectionResultOutcome").Contains("Эхо"), "the radio story has a visible ending");
        for (int project = 0; project < 5; project++)
        {
            string marker = project == 0 ? "•" : "✓";
            Check(Exists("SelectionProject-" + project) && Name("SelectionProject-" + project).StartsWith(marker, StringComparison.Ordinal),
                  "project status distinguishes mistakes from clean completions");
        }
        var statistics = (ExpandCollapsePattern)Find("SelectionResultDetails").GetCurrentPattern(ExpandCollapsePattern.Pattern);
        Check(statistics.Current.ExpandCollapseState == ExpandCollapseState.Collapsed, "statistics are initially tucked away");
        statistics.Expand();
        Until(delegate { return Exists("SelectionResultRow-0"); }, "per-command results expand on request");
        int rows = 0;
        while (Exists("SelectionResultRow-" + rows))
        {
            string row = Name("SelectionResultRow-" + rows);
            Check(row.Contains("Попыток:") && row.Contains("Ошибок:") && row.Contains("Точность:"), "shortcut result includes counts and accuracy");
            rows++;
        }
        Check(rows >= 2, "shortcut statistics are present");
        for (int col = 0; col < 6; col++)
        {
            string first = col == 0 ? "SelectionResultRow-0" : "SelectionResultCell-0-" + col;
            string second = col == 0 ? "SelectionResultRow-1" : "SelectionResultCell-1-" + col;
            if (!Exists(second)) break;
            Check(Math.Abs(Find(first).Current.BoundingRectangle.Left - Find(second).Current.BoundingRectangle.Left) <= 2, "result rows share a column alignment: " + col);
        }
        Check(Exists("SelectionRecord") && Name("SelectionRecord").Contains(" с"), "saved record includes elapsed seconds");
        statistics.Collapse();
        Until(delegate { return statistics.Current.ExpandCollapseState == ExpandCollapseState.Collapsed; }, "statistics collapse again");
    }

    private static void CheckSelectionCodeDetails(bool capture, bool notebook = false)
    {
        var details = (ExpandCollapsePattern)Find("SelectionArtifactDetails").GetCurrentPattern(ExpandCollapsePattern.Pattern);
        Check(details.Current.ExpandCollapseState == ExpandCollapseState.Collapsed, "source starts collapsed");
        details.Expand();
        Until(delegate { return SelectionMatches("SelectionArtifactCode", node => node.Current.Name.Length > 0); },
              "source is available in project details");
        if (notebook)
            Until(delegate { return SelectionMatches("SelectionArtifactChart", node =>
                node.Current.ControlType == ControlType.Image && node.Current.Name.Contains("10 точек")); },
                "expanded notebook shows all ten samples");
        else
            Until(delegate { return SelectionMatches("SelectionProjectArtwork", node =>
                node.Current.ControlType == ControlType.Image && node.Current.HelpText.Contains("step=4")); },
                "expanded result retains its completed artwork");
        if (capture) CaptureReferenceFrame("selection-result-code");
        details.Collapse();
        Until(delegate { return details.Current.ExpandCollapseState == ExpandCollapseState.Collapsed; }, "source collapses again");
    }

    // WPF's Border has no UI Automation peer. Query the actual overlay
    // heading in the same control tree that a screen reader receives.
    private static bool SelectionSwitcherOpen()
    {
        var title = new PropertyCondition(AutomationElement.NameProperty, "ОТКРЫТЫЕ РЕДАКТОРЫ");
        return window.FindFirst(TreeScope.Descendants, title) != null;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    private static void CheckSelectionCtrlAcrossFocus(string progress)
    {
        const int leftCtrl = 0xa2;
        var ctrl = Parse("LCtrl")[0];
        // Exercise both directions: leave the lesson with Ctrl held, then
        // return holding a second Ctrl press that Windows has already seen.
        try
        {
            Send(new[] { ctrl.Down() });
            FocusProbeWindow();
            Until(() => Visible("SelectionResume"), "Live pauses on focus loss with Ctrl held");
            ReleaseProbeCtrl();
            SendTo(focusProbe, new[] { ctrl.Down() });
            Until(() => (GetAsyncKeyState(leftCtrl) & 0x8000) != 0, "the probe holds Ctrl");
            Focus();
            Check(Visible("SelectionResume"), "returning focus does not resume a Live lesson");
            Invoke("SelectionResume");
            Until(() => Visible("SelectionEditor") && !Exists("SelectionResume"), "resume while holding the external Ctrl");
            Send(new[] { ctrl.Up() });
            Until(() => (GetAsyncKeyState(leftCtrl) & 0x8000) == 0, "Windows receives the external Ctrl release");
            Check(Name("SelectionProgress") == progress, "Ctrl across focus changes leaves the score unchanged");
        }
        catch
        {
            try { FocusProbeWindow(); ReleaseProbeCtrl(); Focus(); }
            catch (Exception error) { Console.Error.WriteLine("Ctrl cleanup failed: " + error.Message); }
            throw;
        }
    }

    private static void CheckSelectionRecent(string chord)
    {
        var keys = Parse(chord);
        string before = Name("SelectionProgress");
        Send(new[] { keys[0].Down(), keys[1].Down(), keys[1].Up() });
        try
        {
            Until(SelectionSwitcherOpen, "Ctrl+Tab opens the editor switcher");
            Check(Name("SelectionProgress") == before, "switch waits for Ctrl release");
        }
        finally { Send(new[] { keys[0].Up() }); }
    }

    private static Stroke[] ExpressSearchKeys(string chord, string digits)
    {
        var keys = Parse(chord);
        return keys.Select(k => k.Down()).Concat(keys.Reverse().Select(k => k.Up()))
            .Concat(digits.SelectMany(Character)).ToArray();
    }

    private static void ExpressFind(string query, bool rapid)
    {
        if (rapid)
        {
            // Check both bursts: dropping the initial digits must not pass
            // merely because the second burst replaces the whole query.
            Send(ExpressSearchKeys("LCtrl+F", "93"));
            Until(() => SelectionMatches("SelectionFind", node => node.Current.Name.StartsWith("93;", StringComparison.Ordinal)),
                  "Ctrl+F and both initial digits reach the new search box");
            Send(ExpressSearchKeys("LCtrl+A", query));
        }
        else
        {
            Chord("LCtrl+F"); Chord("LCtrl+A");
            foreach (char character in query) Key(character.ToString());
        }
        Until(delegate { return SelectionMatches("SelectionFind", node => node.Current.Name.StartsWith(query + ";", StringComparison.Ordinal)); }, "express search " + query);
        Check(Name("SelectionFind").StartsWith(query + ";", StringComparison.Ordinal),
              (rapid ? "rapid Ctrl+F, 93, Ctrl+A" : "paced Ctrl+F, Ctrl+A") + " and digits produce exactly " + query);
    }

    private static void ExpressCopy(string tab, string query, int additionalRows, bool rapid = false)
    {
        Chord("LAlt+" + tab); Until(delegate { return Name("SelectionEditor").StartsWith(tab == "2" ? "orders.csv;" : tab == "3" ? "warehouse.csv;" : "trains.csv;", StringComparison.Ordinal); }, "express CSV opens");
        ExpressFind(query, rapid); Chord("LCtrl+L");
        Until(delegate { return Visible("SelectionFind"); }, "search remains visible after selecting a row");
        for (int i = 0; i < additionalRows; i++) Chord("LShift+Down");
        Chord("LCtrl+C"); Chord("LAlt+1"); Chord("LCtrl+V");
    }

    private static void CloseFieldMission(string id)
    {
        Key("Esc");
        Until(delegate { return Visible("SelectionResume"); }, "field mission paused");
        Invoke("SelectionLeave");
        Until(delegate { return Exists(id) && !Exists("SelectionResume"); }, "back to the same module");
    }

    private static void ExpectTerminalLine(string command)
    {
        // FieldScene exposes the real input after the history. Check it before
        // Enter clears it. Do not retry a keystroke or accept a truncated line.
        Until(() => SelectionMatches("FieldScene", node =>
            node.Current.HelpText.EndsWith(". " + command, StringComparison.Ordinal)),
            "PowerShell receives the exact " + command.Length + "-character line");
    }

    private static void CheckTerminalBasics()
    {
        const string first = "SelectionStart-field-basics-01";
        Invoke("HomeClass-terminal");
        Until(delegate { return Visible(first); }, "beginner terminal opens first");
        Check(SelectionMatches(first, node => node.Current.HelpText.Contains("pwd") &&
            node.Current.Name.Contains("4 шага")), "a lesson announces commands and step count without a visible command strip");
        CaptureReferenceFrame("live-terminal-catalog");
        for (int i = 1; i <= 10; i++)
            Check(Find("SelectionStart-field-basics-" + i.ToString("00")).Current.IsEnabled, "guided terminal lesson available");
        Invoke("TerminalCoursePractice");
        Until(delegate { return Visible("SelectionStart-field-terminal-01") && !Exists(first); }, "terminal practice is separate");
        Check(SelectionMatches("SelectionStart-field-terminal-01", node => node.Current.HelpText.Contains("PowerShell")),
            "practice discloses its environment to screen readers");
        CaptureReferenceFrame("live-terminal-practice-catalog");
        Invoke("TerminalCourseBasics");
        Until(delegate { return Visible(first); }, "terminal basics restored");
        Find(first).SetFocus(); Key("Enter");
        Until(delegate { return Visible("SelectionDemoSkip") && Visible("SelectionDemoStatus") &&
            SelectionMatches("TerminalCoachShell", node => node.Current.Name == "PowerShell"); }, "PowerShell walkthrough is playing");
        CaptureReferenceFrame("live-first-lesson");
        Key("F7");
        Until(delegate { return !Exists("SelectionDemoSkip") &&
            SelectionMatches("SelectionDemoKeys", node => node.Current.Name == "pwd" && !node.Current.IsOffscreen); },
            "handover shows the full command");
        CaptureReferenceFrame("live-command-ready");
        Key("F7");
        Until(delegate { return Visible("SelectionDemoSkip"); }, "replay available");
        Key("P"); Key("W"); Key("D");
        ExpectTerminalLine("pwd");
        Key("Enter");
        Until(delegate { return !Exists("SelectionDemoStatus") &&
            SelectionMatches("TerminalCoachCommand", node => node.Current.Name.StartsWith("dir", StringComparison.Ordinal)); },
            "first key interrupts playback and pwd advances one step");
        Key("F1");
        Until(delegate { return SelectionMatches("TerminalCoachHelp", node => node.Current.Name.Contains("Get-ChildItem")); }, "help follows the current step");
        CaptureReferenceFrame("live-terminal-help");
        Key("F7");
        Until(delegate { return Visible("SelectionDemoSkip"); }, "second command can be demonstrated");
        Key("F7");
        Until(delegate { return !Exists("SelectionDemoSkip"); }, "second walkthrough can be skipped");
        EnterCharacters("dir");
        ExpectTerminalLine("dir");
        Key("Enter");
        Until(delegate { return SelectionMatches("TerminalCoachCommand", node => node.Current.Name.StartsWith("type ", StringComparison.Ordinal)); },
            "PowerShell offers a real file from the directory");
        string read = Name("TerminalCoachCommand").Split('↵')[0].Trim();
        Check(read.EndsWith(".txt", StringComparison.Ordinal) && read != "type ideas.txt", "first note is distinct from the independent task");
        Send(Character(read[0]));
        ExpectTerminalLine(read.Substring(0, 1));
        int[] instruction = Find("SelectionTask").GetRuntimeId();
        EnterCharacters(read.Substring(1));
        ExpectTerminalLine(read);
        Check(instruction.SequenceEqual(Find("SelectionTask").GetRuntimeId()),
              "typing leaves the terminal instruction and focus frame in place");
        CaptureReferenceFrame("live-command-complete");
        Key("Enter");
        Until(delegate { return SelectionMatches("SelectionTask", node => node.Current.Name.Contains("ideas.txt")); }, "last step asks for independent practice");
        const string independent = "type ideas.txt";
        Send(independent.SelectMany(Character).ToArray());
        ExpectTerminalLine(independent);
        Key("Enter");
        Until(delegate { return Visible("FieldResult") && Visible("TerminalCoachKeys"); }, "PowerShell lesson completed");
        Check(!Exists("SelectionDemoShow") && !Exists("SelectionDemoSkip"), "completed lesson has no inactive preview controls");
        CaptureReferenceFrame("live-terminal-finished");
        Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.Contains("2 / 10")) &&
            Visible("SelectionDemoSkip"); }, "Enter opens the second lesson and its own demonstration");
        CloseFieldMission("SelectionStart-field-basics-02");
        Key("Esc"); Until(delegate { return Visible("HomeClass-code"); }, "return from terminal to Live");
    }

    private static void CheckFieldBrowser()
    {
        Invoke("HomeClass-chrome");
        const string first = "SelectionStart-field-chrome-01";
        Until(delegate { return Visible(first); }, "Chrome has its own training catalog");
        Check(SelectionMatches(first, node => node.Current.HelpText.Contains("Ctrl+F") &&
            node.Current.Name.Contains("3 шага")), "browser card advertises its shortcut without repeating it on the tile");
        CaptureReferenceFrame("live-chrome-catalog");
        for (int i = 1; i <= 10; i++)
            Check(Find("SelectionStart-field-chrome-" + i.ToString("00")).Current.IsEnabled, "Chrome mission available");
        Check(!Exists("SelectionStart"), "VS Code drills stay out of Chrome");
        Find(first).SetFocus(); Key("Enter");
        Until(delegate { return Visible("SelectionTask") && Visible("FieldScene") && Find("FieldScene").Current.HelpText.Contains("Ночной эфир"); }, "live Chrome workspace");
        Chord("LCtrl+2"); Key("Home"); Key("Enter"); Chord("LCtrl+L");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("address: https://airtime.test/s")); }, "address is the selected screening");
        CaptureReferenceFrame("live-field-chrome-address");
        Chord("LCtrl+C"); Chord("LCtrl+1"); Chord("LCtrl+V");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Ночной эфир") && !node.Current.HelpText.Contains("address: ")) && Name("SelectionProgress").Contains("1 / 3"); }, "paste awaiting validation");
        CloseFieldMission(first);
        Key("Esc"); Until(delegate { return Visible("HomeClass-code"); }, "return from Chrome to the launcher");
    }

    private static void CheckFieldNotebook()
    {
        const string id = "SelectionStart-field-code-02";
        RevealSelectionLesson(id);
        Find(id).SetFocus(); Key("Enter");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Ячейка 1 из")) && Visible("SelectionTask"); }, "broadcast notebook is visible");
        var ticket = System.Text.RegularExpressions.Regex.Match(Name("SelectionTask"), @"panel_(\d+)").Groups[1].Value;
        Check(ticket.Length == 3, "use the actual exercise number");
        Chord("LAlt+2"); Key("F1");
        Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Contains("к строке ")); }, "target line available via F1");
        string source = System.Text.RegularExpressions.Regex.Match(Name("SelectionHint"), @"к строке (\d+)").Groups[1].Value;
        Check(source.Length > 0, "source line from the visible prompt");
        Chord("LCtrl+G");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("line: .")); }, "go-to-line input opens empty");
        string entered = "";
        foreach (char digit in source)
        {
            Key(digit.ToString());
            entered += digit;
            Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("line: " + entered + ".")); },
                "go-to-line shows " + entered);
        }
        Key("Enter"); Chord("LCtrl+L"); Chord("LCtrl+C");
        Chord("LAlt+1"); Chord("LCtrl+V"); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.Contains("2 / 4")); }, "copied Python cell executed");
        Key("Up");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Ячейка 1 из") &&
            node.Current.HelpText.Contains("panel_" + ticket) && node.Current.HelpText.Contains("✓")); }, "accepted value remains visible in notebook");
        CaptureReferenceFrame("live-field-notebook-cell");
        CloseFieldMission(id);
    }

    private static void CheckNightExpress()
    {
        RevealSelectionLesson("SelectionStart-night-express"); Find("SelectionStart-night-express").SetFocus(); Key("Enter");
        Until(delegate { return Visible("ExpressCell-0") && Name("SelectionProgress").StartsWith("0 / 4", StringComparison.Ordinal); }, "express opens from keyboard");
        Check(!Exists("ExpressCell-3"), "fourth cell is hidden before cargo is checked");
        Chord("LCtrl+Enter"); Until(delegate { return Name("SelectionProgress").StartsWith("1 / 4", StringComparison.Ordinal); }, "first cell runs");
        ExpressCopy("2", "417", 0); Chord("LCtrl+Enter"); Until(delegate { return Name("SelectionProgress").StartsWith("2 / 4", StringComparison.Ordinal); }, "order is checked");
        ExpressCopy("3", "071", 2); Chord("LCtrl+Enter"); Until(delegate { return Name("SelectionProgress").StartsWith("3 / 4", StringComparison.Ordinal) && Exists("ExpressCell-3"); }, "cargo is checked and fourth cell appears");
        ExpressCopy("4", "56", 0); Chord("LCtrl+Enter"); Until(delegate { return SelectionMatches("ExpressOutput-3", node => node.Current.Name.Contains("trains.csv")); }, "short train produces a visible error");
        ExpressCopy("4", "82", 0);
        var ctrl = Parse("LCtrl")[0]; var enter = Parse("Enter")[0]; Send(new[] { ctrl.Down(), enter.Down() });
        try { Until(delegate { return Visible("ExpressInvoice"); }, "invoice appears in the notebook"); Send(new[] { enter.Down(), enter.Down() }); Check(Visible("ExpressInvoice"), "held Ctrl+Enter does not restart the mission"); }
        finally { Send(new[] { enter.Up(), ctrl.Up() }); }
        CaptureReferenceFrame("night-express-invoice");
        Key("Enter"); Until(delegate { return Name("SelectionProgress").StartsWith("0 / 4", StringComparison.Ordinal); }, "Enter restarts after the invoice");
        Key("Esc"); Until(delegate { return Visible("SelectionResume"); }, "Escape pauses the restarted mission");
        Key("Enter"); Until(delegate { return Visible("ExpressCell-0"); }, "Enter resumes the paused mission");
        Chord("LCtrl+Enter"); Until(delegate { return Name("SelectionProgress").StartsWith("1 / 4", StringComparison.Ordinal); }, "restarted first cell runs");
        ExpressCopy("2", "417", 0, rapid: true); Chord("LCtrl+Enter"); Until(delegate { return Name("SelectionProgress").StartsWith("2 / 4", StringComparison.Ordinal); }, "restarted order is checked");
        ExpressCopy("3", "071", 2, rapid: true); Chord("LCtrl+Enter"); Until(delegate { return Name("SelectionProgress").StartsWith("3 / 4", StringComparison.Ordinal); }, "restarted cargo is checked");
        ExpressCopy("4", "82", 0, rapid: true); Chord("LCtrl+Enter"); Until(delegate { return Visible("ExpressInvoice"); }, "restarted invoice appears");
        Key("Esc"); Until(delegate { return Visible("SelectionStart-night-express"); }, "Escape returns from the invoice to the catalog");
    }

    internal static int CheckSelectionTraining(string executable, string destination)
    {
        int result = 1;
        bool? originalCapsLock = null;
        try
        {
            if (String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT")))
                throw new InvalidOperationException("A disposable profile is required.");
            if (SetThreadDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero)
                throw new InvalidOperationException("Cannot enable native DPI-aware capture.");
            evidenceDirectory = Directory.CreateDirectory(destination).FullName;
            app = Process.Start(new ProcessStartInfo(executable, "--qa --qa-home") {
                WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = false });
            Until(delegate { app.Refresh(); trainer = app.MainWindowHandle; return trainer != IntPtr.Zero; }, "owned training window", 45000);
            window = AutomationElement.FromHandle(trainer); Focus(); TypingProofClient.Fit(app, trainer);
            Until(delegate { return Visible("Dashboard-live") || Visible("HomeClass-code"); }, "dashboard or Live catalog");
            if (Visible("Dashboard-live")) Invoke("Dashboard-live");
            Until(delegate { return Visible("HomeClass-code"); }, "Live catalog");
            Check(Find("HomeClass-chrome").Current.IsEnabled, "Chrome practice is available");
            Check(Find("HomeClass-circle").Current.IsEnabled, "personal circuit is available");
            Invoke("LabDesktopProfile-windows");
            Until(delegate { return Name("LabDesktopProfile-windows").Contains("выбрано"); }, "Windows shortcuts selected");
            CheckTerminalBasics();
            CheckFieldBrowser();
            Invoke("HomeClass-code");
            Until(delegate { return Exists("SelectionStart"); }, "VS Code training list");
            foreach (string id in new[] { "run-cells", "definitions", "comments", "diagnostics", "quick-open" })
                Check(Exists("SelectionStart-" + id) && Find("SelectionStart-" + id).Current.IsEnabled, "lesson is available: " + id);
            FocusProbeWindow();
            Wait(100);
            originalNumLock = ProbeNumLock(); originalCapsLock = SelectionCapsLock();
            SetProbeNumLock(true); SetSelectionProbeCapsLock(false);
            Focus();
            CaptureReferenceFrame("selection-catalog");
            CheckNightExpress();
            CheckFieldNotebook();
            RevealSelectionLesson("SelectionStart"); Find("SelectionStart").SetFocus(); Key("Enter");
            Until(delegate { return Visible("SelectionEditor") && Visible("SelectionTask"); }, "selection editor opens from keyboard");
            if (Visible("SelectionDemoSkip")) Key("F7");
            Until(delegate { return !Exists("SelectionDemoStatus") && Visible("SelectionEditor"); }, "editor returns to manual input");
            Check(Visible("SelectionTab-main.py") && Visible("SelectionTab-source.py"), "both Python files have tabs");
            Check(Name("SelectionHint") == "F1 — подсказка", "only F1 is shown initially");
            CheckEditorOrigin("initial");
            CheckSelectionOverview(false);
            int[] surfaceId = Find("SelectionCodeSurface").GetRuntimeId();
            var ctrl = Parse("LCtrl")[0];
            Send(new[] { ctrl.Down(), ctrl.Up() });
            Check(surfaceId.SequenceEqual(Find("SelectionCodeSurface").GetRuntimeId()), "modifier press and release do not rebuild the editor");
            CheckEditorOrigin("after modifier");
            string beforeUnusedChord = Name("SelectionProgress");
            Chord("LCtrl+.");
            Check(Name("SelectionProgress") == beforeUnusedChord && surfaceId.SequenceEqual(Find("SelectionCodeSurface").GetRuntimeId()), "unused Ctrl+period preserves the editor and score");
            string progress = Name("SelectionProgress");
            var shift = Parse("LShift")[0];
            Send(new[] { shift.Down(), shift.Down(), shift.Down(), shift.Up() });
            Check(Name("SelectionProgress") == progress, "holding Shift and its repeated keydown does not change progress or errors");
            CaptureReferenceFrame("selection-editor");
            CheckSelectionCtrlAcrossFocus(progress);
            Send(new[] { ctrl.Down() });
            try
            {
                Key("Tab");
                Until(SelectionSwitcherOpen, "Ctrl+Tab opens a cancellable switcher");
                Key("Esc");
                Until(delegate { return !SelectionSwitcherOpen() && Visible("SelectionEditor"); }, "Escape closes only the switcher");
            }
            finally { Send(new[] { ctrl.Up() }); }
            Check(Name("SelectionEditor").StartsWith("source.py;", StringComparison.Ordinal) && Name("SelectionProgress") == progress,
                  "cancelled switching leaves the same file and score");
            Key("Tab"); Key("Enter");
            Until(delegate { return Visible("SelectionResume"); }, "keyboard focus and Enter open pause");
            Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "SelectionResume"; }, "resume receives focus");
            Key("Enter");
            Until(delegate { return Visible("SelectionEditor"); }, "keyboard resumes editor");
            var esc = Parse("Esc")[0];
            Send(new[] { esc.Down(), esc.Down(), esc.Down() });
            Until(delegate { return Visible("SelectionRestart"); }, "held Escape opens pause once");
            Send(new[] { esc.Up() });
            Check(Visible("SelectionResume") && !Visible("SelectionStart"), "held Escape does not leave the pause");
            Invoke("SelectionRestart");
            Until(delegate { return Visible("SelectionEditor") && Name("SelectionProgress").Contains("0 / 20"); }, "restart from first task");
            Key("Esc");
            Until(delegate { return Visible("SelectionResume"); }, "pause before returning to catalog");
            Key("Esc");
            Until(delegate { return Exists("SelectionStart"); }, "second Escape returns to catalog");
            Key("Esc");
            Until(delegate { return Visible("HomeClass-code"); }, "Escape in training list returns to Live");
            Invoke("HomeClass-code");
            Until(delegate { return Exists("SelectionStart"); }, "reopen VS Code training list");
            RevealSelectionLesson("SelectionStart"); Invoke("SelectionStart");
            Until(delegate { return Visible("SelectionEditor"); }, "fresh training after returning to catalog");
            Check(Name("SelectionHint") == "F1 — подсказка", "hint remains hidden before errors");
            Chord("LCtrl+C"); Chord("LCtrl+C");
            Until(() => SelectionMatches("SelectionHint", node => node.Current.Name != "F1 — подсказка"), "two empty copies reveal the hint");
            Check(Name("SelectionProgress").Contains("Ошибки: 0"), "empty copies do not count as errors");
            Key("Esc");
            Until(delegate { return Visible("SelectionRestart"); }, "pause before testing F1");
            Invoke("SelectionRestart");
            Until(delegate { return Visible("SelectionEditor"); }, "restart before testing F1");
            Key("F1");
            Until(() => SelectionMatches("SelectionHint", node => node.Current.Name != "F1 — подсказка"), "F1 opens the keyboard hint");
            Key("F1");
            Until(() => SelectionMatches("SelectionHint", node => node.Current.Name == "F1 — подсказка"), "F1 hides the keyboard hint");
            // Numeric keypad mode must not masquerade as cursor navigation.
            int numericCaret = SelectionOffset("caret");
            var numericRight = new Stroke(Parse("Right")[0].Scan, false);
            Send(new[] { numericRight.Down(), numericRight.Up() });
            Check(SelectionOffset("caret") == numericCaret && Name("SelectionProgress").Contains("Ошибки: 0"), "Num Lock keeps keypad digits from moving the caret or scoring an error");
            string keypadProgress = Name("SelectionProgress");
            foreach (string file in new[] { "source.py", "main.py" })
            {
                Until(() => SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith(file + ";", StringComparison.Ordinal)), "numeric keypad warning tested in " + file);
                foreach (string key in new[] { "PageUp", "PageDown" })
                {
                    var ctrlKey = Parse("LCtrl")[0]; var dedicated = Parse(key)[0]; var keypad = new Stroke(dedicated.Scan, false);
                    Send(new[] { ctrlKey.Down(), keypad.Down(), keypad.Up(), ctrlKey.Up() });
                    Until(() => SelectionMatches("SelectionHint", node => node.Current.Name.Contains("Num Lock")), "numeric mode explains Ctrl+" + key);
                    Check(Name("SelectionProgress") == keypadProgress && Name("SelectionEditor").StartsWith(file + ";", StringComparison.Ordinal), "numeric keypad does not switch tabs or change errors");
                }
                Chord("LCtrl+Tab");
            }
            Until(() => SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("source.py;", StringComparison.Ordinal)), "returned to source");
            // Exercise the physical keypad in navigation mode before selecting the target.
            SendSelectionNumLock(trainer);
            Chord("LCtrl+End");
            Until(() => SelectionMatches("SelectionEditor", node =>
                SelectionOffset(node.Current.HelpText, "caret") > numericCaret), "Ctrl+End moves past the initial target");
            Chord("LCtrl+Home");
            // UI Automation can still point at the editor from before Ctrl+Home.
            // Observe each destination, never accept an earlier key's pending repaint.
            Until(() => SelectionMatches("SelectionEditor", node =>
                node.Current.Name.StartsWith("source.py;", StringComparison.Ordinal) &&
                SelectionOffset(node.Current.HelpText, "caret") == 0), "Ctrl+Home reaches the start of source.py");
            foreach (string key in new[] { "Right", "Left", "Down", "Up" })
            {
                var dedicated = Parse(key)[0]; var keypad = new Stroke(dedicated.Scan, false);
                Send(new[] { keypad.Down(), keypad.Up() });
                Until(() => SelectionMatches("SelectionEditor", node =>
                {
                    string snapshot = node.Current.HelpText;
                    int caret = SelectionOffset(snapshot, "caret");
                    return SelectionOffset(snapshot, "anchor") == caret &&
                        (key == "Down" ? caret > 1 : caret == (key == "Right" ? 1 : 0));
                }), "keypad " + key + " reaches its destination with Num Lock off");
            }
            Check(SelectionOffset("caret") == 0, "opposite keypad movements return to the start");
            string beforeKeypadSwitch = Name("SelectionEditor");
            foreach (string key in new[] { "PageUp", "PageDown" })
            {
                var ctrlKey = Parse("LCtrl")[0]; var dedicated = Parse(key)[0]; var keypad = new Stroke(dedicated.Scan, false);
                Send(new[] { ctrlKey.Down(), keypad.Down(), keypad.Up(), ctrlKey.Up() });
                Until(() => SelectionMatches("SelectionEditor", node => node.Current.Name != beforeKeypadSwitch), "keypad " + key + " switches files");
                beforeKeypadSwitch = Name("SelectionEditor");
            }
            Check(Name("SelectionProgress").Contains("0 / 20") && Name("SelectionProgress").Contains("Ошибки: 0"), "keypad navigation does not change score");
            SendSelectionNumLock(trainer);
            Chord("LCtrl+L");
            Check(SelectionOffset("anchor") != SelectionOffset("caret"), "Ctrl+L selects the first target line");
            // Copy an intentionally incomplete fragment and paste twice to exercise real errors.
            Chord("LCtrl+Home");
            Chord("LShift+Right");
            Chord("LCtrl+C");
            Chord("LCtrl+Tab");
            Chord("LCtrl+V");
            Until(() => SelectionMatches("SelectionProgress", node => node.Current.Name.Contains("Ошибки: 1")), "wrong fragment counts as an error");
            Check(Name("SelectionHint") == "F1 — подсказка", "one incorrect insertion does not reveal the hint");
            Check(Name("SelectionClipboard") != "Буфер: пуст" && Name("SelectionDetails").Contains("не подходит"), "incorrect clipboard contents remain visible");
            Chord("LCtrl+V");
            Until(() => SelectionMatches("SelectionProgress", node => node.Current.Name.Contains("Ошибки: 2")) &&
                SelectionMatches("SelectionHint", node => node.Current.Name != "F1 — подсказка"), "second wrong insertion counts and reveals the hint");
            CheckEditorOrigin("hint visible");
            Chord("LCtrl+Tab");
            CompleteSelectionTasks();
            Check(Visible("SelectionArtifactTitle") && Visible("SelectionArtifactOutput"), "last project output is immediately visible");
            string finalTitle = Name("SelectionArtifactTitle");
            Check(Visible("SelectionArtifactCaption") && Find("SelectionArtifactCaption").Current.HelpText.Contains("step=4"),
                  "completed project caption appears in the report");
            string finalCaption = Name("SelectionArtifactCaption");
            CaptureReferenceFrame("selection-result");
            for (int project = 0; project < 5; project++)
            {
                string projectId = "SelectionProject-" + project;
                Find(projectId).SetFocus(); Key("Enter");
                Until(delegate { return SelectionMatches(projectId, item => item.Current.ItemStatus.Contains("Выбран")); },
                      "keyboard selects project " + project);
                string projectTitle = Name("SelectionArtifactTitle");
                Check(projectTitle.Length > 0 && Name(projectId).Contains(projectTitle), "full project name matches selection");
                if (project == 0)
                    Check(projectTitle != finalTitle && Name("SelectionArtifactCaption") != finalCaption,
                          "the first project has its own caption and title");
                Check(Name("SelectionArtifactOutput").Length > 0, "project outcome remains available without the code");
                CheckSelectionCodeDetails(project == 0);
            }
            // Enter and Space must reach both disclosure headers without a mouse,
            // even when a template replaces WPF's default expander chrome.
            Find("SelectionProject-4").SetFocus();
            foreach (string disclosure in new[] { "SelectionArtifactDetails", "SelectionResultDetails" })
            {
                var expandable = (ExpandCollapsePattern)Find(disclosure).GetCurrentPattern(ExpandCollapsePattern.Pattern);
                Key("Tab");
                Key("Enter");
                Until(() => expandable.Current.ExpandCollapseState == ExpandCollapseState.Expanded,
                      "Enter expands " + disclosure);
                Key("Space");
                Until(() => expandable.Current.ExpandCollapseState == ExpandCollapseState.Collapsed,
                      "Space collapses " + disclosure);
                Check(Visible("SelectionResult"), "keyboard disclosure keeps the results open: " + disclosure);
            }
            Find("SelectionRepeat").SetFocus(); Key("Enter");
            Until(delegate { return Visible("SelectionEditor") && Name("SelectionProgress").Contains("0 / 20"); }, "keyboard repeats training");
            Key("Esc"); Until(delegate { return Visible("SelectionLeave"); }, "pause before new lessons");
            Invoke("SelectionLeave"); Until(delegate { return Exists("SelectionStart-run-cells"); }, "new lesson catalog");
            foreach (string id in new[] { "run-cells", "definitions", "comments", "diagnostics", "quick-open" })
            {
                RevealSelectionLesson("SelectionStart-" + id);
                Invoke("SelectionStart-" + id);
                Until(delegate { return Visible("SelectionEditor") && Name("SelectionProgress").Contains("0 / 20"); }, "start " + id);
                Key("Esc"); Until(delegate { return Visible("SelectionRestart"); }, "pause " + id);
                Invoke("SelectionRestart");
                Until(delegate { return Visible("SelectionEditor") && Name("SelectionProgress").Contains("0 / 20"); }, "restart " + id);
                if (id == "diagnostics")
                {
                    var initialScore = Name("SelectionProgress");
                    Until(delegate { return Visible("SelectionDemoSkip"); }, "diagnostics walkthrough ready");
                    CaptureReferenceFrame("live-diagnostics-preview");
                    Key("Tab");
                    Until(delegate { return !Exists("SelectionDemoStatus") && Find("SelectionPause").Current.HasKeyboardFocus; }, "Tab focuses pause without an error");
                    CaptureReferenceFrame("live-diagnostics-pause-focus");
                    Chord("LShift+Tab");
                    Until(delegate { return !Find("SelectionPause").Current.HasKeyboardFocus; }, "Shift+Tab returns to the editor");
                    Check(initialScore == Name("SelectionProgress"), "focus navigation is not a diagnostic attempt");
                    Key("F8");
                    Until(delegate { return SelectionSolved(Name("SelectionProgress")) == 1; }, "move to first comma");
                    Chord("LShift+/");
                    Check(SelectionSolved(Name("SelectionProgress")) == 1 && Name("SelectionProgress").Contains("Ошибки: 1"),
                          "question mark in English does not fix a missing comma");
                    Key(",");
                    Until(delegate { return SelectionSolved(Name("SelectionProgress")) == 2; }, "comma repairs the marked gap");
                    CaptureReferenceFrame("selection-diagnostics");
                }
                if (id == "quick-open")
                {
                    Chord("LCtrl+P"); Until(delegate { return Visible("SelectionPickerQuery"); }, "quick file picker opens");
                    Chord("LShift+1");
                    Until(delegate { return Name("SelectionPickerQuery").Contains("!"); }, "the picker receives the actual shifted character");
                    Key("Backspace");
                    Send(Parse("Q").SelectMany(k => new[] { k.Down(), k.Up() }).Concat(Parse("W").SelectMany(k => new[] { k.Down(), k.Up() })).ToArray());
                    Until(delegate { return Name("SelectionPickerQuery").Contains("qw"); }, "fast search input updates the picker");
                    CaptureReferenceFrame("selection-search");
                    Key("Backspace"); Key("Backspace");
                    Until(delegate { return !Name("SelectionPickerQuery").Contains("q"); }, "search responds to deletions");
                    Key("Esc"); Until(delegate { return !Visible("SelectionPickerQuery") && Visible("SelectionEditor"); }, "Escape closes picker without pausing");
                    Check(SelectionSolved(Name("SelectionProgress")) == 1, "opening the picker records one step");
                    Chord("LCtrl+P"); Until(delegate { return Visible("SelectionPickerQuery"); }, "picker reopens after Escape");
                    Key("Esc"); Until(delegate { return !Visible("SelectionPickerQuery") && Visible("SelectionEditor"); }, "second Escape closes reopened picker");
                    Check(SelectionSolved(Name("SelectionProgress")) == 1, "reopening picker does not count twice");
                    Invoke("DashboardBrand"); Until(delegate { return Visible("Dashboard-live"); }, "brand returns to dashboard from a lesson");
                    Invoke("Dashboard-live"); Until(delegate { return Visible("HomeClass-code"); }, "Live opens from dashboard");
                    Invoke("HomeClass-code"); Until(delegate { return Exists("SelectionStart-quick-open"); }, "lesson catalog opens again");
                    RevealSelectionLesson("SelectionStart-quick-open"); Invoke("SelectionStart-quick-open");
                    Until(delegate { return Visible("SelectionEditor") && SelectionSolved(Name("SelectionProgress")) == 0; }, "dashboard exit resets the lesson");
                }
                Key("Esc"); Until(delegate { return Visible("SelectionLeave"); }, "leave " + id);
                Invoke("SelectionLeave"); Until(delegate { return Exists("SelectionStart-" + id); }, "return to catalog from " + id);
            }
            RevealSelectionLesson("SelectionStart-run-cells");
            Invoke("SelectionStart-run-cells");
            Until(delegate { return Visible("SelectionEditor"); }, "start cells completion run");
            for (int solved = 0; solved < 20; solved += 2)
            {
                string task = Name("SelectionTask");
                var tabs = window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                    .Cast<AutomationElement>().Where(x => x.Current.AutomationId.StartsWith("SelectionTab-", StringComparison.Ordinal))
                    .OrderBy(x => x.Current.BoundingRectangle.Left).ToArray();
                int tab = Array.FindIndex(tabs, x => task.Contains(x.Current.AutomationId.Substring("SelectionTab-".Length)));
                Check(tabs.Length == 4 && tab >= 0 && tab < 4, "task names a visible notebook tab");
                for (int i = 0; i < tabs.Length; i++)
                    Check(tabs[i].Current.Name.StartsWith((i + 1).ToString(), StringComparison.Ordinal), "notebook positions are visible");
                Chord("LAlt+" + (tab + 1));
                Until(delegate { return Name("SelectionTask").Contains("Выполните") && SelectionSolved(Name("SelectionProgress")) == solved + 1; }, "notebook opened by number and progress advances");
                if (solved == 0)
                {
                    Key("Tab");
                    Until(delegate { return Find("SelectionPause").Current.HasKeyboardFocus; }, "pause accepts keyboard focus before executing a cell");
                }
                Chord("LCtrl+Enter"); int expected = solved + 2;
                Until(delegate { return expected == 20 ? Exists("SelectionResult") : SelectionSolved(Name("SelectionProgress")) == expected; }, "cell advances progress");
                if (expected < 20)
                {
                    Check(Exists("SelectionChart"), "cell execution draws actual samples");
                    Check(Name("SelectionChart").Contains(expected % 4 == 2 ? "5 точек" : "10 точек"), "chart reflects the executed series");
                    if (expected <= 4) CaptureReferenceFrame("notebook-step-" + expected);
                    if (expected % 4 == 0)
                    {
                        Check(Visible("SelectionFeedback"), "project output is visible");
                        if (expected == 4) CaptureReferenceFrame("selection-cell-chart");
                        Key("Enter");
                        Until(delegate { return Name("SelectionTask").StartsWith("Откройте ", StringComparison.Ordinal); }, "next notebook pair is ready");
                    }
                }
            }
            Check(Exists("SelectionResult") && Exists("SelectionProject-4"), "five notebook projects complete");
            Check(Exists("SelectionNextLesson"), "completion offers the next lesson");
            Check(Name("SelectionResultHeadline").Length > 0 && Name("SelectionResultOutcome").Length > 0, "notebook story ending");
            CaptureReferenceFrame("selection-cell-result");
            CheckSelectionCodeDetails(false, true);
            Find("SelectionNextLesson").SetFocus(); Key("Enter");
            Until(delegate { return Visible("SelectionEditor") && Name("SelectionTask").Contains("определени") && SelectionSolved(Name("SelectionProgress")) == 0; }, "keyboard opens next lesson");
            Key("F12"); Until(delegate { return SelectionSolved(Name("SelectionProgress")) == 1 && Name("SelectionTask").Contains("Вернитесь"); }, "F12 follows the definition");
            Key("F1"); Until(delegate { return Name("SelectionHint").Contains("Alt + ←") && !Name("SelectionHint").Contains("Ctrl"); }, "Windows return hint matches selected profile");
            Key("F1");
            Chord("LAlt+Left"); Until(delegate { return SelectionSolved(Name("SelectionProgress")) == 2; }, "Windows Alt+Left returns to the call");
            Check(Name("SelectionTask").Contains("курсор"), "Back leaves the cursor on the call that opened the definition");
            Key("F12");
            Until(delegate { return SelectionSolved(Name("SelectionProgress")) == 2 && Name("SelectionProgress").Contains("Ошибки: 1"); },
                  "a second lookup requires moving to the second call");
            Key("Down");
            Until(delegate { return Name("SelectionTask").Contains("определению"); }, "Down reaches the next function name");
            Key("F12");
            Until(delegate { return SelectionSolved(Name("SelectionProgress")) == 3; }, "the second lookup follows the cursor");
            Chord("LAlt+Left");
            Until(delegate { return SelectionSolved(Name("SelectionProgress")) == 4; }, "both function results form one label");
            CaptureReferenceFrame("selection-return");
            Key("Esc"); Until(delegate { return Visible("SelectionRestart"); }, "pause next lesson");
            Invoke("SelectionRestart");
            Until(delegate { return Visible("SelectionEditor") && Name("SelectionTask").Contains("определени") && SelectionSolved(Name("SelectionProgress")) == 0; }, "repeat retains next lesson");
            Key("Esc"); Until(delegate { return Visible("SelectionLeave"); }, "pause before switching profile");
            Invoke("SelectionLeave"); Until(delegate { return Visible("SelectionCatalogBack"); }, "return to lesson catalog");
            Invoke("SelectionCatalogBack"); Until(delegate { return Visible("LabDesktopProfile-ubuntu"); }, "return to Live profile selector");
            Invoke("LabDesktopProfile-ubuntu"); Until(delegate { return Name("LabDesktopProfile-ubuntu").Contains("выбрано"); }, "Ubuntu shortcuts selected");
            Invoke("HomeClass-code"); Until(delegate { return Exists("SelectionStart-definitions"); }, "definitions available with Ubuntu shortcuts");
            RevealSelectionLesson("SelectionStart-definitions"); Invoke("SelectionStart-definitions");
            Until(delegate { return Visible("SelectionEditor") && Name("SelectionTask").Contains("определени"); }, "Ubuntu definitions open");
            Key("F12"); Until(delegate { return SelectionSolved(Name("SelectionProgress")) == 1; }, "Ubuntu F12 follows the definition");
            Key("F1"); Until(delegate { return Name("SelectionHint").Contains("Ctrl + Alt + −"); }, "Ubuntu return hint matches selected profile");
            Key("F1");
            Chord("LCtrl+LAlt+-"); Until(delegate { return SelectionSolved(Name("SelectionProgress")) == 2; }, "Ubuntu Ctrl+Alt+minus returns to the call");
            foreach (bool paused in new[] { false, true })
            {
                if (paused)
                {
                    Invoke("DashboardBrand"); Until(delegate { return Visible("Dashboard-live"); }, "home after updates");
                    Invoke("Dashboard-live"); Until(delegate { return Visible("HomeClass-code"); }, "open Live again");
                    Invoke("HomeClass-code"); Until(delegate { return Exists("SelectionStart"); }, "open VS Code again");
                    RevealSelectionLesson("SelectionStart"); Invoke("SelectionStart"); Until(delegate { return Visible("SelectionEditor"); }, "new selection lesson");
                    Key("Esc"); Until(delegate { return Visible("SelectionLeave"); }, "pause before opening updates");
                }
                Invoke("ReferenceNav-updates");
                Until(delegate { return Visible("AppUpdateStatus") && !Visible("SelectionEditor"); }, "updates replace the editor");
                Key("F1"); Wait(180);
                Check(Visible("AppUpdateStatus") && !Visible("SelectionEditor") && !Visible("SelectionLeave"), "updates release lesson input on both active and paused routes");
            }
            // The owned runner has a 1024-DIP client. An 80% UI scale exposes the wide
            // layout without resizing the desktop or changing the user's settings.
            Invoke("ReferenceNav-settings");
            Until(delegate { return Exists("StudioInterfaceScale"); }, "scale setting in the isolated profile");
            Find("StudioInterfaceScale").SetFocus(); Key("Home");
            for (int step = 0; step < 5; step++) Key("Down");
            var scaleChoice = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
            Check(scaleChoice.Current.GetSelection().Any(item => item.Current.Name == "80%"), "wide 80-percent layout selected");
            Invoke("DashboardBrand"); Until(delegate { return Visible("Dashboard-live"); }, "back home after scaling");
            Invoke("Dashboard-live"); Until(delegate { return Visible("HomeClass-code"); }, "open wide Live");
            Invoke("HomeClass-code"); Until(delegate { return Exists("SelectionStart"); }, "open wide lesson catalog");
            RevealSelectionLesson("SelectionStart"); Invoke("SelectionStart"); Until(delegate { return Visible("SelectionEditor"); }, "open wide editor");
            CheckSelectionOverview(true);
            CaptureReferenceFrame("selection-wide-overview");
            // On a small monitor the application fits the chosen scale to 960x620 DIP.
            // Test the user choices against the fitted, real client, including access
            // to both documents and the first keyboard operation.
            foreach (int percent in new[] { 100, 125 })
            {
                Invoke("DashboardBrand"); Until(delegate { return Visible("Dashboard-live"); }, "home before checking scale");
                Invoke("ReferenceNav-settings");
                Until(delegate { return Exists("StudioInterfaceScale"); }, "scale setting reachable for " + percent);
                Find("StudioInterfaceScale").SetFocus(); Key("End");
                for (int step = percent; step < 125; step += 5) Key("Up");
                var choice = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
                Check(choice.Current.GetSelection().Any(item => item.Current.Name == percent + "%"), "requested editor scale " + percent);
                Invoke("DashboardBrand"); Until(delegate { return Visible("Dashboard-live"); }, "scaled home");
                Invoke("Dashboard-live"); Until(delegate { return Visible("HomeClass-code"); }, "scaled Live");
                Invoke("HomeClass-code"); Until(delegate { return Exists("SelectionStart"); }, "scaled lesson catalog");
                RevealSelectionLesson("SelectionStart"); Invoke("SelectionStart");
                Until(delegate { return Visible("SelectionEditor") && Visible("SelectionTask") && Visible("SelectionTab-main.py") && Visible("SelectionTab-source.py"); },
                      "editor and both tabs at " + percent);
                CheckEditorOrigin("scaled " + percent);
                Chord("LCtrl+L");
                Until(delegate { return Name("SelectionTask").Contains("Скопируйте"); }, "text can be selected at " + percent);
                CaptureReferenceFrame("selection-editor-" + percent);
                Key("Esc"); Until(delegate { return Visible("SelectionLeave"); }, "pause before scaled express"); Invoke("SelectionLeave");
                Until(delegate { return Visible("SelectionStart-night-express"); }, "scaled express catalog");
                Find("SelectionStart-night-express").SetFocus(); Key("Enter");
                Until(delegate { return Visible("ExpressCell-0") && Visible("SelectionTab-trains.csv") && Visible("SelectionProgress"); }, "express controls fit at " + percent);
                var workspaceBounds = Find("SelectionEditor").Current.BoundingRectangle;
                var lastTabBounds = Find("SelectionTab-trains.csv").Current.BoundingRectangle;
                Check(workspaceBounds.Width > 200 && workspaceBounds.Height > 150 && lastTabBounds.Right <= window.Current.BoundingRectangle.Right, "express workspace and tabs remain readable at " + percent);
                Chord("LCtrl+Enter"); Until(delegate { return Name("SelectionProgress").StartsWith("1 / 4", StringComparison.Ordinal); }, "express keyboard at " + percent);
                CaptureReferenceFrame("night-express-" + percent);
                Key("Esc"); Until(delegate { return Visible("SelectionLeave"); }, "pause scaled express"); Invoke("SelectionLeave");
                Until(delegate { return Visible("SelectionStart-night-express"); }, "leave scaled express");
            }
            Console.WriteLine("PASS native WPF selection: legacy assembly and new lessons, including 20 notebook steps");
            result = 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            try { if (app != null && trainer != IntPtr.Zero) CaptureReferenceFrame("selection-failure"); }
            catch (Exception capture) { Console.Error.WriteLine(capture.Message); }
        }
        finally
        {
            if (focusProbe != IntPtr.Zero)
            {
                try
                {
                    if (originalNumLock.HasValue)
                    {
                        FocusProbeWindow();
                        Wait(100);
                        SetProbeNumLock(originalNumLock.Value);
                        Check(ProbeNumLock() == originalNumLock.Value, "restored the original Num Lock state");
                    }
                    if (originalCapsLock.HasValue)
                    {
                        FocusProbeWindow(); Wait(100); SetSelectionProbeCapsLock(originalCapsLock.Value);
                        Check(SelectionCapsLock() == originalCapsLock.Value, "restored the original Caps Lock state");
                    }
                }
                catch (Exception error) { Console.Error.WriteLine(error); result = 1; }
                finally { DestroyWindow(focusProbe); }
            }
            if (app != null && !app.HasExited) { app.Kill(); app.WaitForExit(4000); }
        }
        return result;
    }
}
internal static class SelectionTrainingSmokeMain
{
    [STAThread] public static int Main(string[] args)
    { return args.Length == 2 ? LiveUiSmoke.CheckSelectionTraining(Path.GetFullPath(args[0]), Path.GetFullPath(args[1])) : 2; }
}
