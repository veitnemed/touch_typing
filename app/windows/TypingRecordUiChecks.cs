// Narrow native acceptance. Read the accessibility controls and the real
// card surfaces from the owned WPF process; never photograph an unrelated window.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

internal static class TypingRecordUiChecks
{
    [StructLayout(LayoutKind.Sequential)] private struct Pt { internal int X, Y; }
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr token);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Pt point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr info);

    private static AutomationElement root;
    private static IntPtr window;
    private static AutomationElement Find(string id)
    {
        return root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
    }
    private static void Until(Func<bool> ok, string topic)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 15000)
        {
            try { if (ok()) return; } catch (ElementNotAvailableException) { }
            Thread.Sleep(80);
        }
        throw new Exception("Timeout: " + topic);
    }
    private static void Assert(bool value, string why) { if (!value) throw new Exception(why); }
    private static void Own() { Assert(GetForegroundWindow() == window, "Trainer is not in foreground."); }
    private static void Key(byte vk, bool down) { Own(); keybd_event(vk, 0, down ? 0U : 2U, UIntPtr.Zero); }
    private static void EnterCourse(bool curatedPractice)
    {
        Key(0x12, true); Key(0x32, true); Key(0x32, false); Key(0x12, false); // Alt+2
        Until(delegate { return Find("TypingCatalog-free") != null; }, "practice tabs");
        var free = Find("TypingCatalog-free");
        ((InvokePattern)free.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Until(delegate { return Find(curatedPractice ? "TypingRow-Bilingual" : "TypingRow-Russian") != null; }, "ordinary practice row");
    }
    private static bool ColorInCard(Bitmap image, int sx, int sy, AutomationElement element, Color expected)
    {
        var box = element.Current.BoundingRectangle;
        int y = (int)(box.Top + box.Height / 2) - sy;
        int left = (int)box.Left - sx, end = (int)Math.Min(left + box.Width / 5, left + 50);
        int pixels = 0;
        for (int yy = Math.Max(0,y-4); yy < Math.Min(image.Height,y+5); yy++)
            for (int xx = Math.Max(0,left+2); xx < Math.Min(image.Width,end); xx++)
            {
                var c = image.GetPixel(xx, yy);
                if (Math.Abs(c.R - expected.R) < 12 && Math.Abs(c.G - expected.G) < 12 &&
                    Math.Abs(c.B - expected.B) < 12) pixels++;
            }
        return pixels >= 4;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Process trainer = null;
        try
        {
            if (args.Length != 2 || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT")))
                throw new Exception("Use Test-TypingCardRecords.ps1: it prepares an isolated QA profile.");
            Assert(SetProcessDpiAwarenessContext(new IntPtr(-4)), "Cannot map UIA physical coordinates.");
            trainer = Process.Start(new ProcessStartInfo(Path.GetFullPath(args[0]), "--qa --live") {
                WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(args[0])) });
            Until(delegate { trainer.Refresh(); window = trainer.MainWindowHandle; return window != IntPtr.Zero; }, "own WPF window");
            root = AutomationElement.FromHandle(window);
            SetForegroundWindow(window);
            Until(delegate { return window == GetForegroundWindow() && (Find("ReferenceNavigation") != null || Find("ReferenceNav-learn") != null); }, "active Live shell");
            TypingProofClient.Fit(trainer, window);
            var fileVersion = FileVersionInfo.GetVersionInfo(args[0]);
            var version = new Version(fileVersion.FileMajorPart, fileVersion.FileMinorPart, fileVersion.FileBuildPart);
            bool dedicatedShortcuts = version >= new Version(2, 7, 2), curatedPractice = version >= new Version(2, 7, 5);
            EnterCourse(curatedPractice);
            // This seed is deliberately shared with GTK. The 4s English attempt lost
            // on accuracy; the 60s tied attempt lost on *active duration*.
            string[,] checks = {
                {"Russian","89,99%","01:11","#39202B"}, {"English","98%","00:25","#142F28"},
                {"WordsRU","98%","—","#142F28"}, {"WordsEN","97,49%","00:32","#142F28"},
                {"Digits","97,5%","00:20","#142F28"}, {"TopRow","90%","00:40","#34271D"} };
            foreach (string retired in new[] { "Hotkeys", "SystemHotkeys", "WordsDigitsHotkeys" })
                Assert((Find("TypingRow-" + retired) == null) == dedicatedShortcuts, "versioned shortcut route: " + retired);
            if (!curatedPractice)
                Until(delegate { var b = Find("TypingRow-English"); return b != null && b.Current.Name.Contains("00:25"); }, "paired record load");
            Thread.Sleep(300);
            Own();
            var frame = TypingProofClient.Visible(trainer, window);
            if (!curatedPractice) using (var image = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppRgb))
            {
                for (int i = 0; i < checks.GetLength(0); i++)
                {
                    var mode = checks[i,0];
                    var b = Find("TypingRow-" + mode);
                    Assert(b != null, "Missing row " + mode);
                    b.SetFocus();
                    Until(delegate { return !b.Current.IsOffscreen && b.Current.HasKeyboardFocus; }, "scroll to " + mode);
                    Own();
                    using (var graphics = Graphics.FromImage(image))
                        graphics.CopyFromScreen(frame.X, frame.Y, 0, 0, image.Size, CopyPixelOperation.SourceCopy);
                    var box = b.Current.BoundingRectangle;
                    Assert(GetAncestor(WindowFromPoint(new Pt { X=(int)(box.Left + box.Width/2), Y=(int)(box.Top+box.Height/2) }),2) == window,
                        "Overlapped row " + mode);
                    var name = b.Current.Name;
                    bool time = checks[i,2] == "—" && version >= new Version(2, 7, 4) ? !name.Contains("Активное время") :
                        name.Contains("попытки: " + checks[i,2] + ".");
                    Assert(name.Contains("точность: " + checks[i,1] + ".") && time, name);
                    Assert(name.Contains("прежней версии") == (mode == "WordsRU"), name);
                    string surface = dedicatedShortcuts ? "#2B201C" : checks[i,3];
                    Assert(ColorInCard(image, frame.X, frame.Y, b, ColorTranslator.FromHtml(surface)),
                        "Expected card surface " + surface + " not on " + mode);
                    Console.WriteLine("PASS WPF " + mode + " " + checks[i,1] + " " + checks[i,2] + " " + surface);
                }
                Own();
                image.Save(Path.Combine(args[1],"typing-course-records.png"),ImageFormat.Png);
            }
            var course = Find("TypingCatalog-lessons");
            ((InvokePattern)course.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            Until(delegate { var b = Find("TypingCatalog-EN"); return b != null && !b.Current.IsOffscreen; }, "course layouts");
            var english = Find("TypingCatalog-EN");
            ((InvokePattern)english.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            string prefix = "TypingRow-lesson:stamina-en-";
            Until(delegate { var b = Find(prefix + "25"); return b != null && b.Current.Name.Contains("00:44"); },
                  "course personal bests");
            Find(prefix + "25").SetFocus();
            Until(delegate { return Find(prefix + "25").Current.HasKeyboardFocus; }, "first visible record");
            using (var image = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppRgb))
            {
                Own();
                using (var graphics = Graphics.FromImage(image))
                    graphics.CopyFromScreen(frame.X, frame.Y, 0, 0, image.Size, CopyPixelOperation.SourceCopy);
                string[,] courseChecks = { { "25", "98%", "00:44", "#142F28" },
                    { "26", "94%", "01:07", "#34271D" }, { "27", "86%", "01:32", "#39202B" } };
                for (int i = 0; i < courseChecks.GetLength(0); i++)
                {
                    var card = Find(prefix + courseChecks[i, 0]);
                    Assert(card.Current.Name.Contains(courseChecks[i, 1]) && card.Current.Name.Contains(courseChecks[i, 2]),
                        "Incorrect course record " + card.Current.Name);
                    Assert(ColorInCard(image, frame.X, frame.Y, card, ColorTranslator.FromHtml(courseChecks[i, 3])),
                        "Course result surface " + courseChecks[i, 0]);
                }
                Assert(Find(prefix + "28").Current.Name.Contains("Нет завершённых"), "New course lesson");
                image.Save(Path.Combine(args[1], "course-lesson-records.png"), ImageFormat.Png);
                const string readingPrefix = "lesson:reading-en-";
                if (curatedPractice)
                {
                    Assert(Find("TypingGroup-reading") == null, "Course no longer displays the reading group.");
                    ((InvokePattern)Find("TypingCatalog-free").GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    ((InvokePattern)Find("TypingPractice-EN").GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    Until(delegate { return Find("TypingRow-" + readingPrefix + "words") != null; }, "English authored reading in Practice");
                }
                var reading = Find("TypingRow-" + readingPrefix + "words");
                Assert(reading != null && Find("TypingGroup-reading") != null, "Reading section must be its own group.");
                reading.SetFocus();
                Until(delegate { return !reading.Current.IsOffscreen && reading.Current.HasKeyboardFocus; }, "scroll to the reading panel");
                var first = reading.Current.BoundingRectangle;
                var sentences = Find("TypingRow-" + readingPrefix + "sentences").Current.BoundingRectangle;
                var marks = Find("TypingRow-" + readingPrefix + "marks").Current.BoundingRectangle;
                Assert(Math.Abs(first.Top - marks.Top) < 2 && first.Right < sentences.Left && sentences.Right < marks.Left,
                    "Reading exercises occupy a dedicated, evenly spaced three-column row.");
                var mode = Find("TypingTrueType-" + readingPrefix + "words");
                Assert(mode != null && mode.Current.IsKeyboardFocusable &&
                    reading.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, mode.Current.AutomationId)) == null,
                    "True Type remains a separate action from the classic reading exercise.");
                var action = mode.Current.BoundingRectangle;
                Assert(Math.Abs(first.Left + first.Right - action.Left - action.Right) < 4 && action.Bottom < first.Bottom,
                    "Reading action is centered in the panel's lower deck.");
                Own();
                using (var graphics = Graphics.FromImage(image))
                    graphics.CopyFromScreen(frame.X, frame.Y, 0, 0, image.Size, CopyPixelOperation.SourceCopy);
                Assert(ColorInCard(image, frame.X, frame.Y, reading, ColorTranslator.FromHtml("#472334")),
                    "Reading panel must use the rose family.");
                Assert(ColorInCard(image, frame.X, frame.Y, mode, ColorTranslator.FromHtml("#8CE7C3")),
                    "True Type must use the mint key face.");
                image.Save(Path.Combine(args[1], "course-reading-panels.png"), ImageFormat.Png);
            }
            ((InvokePattern)Find("TypingCatalog-free").GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            string start = curatedPractice ? "TypingRow-lesson:reading-en-words" : "TypingRow-English";
            Until(delegate { return Find(start) != null; }, "return to practice");
            Find(start).SetFocus();
            Key(0x0D,true); Key(0x0D,false);
            Until(delegate { return Find("TypingSessionBar") != null; }, "Enter starts the standard typing lesson");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            // Terminate only the process started with this disposable profile. The
            // GUI intentionally prompts on close, so an unattended test cannot use it.
            if (trainer != null) { if (!trainer.HasExited) { trainer.Kill(); trainer.WaitForExit(3000); } trainer.Dispose(); }
        }
    }
}
