// A command-line-free launch of the verified Windows archive; CI's own blank
// local application-data folder is used, and a pre-existing profile is rejected.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Xml;

internal static partial class LiveUiSmoke
{
    private static void CheckOriginalLessons(string layout, int first, int last)
    {
        string prefix = "lesson:stamina-" + layout + "-";
        for (int i = first; i <= last; i++)
        {
            string lesson = prefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var card = Find("TypingRow-" + lesson);
            var original = Find("TypingOriginal-" + lesson);
            Check(original.Current.IsKeyboardFocusable && original.Current.ControlType == ControlType.Button &&
                  original.Current.HelpText == "https://stamina-online.com/ru/workout/lesson/" +
                      i.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
                  original.Current.Name.Contains("Stamina") &&
                  card.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty,
                      original.Current.AutomationId)) == null, "independent original lesson link " + lesson);
        }
        Find("TypingRow-" + prefix + first).SetFocus();
        Key("Tab");
        Until(delegate { return Find("TypingOriginal-" + prefix + first).Current.HasKeyboardFocus; },
              "Tab from the local card reaches its original");
    }

    private static bool courseChecked;
    private static bool storyAuditDashboardCaptured, storyAuditProgressCaptured, storyAuditSettingsCaptured;

    private static void AttachOrdinaryWpf(string executable, bool hasTrainingHistory)
    {
        var start = new ProcessStartInfo(executable) {
            WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = false
        };
        start.EnvironmentVariables["NABIRASHKA_UPDATE_OFFLINE"] = "1";
        start.EnvironmentVariables["NABIRASHKA_QA_NO_HANDOFF"] = "1";
        app = Process.Start(start);
        Until(delegate { app.Refresh(); trainer = app.MainWindowHandle; return trainer != IntPtr.Zero; },
              "normal launch from the extracted Windows archive", 45000);
        window = AutomationElement.FromHandle(trainer);
        Check(window.Current.ProcessId == app.Id, "only the process we launched is exercised");
        Focus();
        TypingProofClient.Fit(app, trainer);
        Until(delegate { return Visible("Dashboard-live") || Visible("HomeClass-chrome"); }, "ordinary dashboard or legacy Live catalog");
        if (Visible("Dashboard-live"))
        {
            Check(Visible("DashboardBrand"), "dashboard has a separate home button");
            double scale = GetDpiForWindow(trainer) / 96.0;
            if (Find("Dashboard").Current.BoundingRectangle.Width / scale >= 840)
            {
                Until(delegate
                {
                    var typing = Find("Dashboard-typing").Current.BoundingRectangle;
                    var shortcuts = Find("Dashboard-shortcuts").Current.BoundingRectangle;
                    var live = Find("Dashboard-live").Current.BoundingRectangle;
                    return !typing.IsEmpty && !shortcuts.IsEmpty && !live.IsEmpty &&
                        Math.Abs(typing.Top - shortcuts.Top) <= 1 && Math.Abs(typing.Top - live.Top) <= 1 &&
                        typing.Right <= shortcuts.Left && shortcuts.Right <= live.Left;
                }, "wide Windows dashboard keeps all three primary cards on one row");
            }
            if (!storyAuditDashboardCaptured) { CaptureReferenceFrame("p33-dashboard"); storyAuditDashboardCaptured = true; }
            Find("Dashboard-live").SetFocus(); Key("Enter");
            Until(delegate { return Visible("HomeClass-code"); }, "keyboard opens Live from the dashboard");
            Find("DashboardBrand").SetFocus(); Key("Enter");
            Until(delegate { return Visible("Dashboard-live"); }, "keyboard activates the brand home button");
            Chord("Alt+1");
            Until(delegate { return Visible("HomeClass-code"); }, "Alt+1 opens Live");
            Chord("Alt+0");
            Until(delegate { return Visible("Dashboard-live"); }, "Alt+0 opens the dashboard");
        }
        Chord("Alt+1");
        Until(delegate { return Visible("HomeDashboard") && Visible("HomeClass-chrome"); },
              "visible ordinary Live catalog");
        string destination = hasLockedShell ? "ReferenceNav-settings" : hasTrainingHistory ? "ReferenceNav-history" : "ReferenceNav-journey";
        CheckMainNavigation(destination);
        if (!courseChecked)
        {
            string host = Path.Combine(Path.GetDirectoryName(executable), "course", "python", "pythonw.exe");
            Invoke("ReferenceNav-dataclass");
            Process reader = null;
            Until(delegate {
                foreach (var candidate in Process.GetProcessesByName("pythonw"))
                {
                    if (candidate.MainWindowHandle != IntPtr.Zero &&
                        candidate.MainWindowTitle.Contains("dataclass") &&
                        String.Equals(candidate.MainModule.FileName, host, StringComparison.OrdinalIgnoreCase))
                    {
                        reader = candidate;
                        return true;
                    }
                }
                return false;
            }, "course from the packaged Windows menu", 30000);
            // The WPF process started the reader. Retain its handle before
            // requesting shutdown so ExitCode remains available after exit.
            Check(reader.Handle != IntPtr.Zero, "course launched via Windows menu");
            Check(reader.CloseMainWindow(), "course accepted a normal close request");
            Check(reader.WaitForExit(10000) && reader.ExitCode == 0, "course standalone window closed cleanly");
            reader.Dispose();
            courseChecked = true;
            Focus();
        }
    }

    private static void CheckPersonalCircle(bool hasTrainingHistory)
    {
        if (hasTrainingHistory || hasLockedShell)
        {
            Chord("Alt+1");
            Until(delegate { return Exists("OpenPersonalCircle"); }, "personal circle is available through Live");
            Find("OpenPersonalCircle").SetFocus();
            Until(delegate { return Visible("OpenPersonalCircle"); }, "circle card scrolls into view");
            Invoke("OpenPersonalCircle");
        }
        else Chord("Alt+5");
        Until(delegate { return Visible("CircleStart"); }, "personal circle settings");
        var panel = (ExpandCollapsePattern)Find("CircleSettings").GetCurrentPattern(ExpandCollapsePattern.Pattern);
        if (panel.Current.ExpandCollapseState == ExpandCollapseState.Collapsed) panel.Expand();
        Check(Name("Circle-windowsCompleted").Contains("0") && Name("Circle-chromeCompleted").Contains("0") &&
            Name("Circle-codeCompleted").Contains("0"), "circle starts with real zero counters");
        Select("Circle-windowsLevel", 2);
        Select("Circle-chromeLevel", 0);
        Select("Circle-codeLevel", 0);
        Select("Circle-windowsLevel", 0);
        var choice = (SelectionPattern)Find("Circle-windowsLevel").GetCurrentPattern(SelectionPattern.Pattern);
        Check(choice.Current.GetSelection()[0].Current.Name == "Средний", "last active circle track remains enabled");
        panel.Collapse();
        Invoke("CircleStart");
        Until(delegate { return Visible("LabBack") && Name("CircleContext").Contains("Окна Windows"); }, "personal circle launches normal Windows scene");
        Key("Esc");
        Until(delegate { return Visible("LabPauseResult"); }, "Escape pauses circle");
        Key("Esc");
        Until(delegate { return Visible("CircleStart"); }, "Escape returns to the circle settings");
        panel = (ExpandCollapsePattern)Find("CircleSettings").GetCurrentPattern(ExpandCollapsePattern.Pattern);
        if (panel.Current.ExpandCollapseState == ExpandCollapseState.Collapsed) panel.Expand();
        choice = (SelectionPattern)Find("Circle-chromeLevel").GetCurrentPattern(SelectionPattern.Pattern);
        Check(choice.Current.GetSelection()[0].Current.Name == "Выключено", "circle preferences survive reopening");
        panel.Collapse();
        if (hasTrainingHistory || hasLockedShell) Invoke("CircleCatalogBack");
        else Chord("Alt+1");
        Until(delegate { return Visible("HomeClass-chrome"); }, "return from the circle to Live");
    }

    private static void RevealTypingCatalogItem(string id, bool fullyVisible = false)
    {
        if (!fullyVisible && Visible(id)) return;
        var scrollHost = window.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.IsScrollPatternAvailableProperty, true))
            .Cast<AutomationElement>().FirstOrDefault(element =>
                ((ScrollPattern)element.GetCurrentPattern(ScrollPattern.Pattern)).Current.VerticallyScrollable);
        Func<bool> shown = delegate
        {
            if (!Visible(id)) return false;
            if (!fullyVisible) return true;
            var bounds = Find(id).Current.BoundingRectangle;
            var viewportBounds = (scrollHost ?? window).Current.BoundingRectangle;
            return !bounds.IsEmpty && viewportBounds.Contains(bounds);
        };
        if (shown()) return;
        if (scrollHost == null)
        {
            Until(shown, "visible typing catalog item " + id);
            return;
        }
        var viewport = (ScrollPattern)scrollHost.GetCurrentPattern(ScrollPattern.Pattern);
        viewport.SetScrollPercent(ScrollPattern.NoScroll, 0);
        Wait(150);
        for (int page = 0; page < 16 && !shown() && viewport.Current.VerticalScrollPercent < 100; page++)
        {
            var direction = ScrollAmount.LargeIncrement;
            if (fullyVisible && Visible(id))
            {
                var bounds = Find(id).Current.BoundingRectangle;
                var viewportBounds = scrollHost.Current.BoundingRectangle;
                if (bounds.IntersectsWith(viewportBounds))
                    direction = bounds.Top < viewportBounds.Top ? ScrollAmount.SmallDecrement : ScrollAmount.SmallIncrement;
            }
            viewport.Scroll(ScrollAmount.NoAmount, direction);
            Wait(150);
        }
        Until(shown, "typing catalog viewport reaches " + id);
    }

    private static void OpenTypingCatalogRow(string id)
    {
        RevealTypingCatalogItem(id);
        // Returning from practice can rebuild the catalog while scroll position
        // is restored. Resolve visibility and the action on the same live peer.
        InvokePattern action = null;
        Until(delegate
        {
            try
            {
                var row = window.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, id));
                if (row == null || row.Current.ProcessId != app.Id || row.Current.IsOffscreen) return false;
                action = (InvokePattern)row.GetCurrentPattern(InvokePattern.Pattern);
                return true;
            }
            catch (ElementNotAvailableException) { return false; }
        }, "ready typing catalog row " + id);
        // A retry must never dispatch a second click.
        action.Invoke();
        Wait(130);
    }

    private static void ExpectTypingTheme(string layout, bool exam = false)
    {
        bool light = hasCuratedPractice ? exam : layout == "RU";
        string palette = "Печать · " + layout + (light ? " · светлая тема" : " · тёмная тема");
        Until(delegate { return window.Current.ItemStatus == palette; }, "whole-window typing palette " + layout);
        Check(window.Current.ItemStatus == palette, layout + " controls the whole Typing window theme");
    }

    private static void CaptureTypingPalette(string label, bool light, bool desk)
    {
        Wait(285);
        CaptureReferenceFrame(label);
        using (var frame = new Bitmap(Path.Combine(evidenceDirectory, label + ".png")))
        {
            var header = frame.GetPixel(frame.Width / 2, 20);
            Check(light && !hasLockedShell ? header.R > 220 && header.G > 220 && header.B > 220 :
                header.R < 48 && header.G < 48 && header.B < 48, "the native client paints the " + (light ? "light" : "dark") + " header");
            if (hasLockedShell)
            {
                // Sample the left canvas gutter at multiple heights. The right edge
                // can contain a scroll thumb in either palette.
                int samples = 0, matched = 0;
                for (int y = frame.Height / 4; y < frame.Height * 3 / 4; y += 7)
                    for (int x = 4; x <= 12; x += 2)
                    {
                        var canvas = frame.GetPixel(x, y);
                        bool expected = light ? canvas.R > 220 && canvas.G > 220 && canvas.B > 220 :
                            canvas.R < 48 && canvas.G < 48 && canvas.B < 48;
                        if (expected) matched++;
                        samples++;
                    }
                Check(matched > samples * .8, "the native lesson canvas paints its expected alphabet palette");
            }
            if (!desk) return;
            int colors = 0;
            for (int y = frame.Height * 4 / 5; y < frame.Height - 8; y += 3)
                for (int x = 6; x < frame.Width / 4; x += 3)
                {
                    var pixel = frame.GetPixel(x, y);
                    if (Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)) - Math.Min(pixel.R, Math.Min(pixel.G, pixel.B)) > 25) colors++;
                }
            Check(colors > 35, "the native lesson paints the colored bottom artwork in the " + (light ? "light" : "dark") + " palette");
        }
    }

    private const uint SpiGetClientAreaAnimation = 0x1042;
    private const uint SpiSetClientAreaAnimation = 0x1043;

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    private static extern bool GetAnimationPreference(uint action, uint parameter, out int enabled, uint flags);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    private static extern bool SetAnimationPreference(uint action, uint parameter, IntPtr enabled, uint flags);

    private static bool hasTrueType, hasLockedShell, hasArcadePanels, hasDedicatedShortcuts, hasUpdatedCatalogs, hasCuratedPractice,
        hasSharedWorkoutPaint;

    private static void EnableWorkoutPaint(bool keyboard = false)
    {
        Until(delegate { return Visible("TypingPaintToggle"); }, "the workout has a Paint control");
        if (keyboard)
        {
            Find("TypingPaintToggle").SetFocus();
            Key("Space");
        }
        else Invoke("TypingPaintToggle");
        ExpectWorkoutPaintMarks(0);
    }

    private static void ExpectWorkoutPaintMarks(int marks)
    {
        Until(delegate { return Visible("TypingPaintCanvas") && Find("TypingPaintCanvas").Current.ItemStatus.StartsWith("Следов: " + marks + " "); },
            "the workout produced exactly " + marks + " paint marks");
    }

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(CapturePoint point);

    private static void ClickArcadeAction(AutomationElement action)
    {
        var bounds = action.Current.BoundingRectangle;
        var client = TypingProofClient.Visible(app, trainer);
        var here = new CapturePoint { X = (int)(bounds.Left + bounds.Width / 2), Y = (int)(bounds.Top + bounds.Height / 2) };
        Check(!bounds.IsEmpty && bounds.Width > 10 && bounds.Height > 10 && client.Contains(here.X, here.Y),
            "The True Type key has a visible center in the owned client");
        uint owner;
        Check(GetForegroundWindow() == trainer &&
              GetWindowThreadProcessId(WindowFromPoint(here), out owner) != 0 && owner == (uint)app.Id &&
              SetCursorPos(here.X, here.Y), "Only the owned trainer window receives the True Type click");
        var clicks = new[] {
            new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 0x0002 } } },
            new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 0x0004 } } }
        };
        Check(SendInput((uint)clicks.Length, clicks, Marshal.SizeOf(typeof(Input))) == clicks.Length,
            "The secondary action accepts a physical pointer click");
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);

    private static bool MouseOption(string id)
    {
        return ((TogglePattern)Find(id).GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On;
    }

    private static void CheckMouseRestrictions()
    {
        string[] fields = { "restrictMouseMinimize", "restrictMouseMaximize", "restrictMouseClose", "restrictMouseHome" };
        Invoke("ReferenceNav-settings");
        Until(delegate { return Exists("StudioMouseReset"); }, "mouse settings in the ordinary EXE");
        foreach (string field in fields)
        {
            Check(!MouseOption(field), "opt-in default " + field);
            Find(field).SetFocus();
            Key("Space");
            Until(delegate { return MouseOption(field); }, "keyboard enabled " + field);
        }
        CaptureReferenceFrame("mouse-opt-in");
        Chord("Alt+1");
        Until(delegate { return Visible("HomeClass-chrome"); }, "Live before protected clicks");
        foreach (string id in new[] { "StudioWindow-minimize", "StudioWindow-maximize", "StudioWindow-close", "DashboardBrand" })
        {
            Check(!IsIconic(trainer) && !IsZoomed(trainer), "normal test window before " + id);
            ClickArcadeAction(Find(id));
            Wait(360);
            Check(!app.HasExited && !IsIconic(trainer) && !IsZoomed(trainer) &&
                  GetForegroundWindow() == trainer && Visible("HomeClass-chrome"), "mouse blocked " + id);
        }
        Find("DashboardBrand").SetFocus();
        Key("Space");
        Until(delegate { return Visible("Dashboard-live"); }, "protected logo still accepts Space");
        Find("StudioWindow-maximize").SetFocus();
        Key("Space");
        Until(delegate { return IsZoomed(trainer); }, "protected maximize still accepts Space");
        Find("StudioWindow-maximize").SetFocus();
        Key("Space");
        Until(delegate { return !IsZoomed(trainer); }, "keyboard restores the protected window");
        Chord("Ctrl+Shift+F11");
        Invoke("ReferenceNav-settings");
        Until(delegate { return Exists("StudioMouseReset"); }, "check emergency reset");
        foreach (string field in fields) Check(!MouseOption(field), "emergency reset cleared " + field);
        Chord("Alt+1");
        Until(delegate { return Visible("HomeClass-chrome"); }, "Live after reset");
        ClickArcadeAction(Find("DashboardBrand"));
        Until(delegate { return Visible("Dashboard-live"); }, "same physical pointer target works after reset");
        ClickArcadeAction(Find("StudioWindow-maximize"));
        Until(delegate { return IsZoomed(trainer); }, "maximize by mouse after reset");
        TypingProofClient.Fit(app, trainer);
        Chord("Alt+1");
        Until(delegate { return Visible("HomeClass-chrome"); }, "restore launch route");
        Console.WriteLine("PASS WPF mouse: four guarded clicks, Space, Ctrl+Shift+F11 and restored pointer");
    }

    private static void CheckTrueTypeLesson(bool keyboardErrorLabel)
    {
        const string lesson = "lesson:stamina-en-25";
        var area = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
        if (hasArcadePanels && GetDpiForWindow(trainer) == 96 && area.Width >= 960 && area.Height >= 600)
        {
            ResizeOwnedEditorClient(960, 600, true);
            var starter = Find("TypingRow-" + lesson).Current.BoundingRectangle;
            var fourth = Find("TypingRow-lesson:stamina-en-28").Current.BoundingRectangle;
            var classic = Find("TypingOriginal-" + lesson).Current.BoundingRectangle;
            var trueType = Find("TypingTrueType-" + lesson).Current.BoundingRectangle;
            Check(Math.Abs(starter.Top - fourth.Top) < 2 && starter.Right < fourth.Left &&
                  trueType.Bottom < starter.Bottom && trueType.Top > classic.Bottom,
                "All four foundational cards fit the 960px catalog with clear space between their independent actions");
            CaptureReferenceFrame("ordinary-wpf-arcade-course-960");
            TypingProofClient.Fit(app, trainer);
        }
        var first = Find("TypingCatalog-lessons").Current.BoundingRectangle;
        var last = Find("TypingCatalog-exams").Current.BoundingRectangle;
        var ru = Find("TypingCatalog-RU").Current.BoundingRectangle;
        var en = Find("TypingCatalog-EN").Current.BoundingRectangle;
        Check(ru.Top > first.Bottom && Math.Abs((ru.Left + en.Right) - (first.Left + last.Right)) <= 4,
            "the language selector occupies its own centered row below the section selector");
        uint pid;
        uint thread = GetWindowThreadProcessId(trainer, out pid);
        IntPtr previous = GetKeyboardLayout(thread);
        try
        {
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            var mode = Find("TypingTrueType-" + lesson);
            mode.SetFocus();
            Key("Enter");
            Until(delegate { return Visible("TypingTape") && Name("TypingLayoutLabel").Contains("True Type"); },
                "True Type starts from the secondary keyboard-accessible action");
            if (keyboardErrorLabel)
            {
                if (!Visible("TypingKeyboard")) Invoke("TypingToggleKeyboard");
                if (Find("TypingToggleMistakes").Current.ItemStatus != "Включено") Invoke("TypingToggleMistakes");
            }
            if (hasLockedShell) CaptureReferenceFrame("ordinary-wpf-true-type-idle");
            char initial = Name("TypingTape")[0];
            char wrong = initial == 'x' ? 'q' : 'x';
            int accepted = 0;
            if (hasLockedShell)
            {
                Send(Character(wrong));
                Wait(180);
                Check(Find("TypingTape").Current.ItemStatus == "" && Name("TypingTape")[0] == initial &&
                      !Visible("TypingRecoveryCountdown"), "ignored opening input has no correction");
                if (keyboardErrorLabel)
                    Check(!Find("TypingKeyboard").Current.HelpText.Contains("Ошибка: "), "no opening miss highlight");
                CaptureReferenceFrame("ordinary-wpf-true-type-opening");
                Wait(1300);
                Check(Name("PracticeClock") == "00:00" && Name("TypingCount").StartsWith("0/"),
                    "an initial typo leaves the session waiting for its first correct symbol");
                Check(String.IsNullOrEmpty(Find("TypingErrorAlarm").Current.ItemStatus), "no opening alarm");
                Send(Character(wrong));
                Wait(120);
                Check(String.IsNullOrEmpty(Find("TypingErrorAlarm").Current.ItemStatus), "no repeated alarm");
                Send(Character(initial));
                Until(delegate { return Name("TypingCount").StartsWith("1/"); }, "the first correct symbol starts True Type");
                accepted = 1;
                initial = Name("TypingTape")[0];
                wrong = initial == 'x' ? 'q' : 'x';
                Send(Character(wrong));
                Until(delegate { return Find("TypingErrorAlarm").Current.ItemStatus == "Вспышек ошибок: 1"; }, "a new correction span receives the first alarm");
                Check(Find("TypingTape").Current.ItemStatus == "На исправление: " + initial, "real correction highlights expected glyph");
                if (keyboardErrorLabel)
                    Check(Find("TypingKeyboard").Current.HelpText.Contains("Ошибка: " + char.ToUpperInvariant(wrong)),
                        "after starting, True Type highlights the physical miss");
                Wait(750);
                CaptureReferenceFrame("ordinary-wpf-true-type-soft-alarm");
                Wait(1450);
                CaptureReferenceFrame("ordinary-wpf-true-type-error-ribbon");
                using (var clear = new Bitmap(Path.Combine(evidenceDirectory, "ordinary-wpf-true-type-error-ribbon.png")))
                using (var overlay = new Bitmap(Path.Combine(evidenceDirectory, "ordinary-wpf-true-type-soft-alarm.png")))
                {
                    var ribbon = Find("TypingTape").Current.BoundingRectangle;
                    var client = new CapturePoint();
                    Check(ClientToScreen(trainer, ref client), "read the protected ribbon in physical client pixels");
                    int changed = 0;
                    for (int y = (int)ribbon.Top - client.Y + 14; y < (int)ribbon.Bottom - client.Y - 14; y++)
                        for (int x = (int)ribbon.Left - client.X + 14; x < (int)ribbon.Right - client.X - 14; x++)
                        {
                            var before = clear.GetPixel(x, y);
                            var after = overlay.GetPixel(x, y);
                            // Desktop compositing may round an 8-bit channel by one unit.
                            if (Math.Abs(before.R - after.R) > 1 || Math.Abs(before.G - after.G) > 1 ||
                                Math.Abs(before.B - after.B) > 1) changed++;
                        }
                    Check(changed == 0, "the large alarm leaves the real ribbon pixels and red/pink glyph contrast untouched");
                }
                using (var idle = new Bitmap(Path.Combine(evidenceDirectory, "ordinary-wpf-true-type-idle.png")))
                using (var alarm = new Bitmap(Path.Combine(evidenceDirectory, "ordinary-wpf-true-type-soft-alarm.png")))
                {
                    int signal = 0;
                    for (int y = alarm.Height * 35 / 100; y < alarm.Height * 72 / 100; y += 2)
                        for (int x = alarm.Width / 5; x < alarm.Width * 4 / 5; x += 2)
                        {
                            var before = idle.GetPixel(x, y);
                            var after = alarm.GetPixel(x, y);
                            if (after.R - after.G > before.R - before.G + 40 && after.R - after.B > before.R - before.B + 25) signal++;
                        }
                    Check(signal > 1200, "the smooth True Type alarm visibly covers a large central area above the keyboard");
                }
                for (int i = 0; i < 10; i++) Send(Character(wrong));
                Check(Find("TypingErrorAlarm").Current.ItemStatus == "Вспышек ошибок: 1", "later typos in one correction span never restart the alarm");
            }
            else for (int i = 0; i < 11; i++) Send(Character(wrong));
            Until(delegate { return Name("TypingLayoutCue").StartsWith("Backspace"); }, "the eleventh pending glyph blocks forward input");
            Check(Name("TypingTape").StartsWith("⌫"), "the blocked tape prompts for Backspace instead of the next letter");
            string status = Find("TypingTape").Current.ItemStatus;
            Check((hasLockedShell ? status.StartsWith("На исправление: ") && status.Substring("На исправление: ".Length).Length == 11 : status.EndsWith(new string(wrong, 11))) && !Visible("TypingRecoveryCountdown") &&
                !Visible("TypingErrorPauseControl"), "all eleven entered glyphs are retained without a recovery delay");
            Send(Character('p'));
            Check(Find("TypingTape").Current.ItemStatus == status, "the blocked ribbon ignores further typing");
            const string shot = "ordinary-wpf-true-type-errors";
            CaptureReferenceFrame(shot);
            var bounds = Find("TypingTape").Current.BoundingRectangle;
            var origin = new CapturePoint();
            Check(ClientToScreen(trainer, ref origin), "read the ribbon position in the captured client");
            using (var frame = new Bitmap(Path.Combine(evidenceDirectory, shot + ".png")))
            {
                int colored = 0;
                for (int y = (int)bounds.Top - origin.Y + 7; y < (int)bounds.Bottom - origin.Y - 7; y++)
                    for (int x = (int)bounds.Left - origin.X + 25; x < (int)(bounds.Left + bounds.Width * .77) - origin.X; x++)
                    {
                        var pixel = frame.GetPixel(x, y);
                        if (pixel.R > 190 && pixel.R - pixel.G > 65 && pixel.R - pixel.B > 50) colored++;
                    }
                Check(colored > 15, "the actual pending glyphs have red ink on the training ribbon");
            }
            for (int i = 0; i < 11; i++) Key("Backspace");
            Until(delegate { return Find("TypingTape").Current.ItemStatus == "" && Name("TypingTape")[0] == initial; },
                "Backspace restores the original cursor");
            Send(Character(initial));
            Until(delegate { return Name("TypingCount").StartsWith((accepted + 1) + "/"); }, "corrected input advances confirmed progress");
            Invoke("PracticeStop");
            Until(delegate { return Visible("TypingTrueType-" + lesson) && !Visible("PracticeHistory"); },
                "Finish saves and returns directly to the English course");
            Until(delegate { return Find("TypingTrueType-" + lesson).Current.HasKeyboardFocus; },
                "finish restores focus to the secondary action that opened the lesson");
            Invoke("TypingRow-" + lesson);
            Until(delegate { return Visible("TypingCount"); }, "ordinary start still launches the classic lesson");
            Check(!Name("TypingLayoutLabel").Contains("True Type") && Visible("TypingErrorPauseControl"),
                "classic lesson keeps its own input rules after a True Type attempt");
            Invoke("PracticeStop");
            Until(delegate { return Visible("TypingCatalog-free"); }, "classic explicit Finish returns to the catalog");
            const string reading = "lesson:reading-en-marks";
            if (hasCuratedPractice)
            {
                Check(!Exists("TypingRow-" + reading), "authored readings no longer appear in Course");
                Invoke("TypingCatalog-free");
                Invoke("TypingPractice-EN");
            }
            RevealTypingCatalogItem("TypingTrueType-" + reading, fullyVisible: hasArcadePanels);
            var card = Find("TypingRow-" + reading);
            var readingButton = Find("TypingTrueType-" + reading);
            var readingBounds = card.Current.BoundingRectangle;
            var readingAction = readingButton.Current.BoundingRectangle;
            Check(card.Current.Name.Contains("Text · symbols") && !Exists("TypingOriginal-" + reading) &&
                  (!hasArcadePanels || Exists("TypingGroup-reading") && readingButton.Current.IsKeyboardFocusable &&
                   Math.Abs(readingBounds.Left + readingBounds.Right - readingAction.Left - readingAction.Right) < 4 &&
                   readingAction.Top > readingBounds.Top && readingAction.Bottom <= readingBounds.Bottom),
                "the reading exercise has its own catalog section and a centered secondary action");
            if (hasArcadePanels)
            {
                CaptureReferenceFrame("ordinary-wpf-arcade-reading");
                ClickArcadeAction(readingButton);
            }
            else Invoke("TypingTrueType-" + reading);
            Until(delegate { return Visible("TypingCount") && Name("TypingLayoutLabel").Contains("True Type"); },
                "the authored reading has an editable True Type lesson");
            int readingLength = int.Parse(Name("TypingCount").Split('/')[1]);
            Check(readingLength >= 600 && Name("TypingLayoutLabel").Length > "True Type".Length + 5,
                "the lesson displays the source text title and at least 600 characters");
            Key("Esc");
            Invoke("PracticePauseFinish");
            Until(delegate { return Visible("TypingTrueType-" + reading) && Find("TypingTrueType-" + reading).Current.HasKeyboardFocus; },
                "Finish from pause restores the same scrolled reading card and secondary focus");
            RevealTypingCatalogItem("TypingCatalog-free");
            Invoke("TypingCatalog-free");
            RevealTypingCatalogItem("TypingTrueType-Bilingual");
            Invoke("TypingTrueType-Bilingual");
            Until(delegate { return Visible("TypingTape"); }, "mixed True Type starts from Practice");
            char firstMixed = Name("TypingTape")[0];
            Send(Character('!'));
            Wait(180);
            Check(Name("TypingCount").StartsWith("0/") && Name("TypingTape")[0] == firstMixed &&
                Find("TypingTape").Current.ItemStatus == "" && Name("PracticeClock") == "00:00",
                "mixed practice ignores the opening typo");
            Send(Character(firstMixed));
            Until(delegate { return Name("TypingCount").StartsWith("1/"); }, "mixed practice starts on the first correct glyph");
            Send(Character('!'));
            Until(delegate { return Find("TypingTape").Current.ItemStatus.StartsWith("На исправление: "); }, "mixed practice retains a typo");
            SetNativeLessonLayout(thread, "00000407", 0x0407);
            Key("Backspace");
            Until(delegate { return Find("TypingTape").Current.ItemStatus == ""; },
                "Backspace can correct the mixed lesson even with a third system layout");
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            Invoke("PracticeStop");
            Until(delegate { return Visible("TypingTrueType-Bilingual") && Find("TypingTrueType-Bilingual").Current.HasKeyboardFocus; },
                "the practice card also recovers its secondary focus after a layout change");

        }
        finally { SendMessage(trainer, 0x50, IntPtr.Zero, previous); }
    }

    private static void CheckPaintExperiment()
    {
        Invoke("ReferenceNav-settings");
        Until(delegate { return Visible("TypingEffectsVisual"); }, "paint has its own global setting");
        var visuals = (TogglePattern)Find("TypingEffectsVisual").GetCurrentPattern(TogglePattern.Pattern);
        bool restoreVisuals = visuals.Current.ToggleState == ToggleState.On;
        if (restoreVisuals) visuals.Toggle();
        Chord("Alt+2");
        Invoke("TypingCatalog-free");
        if (hasCuratedPractice) Invoke("TypingPractice-EN");
        string typing = "TypingTrueType-" + (hasCuratedPractice ? "lesson:reading-en-words" : "English");
        RevealTypingCatalogItem(typing);
        Invoke(typing);
        Until(delegate { return Visible("TypingPaintToggle"); }, "paint experiment is available in the active lesson");
        Check(Find("TypingPaintToggle").Current.ItemStatus == "Выключено" && !Visible("TypingPaintCanvas"),
            "paint is off by default and creates no background layer");
        string initialCount = Name("TypingCount");
        Find("TypingPaintToggle").SetFocus();
        Key("Space");
        Until(delegate { return Visible("TypingPaintCanvas"); }, "the learner enables the paint layer with a keyboard");
        Check(Name("TypingCount") == initialCount && Find("TypingTape").Current.ItemStatus == "",
            "keyboard activation of paint does not enter a space or create an error");
        CaptureReferenceFrame("ordinary-wpf-paint-before");
        char opening = Name("TypingTape")[0];
        Send(Character(opening == 'x' ? 'q' : 'x'));
        Wait(200);
        Check(Find("TypingPaintCanvas").Current.ItemStatus.StartsWith("Следов: 0 ") &&
              Name("PracticeClock") == "00:00" && Name("TypingCount") == initialCount &&
              Find("TypingTape").Current.ItemStatus == "", "opening miss creates no paint, correction, time or progress");
        CaptureReferenceFrame("ordinary-wpf-paint-opening-ignored");
        Invoke("TypingPaintToggle");
        Invoke("TypingPaintToggle");
        Check(Find("TypingPaintCanvas").Current.ItemStatus.StartsWith("Следов: 0 "),
            "switching Paint off keeps a clean canvas before the normal paint proof");
        for (int i = 0; i < 24; i++) Send(Character(Name("TypingTape")[0]));
        Until(delegate { return Find("TypingPaintCanvas").Current.ItemStatus.StartsWith("Следов: 24 "); }, "each actual typed symbol leaves one paint mark");
        string status = Find("TypingPaintCanvas").Current.ItemStatus;
        int moving = int.Parse(Regex.Match(status, @"В движении: (\d+)").Groups[1].Value);
        Check(moving <= 7, "paint has a bounded number of moving marks");
        Wait(2300);
        Check(Find("TypingPaintCanvas").Current.ItemStatus.EndsWith("В движении: 0"), "all paint marks settle into a fixed background raster");
        CaptureReferenceFrame("ordinary-wpf-paint-settled");
        int motion;
        Check(GetAnimationPreference(SpiGetClientAreaAnimation, 0, out motion, 0), "paint can inspect the isolated motion preference");
        try
        {
            Check(SetAnimationPreference(SpiSetClientAreaAnimation, 0, IntPtr.Zero, 2), "the isolated paint check enables reduced motion");
            Send(Character(Name("TypingTape")[0]));
            Until(delegate { return Find("TypingPaintCanvas").Current.ItemStatus.StartsWith("Следов: 25 ") &&
                !Find("TypingPaintCanvas").Current.ItemStatus.EndsWith("В движении: 0"); },
                "explicitly enabled paint animates even with desktop client animations disabled");
            CaptureReferenceFrame("ordinary-wpf-paint-system-motion-off-start");
            Wait(500);
            CaptureReferenceFrame("ordinary-wpf-paint-system-motion-off-growing");
            Wait(1700);
            Check(Find("TypingPaintCanvas").Current.ItemStatus.EndsWith("В движении: 0"),
                "the paint animation eventually settles with desktop client animations disabled");
        }
        finally { SetAnimationPreference(SpiSetClientAreaAnimation, 0, new IntPtr(motion), 2); }
        Key("Esc");
        Until(delegate { return Visible("PracticePauseTitle"); }, "paint lesson pauses normally");
        status = Find("TypingPaintCanvas").Current.ItemStatus;
        Key("A");
        Wait(300);
        Check(Find("TypingPaintCanvas").Current.ItemStatus == status, "paused input leaves the background paint unchanged");
        Key("Space");
        Until(delegate { return !Visible("PracticePauseTitle"); }, "paint lesson resumes");
        char expected = Name("TypingTape")[0];
        Send(Character(expected == 'x' ? 'q' : 'x'));
        Until(delegate { return Find("TypingTape").Current.ItemStatus.StartsWith("На исправление: "); }, "paint coexists with True Type correction");
        Wait(750);
        CaptureReferenceFrame("ordinary-wpf-paint-error");
        Check(Find("TypingPaintCanvas").Current.ItemStatus.StartsWith("Следов: 26 "), "paint accepts the typo independently of the ordinary effects setting");
        Send(Character(expected == 'x' ? 'q' : 'x'));
        Check(Find("TypingPaintCanvas").Current.ItemStatus.StartsWith("Следов: 26 "),
            "mistypes inside one pending True Type correction do not trigger another red paint alarm");
        Invoke("TypingPaintToggle");
        Until(delegate { return !Visible("TypingPaintCanvas") && Find("TypingPaintToggle").Current.ItemStatus == "Выключено"; },
            "disabling paint immediately clears its layer without losing the lesson");
        Check(Find("TypingTape").Current.ItemStatus.StartsWith("На исправление: "), "paint controls preserve pending corrections");
        for (int correction = 0; correction < 10 && Find("TypingTape").Current.ItemStatus.StartsWith("На исправление: "); correction++)
            Key("Backspace");
        Check(!Find("TypingTape").Current.ItemStatus.StartsWith("На исправление: "),
            "all wrong symbols in the pending True Type fragment can be deleted");
        Send(Character(expected));
        Invoke("TypingPaintToggle");
        int untilSpace = 0;
        for (; untilSpace < 65 && Name("TypingTape")[0] != ' '; untilSpace++)
            Send(Character(Name("TypingTape")[0]));
        Check(untilSpace < 65, "the English lesson reaches a real Space target");
        int paintBeforeSpace = int.Parse(Regex.Match(Find("TypingPaintCanvas").Current.ItemStatus, @"Следов: (\d+)").Groups[1].Value);
        CaptureReferenceFrame("ordinary-wpf-paint-space-before");
        Send(Character(' '));
        Until(delegate { return Find("TypingPaintCanvas").Current.ItemStatus.StartsWith("Следов: " + (paintBeforeSpace + 1) + " ") &&
            !Find("TypingPaintCanvas").Current.ItemStatus.EndsWith("В движении: 0"); },
            "accepted Space starts an animated local clearing rather than a normal paint mark");
        CaptureReferenceFrame("ordinary-wpf-paint-space-start");
        Wait(400);
        CaptureReferenceFrame("ordinary-wpf-paint-space-growing");
        Wait(1150);
        Check(Find("TypingPaintCanvas").Current.ItemStatus.EndsWith("В движении: 0"),
            "the Space clearing finishes and returns to a bounded settled raster");
        CaptureReferenceFrame("ordinary-wpf-paint-space-settled");
        Invoke("TypingPaintToggle");
        Invoke("PracticeStop");
        Until(delegate { return Visible("TypingCatalog-free"); }, "paint returns through the ordinary source catalog");
        Invoke("ReferenceNav-settings");
        if (restoreVisuals) ((TogglePattern)Find("TypingEffectsVisual").GetCurrentPattern(TogglePattern.Pattern)).Toggle();
        bool restoreSideAnimation = false;
        if (Visible("TypingEffectsSideAnimation"))
        {
            var sideAnimation = (TogglePattern)Find("TypingEffectsSideAnimation").GetCurrentPattern(TogglePattern.Pattern);
            restoreSideAnimation = sideAnimation.Current.ToggleState == ToggleState.On;
            if (restoreSideAnimation) sideAnimation.Toggle();
            Until(delegate { return sideAnimation.Current.ToggleState == ToggleState.Off; }, "the side animation turns off");
            Check(((TogglePattern)Find("TypingEffectsVisual").GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState ==
                (restoreVisuals ? ToggleState.On : ToggleState.Off),
                "the side animation switch leaves general effects independent");
        }
        Chord("Alt+2");
        RevealTypingCatalogItem("TypingTrueType-Bilingual");
        Invoke("TypingTrueType-Bilingual");
        Invoke("TypingPaintToggle");
        if (restoreSideAnimation)
        {
            Invoke("PracticePause");
            Until(delegate { return Visible("PracticePauseTitle"); }, "pause dialog");
            Check(!Visible("PracticeSideAnimation"), "animation belongs in settings");
            foreach (var pair in new[] { "Right:Restart", "Down:Finish", "Left:Restart", "Up:Resume" })
            {
                string[] step = pair.Split(':');
                Key(step[0]);
                Until(delegate { return Find("PracticePause" + step[1]).Current.HasKeyboardFocus; }, pair);
            }
            CaptureReferenceFrame("practice-pause-arrows");
            Key("Enter");
            Until(delegate { return !Visible("PracticePauseTitle"); }, "Enter resumes");

        }
        uint process;
        uint thread = GetWindowThreadProcessId(trainer, out process);
        IntPtr previous = GetKeyboardLayout(thread);
        try
        {
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            for (int i = 0; i < 100 && !Name("TypingLayoutCue").EndsWith("RU"); i++)
                Send(Character(Name("TypingTape")[0]));
            Check(Name("TypingLayoutCue").EndsWith("RU"), "mixed typing reaches a Russian target");
            ExpectTypingTheme("RU");
            string across = Find("TypingPaintCanvas").Current.ItemStatus;
            Check(!across.StartsWith("Следов: 0 "), "the Russian alphabet keeps paint from the preceding English input");
            SetNativeLessonLayout(thread, "00000419", 0x0419);
            CaptureReferenceFrame("ordinary-wpf-paint-mixed-russian");
            char glyph = Name("TypingTape")[0];
            Check(RussianLetters.IndexOf(char.ToLowerInvariant(glyph)) >= 0, "mixed paint exercise has a Russian key");
            int previousCount = int.Parse(Regex.Match(across, @"Следов: (\d+)").Groups[1].Value);
            Send(RussianCharacter(glyph));
            Check(Find("TypingPaintCanvas").Current.ItemStatus.StartsWith("Следов: " + (previousCount + 1) + " "),
                "Russian typing continues adding to the same paint canvas");
            Invoke("TypingPaintToggle");
            Invoke("PracticeStop");
        }
        finally { SendMessage(trainer, 0x50, IntPtr.Zero, previous); }
        if (restoreSideAnimation)
        {
            Invoke("ReferenceNav-settings");
            var sideAnimation = (TogglePattern)Find("TypingEffectsSideAnimation").GetCurrentPattern(TogglePattern.Pattern);
            Check(sideAnimation.Current.ToggleState == ToggleState.Off,
                "side animation stays off after the lesson while Paint continues to record strokes");
            sideAnimation.Toggle();
            Chord("Alt+2");
        }
    }

    private static void CheckPaintRefinement()
    {
        Invoke("ReferenceNav-settings");
        var effects = (TogglePattern)Find("TypingEffectsVisual").GetCurrentPattern(TogglePattern.Pattern);
        bool restore = effects.Current.ToggleState == ToggleState.On;
        if (restore) effects.Toggle();
        Chord("Alt+2");
        Invoke("TypingCatalog-free");
        if (hasCuratedPractice) Invoke("TypingPractice-RU");
        string typing = "TypingTrueType-" + (hasCuratedPractice ? "lesson:reading-ru-words" : "WordsRU");
        RevealTypingCatalogItem(typing);
        uint process;
        uint thread = GetWindowThreadProcessId(trainer, out process);
        IntPtr previous = GetKeyboardLayout(thread);
        try
        {
            SetNativeLessonLayout(thread, "00000419", 0x0419);
            Invoke(typing);
            Until(delegate { return Visible("TypingPaintToggle"); }, "refined paint starts in a real Russian lesson");
            if (!Visible("TypingKeyboard")) Invoke("TypingToggleKeyboard");
            Invoke("TypingPaintToggle");
            const string ru = "йцукенгшщзхъфывапролджэячсмитьбюё";
            const string en = "qwertyuiop[]asdfghjkl;'zxcvbnm,.`";
            for (int i = 0; i < 36; i++)
            {
                char glyph = Name("TypingTape")[0];
                int index = ru.IndexOf(char.ToLowerInvariant(glyph));
                Send(Character(index < 0 ? glyph : char.IsUpper(glyph) ? char.ToUpperInvariant(en[index]) : en[index]));
            }
            Check(Find("TypingPaintCanvas").Current.ItemStatus.StartsWith("Следов: 36 "), "rapid Russian typing keeps all paint input without overflow jumps");
            CaptureReferenceFrame("ordinary-wpf-paint-ru-rapid");
            Wait(350);
            CaptureReferenceFrame("ordinary-wpf-paint-ru-growing");
            Key("Esc");
            Until(delegate { return Visible("PracticePauseTitle"); }, "a growing Russian paint field pauses");
            string frozen = Find("TypingPaintCanvas").Current.ItemStatus;
            Check(!frozen.EndsWith("В движении: 0"), "pause contains actual unfinished paint profiles");
            Wait(1450);
            Check(Find("TypingPaintCanvas").Current.ItemStatus == frozen, "pausing freezes wet paint without settling or discarding it");
            Key("Space");
            Until(delegate { return !Visible("PracticePauseTitle"); }, "wet paint resumes without another typing key");
            Wait(2300);
            Check(Find("TypingPaintCanvas").Current.ItemStatus.EndsWith("В движении: 0"), "varied paint profiles settle smoothly");
            CaptureReferenceFrame("ordinary-wpf-paint-ru-silhouette");
            ResizeOwnedEditorClient(900, 600, true);
            CaptureReferenceFrame("ordinary-wpf-paint-ru-compact");
            Invoke("TypingPaintToggle");
            Invoke("PracticeStop");
            TypingProofClient.Fit(app, trainer);
        }
        finally { SendMessage(trainer, 0x50, IntPtr.Zero, previous); }
        Invoke("ReferenceNav-settings");
        if (restore) ((TogglePattern)Find("TypingEffectsVisual").GetCurrentPattern(TogglePattern.Pattern)).Toggle();
        Chord("Alt+2");
        Invoke("TypingCatalog-free");
    }

    private static int[] KeyMapCounts(string label)
    {
        if (label.EndsWith("нет данных", StringComparison.Ordinal)) return new[] { 0, 0 };
        var match = Regex.Match(label, @"(\d+) из (\d+) верно$");
        Check(match.Success, "a trained key exposes both counts: " + label);
        return new[] { int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value) };
    }

    private static Dictionary<string, int[]> ReadTypingKeyMap(string layout)
    {
        Invoke("ReferenceNav-progress");
        Invoke("TypingProgress-" + layout);
        Until(delegate { return Visible("TypingProgressKey-A"); }, "the key map opens from the left menu");
        if (!storyAuditProgressCaptured) { CaptureReferenceFrame("p33-typing-progress"); storyAuditProgressCaptured = true; }
        var records = new Dictionary<string, int[]>();
        foreach (AutomationElement b in window.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
        {
            const string prefix = "TypingProgressKey-";
            if (b.Current.AutomationId.StartsWith(prefix, StringComparison.Ordinal))
                records.Add(b.Current.AutomationId.Substring(prefix.Length), KeyMapCounts(b.Current.Name));
        }
        Chord("Alt+2");
        Until(delegate { return Visible("TypingCatalog-RU"); }, "the standard typing catalog returns");
        return records;
    }

    private static void CheckTypingKeypadProgress(bool byTarget)
    {
        var before = ReadTypingKeyMap("EN");
        uint pid;
        uint thread = GetWindowThreadProcessId(trainer, out pid);
        IntPtr previous = GetKeyboardLayout(thread);
        FocusProbeWindow();
        bool restoreNumLock = ProbeNumLock();
        try
        {
            SetProbeNumLock(true);
            Focus();
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            const string lesson = "TypingRow-lesson:stamina-en-33";
            RevealTypingCatalogItem(lesson);
            Invoke(lesson);
            Until(delegate { return Visible("TypingTape") && Name("TypingCount").StartsWith("0/"); },
                "the number-row exercise starts empty");
            char digit = Name("TypingTape")[0];
            Check(digit >= '0' && digit <= '9', "the exercise starts with a digit");
            int[] scans = { 0x52, 0x4f, 0x50, 0x51, 0x4b, 0x4c, 0x4d, 0x47, 0x48, 0x49 };
            var numeral = new Stroke(scans[digit - '0'], false);
            Send(new[] { numeral.Down(), numeral.Up() });
            Until(delegate { return Name("TypingCount").StartsWith("1/"); }, "the physical keypad enters the digit");
            Invoke("PracticeStop");
            Until(delegate { return Visible("TypingCatalog-EN"); }, "the keypad exercise finishes");
            var after = ReadTypingKeyMap("EN");
            string pad = "NumPad" + digit;
            string target = byTarget ? digit.ToString() : pad;
            string other = byTarget ? pad : digit.ToString();
            Check(after[target][0] == before[target][0] + 1 && after[target][1] == before[target][1] + 1 &&
                  after[other].SequenceEqual(before[other]),
                "keypad input counts once on " + target + " and leaves " + other + " unchanged");
        }
        finally
        {
            SendMessage(trainer, 0x50, IntPtr.Zero, previous);
            FocusProbeWindow();
            SetProbeNumLock(restoreNumLock);
            Focus();
        }
    }

    private static void CheckTypingKeyMap(string physical, char russianCaption, int[] before)
    {
        Invoke("ReferenceNav-progress");
        Invoke("TypingProgress-RU");
        string key = "TypingProgressKey-" + physical;
        Until(delegate { return Visible(key) && Name(key).Contains("верно"); }, "the actual RU keystroke appears on its physical key");
        string russian = Name(key);
        int[] after = KeyMapCounts(russian);
        Check(after[0] == before[0] + 1 && after[1] == before[1] + 1,
            "a single accepted symbol is persisted once after finishing the lesson");
        Check(russian.StartsWith(russianCaption.ToString(), StringComparison.OrdinalIgnoreCase), "Russian keyboard labels match the active map");
        Invoke(key);
        Check(Name("TypingProgressDetails") == russian, "clicking a cap reads its counts and accuracy");
        CaptureReferenceFrame("ordinary-wpf-typing-progress");
        Invoke("TypingProgress-EN");
        var englishKey = Find(key);
        Check(englishKey.Current.Name.StartsWith(physical, StringComparison.OrdinalIgnoreCase), "the EN switch changes the cap legend");
        englishKey.SetFocus();
        Check(Name("TypingProgressDetails") == englishKey.Current.Name, "keyboard selection reads the EN key details");
        Invoke("TypingProgress-RU");
        Check(Name(key) == russian, "switching languages preserves the Russian figures");
        if (Visible("TypingProgressLayer-symbols"))
        {
            Invoke("TypingProgress-EN");
            Check(Name("TypingProgressKey-1").StartsWith("1", StringComparison.Ordinal), "base map displays the number key");
            Invoke("TypingProgressLayer-symbols");
            Until(delegate { return Name("TypingProgressKey-1").StartsWith("!", StringComparison.Ordinal); },
                "the Shift layer displays the shifted symbol on the same key");
            Invoke("TypingProgressKey-1");
            Check(!Find("TypingProgressWordsOnly").Current.IsEnabled &&
                ((TogglePattern)Find("TypingProgressWordsOnly").GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.Off,
                "Shift layer excludes lowercase-only conversion");
            Check(Find("TypingProgressStartReview").Current.IsEnabled, "symbol exercise can start from the map");
            Invoke("TypingProgressStartReview");
            Until(delegate { return Visible("TypingTape") && Name("TypingCount").StartsWith("0/"); },
                "selected-symbol exercise opens as a new attempt");
            Invoke("PracticeStop");
            Until(delegate { return Visible("TypingProgressLayer-symbols"); }, "closing the selected-key exercise returns to Progress");
            Invoke("TypingProgressLayer-base");
        }
        Chord("Alt+2");
        Until(delegate { return Visible("TypingCatalog-RU"); }, "typing catalog restored after progress");
    }

    private static void CheckClassicKeyboardPresentation(string productVersion)
    {
        Check(Name("HeaderVersion").Contains(productVersion.Split('+')[0]), "the title bar shows the archive version");
        var title = Find(Exists("DashboardBrand") ? "DashboardBrand" : "ReferenceNavigation").Current.BoundingRectangle;
        var version = Find("HeaderVersion").Current.BoundingRectangle;
        Check(version.Left >= title.Right - 1 && version.Width > 0, "version is visible beside the brand");
        var zoom = Find("StudioInterfaceScale");
        Func<string> zoomChoice = delegate
        {
            var selection = (SelectionPattern)Find("StudioInterfaceScale").GetCurrentPattern(SelectionPattern.Pattern);
            return selection.Current.GetSelection().Select(item => item.Current.Name).FirstOrDefault();
        };
        zoom.SetFocus();
        Key("End");
        for (int i = 0; i < 5; i++) Key("Up");
        Check(zoomChoice() == "100%", "100 percent selected in the scale picker");
        var keyboard = Find("LiveHardwareKeyboard");
        keyboard.SetFocus();
        Key("End");
        Key("Up");
        Invoke("ReferenceNav-progress");
        Until(delegate { return Visible("TypingProgressKey-F1") && Visible("TypingProgressKey-NumPad1"); },
            "full-size ANSI profile includes F-row and number pad in Progress");
        CaptureReferenceFrame("ordinary-wpf-ansi-100");

        Invoke("ReferenceNav-settings");
        Find("StudioInterfaceScale").SetFocus();
        Key("End");
        string requestedScale = zoomChoice();
        Check(requestedScale == "125%", "125 percent selected in the scale picker");
        Find("LiveHardwareKeyboard").SetFocus();
        Key("End");
        Invoke("ReferenceNav-progress");
        Until(delegate { return Visible("TypingProgressKey-F1") && !Exists("TypingProgressKey-NumPad1"); },
            "TKL preserves the F-row and removes the number pad");
        Check(Visible("HeaderVersion") && IsWithinLiveClient("TypingProgressKey-Left"),
            "header and navigation keys remain visible at the fitted 125-percent setting");
        // This observer has no application-reported Factor in this view. Report
        // geometry and the requested setting; do not label a fitted estimate actual.
        CaptureRect scaleClient = new CaptureRect(), scaleOuter = new CaptureRect();
        Check(GetClientRect(trainer, out scaleClient) && GetWindowRect(trainer, out scaleOuter), "ordinary scale geometry available");
        var display = System.Windows.Forms.Screen.FromHandle(trainer);
        Console.WriteLine("ORDINARY SCALE requested=" + requestedScale + "; applied=not exposed in this view" +
            "; client-px=" + scaleClient.Right + "x" + scaleClient.Bottom + "; outer-px=" +
            (scaleOuter.Right - scaleOuter.Left) + "x" + (scaleOuter.Bottom - scaleOuter.Top) +
            "; dpi=" + GetDpiForWindow(trainer) + "; display=" + display.Bounds + "; work-area=" + display.WorkingArea);
        CaptureReferenceFrame("ordinary-wpf-tkl-125");

        Invoke("ReferenceNav-settings");
        Find("StudioInterfaceScale").SetFocus();
        Key("Home");
        Find("LiveHardwareKeyboard").SetFocus();
        Key("Home");
    }

    private static void CheckRemovedActivityShortcut()
    {
        Until(delegate { return Visible("TypingCatalog-RU") && Visible("TypingCatalog-EN") &&
            GetForegroundWindow() == trainer; }, "foreground typing catalog before Alt+5");
        Chord("Alt+5");
        int consecutive = 0;
        Until(delegate {
            bool history = Exists("PracticeHistory");
            bool ru = Visible("TypingCatalog-RU"), en = Visible("TypingCatalog-EN");
            bool foreground = GetForegroundWindow() == trainer;
            Console.WriteLine("Alt+5: history={0}, RU={1}, EN={2}, foreground={3}", history, ru, en, foreground);
            Check(!history, "Alt+5 cannot open the removed activity page");
            consecutive = ru && en && foreground ? consecutive + 1 : 0;
            return consecutive >= 2;
        }, "Alt+5 leaves both catalog tabs visible and the trainer active");
    }

    private static void CheckLockedShell(Version applicationVersion, string productVersion)
    {
        CaptureTypingPalette("ordinary-wpf-locked-catalog", false, false);
        Check(!Exists("ReferenceMenu"), "the right-hand dropdown was removed");
        Invoke("ReferenceNavigation");
        Until(delegate { return FindNavigationItem("ReferenceNav-settings") != null; }, "settings are in the main menu");
        Check(FindNavigationItem("ReferenceNav-history") == null && FindNavigationItem("HomeAppearance") == null,
            "the main menu offers three training modes and permanent dark appearance");
        bool hasKeyMap = FindNavigationItem("ReferenceNav-progress") != null;
        Dictionary<string, int[]> baseline = null;
        if (applicationVersion >= new Version(2, 8, 5)) Check(hasKeyMap, "left menu includes typing progress");
        var mode = FindNavigationItem("ReferenceNav-keys").Current.BoundingRectangle;
        var settings = FindNavigationItem("ReferenceNav-settings").Current.BoundingRectangle;
        Check(settings.Top > mode.Bottom + 8, "the settings group has visible separation from training modes");
        if (applicationVersion >= new Version(2, 6, 9))
        {
            var version = FindNavigationItem("ReferenceNav-version");
            string releaseLabel = (productVersion ?? "").Split('+')[0];
            bool preview = releaseLabel.StartsWith(applicationVersion + "-beta.", StringComparison.Ordinal);
            Check(version != null && version.Current.Name == "Версия " + (preview ? releaseLabel : applicationVersion.ToString()),
                "left menu shows the running version");
            var updates = FindNavigationItem("ReferenceNav-updates");
            Check(updates != null, "updates are accessible from the left menu");
            if (preview) Check(updates.Current.ItemStatus.Contains("Установка вручную"), "a beta stays out of automatic updates");
            if (hasUpdatedCatalogs)
            {
                Check(updates.Current.Name == "Обновления" && updates.Current.ItemStatus.Length > 0 &&
                    FindNavigationItem("ReferenceNav-components") == null, "refresh has an accessible status and dictionaries are in Settings");
                Invoke("ReferenceNav-settings");
                if (applicationVersion >= new Version(2, 9, 29))
                    Until(delegate { return Visible("StudioInterfaceScale"); }, "current settings page is ready for evidence");
                if (Visible("HeaderVersion")) CheckClassicKeyboardPresentation(productVersion);
                if (Visible("StudioInterfaceScale"))
                {
                    if (!storyAuditSettingsCaptured) { CaptureReferenceFrame("p33-settings"); storyAuditSettingsCaptured = true; }
                    var zoom = Find("StudioInterfaceScale");
                    double headerHeight = Find("ReferenceNavigation").Current.BoundingRectangle.Height;
                    zoom.SetFocus();
                    Key("Home");
                    Key("Down");
                    Until(delegate { return Find("ReferenceNavigation").Current.BoundingRectangle.Height < headerHeight * .8; },
                        "60 percent scales the application header along with settings");
                    Find("StudioInterfaceScale").SetFocus();
                    Key("Home");
                    Until(delegate { return Find("ReferenceNavigation").Current.BoundingRectangle.Height >= headerHeight * .96; },
                        "automatic scaling restores the comfortable viewport");
                }
                Invoke("StudioDictionaries");
            }
            else Invoke("ReferenceNav-components");
            Until(delegate { return Visible("ReviewDictionaryInstall-RU") && Visible("ReviewDictionaryInstall-EN"); },
                "both optional dictionaries have a local file action");
            Check(!Exists("ReviewDictionaryRemove-RU") && !Exists("ReviewDictionaryRemove-EN"),
                "the builtin dictionaries need no install");
            Chord("Alt+2");
            Until(delegate { return Visible("TypingCatalog-RU"); }, "the components page returns to typing");
        }
        else Key("Esc");
        if (hasKeyMap) baseline = ReadTypingKeyMap("RU");
        CheckRemovedActivityShortcut();
        Invoke("TypingCatalog-RU");
        CaptureTypingPalette("ordinary-wpf-locked-russian-catalog", false, false);
        uint pid;
        uint thread = GetWindowThreadProcessId(trainer, out pid);
        IntPtr previous = GetKeyboardLayout(thread);
        try
        {
            SetNativeLessonLayout(thread, "00000419", 0x0419);
            Invoke("TypingRow-lesson:stamina-ru-1");
            Until(delegate { return Visible("TypingTape"); }, "Russian typing starts");
            ExpectTypingTheme("RU");
            CaptureTypingPalette("ordinary-wpf-locked-russian-lesson", !hasCuratedPractice, true);
            Invoke("ReferenceNavigation");
            Until(delegate { return FindNavigationItem("ReferenceNav-settings") != null; }, "dark main menu opens over Russian typing");
            CaptureReferenceFrame("ordinary-wpf-locked-russian-menu");
            Key("Esc");
            string physical = "";
            char expected = ' ';
            if (hasKeyMap)
            {
                expected = Name("TypingTape")[0];
                const string russian = "ёйцукенгшщзхъфывапролджэячсмитьбю";
                const string english = "`qwertyuiop[]asdfghjkl;'zxcvbnm,.";
                int index = russian.IndexOf(char.ToLowerInvariant(expected));
                Check(index >= 0, "the first Russian lesson opens with a letter");
                physical = char.ToUpperInvariant(english[index]).ToString();
                string count = Name("TypingCount");
                Send(Character(char.IsUpper(expected) ? physical[0] : english[index]));
                Until(delegate { return Name("TypingCount") != count; }, "real RU keystroke reaches the practice engine");
            }
            Invoke("PracticeStop");
            Until(delegate { return Visible("TypingCatalog-RU"); }, "finish restores the dark catalog");
            CaptureTypingPalette("ordinary-wpf-locked-russian-return", false, false);
            if (hasKeyMap) CheckTypingKeyMap(physical, expected, baseline[physical]);
            Invoke("TypingCatalog-free");
            if (!hasCuratedPractice)
            {
                OpenTypingCatalogRow("TypingRow-Digits");
                Until(delegate { return Visible("TypingTape"); }, "neutral digit practice starts from the Russian course");
                ExpectTypingTheme("EN");
                Send(Character(Name("TypingTape")[0]));
                ExpectTypingTheme("EN");
                CaptureTypingPalette("ordinary-wpf-locked-digits", false, true);
                Invoke("PracticeStop");
                Until(delegate { return Visible("TypingCatalog-free"); }, "neutral practice returns to the catalog");
            }
            if (hasDedicatedShortcuts)
            {
                CheckTextPracticeOnly();
                CaptureTypingPalette("ordinary-wpf-amber-practice", false, false);
            }
            else
            {
                OpenTypingCatalogRow("TypingRow-WordsDigitsHotkeys");
                Until(delegate { return Visible("TypingTape"); }, "Russian text with command steps opens");
                const string russian = "йцукенгшщзхъфывапролджэячсмитьбюё";
                const string english = "qwertyuiop[]asdfghjkl;'zxcvbnm,.`";
                bool cyrillic = false;
                for (int i = 0; i < 80 && !Name("TypingTape").StartsWith("⟦"); i++)
                {
                    char target = Name("TypingTape")[0];
                    int key = russian.IndexOf(target);
                    if (key >= 0) { ExpectTypingTheme("RU"); cyrillic = true; }
                    Send(Character(key >= 0 ? english[key] : target));
                }
                Check(cyrillic && Name("TypingTape").StartsWith("⟦"), "mixed typing reaches a command after actual Russian text");
                ExpectTypingTheme("EN");
                CaptureTypingPalette("ordinary-wpf-locked-command-after-russian", false, true);
                Invoke("PracticeStop");
                Until(delegate { return Visible("TypingCatalog-free"); }, "command practice returns to its dark catalog");
            }
        }
        finally { SendMessage(trainer, 0x50, IntPtr.Zero, previous); }
        Invoke("ReferenceNav-settings");
        Until(delegate { return Visible("LiveHardwareKeyboard"); }, "settings page opens from the consolidated menu");
        Check(!Exists("StudioLightTheme"), "settings contain no manual appearance switch");
        CaptureTypingPalette("ordinary-wpf-locked-settings", false, false);
        Chord("Alt+2");
        Invoke("TypingCatalog-lessons");
        Invoke("TypingCatalog-EN");
    }

    private static void CheckTypingThemePolicy()
    {
        ExpectTypingTheme("EN");
        Invoke("ReferenceMenu");
        Until(delegate { return FindNavigationItem("StudioMenuSettings") != null; }, "typing utility menu is open");
        Check(FindNavigationItem("HomeAppearance") == null, "utility menu has no manual palette choice in Typing");
        Key("Esc");
        Until(delegate { return FindNavigationItem("StudioMenuSettings") == null; }, "typing utility menu closes");
        Check(Name("TypingCatalog-RU") == "RU" && Name("TypingCatalog-EN") == "EN", "course selector uses the short RU / EN labels");
        CaptureTypingPalette("ordinary-wpf-theme-en-catalog", false, false);

        Invoke("TypingCatalog-RU");
        Until(delegate { return Visible("TypingRow-lesson:stamina-ru-1"); }, "the RU segment opens the Russian course");
        ExpectTypingTheme("RU");
        Check(Find("TypingCatalog-RU").Current.ItemStatus == "Выбрана", "the RU segment exposes its selected state");
        CaptureTypingPalette("ordinary-wpf-theme-ru-catalog", true, false);
        uint pid;
        uint thread = GetWindowThreadProcessId(trainer, out pid);
        IntPtr previous = GetKeyboardLayout(thread);
        try
        {
            SetNativeLessonLayout(thread, "00000419", 0x0419);
            Invoke("TypingRow-lesson:stamina-ru-1");
            Until(delegate { return Visible("TypingTape") && Name("TypingCount").StartsWith("0/"); }, "ordinary Russian lesson starts clean");
            ExpectTypingTheme("RU");
            CaptureTypingPalette("ordinary-wpf-theme-ru-desk", true, true);
            const string russian = "йцукенгшщзхъфывапролджэячсмитьбюё";
            const string english = "qwertyuiop[]asdfghjkl;'zxcvbnm,.`";
            int index = russian.IndexOf(Name("TypingTape")[0]);
            Check(index >= 0, "Russian lesson presents Cyrillic glyphs");
            Send(Character(english[index]));
            Until(delegate { return Name("TypingCount").StartsWith("1/"); }, "Russian key moves the ordinary ribbon");
            CaptureReferenceFrame("ordinary-wpf-theme-ru-hit");
            string before = Path.Combine(evidenceDirectory, "ordinary-wpf-theme-ru-desk.png");
            string after = Path.Combine(evidenceDirectory, "ordinary-wpf-theme-ru-hit.png");
            using (var idle = new Bitmap(before))
            using (var hit = new Bitmap(after))
            {
                int trailChanges = 0;
                for (int y = hit.Height * 3 / 10; y < hit.Height * 3 / 4; y++)
                    for (int x = 8; x < hit.Width / 13; x++)
                    {
                        var a = idle.GetPixel(x, y);
                        var b = hit.GetPixel(x, y);
                        if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 30) trailChanges++;
                    }
                Check(trailChanges > 6, "a real Russian keystroke changes the colored trails on the light lesson");
            }
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            ExpectTypingTheme("RU");
            Key("F10");
            Until(delegate { return Visible("TypingChoose"); }, "interrupted Russian lesson shows results");
            ExpectTypingTheme("RU");
            Invoke("TypingChoose");
        }
        finally { SendMessage(trainer, 0x50, IntPtr.Zero, previous); }
        Chord("Alt+1");
        Until(delegate { return Visible("HomeDashboard"); }, "leave forced Typing palette");
        CaptureTypingPalette("ordinary-wpf-theme-global", false, false);
        Invoke("ReferenceMenu");
        Until(delegate { return FindNavigationItem("HomeAppearance") != null; }, "manual appearance is back in Live");
        var option = FindNavigationItem("HomeAppearance");
        Check(option.Current.Name == "Включить светлую тему", "forced Russian palette leaves the saved global preference dark");
        ((InvokePattern)option.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Until(delegate { return FindNavigationItem("HomeAppearance") == null; }, "after changing the global theme, the menu closes");
        Chord("Alt+2");
        Invoke("TypingCatalog-EN");
        ExpectTypingTheme("EN");
        Invoke("TypingCatalog-free");
        ExpectTypingTheme("EN");
        OpenTypingCatalogRow("TypingRow-Russian");
        Until(delegate { return Visible("TypingTape"); }, "Russian practice card launches from the English-themed mixed catalog");
        ExpectTypingTheme("RU");
        Key("F10");
        Until(delegate { return Visible("TypingChoose"); }, "Russian practice reaches results");
        Invoke("TypingChoose");
        ExpectTypingTheme("EN");
        Chord("Alt+1");
        Until(delegate { return Visible("HomeDashboard"); }, "return from practice to light Live");
        CaptureTypingPalette("ordinary-wpf-theme-global-light", true, false);
        Invoke("ReferenceMenu");
        Until(delegate { return FindNavigationItem("HomeAppearance") != null; }, "manual appearance returns after practice");
        option = FindNavigationItem("HomeAppearance");
        Check(option.Current.Name == "Включить тёмную тему", "forced English palette leaves the saved global preference light");
        ((InvokePattern)option.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Until(delegate { return FindNavigationItem("HomeAppearance") == null; }, "reset the isolated global palette");
        Chord("Alt+2");
        Invoke("TypingCatalog-lessons");
        ExpectTypingTheme("EN");
    }

    private static void CheckBilingualSession(bool hasTrainingHistory, bool hasFocusRouting, bool hasTypingThemes, bool hasThemeTransitions, bool sentencePractice)
    {
        uint pid;
        uint thread = GetWindowThreadProcessId(trainer, out pid);
        IntPtr previous = GetKeyboardLayout(thread);
        try
        {
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            Invoke("TypingCatalog-free");
            Until(delegate { return Exists("TypingRow-Bilingual") && Exists(hasCuratedPractice ? "TypingGroup-reading" : "TypingRow-English"); },
                "the Practice catalog opens to bilingual typing and text");
            RevealTypingCatalogItem("TypingRow-Project");
            Check(Name("TypingRow-Project").Contains("Python"), "the same Practice catalog has a Python card");
            RevealTypingCatalogItem("TypingRow-Bilingual");
            Find("TypingRow-Bilingual").SetFocus();
            var parameters = (ExpandCollapsePattern)Find("TypingParameters").GetCurrentPattern(ExpandCollapsePattern.Pattern);
            parameters.Expand();
            Select("TypingLevel", 1);
            parameters.Collapse();
            Find("TypingRow-Bilingual").SetFocus();
            Key("Enter");
            Until(delegate { return Visible("TypingLayoutCue") && Name("TypingLayoutCue").EndsWith("EN"); },
                "bilingual lesson starts using the current Windows layout");
            if (hasTypingThemes)
            {
                ExpectTypingTheme("EN");
                CaptureTypingPalette("ordinary-wpf-theme-en-desk", false, true);
            }
            string countBeforePicker = Name("TypingCount");
            Invoke("TypingErrorPauseControl");
            Until(delegate { return Visible("TypingDuration-0"); }, "duration selector opens inside the lesson");
            Key("Esc");
            Until(delegate { return !Visible("TypingDuration-0") && Visible("TypingTape"); }, "Escape dismisses duration selector");
            Invoke("TypingErrorPauseControl");
            Invoke("TypingDuration-0");
            Until(delegate { return Name("TypingErrorPauseControl").Contains("выкл") && Name("TypingCount") == countBeforePicker; },
                "turning off a penalty keeps this lesson and its position");
            Invoke("TypingErrorPauseControl");
            if (hasFocusRouting)
            {
                FocusProbeWindow();
                Until(delegate { return Visible("PracticePauseTitle") && !Visible("TypingDuration-0"); },
                    "real foreground loss converts the open duration selector to an explicit pause");
                Focus();
                Check(Visible("PracticePauseTitle") && Name("TypingCount") == countBeforePicker,
                    "returning from another window preserves the typing pause and position");
                Key("Space");
                Until(delegate { return !Visible("PracticePauseTitle") && Find("TypingTape").Current.IsEnabled; },
                    "explicit continuation restores the typing surface");

                Invoke("TypingErrorPauseControl");
                Find("TypingDuration-3").SetFocus();
                var enter = Parse("Enter").Single();
                try
                {
                    Send(new[] { enter.Down(), enter.Down() });
                    Check(Visible("TypingDuration-3") && !Visible("PracticePauseTitle"),
                        "holding Enter keeps input in the selector until release");
                }
                finally { Send(new[] { enter.Up() }); }
                Until(delegate { return !Visible("TypingDuration-3") && !Visible("PracticePauseTitle") &&
                    Name("TypingErrorPauseControl").Contains("3 с") && Name("TypingCount") == countBeforePicker; },
                    "selector submission resumes typing exactly once at the same position");
                Check(!Visible("TypingRecoveryCountdown"), "selector input did not create an error");
                foreach (string aid in new[] { "TypingToggleKeyboard", "TypingToggleHands", "TypingToggleMistakes" })
                {
                    if (!Find(aid).Current.IsEnabled) continue;
                    Invoke(aid);
                    Invoke(aid);
                    Check(!Visible("PracticePauseTitle") && Name("TypingCount") == countBeforePicker,
                        aid + " preserves the active typing task");
                }
            }
            else Invoke("TypingDuration-3");
            string tape = Name("TypingTape");
            string opening = tape.Remove(1, 1);
            if (sentencePractice)
                Check(Regex.IsMatch(opening, @"^[A-Z][^.]+\. [А-ЯЁ]"), "an English sentence leads into a capitalized Russian sentence");
            else Check(opening.Split(' ')[0].Length > 2, "the older practice starts with a word");
            for (int i = 0; i < 120 && !Name("TypingLayoutCue").StartsWith("Переключите"); i++)
            {
                char expected = Name("TypingTape")[0];
                int before = int.Parse(Name("TypingCount").Split('/')[0]);
                Send(Character(expected));
                Until(delegate { return int.Parse(Name("TypingCount").Split('/')[0]) == before + 1; }, "accepted English key");
            }
            Check(Name("TypingLayoutCue").EndsWith("RU"), "the Russian passage requests a real switch");
            if (hasThemeTransitions)
            {
                ExpectTypingTheme("RU");
                CaptureTypingPalette(hasCuratedPractice ? "ordinary-wpf-theme-bilingual-russian-dark" : "ordinary-wpf-theme-bilingual-light",
                    !hasCuratedPractice, true);
            }
            string count = Name("TypingCount");
            Key("Esc");
            Until(delegate { return Visible("PracticePauseTitle"); }, "Escape opens central pause");
            var field = Find("TypingTape").Current.BoundingRectangle;
            var title = Find("PracticePauseTitle").Current.BoundingRectangle;
            Check(!Find("TypingTape").Current.IsEnabled && title.Height > 30 && title.Left < field.Right && title.Right > field.Left,
                "input disabled with a large pause title in the working area");
            Key("A");
            Check(Name("TypingCount") == count, "paused input leaves the exercise untouched");
            Key("Space");
            Until(delegate { return !Visible("PracticePauseTitle") && Find("TypingTape").Current.IsEnabled; }, "space resumes the same task");
            char target = Name("TypingTape")[0];
            Check(RussianLetters.IndexOf(char.ToLowerInvariant(target)) >= 0 && (!sentencePractice || char.IsUpper(target)),
                "a Russian letter follows the switch prompt");
            var fieldBeforeMistake = Find("TypingTape").Current.BoundingRectangle;
            Send(RussianCharacter(target));
            Check(Name("TypingCount") == count, "the same physical key on EN cannot advance the RU exercise");
            Until(delegate { return Visible("TypingRecoveryCountdown"); }, "wrong-layout glyph starts the typing challenge");
            bool timedPanel = Visible("TypingRecoveryTitle") && Name("TypingRecoveryTitle") == "Пауза после ошибки";
            bool waitsForSymbol = timedPanel && !Visible("TypingRecoveryResume");
            if (timedPanel)
            {
                string firstTick = Name("TypingRecoveryCountdown");
                string firstRing = Find("TypingRecoveryCountdown").Current.ItemStatus;
                int remaining;
                Check(int.TryParse(firstTick, out remaining) && remaining > 0 || firstTick.StartsWith("Осталось "),
                    "the modal announces the remaining whole seconds");
                Key("Space");
                Check(Visible("TypingRecoveryTitle") && Name("TypingCount") == count, "a Space during countdown is consumed");
                Until(delegate { return Name("TypingRecoveryCountdown") != firstTick; }, "the visible countdown ticks in place");
                if (firstRing.EndsWith("%", StringComparison.Ordinal))
                {
                    string remainingRing = Find("TypingRecoveryCountdown").Current.ItemStatus;
                    Check(int.Parse(remainingRing.TrimEnd('%')) < int.Parse(firstRing.TrimEnd('%')), "the countdown arc loses length");
                }
            }
            if (hasTrainingHistory)
                Check((waitsForSymbol || Name("TypingRecoveryCountdown").StartsWith("Осталось")) &&
                      fieldBeforeMistake.Equals(Find("TypingTape").Current.BoundingRectangle),
                    "the countdown announces its time without moving the ribbon");
            if (Visible("TypingRecoveryTitle"))
                Check(!Find("TypingTape").Current.IsEnabled && (waitsForSymbol || !Find("TypingRecoveryResume").Current.IsEnabled),
                    "the recovery panel gates input and the continue action during the countdown");
            var fieldBeforeSwitch = Find("TypingTape").Current.BoundingRectangle;
            var cueBeforeSwitch = Find("TypingLayoutCue").Current.BoundingRectangle;
            SetNativeLessonLayout(thread, "00000419", 0x0419);
            Until(delegate { return Name("TypingLayoutCue") == "Печатайте в раскладке RU"; }, "layout hint follows Windows");
            if (hasTypingThemes) ExpectTypingTheme(hasLockedShell ? "RU" : "EN");
            Check(fieldBeforeSwitch.Equals(Find("TypingTape").Current.BoundingRectangle) &&
                  cueBeforeSwitch.Equals(Find("TypingLayoutCue").Current.BoundingRectangle),
                "switching the layout leaves the cue and typing field at the same positions");
            if (waitsForSymbol)
            {
                Check(!WaitForTypingRecovery(false), "the countdown switches to the expected-symbol gate");
                Key("Space");
                Check(Name("TypingCount") == count && Visible("TypingRecoveryReady"), "an unrelated Space does not advance or restart the clock");
            }
            else if (timedPanel)
            {
                Check(WaitForTypingRecovery(false) && Name("TypingRecoveryCountdown") == "Нажмите пробел, чтобы продолжить",
                    "the ready state stays on the same error modal");
                Key("Space");
                Until(delegate { return !Visible("TypingErrorPause"); }, "a fresh Space closes the error modal");
                Check(Name("TypingCount") == count, "resuming leaves the typing cursor on the missed symbol");
            }
            else if (!WaitForTypingRecovery())
            {
                Key("Space");
                Check(Name("TypingCount") == count && Visible("TypingRecoveryReady"), "legacy recovery waits for the intended symbol");
            }
            Send(RussianCharacter(target));
            Until(delegate { return Name("TypingCount") != count; }, "Russian physical input accepted after the switch");
            Check(!Visible("TypingErrorPause") && !Visible("TypingRecoveryReady"), "input continues after the recovery pause");
            if (hasThemeTransitions)
            {
                for (int i = 0; i < 120 && !Name("TypingLayoutCue").StartsWith("Переключите"); i++)
                {
                    char next = Name("TypingTape")[0];
                    Check(RussianLetters.IndexOf(char.ToLowerInvariant(next)) >= 0 || " .,".Contains(next),
                        "the active Russian text stays typeable during the transition");
                    int before = int.Parse(Name("TypingCount").Split('/')[0]);
                    Send(RussianCharacter(next));
                    Until(delegate { return int.Parse(Name("TypingCount").Split('/')[0]) == before + 1; }, "accepted Russian key");
                }
                Check(Name("TypingLayoutCue").EndsWith("EN"), "the following English passage requests a second layout switch");
                ExpectTypingTheme("EN");
                CaptureTypingPalette("ordinary-wpf-theme-bilingual-dark", false, true);
                var afterSecondFlip = Find("TypingTape").Current.BoundingRectangle;
                Check(fieldBeforeSwitch.Equals(afterSecondFlip), "both palette changes preserve the typing ribbon geometry");
                SetNativeLessonLayout(thread, "00000409", 0x0409);
                Until(delegate { return Name("TypingLayoutCue") == "Печатайте в раскладке EN"; }, "second layout hint follows Windows");
                int beforeEnglish = int.Parse(Name("TypingCount").Split('/')[0]);
                Send(Character(Name("TypingTape")[0]));
                Until(delegate { return int.Parse(Name("TypingCount").Split('/')[0]) == beforeEnglish + 1; }, "English input resumes after both transitions");
            }
            Key("F8");
            Invoke("PracticePauseFinish");
            if (hasTrueType) Until(delegate { return Exists("TypingCatalog-free") && Find("TypingCatalog-free").Current.ItemStatus == "Открыта"; }, "finish from pause returns to practice");
            else
            {
                Until(delegate { return Visible("TypingChoose"); }, "finish from pause");
                if (hasTypingThemes) ExpectTypingTheme("EN");
                Invoke("TypingChoose");
            }
        }
        finally { SendMessage(trainer, 0x50, IntPtr.Zero, previous); }
    }

    private static void CheckCodePractice(bool hasWordCompletion, bool hasPythonLevels)
    {
        uint pid;
        uint thread = GetWindowThreadProcessId(trainer, out pid);
        IntPtr previous = GetKeyboardLayout(thread);
        try
        {
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            Invoke("TypingCatalog-free");
            if (hasPythonLevels)
            {
                RevealTypingCatalogItem("PythonDifficulty-Project", fullyVisible: true);
                Select("PythonDifficulty-Project", 0);
                RevealTypingCatalogItem("PythonDifficulty-CodeMixed", fullyVisible: true);
                Select("PythonDifficulty-CodeMixed", 2);
                Check(PythonCardDifficulty("Project") == "Базовый" && PythonCardDifficulty("CodeMixed") == "Сложный",
                    "each Python card keeps its own visible difficulty");
            }
            OpenTypingCatalogRow("TypingRow-Project");
            Until(delegate { return Visible("CodePracticeTape") && Visible("CodePracticeTitle"); },
                "Python opens in the four-row terminal");
            var terminal = Find("CodePracticeTape");
            string[] lines = terminal.Current.HelpText.Split('\n');
            Check(lines.Length == 4 && lines[0].Length > 0 && !Exists("TypingTape"),
                "the terminal contains four physical source rows instead of the normal ribbon");
            if (hasPythonLevels)
                Check(Name("TypingLayoutLabel").Contains("Базовый") &&
                    lines.All(line => Regex.IsMatch(line, @"^[A-Za-z :()]*$")),
                    "the base Python card opens the level restricted to words, colon and parentheses");
            var area = terminal.Current.BoundingRectangle;
            if (!Name("TypingErrorPauseControl").Contains("выкл"))
            {
                Invoke("TypingErrorPauseControl");
                Invoke("TypingDuration-0");
            }
            Key("Enter");
            Check(Find("CodePracticeTape").Current.ItemStatus.StartsWith("Строка 1,"),
                "an early Enter cannot move the viewport");
            if (hasSharedWorkoutPaint) EnableWorkoutPaint();
            foreach (char character in lines[0]) Send(Character(character));
            Until(delegate { return Name("CodePracticeTape").EndsWith("Enter"); }, "the complete row waits for Enter");
            Key("Enter");
            Until(delegate { return Find("CodePracticeTape").Current.ItemStatus.StartsWith("Строка 2,"); },
                "Enter commits the line");
            if (hasSharedWorkoutPaint)
            {
                ExpectWorkoutPaintMarks(lines[0].Length + 1);
                Invoke("TypingPaintToggle");
            }
            var advanced = Find("CodePracticeTape");
            Check(advanced.Current.HelpText.Split('\n').Take(3).SequenceEqual(lines.Skip(1)) &&
                area.Equals(advanced.Current.BoundingRectangle), "the code viewport slides while retaining its size and indentation");
            CaptureReferenceFrame("ordinary-wpf-code-practice");
            Key("Esc");
            Until(delegate { return Visible("PracticePauseTitle"); }, "code practice can pause");
            Key("Esc");
            Until(delegate { return Visible("TypingCatalog-free"); }, "code practice returns to its catalog");

            RevealTypingCatalogItem("TypingRow-CodeAssist");
            Check(!Exists("TypingTrueType-CodeAssist"), "the assisted Python card has no conflicting True Type action");
            if (hasWordCompletion)
            {
                RevealTypingCatalogItem("TypingCodeLibrary");
                Select("TypingCodeLibrary", 1);
                Invoke("TypingRow-CodeAssist");
                Until(delegate { return Visible("CodePracticeTape") && Name("TypingLayoutLabel").Contains("NumPy"); },
                    "the library selector starts the same code exercise with NumPy");
                Invoke("PracticeStop");
                Until(delegate { return Visible("TypingCatalog-free"); }, "NumPy returns to the practice catalog");
                RevealTypingCatalogItem("TypingCodeLibrary");
                Select("TypingCodeLibrary", 0);
                if (hasPythonLevels)
                {
                    RevealTypingCatalogItem("PythonDifficulty-CodeAssist", fullyVisible: true);
                    Select("PythonDifficulty-CodeAssist", 1);
                    Check(PythonCardDifficulty("CodeAssist") == "Средний" && PythonCardDifficulty("Project") == "Базовый" &&
                        PythonCardDifficulty("CodeMixed") == "Сложный", "the assisted Python level is independent of the other cards");
                    var parameters = (ExpandCollapsePattern)Find("TypingParameters").GetCurrentPattern(ExpandCollapsePattern.Pattern);
                    parameters.Expand();
                    Check(SelectionName("TypingLevel") == "Средний", "the card and advanced options share one saved difficulty");
                    parameters.Collapse();
                }
                else
                {
                    Find("TypingRow-CodeAssist").SetFocus();
                    var parameters = (ExpandCollapsePattern)Find("TypingParameters").GetCurrentPattern(ExpandCollapsePattern.Pattern);
                    parameters.Expand();
                    Select("TypingLevel", 0);
                    parameters.Collapse();
                }
            }
            if (hasPythonLevels) OpenAssistedListExample();
            else OpenAssistedPython();
            string initial = Name("TypingCount");
            Key("Right");
            Check(Name("TypingCount") == initial, "Right cannot skip ordinary source characters");
            if (hasWordCompletion) CheckEditorSuggestions();
            Invoke("PracticeStop");
            Until(delegate { return Visible("TypingCatalog-free"); }, "the finish action restores the practice catalog");
            if (hasPythonLevels)
            {
                OpenTypingCatalogRow("TypingRow-CodeMixed");
                Until(delegate { return Visible("CodePracticeTape") && Name("TypingLayoutLabel").Contains("Сложный"); },
                    "the bilingual Python card applies its saved advanced level");
                Invoke("PracticeStop");
                Until(delegate { return Visible("TypingCatalog-free"); }, "advanced Python returns to the practice catalog");
                const string difficulty = "PythonDifficulty-CodeMixed";
                RevealTypingCatalogItem(difficulty, fullyVisible: true);
                Until(delegate
                {
                    // Catalog reconstruction and scroll/focus restoration can replace
                    // the visible combo before UI Automation attaches to the new peer.
                    if (!Visible(difficulty)) return false;
                    try
                    {
                        if (SelectionName(difficulty) == "Базовый") return true;
                        Select(difficulty, 0);
                        return SelectionName(difficulty) == "Базовый";
                    }
                    catch (ElementNotAvailableException) { return false; }
                    catch (InvalidOperationException failure)
                    {
                        if (failure.Message == "Missing UI element " + difficulty) return false;
                        throw;
                    }
                }, "the rebuilt Python card can restore its basic difficulty");
            }
        }
        finally { SendMessage(trainer, 0x50, IntPtr.Zero, previous); }
    }

    private static string SelectionName(string id)
    {
        var selection = (SelectionPattern)Find(id).GetCurrentPattern(SelectionPattern.Pattern);
        return selection.Current.GetSelection().Single().Current.Name;
    }

    private static string PythonCardDifficulty(string mode)
    {
        return SelectionName("PythonDifficulty-" + mode);
    }

    private static void OpenAssistedPython()
    {
        OpenTypingCatalogRow("TypingRow-CodeAssist");
        Until(delegate { return Visible("CodePracticeTape") &&
            Find("CodePracticeTape").Current.ItemStatus.Contains("автодополнение"); }, "the separate assisted mode opens");
    }

    private static void OpenAssistedListExample()
    {
        // The intermediate bank contains several list exercises and the
        // launcher rotates the first exercise so this search is bounded.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            OpenAssistedPython();
            Check(Name("TypingLayoutLabel").Contains("Средний"), "the assisted Python card applies its saved intermediate level");
            if (Find("CodePracticeTape").Current.HelpText.Contains(".count(")) return;
            Invoke("PracticeStop");
            Until(delegate { return Visible("TypingCatalog-free"); }, "a fresh example comes from the same Python card");
        }
        throw new InvalidOperationException("No list.count exercise was displayed during the intermediate rotation.");
    }

    private static int EditorColumn()
    {
        string status = Find("CodePracticeTape").Current.ItemStatus;
        var column = Regex.Match(status, @"столбец (\d+)");
        if (!column.Success) throw new InvalidOperationException("The terminal must expose its current column.");
        return int.Parse(column.Groups[1].Value) - 1;
    }

    private static void CheckEditorSuggestions()
    {
        int dot = -1;
        for (int line = 0; line < 12; line++)
        {
            string current = Find("CodePracticeTape").Current.HelpText.Split('\n')[0];
            dot = current.IndexOf(".count(", StringComparison.Ordinal);
            int limit = dot < 0 ? current.Length : dot + 2;
            for (int column = EditorColumn(); column < limit; column++)
                Send(Character(current[column]));
            if (dot >= 0) break;
            Key("Enter");
        }
        Check(dot >= 0, "the current exercise illustrates ambiguous list methods");
        Func<string, bool> selected = item => Find("CodePracticeTape").Current.ItemStatus.EndsWith("Выбрано: " + item, StringComparison.Ordinal);
        Until(delegate { return selected("clear"); }, "typing a single c lists clear, copy and count");
        Check(Find("CodePracticeTape").Current.ItemStatus.Contains("clear, copy, count"), "all three matching methods are exposed");
        CaptureReferenceFrame("ordinary-wpf-code-suggestions");
        Key("Down");
        Until(delegate { return selected("copy"); }, "Down chooses another candidate without typing");
        Key("Up");
        Until(delegate { return selected("clear"); }, "Up restores the first candidate");
        string before = Name("TypingCount");
        Key("Tab");
        Until(delegate { return Name("CodePracticeTape").Contains("Backspace"); }, "an early Tab inserts a wrong word for correction");
        Check(Name("TypingCount") == before && EditorColumn() == dot + 6, "the rejected word is drawn without accepting any new letters");
        CaptureReferenceFrame("ordinary-wpf-code-completion-error");
        for (int i = 0; i < 4; i++) Key("Backspace");
        Until(delegate { return EditorColumn() == dot + 2 && selected("clear"); }, "Backspace preserves the manually typed c");
        Send(Character('o'));
        Send(Character('u'));
        Until(delegate { return selected("count"); }, "typing cou narrows the popup without arrows");
        Key("Tab");
        Until(delegate { return EditorColumn() == dot + 6 && !selected("count"); }, "Tab inserts the remainder of count");

        string row = Find("CodePracticeTape").Current.HelpText.Split('\n')[0];
        for (int col = EditorColumn(); col < row.Length; col++)
        {
            if (Find("CodePracticeTape").Current.AcceleratorKey == "Right")
            {
                Key("Right");
                Until(delegate { return EditorColumn() == col + 1; }, "Right crosses exactly one inserted closer");
                return;
            }
            Send(Character(row[col]));
        }
        throw new InvalidOperationException("The count call failed to generate a matching closer.");
    }

    private static void CheckNavigationCards(bool flow, bool selection)
    {
        RevealTypingCatalogItem("TypingNavigation-EN", true);
        Check(Find("TypingNavigation-EN").Current.ItemStatus == "Выбрана",
            "navigation follows the Practice language");
        Invoke("TypingNavigation-RU");
        Until(delegate { return Find("TypingPractice-RU").Current.ItemStatus == "Выбрана"; },
            "navigation selector also changes the reading language");
        double width = 0, height = 0;
        if (flow) Check(!Exists("TypingRow-ShortsNavigation"), "the old correction ribbon is retired");
        var modes = new List<string> { "ShortsArrows", flow ? "NavigationFlow" : "ShortsNavigation", "navigation-text", "navigation-switch" };
        if (selection) modes.Insert(2, "NavigationSelection");
        foreach (var mode in modes)
        {
            string id = "TypingRow-" + mode;
            RevealTypingCatalogItem(id, true);
            var card = Find(id).Current;
            var bounds = card.BoundingRectangle;
            var pin = Find("Pin-" + (mode.StartsWith("navigation-") ? "navigation-" : "typing-") + mode);
            Check(card.ControlType == ControlType.Button && card.IsKeyboardFocusable &&
                  !String.IsNullOrEmpty(card.HelpText) && !Exists("TypingTrueType-" + mode),
                "accessible navigation card without an unsupported True Type button: " + mode);
            Check(bounds.Contains(pin.Current.BoundingRectangle), "independent pin inside " + mode);
            if (width == 0) { width = bounds.Width; height = bounds.Height; }
            Check(Math.Abs(bounds.Width - width) <= 3 && Math.Abs(bounds.Height - height) <= 3,
                "navigation cards have equal size within pixel rounding: " + mode);
        }
        if (flow)
        {
            OpenTypingCatalogRow("TypingRow-NavigationFlow");
            Until(delegate { return Visible("NavigationFlowStage"); }, "document practice starts");
            bool hidden = !Name("NavigationFlowHint").Contains("Caps") && !Name("NavigationFlowHint").Contains("Ctrl");
            if (hidden) Invoke("TypingToggleKeyboard");
            Until(delegate { return Name("NavigationFlowHint").Contains("Caps") || Name("NavigationFlowHint").Contains("Ctrl"); }, "navigation key hint");
            Check(!Exists("TypingTape"), "document without the old ribbon");
            string start = Name("TypingCount");
            var layer = Name("NavigationFlowHint").Contains("Ctrl") ? Parse("LCtrl").Single() : new Stroke(0x3a, false);
            var arrow = Parse(Name("NavigationFlowHint").Contains("L") ? "L" : "J").Single();
            Send(new[] { layer.Down(), arrow.Down(), arrow.Up(), layer.Up() });
            Until(delegate { return Name("TypingCount") != start; }, "navigation layer moves the document caret");
            if (hidden) Invoke("TypingToggleKeyboard");
            Invoke("PracticeStop");
            Until(delegate { return Exists("NavigationFlowAccuracy"); }, "navigation has its own accuracy");
            Invoke("TypingChoose");
            Until(delegate { return Exists("TypingRow-NavigationFlow"); }, "back to navigation");
        }
        if (selection)
        {
            OpenTypingCatalogRow("TypingRow-NavigationSelection");
            Until(delegate { return Visible("NavigationFlowStage") && Name("NavigationFlowStage").Contains("Вправо"); }, "Shift selection starts to the right");
            bool hidden = !Name("NavigationFlowHint").Contains("Shift");
            if (hidden) Invoke("TypingToggleKeyboard");
            Until(delegate { return Find("NavigationFlowEditor").Current.AcceleratorKey == "Shift+Right"; }, "first Shift gesture");
            string initial = Find("NavigationFlowEditor").Current.ItemStatus;
            Check(initial.Contains(" – ") && initial.Contains(" → "), "anchor, caret and goal are available to UI Automation");
            Chord("Shift+Right");
            Until(delegate { return Find("NavigationFlowEditor").Current.ItemStatus != initial; }, "Shift+Right grows selection");
            var after = Find("NavigationFlowEditor").Current.ItemStatus;
            Check(after.Split('–')[0] == initial.Split('–')[0] && after.Split('→')[1] == initial.Split('→')[1],
                "first selection step keeps the anchor and the destination fixed");
            string start = Name("TypingCount");
            var shift = Parse("RShift").Single();
            var caps = new Stroke(0x3a, false);
            var letter = Parse("L").Single();
            Send(new[] { shift.Down(), caps.Down(), letter.Down(), letter.Up(), caps.Up(), shift.Up() });
            Until(delegate { return Name("TypingCount") != start; }, "right Shift + Caps + L grows selection");
            if (hidden) Invoke("TypingToggleKeyboard");
            Invoke("PracticeStop");
            Until(delegate { return Exists("NavigationFlowAccuracy") && Name("NavigationFlowAccuracy").Contains("Выделение с Shift") &&
                Name("NavigationFlowAccuracy").Contains("100%"); }, "both input paths count toward selection accuracy");
            Invoke("TypingChoose");
            Until(delegate { return Exists("TypingRow-NavigationSelection"); }, "back to selection practice");
        }
        RevealTypingCatalogItem("TypingPractice-EN", true);
        Invoke("TypingPractice-EN");
        Until(delegate { return Find("TypingNavigation-EN").Current.ItemStatus == "Выбрана"; },
            "top language selector restores English for navigation");
    }

    private static void CheckCuratedPractice(bool hasLongWordPractice, bool hasNavigationCards, bool flow, bool selection)
    {
        Invoke("TypingCatalog-lessons");
        Until(delegate { return Visible("TypingCatalog-RU"); }, "the Course language selector is ready");
        Invoke("TypingCatalog-RU");
        Until(delegate { return Visible("TypingCatalog-RU") && Find("TypingCatalog-RU").Current.ItemStatus == "Выбрана"; },
            "Course has selected Russian");
        Check(!Exists("TypingGroup-reading"), "Course no longer includes authored reading panels");
        Invoke("TypingCatalog-free");
        Until(delegate { return Visible("TypingPractice-EN"); }, "the Practice language selector is ready");
        Invoke("TypingPractice-EN");
        string[] curated = { "Project", "CodeAssist", "CodeMixed", "GitBasics", "GitAdvanced",
            "Bilingual", "BilingualDigits", "BilingualSymbols", "lesson:reading-en-words" };
        Until(delegate { return Exists("TypingRow-lesson:reading-en-words"); }, "English Practice has displayed its readings");
        Check(curated.All(id => Exists("TypingRow-" + id)) && !Exists("TypingRow-lesson:reading-ru-words") &&
            !Exists("TypingRow-English") && !Exists("TypingMode"), "Practice contains its shared routes and only the selected readings");
        if (hasLongWordPractice)
            Check(Exists("TypingRow-lesson:reading-en-longwords") && Exists("TypingTrueType-lesson:reading-en-longwords") &&
                !Exists("TypingRow-lesson:reading-ru-longwords"), "English Practice offers its connected long-word text and True Type");
        if (hasNavigationCards) CheckNavigationCards(flow, selection);
        Invoke("TypingCatalog-lessons");
        Until(delegate { return Visible("TypingCatalog-RU"); }, "the Course restores its language selector");
        Check(Find("TypingCatalog-RU").Current.ItemStatus == "Выбрана", "Practice layout has not changed Course");
        Invoke("TypingCatalog-free");
        Until(delegate { return Visible("TypingPractice-EN"); }, "Practice restores its language selector");
        Check(Find("TypingPractice-EN").Current.ItemStatus == "Выбрана", "Practice retains its own layout");
        Invoke("TypingPractice-RU");
        Until(delegate { return Exists("TypingRow-lesson:reading-ru-words"); }, "Russian Practice has displayed its readings");
        Check(Exists("TypingRow-lesson:reading-ru-words") && !Exists("TypingRow-lesson:reading-en-words") &&
            Exists("TypingRow-CodeMixed") && Exists("TypingRow-GitBasics"), "the Practice switch filters only authored readings");
        if (hasLongWordPractice)
            Check(Exists("TypingRow-lesson:reading-ru-longwords") && Exists("TypingTrueType-lesson:reading-ru-longwords") &&
                !Exists("TypingRow-lesson:reading-en-longwords"), "Russian Practice offers its connected long-word text and True Type");

        uint pid;
        uint thread = GetWindowThreadProcessId(trainer, out pid);
        IntPtr previous = GetKeyboardLayout(thread);
        try
        {
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            OpenTypingCatalogRow("TypingRow-GitBasics");
            Until(delegate { return Visible("CodePracticeTape") && Name("CodePracticeTitle").Contains("Git"); }, "Git has a shell viewport");
            ExpectTypingTheme("EN");
            string[] rows = Find("CodePracticeTape").Current.HelpText.Split('\n');
            Check(rows.Length == 4 && rows[0].StartsWith("git ") && Name("CodePracticeHint").Length > 0,
                "the terminal presents full Git commands and short context");
            if (hasSharedWorkoutPaint) EnableWorkoutPaint();
            foreach (char character in rows[0]) Send(Character(character));
            Key("Enter");
            Until(delegate { return Find("CodePracticeTape").Current.ItemStatus.StartsWith("Строка 2,"); }, "Enter accepts a complete Git command");
            if (hasSharedWorkoutPaint)
            {
                ExpectWorkoutPaintMarks(rows[0].Length + 1);
                Invoke("TypingPaintToggle");
            }
            CaptureReferenceFrame("ordinary-wpf-git-terminal");
            Invoke("PracticeStop");

            OpenTypingCatalogRow("TypingRow-CodeMixed");
            Until(delegate { return Visible("CodePracticeTape"); }, "mixed Python opens its terminal");
            for (int step = 0; step < 300 && !Name("TypingLayoutCue").EndsWith("RU"); step++)
            {
                string hint = Name("CodePracticeTape");
                if (hint.EndsWith("Enter")) Key("Enter");
                else Send(Character(hint.EndsWith("Пробел") ? ' ' : hint[hint.Length - 1]));
            }
            Check(Name("TypingLayoutCue").EndsWith("RU"), "mixed Python asks for a real Russian layout in its own text");
            ExpectTypingTheme("RU");
            var terminal = Find("CodePracticeTape").Current.BoundingRectangle;
            string counter = Name("TypingCount"), target = Name("CodePracticeTape");
            const string ru = "ёйцукенгшщзхъфывапролджэячсмитьбю";
            const string en = "`qwertyuiop[]asdfghjkl;'zxcvbnm,.";
            char glyph = target[target.Length - 1];
            int physical = ru.IndexOf(char.ToLowerInvariant(glyph));
            Check(physical >= 0, "first Russian Python target maps to a known Windows key");
            SetNativeLessonLayout(thread, "00000419", 0x0419);
            Send(Character(char.IsUpper(glyph) ? char.ToUpperInvariant(en[physical]) : en[physical]));
            Until(delegate { return Name("TypingCount") != counter; }, "mixed Python accepts Russian text after switching");
            Check(terminal.Equals(Find("CodePracticeTape").Current.BoundingRectangle), "layout switches preserve dark terminal geometry");
            Invoke("PracticeStop");
        }
        finally { SendMessage(trainer, 0x50, IntPtr.Zero, previous); }
    }

    private static void StopOwnedPracticeEngine()
    {
        int enginePid = 0;
        Until(delegate
        {
            using (var lookup = new ManagementObjectSearcher("SELECT ProcessId FROM Win32_Process WHERE " +
                "Name = 'TouchTyping.Engine.exe' AND ParentProcessId = " + app.Id))
            using (var matches = lookup.Get())
                foreach (ManagementObject item in matches)
                    using (item) { enginePid = Convert.ToInt32(item["ProcessId"]); break; }
            return enginePid != 0;
        }, "owned engine instance");
        using (var child = Process.GetProcessById(enginePid))
        {
            child.Kill();
            Check(child.WaitForExit(5000), "instrumented engine exit");
        }
    }

    private static void OpenTrainingHistory()
    {
        Chord("Alt+5");
        Until(delegate { return Visible("PracticeHistory"); }, "completed exercise history opens");
    }

    private static void CheckExamHistoryReplay(bool hasTypingThemes)
    {
        OpenTrainingHistory();
        const string typing = "PracticeReplay-typing/exam:en-letters/exam";
        RevealTypingCatalogItem(typing);
        Check(!Visible("PracticeHistoryEmpty") && Name(typing).Contains("Повторить"), "a real typing result has a replay card");
        Invoke(typing);
        Until(delegate { return Visible("TypingCount") && Name("TypingCount").StartsWith("0/"); },
            "typing replay starts at the first key");
        if (hasTypingThemes) ExpectTypingTheme("EN");
        Key("Esc");
        Until(delegate { return Visible("PracticePauseTitle"); }, "history replay can be paused");
        Key("Esc");
        Until(delegate { return Visible("PracticeHistory"); }, "leaving replay returns to its list");

        const string live = "PracticeReplay-live/ubuntu/chrome/exam//0/exam";
        RevealTypingCatalogItem(live);
        Invoke(live);
        Until(delegate { return Visible("LabTask") && OrdinaryCourseValue() == 0; },
            "Live replay starts at the first question");
        Invoke("LabBack");
        Until(delegate { return Visible("PracticeHistory"); }, "Live replay returns to exercise history");
        CaptureReferenceFrame("ordinary-wpf-05-training-history");
    }

    private static void CheckShortcutHistoryReplay()
    {
        OpenTrainingHistory();
        const string preset = "PracticeReplay-shortcuts/preset/editing";
        RevealTypingCatalogItem(preset);
        Invoke(preset);
        Until(delegate { return Visible("ShortcutTape") && Name("ShortcutCount") == "0/16"; },
            "keyboard preset replay retains the volume and starts from zero");
        Key("Esc");
        Until(delegate { return Visible("PracticePauseTitle"); }, "shortcut replay pause");
        Key("Esc");
        Until(delegate { return Visible("PracticeHistory"); }, "shortcut replay returns to exercise history");
    }

    private static double OrdinaryCourseValue()
    {
        var bar = Find("LabScenarioProgress");
        return ((RangeValuePattern)bar.GetCurrentPattern(RangeValuePattern.Pattern)).Current.Value;
    }

    private static void CheckLiveHeldEscape(string destination)
    {
        var escape = Parse("Esc").Single();
        try
        {
            Send(new[] { escape.Down() });
            Until(delegate { return Visible("LabPauseResult"); }, "Escape pauses " + destination);
            Send(new[] { escape.Down(), escape.Down() });
            Check(Visible("LabPauseResult") && OrdinaryCourseValue() == 0,
                "repeating a held Escape cannot leave the paused " + destination);
        }
        finally { Send(new[] { escape.Up() }); }
    }

    private static void CheckActiveLiveControls()
    {
        string prompt = Name("LabTask");
        if (hasSharedWorkoutPaint) EnableWorkoutPaint(keyboard: true);
        foreach (string aid in new[] { "LabKeyboardAid", "LabHandAid", "LabMistakeHighlight" })
        {
            Invoke(aid);
            Invoke(aid);
            Check(!Visible("LabPauseResult") && OrdinaryCourseValue() == 0 && Name("LabTask") == prompt,
                aid + " keeps the current Live task active");
        }
        Invoke("LabHint");
        Until(delegate { return Visible("LabHelpText"); }, "Live help opens over the same scene");
        Key("Esc");
        Until(delegate { return !Visible("LabHelpText"); }, "first Escape closes help");
        Check(!Visible("LabPauseResult") && OrdinaryCourseValue() == 0 && Name("LabTask") == prompt,
            "dismissing the Live hint does not pause or advance the lesson");
        CheckLiveHeldEscape("Live lesson");
        Key("Space");
        Until(delegate { return !Visible("LabPauseResult") && OrdinaryCourseValue() == 0; },
            "explicit resume restores the same Live lesson");
        if (hasSharedWorkoutPaint)
        {
            ExpectWorkoutPaintMarks(0);
            Invoke("TypingPaintToggle");
        }
    }

    private static void CheckOrdinaryLiveExam(bool hasFocusRouting)
    {
        Chord("Alt+1");
        Until(delegate { return Visible("LiveConfigure-chrome"); }, "Chrome actions entry");
        Invoke("LiveConfigure-chrome");
        Until(delegate { return Visible("LiveExams-chrome"); }, "Chrome exam entry");
        Invoke("LiveExams-chrome");
        Check(Exists("LiveExamLevel-0") && Exists("LiveExamLevel-1") && Exists("LiveExamLevel-2"),
            "each Live class offers three exam levels");
        Invoke("LiveExamLevel-0");
        Until(delegate { return Visible("LiveExamPosition") && Name("LiveExamPosition") == "Задание 1 из 5"; }, "fresh Live exam");
        Check(Name("LabStatus").Contains("Ошибки в задании: 0 из 3"), "fresh Live exam starts without errors");
        Check(!Exists("LabKeys") && !Exists("LabDesktop") && !Exists("LiveAidPanel") && !Exists("LabHint"),
            "exam exposes only an action, without keycaps, interactive scene or hint controls");
        if (hasSharedWorkoutPaint) EnableWorkoutPaint();
        if (hasFocusRouting) CheckLiveHeldEscape("Live exam");
        else
        {
            Key("Esc");
            Until(delegate { return Visible("LabPauseResult"); }, "Escape pauses an exam");
        }
        Check(!Find("LabTask").Current.IsEnabled, "pause disables the active question");
        Key("Space");
        Until(delegate { return !Visible("LabPauseResult") && OrdinaryCourseValue() == 0; }, "return to same question");
        for (int miss = 1; miss <= 3; miss++)
        {
            Key("F1");
            string errors = "Ошибки в задании: " + miss + " из 3";
            Until(delegate { return Name("LabStatus").Contains(errors); }, "wrong answer is counted on the current question");
            Check(OrdinaryCourseValue() == 0 && Name("LabStatus").StartsWith("Подсказка:") == (miss == 3),
                "F1 keeps the question and the third wrong answer opens its hint");
        }
        if (hasSharedWorkoutPaint) ExpectWorkoutPaintMarks(3);
        for (int i = 0; i < 5; i++)
        {
            string prompt = Name("LabTask");
            Check(Find("LabTask").Current.HelpText == "" && Find("LabTask").Current.ItemStatus == "", "no answer in the accessible prompt");
            switch (prompt)
            {
                case "Создайте вкладку": Chord("RCtrl+T"); break;
                case "Выделите адрес страницы": Chord("LCtrl+L"); break;
                case "Откройте поиск в документе": Chord("RCtrl+F"); break;
                case "Перейдите на следующую вкладку": Chord("RCtrl+Tab"); break;
                case "Закройте текущую вкладку": Chord("RCtrl+W"); break;
                case "Восстановите закрытую вкладку": Chord("RCtrl+RShift+T"); break;
                case "Найдите страницу в истории": Chord("LCtrl+H"); break;
                default: throw new InvalidOperationException("Unexpected Chrome objective " + prompt);
            }
            if (i < 4) Until(delegate { return OrdinaryCourseValue() == i + 1; }, "one chord advances one question");
            if (i == 0 && hasSharedWorkoutPaint)
            {
                ExpectWorkoutPaintMarks(4);
                Invoke("TypingPaintToggle");
            }
        }
        Until(delegate { return Visible("LabResult") && Name("LabResult") == "Экзамен сдан"; }, "all five actions pass on the last release");
        Invoke("LabRepeat");
        Until(delegate { return Visible("LabTask") && !Visible("LabResult") && OrdinaryCourseValue() == 0; }, "Live exam repeat");
        Invoke("LabFinish");
        Until(delegate { return Visible("LabResult") && Name("LabResult") == "Экзамен прерван"; }, "ending a fresh exam is an interruption");
        Invoke("LabChooseClass");
        Check(Name("LiveExamLevel-0").Contains("Сдан"), "returning to level selection shows the earned result");
    }

    private static void CheckOrdinaryTypingExam(bool hasTypingThemes, bool hasShortWordExams, bool distinctMistakes, bool hasExamRecovery, bool graduatedExams)
    {
        int allowance = graduatedExams ? 5 : 7;
        string speed = graduatedExams ? "80 зн/мин" : "75 зн/мин";
        string firstTitle = graduatedExams ? "Shorts." : "Короткие слова.";
        Chord("Alt+2");
        Until(delegate { return Visible("TypingCatalog-exams"); }, "typing exam entry");
        Invoke("TypingCatalog-exams");
        if (hasDedicatedShortcuts)
        {
            Check(Name("TypingCatalogHeading") == "Экзамены", "the CLI exam heading keeps a plain accessible label");
            CaptureReferenceFrame("ordinary-wpf-lilac-exams");
        }
        if (hasUpdatedCatalogs)
        {
            Check(Visible("TypingCatalog-RU") && Visible("TypingCatalog-EN"), "dedicated exams use the centered course layout control");
            Invoke("TypingCatalog-RU");
            RevealTypingCatalogItem("TypingExam-exam:ru-symbols");
            if (graduatedExams)
            {
                string symbols = Name("TypingExam-exam:ru-symbols");
                Check(symbols.Contains("100 зн/мин") && symbols.Contains("От 500 знаков") && symbols.Contains("5 ошибок"),
                    "special symbols have a lower speed and a minimum text length");
                RevealTypingCatalogItem("TypingExam-exam:ru-short-200", true);
                string last = Name("TypingExam-exam:ru-short-200");
                Check(last.StartsWith("Shorts.") && last.Contains("200 зн/мин") && last.Contains("600 знаков"),
                    "the last exam can be scrolled into view and reports its full target");
            }
            Check(!Exists("TypingExam-exam:en-letters") && !Exists("TypingExam-exam:mixed-note"),
                "the catalog shows the selected layout without obsolete mixed exams");
        }
        else foreach (string exam in new[] { "ru-symbols", "en-note", "mixed-note" })
            RevealTypingCatalogItem("TypingExam-exam:" + exam);
        if (hasTypingThemes)
        {
            RevealTypingCatalogItem("TypingExam-exam:ru-letters");
            if (hasShortWordExams) Check(Name("TypingExam-exam:ru-letters").StartsWith(firstTitle), "first Russian exam is titled Short words");
            Invoke("TypingExam-exam:ru-letters");
            Until(delegate { return Visible("TypingCount"); }, "Russian exam starts inside Typing");
            ExpectTypingTheme("RU", exam: true);
            if (hasShortWordExams) CheckShortWordTape("а-яё");
            Key("Esc");
            Until(delegate { return Visible("PracticePauseFinish"); }, "pause the Russian exam");
            Invoke("PracticePauseFinish");
            if (hasTrueType) Until(delegate { return Exists("TypingCatalog-exams") && Find("TypingCatalog-exams").Current.ItemStatus == "Открыта"; }, "explicit exam finish returns to exams");
            else
            {
                Until(delegate { return Visible("TypingChoose"); }, "Russian exam result");
                ExpectTypingTheme("RU");
                Invoke("TypingChoose");
            }
        }
        if (hasUpdatedCatalogs) Invoke("TypingCatalog-EN");
        RevealTypingCatalogItem("TypingExam-exam:en-letters");
        if (hasShortWordExams) Check(Name("TypingExam-exam:en-letters").StartsWith(firstTitle), "first English exam is titled Short words");
        if (hasShortWordExams)
        {
            string firstExam = Name("TypingExam-exam:en-letters");
            Check(firstExam.Contains(speed) && firstExam.Contains(allowance + " ошибок") &&
                (!graduatedExams || firstExam.Contains("300 знаков")), "accessible exam rules survive the compact card");
            CaptureReferenceFrame("ordinary-wpf-exam-events");
        }
        uint pid;
        uint thread = GetWindowThreadProcessId(trainer, out pid);
        IntPtr previous = GetKeyboardLayout(thread);
        try
        {
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            if (graduatedExams || Exists("TypingExam-exam:en-short-120"))
            {
                var kinds = graduatedExams ? new[] { "normal", "short", "caps" } : new[] { "short", "caps" };
                foreach (string kind in kinds)
                {
                    int cpm = kind == "normal" ? 100 : 120;
                    string id = "TypingExam-exam:en-" + kind + "-" + cpm;
                    RevealTypingCatalogItem(id);
                    if (kind == "normal") Check(Name(id).StartsWith("Normal."), "a Normal exam is available");
                    Invoke(id);
                    Until(delegate { return Visible("TypingCount") && Name("TypingCount").StartsWith("0/"); },
                        "word exam starts empty");
                    Check(Name("TypingExamCriteria").Contains("5 из 5") && Name("TypingExamCriteria").Contains(cpm + " зн/мин"),
                        "active word exam shows its speed and allows five mistakes");
                    if (graduatedExams)
                    {
                        int length = kind == "normal" ? 350 : kind == "short" ? 400 : 500;
                        Check(Name("TypingCount") == "0/" + length, "word exam has the advertised exact length");
                        if (kind == "normal") Check(Name("TypingTape").Remove(1, 1).Split(' ').Take(8)
                            .All(word => Regex.IsMatch(word, "^[a-z]{5,10}$")), "Normal uses longer lowercase words");
                    }
                    char opening = Name("TypingTape")[0];
                    Check(char.IsUpper(opening) == (kind == "caps"), "word exam shows the intended case");
                    Send(Character(opening));
                    Until(delegate { return Name("TypingCount").StartsWith("1/"); }, "the opening glyph starts the exam");
                    Key("Esc");
                    Until(delegate { return Visible("PracticePauseFinish"); }, "word exam can pause");
                    Invoke("PracticePauseFinish");
                    Until(delegate { return Exists("TypingCatalog-exams") && Exists(id); }, "word exam returns to its catalog");
                }
                RevealTypingCatalogItem("TypingExam-exam:en-letters");
            }
            Invoke("TypingExam-exam:en-letters");
            Until(delegate { return Visible("TypingCount"); }, "letter exam begins");
            if (hasTypingThemes) ExpectTypingTheme("EN", exam: true);
            if (hasShortWordExams) CheckShortWordTape("a-z");
            string initialClock = Name("PracticeClock");
            Wait(1200);
            Check((Find("PracticeClock").Current.HelpText.Contains("первой клавиши") || Find("PracticeClock").Current.HelpText.Contains("первого верного")) &&
                Name("PracticeClock") == initialClock && (initialClock == "00:00") != hasUpdatedCatalogs, "exam reading time is excluded");
            if (hasUpdatedCatalogs)
                Check(Name("TypingExamCriteria").Contains(allowance + " из " + allowance) && Name("TypingExamCriteria").Contains(speed),
                    "timed exam exposes its actual error allowance and minimum speed");
            Key("F4");
            Check(!Exists("TypingKeyboard") && Name("TypingCount").StartsWith("0/"), "function key cannot reveal a typing guide");
            if (hasSharedWorkoutPaint) EnableWorkoutPaint();
            int total = int.Parse(Name("TypingCount").Split('/')[1]);
            Check(graduatedExams ? total == 300 : hasUpdatedCatalogs ? total >= 600 : total > 0 && total < 300, "finite exam of a stated length");
            for (int i = 0; i < total; i++)
            {
                Send(Character(Name("TypingTape")[0]));
                if (i < total - 1) Until(delegate { return Name("TypingCount").StartsWith((i + 1) + "/"); }, "accept physical input");
                if (i == 0) Until(delegate { return !(Find("PracticeClock").Current.HelpText.Contains("первой клавиши") || Find("PracticeClock").Current.HelpText.Contains("первого верного")) && Name("PracticeClock") != initialClock; },
                    "first character starts the timer");
                if (i == 0 && hasSharedWorkoutPaint)
                {
                    ExpectWorkoutPaintMarks(1);
                    Invoke("TypingPaintToggle");
                }
            }
            Until(delegate { return Visible("PracticeResult") && Name("PracticeResult") == "Экзамен сдан"; }, "all letters accepted");
            if (hasDedicatedShortcuts) CaptureReferenceFrame("ordinary-wpf-amber-exam-result");
            Invoke("TypingRepeat");
            Until(delegate { return !Visible("PracticeResult") && Visible("TypingCount") &&
                Name("TypingCount").StartsWith("0/") && Name("TypingLayoutLabel").Contains("Экзамен"); }, "retry starts same exam");
            if (distinctMistakes)
            {
                Key("1"); Key("2");
                Check(Name("TypingCount").StartsWith("0/") && Name("TypingExamCriteria").Contains(allowance + " из " + allowance),
                    "mistakes before the opening glyph leave the exam untouched");
                Send(Character(Name("TypingTape")[0]));
                Until(delegate { return Name("TypingCount").StartsWith("1/"); }, "the expected opening glyph starts the exam");
                Key("1"); Key("2");
                Check(Name("TypingCount").StartsWith("1/") && Name("TypingExamCriteria").Contains((allowance - 1) + " из " + allowance),
                    "two wrong keys at one position cost one mistake");
                Send(Character(Name("TypingTape")[0]));
                Until(delegate { return Name("TypingCount").StartsWith("2/"); }, "the next correct symbol advances");
                Key("1");
                Check(Name("TypingExamCriteria").Contains((allowance - 2) + " из " + allowance), "the next position can count its own mistake");
                if (hasExamRecovery)
                {
                    for (int position = 3; position <= allowance + 1; position++)
                    {
                        Send(Character(Name("TypingTape")[0]));
                        Until(delegate { return Name("TypingCount").StartsWith(position + "/"); }, "advance to a distinct exam position");
                        Key("1");
                    }
                    Until(delegate { return Visible("TypingStartReview") && Visible("TypingRepeat"); }, "failed exam offers practice and retry");
                    CaptureReferenceFrame("ordinary-wpf-exam-recovery");
                    for (int stage = 1; stage <= 2; stage++)
                    {
                        Invoke(stage == 1 ? "TypingStartReview" : "TypingNextReview");
                        Until(delegate { return Visible("TypingCount") && Name("TypingCount").StartsWith("0/"); }, "start exam practice");
                        int length = int.Parse(Name("TypingCount").Split('/')[1]);
                        Check(length >= 75 && length <= 200, "short exam practice has a bounded length");
                        for (int index = 1; index <= length; index++)
                        {
                            Send(Character(Name("TypingTape")[0]));
                            if (index < length) Until(delegate { return Name("TypingCount").StartsWith(index + "/"); }, "advance practice");
                        }
                        Until(delegate { return Visible("PracticeResult") && Exists("TypingExamFeedback"); }, "compare against the failed exam");
                        Check(Exists("TypingNextReview") == (stage == 1), "only two exam practice stages");
                    }
                    Invoke("TypingRepeat");
                    Until(delegate { return Visible("TypingExamCriteria") && Name("TypingCount").StartsWith("0/"); }, "retry original exam after practice");
                }
            }
            Key("Esc");
            Until(delegate { return Visible("PracticePauseFinish"); }, "an ordinary pause can end the typing exam");
            Invoke("PracticePauseFinish");
            if (hasTrueType) Until(delegate { return Exists("TypingCatalog-exams") && Find("TypingCatalog-exams").Current.ItemStatus == "Открыта"; }, "paused exam returns to its catalog");
            else
            {
                Until(delegate { return Visible("PracticeResult") && Name("PracticeResult") == "Экзамен прерван"; }, "incomplete attempt cannot pass");
                Invoke("TypingChoose");
            }
            RevealTypingCatalogItem("TypingExam-exam:en-letters");
            Check(Name("TypingExam-exam:en-letters").Contains("Сдан"), "earned letter exam persists");
        }
        finally { SendMessage(trainer, 0x50, IntPtr.Zero, previous); }
    }

    private static void CheckShortWordTape(string alphabet)
    {
        string tape = Name("TypingTape");
        // The automation name separates the current glyph from the remaining text.
        string[] words = tape.Remove(1, 1).Split(' ');
        Check(words.Length >= 8 && words.Take(8).All(word => Regex.IsMatch(word, "^[" + alphabet + "]{2,5}$")),
            "the first exam renders words of two to five lowercase letters in its declared layout");
    }

    private static void CheckTextPracticeOnly()
    {
        Until(delegate { return Exists("TypingRow-Bilingual") && Exists(hasCuratedPractice ? "TypingRow-BilingualDigits" : "TypingRow-WordsDigits"); },
            "text and number practice remain available");
        foreach (string retired in new[] { "Hotkeys", "SystemHotkeys", "WordsDigitsHotkeys" })
            Check(!Exists("TypingRow-" + retired), retired + " is absent from Typing Practice");
        Check(!Exists("TypingContinue"), "the Practice catalog has no continuation for a retired drill");
    }

    private static void CheckShortcutKeyboardPaint()
    {
        const string shot = "ordinary-wpf-plum-shortcut-run";
        if (!Visible("ShortcutKeyboard")) Invoke("ShortcutToggleKeyboard");
        Until(delegate { return Visible("ShortcutKeyboard"); }, "the shortcut aid is visible");
        Wait(180);
        CaptureReferenceFrame(shot);
        var client = new CapturePoint();
        Check(ClientToScreen(trainer, ref client), "the shortcut board is in the captured client");
        var board = Find("ShortcutKeyboard").Current.BoundingRectangle;
        using (var frame = new Bitmap(Path.Combine(evidenceDirectory, shot + ".png")))
        {
            int neutral = 0, target = 0;
            for (int y = Math.Max(0, (int)board.Top - client.Y); y < Math.Min(frame.Height, board.Bottom - client.Y); y += 3)
                for (int x = Math.Max(0, (int)board.Left - client.X); x < Math.Min(frame.Width, board.Right - client.X); x += 3)
                {
                    var pixel = frame.GetPixel(x, y);
                    if (Math.Abs(pixel.R - 0x37) < 8 && Math.Abs(pixel.G - 0x30) < 8 && Math.Abs(pixel.B - 0x39) < 8) neutral++;
                    if (Math.Abs(pixel.R - 0xE9) < 8 && Math.Abs(pixel.G - 0xB5) < 8 && Math.Abs(pixel.B - 0xD0) < 8) target++;
                }
            Check(target > 8 && neutral > target * 5, "neutral shortcut keys dominate and the current chord is visibly highlighted");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    public struct DisplayMode {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string FormName;
        public short LogPixels;
        public int BitsPerPixel, Width, Height, DisplayFlags, Frequency, ICMMethod, ICMIntent,
            MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }
    [DllImport("user32.dll", EntryPoint="EnumDisplaySettingsW", CharSet=CharSet.Unicode)]
    static extern bool EnumDisplaySettings(string device, int index, ref DisplayMode mode);
    [DllImport("user32.dll", EntryPoint="ChangeDisplaySettingsW", CharSet=CharSet.Unicode)]
    public static extern int ChangeDisplaySettings(ref DisplayMode mode, int flags);
    public static DisplayMode ReadMode(int index) {
        var result = new DisplayMode();
        result.Size = (short)Marshal.SizeOf(typeof(DisplayMode));
        return EnumDisplaySettings(null, index, ref result) ? result : default(DisplayMode);
    }

    private static void CheckCollageDisplay()
    {
        // Only the disposable hosted session may temporarily change resolution.
        // Never change the registry. Restore the original display even on failure.
        DisplayMode original = ReadMode(-1);
        bool changed = false;
        try
        {
            if (original.Size != 0 && (original.Width < 1140 || original.Height < 790) &&
                Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" &&
                Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted")
            {
                for (int i = 0; i < 4096; i++)
                {
                    var mode = ReadMode(i);
                    if (mode.Size == 0) break;
                    if (mode.Width < 1200 || mode.Height < 790 || mode.BitsPerPixel != original.BitsPerPixel) continue;
                    if (ChangeDisplaySettings(ref mode, 2) != 0 || ChangeDisplaySettings(ref mode, 0) != 0) continue;
                    changed = true;
                    Wait(2000);
                    Focus();
                    break;
                }
            }
            CheckCollage();
        }
        finally
        {
            if (changed)
            {
                Check(ChangeDisplaySettings(ref original, 0) == 0, "restore hosted display");
                Wait(2000);
                Focus();
                TypingProofClient.Fit(app, trainer);
            }
        }
    }

    private static void CollageFrames(string name)
    {
        var area = System.Windows.Forms.Screen.FromHandle(trainer).WorkingArea;
        int wide = Math.Min(1140, area.Width - 16);
        Check(wide >= 960 && area.Height >= 640, "two distinct physical viewports fit the owned display");
        foreach (int width in new[] { wide, 720 })
        {
            ResizeOwnedEditorClient(width, width == 720 ? 600 : Math.Min(710, area.Height - 10), true);
            CaptureReferenceFrame("collage-" + name + "-" + width);
        }
        TypingProofClient.Fit(app, trainer);
    }

    private static void ChooseCollageLanguage(string layout)
    {
        string toggle = "TypingPractice-" + layout;
        string row = "Pin-typing-lesson:reading-" + layout.ToLowerInvariant() + "-words";
        Until(delegate { return Visible(toggle); }, "Practice has rendered " + toggle);
        Invoke(toggle);
        Until(delegate { return Visible(toggle) && Find(toggle).Current.ItemStatus == "Выбрана" &&
            Visible(row); }, "selected language and visible reading card " + row);
    }

    private static void CheckCollage()
    {
        // CheckRemovedActivityShortcut already left us on the foreground catalog.
        Until(delegate { return Visible("TypingCatalog-free"); }, "Practice tab on Course");
        Invoke("TypingCatalog-free");
        ChooseCollageLanguage("RU");
        const string reading = "lesson:reading-ru-words";
        RevealTypingCatalogItem("Pin-typing-" + reading);
        CollageFrames("catalog");
        ChooseCollageLanguage("EN");
        CollageFrames("catalog-en");
        Find("TypingRow-lesson:reading-en-words").SetFocus();
        var settings = (ExpandCollapsePattern)Find("TypingParameters").GetCurrentPattern(ExpandCollapsePattern.Pattern);
        if (settings.Current.ExpandCollapseState != ExpandCollapseState.Expanded) settings.Expand();
        Select("TypingCycles", 5);
        Until(delegate { return Name("TypingVolumeSummary").Contains("Бесконечная") &&
            !Name("TypingVolumeSummary").Contains("600"); }, "unlimited reading has no batch size");
        Select("TypingCycles", 0);
        Until(delegate { return Name("TypingVolumeSummary").Contains("600"); }, "finite reading retains volume");
        settings.Collapse();
        ChooseCollageLanguage("RU");
        foreach (string mode in new[] { reading, reading, "Project" })
        {
            RevealTypingCatalogItem("Pin-typing-" + mode, fullyVisible: true);
            var card = Find("TypingRow-" + mode).Current.BoundingRectangle;
            var level = Find("PythonDifficulty-" + mode).Current.BoundingRectangle;
            Check(card.Contains(level) && level.Top < card.Top + 24 && level.Right > card.Right - 24,
                "difficulty inside top right of " + mode);
            Invoke("Pin-typing-" + mode);
        }
        Chord("Alt+6");
        Until(delegate { return Visible("ShortcutPresetNew") && Exists("Pin-preset-vscode"); }, "preset catalog ready");
        RevealTypingCatalogItem("Pin-preset-vscode", fullyVisible: true);
        Invoke("Pin-preset-vscode");
        Invoke("ReferenceNav-plan");
        Until(delegate { return Exists("Plan-remove-2") && !Exists("Plan-remove-3"); }, "three unique pins");
        CollageFrames("plan");
        RevealTypingCatalogItem("Names-preset:vscode");
        Invoke("Names-preset:vscode");
        Until(delegate { return Visible("ShortcutCount") && Visible("ShortcutInstruction"); }, "names use shortcuts");
        CheckRecallView();
        CollageFrames("names");
        Invoke("PracticeStop");
        Until(delegate { return Visible("ShortcutChoose"); }, "preset recall result");
        Invoke("ShortcutChoose");
        Until(delegate { return Exists("Plan-down-0"); }, "names return to plan");
        Invoke("Plan-start-2");
        Until(delegate { return Visible("ShortcutCount"); }, "preset uses shortcut trainer");
        Key("F10");
        Until(delegate { return Visible("ShortcutChoose"); }, "shortcut result in plan");
        CollageFrames("shortcut-result");
        Invoke("ShortcutChoose");
        Until(delegate { return Visible("Plan-down-0"); }, "shortcut result returns to plan");
        string firstTitle = Name("Plan-start-0");
        Invoke("Plan-down-0");
        Until(delegate { return Exists("Plan-start-1") && Name("Plan-start-1") == firstTitle &&
            Exists("Plan-true-1"); }, "reading card moved into second position");
        Invoke("Plan-true-1");
        Until(delegate { return Visible("TypingCount") && Name("TypingLayoutLabel").Contains("True Type"); }, "alternate start");
        Key("Esc");
        Until(delegate { return Visible("PracticePauseFinish"); }, "pause in plan");
        CollageFrames("pause");
        foreach (string action in new[] { "Restart", "Finish" })
        {
            Key("Right");
            Until(delegate { return Find("PracticePause" + action).Current.HasKeyboardFocus; }, "focus " + action);
            CollageFrames("pause-" + action);
        }
        Key("Enter");
        Until(delegate { return Exists("Plan-start-1"); }, "return after pause");
        Invoke("Plan-start-1");
        Until(delegate { return Visible("TypingCount") && !Name("TypingLayoutLabel").Contains("True Type"); }, "classic start");
        Key("F10");
        Until(delegate { return Visible("TypingChoose"); }, "result in plan");
        CollageFrames("result");
        Invoke("TypingChoose");
        Until(delegate { return Exists("Plan-remove-2"); }, "typing result returns to plan");
        for (int i = 2; i >= 0; i--)
        {
            string last = "Plan-remove-" + i;
            RevealTypingCatalogItem(last);
            Invoke(last);
            Until(delegate { return !Exists(last); }, "remove one whole card");
        }
        CheckRecallCommands();
        Console.WriteLine("PASS ordinary WPF collage, both sizes, alternate starts and removal");
    }

    private static void CheckRecallView()
    {
        if (Visible("PracticeWaitingForInput"))
            Check(Name("PracticeWaitingForInput") == "Нажмите сочетание клавиш", "ask for a shortcut, never for text");
        Check(Visible("ShortcutTape") && !Visible("ShortcutKeyboard") && !Visible("ShortcutToggleKeyboard") &&
            !Visible("ShortcutToggleHands") && !Visible("ShortcutToggleMistakes") && !Visible("TypingTape") &&
            Name("ShortcutTape").Trim().Length > 0 && !Name("ShortcutTape").Contains("+") && String.IsNullOrEmpty(Find("ShortcutTape").Current.HelpText),
            "only the action is displayed, with no target or aids");
    }

    private static void EditRecallTitle(string search)
    {
        Until(delegate { return Visible("ShortcutSearch"); }, "command search for title");
        ((ValuePattern)Find("ShortcutSearch").GetCurrentPattern(ValuePattern.Pattern)).SetValue(search);
        Until(delegate { return Visible("ShortcutActions-edit-undo"); }, "undo action menu");
        Invoke("ShortcutActions-edit-undo");
        Until(delegate { return FindNavigationItem("ShortcutEdit-edit-undo") != null; }, "open editor action");
        ((InvokePattern)FindNavigationItem("ShortcutEdit-edit-undo").GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Until(delegate { return Exists("ShortcutTitleSave"); }, "title-only editor");
        Check(((ValuePattern)Find("ShortcutEditorKeys").GetCurrentPattern(ValuePattern.Pattern)).Current.IsReadOnly,
            "the editor cannot change the binding");
    }

    private static void CheckTitleRestart(string executable, bool history)
    {
        const string title = "Отменить последнее изменение в текущем документе и вернуться к исходному тексту";
        EditRecallTitle("Отменить последнее изменение");
        ((ValuePattern)Find("ShortcutEditorTitle").GetCurrentPattern(ValuePattern.Pattern)).SetValue(title);
        Invoke("ShortcutTitleSave");
        Until(delegate { return Exists("ShortcutTitleReset"); }, "title saved");
        CaptureReferenceFrame("collage-recall-editor");
        RequestClose(); UntilExit(); app.Dispose(); app = null;
        AttachOrdinaryWpf(executable, history);
        Chord("Alt+6");
        Until(delegate { return Visible("ShortcutGroups"); }, "reopened hotkeys");
        Invoke("ShortcutGroups");
        Until(delegate { return Visible("ShortcutSearch"); }, "reopened catalog");
        ((ValuePattern)Find("ShortcutSearch").GetCurrentPattern(ValuePattern.Pattern)).SetValue(title);
        Until(delegate { return Visible("Names-command:edit-undo"); }, "saved caption is searchable");
        Invoke("Names-command:edit-undo");
        Until(delegate { return Name("ShortcutTape").Trim() == title; }, "saved title after relaunch");
        CheckRecallView();
        CollageFrames("recall-long");
        Chord("RCtrl+Z");
        Until(delegate { return Name("ShortcutCount").StartsWith("1/"); }, "original shortcut after rename");
        Key("F10");
        Until(delegate { return Visible("ShortcutChoose"); }, "renamed command result");
        Invoke("ShortcutChoose");
        EditRecallTitle(title);
        Invoke("ShortcutTitleReset");
        Until(delegate { return ((ValuePattern)Find("ShortcutEditorTitle").GetCurrentPattern(ValuePattern.Pattern)).Current.Value
            == "Отменить последнее изменение"; }, "restore the built-in caption");
        Console.WriteLine("PASS WPF title after relaunch, unchanged shortcut, reset");
    }

    private static void CheckRecallCommands()
    {
        Chord("Alt+6");
        Until(delegate { return Visible("ShortcutGroups"); }, "Hotkeys before recall");
        Invoke("ShortcutGroups");
        foreach (string id in new[] { "edit-undo", "code-open-folder" })
        {
            bool simple = id == "edit-undo";
            string title = simple ? "Отменить последнее изменение" : "Открыть папку проекта";
            string button = "Names-command:" + id;
            Until(delegate { return Visible("ShortcutSearch"); }, "command catalog before recall");
            ((ValuePattern)Find("ShortcutSearch").GetCurrentPattern(ValuePattern.Pattern)).SetValue(title);
            Until(delegate { return Visible(button); }, "recall action for " + id);
            if (simple) ClickArcadeAction(Find(button));
            else { Find(button).SetFocus(); Key("Enter"); }
            Until(delegate { return Visible("ShortcutTape") && Name("ShortcutTape").Trim() == title; }, "action before answer");
            CheckRecallView();
            if (simple) CollageFrames("recall-0");
            for (int miss = 1; miss <= 3; ++miss)
            {
                Chord("RCtrl+X");
                Until(delegate { return Visible("ShortcutRecallError"); }, "error feedback");
                Check(Name("ShortcutCount").StartsWith("0/"), "wrong shortcut did not advance");
                if (miss < 3) CheckRecallView();
                else Until(delegate { return Name("ShortcutTape").Contains("Ctrl") && Name("ShortcutTape").Contains(simple ? "Z" : "O"); }, "third miss reveals shortcut");
                if (simple) CollageFrames("recall-" + miss);
            }
            if (!simple)
            {
                Chord("LCtrl+K");
                Check(Name("ShortcutCount").StartsWith("0/") && Name("ShortcutTape").Contains("O"), "first stroke preserves hint");
                CaptureReferenceFrame("collage-recall-next-part");
            }
            Chord(simple ? "RCtrl+Z" : "LCtrl+O");
            Until(delegate { return Name("ShortcutCount").StartsWith("1/"); }, "real shortcut advances " + id);
            CheckRecallView();
            if (simple) CollageFrames("recall-correct");
            Key("F10");
            Until(delegate { return Visible("ShortcutRepeat"); }, "recall result");
            CaptureReferenceFrame("collage-recall-result-" + id);
            Invoke("ShortcutRepeat");
            Until(delegate { return Visible("ShortcutCount") && Name("ShortcutCount").StartsWith("0/") &&
                Name("ShortcutTape").Trim() == title; }, "repeat in recall mode");
            CheckRecallView();
            Key("F10");
            Until(delegate { return Visible("ShortcutChoose"); }, "finish retry");
            Invoke("ShortcutChoose");
            Until(delegate { return Visible("ShortcutSearch"); }, "return to command catalog");
            if (simple)
            {
                ((ValuePattern)Find("ShortcutSearch").GetCurrentPattern(ValuePattern.Pattern)).SetValue(title);
                Until(delegate { return Visible("ShortcutTrain-edit-undo"); }, "ordinary command row");
                Invoke("ShortcutTrain-edit-undo");
                Until(delegate { return Visible("ShortcutTape") && Name("ShortcutInstruction") == title; }, "ordinary mode shows shortcut");
                CollageFrames("ordinary-undo");
                Key("F10");
                Invoke("ShortcutChoose");
            }
        }
    }

    private static void CheckHotkeyCatalog(bool compactPresetControls)
    {
        Chord("Alt+2");
        Invoke("TypingCatalog-free");
        if (hasDedicatedShortcuts) CheckTextPracticeOnly();
        else
            foreach (string ribbon in new[] { "Hotkeys", "SystemHotkeys", "WordsDigitsHotkeys" })
                RevealTypingCatalogItem("TypingRow-" + ribbon);
        Chord("Alt+6");
        Until(delegate { return Visible("ShortcutGroups"); }, "top-level Hotkeys via Alt+6");
        if (hasDedicatedShortcuts)
            Check(!Exists("ShortcutRibbon") && Visible("ShortcutPresetNew"),
                "Hotkeys opens its own presets without linking back to Typing");
        Invoke("ShortcutGroups");
        if (compactPresetControls) Check(!Exists("ShortcutExamMode"), "command training has no exam option");
        var group = (SelectionPattern)Find("ShortcutGroup").GetCurrentPattern(SelectionPattern.Pattern);
        Check(group.Current.GetSelection()[0].Current.Name == "Все группы", "fresh catalog searches every group");
        var search = (ValuePattern)Find("ShortcutSearch").GetCurrentPattern(ValuePattern.Pattern);
        foreach (string alias in new[] { "Win+3", "Super + 3", "⊞ + 3", "WINDOWS+3" })
        {
            search.SetValue(alias);
            Until(delegate { return Exists("ShortcutTrain-dock-3") && !Exists("ShortcutTrain-edit-copy"); }, "taskbar aliases find the same command");
        }
        search.SetValue("Ctrl + Shift + P");
        Until(delegate { return Find("ShortcutTrain-code-palette").Current.ItemStatus.Contains("Выбрано"); }, "the search result becomes the launch target");
        Find("ShortcutSearch").SetFocus();
        Key("End");
        Key("Space");
        Check(Exists("ShortcutSearch") && search.Current.Value == "Ctrl + Shift + P ", "space can be typed in search");
        Key("F5");
        Until(delegate { return Name("ShortcutInstruction") == "Открыть палитру команд"; }, "F5 starts the matching command");
        Key("F10");
        Until(delegate { return Visible("ShortcutChoose"); }, "single command finished");
        Invoke("ShortcutChoose");
        search = (ValuePattern)Find("ShortcutSearch").GetCurrentPattern(ValuePattern.Pattern);
        search.SetValue("нет такого упражнения");
        Check(!Find("ShortcutStart").Current.IsEnabled, "an empty filtered list cannot launch a stale command");
        search.SetValue("ПАЛИТРУ КОМАНД");
        ((ExpandCollapsePattern)Find("ShortcutParameters").GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
        Select("ShortcutSelectionMode", 1);
        Invoke("ShortcutStart");
        Until(delegate { return Name("ShortcutInstruction") == "Открыть палитру команд"; }, "group training starts within the filtered list");
        CaptureReferenceFrame("p33-hotkeys-practice");
        Chord("LCtrl+LShift+P");
        Until(delegate { return Name("ShortcutCount").StartsWith("1/") && Name("ShortcutInstruction") == "Открыть палитру команд"; },
            "the next item also comes from the filtered group");
        Key("F10");
        Until(delegate { return Visible("ShortcutChoose"); }, "filtered group finished");
        CaptureReferenceFrame("p33-hotkeys-result");
        Find("ShortcutChoose").SetFocus(); Key("Enter");
        Until(delegate { return Exists("ShortcutParameters") && Visible("ShortcutGroup"); }, "keyboard returns from shortcut result");
        CaptureReferenceFrame("p33-hotkeys-return");
        ((ExpandCollapsePattern)Find("ShortcutParameters").GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
        var mode = (SelectionPattern)Find("ShortcutSelectionMode").GetCurrentPattern(SelectionPattern.Pattern);
        Check(mode.Current.GetSelection()[0].Current.Name == "Вся группа", "explicit training settings survive reentry");
        Select("ShortcutSelectionMode", 0);
        if (hasDedicatedShortcuts)
        {
            Check(!Exists("ShortcutRibbon"), "the command library has no Typing link");
            CaptureReferenceFrame("ordinary-wpf-plum-shortcut-library");
        }
        else
        {
            Invoke("ShortcutRibbon");
            Until(delegate { return Visible("TypingRow-Russian") && !Exists("ShortcutGroups"); },
                "the Hotkeys link opens the unified Typing catalog");
            RevealTypingCatalogItem("TypingRow-WordsDigitsHotkeys");
            Find("TypingRow-WordsDigitsHotkeys").SetFocus();
            Until(delegate { return Find("TypingRow-WordsDigitsHotkeys").Current.HasKeyboardFocus; }, "the mixed ribbon card receives focus");
            Key("F5");
            Until(delegate { return Visible("TypingTape") && Name("TypingLayoutLabel").Contains("Слова"); }, "F5 opens the selected series");
            Key("F10");
            Until(delegate { return Visible("TypingChoose"); }, "ribbon result offers a return to the catalog");
            Invoke("TypingChoose");
            Check(!Exists("TypingContinue"), "an ended ribbon leaves no catalog continuation");
            Check(Exists("TypingCatalog-free") && !Exists("ShortcutGroup"), "ribbon result returns to Typing");
            Chord("Alt+6");
            Until(delegate { return Visible("ShortcutGroups"); }, "Hotkeys catalog after leaving the ribbon");
            Invoke("ShortcutGroups");
        }
        Until(delegate { return Visible("ShortcutAdd"); }, "commands tab offers the new command action");
        Invoke("ShortcutAdd");
        Until(delegate { return Visible("ShortcutEditorTitle"); }, "new command editor");
        ((ValuePattern)Find("ShortcutEditorTitle").GetCurrentPattern(ValuePattern.Pattern)).SetValue("Повторить копирование");
        ((ValuePattern)Find("ShortcutEditorGroup").GetCurrentPattern(ValuePattern.Pattern)).SetValue("Оконная проверка");
        ((ValuePattern)Find("ShortcutEditorKeys").GetCurrentPattern(ValuePattern.Pattern)).SetValue("RCtrl+C");
        Invoke("ShortcutEditorSave");
        Until(delegate { return Visible("ShortcutStart") && Visible("ShortcutGroup"); }, "return to edited group");
        var launch = window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
            .Cast<AutomationElement>().Single(b => b.Current.AutomationId.StartsWith("ShortcutTrain-") && b.Current.Name.Contains("Повторить копирование"));
        ((InvokePattern)launch.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Until(delegate { return Visible("ShortcutTape"); }, "direct custom shortcut practice");
        if (hasDedicatedShortcuts)
        {
            Check(!Exists("TypingTape"), "shortcut input stays in the dedicated trainer");
            CheckShortcutKeyboardPaint();
        }
        if (hasSharedWorkoutPaint) EnableWorkoutPaint();
        for (int i = 0; i < 10; i++)
        {
            Chord("RCtrl+C");
            if (i == 0 && hasSharedWorkoutPaint)
            {
                ExpectWorkoutPaintMarks(1);
                Invoke("TypingPaintToggle");
            }
        }
        Until(delegate { return Visible("ShortcutChoose"); }, "ten complete repetitions through physical input");
        Invoke("ShortcutRepeat");
        Until(delegate { return Visible("ShortcutTape") && !Visible("ShortcutChoose"); }, "retry exact custom command");
        Key("F10");
        Invoke("ShortcutChoose");
        Check(Visible("ShortcutGroup") && Visible("ShortcutAdd"), "exercise result returns to Hotkeys");
    }

    private static void CheckShortcutPresets(bool hasFocusRouting, bool compactPresetControls, bool configurablePresets)
    {
        Chord("Alt+6");
        Until(delegate { return Visible("ShortcutPresetStart-editing") && Visible("ShortcutPresetNew"); },
            "ready preset cards are the Hotkeys landing page");
        Check(!Exists("ShortcutSearch"), "command library remains separate");
        if (compactPresetControls)
        {
            Check(!Exists("ShortcutPresetExamMode"), "preset training has no exam option");
            RevealTypingCatalogItem("ShortcutPresetStart-desktop");
            var desktop = Find("ShortcutPresetStart-desktop").Current.BoundingRectangle;
            var terminal = Find("ShortcutPresetStart-terminal").Current.BoundingRectangle;
            Check(desktop.Right < terminal.Left && Math.Abs(desktop.Top - terminal.Top) <= 2,
                "the longer desktop preset title keeps the Start button aligned with its neighbor");
            RevealTypingCatalogItem("ShortcutPresetStart-editing");
        }
        bool fixedLength = Exists("ShortcutPresetRecord-practice-editing");
        int sessionLength = configurablePresets ? 100 : fixedLength ? 60 : 16;
        string lessonTotal = "/" + sessionLength;
        if (fixedLength)
        {
            Check(!Exists("ShortcutPresetRepetitions") && !Exists("ShortcutPresetTotal-editing"),
                "fixed-length preset cards omit the old length controls");
            Check(Name("ShortcutPresetRecord-practice-editing") == "Точность —" &&
                Name("ShortcutPresetRecord-clock-editing") == "Время —", "a fresh preset has empty statistics");
        }
        else
        {
            Check(Name("ShortcutPresetTotal-editing").Contains("24 задания"), "the default lesson includes six repeats per command");
            Select("ShortcutPresetRepetitions", 2);
            Until(delegate { return Name("ShortcutPresetTotal-editing").Contains("40 заданий"); }, "ten repeats update the advertised total");
            Select("ShortcutPresetRepetitions", 0);
            Until(delegate { return Name("ShortcutPresetTotal-editing").Contains("16 заданий"); }, "four repeats update the advertised total");
        }
        Invoke("ShortcutPresetStart-editing");
        if (hasFocusRouting)
        {
            Until(delegate { return Visible("ShortcutTape"); }, "active preset exposes its aids");
            foreach (string aid in new[] { "ShortcutToggleKeyboard", "ShortcutToggleHands", "ShortcutToggleMistakes" })
            {
                if (!Find(aid).Current.IsEnabled) continue;
                Invoke(aid);
                Invoke(aid);
                Check(!Visible("PracticePauseTitle") && Name("ShortcutCount") == "0" + lessonTotal,
                    aid + " preserves the active shortcut lesson");
            }
            FocusProbeWindow();
            Until(delegate { return Visible("PracticePauseTitle"); }, "a real foreground change pauses shortcut practice");
            Focus();
            Check(Visible("PracticePauseTitle") && Name("ShortcutCount") == "0" + lessonTotal,
                "re-focusing shortcut practice keeps its pause and position");
            Key("Space");
            Until(delegate { return !Visible("PracticePauseTitle") && Name("ShortcutCount") == "0" + lessonTotal; },
                "explicit continuation restores the same shortcut exercise");
        }
        var tasks = new System.Collections.Generic.Dictionary<string, int>();
        for (int index = 0; index < sessionLength; index++)
        {
            Until(delegate { return Visible("ShortcutTape"); }, "preset launches directly");
            Check(Name("ShortcutCount").EndsWith(lessonTotal), "lesson total matches the preset length");
            string chord = CurrentOrdinaryShortcut();
            Check(new[] { "RCtrl+C", "RCtrl+V", "RCtrl+X", "RCtrl+Z" }.Contains(chord), "editing preset exposes a physical command, got " + chord);
            int count;
            tasks.TryGetValue(chord, out count);
            tasks[chord] = count + 1;
            Chord(chord);
            if (index < sessionLength - 1)
                Until(delegate { return Name("ShortcutCount").StartsWith((index + 1) + "/"); }, "editing task accepted");
        }
        Check(tasks.Count == 4 && tasks.Values.All(count => count == sessionLength / 4),
            "equal frequencies give all four editing commands the same share of the session");
        Until(delegate { return Visible("ShortcutChoose"); }, "preset result");
        Invoke("ShortcutRepeat");
        Until(delegate { return Visible("ShortcutTape") && !Visible("ShortcutChoose"); }, "result repeats the same preset");
        Check(Name("ShortcutCount").EndsWith(lessonTotal), "repeat starts the same preset length");
        string missedChord = CurrentOrdinaryShortcut();
        if (fixedLength)
        {
            if (!Visible("ShortcutKeyboard")) Invoke("ShortcutToggleKeyboard");
            if (Find("ShortcutToggleMistakes").Current.ItemStatus != "Включено") Invoke("ShortcutToggleMistakes");
            Chord("RCtrl+Q");
            Until(delegate { return Find("ShortcutKeyboard").Current.HelpText.Contains("Ошибка: Q"); },
                "an extra letter highlights the actual incorrect physical key");
            Check(Name("ShortcutCount") == "0" + lessonTotal, "a highlighted mistake does not advance the lesson");
            Invoke("ShortcutToggleMistakes");
            Check(!Find("ShortcutKeyboard").Current.HelpText.Contains("Ошибка:"),
                "the mistake highlight can be turned off in the active lesson");
            Invoke("ShortcutToggleMistakes");
        }
        Key("F10");
        if (configurablePresets) CheckShortcutMistakeReview(missedChord);
        Invoke("ShortcutChoose");
        Until(delegate { return Visible("ShortcutPresetNew"); }, "result returns to preset cards");
        if (fixedLength)
            Check(Name("ShortcutPresetRecord-practice-editing") == "Точность 100%" &&
                Name("ShortcutPresetRecord-clock-editing").Contains(":"),
                "completed preset shows accuracy and time despite an interrupted repeat");
        CaptureReferenceFrame("ordinary-wpf-shortcut-presets");

        Invoke("ShortcutPresetNew");
        ((ValuePattern)Find("ShortcutPresetTitle").GetCurrentPattern(ValuePattern.Pattern)).SetValue("Личный набор QA");
        var search = (ValuePattern)Find("ShortcutPresetSearch").GetCurrentPattern(ValuePattern.Pattern);
        search.SetValue("Скопировать выделение");
        Invoke("ShortcutPresetAddItem");
        search.SetValue("Вставить из буфера");
        Invoke("ShortcutPresetAddItem");
        if (configurablePresets)
        {
            Check(PresetFrequency("edit-copy") == 1, "a new member defaults to the lowest frequency");
            var weights = Enumerable.Range(1, 3).Select(value => Find("ShortcutPresetFrequency-edit-copy-" + value).Current).ToArray();
            Check(Math.Abs(weights[1].BoundingRectangle.Width - weights[0].BoundingRectangle.Width) <= 2 &&
                weights.Select(weight => weight.HelpText).SequenceEqual(new[] { "Редко", "Часто", "Очень часто" }),
                "three even frequency segments expose their meaning to screen readers");
            search.SetValue("Редактирование");
            var available = Find("ShortcutPresetAvailable");
            Check(available.Current.ControlType == ControlType.List && available.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.NameProperty, "Редактирование")) != null,
                "commands are grouped under visible headings that can also be searched");
        }
        else if (compactPresetControls)
        {
            var lower = Find("ShortcutPresetDecrease-edit-copy").Current;
            var higher = Find("ShortcutPresetIncrease-edit-copy").Current;
            var digit = Find("ShortcutPresetWeight-edit-copy").Current.BoundingRectangle;
            Check(!lower.IsEnabled && higher.IsEnabled && PresetFrequency("edit-copy") == 1,
                "the frequency stepper starts at its lower bound");
            Check(Math.Abs(lower.BoundingRectangle.Width - higher.BoundingRectangle.Width) <= 2 &&
                Math.Abs(lower.BoundingRectangle.Right + higher.BoundingRectangle.Left - digit.Left - digit.Right) <= 4,
                "the frequency value is centered between equally wide buttons");
            ChangePresetFrequency("edit-copy", 5);
            Check(!Find("ShortcutPresetIncrease-edit-copy").Current.IsEnabled && PresetFrequency("edit-copy") == 5,
                "the frequency stepper stops at its upper bound");
        }
        ChangePresetFrequency("edit-copy", 3);
        Invoke("ShortcutPresetRemove-edit-paste");
        Check(!Exists("ShortcutPresetWeight-edit-paste"), "a removal applies to this preset");
        CaptureReferenceFrame("ordinary-wpf-shortcut-preset-editor");
        Invoke("ShortcutPresetSave");
        AutomationElement personal = null;
        Until(delegate
        {
            personal = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty,
                "Настроить набор «Личный набор QA»"));
            return personal != null;
        }, "saved custom preset appears in the catalog");
        string personalId = personal.Current.AutomationId;
        ((InvokePattern)personal.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Until(delegate { return Visible("ShortcutPresetWeight-edit-copy"); }, "saved custom preset is reopened");
        Check(PresetFrequency("edit-copy") == 3 && !Exists("ShortcutPresetWeight-edit-paste"),
            "saved frequency and removal survive reopening");
        Invoke("ShortcutPresets");
        Check(Exists(personalId), "personal preset remains available");
        string presetId = personalId.Substring("ShortcutPresetEdit-".Length);
        if (configurablePresets) SetShortcutPresetLength(100, 70);
        if (!fixedLength) Check(Name("ShortcutPresetTotal-" + presetId).Contains("6 заданий"), "frequency 3 adds two repeats");
        Invoke("ShortcutPresetStart-" + presetId);
        Until(delegate { return Name("ShortcutInstruction") == "Скопировать выделение"; }, "custom preset launches its saved command");
        Check(Name("ShortcutCount").EndsWith(configurablePresets ? "/70" : fixedLength ? "/60" : "/6"),
            "a single-command custom preset receives the configured length");
        Key("F10");
        Invoke("ShortcutChoose");
        Invoke(personalId);
        Invoke("ShortcutPresetCreateCommand");
        Until(delegate { return Visible("ShortcutEditorTitle"); }, "a preset can open a dedicated new command form");
        Invoke("ShortcutEditorBack");
        Until(delegate { return Visible("ShortcutPresetWeight-edit-copy"); }, "cancelling command creation preserves the preset draft");
        Invoke("ShortcutPresetCreateCommand");
        ((ValuePattern)Find("ShortcutEditorTitle").GetCurrentPattern(ValuePattern.Pattern)).SetValue("Действие из набора QA");
        ((ValuePattern)Find("ShortcutEditorKeys").GetCurrentPattern(ValuePattern.Pattern)).SetValue("RCtrl+J");
        Invoke("ShortcutEditorSave");
        Until(delegate { return Exists("ShortcutPresetWeight-edit-copy") && Exists("ShortcutPresetSave"); },
            "new command returns to the same draft");
        RevealShortcutPresetHeader();
        CaptureReferenceFrame("ordinary-wpf-shortcut-preset-added-command");
        Invoke("ShortcutPresetSave");
        Until(delegate { return fixedLength ? Exists("ShortcutPresetStart-" + presetId) :
            Name("ShortcutPresetTotal-" + presetId).Contains("10 заданий"); }, "new command is saved with the original member");
        Invoke("ShortcutPresetStart-" + presetId);
        for (int completed = 0; completed < (configurablePresets ? 70 : fixedLength ? 60 : 10) &&
            Name("ShortcutInstruction") != "Действие из набора QA"; completed++)
        {
            Chord("RCtrl+C");
            int current = completed + 1;
            Until(delegate { return Name("ShortcutCount").StartsWith(current + "/"); }, "advance to new command in saved preset");
        }
        Check(Name("ShortcutInstruction") == "Действие из набора QA", "the saved preset teaches the new command");
        string position = Name("ShortcutCount");
        Chord("RCtrl+J");
        Until(delegate { return Visible("ShortcutChoose") || Name("ShortcutCount") != position; }, "physical input solves the new command");
        if (!Visible("ShortcutChoose")) Key("F10");
        Invoke("ShortcutChoose");
        if (fixedLength) CheckShortcutPresetRecorder(personalId, configurablePresets);
        if (configurablePresets) SetShortcutPresetLength(70, 100);
    }

    private static string CurrentOrdinaryShortcut()
    {
        return Name("ShortcutTape").Trim().Replace("Пр. Ctrl", "RCtrl").Replace("Л. Ctrl", "LCtrl").Replace(" ", "");
    }

    private static void SetShortcutPresetLength(int initial, int length)
    {
        const string picker = "StudioShortcutPresetLength";
        Invoke("ReferenceNav-settings");
        RevealTypingCatalogItem(picker);
        Check(SelectionName(picker) == initial + " заданий", "global preset setup keeps the previously chosen length");
        Select(picker, (length - 50) / 10);
        Check(SelectionName(picker) == length + " заданий", "global preset setup accepts the selected ten-step length");
        Chord("Alt+6");
        Until(delegate { return Visible("ShortcutPresetNew"); }, "return to presets after configuring the length");
    }

    private static void CheckShortcutMistakeReview(string missedChord)
    {
        Until(delegate { return Exists("ShortcutMistakeSummary") && Exists("ShortcutStartReview"); },
            "a missed shortcut appears in the result and offers a review");
        Invoke("ShortcutStartReview");
        Until(delegate { return Visible("ShortcutReviewStage") && Name("ShortcutCount") == "0/40"; },
            "the separate three-stage review starts at zero");
        CaptureReferenceFrame("ordinary-wpf-shortcut-review");
        Chord(missedChord);
        Until(delegate { return Name("ShortcutCount") == "1/40"; }, "the missed gesture is accepted in the review");
        Key("Esc");
        Until(delegate { return Visible("PracticePauseRestart"); }, "review can be paused normally");
        Invoke("PracticePauseRestart");
        Until(delegate { return !Visible("PracticePauseTitle") && Name("ShortcutCount") == "0/40"; },
            "restart repeats the original review from the beginning");
        for (int index = 0; index < 40; index++)
        {
            if (index == 0 || index == 14 || index == 27)
            {
                int stage = index == 0 ? 1 : index == 14 ? 2 : 3;
                Check(Name("ShortcutReviewStage").Contains("Этап " + stage + " из 3") &&
                    Name("ShortcutReviewStage").Contains(stage == 1 ? "0/14" : "0/13"), "review shows the boundary of stage " + stage);
            }
            Chord(missedChord);
            if (index < 39)
                Until(delegate { return Name("ShortcutCount").StartsWith((index + 1) + "/40"); }, "a review gesture advances once");
        }
        Until(delegate { return Visible("ShortcutChoose"); }, "forty review tasks lead to completion");
        Check(!Exists("ShortcutStartReview"), "review results do not offer a nested review");
    }

    private static void RevealShortcutPresetHeader()
    {
        var save = Find("ShortcutPresetSave");
        // Save is docked at the top right in BuildShortcutPresetEditor.
        for (var parent = TreeWalker.RawViewWalker.GetParent(save); parent != null && parent.Current.ProcessId == app.Id;
            parent = TreeWalker.RawViewWalker.GetParent(parent))
        {
            object pattern;
            if (!parent.TryGetCurrentPattern(ScrollPattern.Pattern, out pattern)) continue;
            var scroll = (ScrollPattern)pattern;
            if (scroll.Current.VerticallyScrollable)
                scroll.SetScrollPercent(ScrollPattern.NoScroll, 0);
        }
        Until(delegate
        {
            var bounds = save.Current.BoundingRectangle;
            var frame = window.Current.BoundingRectangle;
            var title = Find("ShortcutPresetTitle").Current.BoundingRectangle;
            return !save.Current.IsOffscreen && !bounds.IsEmpty && frame.Contains(bounds) &&
                !title.IsEmpty && bounds.Bottom <= title.Top && bounds.Left > frame.Left + frame.Width / 2 &&
                bounds.Top >= Find("ReferenceNavigation").Current.BoundingRectangle.Bottom;
        }, "save fits in the right side of the preset header above the title field");
    }

    private static void CheckShortcutPresetRecorder(string personalId, bool configurablePresets)
    {
        Invoke(personalId);
        bool actionNames = Exists("ShortcutPresetActionTitle");
        if (actionNames)
        {
            RevealShortcutPresetHeader();
            Find("ShortcutPresetCreateCommand").SetFocus();
            Until(delegate {
                var visible = window.Current.BoundingRectangle;
                return visible.Contains(Find("ShortcutPresetAddItem").Current.BoundingRectangle) &&
                    visible.Contains(Find("ShortcutPresetCreateCommand").Current.BoundingRectangle);
            }, "both shortcut actions scroll into view");
            var add = Find("ShortcutPresetAddItem").Current.BoundingRectangle;
            var create = Find("ShortcutPresetCreateCommand").Current.BoundingRectangle;
            // The decorative WPF Border has no automation peer. The title
            // input spans the same content column as the two action buttons.
            var fieldBounds = Find("ShortcutPresetTitle").Current.BoundingRectangle;
            var frame = window.Current.BoundingRectangle;
            Check(!add.IsEmpty && !create.IsEmpty && frame.Contains(add) && frame.Contains(create) &&
                Math.Abs(add.Top - create.Top) < 2 && Math.Abs(add.Width - create.Width) < 2 &&
                !fieldBounds.IsEmpty && Math.Abs(add.Left - fieldBounds.Left) < 2 &&
                Math.Abs(create.Right - fieldBounds.Right) < 2 && add.Right <= create.Left,
                "the two shortcut actions share a row evenly without overlap inside the tools card");
            CaptureReferenceFrame("ordinary-wpf-shortcut-actions");
            RevealShortcutPresetHeader();
        }
        Invoke("ShortcutPresetRecordKeys");
        Until(delegate { return Visible("ShortcutPresetCapture") && Find("ShortcutPresetCapture").Current.HasKeyboardFocus; },
            "the recording field takes focus");
        Chord("RCtrl+U");
        Until(delegate { return Exists("ShortcutPresetWeight-recorded/1"); }, "the first chord is added to the draft");
        Chord("Alt+6");
        Until(delegate { return Exists("ShortcutPresetWeight-recorded/2"); },
            "another chord is captured even when it is also a catalog accelerator");
        Chord("RCtrl+U");
        Check(Name("ShortcutPresetCaptureStatus").Contains("уже в наборе") && !Exists("ShortcutPresetWeight-recorded/3"),
            "the recorder leaves duplicate chords out of the draft");
        Key("Esc");
        Check(!Visible("ShortcutPresetCapture") && Exists("ShortcutPresetWeight-recorded/2"),
            "Escape ends recording without discarding the draft");
        if (actionNames)
        {
            var field = (ValuePattern)Find("ShortcutPresetActionTitle").GetCurrentPattern(ValuePattern.Pattern);
            Check(field.Current.Value == "", "an unrecognized recording may be left without an action name");
            Invoke("ShortcutPresetEditAction-edit-copy");
            Check(field.Current.Value == "Скопировать выделение", "a known shortcut offers its catalog name");
            field.SetValue("Копировать из подбора");
        }
        int requestedFrequency = configurablePresets ? 2 : 4;
        ChangePresetFrequency("recorded/1", requestedFrequency);
        Invoke("ShortcutPresetSave");
        Until(delegate { return Exists(personalId); }, "saving the recorded commands returns to the same preset");
        Invoke(personalId);
        var saved = window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
            .Cast<AutomationElement>().Where(button => button.Current.AutomationId.StartsWith("ShortcutPresetRemove-own/")).ToArray();
        Check(saved.Any(button => button.Current.Name == "Убрать «RCtrl+U» из набора") &&
            saved.Any(button => button.Current.Name == "Убрать «LAlt+6» из набора"),
            "both recorded combinations survive reopening the saved preset");
        var recorded = saved.Single(button => button.Current.Name == "Убрать «RCtrl+U» из набора");
        string id = recorded.Current.AutomationId.Substring("ShortcutPresetRemove-".Length);
        Check(PresetFrequency(id) == requestedFrequency, "recorded commands retain their chosen frequency");
        if (actionNames)
        {
            Invoke("ShortcutPresetEditAction-edit-copy");
            var field = (ValuePattern)Find("ShortcutPresetActionTitle").GetCurrentPattern(ValuePattern.Pattern);
            Check(field.Current.Value == "Копировать из подбора", "a preset action name survives saving and reopening");
        }
        Invoke("ShortcutPresets");
    }

    private static int PresetFrequency(string id)
    {
        var indicator = Find("ShortcutPresetWeight-" + id);
        return int.Parse(Exists("ShortcutPresetIncrease-" + id) ? indicator.Current.Name :
            ((SelectionPattern)indicator.GetCurrentPattern(SelectionPattern.Pattern)).Current.GetSelection()[0].Current.Name);
    }

    private static void ChangePresetFrequency(string id, int target)
    {
        string segment = "ShortcutPresetFrequency-" + id + "-" + target;
        if (Exists(segment))
        {
            ((SelectionItemPattern)Find(segment).GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            Until(delegate { return PresetFrequency(id) == target; }, "frequency segment is selected");
            return;
        }
        if (!Exists("ShortcutPresetIncrease-" + id))
        {
            Select("ShortcutPresetWeight-" + id, target - 1);
            return;
        }
        int current = PresetFrequency(id);
        string action = current < target ? "ShortcutPresetIncrease-" : "ShortcutPresetDecrease-";
        for (int click = 0; click < Math.Abs(target - current); click++) Invoke(action + id);
        Check(PresetFrequency(id) == target, "stepper updates the displayed frequency");
    }

    private static void CheckOrdinaryHotkeyClose()
    {
        const string title = "Закрыть тренажёр?";
        const string cancel = "StudioCancel";
        AutomationElement dialog = null;
        RequestClose();
        Until(delegate { return (dialog = FindOwnedDialog(title, cancel)) != null; }, "close confirmation in Hotkeys");
        InvokeDialog(dialog, cancel);
        Until(delegate { return FindOwnedDialog(title, cancel) == null && Visible("ShortcutGroup"); },
            "cancel keeps the Hotkeys catalog open");
        RequestClose();
        Until(delegate { return (dialog = FindOwnedDialog(title, cancel)) != null; }, "close confirmation opens again");
        InvokeDialog(dialog, "StudioSave");
        UntilExit();
    }

    // A learner can reuse a demonstrated shortcut for a new target. The target
    // itself still comes from the current task and the simulated editor.
    private static string RecordedAction(string prompt, string editor)
    {
        if (editor.StartsWith("editor:palette:")) return "select-palette-command";
        if (editor.StartsWith("editor:quick-open:") && !prompt.EndsWith("из списка недавних"))
            return "select-project-folder";
        if (prompt.StartsWith("Закройте пустую вкладку") || prompt.StartsWith("Закройте правую группу"))
            return "close-editor-tab";
        if (prompt.StartsWith("Переключитесь на вкладку «") || prompt == "Переключите вкладку")
            return "cycle-editor-tabs";
        if (prompt.EndsWith("дополнительную боковую панель справа", StringComparison.Ordinal))
            return "toggle-secondary-sidebar";
        if (prompt == "Скройте нижнюю панель" || prompt == "Снова покажите нижнюю панель терминала")
            return "toggle-bottom-panel";
        return prompt;
    }

    private static void CheckRecordedLoop()
    {
        Chord("Alt+1");
        Until(delegate { return Exists("LabDesktopProfile-ubuntu"); }, "Live desktop selector");
        string previous = Find("LabDesktopProfile-windows").Current.Name.Contains("выбрано") ? "windows" : "ubuntu";
        Invoke("LabDesktopProfile-windows");
        Check(!Exists("RecordedMissions"), "the Ubuntu routine is scoped to its desktop");
        Invoke("LabDesktopProfile-ubuntu");
        if (hasUpdatedCatalogs)
        {
            Check(!Exists("RecordedMissions") && !Exists("RecordedStart-code-recording-navigation"), "the Ubuntu home only shows the Live catalog");
            var selector = Find("LabDesktopProfile-windows").Current.BoundingRectangle;
            var tile = Find("HomeClass-code").Current.BoundingRectangle;
            Check(selector.Top < tile.Top && selector.Right >= tile.Right, "the OS selector sits in the upper-right of Live");
            Invoke("LiveConfigure-code");
            Until(delegate { return Visible("RecordedStart-code-recording-navigation"); }, "the recorded route remains available in VS Code settings");
        }
        else
        {
            Until(delegate { return Visible("RecordedMissions"); }, "recorded workflows in Ubuntu");
            ((ExpandCollapsePattern)Find("RecordedMissions").GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
        }
        Invoke("RecordedStart-code-recording-navigation");
        Until(delegate { return Visible("LabDesktop") && Visible("RecordedLoopContext"); }, "recorded workflow opens the Live scene");
        Check(Name("RecordedLoopContext").Contains("Круг 1") && !Visible("LabClock"), "first lap with no time cap");
        uint pid;
        uint thread = GetWindowThreadProcessId(trainer, out pid);
        IntPtr previousLayout = GetKeyboardLayout(thread);
        try
        {
            SetNativeLessonLayout(thread, "00000409", 0x0409);
            bool sawFolderPicker = false, sawHiddenExplorer = false, sawReopenedExplorer = false;
            bool sawSidebar = false, sawTerminal = false, sawMaximized = false, killed = false;
            bool namedNewFile = false, sawRightFile = false, sawLeftSource = false;
            var demonstrated = new Dictionary<string, string>(StringComparer.Ordinal);
            var practiceText = new Dictionary<string, string>(StringComparer.Ordinal);
            bool recalledSequence = false, confirmedSequence = false, appliedToNewTarget = false;
            for (int step = 0; step < 150 && Name("RecordedLoopContext").Contains("Круг 1"); step++)
            {
                var scene = Find("LabDesktop").Current;
                string prompt = Name("LabTask");
                string context = Name("RecordedLoopContext");
                bool guided = context.StartsWith("Разбор с подсказкой", StringComparison.Ordinal);
                bool recall = context.StartsWith("Вспомните", StringComparison.Ordinal);
                bool confirmation = context.StartsWith("Закрепление", StringComparison.Ordinal);
                bool application = context.StartsWith("Самостоятельное применение", StringComparison.Ordinal);
                string action = RecordedAction(prompt, scene.ItemStatus);
                string text = "", physical = "";
                if (guided)
                {
                    text = Find("LabTask").Current.HelpText;
                    if (Visible("LabKeys")) physical = Find("LabKeys").Current.HelpText;
                }
                else
                {
                    Check((recall || confirmation || application) && !Visible("LabKeys"),
                        "the independent prompt conceals its answer: " + prompt);
                    Check(demonstrated.TryGetValue(action, out physical), "recall a demonstrated action: " + prompt);
                    if (!practiceText.TryGetValue(prompt, out text)) text = "";
                    if (application && prompt.StartsWith("Закройте правую группу")) appliedToNewTarget = true;
                }
                if (scene.ItemStatus.Contains("Левый проводник скрыт")) sawHiddenExplorer = true;
                if (sawHiddenExplorer && scene.ItemStatus.StartsWith("editor:explorer:") &&
                    scene.ItemStatus.Contains("Левый проводник открыт")) sawReopenedExplorer = true;
                if (scene.ItemStatus.Contains("Дополнительная боковая панель открыта")) sawSidebar = true;
                if (scene.ItemStatus.Contains("Нижняя панель открыта") && scene.ItemStatus.Contains("bash (2)")) sawTerminal = true;
                if (scene.ItemStatus.Contains("Нижняя панель развёрнута")) sawMaximized = true;
                if (scene.HelpText.StartsWith("Активна правая область.") && namedNewFile && scene.HelpText.Contains(".py"))
                    sawRightFile = true;
                if (scene.HelpText.StartsWith("Активна левая область.") && namedNewFile && scene.HelpText.Contains("main.py"))
                    sawLeftSource = true;
                if (scene.ItemStatus.StartsWith("editor:quick-open:") && prompt.EndsWith("из списка недавних", StringComparison.Ordinal))
                {
                    Check(scene.HelpText.StartsWith("Недавние проекты.", StringComparison.Ordinal) &&
                          scene.HelpText.Contains("Выбрано: symbol-lab.") && scene.HelpText.Contains("notes-app"),
                        "the recent-project list contains alternatives and selects the recorded project");
                }
                else if (scene.ItemStatus.StartsWith("editor:quick-open:"))
                {
                    if (text.Length == 0) text = QuotedRecordedTarget(prompt);
                }
                if (action == "select-project-folder" && text.Length > 0)
                {
                    sawFolderPicker = true;
                    Check(scene.HelpText.Contains(text), "requested project is visible along with other folders");
                    foreach (char c in text) Send(Character(c));
                    Until(delegate { return Find("LabDesktop").Current.HelpText.Contains("Выбрано: " + text + "."); },
                        "the folder chooser selects the requested project");
                }
                if (action == "select-palette-command")
                {
                    if (text.Length == 0)
                        text = prompt == "Выберите команду создания файла" ? "File: New File..." : QuotedRecordedTarget(prompt);
                    Check(text.Length > 0, "the current task identifies its palette target");
                    Check(scene.HelpText.Contains(text), "requested command is visible in the palette, including over the maximized terminal");
                    foreach (char c in text) Send(Character(c));
                    Until(delegate { return Find("LabDesktop").Current.HelpText.Contains("Выбрано: " + text + "."); },
                        "filter the displayed palette and select its current target");
                    if (guided && Visible("LabKeys")) physical = Find("LabKeys").Current.HelpText;
                    if (text == "Terminal: Kill All Terminals") killed = true;
                }
                if (scene.ItemStatus.StartsWith("editor:file-name:"))
                {
                    Check(prompt.Contains("/") && text.EndsWith(".py"), "new file prompt names a subfolder and a Python file");
                    foreach (char c in text) Send(Character(c));
                    physical = "Enter";
                    namedNewFile = true;
                }
                double before = OrdinaryCourseValue();
                string taskBeforeAction = Name("LabTask");
                if (guided && physical.Length > 0)
                {
                    demonstrated[action] = physical;
                    practiceText[prompt] = practiceText[taskBeforeAction] = text;
                }
                if (prompt.StartsWith("Выберите подпапку"))
                {
                    for (int row = 0; row < 24 && OrdinaryCourseValue() == before && Name("LabTask") == prompt; row++)
                        Chord("Down");
                }
                else
                {
                    Check(physical.Length > 0, "the current action has a demonstrated physical input: " + taskBeforeAction);
                    if (physical.Contains(" → ")) { recalledSequence |= recall; confirmedSequence |= confirmation; }
                    foreach (string key in physical.Split(new[] { " → " }, StringSplitOptions.None)) Chord(key);
                }
                Until(delegate { return OrdinaryCourseValue() != before || Name("LabTask") != taskBeforeAction ||
                    Name("RecordedLoopContext").Contains("Круг 2"); }, "advance after " + taskBeforeAction);
            }
            Check(recalledSequence && confirmedSequence && appliedToNewTarget,
                "the recording tests a two-part shortcut twice and applies a learned command to a new target");
            Check(sawFolderPicker && sawHiddenExplorer && sawReopenedExplorer && sawSidebar && sawTerminal &&
                sawMaximized && killed && namedNewFile && sawRightFile && sawLeftSource &&
                Name("RecordedLoopContext").Contains("Круг 2") && Find("LabDesktop").Current.ItemStatus.Contains("Нижняя панель закрыта"),
                "a full VS Code loop uses the Explorer, creates a file, and returns to Welcome");
        }
        finally { SendMessage(trainer, 0x50, IntPtr.Zero, previousLayout); }
        Key("Esc");
        Until(delegate { return Visible("LabPauseResult"); }, "pause the recorded routine");
        Invoke("LabPauseFinish");
        Until(delegate { return Visible("LabResult"); }, "finish a recorded session without a time cap");
        Invoke("LabRepeat");
        Until(delegate { return !Visible("LabResult") && Visible("RecordedLoopContext"); }, "repeat the same routine");
        Invoke("LabBack");
        Until(delegate { return Visible(hasUpdatedCatalogs ? "HomeClass-code" : "RecordedMissions"); }, "back to Live catalog");
        if (previous == "windows") Invoke("LabDesktopProfile-windows");
    }

    private static string QuotedRecordedTarget(string prompt)
    {
        int start = prompt.IndexOf('«'), end = prompt.LastIndexOf('»');
        return start >= 0 && end > start ? prompt.Substring(start + 1, end - start - 1) : "";
    }

    private static string OrdinaryVisibleKeys()
    {
        if (!Visible("LabKeys")) return "";
        // Read the accessible label of the actual rendered keycap cluster, not
        // ItemStatus, which is populated only for instrumented sessions.
        string caption = Name("LabKeys");
        int end = caption.IndexOf("   ·   шаг ", StringComparison.Ordinal);
        return (end < 0 ? caption : caption.Substring(0, end)).Replace(" ", "");
    }

    internal static int RunOrdinaryWpfLaunch(string executable, string output)
    {
        bool restoreReducedMotion = false;
        var storyAuditElapsed = Stopwatch.StartNew();
        try
        {
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
                throw new InvalidOperationException("This check is for an isolated GitHub Actions Windows user only.");
            var profile = Path.Combine(Environment.GetEnvironmentVariable("NABIRASHKA_DEV_PROFILE") ??
                                       Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                       "TouchTypingStudio", "progress.xml");
            // The same isolated runner has already launched the ordinary
            // typing test. It may have authentic typing history, but must
            // never have a prepared or old Live checkpoint for this test.
            bool freshProfile = !File.Exists(profile);
            if (!freshProfile)
            {
                var initial = new XmlDocument { XmlResolver = null };
                initial.Load(profile);
                Check(initial.SelectNodes("/StudioProfile/LiveDrafts/LiveDraft").Count == 0 &&
                      initial.SelectNodes("/StudioProfile/LabSessions/LabSessionRecord").Count == 0,
                      "ordinary mode starts without pre-existing Live progress");
            }
            evidenceDirectory = Directory.CreateDirectory(output).FullName;
            if (SetThreadDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero)
                throw new InvalidOperationException("Windows desktop cannot be captured.");
            var fileVersion = FileVersionInfo.GetVersionInfo(executable);
            var applicationVersion = new Version(fileVersion.FileMajorPart, fileVersion.FileMinorPart, fileVersion.FileBuildPart);
            hasLockedShell = applicationVersion.CompareTo(new Version(2, 6, 4)) >= 0;
            hasArcadePanels = applicationVersion.CompareTo(new Version(2, 7, 1)) >= 0;
            hasDedicatedShortcuts = applicationVersion.CompareTo(new Version(2, 7, 2)) >= 0;
            hasUpdatedCatalogs = applicationVersion.CompareTo(new Version(2, 7, 4)) >= 0;
            hasCuratedPractice = applicationVersion.CompareTo(new Version(2, 7, 5)) >= 0;
            hasSharedWorkoutPaint = applicationVersion.CompareTo(new Version(2, 7, 8)) >= 0;
            bool updatedPractice = applicationVersion.CompareTo(new Version(2, 8, 0)) >= 0;
            bool configurablePresets = applicationVersion.CompareTo(new Version(2, 8, 1)) >= 0;
            bool hasTrainingHistory = applicationVersion.CompareTo(new Version(2, 0, 1)) >= 0 && !hasLockedShell;
            bool hasFocusRouting = applicationVersion.CompareTo(new Version(2, 6, 1)) >= 0;
            hasTrueType = applicationVersion.CompareTo(new Version(2, 6, 3)) >= 0;
            bool hasTypingThemes = applicationVersion.CompareTo(new Version(2, 6, 2)) >= 0;
            if (hasTypingThemes)
            {
                int animation;
                if (!GetAnimationPreference(SpiGetClientAreaAnimation, 0, out animation, 0))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                if (animation == 0)
                {
                    // This disposable desktop may start with reduced motion. Enable
                    // animation for the test session without writing the profile.
                    if (!SetAnimationPreference(SpiSetClientAreaAnimation, 0, new IntPtr(1), 0))
                        throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                    restoreReducedMotion = true;
                }
                Check(GetAnimationPreference(SpiGetClientAreaAnimation, 0, out animation, 0) && animation != 0,
                    "the isolated desktop permits client-area animation before the application starts");
            }
            AttachOrdinaryWpf(executable, hasTrainingHistory);
            if (Environment.GetEnvironmentVariable("QA_COLLAGE_OBSERVER") == "1")
            {
                Check(freshProfile, "isolated collage profile");
                Chord("Alt+2");
                Until(delegate { return Visible("TypingCatalog-RU"); }, "typing before progress map");
                ReadTypingKeyMap("RU");
                CheckRemovedActivityShortcut();
                CheckCollageDisplay();
                CheckTitleRestart(executable, hasTrainingHistory);
                return 0;
            }
            if (applicationVersion >= new Version(3, 4, 14)) CheckMouseRestrictions();
            CaptureReferenceFrame("ordinary-wpf-01-catalog");
            if (hasTrainingHistory)
            {
                OpenTrainingHistory();
                Check(!Exists("JourneyConfirm") && !Exists("JourneyGoal-fluency"), "no planning controls in exercise history");
                if (freshProfile) Check(Visible("PracticeHistoryEmpty"), "a fresh profile has no invented replay cards");
                Chord("Alt+1");
                Until(delegate { return Visible("HomeClass-chrome"); }, "Live is still reachable from the empty history page");
            }
            Find("HomeClass-chrome").SetFocus();
            Key("Enter");
            Until(delegate { return Visible("LabDesktop") && OrdinaryCourseValue() == 0; }, "ordinary Chrome course");
            Check(OrdinaryVisibleKeys() == "ЛевыйCtrl+L", "expected fresh real course standard action, observed: " + OrdinaryVisibleKeys());
            if (hasFocusRouting) CheckActiveLiveControls();
            Chord("LCtrl+L");
            Until(delegate { return OrdinaryCourseValue() == 1 && OrdinaryVisibleKeys() == "ПравыйCtrl+C"; },
                  "location submitted to the virtual address field");
            Chord("LCtrl+C");
            Check(OrdinaryCourseValue() == 1 && OrdinaryVisibleKeys() == "ПравыйCtrl+C",
                  "left Ctrl cannot complete a left-hand letter");
            Chord("RCtrl+C");
            Until(delegate { return OrdinaryCourseValue() == 2; }, "right Ctrl copies the address");
            CaptureReferenceFrame("ordinary-wpf-02-address");
            Invoke("LabBack");
            Until(delegate { return Visible("HomeClass-chrome") && !Visible("LiveResume-chrome"); }, "direct return to catalog");
            RequestClose(); UntilExit(); app.Dispose(); app = null;

            AttachOrdinaryWpf(executable, hasTrainingHistory);
            Check(!Visible("LiveResume-chrome"), "return to catalog discarded the partial attempt");
            Find("HomeClass-chrome").SetFocus(); Key("Enter");
            Until(delegate { return Visible("LabDesktop") && OrdinaryCourseValue() == 0; }, "fresh attempt after restart");
            Check(OrdinaryVisibleKeys() == "ЛевыйCtrl+L", "restart opens the first objective: " + OrdinaryVisibleKeys());
            CaptureReferenceFrame("ordinary-wpf-03-fresh-start");
            Invoke("LabBack");
            Until(delegate { return Visible("HomeClass-chrome"); }, "return to ordinary route");
            // Intentionally crash only a child of this disposable test's own app.
            // The next card launch should also start a fresh exercise.
            StopOwnedPracticeEngine();
            Find("HomeClass-chrome").SetFocus(); Key("Enter");
            Until(delegate { return Visible("LabDesktop") && OrdinaryCourseValue() == 0; },
                  "desktop menu recovers and starts a fresh exercise");
            Check(OrdinaryVisibleKeys() == "ЛевыйCtrl+L", "expected first action after engine relaunch");
            Invoke("LabBack");
            Until(delegate { return Visible("HomeClass-chrome"); }, "second return to ordinary route");
            Chord("Alt+2");
            Until(delegate { return Visible("TypingCatalog-EN"); }, "ordinary typing catalog");
            Invoke("TypingCatalog-RU");
            Until(delegate { return Visible("TypingRow-lesson:stamina-ru-1"); }, "Russian course");
            CheckOriginalLessons("ru", 1, 24);
            Invoke("TypingCatalog-EN");
            Until(delegate { return Visible("TypingRow-lesson:stamina-en-25"); }, "English course");
            CheckOriginalLessons("en", 25, 52);
            var first = Find("TypingRow-lesson:stamina-en-25").Current.BoundingRectangle;
            double right = first.Right;
            foreach (string suffix in new[] { "26", "27", "28" })
            {
                var next = Find("TypingRow-lesson:stamina-en-" + suffix).Current.BoundingRectangle;
                Check(Math.Abs(next.Top - first.Top) <= 2 && next.Left > right && Math.Abs(next.Height - first.Height) <= 2
                    && next.Height >= 100 && next.Height < next.Width, "four compact lesson cards align in the first row");
                right = next.Right;
            }
            CaptureReferenceFrame("ordinary-wpf-04-typing-catalog");
            if (hasLockedShell) CheckLockedShell(applicationVersion, fileVersion.ProductVersion);
            else if (hasTypingThemes) CheckTypingThemePolicy();
            bool hasPhysicalKeyProgress = applicationVersion >= new Version(2, 8, 5);
            if (hasPhysicalKeyProgress) CheckTypingKeypadProgress(applicationVersion >= new Version(3, 4, 14));
            if (hasTrueType) CheckTrueTypeLesson(hasPhysicalKeyProgress);
            if (applicationVersion >= new Version(2, 6, 5)) CheckPaintExperiment();
            if (applicationVersion >= new Version(2, 6, 6)) CheckPaintRefinement();
            CheckBilingualSession(hasTrainingHistory, hasFocusRouting, hasTypingThemes, applicationVersion >= new Version(2, 7, 0),
                applicationVersion >= new Version(3, 4, 13));
            if (applicationVersion >= new Version(2, 7, 3))
                CheckCodePractice(applicationVersion >= new Version(2, 7, 6), applicationVersion >= new Version(2, 7, 7));
            if (hasCuratedPractice) CheckCuratedPractice(applicationVersion >= new Version(2, 7, 9),
                applicationVersion >= new Version(3, 5, 9), applicationVersion >= new Version(3, 5, 10), applicationVersion == new Version(3, 5, 12));
            Invoke("TypingCatalog-lessons");
            Invoke("TypingCatalog-EN");
            StopOwnedPracticeEngine();
            Invoke("TypingRow-lesson:stamina-en-25");
            Until(delegate { return Visible("TypingCount"); }, "typing start recovers the engine too");
            Key("F10");
            Until(delegate { return Visible("TypingChoose"); }, "typing result after recovered start");
            Invoke("TypingChoose");
            CheckPersonalCircle(hasTrainingHistory);
            CheckOrdinaryLiveExam(hasFocusRouting);
            CheckOrdinaryTypingExam(hasTypingThemes, updatedPractice, applicationVersion >= new Version(2, 8, 2),
                applicationVersion >= new Version(2, 8, 10), applicationVersion >= new Version(3, 4, 11));
            if (hasTrainingHistory) CheckExamHistoryReplay(hasTypingThemes);
            CheckRecordedLoop();
            CheckShortcutPresets(hasFocusRouting, updatedPractice, configurablePresets);
            if (hasTrainingHistory) CheckShortcutHistoryReplay();
            CheckHotkeyCatalog(updatedPractice);
            CheckOrdinaryHotkeyClose();
            Console.WriteLine("PASS Windows exact EXE, no launch flags, clean profile -> course -> catalog -> fresh start -> typing.");
            return 0;
        }
        catch(Exception ex)
        {
            Console.Error.WriteLine(ex);
            try
            {
                if (app != null && !app.HasExited)
                {
                    DumpProcessWindows();
                    uint foregroundOwner;
                    GetWindowThreadProcessId(GetForegroundWindow(), out foregroundOwner);
                    if (foregroundOwner == (uint)app.Id) CaptureReferenceFrame("ordinary-wpf-failure");
                }
            }
            catch(Exception detail) { Console.Error.WriteLine(detail); }
            return 1;
        }
        finally
        {
            Console.WriteLine("P33 ordinary elapsed seconds=" + storyAuditElapsed.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            try
            {
                if (app != null && !app.HasExited) { app.Kill(); app.WaitForExit(4000); }
            }
            finally
            {
                if (restoreReducedMotion)
                {
                    int animationEnabled;
                    if (!SetAnimationPreference(SpiSetClientAreaAnimation, 0, IntPtr.Zero, 0)
                        || !GetAnimationPreference(SpiGetClientAreaAnimation, 0, out animationEnabled, 0))
                        throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                    Check(animationEnabled == 0, "restored the hosted Windows client area animation preference");
                }
            }
        }
    }
}

internal static class OrdinaryWpfLaunchMain
{
    [STAThread]
    private static int Main(string[] args)
    {
        return args.Length == 2 ? LiveUiSmoke.RunOrdinaryWpfLaunch(Path.GetFullPath(args[0]), Path.GetFullPath(args[1])) : 2;
    }
}
