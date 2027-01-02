using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace TouchTypingStudio
{
    internal static class LiveRenderChecks
    {
        private static Data Chord(PracticeEngineClient engine, params string[] keys)
        {
            Data state = Data.Empty;
            foreach (string key in keys) engine.Call("lab-key", "key", key, "pressed", true, "text", key.Length == 1 ? key.ToLowerInvariant() : "");
            foreach (string key in keys.Reverse()) state = engine.Call("lab-key", "key", key, "pressed", false, "text", "");
            return state;
        }

        private static byte[] Draw(string directory, string app, string name, Data state, int dpi = 96)
        {
            var view = new LabSceneView();
            view.Update(state.D("scene"), app);
            return DrawView(directory, name, view, new Size(960, 470), dpi);
        }

        private static byte[] DrawView(string directory, string name, FrameworkElement view, Size size, int dpi)
        {
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
            int width = (int)Math.Ceiling(size.Width * dpi / 96), height = (int)Math.Ceiling(size.Height * dpi / 96);
            var bitmap = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(directory, name + ".png"))) encoder.Save(file);
            var bytes = new byte[width * height * 4];
            bitmap.CopyPixels(bytes, width * 4, 0);
            return bytes;
        }

        private static Data CodePracticeFrame(int line, int column, string[] rows, params int[] closing)
        {
            return CodePracticeFrame(line, column, rows, null, closing);
        }

        private static Data CodePracticeFrame(int line, int column, string[] rows,
            Dictionary<string, object> extra, int[] closing)
        {
            object[] colors = rows.Select(row =>
            {
                string text = row.TrimStart();
                int start = row.Length - text.Length;
                string word = text.Split(' ')[0];
                if (word != "def" && word != "for" && word != "return") return (object)new object[0];
                return (object)new object[] { new Dictionary<string, object> {
                    { "start", start }, { "end", start + word.Length }, { "kind", "keyword" }
                } };
            }).ToArray();
            var frame = new Dictionary<string, object> {
                { "line", line }, { "column", column }, { "rows", rows.Cast<object>().ToArray() },
                { "highlights", colors }, { "assisted", true }, { "closing", closing.Cast<object>().ToArray() }
            };
            if (extra != null)
                foreach (var field in extra) frame.Add(field.Key, field.Value);
            return new Data(frame);
        }

        private static void CheckPythonIssueSelection()
        {
            var code = new TextBox { AcceptsReturn = true };
            var mark = new LiveStudio.PythonIssueMark(code);
            var errors = new[] {
                new Data(new Dictionary<string, object> { { "line", 3 }, { "column", 2 }, { "length", 1 } }),
                new Data(new Dictionary<string, object> { { "line", 3 }, { "column", 3 }, { "length", 2 } })
            };
            foreach (string newline in new[] { "\n", "\r\n" })
            {
                code.Text = "# test" + newline + newline + "\t\U0001f680)]";
                for (int i = 0; i < errors.Length; i++)
                {
                    mark.SetIssues(errors, i);
                    code.Select(mark.Start, mark.Length);
                    if (code.SelectedText != (i == 0 ? "\U0001f680" : ")]"))
                        throw new InvalidOperationException("Python error selection lost a line break or a Unicode scalar.");
                }
            }
        }

        private static void CheckCodeInputCue(string directory)
        {
            var tape = new CodePracticeTape();
            var accent = CodePracticeTape.ProgressAccent(0);
            var size = new Size(520, 223);
            // A tab and fallback glyphs deliberately invalidate raw column * cell width.
            string prefix = "\t" + new string('m', 120) + "界界界";
            var rows = new[] { prefix + " W", "  x", "", "" };
            foreach (int dpi in new[] { 96, 120, 144 })
            {
                tape.Update(CodePracticeFrame(0, prefix.Length, rows), false, false, false, 0, false, false, accent);
                var space = DrawView(directory, "code-next-space-" + dpi, tape, size, dpi);
                tape.Update(CodePracticeFrame(0, prefix.Length + 1, rows), false, false, false, 0, false, false, accent);
                var glyph = DrawView(directory, "code-next-letter-" + dpi, tape, size, dpi);
                if (SystemParameters.HighContrast) continue;
                int width = (int)(size.Width * dpi / 96);
                Func<byte[], int, int, int, int[]> columns = (pixels, red, green, blue) =>
                    Enumerable.Range(0, width).Where(x => Enumerable.Range(0, 65 * dpi / 96)
                        .Any(y => NearPixel(pixels, 4 * (y * width + x), red, green, blue))).ToArray();
                var key = columns(space, 186, 135, 233);
                var mark = columns(space, 33, 21, 40);
                var letter = columns(glyph, 80, 56, 99);
                var white = columns(glyph, 255, 255, 255);
                var caret = columns(glyph, 243, 192, 132);
                if (key.Length < 9 || key.Length > 18 * dpi / 96 || mark.Length < 3 ||
                    mark.First() < key.First() || mark.Last() > key.Last() ||
                    letter.Length < 9 || Math.Abs(letter.First() - key.First()) > 2 ||
                    white.Length < 3 || white.First() < letter.First() - 2 || white.Last() > letter.Last() + 2 ||
                    caret.Length == 0 || Math.Abs(caret.Last() - letter.First()) > 3)
                    throw new InvalidOperationException("Code caret, space key and W must share one scrolled cell at " + dpi + " DPI.");
            }
            var missedSpace = CodePracticeFrame(0, 1, new[] { "x = 1", "", "", "" }, new Dictionary<string, object> {
                { "cursorColumn", 2 }
            }, new int[0]);
            tape.Update(missedSpace, true, true, false, 1, false, false, accent);
            var afterSpace = DrawView(directory, "code-missed-space", tape, size, 96);
            if (!SystemParameters.HighContrast && (MatchingPixels(afterSpace, 64, 32, 45) < 70 ||
                MatchingPixels(afterSpace, 80, 56, 99) < 70))
                throw new InvalidOperationException("A missed space must stay visible beside the next expected character.");
            var crossed = CodePracticeFrame(0, 1, new[] { "a", " x", "", "" }, new Dictionary<string, object> {
                { "cursorLine", 1 }, { "cursorColumn", 0 }
            }, new int[0]);
            tape.Update(crossed, true, true, false, 1, false, false, accent);
            var next = DrawView(directory, "code-missed-enter", tape, size, 96);
            tape.Update(crossed, true, true, true, 1, false, false, accent);
            var correction = DrawView(directory, "code-backspace-only", tape, size, 96);
            if (!SystemParameters.HighContrast && (MatchingPixels(next, 64, 32, 45) < 70 ||
                MatchingPixels(next, 186, 135, 233) < 70 || MatchingPixels(correction, 186, 135, 233) != 0 ||
                MatchingPixels(correction, 80, 56, 99) != 0))
                throw new InvalidOperationException("True Type must mark a missed Enter and hide the next cue while blocked.");
        }

        private static void CheckCodePracticeViewport(string directory)
        {
            var tape = new CodePracticeTape();
            var lines = new[] { "def total(prices):", "    result = 0", "    for p in prices:", "        result += p" };
            var before = CodePracticeFrame(0, lines[0].Length, lines);
            var afterLines = lines.Skip(1).Concat(new[] { "    return result" }).ToArray();
            var after = CodePracticeFrame(1, 4, afterLines);
            var size = new Size(740, 224);
            var start = CodePracticeTape.ProgressAccent(0);
            var quarter = CodePracticeTape.ProgressAccent(.25);
            var middle = CodePracticeTape.ProgressAccent(.5);
            var finish = CodePracticeTape.ProgressAccent(1);
            tape.Update(CodePracticeFrame(0, 0, lines), false, false, false, 0, false, true, start);
            var untouched = DrawView(directory, "code-practice-awaiting-input", tape, size, 96);
            tape.Update(before, false, false, false, 0, false, true, start);
            var beginning = DrawView(directory, "code-practice-before-enter", tape, size, 96);
            if (!SystemParameters.HighContrast && (start.Color != Color.FromRgb(186, 135, 233) ||
                quarter.Color != Color.FromRgb(199, 134, 234) || middle.Color != Color.FromRgb(212, 133, 234) ||
                finish.Color != Color.FromRgb(241, 146, 199) || MatchingPixels(beginning, 186, 135, 233) < 10 ||
                MatchingPixels(beginning, 8, 8, 11) < 50000 || MatchingPixels(beginning, 255, 245, 255) < 30 ||
                MatchingPixels(untouched, 255, 245, 255) != 0 || MatchingPixels(untouched, 186, 135, 233) != 0 ||
                MatchingPixels(untouched, 160, 148, 167) < 30))
                throw new InvalidOperationException("The terminal and keyword colors diverged from the code practice palette.");
            tape.Update(before, false, false, false, 0, false, true, middle);
            var midProgress = DrawView(directory, "code-practice-mid-progress", tape, size, 96);
            if (!SystemParameters.HighContrast && MatchingPixels(midProgress, 212, 133, 234) < 10)
                throw new InvalidOperationException("The active keyword must keep the same color as the changing progress rail.");
            tape.Update(before, true, false, false, 0, true, true, middle);
            if (tape.IsTransitionActive)
                throw new InvalidOperationException("A rejected Enter must not move the code viewport.");
            tape.Update(after, false, false, false, 0, true, true, middle);
            if (!tape.IsTransitionActive)
                throw new InvalidOperationException("An accepted Enter must animate whenever code splash is enabled.");
            DrawView(directory, "code-practice-enter-transition", tape, size, 96);
            tape.Update(after, false, false, false, 0, false, false, middle);
            if (tape.IsTransitionActive)
                throw new InvalidOperationException("Pausing must stop the code transition immediately.");
            var ending = DrawView(directory, "code-practice-after-enter", tape, size, 96);
            if (beginning.SequenceEqual(ending) ||
                System.Windows.Automation.AutomationProperties.GetHelpText(tape) != string.Join("\n", afterLines))
                throw new InvalidOperationException("Code practice must insert the fifth logical row at the bottom of the four-row viewport.");
            var laterLines = afterLines.Skip(1).Concat(new[] { "print(total(prices))" }).ToArray();
            tape.Update(CodePracticeFrame(2, 4, laterLines), false, false, false, 0, true, false, finish);
            if (tape.IsTransitionActive ||
                System.Windows.Automation.AutomationProperties.GetHelpText(tape) != string.Join("\n", laterLines))
                throw new InvalidOperationException("Turning off code splash must show the next viewport immediately.");
            tape.Update(CodePracticeFrame(3, 8, laterLines.Skip(1).Concat(new[] { "" }).ToArray()),
                false, false, false, 0, true, true, finish);
            tape.CancelTransition();
            if (tape.IsTransitionActive)
                throw new InvalidOperationException("The code splash control must cancel an in-progress animation immediately.");

            var pairTape = new CodePracticeTape();
            int opener = lines[0].IndexOf('('), closer = lines[0].IndexOf(')');
            var pair = CodePracticeFrame(0, opener + 1, lines, closer);
            pairTape.Update(CodePracticeFrame(0, opener, lines), false, false, false, 0, false, false, start, true);
            pairTape.Update(pair, false, false, false, 0, false, false, start, true);
            if (!pairTape.IsPairRevealActive || pairTape.IsTransitionActive)
                throw new InvalidOperationException("A generated closer must have its own reveal independent of Enter splash.");
            pairTape.Update(pair, false, false, false, 0, false, false, start);
            if (pairTape.IsPairRevealActive)
                throw new InvalidOperationException("No pending closer motion can remain after a pause.");
            pairTape.Update(pair, false, false, false, 0, false, false, start, true);
            var generated = DrawView(directory, "code-practice-generated-closer", pairTape, size, 96);
            if (pairTape.IsPairRevealActive || !SystemParameters.HighContrast && MatchingPixels(generated, 32, 55, 47) < 20)
                throw new InvalidOperationException("Already generated closers stay highlighted without replaying on polls or resume.");
            pairTape.Update(CodePracticeFrame(0, closer + 1, lines), false, false, false, 0, false, false, start, true);
            var consumed = DrawView(directory, "code-practice-consumed-closer", pairTape, size, 96);
            if (!SystemParameters.HighContrast && MatchingPixels(consumed, 32, 55, 47) != 0)
                throw new InvalidOperationException("The autocomplete highlight must clear when the caret passes the closer.");
            CheckWordSuggestions(directory, start);
        }

        private static void CheckWordSuggestions(string directory, SolidColorBrush accent)
        {
            var tape = new CodePracticeTape();
            var rows = new[] { "total = values.count(2)", "print(total)", "print(values)", "return total" };
            var before = CodePracticeFrame(0, 16, rows, new Dictionary<string, object> {
                { "suggestions", new[] { "clear", "copy", "count" }.Select(name => (object)new Dictionary<string, object> {
                    { "name", name }, { "kind", "method" }
                }).ToArray() },
                { "suggestionIndex", 2 }, { "suggestionPrefix", "c" }
            }, new int[0]);
            var accepted = CodePracticeFrame(0, 20, rows, new Dictionary<string, object> {
                { "completion", new Dictionary<string, object> { { "id", 1 }, { "start", 16 }, { "length", 4 } } }
            }, new int[0]);
            var rejected = CodePracticeFrame(0, 16, rows, new Dictionary<string, object> {
                { "wrongCompletion", new Dictionary<string, object> { { "start", 15 }, { "end", 20 }, { "text", "clear" } } },
                { "cursorColumn", 20 }
            }, new int[0]);
            var size = new Size(740, 224);
            tape.Update(before, false, false, false, 0, false, false, accent, true);
            var popup = DrawView(directory, "code-word-suggestions", tape, size, 96);
            if (!System.Windows.Automation.AutomationProperties.GetItemStatus(tape).Contains("Выбрано: count") ||
                !SystemParameters.HighContrast && MatchingPixels(popup, 53, 40, 65) < 70)
                throw new InvalidOperationException("The caret popup must display contextual suggestions and mark the active choice.");
            tape.Update(accepted, false, false, false, 0, false, false, accent, true);
            if (!tape.IsWordRevealActive || tape.IsPairRevealActive || tape.IsTransitionActive)
                throw new InvalidOperationException("An accepted completion needs a brief independent highlight.");
            DrawView(directory, "code-word-accepted", tape, size, 96);
            tape.Update(accepted, false, false, false, 0, false, false, accent);
            tape.Update(accepted, false, false, false, 0, false, false, accent, true);
            if (tape.IsWordRevealActive)
                throw new InvalidOperationException("Polling or resuming must not replay the same completion.");
            tape.Update(rejected, true, false, false, 0, false, false, accent, true);
            var wrong = DrawView(directory, "code-word-correction", tape, size, 96);
            if (!System.Windows.Automation.AutomationProperties.GetName(tape).Contains("Backspace") ||
                !SystemParameters.HighContrast && (MatchingPixels(wrong, 64, 32, 45) < 500 || MatchingPixels(wrong, 80, 56, 99) != 0))
                throw new InvalidOperationException("A wrong suggestion must color the entire replacement and cue Backspace.");
        }

        private static void CheckLightAppearance(PracticeEngineClient engine, string directory)
        {
            // Check real raster colors at the rail heights used in compact Windows lessons.
            var library = engine.Call("configure", "platform", "windows", "layout", "EN");
            var guide = new LiveKeyboard { ReferenceAidRail = true };
            var target = new Data(new Dictionary<string, object> { { "key", "A" }, { "finger", 0 } });
            guide.Update(library.Items("keyboard"), "EN", new[] { target }, new string[0], "", true, true, true);
            try
            {
                foreach (bool light in new[] { false, true })
                {
                    LivePalette.SetLight(light);
                    guide.InvalidateVisual();
                    var pixels = DrawView(directory, light ? "guide-light" : "guide-dark", guide, new Size(800, 112), 96);
                    if (MatchingPixels(pixels, 248, 135, 197) < 150 ||
                        MatchingPixels(pixels, 238, 243, 248) < 150 ||
                        MatchingPixels(pixels, 43, 36, 84) < 20)
                        throw new InvalidOperationException("Compact guide must paint bright keys and hands, plus the finger and key outline.");
                }

                LivePalette.SetLight(false);
                guide.ReferenceAidRail = false;
                guide.PracticeBoard = true;
                guide.Update(library.Items("keyboard"), "EN", new[] { target }, new string[0], "", true, true, false);
                var ordinary = DrawView(directory, "typing-guide-standard", guide, new Size(1000, 209), 96);
                if (MatchingPixels(ordinary, 175, 243, 139) < 400 || MatchingPixels(ordinary, 117, 230, 231) < 400)
                    throw new InvalidOperationException("Standard lesson must preserve the separate middle and index finger zones.");
                var chordBoard = new LiveKeyboard { ShortcutBoard = true };
                var home = new Data(new Dictionary<string, object> { { "key", "Home" }, { "finger", 7 } });
                guide.Update(library.Items("keyboard"), "RU", new[] { home }, new string[0], "", true, true,
                    false, "matebook-d16", "hotkeys");
                var laptop = DrawView(directory, "typing-guide-matebook", guide, new Size(1000, 237), 96);
                if (!guide.ReferenceAidDescription.Contains("7 / Home (NumPad7)") ||
                    MatchingPixels(laptop, 175, 243, 139) < 400)
                    throw new InvalidOperationException("MateBook must keep the physical keypad and the finger zones in text lessons.");
                // At fractional DPI the antialiased edge of the pink A hint can
                // have exactly the held-key colour. Compare with the same unpressed
                // board and require the complete image to recover after release.
                chordBoard.Update(library.Items("keyboard"), "EN", new[] { target }, new string[0], "", true, false, true, "standard");
                var unpressed = DrawView(directory, "shortcut-hold-neutral", chordBoard, new Size(1000, 260), 96);
                foreach (string ctrl in new[] { "LCtrl", "RCtrl", "" })
                {
                    var held = ctrl == "" ? new string[0] : new[] { ctrl };
                    chordBoard.Update(library.Items("keyboard"), "EN", new[] { target }, held, "", true, false, true, "standard");
                    var raster = DrawView(directory, "shortcut-hold-" + (ctrl == "" ? "released" : ctrl),
                        chordBoard, new Size(1000, 260), 96);
                    int left = 0, right = 0;
                    for (int i = 0; i < raster.Length; i += 4)
                    {
                        if (raster[i] != 0x6D || raster[i + 1] != 0x50 || raster[i + 2] != 0x76) continue;
                        if (raster[i] == unpressed[i] && raster[i + 1] == unpressed[i + 1] &&
                            raster[i + 2] == unpressed[i + 2] && raster[i + 3] == unpressed[i + 3]) continue;
                        if ((i / 4) % 1000 < 500) left++;
                        else right++;
                    }
                    if ((left > 40) != (ctrl == "LCtrl") || (right > 40) != (ctrl == "RCtrl"))
                        throw new InvalidOperationException("Held-key face is missing or on the wrong side: " + ctrl);
                    if (ctrl == "" && !unpressed.SequenceEqual(raster))
                        throw new InvalidOperationException("Releasing Ctrl must restore the entire keyboard.");
                }
                foreach (string model in new[] { "standard", "matebook-d16" })
                {
                    chordBoard.Update(library.Items("keyboard"), "EN", new[] { target }, new[] { "RCtrl" },
                        "", true, false, true, model, "hotkeys", true);
                    var mono = DrawView(directory, "keyboard-mono-" + model, chordBoard, new Size(1000, 260), 96);
                    if (MatchingPixels(mono, 55, 48, 57) < 5000 || MatchingPixels(mono, 233, 181, 208) < 35 ||
                        MatchingPixels(mono, 118, 80, 109) < 30 || MatchingPixels(mono, 117, 230, 231) != 0 ||
                        MatchingPixels(mono, 248, 135, 197) != 0)
                        throw new InvalidOperationException("The plum shortcut board must highlight only the target and held key.");
                    chordBoard.Update(library.Items("keyboard"), "EN", new Data[0], new string[0],
                        "", true, false, true, model, "hotkeys", true);
                    var hidden = DrawView(directory, "keyboard-mono-hidden-" + model, chordBoard, new Size(1000, 260), 96);
                    if (MatchingPixels(hidden, 233, 181, 208) != 0 || MatchingPixels(hidden, 118, 80, 109) != 0)
                        throw new InvalidOperationException("A hidden guide must clear the previous highlight and the held key.");
                }
                LivePalette.SetLight(true);
                guide.PaintHalo = true;
                guide.Update(library.Items("keyboard"), "RU", new[] { target }, new string[0], "", true, true, false,
                    "matebook-d16", "hotkeys");
                var haloPixels = DrawView(directory, "paint-guide-silhouette", guide, new Size(1000, 237), 96);
                if (guide.PaintSilhouette.FillContains(new Point(8, 8)) ||
                    !guide.PaintSilhouette.FillContains(new Point(500, 70)) || MatchingPixels(haloPixels, 255, 255, 255) < 70)
                    throw new InvalidOperationException("Paint protects the actual keyboard and hand silhouette with a thin white halo, leaving surrounding space open.");

                foreach (string app in new[] { "ubuntu", "windows", "chrome", "code", "terminal" })
                {
                    engine.Call("lab-start", "app", app, "desktopProfile", app == "windows" ? "windows" : "ubuntu",
                        "mode", "sandbox", "level", 0, "seconds", 0, "seed", 9);
                    var state = engine.Call("lab-resume");
                    var pixels = Draw(directory, app, app + "-light", state);
                    int pale = 0;
                    for (int i = 0; i < pixels.Length; i += 4)
                        if (pixels[i + 3] > 200 && pixels[i] > 175 && pixels[i + 1] > 175 && pixels[i + 2] > 175) pale++;
                    if (pale < pixels.Length / 8)
                        throw new InvalidOperationException("Light scene has a dark primary surface in " + app);
                    engine.Call("lab-stop");
                }
            }
            finally { LivePalette.SetLight(false); }
        }

        private static void CheckThemeCrossfade(string directory)
        {
            var scene = new Grid { Background = Brushes.Black };
            var overlay = new LiveThemeTransition();
            scene.Children.Add(overlay);
            var size = new Size(420, 240);
            scene.Measure(size);
            scene.Arrange(new Rect(size));
            scene.UpdateLayout();
            try
            {
                BitmapSource dark = LiveThemeTransition.Capture(scene, Brushes.Black);
                scene.Background = Brushes.White;
                var entering = overlay.Present(dark);
                entering.Controller.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(120), TimeSeekOrigin.BeginTime);
                byte[] midpoint = DrawView(directory, "theme-crossfade-mid-light", scene, size, 96);
                if (scene.RenderSize != size || overlay.RenderSize != size || midpoint[3] != 255)
                    throw new InvalidOperationException("Capturing a scene must preserve its arranged size and opaque background.");
                if (midpoint[0] < 80 || midpoint[0] > 180 || overlay.IsHitTestVisible || overlay.Focusable)
                    throw new InvalidOperationException("The scene must show an intermediate palette while the new surface takes input.");

                // A rapid reversal should start from the composite already on
                // screen, with the old clock unable to clear the new overlay.
                BitmapSource inFlight = LiveThemeTransition.Capture(scene, Brushes.White);
                scene.Background = Brushes.Black;
                var reversing = overlay.Present(inFlight);
                reversing.Controller.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
                byte[] start = DrawView(directory, "theme-crossfade-reversal", scene, size, 96);
                if (start[3] != 255 || Math.Abs(midpoint[0] - start[0]) > 4)
                    throw new InvalidOperationException("A repeated layout change restarted from an endpoint.");
                reversing.Controller.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(120), TimeSeekOrigin.BeginTime);
                byte[] returning = DrawView(directory, "theme-crossfade-mid-dark", scene, size, 96);
                if (returning[3] != 255 || returning[0] < 20 || returning[0] > midpoint[0] - 20)
                    throw new InvalidOperationException("The reversed scene must fade smoothly toward dark.");
                overlay.Cancel();
                byte[] settled = DrawView(directory, "theme-crossfade-settled-dark", scene, size, 96);
                if (settled[3] != 255 || settled[0] != 0 || overlay.Visibility != Visibility.Collapsed || !size.Equals(scene.RenderSize))
                    throw new InvalidOperationException("Cancelling the animation must reveal the current theme without moving the scene.");
            }
            finally { overlay.Cancel(); }
        }

        private static void CheckDeskReferences(string directory)
        {
            var scene = new SceneWallpaper();
            scene.SetScene(DeskSceneKind.Classic, true);
            var first = scene.ReferenceLabel;
            if (string.IsNullOrEmpty(first) || first.Length > 8 || first == "KALI")
                throw new InvalidOperationException("The lesson must choose a short reference for the desk.");
            scene.SetScene(DeskSceneKind.Classic, true);
            if (scene.ReferenceLabel != first)
                throw new InvalidOperationException("A theme refresh must preserve the current lesson reference.");
            try
            {
                foreach (var light in new[] { false, true })
                {
                    LivePalette.SetLight(light);
                    scene.InvalidateVisual();
                    var pixels = DrawView(directory, light ? "desk-reference-day" : "desk-reference-night",
                        scene, new Size(1024, 600), 96);
                    var backing = light ? MatchingPixels(pixels, 69, 94, 101) : MatchingPixels(pixels, 10, 11, 21);
                    if (backing < 130)
                        throw new InvalidOperationException("The chosen reference must have a visible label surface in both themes.");
                }
            }
            finally { LivePalette.SetLight(false); }
            for (int i = 0; i < 20; i++)
            {
                scene.SetScene(DeskSceneKind.None);
                scene.SetScene(DeskSceneKind.Classic, true);
                if (scene.ReferenceLabel == first)
                    throw new InvalidOperationException("Two consecutive lessons must not use the same reference.");
                first = scene.ReferenceLabel;
            }
        }

        private static void CheckPracticeWallpapers(string directory)
        {
            CheckArtworkAtlases();
            if (SystemParameters.HighContrast) return;
            var scene = new SceneWallpaper();
            var kinds = new[] { DeskSceneKind.Text, DeskSceneKind.Code, DeskSceneKind.Git, DeskSceneKind.Exam,
                DeskSceneKind.ExamCatalog, DeskSceneKind.Shortcuts };
            try
            {
                foreach (var size in new[] { new Size(960, 600), new Size(1440, 900), new Size(1280, 400) })
                {
                    int width = (int)size.Width, height = (int)size.Height;
                    double artHeight = 145 * Math.Min(size.Width / 1280, size.Height / 660);
                    int artTop = (int)Math.Floor(height - artHeight);
                    int edge = (int)Math.Ceiling(artHeight * 416 / 256);
                    double artScale = artHeight / 256;
                    var crt = new Rect(60 * artScale, height - artHeight + 57 * artScale,
                        178 * artScale, 108 * artScale);
                    var frames = new Dictionary<DeskSceneKind, byte[]>();
                    foreach (var kind in kinds)
                    {
                        LivePalette.SetLight(kind == DeskSceneKind.Exam);
                        scene.SetScene(kind);
                        var pixels = DrawView(directory, "practice-wallpaper-" + kind + "-" + width, scene, size, 96);
                        for (int offset = 3; offset < width * artTop * 4; offset += 4)
                            if (pixels[offset] != 0)
                                throw new InvalidOperationException("The scene extends above the original desk height: " + kind);
                        for (int y = artTop; y < height; y++)
                            for (int x = edge; x < width - edge; x++)
                                if (pixels[(y * width + x) * 4 + 3] != 0)
                                    throw new InvalidOperationException("The scene must leave the middle of the canvas untouched: " + kind);

                        for (int side = 0; side < 2; side++)
                        {
                            int left = side == 0 ? 0 : width - edge;
                            int artPixels = 0, canvasPixels = 0;
                            for (int y = artTop; y < height; y += 3)
                                for (int x = left; x < left + edge; x += 3)
                                {
                                    byte alpha = pixels[(y * width + x) * 4 + 3];
                                    if (alpha >= 128) artPixels++;
                                    if (alpha == 0) canvasPixels++;
                                }
                            if (artPixels < 50 || canvasPixels < 50)
                                throw new InvalidOperationException("Both sides must contain a pixel-art figure with a transparent surround: " + kind);
                        }
                        if (kind == DeskSceneKind.Shortcuts)
                        {
                            var examCatalog = frames[DeskSceneKind.ExamCatalog];
                            if (!ArtworkMatchesOutside(examCatalog, pixels, width, crt))
                                throw new InvalidOperationException("Exam catalog and shortcuts must share the same art outside the CRT.");
                            if (examCatalog.SequenceEqual(pixels))
                                throw new InvalidOperationException("Switching to the shortcut scene must visibly change the CRT name.");
                        }
                        else if (frames.Values.Any(other => ArtworkMatchesOutside(other, pixels, width, crt)))
                            throw new InvalidOperationException("Each practice category must have distinct artwork outside the CRT: " + kind);
                        frames.Add(kind, pixels);
                    }
                }
            }
            finally { LivePalette.SetLight(false); }
            scene.SetScene(DeskSceneKind.Text, true);
            string reference = scene.ReferenceLabel;
            scene.SetScene(DeskSceneKind.Text, true);
            if (string.IsNullOrEmpty(reference) || scene.ReferenceLabel != reference)
                throw new InvalidOperationException("The rotating caption must remain fixed through lesson updates.");
            scene.SetScene(DeskSceneKind.None);
            scene.SetScene(DeskSceneKind.Text, true);
            if (scene.ReferenceLabel == reference)
                throw new InvalidOperationException("Opening another lesson from the catalog must choose another caption.");
            scene.SetScene(DeskSceneKind.None);
            if (scene.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Artwork must be hidden when leaving the training or exam catalog.");
            scene.SetScene(DeskSceneKind.ExamCatalog);
            string attack = scene.AttackReferenceLabel;
            scene.SetScene(DeskSceneKind.ExamCatalog);
            if (string.IsNullOrEmpty(attack) || attack != scene.AttackReferenceLabel)
                throw new InvalidOperationException("The CRT must keep a stable attack name while the scene is open.");
            scene.SetScene(DeskSceneKind.None);
            scene.SetScene(DeskSceneKind.ExamCatalog);
            if (scene.AttackReferenceLabel == attack)
                throw new InvalidOperationException("The CRT must show a different attack on the next visit.");
            CheckSceneMotion(directory, kinds);
        }

        private static bool ArtworkMatchesOutside(byte[] first, byte[] second, int width, Rect crt)
        {
            int stride = width * 4;
            int left = (int)Math.Floor(crt.Left), right = (int)Math.Ceiling(crt.Right);
            int top = (int)Math.Floor(crt.Top), bottom = (int)Math.Ceiling(crt.Bottom);
            for (int i = 0; i < first.Length; i++)
                if (first[i] != second[i])
                {
                    int x = i % stride / 4, y = i / stride;
                    if (x < left || x >= right || y < top || y >= bottom) return false;
                }
            return true;
        }

        private static void CheckArtworkAtlases()
        {
            foreach (string name in new[] { "code", "exam-active", "exams", "git", "text" })
                using (var stream = typeof(SceneWallpaper).Assembly.GetManifestResourceStream("TouchTyping.Arcade.lesson-scene-" + name + ".png"))
                {
                    if (stream == null) throw new InvalidOperationException("Missing practice sprite atlas: " + name);
                    var source = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (source.PixelWidth != 1280 || source.PixelHeight != 256)
                        throw new InvalidOperationException("Practice art requires a 1280 × 256 high-detail atlas: " + name);
                    var pixels = new byte[1280 * 256 * 4];
                    new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, 1280 * 4, 0);
                    for (int y = 0; y < 256; y++)
                        for (int x = 416; x < 864; x++)
                            if (pixels[(y * 1280 + x) * 4 + 3] != 0)
                                throw new InvalidOperationException("An authored scene may only put art along the edges: " + name);
                }
        }

        private sealed class SceneMotionProof : FrameworkElement
        {
            internal DeskSceneKind Scene;
            internal double Time;
            protected override void OnRender(DrawingContext dc)
            {
                SceneWallpaper.DrawArtworkMotion(dc, Scene, 800, 0, .5, Time);
            }
        }

        private static void CheckSceneMotion(string directory, IEnumerable<DeskSceneKind> kinds)
        {
            if (!SceneWallpaper.CanRunMotion(true, true, true, true, 0) ||
                SceneWallpaper.CanRunMotion(true, true, true, true, 6000) ||
                SceneWallpaper.CanRunMotion(false, true, true, true, 0) ||
                SceneWallpaper.CanRunMotion(true, false, true, true, 0) ||
                SceneWallpaper.CanRunMotion(true, true, false, true, 0) ||
                SceneWallpaper.CanRunMotion(true, true, true, false, 0))
                throw new InvalidOperationException("Scene motion must stop when idle, paused, hidden, blurred or reduced.");
            foreach (var kind in kinds)
            {
                var view = new SceneMotionProof { Scene = kind };
                var first = DrawView(directory, "practice-motion-" + kind + "-rest", view, new Size(1008, 128), 96);
                view.Time = .9;
                view.InvalidateVisual();
                var next = DrawView(directory, "practice-motion-" + kind + "-active", view, new Size(1008, 128), 96);
                if (first.SequenceEqual(next))
                    throw new InvalidOperationException("The proof must show independent ambient motion for " + kind);
                for (int y = 0; y < 128; y++)
                    for (int x = 208; x < 800; x++)
                        if (next[(y * 1008 + x) * 4 + 3] != 0)
                            throw new InvalidOperationException("Ambient motion must stay within the scene figurines.");
            }
        }

        private static Data WorkoutPaintState(int progress, int errors, int step = 0, bool correction = false)
        {
            return new Data(new Dictionary<string, object> {
                { "progressDone", progress }, { "solved", progress }, { "errors", errors }, { "step", step },
                { "trueType", correction }, { "trueTypeInput", correction ? "x" : "" },
                { "score", new Dictionary<string, object> {
                    { "count", progress }, { "correct", progress }, { "substituteCount", errors }, { "substituteCorrect", 0 }
                } }
            });
        }

        private static void CheckWorkoutPaintRouting()
        {
            var before = WorkoutPaintState(4, 0);
            var accepted = WorkoutPaintState(5, 0);
            var error = WorkoutPaintState(4, 1);
            foreach (var kind in new[] { LiveStudio.WorkoutPaintInput.Typing, LiveStudio.WorkoutPaintInput.Shortcuts, LiveStudio.WorkoutPaintInput.Live })
            {
                if (LiveStudio.ScoredPaintGesture(before, before, kind, true) != null ||
                    LiveStudio.ScoredPaintGesture(before, accepted, kind, false) != TypingPaintCanvas.Gesture.Correct ||
                    LiveStudio.ScoredPaintGesture(before, accepted, kind, true) != TypingPaintCanvas.Gesture.Space ||
                    LiveStudio.ScoredPaintGesture(before, error, kind, true) != TypingPaintCanvas.Gesture.Error)
                    throw new InvalidOperationException("Paint must follow progress or scored errors and apply a clear only after accepted Space: " + kind);
            }
            if (LiveStudio.ScoredPaintGesture(before, WorkoutPaintState(4, 0, step: 1), LiveStudio.WorkoutPaintInput.Shortcuts, false) !=
                    TypingPaintCanvas.Gesture.Correct ||
                LiveStudio.ScoredPaintGesture(before, WorkoutPaintState(3, 0), LiveStudio.WorkoutPaintInput.Typing, false) != null ||
                LiveStudio.ScoredPaintGesture(WorkoutPaintState(4, 0, correction: true), error, LiveStudio.WorkoutPaintInput.Typing, false) != null)
                throw new InvalidOperationException("Intermediate shortcut steps add paint; rewinds and repeated True Type corrections leave it alone.");

            var canvas = new TypingPaintCanvas();
            canvas.Configure(true, false, false);
            canvas.StampAt(360, 240, TypingPaintCanvas.Gesture.Space);
            if (System.Windows.Automation.AutomationProperties.GetItemStatus(canvas) != "Следов: 1 · В движении: 1")
                throw new InvalidOperationException("The clearing participates in the moving paint budget.");
            for (int i = 0; i < 7; i++) canvas.StampAt(40 + i * 50, 80, TypingPaintCanvas.Gesture.Correct);
            if (System.Windows.Automation.AutomationProperties.GetItemStatus(canvas) != "Следов: 8 · В движении: 7")
                throw new InvalidOperationException("Rapid input during a clearing must stay within the paint motion limit.");
        }

        private static void CheckTrueTypeRibbon(string directory)
        {
            try
            {
                foreach (bool light in new[] { false, true })
                {
                    LivePalette.SetLight(light);
                    var tape = new FocusTape { TypingRibbon = true, Accent = LiveArcadeStyle.TrueTypeAccent(.4) };
                    tape.Update("abc", "f", "ghijklmnop", pendingInput: "qq", pendingTarget: "de");
                    var first = DrawView(directory, "true-type-expected-" + light, tape, new Size(960, 96), 96);
                    tape.Update("abc", "f", "ghijklmnop", pendingInput: "zz", pendingTarget: "de");
                    var other = DrawView(directory, "true-type-other-input-" + light, tape, new Size(960, 96), 96);
                    if (!first.SequenceEqual(other))
                        throw new InvalidOperationException("True Type must paint the expected glyph, regardless of which wrong glyph was entered.");
                    int red = light ? MatchingPixels(first, 163, 26, 58) : MatchingPixels(first, 255, 128, 152);
                    int pink = light ? MatchingPixels(first, 152, 81, 111) : MatchingPixels(first, 232, 180, 202);
                    if (red < 20 || pink < 20)
                        throw new InvalidOperationException("True Type requires distinct red error ink and pink tentative text in both palettes.");
                    tape.OpeningCorrection = true;
                    tape.Update("", "e", "fghijklmnop", pendingInput: "z", pendingTarget: "d");
                    var opening = DrawView(directory, "true-type-opening-" + light, tape, new Size(960, 96), 96);
                    if (System.Windows.Automation.AutomationProperties.GetName(tape)[0] != 'd' ||
                        (light ? MatchingPixels(opening, 163, 26, 58) : MatchingPixels(opening, 255, 128, 152)) < 20)
                        throw new InvalidOperationException("The opening cursor must remain on the first expected red glyph.");
                }
            }
            finally { LivePalette.SetLight(false); }
        }

        private sealed class ErrorWashProof : FrameworkElement
        {
            internal Rect Ribbon;
            protected override void OnRender(DrawingContext dc)
            { LiveArcadePulse.DrawErrorWash(dc, new Rect(RenderSize), Ribbon, .5); }
        }

        private static void CheckProtectedErrorWash(string directory)
        {
            foreach (bool light in new[] { false, true })
            {
                LivePalette.SetLight(light);
                foreach (var size in new[] { new Size(960, 470), new Size(600, 360) })
                {
                    var ribbon = new Rect(20, size.Height * .32, size.Width - 40, 96);
                    var view = new ErrorWashProof { Ribbon = ribbon };
                    var pixels = DrawView(directory, "true-type-protected-wash-" + light + "-" + size.Width, view, size, 96);
                    int red = 0;
                    for (int y = 0; y < (int)size.Height; y++)
                        for (int x = 0; x < (int)size.Width; x++)
                        {
                            int offset = (y * (int)size.Width + x) * 4;
                            if (x > ribbon.Left + 2 && x < ribbon.Right - 2 && y > ribbon.Top + 2 && y < ribbon.Bottom - 2 && pixels[offset + 3] != 0)
                                throw new InvalidOperationException("The error wash must never tint the lesson ribbon, including compact viewports.");
                            if (pixels[offset + 2] > pixels[offset + 1] + 40 && pixels[offset + 3] > 80) red++;
                        }
                    if (red < 1200) throw new InvalidOperationException("The protected error wash must stay visibly red outside the ribbon.");
                }
            }
            LivePalette.SetLight(false);
        }

        private sealed class PaintStrokeProof : FrameworkElement
        {
            internal TypingPaintCanvas.Mark Mark;
            internal double Time;
            protected override void OnRender(DrawingContext dc)
            { TypingPaintCanvas.Paint(dc, Mark, Time, true); }
        }

        private sealed class ClearingStrokeProof : FrameworkElement
        {
            internal double Time;
            internal bool Light;
            protected override void OnRender(DrawingContext dc)
            {
                TypingPaintCanvas.DrawClearing(dc, new TypingPaintCanvas.Clearing {
                    X = 180, Y = 140, Radius = 80, Width = 1, Height = .8 }, Time, Light);
            }
        }

        private static void CheckPaintMotionProfiles(string directory)
        {
            var finalFrames = new List<byte[]>();
            foreach (int shape in new[] { 0, 1, 2 })
            {
                var mark = new TypingPaintCanvas.Mark { X = 180, Y = 140, Radius = 48, Shape = shape,
                    Pigment = 1, Angle = 24, Travel = 25 };
                for (int i = 0; i < mark.Lobes.Length; i++) mark.Lobes[i] = new Point(i * .12 - .24, (i % 3 - 1) * .18);
                long previousAlpha = -1;
                foreach (double time in new[] { 0d, .12, .32, .6, 1d })
                {
                    var view = new PaintStrokeProof { Mark = mark, Time = time };
                    var pixels = DrawView(directory, "paint-motion-" + shape + "-" + time, view, new Size(360, 280), 96);
                    long alpha = 0;
                    for (int i = 3; i < pixels.Length; i += 4) alpha += pixels[i];
                    if (time == 0 ? alpha != 0 : alpha <= previousAlpha)
                        throw new InvalidOperationException("Each paint profile must begin transparent and grow smoothly into its settled shape.");
                    previousAlpha = alpha;
                    if (time == 1) finalFrames.Add(pixels);
                }
            }
            if (finalFrames[0].SequenceEqual(finalFrames[1]) || finalFrames[1].SequenceEqual(finalFrames[2]))
                throw new InvalidOperationException("Paint must provide visibly different bloom, brush and pooling profiles.");

            var error = new TypingPaintCanvas.Mark { X = 180, Y = 140, Radius = 48, Shape = 0,
                Error = true, Angle = 24, Travel = 25 };
            for (int i = 0; i < error.Lobes.Length; i++) error.Lobes[i] = new Point(i * .12 - .24, (i % 3 - 1) * .18);
            byte[] wrong = DrawView(directory, "paint-motion-error", new PaintStrokeProof { Mark = error, Time = 1 },
                new Size(360, 280), 96);
            int redError = 0;
            foreach (var correct in finalFrames)
            {
                int redCorrect = 0;
                for (int i = 0; i < correct.Length; i += 4)
                    if (correct[i + 3] > 4 && correct[i + 2] > correct[i + 1] * 1.5 &&
                        correct[i + 2] > correct[i] * 1.5) redCorrect++;
                if (redCorrect != 0) throw new InvalidOperationException("A correct paint mark must never use the error red.");
            }
            for (int i = 0; i < wrong.Length; i += 4)
                if (wrong[i + 3] > 4 && wrong[i + 2] > wrong[i + 1] * 1.5 &&
                    wrong[i + 2] > wrong[i] * 1.5) redError++;
            if (redError < 100) throw new InvalidOperationException("A typing error must produce a visible red paint mark.");

            foreach (bool light in new[] { false, true })
            {
                byte[] opening = DrawView(directory, "paint-space-empty-start-" + light,
                    new ClearingStrokeProof { Time = 0, Light = light }, new Size(360, 280), 96);
                byte[] sweep = DrawView(directory, "paint-space-empty-mid-" + light,
                    new ClearingStrokeProof { Time = .5, Light = light }, new Size(360, 280), 96);
                int teal = 0, red = 0;
                for (int i = 0; i < sweep.Length; i += 4)
                {
                    if (sweep[i + 3] < 4) continue;
                    if (sweep[i + 1] > sweep[i + 2] * 1.4 && sweep[i + 1] > sweep[i] * .95) teal++;
                    if (sweep[i + 2] > sweep[i + 1] * 1.5 && sweep[i + 2] > sweep[i] * 1.5) red++;
                }
                if (opening.Any(value => value != 0) || teal < 100 || red != 0)
                    throw new InvalidOperationException("Space needs a soft non-red cleaning sweep even on an empty canvas.");
            }
        }

        private static void CheckPaintCanvas(string directory)
        {
            foreach (bool light in new[] { false, true })
            {
                var sequence = new TypingPaintCanvas(new Random(11));
                sequence.Configure(true, light, false);
                sequence.StampAt(360, 240, TypingPaintCanvas.Gesture.Correct, false);
                var first = DrawView(directory, "paint-space-old-" + light, sequence, new Size(720, 480), 96);
                int centerOffset = (240 * 720 + 360) * 4 + 3;
                if (first[centerOffset] < 8) throw new InvalidOperationException("The paint setup must cover the eraser center.");
                sequence.StampAt(360, 240, TypingPaintCanvas.Gesture.Space, true);
                sequence.EraseMask(400); // JIT and image-source warmup stay outside the frame budget.
                var maskTime = Stopwatch.StartNew();
                for (int frame = 0; frame < 25; frame++) sequence.EraseMask(400 + frame * 20);
                maskTime.Stop();
                if (maskTime.ElapsedMilliseconds > 600)
                    throw new InvalidOperationException("The animated Space mask exceeds a smooth-frame budget over repeated redraws.");
                sequence.StampAt(360, 240, TypingPaintCanvas.Gesture.Correct, false);
                sequence.SettleFinished(5000);
                var paintedAfterSpace = DrawView(directory, "paint-space-new-" + light, sequence, new Size(720, 480), 96);
                if (paintedAfterSpace[centerOffset] < 8)
                    throw new InvalidOperationException("A fresh correct mark after Space must survive the older clearing animation.");

                // Repeated Space while a previous patch is still moving reuses
                // the post-Space buffer. Test the clipped corners and both layers.
                var edges = new TypingPaintCanvas(new Random(11));
                edges.Configure(true, light, false);
                edges.StampAt(0, 0, TypingPaintCanvas.Gesture.Error, false);
                edges.EraseAt(0, 0, true);
                edges.StampAt(710, 465, TypingPaintCanvas.Gesture.Correct, false);
                DrawView(directory, "paint-first-corner-" + light, edges, new Size(720, 480), 96);
                edges.EraseAt(710, 465, true);
                edges.StampAt(360, 240, TypingPaintCanvas.Gesture.Correct, false);
                DrawView(directory, "paint-second-corner-" + light, edges, new Size(720, 480), 96);
                edges.SettleFinished(5000);
                edges.InvalidateVisual();
                var corners = DrawView(directory, "paint-settled-corners-" + light, edges, new Size(720, 480), 96);
                if (corners[(465 * 720 + 710) * 4 + 3] != 0 || corners[centerOffset] < 8)
                    throw new InvalidOperationException("A corner clearing must not erase the next layer or leave old ink.");

                var narrow = new TypingPaintCanvas();
                narrow.Configure(true, light, false);
                narrow.Measure(new Size(720, 480));
                narrow.Arrange(new Rect(0, 0, 720, 480));
                narrow.Exclude(new[] { new Rect(0, 0, 590, 480) });
                narrow.Stamp(false);
                var narrowFrame = DrawView(directory, "paint-narrow-margin-" + light, narrow, new Size(720, 480), 96);
                int narrowVisible = 0;
                for (int y = 0; y < 480; y++)
                    for (int x = 0; x < 720; x++)
                    {
                        int alpha = narrowFrame[(y * 720 + x) * 4 + 3];
                        if (x < 590 && alpha > 0) throw new InvalidOperationException("Paint crossed a protected control region.");
                        if (x >= 590 && alpha > 0) narrowVisible++;
                    }
                if (narrowVisible < 50)
                    throw new InvalidOperationException("A paint mark must still appear in the visible margin of a crowded lesson.");

                var paint = new TypingPaintCanvas();
                paint.Configure(true, light, false);
                paint.Exclude(new[] { new Rect(180, 90, 360, 140), new Rect(200, 100, 300, 80),
                    new Rect(200, 100, 300, 80), new Rect(480, 160, 180, 100) });
                for (int i = 0; i < 40; i++) paint.Stamp(false);
                paint.StampAt(360, 240, TypingPaintCanvas.Gesture.Correct, false);
                var image = DrawView(directory, "paint-masked-" + light, paint, new Size(720, 480), 96);
                int visible = 0;
                for (int y = 0; y < 480; y++)
                    for (int x = 0; x < 720; x++)
                    {
                        int alpha = image[(y * 720 + x) * 4 + 3];
                        if (alpha > 0) visible++;
                        if (((x > 181 && x < 539 && y > 91 && y < 229) ||
                            (x > 481 && x < 659 && y > 161 && y < 259)) && alpha != 0)
                            throw new InvalidOperationException("Paint must leave text and controls completely clear.");
                    }
                if (visible < 500) throw new InvalidOperationException("Paint stamps must leave a visible background in both themes.");
                string status = System.Windows.Automation.AutomationProperties.GetItemStatus(paint);
                if (!status.StartsWith("Следов: 41 ") || int.Parse(status.Substring(status.LastIndexOf(' ') + 1)) > 7)
                    throw new InvalidOperationException("Paint must bound its live marks while retaining accumulated strokes.");
                paint.Configure(true, !light, false);
                var switched = DrawView(directory, "paint-theme-switched-" + light, paint, new Size(720, 480), 96);
                if (!System.Windows.Automation.AutomationProperties.GetItemStatus(paint).StartsWith("Следов: 41 ") ||
                    !switched.Any(value => value != 0) || image.SequenceEqual(switched))
                    throw new InvalidOperationException("Changing alphabets must preserve existing paint positions and use the new palette.");
                paint.Configure(true, light, false);
                var restored = DrawView(directory, "paint-theme-restored-" + light, paint, new Size(720, 480), 96);
                if (!image.SequenceEqual(restored))
                    throw new InvalidOperationException("Returning to the original alphabet must recover the same accumulated canvas.");
                paint.EraseAt(360, 240, false);
                var clearedPatch = DrawView(directory, "paint-space-cleaned-" + light, paint, new Size(720, 480), 96);
                long beforeInk = 0, afterInk = 0;
                for (int i = 3; i < image.Length; i += 4)
                { beforeInk += image[i]; afterInk += clearedPatch[i]; }
                if (afterInk >= beforeInk - 500)
                    throw new InvalidOperationException("An accepted Space must erase a local patch of accumulated paint.");
                paint.Configure(true, !light, false);
                var otherTheme = DrawView(directory, "paint-space-other-theme-" + light, paint, new Size(720, 480), 96);
                paint.Configure(true, light, false);
                var erasedRestored = DrawView(directory, "paint-space-restored-" + light, paint, new Size(720, 480), 96);
                if (!clearedPatch.SequenceEqual(erasedRestored) || otherTheme.SequenceEqual(erasedRestored))
                    throw new InvalidOperationException("The Space clearing must survive alphabet and theme changes at the same coordinates.");
                paint.Configure(false, light, false);
                var empty = DrawView(directory, "paint-cleared-" + light, paint, new Size(720, 480), 96);
                if (empty.Any(value => value != 0)) throw new InvalidOperationException("Disabling paint must clear the old raster and all live marks.");
            }
        }

        private static int MatchingPixels(byte[] pixels, int r, int g, int b)
        {
            int count = 0;
            for (int i = 0; i < pixels.Length; i += 4)
                if (pixels[i + 3] == 255 && NearPixel(pixels, i, r, g, b)) count++;
            return count;
        }

        private static int Highlight(byte[] pixels)
        {
            int count = 0;
            for (int i = 0; i < pixels.Length; i += 4)
                if ((pixels[i] == 155 && pixels[i + 1] == 98 && pixels[i + 2] == 53) ||
                    (pixels[i] == 240 && pixels[i + 1] == 200 && pixels[i + 2] == 173) ||
                    NearPixel(pixels, i, 65, 92, 132) ||
                    CodeSelectionPixel(pixels, i)) count++;
            return count;
        }

        private static byte[] DrawEditorSelection(string directory, string label, int anchor, int caret,
            string body = "яe\u0301🙂\nб")
        {
            var editor = new Dictionary<string, object>
            {
                { "app", "code" }, { "active", true }, { "focus", "body" }, { "sidebar", false },
                { "body", body }, { "bodyAnchor", anchor }, { "bodyCursor", caret }
            };
            return Draw(directory, "code", label, new Data(new Dictionary<string, object>
            {
                { "scene", new Dictionary<string, object> { { "windows", new object[] { editor } } } }
            }));
        }

        // Primer inherits the VS Code dark selection color (no alpha when focused).
        private static bool CodeSelectionPixel(byte[] pixels, int index)
        {
            return NearPixel(pixels, index, 38, 79, 120);
        }

        private static bool NearPixel(byte[] pixels, int index, int r, int g, int b)
        {
            return Math.Abs(pixels[index + 2] - r) <= 2 &&
                Math.Abs(pixels[index + 1] - g) <= 2 && Math.Abs(pixels[index] - b) <= 2;
        }

        private static int[] EditorBlueColumns(byte[] pixels, int row)
        {
            // A code scene at 960 DIP is rendered at native editor scale.
            // Activity rail 48 + line-number gutter 49; rows start at 92, pitch 20.
            int top = 92 + row * 20;
            return Enumerable.Range(96, 110).Where(x => Enumerable.Range(top, 19)
                .Any(y => CodeSelectionPixel(pixels, (y * 960 + x) * 4))).ToArray();
        }

        private static void CheckEditorNewlineSelection(string directory)
        {
            var plain = DrawEditorSelection(directory, "code-unicode-caret", 5, 5);
            var backward = DrawEditorSelection(directory, "code-newline-backward", 6, 5);
            var forward = DrawEditorSelection(directory, "code-newline-forward", 5, 6);
            var spanning = DrawEditorSelection(directory, "code-graphemes-and-newline", 1, 6);
            var twoRows = DrawEditorSelection(directory, "code-emoji-newline-and-cyrillic", 3, 7);
            var crlf = DrawEditorSelection(directory, "code-crlf", 5, 7, "яe\u0301🙂\r\nб");
            var eof = DrawEditorSelection(directory, "code-no-marker-at-eof", 6, 7);
            int[] glyphless = EditorBlueColumns(forward, 0);
            int[] withCaret = EditorBlueColumns(backward, 0);
            if (EditorBlueColumns(plain, 0).Length != 0 || glyphless.Length < 3 ||
                // The backward caret can cover the marker's first pixel.
                withCaret.Length < 2 || withCaret.Last() != glyphless.Last() ||
                Math.Abs(withCaret.First() - glyphless.First()) > 2 ||
                !glyphless.SequenceEqual(EditorBlueColumns(crlf, 0)) ||
                EditorBlueColumns(backward, 1).Length != 0 || EditorBlueColumns(forward, 1).Length != 0)
                throw new InvalidOperationException("Selected LF/CRLF must mark only the end of its own editor row, in both directions");
            var firstSpan = EditorBlueColumns(spanning, 0);
            var firstTwoRows = EditorBlueColumns(twoRows, 0);
            if (firstSpan.Length <= glyphless.Length || firstTwoRows.Length <= glyphless.Length ||
                firstSpan.First() >= firstTwoRows.First() || firstTwoRows.First() >= glyphless.First() ||
                !glyphless.All(x => firstSpan.Contains(x) && firstTwoRows.Contains(x)) ||
                EditorBlueColumns(spanning, 1).Length != 0 || EditorBlueColumns(twoRows, 1).Length < 2 ||
                !EditorBlueColumns(twoRows, 1).SequenceEqual(EditorBlueColumns(eof, 1)) ||
                EditorBlueColumns(eof, 0).Length != 0)
                throw new InvalidOperationException("Rendered selection must include exactly the intended graphemes, line break and next-row glyph");
        }

        private static void CheckEditorDpiRenders(string directory)
        {
            // This is a WPF render-target regression, not a desktop-scale
            // session. The native -CodeTheme test separately asserts 96 DPI.
            const string body = "def function():\n    return 1234";
            var editor = new Dictionary<string, object>
            {
                { "app", "code" }, { "active", true }, { "focus", "body" }, { "sidebar", false },
                { "projectName", "task-list" }, { "projectRelative", "app.py" },
                { "body", body }, { "bodyAnchor", 4 }, { "bodyCursor", 12 },
                { "syntax", new object[] {
                    new Dictionary<string, object> { {"start", 0}, {"end", 3}, {"kind", "keyword"} },
                    new Dictionary<string, object> { {"start", 4}, {"end", 12}, {"kind", "function"} },
                    new Dictionary<string, object> { {"start", 27}, {"end", 31}, {"kind", "number"} }
                } }
            };
            var state = new Data(new Dictionary<string, object>
            {
                { "scene", new Dictionary<string, object> { { "windows", new object[] { editor } } } }
            });
            foreach (int dpi in new[] { 96, 120, 144 })
            {
                var pixels = Draw(directory, "code", "code-themed-render-" + dpi + "dpi", state, dpi);
                int width = 960 * dpi / 96;
                int x0 = 96 * dpi / 96, x1 = 212 * dpi / 96, y0 = 92 * dpi / 96, y1 = 112 * dpi / 96;
                int keywords = 0, functions = 0, selection = 0;
                var caretColumns = new int[x1 - x0];
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        int index = (y * width + x) * 4;
                        if (NearPixel(pixels, index, 255, 123, 114)) keywords++;
                        if (NearPixel(pixels, index, 210, 168, 255)) functions++;
                        if (CodeSelectionPixel(pixels, index)) selection++;
                        // The 1.5 DIP caret can straddle two device pixels.
                        // Require a long, narrow blue stroke at the selected
                        // word's right edge, not an unblended exact RGB sample.
                        int r = pixels[index + 2], g = pixels[index + 1], b = pixels[index];
                        if (x >= 178 * dpi / 96 && x <= 205 * dpi / 96 &&
                            r <= 85 && g - r >= 38 && b >= 172 && b - g >= 62)
                            caretColumns[x - x0]++;
                    }
                int caret = caretColumns.Count(column => column >= 12 * dpi / 96);
                if (keywords < 1 || functions < 1 || selection < 45 || caret < 1 || caret > 4)
                    throw new InvalidOperationException(string.Format("WPF themed code pixels at {0} DPI: keyword {1}, function {2}, selection {3}, caret columns {4} (strongest {5})",
                        dpi, keywords, functions, selection, caret, caretColumns.Max()));
            }
        }

        internal static int Run(string executable, string directory, bool codeCompletionOnly = false)
        {
            Directory.CreateDirectory(directory);
            try
            {
                CheckPythonIssueSelection();
                CheckCodeInputCue(directory);
                if (codeCompletionOnly)
                {
                    CheckWordSuggestions(directory, CodePracticeTape.ProgressAccent(0));
                    CheckPracticeWallpapers(directory);
                    CheckWorkoutPaintRouting();
                    File.WriteAllText(Path.Combine(directory, "result.txt"),
                        "PASS WPF code suggestions, insertion highlight, wrong replacement, transparent scene sprites, ambient motion and workout paint routing.");
                    return 0;
                }
                CheckEditorNewlineSelection(directory);
                CheckEditorDpiRenders(directory);
                CheckCodePracticeViewport(directory);
                CheckTrueTypeRibbon(directory);
                CheckDeskReferences(directory);
                CheckPracticeWallpapers(directory);
                CheckWorkoutPaintRouting();
                CheckProtectedErrorWash(directory);
                CheckThemeCrossfade(directory);
                CheckPaintCanvas(directory);
                CheckPaintMotionProfiles(directory);
                using (var engine = new PracticeEngineClient(executable, true))
                    CheckLightAppearance(engine, directory);
                using (var engine = new PracticeEngineClient(executable, true))
                foreach (string app in new[] { "chrome", "code", "terminal" })
                {
                    engine.Call("lab-start", "app", app, "mode", "sandbox", "level", 0, "seconds", 0, "seed", 9);
                    engine.Call("lab-resume");
                    if (app == "terminal")
                    {
                        foreach (string key in new[] { "A", "B", "C", "D", "Left", "Left" }) Chord(engine, key);
                        var before = Draw(directory, app, "terminal-caret", engine.Call("lab-state"));
                        var removed = Chord(engine, "Delete");
                        var after = Draw(directory, app, "terminal-delete", removed);
                        if (before.SequenceEqual(after) || removed.D("scene").S("terminalInput") != "abd")
                            throw new InvalidOperationException("Delete at ab|cd");
                    }
                    else
                    {
                        var selected = Draw(directory, app, app + "-selection", Chord(engine, "RCtrl", "L"));
                        var plain = Draw(directory, app, app + "-caret", Chord(engine, "Left"));
                        if (Highlight(selected) < Highlight(plain) + 30) throw new InvalidOperationException("Visible selection in " + app);
                        if (app == "chrome")
                        {
                            Chord(engine, "RCtrl", "F");
                            foreach (string key in new[] { "A", "B", "C", "D" }) Chord(engine, key);
                            var findSelected = Draw(directory, app, "chrome-find-selection", Chord(engine, "RCtrl", "A"));
                            var findCaret = Draw(directory, app, "chrome-find-caret", Chord(engine, "Left"));
                            if (Highlight(findSelected) < Highlight(findCaret) + 30)
                                throw new InvalidOperationException("Visible Chrome find selection");
                        }
                        if (app == "code")
                        {
                            var opened = Chord(engine, "RCtrl", "J");
                            if (!opened.D("scene").Items("windows").First().B("panel") ||
                                plain.SequenceEqual(Draw(directory, app, "code-panel", opened)))
                                throw new InvalidOperationException("VS Code bottom panel");
                        }
                    }
                    engine.Call("lab-stop");
                }
                File.WriteAllText(Path.Combine(directory, "result.txt"), "PASS WPF selection, caret, Chrome Ctrl+F, editor LF/CRLF geometry at 96/120/144 render DPI, Delete and Ctrl+J. Light scene surfaces and compact guides in both palettes.");
                return 0;
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(directory, "result.txt"), error.ToString());
                return 1;
            }
        }
    }
}
