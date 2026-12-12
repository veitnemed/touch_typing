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
            Chord("RCtrl+C");
            Until(() => SelectionMatches("SelectionDetails", node => node.Current.Name.Contains("Буфер готов")), "clipboard shows copied target");
            CheckSelectionRecent("RCtrl+Tab");
            Until(() => SelectionMatches("SelectionEditor", node => node.Current.Name.StartsWith("main.py;", StringComparison.Ordinal)), "destination file is active");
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
                Key("Enter");
            }
            else if (expected < 20) Chord("RCtrl+Tab");
        }
        Until(delegate { return Exists("SelectionResult"); }, "all 20 insertions completed");
        Check(Name("SelectionResult").Contains("Ошибки  2") && Name("SelectionResult").Contains("Среднее на вставку"), "result retains errors and average time");
        Check(Name("SelectionResult").Contains("Проектов  5") && Name("SelectionResult").Contains("Лучшая серия"), "result reports projects and best streak");
        for (int project = 0; project < 5; project++)
            Check(Exists("SelectionProject-" + project) && Name("SelectionProject-" + project).StartsWith("✓", StringComparison.Ordinal), "project output appears in results");
        int rows = 0;
        while (Exists("SelectionResultRow-" + rows))
        {
            string row = Name("SelectionResultRow-" + rows);
            Check(row.Contains("Нажатий:") && row.Contains("Ошибок:") && row.Contains("Точность:"), "shortcut result includes counts and accuracy");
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
    }

    private static void CheckSelectionRecent(string chord)
    {
        var keys = Parse(chord);
        string before = Name("SelectionProgress");
        Send(new[] { keys[0].Down(), keys[1].Down(), keys[1].Up() });
        try
        {
            var title = new PropertyCondition(AutomationElement.NameProperty, "ОТКРЫТЫЕ РЕДАКТОРЫ");
            Until(delegate { return window.FindFirst(TreeScope.Descendants, title) != null; }, "Ctrl+Tab opens the editor switcher");
            Check(Name("SelectionProgress") == before, "switch waits for Ctrl release");
        }
        finally { Send(new[] { keys[0].Up() }); }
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
            Until(delegate { return Visible("HomeClass-code"); }, "Live catalog");
            Check(!Find("HomeClass-chrome").Current.IsEnabled, "Chrome card is locked");
            Check(!Find("OpenPersonalCircle").Current.IsEnabled, "personal circle is locked");
            Invoke("HomeClass-code");
            Until(delegate { return Visible("SelectionStart"); }, "VS Code training list");
            FocusProbeWindow();
            Wait(100);
            originalNumLock = ProbeNumLock(); originalCapsLock = SelectionCapsLock();
            SetProbeNumLock(true); SetSelectionProbeCapsLock(false);
            Focus();
            Invoke("SelectionStart");
            Until(delegate { return Visible("SelectionEditor") && Visible("SelectionTask"); }, "selection editor");
            Check(Visible("SelectionTab-main.py") && Visible("SelectionTab-source.py"), "both Python files have tabs");
            Check(Name("SelectionHint") == "F1 — подсказка", "only F1 is shown initially");
            CheckEditorOrigin("initial");
            int[] surfaceId = Find("SelectionCodeSurface").GetRuntimeId();
            var ctrl = Parse("LCtrl")[0];
            Send(new[] { ctrl.Down(), ctrl.Up() });
            Check(surfaceId.SequenceEqual(Find("SelectionCodeSurface").GetRuntimeId()), "modifier press and release do not rebuild the editor");
            CheckEditorOrigin("after modifier");
            string progress = Name("SelectionProgress");
            var shift = Parse("LShift")[0];
            Send(new[] { shift.Down(), shift.Down(), shift.Down(), shift.Up() });
            Check(Name("SelectionProgress") == progress, "holding Shift and its repeated keydown does not change progress or errors");
            CaptureReferenceFrame("selection-editor");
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
            Until(delegate { return Visible("SelectionStart"); }, "second Escape returns to catalog");
            Key("Esc");
            Until(delegate { return Visible("HomeClass-code"); }, "Escape in training list returns to Live");
            Invoke("HomeClass-code");
            Until(delegate { return Visible("SelectionStart"); }, "reopen VS Code training list");
            Invoke("SelectionStart");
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
            Chord("LCtrl+Home");
            foreach (string key in new[] { "Right", "Left", "Down", "Up" })
            {
                int before = SelectionOffset("caret");
                var dedicated = Parse(key)[0]; var keypad = new Stroke(dedicated.Scan, false);
                Send(new[] { keypad.Down(), keypad.Up() });
                Until(() => SelectionMatches("SelectionEditor", node => SelectionOffset(node.Current.HelpText, "caret") != before), "keypad " + key + " moves the caret with Num Lock off");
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
            Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "SelectionRepeat"; }, "repeat receives focus");
            var resultScroll = Find("SelectionResultScroll");
            var scrollPattern = resultScroll.GetCurrentPattern(ScrollPattern.Pattern) as ScrollPattern;
            Check(scrollPattern != null && (!scrollPattern.Current.VerticallyScrollable || scrollPattern.Current.VerticalScrollPercent <= 0.1), "results remain scrolled to the top after focusing repeat");
            CaptureReferenceFrame("selection-result");
            Key("Enter");
            Until(delegate { return Visible("SelectionEditor") && Name("SelectionProgress").Contains("0 / 20"); }, "keyboard repeats training");
            Console.WriteLine("PASS native WPF selection: 20 insertions, errors, hint, results and keyboard access");
            result = 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); }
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
