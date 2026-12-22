// Read the public WPF catalog on a disposable hosted Windows desktop. No test
// fixtures in the engine. "input" means a measured advance, not a finished course.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

internal static partial class LiveUiSmoke
{
    private static uint walkThread;
    private static string walkLog;
    private static int walkFailed;
    private static readonly List<string> walkCases = new List<string>();
    private static readonly HashSet<string> walkDeclared = new HashSet<string>(StringComparer.Ordinal);
    private static HashSet<string> walkOnly;

    // Explicit diagnostic list, never inferred from today's results. The alias
    // is the exact set of open-only routes from run 51023257826. No key strokes
    // are parsed from this environment value.
    private static HashSet<string> WalkFilter()
    {
        string raw = Environment.GetEnvironmentVariable("NABIRASHKA_WALK_ONLY");
        if (string.IsNullOrEmpty(raw)) return null;
        var selected = new HashSet<string>(StringComparer.Ordinal);
        foreach (string token in raw.Split(',').Select(value => value.Trim()))
        {
            if (token == "@open39")
            {
                foreach (string preset in new[] { "vscode", "desktop", "terminal", "taskbar", "navigation" })
                    selected.Add("ShortcutPresetStart-" + preset);
                foreach (string command in new[] {
                    "code-sidebar", "chord-alt-j", "window-down", "window-left", "window-right", "window-layout",
                    "window-switch", "super-left", "layout-forward", "layout-back", "ctrl-right", "ctrl-left",
                    "shift-left", "shift-right", "alt-left", "alt-right", "modifiers-pair", "window-close",
                    "window-max", "window-full", "terminal-open", "screenshot", "screenshot-copy", "reboot" })
                    selected.Add("ShortcutTrain-" + command);
                foreach (char digit in "1234567890") selected.Add("ShortcutTrain-dock-" + digit);
            }
            else if (Regex.IsMatch(token, @"^[A-Za-z0-9:/-]+$")) selected.Add(token);
            else throw new ArgumentException("Expected a comma-separated list of exact catalog routes");
        }
        return selected;
    }

    private static void WalkRecord(string route, string stage, string detail)
    {
        string line = route + "\t" + stage + "\t" + Regex.Replace(detail, @"[\r\n\t]+", " ");
        File.AppendAllText(walkLog, line + Environment.NewLine, Encoding.UTF8);
        Console.WriteLine("WALK " + line);
    }

    private static void WalkSummary()
    {
        var events = File.ReadAllLines(walkLog).Skip(1).Select(line => line.Split('\t')).ToArray();
        var counts = events.GroupBy(row => row[1]).Select(g => g.Key + "=" + g.Select(r => r[0]).Distinct().Count()).ToList();
        counts.Insert(0, "attempted=" + walkCases.Count);
        if (walkOnly != null)
        {
            counts.Insert(0, "scope=diagnostic");
            counts.Add("selected=" + walkOnly.Count);
            counts.Add("not-attempted=" + string.Join(",", walkOnly.Except(walkCases).ToArray()));
        }
        File.WriteAllLines(Path.Combine(evidenceDirectory, "coverage.txt"), counts.ToArray());
        Console.WriteLine("CATALOG " + string.Join(" ", counts));
    }

    private static void WalkCase(string route, Action run)
    {
        if (!walkDeclared.Add(route)) throw new InvalidOperationException("Duplicate catalog route " + route);
        if (walkOnly != null && !walkOnly.Contains(route)) return;
        if (walkCases.Contains(route)) throw new InvalidOperationException("Duplicate route " + route);
        walkCases.Add(route);
        WalkRecord(route, "start", "PID " + app.Id);
        try
        {
            run();
            Check(GetForegroundWindow() == trainer && !app.HasExited, "foreground after " + route);
            WalkRecord(route, "returned", "catalog");
        }
        catch (Exception error)
        {
            ++walkFailed;
            WalkRecord(route, "failed", error.ToString());
            if (app.HasExited || GetForegroundWindow() != trainer) throw;
            if (walkFailed <= 8) CaptureReferenceFrame("catalog-failure-" + walkFailed);
            if (walkFailed >= 8) throw;
            // Do not retry a failed input. Return via the application's own
            // pause menu, and continue only from a known catalog surface.
            if (Exists("TypingChoose")) Invoke("TypingChoose");
            else if (Exists("ShortcutChoose")) Invoke("ShortcutChoose");
            else
            {
                if (!Visible("PracticePauseBack") && Visible("PracticePause")) Invoke("PracticePause");
                if (Visible("PracticePauseBack")) Invoke("PracticePauseBack");
            }
            Until(delegate { return Exists("TypingCatalog-lessons") || Exists("ShortcutGroups"); }, "recover menu");
        }
        finally { WalkSummary(); }
    }

    private static void WalkLayout(bool russian)
    {
        int language = russian ? 0x419 : 0x409;
        if (NativeLanguage(walkThread) != language)
            SetNativeLessonLayout(walkThread, russian ? "00000419" : "00000409", language);
    }

    // Offscreen can be false even when a ScrollViewer clips the entire row.
    private static bool WalkInView(AutomationElement node, System.Windows.Rect viewport)
    {
        var box = node.Current.BoundingRectangle;
        return !node.Current.IsOffscreen && !box.IsEmpty && box.Width > 0 && box.Height > 0 &&
            box.Top >= viewport.Top - 1 && box.Bottom <= viewport.Bottom + 1 &&
            box.Left >= viewport.Left - 1 && box.Right <= viewport.Right + 1;
    }

