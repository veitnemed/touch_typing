// Build with LiveUiSmoke.cs and TypingProofClient.cs, selecting SelectionTrainingSmokeMain.
// Run on an interactive Windows desktop with a disposable TOUCH_TYPING_QA_DATA_ROOT.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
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

    private static void CompleteSelectionTasks()
    {
        for (int attempt = 0; attempt < 150 && !Exists("SelectionResult"); attempt++)
        {
            CheckEditorOrigin("task " + attempt);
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
            Chord(chord);
        }
        Until(delegate { return Exists("SelectionResult"); }, "all 20 tasks completed");
        Check(Name("SelectionResult").Contains("Ошибки  2"), "result retains exactly the two deliberate errors");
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
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if (app != null && !app.HasExited) { app.Kill(); app.WaitForExit(4000); } }
    }
}
internal static class SelectionTrainingSmokeMain
{
    [STAThread] public static int Main(string[] args)
    { return args.Length == 2 ? LiveUiSmoke.CheckSelectionTraining(Path.GetFullPath(args[0]), Path.GetFullPath(args[1])) : 2; }
}
