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
        if (!SelectionVisible(id))
        {
            var scroll = (ScrollPattern)Find("SelectionCatalogScroll").GetCurrentPattern(ScrollPattern.Pattern);
            for (int step = 0; step < 30 && !SelectionVisible(id) && scroll.Current.VerticallyScrollable; step++)
            {
                scroll.Scroll(ScrollAmount.NoAmount, ScrollAmount.SmallIncrement);
                Wait(50);
            }
        }
        Until(delegate { return SelectionVisible(id); }, "lesson card is visible: " + id);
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
        Until(delegate { return SelectionVisible("SelectionFind"); }, "search remains visible after selecting a row");
        for (int i = 0; i < additionalRows; i++) Chord("LShift+Down");
        Chord("LCtrl+C"); Chord("LAlt+1"); Chord("LCtrl+V");
    }

    private static void CloseFieldMission(string id)
    {
        Key("Esc");
        Until(delegate { return SelectionVisible("SelectionResume"); }, "field mission paused");
        Invoke("SelectionLeave");
        Until(delegate { return SelectionExists(id) && !SelectionExists("SelectionResume"); }, "back to the same module");
    }

    private static void ExpectTerminalLine(string command)
    {
        // FieldScene exposes the real input after the history. Check it before
        // Enter clears it. Do not retry a keystroke or accept a truncated line.
        Until(() => SelectionMatches("FieldScene", node =>
            node.Current.HelpText.EndsWith(". " + command, StringComparison.Ordinal)),
            "PowerShell receives the exact " + command.Length + "-character line");
    }

    private static bool SelectionVisible(string id)
    {
        try { return Visible(id); }
        catch (ElementNotAvailableException) { return false; }
    }
    private static bool SelectionExists(string id)
    {
        try { return Exists(id); }
        catch (ElementNotAvailableException) { return false; }
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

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
        Until(delegate { return SelectionVisible("SelectionWorkspace"); }, "editor workspace is available");
        var workspace = Find("SelectionWorkspace").Current.BoundingRectangle;
        var editor = Find("SelectionEditor").Current.BoundingRectangle;
        Console.WriteLine("METRIC workspace " + workspace.Width + " editor " + editor.Width);
        if (!wide)
        {
            Check(!SelectionVisible("SelectionPreview") && !SelectionVisible("SelectionPreviewViewport"), "compact workspace has no hidden overview controls");
            Check(editor.Width > 0 && Math.Abs(editor.Width - workspace.Width) <= 3, "the main editor fills the compact workspace");
            return;
        }
        Until(delegate { return SelectionVisible("SelectionPreviewViewport") && SelectionVisible("SelectionPreview") &&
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

    private static bool SelectionSwitcherOpen()
    {
        var title = new PropertyCondition(AutomationElement.NameProperty, "ОТКРЫТЫЕ РЕДАКТОРЫ");
        return window.FindFirst(TreeScope.Descendants, title) != null;
    }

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
            Until(() => SelectionVisible("SelectionResume"), "Live pauses on focus loss with Ctrl held");
            ReleaseProbeCtrl();
            SendTo(focusProbe, new[] { ctrl.Down() });
            Until(() => (GetAsyncKeyState(leftCtrl) & 0x8000) != 0, "the probe holds Ctrl");
            Focus();
            Check(SelectionVisible("SelectionResume"), "returning focus does not resume a Live lesson");
            Invoke("SelectionResume");
            Until(() => SelectionVisible("SelectionEditor") && !SelectionExists("SelectionResume"), "resume while holding the external Ctrl");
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

    private static void CheckActiveFrame(int total)
    {
        Until(delegate { return SelectionMatches("SelectionTask", node => !String.IsNullOrWhiteSpace(node.Current.Name)) &&
            SelectionMatches("SelectionProgress", node => node.Current.Name.Contains(" / " + total)) && SelectionVisible("SelectionPause"); },
            "one instruction, progress and pause are exposed");
        var bar = Find("SelectionProgress");
        object pattern;
        Check(bar.TryGetCurrentPattern(RangeValuePattern.Pattern, out pattern), "progress exposes RangeValue");
        var range = ((RangeValuePattern)pattern).Current;
        Check(range.Maximum == total && range.Value >= 0 && range.Value <= range.Maximum, "progress has valid accessible range");
        Check(!String.IsNullOrWhiteSpace(bar.Current.HelpText), "progress includes accessible detail");
        Check(!SelectionExists("SelectionDemoSkip"), "demonstration never starts without F7");
    }

    private static void CheckRequestedDemo()
    {
        string progress = Name("SelectionProgress");
        Key("F7");
        Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "F7 starts a demonstration");
        Key("F7");
        Until(delegate { return !SelectionVisible("SelectionDemoSkip") && SelectionMatches("SelectionProgress", node => node.Current.Name == progress); },
            "F7 skips without changing progress");
        Key("LShift");
        Until(delegate { return !SelectionExists("SelectionDemoShow") && SelectionMatches("SelectionProgress", node => node.Current.Name == progress); }, "manual input dismisses the handover without changing score");
    }

    private static void TerminalCommand(string command, int solved)
    {
        EnterCharacters(command); ExpectTerminalLine(command); Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith(solved + " / ", StringComparison.Ordinal)) ||
            (solved == 4 && (SelectionExists("FieldResult") || SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("0 / ", StringComparison.Ordinal)))); },
            "terminal accepted command " + command, 15000);
    }

    private static void ExerciseTerminal(string desktop, bool continuous)
    {
        Invoke("LabDesktopProfile-" + desktop);
        Until(delegate { return Name("LabDesktopProfile-" + desktop).Contains("выбрано"); }, "desktop profile " + desktop);
        Invoke("HomeClass-terminal");
        const string first = "SelectionStart-field-basics-01";
        Until(delegate { return SelectionVisible(first); }, "terminal basics catalog");
        Invoke(continuous ? "LiveTen" : "LiveSingle");
        Until(delegate { return Find(continuous ? "LiveTen" : "LiveSingle").Current.ItemStatus == "Выбрано"; }, "duration selected");
        RevealSelectionLesson(first); Invoke(first);
        Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "terminal workspace");
        CheckActiveFrame(4);
        if (continuous) Check(SelectionVisible("LivePracticeStatus") && Name("LivePracticeStatus").Contains("10:00"), "clock waits for first action");
        CheckRequestedDemo();
        Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => !String.IsNullOrWhiteSpace(node.Current.Name)); }, "F1 opens terminal help");
        Key("F1");
        TerminalCommand("pwd", 1);
        TerminalCommand(desktop == "windows" ? "dir" : "ls", 2);
        Until(delegate { return SelectionMatches("SelectionTask", node => node.Current.Name.Contains(".txt")); }, "note named in task");
        var match = System.Text.RegularExpressions.Regex.Match(Name("SelectionTask"), @"[A-Za-z0-9_-]+\.txt");
        Check(match.Success && match.Value != "followup.txt", "first actual note is identified");
        string reader = desktop == "windows" ? "type " : "cat ";
        TerminalCommand(reader + match.Value, 3);
        Until(delegate { return SelectionMatches("SelectionTask", node => node.Current.Name.Contains("followup.txt")); }, "follow-up note requested");
        TerminalCommand(reader + "followup.txt", 4);
        if (continuous)
        {
            Until(delegate { return SelectionVisible("LivePracticeStatus") && SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("0 / ", StringComparison.Ordinal)) && !SelectionExists("FieldResult"); },
                "next material starts immediately");
            Check(!SelectionExists("SelectionDemoSkip"), "following material also starts without demonstration");
            CaptureReferenceFrame("live-continuous-practice");
            Key("Esc"); Until(delegate { return SelectionVisible("LivePracticeFinish"); }, "pause offers early finish");
            Invoke("LivePracticeFinish");
            Until(delegate { return SelectionVisible("LivePracticeResult") && SelectionMatches("LivePracticeMetrics", node => node.Current.Name.Contains("Шаги  4")); }, "early finish counts four steps");
            Invoke("LivePracticeBack"); Until(delegate { return SelectionVisible(first); }, "continuous practice returns to catalog");
        }
        else
        {
            Until(delegate { return SelectionVisible("FieldResult"); }, "single terminal lesson finishes");
            Key("Enter");
            Until(delegate { return SelectionVisible("SelectionTask") && SelectionVisible("SelectionProgress") && !SelectionExists("FieldResult"); }, "next terminal lesson opens");
            Check(!SelectionExists("SelectionDemoSkip"), "next lesson has no automatic demonstration");
            CloseFieldMission("SelectionStart-field-basics-02");
        }
        Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "terminal returns to Live");
    }

    private static void CheckOtherFieldModes()
    {
        foreach (string appName in new[] { "windows", "workday", "circle" })
        {
            string card = "SelectionStart-field-" + appName + "-01";
            Invoke("HomeClass-" + appName); Until(delegate { return SelectionExists(card); }, appName + " catalog");
            Invoke("LiveSingle"); RevealSelectionLesson(card); Invoke(card);
            Until(delegate { return SelectionVisible("FieldScene") && SelectionMatches("SelectionTask", node => !String.IsNullOrWhiteSpace(node.Current.Name)) && SelectionVisible("SelectionProgress"); }, appName + " instruction and scene");
            Check(!SelectionExists("SelectionDemoSkip"), appName + " does not start demonstration"); CheckRequestedDemo();
            CloseFieldMission(card); Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, appName + " returns to Live");
        }
        Invoke("LabDesktopProfile-ubuntu"); Until(delegate { return Name("LabDesktopProfile-ubuntu").Contains("выбрано"); }, "Ubuntu profile for desktop exercise");
        Invoke("HomeClass-ubuntu"); const string ubuntu = "SelectionStart-field-ubuntu-01";
        Until(delegate { return SelectionExists(ubuntu); }, "Ubuntu catalog"); Invoke("LiveSingle"); RevealSelectionLesson(ubuntu); Invoke(ubuntu);
        Until(delegate { return SelectionVisible("FieldScene") && SelectionMatches("SelectionTask", node => !String.IsNullOrWhiteSpace(node.Current.Name)); }, "Ubuntu scene has an instruction");
        Check(!SelectionExists("SelectionDemoSkip"), "Ubuntu demonstration is optional"); CheckRequestedDemo(); CloseFieldMission(ubuntu);
        Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "Ubuntu returns to Live");
        Invoke("LabDesktopProfile-windows"); Until(delegate { return Name("LabDesktopProfile-windows").Contains("выбрано"); }, "Windows profile restored");
    }

    private static void CheckChromeFrame()
    {
        Invoke("HomeClass-chrome"); const string first = "SelectionStart-field-chrome-01";
        Until(delegate { return SelectionVisible(first); }, "Chrome catalog"); Invoke("LiveSingle");
        RevealSelectionLesson(first); Invoke(first);
        Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "Chrome workspace");
        CheckActiveFrame(7);
        Check(Name("SelectionTask").Contains("Вечерний сеанс"), "Chrome task identifies the destination");
        CheckRequestedDemo();
        string task = Name("SelectionTask");
        var names = System.Text.RegularExpressions.Regex.Matches(task, @"«([^»]+)»");
        var time = System.Text.RegularExpressions.Regex.Match(task, @"после (\d{2}:\d{2})");
        Check(names.Count >= 3 && time.Success, "task names screening and time");
        string wanted = names[names.Count - 1].Groups[1].Value;
        TimeSpan threshold = TimeSpan.Parse(time.Groups[1].Value);
        Chord("LCtrl+2"); Key("Home");
        bool found = false;
        for (int row = 0; row < 40; row++)
        {
            string summary = "";
            Until(delegate { return SelectionMatches("FieldScene", node => { summary = node.Current.HelpText; return summary.Contains("Выбрано:"); }); }, "selected schedule row");
            var selected = System.Text.RegularExpressions.Regex.Match(summary, @"Выбрано: ([^·]+) · ([^·]+) · (\d{2}:\d{2})");
            if (selected.Success && selected.Groups[2].Value.Trim() == wanted && TimeSpan.Parse(selected.Groups[3].Value) > threshold) { found = true; break; }
            Key("Down");
            Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText != summary); }, "schedule selection advances");
        }
        Check(found, "matching screening selected from visible rows");
        Key("Enter"); Chord("LCtrl+L");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("address: https://airtime.test/s")); }, "selected screening address");
        Chord("LCtrl+C"); Chord("LCtrl+1"); Chord("LCtrl+V"); Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 7", StringComparison.Ordinal)); }, "validated link advances the first step");
        CaptureReferenceFrame("live-field-chrome"); CloseFieldMission(first);
        Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "Chrome returns to Live");
    }

    private static void CheckNightExpress()
    {
        const string id = "SelectionStart-night-express";
        RevealSelectionLesson(id); Invoke(id);
        Until(delegate { return SelectionVisible("ExpressCell-0") && SelectionVisible("SelectionTask"); }, "express notebook opens");
        CheckActiveFrame(7); CheckRequestedDemo();
        Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 7", StringComparison.Ordinal)) && SelectionVisible("ExpressOutput-0"); }, "order is shown in first cell");
        ExpressCopy("2", "417", 0); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("2 / 7", StringComparison.Ordinal)); }, "first order accepted");
        ExpressCopy("3", "071", 2); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("3 / 7", StringComparison.Ordinal)); }, "all first cargo rows accepted");
        ExpressCopy("4", "56", 0); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("ExpressOutput-3", node => node.Current.Name.Contains("trains.csv")); }, "train with too few seats is rejected");
        ExpressCopy("4", "82", 0); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("4 / 7", StringComparison.Ordinal)); }, "first shipment sent");
        ExpressCopy("2", "432", 0, true); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("5 / 7", StringComparison.Ordinal)); }, "second order accepted");
        ExpressCopy("3", "115", 1, true); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("6 / 7", StringComparison.Ordinal)); }, "second cargo accepted");
        ExpressCopy("4", "92", 0, true);
        var ctrl = Parse("LCtrl")[0]; var enter = Parse("Enter")[0]; Send(new[] { ctrl.Down(), enter.Down() });
        try
        {
            Until(delegate { return SelectionVisible("ExpressInvoice"); }, "both shipments appear on the invoice");
            Send(new[] { enter.Down(), enter.Down() }); Check(SelectionVisible("ExpressInvoice"), "held Ctrl+Enter cannot restart result");
        }
        finally { Send(new[] { enter.Up(), ctrl.Up() }); }
        var all = window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
            .Cast<AutomationElement>().Select(x => x.Current.Name).ToArray();
        Check(all.Any(x => x.Contains("12 посылок")) && all.Any(x => x.Contains("10 посылок")), "both invoice rows use their own parcel labels");
        CaptureReferenceFrame("night-express-invoice");
        Key("Esc"); Until(delegate { return SelectionExists(id); }, "express returns to catalog");
    }

    private static void CheckNotebookFrame()
    {
        const string id = "SelectionStart-field-code-02";
        RevealSelectionLesson(id); Invoke(id);
        Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "notebook workspace");
        CheckActiveFrame(7);
        string task = Name("SelectionTask");
        Check(task.Contains("panels.py") && task.Contains("check.ipynb"), "notebook names source and destination");
        var match = System.Text.RegularExpressions.Regex.Match(task, @"panel_\d+");
        Check(match.Success, "notebook names the actual source symbol");
        Chord("LAlt+2");
        Chord("LCtrl+F"); EnterCharacters(match.Value); Key("Esc");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Выделенный текст: " + match.Value)); }, "search selects the matched word");
        Chord("LCtrl+L");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Выделенный текст: " + match.Value + " = ")); }, "Ctrl+L expands the match to its full line");
        Chord("LCtrl+C"); Chord("LCtrl+Tab"); Chord("LCtrl+V"); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 7", StringComparison.Ordinal)); }, "copied cell executes");
        CaptureReferenceFrame("live-field-notebook-cell"); CloseFieldMission(id);
    }

    private static void SelectSourceFragment()
    {
        if (!Name("SelectionEditor").StartsWith("source.py;", StringComparison.Ordinal))
        {
            Chord("RCtrl+Tab");
            Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("source.py;", StringComparison.Ordinal)); }, "source selected");
        }
        string target = Find("SelectionEditor").Current.HelpText;
        int start = SelectionOffset(target, "focusStart"), end = SelectionOffset(target, "focusEnd");
        int line = SelectionOffset(target, "focusLine"), column = SelectionOffset(target, "focusColumn");
        Check(start >= 0 && end > start, "target offsets are available");
        Chord("LCtrl+Home");
        Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "caret") == 0); }, "source starts at first character");
        var down = Parse("Down")[0]; var right = Parse("Right")[0];
        var movement = Enumerable.Range(0, line).SelectMany(i => new[] { down.Down(), down.Up() })
            .Concat(Enumerable.Range(0, column).SelectMany(i => new[] { right.Down(), right.Up() })).ToArray();
        if (movement.Length != 0) Send(movement);
        Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "caret") == start); }, "caret reaches the fragment start");
        var shift = Parse("LShift")[0];
        Send(new[] { shift.Down() }.Concat(Enumerable.Range(start, end - start).SelectMany(i => new[] { right.Down(), right.Up() })).Concat(new[] { shift.Up() }).ToArray());
        Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "anchor") == start && SelectionOffset(node.Current.HelpText, "caret") == end); },
            "physical keys select the highlighted fragment", 15000);
    }

    private static void CheckInputContinuity()
    {
        CheckEditorOrigin("initial"); CheckSelectionOverview(false);
        int[] surface = Find("SelectionCodeSurface").GetRuntimeId();
        var ctrl = Parse("LCtrl")[0]; Send(new[] { ctrl.Down(), ctrl.Up() });
        Check(surface.SequenceEqual(Find("SelectionCodeSurface").GetRuntimeId()), "modifier does not rebuild editor");
        string progress = Name("SelectionProgress");
        var shift = Parse("LShift")[0]; Send(new[] { shift.Down(), shift.Down(), shift.Down(), shift.Up() });
        Check(Name("SelectionProgress") == progress, "held Shift repeat leaves score unchanged");
        CheckSelectionCtrlAcrossFocus(progress);
        Send(new[] { ctrl.Down() });
        try { Key("Tab"); Until(SelectionSwitcherOpen, "Ctrl+Tab opens switcher"); Key("Esc"); Until(delegate { return !SelectionSwitcherOpen() && SelectionVisible("SelectionEditor"); }, "Escape closes switcher"); }
        finally { Send(new[] { ctrl.Up() }); }
        Check(Name("SelectionProgress") == progress && Name("SelectionEditor").StartsWith("source.py;", StringComparison.Ordinal), "cancelled switch preserves file and score");
        Key("Tab"); Key("Enter"); Until(delegate { return SelectionVisible("SelectionResume"); }, "keyboard opens pause");
        Key("Enter"); Until(delegate { return SelectionVisible("SelectionEditor"); }, "keyboard resumes");
        var esc = Parse("Esc")[0]; Send(new[] { esc.Down(), esc.Down(), esc.Down() });
        Until(delegate { return SelectionVisible("SelectionRestart"); }, "held Escape pauses once"); Send(new[] { esc.Up() });
        Check(SelectionVisible("SelectionResume") && !SelectionVisible("SelectionStart"), "repeat does not leave pause");
        Invoke("SelectionRestart"); Until(delegate { return SelectionVisible("SelectionEditor") && SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("0 / 20", StringComparison.Ordinal)); }, "restart after held Escape");
        int caret = SelectionOffset("caret");
        var keypad = new Stroke(Parse("Right")[0].Scan, false);
        Send(new[] { keypad.Down(), keypad.Up() });
        Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "caret") == caret + 1); }, "keypad navigates with Num Lock off");
        SendSelectionNumLock(trainer);
        int numeric = SelectionOffset("caret"); Send(new[] { keypad.Down(), keypad.Up() });
        Check(SelectionOffset("caret") == numeric && Name("SelectionProgress").Contains("Ошибки: 0"), "numeric keypad does not move caret or score an error");
        SendSelectionNumLock(trainer);
        Chord("LCtrl+Home"); Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "caret") == 0); }, "caret reset after keypad test");
    }

    private static void CheckSelectionRoute()
    {
        RevealSelectionLesson("SelectionStart"); Invoke("SelectionStart");
        Until(delegate { return SelectionVisible("SelectionEditor") && SelectionVisible("SelectionTask"); }, "fragment editor");
        CheckActiveFrame(20); CheckRequestedDemo(); CheckInputContinuity();
        Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Length > 0); }, "F1 shows a hint");
        Key("F1"); Until(delegate { return !SelectionVisible("SelectionHint"); }, "F1 hides the hint");
        Chord("LCtrl+Home"); Chord("LShift+Right"); Chord("LCtrl+C"); Chord("LCtrl+Tab");
        Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("main.py;", StringComparison.Ordinal)); }, "destination active");
        Chord("LCtrl+V");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.Contains("Ошибки: 1")); }, "first incorrect paste counted");
        string firstFeedback = SelectionVisible("SelectionHint") ? Name("SelectionHint") : "";
        Chord("LCtrl+V");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.Contains("Ошибки: 2")) && SelectionMatches("SelectionHint", node => node.Current.Name.Length > 0 && node.Current.Name != firstFeedback); }, "second incorrect paste reveals help");
        for (int solved = 0; solved < 20; solved++)
        {
            SelectSourceFragment(); Chord("RCtrl+C"); Chord("RCtrl+Tab");
            Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("main.py;", StringComparison.Ordinal)); }, "destination active for paste");
            Chord("RCtrl+V"); int expected = solved + 1;
            Until(delegate { return expected == 20 ? SelectionExists("SelectionResult") : SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith(expected + " / 20", StringComparison.Ordinal)); }, "correct fragment advances", 15000);
            if (expected < 20) Check(!SelectionExists("SelectionDemoSkip"), "new material does not start demonstration");
        }
        Until(delegate { return SelectionVisible("SelectionResultHeadline") && SelectionVisible("SelectionResultOutcome"); }, "fragment result");
        Check(Name("SelectionResultHeadline").Contains("Фрагменты перенесены") && Name("SelectionResultOutcome").Contains("Исходные файлы сохранены"), "result describes the actual artifact");
        CaptureReferenceFrame("selection-result");
        var details = (ExpandCollapsePattern)Find("SelectionResultDetails").GetCurrentPattern(ExpandCollapsePattern.Pattern);
        Check(details.Current.ExpandCollapseState == ExpandCollapseState.Collapsed, "statistics start collapsed");
        details.Expand(); Until(delegate { return SelectionExists("SelectionResultRow-0"); }, "shortcut statistics expand");
        Check(Name("SelectionResultRow-0").Contains("Ошибок:"), "statistics include actual errors");
        details.Collapse();
        for (int project = 0; project < 5; project++) Check(SelectionExists("SelectionProject-" + project), "completed project remains available");
        var source = (ExpandCollapsePattern)Find("SelectionArtifactDetails").GetCurrentPattern(ExpandCollapsePattern.Pattern);
        source.Expand(); Until(delegate { return SelectionMatches("SelectionArtifactCode", node => node.Current.Name.Length > 0); }, "saved source opens on request"); source.Collapse();
        Find("SelectionRepeat").SetFocus(); Key("Enter");
        Until(delegate { return SelectionVisible("SelectionEditor") && SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("0 / 20", StringComparison.Ordinal)); }, "repeat resets score");
        Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "pause selection"); Invoke("SelectionLeave");
        Until(delegate { return SelectionExists("SelectionStart-run-cells"); }, "editor catalog restored");
    }

    private static void CheckAdditionalEditorModes()
    {
        string[] ids = { "run-cells", "definitions", "comments", "diagnostics", "quick-open" };
        foreach (string id in ids)
        {
            string card = "SelectionStart-" + id;
            RevealSelectionLesson(card); Invoke(card);
            Until(delegate { return SelectionVisible("SelectionEditor") && SelectionVisible("SelectionTask"); }, id + " opens");
            CheckActiveFrame(20); CheckRequestedDemo();
            Key("Esc"); Until(delegate { return SelectionVisible("SelectionResume"); }, id + " pauses");
            Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, id + " demonstrates on request from pause");
            Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip"); }, id + " skips demonstration");
            if (id == "comments")
            {
                Chord("LCtrl+L");
                Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "anchor") != SelectionOffset(node.Current.HelpText, "caret")); }, "comments lesson selects a source line");
            }
            if (id == "diagnostics")
            {
                Key("F8"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 20", StringComparison.Ordinal)); }, "diagnostic navigates to error");
                Chord("LShift+/"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.Contains("Ошибки: 1")); }, "wrong punctuation is rejected");
                Key(","); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("2 / 20", StringComparison.Ordinal)); }, "comma repairs error");
            }
            if (id == "quick-open")
            {
                Chord("LCtrl+P"); Until(delegate { return SelectionVisible("SelectionPickerQuery"); }, "quick picker opens");
                uint owner; uint thread = GetWindowThreadProcessId(trainer, out owner);
                Check(owner == app.Id && thread != 0, "layout changes affect only the owned trainer");
                SetNativeLessonLayout(thread, "00000419", 0x0419); Key("Q");
                Until(delegate { return SelectionMatches("SelectionPickerQuery", node => node.Current.Name.Contains("й")); }, "Russian layout reaches picker");
                Key("Backspace"); Until(delegate { return SelectionMatches("SelectionPickerQuery", node => !node.Current.Name.Contains("й")); }, "Russian character is deleted");
                SetNativeLessonLayout(thread, "00000409", 0x0409);
                Send(Parse("Q").SelectMany(k => new[] { k.Down(), k.Up() }).Concat(Parse("W").SelectMany(k => new[] { k.Down(), k.Up() })).ToArray());
                Until(delegate { return SelectionMatches("SelectionPickerQuery", node => node.Current.Name.Contains("qw")); }, "fast search preserves both characters");
                Key("Esc"); Until(delegate { return !SelectionVisible("SelectionPickerQuery") && SelectionVisible("SelectionEditor"); }, "Escape closes picker without pausing");
            }
            if (id == "definitions")
            {
                Key("F12"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 20", StringComparison.Ordinal)); }, "definition opens");
                Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Contains("Alt + ←")); }, "Windows return hint"); Key("F1");
                Chord("LAlt+Left"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("2 / 20", StringComparison.Ordinal)); }, "Windows returns to call");
            }
            Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, id + " pauses again");
            Invoke("SelectionLeave"); Until(delegate { return SelectionExists(card); }, id + " returns to catalog");
        }
    }

    private static void CheckNotebookCompletion()
    {
        const string id = "SelectionStart-run-cells";
        RevealSelectionLesson(id); Invoke(id); Until(delegate { return SelectionVisible("SelectionEditor"); }, "notebook series opens");
        for (int solved = 0; solved < 20; solved += 2)
        {
            string task = Name("SelectionTask");
            var tabs = window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                .Cast<AutomationElement>().Where(x => x.Current.AutomationId.StartsWith("SelectionTab-", StringComparison.Ordinal))
                .OrderBy(x => x.Current.BoundingRectangle.Left).ToArray();
            int tab = Array.FindIndex(tabs, x => task.Contains(x.Current.AutomationId.Substring("SelectionTab-".Length)));
            Check(tabs.Length == 4 && tab >= 0, "task names a notebook tab");
            Chord("LAlt+" + (tab + 1)); int opened = solved + 1;
            Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith(opened + " / 20", StringComparison.Ordinal)); }, "notebook selected by number");
            Chord("LCtrl+Enter"); int expected = solved + 2;
            Until(delegate { return expected == 20 ? SelectionExists("SelectionResult") : SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith(expected + " / 20", StringComparison.Ordinal)); }, "cell output advances series", 15000);
            if (expected < 20) Check(!SelectionExists("SelectionDemoSkip"), "next material needs no confirmation or demonstration");
        }
        Check(SelectionExists("SelectionProject-4") && SelectionExists("SelectionNextLesson"), "notebook series records five projects and next lesson");
        Find("SelectionNextLesson").SetFocus(); Key("Enter");
        Until(delegate { return SelectionVisible("SelectionEditor") && SelectionMatches("SelectionTask", node => node.Current.Name.Contains("определени")); }, "next lesson opens");
        Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "pause next lesson"); Invoke("SelectionLeave");
        Until(delegate { return SelectionExists("SelectionStart-definitions"); }, "editor catalog restored after series");
    }

    private static void CheckProfileAndNavigation()
    {
        Invoke("SelectionCatalogBack"); Until(delegate { return SelectionVisible("LabDesktopProfile-ubuntu"); }, "profile selector returns");
        Invoke("LabDesktopProfile-ubuntu"); Until(delegate { return Name("LabDesktopProfile-ubuntu").Contains("выбрано"); }, "Ubuntu profile selected");
        Invoke("HomeClass-code"); Until(delegate { return SelectionExists("SelectionStart-definitions"); }, "Ubuntu editor catalog");
        RevealSelectionLesson("SelectionStart-definitions"); Invoke("SelectionStart-definitions");
        Until(delegate { return SelectionVisible("SelectionEditor"); }, "Ubuntu definitions open");
        Key("F12"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 20", StringComparison.Ordinal)); }, "Ubuntu definition opens");
        Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Contains("Ctrl + Alt + −")); }, "Ubuntu return hint"); Key("F1");
        Chord("LCtrl+LAlt+-"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("2 / 20", StringComparison.Ordinal)); }, "Ubuntu returns to call");
        foreach (bool paused in new[] { false, true })
        {
            if (paused)
            {
                Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home after updates");
                Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "Live home");
                Invoke("HomeClass-code"); Until(delegate { return SelectionExists("SelectionStart"); }, "editor catalog");
                RevealSelectionLesson("SelectionStart"); Invoke("SelectionStart"); Until(delegate { return SelectionVisible("SelectionEditor"); }, "editor reopens");
                Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "pause before updates");
            }
            Invoke("ReferenceNav-updates"); Until(delegate { return SelectionVisible("AppUpdateStatus") && !SelectionVisible("SelectionEditor"); }, "updates close active or paused session");
            Key("F1"); Check(SelectionVisible("AppUpdateStatus") && !SelectionVisible("SelectionLeave"), "session input released after navigation");
        }
    }

    private static void CheckScaleLayouts()
    {
        foreach (int percent in new[] { 80, 100, 125 })
        {
            Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home before scaling");
            Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "scale setting available");
            Find("StudioInterfaceScale").SetFocus(); Key("End");
            for (int step = percent; step < 125; step += 5) Key("Up");
            var choice = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
            Check(choice.Current.GetSelection().Any(item => item.Current.Name == percent + "%"), "selected scale " + percent);
            Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "scaled home");
            Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "scaled Live");
            Invoke("HomeClass-code"); Until(delegate { return SelectionExists("SelectionStart"); }, "scaled editor catalog");
            RevealSelectionLesson("SelectionStart"); Invoke("SelectionStart");
            Until(delegate { return SelectionVisible("SelectionEditor") && SelectionVisible("SelectionTask") && SelectionVisible("SelectionTab-main.py") && SelectionVisible("SelectionTab-source.py"); }, "editor and tabs fit at " + percent);
            CheckEditorOrigin("scale " + percent);
            if (percent == 80) CheckSelectionOverview(true);
            Chord("LCtrl+L"); Until(delegate { return SelectionMatches("SelectionTask", node => node.Current.Name.Contains("Скопируйте")); }, "selection works at " + percent);
            CaptureReferenceFrame("selection-editor-" + percent);
            Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "pause scaled editor"); Invoke("SelectionLeave");
            Until(delegate { return SelectionExists("SelectionStart-night-express"); }, "scaled express catalog");
            RevealSelectionLesson("SelectionStart-night-express"); Invoke("SelectionStart-night-express");
            Until(delegate { return SelectionVisible("ExpressCell-0") && SelectionVisible("SelectionTab-trains.csv") && SelectionVisible("SelectionProgress"); }, "express controls fit at " + percent);
            var bounds = Find("SelectionEditor").Current.BoundingRectangle;
            Check(bounds.Width > 200 && bounds.Height > 150 && Find("SelectionTab-trains.csv").Current.BoundingRectangle.Right <= window.Current.BoundingRectangle.Right, "express remains readable at " + percent);
            Chord("LCtrl+Enter"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 7", StringComparison.Ordinal)); }, "express keyboard at " + percent);
            CaptureReferenceFrame("night-express-" + percent);
            Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "pause scaled express"); Invoke("SelectionLeave");
            Until(delegate { return SelectionExists("SelectionStart-night-express"); }, "leave scaled express");
        }
    }

    private static void RestoreProbeLocks(bool? numLock, bool? capsLock)
    {
        if (focusProbe == IntPtr.Zero || (!numLock.HasValue && !capsLock.HasValue)) return;
        SetForegroundWindow(focusProbe);
        var deadline = Stopwatch.StartNew();
        while (GetForegroundWindow() != focusProbe && deadline.ElapsedMilliseconds < 3000) Wait(30);
        if (GetForegroundWindow() != focusProbe) throw new InvalidOperationException("Cannot focus the owned probe to restore keyboard locks.");
        foreach (var item in new[] { Tuple.Create(0x90, numLock), Tuple.Create(0x14, capsLock) })
        {
            if (!item.Item2.HasValue || ((GetKeyState(item.Item1) & 1) != 0) == item.Item2.Value) continue;
            var inputs = new[] {
                new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { Key = (ushort)item.Item1 } } },
                new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { Key = (ushort)item.Item1, Flags = 2 } } }
            };
            if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input))) != inputs.Length) throw new InvalidOperationException("Cannot restore keyboard lock.");
            Wait(150);
            if (((GetKeyState(item.Item1) & 1) != 0) != item.Item2.Value) throw new InvalidOperationException("Keyboard lock was not restored.");
        }
    }

    private static void CheckOwnedWindowClose(string executable)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (attempt > 0)
            {
                app = Process.Start(new ProcessStartInfo(executable, "--qa --qa-home") { WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = false });
                Until(delegate { app.Refresh(); trainer = app.MainWindowHandle; return trainer != IntPtr.Zero; }, "restarted owned trainer", 45000);
                window = AutomationElement.FromHandle(trainer); Focus(); TypingProofClient.Fit(app, trainer);
                Until(delegate { return SelectionVisible("Dashboard-live") || SelectionExists("HomeClass-code"); }, "restarted home");
                if (SelectionVisible("Dashboard-live")) Invoke("Dashboard-live");
                Until(delegate { return SelectionVisible("HomeClass-code"); }, "restarted Live");
                Invoke("HomeClass-code"); Until(delegate { return SelectionExists("SelectionStart"); }, "restarted editor catalog");
            }
            RevealSelectionLesson("SelectionStart"); Invoke("SelectionStart");
            Until(delegate { return SelectionVisible("SelectionEditor"); }, "editor before closing");
            if (attempt == 1) { Key("Esc"); Until(delegate { return SelectionVisible("SelectionResume"); }, "pause before closing"); }
            RequestClose();
            Check(app.WaitForExit(10000), (attempt == 0 ? "active" : "paused") + " Live window closes and releases its process");
        }
    }

    internal static int CheckSelectionTraining(string executable, string destination)
    {
        int result = 1; bool? originalCapsLock = null;
        uint inputThread = 0; IntPtr previousLayout = IntPtr.Zero;
        try
        {
            if (String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT")))
                throw new InvalidOperationException("A disposable profile is required.");
            if (SetThreadDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero) throw new InvalidOperationException("Cannot enable native DPI-aware capture.");
            evidenceDirectory = Directory.CreateDirectory(destination).FullName;
            app = Process.Start(new ProcessStartInfo(executable, "--qa --qa-home") { WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = false });
            Until(delegate { app.Refresh(); trainer = app.MainWindowHandle; return trainer != IntPtr.Zero; }, "owned training window", 45000);
            window = AutomationElement.FromHandle(trainer); Focus(); TypingProofClient.Fit(app, trainer);
            uint process; inputThread = GetWindowThreadProcessId(trainer, out process);
            Check(process == app.Id && inputThread != 0, "keyboard layout belongs to owned trainer");
            previousLayout = GetKeyboardLayout(inputThread); SetNativeLessonLayout(inputThread, "00000409", 0x0409);
            Until(delegate { return SelectionVisible("Dashboard-live") || SelectionExists("HomeClass-code"); }, "dashboard or Live");
            if (SelectionVisible("Dashboard-live")) Invoke("Dashboard-live");
            Until(delegate { return SelectionVisible("HomeClass-code"); }, "Live home");
            FocusProbeWindow(); Wait(100); originalNumLock = ProbeNumLock(); originalCapsLock = SelectionCapsLock();
            SetProbeNumLock(false); SetSelectionProbeCapsLock(false); Focus();
            ExerciseTerminal("windows", true);
            ExerciseTerminal("ubuntu", false);
            Invoke("LabDesktopProfile-windows"); Until(delegate { return Name("LabDesktopProfile-windows").Contains("выбрано"); }, "Windows profile restored");
            CheckOtherFieldModes(); CheckChromeFrame();
            Invoke("HomeClass-code"); Until(delegate { return SelectionExists("SelectionStart"); }, "VS Code catalog");
            Invoke("LiveSingle");
            CheckNightExpress(); CheckNotebookFrame(); CheckSelectionRoute(); CheckAdditionalEditorModes(); CheckNotebookCompletion(); CheckProfileAndNavigation(); CheckScaleLayouts();
            FocusProbeWindow(); Wait(100); SetProbeNumLock(originalNumLock.Value); SetSelectionProbeCapsLock(originalCapsLock.Value);
            originalNumLock = null; originalCapsLock = null; Focus();
            if (previousLayout != IntPtr.Zero) { SendMessage(trainer, 0x50, IntPtr.Zero, previousLayout); previousLayout = IntPtr.Zero; }
            CheckOwnedWindowClose(executable);
            Console.WriteLine("PASS: native Windows Live tasks, F1/F7, continuous practice, Chrome, notebook and 20 fragments"); result = 0;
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
                    RestoreProbeLocks(originalNumLock, originalCapsLock);
                }
                catch (Exception error) { Console.Error.WriteLine(error); result = 1; }
                finally { DestroyWindow(focusProbe); }
            }
            if (app != null && !app.HasExited)
            {
                if (previousLayout != IntPtr.Zero) SendMessage(trainer, 0x50, IntPtr.Zero, previousLayout);
                app.Kill(); app.WaitForExit(4000);
            }
        }
        return result;
    }
}
internal static class SelectionTrainingSmokeMain
{
    [STAThread] public static int Main(string[] args)
    { return args.Length == 2 ? LiveUiSmoke.CheckSelectionTraining(Path.GetFullPath(args[0]), Path.GetFullPath(args[1])) : 2; }
}
