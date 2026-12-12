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

    private static int SelectionSolved()
    { return int.Parse(Name("SelectionProgress").TrimStart().Split(' ')[0]); }

    private static void CheckSelectionKeypadPage(string chord, ref bool numLock)
    {
        SetActiveSelectionNumLock(ref numLock, true);
        var keys = Parse(chord);
        var ctrl = keys[0];
        var keypad = new Stroke(keys[1].Scan, false);
        string progress = Name("SelectionProgress");
        int solved = SelectionSolved();
        string originalHint = Visible("SelectionHint") ? Name("SelectionHint") : "";
        Send(new[] { ctrl.Down(), keypad.Down(), keypad.Down() });
        try
        {
            Until(delegate { return Visible("SelectionHint") && Name("SelectionHint").Contains("Num Lock"); }, "numeric mode explains how to use " + chord);
            Check(Name("SelectionProgress") == progress, "numeric keypad mode changes neither progress nor errors: " + chord);
            Send(new[] { ctrl.Up() });
            SetActiveSelectionNumLock(ref numLock, false);
            Until(delegate { return (Visible("SelectionHint") ? Name("SelectionHint") : "") == originalHint; },
                "Num Lock change restores the prior hint state");
        }
        finally { Send(new[] { keypad.Up(), ctrl.Up() }); }

        Send(new[] { ctrl.Down(), keypad.Down() });
        try
        {
            Until(delegate { return SelectionSolved() == solved + 1; }, "keypad navigation solves " + chord);
            Send(new[] { keypad.Down(), keypad.Down() });
            Check(SelectionSolved() == solved + 1 && Name("SelectionProgress").EndsWith("Ошибки: 2", StringComparison.Ordinal),
                "holding the navigation key gives one credit without errors: " + chord);
        }
        finally { Send(new[] { keypad.Up(), ctrl.Up() }); }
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
            Check(Name("SelectionProgress") == before, "Ctrl+Tab waits for right Ctrl release before committing");
        }
        finally { Send(new[] { keys[0].Up() }); }
    }

    private static void CompleteSelectionTasks()
    {
        var testedKeypad = new HashSet<string>();
        bool numLock = true;
        for (int attempt = 0; attempt < 150 && !Exists("SelectionResult"); attempt++)
        {
            CheckEditorOrigin("task " + attempt);
            int solved = SelectionSolved();
            string task = Name("SelectionTask");
            string chord;
            if (task.Contains("влево")) chord = "LShift+Left";
            else if (task.Contains("вправо")) chord = "LShift+Right";
            else if (task.Contains("вверх")) chord = "LShift+Up";
            else if (task.Contains("вниз")) chord = "LShift+Down";
            else if (task.Contains("вкладку слева")) chord = "LCtrl+PageUp";
            else if (task.Contains("вкладку справа")) chord = "LCtrl+PageDown";
            else if (task.Contains("предыдущей активной")) chord = "RCtrl+Tab";
            else if (task.Contains("Скопируйте")) chord = "RCtrl+C";
            else if (task.Contains("Вставьте")) chord = "RCtrl+V";
            else if (task.Contains("строк")) chord = "LCtrl+L";
            else throw new InvalidOperationException("Unknown selection task: " + task);
            bool arrow = chord.StartsWith("LShift+", StringComparison.Ordinal);
            if (chord.StartsWith("LCtrl+Page", StringComparison.Ordinal) && testedKeypad.Add(chord))
                CheckSelectionKeypadPage(chord, ref numLock);
            else if (arrow && testedKeypad.Add(chord))
            {
                SetActiveSelectionNumLock(ref numLock, false);
                var keys = Parse(chord);
                var keypad = new Stroke(keys[1].Scan, false);
                Send(new[] { keys[0].Down(), keypad.Down(), keypad.Up(), keys[0].Up() });
            }
            else if (chord == "RCtrl+Tab") CheckSelectionRecent(chord);
            else Chord(chord);
            Until(delegate
            {
                return Exists("SelectionResult") || SelectionSolved() == solved + 1 || arrow && Name("SelectionTask") != task;
            }, "task advances after " + chord);
        }
        Until(delegate { return Exists("SelectionResult"); }, "all 20 tasks completed");
        Check(testedKeypad.Count == 6, "physical keypad Page Up, Page Down and four arrows all worked");
        Check(Name("SelectionResult").Contains("Ошибки  2     Время"), "result retains exactly the two deliberate errors");
        Check(Name("SelectionResult").Contains("Среднее на задание"), "result reports average time per task");
        for (int i = 0; i < 10; i++)
        {
            string row = Name("SelectionResultRow-" + i);
            Check(row.Contains("Заданий: 2") && row.Contains("Ошибок:") && row.Contains("Точность:"), "shortcut result includes count, errors and accuracy: " + row);
        }
        for (int col = 0; col < 6; col++)
        {
            string first = col == 0 ? "SelectionResultRow-0" : "SelectionResultCell-0-" + col;
            string second = col == 0 ? "SelectionResultRow-1" : "SelectionResultCell-1-" + col;
            double x0 = Find(first).Current.BoundingRectangle.Left, x1 = Find(second).Current.BoundingRectangle.Left;
            Console.WriteLine("METRIC result column=" + col + " first=" + x0.ToString("0.##") + " second=" + x1.ToString("0.##"));
            Check(Math.Abs(x0 - x1) <= 2, "result rows share a column alignment: " + col);
        }
        Check(Exists("SelectionRecord") && Name("SelectionRecord").Contains(" с"), "saved record includes elapsed seconds");
    }

    internal static int CheckSelectionTraining(string executable, string destination)
    {
        int result = 1;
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
            originalNumLock = ProbeNumLock();
            SetProbeNumLock(true);
            Focus();
            Invoke("SelectionStart");
            Until(delegate { return Visible("SelectionEditor") && Visible("SelectionTask"); }, "selection editor");
            Check(Visible("SelectionTab-main.py") && Visible("SelectionTab-model.py") && Visible("SelectionTab-storage.py"), "all Python files have tabs");
            Check(!Visible("SelectionHint"), "hint is hidden initially");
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
            Check(!Visible("SelectionHint"), "hint remains hidden before errors");
            Key("F12");
            Until(delegate { return Name("SelectionProgress").Contains("Ошибки: 1"); }, "first error counted");
            Check(!Visible("SelectionHint"), "first error does not reveal hint");
            Key("F12");
            Until(delegate { return Name("SelectionProgress").Contains("Ошибки: 2") && Visible("SelectionHint"); }, "second error reveals hint");
            CheckEditorOrigin("hint visible");
            CompleteSelectionTasks();
            Until(delegate { var f = AutomationElement.FocusedElement; return f != null && f.Current.AutomationId == "SelectionRepeat"; }, "repeat receives focus");
            CaptureReferenceFrame("selection-result");
            Key("Enter");
            Until(delegate { return Visible("SelectionEditor") && Name("SelectionProgress").Contains("0 / 20"); }, "keyboard repeats training");
            Console.WriteLine("PASS native WPF selection: 20 tasks, errors, hint, results and keyboard access");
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
