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
            if (parts.Length == 2 && parts[0].Trim() == field) return int.Parse(parts[1]);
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

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    private static void CheckNotebookMouseSelection(int percent)
    {
        var bounds = Find("SelectionEditor").Current.BoundingRectangle;
        var windowBounds = window.Current.BoundingRectangle;
        double dpi = GetDpiForWindow(trainer) / 96.0;
        double fit = Math.Min(percent / 100.0, Math.Min(windowBounds.Width / dpi / 960.0, windowBounds.Height / dpi / 620.0));
        double unit = dpi * Math.Max(.35, fit);
        int x = (int)Math.Round(bounds.Left + 78 * unit), y = (int)Math.Round(bounds.Top + 56 * unit);
        int end = (int)Math.Round(bounds.Left + 125 * unit);
        Check(end < bounds.Right && y < bounds.Bottom, "notebook text is inside the visible surface");
        if (GetForegroundWindow() != trainer || app.HasExited) throw new InvalidOperationException("Notebook pointer lost QA foreground.");
        if (!SetCursorPos(x, y)) throw new InvalidOperationException("Cannot position notebook pointer.");
        Wait(80);
        var down = new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 2 } } };
        var up = new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 4 } } };
        if (SendInput(1, new[] { down }, Marshal.SizeOf(typeof(Input))) != 1) throw new InvalidOperationException("Cannot press notebook pointer.");
        try
        {
            Wait(100);
            if (!SetCursorPos(end, y)) throw new InvalidOperationException("Cannot drag notebook pointer.");
            Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains("editing=True") &&
                SelectionOffset(node.Current.HelpText, "anchor") != SelectionOffset(node.Current.HelpText, "caret")); }, "mouse drag selects real cell text");
        }
        finally { SendInput(1, new[] { up }, Marshal.SizeOf(typeof(Input))); }
        Key("Esc");
        Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains("editing=True") &&
            SelectionOffset(node.Current.HelpText, "anchor") == SelectionOffset(node.Current.HelpText, "caret")); }, "Escape clears dragged text selection");
        Key("Esc");
        Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains("editing=False")); }, "Escape returns to the cell container");
    }

    private static void ExpressCopy(string tab, string query, int additionalRows, bool rapid = false)
    {
        Chord("LAlt+" + tab); Until(delegate { return Name("SelectionEditor").StartsWith(tab == "2" ? "orders.csv;" : tab == "3" ? "warehouse.csv;" : "trains.csv;", StringComparison.Ordinal); }, "express CSV opens");
        ExpressFind(query, rapid); Key("Esc");
        Until(delegate { return !SelectionVisible("SelectionFind"); }, "search closes before selecting CSV rows");
        Chord("LCtrl+L");
        for (int i = 0; i < additionalRows; i++) Chord("LCtrl+L");
        Chord("LCtrl+C"); Chord("LAlt+1");
        Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains(";target=")); }, "notebook restored");
        string help = Find("SelectionEditor").Current.HelpText;
        int selected = SelectionOffset(help, "selected"), target = SelectionOffset(help, "target");
        Check(target >= 0, "target cell exists");
        if (help.Contains("editing=True"))
        {
            Key("Esc");
            if (Find("SelectionEditor").Current.HelpText.Contains("editing=True")) Key("Esc");
        }
        while (selected != target)
        {
            Key(selected < target ? "Down" : "Up");
            selected += selected < target ? 1 : -1;
            int expected = selected;
            Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "selected") == expected); }, "target cell navigation");
        }
        help = Find("SelectionEditor").Current.HelpText;
        int sourceStart = help.IndexOf(";source=", StringComparison.Ordinal), sourceEnd = help.IndexOf(";outputs=", StringComparison.Ordinal);
        Check(sourceStart >= 0 && sourceEnd > sourceStart, "cell source exposed");
        string source = help.Substring(sourceStart + 8, sourceEnd - sourceStart - 8);
        int firstLine = source.IndexOf('\n'), closing = source.LastIndexOf("\n\"\"\"", StringComparison.Ordinal);
        Check(firstLine >= 0 && closing >= firstLine, "cell has multiline data template");
        string payload = source.Substring(firstLine + 1, Math.Max(0, closing - firstLine - 1));
        Key("Enter"); Chord("LCtrl+Home"); Key("Down");
        for (int i = 0; i < payload.Count(c => c == '\n'); i++) Chord("LShift+Down");
        if (payload.Length > 0) Chord("LShift+End");
        Chord("LCtrl+V");
        Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains("editing=True")); }, "paste occurs in cell editor");
    }

    private static void CloseFieldMission(string id)
    {
        Key(SelectionMatches("SelectionPause", node => node.Current.Name == "Пауза · F9") ? "F9" : "Esc");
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

    private static AutomationElement AircheckElement(AutomationElement dialog, string id)
    {
        return dialog.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
    }

    private static bool AircheckMatches(AutomationElement dialog, string id, Func<AutomationElement, bool> condition)
    {
        try { var item = AircheckElement(dialog, id); return item != null && item.Current.ProcessId == app.Id && condition(item); }
        catch (ElementNotAvailableException) { return false; }
    }
    private static void AircheckChord(AutomationElement dialog, string chord)
    {
        IntPtr handle = new IntPtr(dialog.Current.NativeWindowHandle);
        Until(delegate { return GetForegroundWindow() == handle; }, "archive foreground");
        var keys = Parse(chord);
        SendTo(handle, keys.Select(key => key.Down()).Concat(keys.Reverse().Select(key => key.Up())).ToArray()); Wait(110);
    }
    private static void AircheckSeek(AutomationElement dialog, int target)
    {
        AircheckChord(dialog, "Home");
        for (int i = 0; i < target / 30; i++) AircheckChord(dialog, "Shift+Right");
        for (int i = 0; i < target % 30; i++) AircheckChord(dialog, "Right");
        Until(delegate { return AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name.Contains(target.ToString("0000"))); }, "archive reaches frame " + target);
    }
    private static AutomationElement WaitAircheck()
    {
        AutomationElement dialog = null;
        Until(delegate { dialog = FindOwnedDialog("Эфирная копия · WGN 09", "AircheckChronicleTab"); return dialog != null; }, "archive opens");
        IntPtr handle = new IntPtr(dialog.Current.NativeWindowHandle);
        Until(delegate { return GetForegroundWindow() == handle; }, "archive receives focus");
        return dialog;
    }
    private static void CaptureAircheck(AutomationElement dialog, string name, bool compact)
    {
        IntPtr handle = new IntPtr(dialog.Current.NativeWindowHandle); uint owner;
        Check(GetWindowThreadProcessId(handle, out owner) != 0 && owner == app.Id && GetForegroundWindow() == handle, "capture targets owned foreground archive");
        if (compact)
        {
            Check(SetWindowPos(handle, IntPtr.Zero, 0, 0, 960, 600, 0x0002 | 0x0004 | 0x0010), "archive resized to compact outer window");
            Wait(250);
        }
        CaptureRect client; var point = new CapturePoint();
        Check(GetClientRect(handle, out client) && ClientToScreen(handle, ref point) && client.Right > 0 && client.Bottom > 0, "archive has a visible client");
        var bounds = new System.Drawing.Rectangle(point.X, point.Y, client.Right, client.Bottom);
        Check(System.Windows.Forms.Screen.FromHandle(handle).Bounds.Contains(bounds), "archive client fits on display");
        using (var bitmap = new System.Drawing.Bitmap(bounds.Width, bounds.Height))
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size);
            Check(GetForegroundWindow() == handle, "archive stayed foreground for capture");
            bitmap.Save(Path.Combine(evidenceDirectory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Console.WriteLine("CAPTURE " + name + " " + bounds.Width + "x" + bounds.Height + " DPI=" + GetDpiForWindow(handle));
    }
    private static void CheckAircheckBounds(AutomationElement dialog, params string[] ids)
    {
        var outer = dialog.Current.BoundingRectangle;
        foreach (string id in ids)
        {
            var item = AircheckElement(dialog, id); Check(item != null && !item.Current.IsOffscreen, id + " is visible");
            var box = item.Current.BoundingRectangle;
            Check(box.Width > 0 && box.Height > 0 && box.Left >= outer.Left - 1 && box.Right <= outer.Right + 1 &&
                box.Top >= outer.Top - 1 && box.Bottom <= outer.Bottom + 1, id + " fits the compact archive window");
        }
    }
    private static string[] AircheckNoteTitles()
    {
        string path = Path.Combine(Path.GetDirectoryName(app.MainModule.FileName), "aircheck", "chronicle.json");
        var document = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(path, System.Text.Encoding.UTF8));
        var entries = (System.Collections.IList)document["entries"];
        return entries.Cast<Dictionary<string, object>>().Select(entry => Convert.ToString(entry["title"])).ToArray();
    }
    private static string AircheckFirstSourceUrl()
    {
        string path = Path.Combine(Path.GetDirectoryName(app.MainModule.FileName), "aircheck", "chronicle.json");
        var data = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(path, System.Text.Encoding.UTF8));
        var notes = (System.Collections.IList)data["entries"];
        var first = (Dictionary<string, object>)notes[0]; var refs = (System.Collections.IList)first["references"];
        return Convert.ToString(((Dictionary<string, object>)refs[0])["url"]);
    }
    private static void CheckChronicleParser()
    {
        var assembly = System.Reflection.Assembly.LoadFrom(app.MainModule.FileName);
        var type = assembly.GetType("TouchTypingStudio.AircheckWindow", true);
        var parser = type.GetMethod("ParseChronicle", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Func<string, System.Collections.IList> parse = json => (System.Collections.IList)parser.Invoke(null, new object[] { json });
        var old = parse("{\"entries\":[{\"title\":\"Старая заметка\",\"body\":\"Текст\",\"source\":\"Архив\",\"url\":\"https://example.org\",\"frame\":287}]}");
        var getSources = type.GetMethod("NoteReferences", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var legacySources = (System.Collections.IList)getSources.Invoke(null, new object[] { old[0] });
        Check(old.Count == 1 && legacySources.Count == 1 && ((Dictionary<string, object>)legacySources[0]).ContainsKey("url"), "legacy note and source survive parsing");
        var validSource = new Dictionary<string, object> { { "source", "Музей" }, { "status", "Запись" }, { "url", "https://museum.test/recording" } };
        var record = new Dictionary<string, object> {
            { "id", "first" }, { "title", "Эфир" }, { "body", "Из новостей" }, { "when", "Вечер" }, { "place", "Чикаго" }, { "status", "Документ" }
        };
        var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
        foreach (var invalid in new[] { "https://", "file:///C:/bad", "https://host:garbage", "https://user@a.test", "https://[::1", "https://a.test\nx", "https://a.test\\test", "http://museum.test" })
        {
            var bad = new Dictionary<string, object>(validSource); bad["url"] = invalid;
            record["references"] = new[] { bad, validSource };
            var parsed = parse(serializer.Serialize(new { entries = new[] { record, record } }));
            var links = (System.Collections.IList)getSources.Invoke(null, new object[] { parsed[0] });
            Check(parsed.Count == 1 && links.Count == 1 && Object.Equals(((Dictionary<string, object>)links[0])["url"], validSource["url"]), "invalid source and duplicate note skipped");
        }
        Check(parse("{broken").Count == 0 && parse("{\"entries\":[null,{}, {\"title\":\"incomplete\"}, {\"title\":{},\"body\":\"bad\"}]}").Count == 0 && parse(new string('x', 4000001)).Count == 0,
            "malformed, incomplete and oversized chronicles fail closed");
    }
    private static void CheckAircheck()
    {
        CheckChronicleParser();
        string[] titles = AircheckNoteTitles(); Check(titles.Length == 5 && titles.All(title => title.Length > 0), "five authored notes are packaged");
        var entry = Find("LiveAircheck"); object scrollItem;
        if (entry.TryGetCurrentPattern(ScrollItemPattern.Pattern, out scrollItem)) ((ScrollItemPattern)scrollItem).ScrollIntoView();
        if (!SelectionVisible("LiveAircheck"))
        {
            var scroll = (ScrollPattern)Find("HomeDashboard").GetCurrentPattern(ScrollPattern.Pattern);
            for (int i = 0; i < 30 && !SelectionVisible("LiveAircheck") && scroll.Current.VerticallyScrollable; i++) { scroll.Scroll(ScrollAmount.NoAmount, ScrollAmount.SmallIncrement); Wait(50); }
        }
        Find("LiveAircheck").SetFocus(); Key("Enter"); var dialog = WaitAircheck();
        CaptureAircheck(dialog, "air-chronicle-first", true);
        Until(delegate { return AircheckMatches(dialog, "AircheckChronicleTitle", node => node.Current.Name == titles[0]); }, "first chronicle note opens by default");
        Check(AircheckMatches(dialog, "AircheckChronicleFrame", node => node.Current.Name.Contains("323")), "first note uses authentic cover frame 323");
        var sources = (ExpandCollapsePattern)AircheckElement(dialog, "AircheckReferences").GetCurrentPattern(ExpandCollapsePattern.Pattern);
        Check(sources.Current.ExpandCollapseState == ExpandCollapseState.Collapsed && !AircheckMatches(dialog, "AircheckReference-0", node => !node.Current.IsOffscreen), "source details start closed");
        AircheckElement(dialog, "AircheckReferences").SetFocus(); AircheckChord(dialog, "Enter");
        Until(delegate { return sources.Current.ExpandCollapseState == ExpandCollapseState.Expanded && AircheckMatches(dialog, "AircheckReference-1", node => node.Current.Name.Length > 0); }, "keyboard opens first note sources");
        InvokeDialog(dialog, "AircheckReferenceCopy-0");
        Until(delegate { return AircheckMatches(dialog, "AircheckReferenceNotice-0", node => node.Current.Name.Contains("скопирован")); }, "source address copied without leaving archive");
        Check(System.Windows.Forms.Clipboard.GetText() == AircheckFirstSourceUrl(), "clipboard contains the exact source address");
        var frameLink = AircheckElement(dialog, "AircheckReferenceFrame-1"); object linkScroll;
        if (frameLink.TryGetCurrentPattern(ScrollItemPattern.Pattern, out linkScroll)) ((ScrollItemPattern)linkScroll).ScrollIntoView();
        frameLink.SetFocus(); CaptureAircheck(dialog, "air-first-sources", false); AircheckChord(dialog, "Enter");
        Until(delegate { return AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name.Contains("0783")); }, "source opens exact frame 783");
        AircheckChord(dialog, "Esc");
        Until(delegate { return AircheckMatches(dialog, "AircheckReference-1", node => node.Current.Name.Length > 0) && sources.Current.ExpandCollapseState == ExpandCollapseState.Expanded; }, "return preserves expanded source");
        Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "AircheckReferenceFrame-1"; }, "return restores source link focus");
        sources.Collapse();
        for (int i = 1; i < titles.Length; i++)
        {
            int index = i;
            AircheckChord(dialog, "Right");
            Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "AircheckChronicleTitle-" + index && focus.Current.Name == titles[index]; }, "right arrow reaches chapter " + index);
        }
        CaptureAircheck(dialog, "air-last-note", false);
        sources = (ExpandCollapsePattern)AircheckElement(dialog, "AircheckReferences-4").GetCurrentPattern(ExpandCollapsePattern.Pattern); sources.Expand();
        Until(delegate { return AircheckMatches(dialog, "AircheckReference-4-1", node => node.Current.Name.Length > 0); }, "fiction is available without an external address");
        Check(AircheckElement(dialog, "AircheckReferenceCopy-4-1") == null, "fiction has no fabricated link");
        for (int i = 0; i < 4; i++) AircheckChord(dialog, "Left");
        Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "AircheckChronicleTitle"; }, "left arrow returns to first chapter");
        var storyScroll = (ScrollPattern)AircheckElement(dialog, "AircheckChronicleScroll").GetCurrentPattern(ScrollPattern.Pattern);
        double beforePage = storyScroll.Current.VerticalScrollPercent;
        AircheckChord(dialog, "PageDown");
        Until(delegate { return storyScroll.Current.VerticalScrollPercent > beforePage; }, "PageDown scrolls the continuous story");
        AircheckChord(dialog, "PageUp");
        Until(delegate { return storyScroll.Current.VerticalScrollPercent < 1; }, "PageUp returns toward the story beginning");
        AircheckElement(dialog, "AircheckOpenFrame").SetFocus(); AircheckChord(dialog, "Enter");
        Until(delegate { return AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name.Contains("0287")); }, "note opens recording at frame 287, independent of cover");
        AircheckChord(dialog, "Esc");
        Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "AircheckOpenFrame"; }, "return restores article frame action");
        AircheckChord(dialog, "Enter");
        Until(delegate { return AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name.Contains("0287")); }, "article can reopen the same frame");
        Check(AircheckMatches(dialog, "AircheckFrame", node => !node.Current.IsOffscreen) && AircheckMatches(dialog, "AircheckTimeline", node => !node.Current.IsOffscreen), "recording and timeline are visible");
        Check(AircheckMatches(dialog, "AircheckMediaSummary", node => !node.Current.IsOffscreen && node.Current.Name.Contains("22 ноября 1987")), "collapsed exercise leaves a record description");
        CaptureAircheck(dialog, "air-record-linked", false);
        InvokeDialog(dialog, "AircheckChronicleTab"); InvokeDialog(dialog, "AircheckRecordTab");
        Until(delegate { return AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name.Contains("0287")); }, "tab switching preserves frame");
        var exercise = (ExpandCollapsePattern)AircheckElement(dialog, "AircheckExercise").GetCurrentPattern(ExpandCollapsePattern.Pattern); exercise.Expand();
        Until(delegate { return AircheckMatches(dialog, "AircheckMark", node => !node.Current.IsOffscreen); }, "optional exercise opens");
        Check(!AircheckMatches(dialog, "AircheckMediaSummary", node => !node.Current.IsOffscreen), "record description yields to expanded exercise");
        AircheckElement(dialog, "AircheckMark").SetFocus(); AircheckChord(dialog, "Home"); AircheckChord(dialog, "Enter");
        Until(delegate { return AircheckMatches(dialog, "AircheckFeedback", node => node.Current.Name.Contains("Раньше")); }, "early mark gives direction");
        AircheckSeek(dialog, 149); AircheckChord(dialog, "Enter");
        Until(delegate { return AircheckMatches(dialog, "AircheckLesson", node => node.Current.Name.Contains("2 / 3")); }, "first mark advances");
        InvokeDialog(dialog, "AircheckChronicleTab"); InvokeDialog(dialog, "AircheckRecordTab");
        Check(AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name.Contains("0149")) && AircheckMatches(dialog, "AircheckLesson", node => node.Current.Name.Contains("2 / 3")), "tab switching preserves frame and marks");
        AircheckElement(dialog, "AircheckMark").SetFocus(); AircheckSeek(dialog, 287); AircheckChord(dialog, "Enter");
        Until(delegate { return AircheckMatches(dialog, "AircheckLesson", node => node.Current.Name.Contains("3 / 3")); }, "second mark advances");
        AircheckSeek(dialog, 783); AircheckChord(dialog, "Enter");
        Until(delegate { return AircheckMatches(dialog, "AircheckTask", node => node.Current.Name.Contains("найдены")); }, "all marks complete");
        InvokeDialog(dialog, "AircheckRestart");
        Until(delegate { return AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name.Contains("0000")); }, "restart returns to start");
        InvokeDialog(dialog, "AircheckPlay");
        Until(delegate { return AircheckMatches(dialog, "AircheckPosition", node => !node.Current.Name.Contains("0000")); }, "playback advances", 10000);
        InvokeDialog(dialog, "AircheckChronicleTab");
        InvokeDialog(dialog, "AircheckRecordTab");
        string stopped = AircheckElement(dialog, "AircheckPosition").Current.Name; Wait(1000);
        Check(AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name == stopped), "switching to chronicle pauses playback");
        InvokeDialog(dialog, "AircheckPlay");
        Until(delegate { return AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name != stopped); }, "playback resumes after tab switch", 10000);
        FocusProbeWindow(); Wait(250);
        string focusStopped = AircheckElement(dialog, "AircheckPosition").Current.Name; Wait(1000);
        Check(AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name == focusStopped), "losing focus pauses playback");
        IntPtr archiveHandle = new IntPtr(dialog.Current.NativeWindowHandle); SetForegroundWindow(archiveHandle);
        Until(delegate { return GetForegroundWindow() == archiveHandle; }, "archive regains foreground");
        AircheckChord(dialog, "Esc");
        Until(delegate { return FindOwnedDialog("Эфирная копия · WGN 09", "AircheckChronicleTab") == null; }, "archive closes");
        Check(SelectionExists("HomeClass-code"), "closing archive returns to Live catalog");
    }

    private static string CheckPauseArchive(string capture, bool compact)
    {
        Until(delegate { return SelectionExists("SelectionPauseArchive") && SelectionExists("SelectionResume"); }, "archive action is available in pause");
        string clock = Find("SelectionPauseScroll").Current.HelpText;
        var button = Find("SelectionPauseArchive"); object scrollItem;
        if (button.TryGetCurrentPattern(ScrollItemPattern.Pattern, out scrollItem)) ((ScrollItemPattern)scrollItem).ScrollIntoView();
        Until(delegate { return SelectionVisible("SelectionPauseArchive"); }, "pause archive action is visible");
        button.SetFocus(); Key("Enter"); var dialog = WaitAircheck();
        Until(delegate { return AircheckMatches(dialog, "AircheckChronicleTitle", node => node.Current.Name == AircheckNoteTitles()[0]); }, "archive opens at chronicle from pause");
        if (!String.IsNullOrEmpty(capture))
        {
            CaptureAircheck(dialog, capture, compact);
            Console.WriteLine("ARCHIVE SCALE " + dialog.Current.HelpText);
            CheckAircheckBounds(dialog, "AircheckChronicleTitle", "AircheckChronicleBody");
            if (capture.EndsWith("-100", StringComparison.Ordinal) || capture.EndsWith("-125", StringComparison.Ordinal))
            {
                IntPtr handle = new IntPtr(dialog.Current.NativeWindowHandle);
                var workArea = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                if (workArea.Width >= 1672 && workArea.Height >= 941)
                {
                    Check(SetWindowPos(handle, IntPtr.Zero, workArea.X, workArea.Y, 1672, 941, 0x0014), "resize large archive within work area");
                    string expected = capture.EndsWith("-125", StringComparison.Ordinal) ? "fitted=1.25" : "fitted=1";
                    Until(delegate { return dialog.Current.HelpText.EndsWith(expected, StringComparison.Ordinal); }, "large archive actual scale " + expected);
                    CaptureAircheck(dialog, capture + "-large", false);
                    CaptureAircheck(dialog, capture + "-compact-return", true);
                }
                else Console.WriteLine("SKIP large archive: work area " + workArea.Width + "x" + workArea.Height);
            }
        }
        var pauseSources = (ExpandCollapsePattern)AircheckElement(dialog, "AircheckReferences").GetCurrentPattern(ExpandCollapsePattern.Pattern);
        pauseSources.Expand();
        Until(delegate { return AircheckElement(dialog, "AircheckReferenceFrame-1") != null; }, "pause archive exposes source frame");
        InvokeDialog(dialog, "AircheckReferenceFrame-1");
        Until(delegate { return AircheckMatches(dialog, "AircheckPosition", node => node.Current.Name.Contains("0783")); }, "pause archive opens source frame");
        AircheckChord(dialog, "Esc");
        Until(delegate { return pauseSources.Current.ExpandCollapseState == ExpandCollapseState.Expanded && AircheckMatches(dialog, "AircheckReference-1", node => node.Current.Name.Length > 0); }, "pause archive restores source context");
        pauseSources.Collapse();
        InvokeDialog(dialog, "AircheckRecordTab");
        if (!String.IsNullOrEmpty(capture))
        {
            CheckAircheckBounds(dialog, "AircheckFrame", "AircheckTimeline", "AircheckPlay", "AircheckMediaSummary");
            CaptureAircheck(dialog, capture + "-record", false);
        }
        Wait(2300); InvokeDialog(dialog, "AircheckChronicleTab");
        AircheckChord(dialog, "Esc");
        Until(delegate { return FindOwnedDialog("Эфирная копия · WGN 09", "AircheckChronicleTab") == null && SelectionVisible("SelectionResume"); }, "archive returns to same pause");
        Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "SelectionPauseArchive"; }, "archive action regains keyboard focus");
        Check(Find("SelectionPauseScroll").Current.HelpText == clock, "paused clock is unchanged while archive is open");
        return clock;
    }
    private static int RemainingSeconds(string caption)
    {
        var match = System.Text.RegularExpressions.Regex.Match(caption, @"(\d{2}):(\d{2})");
        if (!match.Success) throw new InvalidOperationException("Missing remaining time: " + caption);
        return int.Parse(match.Groups[1].Value) * 60 + int.Parse(match.Groups[2].Value);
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
        if (Name("SelectionEditor").StartsWith("Блокнот ", StringComparison.Ordinal))
        {
            Check(viewport.Width > 100 && viewport.Height > 100, "notebook viewport has usable space: " + context);
            return;
        }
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
        Console.WriteLine("METRIC workspace wide=" + wide + " width=" + workspace.Width + " editor=" + editor.Width);
        Check(!SelectionVisible("SelectionPreview") && !SelectionVisible("SelectionPreviewViewport"), "file tree replaces the duplicate secondary editor");
        Check(editor.Width > 0 && Math.Abs(editor.Width - workspace.Width) <= 3, "the active editor fills its workspace");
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

    private static void CheckFieldSceneBounds(string step)
    {
        Until(delegate {
            var scene = Find("FieldScene").Current.BoundingRectangle;
            var progress = Find("SelectionProgress").Current.BoundingRectangle;
            var frame = window.Current.BoundingRectangle;
            if (SelectionVisible("SelectionEditorStatus"))
            {
                var position = Find("SelectionEditorStatus").Current.BoundingRectangle;
                return scene.Height >= frame.Height * .55 && scene.Top >= frame.Top - 2 &&
                    scene.Bottom <= position.Top + 2 && position.Bottom <= progress.Bottom + 2 && progress.Bottom <= frame.Bottom + 2;
            }
            double usable = frame.Bottom-progress.Bottom;
            return usable > 0 && scene.Height >= usable*.55 && scene.Top >= progress.Bottom-3 &&
                scene.Top <= progress.Bottom+30 && scene.Bottom <= frame.Bottom+2;
        }, "field scene fills available work area " + step);
        var sceneBounds = Find("FieldScene").Current.BoundingRectangle;
        var progressBounds = Find("SelectionProgress").Current.BoundingRectangle;
        var outer = window.Current.BoundingRectangle;
        if (SelectionVisible("SelectionEditorStatus"))
        {
            var position = Find("SelectionEditorStatus").Current.BoundingRectangle;
            Check(sceneBounds.Height >= outer.Height * .55 && sceneBounds.Top >= outer.Top - 2 &&
                sceneBounds.Bottom <= position.Top + 2 && position.Bottom <= progressBounds.Bottom + 2 &&
                progressBounds.Bottom <= outer.Bottom + 2, "file area above the editor status bar " + step);
            return;
        }
        double available = outer.Bottom - progressBounds.Bottom;
        Check(available > 0 && sceneBounds.Height >= available*.55 &&
            sceneBounds.Top >= progressBounds.Bottom-3 && sceneBounds.Top <= progressBounds.Bottom+30 &&
            sceneBounds.Bottom <= outer.Bottom+2, "field scene fills available work area " + step);
        Console.WriteLine("METRIC field scene " + step + " y=" + sceneBounds.Top + " height=" + sceneBounds.Height + " available=" + available);
    }

    private static void CheckDemoHeaderLayout(string workspaceId)
    {
        Until(delegate { return SelectionVisible("SelectionDemoSkip") && SelectionVisible("SelectionDemoAction") && SelectionVisible(workspaceId); }, "demonstration instruction and workspace visible");
        Check(!String.IsNullOrWhiteSpace(Name("SelectionDemoAction")), "demonstration action is announced");
        Check(!SelectionVisible("SelectionTask") && !SelectionVisible("SelectionHint") && !SelectionVisible("SelectionFeedback") &&
            !SelectionVisible("SelectionEntryCue"), "only demonstration instruction is displayed");
        var instruction = Find("SelectionDemoAction").Current.BoundingRectangle;
        var skip = Find("SelectionDemoSkip").Current.BoundingRectangle;
        var progress = Find("SelectionProgress").Current.BoundingRectangle;
        var workspace = Find(workspaceId).Current.BoundingRectangle;
        bool editor = SelectionVisible("SelectionEditorStatus");
        bool separate = editor ? workspace.Bottom <= Math.Min(instruction.Top, skip.Top) + 2
            : progress.Bottom <= workspace.Top + 3;
        Check(instruction.Bottom <= progress.Bottom + 2 && skip.Bottom <= progress.Bottom + 2 &&
            separate && instruction.Right <= skip.Left + 2,
            "demonstration is separate from controls and workspace");
    }

    private static void CheckRequestedDemo()
    {
        string progress = Name("SelectionProgress");
        Key("F7");
        Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "F7 starts a demonstration");
        CheckDemoHeaderLayout(SelectionVisible("FieldScene") ? "FieldScene" : "SelectionEditor");
        Key("F7");
        Until(delegate { return !SelectionVisible("SelectionDemoSkip") && SelectionMatches("SelectionProgress", node => node.Current.Name == progress); },
            "F7 skips without changing progress");
        Key("LShift");
        Until(delegate { return !SelectionExists("SelectionDemoShow") && SelectionMatches("SelectionProgress", node => node.Current.Name == progress); }, "manual input dismisses the handover without changing score");
        if (SelectionVisible("FieldScene")) CheckFieldSceneBounds("after F7");
    }

    private static void TerminalCommand(string command, int solved)
    {
        EnterCharacters(command); ExpectTerminalLine(command); Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith(solved + " / ", StringComparison.Ordinal)) ||
            (solved == 4 && (SelectionExists("FieldResult") || SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("0 / ", StringComparison.Ordinal)))); },
            "terminal accepted command " + command, 15000);
    }

    private static void FinishPracticeWithSaveFailure()
    {
        string root = Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT");
        if (String.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) throw new InvalidOperationException("Disposable QA profile is required for save failure.");
        string directory = Path.Combine(root, "TouchTypingStudio-QA"), profile = Path.Combine(directory, "progress.xml");
        Directory.CreateDirectory(directory);
        if (Directory.Exists(profile)) throw new InvalidOperationException("QA profile path is already a directory.");
        string backup = Path.Combine(directory, "progress.smoke-" + Guid.NewGuid().ToString("N") + ".xml");
        bool moved = false, blocked = false;
        try
        {
            if (File.Exists(profile)) { File.Move(profile, backup); moved = true; }
            Directory.CreateDirectory(profile); blocked = true;
            Invoke("LivePracticeFinish");
            Until(delegate { return SelectionVisible("LivePracticeResult") && SelectionMatches("LivePracticeSaveError", node => node.Current.Name.Length > 0) && SelectionExists("LivePracticeSaveRetry"); },
                "failed result save is visible and retryable", 15000);
            Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "LivePracticeSaveRetry"; }, "save retry is the initial focus after failure");
            Check(!Find("LivePracticeRepeat").Current.IsEnabled && !Find("LivePracticeBack").Current.IsEnabled, "repeat and catalog cannot discard unsaved evidence");
            CaptureReferenceFrame("live-practice-save-failure");
            Key("Enter");
            Until(delegate { return SelectionVisible("LivePracticeSaveError") && SelectionExists("LivePracticeSaveRetry"); }, "Enter retries and a repeated write failure remains visible");
            Key("Esc");
            Until(delegate { return SelectionVisible("LivePracticeResult") && SelectionExists("LivePracticeSaveRetry"); }, "Escape preserves unsaved result");
            Key("Tab"); Check(SelectionExists("LivePracticeResult"), "Tab cannot discard unsaved result");
            FocusProbeWindow(); Wait(150); Focus();
            Until(delegate { return SelectionVisible("LivePracticeResult") && SelectionExists("LivePracticeSaveRetry"); }, "focus loss preserves unsaved result");
            RequestClose(); Wait(250); app.Refresh();
            Check(!app.HasExited && SelectionVisible("LivePracticeResult"), "window close preserves unsaved result");
            Find("SelectionDiscardUnsaved").SetFocus(); Key("Enter");
            AutomationElement dialog = null;
            Until(delegate { dialog = FindOwnedDialog("Выйти без сохранения?", "SelectionDiscardCancel"); return dialog != null; }, "explicit discard requests confirmation");
            CaptureAircheck(dialog, "live-practice-discard-confirm", false);
            InvokeDialog(dialog, "SelectionDiscardCancel");
            Until(delegate { return SelectionVisible("LivePracticeResult") && SelectionExists("LivePracticeSaveRetry"); }, "cancelled discard preserves the result");
        }
        finally
        {
            if (blocked && Directory.Exists(profile)) Directory.Delete(profile);
            if (moved && File.Exists(backup)) File.Move(backup, profile);
        }
        Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "LivePracticeSaveRetry"; }, "save retry remains focused after preserving result");
        Key("Enter");
        Until(delegate { return SelectionVisible("LivePracticeResult") && !SelectionVisible("LivePracticeSaveError") && !SelectionExists("LivePracticeSaveRetry"); },
            "retry saves the same result after the path is available", 15000);
    }

    private static void FinishSingleTerminalWithSaveFailure(string command)
    {
        string root = Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT");
        if (String.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) throw new InvalidOperationException("A disposable QA profile is required.");
        string directory = Path.Combine(root, "TouchTypingStudio-QA"), profile = Path.Combine(directory, "progress.xml");
        Directory.CreateDirectory(directory);
        if (Directory.Exists(profile)) throw new InvalidOperationException("QA profile path is already a directory.");
        string backup = Path.Combine(directory, "progress.smoke-" + Guid.NewGuid().ToString("N") + ".xml");
        bool moved = false, blocked = false;
        try
        {
            if (File.Exists(profile)) { File.Move(profile, backup); moved = true; }
            Directory.CreateDirectory(profile); blocked = true;
            EnterCharacters(command); ExpectTerminalLine(command); Key("Enter");
            Until(delegate { return SelectionVisible("FieldResult") && SelectionVisible("SelectionSaveRetry") && SelectionVisible("SelectionDiscardUnsaved"); }, "single result keeps failed save retryable", 15000);
            Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "SelectionSaveRetry"; }, "single result focuses retry");
            CaptureReferenceFrame("live-single-save-failure");
            Key("Esc");
            Until(delegate { return SelectionVisible("FieldResult") && SelectionVisible("SelectionSaveRetry"); }, "Escape preserves unsaved single result");
            RequestClose(); Wait(250); app.Refresh();
            Check(!app.HasExited && SelectionVisible("SelectionSaveRetry"), "closing window preserves unsaved single result");
        }
        finally
        {
            if (blocked && Directory.Exists(profile)) Directory.Delete(profile);
            if (moved && File.Exists(backup)) File.Move(backup, profile);
        }
        Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "SelectionSaveRetry"; }, "single save retry remains focused");
        Key("Enter");
        Until(delegate { return SelectionVisible("FieldResult") && !SelectionExists("SelectionSaveRetry"); }, "single result saves after retry", 15000);
    }

    private static void CheckTerminalPauseShortcuts(string desktop, bool continuous)
    {
        uint pid; uint thread = GetWindowThreadProcessId(trainer, out pid);
        Check(pid == app.Id && thread != 0, "terminal keyboard layout belongs to trainer");
        string progress = Name("SelectionProgress"), originalHint = Name("SelectionHint");
        Check(Name("SelectionPause") == "Пауза · F9", "terminal advertises its real pause key");
        Key("Esc"); Until(delegate { return SelectionVisible("SelectionResume"); }, "empty terminal still pauses with Escape");
        Invoke("SelectionResume"); Until(delegate { return SelectionVisible("FieldScene"); }, "empty terminal resumes");
        EnterCharacters("pw"); ExpectTerminalLine("pw");
        Key("Esc"); ExpectTerminalLine("");
        Check(!SelectionVisible("SelectionResume"), "Escape clears a nonempty terminal line without pausing");
        EnterCharacters("pw"); ExpectTerminalLine("pw");
        Chord("LCtrl+F9"); ExpectTerminalLine("pw");
        Check(!SelectionVisible("SelectionResume"), "modified F9 does not pause");
        Key("F10"); Key("F9");
        Check(!SelectionVisible("SelectionResume"), "F9 does not interrupt the terminal menu");
        Key("Esc"); ExpectTerminalLine("pw");
        Check(!SelectionVisible("SelectionResume"), "Escape closes the menu and preserves the draft");
        try
        {
            var f9 = Parse("F9").Single();
            try
            {
                Send(new[] { f9.Down() });
                Until(delegate { return SelectionVisible("SelectionResume"); }, "terminal paused by keyboard");
                Send(new[] { f9.Down(), f9.Down() }); Wait(200);
                Check(SelectionVisible("SelectionResume"), "holding F9 cannot resume or toggle the pause");
            }
            finally { Send(new[] { f9.Up() }); }
            SetNativeLessonLayout(thread, "00000419", 0x0419);
            Chord("LCtrl+F1"); Check(SelectionVisible("SelectionResume"), "Ctrl+F1 does not resume or request help");
            var f1 = Parse("F1").Single();
            try
            {
                Send(new[] { f1.Down() });
                Until(delegate { return SelectionVisible("FieldScene") && SelectionMatches("SelectionHint", node => node.Current.Name == originalHint); }, "F1 from pause preserves open hint");
                Send(new[] { f1.Down(), f1.Down() }); Wait(200);
                Check(SelectionMatches("SelectionHint", node => node.Current.Name == originalHint), "holding F1 does not hide the hint");
            }
            finally { Send(new[] { f1.Up() }); }
            ExpectTerminalLine("pw");
            Check(SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("cursor:2")), "pause help preserves the caret");
            Key("Q"); ExpectTerminalLine("pwй"); Key("Backspace"); ExpectTerminalLine("pw");
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            Check(Name("SelectionProgress") == progress, "pause help preserves draft and progress across Russian input");
            Key("F1"); Until(delegate { return !SelectionVisible("SelectionHint"); }, "hint can be closed before pause");
            Key("F9"); Until(delegate { return SelectionVisible("SelectionResume"); }, "second terminal pause");
            SetNativeLessonLayout(thread, "00000419", 0x0419); Key("F1");
            Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name == originalHint); }, "F1 from pause opens a closed hint with Russian layout");
            SetNativeLessonLayout(thread, "00000409", 0x0409); ExpectTerminalLine("pw");
            CaptureReferenceFrame("terminal-" + desktop + (continuous ? "-practice" : "-single") + "-pause-f1");
            Key("F9"); Until(delegate { return SelectionVisible("SelectionResume"); }, "pause before demonstration");
            SetNativeLessonLayout(thread, "00000419", 0x0419);
            Chord("LCtrl+F7");
            Check(SelectionVisible("SelectionResume"), "Ctrl+F7 does not resume a paused lesson");
            var f7 = Parse("F7").Single();
            try
            {
                Send(new[] { f7.Down(), f7.Down() });
                Check(SelectionVisible("SelectionResume"), "a held F7 leaves the pause in charge of the opening gesture");
            }
            finally { Send(new[] { f7.Up() }); }
            Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "F7 from pause opens demonstration with Russian layout");
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            Check(SelectionVisible("SelectionDemoSkip"), "keyboard layout change preserves the current demonstration");
            Key("F7");
            Until(delegate { return !SelectionVisible("SelectionDemoSkip") && SelectionVisible("SelectionDemoShow"); }, "F7 ends demonstration from pause", 2000);
            Key("LShift"); Until(delegate { return !SelectionExists("SelectionDemoShow"); }, "demonstration handover is dismissed");
            ExpectTerminalLine("pw"); Check(Name("SelectionProgress") == progress, "F7 from pause preserves draft and progress");
            CheckFieldSceneBounds("terminal pause shortcuts");
        }
        finally { SetNativeLessonLayout(thread, "00000409", 0x0409); }
    }

    private static void CheckAdditionalTerminalPauseModes()
    {
        foreach (string desktop in new[] { "windows", "ubuntu" })
        {
            Invoke("LabDesktopProfile-" + desktop);
            Until(delegate { return Name("LabDesktopProfile-" + desktop).Contains("выбрано"); }, "additional terminal profile " + desktop);
            Invoke("HomeClass-terminal");
            const string first = "SelectionStart-field-basics-01";
            Until(delegate { return SelectionVisible(first); }, "additional terminal catalog");
            Invoke(desktop == "windows" ? "LiveSingle" : "LiveTen"); RevealSelectionLesson(first); Invoke(first);
            Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "additional terminal workspace");
            Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => !String.IsNullOrWhiteSpace(node.Current.Name)); }, "additional terminal hint");
            CheckTerminalPauseShortcuts(desktop, desktop == "ubuntu");
            CloseFieldMission(first); Key("Esc");
            Until(delegate { return SelectionVisible("HomeClass-code"); }, "additional terminal returns home");
        }
    }

    private static void CheckPowerShellCompletionMenu()
    {
        string progress = Name("SelectionProgress");
        EnterCharacters("Get-Co"); ExpectTerminalLine("Get-Co");
        Key("Tab"); ExpectTerminalLine("Get-Command");
        Check(!Find("FieldScene").Current.ItemStatus.Contains("Варианты дополнения:"), "Tab completes without opening the menu");
        Key("Tab"); ExpectTerminalLine("Get-Content");
        Check(!Find("FieldScene").Current.ItemStatus.Contains("Варианты дополнения:") && Name("SelectionProgress") == progress,
            "another Tab cycles without opening the menu or executing");
        Key("Esc"); ExpectTerminalLine("");
        EnterCharacters("Get-Co"); ExpectTerminalLine("Get-Co");
        Chord("LCtrl+Space");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("Варианты дополнения:") &&
            node.Current.ItemStatus.Contains("Get-Command") && node.Current.ItemStatus.Contains("Get-Content") &&
            node.Current.ItemStatus.Contains("Выбрано: Get-Command")); }, "PowerShell opens completion choices");
        CaptureReferenceFrame("terminal-powershell-completion-first-125");
        Key("Right");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("Выбрано: Get-Content")); }, "PowerShell selects the second completion");
        CaptureReferenceFrame("terminal-powershell-completion-second-125");
        Key("Enter"); ExpectTerminalLine("Get-Content");
        Check(!Find("FieldScene").Current.ItemStatus.Contains("Варианты дополнения:") && Name("SelectionProgress") == progress,
            "Enter accepts completion without running the command");
        Key("Esc"); ExpectTerminalLine("");
        EnterCharacters("Get-Co"); ExpectTerminalLine("Get-Co");
        Chord("LCtrl+Space");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("Выбрано: Get-Command")); }, "PowerShell completion opens again");
        Key("Right");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("Выбрано: Get-Content")); }, "PowerShell completion selects before cancel");
        Key("Esc"); ExpectTerminalLine("Get-Co");
        Check(!Find("FieldScene").Current.ItemStatus.Contains("Варианты дополнения:") && Name("SelectionProgress") == progress,
            "Escape closes completion and restores the original draft");
        Key("Esc"); ExpectTerminalLine("");

        // The simulated lesson filesystem accepts these two valid off-task files;
        // their long common prefix forces the popup to keep the filenames distinct.
        string prefix = "evidence-" + new string('a', 90);
        foreach (string suffix in new[] { "alpha.txt", "bravo.txt" })
        {
            string command = "New-Item " + prefix + "-" + suffix;
            EnterCharacters(command); ExpectTerminalLine(command); Key("Enter"); ExpectTerminalLine("");
            Check(Name("SelectionProgress") == progress, "creating a completion fixture does not change the task score");
        }
        string pathDraft = "Get-Content " + prefix;
        EnterCharacters(pathDraft); ExpectTerminalLine(pathDraft); Chord("LCtrl+Space");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(prefix + "-alpha.txt") &&
            node.Current.ItemStatus.Contains(prefix + "-bravo.txt") && node.Current.ItemStatus.Contains("Выбрано:")); }, "long completion paths remain fully accessible");
        CaptureReferenceFrame("terminal-powershell-completion-long-125");
        Key("Right");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("Выбрано: .\\" + prefix + "-bravo.txt")); }, "long path selection remains accessible");
        Key("Esc"); ExpectTerminalLine(pathDraft); Key("Esc"); ExpectTerminalLine("");
    }

    private static void SetTerminalRegressionScale(bool large)
    {
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home before terminal scale");
        Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "terminal scale setting");
        Find("StudioInterfaceScale").SetFocus(); Key(large ? "End" : "Home");
        if (large)
        {
            var scale = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
            Check(scale.Current.GetSelection().Any(item => item.Current.Name == "125%"), "terminal requested scale 125%");
        }
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home after terminal scale");
        Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "Live home after terminal scale");
    }

    private static void CheckTerminalHelpRegression(string desktop)
    {
        Invoke("LabDesktopProfile-" + desktop);
        Until(delegate { return Name("LabDesktopProfile-" + desktop).Contains("выбрано"); }, "terminal regression profile " + desktop);
        Invoke("HomeClass-terminal");
        const string id = "SelectionStart-field-terminal-09";
        Until(delegate { return SelectionExists("TerminalCoursePractice"); }, "terminal course tabs"); Invoke("TerminalCoursePractice");
        Until(delegate { return SelectionExists(id); }, "terminal practice catalog"); Invoke("LiveSingle");
        RevealSelectionLesson(id); Invoke(id);
        Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "terminal practice 09 opens");
        if (desktop == "windows") CheckPowerShellCompletionMenu();
        Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Contains("origin.txt")); }, "first hint names source");
        string command = desktop == "windows" ? "Get-Content origin.txt" : "cat origin.txt";
        EnterCharacters(command); ExpectTerminalLine(command); Key("Enter");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("TRK-")) && !SelectionVisible("SelectionHint"); }, "reading source closes prior hint");
        string output = Find("FieldScene").Current.HelpText;
        var token = System.Text.RegularExpressions.Regex.Match(output, @"TRK-\d+"); Check(token.Success, "read output contains ticket");
        Chord("LCtrl+F1"); Check(!SelectionVisible("SelectionHint"), "Ctrl+F1 does not reveal the next hint");
        Key("F1");
        Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Contains("track=" + token.Value)); }, "new F1 exposes the next command");
        string hint = Name("SelectionHint");
        CaptureReferenceFrame("terminal-" + desktop + "-second-hint");
        EnterCharacters("bad-command"); ExpectTerminalLine("bad-command"); Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.Contains("Ошибки: 1")) &&
            SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("bad-command")); }, "failed command appears in terminal output");
        Check(SelectionMatches("SelectionHint", node => node.Current.Name == hint) && !SelectionVisible("SelectionFeedback"), "hint remains visible without duplicating output error");
        CheckFieldSceneBounds("terminal error and hint"); CaptureReferenceFrame("terminal-" + desktop + "-error-hint");
        Key("F1"); Until(delegate { return !SelectionVisible("SelectionHint"); }, "hint closes after error");
        Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name == hint); }, "hint reopens after error");
        int arrow = hint.IndexOf('↵'); Check(arrow > 0, "hint contains executable command");
        string fix = hint.Substring(0, arrow).Trim();
        string partial = fix.Substring(0, Math.Min(4, fix.Length));
        EnterCharacters(partial); ExpectTerminalLine(partial);
        Key("F9"); Until(delegate { return SelectionVisible("SelectionResume"); }, "small terminal pauses with a draft");
        Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name == hint); }, "small terminal resumes with its hint");
        ExpectTerminalLine(partial); CaptureReferenceFrame("terminal-" + desktop + "-small-pause-f1");
        Key("F9"); Until(delegate { return SelectionVisible("SelectionResume"); }, "small terminal pauses before F7");
        Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "small terminal starts F7 from pause");
        CheckDemoHeaderLayout("FieldScene"); CaptureReferenceFrame("p32-terminal-" + desktop + "-demo");
        Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip"); }, "small terminal skips demonstration");
        ExpectTerminalLine(partial);
        Check(SelectionMatches("SelectionHint", node => node.Current.Name == hint), "F7 returns the prior hint after the terminal error");
        CaptureReferenceFrame("p32-terminal-" + desktop + "-return");
        Check(fix.Length > partial.Length, "terminal draft has a next character");
        EnterCharacters(fix.Substring(partial.Length, 1));
        Until(delegate { return !SelectionExists("SelectionDemoShow"); }, "typing immediately leaves demonstration handover");
        ExpectTerminalLine(fix.Substring(0, partial.Length + 1));
        EnterCharacters(fix.Substring(partial.Length + 1)); ExpectTerminalLine(fix); Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 /", StringComparison.Ordinal)) && !SelectionVisible("SelectionHint"); }, "correct command repairs task and closes old hint");
        Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Length > 0 && node.Current.Name != hint); }, "F1 after step change shows the new hint");
        CaptureReferenceFrame("terminal-" + desktop + "-recovered");
        CloseFieldMission(id); Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "terminal practice returns home");
    }

    private static void CheckTerminalEntryCueBounds()
    {
        var cue = Find("SelectionEntryCue").Current.BoundingRectangle;
        var scene = Find("FieldScene").Current.BoundingRectangle;
        var outer = window.Current.BoundingRectangle;
        Check(!cue.IsEmpty && cue.Width > 0 && cue.Height > 0 && cue.Left >= outer.Left && cue.Right <= outer.Right &&
            cue.Top >= outer.Top && cue.Bottom <= scene.Top + 2, "entry cue fits above the terminal workspace");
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
        Until(delegate { return SelectionMatches("SelectionEntryCue", node => node.Current.Name.Contains("pwd") &&
            node.Current.Name.Contains("Enter") && node.Current.Name.Contains("F1") && node.Current.Name.Contains("F7")); }, "first guided terminal step explains input, Enter and available help");
        Check(!SelectionVisible("SelectionHint"), "entry cue is not reported as opened F1 help");
        CheckTerminalEntryCueBounds();
        CaptureReferenceFrame("p38-terminal-" + desktop + (continuous ? "-practice-start" : "-single-start"));
        CheckRequestedDemo();
        Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => !String.IsNullOrWhiteSpace(node.Current.Name)); }, "F1 opens terminal help");
        Check(!SelectionVisible("SelectionEntryCue"), "explicit F1 help replaces the entry cue");
        CheckTerminalPauseShortcuts(desktop, continuous);
        if (continuous)
        {
            string task = Name("SelectionTask"), progress = Name("SelectionProgress"), hint = Name("SelectionHint");
            ExpectTerminalLine("pw");
            Invoke("SelectionPause"); Until(delegate { return SelectionVisible("SelectionResume"); }, "partial terminal input paused");
            string frozenClock = CheckPauseArchive("air-from-terminal-pause", true);
            Invoke("SelectionResume");
            Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.EndsWith(". pw", StringComparison.Ordinal)) && SelectionMatches("SelectionHint", node => node.Current.Name == hint); }, "partial input and hint survive archive");
            Check(Name("SelectionTask") == task && Name("SelectionProgress") == progress, "task and progress survive archive");
            int lostSeconds = RemainingSeconds(frozenClock) - RemainingSeconds(Name("LivePracticeStatus"));
            Check(lostSeconds >= 0 && lostSeconds <= 1, "time in the archive is excluded from the resumed clock");
            EnterCharacters("d"); ExpectTerminalLine("pwd"); Key("Enter");
            Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 4", StringComparison.Ordinal)); }, "resumed partial command is accepted");
        }
        else { Key("Backspace"); Key("Backspace"); ExpectTerminalLine(""); Key("F1"); TerminalCommand("pwd", 1); }
        Until(delegate { return SelectionMatches("SelectionEntryCue", node => node.Current.Name.Contains(desktop == "windows" ? "dir" : "ls")); }, "guided cue follows the next terminal step");
        CheckTerminalEntryCueBounds();
        CaptureReferenceFrame("p38-terminal-" + desktop + (continuous ? "-practice-after-enter" : "-single-after-enter"));
        TerminalCommand(desktop == "windows" ? "dir" : "ls", 2);
        Until(delegate { return SelectionMatches("SelectionTask", node => node.Current.Name.Contains(".txt")); }, "note named in task");
        var match = System.Text.RegularExpressions.Regex.Match(Name("SelectionTask"), @"[A-Za-z0-9_-]+\.txt");
        Check(match.Success && match.Value != "followup.txt", "first actual note is identified");
        string reader = desktop == "windows" ? "type " : "cat ";
        TerminalCommand(reader + match.Value, 3);
        Until(delegate { return SelectionMatches("SelectionTask", node => node.Current.Name.Contains("followup.txt")); }, "follow-up note requested");
        if (continuous) TerminalCommand(reader + "followup.txt", 4);
        else FinishSingleTerminalWithSaveFailure(reader + "followup.txt");
        if (continuous)
        {
            Until(delegate { return SelectionVisible("LivePracticeStatus") && SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("0 / ", StringComparison.Ordinal)) && !SelectionExists("FieldResult"); },
                "next material starts immediately");
            Check(!SelectionExists("SelectionDemoSkip"), "following material also starts without demonstration");
            TerminalCommand("pwd", 1);
            EnterCharacters("x"); ExpectTerminalLine("x");
            string savedTask = Name("SelectionTask"), savedProgress = Name("SelectionProgress"), savedScene = Find("FieldScene").Current.HelpText;
            CaptureReferenceFrame("live-continuous-practice");
            Invoke("SelectionPause"); Until(delegate { return SelectionVisible("LivePracticeFinish"); }, "pause offers early finish");
            FinishPracticeWithSaveFailure();
            Until(delegate { return SelectionVisible("LivePracticeResult") && SelectionMatches("LivePracticeMetrics", node => node.Current.Name.Contains("Шаги  5")); }, "early finish counts five steps");
            Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "LivePracticeContinue"; }, "continuation is the default Enter action");
            Check(SelectionMatches("LivePracticeContinue", node => node.Current.Name == "Продолжить с этого места"), "early finish offers remaining time");
            Check(SelectionMatches("LivePracticeFocusSkill", node => node.Current.Name.Length > 0) && SelectionMatches("LivePracticeTakeawayText", node => node.Current.Name.Length > 0), "engine takeaway is visible");
            var skillsElement = Find("LivePracticeSkills");
            var skills = (ExpandCollapsePattern)skillsElement.GetCurrentPattern(ExpandCollapsePattern.Pattern);
            Check(skills.Current.ExpandCollapseState == ExpandCollapseState.Collapsed, "skill detail is initially collapsed");
            skillsElement.SetFocus(); Key("Enter");
            Until(delegate { return skills.Current.ExpandCollapseState == ExpandCollapseState.Expanded && SelectionMatches("LivePracticeSkill-0", node => node.Current.Name.Length > 0); }, "Enter expands skill breakdown");
            Key("Space"); Until(delegate { return skills.Current.ExpandCollapseState == ExpandCollapseState.Collapsed; }, "Space collapses skill breakdown");
            Key("Space"); Until(delegate { return skills.Current.ExpandCollapseState == ExpandCollapseState.Expanded; }, "Space reopens skill breakdown");
            Key("Enter"); Until(delegate { return skills.Current.ExpandCollapseState == ExpandCollapseState.Collapsed; }, "Enter collapses skill breakdown without repeating the lesson");
            Find("LivePracticeRepeat").SetFocus(); Chord("LShift+Tab");
            Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "LivePracticeContinue"; }, "Shift+Tab reaches continue");
            Key("Tab"); Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "LivePracticeRepeat"; }, "Tab returns to repeat");
            CaptureReferenceFrame("live-practice-result");
            Find("LivePracticeContinue").SetFocus();
            Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "LivePracticeContinue"; }, "continue has keyboard focus");
            Key("Enter");
            Until(delegate { return SelectionMatches("SelectionTask", node => node.Current.Name == savedTask) &&
                SelectionMatches("SelectionProgress", node => node.Current.Name == savedProgress) &&
                SelectionMatches("FieldScene", node => node.Current.HelpText == savedScene); }, "continue restores the same partial terminal input and scene");
            Check(!SelectionExists("SelectionDemoSkip") && SelectionVisible("LivePracticeStatus"), "continued practice has a live timer and no automatic demonstration");
            Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Length > 0); }, "F1 remains available after continuation");
            CheckRequestedDemo();
            Invoke("SelectionPause"); Until(delegate { return SelectionVisible("LivePracticeFinish"); }, "continued session can finish early");
            Invoke("LivePracticeFinish"); Until(delegate { return SelectionVisible("LivePracticeResult"); }, "continued session reports again");
            Until(delegate { return SelectionMatches("LivePracticeSuggestion", node => node.Current.Name.Length > 0); }, "related exercise is suggested after requested help");
            Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "LivePracticeContinue"; }, "second result focus settles");
            CaptureReferenceFrame("live-practice-result-assisted");
            Find("LivePracticeSuggestion").SetFocus();
            Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "LivePracticeSuggestion"; }, "suggestion has keyboard focus");
            Key("Space");
            Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("LivePracticeStatus") && !SelectionExists("LivePracticeResult"); }, "Space starts the suggested ten-minute exercise");
            Check(!SelectionExists("SelectionDemoSkip") && !SelectionVisible("SelectionHint"), "suggested exercise starts without help or automatic demonstration");
            Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Length > 0); }, "suggested exercise still offers F1 on request");
            Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "suggested exercise still offers F7 on request");
            Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip"); }, "suggested demonstration can be skipped");
            Invoke("SelectionPause"); Until(delegate { return SelectionVisible("LivePracticeFinish"); }, "suggested exercise can be stopped");
            Find("LivePracticeFinish").SetFocus();
            var heldEnter = Parse("Enter").Single();
            try
            {
                Send(new[] { heldEnter.Down() });
                Until(delegate { return SelectionVisible("LivePracticeResult"); }, "held Enter finishes suggested exercise");
                Send(new[] { heldEnter.Down(), heldEnter.Down() }); Wait(300);
                Check(SelectionVisible("LivePracticeResult"), "repeated held Enter does not continue the result");
            }
            finally { Send(new[] { heldEnter.Up() }); }
            CaptureReferenceFrame("live-practice-result-empty");
            Check(SelectionMatches("LivePracticeMetrics", node => node.Current.Name.Contains("Пока нет выполненных шагов") && !node.Current.Name.Contains("%")) &&
                !SelectionExists("LivePracticeFocusSkill") && !SelectionExists("LivePracticeSkills"), "an empty attempt does not invent mastery or show zero-only skill rows");
            Key("Esc"); Until(delegate { return SelectionVisible(first); }, "Escape returns to the same module catalog");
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

    private static void CheckWrappedMailCaret()
    {
        // Exercise the same WPF text geometry used by the mail renderer with an
        // address longer than the narrow viewport; no fabricated engine state.
        var appAssembly = System.Reflection.Assembly.LoadFrom(app.MainModule.FileName);
        var view = appAssembly.GetType("TouchTypingStudio.LabSceneView", true);
        var caret = view.GetMethod("FieldMailCaret", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Check(caret != null, "mail caret geometry is available");
        // Resolve the referenced strong name through the application's method
        // signature. A partial assembly name does not bind the framework GAC.
        Type formattedType = caret.GetParameters()[0].ParameterType;
        var presentation = formattedType.Assembly;
        var constructor = formattedType.GetConstructors().First(c => c.GetParameters().Length == 7 && c.GetParameters()[0].ParameterType == typeof(string) && c.GetParameters()[6].ParameterType == typeof(double));
        var parameters = constructor.GetParameters();
        object flow = Enum.Parse(parameters[2].ParameterType, "LeftToRight");
        object face = Activator.CreateInstance(parameters[3].ParameterType, new object[] { "Segoe UI" });
        object ink = presentation.GetType("System.Windows.Media.Brushes", true).GetProperty("Black").GetValue(null, null);
        string url = "https://guide.test/" + new string('a', 150) + "/target";
        object text = constructor.Invoke(new object[] { url, System.Globalization.CultureInfo.InvariantCulture, flow, face, 14d, ink, 1d });
        formattedType.GetProperty("MaxTextWidth").SetValue(text, 145d, null);
        var rect = (System.Windows.Rect)caret.Invoke(null, new object[] { text, url, url.Length });
        Check(rect.Top > 0 && rect.Left >= 0 && rect.Right <= 145.01, "long wrapped URL keeps the caret in the text column");
    }

    private static void SelectSerialTab(string title)
    {
        for (int i = 0; i < 10; i++)
        {
            if (SelectionMatches("FieldScene", node => node.Current.HelpText.StartsWith(title + " — ", StringComparison.Ordinal))) return;
            Chord("LCtrl+Tab");
        }
        throw new InvalidOperationException("The named serial tab was not found: " + title);
    }

    private static string[] SerialTaskNames()
    {
        return System.Text.RegularExpressions.Regex.Matches(Name("SelectionTask"), @"«([^»]+)»")
            .Cast<System.Text.RegularExpressions.Match>().Select(match => match.Groups[1].Value).ToArray();
    }

    private static void SelectSerialRecord()
    {
        string task = Name("SelectionTask"); var names = SerialTaskNames();
        var time = System.Text.RegularExpressions.Regex.Match(task, @"\d{1,2}:\d{2}\s*·\s*[^.]+");
        Check(names.Length >= 2 && time.Success, "serial task identifies the record and its time");
        string name = names[1], stamp = time.Value.Trim(); Key("Home");
        for (int i = 0; i < 60; i++)
        {
            string summary = Find("FieldScene").Current.HelpText;
            int selected = summary.IndexOf("Выбрано:", StringComparison.Ordinal);
            string row = selected < 0 ? "" : summary.Substring(selected);
            if (row.Contains(name) && row.Contains(stamp)) return;
            Key("Down");
        }
        throw new InvalidOperationException("The record named in the current task is not visible: " + name + ", " + stamp);
    }

    private static void CheckDossier(string kind, string state, bool focused, string frame)
    {
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("dossier=" + kind + ";dossier-focus-visible=True") &&
            node.Current.HelpText.Contains(". Документ:") && (state.Length == 0 || node.Current.HelpText.Contains(": " + state)) &&
            (!focused || node.Current.HelpText.Contains("(текущий элемент)"))); }, "dossier " + kind + " " + state + " is accessible and its current row is visible");
        if (!String.IsNullOrEmpty(frame)) CaptureReferenceFrame(frame);
    }

    private static void CheckSerialFirstMaterial()
    {
        CheckDossier("night", "место для вставки", true, "dossier-night-ready-125");
        string initial = Find("FieldScene").Current.HelpText;
        var issueClock = System.Text.RegularExpressions.Regex.Match(initial, @"\b\d{2}:\d{2}\s*·\s*WP-");
        Check(issueClock.Success, "active shift sheet exposes its own story time");
        string storyTime = issueClock.Value.Substring(0, 5);
        Check(!Name("LivePracticeStatus").StartsWith(storyTime, StringComparison.Ordinal), "HUD does not repeat the visible sheet time");
        int separator = initial.IndexOf(" — ", StringComparison.Ordinal);
        Check(separator > 0, "serial destination tab has a real title");
        string destination = initial.Substring(0, separator);
        var names = SerialTaskNames(); Check(names.Length >= 2, "first task identifies the source tab");
        SelectSerialTab(names[0]);
        Until(delegate { return Name("LivePracticeStatus").StartsWith(storyTime, StringComparison.Ordinal); }, "story time returns when leaving the shift sheet");
        CaptureReferenceFrame("serial-clock-source-125");
        SelectSerialRecord(); Key("Enter"); Key("Tab"); Key("Tab");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Ссылка в фокусе: Скопировать запись")); }, "copy command has keyboard focus");
        Key("Enter");
        string copiedSource = Find("FieldScene").Current.HelpText;
        CheckRequestedDemo();
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText == copiedSource); }, "F7 returns to the same source tab after copying");
        SelectSerialTab(destination);
        Until(delegate { return !Name("LivePracticeStatus").StartsWith(storyTime, StringComparison.Ordinal); }, "HUD suppresses the time again on the shift sheet");
        Chord("LCtrl+V");
        CheckDossier("night", "подготовлено", true, "dossier-night-pending-125");
        Check(SelectionMatches("FieldScene", node => node.Current.HelpText.Contains(names[1]) && node.Current.HelpText.Contains("Действие: ")), "pending night document exposes the actual record and action");
        Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 /", StringComparison.Ordinal)); }, "first serial record is filed");
        CheckDossier("night", "принято", false, "dossier-night-saved-125");
        string task = Name("SelectionTask"); names = SerialTaskNames();
        var address = System.Text.RegularExpressions.Regex.Match(task, @"[a-z0-9][a-z0-9.-]*\.[a-z]{2,}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Check(names.Length > 0 && address.Success, "tab search task provides its actual title and address");
        Chord("LCtrl+LShift+A"); EnterCharacters(address.Value); Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("2 /", StringComparison.Ordinal)) &&
            SelectionMatches("FieldScene", node => node.Current.HelpText.StartsWith(names[0] + " — ", StringComparison.Ordinal)); }, "tab search opens the requested actual tab");
        SelectSerialRecord(); Key("Enter"); Chord("LCtrl+L"); Chord("LCtrl+C"); SelectSerialTab(destination); Chord("LCtrl+V"); Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("3 /", StringComparison.Ordinal)); }, "first reference is filed");
        names = SerialTaskNames(); Check(names.Length >= 2, "next task names its source tab");
        SelectSerialTab(names[0]); SelectSerialRecord(); Key("Enter"); Chord("LCtrl+L"); Chord("LCtrl+C");
        SelectSerialTab(destination); Chord("LCtrl+V");
        CheckDossier("night", "подготовлено", true, "dossier-night-last-pending-125");
        Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("4 /", StringComparison.Ordinal)); }, "second reference is filed");
        CheckDossier("night", "принято", false, "dossier-night-ready-to-file-125");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Действие: ") && !node.Current.HelpText.Contains(": подготовлено")); }, "the real final document action is available");
        Key("Enter");
        Until(delegate { return SelectionMatches("LivePracticeStatus", node => node.Current.Name.Contains("1/6")) &&
            SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("0 /", StringComparison.Ordinal)); }, "one serial material is saved and the next begins");
        CaptureReferenceFrame("serial-first-material-125");
    }

    private static void CheckSerialFolder(int count, bool finished, int percent)
    {
        string chapter = Name("SerialChapter-1");
        Check(SelectionVisible("SerialFolderOpen") && Find("SerialFolderOpen").Current.HelpText.Contains(count.ToString()), "folder entry reflects collected sources");
        Find("SerialFolderOpen").SetFocus(); Key("Enter");
        Until(delegate { return SelectionVisible("SerialFolderList") && SelectionVisible("SerialFolderArticleTitle"); }, "folder opens through keyboard");
        Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == (finished ? "SerialFolderCorrection" : "SerialFolderItem-0"); }, "selected first page receives keyboard focus");
        Check(SelectionExists("SerialFolderCorrection") == finished, "correction appears only for completed story");
        for (int i = 0; i < count; i++) Check(SelectionExists("SerialFolderItem-" + i), "collected material appears " + i);
        Check(!SelectionExists("SerialFolderItem-" + count), "uncollected material does not appear");
        if (finished)
        {
            Check(Name("SerialFolderArticleTitle") == "Утреннее опровержение" && SelectionMatches("SerialFolderCorrectionText", node => node.Current.Name.Contains("\n\n")), "correction opens first and retains both paragraphs");
            CaptureReferenceFrame("p33-folder-correction-" + percent);
            Find("SerialFolderCorrection").SetFocus(); Key("Down");
            Until(delegate { return SelectionMatches("SerialFolderItem-0", node => node.Current.HasKeyboardFocus) && SelectionVisible("SerialFolderReport") && SelectionVisible("SerialFolderVoice"); }, "keyboard opens first collected source");
        }
        else
        {
            Until(delegate { return SelectionVisible("SerialFolderReport") && SelectionVisible("SerialFolderVoice"); }, "first material compares broadcast and call");
            if (count == 1) Check(!SelectionExists("SerialFolderDocument") && !SelectionExists("SerialFolderProof") && !SelectionExists("SerialFolderNotes"), "not-yet-collected evidence is absent");
            else Check(SelectionExists("SerialFolderDocument") && SelectionExists("SerialFolderProof") && SelectionMatches("SerialFolderNotes", node => node.Current.Name.Contains("Убрали из выпуска") && !node.Current.Name.Contains("Передано")), "partial chapter shows only collected evidence");
        }
        string first = Name("SerialFolderArticleTitle");
        Console.WriteLine("P33 folder requested=" + percent + "% " + Find("SerialFolderReader").Current.HelpText);
        Check(!String.IsNullOrWhiteSpace(first) && !String.IsNullOrWhiteSpace(Name("SerialFolderReport")) && !String.IsNullOrWhiteSpace(Name("SerialFolderVoice")), "the actual source is readable to UIA");
        if (finished)
        {
            Check(SelectionExists("SerialFolderDocument") && SelectionExists("SerialFolderProof") && SelectionExists("SerialFolderNotes"), "completed record contains its real supporting evidence");
            Check(Name("SerialFolderNotes").Contains("Убрали из выпуска") && Name("SerialFolderNotes").Contains("voice-") && Name("SerialFolderNotes").Contains("Передано"), "only collected status is shown");
        }
        CaptureReferenceFrame("p33-folder-source-" + count + "-" + percent);
        var area = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
        if (finished && area.Width >= 1672 && area.Height >= 941)
        {
            ResizeOwnedEditorClient(1672, 941, true);
            Until(delegate { return SelectionVisible("SerialFolderList") && SelectionVisible("SerialFolderArticleTitle"); }, "folder remains readable in large window");
            Console.WriteLine("P33 folder large requested=" + percent + "% " + Find("SerialFolderReader").Current.HelpText);
            CaptureReferenceFrame("p33-folder-source-large-" + percent);
            ResizeOwnedEditorClient(960, 600, true);
        }
        Key("Tab");
        Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "SerialFolderReader"; }, "Tab reaches the reading pane");
        object scrollPattern;
        if (Find("SerialFolderReader").TryGetCurrentPattern(ScrollPattern.Pattern, out scrollPattern))
        {
            var reader = (ScrollPattern)scrollPattern;
            if (reader.Current.VerticallyScrollable)
            {
                double before = reader.Current.VerticalScrollPercent; Key("PageDown");
                Until(delegate { return reader.Current.VerticalScrollPercent > before; }, "PageDown scrolls long source text");
            }
        }
        if (count > 1)
        {
            Find("SerialFolderItem-0").SetFocus(); Key("Down");
            Until(delegate { return SelectionMatches("SerialFolderItem-1", node => node.Current.HasKeyboardFocus) && Name("SerialFolderArticleTitle") != first; }, "arrow selects another real source");
            CaptureReferenceFrame("p33-folder-next-source-" + percent);
            Key("Up"); Until(delegate { return SelectionMatches("SerialFolderItem-0", node => node.Current.HasKeyboardFocus) && Name("SerialFolderArticleTitle") == first; }, "arrow returns to first source");
            if (!finished)
            {
                Key("End");
                Until(delegate { return SelectionMatches("SerialFolderItem-" + (count - 1), node => node.Current.HasKeyboardFocus) && SelectionExists("SerialFolderDocument") && !SelectionExists("SerialFolderNotes"); }, "later partial record does not reveal the next chapter");
                CaptureReferenceFrame("p33-folder-partial-source-" + percent);
            }
        }
        Key("Esc");
        Until(delegate { var f = AutomationElement.FocusedElement; return SelectionVisible("SerialPage") && f != null && f.Current.AutomationId == "SerialFolderOpen"; }, "Escape returns focus to the folder link");
        Check(Name("SerialChapter-1") == chapter && SelectionVisible("SerialStart"), "reading leaves chapter progress and primary action intact");
        CaptureReferenceFrame("p33-folder-return-" + percent);
    }

    private static void CheckSerialLayouts()
    {
        foreach (int percent in new[] { 100, 125 })
        {
            Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home before serial scale");
            Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "serial scale setting");
            Find("StudioInterfaceScale").SetFocus(); Key("End");
            for (int step = percent; step < 125; step += 5) Key("Up");
            var scale = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
            Check(scale.Current.GetSelection().Any(item => item.Current.Name == percent + "%"), "serial requested scale " + percent);
            ResizeOwnedEditorClient(960, 600, true);
            Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "scaled home for serial");
            Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("LiveSerial"); }, "serial entry is present");
            string serialProfile = percent == 100 ? "ubuntu" : "windows";
            Invoke("LabDesktopProfile-" + serialProfile);
            Until(delegate { return Name("LabDesktopProfile-" + serialProfile).Contains("выбрано"); }, "serial desktop profile " + serialProfile);
            Invoke("LiveSerial"); Until(delegate { return SelectionVisible("SerialTitle") && SelectionVisible("SerialStart"); }, "serial page opens");
            Check(Name("SerialTitle") == "Второе включение", "serial title is exposed");
            Check(!SelectionExists("SerialFolderOpen"), "empty story has no folder link");
            Check(!Find("SerialChapter-2").Current.IsEnabled && Name("SerialChapter-2").Contains("закрыта"), "future chapter is locked without its title");
            Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "SerialStart"; }, "serial primary action receives focus");
            Console.WriteLine("SERIAL requested=" + percent + "% " + Find("SerialPage").Current.HelpText);
            CaptureReferenceFrame("serial-page-small-" + percent);
            var area = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
            if (area.Width >= 1672 && area.Height >= 941)
            {
                ResizeOwnedEditorClient(1672, 941, true);
                Console.WriteLine("SERIAL large requested=" + percent + "% " + Find("SerialPage").Current.HelpText);
                CaptureReferenceFrame("serial-page-large-" + percent);
                ResizeOwnedEditorClient(960, 600, true);
            }
            else Console.WriteLine("SKIP large serial view: work area " + area.Width + "x" + area.Height);
            Find("SerialStart").SetFocus(); Key("Enter");
            Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask") && SelectionVisible("LivePracticeStatus"); }, "serial first chapter starts by keyboard");
            string storyStatus = Name("LivePracticeStatus");
            var issueClock = System.Text.RegularExpressions.Regex.Match(Find("FieldScene").Current.HelpText, @"\b\d{2}:\d{2}\s*·\s*WP-");
            Check(issueClock.Success && storyStatus.Contains("/"), "shift sheet shows story time and HUD shows progress");
            string storyTime = issueClock.Value.Substring(0, 5);
            Check(!storyStatus.StartsWith(storyTime, StringComparison.Ordinal), "HUD does not duplicate the shift sheet time");
            string savedStoryScene = Find("FieldScene").Current.HelpText, savedStoryTask = Name("SelectionTask"), savedStoryProgress = Name("SelectionProgress");
            Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "serial time during F7");
            CheckDemoHeaderLayout("FieldScene");
            Check(!Name("LivePracticeStatus").StartsWith(storyTime, StringComparison.Ordinal), "F7 does not duplicate the shift sheet time");
            CaptureReferenceFrame("serial-clock-demo-" + serialProfile + "-" + percent);
            Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip") && SelectionMatches("FieldScene", node => node.Current.HelpText == savedStoryScene) &&
                SelectionMatches("SelectionTask", node => node.Current.Name == savedStoryTask) && Name("SelectionProgress") == savedStoryProgress; }, "serial demonstration restores scene, task and progress");
            Check(!Name("LivePracticeStatus").StartsWith(storyTime, StringComparison.Ordinal), "shift sheet time remains unduplicated after F7");
            CaptureReferenceFrame("serial-clock-work-" + serialProfile + "-" + percent);
            Chord("LCtrl+F");
            Until(delegate { return Name("LivePracticeStatus").StartsWith(storyTime, StringComparison.Ordinal); }, "story time returns while find covers the sheet issue");
            CaptureReferenceFrame("serial-clock-find-" + serialProfile + "-" + percent);
            Key("Esc");
            Until(delegate { return !Name("LivePracticeStatus").StartsWith(storyTime, StringComparison.Ordinal); }, "closing find restores the sheet clock");
            Chord("LAlt+F");
            Until(delegate { return Name("LivePracticeStatus").StartsWith(storyTime, StringComparison.Ordinal); }, "story time returns under browser menu");
            CaptureReferenceFrame("serial-clock-menu-" + serialProfile + "-" + percent);
            Key("Esc");
            Until(delegate { return !Name("LivePracticeStatus").StartsWith(storyTime, StringComparison.Ordinal); }, "closing browser menu restores the sheet clock");
            if (percent == 100)
            {
                Invoke("SelectionPause"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "serial clock check can pause");
                Invoke("SelectionLeave"); Until(delegate { return SelectionVisible("SerialStart"); }, "serial clock check returns to story");
            }
            else
            {
                Check(Name("LivePracticeStatus").Contains("/"), "chapter progress is visible beside time");
                string task = Name("SelectionTask"), progress = Name("SelectionProgress"), scene = Find("FieldScene").Current.HelpText;
                CaptureReferenceFrame("serial-first-task-125");
                Invoke("SelectionPause"); Until(delegate { return SelectionVisible("SelectionResume"); }, "serial lesson pauses");
                CheckPauseArchive("serial-pause-archive", true);
                Invoke("SelectionResume");
                Until(delegate { return SelectionVisible("FieldScene") && Name("SelectionTask") == task && Name("SelectionProgress") == progress && Find("FieldScene").Current.HelpText == scene; }, "archive returns to the exact serial lesson");
                CaptureReferenceFrame("serial-return-from-archive-125");
                Invoke("SelectionPause"); Until(delegate { return SelectionVisible("LivePracticeFinish"); }, "serial pause offers early result");
                Invoke("LivePracticeFinish");
                Until(delegate { return SelectionVisible("LivePracticeResult") && SelectionVisible("LivePracticeContinue") && SelectionVisible("LivePracticeBack"); }, "short serial attempt retains continuation and story return");
                CaptureReferenceFrame("serial-short-result-125");
                Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "LivePracticeContinue"; }, "short result focuses continuation");
                Key("Enter");
                Until(delegate { return SelectionVisible("FieldScene") && Name("SelectionTask") == task && Name("SelectionProgress") == progress && Find("FieldScene").Current.HelpText == scene; }, "short result resumes the same work");
                Invoke("SelectionPause"); Until(delegate { return SelectionVisible("LivePracticeFinish"); }, "resumed chapter can finish");
                Invoke("LivePracticeFinish"); Until(delegate { return SelectionVisible("LivePracticeBack"); }, "second short result offers story");
                Invoke("LivePracticeBack"); Until(delegate { return SelectionVisible("SerialStart"); }, "short result returns to its story");
                Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "SerialStart"; }, "return focuses the next serial action");
                CaptureReferenceFrame("serial-return-story-125");
                Key("Enter"); Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "chapter can be entered again");
                CheckSerialFirstMaterial();
                Invoke("SelectionPause"); Until(delegate { return SelectionVisible("LivePracticeFinish"); }, "reentered chapter can finish after a material");
                Find("LivePracticeFinish").SetFocus(); Key("Enter");
                Until(delegate { return SelectionVisible("LivePracticeOutcomeStatus") && SelectionVisible("LivePracticeBack"); }, "real first-material result opens");
                Check(!Name("LivePracticeOutcomeStatus").Contains("Глава пройдена"), "one material does not complete the chapter");
                CaptureReferenceFrame("p33-serial-01-material-result-125");
                Find("LivePracticeBack").SetFocus(); Key("Enter");
                Until(delegate { return SelectionVisible("SerialStart") && SelectionMatches("SerialChapter-1", node => node.Current.Name.Contains("1 из 6")); }, "saved material remains in the story");
                Check(!Find("SerialChapter-2").Current.IsEnabled, "next chapter remains locked after one material");
                CaptureReferenceFrame("serial-one-material-return-125");
                CheckSerialFolder(1, false, percent);
            }
            Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "serial page returns to Live");
            Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "LiveSerial"; }, "serial entry regains focus on return");
        }
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home to restore serial scale");
        Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "restore scale after serial");
        Find("StudioInterfaceScale").SetFocus(); Key("Home");
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home after serial");
        Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "Live after serial");
        TypingProofClient.Fit(app, trainer);
    }

    private static bool MailShown()
    {
        return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains(". Кому:") &&
            node.Current.HelpText.Contains(". Тема:") && node.Current.HelpText.Contains(". Контекст: "));
    }

    private static void SelectMailGuideTarget()
    {
        var names = System.Text.RegularExpressions.Regex.Matches(Name("SelectionTask"), @"«([^»]+)»");
        Check(names.Count >= 2, "guide task identifies name and note");
        string name = names[0].Groups[1].Value, note = names[1].Groups[1].Value;
        Key("Home");
        for (int i = 0; i < 50; i++)
        {
            string summary = Find("FieldScene").Current.HelpText;
            int selected = summary.IndexOf("Выбрано:", StringComparison.Ordinal);
            string row = selected < 0 ? "" : summary.Substring(selected);
            if (row.Contains(name) && row.Contains(note)) return;
            Key("Down");
        }
        throw new InvalidOperationException("Cannot find the guide row named by the task: " + name + ", " + note);
    }

    private static void CheckMailRevision()
    {
        Chord("LCtrl+LShift+T");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 /", StringComparison.Ordinal)); }, "restore guide tab");
        bool bookmarked = false, verified = false, attached = false, revised = false;
        // The three versions of this letter ask for the draft, a bookmark and two files in different orders.
        for (int step = 1; step <= 4; step++)
        {
            string task = Name("SelectionTask");
            string next = (step + 1).ToString() + " /";
            string outcome;
            if (task.StartsWith("В «Вложениях»", StringComparison.Ordinal))
            {
                var number = System.Text.RegularExpressions.Regex.Match(task, @"номером (\d+)");
                Check(!attached && number.Success, "attachment task names a ticket");
                Chord("LAlt+LShift+Tab"); Chord("LCtrl+F"); Chord("LCtrl+A"); EnterCharacters(number.Groups[1].Value); Key("Esc");
                Chord("LShift+Down"); Chord("LCtrl+C");
                if (verified) { Chord("LAlt+Tab"); Chord("LCtrl+1"); }
                else Chord("LAlt+LShift+Tab");
                Chord("LCtrl+V");
                Until(delegate { return MailShown() && SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Ожидают добавления:")); }, "two files await addition to the actual mail");
                CaptureReferenceFrame("mail-workday-05-pending-files-125"); Key("Enter");
                attached = true;
                outcome = "attachments accepted";
            }
            else if (task.StartsWith("Проверьте ссылку", StringComparison.Ordinal))
            {
                Check(revised && !verified, "check the actual address from the edited letter");
                Chord("LShift+Home"); Chord("LCtrl+C"); Chord("LCtrl+T"); Chord("LCtrl+V"); Key("Enter");
                verified = true;
                outcome = "open the copied address in a new tab";
            }
            else
            {
                bool edit = task.StartsWith("Замените прежнюю ссылку", StringComparison.Ordinal);
                Check(edit ? !revised : !bookmarked && task.StartsWith("Добавьте в закладки", StringComparison.Ordinal),
                    "recognise current guide task");
                if (attached) Chord("LAlt+LShift+Tab");
                if (verified) { Key("Tab"); Key("Enter"); }
                else if (bookmarked) Chord("LAlt+Left");
                SelectMailGuideTarget(); Key("Enter");
                if (edit)
                {
                    Chord("LCtrl+L"); Chord("LCtrl+C"); Chord("LAlt+Tab");
                    Until(delegate { return MailShown() && SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Редактируется строка 1")); }, "return to editable old URL");
                    CaptureReferenceFrame("mail-workday-05-before-selection-125");
                    Chord("LShift+End");
                    Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("mail-caret-visible=True") && node.Current.ItemStatus.Contains("mail-selection-visible=True")); }, "URL selection and caret are visible");
                    CaptureReferenceFrame("mail-workday-05-selected-url-125");
                    Chord("LCtrl+V");
                    revised = true;
                    outcome = "correct URL replaces the selection";
                }
                else
                {
                    Chord("LCtrl+D"); Key("Enter");
                    bookmarked = true;
                    outcome = "bookmark the requested guide";
                }
            }
            Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith(next, StringComparison.Ordinal)); }, outcome);
            if (task.StartsWith("Замените прежнюю ссылку", StringComparison.Ordinal)) CaptureReferenceFrame("mail-workday-05-replaced-url-125");
        }
        Check(revised && verified && attached && bookmarked, "letter, revised address, files and bookmark are all checked");
    }

    private static void CheckWorkdayMailLayouts()
    {
        foreach (int percent in new[] { 100, 125 })
        {
            Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home before mail scale");
            Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "mail scale setting");
            Find("StudioInterfaceScale").SetFocus(); Key("End");
            for (int step = percent; step < 125; step += 5) Key("Up");
            var scale = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
            Check(scale.Current.GetSelection().Any(item => item.Current.Name == percent + "%"), "mail requested scale " + percent);
            ResizeOwnedEditorClient(960, 600, true);
            Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "scaled home for mail");
            Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "scaled Live for mail");
            bool windowsProfile = SelectionMatches("LabDesktopProfile-windows", node => node.Current.Name.Contains("выбрано"));
            foreach (string lesson in new[] { "workday-01", "workday-04", "workday-05", "circle-03" })
            {
                string family = lesson.StartsWith("circle", StringComparison.Ordinal) ? "circle" : "workday";
                string card = "SelectionStart-field-" + lesson;
                Invoke("HomeClass-" + family); Until(delegate { return SelectionExists(card); }, "mail lesson catalogue " + lesson);
                Invoke("LiveSingle"); RevealSelectionLesson(card); Invoke(card);
                Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "mail task " + lesson);
                for (int i = 0; i < 5 && !MailShown(); i++) Chord("LAlt+LShift+Tab");
                Until(MailShown, "open real mail " + lesson);
                string before = Find("FieldScene").Current.HelpText;
                Check(!before.Contains(". Контекст: ."), "real letter has its context " + lesson);
                if (lesson == "workday-05" && percent == 125 && windowsProfile)
                {
                    string progress = Name("SelectionProgress");
                    Chord("LAlt+2");
                    // Allow the asynchronous physical-key hook to dispatch the
                    // no-op; unlike a positive action it has no UIA transition.
                    Wait(250);
                    Check(MailShown() && Find("FieldScene").Current.HelpText == before && Name("SelectionProgress") == progress,
                        "Alt+2 in Windows Chrome mail does not leave the letter or change progress");
                    CaptureReferenceFrame("p37-mail-alt-2-stays");
                }
                CaptureReferenceFrame("mail-" + lesson + "-" + percent);
                if (lesson == "workday-05")
                {
                    var area = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
                    if (area.Width >= 1672 && area.Height >= 941)
                    {
                        ResizeOwnedEditorClient(1672, 941, true);
                        CaptureReferenceFrame("mail-workday-05-large-" + percent);
                        ResizeOwnedEditorClient(960, 600, true);
                    }
                    else Console.WriteLine("SKIP large mail view: work area " + area.Width + "x" + area.Height);
                }
                if (lesson == "workday-05" && percent == 125)
                {
                    CheckRequestedDemo();
                    Until(delegate { return MailShown() && Find("FieldScene").Current.HelpText == before; }, "F7 restores the same letter and context");
                    CaptureReferenceFrame("mail-workday-05-after-demo-125");
                    CheckMailRevision();
                }
                CloseFieldMission(card); Key("Esc");
                Until(delegate { return SelectionVisible("HomeClass-code"); }, "mail returns to Live " + lesson);
            }
        }
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home to restore scale");
        Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "restore scale setting");
        Find("StudioInterfaceScale").SetFocus(); Key("Home");
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home after mail layouts");
        Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "Live after mail layouts");
        TypingProofClient.Fit(app, trainer);
    }

    private static int FilePageCount(string profile)
    {
        string help = Find("FieldScene").Current.HelpText;
        var counts = System.Text.RegularExpressions.Regex.Match(help,
            @"Окон файлового менеджера: (\d+); вкладок в текущем окне: (\d+)");
        int windows, tabs;
        Check(counts.Success && Int32.TryParse(counts.Groups[1].Value, out windows) && windows > 0 &&
            Int32.TryParse(counts.Groups[2].Value, out tabs) && tabs > 0, "file window and tab counts are valid and accessible");
        return Int32.Parse(counts.Groups[profile == "windows" ? 1 : 2].Value);
    }

    private static string AccessibleFilePath(string help)
    {
        var match = System.Text.RegularExpressions.Regex.Match(help,
            @"\. Путь: (.*?)(?=\. (?:Окон файлового менеджера|Фокус|Поиск|Выделено|Курсор|Выбрано)|$)");
        return match.Success ? match.Groups[1].Value : "";
    }

    // Windows lesson folders are separate Explorer windows, while Ubuntu
    // lesson folders share one Files window. Keep this distinction in the route.
    private static void SwitchFileLessonPage(string profile, int from, int to)
    {
        if (from == to) return;
        int count = FilePageCount(profile);
        Check(from >= 0 && to >= 0 && from < count && to < count, "required file source and destination exist");
        string previous = AccessibleFilePath(Find("FieldScene").Current.HelpText);
        Check(previous.Length > 0, "current folder path is accessible");
        if (profile != "windows")
        {
            Chord("LAlt+" + (to + 1));
            Until(delegate { return SelectionMatches("FieldScene", node => {
                string path = AccessibleFilePath(node.Current.HelpText); return path.Length > 0 && path != previous;
            }); }, "Files tab changes the actual folder");
            return;
        }
        string key = to > from ? "LCtrl+LAlt+PageDown" : "LCtrl+LAlt+PageUp";
        for (int i = 0; i < Math.Abs(to - from); i++)
        {
            previous = AccessibleFilePath(Find("FieldScene").Current.HelpText);
            Chord(key);
            Until(delegate { return SelectionMatches("FieldScene", node => {
                string path = AccessibleFilePath(node.Current.HelpText); return path.Length > 0 && path != previous;
            }); }, "switch to a different Explorer folder within the trainer");
        }
    }

    private static void CheckFileViewTransfer(string profile, int percent)
    {
        string task = Name("SelectionTask");
        var file = System.Text.RegularExpressions.Regex.Match(task, @"([a-z0-9][a-z0-9-]*\.[a-z0-9]+)\.?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        string search = profile == "windows" ? "LCtrl+E" : "LCtrl+F";
        int completed = 0;
        if (file.Success)
        {
            string note = file.Groups[1].Value;
            SwitchFileLessonPage(profile, 0, 2);
            Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Фокус в списке файлов")); }, "source folder focused");
            Chord(search); Chord("LCtrl+A"); EnterCharacters(note);
            Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("запрос: " + note) && node.Current.HelpText.Contains("фокус в поиске")); }, "filter and source scope are exposed");
            Key("Esc"); Chord("LCtrl+C"); SwitchFileLessonPage(profile, 2, 0); Chord("LCtrl+V");
            Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 /", StringComparison.Ordinal)) &&
                SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Выделено объектов: 1: " + note)); }, "copy selects the actual destination file");
            completed++;
        }
        var group = System.Text.RegularExpressions.Regex.Match(Name("SelectionTask"), @"все ([234]) файла с номером (\d+)");
        Check(group.Success, "group task names its size and ticket");
        int count = Int32.Parse(group.Groups[1].Value);
        string ticket = group.Groups[2].Value;
        string selected = "Выделено объектов: " + count + ": ";
        SwitchFileLessonPage(profile, 0, 1); Chord(search); Chord("LCtrl+A"); EnterCharacters(ticket);
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("запрос: " + ticket) && node.Current.HelpText.Contains("фокус в поиске")); }, "group filter remains visible");
        CaptureReferenceFrame("files-" + profile + "-filter-" + percent);
        Key("Esc");
        for (int index = 1; index < count; index++) Chord("LShift+Down");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains(selected)); }, "named source group selected");
        Chord("LCtrl+Home");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains(selected) &&
            node.Current.HelpText.Contains("Курсор: ") && !System.Text.RegularExpressions.Regex.IsMatch(node.Current.HelpText, @"Курсор: [^.;]*-" + ticket + "-")); }, "cursor can leave selected group");
        CaptureReferenceFrame("files-" + profile + "-source-" + percent);
        Chord("LCtrl+X"); SwitchFileLessonPage(profile, 1, 0); Chord("LCtrl+V");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith((completed + 1) + " /", StringComparison.Ordinal)) &&
            SelectionMatches("FieldScene", node => node.Current.HelpText.Contains(selected)); }, "pasted group remains selected");
        CaptureReferenceFrame("files-" + profile + "-paste-" + percent);
        var area = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
        if (area.Width >= 1672 && area.Height >= 941)
        {
            ResizeOwnedEditorClient(1672, 941, true);
            CaptureReferenceFrame("files-" + profile + "-paste-large-" + percent);
            ResizeOwnedEditorClient(960, 600, true);
        }
        else Console.WriteLine("SKIP large file view: work area " + area.Width + "x" + area.Height);
        Chord("LCtrl+Z");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith(completed + " /", StringComparison.Ordinal)) &&
            SelectionMatches("FieldScene", node => !node.Current.HelpText.Contains(selected)); }, "undo removes the group and restores task state");
        CaptureReferenceFrame("files-" + profile + "-undo-" + percent);
    }

    private static void CheckEditorProblemMarkers()
    {
        foreach (int percent in new[] { 100, 125 })
        {
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home before diagnostics scale");
        Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "diagnostics scale setting");
        Find("StudioInterfaceScale").SetFocus(); Key("End");
        for (int step = percent; step < 125; step += 5) Key("Up");
        var scaleChoice = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
        Check(scaleChoice.Current.GetSelection().Any(item => item.Current.Name == percent + "%"), "diagnostics requested scale " + percent);
        ResizeOwnedEditorClient(960, 600, true);
        var bounds = window.Current.BoundingRectangle;
        double fitted = Math.Min(percent / 100.0, Math.Min(bounds.Width / 960.0, bounds.Height / 620.0));
        Console.WriteLine("ISSUE SCALE requested=" + percent + "% fitted=" + fitted.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home at diagnostics scale");
        Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "Live at diagnostics scale");
        Invoke("HomeClass-code"); const string card = "SelectionStart-field-code-07";
        Until(delegate { return SelectionExists(card); }, "diagnostics catalog"); Invoke("LiveSingle"); RevealSelectionLesson(card); Invoke(card);
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";diagnostics=0;diagnostics-visible=0;problems=4")); }, "four problems exist outside the initial document");
        CheckRequestedDemo();
        // One edition asks for the second issue in the file first.
        Key("F8");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";diagnostics=2;diagnostics-visible=2;problems=4")); }, "first diagnostic is visible");
        if (!Name("SelectionProgress").StartsWith("1 /", StringComparison.Ordinal)) Key("F8");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";diagnostics=2;diagnostics-visible=2;problems=4")) &&
            SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 /", StringComparison.Ordinal)); }, "F8 reveals two marks in the active file");
        string prompt = Name("SelectionTask");
        string repair = prompt.Contains("запятую") ? "," : prompt.Contains("двоеточие") ? "LShift+;" : "LShift+0";
        Check(repair != "LShift+0" || prompt.Contains("скобку"), "task names the missing mark");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";issue-open=True;issue-visible=True;issue-caret-visible=True")); }, "inline issue and caret are visible");
        Check(Name("SelectionPause") == "Пауза", "pause does not promise Esc while issue is open");
        string before = Find("FieldScene").Current.HelpText;
        string issueStatus = Find("FieldScene").Current.ItemStatus;
        string originalProgress = Name("SelectionProgress");
        CaptureReferenceFrame("p25-issue-first-small-" + percent);
        var area = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
        if (area.Width >= 1672 && area.Height >= 941)
        {
            ResizeOwnedEditorClient(1672, 941, true);
            Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";issue-open=True;issue-visible=True;issue-caret-visible=True")); }, "issue and caret visible in large window");
            CaptureReferenceFrame("p25-issue-first-large-" + percent);
            ResizeOwnedEditorClient(960, 600, true);
        }
        else Console.WriteLine("SKIP large issue view: work area " + area.Width + "x" + area.Height);
        Key("F7");
        Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "F7 issue demonstration opens");
        CaptureReferenceFrame("p25-issue-demo-small-" + percent);
        Key("F7");
        Until(delegate { return !SelectionVisible("SelectionDemoSkip"); }, "F7 reaches handover");
        Key("LShift");
        Until(delegate { return !SelectionExists("SelectionDemoShow") && SelectionMatches("FieldScene", node => node.Current.HelpText == before && node.Current.ItemStatus == issueStatus) && Name("SelectionProgress") == originalProgress; }, "F7 restores issue, caret and progress");
        Key("Esc");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";issue-open=False")) && Name("SelectionPause") == "Пауза · Esc"; }, "Escape closes issue without pausing");
        var oldCaret = System.Text.RegularExpressions.Regex.Match(before, @"Каретка: (\d+); начало выделения: (\d+)");
        Check(oldCaret.Success && Find("FieldScene").Current.HelpText.Contains(oldCaret.Value), "Escape preserves caret and selection");
        Check(Name("SelectionProgress") == originalProgress, "closing issue does not change progress");
        Key("F8");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText == before && node.Current.ItemStatus == issueStatus); }, "F8 reopens same issue at the same caret");
        Key("F8"); Key("F8");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";diagnostics=2;diagnostics-visible=2;problems=4")) && Find("FieldScene").Current.HelpText != before; }, "next file retains its own two marks");
        Chord("LShift+F8"); Chord("LShift+F8");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText == before && node.Current.ItemStatus.Contains(";diagnostics=2;diagnostics-visible=2;problems=4")); }, "reverse navigation restores the original caret and marks");
        Key(repair == "," ? "." : ",");
        Until(delegate { return Name("SelectionProgress").EndsWith("Ошибки: 1", StringComparison.Ordinal) &&
            SelectionMatches("FieldScene", node => node.Current.HelpText == before && node.Current.ItemStatus.Contains(";diagnostics=2;diagnostics-visible=2;problems=4")); }, "wrong sign preserves both problems");
        CaptureReferenceFrame("p25-issue-wrong-small-" + percent);
        Chord(repair);
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";diagnostics=1;diagnostics-visible=1;problems=3")); }, "correct insertion removes one local and one global problem");
        CaptureReferenceFrame("p25-issue-corrected-small-" + percent);
        Chord("LCtrl+Z");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";diagnostics=2;diagnostics-visible=2;problems=4")); }, "undo restores the marker and count");
        Chord(repair);
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";diagnostics=1;diagnostics-visible=1;problems=3")); }, "repair removes them again");
        CloseFieldMission(card); Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "diagnostics returns to Live");
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home after diagnostics");
        Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "restore scale after diagnostics");
        Find("StudioInterfaceScale").SetFocus(); Key("Home");
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "restored home after diagnostics");
        Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "restored Live after diagnostics");
        }
        TypingProofClient.Fit(app, trainer);
    }

    private static void CheckFileViewLayouts()
    {
        foreach (int percent in new[] { 100, 125 })
        {
            Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home before file layouts");
            Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "file scale setting");
            Find("StudioInterfaceScale").SetFocus(); Key("End");
            for (int step = percent; step < 125; step += 5) Key("Up");
            var choice = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
            Check(choice.Current.GetSelection().Any(item => item.Current.Name == percent + "%"), "file requested scale " + percent);
            ResizeOwnedEditorClient(960, 600, true);
            var outer = window.Current.BoundingRectangle;
            double fitted = Math.Min(percent / 100.0, Math.Min(outer.Width / 960.0, outer.Height / 620.0));
            Console.WriteLine("FILE SCALE requested=" + percent + "% fitted=" + fitted.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
            Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home with file scale");
            Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "Live home with file scale");
            foreach (string profile in new[] { "windows", "ubuntu" })
            {
                Invoke("LabDesktopProfile-" + profile);
                Until(delegate { return Name("LabDesktopProfile-" + profile).Contains("выбрано"); }, "file desktop profile " + profile);
                Invoke("HomeClass-" + profile);
                Until(delegate { return SelectionExists("SelectionStart-field-" + profile + "-01"); }, "file lesson catalog " + profile);
                Invoke("LiveSingle");
                for (int number = 1; number <= 10; number++)
                {
                    string id = "SelectionStart-field-" + profile + "-" + number.ToString("00");
                    RevealSelectionLesson(id); Invoke(id);
                    Until(delegate { return SelectionVisible("FieldScene") && SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Фокус в списке файлов")); }, "file lesson opened " + id);
                    int availablePages = FilePageCount(profile);
                    bool switched = availablePages > 1;
                    if (switched) SwitchFileLessonPage(profile, 0, 1);
                    else Console.WriteLine("FILE VIEW " + id + ": one " + (profile == "windows" ? "window" : "tab") + "; capture current folder");
                    Until(delegate { return SelectionMatches("FieldScene", node => AccessibleFilePath(node.Current.HelpText).Length > 0); }, "file location is announced " + id);
                    CaptureReferenceFrame("files-" + profile + "-" + number.ToString("00") + "-" + percent);
                    Chord("LCtrl+L");
                    Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Фокус в адресной строке")); }, "address receives focus " + id);
                    if (number == 2 || number == 8 || number == 10) CaptureReferenceFrame("files-" + profile + "-" + number.ToString("00") + "-address-" + percent);
                    Key("Esc");
                    Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Фокус в списке файлов")); }, "address returns to list " + id);
                    if (number == 2)
                    {
                        if (switched) SwitchFileLessonPage(profile, 1, 0);
                        CheckFileViewTransfer(profile, percent);
                    }
                    CloseFieldMission(id);
                }
                Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "file catalog returns home " + profile);
            }
        }
        Invoke("LabDesktopProfile-windows"); Until(delegate { return Name("LabDesktopProfile-windows").Contains("выбрано"); }, "file tests restore Windows profile");
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home after file layouts");
        Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "restore scale after file layouts");
        Find("StudioInterfaceScale").SetFocus(); Key("Home");
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "restored home");
        TypingProofClient.Fit(app, trainer);
        Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "restored Live after file layouts");
    }

    private static void CheckChromeFrame()
    {
        Invoke("HomeClass-chrome"); const string first = "SelectionStart-field-chrome-01";
        Until(delegate { return SelectionVisible(first); }, "Chrome catalog"); Invoke("LiveSingle");
        RevealSelectionLesson(first); Invoke(first);
        Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "Chrome workspace");
        CheckActiveFrame(7);
        CheckDossier("cinema", "место для вставки", true, "dossier-cinema-ready");
        Check(Name("SelectionTask").Contains("Вечерний сеанс"), "Chrome task identifies the destination");
        CheckRequestedDemo();
        CaptureReferenceFrame("live-field-chrome-after-demo");
        Chord("LCtrl+H");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Фокус: поиск")); }, "history search receives focus");
        CheckFieldSceneBounds("history search");
        foreach (char character in "airtime") { Send(Character(character)); Wait(50); }
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Поиск в истории: airtime") &&
            !node.Current.HelpText.Contains("Записей: 0")); }, "history filters visited pages");
        foreach (string target in new[] { "очистить поиск", "История Chrome", "По дате", "флажок", "ссылка", "меню записи" })
        {
            Key("Tab");
            Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Фокус: " + target)); }, "history focus reaches " + target);
        }
        CaptureReferenceFrame("live-chrome-history-focus");
        Chord("LCtrl+W");
        Until(delegate { return SelectionMatches("FieldScene", node => !node.Current.HelpText.Contains("История Chrome. Поиск в истории:")); }, "closing history returns to the task");
        string task = Name("SelectionTask");
        var names = System.Text.RegularExpressions.Regex.Matches(task, @"«([^»]+)»");
        var time = System.Text.RegularExpressions.Regex.Match(task, @"после (\d{2}:\d{2})");
        Check(names.Count >= 3 && time.Success, "task names screening and time");
        string wanted = names[names.Count - 1].Groups[1].Value;
        TimeSpan threshold = TimeSpan.Parse(time.Groups[1].Value);
        Chord("LCtrl+2"); Key("Home");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-family=cinema") && node.Current.HelpText.Contains("Выбрано:")); }, "cinema list is rendered");
        CaptureReferenceFrame("web-cinema-list");
        Key("PageDown");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";web-scroll=") && SelectionOffset(node.Current.ItemStatus, "web-scroll") > 0); }, "PageDown scrolls the web document");
        CaptureReferenceFrame("web-cinema-scrolled");
        Key("PageUp");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";web-scroll=") && SelectionOffset(node.Current.ItemStatus, "web-scroll") == 0); }, "PageUp returns toward the top of the web document");
        string initialRow = Find("FieldScene").Current.HelpText;
        var firstCode = System.Text.RegularExpressions.Regex.Match(initialRow, @"Выбрано: ([^·]+) ·");
        var digits = System.Text.RegularExpressions.Regex.Match(firstCode.Success ? firstCode.Groups[1].Value : "", @"\d+");
        Check(digits.Success, "cinema row exposes a searchable code");
        Chord("LCtrl+F");
        foreach (char character in digits.Value) { Send(Character(character)); Wait(50); }
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Совпадение 1 из ") &&
            node.Current.ItemStatus.Contains("web-match-visible=True")); }, "current find fragment is visible on the page");
        CaptureReferenceFrame("web-cinema-find");
        if (digits.Value.Length > 1)
        {
        string previousFind = Find("FieldScene").Current.HelpText;
        Chord("LCtrl+A"); Send(Character(digits.Value[0]));
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText != previousFind &&
            node.Current.HelpText.Contains("Совпадение 1 из ") && node.Current.ItemStatus.Contains("web-match-visible=True")); }, "broader search reveals its first match");
        var matchCount = System.Text.RegularExpressions.Regex.Match(Find("FieldScene").Current.HelpText, @"Совпадение 1 из (\d+)");
        if (matchCount.Success && int.Parse(matchCount.Groups[1].Value) > 1)
        {
            Key("F3");
            Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Совпадение 2 из ") &&
                node.Current.ItemStatus.Contains("web-match-visible=True")); }, "F3 reveals the next match");
            CaptureReferenceFrame("web-cinema-find-next");
        }
        }
        Chord("LCtrl+A");
        uint layoutOwner; uint inputThread = GetWindowThreadProcessId(trainer, out layoutOwner);
        Check(layoutOwner == app.Id && inputThread != 0, "search uses the owned trainer keyboard layout");
        SetNativeLessonLayout(inputThread, "00000419", 0x0419);
        try { foreach (string key in new[] { "H", "F", "C", "G" }) Key(key); }
        finally { SetNativeLessonLayout(inputThread, "00000409", 0x0409); }
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("; узел title") &&
            node.Current.ItemStatus.Contains("web-match-visible=True")); }, "search reveals a fragment in the page heading");
        Key("Esc");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Выделенный текст: Расп") &&
            node.Current.ItemStatus.Contains("web-selection-visible=True")); }, "closing find leaves the exact heading fragment visible");
        CaptureReferenceFrame("web-cinema-heading-selection");
        Chord("LCtrl+C"); Key("Enter");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-detail=False") &&
            node.Current.ItemStatus.Contains("web-selection-visible=True")); }, "Enter on selected heading leaves it selected");
        Chord("LCtrl+L");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("address: https://airtime.test")); }, "Enter on heading keeps the list address");
        Chord("LCtrl+V");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("address: Расп")); }, "copy preserves only the selected heading fragment");
        Key("Esc"); Key("Esc"); Key("Home");
        bool found = false; int targetRow = -1; string targetCopy = "", targetUrl = "";
        for (int row = 0; row < 40; row++)
        {
            string summary = "";
            Until(delegate { return SelectionMatches("FieldScene", node => { summary = node.Current.HelpText; return summary.Contains("Выбрано:"); }); }, "selected schedule row");
            var selected = System.Text.RegularExpressions.Regex.Match(summary, @"Выбрано: ([^·]+) · ([^·]+) · (\d{2}:\d{2})");
            if (selected.Success && selected.Groups[2].Value.Trim() == wanted && TimeSpan.Parse(selected.Groups[3].Value) > threshold)
            {
                found = true; targetRow = row;
                string code = selected.Groups[1].Value.Trim();
                targetCopy = code + " · " + selected.Groups[2].Value.Trim() + " · " + selected.Groups[3].Value;
                targetUrl = "https://airtime.test/" + code.ToLowerInvariant();
                break;
            }
            Key("Down");
            Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText != summary); }, "schedule selection advances");
        }
        Check(found, "matching screening selected from visible rows");
        Key("Enter");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-detail=True")); }, "screening detail opens");
        CaptureReferenceFrame("web-cinema-detail");
        string detailStatus = Find("FieldScene").Current.ItemStatus;
        if (detailStatus.Contains(";web-scroll-max=") && SelectionOffset(detailStatus, "web-scroll-max") > 0)
        {
            Key("PageDown");
            Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";web-scroll=") &&
                SelectionOffset(node.Current.ItemStatus, "web-scroll") > 0); }, "detail can scroll before link navigation");
        }
        Key("Tab");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Ссылка в фокусе:") &&
            node.Current.ItemStatus.Contains("web-focus-visible=True")); }, "detail return link receives visible focus");
        CaptureReferenceFrame("web-cinema-link-focus");
        Key("Tab");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Ссылка в фокусе: Скопировать запись") &&
            node.Current.ItemStatus.Contains("web-focus-visible=True")); }, "copy command receives visible focus");
        CaptureReferenceFrame("web-cinema-copy-focus");
        Key("Enter");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-detail=True")); }, "copy keeps a detail page open");
        Chord("LCtrl+L");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("address: " + targetUrl)); }, "copy preserves the exact detail address");
        Chord("LCtrl+V");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("address: " + targetCopy)); }, "copy command places the complete record in the clipboard");
        Key("Esc"); Key("Esc"); Chord("LShift+Tab");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("Ссылка в фокусе:") &&
            !node.Current.HelpText.Contains("Ссылка в фокусе: Скопировать запись")); }, "return link receives focus after copying");
        Key("Enter");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-detail=False")); }, "detail link returns to the cinema list");
        CaptureReferenceFrame("web-cinema-return");
        Key("Home"); for (int row = 0; row < targetRow; row++) Key("Down");
        Key("Enter");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-detail=True")); }, "same screening opens from the list again");
        Chord("LAlt+Left");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-detail=False")); }, "browser Back also returns to the cinema list");
        Key("Enter"); Chord("LCtrl+L");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("address: https://airtime.test/s")); }, "selected screening address");
        Chord("LCtrl+C"); Chord("LCtrl+1"); Chord("LCtrl+V");
        CheckDossier("cinema", "подготовлено", true, "dossier-cinema-pending");
        Check(SelectionMatches("FieldScene", node => node.Current.HelpText.Contains(targetUrl) && node.Current.HelpText.Contains("Действие: ")), "pending cinema link is the real copied address");
        Key("Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 7", StringComparison.Ordinal)); }, "validated link advances the first step");
        CheckDossier("cinema", "принято", true, "dossier-cinema-saved");
        CaptureReferenceFrame("live-field-chrome"); CloseFieldMission(first);
        Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "Chrome returns to Live");
    }

    private static void CheckWebGuideFrame()
    {
        const string id = "SelectionStart-field-chrome-06";
        Invoke("HomeClass-chrome"); Until(delegate { return SelectionExists(id); }, "guide lesson is in Chrome catalog");
        Invoke("LiveSingle"); RevealSelectionLesson(id); Invoke(id);
        Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "guide lesson opens");
        // Only one variant starts with three tabs. All of them start with
        // the actual templates closed. Restore that tab before reading it.
        Chord("LCtrl+LShift+T");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-family=guide") &&
            node.Current.HelpText.StartsWith("Шаблоны", StringComparison.Ordinal)); }, "closed templates reopened");
        Key("Home");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-family=guide") && node.Current.HelpText.Contains("Выбрано:")); }, "guide contents open");
        CaptureReferenceFrame("web-guide-list");
        Key("Enter");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-detail=True")); }, "guide article opens");
        CaptureReferenceFrame("web-guide-detail");
        Chord("LAlt+Left");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-detail=False")); }, "guide returns to contents");
        CaptureReferenceFrame("web-guide-return");
        CloseFieldMission(id); Key("Esc");
        Until(delegate { return SelectionVisible("HomeClass-code"); }, "guide returns to Live");
    }

    private static void CheckNightExpress()
    {
        const string id = "SelectionStart-night-express";
        RevealSelectionLesson(id); Invoke(id);
        Until(delegate { return SelectionVisible("SelectionEditor") && SelectionVisible("SelectionTask"); }, "express notebook opens");
        CheckActiveFrame(7); CheckRequestedDemo();
        CheckNotebookMouseSelection(100);
        Chord("LCtrl+C"); Chord("LCtrl+V");
        Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "count") == 8); }, "copy creates a separate notebook cell");
        Chord("LCtrl+Enter");
        Check(Name("SelectionProgress").StartsWith("0 / 7", StringComparison.Ordinal), "running a copied teaching cell does not score the original");
        Key("Z");
        Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "count") == 7 && SelectionOffset(node.Current.HelpText, "selected") == 0); }, "structural undo restores original cells");
        Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 7", StringComparison.Ordinal)) && SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains("Найдите заказ")); }, "order is shown in first cell");
        int generation = SelectionOffset("generation");
        Wait(150); Chord("LShift+F10");
        Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.ItemStatus.Contains("Выполнить ячейки ниже")); }, "notebook action menu opens");
        Key("Down");
        Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.ItemStatus.Contains("Перезапустить ядро")); }, "restart action receives focus");
        Key("Enter");
        Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "generation") == generation + 1 &&
            node.Current.HelpText.Contains("stale=True") && node.Current.HelpText.Contains("focus=container")); }, "kernel restart keeps container focus and marks previous output stale");
        Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains("stale=False")) &&
            SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 7", StringComparison.Ordinal)); }, "rerunning after restart restores output without scoring twice");
        Chord("LAlt+2"); ExpressFind("417", false);
        string search = Name("SelectionFind"), progressBeforePause = Name("SelectionProgress");
        Invoke("SelectionPause"); Until(delegate { return SelectionVisible("SelectionResume"); }, "CSV search paused");
        CheckPauseArchive("air-from-search-pause", true); Invoke("SelectionResume");
        Until(delegate { return SelectionMatches("SelectionFind", node => node.Current.Name == search) && SelectionMatches("SelectionProgress", node => node.Current.Name == progressBeforePause); }, "search query and progress survive archive");
        ExpressCopy("2", "417", 0); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("2 / 7", StringComparison.Ordinal)); }, "first order accepted");
        ExpressCopy("3", "071", 2); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("3 / 7", StringComparison.Ordinal)); }, "all first cargo rows accepted");
        ExpressCopy("4", "56", 0); Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains("failed=True") && node.Current.HelpText.Contains("Свободно")); }, "train with too few seats is rejected");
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
            Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains(";invoice=")); }, "both shipments appear on the invoice");
            Send(new[] { enter.Down(), enter.Down() }); Check(SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains(";invoice=")), "held Ctrl+Enter cannot restart result");
        }
        finally { Send(new[] { enter.Up(), ctrl.Up() }); }
        Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.ItemStatus.Contains("invoice-visible=True")); }, "invoice output is within the notebook viewport");
        string invoice = Find("SelectionEditor").Current.HelpText;
        Check(invoice.Contains("12 посылок") && invoice.Contains("10 посылок"), "both invoice rows use their own parcel labels");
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
        Chord("LCtrl+C"); Chord("LCtrl+Tab"); Key("Enter");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("editing=True")); }, "notebook editor receives focus before paste");
        Chord("LCtrl+V");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("source=") && node.Current.HelpText.Contains(match.Value + " = ")); }, "clipboard enters real cell source");
        string notebookBeforeDemo = Find("FieldScene").Current.HelpText;
        CheckRequestedDemo();
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText == notebookBeforeDemo); }, "demonstration preserves notebook source, focus and selection");
        Chord("LCtrl+Z");
        Until(delegate { return SelectionMatches("FieldScene", node => !node.Current.HelpText.Contains(match.Value + " = ")); }, "undo removes pasted text");
        Chord("LCtrl+Shift+Z");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains(match.Value + " = ")); }, "redo restores pasted text");
        Chord("LCtrl+A");
        Until(delegate { return SelectionMatches("FieldScene", node => SelectionOffset(node.Current.HelpText, "caret") != SelectionOffset(node.Current.HelpText, "anchor")); }, "text selection is visible in the notebook editor");
        Key("Esc");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("editing=True") && SelectionOffset(node.Current.HelpText, "caret") == SelectionOffset(node.Current.HelpText, "anchor")); }, "first Escape clears only text selection");
        Key("Esc");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("editing=False")); }, "second Escape returns focus to cell container");
        Key("Enter");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("editing=True")); }, "Enter restores the cell editor");
        Chord("LCtrl+Enter");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 7", StringComparison.Ordinal)); }, "copied cell executes");
        CaptureReferenceFrame("live-field-notebook-cell"); CloseFieldMission(id);
        const string second = "SelectionStart-field-code-04";
        RevealSelectionLesson(second); Invoke(second);
        Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "second notebook assignment opens");
        Chord("LAlt+1");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("focus=container") && node.Current.HelpText.Contains("source=")); }, "second assignment opens its notebook container");
        Key("Enter"); Key("Tab");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("editing=True") && node.Current.HelpText.Contains("; source=    ; output=")); }, "Tab inserts indentation in second notebook");
        Chord("LShift+Tab");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("; source=; output=")); }, "Shift+Tab removes indentation in second notebook");
        Chord("LCtrl+Z");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("; source=    ; output=")); }, "indentation change is undoable");
        Key("Esc");
        Until(delegate { return SelectionMatches("FieldScene", node => node.Current.HelpText.Contains("editing=False")); }, "second notebook leaves edit mode before pause");
        CloseFieldMission(second);
    }

    private static void SelectSourceFragment()
    {
        if (!Name("SelectionEditor").StartsWith("source.py;", StringComparison.Ordinal))
        {
            Chord("RCtrl+Tab");
            Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("source.py;", StringComparison.Ordinal)); }, "source selected");
        }
        var target = MoveEditorToMarkedSource();
        int start = SelectionOffset(target, "focusStart"), end = SelectionOffset(target, "focusEnd");
        var right = Parse("Right")[0];
        var shift = Parse("LShift")[0];
        Send(new[] { shift.Down() }.Concat(Enumerable.Range(start, end - start).SelectMany(i => new[] { right.Down(), right.Up() })).Concat(new[] { shift.Up() }).ToArray());
        Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "anchor") == start && SelectionOffset(node.Current.HelpText, "caret") == end); },
            "physical keys select the highlighted fragment", 15000);
    }

    private static string MoveEditorToMarkedSource()
    {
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
        return target;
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
        CaptureReferenceFrame("p27-selection-wrong");
        string firstFeedback = SelectionVisible("SelectionFeedback") ? Name("SelectionFeedback") : "";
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
                MoveEditorToMarkedSource();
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
                string caller = MoveEditorToMarkedSource();
                Key("F12"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 20", StringComparison.Ordinal)); }, "definition opens");
                CaptureReferenceFrame("p27-definitions-answer");
                Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Contains("Alt + ←")); }, "Windows return hint"); Key("F1");
                Chord("LAlt+Left"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("2 / 20", StringComparison.Ordinal)); }, "Windows returns to call");
                Check(SelectionOffset("caret") == SelectionOffset(caller, "focusStart"), "Windows returns to the exact caller position");
            }
            Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, id + " pauses again");
            Invoke("SelectionLeave"); Until(delegate { return SelectionExists(card); }, id + " returns to catalog");
        }
    }

    private static void CheckProblemsFullDemoAfterError(int percent, string task, string progress)
    {
        var target = System.Text.RegularExpressions.Regex.Match(task, @"[A-Za-z0-9_-]+\.json", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Check(target.Success, "diagnostic task names the file for the full demonstration");
        string originalEditor = Name("SelectionEditor"), originalOffsets = Find("SelectionEditor").Current.HelpText;
        string originalPanel = Find("SelectionProblems").Current.ItemStatus;
        Check(originalPanel.Contains("focus=editor") && Name("SelectionProblems") == "Проблемы: 2", "full demonstration starts at the actual wrong-file error");
        string originalFeedback = SelectionVisible("SelectionFeedback") ? Name("SelectionFeedback") : null;
        Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "full Problems demonstration starts after an error");
        string targetRow = "";
        Until(delegate {
            if (!SelectionVisible("SelectionDemoSkip") || !SelectionMatches("SelectionProblems", node => node.Current.ItemStatus.Contains("focus=problems") && node.Current.Name == "Проблемы: 2")) return false;
            int count = SelectionOffset(Find("SelectionProblems").Current.ItemStatus, "rows");
            for (int i = 0; i < count; i++)
            {
                string id = "SelectionProblemRow-" + i;
                if (SelectionMatches(id, node => node.Current.Name.Contains(target.Value) && node.Current.Name.Contains("строка") && node.Current.ItemStatus.Contains("фокус в панели")))
                { targetRow = id; return true; }
            }
            return false;
        }, "full demonstration selects the diagnostic for the target file");
        Check(SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith(target.Value + ";", StringComparison.Ordinal) && node.Current.HelpText.Contains(";focus=problems")) &&
            SelectionMatches("SelectionCodeSurface", node => node.Current.ItemStatus == "Фокус в панели проблем"), "demonstration previews the requested file while the tree retains focus");
        var tree = Find("SelectionProblems").Current.BoundingRectangle;
        var selected = Find(targetRow).Current.BoundingRectangle;
        Check(selected.Top >= tree.Top && selected.Bottom <= tree.Bottom, "demonstrated diagnostic is visible in the panel");
        CaptureReferenceFrame("problems-full-demo-selection-" + percent);
        Until(delegate { return SelectionVisible("SelectionDemoSkip") && SelectionMatches("SelectionProblems", node => node.Current.ItemStatus.Contains("focus=editor") && node.Current.Name == "Проблемы: 2") &&
            SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith(target.Value + ";", StringComparison.Ordinal) && node.Current.HelpText.Contains(";focus=editor") &&
                SelectionOffset(node.Current.HelpText, "anchor") != SelectionOffset(node.Current.HelpText, "caret")); }, "full demonstration opens the diagnostic in the editor");
        string range = Find("SelectionEditor").Current.HelpText;
        int insertion = Math.Min(SelectionOffset(range, "anchor"), SelectionOffset(range, "caret"));
        CaptureReferenceFrame("problems-full-demo-editor-" + percent);
        Until(delegate { return SelectionVisible("SelectionDemoSkip") && SelectionMatches("SelectionProblems", node => node.Current.Name == "Проблемы: 1") &&
            SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith(target.Value + ";", StringComparison.Ordinal) && SelectionOffset(node.Current.HelpText, "focusStart") < 0 &&
                SelectionOffset(node.Current.HelpText, "caret") == insertion + 1); }, "full demonstration repairs the diagnostic and updates the tree");
        CaptureReferenceFrame("problems-full-demo-result-" + percent);
        Until(delegate { return !SelectionVisible("SelectionDemoSkip") && SelectionMatches("SelectionProblems", node => node.Current.ItemStatus == originalPanel) &&
            SelectionMatches("SelectionEditor", node => node.Current.Name == originalEditor && node.Current.HelpText == originalOffsets) &&
            Name("SelectionTask") == task && Name("SelectionProgress") == progress &&
            (originalFeedback == null || SelectionMatches("SelectionFeedback", node => node.Current.Name == originalFeedback)); }, "finished demonstration restores the exact wrong-file state");
        CaptureReferenceFrame("problems-full-demo-return-" + percent);
    }

    private static void CheckProblemsPanelAtScale(int percent)
    {
        const string card = "SelectionStart-diagnostics";
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home before Problems scale");
        Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "Problems scale setting");
        Find("StudioInterfaceScale").SetFocus(); Key("End");
        for (int step = percent; step < 125; step += 5) Key("Up");
        var scale = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
        Check(scale.Current.GetSelection().Any(item => item.Current.Name == percent + "%"), "Problems requested scale " + percent);
        ResizeOwnedEditorClient(960, 600, true);
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "scaled home for Problems");
        Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "scaled Live for Problems");
        string profile = percent == 100 ? "windows" : "ubuntu";
        Invoke("LabDesktopProfile-" + profile);
        Until(delegate { return Name("LabDesktopProfile-" + profile).Contains("выбрано"); }, "Problems desktop profile " + profile);
        Invoke("HomeClass-code"); Until(delegate { return SelectionExists(card); }, "Problems lesson catalog");
        Invoke("LiveSingle"); RevealSelectionLesson(card); Invoke(card);
        Until(delegate { return SelectionVisible("SelectionEditor") && SelectionVisible("SelectionTask"); }, "Problems lesson opens");
        CaptureReferenceFrame("p27-diagnostics-initial-" + percent);
        Check(!SelectionVisible("SelectionProblems"), "Problems panel starts closed");
        string task = Name("SelectionTask"), progress = Name("SelectionProgress");
        string editorBefore = Find("SelectionEditor").Current.Name, offsetsBefore = Find("SelectionEditor").Current.HelpText;
        Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "Problems demonstration starts");
        Until(delegate { return SelectionVisible("SelectionProblems") && SelectionMatches("SelectionProblems", node => node.Current.ItemStatus.Contains("focus=problems")) &&
            SelectionMatches("SelectionProblemRow-1", node => node.Current.ItemStatus.Contains("фокус в панели")); }, "demonstration selects the actual diagnostic in Problems");
        var panelRect = Find("SelectionProblems").Current.BoundingRectangle;
        var demoRect = Find("SelectionDemoSkip").Current.BoundingRectangle;
        var demoRow = Find("SelectionProblemRow-1").Current.BoundingRectangle;
        Check(panelRect.Bottom <= demoRect.Top + 2 && demoRow.Top >= panelRect.Top && demoRow.Bottom <= panelRect.Bottom,
            "F7 leaves the selected problem visible and does not cover the panel");
        CheckDemoHeaderLayout("SelectionEditor");
        CaptureReferenceFrame("problems-demo-" + percent);
        Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip"); }, "Problems demonstration skips");
        Key("LShift"); Until(delegate { return !SelectionExists("SelectionDemoShow"); }, "Problems demonstration handover dismisses");
        Until(delegate { return SelectionVisible("SelectionEditor") && !SelectionVisible("SelectionProblems") && Name("SelectionTask") == task &&
            Name("SelectionProgress") == progress && Name("SelectionEditor") == editorBefore && Find("SelectionEditor").Current.HelpText == offsetsBefore; }, "F7 restores the exact original Problems lesson");
        Chord("LCtrl+LShift+M");
        Until(delegate { return SelectionMatches("SelectionProblems", node => node.Current.ItemStatus.Contains("focus=problems") && node.Current.Name == "Проблемы: 2"); }, "Problems shortcut opens the focused tree with its actual count");
        int lastRow = SelectionOffset(Find("SelectionProblems").Current.ItemStatus, "rows") - 1;
        Check(lastRow > 0, "Problems has a second diagnostic to distinguish");
        Key("End"); Until(delegate { return SelectionMatches("SelectionProblemRow-" + lastRow, node => node.Current.ItemStatus.Contains("фокус в панели")); }, "End selects the other diagnostic");
        Key("Enter"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("0 /", StringComparison.Ordinal) && node.Current.Name.Contains("Ошибки: 1")) &&
            SelectionMatches("SelectionProblems", node => node.Current.ItemStatus.Contains("focus=editor")); }, "wrong diagnostic is visible without earning progress");
        Until(delegate { return SelectionVisible("SelectionFeedback") && !SelectionVisible("SelectionHint"); }, "diagnostic error is distinct from a requested hint");
        string correction = Name("SelectionFeedback");
        CaptureReferenceFrame("problems-wrong-choice-" + percent);
        Key("F1"); Until(delegate { return !SelectionVisible("SelectionFeedback") &&
            SelectionMatches("SelectionHint", node => node.Current.Name != correction && node.Current.Name.Contains("Ctrl+Shift+M")); }, "F1 explains the diagnostic choice after the error");
        CaptureReferenceFrame("problems-wrong-choice-hint-" + percent);
        Key("F1"); Until(delegate { return !SelectionVisible("SelectionHint") &&
            SelectionMatches("SelectionFeedback", node => node.Current.Name == correction); }, "F1 restores the diagnostic error after closing the hint");
        if (percent == 125) CheckProblemsFullDemoAfterError(percent, Name("SelectionTask"), Name("SelectionProgress"));
        Chord("LCtrl+LShift+M"); Until(delegate { return SelectionMatches("SelectionProblems", node => node.Current.ItemStatus.Contains("focus=problems")); }, "Problems regains focus after the wrong choice");
        progress = Name("SelectionProgress");
        Key("Home"); Until(delegate { return SelectionMatches("SelectionProblemRow-0", node => node.Current.ItemStatus.Contains("фокус в панели")); }, "Home selects the first file group");
        var file = System.Text.RegularExpressions.Regex.Match(task, @"[A-Za-z0-9_-]+\.json", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Check(file.Success, "task names the target JSON file");
        int rowCount = SelectionOffset(Find("SelectionProblems").Current.ItemStatus, "rows");
        string targetId = "";
        for (int i = 1; i < rowCount; i++)
        {
            int index = i; Key("Down");
            Until(delegate { return SelectionMatches("SelectionProblemRow-" + index, node => node.Current.ItemStatus.Contains("фокус в панели")); }, "Problems selection moves to row " + index);
            string name = Name("SelectionProblemRow-" + index);
            if (name.Contains(file.Value) && name.Contains("строка")) { targetId = "SelectionProblemRow-" + index; break; }
        }
        Check(targetId.Length > 0, "selected diagnostic names the task file and coordinates");
        Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == targetId; }, "selected diagnostic has accessible keyboard focus");
        Check(SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith(file.Value + ";", StringComparison.Ordinal) && node.Current.HelpText.Contains(";focus=problems")) &&
            SelectionMatches("SelectionCodeSurface", node => node.Current.ItemStatus == "Фокус в панели проблем"), "preview opens the correct file without a live editor caret");
        string previewOffsets = Find("SelectionEditor").Current.HelpText;
        Check(SelectionOffset(previewOffsets, "focusStart") >= 0 && SelectionOffset(previewOffsets, "focusEnd") > SelectionOffset(previewOffsets, "focusStart"),
            "diagnostic preview has a real visible source range");
        panelRect = Find("SelectionProblems").Current.BoundingRectangle;
        var editorRect = Find("SelectionEditor").Current.BoundingRectangle;
        var selectedRect = Find(targetId).Current.BoundingRectangle;
        Check(editorRect.Bottom <= panelRect.Top + 2 && selectedRect.Top >= panelRect.Top && selectedRect.Bottom <= panelRect.Bottom && editorRect.Height > 80,
            "editor and selected problem remain visible without overlap");
        Console.WriteLine("PROBLEMS requested=" + percent + "% " + Find("SelectionProblems").Current.ItemStatus + " editor=" + editorRect.Height + " panel=" + panelRect.Height);
        CaptureReferenceFrame("problems-focused-" + percent);
        string selectedStatus = Find("SelectionProblems").Current.ItemStatus, editorWhileFocused = Find("SelectionEditor").Current.HelpText;
        Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip") && SelectionVisible("SelectionProblems"); }, "F7 starts from the selected problem");
        Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip"); }, "selected-problem demonstration skips");
        Key("LShift"); Until(delegate { return !SelectionExists("SelectionDemoShow") &&
            SelectionMatches("SelectionProblems", node => node.Current.ItemStatus == selectedStatus) &&
            SelectionMatches("SelectionEditor", node => node.Current.HelpText == editorWhileFocused); }, "F7 restores the same selected problem and editor context");
        Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == targetId; }, "selected problem regains focus after F7");
        CaptureReferenceFrame("problems-after-demo-" + percent);
        Key("X");
        Check(Name("SelectionProgress") == progress && Find("SelectionProblems").Current.ItemStatus == selectedStatus && Find("SelectionEditor").Current.HelpText == editorWhileFocused,
            "typing in the focused Problems tree does not edit the document");
        Key("Enter"); Until(delegate { return SelectionMatches("SelectionProblems", node => node.Current.ItemStatus.Contains("focus=editor")) &&
            SelectionMatches("SelectionCodeSurface", node => node.Current.ItemStatus == "Фокус в редакторе"); }, "Enter returns focus and caret to the diagnostic");
        Check(SelectionMatches(targetId, node => node.Current.ItemStatus == "Выбрано"), "the selected problem remains passively marked");
        CaptureReferenceFrame("problems-editor-focus-" + percent);
        Key("Left"); Chord("LShift+/");
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.Contains("Ошибки: 2")) &&
            SelectionMatches("SelectionProblems", node => node.Current.Name == "Проблемы: 2"); }, "wrong sign leaves both diagnostics in the tree");
        CaptureReferenceFrame("problems-wrong-sign-" + percent);
        Key(","); Until(delegate { return SelectionMatches("SelectionProblems", node => node.Current.Name == "Проблемы: 1") &&
            SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("2 /", StringComparison.Ordinal)); }, "correct sign removes the repaired diagnostic");
        Check(SelectionOffset("focusStart") < 0, "repaired diagnostic no longer marks the old source range");
        CaptureReferenceFrame("problems-corrected-" + percent);
        Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "Problems lesson pauses");
        Invoke("SelectionLeave"); Until(delegate { return SelectionExists(card); }, "Problems lesson returns to catalog");
    }

    private static void CheckProblemsPanelLayouts()
    {
        CheckProblemsPanelAtScale(100); CheckProblemsPanelAtScale(125);
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "home after Problems layouts");
        Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "restore scale after Problems");
        Find("StudioInterfaceScale").SetFocus(); Key("Home");
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "restored home after Problems");
        Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "restored Live after Problems");
        TypingProofClient.Fit(app, trainer);
        Invoke("LabDesktopProfile-windows"); Until(delegate { return Name("LabDesktopProfile-windows").Contains("выбрано"); }, "restore Windows profile after Problems");
        Invoke("HomeClass-code"); Until(delegate { return SelectionExists("SelectionStart"); }, "editor catalog after Problems");
        Invoke("LiveSingle");
    }

    private static Action PrepareDiagnosticStep()
    {
        string task = Name("SelectionTask");
        var file = System.Text.RegularExpressions.Regex.Match(task, @"«([^«»]+\.json)»", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Check(file.Success, "diagnostic task names its actual JSON file");
        string sign = task.StartsWith("Вставьте запятую", StringComparison.Ordinal) ? "," :
            task.StartsWith("Вставьте двоеточие", StringComparison.Ordinal) ? ":" :
            task.StartsWith("Замените ) на ]", StringComparison.Ordinal) ? "]" : null;
        if (sign != null)
        {
            Check(SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith(file.Groups[1].Value + ";", StringComparison.Ordinal) && node.Current.HelpText.Contains(";focus=editor")), "diagnostic edit is in the requested file");
            if (task.StartsWith("Вставьте", StringComparison.Ordinal) && SelectionOffset("anchor") != SelectionOffset("caret")) Key("Left");
            return delegate { EnterCharacters(sign); };
        }
        if (!SelectionMatches("SelectionProblems", node => node.Current.ItemStatus.Contains("focus=problems")))
        {
            Chord("LCtrl+LShift+M");
            Until(delegate { return SelectionMatches("SelectionProblems", node => node.Current.ItemStatus.Contains("focus=problems")); }, "diagnostic tree receives focus");
        }
        Key("Home"); Until(delegate { return SelectionMatches("SelectionProblemRow-0", node => node.Current.ItemStatus.Contains("фокус в панели")); }, "diagnostic tree starts at the first file");
        int count = SelectionOffset(Find("SelectionProblems").Current.ItemStatus, "rows");
        for (int i = 0; i < count; i++)
        {
            int index = i; string id = "SelectionProblemRow-" + index;
            Until(delegate { return SelectionMatches(id, node => node.Current.ItemStatus.Contains("фокус в панели")); }, "diagnostic tree row " + index);
            string name = Name(id);
            if (name.StartsWith(file.Groups[1].Value + ", ", StringComparison.Ordinal))
            {
                if (name.Contains("свёрнуто"))
                {
                    Key("Right"); Until(delegate { return SelectionMatches(id, node => node.Current.Name.Contains("раскрыто")); }, "requested file expands");
                    Key("Down"); int child = index + 1; id = "SelectionProblemRow-" + child;
                    Until(delegate { return SelectionMatches(id, node => node.Current.ItemStatus.Contains("фокус в панели") && node.Current.Name.Contains("строка")); }, "requested diagnostic is selected");
                    return delegate { Key("Enter"); };
                }
                if (name.Contains("строка")) return delegate { Key("Enter"); };
            }
            if (i + 1 < count) Key("Down");
        }
        throw new InvalidOperationException("No visible diagnostic for the requested file: " + file.Groups[1].Value);
    }

    private static void CheckPracticeRoundSaveFailure()
    {
        const string card = "SelectionStart-diagnostics";
        Invoke("LiveTen"); RevealSelectionLesson(card); Invoke(card);
        Until(delegate { return SelectionVisible("SelectionEditor") && SelectionVisible("LivePracticeStatus"); }, "practice round opens");
        for (int step = 0; step < 19; step++)
        {
            Action operation = PrepareDiagnosticStep(); operation(); int solved = step+1;
            Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith(solved + " / 20", StringComparison.Ordinal)); }, "diagnostic step " + solved);
        }
        Action finalDiagnostic = PrepareDiagnosticStep();
        string root = Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT");
        if (String.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) throw new InvalidOperationException("A disposable QA profile is required.");
        string directory = Path.Combine(root, "TouchTypingStudio-QA"), profile = Path.Combine(directory, "progress.xml");
        Directory.CreateDirectory(directory);
        string backup = Path.Combine(directory, "progress.smoke-" + Guid.NewGuid().ToString("N") + ".xml");
        bool moved = false, blocked = false;
        try
        {
            if (File.Exists(profile)) { File.Move(profile, backup); moved = true; }
            Directory.CreateDirectory(profile); blocked = true;
            finalDiagnostic();
            Until(delegate { return SelectionVisible("SelectionSaveRetry") && SelectionVisible("SelectionDiscardUnsaved"); }, "completed practice round keeps failed save", 15000);
            Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "SelectionSaveRetry"; }, "completed round focuses retry");
            CaptureReferenceFrame("live-round-save-failure");
            Invoke("DashboardBrand");
            Until(delegate { return SelectionVisible("SelectionSaveRetry"); }, "home navigation preserves failed round");
            Key("Esc"); Until(delegate { return SelectionVisible("SelectionSaveRetry"); }, "Escape preserves failed round");
        }
        finally
        {
            if (blocked && Directory.Exists(profile)) Directory.Delete(profile);
            if (moved && File.Exists(backup)) File.Move(backup, profile);
        }
        Until(delegate { var focus = AutomationElement.FocusedElement; return focus != null && focus.Current.AutomationId == "SelectionSaveRetry"; }, "round retry remains focused");
        Key("Enter");
        Until(delegate { return SelectionVisible("SelectionEditor") && SelectionVisible("LivePracticeStatus") &&
            SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("0 / 20", StringComparison.Ordinal)); }, "saving completed round resumes practice with new material", 15000);
        Action nextDiagnostic = PrepareDiagnosticStep(); nextDiagnostic();
        Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 20", StringComparison.Ordinal)); }, "continued practice has pending evidence");
        Key("Esc"); Until(delegate { return SelectionVisible("LivePracticeFinish"); }, "continued practice pauses");
        backup = Path.Combine(directory, "progress.smoke-" + Guid.NewGuid().ToString("N") + ".xml"); moved = blocked = false;
        byte[] before = File.Exists(profile) ? File.ReadAllBytes(profile) : null;
        try
        {
            if (File.Exists(profile)) { File.Move(profile, backup); moved = true; }
            Directory.CreateDirectory(profile); blocked = true;
            Invoke("LivePracticeFinish");
            Until(delegate { return SelectionVisible("LivePracticeSaveRetry") && SelectionVisible("SelectionDiscardUnsaved"); }, "second failed save remains available");
            Find("SelectionDiscardUnsaved").SetFocus(); Key("Enter");
            AutomationElement dialog = null;
            Until(delegate { dialog = FindOwnedDialog("Выйти без сохранения?", "SelectionDiscardSave"); return dialog != null; }, "explicit discard can be confirmed");
            Directory.Delete(profile); blocked = false;
            if (moved) { File.Move(backup, profile); moved = false; }
            InvokeDialog(dialog, "SelectionDiscardSave");
            Until(delegate { return SelectionExists(card) && !SelectionExists("LivePracticeResult"); }, "confirmed discard returns to catalog");
            Check(before == null ? !File.Exists(profile) : File.Exists(profile) && before.SequenceEqual(File.ReadAllBytes(profile)), "discard leaves the previously saved profile unchanged");
        }
        finally
        {
            if (blocked && Directory.Exists(profile)) Directory.Delete(profile);
            if (moved && File.Exists(backup)) File.Move(backup, profile);
        }
        Invoke("LiveSingle");
    }

    private static void CheckNotebookChart(string id, int expectedCount)
    {
        var chart = Find(id); string status = chart.Current.ItemStatus;
        int minimum = SelectionOffset(status, "min"), maximum = SelectionOffset(status, "max"), step = SelectionOffset(status, "step");
        string data = status.Split(';').First(part => part.StartsWith("values=", StringComparison.Ordinal)).Substring(7);
        int[] values = data.Split(',').Select(Int32.Parse).ToArray();
        Check(values.Length == expectedCount && step > 0 && minimum <= values.Min() && maximum >= values.Max(), "chart scale contains every original sample");
        int span = values.Max() - values.Min();
        bool narrow = values.Min() >= 0 && values.Max() > 0 && span > 0 && span <= values.Max() / 4.0;
        if (!narrow) Check(minimum <= 0 && maximum >= 0, "ordinary chart scale includes zero");
        else Check(maximum - values.Max() <= 2 * step && values.Min() - minimum <= 2 * step, "narrow chart scale follows measured range");
        Check(chart.Current.HelpText.Contains(String.Join(", ", values.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)))), "chart announces the original values");
    }

    // UIA IsOffscreen alone can be false for a child clipped by a ScrollViewer.
    private static bool ChartInsideResultViewport(out string geometry)
    {
        var chart = Find("SelectionArtifactChart").Current.BoundingRectangle;
        var viewport = Find("SelectionResultScroll").Current.BoundingRectangle;
        CaptureRect client; var origin = new CapturePoint();
        if (!GetClientRect(trainer, out client) || !ClientToScreen(trainer, ref origin))
            throw new InvalidOperationException("Cannot measure result client");
        var visible = System.Windows.Rect.Intersect(viewport,
            new System.Windows.Rect(origin.X, origin.Y, client.Right, client.Bottom));
        geometry = "chart=" + chart + "; viewport=" + viewport + "; client-intersection=" + visible;
        return !chart.IsEmpty && !visible.IsEmpty && chart.Width > 0 && chart.Height > 0 &&
            chart.Left >= visible.Left - 1 && chart.Right <= visible.Right + 1 &&
            chart.Top >= visible.Top - 1 && chart.Bottom <= visible.Bottom + 1;
    }

    private static void RevealResultChart(ScrollPattern scroll)
    {
        string geometry;
        for (int attempt = 0; attempt < 12 && !ChartInsideResultViewport(out geometry); attempt++)
        {
            var chart = Find("SelectionArtifactChart").Current.BoundingRectangle;
            var viewport = Find("SelectionResultScroll").Current.BoundingRectangle;
            Check(scroll.Current.VerticallyScrollable && scroll.Current.VerticalViewSize > 0 &&
                scroll.Current.VerticalViewSize < 100, "result can scroll to its chart");
            // Approximate the content height from UIA view size, then center the chart.
            // Re-read geometry after each movement; layout can change on expansion.
            double content = viewport.Height * 100.0 / scroll.Current.VerticalViewSize;
            double range = content - viewport.Height;
            double shift = (chart.Top + chart.Bottom - viewport.Top - viewport.Bottom) / 2.0;
            double target = Math.Max(0, Math.Min(100, scroll.Current.VerticalScrollPercent + 100 * shift / range));
            scroll.SetScrollPercent(ScrollPattern.NoScroll, target);
            Wait(100);
        }
        Check(ChartInsideResultViewport(out geometry), "chart fully inside result viewport and window client: " + geometry);
        Console.WriteLine("RESULT CHART " + geometry + "; scroll=" + scroll.Current.VerticalScrollPercent);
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
                .OrderBy(x => x.Current.Name, StringComparer.Ordinal).ToArray();
            int tab = Array.FindIndex(tabs, x => task.Contains(x.Current.AutomationId.Substring("SelectionTab-".Length)));
            Check(tabs.Length == 4 && tab >= 0, "task names a notebook tab");
            Chord("LAlt+" + (tab + 1)); int opened = solved + 1;
            Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith(opened + " / 20", StringComparison.Ordinal)); }, "notebook selected by number");
            Chord("LCtrl+Enter"); int expected = solved + 2;
            Until(delegate { return expected == 20 ? SelectionExists("SelectionResult") : SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith(expected + " / 20", StringComparison.Ordinal)); }, "cell output advances series", 15000);
            if (expected == 2)
            {
                Until(delegate { return SelectionVisible("SelectionChart"); }, "actual cell result renders as a chart");
                CheckNotebookChart("SelectionChart", 5);
                CaptureReferenceFrame("p29plot-five-samples");
            }
            if (expected < 20) Check(!SelectionExists("SelectionDemoSkip"), "next material needs no confirmation or demonstration");
        }
        Check(SelectionExists("SelectionProject-4") && SelectionExists("SelectionNextLesson"), "notebook series records five projects and next lesson");
        var resultScroll = (ScrollPattern)Find("SelectionResultScroll").GetCurrentPattern(ScrollPattern.Pattern);
        for (int project = 0; project < 5; project++)
        {
            if (resultScroll.Current.VerticallyScrollable) resultScroll.SetScrollPercent(ScrollPattern.NoScroll, 0);
            Invoke("SelectionProject-" + project);
            var detail = (ExpandCollapsePattern)Find("SelectionArtifactDetails").GetCurrentPattern(ExpandCollapsePattern.Pattern);
            if (detail.Current.ExpandCollapseState != ExpandCollapseState.Expanded) detail.Expand();
            Until(delegate { return SelectionExists("SelectionArtifactChart"); }, "project chart opens");
            CheckNotebookChart("SelectionArtifactChart", 10);
            if (project == 0)
            {
                CaptureReferenceFrame("p36-result-before-chart-scroll");
                RevealResultChart(resultScroll);
                CaptureReferenceFrame("p29plot-project-result");
            }
        }
        if (resultScroll.Current.VerticallyScrollable) resultScroll.SetScrollPercent(ScrollPattern.NoScroll, 0);
        Find("SelectionNextLesson").SetFocus(); Key("Enter");
        // The definitions lesson starts at the caller. F12 only makes sense
        // after navigating to the requested symbol in this source file.
        Until(delegate { return SelectionVisible("SelectionEditor") &&
            SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("0 / 20", StringComparison.Ordinal)) &&
            SelectionMatches("SelectionTask", node => node.Current.Name.StartsWith("Поставьте курсор на вызов ", StringComparison.Ordinal) &&
                node.Current.Name.Contains("() в ") && node.Current.Name.EndsWith(".py", StringComparison.Ordinal)); }, "next lesson opens at a call site");
        CaptureReferenceFrame("notebook-next-lesson");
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
        string ubuntuCaller = MoveEditorToMarkedSource();
        Key("F12"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 20", StringComparison.Ordinal)); }, "Ubuntu definition opens");
        Key("F1"); Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Contains("Ctrl + Alt + −")); }, "Ubuntu return hint"); Key("F1");
        Chord("LCtrl+LAlt+-"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("2 / 20", StringComparison.Ordinal)); }, "Ubuntu returns to call");
        Check(SelectionOffset("caret") == SelectionOffset(ubuntuCaller, "focusStart"), "Ubuntu returns to the exact caller position");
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

    private static void CheckCodeWorkspaceEvidence(int percent)
    {
        Invoke("LiveSingle");
        foreach (string lesson in new[] { "run-cells", "definitions", "comments", "quick-open" })
        {
            string card = "SelectionStart-" + lesson; RevealSelectionLesson(card); Invoke(card);
            Until(delegate { return SelectionVisible("SelectionEditor") && SelectionVisible("SelectionTask"); }, "scaled " + lesson + " editor opens");
            CheckEditorOrigin("workspace " + lesson + " " + percent);
            CheckSelectionOverview(false);
            CaptureReferenceFrame("p27-" + lesson + "-initial-" + percent);
            if (lesson == "comments")
            {
                Chord("LCtrl+L"); Until(delegate { return SelectionOffset("anchor") != SelectionOffset("caret"); }, "comments selection remains visible");
                CaptureReferenceFrame("p27-comments-selection-" + percent);
                var editor = Find("SelectionEditor"); object pattern;
                if (editor.TryGetCurrentPattern(ScrollPattern.Pattern, out pattern) && ((ScrollPattern)pattern).Current.HorizontallyScrollable)
                {
                    ((ScrollPattern)pattern).Scroll(ScrollAmount.LargeIncrement, ScrollAmount.NoAmount);
                    Until(delegate { return ((ScrollPattern)Find("SelectionEditor").GetCurrentPattern(ScrollPattern.Pattern)).Current.HorizontalScrollPercent > 0; }, "long editor line scrolls horizontally");
                    CaptureReferenceFrame("p27-comments-long-line-" + percent);
                }
                else Console.WriteLine("No overflow in this comments sample at " + percent);
            }
            if (lesson == "quick-open")
            {
                Chord("LCtrl+P"); Until(delegate { return SelectionVisible("SelectionPickerQuery"); }, "scaled quick picker opens");
                CaptureReferenceFrame("p27-quick-open-picker-" + percent);
                Key("Esc"); Until(delegate { return !SelectionVisible("SelectionPickerQuery") && SelectionVisible("SelectionEditor"); }, "scaled quick picker closes");
            }
            if (lesson == "run-cells")
            {
                Check(!SelectionVisible("SelectionChart"), "empty chart does not occupy the editor");
                Check(Find("SelectionEditor").Current.HelpText.Contains(";count=2;"), "real notebook has two cells");
                Console.WriteLine("Notebook requested=" + percent + "% " + Find("SelectionEditor").Current.ItemStatus);
                CaptureReferenceFrame("p29-notebook-start-small-" + percent);
                var workArea = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
                if (workArea.Width >= 1672 && workArea.Height >= 941)
                {
                    ResizeOwnedEditorClient(1672, 941, true);
                    Until(delegate { return SelectionVisible("SelectionEditor") && Find("SelectionEditor").Current.BoundingRectangle.Width > 400; }, "large notebook viewport");
                    Console.WriteLine("Notebook large requested=" + percent + "% " + Find("SelectionEditor").Current.ItemStatus);
                    CaptureReferenceFrame("p29-notebook-start-large-" + percent);
                    ResizeOwnedEditorClient(960, 600, true);
                }
                else Console.WriteLine("SKIP large notebook view: work area " + workArea.Width + "x" + workArea.Height);
                if (percent == 125) CheckNotebookMouseSelection(percent);
                else
                {
                    string savedNotebook = Find("SelectionEditor").Current.HelpText, progress = Name("SelectionProgress");
                    Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "notebook demonstration starts");
                    CaptureReferenceFrame("p29-notebook-demo-small-" + percent);
                    Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip"); }, "notebook demonstration ends"); Key("LShift");
                    Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText == savedNotebook) && Name("SelectionProgress") == progress; }, "notebook demonstration restores state");
                }
                string task = Name("SelectionTask");
                var tabs = window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                    .Cast<AutomationElement>().Where(x => x.Current.AutomationId.StartsWith("SelectionTab-", StringComparison.Ordinal))
                    .OrderBy(x => x.Current.Name, StringComparer.Ordinal).ToArray();
                string[] tabNames = tabs.Select(x => x.Current.AutomationId.Substring("SelectionTab-".Length)).ToArray();
                Check(tabNames.Length == 4 && tabNames.Distinct().Count() == 4 && tabs.Select((node, index) => node.Current.Name == (index + 1) + "  ·  " + tabNames[index]).All(equal => equal), "all four numbered tab names are complete and ordered");
                int tab = Array.FindIndex(tabNames, x => task.Contains(x));
                Check(tab >= 0, "notebook task identifies its actual tab"); Chord("LAlt+" + (tab + 1));
                Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 /", StringComparison.Ordinal)) && SelectionVisible("SelectionTab-" + tabNames[tab]); }, "notebook selects and reveals target tab");
                if (percent == 125)
                {
                    int clicked = -1; System.Windows.Rect hit = System.Windows.Rect.Empty;
                    for (int candidate = 0; candidate < tabNames.Length; candidate++)
                    {
                        if (candidate == tab || !SelectionVisible("SelectionTab-" + tabNames[candidate])) continue;
                        var rect = Find("SelectionTab-" + tabNames[candidate]).Current.BoundingRectangle;
                        if (rect.Width < 20 || rect.Height < 10 || !window.Current.BoundingRectangle.Contains(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2)) continue;
                        clicked = candidate; hit = rect; break;
                    }
                    Check(clicked >= 0, "another notebook tab is visible for mouse selection");
                    Check(SetCursorPos((int)(hit.Left + hit.Width / 2), (int)(hit.Top + hit.Height / 2)), "pointer is over notebook tab");
                    var down = new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 2 } } };
                    var up = new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 4 } } };
                    Check(SendInput(2, new[] { down, up }, Marshal.SizeOf(typeof(Input))) == 2, "physical notebook tab click is delivered");
                    Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("Блокнот " + tabNames[clicked], StringComparison.Ordinal)); }, "mouse opens selected notebook");
                    Check(Name("SelectionProgress").StartsWith("1 /", StringComparison.Ordinal), "mouse does not earn the keyboard step");
                    CaptureReferenceFrame("p29-notebook-mouse-tab-" + percent);
                    Chord("LAlt+" + (tab + 1));
                    Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("Блокнот " + tabNames[tab], StringComparison.Ordinal)) && SelectionVisible("SelectionTab-" + tabNames[tab]); }, "keyboard returns to target notebook");
                }
                Chord("LCtrl+Enter"); Until(delegate { return SelectionVisible("SelectionChart") && SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("2 /", StringComparison.Ordinal)); }, "notebook shows its real chart");
                CheckNotebookChart("SelectionChart", 5);
                var chart = Find("SelectionChart").Current.BoundingRectangle; var code = Find("SelectionEditor").Current.BoundingRectangle;
                Check(code.Bottom <= chart.Top + 2 && chart.Bottom <= window.Current.BoundingRectangle.Bottom, "chart and code fit without overlap");
                CaptureReferenceFrame("p29-notebook-output-" + percent);
                if (workArea.Width >= 1672 && workArea.Height >= 941)
                {
                    ResizeOwnedEditorClient(1672, 941, true);
                    Until(delegate { return SelectionVisible("SelectionChart") && SelectionVisible("SelectionEditor"); }, "large notebook output remains visible");
                    CaptureReferenceFrame("p29-notebook-output-large-" + percent);
                    ResizeOwnedEditorClient(960, 600, true);
                }
                Key("Down");
                Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "selected") == 1); }, "second notebook cell selected");
                Chord("LCtrl+Enter");
                Until(delegate { return Name("SelectionProgress").Contains("Ошибки: 1") && SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains(";outputs=") && !node.Current.HelpText.EndsWith(";outputs=", StringComparison.Ordinal)); }, "second cell runs and wrong task is reported");
                CaptureReferenceFrame("p29-notebook-second-output-error-" + percent);
                Key("Enter"); Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains(";editing=True")); }, "second cell enters edit mode");
                string original = Find("SelectionEditor").Current.HelpText;
                string source = original.Substring(original.IndexOf(";source=", StringComparison.Ordinal));
                Chord("LCtrl+A"); Chord("LCtrl+C"); Chord("LCtrl+V");
                Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.EndsWith(source, StringComparison.Ordinal)); }, "copy and paste preserve cell text and output");
                if (percent == 125)
                {
                    Key("End"); EnterCharacters(new string('x', 88)); Key("Backspace"); EnterCharacters("_");
                    for (int line = 0; line < 14; line++) { Key("Enter"); Key("X"); }
                    Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains(new string('x', 60)) && SelectionOffset(node.Current.ItemStatus, "scroll-max") > 0 && SelectionOffset(node.Current.ItemStatus, "scroll") > 0); }, "long cell retains text and scrolls to the caret");
                    CaptureReferenceFrame("p29-notebook-long-small-" + percent);
                    var nbBounds = Find("SelectionEditor").Current.BoundingRectangle;
                    Check(SetCursorPos((int)(nbBounds.Left + nbBounds.Width / 2), (int)(nbBounds.Top + nbBounds.Height / 2)), "pointer is over notebook");
                    int beforeScroll = SelectionOffset(Find("SelectionEditor").Current.ItemStatus, "scroll");
                    var wheel = new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 0x0800, MouseData = 120 } } };
                    Check(SendInput(1, new[] { wheel }, Marshal.SizeOf(typeof(Input))) == 1, "notebook receives physical wheel");
                    Until(delegate { return SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.ItemStatus, "scroll") < beforeScroll); }, "mouse wheel moves notebook viewport");
                    CaptureReferenceFrame("p29-notebook-wheel-small-" + percent);
                    string saved = Find("SelectionEditor").Current.HelpText, progress = Name("SelectionProgress");
                    int savedScroll = SelectionOffset(Find("SelectionEditor").Current.ItemStatus, "scroll");
                    Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "notebook F7 opens");
                    CaptureReferenceFrame("p29-notebook-demo-small-" + percent);
                    Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip"); }, "notebook F7 closes"); Key("LShift");
                    Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText == saved && SelectionOffset(node.Current.ItemStatus, "scroll") == savedScroll) && SelectionVisible("SelectionTab-" + tabNames[tab]) && Name("SelectionProgress") == progress; }, "F7 restores edited notebook, scroll and visible tab");
                    int other = (tab + 1) % 4;
                    Chord("LAlt+" + (other + 1));
                    Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("Блокнот " + tabNames[other], StringComparison.Ordinal)); }, "other notebook tab opens");
                    Chord("LAlt+" + (tab + 1));
                    Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText == saved && SelectionOffset(node.Current.ItemStatus, "scroll") == savedScroll); }, "return restores long edited cell and scroll");
                    Chord("LCtrl+Z");
                    Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText != saved && node.Current.HelpText.Contains(";editing=True")); }, "undo works inside notebook cell");
                }
                Key("Esc"); Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText.Contains(";editing=False")); }, "Escape returns to cell mode");
            }
            string notebookBeforePause = lesson == "run-cells" ? Find("SelectionEditor").Current.HelpText : "";
            Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "scaled " + lesson + " pauses");
            if (lesson == "run-cells")
            {
                CaptureReferenceFrame("p29-notebook-paused-" + percent);
                Invoke("SelectionResume");
                Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.HelpText == notebookBeforePause); }, "resume restores notebook state");
                CaptureReferenceFrame("p29-notebook-resumed-" + percent);
                Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "notebook pauses again");
            }
            Invoke("SelectionLeave"); Until(delegate { return SelectionExists(card); }, "scaled " + lesson + " returns to catalog");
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
            if (percent == 100 || percent == 125) ResizeOwnedEditorClient(960, 600, true);
            Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "scaled home");
            Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "scaled Live");
            Invoke("HomeClass-code"); Until(delegate { return SelectionExists("SelectionStart"); }, "scaled editor catalog");
            if (percent == 100 || percent == 125) Invoke("LiveTen"); else Invoke("LiveSingle");
            RevealSelectionLesson("SelectionStart"); Invoke("SelectionStart");
            Until(delegate { return SelectionVisible("SelectionEditor") && SelectionVisible("SelectionTask") && SelectionVisible("SelectionTab-main.py") && SelectionVisible("SelectionTab-source.py"); }, "editor and tabs fit at " + percent);
            CheckEditorOrigin("scale " + percent);
            var scaleDisplay = System.Windows.Forms.Screen.FromHandle(trainer);
            CaptureRect scaleClient = new CaptureRect(), scaleOuter = new CaptureRect();
            Check(GetClientRect(trainer, out scaleClient) && GetWindowRect(trainer, out scaleOuter), "scale geometry available");
            Console.WriteLine("Workspace requested=" + percent + "% applied " + Find("SelectionEditor").Current.ItemStatus +
                "; client-px=" + scaleClient.Right + "x" + scaleClient.Bottom + "; outer-px=" +
                (scaleOuter.Right - scaleOuter.Left) + "x" + (scaleOuter.Bottom - scaleOuter.Top) +
                "; dpi=" + GetDpiForWindow(trainer) + "; display=" + scaleDisplay.Bounds + "; work-area=" + scaleDisplay.WorkingArea);

            Check(Find("SelectionEditor").Current.ItemStatus.StartsWith("scale=", StringComparison.Ordinal), "actual editor scale is exposed");
            CheckSelectionOverview(percent == 80);
            if (percent == 100 || percent == 125)
            {
                CaptureReferenceFrame("p27-selection-target-" + percent);
                string before = Find("SelectionEditor").Current.HelpText, progress = Name("SelectionProgress");
                Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip") && SelectionVisible("SelectionEditor"); }, "scaled editor demonstration starts");
                var demo = Find("SelectionDemoSkip").Current.BoundingRectangle; var code = Find("SelectionEditor").Current.BoundingRectangle;
                Check(code.Bottom <= demo.Top + 2, "demonstration does not cover editor at " + percent);
                CheckDemoHeaderLayout("SelectionEditor");
                CaptureReferenceFrame("p27-selection-demo-" + percent);
                Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip") && SelectionMatches("SelectionEditor", node => node.Current.HelpText == before) && Name("SelectionProgress") == progress; }, "demonstration returns to editor at " + percent);
                Key("LShift"); Until(delegate { return !SelectionExists("SelectionDemoShow"); }, "scaled demonstration handover closes");
            }
            Chord("LCtrl+L"); Until(delegate { return SelectionMatches("SelectionTask", node => node.Current.Name.Contains("Скопируйте")); }, "selection works at " + percent);
            CaptureReferenceFrame("selection-editor-" + percent);
            Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "pause scaled editor");
            if (percent == 100 || percent == 125) CaptureReferenceFrame("p27-selection-pause-" + percent);
            if (percent == 100 || percent == 125)
            {
                CheckPauseArchive("air-chronicle-" + percent, true); Invoke("SelectionResume");
                Until(delegate { return SelectionVisible("SelectionEditor"); }, "scaled editor resumes");
                Chord("LCtrl+C"); Chord("LCtrl+Tab");
                Until(delegate { return SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("main.py;", StringComparison.Ordinal)); }, "scaled destination opens");
                Chord("LCtrl+V"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 20", StringComparison.Ordinal)); }, "scaled insertion succeeds");
                CaptureReferenceFrame("p27-selection-answer-" + percent);
                Invoke("SelectionPause"); Until(delegate { return SelectionVisible("LivePracticeFinish"); }, "scaled practice pauses"); Invoke("LivePracticeFinish");
                Until(delegate { return SelectionVisible("LivePracticeResult") && SelectionVisible("LivePracticeMetrics") && SelectionVisible("LivePracticeContinue") && SelectionVisible("LivePracticeRepeat"); }, "result summary and actions fit at " + percent);
                var windowBounds = window.Current.BoundingRectangle;
                foreach (string id in new[] { "LivePracticeResult", "LivePracticeMetrics", "LivePracticeContinue", "LivePracticeRepeat" })
                {
                    var rect = Find(id).Current.BoundingRectangle;
                    Check(rect.Left >= windowBounds.Left && rect.Right <= windowBounds.Right && rect.Top >= windowBounds.Top && rect.Bottom <= windowBounds.Bottom,
                        id + " fits the compact result at " + percent);
                }
                Console.WriteLine("METRIC requested=" + percent + "% " + Find("LivePracticeResultScroll").Current.HelpText);
                CaptureReferenceFrame("live-practice-result-" + percent);
                var workArea = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
                if (workArea.Width >= 1672 && workArea.Height >= 941)
                {
                    ResizeOwnedEditorClient(1672, 941, true);
                    string expectedScale = "Масштаб: " + (percent / 100.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                    Until(delegate { return SelectionMatches("LivePracticeResultScroll", node => node.Current.HelpText == expectedScale); }, "actual large-window scale " + percent);
                    Check(SelectionVisible("LivePracticeMetrics") && SelectionVisible("LivePracticeContinue") && SelectionVisible("LivePracticeRepeat"), "large result controls visible at " + percent);
                    Console.WriteLine("METRIC large requested=" + percent + "% " + Find("LivePracticeResultScroll").Current.HelpText);
                    CaptureReferenceFrame("live-practice-result-large-" + percent);
                    ResizeOwnedEditorClient(960, 600, true);
                }
                else Console.WriteLine("SKIP large result: work area " + workArea.Width + "x" + workArea.Height);
                Invoke("LivePracticeBack");
            }
            else Invoke("SelectionLeave");
            Until(delegate { return SelectionExists("SelectionStart-night-express"); }, "scaled express catalog");
            if (percent == 100 || percent == 125) CheckCodeWorkspaceEvidence(percent);
            Invoke("LiveSingle"); RevealSelectionLesson("SelectionStart-night-express"); Invoke("SelectionStart-night-express");
            Until(delegate { return SelectionVisible("SelectionEditor") && SelectionVisible("SelectionTab-trains.csv") && SelectionVisible("SelectionProgress"); }, "express controls fit at " + percent);
            var bounds = Find("SelectionEditor").Current.BoundingRectangle;
            Check(bounds.Width > 200 && bounds.Height > 150 && Find("SelectionTab-trains.csv").Current.BoundingRectangle.Right <= window.Current.BoundingRectangle.Right, "express remains readable at " + percent);
            if (percent == 100 || percent == 125)
            {
                string progress = Name("SelectionProgress"), notebook = Find("SelectionEditor").Current.HelpText;
                Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip") && SelectionVisible("SelectionEditor"); }, "express demonstration starts at " + percent);
                var demo = Find("SelectionDemoSkip").Current.BoundingRectangle; var current = Find("SelectionEditor").Current.BoundingRectangle;
                Check(current.Bottom <= demo.Top + 2, "express demonstration does not cover the notebook");
                CheckDemoHeaderLayout("SelectionEditor");
                CaptureReferenceFrame("p27-express-demo-" + percent);
                Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip") && Name("SelectionProgress") == progress && SelectionMatches("SelectionEditor", node => node.Current.HelpText == notebook); }, "express demonstration restores notebook state");
                Key("LShift"); Until(delegate { return !SelectionExists("SelectionDemoShow"); }, "express demonstration handover closes");
            }
            CheckNotebookMouseSelection(percent);
            Chord("LCtrl+Enter"); Until(delegate { return SelectionMatches("SelectionProgress", node => node.Current.Name.StartsWith("1 / 7", StringComparison.Ordinal)); }, "express keyboard at " + percent);
            CaptureReferenceFrame("night-express-" + percent);
            Key("Esc"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "pause scaled express"); Invoke("SelectionLeave");
            Until(delegate { return SelectionExists("SelectionStart-night-express"); }, "leave scaled express");
            if (percent == 100)
            {
                Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-chrome"); }, "return to Live before 100 percent dossier");
                Invoke("HomeClass-chrome"); const string dossier100 = "SelectionStart-field-chrome-01";
                Until(delegate { return SelectionExists(dossier100); }, "100 percent dossier lesson available");
                RevealSelectionLesson(dossier100); Invoke(dossier100);
                Until(delegate { return SelectionVisible("FieldScene"); }, "100 percent dossier opens");
                CheckDossier("cinema", "место для вставки", true, "dossier-cinema-ready-small-100");
                var display = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
                if (display.Width >= 1672 && display.Height >= 941)
                {
                    ResizeOwnedEditorClient(1672, 941, true); CheckDossier("cinema", "место для вставки", true, "dossier-cinema-ready-large-100");
                    ResizeOwnedEditorClient(960, 600, true);
                }
                else Console.WriteLine("SKIP large dossier: work area " + display.Width + "x" + display.Height);
                CloseFieldMission(dossier100); Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "leave 100 percent Chrome");
                Invoke("HomeClass-code"); Until(delegate { return SelectionExists("SelectionStart"); }, "return to editor after 100 percent dossier");
            }
            if (percent == 125)
            {
                Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-chrome"); }, "return to Live before compact web");
                Invoke("HomeClass-chrome"); const string webLesson = "SelectionStart-field-chrome-01";
                Until(delegate { return SelectionExists(webLesson); }, "compact web lesson available");
                RevealSelectionLesson(webLesson); Invoke(webLesson);
                Until(delegate { return SelectionVisible("FieldScene"); }, "compact web opens");
                CheckDossier("cinema", "место для вставки", true, "dossier-cinema-ready-small-125");
                string dossierStatus = Find("FieldScene").Current.ItemStatus;
                if (dossierStatus.Contains(";dossier-max=") && SelectionOffset(dossierStatus, "dossier-max") > 0)
                {
                    Key("PageDown"); Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";dossier-offset=") && SelectionOffset(node.Current.ItemStatus, "dossier-offset") > 0); }, "keyboard scroll reaches the lower dossier");
                    CaptureReferenceFrame("dossier-cinema-scrolled-small-125");
                    Key("PageUp"); Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains(";dossier-offset=") && SelectionOffset(node.Current.ItemStatus, "dossier-offset") == 0); }, "keyboard scroll returns to the top of the dossier");
                }
                var largeDossierDisplay = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
                if (largeDossierDisplay.Width >= 1672 && largeDossierDisplay.Height >= 941)
                {
                    ResizeOwnedEditorClient(1672, 941, true); CheckDossier("cinema", "место для вставки", true, "dossier-cinema-ready-large-125");
                    ResizeOwnedEditorClient(960, 600, true);
                }
                else Console.WriteLine("SKIP large dossier: work area " + largeDossierDisplay.Width + "x" + largeDossierDisplay.Height);
                Chord("LCtrl+2"); Key("Home");
                Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-family=cinema") && node.Current.HelpText.Contains("Выбрано:")); }, "compact cinema list opens");
                CaptureReferenceFrame("web-cinema-list-compact-125");
                string row = Find("FieldScene").Current.HelpText;
                var code = System.Text.RegularExpressions.Regex.Match(row, @"Выбрано: ([^·]+) ·");
                var digits = System.Text.RegularExpressions.Regex.Match(code.Success ? code.Groups[1].Value : "", @"\d+");
                Check(digits.Success, "compact cinema row has a searchable code");
                Chord("LCtrl+F"); foreach (char character in digits.Value) { Send(Character(character)); Wait(50); }
                Until(delegate { return SelectionMatches("FieldScene", node => node.Current.ItemStatus.Contains("web-match-visible=True")); }, "compact find fragment remains visible");
                CaptureReferenceFrame("web-cinema-find-compact-125");
                Key("Esc"); CloseFieldMission(webLesson);
                foreach (var sample in new[] { Tuple.Create("02", "trip"), Tuple.Create("05", "expenses"), Tuple.Create("09", "agenda"), Tuple.Create("10", "handoff") })
                {
                    string dossierLesson = "SelectionStart-field-chrome-" + sample.Item1;
                    RevealSelectionLesson(dossierLesson); Invoke(dossierLesson);
                    Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask"); }, "compact dossier " + sample.Item1 + " opens");
                    CheckDossier(sample.Item2, "", false, "dossier-" + sample.Item2 + "-small-125");
                    CloseFieldMission(dossierLesson);
                }
                Key("Esc"); Until(delegate { return SelectionVisible("HomeClass-code"); }, "leave compact Chrome catalog");
                Invoke("HomeClass-code"); Until(delegate { return SelectionExists("SelectionStart"); }, "return to editor after compact Chrome");
            }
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

    private static string CreateSerialProfile(bool allComplete)
    {
        string root = Path.Combine(evidenceDirectory, "serial-profile-" + Guid.NewGuid().ToString("N"));
        string directory = Path.Combine(root, "TouchTypingStudio-QA"); Directory.CreateDirectory(directory);
        var records = new System.Text.StringBuilder();
        for (int i = 0; i < 6; i++)
        {
            int ticket = 120 + i * 135 + (i * 37) % 135;
            int chapter = allComplete ? 5 : i < 5 ? 3 : 2;
            records.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                "<BroadcastFile Slot=\"{0}\" Ticket=\"{1}\" Chapter=\"{2}\" />", i, ticket, chapter);
        }
        File.WriteAllText(Path.Combine(directory, "progress.xml"), "<StudioProfile><NightFiles>" + records + "</NightFiles></StudioProfile>", System.Text.Encoding.UTF8);
        return root;
    }

    private static void StartSerialFixture(string executable, string root)
    {
        var start = new ProcessStartInfo(executable, "--qa --qa-home") { WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = false };
        start.EnvironmentVariables["TOUCH_TYPING_QA_DATA_ROOT"] = root;
        app = Process.Start(start);
        Until(delegate { app.Refresh(); trainer = app.MainWindowHandle; return trainer != IntPtr.Zero; }, "serial fixture window", 45000);
        window = AutomationElement.FromHandle(trainer); Focus();
        uint owner; uint thread = GetWindowThreadProcessId(trainer, out owner);
        Check(owner == app.Id && thread != 0, "serial fixture belongs to the test process");
        SetNativeLessonLayout(thread, "00000409", 0x0409);
        Until(delegate { return SelectionVisible("Dashboard-live") || SelectionVisible("HomeClass-code"); }, "serial fixture dashboard");
    }

    private static void SerialFixtureScale(int percent)
    {
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "serial fixture home");
        Invoke("ReferenceNav-settings"); Until(delegate { return SelectionExists("StudioInterfaceScale"); }, "serial fixture scale setting");
        Find("StudioInterfaceScale").SetFocus(); Key("End");
        for (int step = percent; step < 125; step += 5) Key("Up");
        var choice = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
        Check(choice.Current.GetSelection().Any(item => item.Current.Name == percent + "%"), "serial fixture requested scale " + percent);
        ResizeOwnedEditorClient(960, 600, true);
        Invoke("DashboardBrand"); Until(delegate { return SelectionVisible("Dashboard-live"); }, "serial fixture scaled home");
        Invoke("Dashboard-live"); Until(delegate { return SelectionVisible("LiveSerial"); }, "serial fixture Live home");
        Invoke("LiveSerial"); Until(delegate { return SelectionVisible("SerialPage") && SelectionVisible("SerialChapter-3"); }, "serial fixture story");
        Console.WriteLine("SERIAL fixture requested=" + percent + "% " + Find("SerialPage").Current.HelpText);
    }

    private static void StartSerialFixtureChapter(int chapter)
    {
        string id = "SerialChapter-" + chapter;
        Until(delegate { return SelectionVisible(id) && Find(id).Current.IsEnabled; }, "completed or available story chapter " + chapter);
        Invoke(id);
        Until(delegate { return SelectionVisible("FieldScene") && SelectionVisible("SelectionTask") && SelectionVisible("LivePracticeStatus") && SelectionVisible("SelectionProgress"); }, "serial fixture chapter opens " + chapter);
    }

    private static void FinishSerialFixtureAndReturn()
    {
        Invoke("SelectionPause"); Until(delegate { return SelectionVisible("LivePracticeFinish"); }, "serial fixture can finish");
        Invoke("LivePracticeFinish"); Until(delegate { return SelectionVisible("LivePracticeOutcomeStatus") && SelectionVisible("LivePracticeBack"); }, "serial fixture result");
    }

    private static void AdvanceSerialTerminalByHint()
    {
        string previous = Name("SelectionProgress"), previousScene = Find("FieldScene").Current.HelpText;
        if (!SelectionVisible("SelectionHint")) Key("F1");
        Until(delegate { return SelectionMatches("SelectionHint", node => node.Current.Name.Contains("↵")); }, "terminal offers its actual next command");
        string hint = Name("SelectionHint"); int enter = hint.IndexOf('↵');
        Check(enter > 0, "terminal hint contains an executable command");
        string command = hint.Substring(0, enter).Trim();
        EnterCharacters(command); ExpectTerminalLine(command); Key("Enter");
        Until(delegate { return SelectionVisible("LivePracticeStatus") && SelectionMatches("FieldScene", node =>
            node.Current.HelpText.EndsWith(". ", StringComparison.Ordinal) && node.Current.HelpText != previousScene) &&
            (Name("LivePracticeStatus").Contains("Глава пройдена") || Name("SelectionProgress") != previous || !SelectionVisible("SelectionHint")); }, "terminal completes the hinted command", 15000);
        Check(Name("SelectionProgress").Contains("Ошибки: 0"), "hinted command adds no errors");
    }

    private static void CheckSerialFirstCompletion(string executable)
    {
        StartSerialFixture(executable, CreateSerialProfile(false));
        SerialFixtureScale(100); CheckSerialFolder(6, false, 100); StartSerialFixtureChapter(3);
        Check(Name("LivePracticeStatus").Contains("5/6") && !Name("LivePracticeStatus").Contains("Повтор главы"), "first run begins with five of six materials");
        CaptureReferenceFrame("serial-first-five-100");
        Invoke("SelectionPause"); Until(delegate { return SelectionVisible("SelectionLeave"); }, "first run can pause"); Invoke("SelectionLeave");
        Until(delegate { return SelectionVisible("SerialChapter-3"); }, "first run returns to story");
        SerialFixtureScale(125); StartSerialFixtureChapter(3);
        Check(Name("LivePracticeStatus").Contains("5/6"), "first run still has five materials");
        for (int step = 0; step < 12 && !Name("LivePracticeStatus").Contains("Глава пройдена"); step++)
            AdvanceSerialTerminalByHint();
        Check(Name("LivePracticeStatus").Contains("Глава пройдена") && Name("LivePracticeStatus").Contains("6/6"), "first sixth material completes the chapter");
        CaptureReferenceFrame("serial-first-complete-work-125");
        FinishSerialFixtureAndReturn();
        Check(Name("LivePracticeOutcomeStatus") == "Глава пройдена · 6/6", "first completion is named on the result");
        Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "LivePracticeBack"; }, "first completion focuses the story");
        CaptureReferenceFrame("serial-first-complete-result-125");
        Invoke("LivePracticeBack"); Until(delegate { return SelectionVisible("SerialChapter-3") && Name("SerialChapter-3").Contains("6 из 6") && Find("SerialChapter-4").Current.IsEnabled; }, "completed chapter and next chapter appear on the map");
        CaptureReferenceFrame("serial-first-complete-map-125");
        StartSerialFixtureChapter(3);
        Check(Name("LivePracticeStatus").Contains("Повтор главы") && !Name("LivePracticeStatus").Contains("Глава пройдена") && !Name("LivePracticeStatus").Contains("6/6"), "reopened completed chapter starts a repeat");
        CaptureReferenceFrame("serial-first-repeat-work-125");
        string repeatProgress = Name("SelectionProgress");
        for (int step = 0; step < 4 && Name("SelectionProgress") == repeatProgress; step++) AdvanceSerialTerminalByHint();
        Check(Name("SelectionProgress") != repeatProgress && Name("LivePracticeStatus").Contains("Повтор главы") && !Name("LivePracticeStatus").Contains("Глава пройдена"), "repeat follows progress in the current material");
        CaptureReferenceFrame("serial-first-repeat-progress-125");
        FinishSerialFixtureAndReturn();
        Check(Name("LivePracticeOutcomeStatus") == "Повтор главы остановлен" && SelectionVisible("LivePracticeContinue"), "early repeat has a neutral result and can continue");
        CaptureReferenceFrame("serial-first-repeat-result-125");
        Invoke("LivePracticeBack"); Until(delegate { return SelectionVisible("SerialChapter-3"); }, "repeat returns to story");
        RequestClose(); Check(app.WaitForExit(10000), "first-completion fixture closes");
    }

    private static void CheckSerialReplayAllChapters(string executable)
    {
        StartSerialFixture(executable, CreateSerialProfile(true));
        foreach (int percent in new[] { 100, 125 })
        {
            SerialFixtureScale(percent);
            CheckSerialFolder(6, true, percent);
            for (int chapter = 1; chapter <= 5; chapter++)
            {
                StartSerialFixtureChapter(chapter);
                string status = Name("LivePracticeStatus"), progress = Name("SelectionProgress");
                Check(status.Contains("Повтор главы") && !status.Contains("Глава пройдена") && !status.Contains("6/6") && progress.StartsWith("0 /", StringComparison.Ordinal), "repeat chapter " + chapter + " shows the new task progress");
                CaptureReferenceFrame("serial-replay-" + chapter + "-work-" + percent);
                if (chapter == 1)
                {
                    Key("F7"); Until(delegate { return SelectionVisible("SelectionDemoSkip"); }, "repeat demonstration opens");
                    Check(Name("LivePracticeStatus").Contains("Повтор главы"), "repeat label survives demonstration");
                    Key("F7"); Until(delegate { return !SelectionVisible("SelectionDemoSkip") && Name("SelectionProgress") == progress; }, "repeat demonstration returns to the same progress");
                }
                if (chapter == 3 && percent == 125)
                {
                    string beforeCommand = Name("SelectionProgress");
                    for (int attempt = 0; attempt < 8 && Name("SelectionProgress") == beforeCommand; attempt++)
                        AdvanceSerialTerminalByHint();
                    Check(Name("SelectionProgress") != beforeCommand, "real terminal action advances the repeated chapter");
                    CaptureReferenceFrame("p33-serial-03-real-action-125");
                }
                FinishSerialFixtureAndReturn();
                Check(Name("LivePracticeOutcomeStatus") == "Повтор главы остановлен" && SelectionVisible("LivePracticeContinue"), "repeat result does not repeat the chapter achievement");
                if (chapter == 3 && percent == 125) CaptureReferenceFrame("p33-serial-03-real-result-125");
                Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "LivePracticeContinue"; }, "repeat result focuses continuation");
                CaptureReferenceFrame("serial-replay-" + chapter + "-result-" + percent);
                Invoke("LivePracticeBack"); Until(delegate { return SelectionVisible("SerialChapter-" + chapter) && Name("SerialChapter-" + chapter).Contains("6 из 6"); }, "repeat returns to its completed chapter");
            }
        }
        RequestClose(); Check(app.WaitForExit(10000), "replay fixture closes");
    }

    internal static int CheckSelectionTraining(string executable, string destination)
    {
        string walk = Environment.GetEnvironmentVariable("NABIRASHKA_LIVE_WALK");
        if (!String.IsNullOrEmpty(walk)) return WalkLive(executable, destination, walk);
        var storyAuditElapsed = Stopwatch.StartNew();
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
            CheckWrappedMailCaret(); CheckAircheck(); CheckSerialLayouts();
            FocusProbeWindow(); Wait(100); originalNumLock = ProbeNumLock(); originalCapsLock = SelectionCapsLock();
            SetProbeNumLock(false); SetSelectionProbeCapsLock(false); Focus();
            ExerciseTerminal("windows", true);
            ExerciseTerminal("ubuntu", false);
            CheckAdditionalTerminalPauseModes();
            ResizeOwnedEditorClient(960, 600, true);
            SetTerminalRegressionScale(true);
            CheckTerminalHelpRegression("windows");
            SetTerminalRegressionScale(false);
            CheckTerminalHelpRegression("ubuntu");
            TypingProofClient.Fit(app, trainer);
            Invoke("LabDesktopProfile-windows"); Until(delegate { return Name("LabDesktopProfile-windows").Contains("выбрано"); }, "Windows profile restored");
            CheckOtherFieldModes(); CheckWorkdayMailLayouts(); CheckEditorProblemMarkers(); CheckFileViewLayouts(); CheckChromeFrame(); CheckWebGuideFrame();
            Invoke("HomeClass-code"); Until(delegate { return SelectionExists("SelectionStart"); }, "VS Code catalog");
            Invoke("LiveSingle");
            CheckNightExpress(); CheckNotebookFrame(); CheckSelectionRoute(); CheckAdditionalEditorModes(); CheckProblemsPanelLayouts(); CheckPracticeRoundSaveFailure(); CheckNotebookCompletion(); CheckProfileAndNavigation(); CheckScaleLayouts();
            FocusProbeWindow(); Wait(100); SetProbeNumLock(originalNumLock.Value); SetSelectionProbeCapsLock(originalCapsLock.Value);
            originalNumLock = null; originalCapsLock = null; Focus();
            if (previousLayout != IntPtr.Zero) { SendMessage(trainer, 0x50, IntPtr.Zero, previousLayout); previousLayout = IntPtr.Zero; }
            CheckOwnedWindowClose(executable);
            CheckSerialFirstCompletion(executable);
            CheckSerialReplayAllChapters(executable);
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
            Console.WriteLine("P33 selection elapsed seconds=" + storyAuditElapsed.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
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
