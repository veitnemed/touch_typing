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
            titleLabel.Text = state.S("title", code.S("syntax") == "shell" ? "Git" : "Python") + (state.B("trueType") ? "  ·  True Type" : "");
            titleLabel.ToolTip = titleLabel.Text;
            var expected = state.S("expected");
            string help = code.I("dedent") > 0 ? "Отступ применится при вводе первого символа" :
                expected == "↵" ? "Enter · следующая строка" :
                code.B("assisted") && code.Items("closing").Any(item => item.Integer(-1) == code.I("column")) ?
                "Закрывающий символ уже вставлен · продолжайте набор" : "";
            if (code.S("help").Length > 0) help = code.S("help");
            if (help.Length > 0 && !state.B("isExam"))
            {
                feedback.Text = help;
                feedback.ToolTip = help;
            }
            codeTape.Update(code, !state.B("correct", true), state.B("trueType"),
                state.B("trueTypeBlocked"), state.S("trueTypeTarget").Length,
                submittedLine, !paused && library.B("typingCodeSplash", true), accent,
                !paused && TypingVisualEffectsEnabled);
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
        private static readonly Brush Added = LivePalette.Paint("#B1ECE2", "#246954");
        private static readonly Brush AddedBackground = LivePalette.Paint("#20372F", "#D6EEE4");
        private static readonly Brush Mistake = LivePalette.Paint("#FF9BAF", "#A12743");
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
        private int pending;
        private int[] closing = new int[0];
        private int pairStart, pairEnd;
        private Particle[] particles = new Particle[0];
        private readonly Stopwatch slide = new Stopwatch();
        private readonly Stopwatch pairReveal = new Stopwatch();
        internal bool IsTransitionActive { get { return motion; } }
        internal bool IsPairRevealActive { get { return pairReveal.IsRunning; } }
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
            Unloaded += delegate { StopMotion(); StopPair(); };
        }

        internal void Update(Data next, bool wrong, bool freeTyping, bool needsCorrection, int uncorrected,
            bool submittedLine, bool effects, SolidColorBrush phase, bool pairEffects = false)
        {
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
            int currentColumn = Math.Max(0, Math.Min(current.Length, code.I("cursorColumn", code.I("column"))));
            int nextBlank = currentColumn;
            if (currentRow == 0)
                foreach (int closer in closing)
                    if (closer == nextBlank && nextBlank < current.Length) nextBlank++;
            string remaining = current.Substring(nextBlank);
            string instruction = blocked ? "Исправьте ввод клавишей Backspace" :
                remaining.Length == 0 ? "Enter" : remaining[0] == ' ' ? "Пробел" : remaining[0].ToString();
            AutomationProperties.SetName(this, (code.S("syntax") == "shell" ? "Практика Git · " : "Практика кода · ") + instruction);
            AutomationProperties.SetHelpText(this, string.Join("\n", rows));
            AutomationProperties.SetItemStatus(this, "Строка " + (line + currentRow + 1) + ", столбец " +
                (currentColumn + 1) + (code.B("assisted") ? " · автодополнение" : ""));
            AutomationProperties.SetAcceleratorKey(this, closing.Contains(currentColumn) ? "Right" : "");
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
            CompositionTarget.Rendering += Animate;
        }

        private void Animate(object sender, EventArgs args)
        {
            // Do not leave a composition callback rooted after a page change.
            if (slide.Elapsed.TotalSeconds >= BurstSeconds || !IsVisible)
                StopMotion();
            if (pairReveal.Elapsed.TotalSeconds >= PairSeconds || !IsVisible)
                StopPair();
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

        private void DetachWhenStill()
        {
            if (!rendering || motion || pairReveal.IsRunning) return;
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
            Brush muted = highContrast ? SystemColors.WindowTextBrush : Muted;
            Brush divider = highContrast ? SystemColors.WindowTextBrush : shell ? ShellGuide : Guide;
            var bounds = new Rect(.5, .5, width - 1, height - 1);
            dc.DrawRoundedRectangle(highContrast ? SystemColors.WindowBrush : shell ? ShellBackground : Background,
                new Pen(highContrast ? SystemColors.WindowTextBrush : shell ? ShellBorder : Border, 1), bounds, 9, 9);
            double padding = Math.Max(12, Math.Min(25, height * .075));
            double rowHeight = (height - padding * 2) / VisibleRows;
            double size = Math.Min(32, rowHeight * .65);
            double cell = LayoutText("M", size, ink).WidthIncludingTrailingWhitespace;
            double codeX = 25 + 4 * cell;
            double contentWidth = Math.Max(1, width - codeX - 18);
            int currentRow = Math.Max(0, Math.Min(rows.Length - 1, code.I("cursorLine")));
            string current = rows.Length > 0 ? rows[currentRow] : "";
            int rawColumn = code.I("cursorColumn", code.I("column"));
            int column = VisualColumn(current, rawColumn);
            double scroll = Math.Max(0, cell * (column + 2) - contentWidth);
            double elapsed = motion ? slide.Elapsed.TotalSeconds : BurstSeconds;
            double advance = Math.Min(1, elapsed / SlideSeconds);
            double shift = rowHeight * Math.Pow(1 - advance, 2.6);
            double codeY = padding;
            dc.DrawLine(new Pen(divider, 1), new Point(codeX - 11, padding), new Point(codeX - 11, height - padding));

            var numberClip = new RectangleGeometry(new Rect(8, codeY, codeX - 19, rowHeight * VisibleRows));
            dc.PushClip(numberClip);
            for (int i = 0; i < rows.Length; i++)
            {
                var number = LayoutText((line + i + 1).ToString(CultureInfo.InvariantCulture), size * .72,
                    highContrast ? ink : Number);
                dc.DrawText(number, new Point(codeX - 22 - number.Width, codeY + i * rowHeight + shift + (rowHeight - number.Height) / 2));
            }
            dc.Pop();
            dc.PushClip(new RectangleGeometry(new Rect(codeX, codeY, contentWidth, rowHeight * VisibleRows)));

            double left = codeX - scroll;
            if (motion)
                DrawBurst(dc, codeX, codeY, contentWidth, rowHeight, size, cell, elapsed / BurstSeconds, shell);
            var highlights = code.Items("highlights").ToArray();
            int pendingLeft = pending;
            for (int i = 0; i < rows.Length; i++)
            {
                string raw = rows[i];
                string words = ExpandIndent(raw);
                double y = codeY + i * rowHeight + shift;
                int accepted = i == 0 ? VisualColumn(raw, code.I("column")) : 0;
                var rendered = LayoutText(words, size, i == 0 || highContrast ? muted : PreviewInk);
                double center = y + (rowHeight - rendered.Height) / 2;
                if (accepted > 0) rendered.SetForegroundBrush(ink, 0, accepted);
                if (!highContrast)
                {
                    if (i == 0 && accepted > 0 && i < highlights.Length)
                        foreach (var span in highlights[i].Items().Where(span => span.S("kind") == "keyword"))
                            ColorSpan(rendered, raw, span.I("start"), Math.Min(span.I("end"), code.I("column")), accent);
                    if (shell && i == 0 && accepted > 0 && i < highlights.Length)
                        foreach (var span in highlights[i].Items().Where(span => span.S("kind") == "operator" || span.S("kind") == "string"))
                            ColorSpan(rendered, raw, span.I("start"), Math.Min(span.I("end"), code.I("column")),
                                span.S("kind") == "operator" ? Caret : Added);
                    if (trueType && pendingLeft > 0)
                    {
                        int first = i == 0 ? Math.Min(raw.Length, Math.Max(0, code.I("column"))) : 0;
                        int last = Math.Min(raw.Length, first + pendingLeft);
                        ColorSpan(rendered, raw, first, last, Pending);
                        if (i == 0)
                            ColorSpan(rendered, raw, first, Math.Min(first + 1, raw.Length), Mistake);
                        pendingLeft -= last - first + 1; // Enter is one typed action, outside the rendered line.
                    }
                }
                int indent = words.TakeWhile(c => c == ' ').Count();
                bool entering = motion && i == VisibleRows - 1 && advance < 1;
                if (entering) dc.PushOpacity(Math.Min(1, advance * 1.65));
                if (i == 0)
                    foreach (int closer in closing)
                    {
                        int visual = VisualColumn(raw, closer);
                        if (!highContrast)
                        {
                            ColorSpan(rendered, raw, closer, closer + 1, Added);
                            dc.DrawRoundedRectangle(AddedBackground, null,
                                new Rect(left + cell * visual, center + 1, cell, rendered.Height - 1), 3, 3);
                        }
                        rendered.SetTextDecorations(TextDecorations.Underline, visual, 1);
                    }
                for (int slot = 0; slot < indent; slot += 4)
                {
                    double guideX = left + slot * cell + 1;
                    dc.DrawLine(new Pen(divider, 1) { DashStyle = DashStyles.Dot },
                        new Point(guideX, y + 3), new Point(guideX, y + rowHeight - 3));
                }
                dc.DrawText(rendered, new Point(left, center));
                if (i == 0 && pairReveal.IsRunning && !highContrast)
                    DrawPairReveal(dc, left + cell * (VisualColumn(raw, pairStart) + .5),
                        left + cell * (VisualColumn(raw, pairEnd) + .5), center + size * .18, rowHeight);
                if (entering) dc.Pop();
                if (i == currentRow)
                {
                    Brush caret = highContrast ? SystemColors.HighlightBrush :
                        blocked || incorrect && !trueType ? Mistake : shell ? accent : Caret;
                    double cursorX = left + cell * column;
                    dc.DrawRoundedRectangle(caret, null,
                        new Rect(cursorX, center + 1, 2.5, Math.Max(3, rendered.Height - 2)), .75, .75);
                    if (column == words.Length && !blocked)
                    {
                        dc.DrawText(LayoutText("↵", Math.Max(10, size * .65), muted),
                            new Point(cursorX + 6, y + rowHeight * .25));
                    }
                }
            }
            dc.Pop();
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
