// Companion entry point for the ordinary packaged EXE (no --qa or --typing).
// Shares the real SendInput, HWND ownership, UIA and foreground screenshot checks with LiveUiSmoke.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Automation;

internal static partial class LiveUiSmoke
{
    private static bool curatedTyping;

    internal static int RunTypingSession(string application, string directory)
    {
        try
        {
            string ordinary = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TouchTypingStudio");
            if (Directory.Exists(ordinary)) throw new InvalidOperationException("Use a fresh disposable Windows user, not an existing learner profile.");
            if (SetThreadDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero) throw new InvalidOperationException("Cannot capture at native Windows DPI.");
            evidenceDirectory = Directory.CreateDirectory(directory).FullName;
            var fileVersion = FileVersionInfo.GetVersionInfo(application);
            curatedTyping = new Version(fileVersion.FileMajorPart, fileVersion.FileMinorPart, fileVersion.FileBuildPart) >= new Version(2, 7, 5);
            OpenTypingNormally(application);
            if (curatedTyping) Find("TypingRow-Bilingual").SetFocus();
            Key("F5");
            Until(delegate { return Visible("TypingSessionBar") && Exists("TypingTape"); }, "default finite bar plus visible ribbon");
            int total = TypingNumbers()[1];
            Check(TypingNumbers()[0] == 0 && total >= 350 && total <= 550, "ordinary home → Печать defaults to one finite 350–550 character lesson");
            CaptureReferenceFrame("01-classic-default");
            ReturnToTypingCards(); VolumeAndWords(1);
            Key("F5");
            Until(delegate { return Exists("TypingTape"); }, "two-cycle word practice");
            var help = Find("TypingCount").Current.HelpText;
            var info = Regex.Match(help, @"\. (\d+) действий");
            Check(info.Success, "accessible cycle scope: " + help);
            int first = int.Parse(info.Groups[1].Value, CultureInfo.InvariantCulture);
            total = TypingNumbers()[1];
            Check(first >= 350 && first <= 550 && total-first >= 350 && total-first <= 550, "both cycle lengths set at start");
            Key("1"); Check(TypingNumbers()[0] == 0, "wrong character did not advance accepted progress");
            Until(delegate { return Visible("TypingRecoveryCountdown"); }, "wrong character shows its own pause surface");
            Key("Space");
            Check(Visible("TypingRecoveryCountdown") && TypingNumbers()[0] == 0, "early Space cannot continue or type");
            CaptureReferenceFrame("typing-error-pause");
            if (!WaitForTypingRecovery())
            {
                Key("Space");
                Check(TypingNumbers()[0] == 0 && Visible("TypingRecoveryReady"), "legacy recovery waits for the intended symbol");
            }
            ReachTyping(first); Check(TypingNumbers()[1] == total, "whole-session denominator at cycle boundary");
            Check(!Visible("TypingRecoveryReady"), "the first correct character continues typing");
            CaptureReferenceFrame("02-cycle-boundary");
            ReachTyping(first + 1); CaptureReferenceFrame("03-next-character");
            Key("F8"); Key("1");
            Check(TypingNumbers()[0] == first + 1, "pausing does not advance or reset cursor");
            Key("Space");
            CloseTypingNormally(); OpenTypingNormally(application);
            Check(!Exists("TypingContinue"), "no unfinished typing attempt in the catalog after restarting");
            VolumeAndWords(1); Key("F5");
            Until(delegate { return Exists("TypingTape"); }, "fresh practice after restarting the application");
            Check(TypingNumbers()[0] == 0, "reopening the same training starts from the first keystroke");
            ReachTyping(1); CaptureReferenceFrame("04-fresh-practice");
            ReturnToTypingCards(); VolumeAndWords(5); Key("F5");
            Until(delegate { return Exists("TypingCount") && Name("TypingCount") == "Набрано: 0"; }, "explicit infinite mode");
            char upcoming = Name("TypingTape")[0];
            if (curatedTyping) SendCuratedTyping(upcoming.ToString());
            else Send(Character(upcoming));
            Until(delegate { return Name("TypingCount") == "Набрано: 1"; }, "infinite accepted counter");
            Check(!Exists("TypingSessionBar") || !Visible("TypingSessionBar"), "infinite removes bar instead of resetting its percentage");
            CaptureReferenceFrame("05-infinite-no-bar");
            CloseTypingNormally();
            Console.WriteLine("PASS " + count + " real WPF checks. Input: synthetic Win32 scan codes, not physical hardware.");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            if (app != null && !app.HasExited)
            {
                try { DumpProcessWindows(); if (GetForegroundWindow() == trainer) CaptureReferenceFrame("failure"); }
                catch (Exception details) { Console.Error.WriteLine(details.Message); }
            }
            return 1;
        }
        finally { if (app != null && !app.HasExited) { app.Kill(); app.WaitForExit(4000); } }
    }