    private static void WalkReveal(string id)
    {
        Until(delegate { return Exists(id); }, "public control " + id);
        var node = Find(id);
        var outer = window.Current.BoundingRectangle;
        double header = 53 * GetDpiForWindow(trainer) / 96.0;
        var viewport = new System.Windows.Rect(outer.Left, outer.Top + header, outer.Width, outer.Height - header);
        if (!WalkInView(node, viewport))
        {
            node.SetFocus();
            Wait(130);
            node = Find(id);
        }
        if (!WalkInView(node, viewport))
        {
            var host = window.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.IsScrollPatternAvailableProperty, true))
                .Cast<AutomationElement>().Where(element => element.Current.ProcessId == app.Id &&
                    ((ScrollPattern)element.GetCurrentPattern(ScrollPattern.Pattern)).Current.VerticallyScrollable)
                .OrderByDescending(element => element.Current.BoundingRectangle.Height).FirstOrDefault();
            if (host != null)
            {
                viewport = System.Windows.Rect.Intersect(outer, host.Current.BoundingRectangle);
                var scroll = (ScrollPattern)host.GetCurrentPattern(ScrollPattern.Pattern);
                for (int pass = 0; pass < 5 && !WalkInView(node, viewport); pass++)
                {
                    var box = node.Current.BoundingRectangle;
                    double view = scroll.Current.VerticalViewSize;
                    if (view <= 0 || view >= 100 || box.IsEmpty || viewport.IsEmpty) break;
                    double extent = viewport.Height * (100 / view - 1);
                    double delta = (box.Top + box.Bottom - viewport.Top - viewport.Bottom) / 2;
                    double target = Math.Max(0, Math.Min(100, scroll.Current.VerticalScrollPercent + 100 * delta / extent));
                    scroll.SetScrollPercent(ScrollPattern.NoScroll, target);
                    Wait(130);
                    node = Find(id);
                }
            }
        }
        Check(node.Current.IsEnabled && WalkInView(node, viewport),
            "visible and enabled " + id + " bounds=" + node.Current.BoundingRectangle + " viewport=" + viewport);
    }

    private static void WalkClick(string id)
    {
        WalkReveal(id);
        Invoke(id);
    }

    private static int WalkPosition(string counter)
    {
        var number = Regex.Match(Name(counter), @"\d+");
        if (!number.Success) throw new InvalidOperationException("Missing position in " + Name(counter));
        return int.Parse(number.Value, CultureInfo.InvariantCulture);
    }

    // Map characters to physical US / ЙЦУКЕН positions. Both layouts have
    // punctuation whose scancode differs; Unicode injection would hide bugs.
    private static string WalkKey(char glyph, bool russian)
    {
        if (glyph == ' ') return "Space";
        if (glyph == '↵' || glyph == '\n') return "Enter";
        if (glyph == '⇥' || glyph == '\t') return "Tab";
        const string us = "`1234567890-=qwertyuiop[]\\asdfghjkl;'zxcvbnm,./";
        string lower = russian ? "ё1234567890-=йцукенгшщзхъ\\фывапролджэячсмитьбю." : us;
        string upper = russian ? "Ё!\"№;%:?*()_+ЙЦУКЕНГШЩЗХЪ/ФЫВАПРОЛДЖЭЯЧСМИТЬБЮ," :
            "~!@#$%^&*()_+QWERTYUIOP{}|ASDFGHJKL:\"ZXCVBNM<>?";
        int index = lower.IndexOf(glyph);
        bool shifted = index < 0;
        if (shifted) index = upper.IndexOf(glyph);
        if (index < 0) throw new InvalidOperationException("No physical mapping: U+" + ((int)glyph).ToString("X4"));
        char key = char.ToUpperInvariant(us[index]);
        string hand = "`12345QWERTASDFGZXCVB".IndexOf(key) >= 0 ? "RShift+" : "LShift+";
        return (shifted ? hand : "") + key;
    }

    private static void WalkTypingInput(string route, bool code, bool russian, int index)
    {
        string cue = Name("TypingLayoutCue");
        bool ru = cue.EndsWith("RU") || (!cue.EndsWith("EN") && russian);
        WalkLayout(ru);
        string target = Name(code ? "CodePracticeTape" : "TypingTape");
        char glyph = !code ? target[0] : target.EndsWith("Пробел") ? ' ' :
            target.EndsWith("Enter") ? '\n' : target[target.Length - 1];
        string key = WalkKey(glyph, ru);
        int before = WalkPosition("TypingCount");
        Chord(key);
        Until(delegate { return WalkPosition("TypingCount") == before + 1; },
            route + " accepts " + key + " for U+" + ((int)glyph).ToString("X4"), 3500);
        Check(!Visible("PracticePauseTitle") && !Visible("TypingRecoveryCountdown") &&
            (code || Find("TypingTape").Current.ItemStatus == ""), "no hidden correction for " + key);
        WalkRecord(route, index == 0 ? "input" : "extra-input",
            (ru ? "RU " : "EN ") + key + " U+" + ((int)glyph).ToString("X4") + " " + Name("TypingCount"));
    }

    private static Stroke[] WalkStroke(string chord)
    {
        var parts = Parse(chord);
        return parts.Select(k => k.Down()).Concat(parts.Reverse().Select(k => k.Up())).ToArray();
    }

    private static string WalkVisibleText(bool code)
    {
        if (!code)
        {
            // FocusTape UIA separates the current character from the next
            // 90 with a single extra space. Preserve actual spaces on both sides.
            string text = Name("TypingTape");
            if (text.Length < 2 || text[1] != ' ') throw new InvalidOperationException("Broken typing ribbon");
            return text.Remove(1, 1);
        }
        var frame = Find("CodePracticeTape").Current;
        Match column = Regex.Match(frame.ItemStatus, @"столбец (\d+)");
        if (!column.Success) throw new InvalidOperationException("Missing code caret " + frame.ItemStatus);
        string line = frame.HelpText.Split('\n')[0].TrimEnd('\r');
        int offset = int.Parse(column.Groups[1].Value, CultureInfo.InvariantCulture) - 1;
        string remaining = line.Substring(offset) + "\n";
        // Re-read after Enter: assistance may insert indentation. Type closing
        // delimiters explicitly, never accept guesses or insert clipboard text.
        return remaining;
    }

    private static string walkSwitch;

    private static void WalkRound(string route, string mode, bool coding, bool exam)
    {
        bool assisted = mode == "CodeAssist";
        bool bilingual = mode == "Bilingual" && route.StartsWith("TypingRow-");
        int total = int.Parse(Name("TypingCount").Split('/')[1], CultureInfo.InvariantCulture);
        int position = WalkPosition("TypingCount");
        int manual = position;
        int changes = 0;
        var timer = Stopwatch.StartNew();
        var observed = new HashSet<char>();
        while (position < total)
        {
            if (timer.Elapsed.TotalSeconds > 120)
                throw new TimeoutException(route + " progress " + position + "/" + total);
            string visible = WalkVisibleText(coding);
            string cue = Name("TypingLayoutCue");
            bool ru = cue.EndsWith("RU") || (!cue.EndsWith("EN") && NativeLanguage(walkThread) == 0x419);
            bool sw = bilingual && changes < 2 && NativeLanguage(walkThread) != (ru ? 0x419 : 0x409);
            if (sw && walkSwitch != null)
            {
                string same = Name("TypingCount");
                Chord(walkSwitch);
                Until(delegate { return NativeLanguage(walkThread) == (ru ? 0x419 : 0x409) &&
                    Name("TypingLayoutCue") == "Печатайте в раскладке " + (ru ? "RU" : "EN"); }, "OS changed language and cue");
                Check(GetForegroundWindow() == trainer && !Visible("PracticePauseTitle") && Name("TypingCount") == same,
                    "switch does not type a space, lose focus or pause");
            }
            else WalkLayout(ru);
            var burst = new List<Stroke>();
            int size = 0;
            foreach (char glyph in visible.Take(Math.Min(sw ? 1 : 40, total - position)))
            {
                string key;
                try { key = WalkKey(glyph, ru); }
                catch (InvalidOperationException)
                {
                    if (size == 0) throw;
                    break; // new alphabet: wait for the next visible cue
                }
                if (glyph == '.' || glyph == ':' || char.IsDigit(glyph)) observed.Add(glyph);
                burst.AddRange(WalkStroke(key));
                size++;
            }
            if (size == 0) throw new InvalidOperationException("Empty typing batch " + route);
            int next = position + size;
            Send(burst.ToArray());
            manual += size;
            if (next == total)
            {
                Until(delegate { return Exists("PracticeResult") && Exists("TypingChoose"); }, "automatic result " + route, 15000);
                position = next;
                break;
            }
            Until(delegate { return WalkPosition("TypingCount") >= next; },
                route + " HKL=" + NativeLanguage(walkThread).ToString("X4") + " advance " + position + " -> " + next, 8000);
            position = WalkPosition("TypingCount");
            if (position != next && !(assisted && visible[size - 1] == '\n' && position > next && position < total))
                throw new InvalidOperationException("Unexpected cursor " + position + " expected " + next);
            if (sw)
            {
                changes++;
                Check(char.IsLetter(visible[0]) && ru == (changes == 2) && NativeLanguage(walkThread) == (ru ? 0x419 : 0x409),
                    "RU to EN to RU transition " + changes);
                WalkRecord(route, walkSwitch == null ? "hkl-input" : "os-switch-input",
                    (walkSwitch ?? "WM_INPUTLANGCHANGEREQUEST") + " " + (ru ? "RU" : "EN") +
                    " glyph=" + visible[0] + " " + WalkKey(visible[0], ru) + " accepted at " + position);
                CaptureReferenceFrame("catalog-switch-" + changes);
            }
        }
        if (bilingual) Check(changes == 2, "two accepted language changes in the running exercise");
        string summary = Find("PracticeResult").Current.HelpText;
        Check(summary == "Знаки " + manual + ". Ошибки 0." &&
              Name("PracticeResult") == (exam ? "Экзамен сдан" : "Результат"),
              "exact accepted input " + route + " expected=" + manual + " actual=" + summary);
        WalkRecord(route, "completed", Name("PracticeResult") + " " + summary +
            " total=" + total + " signs=" + new string(observed.OrderBy(c => c).ToArray()) +
            " seconds=" + timer.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture));
        if (mode == "lesson:stamina-ru-17" || mode == "exam:en-numbers" || mode == "Bilingual")
            CaptureReferenceFrame("completed-" + mode.Replace(":", "-"));
        Invoke("TypingChoose");
    }

    private static void WalkSwitches(string route)
    {
        int before = WalkPosition("TypingCount");
        foreach (string gesture in new[] { "LSuper+Space", "LAlt+LShift" })
        {
            WalkLayout(true);
            int prior = NativeLanguage(walkThread);
            Chord(gesture);
            Wait(900);
            int after = NativeLanguage(walkThread);
            string detail = gesture + " HKL " + prior.ToString("X4") + " -> " + after.ToString("X4");
            Check(GetForegroundWindow() == trainer && !Visible("PracticePauseTitle") &&
                WalkPosition("TypingCount") == before, "layout shortcut does not enter a character or pause: " + detail);
            if (prior == after)
            {
                FocusProbeWindow();
                Until(delegate { return Visible("PracticePauseTitle"); }, "focus switch pauses typing");
                uint owner;
                uint thread = GetWindowThreadProcessId(focusProbe, out owner);
                Check(owner == Process.GetCurrentProcess().Id, "owned HKL comparison probe");
                int baseline = NativeLanguage(thread);
                SendTo(focusProbe, WalkStroke(gesture));
                Wait(950);
                int observed = NativeLanguage(thread);
                Focus();
                Key("Space");
                Until(delegate { return !Visible("PracticePauseTitle"); }, "explicit resume after HKL probe");
                Check(observed == baseline, "gesture works in reference window but not in typing: " + gesture);
                WalkRecord(route + "/" + gesture, "unconfirmed", detail + ", no change in owned reference window either");
            }
            else
            {
                Check(after == 0x409, "expected English after " + detail);
                if (walkSwitch == null) walkSwitch = gesture;
                WalkRecord(route + "/" + gesture, "os-switch", detail);
            }
            Check(WalkPosition("TypingCount") == before, "switch leaves position unchanged");
            WalkLayout(true);
        }
    }

    private static void WalkTyping(string mode, bool ru, bool alternate, int level = -1)
    {
        bool exam = mode.StartsWith("exam:");
        bool coding = new[] { "Project", "CodeAssist", "CodeMixed", "GitBasics", "GitAdvanced" }.Contains(mode);
        string control = (exam ? "TypingExam-" : alternate ? "TypingTrueType-" : "TypingRow-") + mode;
        string route = control + (level < 0 ? "" : "/level-" + level);
        WalkCase(route, delegate
        {
            WalkLayout(ru);
            if (level >= 0)
            {
                WalkReveal("PythonDifficulty-" + mode);
                Select("PythonDifficulty-" + mode, level);
                if (mode == "CodeAssist")
                {
                    WalkReveal("TypingCodeLibrary");
                    Select("TypingCodeLibrary", level);
                }
            }
            WalkClick(control);
            Until(delegate { return Visible("TypingCount") && Visible(coding ? "CodePracticeTape" : "TypingTape"); },
                  "start " + control, 12000);
            string heading = Name("TypingLayoutLabel");
            WalkRecord(route, "opened", heading);
            Check(!string.IsNullOrWhiteSpace(heading) && heading.Contains("True Type") == alternate &&
                  WalkPosition("TypingCount") == 0, "correct mode and initial position " + control);
            if (level >= 0)
            {
                Check(heading.Contains(new[] { "Базовый", "Средний", "Сложный" }[level]), "Python level");
                if (mode == "CodeAssist" && level > 0)
                    Check(heading.Contains(level == 1 ? "NumPy" : "Matplotlib"), "selected library");
            }
            if (mode == "Bilingual" && !alternate) WalkSwitches(route);
            WalkTypingInput(route, coding, ru, 0);
            if (mode == "Bilingual" && !alternate)
                Check(ru && NativeLanguage(walkThread) == 0x419, "first bilingual character entered with RU active");
            if (mode == "lesson:stamina-en-25" || mode == "lesson:stamina-ru-17" || mode == "GitBasics" ||
                mode == "Bilingual" || mode == "exam:en-numbers" || mode == "CodeAssist" && level == 2)
                CaptureReferenceFrame("walk-" + route.Replace(":", "-").Replace("/", "-"));
            WalkRound(route, mode, coding, exam);
            Until(delegate { return Exists(control) && !Exists("TypingCount"); }, "typing catalog return " + mode, 12000);
        });
    }

    private static void WalkTypingGroup(bool alternate)
    {
        Chord("Alt+2");
        WalkClick("TypingCatalog-lessons");
        foreach (bool ru in new[] { true, false })
        {
            WalkClick(ru ? "TypingCatalog-RU" : "TypingCatalog-EN");
            for (int i = ru ? 1 : 25; i <= (ru ? 24 : 52); i++)
                WalkTyping("lesson:stamina-" + (ru ? "ru-" : "en-") + i, ru, alternate);
            WalkTyping("lesson:number-phrases-" + (ru ? "ru" : "en"), ru, alternate);
            if (!ru)
                for (int i = 1; i <= 3; i++) WalkTyping("lesson:python-symbols-" + i, false, alternate);
        }
        WalkClick("TypingCatalog-free");
        foreach (bool ru in new[] { true, false })
        {
            WalkClick(ru ? "TypingPractice-RU" : "TypingPractice-EN");
            foreach (string kind in new[] { "words", "sentences", "marks", "longwords" })
                WalkTyping("lesson:reading-" + (ru ? "ru-" : "en-") + kind, ru, alternate);
        }
        foreach (string mode in new[] { "Project", "CodeAssist", "CodeMixed", "GitBasics", "GitAdvanced",
                                        "Bilingual", "BilingualDigits", "BilingualSymbols" })
            if (mode != "CodeAssist" || !alternate) WalkTyping(mode, mode == "Bilingual" && !alternate, alternate);
        if (alternate)
        {
            Check(!Exists("TypingTrueType-CodeAssist"), "completion is separate from True Type");
            foreach (string id in new[] { "Project", "CodeAssist", "CodeMixed" })
                for (int i = 0; i < 3; i++) WalkTyping(id, false, false, i);
            return;
        }
        WalkClick("TypingCatalog-exams");
        foreach (bool ru in new[] { true, false })
        {
            WalkClick(ru ? "TypingCatalog-RU" : "TypingCatalog-EN");
            foreach (string stage in new[] { "letters", "words", "punctuation", "numbers", "symbols", "short-120", "caps-120" })
                WalkTyping("exam:" + (ru ? "ru-" : "en-") + stage, ru, false);
        }
    }

    private static void WalkInterruptedCopy(string route)
    {
        var ctrl = Parse("RCtrl").Single();
        bool held = true;
        try
        {
            Send(new[] { ctrl.Down() });
            FocusProbeWindow();
            Until(delegate { return Visible("PracticePauseTitle"); }, "focus loss while holding Ctrl pauses copy");
            SendTo(focusProbe, new[] { ctrl.Up() });
            held = false;
            Focus();
            Check(Visible("PracticePauseTitle") && WalkPosition("ShortcutCount") == 0, "pause retained on return");
            Key("Space");
            Until(delegate { return !Visible("PracticePauseTitle"); }, "resume interrupted copy");
            Key("C");
            Check(WalkPosition("ShortcutCount") == 0, "C alone does not complete a stale Ctrl+C");
            Chord("RCtrl+C");
            Until(delegate { return WalkPosition("ShortcutCount") == 1; }, "fresh Ctrl+C works after focus loss");
            WalkRecord(route, "input", "Ctrl down, focus loss, release away, return, C rejected, Ctrl+C accepted");
            CaptureReferenceFrame("catalog-resumed-copy");
        }
        finally
        {
            if (held)
            {
                if (GetForegroundWindow() == focusProbe && focusProbe != IntPtr.Zero)
                    SendTo(focusProbe, new[] { ctrl.Up() });
                else if (GetForegroundWindow() == trainer) Send(new[] { ctrl.Up() });
            }
        }
    }

    // Only hardcoded gestures in the matching training exercise of the
    // foreground EXE in the disposable guest. No action in another window.
    private static readonly Dictionary<string, string> WalkGestures = new Dictionary<string, string> {
        { "ctrl-left", "LCtrl" }, { "ctrl-right", "RCtrl" },
        { "shift-left", "LShift" }, { "shift-right", "RShift" },
        { "super-left", "LSuper" }, { "window-left", "LSuper+Left" }, { "window-right", "LSuper+Right" },
        { "window-switch", "RAlt+Tab" }, { "window-close", "RAlt+F4" }, { "window-layout", "LSuper+Space" },
        { "window-max", "LSuper+Up" }, { "window-down", "LSuper+Down" },
        { "screenshot", "Print" }, { "screenshot-copy", "Print RCtrl+C" },
        { "reboot", "training-console" },
        { "alt-left", "LAlt" }, { "alt-right", "RAlt" }, { "window-full", "F11" },
        { "edit-paste", "RCtrl+V" }, { "edit-cut", "RCtrl+X" }, { "edit-undo", "RCtrl+Z" },
        { "code-new", "LCtrl+N" }, { "code-open", "LCtrl+O" }, { "code-quick-open", "LCtrl+P" },
        { "code-palette", "LCtrl+LShift+P" }, { "code-help", "F1" }, { "code-rename", "F2" },
        { "code-find-next", "F3" }, { "code-chord", "LCtrl+K" }, { "code-open-folder", "LCtrl+K LCtrl+O" },
        { "code-sidebar", "RCtrl+RAlt+B" }, { "terminal-open", "RCtrl+RAlt+T" },
        { "modifiers-pair", "RCtrl+LShift" }, { "chord-alt-j", "LCtrl+LAlt+J" },
        { "code-panel", "LCtrl+J" }, { "code-symbol", "RCtrl+T" },
        { "tab-new", "RCtrl+T" }, { "tab-close", "RCtrl+W" }, { "tab-next", "RCtrl+Tab" },
        { "tab-prev", "RCtrl+RShift+Tab" }, { "tab-cycle", "RCtrl+T RCtrl+RShift+Tab" },
        { "browser-address", "LCtrl+L" }, { "browser-restore-tab", "RCtrl+RShift+T" },
        { "browser-find", "RCtrl+F" }, { "browser-reload", "RCtrl+R" },
        { "terminal-right-copy", "RCtrl+RShift+C" }, { "terminal-right-paste", "RCtrl+RShift+V" },
        { "terminal-right-cut", "RCtrl+RShift+X" }, { "terminal-copy", "RCtrl+RShift+C" },
        { "terminal-paste", "RCtrl+RShift+V" }, { "terminal-cut", "RCtrl+RShift+X" },
        { "terminal-transfer", "RCtrl+RShift+X RCtrl+RShift+V" },
        { "key-up", "Up" }, { "key-left", "Left" }, { "key-right", "Right" }, { "key-down", "Down" },
        { "key-space", "Space" }, { "key-j", "J" }, { "key-t", "T" }
    };

    private static readonly Dictionary<string, string> WalkBrowser = new Dictionary<string, string> {
        { "Открыть вкладку", "tab-new" }, { "Следующая вкладка", "tab-next" },
        { "Предыдущая вкладка", "tab-prev" }, { "Закрыть вкладку", "tab-close" },
        { "Открыть вкладку и вернуться", "tab-cycle" }, { "Восстановить закрытую вкладку", "browser-restore-tab" },
        { "Выделить адрес страницы", "browser-address" }, { "Открыть поиск на странице", "browser-find" },
        { "Обновить страницу", "browser-reload" }
    };

    // Only known non-system gestures. A randomized preset can reach a real
    // desktop shortcut on any step; never synthesize it, skip it or reshuffle.
    private static readonly Dictionary<string, string> WalkPresetPrompts = new Dictionary<string, string> {
        { "Переключить правую боковую панель", "code-sidebar" },
        { "Открыть учебный терминал", "terminal-open" },
        { "Отработать сочетание с J", "chord-alt-j" },
        { "Создать новую вкладку с файлом", "code-new" }, { "Открыть файл с диска", "code-open" },
        { "Быстро перейти к файлу", "code-quick-open" }, { "Открыть палитру команд", "code-palette" },
        { "Открыть палитру клавишей F1", "code-help" }, { "Переименовать символ", "code-rename" },
        { "Найти следующее совпадение в тексте", "code-find-next" }, { "Начать двухшаговую команду", "code-chord" },
        { "Открыть папку проекта", "code-open-folder" }, { "Показать или скрыть нижнюю панель", "code-panel" },
        { "Перейти к символу в проекте", "code-symbol" }, { "Полноэкранный режим", "window-full" },
        { "Скопировать из терминала", "terminal-copy" }, { "Вставить в терминал", "terminal-paste" },
        { "Вырезать выделение", "terminal-cut" }, { "Перенести строку", "terminal-transfer" },
        { "Скопировать правым Ctrl", "terminal-right-copy" }, { "Вставить правым Ctrl", "terminal-right-paste" },
        { "Вырезать правым Ctrl", "terminal-right-cut" }, { "Стрелка вверх", "key-up" },
        { "Стрелка вниз", "key-down" }, { "Стрелка влево", "key-left" }, { "Стрелка вправо", "key-right" },
        { "Пробел", "key-space" }, { "Клавиша J", "key-j" }, { "Клавиша T", "key-t" }
    };

    private static string OwnedTrainingGesture()
    {
        Check(GetForegroundWindow()==trainer && Visible("ShortcutCount") && Visible("ShortcutTape")
            && !Visible("PracticePauseTitle") && window.Current.ProcessId==app.Id,"owned active training screen");
        string tape=Name("ShortcutTape").Trim();
        if(Regex.IsMatch(tape,@"^⊞ \+ [0-9]$"))return "LSuper+"+tape.Last();
        switch(tape)
        {
            case "⊞ + ←": return "LSuper+Left";
            case "⊞ + →": return "LSuper+Right";
            case "⊞ + ↑": return "LSuper+Up";
            case "⊞ + ↓": return "LSuper+Down";
            case "⊞ + Пробел": return "LSuper+Space";
            case "⊞": return "LSuper";
            case "Пр. Alt + Tab": return "RAlt+Tab";
            case "Пр. Alt + Fn + F4": return "RAlt+F4";
            case "Fn + F11": return "F11";
            case "F11 / PrtSc": return "Print";
            case "F11 / PrtSc  → Ctrl + C": return "Print RCtrl+C";
            case "reboot": return "training-console";
            default: throw new Exception("Unsupported trainer gesture "+tape);
        }
    }

    private static string WalkPresetGesture(string id)
    {
        if(id=="desktop" || id=="taskbar") return OwnedTrainingGesture();
        if (id == "browser") return WalkGestures[WalkBrowser[Name("ShortcutInstruction")]];
        string shown = CurrentOrdinaryShortcut();
        if (id == "editing" && new[] { "RCtrl+C", "RCtrl+V", "RCtrl+X", "RCtrl+Z" }.Contains(shown))
            return shown;
        if (id == "digits" && Regex.IsMatch(shown, "^[0-9]$")) return shown;
        if (id != "digits" && id != "editing")
        {
            string command;
            return WalkPresetPrompts.TryGetValue(Name("ShortcutInstruction"), out command) ? WalkGestures[command] : null;
        }
        throw new InvalidOperationException("Unexpected preset prompt " + id + " " + shown);
    }

    private static void WalkShortcutBack(string route, int position, string reason)
    {
        WalkRecord(route, position == 0 ? "open-only" : "partial",
            Name("ShortcutCount") + " " + reason + " | " + Name("ShortcutInstruction") + " | " + Name("ShortcutTape"));
        Key("Esc");
        Until(delegate { return Visible("PracticePauseBack"); }, "pause " + route);
        Invoke("PracticePauseBack");
        Until(delegate { return Exists(route) && !Exists("ShortcutCount"); }, "return " + route);
    }

    // The task compares the actual letters from the same physical key across
    // a system layout switch. Never request an HKL in place of the shortcut.
    private static bool WalkLanguageCommand(string route, int position)
    {
        int before = NativeLanguage(walkThread);
        Check((before == 0x409 || before == 0x419) && Name("ShortcutTape").StartsWith("A ") &&
            Name("ShortcutTape").Contains("⊞ + Пробел"), "physical A and Windows layout prompt");
        Key("A");
        Until(delegate { return Name("ShortcutTape").StartsWith("⊞ + Пробел") &&
            WalkPosition("ShortcutCount") == position; }, "first A registered before OS switch");
        Chord("LSuper+Space");
        Wait(850);
        int after = NativeLanguage(walkThread);
        Check(GetForegroundWindow() == trainer && !Visible("PracticePauseTitle") &&
            WalkPosition("ShortcutCount") == position, "language switch retains focus and progress");
        if (before == after && position == 0)
        {
            WalkRecord(route, "unconfirmed", "Win+Space did not change HKL " + before.ToString("X4"));
            WalkShortcutBack(route, position, "no OS language switch observed");
            return false;
        }
        Check(after == (before == 0x409 ? 0x419 : 0x409), "actual alternate HKL");
        Key("A");
        Until(delegate { return position == 9 ? Exists("ShortcutChoose") :
            WalkPosition("ShortcutCount") == position + 1; }, "opposite letter accepted after OS switch");
        WalkRecord(route, "os-switch-input", (before == 0x409 ? "a to ф" : "ф to a") +
            " accepted at " + (position + 1));
        if (position == 0) WalkRecord(route, "input", "A, Win+Space, A");
        return true;
    }

    private static void WalkShortcut(string id, bool preset, bool ru)
    {
        string route = (preset ? "ShortcutPresetStart-" : "ShortcutTrain-") + id;
        WalkCase(route, delegate
        {
            WalkReveal(route);
            string caption = Name(route);
            Invoke(route);
            Until(delegate { return Visible("ShortcutTape") && Visible("ShortcutCount"); }, "active " + route);
            string task = Name("ShortcutInstruction");
            WalkRecord(route, "opened", task + " | " + Name("ShortcutTape"));
            Check(!string.IsNullOrWhiteSpace(task) && (preset || caption.StartsWith(task + " · ")) &&
                WalkPosition("ShortcutCount") == 0, "correct command at zero " + route);
            string gesture = null;
            bool language = id == "layout-forward" || id == "layout-back";
            if (preset)
            {
                gesture = WalkPresetGesture(id);
            }
            else if (id == "edit-copy")
            {
                WalkInterruptedCopy(route);
                gesture = "RCtrl+C";
            }
            else if (id.StartsWith("symbol-"))
            {
                gesture = WalkKey((char)int.Parse(id.Split('-')[2], CultureInfo.InvariantCulture), ru);
                // In shortcut practice the default keyboard assigns D6 to the
                // left index finger, so both EN ^ and RU : need right Shift.
                if (gesture == "LShift+6") gesture = "RShift+6";
            }
            else if (id.StartsWith("digit-") || id.StartsWith("digits-"))
                gesture = string.Join(" ", id.Split('-')[1].Select(c => c.ToString()).ToArray());
            else if(Regex.IsMatch(id,@"^dock-[0-9]$")) gesture="LSuper+"+id.Last();
            else WalkGestures.TryGetValue(id, out gesture);
            if (gesture == null && !language)
            {
                WalkShortcutBack(route, 0, "not on the safe input list");
                return;
            }
            else
            {
                int limit = preset ? 100 : 10;
                int position = WalkPosition("ShortcutCount");
                while (position < limit)
                {
                    Check(Name("ShortcutCount") == position + "/" + limit, "shortcut series " + route + " at " + position);
                    if (language)
                    {
                        if (!WalkLanguageCommand(route, position)) return;
                        position++;
                        continue;
                    }
                    if (preset) gesture = WalkPresetGesture(id);
                    if (gesture == null)
                    {
                        WalkShortcutBack(route, position, "preset reached a command outside the safe input list");
                        return;
                    }
                    if (id.StartsWith("shift-") && position > 0)
                    {
                        // Break up isolated Shift taps with real pause/resume.
                        // Five successive taps can invoke Windows Sticky Keys.
                        Key("Esc");
                        Until(delegate { return Visible("PracticePauseTitle"); }, "pause isolated Shift exercise");
                        Key("Space");
                        Until(delegate { return !Visible("PracticePauseTitle"); }, "resume isolated Shift exercise");
                        Check(WalkPosition("ShortcutCount") == position, "pause preserved Shift position");
                    }
                    int size = 1;
                    Check(gesture==OwnedTrainingGesture(),"match visible trained gesture");
                    if(gesture=="training-console")
                    {
                        Check(id=="reboot" && Name("ShortcutInstruction")=="Ввести команду reboot","in-app simulation");
                        EnterCharacters("reboot");
                        Until(delegate{return window.FindFirst(TreeScope.Descendants,new PropertyCondition(
                            AutomationElement.NameProperty,"$ reboot"))!=null;},"virtual input echo");
                        Check(OwnedTrainingGesture()=="training-console","still in training");
                        Key("Enter");
                    }
                    else if(gesture=="Print RCtrl+C")
                    {
                        Key("Print");
                        Until(delegate{return Name("ShortcutTape").Contains("Ctrl") && !Name("ShortcutTape").Contains("PrtSc");},"second command");
                        Check(GetForegroundWindow()==trainer,"owned second step");
                        Chord(Name("ShortcutTape").Contains("Л.")?"LCtrl+C":"RCtrl+C");
                    }
                    else Chord(gesture);
                    Wait(260);
                    Check(GetForegroundWindow()==trainer && window.Current.ProcessId==app.Id,"retained trainer focus");
                    position += size;
                    Until(delegate { return position == limit ? Exists("ShortcutChoose") :
                        WalkPosition("ShortcutCount") == position; }, route + " advance to " + position);
                    if (position == 1)
                    {
                        WalkRecord(route, "input", gesture + " " + Name("ShortcutCount"));
                        if (id.EndsWith("-46") || id.EndsWith("-58")) CaptureReferenceFrame("catalog-" + id);
                    }
                }
                var detail = Find("PracticeResult").Current.HelpText;
                Check(detail == "Выполнено " + limit + ". Ошибки " + (id == "edit-copy" ? 1 : 0) + ".",
                    "command result " + route + " " + detail);
                WalkRecord(route, "completed", detail);
                if (preset) CaptureReferenceFrame("catalog-" + id + "-result");
                Invoke("ShortcutChoose");
            }
            Until(delegate { return Exists(route) && !Exists("ShortcutCount"); }, "return " + route);
        });
    }

    private static void WalkKeys()
    {
        // Load both input languages in the disposable session before testing
        // Win+Space, as the typing panel does. Within each round use only
        // the guest OS shortcut and verify the resulting character.
        WalkLayout(true);
        WalkLayout(false);
        Chord("Alt+6");
        WalkClick("ShortcutPresets");
        foreach (var id in new[] { "editing", "vscode", "browser", "desktop", "terminal", "taskbar", "navigation", "digits" })
            WalkShortcut(id, true, false);
        WalkClick("ShortcutGroups");
        foreach (bool ru in new[] { false, true })
        {
            WalkLayout(ru);
            string prefix = "ShortcutTrain-";
            string symbols = "symbol-" + (ru ? "RU-" : "EN-");
            Until(delegate { return Exists(prefix + symbols + "46"); }, "symbol library follows HKL " + symbols);
            var rows = window.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)).Cast<AutomationElement>()
                .Where(item => item.Current.ProcessId == app.Id && item.Current.AutomationId.StartsWith(prefix))
                .Select(item => item.Current.AutomationId.Substring(prefix.Length)).ToArray();
            int expected = ru ? 110 : 124;
            Check(rows.Length == expected && rows.Distinct().Count() == expected &&
                rows.Count(id => id.StartsWith(symbols)) == expected - 92, "clean command inventory " + symbols + " actual=" + rows.Length);
            WalkRecord(symbols, "inventory", string.Join(",", rows));
            foreach (string id in rows.Where(id => id.StartsWith(symbols) || !ru))
                WalkShortcut(id, false, ru);
        }
    }

    internal static int RunCatalogWalk(string executable, string output)
    {
        string group = Environment.GetEnvironmentVariable("NABIRASHKA_WALK_GROUP") ?? "";
        string temp = Environment.GetEnvironmentVariable("RUNNER_TEMP");
        string folder = Path.GetFullPath(output);
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted" ||
            Environment.GetEnvironmentVariable("RUNNER_OS") != "Windows" ||
            Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_LEGACY_LIVE") == "1" ||
            string.IsNullOrEmpty(temp) || !folder.StartsWith(Path.GetFullPath(temp).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ||
            !new[] { "", "keys", "typing1", "typing2" }.Contains(group))
            throw new InvalidOperationException("Catalog proof requires a hosted disposable Windows runner and fresh output below RUNNER_TEMP.");
        evidenceDirectory = Directory.CreateDirectory(folder).FullName;
        string profile = Path.Combine(folder, "catalog-profile");
        walkLog = Path.Combine(folder, "catalog.tsv");
        if (Directory.Exists(profile) || File.Exists(walkLog)) throw new InvalidOperationException("Expected fresh catalog output");
        File.WriteAllText(walkLog, "route\tstage\tdetail" + Environment.NewLine, Encoding.UTF8);
        IntPtr initial = IntPtr.Zero;
        try
        {
            walkOnly = WalkFilter();
            if (walkOnly != null) WalkRecord(group, "diagnostic-selection", string.Join(",", walkOnly.OrderBy(s => s).ToArray()));
            if (SetThreadDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero) throw new InvalidOperationException("DPI context");
            var launch = new ProcessStartInfo(executable) {
                WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = false
            };
            launch.EnvironmentVariables["TOUCH_TYPING_QA_LEGACY_LIVE"] = "0";
            launch.EnvironmentVariables["NABIRASHKA_DEV_PROFILE"] = Directory.CreateDirectory(profile).FullName;
            launch.EnvironmentVariables["NABIRASHKA_UPDATE_OFFLINE"] = "1";
            launch.EnvironmentVariables["NABIRASHKA_QA_NO_HANDOFF"] = "1";
            app = Process.Start(launch);
            Until(delegate { app.Refresh(); trainer = app.MainWindowHandle; return trainer != IntPtr.Zero; }, "normal WPF startup", 45000);
            window = AutomationElement.FromHandle(trainer);
            uint owner;
            walkThread = GetWindowThreadProcessId(trainer, out owner);
            Check(owner == app.Id && walkThread != 0 && window.Current.ProcessId == app.Id, "owned WPF thread");
            initial = GetKeyboardLayout(walkThread);
            Focus();
            TypingProofClient.Fit(app, trainer);
            Until(delegate { return Visible("Dashboard-live"); }, "public dashboard", 20000);
            CaptureReferenceFrame("catalog-dashboard");
            if (group == "" || group == "typing1") WalkTypingGroup(false);
            if (group == "" || group == "typing2") WalkTypingGroup(true);
            if (group == "" || group == "keys") WalkKeys();
            int expected = group == "typing1" ? 87 : group == "typing2" ? 81 : group == "keys" ? 150 : 318;
            Check(walkDeclared.Count == expected, "enumerated all routes " + expected);
            if (walkOnly == null)
                Check(walkCases.Count == expected && walkFailed == 0, "complete catalog walk " + expected);
            else
                Check(walkOnly.SetEquals(walkCases) && walkFailed == 0,
                    "diagnostic routes, unmatched=" + string.Join(",", walkOnly.Except(walkCases).ToArray()));
            SendMessage(trainer, 0x50, IntPtr.Zero, initial);
            if (group=="keys") CheckOrdinaryHotkeyClose();
            else {RequestClose(); UntilExit();}
            Check(app.ExitCode == 0, "clean WPF exit");
            WalkRecord(group, walkOnly == null ? "run-finished" : "diagnostic-finished", walkCases.Count + " routes");
            return 0;
        }
        catch (Exception error)
        {
            WalkRecord(group, "run-failed", error.ToString());
            if (app != null && !app.HasExited && trainer != IntPtr.Zero && GetForegroundWindow() == trainer)
                CaptureReferenceFrame("catalog-stop");
            return 1;
        }
        finally
        {
            WalkSummary();
            if (focusProbe != IntPtr.Zero) DestroyWindow(focusProbe);
            if (app != null)
            {
                if (!app.HasExited) { app.Kill(); app.WaitForExit(4000); }
                app.Dispose();
            }
        }
    }
}
