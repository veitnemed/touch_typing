using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private CodePracticeTape codeTape;
        private CheckBox codeSplashControl;
        private static readonly Option[] CodeLibraries = {
            new Option("python", "Python"), new Option("numpy", "NumPy"), new Option("matplotlib", "Matplotlib")
        };

        private static bool IsCodeTypingMode(string mode)
        {
            return mode == "Project" || mode == "CodeAssist" || mode == "CodeMixed" || mode.StartsWith("project:", StringComparison.Ordinal);
        }

        private static bool IsTerminalTypingMode(string mode)
        { return mode == "GitBasics" || mode == "GitAdvanced"; }

        private CheckBox BuildCodeSplashControl()
        {
            const string preference = "typingCodeSplash";
            var control = SettingsSwitch("Всплеск", library.B(preference, true));
            control.VerticalAlignment = VerticalAlignment.Center;
            control.Margin = new Thickness(14, 0, 0, 0);
            control.ToolTip = "Брызги краски после Enter · F6";
            AutomationProperties.SetAutomationId(control, "CodePracticeSplashToggle");
            AutomationProperties.SetAcceleratorKey(control, "F6");
            RoutedEventHandler change = delegate
            {
                bool enabled = control.IsChecked == true;
                if (enabled == library.B(preference, true)) return;
                var saved = Request("settings", preference, enabled);
                if (saved.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = saved;
                control.IsChecked = library.B(preference, true);
                if (control.IsChecked != true && codeTape != null) codeTape.CancelTransition();
                if (practiceBody != null) practiceBody.Focus();
            };
            control.Checked += change;
            control.Unchecked += change;
            return control;
        }

        private void PaintCodePractice(bool submittedLine, SolidColorBrush accent)
        {
            var code = state.D("code");
            var libraryName = CodeLibraries.FirstOrDefault(item => item.Value == code.S("library"));
            string extension = libraryName != null && libraryName.Value != "python" ? "  ·  " + libraryName.Caption : "";
            string difficulty = state.S("mode") == "Project" || state.S("mode") == "CodeAssist" || state.S("mode") == "CodeMixed" ?
                "  ·  " + PythonDifficultyNames[Math.Max(0, Math.Min(PythonDifficultyNames.Length - 1, state.I("level")))] : "";
            string title = state.S("title", code.S("syntax") == "shell" ? "Git" : "Python") + extension +
                difficulty + (state.B("trueType") ? "  ·  True Type" : "");
            if (titleLabel.Text != title) titleLabel.Text = title;
            if (!Equals(titleLabel.ToolTip, title)) titleLabel.ToolTip = title;
            var expected = state.S("expected");
            string help = code.D("wrongCompletion").Exists ? "Backspace · исправьте вставку" :
                code.B("rightExit") ? "→ или закрывающий символ · выйдите из пары" :
                code.I("dedent") > 0 ? "Отступ применится при вводе первого символа" :
                expected == "↵" ? "Enter · следующая строка" :
                code.Items("suggestions").Any() ? "Tab · принять    ↑ ↓ · выбрать" : "";
            if (code.S("help").Length > 0) help = code.S("help");
            if (help.Length > 0 && !state.B("isExam"))
            {
                feedback.Text = help;
                feedback.ToolTip = help;
            }
            bool showSuggestions = !paused && !InTypingRecovery;
            codeTape.Update(code, !state.B("correct", true), state.B("trueType"),
                state.B("trueTypeBlocked"), Math.Max(0, state.S("trueTypeTarget").Length - code.I("hiddenPending")),
                submittedLine, !paused && library.B("typingCodeSplash", true), accent,
                !paused && TypingVisualEffectsEnabled, showSuggestions);
        }

        private static ControlTemplate CodeProgressTemplate()
        {
            var template = new ControlTemplate(typeof(ProgressBar));
            var grid = new FrameworkElementFactory(typeof(Grid));
            foreach (string part in new[] { "PART_Track", "PART_Indicator" })
            {
                bool track = part == "PART_Track";
                var rail = new FrameworkElementFactory(typeof(Border), part);
                rail.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
                rail.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(
                    track ? Control.BackgroundProperty : Control.ForegroundProperty));
                if (!track) rail.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
                grid.AppendChild(rail);
            }
            template.VisualTree = grid;
            return template;
        }
    }

    // The paint layer is clipped to the four-line viewport and never owns input focus.
    internal sealed class CodePracticeTape : FrameworkElement
    {
        internal const int VisibleRows = 4;
        private const double SlideSeconds = .46;
        private const double BurstSeconds = .67;
        private const double PairSeconds = .40;
        private const double CompletionSeconds = .15;
        private static readonly Typeface Font = new Typeface("Consolas");
        private static readonly Brush Background = LivePalette.Paint("#08080B", "#FDF8FE");
        private static readonly Brush ShellBackground = LivePalette.Paint("#08100D", "#F4FBF8");
        private static readonly Brush Border = LivePalette.Paint("#634957", "#C2AFC5");
        private static readonly Brush ShellBorder = LivePalette.Paint("#38564B", "#87AA9C");
        private static readonly Brush Ink = LivePalette.Paint("#FFF5FF", "#281D2C");
        private static readonly Brush Muted = LivePalette.Paint("#A094A7", "#62566A");
        private static readonly Brush PreviewInk = LivePalette.Paint("#877A8C", "#74677D");
        private static readonly Brush Guide = LivePalette.Paint("#463945", "#DDD0DF");
        private static readonly Brush ShellGuide = LivePalette.Paint("#334B44", "#BBD4CB");
        private static readonly Brush Number = LivePalette.Paint("#8D818C", "#746577");
        private static readonly Color[] PlumAccent = { Color.FromRgb(186, 135, 233), Color.FromRgb(212, 133, 234), Color.FromRgb(241, 146, 199) };
        private static readonly Color[] ShellAccent = { Color.FromRgb(122, 220, 193), Color.FromRgb(119, 222, 226), Color.FromRgb(177, 229, 255) };
        private static readonly Color[] PlumLightAccent = { Color.FromRgb(111, 59, 143), Color.FromRgb(135, 44, 132), Color.FromRgb(156, 37, 97) };
        private static readonly Color[] ShellLightAccent = { Color.FromRgb(38, 104, 78), Color.FromRgb(41, 98, 125), Color.FromRgb(78, 105, 35) };
        private static readonly Brush Caret = LivePalette.Paint("#F3C084", "#94531C");
        private static readonly Brush NextBackground = Ui.Brush("#503863");
        private static readonly Brush KeyInk = LivePalette.Paint("#211528", "#FFFFFF");
        private static readonly Brush Added = LivePalette.Paint("#B1ECE2", "#246954");
        private static readonly Brush AddedBackground = LivePalette.Paint("#20372F", "#D6EEE4");
        private static readonly Brush Mistake = LivePalette.Paint("#FF9BAF", "#A12743");
        private static readonly Brush MistakeBackground = LivePalette.Paint("#40202D", "#F8DDE4");
        private static readonly Brush SuggestionBackground = LivePalette.Paint("#17131E", "#FCF6FE");
        private static readonly Brush SuggestionHighlight = LivePalette.Paint("#352841", "#E6D7EF");
        private static readonly Brush Pending = LivePalette.Paint("#E8B4CA", "#87516C");
        private static readonly Brush VioletPaint = Ui.Brush("#9D60DC");
        private static readonly Brush PinkPaint = Ui.Brush("#EB83B6");
        private static readonly Brush PeachPaint = Ui.Brush("#F6B081");
        private static readonly Brush ShellBluePaint = Ui.Brush("#77DEE2");
        private static readonly Brush ShellMintPaint = Ui.Brush("#7ADCC1");
        private static readonly Brush ShellCloudPaint = Ui.Brush("#B1E5FF");
        private Data code = Data.Empty;
        private SolidColorBrush accent = ProgressAccent(0);
        private string[] rows = new string[0];
        private string outgoing = "";
        private int line = -1;
        private bool motion, rendering, incorrect, trueType, blocked;
        private bool splashEnabled, pairsEnabled, suggestionsEnabled;
        private sealed class CodeRow
        {
            internal string Raw;
            internal int Pending, Remaining, Cursor;
            internal Rect Target, PairFrom, PairTo, Completion;
            internal double Height;
            internal readonly DrawingGroup Content = new DrawingGroup();
        }
        // The viewport retains at most four vector rows, never an exercise history.
        // Animation offsets and caret movement are applied outside these drawings.
        private readonly CodeRow[] formattedRows = new CodeRow[VisibleRows];
        private DrawingGroup numbers;
        private double cachedHeight, cachedDpi, cell;
        private bool cachedContrast, cachedShell;
        private int pending;
        private int[] closing = new int[0];
        private int pairStart, pairEnd;
        private int completionId, completionStart, completionEnd;
        private Data[] suggestions = new Data[0];
        private int selectedSuggestion;
        private Particle[] particles = new Particle[0];
        private readonly Stopwatch slide = new Stopwatch();
        private readonly Stopwatch pairReveal = new Stopwatch();
        private readonly Stopwatch wordReveal = new Stopwatch();
        private long lastFrame;
        internal bool IsTransitionActive { get { return motion; } }
        internal bool IsPairRevealActive { get { return pairReveal.IsRunning; } }
        internal bool IsWordRevealActive { get { return wordReveal.IsRunning; } }
        private struct Particle
        {
            internal double Position, Lift, Fly, Size, Delay;
            internal int Tint;
        }

        internal static SolidColorBrush ProgressAccent(double fraction, bool shell = false)
        {
            if (SystemParameters.HighContrast) return SystemColors.HighlightBrush;
            double position = Math.Max(0, Math.Min(1, fraction)) * 2;
            var colors = LivePalette.IsLight ? (shell ? ShellLightAccent : PlumLightAccent) : (shell ? ShellAccent : PlumAccent);
            return FrozenBrush(position <= 1 ? Mix(colors[0], colors[1], position) : Mix(colors[1], colors[2], position - 1));
        }

        private static Color Mix(Color first, Color last, double fraction)
        {
            return Color.FromRgb(
                (byte)Math.Round(first.R + (last.R - first.R) * fraction, MidpointRounding.AwayFromZero),
                (byte)Math.Round(first.G + (last.G - first.G) * fraction, MidpointRounding.AwayFromZero),
                (byte)Math.Round(first.B + (last.B - first.B) * fraction, MidpointRounding.AwayFromZero));
        }

        private static SolidColorBrush FrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        internal CodePracticeTape()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            AutomationProperties.SetAutomationId(this, "CodePracticeTape");
            Unloaded += delegate { StopMotion(); StopPair(); StopWord(); };
        }

        internal void Update(Data next, bool wrong, bool freeTyping, bool needsCorrection, int uncorrected,
            bool submittedLine, bool effects, SolidColorBrush phase, bool pairEffects = false, bool showSuggestions = true)
        {
            if (line >= 0 && wrong == incorrect && freeTyping == trueType && needsCorrection == blocked &&
                uncorrected == pending && splashEnabled == effects && pairsEnabled == pairEffects &&
                suggestionsEnabled == showSuggestions && phase.Color == accent.Color && code.Same(next)) return;
            splashEnabled = effects;
            pairsEnabled = pairEffects;
            suggestionsEnabled = showSuggestions;
            int newLine = next.I("line");
            var nextRows = next.Items("rows").Take(VisibleRows).Select(item => item.Value()).ToArray();
            var nextClosing = nextRows.Length == 0 ? new int[0] : next.Items("closing")
                .Select(item => item.Integer(-1)).Where(index => index >= 0 && index < nextRows[0].Length).OrderBy(index => index).ToArray();
            if (!effects) StopMotion();
            else if (line >= 0 && newLine != line)
            {
                StopMotion();
                if (submittedLine && newLine == line + 1 && rows.Length > 0 && nextRows.Length > 0)
                {
                    outgoing = rows[0];
                    StartMotion(newLine);
                }
            }

            if (!pairEffects || !next.B("assisted") || newLine != line || !nextClosing.Contains(pairEnd))
                StopPair();
            int nextColumn = next.I("column");
            if (pairEffects && next.B("assisted") && !wrong && newLine == line && nextColumn > code.I("column") &&
                rows.Length > 0 && nextRows.Length > 0 && nextRows[0] == rows[0])
            {
                int inserted = nextClosing.Except(closing).DefaultIfEmpty(-1).First();
                if (inserted >= nextColumn)
                {
                    pairStart = nextColumn - 1;
                    pairEnd = inserted;
                    pairReveal.Restart();
                    WatchMotion();
                }
            }

            var completion = next.D("completion");
            int nextCompletionId = completion.I("id");
            if (!pairEffects || wrong || newLine != line || nextColumn < completionEnd)
                StopWord();
            if (nextCompletionId > 0 && nextCompletionId != completionId)
            {
                completionId = nextCompletionId;
                completionStart = completion.I("start");
                completionEnd = completionStart + completion.I("length");
                if (pairEffects && newLine == line && completionEnd <= nextColumn && completionEnd > completionStart)
                {
                    wordReveal.Restart();
                    WatchMotion();
                }
            }

            if (line != newLine || rows.Length != nextRows.Length) numbers = null;
            if (line < 0 || !rows.SequenceEqual(nextRows))
                AutomationProperties.SetHelpText(this, string.Join("\n", nextRows));
            // Only the first line has syntax spans, automatic closers or a
            // substituted word. Preview rows depend on their text and pending tail.
            formattedRows[0] = null;
            int active = next.I("cursorLine");
            if (active > 0 && active < VisibleRows) formattedRows[active] = null;
            code = next;
            rows = nextRows;
            closing = nextClosing;
            line = newLine;
            incorrect = wrong;
            trueType = freeTyping;
            blocked = needsCorrection;
            pending = uncorrected;
            accent = phase;
            int currentRow = Math.Max(0, Math.Min(rows.Length - 1, code.I("cursorLine")));
            string current = rows.Length > 0 ? rows[currentRow] : "";
            int currentColumn = Math.Max(0, code.I("cursorColumn", code.I("column")));
            bool wrongCompletion = code.D("wrongCompletion").Exists;
            bool rightExit = code.B("rightExit");
            string instruction = blocked || wrongCompletion ? "Исправьте ввод клавишей Backspace" :
                rightExit ? "Выйдите из пары клавишей вправо" :
                currentColumn >= current.Length ? "Enter" : current[currentColumn] == CodeText.Erase ? "Backspace" :
                current[currentColumn] == ' ' ? "Пробел" : current[currentColumn] == '\t' ? "Tab" : current[currentColumn].ToString();
            AutomationProperties.SetName(this, (code.S("syntax") == "shell" ? "Практика Git · " : "Практика кода · ") + instruction);
            suggestions = showSuggestions ? code.Items("suggestions").ToArray() : new Data[0];
            selectedSuggestion = Math.Max(0, Math.Min(suggestions.Length - 1, code.I("suggestionIndex")));
            string selection = suggestions.Length == 0 ? "" : " · Подсказки: " +
                string.Join(", ", suggestions.Take(5).Select(item => item.S("name"))) +
                " · Выбрано: " + suggestions[selectedSuggestion].S("name");
            AutomationProperties.SetItemStatus(this, "Строка " + (line + currentRow + 1) + ", столбец " +
                (currentColumn + 1) + (code.B("assisted") ? " · автодополнение" : "") + selection);
            AutomationProperties.SetAcceleratorKey(this, rightExit ? "Right" : suggestions.Length > 0 ? "Tab" : "");
            InvalidateVisual();
        }

        private void StartMotion(int next)
        {
            var random = new Random(next);
            particles = Enumerable.Range(0, 84).Select(i => new Particle {
                Position = random.NextDouble(), Lift = random.NextDouble() * 2 - 1,
                Fly = random.NextDouble() * 2 - 1, Size = random.NextDouble() * 3 + .8,
                Delay = random.NextDouble() * .18, Tint = i % 4
            }).ToArray();
            slide.Restart();
            motion = true;
            WatchMotion();
        }

        private void WatchMotion()
        {
            if (rendering) return;
            rendering = true;
            lastFrame = 0;
            CompositionTarget.Rendering += Animate;
        }

        private void Animate(object sender, EventArgs args)
        {
            if (IsVisible && !LiveArcadeStyle.FrameDue(args, ref lastFrame)) return;
            // Do not leave a composition callback rooted after a page change.
            if (slide.Elapsed.TotalSeconds >= BurstSeconds || !IsVisible)
                StopMotion();
            if (pairReveal.Elapsed.TotalSeconds >= PairSeconds || !IsVisible)
                StopPair();
            if (wordReveal.Elapsed.TotalSeconds >= CompletionSeconds || !IsVisible)
                StopWord();
            InvalidateVisual();
        }

        internal void CancelTransition()
        {
            StopMotion();
            InvalidateVisual();
        }

        private void StopMotion()
        {
            slide.Reset();
            motion = false;
            DetachWhenStill();
        }

        private void StopPair()
        {
            pairReveal.Reset();
            DetachWhenStill();
        }

        private void StopWord()
        {
            wordReveal.Reset();
            DetachWhenStill();
        }

        private void DetachWhenStill()
        {
            if (!rendering || motion || pairReveal.IsRunning || wordReveal.IsRunning) return;
            CompositionTarget.Rendering -= Animate;
            rendering = false;
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new FrameworkElementAutomationPeer(this);
        }

        protected override Size MeasureOverride(Size size)
        {
            return new Size(double.IsInfinity(size.Width) ? 640 : size.Width, 205);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth, height = ActualHeight;
            if (width < 100 || height < 80) return;
            bool highContrast = SystemParameters.HighContrast;
            bool shell = code.S("syntax") == "shell";
            Brush ink = highContrast ? SystemColors.WindowTextBrush : Ink;
            Brush divider = highContrast ? SystemColors.WindowTextBrush : shell ? ShellGuide : Guide;
            var bounds = new Rect(.5, .5, width - 1, height - 1);
            dc.DrawRoundedRectangle(highContrast ? SystemColors.WindowBrush : shell ? ShellBackground : Background,
                new Pen(highContrast ? SystemColors.WindowTextBrush : shell ? ShellBorder : Border, 1), bounds, 9, 9);
            double padding = Math.Max(12, Math.Min(25, height * .075));
            double rowHeight = (height - padding * 2) / VisibleRows;
            double size = Math.Min(32, rowHeight * .65);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (cachedHeight != height || cachedDpi != dpi || cachedContrast != highContrast || cachedShell != shell)
            {
                cachedHeight = height;
                cachedDpi = dpi;
                cachedContrast = highContrast;
                cachedShell = shell;
                cell = LayoutText("M", size, ink).WidthIncludingTrailingWhitespace;
                Array.Clear(formattedRows, 0, formattedRows.Length);
                numbers = null;
            }
            double codeX = 25 + 4 * cell;
            double contentWidth = Math.Max(1, width - codeX - 18);
            int currentRow = Math.Max(0, Math.Min(rows.Length - 1, code.I("cursorLine")));
            string current = rows.Length > 0 ? rows[currentRow] : "";
            var wrongWord = code.D("wrongCompletion");
            string wrongText = wrongWord.S("text");
            int wrongStart = wrongWord.I("start");
            int wrongEnd = Math.Min(current.Length, Math.Max(wrongStart, wrongWord.I("end")));
            bool showWrongWord = currentRow == 0 && wrongText.Length > 0 && wrongStart >= 0 && wrongStart <= current.Length;
            if (showWrongWord) current = current.Substring(0, wrongStart) + wrongText + current.Substring(wrongEnd);
            int rawColumn = code.I("cursorColumn", code.I("column"));
            int pendingLeft = trueType ? pending : 0;
            for (int i = 0; i < rows.Length; i++)
            {
                bool wrongRow = i == 0 && showWrongWord;
                string raw = wrongRow ? current : rows[i];
                int cursor = i == currentRow ? Math.Max(0, Math.Min(raw.Length, rawColumn)) : -1;
                var row = formattedRows[i];
                if (row == null || row.Raw != raw || row.Pending != pendingLeft || row.Cursor != cursor)
                    row = formattedRows[i] = FormatRow(i, raw, pendingLeft, size, rowHeight, codeX, padding + i * rowHeight,
                        wrongRow, wrongStart, wrongEnd, wrongText, cursor);
                pendingLeft = row.Remaining;
            }
            Rect target = rows.Length == 0 ? new Rect() : formattedRows[currentRow].Target;
            double scroll = Math.Max(0, target.Right + cell - contentWidth);
            double elapsed = motion ? slide.Elapsed.TotalSeconds : BurstSeconds;
            double advance = Math.Min(1, elapsed / SlideSeconds);
            double shift = rowHeight * Math.Pow(1 - advance, 2.6);
            double codeY = padding;
            dc.DrawLine(new Pen(divider, 1), new Point(codeX - 11, padding), new Point(codeX - 11, height - padding));

            var numberClip = new RectangleGeometry(new Rect(8, codeY, codeX - 19, rowHeight * VisibleRows));
            dc.PushClip(numberClip);
            if (numbers == null)
            {
                numbers = new DrawingGroup();
                using (var gutter = numbers.Open())
                for (int i = 0; i < rows.Length; i++)
                {
                    var number = LayoutText((line + i + 1).ToString(CultureInfo.InvariantCulture), size * .72,
                        highContrast ? ink : Number);
                    gutter.DrawText(number, new Point(codeX - 22 - number.Width, codeY + i * rowHeight + (rowHeight - number.Height) / 2));
                }
            }
            if (shift > 0) dc.PushTransform(new TranslateTransform(0, shift));
            dc.DrawDrawing(numbers);
            if (shift > 0) dc.Pop();
            dc.Pop();
            dc.PushClip(new RectangleGeometry(new Rect(codeX, codeY, contentWidth, rowHeight * VisibleRows)));

            double left = codeX - scroll;
            if (motion)
                DrawBurst(dc, codeX, codeY, contentWidth, rowHeight, size, cell, elapsed / BurstSeconds, shell);
            for (int i = 0; i < rows.Length; i++)
            {
                var row = formattedRows[i];
                double y = codeY + i * rowHeight + shift;
                double center = y + (rowHeight - row.Height) / 2;
                bool entering = motion && i == VisibleRows - 1 && advance < 1;
                if (entering) dc.PushOpacity(Math.Min(1, advance * 1.65));
                double rowScroll = i == currentRow ? scroll : 0;
                if (rowScroll > 0 || shift > 0) dc.PushTransform(new TranslateTransform(-rowScroll, shift));
                dc.DrawDrawing(row.Content);
                if (rowScroll > 0 || shift > 0) dc.Pop();
                if (i == 0 && wordReveal.IsRunning && !highContrast && !showWrongWord)
                    DrawCompletedWord(dc, row, center, left, size);
                if (i == 0 && pairReveal.IsRunning && !highContrast)
                    DrawPairReveal(dc, left + row.PairFrom.X + row.PairFrom.Width / 2,
                        left + row.PairTo.X + row.PairTo.Width / 2, center + size * .18, rowHeight);
                if (entering) dc.Pop();
                if (i == currentRow)
                {
                    Brush caret = highContrast ? SystemColors.WindowTextBrush :
                        blocked || showWrongWord || incorrect && !trueType ? Mistake : Caret;
                    double stroke = Math.Max(1, Math.Round(1.5 * dpi)) / dpi;
                    dc.DrawRectangle(caret, null, new Rect(left + target.X, center + 1, stroke, Math.Max(3, row.Height - 2)));
                }
            }
            dc.Pop();
            if (suggestions.Length > 0)
                DrawSuggestions(dc, left + target.X, codeY + currentRow * rowHeight + shift,
                    rowHeight, width, height, highContrast);
        }

        private CodeRow FormatRow(int i, string raw, int pendingLeft, double size, double rowHeight,
            double left, double y, bool wrongRow, int wrongStart, int wrongEnd, string wrongText, int cursor)
        {
            bool highContrast = cachedContrast, shell = cachedShell;
            Brush ink = highContrast ? SystemColors.WindowTextBrush : Ink;
            Brush muted = highContrast ? SystemColors.WindowTextBrush : Muted;
            Brush divider = highContrast ? SystemColors.WindowTextBrush : shell ? ShellGuide : Guide;
            string words = ExpandIndent(raw);
            var row = new CodeRow { Raw = raw, Pending = pendingLeft, Cursor = cursor };
            using (var dc = row.Content.Open())
            {
                int accepted = i == 0 ? VisualColumn(raw, code.I("column")) : 0;
                var rendered = LayoutText(words, size, i == 0 || highContrast ? muted : PreviewInk);
                double center = y + (rowHeight - rendered.Height) / 2;
                var highlights = i == 0 && accepted > 0 && !highContrast ? code.Items("highlights").FirstOrDefault() : null;
                if (accepted > 0) rendered.SetForegroundBrush(ink, 0, accepted);
                if (!highContrast)
                {
                    if (highlights != null)
                        foreach (var span in highlights.Items().Where(span => span.S("kind") == "keyword"))
                            ColorSpan(rendered, raw, span.I("start"), Math.Min(span.I("end"), code.I("column")), accent);
                    if (shell && highlights != null)
                        foreach (var span in highlights.Items().Where(span => span.S("kind") == "operator" || span.S("kind") == "string"))
                            ColorSpan(rendered, raw, span.I("start"), Math.Min(span.I("end"), code.I("column")),
                                span.S("kind") == "operator" ? Caret : Added);
                }
                if (pendingLeft > 0)
                {
                    int first = i == 0 ? Math.Min(raw.Length, Math.Max(0, code.I("column"))) : 0;
                    int last = Math.Min(raw.Length, first + pendingLeft);
                    if (!highContrast)
                    {
                        ColorSpan(rendered, raw, first, last, Pending);
                        if (i == 0 && code.I("hiddenPending") == 0) ColorSpan(rendered, raw, first, Math.Min(first + 1, raw.Length), Mistake);
                    }
                    else if (last > first)
                        rendered.SetTextDecorations(TextDecorations.Underline, VisualColumn(raw, first),
                            VisualColumn(raw, last) - VisualColumn(raw, first));
                    pendingLeft -= last - first + 1; // Enter is one typed action, outside the rendered line.
                }
                bool cue = cursor >= 0 && !blocked && !code.D("wrongCompletion").Exists && (i != 0 || !closing.Contains(cursor));
                bool key = cue && (cursor == raw.Length || raw[cursor] == ' ' || raw[cursor] == '\t');
                int column = VisualColumn(raw, cursor);
                if (cue && !key)
                    rendered.SetForegroundBrush(highContrast ? SystemColors.HighlightTextBrush : Brushes.White, column,
                        char.IsSurrogatePair(raw, cursor) ? 2 : 1);
                int indent = words.TakeWhile(c => c == ' ').Count();
                if (i == 0)
                    foreach (int sourceCloser in closing)
                    {
                        int closer = sourceCloser;
                        if (wrongRow && sourceCloser >= wrongEnd) closer += wrongStart + wrongText.Length - wrongEnd;
                        if (closer < 0 || closer >= raw.Length) continue;
                        int visual = VisualColumn(raw, closer);
                        if (!highContrast)
                        {
                            ColorSpan(rendered, raw, closer, closer + 1, Added);
                            Rect closerBounds = TextBounds(rendered, visual, 1);
                            dc.DrawRoundedRectangle(AddedBackground, null,
                                new Rect(left + closerBounds.X, center + 1, closerBounds.Width, rendered.Height - 1), 3, 3);
                        }
                        rendered.SetTextDecorations(TextDecorations.Underline, visual, 1);
                    }
                if (wrongRow)
                {
                    int from = VisualColumn(raw, wrongStart);
                    int to = VisualColumn(raw, wrongStart + wrongText.Length);
                    Rect replacement = TextBounds(rendered, from, to - from);
                    dc.DrawRoundedRectangle(highContrast ? SystemColors.HighlightBrush : MistakeBackground, null,
                        new Rect(left + replacement.X, center + 1, replacement.Width, rendered.Height - 1), 3, 3);
                    ColorSpan(rendered, raw, wrongStart, wrongStart + wrongText.Length,
                        highContrast ? SystemColors.HighlightTextBrush : Mistake);
                    if (highContrast) rendered.SetTextDecorations(TextDecorations.Underline, from, to - from);
                }
                for (int slot = 0; slot < indent; slot += 4)
                {
                    double guideX = left + slot * cell + 1;
                    dc.DrawLine(new Pen(divider, 1) { DashStyle = DashStyles.Dot },
                        new Point(guideX, y + 3), new Point(guideX, y + rowHeight - 3));
                }
                if (i == 0 && row.Pending > 0 && code.I("hiddenPending") == 0 && (accepted == words.Length || words[accepted] == ' '))
                {
                    // A foreground change alone cannot show a missed space or Enter.
                    bool enter = accepted == words.Length;
                    Rect missed = enter ? EndCell(rendered, words) : TextBounds(rendered, accepted, 1);
                    var box = new Rect(left + missed.X, center + 1, missed.Width, rendered.Height - 2);
                    dc.DrawRoundedRectangle(highContrast ? SystemColors.WindowTextBrush : MistakeBackground, null, box, 2, 2);
                    DrawKey(dc, box, enter ? '\n' : raw[code.I("column")], highContrast ? SystemColors.WindowBrush : Mistake);
                }
                if (cursor >= 0)
                {
                    row.Target = cursor == raw.Length ? EndCell(rendered, words)
                        : TextBounds(rendered, column, char.IsSurrogatePair(raw, cursor) ? 2 : 1);
                    if (cue)
                    {
                        var box = new Rect(left + row.Target.X, center + 1, row.Target.Width, rendered.Height - 2);
                        dc.DrawRoundedRectangle(highContrast ? SystemColors.HighlightBrush : key ? accent : NextBackground,
                            null, box, 2, 2);
                        if (key) DrawKey(dc, box, cursor == raw.Length ? '\n' : raw[cursor],
                            highContrast ? SystemColors.HighlightTextBrush : KeyInk);
                    }
                }
                if (i == 0 && pairReveal.IsRunning)
                {
                    row.PairFrom = TextBounds(rendered, VisualColumn(raw, pairStart), 1);
                    row.PairTo = TextBounds(rendered, VisualColumn(raw, pairEnd), 1);
                }
                if (i == 0 && wordReveal.IsRunning && completionStart >= 0 && completionStart < raw.Length)
                {
                    int first = VisualColumn(raw, completionStart);
                    row.Completion = TextBounds(rendered, first, VisualColumn(raw, completionEnd) - first);
                }
                dc.DrawText(rendered, new Point(left, center));
                row.Height = rendered.Height;
                row.Remaining = Math.Max(0, pendingLeft);
            }
            return row;
        }

        // Use the shaped line for both painting and scrolling. A nominal monospace
        // advance times the character count drifts with rounding and fallback fonts.
        private static Rect TextBounds(FormattedText text, int start, int length)
        {
            var geometry = text.BuildHighlightGeometry(new Point(), start, length);
            return geometry == null ? new Rect(text.WidthIncludingTrailingWhitespace, 0, 0, text.Height) : geometry.Bounds;
        }

        private Rect EndCell(FormattedText text, string words)
        {
            // LayoutText uses a single placeholder space for empty rows.
            return new Rect(words.Length == 0 ? 0 : text.WidthIncludingTrailingWhitespace, 0, cell, text.Height);
        }

        private static void DrawKey(DrawingContext dc, Rect box, char key, Brush ink)
        {
            double w = box.Width, x = box.X, y = box.Y + box.Height * .60;
            var pen = new Pen(ink, Math.Max(1, w * .13)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            Point left = new Point(x + w * .25, y), right = new Point(x + w * .82, y);
            dc.DrawLine(pen, left, right);
            if (key == ' ')
            {
                dc.DrawLine(pen, left, left - new Vector(0, w * .24));
                dc.DrawLine(pen, right, right - new Vector(0, w * .24));
                return;
            }
            bool enter = key == '\n';
            if (enter) dc.DrawLine(pen, right, right - new Vector(0, w * .48));
            Point head = enter ? left : right;
            double dx = w * (enter ? .21 : -.21);
            dc.DrawLine(pen, head, head + new Vector(dx, w * .21));
            dc.DrawLine(pen, head, head + new Vector(dx, -w * .21));
        }

        private void DrawCompletedWord(DrawingContext dc, CodeRow row, double y, double left, double size)
        {
            string raw = row.Raw;
            double opacity = Math.Max(0, 1 - wordReveal.Elapsed.TotalSeconds / CompletionSeconds);
            int end = Math.Min(raw.Length, completionEnd);
            if (completionStart < 0 || completionStart >= end || opacity <= 0) return;
            double x = left + row.Completion.X;
            var ink = LayoutText(ExpandIndent(raw.Substring(completionStart, end - completionStart)), size, accent);
            dc.PushOpacity(.20 * opacity);
            dc.DrawRoundedRectangle(accent, null, new Rect(x, y + 1, row.Completion.Width, row.Height - 1), 3, 3);
            dc.Pop();
            dc.PushOpacity(opacity);
            dc.DrawText(ink, new Point(x, y));
            dc.Pop();
        }

        private void DrawSuggestions(DrawingContext dc, double caretX, double lineY, double lineHeight,
            double width, double height, bool highContrast)
        {
            const int row = 23, padding = 6, maxRows = 5;
            double below = height - padding - lineY - lineHeight;
            double above = lineY - padding;
            bool placeBelow = below >= Math.Min(maxRows, suggestions.Length) * row + padding || below >= above;
            int visibleRows = Math.Min(maxRows, (int)(((placeBelow ? below : above) - padding) / row));
            if (visibleRows < 1) return;
            int count = Math.Min(visibleRows, suggestions.Length);
            int start = Math.Max(0, Math.Min(suggestions.Length - count, selectedSuggestion - count + 1));
            double menuWidth = Math.Min(width - padding * 2, 244);
            double menuHeight = row * count + padding;
            double x = Math.Max(padding, Math.Min(width - padding - menuWidth, caretX));
            double y = placeBelow ? lineY + lineHeight : lineY - menuHeight;
            Brush text = highContrast ? SystemColors.WindowTextBrush : Ink;
            Brush dim = highContrast ? SystemColors.WindowTextBrush : Muted;
            var panel = new Rect(x, y, menuWidth, menuHeight);
            dc.DrawRoundedRectangle(highContrast ? SystemColors.WindowBrush : SuggestionBackground,
                new Pen(highContrast ? SystemColors.WindowTextBrush : Border, 1), panel, 6, 6);
            string prefix = code.S("suggestionPrefix");
            for (int index = start; index < start + count; index++)
            {
                var suggestion = suggestions[index];
                double top = y + padding / 2 + (index - start) * row;
                bool selected = index == selectedSuggestion;
                Brush textInk = highContrast && selected ? SystemColors.HighlightTextBrush : text;
                if (selected)
                    dc.DrawRoundedRectangle(highContrast ? SystemColors.HighlightBrush : SuggestionHighlight,
                        null, new Rect(x + 3, top, menuWidth - 6, row), 4, 4);
                string kind = suggestion.S("kind");
                var icon = LayoutText(kind == "class" ? "◇" : kind == "method" || kind == "function" ? "ƒ" : "·", 13,
                    highContrast ? textInk : accent);
                dc.DrawText(icon, new Point(x + 11, top + (row - icon.Height) / 2));
                string name = suggestion.S("name");
                var label = LayoutText(name, 14, selected ? textInk : dim);
                label.MaxTextWidth = Math.Max(1, menuWidth - (selected ? 77 : 38));
                label.MaxLineCount = 1;
                label.Trimming = TextTrimming.CharacterEllipsis;
                if (!highContrast && prefix.Length > 0 && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    label.SetForegroundBrush(accent, 0, prefix.Length);
                dc.DrawText(label, new Point(x + 31, top + (row - label.Height) / 2));
                if (selected)
                {
                    var tab = LayoutText("Tab", 11, textInk);
                    var key = new Rect(x + menuWidth - 39, top + 3, 31, row - 6);
                    dc.DrawRoundedRectangle(null, new Pen(highContrast ? textInk : accent, 1), key, 3, 3);
                    dc.DrawText(tab, new Point(key.X + (key.Width - tab.Width) / 2, key.Y + (key.Height - tab.Height) / 2));
                }
            }
        }

        private void DrawPairReveal(DrawingContext dc, double start, double end, double y, double height)
        {
            double elapsed = Math.Min(1, pairReveal.Elapsed.TotalSeconds / PairSeconds);
            double head = Math.Min(1, elapsed * 1.5);
            double tail = Math.Max(0, head - .40 + Math.Max(0, elapsed - .67));
            double arch = Math.Min(height * .46, 8 + (end - start) * .14);
            Func<double, Point> position = part => new Point(start + (end - start) * part, y - Math.Sin(part * Math.PI) * arch);
            for (int step = 0; step < 10; step++)
            {
                double from = tail + (head - tail) * step / 10;
                double to = tail + (head - tail) * (step + 1) / 10;
                dc.PushOpacity((step + 1) * .10 * (1 - elapsed));
                dc.DrawLine(new Pen(Added, 2), position(from), position(to));
                dc.Pop();
            }
            dc.PushOpacity(1 - elapsed);
            dc.DrawEllipse(Added, null, position(head), 3, 3);
            dc.Pop();
        }

        private void DrawBurst(DrawingContext dc, double x, double y, double width, double height, double size, double cell, double time, bool shell)
        {
            if (time >= 1) return;
            double length = VisualColumn(outgoing, outgoing.Length) * cell;
            double extent = Math.Min(width, Math.Max(cell * 11, length + cell * 1.5));
            double center = y + height * .48;
            if (time < .24 && length > 0)
            {
                var type = LayoutText(ExpandIndent(outgoing), size, accent);
                dc.PushOpacity(.62 * (1 - time / .24));
                dc.DrawText(type, new Point(x - Math.Max(0, length + 2 * cell - width) + time * cell * .8,
                    center - type.Height / 2 - time * height * .25));
                dc.Pop();
            }
            bool highContrast = SystemParameters.HighContrast;
            if (!highContrast)
            {
                double glow = Math.Min(1, time * 18) * Math.Pow(1 - time, 2);
                var edge = Color.FromArgb(0, accent.Color.R, accent.Color.G, accent.Color.B);
                var bloom = new RadialGradientBrush(Color.FromArgb((byte)(glow * 104), accent.Color.R, accent.Color.G, accent.Color.B), edge);
                dc.DrawEllipse(bloom, null, new Point(x + extent * .51, center), extent * (.39 + time * .24), height * (.50 + time * .38));
            }
            foreach (var particle in particles)
            {
                double flight = (time - particle.Delay) / (1 - particle.Delay);
                if (flight <= 0) continue;
                double fade = Math.Min(1, flight * 16) * Math.Pow(1 - flight, 1.25);
                double travel = 1 - Math.Pow(1 - flight, 2);
                double position = x + particle.Position * extent + travel * (extent * .22 * particle.Fly + cell * 1.65);
                double vertical = center + height * (particle.Lift * (.15 + travel * .57) + flight * flight * .20);
                double radius = particle.Size * (1 - flight * .5);
                Brush paint = highContrast || particle.Tint == 0 ? accent : shell ?
                    (particle.Tint == 1 ? ShellBluePaint : particle.Tint == 2 ? ShellMintPaint : ShellCloudPaint) :
                    (particle.Tint == 1 ? VioletPaint : particle.Tint == 2 ? PinkPaint : PeachPaint);
                dc.PushOpacity(fade);
                if (particle.Size > 2.6 && flight < .48)
                    dc.DrawLine(new Pen(paint, radius * .72), new Point(position, vertical),
                        new Point(position - cell * particle.Fly * flight * 1.25, vertical - height * particle.Lift * flight * .3));
                dc.DrawEllipse(paint, null, new Point(position, vertical), radius, radius * .78);
                dc.Pop();
            }
        }

        private FormattedText LayoutText(string text, double size, Brush color)
        {
            return new FormattedText(text.Length == 0 ? " " : text, CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Font, size, color, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        private static void ColorSpan(FormattedText text, string raw, int first, int end, Brush brush)
        {
            int start = VisualColumn(raw, first);
            int length = VisualColumn(raw, end) - start;
            if (length > 0) text.SetForegroundBrush(brush, start, length);
        }

        private static int VisualColumn(string text, int limit)
        {
            int position = 0;
            for (int i = 0; i < Math.Min(text.Length, limit); i++)
                position += text[i] == '\t' ? 4 - position % 4 : 1;
            return position;
        }

        private static string ExpandIndent(string text)
        {
            if (text.IndexOf('\t') < 0) return text;
            var result = new StringBuilder(text.Length);
            foreach (char character in text)
            {
                if (character == '\t') result.Append(' ', 4 - result.Length % 4);
                else result.Append(character);
            }
            return result.ToString();
        }
    }
}