    private static void OpenTypingNormally(string path)
    {
        app = Process.Start(new ProcessStartInfo(path) { WorkingDirectory=Path.GetDirectoryName(path), UseShellExecute=false });
        Until(delegate { app.Refresh(); trainer = app.MainWindowHandle; return trainer != IntPtr.Zero; }, "ordinary packaged window", 18000);
        window = AutomationElement.FromHandle(trainer);
        Check(window.Current.ProcessId == app.Id, "owned ordinary WPF process");
        Focus(); Until(delegate { return Visible("HomeDashboard"); }, "default ordinary home");
        TypingProofClient.Fit(app, trainer);
        uint pid; uint thread = GetWindowThreadProcessId(trainer, out pid);
        SetNativeLessonLayout(thread, "00000409", 0x0409);
        Chord("Alt+2");
        Until(delegate { return Visible("TypingCatalog-free"); }, "practice tabs");
        Invoke("TypingCatalog-free");
        Until(delegate { return Visible("TypingCatalog-free"); }, "ordinary Печать catalog");
    }
    private static void CloseTypingNormally()
    {
        RequestClose(); Until(delegate { return ExitDialog() != null; }, "finish-and-close dialog");
        InvokeDialog("LabExitSave");
        if (!app.WaitForExit(10000) || app.ExitCode != 0) throw new InvalidOperationException("Application did not exit normally.");
        app.Dispose(); app = null;
    }
    private static int[] TypingNumbers()
    { return Name("TypingCount").Split('/').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray(); }
    private static void ReachTyping(int target)
    {
        while (TypingNumbers()[0] < target)
        {
            int start = TypingNumbers()[0];
            string tape = Name("TypingTape");
            if (tape.Length < 2 || tape[1] != ' ') throw new InvalidOperationException("No current character on the ribbon.");
            // The peer publishes current token + a separating space + remaining visible text.
            string shown = tape[0] + tape.Substring(2);
            string batch = shown.Substring(0, Math.Min(10, Math.Min(target - start, shown.Length)));
            if (curatedTyping)
            {
                const string russian = "ёйцукенгшщзхъфывапролджэячсмитьбю";
                bool ru = Name("TypingLayoutCue").EndsWith("RU");
                batch = new string(batch.TakeWhile(glyph => glyph == ' ' || (russian.IndexOf(glyph) >= 0) == ru).ToArray());
                Check(batch.Length > 0, "visible text matches the requested keyboard layout");
                SendCuratedTyping(batch);
            }
            else
            {
                Check(batch.All(c => c == ' ' || ('a' <= c && c <= 'z')), "actual English words on ribbon");
                Send(batch.SelectMany(Character).ToArray());
            }
            Until(delegate { return TypingNumbers()[0] == start + batch.Length; }, "scan codes accepted " + batch.Length + " letters/spaces");
        }
    }

    private static void SendCuratedTyping(string text)
    {
        bool ru = Name("TypingLayoutCue").EndsWith("RU");
        uint pid;
        uint thread = GetWindowThreadProcessId(trainer, out pid);
        int language = ru ? 0x0419 : 0x0409;
        if (NativeLanguage(thread) != language) SetNativeLessonLayout(thread, ru ? "00000419" : "00000409", language);
        const string russian = "ёйцукенгшщзхъфывапролджэячсмитьбю";
        const string english = "`qwertyuiop[]asdfghjkl;'zxcvbnm,.";
        Send(text.SelectMany(glyph =>
        {
            int mapped = russian.IndexOf(glyph);
            return Character(mapped >= 0 ? english[mapped] : glyph);
        }).ToArray());
    }
    private static void ReturnToTypingCards()
    {
        Key("F10"); Until(delegate { return Visible("TypingChoose"); }, "result window");
        Invoke("TypingChoose"); Until(delegate { return Visible("TypingCatalog-free"); }, "Печать after result");
    }
    private static void VolumeAndWords(int index)
    {
        if (curatedTyping) Find("TypingRow-Bilingual").SetFocus();
        var settings = (ExpandCollapsePattern)Find("TypingParameters").GetCurrentPattern(ExpandCollapsePattern.Pattern);
        if (settings.Current.ExpandCollapseState != ExpandCollapseState.Expanded) settings.Expand();
        if (curatedTyping)
        {
            Select("TypingLevel", 1);
            Select("TypingCycles", index);
            return;
        }
        var combo = Find("TypingMode");
        var dropdown = (ExpandCollapsePattern)combo.GetCurrentPattern(ExpandCollapsePattern.Pattern);
        dropdown.Expand();
        AutomationElement pick = null;
        Until(delegate {
            pick = combo.FindFirst(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem),
                new PropertyCondition(AutomationElement.NameProperty,"Английские слова")));
            return pick != null;
        }, "Английские слова option");
        ((SelectionItemPattern)pick.GetCurrentPattern(SelectionItemPattern.Pattern)).Select(); dropdown.Collapse();
        Select("TypingCycles", index);
    }
}
internal static class TypingMain
{
    [STAThread]
    private static int Main(string[] args) { return LiveUiSmoke.RunTypingSession(Path.GetFullPath(args[0]), Path.GetFullPath(args[1])); }
}
