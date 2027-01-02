// Compile with LiveUiSmoke.cs. Reuses its foreground/process-ownership guards and scan-code input.
// The application is the EXE from the ZIP, not code linked into this test process.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Automation;
using System.Xml;

internal static partial class LiveUiSmoke
{
    private static string ReviewFile { get { return Path.Combine(Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT"), "TouchTypingStudio-QA", "progress.xml"); } }
    private static XmlDocument ReviewProfile()
    {
        var doc = new XmlDocument { XmlResolver = null };
        using (var fs = new FileStream(ReviewFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            doc.Load(fs);
        return doc;
    }

    private static void OpenReviewApp(string path)
    {
        app = Process.Start(new ProcessStartInfo(path, "--qa --live") { WorkingDirectory = Path.GetDirectoryName(path) });
        Until(delegate { app.Refresh(); trainer = app.MainWindowHandle; return trainer != IntPtr.Zero; }, "WPF window from release ZIP", 15000);
        window = AutomationElement.FromHandle(trainer);
        Check(window.Current.ProcessId == app.Id, "All upcoming input is scoped to the owned QA window");
        Focus();
        TypingProofClient.Fit(app, trainer);
        uint owner;
        var thread = GetWindowThreadProcessId(trainer, out owner);
        if (owner != (uint)app.Id) throw new InvalidOperationException("Layout target is not the QA application.");
        SetNativeLessonLayout(thread, "00000409", 0x0409);
        Invoke("ReferenceNav-learn");
        Until(delegate { return Visible("TypingCatalog-free"); }, "practice tabs");
        Invoke("TypingCatalog-free");
        Until(delegate { return Visible("TypingCatalog-free"); }, "ordinary typing catalog");
    }

    private static void StartReviewFixture(string set, bool curatedPractice, bool verifySaveRetry)
    {
        string id = "set:" + set;
        if (!curatedPractice)
        {
            Find("TypingRow-" + id).SetFocus();
            Invoke("TypingRow-" + id);
            return;
        }

        Check(!Exists("TypingRow-" + id), "private material lives in the exercise editor");
        Invoke("ReferenceNav-editor");
        Invoke("EditorTextSets");
        if (Visible("EditorMaterials"))
        {
            var list = Find("EditorMaterials");
            var item = list.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.NameProperty, "Practice: correction"));
            Check(item != null, "the authored exercise appears in the exercise editor");
            ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        }
        else Select("EditorSetSelect", 1);

        string launch = "TypingSetLaunch-" + id, trueType = "TypingSetTrueType-" + id;
        Until(delegate { return Exists(launch) && Exists(trueType); }, "the editor offers both ways to type the authored text");
        Find(trueType).SetFocus();
        Invoke(trueType);
        Until(delegate { return Visible("TypingTape") && Name("TypingLayoutLabel").Contains("True Type"); },
            "the editor can launch the authored text in True Type mode");
        if (verifySaveRetry)
        {
            CheckTypingSaveRetry(trueType, true);
            Invoke(trueType);
            CheckTypingSaveRetry(trueType, false);
        }
        else Invoke("PracticeStop");
        Until(delegate { return Visible(trueType); }, "ending True Type returns to the originating editor");
        Until(delegate { return Find(trueType).Current.HasKeyboardFocus; }, "the editor restores focus to the True Type action");
        Invoke(launch);
    }

    private static void CheckTypingSaveRetry(string origin, bool retry)
    {
        Until(delegate { return Visible("TypingTape") && Name("TypingCount") == "0/391"; }, "fresh authored True Type");
        var counts = ReviewProfile().SelectNodes("/StudioProfile/Results/TypingResult").Count;
        var obstruction = ReviewFile + ".writing";
        var accuracy = Path.Combine(Path.GetDirectoryName(ReviewFile), "typing-key-accuracy.v1.json");
        if (retry) File.WriteAllText(accuracy, "{\"version\":2,\"keys\":[]}");
        EnterReviewedText("s", 0, 1, 391);
        Directory.CreateDirectory(obstruction);
        try
        {
            Invoke("PracticeStop");
            Until(delegate { return Visible("TypingSaveFailureTitle") && Visible("TypingSaveRetry") && Visible("TypingSaveDiscard"); },
                "typing asks to retry a blocked save");
            Check(Name("TypingCount") == "1/391" && ReviewProfile().SelectNodes("/StudioProfile/Results/TypingResult").Count == counts,
                "write failure keeps the original attempt active without acknowledging a result");
            if (retry) Directory.Delete(obstruction);
            Invoke(retry ? "TypingSaveRetry" : "TypingSaveDiscard");
            Until(delegate { return Visible(origin) && Find(origin).Current.HasKeyboardFocus; }, "finish restores editor after retry or discard");
            Check(ReviewProfile().SelectNodes("/StudioProfile/Results/TypingResult").Count == counts + (retry ? 1 : 0),
                "retry persists exactly one result and discarding persists none");
        }
        finally
        {
            if (Directory.Exists(obstruction)) Directory.Delete(obstruction);
            if (retry && File.Exists(accuracy)) File.Delete(accuracy);
        }
    }

    private static void CheckReviewCursorAndRail(string screenshot, int rgb)
    {
        var client = new CapturePoint();
        if (!ClientToScreen(trainer, ref client)) throw new InvalidOperationException("Review viewport geometry is unavailable.");
        var ids = new[] { "TypingTape", "TypingSessionBar" };
        // Automation sees the new state before the display compositor presents it.
        // Require both colors in a single captured frame after that presentation.
        Until(delegate
        {
            CaptureReferenceFrame(screenshot);
            using (var bitmap = new System.Drawing.Bitmap(Path.Combine(evidenceDirectory, screenshot + ".png")))
            {
                foreach (string id in ids)
                    if (!ReviewRegionHasColor(bitmap, Find(id).Current.BoundingRectangle, client, rgb))
                        return false;
                return true;
            }
        }, "the presented review frame paints the same cursor and progress color", 1500);
        Check(true, "the rendered review cursor and progress bar share color #" + rgb.ToString("X6"));
    }

    private static bool ReviewRegionHasColor(System.Drawing.Bitmap bitmap, System.Windows.Rect area, CapturePoint client, int rgb)
    {
        for (int y = Math.Max(0, (int)area.Top - client.Y); y < Math.Min(bitmap.Height, area.Bottom - client.Y); y++)
            for (int x = Math.Max(0, (int)area.Left - client.X); x < Math.Min(bitmap.Width, area.Right - client.X); x++)
                if ((bitmap.GetPixel(x, y).ToArgb() & 0xFFFFFF) == rgb) return true;
        return false;
    }

    // Batch native scan codes from known practice material; observe every batch at
    // the real visible counter. If focus moves off the EXE, Send aborts immediately.
    private static void EnterReviewedText(string value, int startingAt, int endingAt, int total)
    {
        for (int i = startingAt; i < endingAt;)
        {
            int count = Math.Min(10, endingAt - i);
            Send(value.Substring(i, count).SelectMany(Character).ToArray());
            i += count;
            int wanted = i;
            if (i != total)
                Until(delegate { return Exists("TypingCount") && Name("TypingCount") == wanted + "/" + total; }, "visible progress " + wanted + "/" + total);
        }
    }

    private static void FollowCorrectionRibbon(int startingAt, int endingAt, int total)
    {
        for (int position = startingAt; position < endingAt;)
        {
            Send(Character(Name("TypingTape")[0]));
            position++;
            if (position != total)
                Until(delegate { return Name("TypingCount") == position + "/" + total; }, "accepted correction keystroke");
        }
    }

    internal static int VerifyCorrectionWindow(string[] args)
    {
        try
        {
            bool verifySaveRetry = args.Length == 3 && args[2] == "--verify-save-retry";
            if ((args.Length != 2 && !verifySaveRetry) || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TOUCH_TYPING_QA_DATA_ROOT")))
                throw new ArgumentException("An isolated QA root, extracted executable path, output folder are required.");
            string path = Path.GetFullPath(args[0]);
            var fileVersion = FileVersionInfo.GetVersionInfo(path);
            var version = new Version(fileVersion.FileMajorPart, fileVersion.FileMinorPart, fileVersion.FileBuildPart);
            bool modern = version >= new Version(2, 6, 4);
            bool threeStages = version >= new Version(2, 6, 8);
            bool curatedPractice = version >= new Version(2, 7, 5);
            evidenceDirectory = Directory.CreateDirectory(Path.GetFullPath(args[1])).FullName;
            if (SetThreadDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero)
                throw new InvalidOperationException("Cannot configure truthful per-monitor screenshots.");
            // The extractor's launcher authors material through the release engine,
            // into a fresh profile. Neither setup nor this read inserts any scores.
            var profile = ReviewProfile();
            var fixture = profile.SelectSingleNode("/StudioProfile/PracticeSets/PracticeSet[Name='Practice: correction']");
            Check(fixture != null && profile.SelectSingleNode("/StudioProfile/Results/TypingResult | /StudioProfile/TypingReviews/TypingReviewTicket") == null,
                "Only the exercise, no result or review, is present in the isolated fixture");
            string text = fixture.SelectSingleNode("Content").InnerText;
            Check(text.Length == 391 && text[0] == 's', "Known 391-character source exercise authored by the engine");
            string set = fixture.SelectSingleNode("Id").InnerText;
            OpenReviewApp(path);
            StartReviewFixture(set, curatedPractice, verifySaveRetry);
            Until(delegate { return Exists("TypingCount") && Name("TypingCount") == "0/391"; }, "known 391-character primary attempt");
            // Eight errors: 391/399 is 97.9949...%, below the 98% cutoff.
            if (modern) EnterReviewedText(text, 0, 1, 391);
            for (int n = modern ? 1 : 0; n < (modern ? 9 : 8); n++)
            {
                Key("X");
                WaitForTypingRecovery();
                Check(Name("TypingCount") == n + "/391", "errors do not advance the primary position");
                EnterReviewedText(text, n, n + 1, 391);
            }
            int dollar = text.IndexOf('$');
            Check(dollar > 9, "the text includes the dollar sign");
            EnterReviewedText(text, modern ? 9 : 8, dollar, 391);
            Check(Name("TypingTape")[0] == '$', "the active target is a dollar sign");
            Send(Character('$'));
            Until(delegate { return Name("TypingCount") == (dollar + 1) + "/391" && Name("TypingTape")[0] == 'n'; },
                "Shift+4 types the dollar sign once on EN");
            CaptureReferenceFrame("review-wpf-dollar");
            EnterReviewedText(text, dollar + 1, 391, 391);
            Until(delegate { return Visible("PracticeResult") && Visible("TypingStartReview"); }, "below 98 percent review offer", 20000);
            Check(Name("ResultMetric-accuracy").Contains("97,99%"), "actual visible accuracy stays below 98 percent");
            Check(Visible("TypingErrorBars"), "this attempt's errors are visible on the result");
            if (version >= new Version(2, 7, 0))
            {
                var speed = Name("ResultMetric-speed");
                Check(speed.Contains("Слов/мин") && speed.Contains("зн/мин"), "the result shows both text speed measures");
                Check(Name("TypingErrorBars") == "Ошибки · 8", "the compact error summary shows the total");
            }
            CaptureReferenceFrame("review-wpf-01-source-result");
            if (modern)
            {
                Check(!Exists("TypingHistory") && !Exists("ReferenceMenu"), "current results expose no removed history or right menu");
                Invoke("TypingStartReview");
                Until(delegate { return Exists("TypingCount") && Name("TypingCount").StartsWith("0/"); }, "current result opens correction");
                int modernTotal = int.Parse(Name("TypingCount").Split('/')[1]);
                bool longerReview = version >= new Version(3, 5, 16);
                Check(longerReview ? modernTotal >= 300 && modernTotal <= 400 : modernTotal >= 150 && modernTotal <= 200,
                    "correction length matches the application version");
                string source = ReviewProfile().SelectSingleNode("/StudioProfile/TypingReviews/TypingReviewTicket/SourceId").InnerText;
                bool checkSharedColor = version >= new Version(2, 7, 6);
                int checkpoint = checkSharedColor ? 12 : 1;
                FollowCorrectionRibbon(0, checkpoint, modernTotal);
                if (checkSharedColor) CheckReviewCursorAndRail("review-wpf-synced-progress", 0x8DD9E0);
                Send(Character(Name("TypingTape")[0] == '1' ? '2' : '1'));
                if (checkSharedColor)
                {
                    Until(delegate { return Visible("TypingRecoveryCountdown"); }, "the wrong key reaches the corrective countdown");
                    if (Visible("TypingRecoveryTitle"))
                    {
                        Check(!Find("TypingTape").Current.IsEnabled &&
                            (!Visible("TypingRecoveryResume") || !Find("TypingRecoveryResume").Current.IsEnabled) &&
                            Name("TypingCount") == checkpoint + "/" + modernTotal,
                            "the modal countdown blocks correction and preserves its current position");
                        CaptureReferenceFrame("review-wpf-recovery-dialog");
                    }
                    else CheckReviewCursorAndRail("review-wpf-synced-recovery", 0xFF91CE);
                }
                WaitForTypingRecovery();
                FollowCorrectionRibbon(checkpoint, modernTotal, modernTotal);
                Until(delegate { return Visible("PracticeResult") && Visible("TypingNextReview"); }, "correction completion offers the next round");
                CaptureReferenceFrame("review-wpf-04-done");
                Invoke("TypingNextReview");
                int nextLength = threeStages ? modernTotal : (modernTotal + 1) / 2;
                Until(delegate { return Name("TypingCount") == "0/" + nextLength; }, "focused correction keeps its planned length");
                FollowCorrectionRibbon(0, nextLength, nextLength);
                Until(delegate { return Visible("PracticeResult"); }, "second correction round completes");
                if (threeStages)
                {
                    Check(Visible("TypingNextReview"), "second full round offers a third round");
                    Invoke("TypingNextReview");
                    Until(delegate { return Name("TypingCount") == "0/" + modernTotal; }, "third correction is full-length");
                    FollowCorrectionRibbon(0, modernTotal, modernTotal);
                    Until(delegate { return Visible("PracticeResult"); }, "third correction round completes");
                }
                Check(!Exists("TypingHistory") && !Visible("TypingNextReview") && !Visible("TypingRepeat"), "completed correction has a single return route");
                if (curatedPractice) Check(Name("TypingChoose") == "В редактор", "the result names its real return destination");
                Invoke("TypingChoose");
                Until(delegate { return Visible(curatedPractice ? "TypingSetLaunch-set:" + set : "TypingCatalog-free"); },
                    "correction returns to the originating editor or catalog");
                var modernProfile = ReviewProfile();
                var completed = modernProfile.SelectNodes("/StudioProfile/Results/TypingResult[ReviewOf='" + source + "' and Completed='true']");
                Check(completed.Count == 1 && completed[0].SelectSingleNode("Errors").InnerText == "1", "completed correction records its own real mistake");
                RequestClose(); UntilExit(); app.Dispose(); app = null;
                OpenReviewApp(path);
                Chord("Alt+5");
                Check(Visible("TypingCatalog-free") && !Exists("PracticeHistory"), "a restart keeps removed history inaccessible");
                return 0;
            }
            Find("TypingStartReview").SetFocus();
            Key("Enter");
            Until(delegate { return Exists("TypingCount") && Name("TypingCount").StartsWith("0/"); }, "actual corrective exercise");
            int total = int.Parse(Name("TypingCount").Split('/')[1]);
            Check(total >= 150 && total <= 200, "Correction requests 150–200 actual actions");
            string id = ReviewProfile().SelectSingleNode("/StudioProfile/TypingReviews/TypingReviewTicket/SourceId").InnerText;
            CaptureReferenceFrame("review-wpf-02-started");
            Key("X");
            WaitForTypingRecovery();
            FollowCorrectionRibbon(0, 12, total);
            RequestClose();
            Until(delegate { return ExitDialog() != null; }, "finish-and-close dialog");
            InvokeDialog("LabExitSave");
            UntilExit(); app.Dispose();
            OpenReviewApp(path);
            Check(!Exists("TypingContinueReview_" + id), "Catalog exposes no unfinished review after restarting");
            Chord("Alt+4");
            Invoke("TypingHistoryResult_" + id);
            Until(delegate { return Visible("TypingStartReview"); }, "completed source history can open a fresh review");
            Invoke("TypingStartReview");
            Until(delegate { return Exists("TypingCount") && Name("TypingCount").StartsWith("0/"); }, "the correction starts at zero");
            total = int.Parse(Name("TypingCount").Split('/')[1]);
            CaptureReferenceFrame("review-wpf-03-fresh-practice");
            Key("X");
            WaitForTypingRecovery();
            FollowCorrectionRibbon(0, total, total);
            Until(delegate { return Visible("PracticeResult"); }, "normal final result", 15000);
            Check(Visible("TypingNextReview") && !Visible("TypingStartReview") && !Visible("TypingRepeat"), "Optional half-length round follows the first review");
            CaptureReferenceFrame("review-wpf-04-done");
            Invoke(Visible("TypingHistory") ? "TypingHistory" : "TypingChoose");
            var archive = Find("TypingHistoryResult_review/" + id);
            ((InvokePattern)archive.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            Until(delegate { return Visible("PracticeResult"); }, "reopened historical correction");
            Check(Visible("TypingNextReview") && !Visible("TypingStartReview") && !Visible("TypingRepeat"),
                "Correction history preserves the offer for round two");
            CaptureReferenceFrame("review-wpf-05-archived");
            Invoke("TypingNextReview");
            int half = (total + 1) / 2;
            Until(delegate { return Visible("TypingCount") && Name("TypingCount") == "0/" + half; }, "focused round is half-length");
            FollowCorrectionRibbon(0, half, half);
            Until(delegate { return Visible("PracticeResult"); }, "second round completes");
            Check(!Visible("TypingNextReview") && !Visible("TypingRepeat"), "two rounds exhaust this correction");
            Invoke(Visible("TypingHistory") ? "TypingHistory" : "TypingChoose");
            var original = Find("TypingHistoryResult_" + id);
            ((InvokePattern)original.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            Until(delegate { return Visible("PracticeResult"); }, "reopened historical source result");
            Check(!Visible("TypingStartReview"), "Source history also prevents reopening a completed drill");
            var doc = ReviewProfile();
            var matches = doc.SelectNodes("/StudioProfile/Results/TypingResult[ReviewOf='" + id + "' and Completed='true']");
            Check(matches.Count == 1 && matches[0].SelectSingleNode("Errors").InnerText == "1", "One completed corrective result with its own error");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("FAIL WPF corrective exercise: " + e);
            try { DumpProcessWindows(); if (app != null && !app.HasExited && GetForegroundWindow() == trainer) CaptureReferenceFrame("review-failure"); } catch (Exception) { }
            return 1;
        }
        finally
        {
            if (app != null) { if (!app.HasExited) app.Kill(); app.Dispose(); }
        }
    }
}

internal static class TypingReviewWindowEntry
{
    [STAThread]
    private static int Main(string[] args) { return LiveUiSmoke.VerifyCorrectionWindow(args); }
}
