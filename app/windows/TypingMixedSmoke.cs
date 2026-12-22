// Standalone probe for the installed/extracted WPF UI, on a fresh isolated QA
// profile. Observes only public UI Automation and the real foreground HWND.
// All learner actions enter as physical Win32 scan codes; no engine API calls.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Automation;

internal static partial class LiveUiSmoke
{
    private static int MixedCount()
    {
        return int.Parse(Name("TypingCount").Split('/')[0], CultureInfo.InvariantCulture);
    }
    private static string MixedAtom()
    {
        string tape = Name("TypingTape");
        if (string.IsNullOrEmpty(tape)) throw new InvalidOperationException("Missing native exercise ribbon.");
        if (tape[0] != '⟦') return tape.Substring(0, 1);
        Match match = Regex.Match(tape, "^⟦([^⟧]+)⟧");
        if (!match.Success) throw new InvalidOperationException("Broken command on native ribbon: " + tape);
        return match.Value;
    }
    private static void MixedLayout(uint thread, bool ru)
    {
        if (NativeLanguage(thread) != (ru ? 0x419 : 0x409))
            SetNativeLessonLayout(thread, ru ? "00000419" : "00000409", ru ? 0x0419 : 0x0409);
    }
    private static string MixedLayoutTitle()
    {
        string title = Name("TypingLayoutLabel");
        return title.Contains("Русская") ? "RU" : title.Contains("Английская") ? "EN" : "";
    }
    private static void MixedChoose(string mode)
    {
        if (Exists("TypingTape"))
        {
            Key("F10"); Until(delegate { return Visible("TypingChoose"); }, "result window after F10");
            Invoke("TypingChoose");
        }
        Chord("Alt+2");
        const string section = "TypingCatalog-free";
        Until(delegate { return Visible(section); }, "catalog for " + mode);
        Invoke(section);
        string card = "TypingRow-" + mode;
        Until(delegate { return Exists(card); }, card);
        var item = Find(card);
        object scroll;
        if (item.TryGetCurrentPattern(ScrollItemPattern.Pattern, out scroll))
            ((ScrollItemPattern)scroll).ScrollIntoView();
        item.SetFocus(); Key("Space");
        Until(delegate { return Visible("TypingTape") && Visible("TypingCount"); }, mode + " started via card + Space");
        Check(MixedCount() == 0, mode + " starts at zero");
    }
    private static void MixedGlyph(char glyph, bool ru)
    {
        // Use the keyboard positions, not Unicode injection or clipboard text.
        // At Windows HKL 0409/0419 the same positions yield different glyphs.
        const string signsRu = ")!\"№;%:?*(", signsEn = ")!@#$%^&*(";
        int sign = (ru ? signsRu : signsEn).IndexOf(glyph);
        if (sign >= 0) Chord("Shift+" + sign.ToString(CultureInfo.InvariantCulture));
        else Send(ru ? RussianCharacter(glyph) : Character(glyph));
    }
    private static void MixedStep(uint thread, string atom, string group)
    {
        int before = MixedCount();
        if (atom[0] == '⟦') Chord(Find("TypingTape").Current.AcceleratorKey);
        else
        {
            bool ru = group == "RU";
            MixedLayout(thread, ru);
            MixedGlyph(atom[0], ru);
        }
        try { Until(delegate { return MixedCount() == before+1; }, "one action for " + atom + " in " + group); }
        catch (TimeoutException e)
        {
            throw new InvalidOperationException("Mixed scan at HKL 0x" + NativeLanguage(thread).ToString("X4") +
                ": expected " + atom + ", before " + before + ", current " + MixedCount() +
                ", next " + MixedAtom(), e);
        }
    }
    private static void MixedLandmark(string title)
    {
        Wait(180);
        CaptureReferenceFrame(title);
        if (Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_VIDEO") == "1") Wait(2300);
    }
    private static bool MixedPaused()
    {
        return Visible("PracticePauseTitle");
    }
    private static void CheckWindowsLayoutChord(uint thread)
    {
        MixedLayout(thread, true);
        MixedLayout(thread, false);
        int position = MixedCount();
        foreach (string win in new[] { "LSuper", "RSuper" })
        {
            var before = GetKeyboardLayout(thread);
            Chord(win + "+Space");
            Until(delegate { return GetKeyboardLayout(thread) != before && GetForegroundWindow() == trainer; },
                win + "+Space switched the actual Windows input layout");
            Check(!MixedPaused() && Name("PracticePause") == "Пауза" && MixedCount() == position,
                win + "+Space leaves the exercise running at the same position");
        }
        Key("Esc");
        Until(MixedPaused, "explicit Escape pause");
        var pausedLayout = GetKeyboardLayout(thread);
        Chord("LSuper+Space");
        Until(delegate { return GetKeyboardLayout(thread) != pausedLayout && GetForegroundWindow() == trainer; },
            "layout switched while the learner's pause was open");
        Check(MixedPaused(), "changing layout preserves an explicit pause");
        Key("Space");
        Until(delegate { return !MixedPaused(); }, "resume with plain Space");
    }
    private static void FocusMixedNumLockProbe()
    {
        if (focusProbe == IntPtr.Zero)
            focusProbe = CreateWindowEx(0, "STATIC", "TouchTyping mixed Num Lock probe", 0x10cf0000,
                50, 50, 330, 110, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        uint owner;
        Check(focusProbe != IntPtr.Zero && GetWindowThreadProcessId(focusProbe, out owner) != 0 &&
            owner == (uint)Process.GetCurrentProcess().Id, "test controls only its own Num Lock probe");
        SetForegroundWindow(focusProbe);
        Until(delegate { return GetForegroundWindow() == focusProbe; }, "owned Num Lock probe");
        Wait(100);
    }
    private static void MixedNumLock(bool enabled)
    {
        int before = MixedCount();
        FocusMixedNumLockProbe();
        Until(MixedPaused, "the typing lesson paused when the owned probe took focus");
        if (!originalNumLock.HasValue) originalNumLock = ProbeNumLock();
        SetProbeNumLock(enabled);
        Focus();
        Check(MixedPaused() && MixedCount()==before, "returning from Num Lock probe preserves position and pause");
        Key("F8");
        Until(delegate { return !MixedPaused(); }, "resume typing after Num Lock probe");
    }

    private static void CheckTextOnlyMixedPractice(uint thread)
    {
        MixedChoose("Bilingual");
        CheckWindowsLayoutChord(thread);
        Check(Visible("TypingKeyboard"), "fresh bilingual practice shows the physical keyboard");
        Key("F4");
        Until(delegate { return !Visible("TypingKeyboard"); }, "keyboard aid hidden explicitly");
        Key("F4");
        Until(delegate { return Visible("TypingKeyboard"); }, "keyboard aid enabled explicitly");
        var scripts = new HashSet<string>();
        for (int i = 0; i < 80 && scripts.Count < 2; i++)
        {
            string atom = MixedAtom(), cue = Name("TypingLayoutCue");
            Check(!atom.StartsWith("⟦"), "bilingual typing asks for text");
            string layout = cue.EndsWith("RU") ? "RU" : cue.EndsWith("EN") ? "EN" : "";
            Check(layout.Length > 0, "bilingual text announces its layout");
            MixedStep(thread, atom, layout);
            if (char.IsLetter(atom[0])) scripts.Add(layout);
        }
        Check(scripts.SetEquals(new[] { "RU", "EN" }), "both alphabets remain available in Practice");
        MixedLandmark("wpf-mixed-text-only");
    }

    private static void CheckCuratedMixedModes(uint thread, bool sentencePractice)
    {
        MixedChoose("BilingualDigits");
        if (sentencePractice)
        {
            string opening = Name("TypingTape").Remove(1, 1);
            string sentence = opening.Split('.')[0];
            Check(char.IsUpper(sentence[0]) && sentence.Contains(",") && sentence.Any(char.IsDigit) && opening.Contains(". "),
                "the first mixed numbers sentence includes a capital, a comma, a number and a period");
        }
        for (int step = 0; step < 80 && !char.IsDigit(MixedAtom()[0]); step++)
            MixedStep(thread, MixedAtom(), Name("TypingLayoutCue").EndsWith("RU") ? "RU" : "EN");
        int digit;
        Check(int.TryParse(MixedAtom(), out digit), "the curated mixed numbers route offers a numeric target");
        int baseline = MixedCount();
        int[] keypad = { 0x52, 0x4f, 0x50, 0x51, 0x4b, 0x4c, 0x4d, 0x47, 0x48, 0x49 };
        var numeral = new Stroke(keypad[digit], false);
        MixedNumLock(false); Send(new[] { numeral.Down(), numeral.Up() });
        Check(MixedCount() == baseline, "NumLock off keeps a numeric keypad key in navigation mode");
        MixedNumLock(true); Send(new[] { numeral.Down(), numeral.Up() });
        Until(delegate { return MixedCount() == baseline + 1; }, "NumLock on enters the numerical target");

        MixedChoose("BilingualSymbols");
        var scripts = new HashSet<string>();
        bool symbol = false;
        for (int step = 0; step < 100 && (scripts.Count < 2 || !symbol); step++)
        {
            string atom = MixedAtom();
            string layout = Name("TypingLayoutCue").EndsWith("RU") ? "RU" : "EN";
            MixedStep(thread, atom, layout);
            if (char.IsLetter(atom[0])) scripts.Add(layout);
            symbol |= !char.IsLetterOrDigit(atom[0]) && !char.IsWhiteSpace(atom[0]);
        }
        Check(symbol && scripts.SetEquals(new[] { "RU", "EN" }), "mixed symbols expose actual layout changes and punctuation");
    }

    private static void CheckLegacyNumberEntry(uint thread)
    {
        MixedChoose("Digits");
        int digit = int.Parse(MixedAtom(), CultureInfo.InvariantCulture);
        int[] keypad = { 0x52, 0x4f, 0x50, 0x51, 0x4b, 0x4c, 0x4d, 0x47, 0x48, 0x49 };
        var numeral = new Stroke(keypad[digit], false);
        MixedNumLock(false); Send(new[] { numeral.Down(), numeral.Up() });
        Check(MixedCount() == 0, "NumLock off: keypad navigation is not a typed digit");
        MixedNumLock(true); Send(new[] { numeral.Down(), numeral.Up() });
        Until(delegate { return MixedCount() == 1; }, "NumLock on: same physical switch produces the expected digit");
        foreach (bool ru in new[] { true, false })
        {
            MixedLayout(thread, ru); MixedChoose("TopRow");
            string layout = ru ? "RU" : "EN", expected = ru ? "№" : "#";
            Check(MixedLayoutTitle() == layout, "top-row exercise begins in active HKL " + layout);
            for (int i = 0; i < 20 && MixedAtom() != expected; i++) MixedStep(thread, MixedAtom(), layout);
            Check(MixedAtom() == expected, "visible Shift+3 target " + expected);
            int before = MixedCount(); MixedLayout(thread, !ru);
            var shift = Parse("LShift").Single(); var three = Parse("3").Single();
            Send(new[] { shift.Down() });
            try
            {
                Until(delegate { return Find("TypingKeyboard").Current.HelpText.Contains(expected + " (3)"); },
                    "held Shift shows " + expected + " on the actual cap for physical 3");
                Send(new[] { three.Down(), three.Up() });
            }
            finally { Send(new[] { shift.Up() }); }
            Check(MixedCount() == before && MixedAtom() == expected, "wrong layout's same Shift+3 scan is not the requested character");
            MixedLayout(thread, ru); WaitForTypingRecovery(); MixedStep(thread, expected, layout);
            MixedLandmark("wpf-13-shift3-" + layout);
        }
    }

    private static void CheckDedicatedSystemShortcut()
    {
        Key("F10");
        Until(delegate { return Visible("TypingChoose"); }, "the text exercise finishes normally");
        Invoke("TypingChoose");
        Chord("Alt+6");
        Until(delegate { return Visible("ShortcutGroups"); }, "dedicated Hotkeys route");
        Check(!Exists("ShortcutRibbon"), "the dedicated Hotkeys screen has no Typing series link");
        Invoke("ShortcutGroups");
        var search = (ValuePattern)Find("ShortcutSearch").GetCurrentPattern(ValuePattern.Pattern);
        search.SetValue("Alt+Tab");
        Until(delegate { return Exists("ShortcutTrain-window-switch"); }, "Alt+Tab is searchable as a hotkey");
        Invoke("ShortcutTrain-window-switch");
        Until(delegate { return Visible("ShortcutCount") && Visible("ShortcutTape"); }, "system hotkey exercise opens in Hotkeys");
        Check(!Exists("TypingTape"), "native system gesture is trained outside Typing");
        Chord("Alt+Tab");
        Until(delegate { return Name("ShortcutCount").StartsWith("1/") && GetForegroundWindow() == trainer; },
            "system shortcut is accepted without leaving the owned window");
        FocusMixedNumLockProbe();
        Until(MixedPaused, "foreground loss pauses system Hotkeys");
        Focus();
        Check(MixedPaused() && Name("ShortcutCount").StartsWith("1/"), "returning preserves the hotkey count and pause");
        Key("Space");
        Until(delegate { return !MixedPaused(); }, "explicit resume restores the system capture");
        Chord("Alt+Tab");
        Until(delegate { return Name("ShortcutCount").StartsWith("2/") && GetForegroundWindow() == trainer; },
            "the resumed drill accepts the same physical gesture");
        MixedLandmark("wpf-dedicated-system-hotkey");
        Key("F10");
        Until(delegate { return Visible("ShortcutChoose"); }, "system hotkey results stay in Hotkeys");
    }

    internal static int RunTypingMixed(string executable, string target)
    {
        IntPtr previous = IntPtr.Zero;
        try
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT")))
                throw new InvalidOperationException("A dedicated QA profile is mandatory.");
            if (SetThreadDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero)
                throw new InvalidOperationException("Cannot enable physical client capture.");
            evidenceDirectory = Directory.CreateDirectory(target).FullName;
            app = Process.Start(new ProcessStartInfo(executable, "--qa --qa-home") {
                WorkingDirectory=Path.GetDirectoryName(executable), UseShellExecute=false });
            Until(delegate { app.Refresh(); trainer=app.MainWindowHandle; return trainer != IntPtr.Zero; }, "owned WPF home", 18000);
            window = AutomationElement.FromHandle(trainer);
            uint pid, thread = GetWindowThreadProcessId(trainer, out pid);
            Check(window.Current.ProcessId == app.Id && pid == app.Id && thread != 0, "owned foreground UI thread");
            Focus(); Until(delegate { return Visible("HomeDashboard"); }, "fresh WPF home");
            TypingProofClient.Fit(app, trainer);
            previous = GetKeyboardLayout(thread);
            MixedLayout(thread, false);
            Chord("Alt+2");
            Until(delegate { return Visible("TypingCatalog-free"); }, "practice tabs");
            Invoke("TypingCatalog-free");
            Until(delegate { return Visible("TypingCatalog-free"); }, "catalog through Alt+2");
            var fileVersion = FileVersionInfo.GetVersionInfo(executable);
            var version = new Version(fileVersion.FileMajorPart, fileVersion.FileMinorPart, fileVersion.FileBuildPart);
            bool dedicatedShortcuts = version >= new Version(2, 7, 2), curatedPractice = version >= new Version(2, 7, 5);
            foreach (string mode in curatedPractice ? new[] { "Bilingual", "BilingualDigits", "BilingualSymbols" } : new[] { "Digits", "TopRow", "WordsDigits" })
                Check(Exists("TypingRow-" + mode), "visible catalog route: " + mode);
            foreach (string mode in new[] { "Hotkeys", "WordsDigitsHotkeys", "SystemHotkeys" })
                Check(Exists("TypingRow-" + mode) != dedicatedShortcuts, "versioned shortcut route: " + mode);
            MixedLandmark("wpf-09-mode-list");

            if (dedicatedShortcuts) CheckTextOnlyMixedPractice(thread);
            else CheckLegacyTypingChords(thread);
            if (curatedPractice) CheckCuratedMixedModes(thread, version >= new Version(3, 4, 13));
            else CheckLegacyNumberEntry(thread);
            MixedLayout(thread,false);
            if (dedicatedShortcuts) CheckDedicatedSystemShortcut();
            else CheckLegacyTypingSystemChords(thread);
            Console.WriteLine("PASS " + count + " real WPF mixed checks; isolated profile, real HKLs, SendInput scan codes (no claim of physical laptop test).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            if (app!=null && !app.HasExited)
            {
                try { DumpProcessWindows(); if (GetForegroundWindow()==trainer) CaptureReferenceFrame("wpf-mixed-failure"); }
                catch(Exception extra) { Console.Error.WriteLine(extra.Message); }
            }
            return 1;
        }
        finally
        {
            if (app!=null && !app.HasExited)
            {
                if (originalNumLock.HasValue && (GetForegroundWindow()==trainer || GetForegroundWindow()==focusProbe))
                {
                    try { FocusMixedNumLockProbe(); SetProbeNumLock(originalNumLock.Value); Focus(); }
                    catch(Exception cleanup) { Console.Error.WriteLine("Num Lock restore: " + cleanup.Message); }
                }
                if (previous!=IntPtr.Zero) SendMessage(trainer,0x50,IntPtr.Zero,previous);
                try { RequestClose(); Until(delegate { return ExitDialog()!=null; }, "close confirmation",3000); InvokeDialog("LabExitSave"); app.WaitForExit(4000); }
                catch(Exception cleanup) { Console.Error.WriteLine(cleanup.Message); }
                if (!app.HasExited) { app.Kill(); app.WaitForExit(4000); }
            }
            if (focusProbe != IntPtr.Zero) DestroyWindow(focusProbe);
        }
    }

    private static void CheckLegacyTypingChords(uint thread)
    {
        MixedChoose("WordsDigitsHotkeys");
        CheckWindowsLayoutChord(thread);
        Check(Visible("TypingKeyboard"), "Fresh Windows typing lessons show the physical keyboard");
        Key("F4");
        Until(delegate { return !Visible("TypingKeyboard"); }, "keyboard aid hidden explicitly");
        Key("F4");
        Until(delegate { return Visible("TypingKeyboard"); }, "keyboard aid enabled explicitly");
        var combinations = new HashSet<string>();
        for (int i=0; i<65 && combinations.Count<4; i++)
        {
            string atom = MixedAtom(), layout = MixedLayoutTitle();
            Check(layout=="RU" || layout=="EN", "visible exercise layout in the header");
            bool newPair = combinations.Add((atom[0]=='⟦' ? "command/" : "text/")+layout);
            if (newPair && atom[0]=='⟦') MixedLandmark("wpf-10-mixed-chord-"+layout);
            if (newPair && atom[0]!='⟦' && layout=="RU")
            {
                // The very first character after the accepted physical shortcut.
                // Wrong language must not pass just because the scan position fits.
                int before = MixedCount();
                MixedLayout(thread, false);
                MixedGlyph(atom[0], true);
                Check(MixedCount()==before && MixedAtom()==atom,
                    "wrong-layout glyph after chord does not advance the Russian exercise");
                WaitForTypingRecovery();
                MixedStep(thread, atom, layout);
                Check(MixedCount()==before+1, "first composed Russian character after chord is accepted once");
                MixedLandmark("wpf-11-mixed-russian");
            }
            else MixedStep(thread, atom, layout);
        }
        Check(combinations.Count==4, "Cyrillic and Latin compositions, digits and chords alternate without skipping the next unit");

        MixedChoose("Hotkeys");
        bool ruV=false, enV=false, f2=false;
        for (int i=0; i<14; i++)
        {
            string atom = MixedAtom(), layout = MixedLayoutTitle();
            if (atom=="⟦Ctrl+V⟧")
            {
                // Deliberately use opposite OS layout for the EN target; the
                // trainer must retain the exercise alphabet and the English chord.
                MixedLayout(thread, true);
                string caps = Find("TypingKeyboard").Current.HelpText;
                Check(caps.IndexOf("Ctrl",StringComparison.OrdinalIgnoreCase)>=0 &&
                    (layout=="RU" ? caps.IndexOf("м (V)",StringComparison.OrdinalIgnoreCase)>=0 :
                     caps.EndsWith(" + v",StringComparison.OrdinalIgnoreCase)),
                    "English chord and corresponding highlighted physical key on " + layout + ": " + caps);
                int before=MixedCount();
                Chord("LCtrl+V");
                Check(MixedCount() == before && MixedAtom() == "⟦Ctrl+V⟧", "one-handed Ctrl+V must not advance");
                Chord("RCtrl+B");
                Check(MixedCount()==before && MixedAtom()=="⟦Ctrl+V⟧", "RCtrl+B / И is not V / М");
                if(layout=="RU" && !ruV) MixedLandmark("wpf-12-ru-ctrl-v-not-b");
                Chord("RCtrl+V");
                Until(delegate { return MixedCount()==before+1; }, "physical right Ctrl+V on Russian HKL");
                ruV |= layout=="RU"; enV |= layout=="EN";
            }
            else { f2 |= atom=="⟦F2⟧"; MixedStep(thread, atom, layout); }
        }
        Check(ruV && enV && f2, "Ctrl+V is displayed/accepted in both exercise layouts; physical F2 also works");

        MixedLayout(thread, false);
        foreach (var pair in new[] { new[] {"LAlt+Right", "RAlt+Right"}, new[] {"RAlt+D", "LAlt+D"} })
        {
            string atom = "⟦" + pair[0] + "⟧";
            Check(MixedAtom() == atom, "default course includes explicit " + pair[0]);
            int before = MixedCount();
            Chord(pair[1]);
            Check(MixedCount() == before && MixedAtom() == atom, "opposite-side Alt cannot score " + pair[0]);
            MixedStep(thread, atom, MixedLayoutTitle());
        }
        var everyday = new HashSet<string>(StringComparer.Ordinal);
        for (int i=0; i<11; i++)
        {
            string atom = MixedAtom();
            everyday.Add(atom.Trim('⟦','⟧'));
            MixedStep(thread, atom, MixedLayoutTitle());
        }
        Check(everyday.SetEquals(new[] {"Ctrl+F","Ctrl+Y","Ctrl+T","Ctrl+W","Ctrl+Shift+T",
            "Ctrl+Left","Ctrl+Right","Ctrl+Backspace","Ctrl+Delete","Shift+Home","Shift+End"}),
            "ordinary Hotkeys card delivers the 11 everyday extensions");
        foreach (string alt in new[] {"Alt+Home", "Alt+Right"})
        {
            Check(MixedAtom() == "⟦" + alt + "⟧", "ordinary Hotkeys includes " + alt);
            MixedStep(thread, MixedAtom(), MixedLayoutTitle());
        }
    }

    private static void CheckLegacyTypingSystemChords(uint thread)
    {
        MixedChoose("SystemHotkeys");
        MixedLandmark("wpf-system-typing-start");
        var captured = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 11; i++)
        {
            string atom = MixedAtom();
            Check(atom.StartsWith("⟦", StringComparison.Ordinal), "system mode has only physical chords");
            captured.Add(atom.Trim('⟦', '⟧'));
            if (atom == "⟦Win+Alt+1⟧")
            {
                int before = MixedCount();
                Chord("Alt+1"); Chord("Super+1"); Wait(100);
                Check(MixedCount() == before && GetForegroundWindow() == trainer,
                    "partial taskbar gestures neither score nor leave the protected foreground");
            }
            MixedStep(thread, atom, MixedLayoutTitle());
            Check(GetForegroundWindow() == trainer, "system gesture remains inside the trainer: " + atom);
        }
        Check(captured.Contains("Win+E") && captured.Contains("Win+Alt+1") && captured.Contains("Win+I") && captured.Contains("Alt+Tab") && !captured.Contains("Win+H"),
            "native Windows typing recognizes Win+E and Alt+Tab and does not assign speech hotkey");
        int beforeFocus = MixedCount();
        FocusMixedNumLockProbe();
        Until(MixedPaused, "system Typing pauses when the owned probe gets focus");
        Focus();
        Check(MixedPaused() && MixedCount() == beforeFocus, "system Typing does not auto-resume after focus loss");
        Key("F8");
        Until(delegate { return !MixedPaused(); }, "explicit F8 resumes system Typing");
        MixedStep(thread, MixedAtom(), MixedLayoutTitle());
        MixedLandmark("wpf-system-typing-credited");
        while (MixedCount() < 43) MixedStep(thread, MixedAtom(), MixedLayoutTitle());
        string finalSystem = MixedAtom().Trim('⟦', '⟧').Replace("Win+", "Super+");
        Chord(finalSystem);
        Until(delegate { return Visible("TypingStartReview"); }, "system errors offer a corrective exercise");
        Invoke("TypingStartReview");
        Until(delegate { return Visible("TypingCount"); }, "captured correction opened");
        Check(MixedCount() == 0 && MixedAtom() == "⟦Win+Alt+1⟧", "only the missed gesture is in the generated exercise");
        MixedStep(thread, MixedAtom(), MixedLayoutTitle());
        FocusMixedNumLockProbe(); Until(MixedPaused, "captured correction pauses when focus leaves");
        Focus(); Key("F8"); Until(delegate { return !MixedPaused(); }, "correction reacquires capture on resume");
        MixedStep(thread, MixedAtom(), MixedLayoutTitle());
        Check(MixedCount() == 2 && GetForegroundWindow() == trainer, "capture does not leak taskbar action");
        Key("F10");
        Until(delegate { return Visible("TypingChoose"); }, "captured corrective exercise can be suspended");
    }
}
internal static class MixedMain
{
    [STAThread] private static int Main(string[] args)
    {
        if(args.Length!=2) return 2;
        return LiveUiSmoke.RunTypingMixed(Path.GetFullPath(args[0]), Path.GetFullPath(args[1]));
    }
}
